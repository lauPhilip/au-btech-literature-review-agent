using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Issue #851: /health/live and /health/ready for a load balancer, and the wait for running reviews on shutdown.</summary>
[Collection(ApiCollection.Name)]
public sealed class LoadBalancerHealthTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "lb-health-" + Guid.NewGuid().ToString("N"));

    private sealed class Host(string folder, PrismaReviewEngine? engine = null, string? shutdownMinutes = "7") : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("MISTRAL_API_KEY", "server-key-for-the-health-test");
            builder.UseSetting("Metrics:Folder", folder);
            builder.UseSetting("Gallery:Folder", Path.Join(folder, "gallery"));
            if (shutdownMinutes != null) builder.UseSetting("Host:ShutdownTimeoutMinutes", shutdownMinutes);
            if (engine != null) builder.ConfigureTestServices(services => services.AddSingleton(engine));
        }
    }

    public void Dispose() => TestFolders.TryDelete(_root);

    [Fact]
    public async Task LiveAndReadyAnswer200WhileTheAppRuns()
    {
        using var host = new Host(_root);
        var client = host.CreateClient();
        foreach (var path in new[] { "/health/live", "/health/ready" })
        {
            var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        }
        Assert.Contains("ready", await client.GetStringAsync("/health/ready"));
    }

    [Fact]
    public async Task ReadyTurnsTo503WhenTheAppStopsButLiveAndHealthKeepTheirMeaning()
    {
        using var host = new Host(_root);
        var client = host.CreateClient();
        host.Services.GetRequiredService<ShutdownState>().MarkStopping();

        var ready = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
        Assert.Contains("stopping", await ready.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
        Assert.NotEqual(HttpStatusCode.NotFound, (await client.GetAsync("/health")).StatusCode);
    }

    [Fact]
    public async Task ReadyTurnsTo503WhenTheRunFolderCannotBeWrittenTo()
    {
        Directory.CreateDirectory(_root);
        string blocked = Path.Join(_root, "a-file-not-a-folder");
        await File.WriteAllTextAsync(blocked, "x");
        var engine = new PrismaReviewEngine("server-key-for-the-health-test", "", null, null, null, new RunsOptions())
        { WorkspaceRoot = Path.Join(blocked, "runs") };
        using var host = new Host(_root, engine);

        var ready = await host.CreateClient().GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
        Assert.Contains("storage-unusable", await ready.Content.ReadAsStringAsync());
    }

    [Fact]
    public void TheHostWaitsAsLongAsConfiguredOnShutdown()
    {
        using var host = new Host(_root);
        Assert.Equal(TimeSpan.FromMinutes(7), host.Services.GetRequiredService<IOptions<HostOptions>>().Value.ShutdownTimeout);
        Assert.True(host.Services.GetRequiredService<ShutdownWait>().Enabled);
    }

    [Fact]
    public void WithoutTheSettingTheShutdownTimeoutAndBehaviourAreUnchanged()
    {
        using var host = new Host(_root, shutdownMinutes: null);
        Assert.Equal(new HostOptions().ShutdownTimeout, host.Services.GetRequiredService<IOptions<HostOptions>>().Value.ShutdownTimeout);
        Assert.False(host.Services.GetRequiredService<ShutdownWait>().Enabled);
    }

    [Fact]
    public void TwoCallsWithinTenSecondsProbeTheDiskOnce()
    {
        var now = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);
        int probes = 0;
        var storage = new StorageProbe(() => now, _ => { probes++; return true; });

        Assert.True(storage.Usable("x"));
        now = now.AddSeconds(9);
        Assert.True(storage.Usable("x"));
        Assert.Equal(1, probes);

        now = now.AddSeconds(2);
        Assert.True(storage.Usable("x"));
        Assert.Equal(2, probes);
    }

    [Fact]
    public async Task TheWaitEndsWhenTheLastRunEndsOrWhenTheTokenIsCancelled()
    {
        int running = 2;
        var done = LoadBalancerHealth.WaitForRunsAsync(() => Volatile.Read(ref running), TimeSpan.FromMilliseconds(5), CancellationToken.None);
        await Task.Delay(30);
        Assert.False(done.IsCompleted);
        Volatile.Write(ref running, 0);
        Assert.True(await done);

        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(30));
        Assert.False(await LoadBalancerHealth.WaitForRunsAsync(() => 1, TimeSpan.FromMilliseconds(5), cts.Token));
    }
}
