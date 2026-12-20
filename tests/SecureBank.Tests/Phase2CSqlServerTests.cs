using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SecureBank.Core.DTOs;
using SecureBank.Core.Entities;
using SecureBank.Core.Enums;
using SecureBank.Infrastructure.Data;
using SecureBank.Infrastructure.Services;

namespace SecureBank.Tests;

public class Phase2CSqlServerTests : IAsyncLifetime
{
    private readonly string _databaseName = $"SecureBankP2C_{Guid.NewGuid():N}";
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

    private static (TransactionService tx, AuditService audit, NotificationService notif, StatementService stmt) CreateServices(
        ApplicationDbContext context)
    {
        var audit = new AuditService(context, NullLogger<AuditService>.Instance);
        var notif = new NotificationService(context, NullLogger<NotificationService>.Instance);
        var tx = new TransactionService(context, NullLogger<TransactionService>.Instance, audit, notif);
        var stmt = new StatementService(context);
        return (tx, audit, notif, stmt);
    }

    private async Task<(ApplicationUser u1, ApplicationUser u2, BankAccount a1, BankAccount a2)> SeedTwoCustomersAsync(
        decimal b1 = 10_000.00m,
        decimal b2 = 2_000.00m)
    {
        await using var context = CreateContext();
        var u1 = new ApplicationUser
        {
            Id = Guid.NewGuid().ToString(),
            UserName = $"u1_{Guid.NewGuid():N}@test.bd",
            Email = $"u1_{Guid.NewGuid():N}@test.bd",
            FullName = "Customer One",
            IsActive = true
        };
        var u2 = new ApplicationUser
        {
            Id = Guid.NewGuid().ToString(),
            UserName = $"u2_{Guid.NewGuid():N}@test.bd",
            Email = $"u2_{Guid.NewGuid():N}@test.bd",
            FullName = "Customer Two",
            IsActive = true
        };

        var a1 = new BankAccount
        {
            AccountNumber = $"SB-1001-{Guid.NewGuid().ToString("N")[..6]}",
            UserId = u1.Id,
            AccountType = AccountType.Savings,
            Status = AccountStatus.Active,
            Balance = b1,
            Currency = "BDT"
        };
        var a2 = new BankAccount
        {
            AccountNumber = $"SB-1002-{Guid.NewGuid().ToString("N")[..6]}",
            UserId = u2.Id,
            AccountType = AccountType.Savings,
            Status = AccountStatus.Active,
            Balance = b2,
            Currency = "BDT"
        };

        context.Users.AddRange(u1, u2);
        context.BankAccounts.AddRange(a1, a2);
        await context.SaveChangesAsync();
        return (u1, u2, a1, a2);
    }

    [Fact]
    public async Task AuditLog_CreationAndQuery_WorksOnSqlServer()
    {
        var (u1, _, a1, _) = await SeedTwoCustomersAsync();

        await using var context = CreateContext();
        var (tx, audit, _, _) = CreateServices(context);

        var dep = await tx.DepositAsync(new TransactionRequestDto
        {
            AccountId = a1.Id,
            Amount = 1_200.00m,
            Description = "Audit test deposit"
        }, u1.Id, isStaff: false);

        Assert.True(dep.Succeeded);

        var logs = await audit.GetLogsAsync(new AuditLogFilterDto { Action = "DEPOSIT" });
        Assert.Single(logs.Items);
        Assert.Equal(dep.ReferenceNumber, logs.Items[0].EntityId);
        Assert.Equal(u1.Id, logs.Items[0].UserId);
    }

    [Fact]
    public async Task Notifications_TransferAndMarkAsReadAndOwnership_Enforced()
    {
        var (u1, u2, a1, a2) = await SeedTwoCustomersAsync(10_000.00m, 2_000.00m);

        await using var context = CreateContext();
        var (tx, _, notif, _) = CreateServices(context);

        var trf = await tx.TransferAsync(new TransactionRequestDto
        {
            AccountId = a1.Id,
            DestinationAccountId = a2.Id,
            Amount = 1_500.00m,
            Description = "Rent payment"
        }, u1.Id, isStaff: false);

        Assert.True(trf.Succeeded);

        var u1Notifs = await notif.GetUserNotificationsAsync(u1.Id);
        var u2Notifs = await notif.GetUserNotificationsAsync(u2.Id);

        Assert.Single(u1Notifs.Items);
        Assert.Equal("Transfer Sent", u1Notifs.Items[0].Title);
        Assert.Single(u2Notifs.Items);
        Assert.Equal("Transfer Received", u2Notifs.Items[0].Title);

        // Customer 2 cannot mark Customer 1's notification as read
        var crossMark = await notif.MarkAsReadAsync(u1Notifs.Items[0].Id, u2.Id);
        Assert.False(crossMark);
        Assert.Equal(1, await notif.GetUnreadCountAsync(u1.Id));

        // Customer 1 marks their own notification as read
        var ownMark = await notif.MarkAsReadAsync(u1Notifs.Items[0].Id, u1.Id);
        Assert.True(ownMark);
        Assert.Equal(0, await notif.GetUnreadCountAsync(u1.Id));
    }

