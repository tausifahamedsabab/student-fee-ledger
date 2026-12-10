using System.Reflection;
using Ledger.Domain.Common;
using Ledger.Domain.Entities;

namespace Ledger.UnitTests.Domain;

public class PaymentTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset DhakaTime = new(2026, 1, 1, 6, 0, 0, TimeSpan.FromHours(6));

    private static Payment CreatePayment(long amount = 5000L, string? receiptNo = null, string? idempotencyKey = null)
        => new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            receiptNo ?? "1230000001",
            amount,
            Now,
            idempotencyKey ?? Guid.NewGuid().ToString());

    [Fact]
    public void Payment_Create_StoresLongAmountAndReceiptNo()
    {
        var payment = CreatePayment(amount: 12345L);

        Assert.Equal(12345L, payment.Amount);
        Assert.Equal("1230000001", payment.ReceiptNo);
        Assert.IsType<long>(payment.Amount);
        Assert.False(payment.IsReversed);
        Assert.False(string.IsNullOrWhiteSpace(payment.IdempotencyKey));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-100)]
    public void Payment_Create_RejectsNonPositiveAmount(long amount)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CreatePayment(amount: amount));
    }

    [Theory]
    [InlineData("")]
    [InlineData("DHK1")]
    [InlineData("12300000001")] // 11 chars
    public void Payment_Create_RequiresExactlyTenCharacterReceiptNo(string receiptNo)
    {
        Assert.Throws<ArgumentException>(() => CreatePayment(receiptNo: receiptNo));
    }

    [Fact]
    public void Payment_FormatReceiptNo_CombinesBranchCodeAndSequence()
    {
        Assert.Equal("1230000041", Payment.FormatReceiptNo("123", 41L));
        Assert.Equal("9999999999", Payment.FormatReceiptNo("999", 9_999_999L));
        Assert.Throws<ArgumentException>(() => Payment.FormatReceiptNo("12A", 1L));
        Assert.Throws<DomainException>(() => Payment.FormatReceiptNo("123", 0L));
        Assert.Throws<DomainException>(() => Payment.FormatReceiptNo("123", 10_000_000L));
    }

    [Fact]
    public void Payment_Create_RejectsNonUtcReceivedAt()
    {
        Assert.Throws<ArgumentException>(() => new Payment(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "1230000001", 100L, DhakaTime, Guid.NewGuid().ToString()));
    }

    [Fact]
    public void Payment_Create_RequiresIdempotencyKey()
    {
        Assert.Throws<ArgumentException>(() => CreatePayment(idempotencyKey: "  "));
        Assert.Throws<ArgumentException>(() => new Payment(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "1230000001", 100L, Now, null!));
    }

    [Fact]
    public void Payment_HasNoPublicSetters_AndNoMutatorMethods()
    {
        var publicSetters = typeof(Payment)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.SetMethod is { IsPublic: true })
            .Select(p => p.Name)
            .ToList();

        Assert.Empty(publicSetters);

        var mutatorNames = typeof(Payment)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName)
            .Select(m => m.Name)
            .ToList();

        Assert.Empty(mutatorNames);
    }

    [Fact]
    public void PaymentReversal_CreateForPayment_MarksPaymentReversed()
    {
        var payment = CreatePayment(amount: 7500L);
        var key = Guid.NewGuid().ToString();

        var reversal = PaymentReversal.CreateForPayment(payment, "Wrong amount entered", key, Now.AddHours(1));

        Assert.Equal(payment.Id, reversal.PaymentId);
        Assert.Equal(key, reversal.IdempotencyKey);
        Assert.Equal("Wrong amount entered", reversal.Reason);
        Assert.True(payment.IsReversed);
        Assert.Same(reversal, payment.Reversal);
        Assert.Same(payment, reversal.Payment);
    }

    [Fact]
    public void PaymentReversal_CreateForPayment_RejectsSecondReversal()
    {
        var payment = CreatePayment();
        PaymentReversal.CreateForPayment(payment, "First", Guid.NewGuid().ToString(), Now);

        Assert.Throws<PaymentAlreadyReversedException>(
            () => PaymentReversal.CreateForPayment(payment, "Second", Guid.NewGuid().ToString(), Now.AddHours(1)));
    }

    [Fact]
    public void PaymentReversal_Create_RequiresReasonAndIdempotencyKey()
    {
        var paymentId = Guid.NewGuid();

        Assert.Throws<ArgumentException>(() => new PaymentReversal(
            Guid.NewGuid(), paymentId, "  ", Guid.NewGuid().ToString(), Now));
        Assert.Throws<ArgumentException>(() => new PaymentReversal(
            Guid.NewGuid(), paymentId, "reason", " ", Now));
    }

    [Fact]
    public void PaymentReversal_HasNoPublicSetters()
    {
        var publicSetters = typeof(PaymentReversal)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.SetMethod is { IsPublic: true })
            .Select(p => p.Name)
            .ToList();

        Assert.Empty(publicSetters);
    }
}
