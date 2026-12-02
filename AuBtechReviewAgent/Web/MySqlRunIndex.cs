using MySqlConnector;
using System;
using System.Collections.Generic;

namespace AuBtechReviewAgent;

/// <summary>The run index in the shared MySQL table runs(id, instance_id, created, heartbeat, cancel_reason). No person's data is in it.</summary>
public sealed class MySqlRunIndex(SharedDatabase database) : IRunIndex
{
    private const string Columns = "id, instance_id, created, heartbeat, cancel_reason";

    public void Upsert(Guid id, string instanceId, DateTime now)
    {
        using var connection = database.Open();
        using var command = SharedDatabase.Command(connection,
            "INSERT INTO runs (id, instance_id, created, heartbeat) VALUES (@id, @i, @now, @now) ON DUPLICATE KEY UPDATE instance_id = @i, heartbeat = @now",
            ("id", Key(id)), ("i", instanceId), ("now", SharedDatabase.Utc(now)));
        command.ExecuteNonQuery();
    }

    public RunRecord? Get(Guid id)
    {
        using var connection = database.Open();
        using var command = SharedDatabase.Command(connection, $"SELECT {Columns} FROM runs WHERE id = @id", ("id", Key(id)));
        using var reader = command.ExecuteReader();
        return reader.Read() ? Read(reader) : null;
    }

    public bool Remove(Guid id)
    {
        using var connection = database.Open();
        using var command = SharedDatabase.Command(connection, "DELETE FROM runs WHERE id = @id", ("id", Key(id)));
        return command.ExecuteNonQuery() > 0;
    }

    public int Beat(string instanceId, DateTime now)
    {
        using var connection = database.Open();
        using var command = SharedDatabase.Command(connection, "UPDATE runs SET heartbeat = @now WHERE instance_id = @i", ("now", SharedDatabase.Utc(now)), ("i", instanceId));
        return command.ExecuteNonQuery();
    }

    public bool RequestCancel(Guid id, string reason)
    {
        using var connection = database.Open();
        using var command = SharedDatabase.Command(connection, "UPDATE runs SET cancel_reason = @r WHERE id = @id", ("r", reason), ("id", Key(id)));
        return command.ExecuteNonQuery() > 0;
    }

    public IReadOnlyList<RunRecord> RunsOf(string instanceId) => Query($"SELECT {Columns} FROM runs WHERE instance_id = @i", ("i", instanceId));

    public IReadOnlyList<RunRecord> CancelRequests(string instanceId) =>
        Query($"SELECT {Columns} FROM runs WHERE instance_id = @i AND cancel_reason IS NOT NULL", ("i", instanceId));

    public IReadOnlyList<Guid> AliveElsewhere(string instanceId, DateTime heartbeatAfter)
    {
        var ids = new List<Guid>();
        foreach (var row in Query($"SELECT {Columns} FROM runs WHERE instance_id <> @i AND heartbeat > @after", ("i", instanceId), ("after", SharedDatabase.Utc(heartbeatAfter)))) ids.Add(row.Id);
        return ids;
    }

    public IReadOnlyList<RunRecord> Stale(DateTime heartbeatBefore) =>
        Query($"SELECT {Columns} FROM runs WHERE heartbeat <= @before", ("before", SharedDatabase.Utc(heartbeatBefore)));

    public bool TryTakeOver(Guid id, string instanceId, DateTime heartbeatBefore, DateTime now)
    {
        using var connection = database.Open();
        using var command = SharedDatabase.Command(connection,
            "UPDATE runs SET instance_id = @i, heartbeat = @now WHERE id = @id AND heartbeat <= @before",
            ("i", instanceId), ("now", SharedDatabase.Utc(now)), ("id", Key(id)), ("before", SharedDatabase.Utc(heartbeatBefore)));
        return command.ExecuteNonQuery() == 1;
    }

    private List<RunRecord> Query(string sql, params (string Name, object Value)[] parameters)
    {
        using var connection = database.Open();
        using var command = SharedDatabase.Command(connection, sql, parameters);
        using var reader = command.ExecuteReader();
        var rows = new List<RunRecord>();
        while (reader.Read()) rows.Add(Read(reader));
        return rows;
    }

    private static RunRecord Read(MySqlDataReader reader) => new(
        Guid.ParseExact(reader.GetString(0), "N"), reader.GetString(1),
        DateTime.SpecifyKind(reader.GetDateTime(2), DateTimeKind.Utc), DateTime.SpecifyKind(reader.GetDateTime(3), DateTimeKind.Utc),
        reader.IsDBNull(4) ? null : reader.GetString(4));

    private static string Key(Guid id) => id.ToString("N");
}
