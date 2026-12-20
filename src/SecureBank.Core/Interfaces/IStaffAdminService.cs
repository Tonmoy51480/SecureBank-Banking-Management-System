using SecureBank.Core.DTOs;
using SecureBank.Core.Enums;

namespace SecureBank.Core.Interfaces;

public interface IStaffAdminService
{
    Task<PagedResultDto<StaffCustomerSummaryDto>> GetCustomersAsync(
        string? search,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default);

    Task<(StaffCustomerSummaryDto Customer, IReadOnlyList<StaffAccountSummaryDto> Accounts)?> GetCustomerDetailsAsync(
        string customerUserId,
        CancellationToken cancellationToken = default);

    Task<PagedResultDto<StaffAccountSummaryDto>> GetAccountsAsync(
        string? search,
        AccountType? accountType,
        AccountStatus? status,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default);

    Task<AdminOperationResultDto> SetAccountStatusAsync(
        int accountId,
        AccountStatus newStatus,
        string adminUserId,
        string? adminEmail,
        CancellationToken cancellationToken = default);

    Task<PagedResultDto<AdminUserDto>> GetUsersAsync(
        string? search,
        string? roleFilter,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default);

    Task<AdminOperationResultDto> SetUserActiveStatusAsync(
        string targetUserId,
        bool isActive,
        string actorAdminId,
        string? actorAdminEmail,
        CancellationToken cancellationToken = default);

    Task<AdminOperationResultDto> ChangeUserRoleAsync(
        string targetUserId,
        string newRole,
        string actorAdminId,
        string? actorAdminEmail,
        CancellationToken cancellationToken = default);

    Task<AdminAnalyticsDto> GetAdminAnalyticsAsync(CancellationToken cancellationToken = default);
}
