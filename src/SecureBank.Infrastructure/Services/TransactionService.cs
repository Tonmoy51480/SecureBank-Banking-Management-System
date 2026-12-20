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

public class TransactionService : ITransactionService
{
    private readonly ApplicationDbContext _context;
    private readonly ILogger<TransactionService> _logger;
    private readonly IAuditService? _auditService;
    private readonly INotificationService? _notificationService;

    public TransactionService(
        ApplicationDbContext context,
        ILogger<TransactionService> logger,
        IAuditService? auditService = null,
        INotificationService? notificationService = null)
    {
        _context = context;
        _logger = logger;
        _auditService = auditService;
        _notificationService = notificationService;
    }

    public async Task<TransactionResultDto> DepositAsync(
        TransactionRequestDto request,
        string actorUserId,
        bool isStaff,
        CancellationToken cancellationToken = default)
    {
        if (!TryValidateAmount(request.Amount, out var amountError))
        {
            return TransactionResultDto.Fail("INVALID_AMOUNT", amountError!);
        }

        var idempotencyKey = NormalizeIdempotencyKey(request.IdempotencyKey);
        if (idempotencyKey is not null)
        {
            var existing = await FindExistingByIdempotencyKeyAsync(idempotencyKey, actorUserId, isStaff, cancellationToken);
            if (existing is not null) return existing;
        }

        var strategy = _context.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await BeginTransactionIfRelationalAsync(IsolationLevel.ReadCommitted, cancellationToken);
            try
            {
                if (idempotencyKey is not null)
                {
                    var existingInTx = await FindExistingByIdempotencyKeyAsync(idempotencyKey, actorUserId, isStaff, cancellationToken);
                    if (existingInTx is not null) return existingInTx;
                }

                var account = await _context.BankAccounts
                    .FirstOrDefaultAsync(a => a.Id == request.AccountId, cancellationToken);

                if (account is null)
                {
                    return TransactionResultDto.Fail("NOT_FOUND", "Destination account was not found.");
                }

                if (!isStaff && account.UserId != actorUserId)
                {
                    return TransactionResultDto.Fail("UNAUTHORIZED", "You are not authorized to deposit to this account.");
                }

                if (account.Status != AccountStatus.Active)
                {
                    return TransactionResultDto.Fail("ACCOUNT_INACTIVE", "Destination account is not active.");
                }

                var now = DateTime.UtcNow;
                var balanceBefore = account.Balance;
                var balanceAfter = balanceBefore + amount(request.Amount);

                account.Balance = balanceAfter;
                account.UpdatedAt = now;

                var reference = GenerateReference("DEP");
                var ledgerEntry = new BankTransaction
                {
                    ReferenceNumber = reference,
                    IdempotencyKey = idempotencyKey,
                    BankAccountId = account.Id,
                    Type = TransactionType.Deposit,
                    Status = TransactionStatus.Completed,
                    Amount = amount(request.Amount),
                    BalanceBefore = balanceBefore,
                    BalanceAfter = balanceAfter,
                    Description = string.IsNullOrWhiteSpace(request.Description) ? "Cash/Online Deposit" : request.Description.Trim(),
                    CreatedAt = now,
                    CreatedByUserId = actorUserId
                };

                _context.BankTransactions.Add(ledgerEntry);
                await _context.SaveChangesAsync(cancellationToken);

                if (tx is not null)
                {
                    await tx.CommitAsync(cancellationToken);
                }

                await EmitPostCommitEventsAsync(
                    actorUserId,
                    "DEPOSIT",
                    reference,
                    $"Deposited {ledgerEntry.Amount:F2} {account.Currency} into {account.AccountNumber}",
                    account.UserId,
                    "Deposit Received",
                    $"Your account {account.AccountNumber} was credited with {account.Currency} {ledgerEntry.Amount:N2} (Ref: {reference}).",
                    NotificationType.Success,
                    cancellationToken);

                return TransactionResultDto.Success(reference, ledgerEntry.Amount, balanceBefore, balanceAfter, now);
            }
            catch (DbUpdateConcurrencyException ex)
            {
                if (tx is not null) await tx.RollbackAsync(cancellationToken);
                _logger.LogWarning(ex, "Concurrency conflict during deposit on account {AccountId}.", request.AccountId);
                return TransactionResultDto.Fail("CONCURRENCY_CONFLICT", "The account was updated concurrently. Please retry.");
            }
            catch (DbUpdateException ex) when (idempotencyKey is not null && IsIdempotencyViolation(ex))
            {
                if (tx is not null) await tx.RollbackAsync(cancellationToken);
                var replay = await FindExistingByIdempotencyKeyAsync(idempotencyKey, actorUserId, isStaff, cancellationToken);
                return replay ?? TransactionResultDto.Fail("DUPLICATE_REQUEST", "Duplicate transaction detected.");
            }
            catch (Exception ex)
            {
                if (tx is not null) await tx.RollbackAsync(cancellationToken);
                _logger.LogError(ex, "Deposit failed for account {AccountId}.", request.AccountId);
                throw;
            }
        });
    }

    public async Task<TransactionResultDto> WithdrawAsync(
        TransactionRequestDto request,
        string actorUserId,
        bool isStaff,
        CancellationToken cancellationToken = default)
    {
        if (!TryValidateAmount(request.Amount, out var amountError))
        {
            return TransactionResultDto.Fail("INVALID_AMOUNT", amountError!);
        }

        var idempotencyKey = NormalizeIdempotencyKey(request.IdempotencyKey);
        if (idempotencyKey is not null)
        {
            var existing = await FindExistingByIdempotencyKeyAsync(idempotencyKey, actorUserId, isStaff, cancellationToken);
            if (existing is not null) return existing;
        }

        var strategy = _context.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await BeginTransactionIfRelationalAsync(IsolationLevel.ReadCommitted, cancellationToken);
            try
            {
                if (idempotencyKey is not null)
                {
                    var existingInTx = await FindExistingByIdempotencyKeyAsync(idempotencyKey, actorUserId, isStaff, cancellationToken);
                    if (existingInTx is not null) return existingInTx;
                }

                var account = await _context.BankAccounts
                    .FirstOrDefaultAsync(a => a.Id == request.AccountId, cancellationToken);

                if (account is null)
                {
                    return TransactionResultDto.Fail("NOT_FOUND", "Account was not found.");
                }

                if (!isStaff && account.UserId != actorUserId)
                {
                    return TransactionResultDto.Fail("UNAUTHORIZED", "You are not authorized to withdraw from this account.");
                }

                if (account.Status != AccountStatus.Active)
                {
                    return TransactionResultDto.Fail("ACCOUNT_INACTIVE", "Account is not active.");
                }

                var withdrawAmount = amount(request.Amount);
                var minBalance = BankingRules.GetMinimumBalance(account.AccountType);
                if (account.Balance - withdrawAmount < minBalance)
                {
                    return TransactionResultDto.Fail(
                        "INSUFFICIENT_BALANCE",
                        $"Insufficient balance. Minimum required balance for {account.AccountType} is {minBalance:N2} {account.Currency}.");
                }

                var dailyUsed = await GetTodayDebitTotalAsync(account.Id, cancellationToken);
                if (dailyUsed + withdrawAmount > BankingRules.DailyWithdrawalLimit)
                {
                    return TransactionResultDto.Fail(
                        "LIMIT_EXCEEDED",
                        $"Daily withdrawal limit of {BankingRules.DailyWithdrawalLimit:N2} {account.Currency} exceeded.");
                }

                var now = DateTime.UtcNow;
                var balanceBefore = account.Balance;
                var balanceAfter = balanceBefore - withdrawAmount;

                account.Balance = balanceAfter;
                account.UpdatedAt = now;

                var reference = GenerateReference("WDR");
                var ledgerEntry = new BankTransaction
                {
                    ReferenceNumber = reference,
                    IdempotencyKey = idempotencyKey,
                    BankAccountId = account.Id,
                    Type = TransactionType.Withdrawal,
                    Status = TransactionStatus.Completed,
                    Amount = withdrawAmount,
                    BalanceBefore = balanceBefore,
                    BalanceAfter = balanceAfter,
                    Description = string.IsNullOrWhiteSpace(request.Description) ? "Account Withdrawal" : request.Description.Trim(),
                    CreatedAt = now,
                    CreatedByUserId = actorUserId
                };

                _context.BankTransactions.Add(ledgerEntry);
                await _context.SaveChangesAsync(cancellationToken);

                if (tx is not null)
                {
                    await tx.CommitAsync(cancellationToken);
                }

                await EmitPostCommitEventsAsync(
                    actorUserId,
                    "WITHDRAWAL",
                    reference,
                    $"Withdrew {withdrawAmount:F2} {account.Currency} from {account.AccountNumber}",
                    account.UserId,
                    "Withdrawal Processed",
                    $"Your account {account.AccountNumber} was debited {account.Currency} {withdrawAmount:N2} (Ref: {reference}).",
                    NotificationType.Info,
                    cancellationToken);

                return TransactionResultDto.Success(reference, withdrawAmount, balanceBefore, balanceAfter, now);
            }
            catch (DbUpdateConcurrencyException ex)
            {
                if (tx is not null) await tx.RollbackAsync(cancellationToken);
                _logger.LogWarning(ex, "Concurrency conflict during withdrawal on account {AccountId}.", request.AccountId);
                return TransactionResultDto.Fail("CONCURRENCY_CONFLICT", "The account was updated concurrently. Please retry.");
            }
            catch (DbUpdateException ex) when (idempotencyKey is not null && IsIdempotencyViolation(ex))
            {
                if (tx is not null) await tx.RollbackAsync(cancellationToken);
                var replay = await FindExistingByIdempotencyKeyAsync(idempotencyKey, actorUserId, isStaff, cancellationToken);
                return replay ?? TransactionResultDto.Fail("DUPLICATE_REQUEST", "Duplicate transaction detected.");
            }
            catch (Exception ex)
            {
                if (tx is not null) await tx.RollbackAsync(cancellationToken);
                _logger.LogError(ex, "Withdrawal failed for account {AccountId}.", request.AccountId);
                throw;
            }
        });
    }

    public async Task<TransactionResultDto> TransferAsync(
        TransactionRequestDto request,
        string actorUserId,
        bool isStaff,
        CancellationToken cancellationToken = default)
    {
        if (!TryValidateAmount(request.Amount, out var amountError))
        {
            return TransactionResultDto.Fail("INVALID_AMOUNT", amountError!);
        }

        var idempotencyKey = NormalizeIdempotencyKey(request.IdempotencyKey);
        if (idempotencyKey is not null)
        {
            var existing = await FindExistingByIdempotencyKeyAsync(idempotencyKey, actorUserId, isStaff, cancellationToken);
            if (existing is not null) return existing;
        }

        var strategy = _context.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await BeginTransactionIfRelationalAsync(IsolationLevel.ReadCommitted, cancellationToken);
            try
            {
                if (idempotencyKey is not null)
                {
                    var existingInTx = await FindExistingByIdempotencyKeyAsync(idempotencyKey, actorUserId, isStaff, cancellationToken);
                    if (existingInTx is not null) return existingInTx;
                }

                int? destId = request.DestinationAccountId;
                if (!destId.HasValue && !string.IsNullOrWhiteSpace(request.DestinationAccountNumber))
                {
                    var destNumber = request.DestinationAccountNumber.Trim();
                    destId = await _context.BankAccounts
                        .Where(a => a.AccountNumber == destNumber)
                        .Select(a => (int?)a.Id)
                        .FirstOrDefaultAsync(cancellationToken);
                }

                if (!destId.HasValue)
                {
                    return TransactionResultDto.Fail("NOT_FOUND", "Destination account was not found.");
                }

                if (request.AccountId == destId.Value)
                {
                    return TransactionResultDto.Fail("SAME_ACCOUNT", "Source and destination accounts cannot be the same.");
                }

                // Consistent lock ordering by ascending AccountId to prevent deadlocks.
                var firstId = Math.Min(request.AccountId, destId.Value);
                var secondId = Math.Max(request.AccountId, destId.Value);

                var firstAccount = await LoadAccountForUpdateAsync(firstId, cancellationToken);
                var secondAccount = await LoadAccountForUpdateAsync(secondId, cancellationToken);

                var source = firstAccount?.Id == request.AccountId ? firstAccount : secondAccount;
                var destination = firstAccount?.Id == destId.Value ? firstAccount : secondAccount;

                if (source is null)
                {
                    return TransactionResultDto.Fail("NOT_FOUND", "Source account was not found.");
                }

                if (destination is null)
                {
                    return TransactionResultDto.Fail("NOT_FOUND", "Destination account was not found.");
                }

                if (!isStaff && source.UserId != actorUserId)
                {
                    return TransactionResultDto.Fail("UNAUTHORIZED", "You are not authorized to transfer from this account.");
                }

                if (source.Status != AccountStatus.Active)
                {
                    return TransactionResultDto.Fail("ACCOUNT_INACTIVE", "Source account is not active.");
                }

                if (destination.Status != AccountStatus.Active)
                {
                    return TransactionResultDto.Fail("ACCOUNT_INACTIVE", "Destination account is not active.");
                }

                var transferAmount = amount(request.Amount);
                var minBalance = BankingRules.GetMinimumBalance(source.AccountType);
                if (source.Balance - transferAmount < minBalance)
                {
                    return TransactionResultDto.Fail(
                        "INSUFFICIENT_BALANCE",
                        $"Insufficient balance. Minimum required balance for {source.AccountType} is {minBalance:N2} {source.Currency}.");
                }

                var dailyUsed = await GetTodayDebitTotalAsync(source.Id, cancellationToken);
                if (dailyUsed + transferAmount > BankingRules.DailyWithdrawalLimit)
                {
                    return TransactionResultDto.Fail(
                        "LIMIT_EXCEEDED",
                        $"Daily debit limit of {BankingRules.DailyWithdrawalLimit:N2} {source.Currency} exceeded.");
                }

                var now = DateTime.UtcNow;
                var sourceBefore = source.Balance;
                var sourceAfter = sourceBefore - transferAmount;
                var destBefore = destination.Balance;
                var destAfter = destBefore + transferAmount;

                source.Balance = sourceAfter;
                source.UpdatedAt = now;
                destination.Balance = destAfter;
                destination.UpdatedAt = now;

                var baseRef = GenerateReference("TRF");
                var outRef = $"{baseRef}-OUT";
                var inRef = $"{baseRef}-IN";
                var description = string.IsNullOrWhiteSpace(request.Description)
                    ? $"Fund transfer to {destination.AccountNumber}"
                    : request.Description.Trim();

                var debitEntry = new BankTransaction
                {
                    ReferenceNumber = outRef,
                    IdempotencyKey = idempotencyKey,
                    BankAccountId = source.Id,
                    CounterpartyAccountId = destination.Id,
                    CounterpartyAccountNumber = destination.AccountNumber,
                    Type = TransactionType.TransferOut,
                    Status = TransactionStatus.Completed,
                    Amount = transferAmount,
                    BalanceBefore = sourceBefore,
                    BalanceAfter = sourceAfter,
                    Description = description,
                    CreatedAt = now,
                    CreatedByUserId = actorUserId
                };

                var creditEntry = new BankTransaction
                {
                    ReferenceNumber = inRef,
                    IdempotencyKey = null,
                    BankAccountId = destination.Id,
                    CounterpartyAccountId = source.Id,
                    CounterpartyAccountNumber = source.AccountNumber,
                    Type = TransactionType.TransferIn,
                    Status = TransactionStatus.Completed,
                    Amount = transferAmount,
                    BalanceBefore = destBefore,
                    BalanceAfter = destAfter,
                    Description = $"Transfer received from {source.AccountNumber}",
                    CreatedAt = now,
                    CreatedByUserId = actorUserId
                };

                _context.BankTransactions.AddRange(debitEntry, creditEntry);
                await _context.SaveChangesAsync(cancellationToken);

                if (tx is not null)
                {
                    await tx.CommitAsync(cancellationToken);
                }

                await EmitTransferPostCommitEventsAsync(
                    actorUserId,
                    outRef,
                    transferAmount,
                    source.Currency,
                    source.UserId,
                    source.AccountNumber,
                    destination.UserId,
                    destination.AccountNumber,
                    cancellationToken);

                return TransactionResultDto.Success(outRef, transferAmount, sourceBefore, sourceAfter, now);
            }
            catch (DbUpdateConcurrencyException ex)
            {
                if (tx is not null) await tx.RollbackAsync(cancellationToken);
                _logger.LogWarning(ex, "Concurrency conflict during transfer from {SourceId}.", request.AccountId);
                return TransactionResultDto.Fail("CONCURRENCY_CONFLICT", "One of the accounts was modified concurrently. Please retry.");
            }
            catch (DbUpdateException ex) when (idempotencyKey is not null && IsIdempotencyViolation(ex))
            {
                if (tx is not null) await tx.RollbackAsync(cancellationToken);
                var replay = await FindExistingByIdempotencyKeyAsync(idempotencyKey, actorUserId, isStaff, cancellationToken);
                return replay ?? TransactionResultDto.Fail("DUPLICATE_REQUEST", "Duplicate transfer detected.");
            }
            catch (Exception ex)
            {
                if (tx is not null) await tx.RollbackAsync(cancellationToken);
                _logger.LogError(ex, "Transfer failed from {SourceId}.", request.AccountId);
                throw;
            }
        });
    }

    public async Task<AccountBalanceDto?> GetBalanceAsync(
        int accountId,
        string actorUserId,
        bool isStaff,
        CancellationToken cancellationToken = default)
    {
        var query = _context.BankAccounts.AsNoTracking().Where(a => a.Id == accountId);
        if (!isStaff)
        {
            query = query.Where(a => a.UserId == actorUserId);
        }

        var account = await query.FirstOrDefaultAsync(cancellationToken);
        if (account is null) return null;

        return new AccountBalanceDto
        {
            AccountId = account.Id,
            AccountNumber = account.AccountNumber,
            AccountType = account.AccountType,
            Status = account.Status,
            Balance = account.Balance,
            Currency = account.Currency,
            MinimumBalance = BankingRules.GetMinimumBalance(account.AccountType),
            DailyWithdrawalLimit = BankingRules.DailyWithdrawalLimit
        };
    }

    public async Task<IReadOnlyList<AccountBalanceDto>> GetCustomerAccountsAsync(
        string customerUserId,
        CancellationToken cancellationToken = default)
    {
        var accounts = await _context.BankAccounts
            .AsNoTracking()
            .Where(a => a.UserId == customerUserId)
            .OrderBy(a => a.Id)
            .ToListAsync(cancellationToken);

        return accounts.Select(a => new AccountBalanceDto
        {
            AccountId = a.Id,
            AccountNumber = a.AccountNumber,
            AccountType = a.AccountType,
            Status = a.Status,
            Balance = a.Balance,
            Currency = a.Currency,
            MinimumBalance = BankingRules.GetMinimumBalance(a.AccountType),
            DailyWithdrawalLimit = BankingRules.DailyWithdrawalLimit
        }).ToList();
    }

    public async Task<PagedResultDto<TransactionLedgerItemDto>> GetTransactionHistoryAsync(
        TransactionHistoryFilterDto filter,
        string actorUserId,
        bool isStaff,
        CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);

        var query = _context.BankTransactions
            .AsNoTracking()
            .Include(t => t.BankAccount)
            .AsQueryable();

        if (!isStaff)
        {
            query = query.Where(t => t.BankAccount != null && t.BankAccount.UserId == actorUserId);
        }

        if (filter.AccountId.HasValue)
        {
            query = query.Where(t => t.BankAccountId == filter.AccountId.Value);
        }

        if (filter.FromDateUtc.HasValue)
        {
            query = query.Where(t => t.CreatedAt >= filter.FromDateUtc.Value);
        }

        if (filter.ToDateUtc.HasValue)
        {
            query = query.Where(t => t.CreatedAt <= filter.ToDateUtc.Value);
        }

        if (filter.Type.HasValue)
        {
            query = query.Where(t => t.Type == filter.Type.Value);
        }

        if (!string.IsNullOrWhiteSpace(filter.ReferenceSearch))
        {
            var term = filter.ReferenceSearch.Trim();
            query = query.Where(t => t.ReferenceNumber.Contains(term));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(t => t.CreatedAt)
            .ThenByDescending(t => t.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(t => new TransactionLedgerItemDto
            {
                Id = t.Id,
                ReferenceNumber = t.ReferenceNumber,
                BankAccountId = t.BankAccountId,
                AccountNumber = t.BankAccount != null ? t.BankAccount.AccountNumber : string.Empty,
                CounterpartyAccountNumber = t.CounterpartyAccountNumber,
                Type = t.Type,
                Status = t.Status,
                Amount = t.Amount,
                BalanceBefore = t.BalanceBefore,
                BalanceAfter = t.BalanceAfter,
                Description = t.Description,
                CreatedAt = t.CreatedAt
            })
            .ToListAsync(cancellationToken);

        return new PagedResultDto<TransactionLedgerItemDto>
        {
            Items = items,
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize
        };
    }

    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction?> BeginTransactionIfRelationalAsync(
        IsolationLevel isolationLevel,
        CancellationToken cancellationToken)
    {
        if (!_context.Database.IsRelational())
        {
            return null;
        }

        return await _context.Database.BeginTransactionAsync(isolationLevel, cancellationToken);
    }

    private async Task<BankAccount?> LoadAccountForUpdateAsync(int accountId, CancellationToken cancellationToken)
    {
        if (_context.Database.IsSqlServer())
        {
            return await _context.BankAccounts
                .FromSqlInterpolated($"SELECT * FROM [BankAccounts] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {accountId}")
                .FirstOrDefaultAsync(cancellationToken);
        }

        return await _context.BankAccounts.FirstOrDefaultAsync(a => a.Id == accountId, cancellationToken);
    }

    private async Task<decimal> GetTodayDebitTotalAsync(int accountId, CancellationToken cancellationToken)
    {
        var todayStart = DateTime.UtcNow.Date;
        var tomorrowStart = todayStart.AddDays(1);

        return await _context.BankTransactions
            .AsNoTracking()
            .Where(t => t.BankAccountId == accountId
                        && t.Status == TransactionStatus.Completed
                        && (t.Type == TransactionType.Withdrawal || t.Type == TransactionType.TransferOut)
                        && t.CreatedAt >= todayStart
                        && t.CreatedAt < tomorrowStart)
            .SumAsync(t => (decimal?)t.Amount, cancellationToken) ?? 0m;
    }

    private async Task<TransactionResultDto?> FindExistingByIdempotencyKeyAsync(
        string idempotencyKey,
        string actorUserId,
        bool isStaff,
        CancellationToken cancellationToken)
    {
        var existing = await _context.BankTransactions
            .AsNoTracking()
            .Include(t => t.BankAccount)
            .FirstOrDefaultAsync(t => t.IdempotencyKey == idempotencyKey, cancellationToken);

        if (existing is null) return null;

        if (!isStaff && existing.BankAccount?.UserId != actorUserId)
        {
            return TransactionResultDto.Fail("UNAUTHORIZED", "Idempotency key belongs to another user's transaction.");
        }

        return TransactionResultDto.Success(
            existing.ReferenceNumber,
            existing.Amount,
            existing.BalanceBefore,
            existing.BalanceAfter,
            existing.CreatedAt,
            isDuplicateReplay: true);
    }

    private static bool TryValidateAmount(decimal rawAmount, out string? error)
    {
        if (rawAmount <= 0m)
        {
            error = "Transaction amount must be greater than zero.";
            return false;
        }

        if (rawAmount > BankingRules.MaxSingleTransactionAmount)
        {
            error = $"Transaction amount cannot exceed {BankingRules.MaxSingleTransactionAmount:N2}.";
            return false;
        }

        if (decimal.Round(rawAmount, 2) != rawAmount)
        {
            error = "Transaction amount cannot have more than 2 decimal places.";
            return false;
        }

        error = null;
        return true;
    }

    private static decimal amount(decimal rawAmount) => decimal.Round(rawAmount, 2, MidpointRounding.ToEven);

    private static string? NormalizeIdempotencyKey(string? key)
        => string.IsNullOrWhiteSpace(key) ? null : key.Trim();

    private static string GenerateReference(string prefix)
        => $"SB-{prefix}-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";

    private async Task EmitPostCommitEventsAsync(
        string actorUserId,
        string action,
        string reference,
        string auditDetails,
        string targetUserId,
        string notifTitle,
        string notifMessage,
        NotificationType notifType,
        CancellationToken cancellationToken)
    {
        if (_auditService is not null)
        {
            await _auditService.LogAsync(actorUserId, null, action, nameof(BankTransaction), reference, auditDetails, null, cancellationToken);
        }

        if (_notificationService is not null)
        {
            await _notificationService.CreateNotificationAsync(targetUserId, notifTitle, notifMessage, notifType, "/Transactions/History", cancellationToken);
        }
    }

    private async Task EmitTransferPostCommitEventsAsync(
        string actorUserId,
        string outRef,
        decimal transferAmount,
        string currency,
        string sourceUserId,
        string sourceAccountNumber,
        string destUserId,
        string destAccountNumber,
        CancellationToken cancellationToken)
    {
        if (_auditService is not null)
        {
            await _auditService.LogAsync(
                actorUserId,
                null,
                "FUND_TRANSFER",
                nameof(BankTransaction),
                outRef,
                $"Transferred {transferAmount:F2} {currency} from {sourceAccountNumber} to {destAccountNumber}",
                null,
                cancellationToken);
        }

        if (_notificationService is not null)
        {
            await _notificationService.CreateNotificationAsync(
                sourceUserId,
                "Transfer Sent",
                $"You sent {currency} {transferAmount:N2} from {sourceAccountNumber} to {destAccountNumber} (Ref: {outRef}).",
                NotificationType.Info,
                "/Transactions/History",
                cancellationToken);

            await _notificationService.CreateNotificationAsync(
                destUserId,
                "Transfer Received",
                $"You received {currency} {transferAmount:N2} into {destAccountNumber} from {sourceAccountNumber} (Ref: {outRef}).",
                NotificationType.Success,
                "/Transactions/History",
                cancellationToken);
        }
    }

    private static bool IsIdempotencyViolation(DbUpdateException ex)
        => ex.InnerException?.Message.Contains("IX_BankTransactions_IdempotencyKey", StringComparison.OrdinalIgnoreCase) == true;
}
