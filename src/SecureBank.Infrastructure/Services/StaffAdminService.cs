using System.Globalization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SecureBank.Core.Constants;
using SecureBank.Core.DTOs;
using SecureBank.Core.Entities;
using SecureBank.Core.Enums;
using SecureBank.Core.Interfaces;
using SecureBank.Infrastructure.Data;

namespace SecureBank.Infrastructure.Services;

public class StaffAdminService : IStaffAdminService
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IAuditService _auditService;

    public StaffAdminService(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        IAuditService auditService)
    {
        _context = context;
        _userManager = userManager;
        _auditService = auditService;
    }

    public async Task<PagedResultDto<StaffCustomerSummaryDto>> GetCustomersAsync(
        string? search,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 100);

        var customerRoleId = await _context.Roles
            .Where(r => r.Name == AppRoles.Customer)
            .Select(r => r.Id)
            .FirstOrDefaultAsync(cancellationToken);

        var query = _context.Users
            .AsNoTracking()
            .Where(u => _context.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == customerRoleId));

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(u =>
                u.FullName.Contains(term) ||
                (u.Email != null && u.Email.Contains(term)) ||
                (u.PhoneNumber != null && u.PhoneNumber.Contains(term)));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var users = await query
            .OrderByDescending(u => u.CreatedAt)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .Select(u => new StaffCustomerSummaryDto
            {
                UserId = u.Id,
                FullName = u.FullName,
                Email = u.Email ?? string.Empty,
                PhoneNumber = u.PhoneNumber,
                City = u.City,
                KycVerified = u.KycVerified,
                IsActive = u.IsActive,
                CreatedAt = u.CreatedAt,
                AccountCount = u.BankAccounts.Count,
                TotalBalance = u.BankAccounts.Sum(a => (decimal?)a.Balance) ?? 0m
            })
            .ToListAsync(cancellationToken);

        return new PagedResultDto<StaffCustomerSummaryDto>
        {
            Items = users,
            TotalCount = totalCount,
            Page = safePage,
            PageSize = safeSize
        };
    }

    public async Task<(StaffCustomerSummaryDto Customer, IReadOnlyList<StaffAccountSummaryDto> Accounts)?> GetCustomerDetailsAsync(
        string customerUserId,
        CancellationToken cancellationToken = default)
    {
        var user = await _context.Users
            .AsNoTracking()
            .Include(u => u.BankAccounts)
            .FirstOrDefaultAsync(u => u.Id == customerUserId, cancellationToken);

        if (user is null) return null;

        var roles = await _userManager.GetRolesAsync(user);
        if (!roles.Contains(AppRoles.Customer))
        {
            return null;
        }

        var summary = new StaffCustomerSummaryDto
        {
            UserId = user.Id,
            FullName = user.FullName,
            Email = user.Email ?? string.Empty,
            PhoneNumber = user.PhoneNumber,
            City = user.City,
            KycVerified = user.KycVerified,
            IsActive = user.IsActive,
            CreatedAt = user.CreatedAt,
            AccountCount = user.BankAccounts.Count,
            TotalBalance = user.BankAccounts.Sum(a => a.Balance)
        };

        var accounts = user.BankAccounts
            .OrderBy(a => a.Id)
            .Select(a => new StaffAccountSummaryDto
            {
                AccountId = a.Id,
                MaskedAccountNumber = MaskAccountNumber(a.AccountNumber),
                OwnerUserId = user.Id,
                OwnerName = user.FullName,
                OwnerEmail = user.Email ?? string.Empty,
                AccountType = a.AccountType,
                Status = a.Status,
                Balance = a.Balance,
                Currency = a.Currency,
                BranchCode = a.BranchCode,
                OpenedAt = a.OpenedAt
            })
            .ToList();

        return (summary, accounts);
    }

    public async Task<PagedResultDto<StaffAccountSummaryDto>> GetAccountsAsync(
        string? search,
        AccountType? accountType,
        AccountStatus? status,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 100);

        var query = _context.BankAccounts
            .AsNoTracking()
            .Include(a => a.User)
            .AsQueryable();

        if (accountType.HasValue)
        {
            query = query.Where(a => a.AccountType == accountType.Value);
        }

        if (status.HasValue)
        {
            query = query.Where(a => a.Status == status.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(a =>
                a.AccountNumber.Contains(term) ||
                (a.User != null && (a.User.FullName.Contains(term) || (a.User.Email != null && a.User.Email.Contains(term)))));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderByDescending(a => a.OpenedAt)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .Select(a => new
            {
                a.Id,
                a.AccountNumber,
                a.UserId,
                OwnerName = a.User != null ? a.User.FullName : "Customer",
                OwnerEmail = a.User != null ? (a.User.Email ?? "") : "",
                a.AccountType,
                a.Status,
                a.Balance,
                a.Currency,
                a.BranchCode,
                a.OpenedAt
            })
            .ToListAsync(cancellationToken);

        var items = rows.Select(a => new StaffAccountSummaryDto
        {
            AccountId = a.Id,
            MaskedAccountNumber = MaskAccountNumber(a.AccountNumber),
            OwnerUserId = a.UserId,
            OwnerName = a.OwnerName,
            OwnerEmail = a.OwnerEmail,
            AccountType = a.AccountType,
            Status = a.Status,
            Balance = a.Balance,
            Currency = a.Currency,
            BranchCode = a.BranchCode,
            OpenedAt = a.OpenedAt
        }).ToList();

        return new PagedResultDto<StaffAccountSummaryDto>
        {
            Items = items,
            TotalCount = totalCount,
            Page = safePage,
            PageSize = safeSize
        };
    }

    public async Task<AdminOperationResultDto> SetAccountStatusAsync(
        int accountId,
        AccountStatus newStatus,
        string adminUserId,
        string? adminEmail,
        CancellationToken cancellationToken = default)
    {
        var account = await _context.BankAccounts.FirstOrDefaultAsync(a => a.Id == accountId, cancellationToken);
        if (account is null) return AdminOperationResultDto.Fail("Bank account not found.");

        if (account.Status == newStatus)
        {
            return AdminOperationResultDto.Fail($"Account is already {newStatus}.");
        }

        var oldStatus = account.Status;
        account.Status = newStatus;
        account.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync(cancellationToken);

        await _auditService.LogAsync(
            adminUserId,
            adminEmail,
            "ACCOUNT_STATUS_CHANGED",
            nameof(BankAccount),
            MaskAccountNumber(account.AccountNumber),
            $"Account #{account.Id} status changed from {oldStatus} to {newStatus}.",
            null,
            cancellationToken);

        return AdminOperationResultDto.Ok();
    }

    public async Task<PagedResultDto<AdminUserDto>> GetUsersAsync(
        string? search,
        string? roleFilter,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 100);

        var query = _context.Users.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(roleFilter))
        {
            var roleId = await _context.Roles
                .Where(r => r.Name == roleFilter.Trim())
                .Select(r => r.Id)
                .FirstOrDefaultAsync(cancellationToken);

            if (roleId is not null)
            {
                query = query.Where(u => _context.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == roleId));
            }
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(u =>
                u.FullName.Contains(term) ||
                (u.Email != null && u.Email.Contains(term)));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var users = await query
            .OrderByDescending(u => u.CreatedAt)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .Select(u => new
            {
                u.Id,
                u.FullName,
                u.Email,
                u.PhoneNumber,
                u.IsActive,
                u.KycVerified,
                u.CreatedAt,
                AccountCount = u.BankAccounts.Count,
                Role = _context.UserRoles
                    .Where(ur => ur.UserId == u.Id)
                    .Join(_context.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r.Name)
                    .FirstOrDefault() ?? "Unassigned"
            })
            .ToListAsync(cancellationToken);

        return new PagedResultDto<AdminUserDto>
        {
            Items = users.Select(u => new AdminUserDto
            {
                UserId = u.Id,
                FullName = u.FullName,
                Email = u.Email ?? string.Empty,
                PhoneNumber = u.PhoneNumber,
                Role = u.Role,
                IsActive = u.IsActive,
                KycVerified = u.KycVerified,
                CreatedAt = u.CreatedAt,
                AccountCount = u.AccountCount
            }).ToList(),
            TotalCount = totalCount,
            Page = safePage,
            PageSize = safeSize
        };
    }

    public async Task<AdminOperationResultDto> SetUserActiveStatusAsync(
        string targetUserId,
        bool isActive,
        string actorAdminId,
        string? actorAdminEmail,
        CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByIdAsync(targetUserId);
        if (user is null) return AdminOperationResultDto.Fail("User not found.");

        if (!isActive)
        {
            if (user.Id == actorAdminId)
            {
                return AdminOperationResultDto.Fail("Administrators cannot deactivate their own account.");
            }

            if (await _userManager.IsInRoleAsync(user, AppRoles.Admin) &&
                await CountActiveAdminsExcludingAsync(user.Id, cancellationToken) == 0)
            {
                return AdminOperationResultDto.Fail("Cannot deactivate the last active administrator.");
            }
        }

        user.IsActive = isActive;
        var update = await _userManager.UpdateAsync(user);
        if (!update.Succeeded)
        {
            return AdminOperationResultDto.Fail(string.Join("; ", update.Errors.Select(e => e.Description)));
        }

        await _auditService.LogAsync(
            actorAdminId,
            actorAdminEmail,
            isActive ? "USER_ACTIVATED" : "USER_DEACTIVATED",
            nameof(ApplicationUser),
            user.Id,
            $"User {user.Email} active status set to {isActive}.",
            null,
            cancellationToken);

        return AdminOperationResultDto.Ok();
    }

    public async Task<AdminOperationResultDto> ChangeUserRoleAsync(
        string targetUserId,
        string newRole,
        string actorAdminId,
        string? actorAdminEmail,
        CancellationToken cancellationToken = default)
    {
        if (!AppRoles.All.Contains(newRole))
        {
            return AdminOperationResultDto.Fail("Invalid role specified.");
        }

        var user = await _userManager.FindByIdAsync(targetUserId);
        if (user is null) return AdminOperationResultDto.Fail("User not found.");

        var currentRoles = await _userManager.GetRolesAsync(user);
        if (currentRoles.Contains(AppRoles.Admin) && newRole != AppRoles.Admin)
        {
            if (user.Id == actorAdminId)
            {
                return AdminOperationResultDto.Fail("Administrators cannot remove their own Admin role.");
            }

            if (await CountActiveAdminsExcludingAsync(user.Id, cancellationToken) == 0)
            {
                return AdminOperationResultDto.Fail("Cannot demote the last active administrator.");
            }
        }

        if (currentRoles.Count > 0)
        {
            var removeResult = await _userManager.RemoveFromRolesAsync(user, currentRoles);
            if (!removeResult.Succeeded)
            {
                return AdminOperationResultDto.Fail("Unable to update existing user roles.");
            }
        }

        var addResult = await _userManager.AddToRoleAsync(user, newRole);
        if (!addResult.Succeeded)
        {
            return AdminOperationResultDto.Fail("Unable to assign the selected role.");
        }

        await _auditService.LogAsync(
            actorAdminId,
            actorAdminEmail,
            "USER_ROLE_CHANGED",
            nameof(ApplicationUser),
            user.Id,
            $"User {user.Email} role changed to {newRole}.",
            null,
            cancellationToken);

        return AdminOperationResultDto.Ok();
    }

    public async Task<AdminAnalyticsDto> GetAdminAnalyticsAsync(CancellationToken cancellationToken = default)
    {
        var customerRoleId = await _context.Roles.Where(r => r.Name == AppRoles.Customer).Select(r => r.Id).FirstOrDefaultAsync(cancellationToken);
        var employeeRoleId = await _context.Roles.Where(r => r.Name == AppRoles.Employee).Select(r => r.Id).FirstOrDefaultAsync(cancellationToken);

        var totalCustomers = customerRoleId is null ? 0 : await _context.UserRoles.CountAsync(ur => ur.RoleId == customerRoleId, cancellationToken);
        var totalEmployees = employeeRoleId is null ? 0 : await _context.UserRoles.CountAsync(ur => ur.RoleId == employeeRoleId, cancellationToken);

        var totalAccounts = await _context.BankAccounts.CountAsync(cancellationToken);
        var activeAccounts = await _context.BankAccounts.CountAsync(a => a.Status == AccountStatus.Active, cancellationToken);

        var completedTx = _context.BankTransactions.AsNoTracking().Where(t => t.Status == TransactionStatus.Completed);
        var depositVol = await completedTx.Where(t => t.Type == TransactionType.Deposit).SumAsync(t => (decimal?)t.Amount, cancellationToken) ?? 0m;
        var withdrawVol = await completedTx.Where(t => t.Type == TransactionType.Withdrawal).SumAsync(t => (decimal?)t.Amount, cancellationToken) ?? 0m;
        var transferVol = await completedTx.Where(t => t.Type == TransactionType.TransferOut).SumAsync(t => (decimal?)t.Amount, cancellationToken) ?? 0m;

        var pendingLoans = await _context.LoanApplications.CountAsync(l => l.Status == LoanStatus.Submitted || l.Status == LoanStatus.UnderReview, cancellationToken);
        var activeLoans = await _context.LoanApplications.CountAsync(l => l.Status == LoanStatus.Active || l.Status == LoanStatus.Disbursed, cancellationToken);

        var now = DateTime.UtcNow;
        var startMonth = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(-5);
        var labels = new List<string>(6);
        var depSeries = new List<decimal>(6);
        var wdrSeries = new List<decimal>(6);
        var trfSeries = new List<decimal>(6);
        var accSeries = new List<int>(6);

        var recentTx = await completedTx
            .Where(t => t.CreatedAt >= startMonth)
            .Select(t => new { t.CreatedAt, t.Type, t.Amount })
            .ToListAsync(cancellationToken);

        var recentAccounts = await _context.BankAccounts
            .AsNoTracking()
            .Where(a => a.OpenedAt >= startMonth)
            .Select(a => a.OpenedAt)
            .ToListAsync(cancellationToken);

        for (var i = 0; i < 6; i++)
        {
            var mStart = startMonth.AddMonths(i);
            var mEnd = mStart.AddMonths(1);
            labels.Add(mStart.ToString("MMM yyyy", CultureInfo.InvariantCulture));

            depSeries.Add(recentTx.Where(t => t.CreatedAt >= mStart && t.CreatedAt < mEnd && t.Type == TransactionType.Deposit).Sum(t => t.Amount));
            wdrSeries.Add(recentTx.Where(t => t.CreatedAt >= mStart && t.CreatedAt < mEnd && t.Type == TransactionType.Withdrawal).Sum(t => t.Amount));
            trfSeries.Add(recentTx.Where(t => t.CreatedAt >= mStart && t.CreatedAt < mEnd && t.Type == TransactionType.TransferOut).Sum(t => t.Amount));
            accSeries.Add(recentAccounts.Count(d => d >= mStart && d < mEnd));
        }

        var typeCounts = await completedTx
            .GroupBy(t => t.Type)
            .Select(g => new { Type = g.Key.ToString(), Count = g.Count() })
            .ToDictionaryAsync(x => x.Type, x => x.Count, cancellationToken);

        var loanStatusCounts = await _context.LoanApplications
            .AsNoTracking()
            .GroupBy(l => l.Status)
            .Select(g => new { Status = g.Key.ToString(), Count = g.Count() })
            .ToDictionaryAsync(x => x.Status, x => x.Count, cancellationToken);

        return new AdminAnalyticsDto
        {
            TotalCustomers = totalCustomers,
            TotalEmployees = totalEmployees,
            TotalAccounts = totalAccounts,
            ActiveAccounts = activeAccounts,
            InactiveAccounts = totalAccounts - activeAccounts,
            TotalDepositVolume = depositVol,
            TotalWithdrawalVolume = withdrawVol,
            TotalTransferVolume = transferVol,
            PendingLoanApplications = pendingLoans,
            ActiveLoans = activeLoans,
            MonthlyLabels = labels,
            MonthlyDepositTotals = depSeries,
            MonthlyWithdrawalTotals = wdrSeries,
            MonthlyTransferTotals = trfSeries,
            MonthlyNewAccounts = accSeries,
            TransactionTypeCounts = typeCounts,
            LoanStatusCounts = loanStatusCounts
        };
    }

    private async Task<int> CountActiveAdminsExcludingAsync(string excludedUserId, CancellationToken cancellationToken)
    {
        var adminRoleId = await _context.Roles
            .Where(r => r.Name == AppRoles.Admin)
            .Select(r => r.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (adminRoleId is null) return 0;

        return await _context.Users
            .CountAsync(u => u.Id != excludedUserId
                             && u.IsActive
                             && _context.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == adminRoleId),
                cancellationToken);
    }

    private static string MaskAccountNumber(string accountNumber)
    {
        if (string.IsNullOrWhiteSpace(accountNumber)) return "****";
        return accountNumber.Length <= 4
            ? new string('*', accountNumber.Length)
            : $"****{accountNumber[^4..]}";
    }
}
