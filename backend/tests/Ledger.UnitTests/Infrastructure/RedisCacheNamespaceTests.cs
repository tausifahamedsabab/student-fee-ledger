using Ledger.Infrastructure.Caching;

namespace Ledger.UnitTests.Infrastructure;

public class RedisCacheNamespaceTests
{
    [Fact]
    public void Resolve_ExplicitNamespaceWins_AndIsSanitized()
    {
        Assert.Equal("Integration-Tests:",
            RedisCacheService.ResolveNamespacePrefix(" Integration Tests ", "Host=x;Database=anything"));
    }

    [Fact]
    public void Resolve_DerivedPrefix_IsDeterministicAndDatabaseSpecific()
    {
        var a1 = RedisCacheService.ResolveNamespacePrefix(null, "Host=localhost;Database=ledger;Username=ledger");
        var a2 = RedisCacheService.ResolveNamespacePrefix(null, "host=localhost;database=LEDGER;username=ledger");
        var b = RedisCacheService.ResolveNamespacePrefix(null, "Host=localhost;Database=student_fee_ledger_test;Username=ledger");

        Assert.Equal(a1, a2);
        Assert.NotEqual(a1, b);
        Assert.StartsWith("db", a1);
        Assert.EndsWith(":", a1);
        Assert.Equal(11, a1.Length);
    }

    [Fact]
    public void Resolve_NoConfiguration_FallsBackToDefault()
    {
        Assert.Equal("default:", RedisCacheService.ResolveNamespacePrefix(null, null));
        Assert.Equal("default:", RedisCacheService.ResolveNamespacePrefix("", "  "));
    }
}