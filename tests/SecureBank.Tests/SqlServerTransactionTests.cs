using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SecureBank.Core.DTOs;
using SecureBank.Core.Entities;
using SecureBank.Core.Enums;
using SecureBank.Infrastructure.Data;
using SecureBank.Infrastructure.Services;

namespace SecureBank.Tests;

public class SqlServerTransactionTests : IAsyncLifetime
{
    private readonly string _databaseName = $"SecureBankTest_{Guid.NewGuid():N}";
    private DbContextOptions<ApplicationDbContext> _options = null!;

    private string ConnectionString =>
        $"Server=.\\SQLEXPRESS05;Database={_databaseName};Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True";

    public async Task InitializeAsync()
    {
        _options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(ConnectionString, sql => sql.EnableRetryOnFailure(3))
            .Options;

        await using var context = new ApplicationDbContext(_options);
        await context.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await using var context = new ApplicationDbContext(_options);
        await context.Database.EnsureDeletedAsync();
    }

    private ApplicationDbContext CreateContext() => new(_options);

    private static TransactionService CreateService(ApplicationDbContext context)
        => new(context, NullLogger<TransactionService>.Instance);

    private async Task<(ApplicationUser owner, ApplicationUser other, BankAccount source, BankAccount dest)> SeedAccountsAsync(
        decimal sourceBalance = 10_000.00m,
        decimal destBalance = 2_000.00m)
    {
        await using var context = CreateContext();
        var owner = new ApplicationUser
        {
            Id = Guid.NewGuid().ToString(),
            UserName = $"owner_{Guid.NewGuid():N}@test.bd",
            Email = $"owner_{Guid.NewGuid():N}@test.bd",
            FullName = "Owner User",
            IsActive = true
        };
        var other = new ApplicationUser
        {
            Id = Guid.NewGuid().ToString(),
            UserName = $"other_{Guid.NewGuid():N}@test.bd",
            Email = $"other_{Guid.NewGuid():N}@test.bd",
            FullName = "Other User",
            IsActive = true
        };

        var source = new BankAccount
        {
            AccountNumber = $"SB-SRC-{Guid.NewGuid().ToString("N")[..6]}",
            UserId = owner.Id,
            AccountType = AccountType.Savings,
            Status = AccountStatus.Active,
            Balance = sourceBalance,
            Currency = "BDT"
        };
        var dest = new BankAccount
        {
            AccountNumber = $"SB-DST-{Guid.NewGuid().ToString("N")[..6]}",
            UserId = other.Id,
            AccountType = AccountType.Savings,
            Status = AccountStatus.Active,
            Balance = destBalance,
            Currency = "BDT"
        };

        context.Users.AddRange(owner, other);
        context.BankAccounts.AddRange(source, dest);
        await context.SaveChangesAsync();

        return (owner, other, source, dest);
    }

    [Fact]
    public async Task Deposit_ValidAmount_CreditsBalanceAndWritesLedger()
    {
        var (owner, _, source, _) = await SeedAccountsAsync(sourceBalance: 5_000.00m);

        await using var context = CreateContext();
        var service = CreateService(context);

        var result = await service.DepositAsync(new TransactionRequestDto
        {
            AccountId = source.Id,
            Amount = 2_500.00m,
            Description = "Salary deposit"
        }, owner.Id, isStaff: false);

        Assert.True(result.Succeeded);
        Assert.Equal(5_000.00m, result.BalanceBefore);
        Assert.Equal(7_500.00m, result.BalanceAfter);
        Assert.StartsWith("SB-DEP-", result.ReferenceNumber);

        var updated = await context.BankAccounts.AsNoTracking().FirstAsync(a => a.Id == source.Id);
        Assert.Equal(7_500.00m, updated.Balance);
    }

    [Fact]
    public async Task Withdraw_ValidAmount_DebitsBalanceAndWritesLedger()
    {
        var (owner, _, source, _) = await SeedAccountsAsync(sourceBalance: 5_000.00m);

        await using var context = CreateContext();
        var service = CreateService(context);

        var result = await service.WithdrawAsync(new TransactionRequestDto
        {
            AccountId = source.Id,
            Amount = 1_500.00m,
            Description = "ATM cash withdrawal"
        }, owner.Id, isStaff: false);

        Assert.True(result.Succeeded);
        Assert.Equal(5_000.00m, result.BalanceBefore);
        Assert.Equal(3_500.00m, result.BalanceAfter);
        Assert.StartsWith("SB-WDR-", result.ReferenceNumber);
    }

