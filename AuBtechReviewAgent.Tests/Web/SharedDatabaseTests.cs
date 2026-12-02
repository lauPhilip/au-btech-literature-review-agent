using Microsoft.Extensions.Configuration;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Issue #851: the shared MySQL database is optional, checked for SKIP LOCKED, and never shows its connection string.</summary>
public sealed class SharedDatabaseTests
{
    [Theory]
    [InlineData("8.0.36", true)]
    [InlineData("8.4.0-commercial", true)]
    [InlineData("9.1.0", true)]
    [InlineData("10.6.12-MariaDB", true)]
    [InlineData("10.11.6-MariaDB-log", true)]
    [InlineData("5.7.44", false)]
    [InlineData("5.7.44-log", false)]
    [InlineData("10.5.22-MariaDB", false)]
    [InlineData("", false)]
    [InlineData("not a version", false)]
    public void OnlyServersWithSkipLockedAreAccepted(string version, bool accepted)
    {
        Assert.Equal(accepted, SharedDatabase.SupportsSkipLocked(version, out string reason));
        Assert.Equal(accepted, reason.Length == 0);
    }

    [Fact]
    public void AnOldServerIsNamedInTheReasonWithTheVersionItNeeds()
    {
        SharedDatabase.SupportsSkipLocked("5.7.44", out string reason);
        Assert.Contains("MySQL 5.7", reason);
        Assert.Contains("8.0", reason);
    }

    [Fact]
    public void NothingSetMeansNoDatabase()
    {
        var none = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Runs"] = "  " }).Build();
        Assert.Null(SharedDatabase.FromConfiguration(none));
        var set = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Runs"] = "Server=x;Database=y" }).Build();
        Assert.Equal("Server=x;Database=y", SharedDatabase.FromConfiguration(set));
    }

    [Fact]
    public void AFailureIsDescribedWithoutItsMessage()
    {
        var error = new InvalidOperationException("Server=secret-host;Password=hunter2");
        Assert.DoesNotContain("hunter2", SharedDatabase.Describe(error));
        Assert.Equal(nameof(InvalidOperationException), SharedDatabase.Describe(error));
    }

    [Fact]
    public void TheSchemaHasNoColumnForAUserOrAnAddress()
    {
        string all = string.Join(' ', SharedSchema.Statements).ToLowerInvariant();
        foreach (string word in new[] { "email", "e_mail", "address", "ip ", "user", "account", "api_key", "password" })
            Assert.DoesNotContain(word, all);
    }
}
