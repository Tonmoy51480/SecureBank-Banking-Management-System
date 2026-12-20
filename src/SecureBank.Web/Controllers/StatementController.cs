using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SecureBank.Core.Constants;
using SecureBank.Core.DTOs;
using SecureBank.Core.Interfaces;

namespace SecureBank.Web.Controllers;

[Authorize]
public class StatementController : Controller
{
    private readonly IStatementService _statementService;

    public StatementController(IStatementService statementService)
    {
        _statementService = statementService;
    }

    [HttpGet]
    public async Task<IActionResult> Index([FromQuery] StatementRequestDto request, CancellationToken cancellationToken)
    {
        var statement = await _statementService.GetStatementAsync(request, GetUserId(), IsStaff(), cancellationToken);
        if (statement is null) return NotFound();
        return Ok(statement);
    }

    [HttpGet]
    public async Task<IActionResult> ExportCsv([FromQuery] StatementRequestDto request, CancellationToken cancellationToken)
    {
        var bytes = await _statementService.ExportCsvAsync(request, GetUserId(), IsStaff(), cancellationToken);
        if (bytes is null) return NotFound();

        var fileName = $"SecureBank-Statement-{request.AccountId}-{DateTime.UtcNow:yyyyMMdd}.csv";
        return File(bytes, "text/csv; charset=utf-8", fileName);
    }

    [HttpGet]
    public async Task<IActionResult> ExportPdf([FromQuery] StatementRequestDto request, CancellationToken cancellationToken)
    {
        var bytes = await _statementService.ExportPdfAsync(request, GetUserId(), IsStaff(), cancellationToken);
        if (bytes is null) return NotFound();

        var fileName = $"SecureBank-Statement-{request.AccountId}-{DateTime.UtcNow:yyyyMMdd}.pdf";
        return File(bytes, "application/pdf", fileName);
    }

    private string GetUserId()
        => User.FindFirstValue(ClaimTypes.NameIdentifier)
           ?? throw new UnauthorizedAccessException("User identifier claim is missing.");

    private bool IsStaff()
        => User.IsInRole(AppRoles.Admin) || User.IsInRole(AppRoles.Employee);
}
