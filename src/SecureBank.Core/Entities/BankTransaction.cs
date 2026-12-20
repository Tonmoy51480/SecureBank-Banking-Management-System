using System.ComponentModel.DataAnnotations;
using SecureBank.Core.Enums;

namespace SecureBank.Core.Entities;

public class BankTransaction
{
    public long Id { get; set; }

    [Required, MaxLength(40)]
    public string ReferenceNumber { get; set; } = string.Empty;

    [MaxLength(64)]
    public string? IdempotencyKey { get; set; }

    public int BankAccountId { get; set; }
    public BankAccount? BankAccount { get; set; }

    public int? CounterpartyAccountId { get; set; }

    [MaxLength(24)]
    public string? CounterpartyAccountNumber { get; set; }

    public TransactionType Type { get; set; }
    public TransactionStatus Status { get; set; } = TransactionStatus.Completed;

    public decimal Amount { get; set; }
    public decimal BalanceBefore { get; set; }
    public decimal BalanceAfter { get; set; }

    [MaxLength(250)]
    public string Description { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [MaxLength(450)]
    public string? CreatedByUserId { get; set; }
}
