using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Npgsql;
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

/// <summary>PostgreSQL table data_protection_keys(id, xml, created), created when it is missing. Connects when first used.</summary>
public sealed class NpgsqlKeyRingStore(string connectionString) : IKeyRingStore
{
    private readonly Lazy<NpgsqlDataSource> _source = new(() => NpgsqlDataSource.Create(connectionString));
    private readonly object _gate = new();
    private bool _ready;

    public IReadOnlyList<(string Id, string Xml)> GetAll()
    {
        using var command = Open().CreateCommand("SELECT id, xml FROM data_protection_keys ORDER BY created, id");
        using var reader = command.ExecuteReader();
        var rows = new List<(string, string)>();
        while (reader.Read()) rows.Add((reader.GetString(0), reader.GetString(1)));
        return rows;
    }

    public void Add(string id, string xml)
    {
        using var command = Open().CreateCommand("INSERT INTO data_protection_keys (id, xml, created) VALUES ($1, $2, now()) ON CONFLICT (id) DO NOTHING");
        command.Parameters.AddWithValue(id);
        command.Parameters.AddWithValue(xml);
        command.ExecuteNonQuery();
    }

    private NpgsqlDataSource Open()
    {
        var source = _source.Value;
        lock (_gate)
        {
            if (_ready) return source;
            using var create = source.CreateCommand(
                "CREATE TABLE IF NOT EXISTS data_protection_keys (id text PRIMARY KEY, xml text NOT NULL, created timestamptz NOT NULL DEFAULT now())");
            create.ExecuteNonQuery();
            _ready = true;
        }
        return source;
    }
}

/// <summary>
/// The key ring that signs the anti-forgery tokens and protects the circuit state, chosen by configuration (issue #851):
/// nothing set, the framework's own per-machine keys as before; DataProtection:KeyDirectory, files in a shared folder;
/// ConnectionStrings:Runs, the PostgreSQL table. The folder wins when both are set. Without DataProtection:CertificatePath
/// the keys are stored unencrypted, so the folder or the database must be private to the app.
/// </summary>
public static class KeyRing
{
    public const string ApplicationName = "TraceableAI";

    public static IServiceCollection Add(IServiceCollection services, IConfiguration configuration)
    {
        string? directory = configuration["DataProtection:KeyDirectory"];
        string? connection = configuration.GetConnectionString("Runs");
        bool folder = !string.IsNullOrWhiteSpace(directory), database = !folder && !string.IsNullOrWhiteSpace(connection);
        if (!folder && !database) return services;

        var builder = services.AddDataProtection().SetApplicationName(ApplicationName);
        if (folder) builder.PersistKeysToFileSystem(Directory.CreateDirectory(directory!));
        else
        {
            services.TryAddSingleton<IKeyRingStore>(_ => new NpgsqlKeyRingStore(connection!));
            services.AddOptions<KeyManagementOptions>().Configure<IKeyRingStore>((options, store) => options.XmlRepository = new KeyRingXmlRepository(store));
        }

        string? certificatePath = configuration["DataProtection:CertificatePath"];
        if (!string.IsNullOrWhiteSpace(certificatePath))
            builder.ProtectKeysWithCertificate(X509CertificateLoader.LoadPkcs12FromFile(certificatePath, configuration["DataProtection:CertificatePassword"]));
        return services;
    }
}
