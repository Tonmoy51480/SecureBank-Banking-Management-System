using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SecureBank.Core.DTOs;
using SecureBank.Core.Entities;
using SecureBank.Core.Enums;
using SecureBank.Infrastructure.Data;
using SecureBank.Infrastructure.Services;

namespace SecureBank.Tests;

public class Phase2DLoanSqlServerTests : IAsyncLifetime
{
    private readonly string _databaseName = $"SecureBankP2D_{Guid.NewGuid():N}";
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

    private static (LoanService loan, AuditService audit, NotificationService notif) CreateServices(ApplicationDbContext context)
    {
        var audit = new AuditService(context, NullLogger<AuditService>.Instance);
        var notif = new NotificationService(context, NullLogger<NotificationService>.Instance);
        var emi = new EmiCalculatorService();
        var loan = new LoanService(context, emi, NullLogger<LoanService>.Instance, audit, notif);
        return (loan, audit, notif);
    }

    private async Task<(ApplicationUser cust, ApplicationUser other, ApplicationUser staff, BankAccount custAcc)> SeedUsersAndAccountAsync(
        decimal initialBalance = 20_000.00m)
    {
        await using var context = CreateContext();
        var cust = new ApplicationUser { Id = Guid.NewGuid().ToString(), UserName = $"c_{Guid.NewGuid():N}@t.bd", Email = $"c_{Guid.NewGuid():N}@t.bd", FullName = "Loan Customer", IsActive = true };
        var other = new ApplicationUser { Id = Guid.NewGuid().ToString(), UserName = $"o_{Guid.NewGuid():N}@t.bd", Email = $"o_{Guid.NewGuid():N}@t.bd", FullName = "Other Customer", IsActive = true };
        var staff = new ApplicationUser { Id = Guid.NewGuid().ToString(), UserName = $"s_{Guid.NewGuid():N}@t.bd", Email = $"s_{Guid.NewGuid():N}@t.bd", FullName = "Loan Officer", IsActive = true };

        var acc = new BankAccount
        {
            AccountNumber = $"SB-LN-{Guid.NewGuid().ToString("N")[..6]}",
            UserId = cust.Id,
            AccountType = AccountType.Savings,
            Status = AccountStatus.Active,
            Balance = initialBalance,
            Currency = "BDT"
        };

        context.Users.AddRange(cust, other, staff);
        context.BankAccounts.Add(acc);
        await context.SaveChangesAsync();
        return (cust, other, staff, acc);
    }

    [Fact]
    public async Task SubmitApplication_ValidAndInvalidAndIsolation_Works()
    {
        var (cust, other, _, acc) = await SeedUsersAndAccountAsync();

        await using var context = CreateContext();
        var (loanSvc, audit, notif) = CreateServices(context);

        var invalid = await loanSvc.SubmitApplicationAsync(new LoanApplicationRequestDto
        {
            DisbursementAccountId = acc.Id,
            LoanType = LoanType.Personal,
            RequestedAmount = 100.00m,
            TermMonths = 12,
            Purpose = "Too small"
        }, cust.Id);
        Assert.False(invalid.Succeeded);
        Assert.Equal("INVALID_AMOUNT", invalid.ErrorCode);

        var valid = await loanSvc.SubmitApplicationAsync(new LoanApplicationRequestDto
        {
            DisbursementAccountId = acc.Id,
            LoanType = LoanType.Personal,
            RequestedAmount = 100_000.00m,
            TermMonths = 12,
            MonthlyIncome = 50_000.00m,
            Purpose = "Home renovation"
        }, cust.Id);

        Assert.True(valid.Succeeded);
        Assert.NotNull(valid.LoanApplicationId);

        // Unauthorized customer cannot view summary
        Assert.Null(await loanSvc.GetLoanSummaryAsync(valid.LoanApplicationId.Value, other.Id, isStaff: false));
        Assert.NotNull(await loanSvc.GetLoanSummaryAsync(valid.LoanApplicationId.Value, cust.Id, isStaff: false));

        var logs = await audit.GetLogsAsync(new AuditLogFilterDto { Action = "LOAN_APPLIED" });
        Assert.Single(logs.Items);
        Assert.Equal(1, await notif.GetUnreadCountAsync(cust.Id));
    }

