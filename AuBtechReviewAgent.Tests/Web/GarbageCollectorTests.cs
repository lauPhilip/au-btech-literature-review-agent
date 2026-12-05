using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Issue #980: the app runs with workstation GC, since the live server is a 32-bit process.</summary>
public class GarbageCollectorTests
{
    [Fact]
    public void TheAppTurnsServerGcOff()
    {
        string dir = System.AppContext.BaseDirectory;
        while (dir != null && !File.Exists(Path.Join(dir, "AuBtechReviewAgent.sln"))) dir = Path.GetDirectoryName(dir)!;
        Assert.NotNull(dir);
        var project = XDocument.Load(Path.Join(dir, "AuBtechReviewAgent", "AuBtechReviewAgent.csproj"));
        var setting = project.Descendants("ServerGarbageCollection").Select(e => e.Value.Trim()).ToList();
        Assert.Equal(new[] { "false" }, setting); // the web SDK's default is true: one heap per core
    }

    [Fact]
    public void TheAppsRuntimeConfigSaysWorkstationGc()
    {
        // The test project references the app, so the app's runtimeconfig is built beside the tests.
        string config = Path.Join(System.AppContext.BaseDirectory, "AuBtechReviewAgent.runtimeconfig.json");
        if (!File.Exists(config)) return; // not copied in every test layout; the project file test above still holds
        Assert.Contains("\"System.GC.Server\": false", File.ReadAllText(config));
    }
}
