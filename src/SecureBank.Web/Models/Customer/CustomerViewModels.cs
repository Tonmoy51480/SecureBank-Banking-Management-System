using System.ComponentModel.DataAnnotations;
using SecureBank.Core.DTOs;
using SecureBank.Core.Enums;

namespace SecureBank.Web.Models.Customer;

public class CustomerOverviewViewModel
{
    public string CustomerName { get; set; } = string.Empty;
    public decimal TotalBalance { get; set; }
    public int ActiveAccountCount { get; set; }
    public int UnreadNotificationsCount { get; set; }
    public int ActiveLoanCount { get; set; }
    public decimal TotalOutstandingLoanPrincipal { get; set; }
    public IReadOnlyList<AccountBalanceDto> Accounts { get; set; } = Array.Empty<AccountBalanceDto>();
    public IReadOnlyList<TransactionLedgerItemDto> RecentTransactions { get; set; } = Array.Empty<TransactionLedgerItemDto>();
    public IReadOnlyList<NotificationDto> RecentNotifications { get; set; } = Array.Empty<NotificationDto>();
    public IReadOnlyList<LoanApplicationDto> Loans { get; set; } = Array.Empty<LoanApplicationDto>();
}

public class CustomerAccountViewModel
{
    public int AccountId { get; set; }
    public string MaskedAccountNumber { get; set; } = string.Empty;
    public AccountType AccountType { get; set; }
    public AccountStatus Status { get; set; }
    public decimal Balance { get; set; }
    public decimal AvailableBalance { get; set; }
    public decimal MinimumBalance { get; set; }
    public decimal DailyWithdrawalLimit { get; set; }
    public string Currency { get; set; } = "BDT";
    public string BranchCode { get; set; } = string.Empty;
    public decimal InterestRate { get; set; }
    public DateTime OpenedAt { get; set; }
}

public class CustomerTransferViewModel
{
    [Required(ErrorMessage = "Please select a source account.")]
    [Display(Name = "Source Account")]
    public int AccountId { get; set; }

    [Required(ErrorMessage = "Destination account number is required.")]
    [Display(Name = "Destination Account Number")]
    public string DestinationAccountNumber { get; set; } = string.Empty;

    [Required(ErrorMessage = "Transfer amount is required.")]
    [Range(0.01, 10_000_000.00, ErrorMessage = "Amount must be greater than zero.")]
    public decimal Amount { get; set; }

    [MaxLength(250)]
    public string Description { get; set; } = string.Empty;

    public string IdempotencyKey { get; set; } = Guid.NewGuid().ToString("N");
    public IReadOnlyList<AccountBalanceDto> Accounts { get; set; } = Array.Empty<AccountBalanceDto>();
}

public class CustomerCashOperationViewModel
{
    [Required(ErrorMessage = "Please select an account.")]
    [Display(Name = "Account")]
    public int AccountId { get; set; }

    [Required(ErrorMessage = "Amount is required.")]
    [Range(0.01, 10_000_000.00, ErrorMessage = "Amount must be greater than zero.")]
    public decimal Amount { get; set; }

    [MaxLength(250)]
    public string Description { get; set; } = string.Empty;

    public string IdempotencyKey { get; set; } = Guid.NewGuid().ToString("N");
    public IReadOnlyList<AccountBalanceDto> Accounts { get; set; } = Array.Empty<AccountBalanceDto>();
}

public class CustomerTransactionsViewModel
{
    public TransactionHistoryFilterDto Filter { get; set; } = new();
    public PagedResultDto<TransactionLedgerItemDto> History { get; set; } = new();
    public IReadOnlyList<AccountBalanceDto> Accounts { get; set; } = Array.Empty<AccountBalanceDto>();
}

public class CustomerStatementsViewModel
{
    public StatementRequestDto Request { get; set; } = new();
    public BankStatementDto? Statement { get; set; }
    public IReadOnlyList<AccountBalanceDto> Accounts { get; set; } = Array.Empty<AccountBalanceDto>();
}

public class CustomerNotificationsViewModel
{
    public PagedResultDto<NotificationDto> Notifications { get; set; } = new();
    public int UnreadCount { get; set; }
}

public class CustomerLoansViewModel
{
    public IReadOnlyList<LoanApplicationDto> Applications { get; set; } = Array.Empty<LoanApplicationDto>();
}

public class CustomerApplyLoanViewModel
{
    public LoanApplicationRequestDto Request { get; set; } = new();
    public IReadOnlyList<AccountBalanceDto> Accounts { get; set; } = Array.Empty<AccountBalanceDto>();
}

public class CustomerLoanDetailsViewModel
{
    public LoanSummaryDto Summary { get; set; } = new();
    public IReadOnlyList<AccountBalanceDto> Accounts { get; set; } = Array.Empty<AccountBalanceDto>();
    public string IdempotencyKey { get; set; } = Guid.NewGuid().ToString("N");
}

public class CustomerProfileViewModel
{
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
    public string? NationalId { get; set; }
    public string? Address { get; set; }
    public string? City { get; set; }
    public bool KycVerified { get; set; }
    public DateTime CreatedAt { get; set; }
    public int TotalAccounts { get; set; }
}
