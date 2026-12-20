using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SecureBank.Core.Constants;
using SecureBank.Core.DTOs;
using SecureBank.Core.Entities;
using SecureBank.Core.Enums;
using SecureBank.Core.Interfaces;
using SecureBank.Infrastructure.Data;

namespace SecureBank.Infrastructure.Services;

public class LoanService : ILoanService
{
    private readonly ApplicationDbContext _context;
    private readonly IEmiCalculatorService _emiCalculator;
    private readonly ILogger<LoanService> _logger;
    private readonly IAuditService? _auditService;
    private readonly INotificationService? _notificationService;

    public LoanService(
        ApplicationDbContext context,
        IEmiCalculatorService emiCalculator,
        ILogger<LoanService> logger,
        IAuditService? auditService = null,
        INotificationService? notificationService = null)
    {
        _context = context;
        _emiCalculator = emiCalculator;
        _logger = logger;
        _auditService = auditService;
        _notificationService = notificationService;
    }

    public async Task<LoanOperationResultDto> SubmitApplicationAsync(
        LoanApplicationRequestDto request,
        string customerUserId,
        CancellationToken cancellationToken = default)
    {
        if (request.RequestedAmount < LoanRules.MinLoanAmount ||
            request.RequestedAmount > LoanRules.MaxLoanAmount ||
            decimal.Round(request.RequestedAmount, 2) != request.RequestedAmount)
        {
            return LoanOperationResultDto.Fail(
                "INVALID_AMOUNT",
                $"Requested loan amount must be between {LoanRules.MinLoanAmount:N2} and {LoanRules.MaxLoanAmount:N2}.");
        }

        if (request.TermMonths < LoanRules.MinTermMonths || request.TermMonths > LoanRules.MaxTermMonths)
        {
            return LoanOperationResultDto.Fail(
                "INVALID_TERM",
                $"Repayment term must be between {LoanRules.MinTermMonths} and {LoanRules.MaxTermMonths} months.");
        }

        if (string.IsNullOrWhiteSpace(request.Purpose))
        {
            return LoanOperationResultDto.Fail("INVALID_PURPOSE", "Loan purpose is required.");
        }

        var customer = await _context.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == customerUserId, cancellationToken);
        if (customer is null || !customer.IsActive)
        {
            return LoanOperationResultDto.Fail("INACTIVE_CUSTOMER", "Customer account is not active.");
        }

