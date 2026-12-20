using System.ComponentModel.DataAnnotations;

namespace SecureBank.Core.Entities;

public class LoanRepayment
{
    public long Id { get; set; }

    [Required, MaxLength(40)]
    public string ReferenceNumber { get; set; } = string.Empty;

    [MaxLength(64)]
    public string? IdempotencyKey { get; set; }

    public int LoanApplicationId { get; set; }
    public LoanApplication? LoanApplication { get; set; }

    public long LoanInstallmentId { get; set; }
    public LoanInstallment? LoanInstallment { get; set; }

    public int BankAccountId { get; set; }
    public BankAccount? BankAccount { get; set; }

    public long BankTransactionId { get; set; }

    public decimal PrincipalPaid { get; set; }
    public decimal InterestPaid { get; set; }
    public decimal TotalPaid { get; set; }
    public decimal OutstandingAfter { get; set; }

    [Required, MaxLength(450)]
    public string PaidByUserId { get; set; } = string.Empty;

    public DateTime PaidAtUtc { get; set; } = DateTime.UtcNow;
}
