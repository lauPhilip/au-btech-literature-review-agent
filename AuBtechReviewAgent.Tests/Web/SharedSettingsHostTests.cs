using System.Net;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Issue #851: the settings for instances that share state, read by the whole app.</summary>
[Collection(ApiCollection.Name)]
public sealed class SharedSettingsHostTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "shared-settings-" + Guid.NewGuid().ToString("N"));

    private sealed class Host(string folder, Dictionary<string, string> settings) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("MISTRAL_API_KEY", "server-key-for-the-shared-settings-test");
            builder.UseSetting("Metrics:Folder", folder);
            builder.UseSetting("Gallery:Folder", Path.Join(folder, "gallery"));
            builder.UseSetting("Quota:StoragePath", Path.Join(folder, "quota.json"));
            builder.UseSetting("Api:Enabled", "true");
            foreach (var (key, value) in settings) builder.UseSetting(key, value);
        }
    }

    public void Dispose() => TestFolders.TryDelete(_root);

    [Fact]
    public void ATooShortLimitSecretStopsTheStartWithAClearMessage()
    {
        string secret = Convert.ToBase64String(new byte[16]);
        using var host = new Host(_root, new() { ["Limits:HmacSecret"] = secret });

        var error = Assert.ThrowsAny<Exception>(() => host.CreateClient());
        string text = error.ToString();
        Assert.Contains("Limits:HmacSecret is too short", text);
        Assert.DoesNotContain(secret, text);
    }

    [Fact]
    public async Task AGoodLimitSecretLetsTheAppStartAndTheApiAnswer()
    {
        string secret = Convert.ToBase64String(new byte[48]);
        using var host = new Host(_root, new() { ["Limits:HmacSecret"] = secret });

        var response = await host.CreateClient().GetAsync("/api/v1/reviews/" + Guid.NewGuid());
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public void TheKeyFolderSettingMakesTheAppWriteItsKeysThere()
    {
        string keys = Path.Join(_root, "keys");
        using var host = new Host(_root, new() { ["DataProtection:KeyDirectory"] = keys });

        host.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("test").Protect("x");

        Assert.NotEmpty(Directory.GetFiles(keys, "key-*.xml"));
    }

    [Fact]
    public void TheApiCounterNameForAnAddressIsAnHmacAndNotTheAddress()
    {
        var fingerprint = new ApiKeyFingerprint(new byte[32]);
        string name = ApiEndpoints.AddressPartition(fingerprint, IPAddress.Parse("203.0.113.9"));

        Assert.StartsWith("address:", name);
        Assert.DoesNotContain("203.0.113.9", name);
        Assert.Equal(name, ApiEndpoints.AddressPartition(new ApiKeyFingerprint(new byte[32]), IPAddress.Parse("::ffff:203.0.113.9")));
        Assert.NotEqual(name, ApiEndpoints.AddressPartition(fingerprint, IPAddress.Parse("203.0.113.10")));
    }
}
