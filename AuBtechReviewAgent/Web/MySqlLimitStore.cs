using MySqlConnector;
using System;
using System.Data;
using System.Globalization;

namespace AuBtechReviewAgent;

/// <summary>
/// The limit counters in the shared MySQL tables limit_events(bucket, at) and limit_counters(bucket, count, window_start).
/// A bucket is an HMAC name; no address, key or account is stored. Each call is one short statement or transaction, so the
/// instances never wait on each other for long.
/// </summary>
public sealed class MySqlLimitStore(SharedDatabase database) : ILimitStore
{
    public int Count(string bucket, DateTime since)
    {
        using var connection = database.Open();
        using var command = Command(connection, "SELECT COUNT(*) FROM limit_events WHERE bucket = @b AND `at` > @since", ("b", bucket), ("since", Utc(since)));
        return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    public DateTime? Oldest(string bucket, DateTime since)
    {
        using var connection = database.Open();
        using var command = Command(connection, "SELECT MIN(`at`) FROM limit_events WHERE bucket = @b AND `at` > @since", ("b", bucket), ("since", Utc(since)));
        return command.ExecuteScalar() is DateTime found ? DateTime.SpecifyKind(found, DateTimeKind.Utc) : null;
    }

    public void Add(string bucket, DateTime at)
    {
        using var connection = database.Open();
        using var command = Command(connection, "INSERT INTO limit_events (bucket, `at`) VALUES (@b, @at)", ("b", bucket), ("at", Utc(at)));
        command.ExecuteNonQuery();
    }

    /// <summary>
    /// Counts the event in one statement, so two instances cannot both take the last place: the new row is inserted only while the
    /// bucket's count is under the limit. The bucket's row in limit_counters is locked first, to make the count and the insert one step.
    /// </summary>
    public bool TryAdd(string bucket, DateTime at, DateTime since, int limit)
    {
        if (limit <= 0) return false;
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction(IsolationLevel.ReadCommitted);
        using (var gate = Command(connection, "INSERT INTO limit_counters (bucket, `count`, window_start) VALUES (@b, 0, @at) ON DUPLICATE KEY UPDATE `count` = `count`", ("b", "gate:" + bucket), ("at", Utc(at))))
        {
            gate.Transaction = transaction;
            gate.ExecuteNonQuery(); // takes the row lock that holds other instances back until commit
        }
        using var insert = Command(connection,
            "INSERT INTO limit_events (bucket, `at`) SELECT @b, @at FROM DUAL WHERE (SELECT COUNT(*) FROM limit_events WHERE bucket = @b AND `at` > @since) < @limit",
            ("b", bucket), ("at", Utc(at)), ("since", Utc(since)), ("limit", limit));
        insert.Transaction = transaction;
        bool added = insert.ExecuteNonQuery() == 1;
        transaction.Commit();
        return added;
    }

    public bool Remove(string bucket, DateTime at)
    {
        using var connection = database.Open();
        using var command = Command(connection, "DELETE FROM limit_events WHERE bucket = @b AND `at` = @at LIMIT 1", ("b", bucket), ("at", Utc(at)));
        return command.ExecuteNonQuery() == 1;
    }

    public int Hit(string bucket, DateTime windowStart)
    {
        using var connection = database.Open();
        using var transaction = connection.BeginTransaction(IsolationLevel.ReadCommitted);
        // Assignments run left to right, so `count` still sees the old window_start when it decides whether to start again at 1.
        using (var upsert = Command(connection,
            "INSERT INTO limit_counters (bucket, `count`, window_start) VALUES (@b, 1, @w) ON DUPLICATE KEY UPDATE `count` = IF(window_start = @w, `count` + 1, 1), window_start = @w",
            ("b", bucket), ("w", Utc(windowStart))))
        {
            upsert.Transaction = transaction;
            upsert.ExecuteNonQuery();
        }
        using var read = Command(connection, "SELECT `count` FROM limit_counters WHERE bucket = @b", ("b", bucket));
        read.Transaction = transaction;
        int count = Convert.ToInt32(read.ExecuteScalar(), CultureInfo.InvariantCulture);
        transaction.Commit();
        return count;
    }

    public void Purge(DateTime before)
    {
        using var connection = database.Open();
        using var events = Command(connection, "DELETE FROM limit_events WHERE `at` <= @before", ("before", Utc(before)));
        events.ExecuteNonQuery();
        using var counters = Command(connection, "DELETE FROM limit_counters WHERE window_start <= @before", ("before", Utc(before)));
        counters.ExecuteNonQuery();
    }

    private static DateTime Utc(DateTime time) => time.Kind == DateTimeKind.Local ? time.ToUniversalTime() : DateTime.SpecifyKind(time, DateTimeKind.Utc);

    private static MySqlCommand Command(MySqlConnection connection, string sql, params (string Name, object Value)[] parameters)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        return command;
    }
}