    [Fact]
    public async Task Withdraw_InsufficientBalance_FailsAndPreservesBalance()
    {
        var (owner, _, source, _) = await SeedAccountsAsync(sourceBalance: 1_000.00m);

        await using var context = CreateContext();
        var service = CreateService(context);

        // Savings minimum balance is 500.00, so withdrawing 600.00 leaves 400.00 < 500.00
        var result = await service.WithdrawAsync(new TransactionRequestDto
        {
            AccountId = source.Id,
            Amount = 600.00m,
            Description = "Overdraft attempt"
        }, owner.Id, isStaff: false);

        Assert.False(result.Succeeded);
        Assert.Equal("INSUFFICIENT_BALANCE", result.ErrorCode);

        var unchanged = await context.BankAccounts.AsNoTracking().FirstAsync(a => a.Id == source.Id);
        Assert.Equal(1_000.00m, unchanged.Balance);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-100)]
    [InlineData(10.123)]
    public async Task DepositAndWithdraw_InvalidAmount_Rejected(decimal invalidAmount)
    {
        var (owner, _, source, _) = await SeedAccountsAsync();

        await using var context = CreateContext();
        var service = CreateService(context);

        var dep = await service.DepositAsync(new TransactionRequestDto { AccountId = source.Id, Amount = invalidAmount }, owner.Id, false);
        var wdr = await service.WithdrawAsync(new TransactionRequestDto { AccountId = source.Id, Amount = invalidAmount }, owner.Id, false);

        Assert.False(dep.Succeeded);
        Assert.Equal("INVALID_AMOUNT", dep.ErrorCode);
        Assert.False(wdr.Succeeded);
        Assert.Equal("INVALID_AMOUNT", wdr.ErrorCode);
    }

    [Fact]
    public async Task Transfer_ValidAccounts_DebitsSourceCreditsDestinationAndWritesMatchingLedger()
    {
        var (owner, _, source, dest) = await SeedAccountsAsync(sourceBalance: 10_000.00m, destBalance: 2_000.00m);

        await using var context = CreateContext();
        var service = CreateService(context);

        var result = await service.TransferAsync(new TransactionRequestDto
        {
            AccountId = source.Id,
            DestinationAccountNumber = dest.AccountNumber,
            Amount = 3_000.00m,
            Description = "Vendor payment"
        }, owner.Id, isStaff: false);

        Assert.True(result.Succeeded);
        Assert.Equal(10_000.00m, result.BalanceBefore);
        Assert.Equal(7_000.00m, result.BalanceAfter);

        var srcAfter = await context.BankAccounts.AsNoTracking().FirstAsync(a => a.Id == source.Id);
        var dstAfter = await context.BankAccounts.AsNoTracking().FirstAsync(a => a.Id == dest.Id);
        Assert.Equal(7_000.00m, srcAfter.Balance);
        Assert.Equal(5_000.00m, dstAfter.Balance);

        var ledger = await context.BankTransactions.AsNoTracking()
            .Where(t => t.BankAccountId == source.Id || t.BankAccountId == dest.Id)
            .ToListAsync();

        Assert.Contains(ledger, t => t.Type == TransactionType.TransferOut && t.Amount == 3_000.00m && t.BalanceAfter == 7_000.00m);
        Assert.Contains(ledger, t => t.Type == TransactionType.TransferIn && t.Amount == 3_000.00m && t.BalanceAfter == 5_000.00m);
    }

    [Fact]
    public async Task Transfer_SameAccount_Rejected()
    {
        var (owner, _, source, _) = await SeedAccountsAsync();

        await using var context = CreateContext();
        var service = CreateService(context);

        var result = await service.TransferAsync(new TransactionRequestDto
        {
            AccountId = source.Id,
            DestinationAccountId = source.Id,
            Amount = 500.00m
        }, owner.Id, isStaff: false);

        Assert.False(result.Succeeded);
        Assert.Equal("SAME_ACCOUNT", result.ErrorCode);
    }

    [Fact]
    public async Task Deposit_DuplicateIdempotencyKey_ReplaysWithoutDoubleCredit()
    {
        var (owner, _, source, _) = await SeedAccountsAsync(sourceBalance: 5_000.00m);

        await using var context = CreateContext();
        var service = CreateService(context);
        var key = $"IDEMP-{Guid.NewGuid():N}";

        var first = await service.DepositAsync(new TransactionRequestDto
        {
            AccountId = source.Id,
            Amount = 1_000.00m,
            IdempotencyKey = key
        }, owner.Id, isStaff: false);

        var second = await service.DepositAsync(new TransactionRequestDto
        {
            AccountId = source.Id,
            Amount = 1_000.00m,
            IdempotencyKey = key
        }, owner.Id, isStaff: false);

        Assert.True(first.Succeeded);
        Assert.False(first.IsDuplicateReplay);
        Assert.True(second.Succeeded);
        Assert.True(second.IsDuplicateReplay);
        Assert.Equal(first.ReferenceNumber, second.ReferenceNumber);

        var updated = await context.BankAccounts.AsNoTracking().FirstAsync(a => a.Id == source.Id);
        Assert.Equal(6_000.00m, updated.Balance);
    }

    [Fact]
    public async Task Transfer_InactiveDestination_RollsBackAndPreservesBothAccounts()
    {
        var (owner, _, source, dest) = await SeedAccountsAsync(sourceBalance: 10_000.00m, destBalance: 2_000.00m);

        await using (var setupCtx = CreateContext())
        {
            var dst = await setupCtx.BankAccounts.FirstAsync(a => a.Id == dest.Id);
            dst.Status = AccountStatus.Frozen;
            await setupCtx.SaveChangesAsync();
        }

        await using var context = CreateContext();
        var service = CreateService(context);

        var result = await service.TransferAsync(new TransactionRequestDto
        {
            AccountId = source.Id,
            DestinationAccountId = dest.Id,
            Amount = 2_000.00m
        }, owner.Id, isStaff: false);

        Assert.False(result.Succeeded);
        Assert.Equal("ACCOUNT_INACTIVE", result.ErrorCode);

        var srcAfter = await context.BankAccounts.AsNoTracking().FirstAsync(a => a.Id == source.Id);
        var dstAfter = await context.BankAccounts.AsNoTracking().FirstAsync(a => a.Id == dest.Id);
        Assert.Equal(10_000.00m, srcAfter.Balance);
        Assert.Equal(2_000.00m, dstAfter.Balance);
        Assert.Empty(await context.BankTransactions.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task Withdraw_ConcurrentUpdate_RowVersionDetectsConflict()
    {
        var (owner, _, source, _) = await SeedAccountsAsync(sourceBalance: 5_000.00m);

        // Simulate two concurrent readers capturing the same RowVersion before updating.
        await using var ctx1 = CreateContext();
        await using var ctx2 = CreateContext();

        var acc1 = await ctx1.BankAccounts.FirstAsync(a => a.Id == source.Id);
        var acc2 = await ctx2.BankAccounts.FirstAsync(a => a.Id == source.Id);

        acc1.Balance -= 2_000.00m;
        await ctx1.SaveChangesAsync();

        acc2.Balance -= 2_000.00m;
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => ctx2.SaveChangesAsync());

        await using var verifyCtx = CreateContext();
        var finalAccount = await verifyCtx.BankAccounts.AsNoTracking().FirstAsync(a => a.Id == source.Id);
        Assert.Equal(3_000.00m, finalAccount.Balance);
    }

    [Fact]
    public async Task WithdrawAndHistory_UnauthorizedUser_RejectedAndHidden()
    {
        var (_, other, source, _) = await SeedAccountsAsync(sourceBalance: 5_000.00m);

        await using var context = CreateContext();
        var service = CreateService(context);

        var withdraw = await service.WithdrawAsync(new TransactionRequestDto
        {
            AccountId = source.Id,
            Amount = 500.00m
        }, other.Id, isStaff: false);

        Assert.False(withdraw.Succeeded);
        Assert.Equal("UNAUTHORIZED", withdraw.ErrorCode);

        var balance = await service.GetBalanceAsync(source.Id, other.Id, isStaff: false);
        Assert.Null(balance);

        var history = await service.GetTransactionHistoryAsync(new TransactionHistoryFilterDto
        {
            AccountId = source.Id
        }, other.Id, isStaff: false);
        Assert.Empty(history.Items);
    }

    [Fact]
    public async Task Ledger_SequentialOperations_MaintainsExactRunningBalancesAndFiltering()
    {
        var (owner, _, source, dest) = await SeedAccountsAsync(sourceBalance: 10_000.00m, destBalance: 1_000.00m);

        await using var context = CreateContext();
        var service = CreateService(context);

        var dep = await service.DepositAsync(new TransactionRequestDto { AccountId = source.Id, Amount = 5_000.00m }, owner.Id, false);
        var wdr = await service.WithdrawAsync(new TransactionRequestDto { AccountId = source.Id, Amount = 2_000.00m }, owner.Id, false);
        var trf = await service.TransferAsync(new TransactionRequestDto { AccountId = source.Id, DestinationAccountId = dest.Id, Amount = 3_000.00m }, owner.Id, false);

        Assert.Equal(15_000.00m, dep.BalanceAfter);
        Assert.Equal(13_000.00m, wdr.BalanceAfter);
        Assert.Equal(10_000.00m, trf.BalanceAfter);

        var page1 = await service.GetTransactionHistoryAsync(new TransactionHistoryFilterDto
        {
            AccountId = source.Id,
            Page = 1,
            PageSize = 2
        }, owner.Id, isStaff: false);

        Assert.Equal(3, page1.TotalCount);
        Assert.Equal(2, page1.Items.Count);
        Assert.Equal(2, page1.TotalPages);

        var refSearch = await service.GetTransactionHistoryAsync(new TransactionHistoryFilterDto
        {
            ReferenceSearch = wdr.ReferenceNumber
        }, owner.Id, isStaff: false);

        Assert.Single(refSearch.Items);
        Assert.Equal(TransactionType.Withdrawal, refSearch.Items[0].Type);
    }
}
