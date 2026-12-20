using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SecureBank.Core.Constants;
using SecureBank.Core.DTOs;
using SecureBank.Core.Interfaces;
using SecureBank.Web.Authorization;

namespace SecureBank.Web.Controllers;

[Authorize]
public class TransactionsController : Controller
{
    private readonly ITransactionService _transactionService;

    public TransactionsController(ITransactionService transactionService)
    {
        _transactionService = transactionService;
    }

    [HttpGet]
    public async Task<IActionResult> Accounts(CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        var accounts = await _transactionService.GetCustomerAccountsAsync(userId, cancellationToken);
        return Ok(accounts);
    }

    [HttpGet]
    public async Task<IActionResult> Balance(int accountId, CancellationToken cancellationToken)
    {
        var balance = await _transactionService.GetBalanceAsync(
            accountId,
            GetUserId(),
            IsStaff(),
            cancellationToken);

        if (balance is null)
        {
            return NotFound(new { error = "Account not found or access denied." });
        }

        return Ok(balance);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Deposit([FromBody] TransactionRequestDto request, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        var result = await _transactionService.DepositAsync(request, GetUserId(), IsStaff(), cancellationToken);
        return MapResult(result);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Withdraw([FromBody] TransactionRequestDto request, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        var result = await _transactionService.WithdrawAsync(request, GetUserId(), IsStaff(), cancellationToken);
        return MapResult(result);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Transfer([FromBody] TransactionRequestDto request, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        var result = await _transactionService.TransferAsync(request, GetUserId(), IsStaff(), cancellationToken);
        return MapResult(result);
    }

    [HttpGet]
    public async Task<IActionResult> History([FromQuery] TransactionHistoryFilterDto filter, CancellationToken cancellationToken)
    {
        var history = await _transactionService.GetTransactionHistoryAsync(
            filter,
            GetUserId(),
            IsStaff(),
            cancellationToken);

        return Ok(history);
    }

    [HttpGet]
    [Authorize(Policy = AppPolicies.EmployeeOrAdmin)]
    public async Task<IActionResult> StaffOperations([FromQuery] TransactionHistoryFilterDto filter, CancellationToken cancellationToken)
    {
        var history = await _transactionService.GetTransactionHistoryAsync(
            filter,
            GetUserId(),
            isStaff: true,
            cancellationToken);

        return Ok(history);
    }

    [HttpGet]
    [Authorize(Policy = AppPolicies.AdminOnly)]
    public async Task<IActionResult> AdminMonitor([FromQuery] TransactionHistoryFilterDto filter, CancellationToken cancellationToken)
    {
        var history = await _transactionService.GetTransactionHistoryAsync(
            filter,
            GetUserId(),
            isStaff: true,
            cancellationToken);

        return Ok(history);
    }

    private string GetUserId()
        => User.FindFirstValue(ClaimTypes.NameIdentifier)
           ?? throw new UnauthorizedAccessException("User identifier claim is missing.");

    private bool IsStaff()
        => User.IsInRole(AppRoles.Admin) || User.IsInRole(AppRoles.Employee);

    private IActionResult MapResult(TransactionResultDto result)
    {
        if (result.Succeeded)
        {
            return Ok(result);
        }

        return result.ErrorCode switch
        {
            "UNAUTHORIZED" => Forbid(),
            "NOT_FOUND" => NotFound(result),
            "CONCURRENCY_CONFLICT" => Conflict(result),
            _ => BadRequest(result)
        };
    }
}
