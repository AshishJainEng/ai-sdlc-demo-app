using InvoiceApp.Domain;
using Xunit;

namespace InvoiceApp.Tests;

public class DiscountCalculatorTests
{
    private readonly DiscountCalculator _calculator = new();

    [Theory]
    [InlineData(0, 0.00)]
    [InlineData(9, 0.00)]
    [InlineData(10, 0.05)]
    [InlineData(49, 0.05)]
    [InlineData(50, 0.10)]
    [InlineData(99, 0.10)]
    [InlineData(100, 0.15)]
    [InlineData(250, 0.15)]
    public void QuantityDiscount_UsesExactThresholds(int quantity, decimal expected)
    {
        Assert.Equal(expected, _calculator.QuantityDiscount(quantity));
    }

    [Theory]
    [InlineData(0, 0.00)]
    [InlineData(1, 0.01)]
    [InlineData(5, 0.05)]
    [InlineData(9, 0.09)]
    [InlineData(10, 0.10)]
    [InlineData(20, 0.10)]
    public void LoyaltyDiscount_UsesExactRateAndCap(int yearsAsCustomer, decimal expected)
    {
        Assert.Equal(expected, _calculator.LoyaltyDiscount(yearsAsCustomer));
    }

    [Fact]
    public void CombinedDiscount_WhenNoBaseDiscountAndNoBonus_ReturnsZero()
    {
        Assert.Equal(0.00m, _calculator.CombinedDiscount(0, 0, "Standard"));
    }

    [Fact]
    public void CombinedDiscount_WhenQuantityDiscountOnly_AddsTheQuantityRate()
    {
        Assert.Equal(0.05m, _calculator.CombinedDiscount(10, 0, "Standard"));
        Assert.Equal(0.10m, _calculator.CombinedDiscount(50, 0, "Standard"));
        Assert.Equal(0.15m, _calculator.CombinedDiscount(100, 0, "Standard"));
    }

    [Fact]
    public void CombinedDiscount_WhenLoyaltyDiscountOnly_AddsTheLoyaltyRate()
    {
        Assert.Equal(0.01m, _calculator.CombinedDiscount(0, 1, "Standard"));
        Assert.Equal(0.05m, _calculator.CombinedDiscount(0, 5, "Standard"));
        Assert.Equal(0.10m, _calculator.CombinedDiscount(0, 20, "Standard"));
    }

    [Fact]
    public void CombinedDiscount_WhenQuantityAndLoyaltyDiscountsAreCombined_UsesExactAddition()
    {
        Assert.Equal(0.15m, _calculator.CombinedDiscount(10, 10, "Standard"));
        Assert.Equal(0.20m, _calculator.CombinedDiscount(50, 10, "Standard"));
    }

    [Fact]
    public void CombinedDiscount_WhenCustomerTypeIsNonprofit_AddsFivePercentBonusAfterBaseDiscount()
    {
        Assert.Equal(0.05m, _calculator.CombinedDiscount(0, 0, "Nonprofit"));
        Assert.Equal(0.10m, _calculator.CombinedDiscount(10, 0, "Nonprofit"));
        Assert.Equal(0.15m, _calculator.CombinedDiscount(10, 5, "Nonprofit"));
        Assert.Equal(0.30m, _calculator.CombinedDiscount(100, 10, "Nonprofit"));
    }

    [Fact]
    public void CombinedDiscount_WhenCustomerTypeIsNotNonprofit_IgnoresBonus()
    {
        Assert.Equal(0.10m, _calculator.CombinedDiscount(0, 10, "Commercial"));
        Assert.Equal(0.20m, _calculator.CombinedDiscount(50, 10, "Healthcare"));
    }

    [Theory]
    [InlineData(100.0, 0.0, 100.00)]
    [InlineData(100.0, 0.10, 90.00)]
    [InlineData(100.0, 0.15, 85.00)]
    [InlineData(50.0, 0.50, 25.00)]
    [InlineData(123.45, 0.05, 117.28)]
    [InlineData(123.45, 0.125, 108.02)]
    [InlineData(100.005, 0.10, 90.00)]
    [InlineData(1.00, 0.50, 0.50)]
    [InlineData(2.00, 0.75, 0.50)]
    public void ApplyDiscount_UsesExactArithmeticAndRounding(double amount, double discountRate, double expected)
    {
        Assert.Equal((decimal)expected, _calculator.ApplyDiscount((decimal)amount, (decimal)discountRate));
    }
}
