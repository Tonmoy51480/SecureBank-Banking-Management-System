using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SecureBank.Core.Constants;
using SecureBank.Core.DTOs;
using SecureBank.Core.Entities;
using SecureBank.Core.Enums;
using SecureBank.Core.Interfaces;
using SecureBank.Infrastructure.Data;
using SecureBank.Web.Authorization;
using SecureBank.Web.Models.Customer;

namespace SecureBank.Web.Controllers;

[Authorize(Policy = AppPolicies.CustomerOnly)]
public class CustomerController : Controller
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ApplicationDbContext _dbContext;
    private readonly ITransactionService _transactionService;
    private readonly IStatementService _statementService;
    private readonly INotificationService _notificationService;
    private readonly ILoanService _loanService;

    public CustomerController(
        UserManager<ApplicationUser> userManager,
        ApplicationDbContext dbContext,
        ITransactionService transactionService,
        IStatementService statementService,
        INotificationService notificationService,
        ILoanService loanService)
    {
        _userManager = userManager;
        _dbContext = dbContext;
        _transactionService = transactionService;
        _statementService = statementService;
        _notificationService = notificationService;
        _loanService = loanService;
    }

    [HttpGet]
    public async Task<IActionResult> Dashboard(CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        var user = await PopulateShellHeaderAsync(userId, cancellationToken);

        var accounts = await _transactionService.GetCustomerAccountsAsync(userId, cancellationToken);
        var history = await _transactionService.GetTransactionHistoryAsync(
            new TransactionHistoryFilterDto { Page = 1, PageSize = 5 },
            userId,
            isStaff: false,
            cancellationToken);
        var notifications = await _notificationService.GetUserNotificationsAsync(userId, 1, 5, cancellationToken);
        var loans = await _loanService.GetMyApplicationsAsync(userId, cancellationToken);

        var activeLoans = loans.Where(l => l.Status == LoanStatus.Active || l.Status == LoanStatus.Disbursed).ToList();

        var vm = new CustomerOverviewViewModel
        {
            CustomerName = user?.FullName ?? User.Identity?.Name ?? "Customer",
            TotalBalance = accounts.Where(a => a.Status == AccountStatus.Active).Sum(a => a.Balance),
            ActiveAccountCount = accounts.Count(a => a.Status == AccountStatus.Active),
            UnreadNotificationsCount = ViewBag.UnreadNotificationCount is int c ? c : 0,
            ActiveLoanCount = activeLoans.Count,
            TotalOutstandingLoanPrincipal = activeLoans.Sum(l => l.OutstandingPrincipal),
            Accounts = accounts,
            RecentTransactions = history.Items,
            RecentNotifications = notifications.Items,
            Loans = loans
        };

        return View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> Accounts(CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        await PopulateShellHeaderAsync(userId, cancellationToken);

        var accounts = await _dbContext.BankAccounts
            .AsNoTracking()
            .Where(a => a.UserId == userId)
            .OrderBy(a => a.Id)
            .Select(a => new CustomerAccountViewModel
            {
                AccountId = a.Id,
                MaskedAccountNumber = MaskAccountNumber(a.AccountNumber),
                AccountType = a.AccountType,
                Status = a.Status,
                Balance = a.Balance,
                AvailableBalance = Math.Max(0m, a.Balance - BankingRules.GetMinimumBalance(a.AccountType)),
                MinimumBalance = BankingRules.GetMinimumBalance(a.AccountType),
                DailyWithdrawalLimit = BankingRules.DailyWithdrawalLimit,
                Currency = a.Currency,
                BranchCode = a.BranchCode,
                InterestRate = a.InterestRate,
                OpenedAt = a.OpenedAt
            })
            .ToListAsync(cancellationToken);

        return View(accounts);
    }

    [HttpGet]
    public async Task<IActionResult> Transfer(CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        await PopulateShellHeaderAsync(userId, cancellationToken);
        var accounts = await _transactionService.GetCustomerAccountsAsync(userId, cancellationToken);

        return View(new CustomerTransferViewModel
        {
            AccountId = accounts.FirstOrDefault(a => a.Status == AccountStatus.Active)?.AccountId ?? 0,
            Accounts = accounts.Where(a => a.Status == AccountStatus.Active).ToList()
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Transfer(CustomerTransferViewModel model, CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        await PopulateShellHeaderAsync(userId, cancellationToken);
        var accounts = await _transactionService.GetCustomerAccountsAsync(userId, cancellationToken);
        model.Accounts = accounts.Where(a => a.Status == AccountStatus.Active).ToList();

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var result = await _transactionService.TransferAsync(new TransactionRequestDto
        {
            AccountId = model.AccountId,
            DestinationAccountNumber = model.DestinationAccountNumber,
            Amount = model.Amount,
            Description = model.Description,
            IdempotencyKey = model.IdempotencyKey
        }, userId, isStaff: false, cancellationToken);

        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.ErrorMessage ?? "Fund transfer failed.");
            return View(model);
        }

        TempData["SuccessMessage"] = $"Transfer completed (Ref: {result.ReferenceNumber}). New balance: {result.BalanceAfter:N2}.";
        return RedirectToAction(nameof(Transfer));
    }

    [HttpGet]
    public async Task<IActionResult> Deposit(CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        await PopulateShellHeaderAsync(userId, cancellationToken);
        var accounts = await _transactionService.GetCustomerAccountsAsync(userId, cancellationToken);

        return View(new CustomerCashOperationViewModel
        {
            AccountId = accounts.FirstOrDefault(a => a.Status == AccountStatus.Active)?.AccountId ?? 0,
            Accounts = accounts.Where(a => a.Status == AccountStatus.Active).ToList()
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Deposit(CustomerCashOperationViewModel model, CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        await PopulateShellHeaderAsync(userId, cancellationToken);
        var accounts = await _transactionService.GetCustomerAccountsAsync(userId, cancellationToken);
        model.Accounts = accounts.Where(a => a.Status == AccountStatus.Active).ToList();

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var result = await _transactionService.DepositAsync(new TransactionRequestDto
        {
            AccountId = model.AccountId,
            Amount = model.Amount,
            Description = model.Description,
            IdempotencyKey = model.IdempotencyKey
        }, userId, isStaff: false, cancellationToken);

        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.ErrorMessage ?? "Deposit failed.");
            return View(model);
        }

        TempData["SuccessMessage"] = $"Deposit successful (Ref: {result.ReferenceNumber}). Updated balance: {result.BalanceAfter:N2}.";
        return RedirectToAction(nameof(Deposit));
    }

    [HttpGet]
    public async Task<IActionResult> Withdraw(CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        await PopulateShellHeaderAsync(userId, cancellationToken);
        var accounts = await _transactionService.GetCustomerAccountsAsync(userId, cancellationToken);

        return View(new CustomerCashOperationViewModel
        {
            AccountId = accounts.FirstOrDefault(a => a.Status == AccountStatus.Active)?.AccountId ?? 0,
            Accounts = accounts.Where(a => a.Status == AccountStatus.Active).ToList()
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Withdraw(CustomerCashOperationViewModel model, CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        await PopulateShellHeaderAsync(userId, cancellationToken);
        var accounts = await _transactionService.GetCustomerAccountsAsync(userId, cancellationToken);
        model.Accounts = accounts.Where(a => a.Status == AccountStatus.Active).ToList();

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var result = await _transactionService.WithdrawAsync(new TransactionRequestDto
        {
            AccountId = model.AccountId,
            Amount = model.Amount,
            Description = model.Description,
            IdempotencyKey = model.IdempotencyKey
        }, userId, isStaff: false, cancellationToken);

        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.ErrorMessage ?? "Withdrawal failed.");
            return View(model);
        }

        TempData["SuccessMessage"] = $"Withdrawal successful (Ref: {result.ReferenceNumber}). Remaining balance: {result.BalanceAfter:N2}.";
        return RedirectToAction(nameof(Withdraw));
    }

    [HttpGet]
    public async Task<IActionResult> Transactions([FromQuery] TransactionHistoryFilterDto filter, CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        await PopulateShellHeaderAsync(userId, cancellationToken);
        var accounts = await _transactionService.GetCustomerAccountsAsync(userId, cancellationToken);
        var history = await _transactionService.GetTransactionHistoryAsync(filter, userId, isStaff: false, cancellationToken);

        return View(new CustomerTransactionsViewModel
        {
            Filter = filter,
            History = history,
            Accounts = accounts
        });
    }

    [HttpGet]
    public async Task<IActionResult> Statements([FromQuery] StatementRequestDto request, CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        await PopulateShellHeaderAsync(userId, cancellationToken);
        var accounts = await _transactionService.GetCustomerAccountsAsync(userId, cancellationToken);

        if (request.AccountId <= 0 && accounts.Count > 0)
        {
            request.AccountId = accounts[0].AccountId;
        }
        request.EndDateUtc ??= DateTime.UtcNow;
        request.StartDateUtc ??= request.EndDateUtc.Value.AddMonths(-1);

        BankStatementDto? statement = null;
        if (request.AccountId > 0)
        {
            statement = await _statementService.GetStatementAsync(request, userId, isStaff: false, cancellationToken);
        }

        return View(new CustomerStatementsViewModel
        {
            Request = request,
            Statement = statement,
            Accounts = accounts
        });
    }

    [HttpGet]
    public async Task<IActionResult> Notifications(int page = 1, CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        await PopulateShellHeaderAsync(userId, cancellationToken);
        var notifications = await _notificationService.GetUserNotificationsAsync(userId, page, 15, cancellationToken);
        var unread = await _notificationService.GetUnreadCountAsync(userId, cancellationToken);

        return View(new CustomerNotificationsViewModel
        {
            Notifications = notifications,
            UnreadCount = unread
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkNotificationRead(long id, int page = 1, CancellationToken cancellationToken = default)
    {
        await _notificationService.MarkAsReadAsync(id, GetUserId(), cancellationToken);
        return RedirectToAction(nameof(Notifications), new { page });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkAllNotificationsRead(CancellationToken cancellationToken = default)
    {
        var count = await _notificationService.MarkAllAsReadAsync(GetUserId(), cancellationToken);
        TempData["SuccessMessage"] = count > 0 ? $"Marked {count} notification(s) as read." : "All notifications are already read.";
        return RedirectToAction(nameof(Notifications));
    }

    [HttpGet]
    public async Task<IActionResult> Loans(CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        await PopulateShellHeaderAsync(userId, cancellationToken);
        var apps = await _loanService.GetMyApplicationsAsync(userId, cancellationToken);

        return View(new CustomerLoansViewModel { Applications = apps });
    }

    [HttpGet]
    public async Task<IActionResult> ApplyLoan(CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        await PopulateShellHeaderAsync(userId, cancellationToken);
        var accounts = await _transactionService.GetCustomerAccountsAsync(userId, cancellationToken);

        return View(new CustomerApplyLoanViewModel
        {
            Request = new LoanApplicationRequestDto
            {
                DisbursementAccountId = accounts.FirstOrDefault(a => a.Status == AccountStatus.Active)?.AccountId ?? 0,
                TermMonths = 12,
                RequestedAmount = 50_000m
            },
            Accounts = accounts.Where(a => a.Status == AccountStatus.Active).ToList()
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ApplyLoan(CustomerApplyLoanViewModel model, CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        await PopulateShellHeaderAsync(userId, cancellationToken);
        var accounts = await _transactionService.GetCustomerAccountsAsync(userId, cancellationToken);
        model.Accounts = accounts.Where(a => a.Status == AccountStatus.Active).ToList();

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var result = await _loanService.SubmitApplicationAsync(model.Request, userId, cancellationToken);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.ErrorMessage ?? "Loan application failed.");
            return View(model);
        }

        TempData["SuccessMessage"] = $"Loan application {result.ReferenceNumber} submitted for review.";
        return RedirectToAction(nameof(Loans));
    }

    [HttpGet]
    public async Task<IActionResult> LoanDetails(int id, CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        await PopulateShellHeaderAsync(userId, cancellationToken);

        var summary = await _loanService.GetLoanSummaryAsync(id, userId, isStaff: false, cancellationToken);
        if (summary is null) return NotFound();

        var accounts = await _transactionService.GetCustomerAccountsAsync(userId, cancellationToken);
        return View(new CustomerLoanDetailsViewModel
        {
            Summary = summary,
            Accounts = accounts.Where(a => a.Status == AccountStatus.Active).ToList()
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RepayLoan(LoanRepaymentRequestDto request, CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        var result = await _loanService.RepayAsync(request, userId, isStaff: false, cancellationToken);

        if (!result.Succeeded)
        {
            TempData["ErrorMessage"] = result.ErrorMessage ?? "Loan repayment failed.";
        }
        else
        {
            TempData["SuccessMessage"] = $"EMI payment processed (Ref: {result.ReferenceNumber}). Remaining principal: {result.OutstandingPrincipal:N2}.";
        }

        return RedirectToAction(nameof(LoanDetails), new { id = request.LoanApplicationId });
    }

    [HttpGet]
    public async Task<IActionResult> Profile(CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        var user = await PopulateShellHeaderAsync(userId, cancellationToken);
        if (user is null) return NotFound();

        var totalAccounts = await _dbContext.BankAccounts.AsNoTracking().CountAsync(a => a.UserId == userId, cancellationToken);

        return View(new CustomerProfileViewModel
        {
            FullName = user.FullName,
            Email = user.Email ?? string.Empty,
            PhoneNumber = user.PhoneNumber,
            NationalId = user.NationalId,
            Address = user.Address,
            City = user.City,
            KycVerified = user.KycVerified,
            CreatedAt = user.CreatedAt,
            TotalAccounts = totalAccounts
        });
    }

    private async Task<ApplicationUser?> PopulateShellHeaderAsync(string userId, CancellationToken cancellationToken)
    {
        var user = await _userManager.FindByIdAsync(userId);
        ViewBag.CustomerFullName = user?.FullName ?? User.Identity?.Name ?? "Customer";
        ViewBag.UnreadNotificationCount = await _notificationService.GetUnreadCountAsync(userId, cancellationToken);
        return user;
    }

    private string GetUserId()
        => User.FindFirstValue(ClaimTypes.NameIdentifier)
           ?? throw new UnauthorizedAccessException("User identifier claim is missing.");

    private static string MaskAccountNumber(string accountNumber)
    {
        if (string.IsNullOrWhiteSpace(accountNumber)) return "****";
        return accountNumber.Length <= 4
            ? new string('*', accountNumber.Length)
            : $"****{accountNumber[^4..]}";
    }
}
