using MySqlConnector;
using System;
using System.Collections.Generic;

namespace AuBtechReviewAgent;

/// <summary>The key ring in the shared MySQL table data_protection_keys(id, xml, created). Holds keys only: no visitor data, no model keys.</summary>
public sealed class MySqlKeyRingStore(SharedDatabase database) : IKeyRingStore
{
    public IReadOnlyList<(string Id, string Xml)> GetAll()
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, xml FROM data_protection_keys ORDER BY created, id";
        using var reader = command.ExecuteReader();
        var rows = new List<(string, string)>();
        while (reader.Read()) rows.Add((reader.GetString(0), reader.GetString(1)));
        return rows;
    }

    public void Add(string id, string xml)
    {
        using var connection = database.Open();
        using var command = connection.CreateCommand();
        // The first instance to write a key wins; a second write of the same id changes nothing.
        command.CommandText = "INSERT INTO data_protection_keys (id, xml, created) VALUES (@id, @xml, @created) ON DUPLICATE KEY UPDATE id = id";
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("xml", xml);
        command.Parameters.AddWithValue("created", DateTime.UtcNow);
        command.ExecuteNonQuery();
    }
}