    [Fact]
    public async Task ApproveRejectDisburse_WorkflowAndDuplicatePrevention_Works()
    {
        var (cust, _, staff, acc) = await SeedUsersAndAccountAsync(initialBalance: 10_000.00m);

        await using var context = CreateContext();
        var (loanSvc, audit, notif) = CreateServices(context);

        var app = await loanSvc.SubmitApplicationAsync(new LoanApplicationRequestDto
        {
            DisbursementAccountId = acc.Id,
            LoanType = LoanType.Education,
            RequestedAmount = 60_000.00m,
            TermMonths = 6,
            MonthlyIncome = 40_000.00m,
            Purpose = "Tuition fee"
        }, cust.Id);
        var loanId = app.LoanApplicationId!.Value;

        // Customer cannot self-approve
        var selfApprove = await loanSvc.ApproveAsync(new LoanDecisionDto { LoanApplicationId = loanId }, cust.Id);
        Assert.False(selfApprove.Succeeded);
        Assert.Equal("SELF_APPROVAL_FORBIDDEN", selfApprove.ErrorCode);

        // Staff approves
        var approve1 = await loanSvc.ApproveAsync(new LoanDecisionDto
        {
            LoanApplicationId = loanId,
            ApprovedAmount = 60_000.00m,
            AnnualInterestRate = 12.00m,
            TermMonths = 6,
            ReviewerNotes = "Verified income"
        }, staff.Id);
        Assert.True(approve1.Succeeded);

        // Duplicate approval prevented
        var approve2 = await loanSvc.ApproveAsync(new LoanDecisionDto { LoanApplicationId = loanId }, staff.Id);
        Assert.False(approve2.Succeeded);
        Assert.Equal("INVALID_STATE", approve2.ErrorCode);

        // Disbursement credits account and generates 6 installments
        var disb1 = await loanSvc.DisburseAsync(loanId, staff.Id);
        Assert.True(disb1.Succeeded);
        Assert.Equal(60_000.00m, disb1.OutstandingPrincipal);

        var updatedAcc = await context.BankAccounts.AsNoTracking().FirstAsync(a => a.Id == acc.Id);
        Assert.Equal(70_000.00m, updatedAcc.Balance);

        var summary = await loanSvc.GetLoanSummaryAsync(loanId, cust.Id, isStaff: false);
        Assert.NotNull(summary);
        Assert.Equal(LoanStatus.Active, summary.Loan.Status);
        Assert.Equal(6, summary.Installments.Count);

        // Duplicate disbursement prevented
        var disb2 = await loanSvc.DisburseAsync(loanId, staff.Id);
        Assert.False(disb2.Succeeded);
        Assert.Equal("INVALID_STATE", disb2.ErrorCode);

        var disbLogs = await audit.GetLogsAsync(new AuditLogFilterDto { Action = "LOAN_DISBURSED" });
        Assert.Single(disbLogs.Items);
        Assert.True(await notif.GetUnreadCountAsync(cust.Id) >= 3);
    }

    [Fact]
    public async Task RejectLoan_ValidReason_UpdatesStatus()
    {
        var (cust, _, staff, acc) = await SeedUsersAndAccountAsync();
        await using var context = CreateContext();
        var (loanSvc, _, _) = CreateServices(context);

        var app = await loanSvc.SubmitApplicationAsync(new LoanApplicationRequestDto
        {
            DisbursementAccountId = acc.Id,
            LoanType = LoanType.Personal,
            RequestedAmount = 50_000.00m,
            TermMonths = 12,
            Purpose = "Personal need"
        }, cust.Id);

        var rej = await loanSvc.RejectAsync(new LoanDecisionDto
        {
            LoanApplicationId = app.LoanApplicationId!.Value,
            ReviewerNotes = "Insufficient income ratio"
        }, staff.Id);

        Assert.True(rej.Succeeded);
        var summary = await loanSvc.GetLoanSummaryAsync(app.LoanApplicationId.Value, cust.Id, false);
        Assert.Equal(LoanStatus.Rejected, summary!.Loan.Status);
    }

