using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SecureBank.Core.Constants;
using SecureBank.Core.Entities;
using SecureBank.Core.Interfaces;
using SecureBank.Web.Models.Account;

namespace SecureBank.Web.Controllers;

public class AccountController : Controller
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly IAuditService _auditService;
    private readonly ILogger<AccountController> _logger;

    public AccountController(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        IAuditService auditService,
        ILogger<AccountController> logger)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _auditService = auditService;
        _logger = logger;
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToRoleDashboard();
        }

        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var email = model.Email.Trim();
        var user = await _userManager.FindByEmailAsync(email);

        if (user is not null && !user.IsActive)
        {
            var pwCheck = await _signInManager.CheckPasswordSignInAsync(user, model.Password, lockoutOnFailure: true);
            if (pwCheck.Succeeded)
            {
                await _auditService.LogAsync(user.Id, email, "LOGIN_BLOCKED_INACTIVE", nameof(ApplicationUser), user.Id, "Inactive account login blocked.", GetClientIp());
                ModelState.AddModelError(string.Empty, "This account has been deactivated. Please contact SecureBank support.");
                return View(model);
            }

            if (pwCheck.IsLockedOut)
            {
                await _auditService.LogAsync(user.Id, email, "LOGIN_LOCKED_OUT", nameof(ApplicationUser), user.Id, "Account locked due to failed attempts.", GetClientIp());
                ModelState.AddModelError(string.Empty, "Account is temporarily locked due to multiple failed login attempts. Please try again in 15 minutes.");
                return View(model);
            }

            await _auditService.LogAsync(user.Id, email, "LOGIN_FAILED", nameof(ApplicationUser), user.Id, "Invalid credentials attempt.", GetClientIp());
            ModelState.AddModelError(string.Empty, "Invalid email address or password.");
            return View(model);
        }

        var result = await _signInManager.PasswordSignInAsync(
            email,
            model.Password,
            model.RememberMe,
            lockoutOnFailure: true);

        if (result.Succeeded)
        {
            _logger.LogInformation("User {Email} signed in successfully.", email);
            await _auditService.LogAsync(user?.Id, email, "LOGIN_SUCCESS", nameof(ApplicationUser), user?.Id, "User signed in.", GetClientIp());

            if (!string.IsNullOrWhiteSpace(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
            {
                return Redirect(model.ReturnUrl);
            }

            if (user is not null)
            {
                return await RedirectToUserDashboardAsync(user);
            }

            return RedirectToAction("Index", "Home");
        }

        if (result.IsLockedOut)
        {
            _logger.LogWarning("Account locked out for {Email}.", email);
            await _auditService.LogAsync(user?.Id, email, "LOGIN_LOCKED_OUT", nameof(ApplicationUser), user?.Id, "Account locked due to failed attempts.", GetClientIp());
            ModelState.AddModelError(string.Empty, "Account is temporarily locked due to multiple failed login attempts. Please try again in 15 minutes.");
            return View(model);
        }

        await _auditService.LogAsync(user?.Id, email, "LOGIN_FAILED", nameof(ApplicationUser), user?.Id, "Invalid credentials attempt.", GetClientIp());
        ModelState.AddModelError(string.Empty, "Invalid email address or password.");
        return View(model);
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult Register()
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToRoleDashboard();
        }

        return View(new RegisterViewModel());
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var email = model.Email.Trim();
        var existingUser = await _userManager.FindByEmailAsync(email);
        if (existingUser is not null)
        {
            ModelState.AddModelError(nameof(model.Email), "An account with this email address already exists.");
            return View(model);
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = model.FullName.Trim(),
            PhoneNumber = model.PhoneNumber?.Trim(),
            NationalId = model.NationalId?.Trim(),
            IsActive = true,
            KycVerified = false,
            CreatedAt = DateTime.UtcNow
        };

        var createResult = await _userManager.CreateAsync(user, model.Password);
        if (!createResult.Succeeded)
        {
            foreach (var error in createResult.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }
            return View(model);
        }

        // Public registration is strictly limited to the Customer role.
        var roleResult = await _userManager.AddToRoleAsync(user, AppRoles.Customer);
        if (!roleResult.Succeeded)
        {
            await _userManager.DeleteAsync(user);
            ModelState.AddModelError(string.Empty, "Unable to assign customer role. Please try again.");
            return View(model);
        }

        await _signInManager.SignInAsync(user, isPersistent: false);
        _logger.LogInformation("New customer registered: {Email}.", email);
        await _auditService.LogAsync(user.Id, email, "CUSTOMER_REGISTERED", nameof(ApplicationUser), user.Id, "New customer account registered.", GetClientIp());

        return RedirectToAction("Dashboard", "Customer");
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        var userId = _userManager.GetUserId(User);
        var email = User.Identity?.Name;
        await _signInManager.SignOutAsync();
        _logger.LogInformation("User signed out.");
        await _auditService.LogAsync(userId, email, "LOGOUT", nameof(ApplicationUser), userId, "User signed out.", GetClientIp());
        return RedirectToAction("Index", "Home");
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult AccessDenied()
    {
        Response.StatusCode = StatusCodes.Status403Forbidden;
        return View();
    }

    private async Task<IActionResult> RedirectToUserDashboardAsync(ApplicationUser user)
    {
        if (await _userManager.IsInRoleAsync(user, AppRoles.Admin))
            return RedirectToAction("Dashboard", "Admin");

        if (await _userManager.IsInRoleAsync(user, AppRoles.Employee))
            return RedirectToAction("Dashboard", "Employee");

        return RedirectToAction("Dashboard", "Customer");
    }

    private IActionResult RedirectToRoleDashboard()
    {
        if (User.IsInRole(AppRoles.Admin))
            return RedirectToAction("Dashboard", "Admin");

        if (User.IsInRole(AppRoles.Employee))
            return RedirectToAction("Dashboard", "Employee");

        if (User.IsInRole(AppRoles.Customer))
            return RedirectToAction("Dashboard", "Customer");

        return RedirectToAction("Index", "Home");
    }

    private string? GetClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString();
}
