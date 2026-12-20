using SecureBank.Infrastructure.Services;

namespace SecureBank.Tests;

public class EmiCalculatorTests
{
    private readonly EmiCalculatorService _calculator = new();

    [Fact]
    public void Calculate_StandardReducingBalance_ReturnsAccurateEmiAndSchedule()
    {
        // P = 100,000, APR = 12% (r = 1% / month), n = 12 months -> standard EMI = 8,884.88
        var result = _calculator.Calculate(100_000.00m, 12.00m, 12);

        Assert.Equal(8_884.88m, result.MonthlyEmi);
        Assert.Equal(12, result.Schedule.Count);
        Assert.Equal(100_000.00m, result.Schedule.Sum(s => s.PrincipalComponent));
        Assert.Equal(0.00m, result.Schedule[^1].ClosingPrincipal);
        Assert.Equal(result.TotalPayable - 100_000.00m, result.TotalInterest);
    }

    [Fact]
    public void Calculate_ZeroInterestLoan_DividesPrincipalCleanly()
    {
        var result = _calculator.Calculate(10_000.00m, 0.00m, 3);

        Assert.Equal(3_333.33m, result.MonthlyEmi);
        Assert.Equal(0.00m, result.TotalInterest);
        Assert.Equal(10_000.00m, result.TotalPayable);
        Assert.Equal(3_333.34m, result.Schedule[^1].PrincipalComponent);
        Assert.Equal(0.00m, result.Schedule[^1].ClosingPrincipal);
    }

    [Fact]
    public void Calculate_FinalInstallment_AdjustsRoundingToZeroClosingPrincipal()
    {
        var result = _calculator.Calculate(250_000.00m, 9.25m, 36);

        Assert.Equal(36, result.Schedule.Count);
        Assert.Equal(250_000.00m, result.Schedule.Sum(s => s.PrincipalComponent));
        Assert.Equal(0.00m, result.Schedule[^1].ClosingPrincipal);
        Assert.All(result.Schedule, s => Assert.Equal(s.PrincipalComponent + s.InterestComponent, s.TotalInstallment));
    }

    [Theory]
    [InlineData(0, 10, 12)]
    [InlineData(10000, -1, 12)]
    [InlineData(10000, 45, 12)]
    [InlineData(10000, 10, 0)]
    public void Calculate_InvalidInputs_ThrowsArgumentOutOfRange(decimal principal, decimal rate, int term)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => _calculator.Calculate(principal, rate, term));
    }
}
