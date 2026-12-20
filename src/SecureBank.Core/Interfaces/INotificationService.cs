using SecureBank.Core.DTOs;
using SecureBank.Core.Enums;

namespace SecureBank.Core.Interfaces;

public interface INotificationService
{
    Task CreateNotificationAsync(
        string userId,
        string title,
        string message,
        NotificationType type = NotificationType.Info,
        string? linkUrl = null,
        CancellationToken cancellationToken = default);

    Task<PagedResultDto<NotificationDto>> GetUserNotificationsAsync(
        string userId,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default);

    Task<int> GetUnreadCountAsync(string userId, CancellationToken cancellationToken = default);

    Task<bool> MarkAsReadAsync(long notificationId, string userId, CancellationToken cancellationToken = default);

    Task<int> MarkAllAsReadAsync(string userId, CancellationToken cancellationToken = default);
}
