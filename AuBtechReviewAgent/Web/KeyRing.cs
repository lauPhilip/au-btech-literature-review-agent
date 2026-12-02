using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography.X509Certificates;
using System.Xml.Linq;

namespace AuBtechReviewAgent;

/// <summary>Where the shared key ring is kept. Holds keys only: no visitor data, no model keys.</summary>
public interface IKeyRingStore
{
    IReadOnlyList<(string Id, string Xml)> GetAll();
    void Add(string id, string xml);
}

/// <summary>The data protection key ring on top of an <see cref="IKeyRingStore"/>, so every instance reads the same keys.</summary>
public sealed class KeyRingXmlRepository(IKeyRingStore store) : IXmlRepository
{
    public IReadOnlyCollection<XElement> GetAllElements() => store.GetAll().Select(row => XElement.Parse(row.Xml)).ToList();

    public void StoreElement(XElement element, string friendlyName) =>
        store.Add(string.IsNullOrWhiteSpace(friendlyName) ? Guid.NewGuid().ToString("N") : friendlyName, element.ToString(SaveOptions.DisableFormatting));
}

/// <summary>
/// The key ring that signs the anti-forgery tokens and protects the circuit state, chosen by configuration (issue #851):
/// nothing set, the framework's own per-machine keys as before; DataProtection:KeyDirectory, files in a shared folder;
/// ConnectionStrings:Runs, the MySQL table data_protection_keys. The folder wins when both are set. Without DataProtection:CertificatePath
/// the keys are stored unencrypted, so the folder or the database must be private to the app.
/// </summary>
public static class KeyRing
{
    public const string ApplicationName = "TraceableAI";

    public static IServiceCollection Add(IServiceCollection services, IConfiguration configuration)
    {
        string? directory = configuration["DataProtection:KeyDirectory"];
        string? connection = SharedDatabase.FromConfiguration(configuration);
        bool folder = !string.IsNullOrWhiteSpace(directory), database = !folder && !string.IsNullOrWhiteSpace(connection);
        if (!folder && !database) return services;

        var builder = services.AddDataProtection().SetApplicationName(ApplicationName);
        if (folder) builder.PersistKeysToFileSystem(Directory.CreateDirectory(directory!));
        else
        {
            services.TryAddSingleton<IKeyRingStore>(sp => new MySqlKeyRingStore(sp.GetRequiredService<SharedDatabase>()));
            SharedDatabase.Register(services, configuration);
            services.AddOptions<KeyManagementOptions>().Configure<IKeyRingStore>((options, store) => options.XmlRepository = new KeyRingXmlRepository(store));
        }

        string? certificatePath = configuration["DataProtection:CertificatePath"];
        if (!string.IsNullOrWhiteSpace(certificatePath))
            builder.ProtectKeysWithCertificate(X509CertificateLoader.LoadPkcs12FromFile(certificatePath, configuration["DataProtection:CertificatePassword"]));
        return services;
    }
}
