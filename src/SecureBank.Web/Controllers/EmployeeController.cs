using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SecureBank.Core.DTOs;
using SecureBank.Core.Enums;
using SecureBank.Core.Interfaces;
using SecureBank.Web.Authorization;

namespace SecureBank.Web.Controllers;

[Authorize(Policy = AppPolicies.EmployeeOrAdmin)]
public class EmployeeController : Controller
{
    private readonly IStaffAdminService _staffAdminService;
    private readonly ITransactionService _transactionService;
    private readonly ILoanService _loanService;
    private readonly INotificationService _notificationService;

    public EmployeeController(
        IStaffAdminService staffAdminService,
        ITransactionService transactionService,
        ILoanService loanService,
        INotificationService notificationService)
    {
        _staffAdminService = staffAdminService;
        _transactionService = transactionService;
        _loanService = loanService;
        _notificationService = notificationService;
    }

    [HttpGet]
    public async Task<IActionResult> Dashboard(CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        var customers = await _staffAdminService.GetCustomersAsync(null, 1, 1, cancellationToken);
        var activeAccounts = await _staffAdminService.GetAccountsAsync(null, null, AccountStatus.Active, 1, 1, cancellationToken);
        var pendingLoans = await _loanService.GetPendingApplicationsAsync(cancellationToken);
        var recentTx = await _transactionService.GetTransactionHistoryAsync(
            new TransactionHistoryFilterDto { Page = 1, PageSize = 6 },
            userId,
            isStaff: true,
            cancellationToken);
        var notifications = await _notificationService.GetUserNotificationsAsync(userId, 1, 5, cancellationToken);

        ViewBag.TotalCustomers = customers.TotalCount;
        ViewBag.ActiveAccounts = activeAccounts.TotalCount;
        ViewBag.PendingLoans = pendingLoans;
        ViewBag.RecentTransactions = recentTx.Items;
        ViewBag.Notifications = notifications.Items;

        return View();
    }

    [HttpGet]
    public async Task<IActionResult> Customers(string? search, int page = 1, CancellationToken cancellationToken = default)
    {
        var result = await _staffAdminService.GetCustomersAsync(search, page, 20, cancellationToken);
        ViewBag.Search = search;
        return View(result);
    }

    [HttpGet]
    public async Task<IActionResult> CustomerDetails(string id, CancellationToken cancellationToken = default)
    {
        var details = await _staffAdminService.GetCustomerDetailsAsync(id, cancellationToken);
        if (details is null) return NotFound();

        ViewBag.Accounts = details.Value.Accounts;
        return View(details.Value.Customer);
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

    [HttpGet]
    public async Task<IActionResult> Loans(CancellationToken cancellationToken)
    {
        var pending = await _loanService.GetPendingApplicationsAsync(cancellationToken);
        ViewBag.ApprovedLoans = await _loanService.GetApprovedApplicationsAsync(cancellationToken);
        return View(pending);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ApproveLoan(LoanDecisionDto decision, CancellationToken cancellationToken)
    {
        var result = await _loanService.ApproveAsync(decision, GetUserId(), cancellationToken);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? "Loan approval failed.";
        }
        else
        {
            TempData["SuccessMessage"] = $"Loan {result.ReferenceNumber} approved.";
        }

        return RedirectToAction(nameof(Loans));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RejectLoan(LoanDecisionDto decision, CancellationToken cancellationToken)
    {
        var result = await _loanService.RejectAsync(decision, GetUserId(), cancellationToken);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? "Loan rejection failed.";
        }
        else
        {
            TempData["SuccessMessage"] = $"Loan {result.ReferenceNumber} rejected.";
        }

        return RedirectToAction(nameof(Loans));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DisburseLoan(int loanApplicationId, CancellationToken cancellationToken)
    {
        var result = await _loanService.DisburseAsync(loanApplicationId, GetUserId(), cancellationToken);
        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? "Loan disbursement failed.";
        }
        else
        {
            TempData["SuccessMessage"] = $"Loan disbursed (Ref: {result.ReferenceNumber}).";
        }

        return RedirectToAction(nameof(Loans));
    }

    [HttpGet]
    public async Task<IActionResult> Transactions([FromQuery] TransactionHistoryFilterDto filter, CancellationToken cancellationToken)
    {
        var history = await _transactionService.GetTransactionHistoryAsync(filter, GetUserId(), isStaff: true, cancellationToken);
        ViewBag.Filter = filter;
        return View(history);
    }

    private string GetUserId()
        => User.FindFirstValue(ClaimTypes.NameIdentifier)
           ?? throw new UnauthorizedAccessException("User identifier claim is missing.");
}
