using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using SecureBank.Core.Constants;
using SecureBank.Core.Entities;
using SecureBank.Core.Enums;
using SecureBank.Infrastructure.Data;

namespace SecureBank.Tests;

public class Phase4CustomerDashboardTests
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
    public async Task CustomerDashboard_AllPagesRenderWithRealAccountDataAndSupportDepositTransfer()
    {
        await using var factory = new SecureBankWebFactory();
        await factory.SeedRolesAndStaffAsync();

        string destAccountNumber;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            var cust = new ApplicationUser
            {
                UserName = "p4cust@test.bd",
                Email = "p4cust@test.bd",
                FullName = "Phase4 Customer",
                PhoneNumber = "+8801700000001",
                NationalId = "1990123456789",
                IsActive = true,
                EmailConfirmed = true
            };
            await userManager.CreateAsync(cust, "Cust@1234!");
            await userManager.AddToRoleAsync(cust, AppRoles.Customer);

            var recipient = new ApplicationUser
            {
                UserName = "p4recip@test.bd",
                Email = "p4recip@test.bd",
                FullName = "Recipient User",
                IsActive = true,
                EmailConfirmed = true
            };
            await userManager.CreateAsync(recipient, "Recip@1234!");
            await userManager.AddToRoleAsync(recipient, AppRoles.Customer);

            var acc1 = new BankAccount
            {
                AccountNumber = "SB-P4-100001",
                UserId = cust.Id,
                AccountType = AccountType.Savings,
                Status = AccountStatus.Active,
                Balance = 25_000.00m,
                Currency = "BDT"
            };
            var acc2 = new BankAccount
            {
                AccountNumber = "SB-P4-100002",
                UserId = recipient.Id,
                AccountType = AccountType.Savings,
                Status = AccountStatus.Active,
                Balance = 5_000.00m,
                Currency = "BDT"
            };
            db.BankAccounts.AddRange(acc1, acc2);
            await db.SaveChangesAsync();
            destAccountNumber = acc2.AccountNumber;
        }

        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = true,
            HandleCookies = true
        });

        var loginToken = await ExtractAntiForgeryTokenAsync(client, "/Account/Login");
        var loginResp = await client.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = loginToken,
            ["Email"] = "p4cust@test.bd",
            ["Password"] = "Cust@1234!"
        }));
        loginResp.EnsureSuccessStatusCode();
        var dashHtml = await loginResp.Content.ReadAsStringAsync();
        Assert.Contains("Welcome back, Phase4 Customer", dashHtml);
        Assert.Contains("25,000.00", dashHtml);

        string[] routes =
        [
            "/Customer/Dashboard",
            "/Customer/Accounts",
            "/Customer/Transfer",
            "/Customer/Deposit",
            "/Customer/Withdraw",
            "/Customer/Transactions",
            "/Customer/Statements",
            "/Customer/Notifications",
            "/Customer/Loans",
            "/Customer/ApplyLoan",
            "/Customer/Profile"
        ];

        foreach (var route in routes)
        {
            var resp = await client.GetAsync(route);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        }

        // Verify Accounts masks full account number
        var accountsHtml = await client.GetStringAsync("/Customer/Accounts");
        Assert.Contains("****0001", accountsHtml);
        Assert.DoesNotContain("SB-P4-100001", accountsHtml);

        // Perform Deposit through Customer UI endpoint
        var depToken = await ExtractAntiForgeryTokenAsync(client, "/Customer/Deposit");
        var depResp = await client.PostAsync("/Customer/Deposit", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = depToken,
            ["AccountId"] = "1",
            ["Amount"] = "5000",
            ["Description"] = "Phase 4 UI deposit",
            ["IdempotencyKey"] = Guid.NewGuid().ToString("N")
        }));
        depResp.EnsureSuccessStatusCode();
        var depHtml = await depResp.Content.ReadAsStringAsync();
        Assert.Contains("30,000.00", depHtml);

        // Perform Transfer through Customer UI endpoint
        var trfToken = await ExtractAntiForgeryTokenAsync(client, "/Customer/Transfer");
        var trfResp = await client.PostAsync("/Customer/Transfer", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = trfToken,
            ["AccountId"] = "1",
            ["DestinationAccountNumber"] = destAccountNumber,
            ["Amount"] = "2000",
            ["Description"] = "Phase 4 UI transfer",
            ["IdempotencyKey"] = Guid.NewGuid().ToString("N")
        }));
        trfResp.EnsureSuccessStatusCode();
        var trfHtml = await trfResp.Content.ReadAsStringAsync();
        Assert.Contains("28,000.00", trfHtml);
    }

    [Fact]
    public async Task CustomerDashboard_AdminCannotAccessCustomerOnlyRoutes()
    {
        await using var factory = new SecureBankWebFactory();
        await factory.SeedRolesAndStaffAsync();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

        var token = await ExtractAntiForgeryTokenAsync(client, "/Account/Login");
        await client.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["Email"] = "admin@test.bd",
            ["Password"] = "Admin@1234!"
        }));

        var resp = await client.GetAsync("/Customer/Accounts");
        Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
        Assert.StartsWith("/Account/AccessDenied", resp.Headers.Location?.AbsolutePath);
    }
}
