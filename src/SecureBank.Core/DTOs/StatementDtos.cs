using SecureBank.Core.Enums;

namespace SecureBank.Core.DTOs;

public class StatementRequestDto
{
    public int AccountId { get; set; }
    public DateTime? StartDateUtc { get; set; }
    public DateTime? EndDateUtc { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 50;
}

public class BankStatementDto
{
    public int AccountId { get; set; }
    public string MaskedAccountNumber { get; set; } = string.Empty;
    public string AccountHolderName { get; set; } = string.Empty;
    public AccountType AccountType { get; set; }
    public string Currency { get; set; } = "BDT";
    public DateTime StartDateUtc { get; set; }
    public DateTime EndDateUtc { get; set; }
    public decimal OpeningBalance { get; set; }
    public decimal ClosingBalance { get; set; }
    public decimal TotalDeposits { get; set; }
    public decimal TotalWithdrawals { get; set; }
    public PagedResultDto<TransactionLedgerItemDto> Transactions { get; set; } = new();
}
