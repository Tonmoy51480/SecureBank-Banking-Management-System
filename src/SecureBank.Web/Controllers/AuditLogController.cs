using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SecureBank.Core.DTOs;
using SecureBank.Core.Interfaces;
using SecureBank.Web.Authorization;

namespace SecureBank.Web.Controllers;

[Authorize(Policy = AppPolicies.AdminOnly)]
public class AuditLogController : Controller
{
    private readonly IAuditService _auditService;

    public AuditLogController(IAuditService auditService)
    {
        _auditService = auditService;
    }

    [HttpGet]
    public async Task<IActionResult> Index([FromQuery] AuditLogFilterDto filter, CancellationToken cancellationToken)
    {
        var result = await _auditService.GetLogsAsync(filter, cancellationToken);
        ViewBag.Filter = filter;
        return View(result);
    }

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] AuditLogFilterDto filter, CancellationToken cancellationToken)
    {
        var result = await _auditService.GetLogsAsync(filter, cancellationToken);
        return Ok(result);
    }
}
