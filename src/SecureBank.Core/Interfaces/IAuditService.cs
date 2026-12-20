using SecureBank.Core.DTOs;

namespace SecureBank.Core.Interfaces;

public interface IAuditService
{
    Task LogAsync(
        string? userId,
        string? userEmail,
        string action,
        string entityName,
        string? entityId = null,
        string? details = null,
        string? ipAddress = null,
        CancellationToken cancellationToken = default);

    Task<PagedResultDto<AuditLogDto>> GetLogsAsync(
        AuditLogFilterDto filter,
        CancellationToken cancellationToken = default);
}
