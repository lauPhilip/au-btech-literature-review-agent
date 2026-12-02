using MySqlConnector;
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;

namespace AuBtechReviewAgent;

/// <summary>
/// The shared line in the MySQL table run_queue. The count of slots in use must be right whichever instance asks, so a claim
/// and an enqueue take one named lock (GET_LOCK) for their few statements: two instances never both see a free slot and take
/// it. The claim itself reads the line with SELECT ... FOR UPDATE SKIP LOCKED (MySQL 8.0 or newer), so a row that another
/// instance is withdrawing at that moment is passed over and never waited for. The client is an HMAC and no address is stored.
/// </summary>
public sealed class MySqlRunQueue(SharedDatabase database) : IRunQueue
{
    private static readonly TimeSpan LockWait = TimeSpan.FromSeconds(10);

    public EnqueueResult TryEnqueue(Guid runId, string clientHmac, string instanceId, DateTime now, int clientAllowed, int maxWaiting)
    {
        using var connection = database.Open();
        using var gate = Lock(connection);
        int mine = Count(connection, "SELECT COUNT(*) FROM run_queue WHERE client_hmac = @c", ("c", clientHmac));
        int waiting = Count(connection, "SELECT COUNT(*) FROM run_queue WHERE claimed_by IS NULL");
        if (Count(connection, "SELECT COUNT(*) FROM run_queue WHERE run_id = @r", ("r", Key(runId))) > 0) return new EnqueueResult(EnqueueOutcome.Admitted, mine, waiting);
        if (mine >= clientAllowed) return new EnqueueResult(EnqueueOutcome.ClientFull, mine, waiting);
        if (waiting >= maxWaiting) return new EnqueueResult(EnqueueOutcome.LineFull, mine, waiting);
        using var insert = SharedDatabase.Command(connection,
            "INSERT INTO run_queue (run_id, client_hmac, instance_id, enqueued) VALUES (@r, @c, @i, @now)",
            ("r", Key(runId)), ("c", clientHmac), ("i", instanceId), ("now", SharedDatabase.Utc(now)));
        insert.ExecuteNonQuery();
        return new EnqueueResult(EnqueueOutcome.Admitted, mine + 1, waiting + 1);
    }

    public Guid? TryClaim(string instanceId, int maxConcurrent, int maxPerClient, DateTime now)
    {
        using var connection = database.Open();
        using var gate = Lock(connection);
        int free = maxConcurrent - Count(connection, "SELECT COUNT(*) FROM run_queue WHERE claimed_by IS NOT NULL");
        if (free <= 0) return null;
        using var transaction = connection.BeginTransaction(IsolationLevel.ReadCommitted);
        string? found = null;
        using (var select = SharedDatabase.Command(connection,
            "SELECT q.run_id, q.instance_id FROM run_queue q WHERE q.claimed_by IS NULL " +
            "AND (SELECT COUNT(*) FROM run_queue c WHERE c.claimed_by IS NOT NULL AND c.client_hmac = q.client_hmac) < @perClient " +
            "ORDER BY q.seq LIMIT @free FOR UPDATE SKIP LOCKED", ("perClient", maxPerClient), ("free", free)))
        {
            select.Transaction = transaction;
            using var reader = select.ExecuteReader();
            while (found == null && reader.Read()) if (reader.GetString(1) == instanceId) found = reader.GetString(0);
        }
        if (found != null)
        {
            using var claim = SharedDatabase.Command(connection,
                "UPDATE run_queue SET claimed_by = @i, claimed_at = @now WHERE run_id = @r AND claimed_by IS NULL",
                ("i", instanceId), ("now", SharedDatabase.Utc(now)), ("r", found));
            claim.Transaction = transaction;
            if (claim.ExecuteNonQuery() != 1) found = null;
        }
        transaction.Commit();
        return found == null ? null : Guid.ParseExact(found, "N");
    }

    public int Position(Guid runId)
    {
        using var connection = database.Open();
        using var seq = SharedDatabase.Command(connection, "SELECT seq FROM run_queue WHERE run_id = @r AND claimed_by IS NULL", ("r", Key(runId)));
        if (seq.ExecuteScalar() is not long at) return 0;
        return Count(connection, "SELECT COUNT(*) FROM run_queue WHERE claimed_by IS NULL AND seq < @s", ("s", at)) + 1;
    }

    public int Waiting()
    {
        using var connection = database.Open();
        return Count(connection, "SELECT COUNT(*) FROM run_queue WHERE claimed_by IS NULL");
    }

    public int Claimed()
    {
        using var connection = database.Open();
        return Count(connection, "SELECT COUNT(*) FROM run_queue WHERE claimed_by IS NOT NULL");
    }

    public IReadOnlyList<Guid> EnqueuedBefore(DateTime enqueuedBefore)
    {
        using var connection = database.Open();
        using var command = SharedDatabase.Command(connection, "SELECT run_id FROM run_queue WHERE enqueued <= @before ORDER BY seq", ("before", SharedDatabase.Utc(enqueuedBefore)));
        using var reader = command.ExecuteReader();
        var ids = new List<Guid>();
        while (reader.Read()) ids.Add(Guid.ParseExact(reader.GetString(0), "N"));
        return ids;
    }

    public bool Remove(Guid runId)
    {
        using var connection = database.Open();
        using var command = SharedDatabase.Command(connection, "DELETE FROM run_queue WHERE run_id = @r", ("r", Key(runId)));
        return command.ExecuteNonQuery() > 0;
    }

    private static int Count(MySqlConnection connection, string sql, params (string Name, object Value)[] parameters)
    {
        using var command = SharedDatabase.Command(connection, sql, parameters);
        return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static string Key(Guid id) => id.ToString("N");

    private static QueueLock Lock(MySqlConnection connection)
    {
        string name = "traceable-run-queue:" + connection.Database;
        using var command = SharedDatabase.Command(connection, "SELECT GET_LOCK(@n, @s)", ("n", name), ("s", (int)LockWait.TotalSeconds));
        if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 1)
            throw new TimeoutException("The run line is busy: its lock was not free in time.");
        return new QueueLock(connection, name);
    }

    private sealed class QueueLock(MySqlConnection connection, string name) : IDisposable
    {
        public void Dispose()
        {
            using var command = SharedDatabase.Command(connection, "SELECT RELEASE_LOCK(@n)", ("n", name));
            command.ExecuteScalar();
        }
    }
}
