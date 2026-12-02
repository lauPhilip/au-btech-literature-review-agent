namespace AuBtechReviewAgent.Tests;

/// <summary>The in-memory limit store, the fake that stands for MySQL in every other test.</summary>
public sealed class MemoryLimitStoreTests : LimitStoreContract
{
    protected override ILimitStore Create() => new MemoryLimitStore();
}
