using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SecureBank.Core.DTOs;
using SecureBank.Core.Entities;
using SecureBank.Core.Interfaces;
using SecureBank.Infrastructure.Data;

namespace SecureBank.Infrastructure.Services;

public class AuditService : IAuditService
{
    private readonly ApplicationDbContext _context;
    private readonly ILogger<AuditService> _logger;

    public AuditService(ApplicationDbContext context, ILogger<AuditService> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task LogAsync(
        string? userId,
        string? userEmail,
        string action,
        string entityName,
        string? entityId = null,
        string? details = null,
        string? ipAddress = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var entry = new AuditLog
            {
                UserId = Truncate(userId, 450),
                UserEmail = Truncate(userEmail, 256),
                Action = Truncate(action, 100) ?? "UNKNOWN",
                EntityName = Truncate(entityName, 100) ?? "System",
                EntityId = Truncate(entityId, 64),
                Details = Truncate(details, 1000),
                IpAddress = Truncate(ipAddress, 64),
                CreatedAt = DateTime.UtcNow
            };

            _context.AuditLogs.Add(entry);
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to persist audit log for action {Action} on {EntityName}.", action, entityName);
        }
    }

    public async Task<PagedResultDto<AuditLogDto>> GetLogsAsync(
        AuditLogFilterDto filter,
        CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);

        var query = _context.AuditLogs.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(filter.Action))
        {
            var actionTerm = filter.Action.Trim();
            query = query.Where(a => a.Action == actionTerm);
        }

        if (!string.IsNullOrWhiteSpace(filter.EntityName))
        {
            var entityTerm = filter.EntityName.Trim();
            query = query.Where(a => a.EntityName == entityTerm);
        }

        if (!string.IsNullOrWhiteSpace(filter.UserId))
        {
            var uid = filter.UserId.Trim();
            query = query.Where(a => a.UserId == uid);
        }

        if (filter.FromDateUtc.HasValue)
        {
            query = query.Where(a => a.CreatedAt >= filter.FromDateUtc.Value);
        }

        if (filter.ToDateUtc.HasValue)
        {
            query = query.Where(a => a.CreatedAt <= filter.ToDateUtc.Value);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var search = filter.Search.Trim();
            query = query.Where(a =>
                (a.UserEmail != null && a.UserEmail.Contains(search)) ||
                (a.EntityId != null && a.EntityId.Contains(search)) ||
                (a.Details != null && a.Details.Contains(search)) ||
                a.Action.Contains(search));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(a => a.CreatedAt)
            .ThenByDescending(a => a.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new AuditLogDto
            {
                Id = a.Id,
                UserId = a.UserId,
                UserEmail = a.UserEmail,
                Action = a.Action,
                EntityName = a.EntityName,
                EntityId = a.EntityId,
                Details = a.Details,
                IpAddress = a.IpAddress,
                CreatedAt = a.CreatedAt
            })
            .ToListAsync(cancellationToken);

        return new PagedResultDto<AuditLogDto>
        {
            Items = items,
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize
        };
    }

    private static string? Truncate(string? value, int maxLength)
        => string.IsNullOrWhiteSpace(value)
            ? null
            : (value.Length <= maxLength ? value.Trim() : value.Trim()[..maxLength]);
}
