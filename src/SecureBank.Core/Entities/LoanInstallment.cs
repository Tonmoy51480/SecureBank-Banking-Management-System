using System.ComponentModel.DataAnnotations;
using SecureBank.Core.Enums;

namespace SecureBank.Core.Entities;

public class LoanInstallment
{
    public long Id { get; set; }

    public int LoanApplicationId { get; set; }
    public LoanApplication? LoanApplication { get; set; }

    public int InstallmentNumber { get; set; }
    public DateTime DueDateUtc { get; set; }

    public decimal OpeningPrincipal { get; set; }
    public decimal PrincipalComponent { get; set; }
    public decimal InterestComponent { get; set; }
    public decimal TotalInstallment { get; set; }
    public decimal ClosingPrincipal { get; set; }

    public InstallmentStatus Status { get; set; } = InstallmentStatus.Pending;
    public DateTime? PaidAtUtc { get; set; }

    [Timestamp]
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();
}
