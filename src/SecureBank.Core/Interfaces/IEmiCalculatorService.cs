using SecureBank.Core.DTOs;

namespace SecureBank.Core.Interfaces;

public interface IEmiCalculatorService
{
    /// <summary>
    /// Computes reducing-balance EMI using a nominal annual interest rate (APR / 12 monthly).
    /// </summary>
    EmiCalculationResultDto Calculate(decimal principal, decimal annualNominalInterestRate, int termMonths);
}
