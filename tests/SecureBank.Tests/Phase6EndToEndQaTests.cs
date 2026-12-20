using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SecureBank.Core.Constants;
using SecureBank.Core.Entities;
using SecureBank.Core.Enums;
using SecureBank.Infrastructure.Data;

namespace SecureBank.Tests;

public class Phase6EndToEndQaTests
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
    public async Task EndToEnd_LoanLifecycleThroughCustomerAndEmployeePortals_UpdatesBalancesAndSchedule()
    {
        await using var factory = new SecureBankWebFactory();
        await factory.SeedRolesAndStaffAsync();

        int accountId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            var emp = new ApplicationUser
            {
                UserName = "p6emp@test.bd",
                Email = "p6emp@test.bd",
                FullName = "Phase6 Officer",
                IsActive = true,
                EmailConfirmed = true
            };
            await userManager.CreateAsync(emp, "Emp@1234!");
            await userManager.AddToRoleAsync(emp, AppRoles.Employee);

            var cust = new ApplicationUser
            {
                UserName = "p6cust@test.bd",
                Email = "p6cust@test.bd",
                FullName = "Phase6 Customer",
                IsActive = true,
                EmailConfirmed = true
            };
            await userManager.CreateAsync(cust, "Cust@1234!");
            await userManager.AddToRoleAsync(cust, AppRoles.Customer);

            var acc = new BankAccount
            {
                AccountNumber = "SB-P6-100001",
                UserId = cust.Id,
                AccountType = AccountType.Savings,
                Status = AccountStatus.Active,
                Balance = 5_000.00m,
                Currency = "BDT"
            };
            db.BankAccounts.Add(acc);
            await db.SaveChangesAsync();
            accountId = acc.Id;
        }

        // 1. Customer logs in and applies for a loan via /Customer/ApplyLoan
        var custClient = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = true,
            HandleCookies = true
        });
        var custLoginToken = await ExtractAntiForgeryTokenAsync(custClient, "/Account/Login");
        await custClient.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = custLoginToken,
            ["Email"] = "p6cust@test.bd",
            ["Password"] = "Cust@1234!"
        }));

        var applyToken = await ExtractAntiForgeryTokenAsync(custClient, "/Customer/ApplyLoan");
        var applyResp = await custClient.PostAsync("/Customer/ApplyLoan", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = applyToken,
            ["Request.DisbursementAccountId"] = accountId.ToString(),
            ["Request.LoanType"] = ((int)LoanType.Personal).ToString(),
            ["Request.RequestedAmount"] = "12000",
            ["Request.TermMonths"] = "3",
            ["Request.MonthlyIncome"] = "40000",
            ["Request.Purpose"] = "Phase 6 E2E QA loan"
        }));
        applyResp.EnsureSuccessStatusCode();

        int loanId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var loan = await db.LoanApplications.FirstAsync();
            loanId = loan.Id;
            Assert.Equal(LoanStatus.Submitted, loan.Status);
        }

        // 2. Employee logs in, approves, and disburses via /Employee/Loans
        var empClient = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = true,
            HandleCookies = true
        });
        var empLoginToken = await ExtractAntiForgeryTokenAsync(empClient, "/Account/Login");
        await empClient.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = empLoginToken,
            ["Email"] = "p6emp@test.bd",
            ["Password"] = "Emp@1234!"
        }));

        var approveToken = await ExtractAntiForgeryTokenAsync(empClient, "/Employee/Loans");
        var approveResp = await empClient.PostAsync("/Employee/ApproveLoan", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = approveToken,
            ["LoanApplicationId"] = loanId.ToString(),
            ["AnnualInterestRate"] = "0",
            ["ReviewerNotes"] = "Approved in QA"
        }));
        approveResp.EnsureSuccessStatusCode();

        var loansHtmlAfterApprove = await empClient.GetStringAsync("/Employee/Loans");
        Assert.Contains("Disburse Funds", loansHtmlAfterApprove);

        var disburseToken = await ExtractAntiForgeryTokenAsync(empClient, "/Employee/Loans");
        var disburseResp = await empClient.PostAsync("/Employee/DisburseLoan", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = disburseToken,
            ["loanApplicationId"] = loanId.ToString()
        }));
        disburseResp.EnsureSuccessStatusCode();

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var acc = await db.BankAccounts.AsNoTracking().FirstAsync(a => a.Id == accountId);
            Assert.Equal(17_000.00m, acc.Balance); // 5,000 + 12,000
        }

        // 3. Customer repays first EMI (4,000.00) via /Customer/RepayLoan
        var repayToken = await ExtractAntiForgeryTokenAsync(custClient, $"/Customer/LoanDetails/{loanId}");
        var repayResp = await custClient.PostAsync("/Customer/RepayLoan", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = repayToken,
            ["LoanApplicationId"] = loanId.ToString(),
            ["SourceAccountId"] = accountId.ToString(),
            ["IdempotencyKey"] = Guid.NewGuid().ToString("N")
        }));
        repayResp.EnsureSuccessStatusCode();

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var acc = await db.BankAccounts.AsNoTracking().FirstAsync(a => a.Id == accountId);
            var loan = await db.LoanApplications.AsNoTracking().FirstAsync(l => l.Id == loanId);
            Assert.Equal(13_000.00m, acc.Balance); // 17,000 - 4,000
            Assert.Equal(8_000.00m, loan.OutstandingPrincipal);
        }
    }

    [Fact]
    public async Task ErrorAndNotFoundPages_RenderCleanlyWithCspHeader()
    {
        await using var factory = new SecureBankWebFactory();
        var client = factory.CreateClient();

        var notFound = await client.GetAsync("/NonExistent/Page123");
        Assert.Equal(HttpStatusCode.NotFound, notFound.StatusCode);
        var notFoundHtml = await notFound.Content.ReadAsStringAsync();
        Assert.Contains("Page Not Found", notFoundHtml);
        Assert.True(notFound.Headers.Contains("Content-Security-Policy"));

        var errorResp = await client.GetAsync("/Home/Error");
        Assert.Equal(HttpStatusCode.OK, errorResp.StatusCode);
        var errorHtml = await errorResp.Content.ReadAsStringAsync();
        Assert.Contains("We Encountered an Unexpected Issue", errorHtml);
        Assert.DoesNotContain("ASPNETCORE_ENVIRONMENT", errorHtml);
    }

    [Fact]
    public void ProductionConfiguration_DisablesStartupSeedingAndContainsNoHardcodedSecrets()
    {
        var prodJsonPath = Path.Combine(
            Directory.GetCurrentDirectory(),
            "..", "..", "..", "..", "..", "src", "SecureBank.Web", "appsettings.Production.json");

        // Fallback when running from repo root vs bin/Debug/net8.0
        if (!File.Exists(prodJsonPath))
        {
            prodJsonPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "SecureBank.Web", "appsettings.Production.json"));
        }

        Assert.True(File.Exists(prodJsonPath), $"appsettings.Production.json not found at {prodJsonPath}");
        using var doc = JsonDocument.Parse(File.ReadAllText(prodJsonPath));
        Assert.False(doc.RootElement.GetProperty("Database").GetProperty("SeedOnStartup").GetBoolean());
        Assert.Equal(string.Empty, doc.RootElement.GetProperty("ConnectionStrings").GetProperty("DefaultConnection").GetString());
    }
}
