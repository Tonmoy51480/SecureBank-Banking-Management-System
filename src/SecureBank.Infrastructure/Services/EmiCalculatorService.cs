using SecureBank.Core.DTOs;
using SecureBank.Core.Interfaces;

namespace SecureBank.Infrastructure.Services;

public class EmiCalculatorService : IEmiCalculatorService
{
    public EmiCalculationResultDto Calculate(decimal principal, decimal annualNominalInterestRate, int termMonths)
    {
        if (principal <= 0m || decimal.Round(principal, 2) != principal)
        {
            throw new ArgumentOutOfRangeException(nameof(principal), "Principal must be a positive monetary amount with at most 2 decimal places.");
        }

        if (annualNominalInterestRate < LoanRules.MinAnnualInterestRate || annualNominalInterestRate > LoanRules.MaxAnnualInterestRate)
        {
            throw new ArgumentOutOfRangeException(nameof(annualNominalInterestRate), $"Annual interest rate must be between {LoanRules.MinAnnualInterestRate}% and {LoanRules.MaxAnnualInterestRate}%.");
        }

        if (termMonths < 1 || termMonths > LoanRules.MaxTermMonths)
        {
            throw new ArgumentOutOfRangeException(nameof(termMonths), $"Repayment term must be between 1 and {LoanRules.MaxTermMonths} months.");
        }

        var schedule = new List<EmiScheduleItemDto>(termMonths);
        decimal baseEmi;

        if (annualNominalInterestRate == 0m)
        {
            baseEmi = decimal.Round(principal / termMonths, 2, MidpointRounding.ToEven);
            var remaining = principal;

            for (var i = 1; i <= termMonths; i++)
            {
                var opening = remaining;
                var principalPart = i == termMonths ? remaining : Math.Min(remaining, baseEmi);
                var closing = opening - principalPart;
                remaining = closing;

                schedule.Add(new EmiScheduleItemDto
                {
                    InstallmentNumber = i,
                    OpeningPrincipal = opening,
                    PrincipalComponent = principalPart,
                    InterestComponent = 0.00m,
                    TotalInstallment = principalPart,
                    ClosingPrincipal = closing
                });
            }
        }
        else
        {
            // Nominal annual rate converted to monthly rate r = APR / 12 / 100
            var r = annualNominalInterestRate / 12m / 100m;
            var factor = PowDecimal(1m + r, termMonths);
            var rawEmi = principal * r * factor / (factor - 1m);
            baseEmi = decimal.Round(rawEmi, 2, MidpointRounding.ToEven);

            var remaining = principal;
            for (var i = 1; i <= termMonths; i++)
            {
                var opening = remaining;
                var interestPart = decimal.Round(opening * r, 2, MidpointRounding.ToEven);
                decimal principalPart;
                decimal installmentTotal;

                if (i == termMonths)
                {
                    // Adjust final installment for rounding differences so closing principal is exactly 0.00.
                    principalPart = opening;
                    installmentTotal = principalPart + interestPart;
                }
                else
                {
                    principalPart = baseEmi - interestPart;
                    if (principalPart > opening)
                    {
                        principalPart = opening;
                    }
                    installmentTotal = principalPart + interestPart;
                }

                var closing = opening - principalPart;
                remaining = closing;

                schedule.Add(new EmiScheduleItemDto
                {
                    InstallmentNumber = i,
                    OpeningPrincipal = opening,
                    PrincipalComponent = principalPart,
                    InterestComponent = interestPart,
                    TotalInstallment = installmentTotal,
                    ClosingPrincipal = closing
                });
            }
        }

        var totalPayable = schedule.Sum(s => s.TotalInstallment);
        var totalInterest = totalPayable - principal;

        return new EmiCalculationResultDto
        {
            Principal = principal,
            AnnualNominalInterestRate = annualNominalInterestRate,
            TermMonths = termMonths,
            MonthlyEmi = baseEmi,
            TotalInterest = totalInterest,
            TotalPayable = totalPayable,
            Schedule = schedule
        };
    }

    private static decimal PowDecimal(decimal baseValue, int exponent)
    {
        var result = 1m;
        var current = baseValue;
        var exp = exponent;

        while (exp > 0)
        {
            if ((exp & 1) == 1)
            {
                result *= current;
            }
            exp >>= 1;
            if (exp > 0)
            {
                current *= current;
            }
        }

        return result;
    }
}
