using System.Linq;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

/// <summary>
/// Switches the embedded review widget on and off. With no origin in Embed:AllowedOrigins its address (/embed/review)
/// answers 404, so a deployment shows nothing of it until its operator lists the sites that may frame it. The widget
/// starts reviews through <see cref="ReviewApi"/> and so needs its services, also when Api:Enabled is off.
/// </summary>
public static class EmbedSetup
{
    public static IServiceCollection AddEmbed(this IServiceCollection services, IConfiguration configuration, bool apiEnabled)
    {
        // Read when first asked for, which Program does at startup, so a bad entry is logged once there.
        services.AddSingleton(sp => EmbedOptions.From(configuration, sp.GetRequiredService<ILoggerFactory>().CreateLogger("Startup")));
        services.AddSingleton<EmbedStarter>();
        if (!apiEnabled && EmbedOptions.From(configuration).Enabled) services.AddReviewApiCore();
        return services;
    }

    /// <summary>
    /// Answers 404, as for any address that does not exist, for the widget's pages while no site is listed. While one is
    /// listed, the widget's responses carry no cookie: the framework adds an antiforgery cookie to every page, but the
    /// widget posts no form (it has none), so nothing would ever check it, and a browser drops it in a frame of another site
    /// anyway (SameSite=Strict). Leaving it out makes that plain.
    /// </summary>
    public static WebApplication UseEmbed(this WebApplication app)
    {
        var options = app.Services.GetRequiredService<EmbedOptions>();
        app.Use((context, next) =>
        {
            if (!options.Enabled && EmbedOptions.IsEmbedPath(context.Request.Path))
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return System.Threading.Tasks.Task.CompletedTask;
            }
            if (EmbedOptions.IsEmbedPath(context.Request.Path))
                context.Response.OnStarting(() => { context.Response.Headers.Remove("Set-Cookie"); return System.Threading.Tasks.Task.CompletedTask; });
            return next(context);
        });
        return app;
    }
}