    [Fact]
    public async Task Notifications_IdempotentReplay_DoesNotCreateDuplicateNotification()
    {
        var (u1, _, a1, _) = await SeedTwoCustomersAsync();

        await using var context = CreateContext();
        var (tx, _, notif, _) = CreateServices(context);
        var key = $"IDEMP-NOTIF-{Guid.NewGuid():N}";

        var first = await tx.DepositAsync(new TransactionRequestDto
        {
            AccountId = a1.Id,
            Amount = 500.00m,
            IdempotencyKey = key
        }, u1.Id, isStaff: false);

        var second = await tx.DepositAsync(new TransactionRequestDto
        {
            AccountId = a1.Id,
            Amount = 500.00m,
            IdempotencyKey = key
        }, u1.Id, isStaff: false);

        Assert.True(first.Succeeded);
        Assert.True(second.IsDuplicateReplay);
        Assert.Equal(1, await notif.GetUnreadCountAsync(u1.Id));
    }

    [Fact]
    public async Task Statement_OpeningClosingDateFilterAndCustomerIsolation_Accurate()
    {
        var (u1, u2, a1, _) = await SeedTwoCustomersAsync(b1: 5_000.00m);

        var t0 = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
        var t1 = new DateTime(2026, 2, 5, 10, 0, 0, DateTimeKind.Utc);
        var t2 = new DateTime(2026, 2, 10, 10, 0, 0, DateTimeKind.Utc);
        var t3 = new DateTime(2026, 3, 1, 10, 0, 0, DateTimeKind.Utc);

        await using (var seedCtx = CreateContext())
        {
            seedCtx.BankTransactions.AddRange(
                new BankTransaction
                {
                    ReferenceNumber = $"REF-PRE-{Guid.NewGuid():N}"[..20],
                    BankAccountId = a1.Id,
                    Type = TransactionType.Deposit,
                    Status = TransactionStatus.Completed,
                    Amount = 2_000.00m,
                    BalanceBefore = 3_000.00m,
                    BalanceAfter = 5_000.00m,
                    Description = "Pre-period deposit",
                    CreatedAt = t0
                },
                new BankTransaction
                {
                    ReferenceNumber = $"REF-IN1-{Guid.NewGuid():N}"[..20],
                    BankAccountId = a1.Id,
                    Type = TransactionType.Deposit,
                    Status = TransactionStatus.Completed,
                    Amount = 1_500.00m,
                    BalanceBefore = 5_000.00m,
                    BalanceAfter = 6_500.00m,
                    Description = "=SUM(1,2) Formula Injection Test",
                    CreatedAt = t1
                },
                new BankTransaction
                {
                    ReferenceNumber = $"REF-IN2-{Guid.NewGuid():N}"[..20],
                    BankAccountId = a1.Id,
                    Type = TransactionType.Withdrawal,
                    Status = TransactionStatus.Completed,
                    Amount = 500.00m,
                    BalanceBefore = 6_500.00m,
                    BalanceAfter = 6_000.00m,
                    Description = "Period withdrawal",
                    CreatedAt = t2
                },
                new BankTransaction
                {
                    ReferenceNumber = $"REF-POST-{Guid.NewGuid():N}"[..20],
                    BankAccountId = a1.Id,
                    Type = TransactionType.Deposit,
                    Status = TransactionStatus.Completed,
                    Amount = 1_000.00m,
                    BalanceBefore = 6_000.00m,
                    BalanceAfter = 7_000.00m,
                    Description = "Post-period deposit",
                    CreatedAt = t3
                });
            await seedCtx.SaveChangesAsync();
        }

        await using var context = CreateContext();
        var (_, _, _, stmt) = CreateServices(context);

        var req = new StatementRequestDto
        {
            AccountId = a1.Id,
            StartDateUtc = new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc),
            EndDateUtc = new DateTime(2026, 2, 28, 23, 59, 59, DateTimeKind.Utc)
        };

        var statement = await stmt.GetStatementAsync(req, u1.Id, isStaff: false);
        Assert.NotNull(statement);
        Assert.Equal(5_000.00m, statement.OpeningBalance);
        Assert.Equal(6_000.00m, statement.ClosingBalance);
        Assert.Equal(1_500.00m, statement.TotalDeposits);
        Assert.Equal(500.00m, statement.TotalWithdrawals);
        Assert.Equal(2, statement.Transactions.TotalCount);
        Assert.StartsWith("****", statement.MaskedAccountNumber);

        // Customer 2 isolation
        Assert.Null(await stmt.GetStatementAsync(req, u2.Id, isStaff: false));
        Assert.Null(await stmt.ExportCsvAsync(req, u2.Id, isStaff: false));
        Assert.Null(await stmt.ExportPdfAsync(req, u2.Id, isStaff: false));

        // CSV Export & formula injection sanitization
        var csvBytes = await stmt.ExportCsvAsync(req, u1.Id, isStaff: false);
        Assert.NotNull(csvBytes);
        var csv = Encoding.UTF8.GetString(csvBytes);
        Assert.Contains("SecureBank Official Account Statement", csv);
        Assert.Contains("'=SUM(1,2) Formula Injection Test", csv);
        Assert.Contains(statement.MaskedAccountNumber, csv);

        // PDF Export
        var pdfBytes = await stmt.ExportPdfAsync(req, u1.Id, isStaff: false);
        Assert.NotNull(pdfBytes);
        Assert.True(pdfBytes.Length > 500);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdfBytes[..5]));
    }
}
