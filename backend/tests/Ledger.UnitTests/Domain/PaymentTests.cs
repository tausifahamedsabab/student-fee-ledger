using System.Reflection;
using Ledger.Domain.Common;
using Ledger.Domain.Entities;
using Ledger.Domain.Enums;

namespace Ledger.UnitTests.Domain;

public class PaymentTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset DhakaTime = new(2026, 1, 1, 6, 0, 0, TimeSpan.FromHours(6));

    private static Payment CreatePayment(long amount = 5000L, long receiptNumber = 1L)
        => new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            receiptNumber,
            amount,
            PaymentMethod.Cash,
            Now,
            "cashier-1");

    [Fact]
    public void Payment_Create_StoresLongAmountAndReceiptNumber()
    {
        var payment = CreatePayment(amount: 12345L, receiptNumber: 42L);

        Assert.Equal(12345L, payment.Amount);
        Assert.Equal(42L, payment.ReceiptNumber);
        Assert.IsType<long>(payment.Amount);
        Assert.False(payment.IsReversed);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-100)]
    public void Payment_Create_RejectsNonPositiveAmount(long amount)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CreatePayment(amount: amount));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Payment_Create_RejectsNonPositiveReceiptNumber(long receiptNumber)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CreatePayment(receiptNumber: receiptNumber));
    }

    [Fact]
    public void Payment_Create_RejectsNonUtcPaidAt()
    {
        Assert.Throws<ArgumentException>(() => new Payment(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            receiptNumber: 1L, amount: 100L, PaymentMethod.Cash,
            paidAtUtc: DhakaTime, receivedBy: "cashier-1"));
    }

    [Fact]
    public void Payment_Create_RequiresReceivedBy()
    {
        Assert.Throws<ArgumentException>(() => new Payment(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            receiptNumber: 1L, amount: 100L, PaymentMethod.Cash,
            paidAtUtc: Now, receivedBy: "  "));
    }

    [Fact]
    public void Payment_HasNoPublicSetters_AndNoMutatorMethods()
    {
        // Payments are immutable: every property must lack a public setter,
        // and the type must not expose public instance methods other than
        // constructors/getters inherited from object/Entity.
        var publicSetters = typeof(Payment)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.SetMethod is { IsPublic: true })
            .Select(p => p.Name)
            .ToList();

        Assert.Empty(publicSetters);

        var mutatorNames = typeof(Payment)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName) // exclude property getters
            .Select(m => m.Name)
            .ToList();

        Assert.Empty(mutatorNames);
    }

    [Fact]
    public void PaymentReversal_CreateForPayment_ReversesFullAmountAndMarksPayment()
    {
        var payment = CreatePayment(amount: 7500L);

        var reversal = PaymentReversal.CreateForPayment(payment, "Wrong amount entered", "manager-1", Now.AddHours(1));

        Assert.Equal(payment.Id, reversal.PaymentId);
        Assert.Equal(7500L, reversal.Amount);
        Assert.Equal("Wrong amount entered", reversal.Reason);
        Assert.True(payment.IsReversed);
        Assert.Same(reversal, payment.Reversal);
    }

    [Fact]
    public void PaymentReversal_CreateForPayment_RejectsSecondReversal()
    {
        var payment = CreatePayment();
        PaymentReversal.CreateForPayment(payment, "First", "manager-1", Now);

        Assert.Throws<DomainException>(
            () => PaymentReversal.CreateForPayment(payment, "Second", "manager-1", Now.AddHours(1)));
    }

    [Fact]
    public void PaymentReversal_Create_RequiresReasonAndPositiveAmount()
    {
        var paymentId = Guid.NewGuid();

        Assert.Throws<ArgumentException>(() => new PaymentReversal(
            Guid.NewGuid(), paymentId, 100L, "  ", "manager-1", Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PaymentReversal(
            Guid.NewGuid(), paymentId, 0L, "reason", "manager-1", Now));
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
