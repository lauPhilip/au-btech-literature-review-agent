using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

// Whether this instance can use the shared database: it answers, and it is new enough for SKIP LOCKED. Readiness
// answers with the probe's status word, or is ready when the database is usable, and one clear line says why it is not.
// The answer is kept for 10 seconds, so a probe polled often, or called by anyone, reaches the database at most once in
// that time. The log line is written when the state changes, never on every probe. The probe and a first check at
// start, in the background so a version that is too old shows in the log at once, are registered
// (SharedDatabaseStartCheck) only when ConnectionStrings:Runs is set; nothing set, nothing added.
public sealed class SharedDatabaseProbe(Func<string> serverVersion, Func<DateTime>? utcNow = null)
{
    public const string Unreachable = "database-unreachable";
    public const string TooOld = "database-version";

    private readonly Func<DateTime> _now = utcNow ?? (() => DateTime.UtcNow);
    private readonly object _gate = new();
    private DateTime _checked = DateTime.MinValue;
    private string? _problem;
    private bool _known;

    public string? Problem()
    {
        lock (_gate)
        {
            var now = _now();
            if (_known && now - _checked < StorageProbe.Window) return _problem;
            string? problem;
            string detail = "";
            try
            {
                string version = serverVersion();
                problem = SharedDatabase.SupportsSkipLocked(version, out detail) ? null : TooOld;
            }
            catch (Exception error)
            {
                problem = Unreachable;
                detail = "The shared database did not answer (" + SharedDatabase.Describe(error) + ").";
            }
            if (!_known || problem != _problem) Report(problem, detail);
            (_problem, _known, _checked) = (problem, true, now);
            return problem;
        }
    }

    private static void Report(string? problem, string detail)
    {
        var log = AppLog.For("SharedDatabase");
        if (problem == null) log.LogInformation("The shared database is ready.");
        else log.LogError("This instance is not ready: {Detail} Readiness stays false until it is fixed.", detail);
    }

    public static IServiceCollection Add(IServiceCollection services, IConfiguration configuration)
    {
        if (SharedDatabase.FromConfiguration(configuration) == null) return services;
        SharedDatabase.Register(services, configuration);
        services.AddSingleton(sp => new SharedDatabaseProbe(sp.GetRequiredService<SharedDatabase>().ServerVersion));
        services.AddHostedService<SharedDatabaseStartCheck>();
        return services;
    }
}

public sealed class SharedDatabaseStartCheck(SharedDatabaseProbe probe) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _ = Task.Run(() => probe.Problem(), CancellationToken.None);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
