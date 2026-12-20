using System.ComponentModel.DataAnnotations;
using SecureBank.Core.Enums;

namespace SecureBank.Core.DTOs;

public static class LoanRules
{
    public const decimal MinLoanAmount = 5_000.00m;
    public const decimal MaxLoanAmount = 50_000_000.00m;
    public const int MinTermMonths = 3;
    public const int MaxTermMonths = 360;
    public const decimal MinAnnualInterestRate = 0.00m;
    public const decimal MaxAnnualInterestRate = 36.00m;

    public static decimal GetDefaultAnnualRate(LoanType loanType) => loanType switch
    {
        LoanType.Home => 8.50m,
        LoanType.Auto => 9.25m,
        LoanType.Education => 7.00m,
        LoanType.Business => 10.50m,
        LoanType.Personal => 11.50m,
        _ => 11.00m
    };
}

public class EmiCalculationRequestDto
{
    public decimal Principal { get; set; }
    public decimal AnnualNominalInterestRate { get; set; }
    public int TermMonths { get; set; }
}

public class EmiScheduleItemDto
{
    public int InstallmentNumber { get; set; }
    public decimal OpeningPrincipal { get; set; }
    public decimal PrincipalComponent { get; set; }
    public decimal InterestComponent { get; set; }
    public decimal TotalInstallment { get; set; }
    public decimal ClosingPrincipal { get; set; }
}

public class EmiCalculationResultDto
{
    public decimal Principal { get; set; }
    public decimal AnnualNominalInterestRate { get; set; }
    public int TermMonths { get; set; }
    public decimal MonthlyEmi { get; set; }
    public decimal TotalInterest { get; set; }
    public decimal TotalPayable { get; set; }
    public IReadOnlyList<EmiScheduleItemDto> Schedule { get; set; } = Array.Empty<EmiScheduleItemDto>();
}

public class LoanApplicationRequestDto
{
    public int DisbursementAccountId { get; set; }
    public LoanType LoanType { get; set; } = LoanType.Personal;

    [Range(5000, 50_000_000)]
    public decimal RequestedAmount { get; set; }

    [Range(3, 360)]
    public int TermMonths { get; set; }

    [Range(0, 100_000_000)]
    public decimal MonthlyIncome { get; set; }

    [Required, MaxLength(500)]
    public string Purpose { get; set; } = string.Empty;
}

public class LoanDecisionDto
{
    public int LoanApplicationId { get; set; }
    public decimal? ApprovedAmount { get; set; }
    public decimal? AnnualInterestRate { get; set; }
    public int? TermMonths { get; set; }

    [MaxLength(500)]
    public string? ReviewerNotes { get; set; }
}

public class LoanRepaymentRequestDto
{
    public int LoanApplicationId { get; set; }
    public int SourceAccountId { get; set; }
    public long? LoanInstallmentId { get; set; }

    [MaxLength(64)]
    public string? IdempotencyKey { get; set; }
}

public class LoanApplicationDto
{
    public int Id { get; set; }
    public string ApplicationNumber { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string ApplicantName { get; set; } = string.Empty;
    public int? DisbursementAccountId { get; set; }
    public LoanType LoanType { get; set; }
    public decimal RequestedAmount { get; set; }
    public decimal? ApprovedAmount { get; set; }
    public decimal OutstandingPrincipal { get; set; }
    public decimal InterestRate { get; set; }
    public int TermMonths { get; set; }
    public decimal MonthlyInstallment { get; set; }
    public decimal MonthlyIncome { get; set; }
    public string Purpose { get; set; } = string.Empty;
    public LoanStatus Status { get; set; }
    public string? ReviewerNotes { get; set; }
    public DateTime SubmittedAt { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public DateTime? DisbursedAt { get; set; }
}

public class LoanInstallmentDto
{
    public long Id { get; set; }
    public int InstallmentNumber { get; set; }
    public DateTime DueDateUtc { get; set; }
    public decimal OpeningPrincipal { get; set; }
    public decimal PrincipalComponent { get; set; }
    public decimal InterestComponent { get; set; }
    public decimal TotalInstallment { get; set; }
    public decimal ClosingPrincipal { get; set; }
    public InstallmentStatus Status { get; set; }
    public DateTime? PaidAtUtc { get; set; }
}

public class LoanRepaymentDto
{
    public long Id { get; set; }
    public string ReferenceNumber { get; set; } = string.Empty;
    public long LoanInstallmentId { get; set; }
    public int BankAccountId { get; set; }
    public decimal PrincipalPaid { get; set; }
    public decimal InterestPaid { get; set; }
    public decimal TotalPaid { get; set; }
    public decimal OutstandingAfter { get; set; }
    public DateTime PaidAtUtc { get; set; }
}

public class LoanSummaryDto
{
    public LoanApplicationDto Loan { get; set; } = new();
    public IReadOnlyList<LoanInstallmentDto> Installments { get; set; } = Array.Empty<LoanInstallmentDto>();
    public IReadOnlyList<LoanRepaymentDto> Repayments { get; set; } = Array.Empty<LoanRepaymentDto>();
}

public class LoanOperationResultDto
{
    public bool Succeeded { get; set; }
    public string? ErrorCode { get; set; }
    public string? ErrorMessage { get; set; }
    public int? LoanApplicationId { get; set; }
    public string? ReferenceNumber { get; set; }
    public decimal? Amount { get; set; }
    public decimal? OutstandingPrincipal { get; set; }
    public bool IsDuplicateReplay { get; set; }

    public static LoanOperationResultDto Fail(string code, string message) => new()
    {
        Succeeded = false,
        ErrorCode = code,
        ErrorMessage = message
    };

    public static LoanOperationResultDto Success(
        int loanId,
        string? referenceNumber = null,
        decimal? amount = null,
        decimal? outstandingPrincipal = null,
        bool isDuplicateReplay = false) => new()
    {
        Succeeded = true,
        LoanApplicationId = loanId,
        ReferenceNumber = referenceNumber,
        Amount = amount,
        OutstandingPrincipal = outstandingPrincipal,
        IsDuplicateReplay = isDuplicateReplay
    };
}
