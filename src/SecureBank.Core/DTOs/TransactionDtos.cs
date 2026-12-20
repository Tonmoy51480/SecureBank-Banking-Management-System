using System.ComponentModel.DataAnnotations;
using SecureBank.Core.Enums;

namespace SecureBank.Core.DTOs;

public class TransactionRequestDto
{
    public int AccountId { get; set; }
    public int? DestinationAccountId { get; set; }
    public string? DestinationAccountNumber { get; set; }

    [Range(0.01, 10_000_000.00, ErrorMessage = "Amount must be greater than zero.")]
    public decimal Amount { get; set; }

    [MaxLength(250)]
    public string Description { get; set; } = string.Empty;

    [MaxLength(64)]
    public string? IdempotencyKey { get; set; }
}

public class TransactionResultDto
{
    public bool Succeeded { get; set; }
    public string? ErrorCode { get; set; }
    public string? ErrorMessage { get; set; }
    public string? ReferenceNumber { get; set; }
    public decimal Amount { get; set; }
    public decimal BalanceBefore { get; set; }
    public decimal BalanceAfter { get; set; }
    public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;
    public bool IsDuplicateReplay { get; set; }

    public static TransactionResultDto Fail(string errorCode, string errorMessage) => new()
    {
        Succeeded = false,
        ErrorCode = errorCode,
        ErrorMessage = errorMessage
    };

    public static TransactionResultDto Success(
        string referenceNumber,
        decimal amount,
        decimal balanceBefore,
        decimal balanceAfter,
        DateTime timestampUtc,
        bool isDuplicateReplay = false) => new()
    {
        Succeeded = true,
        ReferenceNumber = referenceNumber,
        Amount = amount,
        BalanceBefore = balanceBefore,
        BalanceAfter = balanceAfter,
        TimestampUtc = timestampUtc,
        IsDuplicateReplay = isDuplicateReplay
    };
}

public class AccountBalanceDto
{
    public int AccountId { get; set; }
    public string AccountNumber { get; set; } = string.Empty;
    public AccountType AccountType { get; set; }
    public AccountStatus Status { get; set; }
    public decimal Balance { get; set; }
    public string Currency { get; set; } = "BDT";
    public decimal MinimumBalance { get; set; }
    public decimal DailyWithdrawalLimit { get; set; }
}

public class TransactionHistoryFilterDto
{
    public int? AccountId { get; set; }
    public DateTime? FromDateUtc { get; set; }
    public DateTime? ToDateUtc { get; set; }
    public TransactionType? Type { get; set; }
    public string? ReferenceSearch { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public class TransactionLedgerItemDto
{
    public long Id { get; set; }
    public string ReferenceNumber { get; set; } = string.Empty;
    public int BankAccountId { get; set; }
    public string AccountNumber { get; set; } = string.Empty;
    public string? CounterpartyAccountNumber { get; set; }
    public TransactionType Type { get; set; }
    public TransactionStatus Status { get; set; }
    public decimal Amount { get; set; }
    public decimal BalanceBefore { get; set; }
    public decimal BalanceAfter { get; set; }
    public string Description { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}

public class PagedResultDto<T>
{
    public IReadOnlyList<T> Items { get; set; } = Array.Empty<T>();
    public int TotalCount { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling((double)TotalCount / PageSize);
}