        var account = await _context.BankAccounts.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == request.DisbursementAccountId, cancellationToken);
        if (account is null || account.UserId != customerUserId || account.Status != AccountStatus.Active)
        {
            return LoanOperationResultDto.Fail("INVALID_ACCOUNT", "A valid active bank account owned by the customer is required.");
        }

        var hasConflict = await _context.LoanApplications.AsNoTracking()
            .AnyAsync(l => l.UserId == customerUserId
                           && l.LoanType == request.LoanType
                           && (l.Status == LoanStatus.Submitted || l.Status == LoanStatus.UnderReview),
                cancellationToken);

        if (hasConflict)
        {
            return LoanOperationResultDto.Fail("DUPLICATE_APPLICATION", $"You already have a pending {request.LoanType} loan application.");
        }

        var annualRate = LoanRules.GetDefaultAnnualRate(request.LoanType);
        var emi = _emiCalculator.Calculate(request.RequestedAmount, annualRate, request.TermMonths);
        var appNumber = $"LN-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";

        var entity = new LoanApplication
        {
            ApplicationNumber = appNumber,
            UserId = customerUserId,
            DisbursementAccountId = account.Id,
            LoanType = request.LoanType,
            RequestedAmount = request.RequestedAmount,
            InterestRate = annualRate,
            TermMonths = request.TermMonths,
            MonthlyInstallment = emi.MonthlyEmi,
            MonthlyIncome = request.MonthlyIncome,
            Purpose = request.Purpose.Trim(),
            Status = LoanStatus.Submitted,
            SubmittedAt = DateTime.UtcNow
        };

        _context.LoanApplications.Add(entity);
        await _context.SaveChangesAsync(cancellationToken);

        if (_auditService is not null)
        {
            await _auditService.LogAsync(customerUserId, customer.Email, "LOAN_APPLIED", nameof(LoanApplication), appNumber,
                $"Applied for {entity.LoanType} loan of {entity.RequestedAmount:F2} for {entity.TermMonths} months.", null, cancellationToken);
        }

        if (_notificationService is not null)
        {
            await _notificationService.CreateNotificationAsync(
                customerUserId,
                "Loan Application Submitted",
                $"Your {entity.LoanType} loan application ({appNumber}) for {entity.RequestedAmount:N2} has been submitted for review.",
                NotificationType.Info,
                $"/Loan/Details/{entity.Id}",
                cancellationToken);
        }

        return LoanOperationResultDto.Success(entity.Id, appNumber, entity.RequestedAmount);
    }

    public async Task<IReadOnlyList<LoanApplicationDto>> GetMyApplicationsAsync(
        string customerUserId,
        CancellationToken cancellationToken = default)
    {
        return await _context.LoanApplications
            .AsNoTracking()
            .Include(l => l.User)
            .Where(l => l.UserId == customerUserId)
            .OrderByDescending(l => l.SubmittedAt)
            .Select(l => MapLoanDto(l))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<LoanApplicationDto>> GetPendingApplicationsAsync(
        CancellationToken cancellationToken = default)
    {
        return await _context.LoanApplications
            .AsNoTracking()
            .Include(l => l.User)
            .Where(l => l.Status == LoanStatus.Submitted || l.Status == LoanStatus.UnderReview)
            .OrderBy(l => l.SubmittedAt)
            .Select(l => MapLoanDto(l))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<LoanApplicationDto>> GetApprovedApplicationsAsync(
        CancellationToken cancellationToken = default)
    {
        return await _context.LoanApplications
            .AsNoTracking()
            .Include(l => l.User)
            .Where(l => l.Status == LoanStatus.Approved && l.DisbursedAt == null)
            .OrderBy(l => l.ReviewedAt ?? l.SubmittedAt)
            .Select(l => MapLoanDto(l))
            .ToListAsync(cancellationToken);
    }

    public async Task<LoanSummaryDto?> GetLoanSummaryAsync(
        int loanApplicationId,
        string actorUserId,
        bool isStaff,
        CancellationToken cancellationToken = default)
    {
        var query = _context.LoanApplications
            .AsNoTracking()
            .Include(l => l.User)
            .Where(l => l.Id == loanApplicationId);

        if (!isStaff)
        {
            query = query.Where(l => l.UserId == actorUserId);
        }

        var loan = await query.FirstOrDefaultAsync(cancellationToken);
        if (loan is null) return null;

        var now = DateTime.UtcNow;
        var installments = await _context.LoanInstallments
            .AsNoTracking()
            .Where(i => i.LoanApplicationId == loan.Id)
            .OrderBy(i => i.InstallmentNumber)
            .Select(i => new LoanInstallmentDto
            {
                Id = i.Id,
                InstallmentNumber = i.InstallmentNumber,
                DueDateUtc = i.DueDateUtc,
                OpeningPrincipal = i.OpeningPrincipal,
                PrincipalComponent = i.PrincipalComponent,
                InterestComponent = i.InterestComponent,
                TotalInstallment = i.TotalInstallment,
                ClosingPrincipal = i.ClosingPrincipal,
                Status = i.Status == InstallmentStatus.Pending && i.DueDateUtc < now
                    ? InstallmentStatus.Overdue
                    : i.Status,
                PaidAtUtc = i.PaidAtUtc
            })
            .ToListAsync(cancellationToken);

        var repayments = await _context.LoanRepayments
            .AsNoTracking()
            .Where(r => r.LoanApplicationId == loan.Id)
            .OrderByDescending(r => r.PaidAtUtc)
            .Select(r => new LoanRepaymentDto
            {
                Id = r.Id,
                ReferenceNumber = r.ReferenceNumber,
                LoanInstallmentId = r.LoanInstallmentId,
                BankAccountId = r.BankAccountId,
                PrincipalPaid = r.PrincipalPaid,
                InterestPaid = r.InterestPaid,
                TotalPaid = r.TotalPaid,
                OutstandingAfter = r.OutstandingAfter,
                PaidAtUtc = r.PaidAtUtc
            })
            .ToListAsync(cancellationToken);

        return new LoanSummaryDto
        {
            Loan = MapLoanDto(loan),
            Installments = installments,
            Repayments = repayments
        };
    }

    public async Task<LoanOperationResultDto> ApproveAsync(
        LoanDecisionDto decision,
        string staffUserId,
        CancellationToken cancellationToken = default)
    {
        var loan = await _context.LoanApplications
            .FirstOrDefaultAsync(l => l.Id == decision.LoanApplicationId, cancellationToken);

        if (loan is null)
        {
            return LoanOperationResultDto.Fail("NOT_FOUND", "Loan application not found.");
        }

        if (loan.UserId == staffUserId)
        {
            return LoanOperationResultDto.Fail("SELF_APPROVAL_FORBIDDEN", "Staff cannot approve their own loan application.");
        }

        if (loan.Status != LoanStatus.Submitted && loan.Status != LoanStatus.UnderReview)
        {
            return LoanOperationResultDto.Fail("INVALID_STATE", $"Loan cannot be approved from status {loan.Status}.");
        }

        var approvedAmount = decision.ApprovedAmount ?? loan.RequestedAmount;
        var annualRate = decision.AnnualInterestRate ?? loan.InterestRate;
        var termMonths = decision.TermMonths ?? loan.TermMonths;

        if (approvedAmount < LoanRules.MinLoanAmount || approvedAmount > LoanRules.MaxLoanAmount ||
            decimal.Round(approvedAmount, 2) != approvedAmount)
        {
            return LoanOperationResultDto.Fail("INVALID_AMOUNT", "Approved loan amount is outside permitted limits.");
        }

        if (annualRate < LoanRules.MinAnnualInterestRate || annualRate > LoanRules.MaxAnnualInterestRate)
        {
            return LoanOperationResultDto.Fail("INVALID_RATE", "Interest rate is outside permitted limits.");
        }

        if (termMonths < LoanRules.MinTermMonths || termMonths > LoanRules.MaxTermMonths)
        {
            return LoanOperationResultDto.Fail("INVALID_TERM", "Term months is outside permitted limits.");
        }

        var emi = _emiCalculator.Calculate(approvedAmount, annualRate, termMonths);

        loan.ApprovedAmount = approvedAmount;
        loan.InterestRate = annualRate;
        loan.TermMonths = termMonths;
        loan.MonthlyInstallment = emi.MonthlyEmi;
        loan.Status = LoanStatus.Approved;
        loan.ReviewerId = staffUserId;
        loan.ReviewerNotes = decision.ReviewerNotes?.Trim();
        loan.ReviewedAt = DateTime.UtcNow;

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return LoanOperationResultDto.Fail("CONCURRENCY_CONFLICT", "Loan application was modified concurrently.");
        }

        if (_auditService is not null)
        {
            await _auditService.LogAsync(staffUserId, null, "LOAN_APPROVED", nameof(LoanApplication), loan.ApplicationNumber,
                $"Approved {approvedAmount:F2} at {annualRate:F2}% for {termMonths} months.", null, cancellationToken);
        }

        if (_notificationService is not null)
        {
            await _notificationService.CreateNotificationAsync(
                loan.UserId,
                "Loan Approved",
                $"Your loan application ({loan.ApplicationNumber}) has been approved for {approvedAmount:N2} at {annualRate:F2}% APR.",
                NotificationType.Success,
                $"/Loan/Details/{loan.Id}",
                cancellationToken);
        }

        return LoanOperationResultDto.Success(loan.Id, loan.ApplicationNumber, approvedAmount);
    }

    public async Task<LoanOperationResultDto> RejectAsync(
        LoanDecisionDto decision,
        string staffUserId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(decision.ReviewerNotes))
        {
            return LoanOperationResultDto.Fail("REASON_REQUIRED", "A rejection reason is required.");
        }

        var loan = await _context.LoanApplications
            .FirstOrDefaultAsync(l => l.Id == decision.LoanApplicationId, cancellationToken);

        if (loan is null)
        {
            return LoanOperationResultDto.Fail("NOT_FOUND", "Loan application not found.");
        }

        if (loan.UserId == staffUserId)
        {
            return LoanOperationResultDto.Fail("SELF_REVIEW_FORBIDDEN", "Staff cannot review their own loan application.");
        }

        if (loan.Status != LoanStatus.Submitted && loan.Status != LoanStatus.UnderReview)
        {
            return LoanOperationResultDto.Fail("INVALID_STATE", $"Loan cannot be rejected from status {loan.Status}.");
        }

        loan.Status = LoanStatus.Rejected;
        loan.ReviewerId = staffUserId;
        loan.ReviewerNotes = decision.ReviewerNotes.Trim();
        loan.ReviewedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync(cancellationToken);

        if (_auditService is not null)
        {
            await _auditService.LogAsync(staffUserId, null, "LOAN_REJECTED", nameof(LoanApplication), loan.ApplicationNumber,
                $"Rejected loan: {loan.ReviewerNotes}", null, cancellationToken);
        }

        if (_notificationService is not null)
        {
            await _notificationService.CreateNotificationAsync(
                loan.UserId,
                "Loan Application Rejected",
                $"Your loan application ({loan.ApplicationNumber}) was rejected. Reason: {loan.ReviewerNotes}",
                NotificationType.Warning,
                $"/Loan/Details/{loan.Id}",
                cancellationToken);
        }

        return LoanOperationResultDto.Success(loan.Id, loan.ApplicationNumber);
    }

    public async Task<LoanOperationResultDto> DisburseAsync(
        int loanApplicationId,
        string staffUserId,
        CancellationToken cancellationToken = default)
    {
        var strategy = _context.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await BeginTransactionIfRelationalAsync(IsolationLevel.ReadCommitted, cancellationToken);
            try
            {
                var loan = await _context.LoanApplications
                    .FirstOrDefaultAsync(l => l.Id == loanApplicationId, cancellationToken);

                if (loan is null)
                {
                    return LoanOperationResultDto.Fail("NOT_FOUND", "Loan application not found.");
                }

                if (loan.Status != LoanStatus.Approved || loan.DisbursedAt.HasValue)
                {
                    return LoanOperationResultDto.Fail("INVALID_STATE", "Loan must be in Approved status and not previously disbursed.");
                }

                var customer = await _context.Users.AsNoTracking()
                    .FirstOrDefaultAsync(u => u.Id == loan.UserId, cancellationToken);
                if (customer is null || !customer.IsActive)
                {
                    return LoanOperationResultDto.Fail("INACTIVE_CUSTOMER", "Customer account is not active.");
                }

                if (!loan.DisbursementAccountId.HasValue)
                {
                    return LoanOperationResultDto.Fail("INVALID_ACCOUNT", "No disbursement account is linked to this loan.");
                }

                var account = await _context.BankAccounts
                    .FirstOrDefaultAsync(a => a.Id == loan.DisbursementAccountId.Value, cancellationToken);

                if (account is null || account.UserId != loan.UserId || account.Status != AccountStatus.Active)
                {
                    return LoanOperationResultDto.Fail("INVALID_ACCOUNT", "Disbursement account must be active and owned by the customer.");
                }

                var principal = loan.ApprovedAmount ?? loan.RequestedAmount;
                var emiPlan = _emiCalculator.Calculate(principal, loan.InterestRate, loan.TermMonths);
                var now = DateTime.UtcNow;

                var balanceBefore = account.Balance;
                var balanceAfter = balanceBefore + principal;
                account.Balance = balanceAfter;
                account.UpdatedAt = now;

                var reference = $"SB-LNDB-{now:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
                var ledgerEntry = new BankTransaction
                {
                    ReferenceNumber = reference,
                    BankAccountId = account.Id,
                    Type = TransactionType.LoanDisbursement,
                    Status = TransactionStatus.Completed,
                    Amount = principal,
                    BalanceBefore = balanceBefore,
                    BalanceAfter = balanceAfter,
                    Description = $"Loan disbursement for {loan.ApplicationNumber}",
                    CreatedAt = now,
                    CreatedByUserId = staffUserId
                };

                _context.BankTransactions.Add(ledgerEntry);

                loan.Status = LoanStatus.Active;
                loan.DisbursedAt = now;
                loan.OutstandingPrincipal = principal;
                loan.MonthlyInstallment = emiPlan.MonthlyEmi;

                var installments = emiPlan.Schedule.Select(item => new LoanInstallment
                {
                    LoanApplicationId = loan.Id,
                    InstallmentNumber = item.InstallmentNumber,
                    DueDateUtc = now.AddMonths(item.InstallmentNumber),
                    OpeningPrincipal = item.OpeningPrincipal,
                    PrincipalComponent = item.PrincipalComponent,
                    InterestComponent = item.InterestComponent,
                    TotalInstallment = item.TotalInstallment,
                    ClosingPrincipal = item.ClosingPrincipal,
                    Status = InstallmentStatus.Pending
                }).ToList();

                _context.LoanInstallments.AddRange(installments);
                await _context.SaveChangesAsync(cancellationToken);

                if (tx is not null)
                {
                    await tx.CommitAsync(cancellationToken);
                }

                if (_auditService is not null)
                {
                    await _auditService.LogAsync(staffUserId, null, "LOAN_DISBURSED", nameof(LoanApplication), loan.ApplicationNumber,
                        $"Disbursed {principal:F2} {account.Currency} to {account.AccountNumber} (Ref: {reference}).", null, cancellationToken);
                }

                if (_notificationService is not null)
                {
                    await _notificationService.CreateNotificationAsync(
                        loan.UserId,
                        "Loan Disbursed",
                        $"Your loan ({loan.ApplicationNumber}) of {account.Currency} {principal:N2} has been credited to {account.AccountNumber}.",
                        NotificationType.Success,
                        $"/Loan/Details/{loan.Id}",
                        cancellationToken);
                }

                return LoanOperationResultDto.Success(loan.Id, reference, principal, loan.OutstandingPrincipal);
            }
            catch (DbUpdateConcurrencyException ex)
            {
                if (tx is not null) await tx.RollbackAsync(cancellationToken);
                _logger.LogWarning(ex, "Concurrency conflict disbursing loan {LoanId}.", loanApplicationId);
                return LoanOperationResultDto.Fail("CONCURRENCY_CONFLICT", "Loan or account was modified concurrently. Please retry.");
            }
            catch (Exception ex)
            {
                if (tx is not null) await tx.RollbackAsync(cancellationToken);
                _logger.LogError(ex, "Disbursement failed for loan {LoanId}.", loanApplicationId);
                throw;
            }
        });
    }

    public async Task<LoanOperationResultDto> RepayAsync(
        LoanRepaymentRequestDto request,
        string actorUserId,
        bool isStaff,
        CancellationToken cancellationToken = default)
    {
        var idempotencyKey = string.IsNullOrWhiteSpace(request.IdempotencyKey) ? null : request.IdempotencyKey.Trim();
        if (idempotencyKey is not null)
        {
            var replay = await FindExistingRepaymentAsync(idempotencyKey, actorUserId, isStaff, cancellationToken);
            if (replay is not null) return replay;
        }

        var strategy = _context.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await BeginTransactionIfRelationalAsync(IsolationLevel.ReadCommitted, cancellationToken);
            try
            {
                if (idempotencyKey is not null)
                {
                    var replayInTx = await FindExistingRepaymentAsync(idempotencyKey, actorUserId, isStaff, cancellationToken);
                    if (replayInTx is not null) return replayInTx;
                }

                var loan = await _context.LoanApplications
                    .FirstOrDefaultAsync(l => l.Id == request.LoanApplicationId, cancellationToken);

                if (loan is null)
                {
                    return LoanOperationResultDto.Fail("NOT_FOUND", "Loan not found.");
                }

                if (!isStaff && loan.UserId != actorUserId)
                {
                    return LoanOperationResultDto.Fail("UNAUTHORIZED", "You are not authorized to repay this loan.");
                }

                if (loan.Status != LoanStatus.Active && loan.Status != LoanStatus.Disbursed)
                {
                    return LoanOperationResultDto.Fail("INVALID_STATE", $"Loan is not active for repayment (Status: {loan.Status}).");
                }

                var installmentQuery = _context.LoanInstallments
                    .Where(i => i.LoanApplicationId == loan.Id);

                LoanInstallment? installment = request.LoanInstallmentId.HasValue
                    ? await installmentQuery.FirstOrDefaultAsync(i => i.Id == request.LoanInstallmentId.Value, cancellationToken)
                    : await installmentQuery
                        .Where(i => i.Status != InstallmentStatus.Paid)
                        .OrderBy(i => i.InstallmentNumber)
                        .FirstOrDefaultAsync(cancellationToken);

                if (installment is null)
                {
                    return LoanOperationResultDto.Fail("NO_INSTALLMENT", "No unpaid installment found for this loan.");
                }

                if (installment.Status == InstallmentStatus.Paid)
                {
                    return LoanOperationResultDto.Fail("ALREADY_PAID", "This installment has already been paid.");
                }

                var account = await _context.BankAccounts
                    .FirstOrDefaultAsync(a => a.Id == request.SourceAccountId, cancellationToken);

                if (account is null)
                {
                    return LoanOperationResultDto.Fail("NOT_FOUND", "Source bank account not found.");
                }

                if (!isStaff && account.UserId != actorUserId)
                {
                    return LoanOperationResultDto.Fail("UNAUTHORIZED", "You are not authorized to debit this bank account.");
                }

                if (account.Status != AccountStatus.Active)
                {
                    return LoanOperationResultDto.Fail("ACCOUNT_INACTIVE", "Source bank account is not active.");
                }

                var minBalance = BankingRules.GetMinimumBalance(account.AccountType);
                if (account.Balance - installment.TotalInstallment < minBalance)
                {
                    return LoanOperationResultDto.Fail(
                        "INSUFFICIENT_BALANCE",
                        $"Insufficient balance to pay EMI of {installment.TotalInstallment:N2} {account.Currency}.");
                }

                var now = DateTime.UtcNow;
                var balanceBefore = account.Balance;
                var balanceAfter = balanceBefore - installment.TotalInstallment;
                account.Balance = balanceAfter;
                account.UpdatedAt = now;

                var reference = $"SB-EMI-{now:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
                var ledgerEntry = new BankTransaction
                {
                    ReferenceNumber = reference,
                    BankAccountId = account.Id,
                    Type = TransactionType.LoanRepayment,
                    Status = TransactionStatus.Completed,
                    Amount = installment.TotalInstallment,
                    BalanceBefore = balanceBefore,
                    BalanceAfter = balanceAfter,
                    Description = $"EMI #{installment.InstallmentNumber} repayment for {loan.ApplicationNumber}",
                    CreatedAt = now,
                    CreatedByUserId = actorUserId
                };

                _context.BankTransactions.Add(ledgerEntry);
                await _context.SaveChangesAsync(cancellationToken);

                installment.Status = InstallmentStatus.Paid;
                installment.PaidAtUtc = now;

                loan.OutstandingPrincipal = Math.Max(0m, loan.OutstandingPrincipal - installment.PrincipalComponent);
                if (loan.OutstandingPrincipal == 0m)
                {
                    loan.Status = LoanStatus.Paid;
                }

                var repayment = new LoanRepayment
                {
                    ReferenceNumber = reference,
                    IdempotencyKey = idempotencyKey,
                    LoanApplicationId = loan.Id,
                    LoanInstallmentId = installment.Id,
                    BankAccountId = account.Id,
                    BankTransactionId = ledgerEntry.Id,
                    PrincipalPaid = installment.PrincipalComponent,
                    InterestPaid = installment.InterestComponent,
                    TotalPaid = installment.TotalInstallment,
                    OutstandingAfter = loan.OutstandingPrincipal,
                    PaidByUserId = actorUserId,
                    PaidAtUtc = now
                };

                _context.LoanRepayments.Add(repayment);
                await _context.SaveChangesAsync(cancellationToken);

                if (tx is not null)
                {
                    await tx.CommitAsync(cancellationToken);
                }

                if (_auditService is not null)
                {
                    await _auditService.LogAsync(actorUserId, null, "LOAN_REPAYMENT", nameof(LoanRepayment), reference,
                        $"Paid EMI #{installment.InstallmentNumber} ({installment.TotalInstallment:F2}) for {loan.ApplicationNumber}.", null, cancellationToken);
                }

                if (_notificationService is not null)
                {
                    await _notificationService.CreateNotificationAsync(
                        loan.UserId,
                        "EMI Payment Processed",
                        $"EMI #{installment.InstallmentNumber} of {account.Currency} {installment.TotalInstallment:N2} for {loan.ApplicationNumber} was paid.",
                        NotificationType.Success,
                        $"/Loan/Details/{loan.Id}",
                        cancellationToken);
                }

                return LoanOperationResultDto.Success(loan.Id, reference, installment.TotalInstallment, loan.OutstandingPrincipal);
            }
            catch (DbUpdateConcurrencyException ex)
            {
                if (tx is not null) await tx.RollbackAsync(cancellationToken);
                _logger.LogWarning(ex, "Concurrency conflict during loan repayment for loan {LoanId}.", request.LoanApplicationId);
                return LoanOperationResultDto.Fail("CONCURRENCY_CONFLICT", "Concurrent update detected. Please retry.");
            }
            catch (DbUpdateException ex) when (IsDuplicateRepaymentViolation(ex))
            {
                if (tx is not null) await tx.RollbackAsync(cancellationToken);
                if (idempotencyKey is not null)
                {
                    var replay = await FindExistingRepaymentAsync(idempotencyKey, actorUserId, isStaff, cancellationToken);
                    if (replay is not null) return replay;
                }
                return LoanOperationResultDto.Fail("ALREADY_PAID", "Installment has already been paid.");
            }
            catch (Exception ex)
            {
                if (tx is not null) await tx.RollbackAsync(cancellationToken);
                _logger.LogError(ex, "Loan repayment failed for loan {LoanId}.", request.LoanApplicationId);
                throw;
            }
        });
    }

    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction?> BeginTransactionIfRelationalAsync(
        IsolationLevel isolationLevel,
        CancellationToken cancellationToken)
    {
        if (!_context.Database.IsRelational()) return null;
        return await _context.Database.BeginTransactionAsync(isolationLevel, cancellationToken);
    }

    private async Task<LoanOperationResultDto?> FindExistingRepaymentAsync(
        string idempotencyKey,
        string actorUserId,
        bool isStaff,
        CancellationToken cancellationToken)
    {
        var existing = await _context.LoanRepayments
            .AsNoTracking()
            .Include(r => r.LoanApplication)
            .FirstOrDefaultAsync(r => r.IdempotencyKey == idempotencyKey, cancellationToken);

        if (existing is null) return null;

        if (!isStaff && existing.LoanApplication?.UserId != actorUserId)
        {
            return LoanOperationResultDto.Fail("UNAUTHORIZED", "Idempotency key belongs to another user.");
        }

        return LoanOperationResultDto.Success(
            existing.LoanApplicationId,
            existing.ReferenceNumber,
            existing.TotalPaid,
            existing.OutstandingAfter,
            isDuplicateReplay: true);
    }

    private static LoanApplicationDto MapLoanDto(LoanApplication l) => new()
    {
        Id = l.Id,
        ApplicationNumber = l.ApplicationNumber,
        UserId = l.UserId,
        ApplicantName = l.User?.FullName ?? string.Empty,
        DisbursementAccountId = l.DisbursementAccountId,
        LoanType = l.LoanType,
        RequestedAmount = l.RequestedAmount,
        ApprovedAmount = l.ApprovedAmount,
        OutstandingPrincipal = l.OutstandingPrincipal,
        InterestRate = l.InterestRate,
        TermMonths = l.TermMonths,
        MonthlyInstallment = l.MonthlyInstallment,
        MonthlyIncome = l.MonthlyIncome,
        Purpose = l.Purpose,
        Status = l.Status,
        ReviewerNotes = l.ReviewerNotes,
        SubmittedAt = l.SubmittedAt,
        ReviewedAt = l.ReviewedAt,
        DisbursedAt = l.DisbursedAt
    };

    private static bool IsDuplicateRepaymentViolation(DbUpdateException ex)
    {
        var msg = ex.InnerException?.Message ?? string.Empty;
        return msg.Contains("IX_LoanRepayments_IdempotencyKey", StringComparison.OrdinalIgnoreCase) ||
               msg.Contains("IX_LoanRepayments_LoanInstallmentId", StringComparison.OrdinalIgnoreCase);
    }
}
