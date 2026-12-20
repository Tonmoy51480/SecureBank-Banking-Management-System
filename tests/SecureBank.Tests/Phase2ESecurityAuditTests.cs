using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SecureBank.Core.Constants;
using SecureBank.Core.DTOs;
using SecureBank.Core.Entities;
using SecureBank.Core.Enums;
using SecureBank.Infrastructure.Data;

namespace SecureBank.Tests;

public class Phase2ESecurityAuditTests
{
    private static async Task<string> ExtractAntiForgeryTokenAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        response.EnsureSuccessStatusCode();
        var html = await response.Content.ReadAsStringAsync();
        var match = Regex.Match(html, @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""");
        Assert.True(match.Success, $"Anti-forgery token not found on {url}");
        return match.Groups[1].Value;
    }

    [Fact]
    public async Task SecurityHeaders_PresentOnPublicResponses()
    {
        await using var factory = new SecureBankWebFactory();
        var client = factory.CreateClient();

        var response = await client.GetAsync("/");
        response.EnsureSuccessStatusCode();

        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("strict-origin-when-cross-origin", response.Headers.GetValues("Referrer-Policy").Single());
    }

    [Fact]
    public async Task MissingAntiForgeryToken_OnSensitivePosts_ReturnsBadRequest()
    {
        await using var factory = new SecureBankWebFactory();
        await factory.SeedRolesAndStaffAsync();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

        // 1. Missing token on Login POST
        var loginResp = await client.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = "admin@test.bd",
            ["Password"] = "Admin@1234!"
        }));
        Assert.Equal(HttpStatusCode.BadRequest, loginResp.StatusCode);

        // Authenticate as customer, then POST /Loan/Apply without anti-forgery token
        var regToken = await ExtractAntiForgeryTokenAsync(client, "/Account/Register");
        await client.PostAsync("/Account/Register", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = regToken,
            ["FullName"] = "Token Test Customer",
            ["Email"] = "tokencust@example.com",
            ["Password"] = "Secure@1234!",
            ["ConfirmPassword"] = "Secure@1234!"
        }));

        var loanResp = await client.PostAsJsonAsync("/Loan/Apply", new LoanApplicationRequestDto
        {
            DisbursementAccountId = 1,
            LoanType = LoanType.Personal,
            RequestedAmount = 10_000m,
            TermMonths = 12,
            Purpose = "No token test"
        });
        Assert.Equal(HttpStatusCode.BadRequest, loanResp.StatusCode);
    }

    [Fact]
    public async Task Login_OpenRedirectReturnUrl_IgnoredAndRedirectsToDashboard()
    {
        await using var factory = new SecureBankWebFactory();
        await factory.SeedRolesAndStaffAsync();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

        var token = await ExtractAntiForgeryTokenAsync(client, "/Account/Login");
        var resp = await client.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["Email"] = "admin@test.bd",
            ["Password"] = "Admin@1234!",
            ["ReturnUrl"] = "https://evil.example/phish"
        }));

        Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
        Assert.Equal("/Admin/Dashboard", resp.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task InactiveUser_WrongPassword_DoesNotLeakDeactivatedStatus()
    {
        await using var factory = new SecureBankWebFactory();
        await factory.SeedRolesAndStaffAsync();

        using (var scope = factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var inactive = new ApplicationUser
            {
                UserName = "inactive@test.bd",
                Email = "inactive@test.bd",
                FullName = "Inactive User",
                IsActive = false,
                EmailConfirmed = true
            };
            await userManager.CreateAsync(inactive, "Inactive@123!");
            await userManager.AddToRoleAsync(inactive, AppRoles.Customer);
        }

        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

        var token = await ExtractAntiForgeryTokenAsync(client, "/Account/Login");
        var resp = await client.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["Email"] = "inactive@test.bd",
            ["Password"] = "WrongPassword@999!"
        }));

        var body = await resp.Content.ReadAsStringAsync();
        Assert.Contains("Invalid email address or password", body);
        Assert.DoesNotContain("deactivated", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Customer_CannotAccessStaffAdminOrOtherCustomerResources()
    {
        await using var factory = new SecureBankWebFactory();
        await factory.SeedRolesAndStaffAsync();

        int otherAccountId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            var victim = new ApplicationUser
            {
                UserName = "victim@test.bd",
                Email = "victim@test.bd",
                FullName = "Victim Customer",
                IsActive = true,
                EmailConfirmed = true
            };
            await userManager.CreateAsync(victim, "Victim@123!");
            await userManager.AddToRoleAsync(victim, AppRoles.Customer);

            var victimAcc = new BankAccount
            {
                AccountNumber = "SB-VIC-0001",
                UserId = victim.Id,
                AccountType = AccountType.Savings,
                Status = AccountStatus.Active,
                Balance = 50_000m,
                Currency = "BDT"
            };
            db.BankAccounts.Add(victimAcc);
            await db.SaveChangesAsync();
            otherAccountId = victimAcc.Id;
        }

        var attackerClient = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });
        var regToken = await ExtractAntiForgeryTokenAsync(attackerClient, "/Account/Register");
        await attackerClient.PostAsync("/Account/Register", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = regToken,
            ["FullName"] = "Attacker Customer",
            ["Email"] = "attacker@test.bd",
            ["Password"] = "Attacker@123!",
            ["ConfirmPassword"] = "Attacker@123!"
        }));

        // IDOR checks on other customer's account & statements
        var balResp = await attackerClient.GetAsync($"/Transactions/Balance?accountId={otherAccountId}");
        Assert.Equal(HttpStatusCode.NotFound, balResp.StatusCode);

        var stmtResp = await attackerClient.GetAsync($"/Statement?accountId={otherAccountId}");
        Assert.Equal(HttpStatusCode.NotFound, stmtResp.StatusCode);

        var csvResp = await attackerClient.GetAsync($"/Statement/ExportCsv?accountId={otherAccountId}");
        Assert.Equal(HttpStatusCode.NotFound, csvResp.StatusCode);

        var pdfResp = await attackerClient.GetAsync($"/Statement/ExportPdf?accountId={otherAccountId}");
        Assert.Equal(HttpStatusCode.NotFound, pdfResp.StatusCode);

        // Staff/Admin endpoints blocked for Customer
        var adminMon = await attackerClient.GetAsync("/Transactions/AdminMonitor");
        Assert.Equal(HttpStatusCode.Redirect, adminMon.StatusCode);
        Assert.StartsWith("/Account/AccessDenied", adminMon.Headers.Location?.AbsolutePath);

        var staffOps = await attackerClient.GetAsync("/Transactions/StaffOperations");
        Assert.Equal(HttpStatusCode.Redirect, staffOps.StatusCode);
        Assert.StartsWith("/Account/AccessDenied", staffOps.Headers.Location?.AbsolutePath);
    }
}

public class Phase2ESqlServerConcurrencyTests : IAsyncLifetime
{
    private readonly string _databaseName = $"SecureBankP2E_{Guid.NewGuid():N}";
    private DbContextOptions<ApplicationDbContext> _options = null!;

    private string ConnectionString =>
        $"Server=.\\SQLEXPRESS05;Database={_databaseName};Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True";

    public async Task InitializeAsync()
    {
        _options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(ConnectionString, sql => sql.EnableRetryOnFailure(3))
            .Options;

        await using var context = new ApplicationDbContext(_options);
        await context.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await using var context = new ApplicationDbContext(_options);
        await context.Database.EnsureDeletedAsync();
    }

    private ApplicationDbContext CreateContext() => new(_options);

    [Fact]
    public async Task ConcurrentLoanApproval_RowVersionPreventsDoubleApproval()
    {
        string userId;
        int loanId;

        await using (var seedCtx = CreateContext())
        {
            var user = new ApplicationUser
            {
                Id = Guid.NewGuid().ToString(),
                UserName = $"p2e_{Guid.NewGuid():N}@test.bd",
                Email = $"p2e_{Guid.NewGuid():N}@test.bd",
                FullName = "Concurrency User",
                IsActive = true
            };
            var loan = new LoanApplication
            {
                ApplicationNumber = $"LN-P2E-{Guid.NewGuid().ToString("N")[..6]}",
                UserId = user.Id,
                LoanType = LoanType.Personal,
                RequestedAmount = 50_000m,
                InterestRate = 11.50m,
                TermMonths = 12,
                MonthlyInstallment = 4_430.76m,
                Purpose = "Concurrency test",
                Status = LoanStatus.Submitted
            };
            seedCtx.Users.Add(user);
            seedCtx.LoanApplications.Add(loan);
            await seedCtx.SaveChangesAsync();
            userId = user.Id;
            loanId = loan.Id;
        }

        await using var ctx1 = CreateContext();
        await using var ctx2 = CreateContext();

        var l1 = await ctx1.LoanApplications.FirstAsync(l => l.Id == loanId);
        var l2 = await ctx2.LoanApplications.FirstAsync(l => l.Id == loanId);

        l1.Status = LoanStatus.Approved;
        l1.ReviewerId = "staff-1";
        await ctx1.SaveChangesAsync();

        l2.Status = LoanStatus.Approved;
        l2.ReviewerId = "staff-2";
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => ctx2.SaveChangesAsync());

        await using var verifyCtx = CreateContext();
        var saved = await verifyCtx.LoanApplications.AsNoTracking().FirstAsync(l => l.Id == loanId);
        Assert.Equal("staff-1", saved.ReviewerId);
    }
}
