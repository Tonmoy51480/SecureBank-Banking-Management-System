using SecureBank.Core.Enums;

namespace SecureBank.Core.DTOs;

public class StaffCustomerSummaryDto
{
    public string UserId { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
    public string? City { get; set; }
    public bool KycVerified { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
    public int AccountCount { get; set; }
    public decimal TotalBalance { get; set; }
}

public class StaffAccountSummaryDto
{
    public int AccountId { get; set; }
    public string MaskedAccountNumber { get; set; } = string.Empty;
    public string OwnerUserId { get; set; } = string.Empty;
    public string OwnerName { get; set; } = string.Empty;
    public string OwnerEmail { get; set; } = string.Empty;
    public AccountType AccountType { get; set; }
    public AccountStatus Status { get; set; }
    public decimal Balance { get; set; }
    public string Currency { get; set; } = "BDT";
    public string BranchCode { get; set; } = string.Empty;
    public DateTime OpenedAt { get; set; }
}

public class AdminUserDto
{
    public string UserId { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? PhoneNumber { get; set; }
    public string Role { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public bool KycVerified { get; set; }
    public DateTime CreatedAt { get; set; }
    public int AccountCount { get; set; }
}

public class AdminAnalyticsDto
{
    public int TotalCustomers { get; set; }
    public int TotalEmployees { get; set; }
    public int TotalAccounts { get; set; }
    public int ActiveAccounts { get; set; }
    public int InactiveAccounts { get; set; }
    public decimal TotalDepositVolume { get; set; }
    public decimal TotalWithdrawalVolume { get; set; }
    public decimal TotalTransferVolume { get; set; }
    public int PendingLoanApplications { get; set; }
    public int ActiveLoans { get; set; }

    public IReadOnlyList<string> MonthlyLabels { get; set; } = Array.Empty<string>();
    public IReadOnlyList<decimal> MonthlyDepositTotals { get; set; } = Array.Empty<decimal>();
    public IReadOnlyList<decimal> MonthlyWithdrawalTotals { get; set; } = Array.Empty<decimal>();
    public IReadOnlyList<decimal> MonthlyTransferTotals { get; set; } = Array.Empty<decimal>();
    public IReadOnlyList<int> MonthlyNewAccounts { get; set; } = Array.Empty<int>();
    public Dictionary<string, int> TransactionTypeCounts { get; set; } = new();
    public Dictionary<string, int> LoanStatusCounts { get; set; } = new();
}

public class AdminOperationResultDto
{
    public bool Succeeded { get; set; }
    public string? ErrorMessage { get; set; }

    public static AdminOperationResultDto Ok() => new() { Succeeded = true };
    public static AdminOperationResultDto Fail(string error) => new() { Succeeded = false, ErrorMessage = error };
}
