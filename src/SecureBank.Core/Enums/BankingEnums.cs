namespace SecureBank.Core.Enums;

public enum AccountType
{
    Savings = 1,
    Current = 2,
    FixedDeposit = 3
}

public enum AccountStatus
{
    Pending = 0,
    Active = 1,
    Frozen = 2,
    Closed = 3
}

public enum TransactionType
{
    Deposit = 1,
    Withdrawal = 2,
    TransferOut = 3,
    TransferIn = 4,
    LoanDisbursement = 5,
    LoanRepayment = 6
}

public enum TransactionStatus
{
    Pending = 0,
    Completed = 1,
    Failed = 2,
    Reversed = 3
}

public enum LoanType
{
    Personal = 1,
    Home = 2,
    Auto = 3,
    Business = 4,
    Education = 5
}

public enum LoanStatus
{
    Submitted = 0,
    UnderReview = 1,
    Approved = 2,
    Rejected = 3,
    Disbursed = 4,
    Closed = 5,
    Active = 6,
    Paid = 7,
    Defaulted = 8
}

public enum InstallmentStatus
{
    Pending = 0,
    Paid = 1,
    Overdue = 2
}

public enum NotificationType
{
    Info = 0,
    Success = 1,
    Warning = 2,
    Security = 3
}
