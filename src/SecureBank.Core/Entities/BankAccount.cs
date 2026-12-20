using System.ComponentModel.DataAnnotations;
using SecureBank.Core.Enums;

namespace SecureBank.Core.Entities;

public class BankAccount
{
    public int Id { get; set; }

    [Required, MaxLength(24)]
    public string AccountNumber { get; set; } = string.Empty;

    [Required]
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser? User { get; set; }

    public AccountType AccountType { get; set; } = AccountType.Savings;
    public AccountStatus Status { get; set; } = AccountStatus.Active;

    public decimal Balance { get; set; }

    [Required, MaxLength(3)]
    public string Currency { get; set; } = "BDT";

    [MaxLength(16)]
    public string BranchCode { get; set; } = "DHK-001";

    public decimal InterestRate { get; set; } = 3.50m;
    public DateTime OpenedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    [Timestamp]
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    public ICollection<BankTransaction> Transactions { get; set; } = new List<BankTransaction>();
}
