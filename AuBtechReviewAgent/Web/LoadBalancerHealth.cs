using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

// /health/live and /health/ready for a load balancer (issue #851). Live says the process answers. Ready says this
// instance may be given traffic: it is not stopping, the run folder can be written to and, with ConnectionStrings:Runs
// set, the shared database answers and is MySQL 8.0 or newer. /health keeps its own meaning for uptime monitoring and
// the deploy. No keys, paths or visitor data are in the answers.
//
// ShutdownState turns readiness false as soon as the host begins to stop, so a load balancer sends no new traffic.
// Host:ShutdownTimeoutMinutes is not set by default, so the host stops as before (the framework's 30 seconds, no wait
// for reviews). Behind a load balancer, 150 matches how long the deploy waits for an idle site; with it set
// (ShutdownWait), ShutdownDrain holds the host open until the last review ends or the timeout is reached. StorageProbe
// keeps its answer for 10 seconds, so a public /health/ready, polled often or hammered, writes its probe file at most
// once in that time.
public sealed class ShutdownState
{
    private volatile bool _stopping;
    public bool Stopping => _stopping;
    public void MarkStopping() => _stopping = true;
}

public static class LoadBalancerHealth
{
    public static IServiceCollection Add(IServiceCollection services, IConfiguration configuration)
    {
        int? minutes = configuration.GetValue<int?>("Host:ShutdownTimeoutMinutes");
        services.AddSingleton<ShutdownState>();
        services.AddSingleton<StorageProbe>();
        SharedDatabaseProbe.Add(services, configuration);
        services.AddSingleton(new ShutdownWait(minutes is > 0));
        services.AddHostedService<ShutdownDrain>();
        if (minutes is int wait && wait > 0)
            services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromMinutes(Math.Min(wait, 24 * 60)));
        return services;
    }

    public static void Map(WebApplication app)
    {
        app.MapGet("/health/live", (HttpContext context) => Answer(context, "live", StatusCodes.Status200OK));
        app.MapGet("/health/ready", (HttpContext context) =>
        {
            var services = context.RequestServices;
            if (services.GetRequiredService<ShutdownState>().Stopping) return Answer(context, "stopping", StatusCodes.Status503ServiceUnavailable);
            bool usable = services.GetRequiredService<StorageProbe>().Usable(services.GetRequiredService<PrismaReviewEngine>().WorkspaceRoot);
            if (!usable) return Answer(context, "storage-unusable", StatusCodes.Status503ServiceUnavailable);
            return services.GetService<SharedDatabaseProbe>()?.Problem() is { } database
                ? Answer(context, database, StatusCodes.Status503ServiceUnavailable)
                : Answer(context, "ready", StatusCodes.Status200OK);
        });
    }

    private static IResult Answer(HttpContext context, string status, int code)
    {
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        return Results.Json(new { status }, statusCode: code);
    }

    public static async Task<bool> WaitForRunsAsync(Func<int> activeRuns, TimeSpan poll, CancellationToken token)
    {
        while (activeRuns() > 0)
        {
            try { await Task.Delay(poll, token); }
            catch (OperationCanceledException) { return activeRuns() == 0; }
        }
        return true;
    }
}

public sealed class ShutdownDrain(ShutdownState state, IHostApplicationLifetime lifetime, PrismaReviewEngine engine, MultivocalRunner multivocal, ShutdownWait wait) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        lifetime.ApplicationStopping.Register(state.MarkStopping);
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        state.MarkStopping();
        if (!wait.Enabled) return;
        int Active() => engine.Coordinator.ActiveRunIds.Count + multivocal.ActiveRunCount;
        if (!await LoadBalancerHealth.WaitForRunsAsync(Active, TimeSpan.FromSeconds(1), cancellationToken))
            AppLog.For("Shutdown").LogWarning("The shutdown timeout was reached while {Count} review(s) were still running.", Active());
    }
}

public sealed record ShutdownWait(bool Enabled);

public sealed class StorageProbe(Func<DateTime>? utcNow = null, Func<string, bool>? probe = null)
{
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(10);
    private readonly Func<DateTime> _now = utcNow ?? (() => DateTime.UtcNow);
    private readonly Func<string, bool> _probe = probe ?? (root => SiteHealth.Disk(root).Status != "unhealthy");
    private readonly object _gate = new();
    private DateTime _checked = DateTime.MinValue;
    private bool _usable;

    public bool Usable(string root)
    {
        lock (_gate)
        {
            var now = _now();
            if (now - _checked >= Window)
            {
                _usable = _probe(root);
                _checked = now;
            }
            return _usable;
        }
    }
}
