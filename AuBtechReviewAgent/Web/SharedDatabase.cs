using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MySqlConnector;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

/// <summary>
/// The one MySQL database that instances share (issue #851), named by ConnectionStrings:Runs in the server's configuration and
/// nowhere else. It holds run data and counters only: no keys, addresses, e-mails or accounts. The connection string is never
/// logged or put into a message; a failure is reported by its error code alone. Nothing set means no database and no change.
/// </summary>
public sealed class SharedDatabase(string connectionString) : IDisposable
{
    public const string Setting = "ConnectionStrings:Runs";

    /// <summary>The oldest version with SELECT ... FOR UPDATE SKIP LOCKED, which the queue claim needs.</summary>
    public static readonly Version MinMySql = new(8, 0);
    public static readonly Version MinMariaDb = new(10, 6);

    private readonly Lazy<MySqlDataSource> _source = new(() => new MySqlDataSource(Normalised(connectionString)));
    private readonly object _gate = new();
    private bool _ready;

    /// <summary>The connection string, or null when none is set (the app then works on one instance, as before).</summary>
    public static string? FromConfiguration(IConfiguration configuration) =>
        string.IsNullOrWhiteSpace(configuration.GetConnectionString("Runs")) ? null : configuration.GetConnectionString("Runs");

    /// <summary>Makes the one shared database available to the app when a connection string is set; does nothing when it is not.</summary>
    public static IServiceCollection Register(IServiceCollection services, IConfiguration configuration)
    {
        if (FromConfiguration(configuration) is { } connection) services.TryAddSingleton(new SharedDatabase(connection));
        return services;
    }

    /// <summary>Counts matched rows, not changed ones, so "did this update find the run" has the same answer whatever the string says.</summary>
    private static string Normalised(string connectionString) =>
        new MySqlConnectionStringBuilder(connectionString) { UseAffectedRows = false }.ConnectionString;

    /// <summary>The time as UTC, cut to whole milliseconds: the columns are DATETIME(3), so a time the app made and the same time read back are equal.</summary>
    public static DateTime Utc(DateTime time)
    {
        var utc = time.Kind == DateTimeKind.Local ? time.ToUniversalTime() : DateTime.SpecifyKind(time, DateTimeKind.Utc);
        return new DateTime(utc.Ticks - utc.Ticks % TimeSpan.TicksPerMillisecond, DateTimeKind.Utc);
    }

    public static MySqlCommand Command(MySqlConnection connection, string sql, params (string Name, object Value)[] parameters)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        return command;
    }

    /// <summary>An open connection, with the tables created on first use.</summary>
    public MySqlConnection Open()
    {
        EnsureSchema();
        return _source.Value.OpenConnection();
    }

    public void Dispose()
    {
        if (_source.IsValueCreated) _source.Value.Dispose();
    }

    private void EnsureSchema()
    {
        if (_ready) return;
        lock (_gate)
        {
            if (_ready) return;
            using var connection = _source.Value.OpenConnection();
            foreach (string statement in SharedSchema.Statements)
            {
                using var command = connection.CreateCommand();
                command.CommandText = statement;
                command.ExecuteNonQuery();
            }
            _ready = true;
        }
    }

    /// <summary>The server's version text (for example "8.0.36" or "10.11.6-MariaDB"), read without creating anything.</summary>
    public string ServerVersion()
    {
        using var connection = _source.Value.OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT VERSION()";
        return Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture) ?? "";
    }

    /// <summary>Whether a server of this version can claim queue rows with SKIP LOCKED: MySQL 8.0 or newer, or MariaDB 10.6 or newer.</summary>
    public static bool SupportsSkipLocked(string versionText, out string reason)
    {
        var match = Regex.Match(versionText ?? "", @"^(\d+)\.(\d+)");
        if (!match.Success)
        {
            reason = "The server did not give a version number the app can read.";
            return false;
        }
        var version = new Version(int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture));
        bool maria = versionText!.Contains("MariaDB", StringComparison.OrdinalIgnoreCase);
        var minimum = maria ? MinMariaDb : MinMySql;
        reason = version >= minimum ? "" : $"The server is {(maria ? "MariaDB" : "MySQL")} {version}; the queue needs {(maria ? "MariaDB" : "MySQL")} {minimum} or newer (SKIP LOCKED).";
        return reason.Length == 0;
    }

    /// <summary>What to log for a failure: the type and the MySQL error number, never the message, which can carry the host.</summary>
    public static string Describe(Exception error) =>
        error is MySqlException mysql ? $"{nameof(MySqlException)} (error {mysql.ErrorCode}, number {mysql.Number})" : error.GetType().Name;
}

/// <summary>The tables, created when missing. Every statement is safe to run again. Types are MySQL's: JSON, DATETIME(3) in UTC.</summary>
public static class SharedSchema
{
    public static readonly IReadOnlyList<string> Statements =
    [
        "CREATE TABLE IF NOT EXISTS data_protection_keys (id VARCHAR(190) NOT NULL PRIMARY KEY, xml MEDIUMTEXT NOT NULL, created DATETIME(3) NOT NULL) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4",
        "CREATE TABLE IF NOT EXISTS limit_events (id BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY, bucket VARCHAR(96) NOT NULL, `at` DATETIME(3) NOT NULL, INDEX ix_limit_events_bucket (bucket, `at`)) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4",
        "CREATE TABLE IF NOT EXISTS runs (id CHAR(32) NOT NULL PRIMARY KEY, instance_id VARCHAR(64) NOT NULL, created DATETIME(3) NOT NULL, heartbeat DATETIME(3) NOT NULL, cancel_reason VARCHAR(400) NULL, INDEX ix_runs_instance (instance_id), INDEX ix_runs_heartbeat (heartbeat)) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4",
        "CREATE TABLE IF NOT EXISTS run_queue (run_id CHAR(32) NOT NULL PRIMARY KEY, seq BIGINT NOT NULL AUTO_INCREMENT, client_hmac VARCHAR(96) NOT NULL, instance_id VARCHAR(64) NOT NULL, enqueued DATETIME(3) NOT NULL, claimed_by VARCHAR(64) NULL, claimed_at DATETIME(3) NULL, UNIQUE KEY uq_run_queue_seq (seq), INDEX ix_run_queue_client (client_hmac), INDEX ix_run_queue_claimed (claimed_by)) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4",
        "CREATE TABLE IF NOT EXISTS limit_counters (bucket VARCHAR(96) NOT NULL PRIMARY KEY, `count` INT NOT NULL, window_start DATETIME(3) NOT NULL) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4",
    ];
}
