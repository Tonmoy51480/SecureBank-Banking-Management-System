using SecureBank.Core.Enums;

namespace SecureBank.Core.Constants;

public static class BankingRules
{
    public const decimal MaxSingleTransactionAmount = 10_000_000.00m;
    public const decimal DailyWithdrawalLimit = 200_000.00m;

    public static decimal GetMinimumBalance(AccountType accountType) => accountType switch
    {
        AccountType.Savings => 500.00m,
        AccountType.Current => 1_000.00m,
        AccountType.FixedDeposit => 10_000.00m,
        _ => 500.00m
    };
}
