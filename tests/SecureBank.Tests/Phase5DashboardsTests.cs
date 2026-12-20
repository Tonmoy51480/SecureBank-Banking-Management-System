using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using SecureBank.Core.Constants;
using SecureBank.Core.Entities;

namespace SecureBank.Tests;

public class Phase5DashboardsTests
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

    private static async Task<HttpClient> CreateSignedInClientAsync(SecureBankWebFactory factory, string email, string password)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });
        var token = await ExtractAntiForgeryTokenAsync(client, "/Account/Login");
        var resp = await client.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["Email"] = email,
            ["Password"] = password
        }));
        Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
        return client;
    }

    private static async Task SeedEmployeeAndCustomerAsync(SecureBankWebFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        if (await userManager.FindByEmailAsync("emp@test.bd") is null)
        {
            var emp = new ApplicationUser
            {
                UserName = "emp@test.bd",
                Email = "emp@test.bd",
                FullName = "Test Employee",
                IsActive = true,
                EmailConfirmed = true
            };
            await userManager.CreateAsync(emp, "Emp@1234!");
            await userManager.AddToRoleAsync(emp, AppRoles.Employee);
        }

        if (await userManager.FindByEmailAsync("cust5@test.bd") is null)
        {
            var cust = new ApplicationUser
            {
                UserName = "cust5@test.bd",
                Email = "cust5@test.bd",
                FullName = "Test Customer 5",
                IsActive = true,
                EmailConfirmed = true
            };
            await userManager.CreateAsync(cust, "Cust@1234!");
            await userManager.AddToRoleAsync(cust, AppRoles.Customer);
        }
    }

    [Fact]
    public async Task EmployeeRoutes_EmployeeAllowed_CustomerDenied_EmployeeDeniedAdmin()
    {
        await using var factory = new SecureBankWebFactory();
        await factory.SeedRolesAndStaffAsync();
        await SeedEmployeeAndCustomerAsync(factory);

        var empClient = await CreateSignedInClientAsync(factory, "emp@test.bd", "Emp@1234!");
        string[] empRoutes =
        [
            "/Employee/Dashboard",
            "/Employee/Customers",
            "/Employee/Accounts",
            "/Employee/Loans",
            "/Employee/Transactions"
        ];
        foreach (var route in empRoutes)
        {
            var resp = await empClient.GetAsync(route);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        }

        // Employee denied Admin routes
        string[] adminRoutes =
        [
            "/Admin/Dashboard",
            "/Admin/Users",
            "/Admin/Employees",
            "/Admin/Accounts",
            "/Admin/Transactions",
            "/Admin/AuditLogs"
        ];
        foreach (var route in adminRoutes)
        {
            var resp = await empClient.GetAsync(route);
            Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
            Assert.StartsWith("/Account/AccessDenied", resp.Headers.Location?.AbsolutePath);
        }

        // Customer denied Employee & Admin routes
        var custClient = await CreateSignedInClientAsync(factory, "cust5@test.bd", "Cust@1234!");
        var custEmp = await custClient.GetAsync("/Employee/Dashboard");
        Assert.Equal(HttpStatusCode.Redirect, custEmp.StatusCode);
        Assert.StartsWith("/Account/AccessDenied", custEmp.Headers.Location?.AbsolutePath);

        var custAdmin = await custClient.GetAsync("/Admin/Dashboard");
        Assert.Equal(HttpStatusCode.Redirect, custAdmin.StatusCode);
        Assert.StartsWith("/Account/AccessDenied", custAdmin.Headers.Location?.AbsolutePath);
    }

    [Fact]
    public async Task AdminRoutes_AdminAllowed_AndCannotSelfDeactivate()
    {
        await using var factory = new SecureBankWebFactory();
        await factory.SeedRolesAndStaffAsync();
        await SeedEmployeeAndCustomerAsync(factory);

        var adminClient = await CreateSignedInClientAsync(factory, "admin@test.bd", "Admin@1234!");

        string[] adminRoutes =
        [
            "/Admin/Dashboard",
            "/Admin/Users",
            "/Admin/Employees",
            "/Admin/Accounts",
            "/Admin/Transactions",
            "/Admin/AuditLogs"
        ];
        foreach (var route in adminRoutes)
        {
            var resp = await adminClient.GetAsync(route);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        }

        // Admin Dashboard includes Chart.js canvas IDs
        var dashHtml = await adminClient.GetStringAsync("/Admin/Dashboard");
        Assert.Contains("monthlyVolumeChart", dashHtml);
        Assert.Contains("accountStatusChart", dashHtml);

        // Admin cannot deactivate own account
        using var scope = factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var adminUser = await userManager.FindByEmailAsync("admin@test.bd");
        Assert.NotNull(adminUser);

        var token = await ExtractAntiForgeryTokenAsync(adminClient, "/Admin/Users");
        var selfDeactivate = await adminClient.PostAsync("/Admin/ToggleUserStatus", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["targetUserId"] = adminUser!.Id,
            ["isActive"] = "false",
            ["returnAction"] = "Users"
        }));
        Assert.Equal(HttpStatusCode.Redirect, selfDeactivate.StatusCode);

        // Verify admin remains active
        using var verifyScope = factory.Services.CreateScope();
        var verifyMgr = verifyScope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var stillActive = await verifyMgr.FindByEmailAsync("admin@test.bd");
        Assert.True(stillActive!.IsActive);
    }
}
