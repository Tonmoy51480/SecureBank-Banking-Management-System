using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SecureBank.Core.Interfaces;

namespace SecureBank.Web.Controllers;

[Authorize]
public class NotificationsController : Controller
{
    private readonly INotificationService _notificationService;

    public NotificationsController(INotificationService notificationService)
    {
        _notificationService = notificationService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(int page = 1, int pageSize = 20, CancellationToken cancellationToken = default)
    {
        var result = await _notificationService.GetUserNotificationsAsync(GetUserId(), page, pageSize, cancellationToken);
        return Ok(result);
    }

    [HttpGet]
    public async Task<IActionResult> UnreadCount(CancellationToken cancellationToken = default)
    {
        var count = await _notificationService.GetUnreadCountAsync(GetUserId(), cancellationToken);
        return Ok(new { unreadCount = count });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkRead(long id, CancellationToken cancellationToken = default)
    {
        var updated = await _notificationService.MarkAsReadAsync(id, GetUserId(), cancellationToken);
        if (!updated) return NotFound();
        return Ok(new { succeeded = true });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkAllRead(CancellationToken cancellationToken = default)
    {
        var count = await _notificationService.MarkAllAsReadAsync(GetUserId(), cancellationToken);
        return Ok(new { markedCount = count });
    }

    private string GetUserId()
        => User.FindFirstValue(ClaimTypes.NameIdentifier)
           ?? throw new UnauthorizedAccessException("User identifier claim is missing.");
}