    [Fact]
    public async Task Repay_SuccessInsufficientBalanceDuplicateAndConcurrency_HandledSafely()
    {
        var (cust, _, staff, acc) = await SeedUsersAndAccountAsync(initialBalance: 1_000.00m);

        await using var context = CreateContext();
        var (loanSvc, _, _) = CreateServices(context);

        var app = await loanSvc.SubmitApplicationAsync(new LoanApplicationRequestDto
        {
            DisbursementAccountId = acc.Id,
            LoanType = LoanType.Personal,
            RequestedAmount = 12_000.00m,
            TermMonths = 3,
            Purpose = "Short loan"
        }, cust.Id);
        var loanId = app.LoanApplicationId!.Value;

        await loanSvc.ApproveAsync(new LoanDecisionDto
        {
            LoanApplicationId = loanId,
            ApprovedAmount = 12_000.00m,
            AnnualInterestRate = 0.00m,
            TermMonths = 3
        }, staff.Id);
        await loanSvc.DisburseAsync(loanId, staff.Id);

        // Account now has 13,000.00. Withdraw 11,500 so only 1,500 remains (< 4,000 EMI)
        await using (var lowCtx = CreateContext())
        {
            var a = await lowCtx.BankAccounts.FirstAsync(x => x.Id == acc.Id);
            a.Balance = 1_500.00m;
            await lowCtx.SaveChangesAsync();
        }

        // Insufficient balance -> fails and rolls back
        await using (var repayFailCtx = CreateContext())
        {
            var (repayFailSvc, _, _) = CreateServices(repayFailCtx);
            var failRepay = await repayFailSvc.RepayAsync(new LoanRepaymentRequestDto
            {
                LoanApplicationId = loanId,
                SourceAccountId = acc.Id
            }, cust.Id, isStaff: false);

            Assert.False(failRepay.Succeeded);
            Assert.Equal("INSUFFICIENT_BALANCE", failRepay.ErrorCode);
        }

        // Restore balance to 20,000.00
        await using (var topUpCtx = CreateContext())
        {
            var a = await topUpCtx.BankAccounts.FirstAsync(x => x.Id == acc.Id);
            a.Balance = 20_000.00m;
            await topUpCtx.SaveChangesAsync();
        }

        var idempKey = $"REPAY-{Guid.NewGuid():N}";
        await using (var repayCtx = CreateContext())
        {
            var (repaySvc, _, _) = CreateServices(repayCtx);
            var repay1 = await repaySvc.RepayAsync(new LoanRepaymentRequestDto
            {
                LoanApplicationId = loanId,
                SourceAccountId = acc.Id,
                IdempotencyKey = idempKey
            }, cust.Id, isStaff: false);

            Assert.True(repay1.Succeeded);
            Assert.Equal(4_000.00m, repay1.Amount);
            Assert.Equal(8_000.00m, repay1.OutstandingPrincipal);

            // Duplicate idempotency key replays without double debit
            var repayDup = await repaySvc.RepayAsync(new LoanRepaymentRequestDto
            {
                LoanApplicationId = loanId,
                SourceAccountId = acc.Id,
                IdempotencyKey = idempKey
            }, cust.Id, isStaff: false);

            Assert.True(repayDup.Succeeded);
            Assert.True(repayDup.IsDuplicateReplay);
        }

        await using var verifyCtx = CreateContext();
        var accAfter = await verifyCtx.BankAccounts.AsNoTracking().FirstAsync(a => a.Id == acc.Id);
        Assert.Equal(16_000.00m, accAfter.Balance);

        // Concurrent installment update test via RowVersion
        await using var ctx1 = CreateContext();
        await using var ctx2 = CreateContext();
        var inst1 = await ctx1.LoanInstallments.FirstAsync(i => i.LoanApplicationId == loanId && i.InstallmentNumber == 2);
        var inst2 = await ctx2.LoanInstallments.FirstAsync(i => i.LoanApplicationId == loanId && i.InstallmentNumber == 2);

        inst1.Status = InstallmentStatus.Paid;
        await ctx1.SaveChangesAsync();

        inst2.Status = InstallmentStatus.Paid;
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => ctx2.SaveChangesAsync());
    }
}
