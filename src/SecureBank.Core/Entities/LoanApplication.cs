using System.ComponentModel.DataAnnotations;
using SecureBank.Core.Enums;

namespace SecureBank.Core.Entities;

public class LoanApplication
{
    public int Id { get; set; }

    [Required, MaxLength(32)]
    public string ApplicationNumber { get; set; } = string.Empty;

    [Required]
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser? User { get; set; }

    public int? DisbursementAccountId { get; set; }
    public BankAccount? DisbursementAccount { get; set; }

    public LoanType LoanType { get; set; } = LoanType.Personal;
    public decimal RequestedAmount { get; set; }
    public decimal? ApprovedAmount { get; set; }
    public decimal OutstandingPrincipal { get; set; }
    public decimal InterestRate { get; set; }
    public int TermMonths { get; set; }
    public decimal MonthlyInstallment { get; set; }
    public decimal MonthlyIncome { get; set; }

    [Required, MaxLength(500)]
    public string Purpose { get; set; } = string.Empty;

    public LoanStatus Status { get; set; } = LoanStatus.Submitted;

    [MaxLength(450)]
    public string? ReviewerId { get; set; }

    [MaxLength(500)]
    public string? ReviewerNotes { get; set; }

    public DateTime SubmittedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReviewedAt { get; set; }
    public DateTime? DisbursedAt { get; set; }

    [Timestamp]
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    public ICollection<LoanInstallment> Installments { get; set; } = new List<LoanInstallment>();
    public ICollection<LoanRepayment> Repayments { get; set; } = new List<LoanRepayment>();
}
