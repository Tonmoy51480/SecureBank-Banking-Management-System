using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SecureBank.Core.Constants;
using SecureBank.Core.DTOs;
using SecureBank.Core.Enums;
using SecureBank.Core.Interfaces;
using SecureBank.Web.Authorization;

namespace SecureBank.Web.Controllers;

[Authorize(Policy = AppPolicies.AdminOnly)]
public class AdminController : Controller
{
    private readonly IStaffAdminService _staffAdminService;
    private readonly ITransactionService _transactionService;
    private readonly IAuditService _auditService;

    public AdminController(
        IStaffAdminService staffAdminService,
        ITransactionService transactionService,
        IAuditService auditService)
    {
        _staffAdminService = staffAdminService;
        _transactionService = transactionService;
        _auditService = auditService;
    }

    [HttpGet]
    public async Task<IActionResult> Dashboard(CancellationToken cancellationToken)
    {
        var analytics = await _staffAdminService.GetAdminAnalyticsAsync(cancellationToken);
        return View(analytics);
    }

    [HttpGet]
    public async Task<IActionResult> Users(string? search, string? roleFilter, int page = 1, CancellationToken cancellationToken = default)
    {
        var result = await _staffAdminService.GetUsersAsync(search, roleFilter, page, 20, cancellationToken);
        ViewBag.Search = search;
        ViewBag.RoleFilter = roleFilter;
        return View(result);
    }

    [HttpGet]
    public async Task<IActionResult> Employees(string? search, int page = 1, CancellationToken cancellationToken = default)
    {
        var result = await _staffAdminService.GetUsersAsync(search, AppRoles.Employee, page, 20, cancellationToken);
        ViewBag.Search = search;
        return View(result);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleUserStatus(string targetUserId, bool isActive, string returnAction = "Users", CancellationToken cancellationToken = default)
    {
        var result = await _staffAdminService.SetUserActiveStatusAsync(
            targetUserId,
            isActive,
            GetUserId(),
            User.Identity?.Name,
            cancellationToken);

        TempData[result.Succeeded ? "SuccessMessage" : "ErrorMessage"] =
            result.Succeeded ? "User status updated." : result.ErrorMessage;

        return RedirectToAction(returnAction == "Employees" ? nameof(Employees) : nameof(Users));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangeUserRole(string targetUserId, string newRole, string returnAction = "Users", CancellationToken cancellationToken = default)
    {
        var result = await _staffAdminService.ChangeUserRoleAsync(
            targetUserId,
            newRole,
            GetUserId(),
            User.Identity?.Name,
            cancellationToken);

        TempData[result.Succeeded ? "SuccessMessage" : "ErrorMessage"] =
            result.Succeeded ? $"User role updated to {newRole}." : result.ErrorMessage;

        return RedirectToAction(returnAction == "Employees" ? nameof(Employees) : nameof(Users));
    }

    [HttpGet]
    public async Task<IActionResult> Accounts(
        string? search,
        AccountType? accountType,
        AccountStatus? status,
        int page = 1,
        CancellationToken cancellationToken = default)
    {
        var result = await _staffAdminService.GetAccountsAsync(search, accountType, status, page, 20, cancellationToken);
        ViewBag.Search = search;
        ViewBag.AccountType = accountType;
        ViewBag.Status = status;
        return View(result);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetAccountStatus(int accountId, AccountStatus newStatus, CancellationToken cancellationToken = default)
    {
        var result = await _staffAdminService.SetAccountStatusAsync(
            accountId,
            newStatus,
            GetUserId(),
            User.Identity?.Name,
            cancellationToken);

        TempData[result.Succeeded ? "SuccessMessage" : "ErrorMessage"] =
            result.Succeeded ? $"Account status updated to {newStatus}." : result.ErrorMessage;

        return RedirectToAction(nameof(Accounts));
    }

    [HttpGet]
    public async Task<IActionResult> Transactions([FromQuery] TransactionHistoryFilterDto filter, CancellationToken cancellationToken)
    {
        var history = await _transactionService.GetTransactionHistoryAsync(filter, GetUserId(), isStaff: true, cancellationToken);
        ViewBag.Filter = filter;
        return View(history);
    }

    [HttpGet]
    public async Task<IActionResult> AuditLogs([FromQuery] AuditLogFilterDto filter, CancellationToken cancellationToken)
    {
        var logs = await _auditService.GetLogsAsync(filter, cancellationToken);
        ViewBag.Filter = filter;
        return View(logs);
    }

    private string GetUserId()
        => User.FindFirstValue(ClaimTypes.NameIdentifier)
           ?? throw new UnauthorizedAccessException("User identifier claim is missing.");
}
