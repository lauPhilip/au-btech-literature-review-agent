using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>A start counts against its key and its address together, or against neither (issue #856).</summary>
public class StartLimitsTests
{
    private const string GoodKey = "good-KEY-3c1d-key-check-test-do-not-store";

    [Fact]
    public void A_start_refused_for_its_address_does_not_use_up_the_keys_start()
    {
        var limits = new StartLimits(new MemoryLimitStore(), new ApiKeyFingerprint(), perHour: 2);
        Assert.True(limits.TryTake("other-key-1", "198.51.100.7", out _));
        Assert.True(limits.TryTake("other-key-2", "198.51.100.7", out _));

        Assert.False(limits.TryTake(GoodKey, "198.51.100.7", out var wait));
        Assert.True(wait > TimeSpan.Zero);

        // Both of the key's starts are still its own, from another address.
        Assert.True(limits.TryTake(GoodKey, "203.0.113.9", out _));
        Assert.True(limits.TryTake(GoodKey, "203.0.113.10", out _));
        Assert.False(limits.TryTake(GoodKey, "203.0.113.11", out _));
    }

    [Fact]
    public void No_limit_when_the_setting_is_zero()
    {
        var limits = new StartLimits(new MemoryLimitStore(), new ApiKeyFingerprint(), perHour: 0);
        for (int i = 0; i < 50; i++) Assert.True(limits.TryTake(GoodKey, "198.51.100.7", out _));
    }
}
