using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Issue #851: one configured HMAC secret makes every instance count a key or an address alike.</summary>
public sealed class LimitSecretTests
{
    private static string Secret(int bytes, byte fill = 7) => Convert.ToBase64String(Enumerable.Repeat(fill, bytes).ToArray());

    [Fact]
    public void NoSecretMeansNoneAndEachFingerprintInstanceGetsItsOwnRandomOne()
    {
        Assert.Null(LimitSecret.Parse(null));
        Assert.Null(LimitSecret.Parse("  "));
        Assert.NotEqual(new ApiKeyFingerprint().Of("key"), new ApiKeyFingerprint().Of("key"));
        Assert.NotEqual(new ApiKeyFingerprint().OfAddress("1.2.3.4"), new ApiKeyFingerprint().OfAddress("1.2.3.4"));
    }

    [Fact]
    public void ASharedSecretGivesTheSameFingerprintOnEveryInstanceAndADifferentOneForAnotherSecret()
    {
        var secret = LimitSecret.Parse(Secret(32));
        var first = new ApiKeyFingerprint(secret);
        var second = new ApiKeyFingerprint(LimitSecret.Parse(Secret(32)));
        var other = new ApiKeyFingerprint(LimitSecret.Parse(Secret(32, 9)));

        Assert.Equal(first.Of("key"), second.Of("key"));
        Assert.Equal(first.OfAddress("1.2.3.4"), second.OfAddress("1.2.3.4"));
        Assert.NotEqual(first.Of("key"), other.Of("key"));
        Assert.DoesNotContain("1.2.3.4", first.OfAddress("1.2.3.4"));
        Assert.Equal("none", first.Of(""));
    }

    [Theory]
    [InlineData(31)]
    [InlineData(1)]
    public void ATooShortSecretFailsWithAClearMessageThatDoesNotHoldTheSecret(int bytes)
    {
        string text = Secret(bytes);
        var error = Assert.Throws<InvalidOperationException>(() => LimitSecret.Parse(text));
        Assert.Contains("Limits:HmacSecret", error.Message);
        Assert.Contains("at least 32 bytes", error.Message);
        Assert.DoesNotContain(text, error.Message);
    }

    [Fact]
    public void ASecretThatIsNotBase64FailsWithAClearMessage()
    {
        var error = Assert.Throws<InvalidOperationException>(() => LimitSecret.Parse("not base64 !!"));
        Assert.Contains("base64", error.Message);
        Assert.DoesNotContain("not base64 !!", error.Message);
    }

    [Fact]
    public void TheSecretIsReadFromConfiguration()
    {
        string text = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Limits:HmacSecret"] = text }).Build();
        Assert.Equal(48, LimitSecret.FromConfiguration(configuration)!.Length);
        Assert.Null(LimitSecret.FromConfiguration(new ConfigurationBuilder().Build()));
    }
}
