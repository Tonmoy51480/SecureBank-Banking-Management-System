using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SecureBank.Core.DTOs;
using SecureBank.Core.Entities;
using SecureBank.Core.Enums;
using SecureBank.Core.Interfaces;
using SecureBank.Infrastructure.Data;

namespace SecureBank.Infrastructure.Services;

public class NotificationService : INotificationService
{
    private readonly ApplicationDbContext _context;
    private readonly ILogger<NotificationService> _logger;

    public NotificationService(ApplicationDbContext context, ILogger<NotificationService> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task CreateNotificationAsync(
        string userId,
        string title,
        string message,
        NotificationType type = NotificationType.Info,
        string? linkUrl = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(userId)) return;

            var notification = new Notification
            {
                UserId = userId,
                Title = title.Length <= 120 ? title : title[..120],
                Message = message.Length <= 500 ? message : message[..500],
                Type = type,
                IsRead = false,
                CreatedAt = DateTime.UtcNow,
                LinkUrl = linkUrl is { Length: > 200 } ? linkUrl[..200] : linkUrl
            };

            _context.Notifications.Add(notification);
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            // Never propagate notification failures to committed financial operations.
            _logger.LogError(ex, "Failed to create notification for user {UserId}.", userId);
        }
    }

    public async Task<PagedResultDto<NotificationDto>> GetUserNotificationsAsync(
        string userId,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var safePage = Math.Max(1, page);
        var safePageSize = Math.Clamp(pageSize, 1, 100);

        var query = _context.Notifications
            .AsNoTracking()
            .Where(n => n.UserId == userId);

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(n => n.CreatedAt)
            .ThenByDescending(n => n.Id)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .Select(n => new NotificationDto
            {
                Id = n.Id,
                Title = n.Title,
                Message = n.Message,
                Type = n.Type,
                IsRead = n.IsRead,
                CreatedAt = n.CreatedAt,
                LinkUrl = n.LinkUrl
            })
            .ToListAsync(cancellationToken);

        return new PagedResultDto<NotificationDto>
        {
            Items = items,
            TotalCount = totalCount,
            Page = safePage,
            PageSize = safePageSize
        };
    }

    public async Task<int> GetUnreadCountAsync(string userId, CancellationToken cancellationToken = default)
        => await _context.Notifications
            .AsNoTracking()
            .CountAsync(n => n.UserId == userId && !n.IsRead, cancellationToken);

    public async Task<bool> MarkAsReadAsync(long notificationId, string userId, CancellationToken cancellationToken = default)
    {
        var notification = await _context.Notifications
            .FirstOrDefaultAsync(n => n.Id == notificationId && n.UserId == userId, cancellationToken);

        if (notification is null) return false;

        if (!notification.IsRead)
        {
            notification.IsRead = true;
            await _context.SaveChangesAsync(cancellationToken);
        }

        return true;
    }

    public async Task<int> MarkAllAsReadAsync(string userId, CancellationToken cancellationToken = default)
    {
        var unread = await _context.Notifications
            .Where(n => n.UserId == userId && !n.IsRead)
            .ToListAsync(cancellationToken);

        if (unread.Count == 0) return 0;

        foreach (var item in unread)
        {
            item.IsRead = true;
        }

        await _context.SaveChangesAsync(cancellationToken);
        return unread.Count;
    }
}
