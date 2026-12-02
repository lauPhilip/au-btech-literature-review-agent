using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Issue #851: readiness follows the shared database: it must answer and be MySQL 8.0 or newer.</summary>
[Collection(ApiCollection.Name)]
public sealed class SharedDatabaseProbeTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "db-probe-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => TestFolders.TryDelete(_root);

    private sealed class Host(string folder, string? connection, Func<string>? version) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("MISTRAL_API_KEY", "server-key-for-the-probe-test");
            builder.UseSetting("Metrics:Folder", folder);
            builder.UseSetting("Gallery:Folder", Path.Join(folder, "gallery"));
            if (connection != null) builder.UseSetting("ConnectionStrings:Runs", connection);
            if (version != null) builder.ConfigureTestServices(services => services.AddSingleton(new SharedDatabaseProbe(version)));
        }
    }

    [Fact]
    public void AnOldServerIsNotReadyAndAnswersAreKeptForTenSeconds()
    {
        var now = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);
        int asked = 0;
        var probe = new SharedDatabaseProbe(() => { asked++; return "5.7.44"; }, () => now);

        Assert.Equal(SharedDatabaseProbe.TooOld, probe.Problem());
        now = now.AddSeconds(9);
        Assert.Equal(SharedDatabaseProbe.TooOld, probe.Problem());
        Assert.Equal(1, asked);
        now = now.AddSeconds(2);
        probe.Problem();
        Assert.Equal(2, asked);
    }

    [Fact]
    public void AServerThatDoesNotAnswerIsNotReadyAndRecoversWhenItDoes()
    {
        var now = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);
        bool up = false;
        var probe = new SharedDatabaseProbe(() => up ? "8.0.36" : throw new InvalidOperationException("Server=secret-host;Password=hunter2"), () => now);

        Assert.Equal(SharedDatabaseProbe.Unreachable, probe.Problem());
        up = true;
        now = now.AddSeconds(11);
        Assert.Null(probe.Problem());
    }

    [Fact]
    public async Task ReadyIs503WithTheReasonWhenTheDatabaseIsTooOld()
    {
        using var host = new Host(_root, "Server=127.0.0.1;Port=1;Database=none;Connection Timeout=1", () => "5.7.44");
        var client = host.CreateClient();

        var ready = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
        string body = await ready.Content.ReadAsStringAsync();
        Assert.Contains(SharedDatabaseProbe.TooOld, body);
        Assert.DoesNotContain("127.0.0.1", body);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
    }

    [Fact]
    public async Task ReadyIs200WhenTheDatabaseIsNewEnough()
    {
        using var host = new Host(_root, "Server=127.0.0.1;Port=1;Database=none;Connection Timeout=1", () => "8.0.36");
        Assert.Equal(HttpStatusCode.OK, (await host.CreateClient().GetAsync("/health/ready")).StatusCode);
    }

    [Fact]
    public async Task WithNoConnectionStringReadinessIsAsBefore()
    {
        using var host = new Host(_root, null, null);
        Assert.Null(host.Services.GetService<SharedDatabaseProbe>());
        Assert.Equal(HttpStatusCode.OK, (await host.CreateClient().GetAsync("/health/ready")).StatusCode);
    }
}
