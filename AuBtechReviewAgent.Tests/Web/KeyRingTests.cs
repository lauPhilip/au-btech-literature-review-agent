using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Issue #851: instances that share a key ring read each other's protected values.</summary>
public sealed class KeyRingTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "key-ring-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => TestFolders.TryDelete(_root);

    private sealed class MemoryKeyRingStore : IKeyRingStore
    {
        private readonly List<(string Id, string Xml)> _rows = new();
        public int Count { get { lock (_rows) return _rows.Count; } }
        public IReadOnlyList<(string Id, string Xml)> GetAll() { lock (_rows) return _rows.ToList(); }
        public void Add(string id, string xml) { lock (_rows) if (_rows.All(r => r.Id != id)) _rows.Add((id, xml)); }
    }

    private static ServiceProvider Instance(Dictionary<string, string?> settings, IKeyRingStore? store = null)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection().AddLogging();
        KeyRing.Add(services, configuration);
        if (store != null) services.AddSingleton(store); // replaces the MySQL store, which is then never reached
        return services.BuildServiceProvider();
    }

    private static string Protect(ServiceProvider instance, string text) =>
        instance.GetRequiredService<IDataProtectionProvider>().CreateProtector("test").Protect(text);

    private static string Unprotect(ServiceProvider instance, string token) =>
        instance.GetRequiredService<IDataProtectionProvider>().CreateProtector("test").Unprotect(token);

    [Theory, MemberData(nameof(LimitStoreTests.Stores), MemberType = typeof(LimitStoreTests))]
    public void ATokenFromOneInstanceIsReadByAnotherThatSharesTheDatabaseStore(string kind)
    {
        // "memory": a fake store stands in and the string is never used. "mysql": the real table, where CI gives a database.
        bool real = kind == "mysql";
        var store = real ? null : new MemoryKeyRingStore();
        var settings = new Dictionary<string, string?> { ["ConnectionStrings:Runs"] = real ? TestDatabase.ConnectionString : "Server=never-connected;Database=none" };
        using var first = Instance(settings, store);
        using var second = Instance(settings, store);

        string token = Protect(first, "state of a circuit");

        Assert.Equal("state of a circuit", Unprotect(second, token));
        Assert.True(real || store!.Count >= 1);
    }

    [Fact]
    public void ADatabaseStringAloneAddsTheSharedDatabaseToTheApp()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Runs"] = "Server=never-connected;Database=none" }).Build();
        var services = new ServiceCollection().AddLogging();
        KeyRing.Add(services, configuration);
        using var provider = services.BuildServiceProvider();
        Assert.NotNull(provider.GetService<SharedDatabase>());
        Assert.IsType<MySqlKeyRingStore>(provider.GetRequiredService<IKeyRingStore>());
    }

    [Fact]
    public void ATokenFromOneInstanceIsReadByAnotherThatSharesTheKeyFolder()
    {
        var settings = new Dictionary<string, string?> { ["DataProtection:KeyDirectory"] = Path.Join(_root, "keys") };
        using var first = Instance(settings);
        using var second = Instance(settings);

        Assert.Equal("shared", Unprotect(second, Protect(first, "shared")));
        Assert.NotEmpty(Directory.GetFiles(Path.Join(_root, "keys"), "*.xml"));
    }

    [Fact]
    public void WithNothingSetEveryInstanceKeepsItsOwnKeys()
    {
        var settings = new Dictionary<string, string?> { ["DataProtection:KeyDirectory"] = "" };
        using var first = Instance(settings);
        using var second = Instance(settings);
        // Both instances run in one process with one default key folder, so only the registrations are compared.
        Assert.Null(first.GetService<IKeyRingStore>());
        Assert.Null(second.GetService<IKeyRingStore>());
    }

    [Fact]
    public void KeysAreEncryptedWithTheCertificateWhenOneIsGiven()
    {
        Directory.CreateDirectory(_root);
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=traceable-test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
        string path = Path.Join(_root, "keys.pfx");
        File.WriteAllBytes(path, certificate.Export(X509ContentType.Pfx, "pw-for-the-test"));

        var store = new MemoryKeyRingStore();
        var settings = new Dictionary<string, string?>
        {
            ["ConnectionStrings:Runs"] = "Server=never-connected;Database=none",
            ["DataProtection:CertificatePath"] = path,
            ["DataProtection:CertificatePassword"] = "pw-for-the-test",
        };
        using var first = Instance(settings, store);
        using var second = Instance(settings, store);

        Assert.Equal("sealed", Unprotect(second, Protect(first, "sealed")));
        Assert.All(store.GetAll(), row => { Assert.Contains("EncryptedXmlDecryptor", row.Xml); Assert.DoesNotContain("<masterKey", row.Xml); });
    }
}
