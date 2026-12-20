using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SecureBank.Core.Constants;
using SecureBank.Core.DTOs;
using SecureBank.Core.Interfaces;
using SecureBank.Web.Authorization;

namespace SecureBank.Web.Controllers;

[Authorize]
public class LoanController : Controller
{
    private readonly ILoanService _loanService;
    private readonly IEmiCalculatorService _emiCalculator;

    public LoanController(ILoanService loanService, IEmiCalculatorService emiCalculator)
    {
        _loanService = loanService;
        _emiCalculator = emiCalculator;
    }

    [HttpGet]
    [Authorize(Policy = AppPolicies.CustomerOnly)]
    public IActionResult Apply()
    {
        return Ok(new LoanApplicationRequestDto());
    }

    [HttpPost]
    [Authorize(Policy = AppPolicies.CustomerOnly)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Apply([FromBody] LoanApplicationRequestDto request, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var result = await _loanService.SubmitApplicationAsync(request, GetUserId(), cancellationToken);
        return MapResult(result);
    }

    [HttpGet]
    [Authorize(Policy = AppPolicies.CustomerOnly)]
    public async Task<IActionResult> MyApplications(CancellationToken cancellationToken)
    {
        var items = await _loanService.GetMyApplicationsAsync(GetUserId(), cancellationToken);
        return Ok(items);
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken)
    {
        var summary = await _loanService.GetLoanSummaryAsync(id, GetUserId(), IsStaff(), cancellationToken);
        if (summary is null) return NotFound();
        return Ok(summary);
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult CalculateEMI([FromQuery] decimal principal, [FromQuery] decimal annualRate, [FromQuery] int termMonths)
    {
        try
        {
            var result = _emiCalculator.Calculate(principal, annualRate, termMonths);
            return Ok(result);
        }
        catch (ArgumentOutOfRangeException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpGet]
    public async Task<IActionResult> Installments(int id, CancellationToken cancellationToken)
    {
        var summary = await _loanService.GetLoanSummaryAsync(id, GetUserId(), IsStaff(), cancellationToken);
        if (summary is null) return NotFound();
        return Ok(summary.Installments);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Repay([FromBody] LoanRepaymentRequestDto request, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var result = await _loanService.RepayAsync(request, GetUserId(), IsStaff(), cancellationToken);
        return MapResult(result);
    }

    [HttpGet]
    [Authorize(Policy = AppPolicies.EmployeeOrAdmin)]
    public async Task<IActionResult> Review(CancellationToken cancellationToken)
    {
        var pending = await _loanService.GetPendingApplicationsAsync(cancellationToken);
        return Ok(pending);
    }

    [HttpGet]
    [Authorize(Policy = AppPolicies.EmployeeOrAdmin)]
    public async Task<IActionResult> PendingApplications(CancellationToken cancellationToken)
    {
        var pending = await _loanService.GetPendingApplicationsAsync(cancellationToken);
        return Ok(pending);
    }

    [HttpPost]
    [Authorize(Policy = AppPolicies.EmployeeOrAdmin)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve([FromBody] LoanDecisionDto decision, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var result = await _loanService.ApproveAsync(decision, GetUserId(), cancellationToken);
        return MapResult(result);
    }

    [HttpPost]
    [Authorize(Policy = AppPolicies.EmployeeOrAdmin)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject([FromBody] LoanDecisionDto decision, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var result = await _loanService.RejectAsync(decision, GetUserId(), cancellationToken);
        return MapResult(result);
    }

    [HttpPost]
    [Authorize(Policy = AppPolicies.EmployeeOrAdmin)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Disburse(int id, CancellationToken cancellationToken)
    {
        var result = await _loanService.DisburseAsync(id, GetUserId(), cancellationToken);
        return MapResult(result);
    }

    private string GetUserId()
        => User.FindFirstValue(ClaimTypes.NameIdentifier)
           ?? throw new UnauthorizedAccessException("User identifier claim is missing.");

    private bool IsStaff()
        => User.IsInRole(AppRoles.Admin) || User.IsInRole(AppRoles.Employee);

    private IActionResult MapResult(LoanOperationResultDto result)
    {
        if (result.Succeeded) return Ok(result);

        return result.ErrorCode switch
        {
            "UNAUTHORIZED" or "SELF_APPROVAL_FORBIDDEN" or "SELF_REVIEW_FORBIDDEN" => Forbid(),
            "NOT_FOUND" => NotFound(result),
            "CONCURRENCY_CONFLICT" => Conflict(result),
            _ => BadRequest(result)
        };
    }
}
