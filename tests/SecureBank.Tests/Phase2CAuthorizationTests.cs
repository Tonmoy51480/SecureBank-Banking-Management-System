using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using SecureBank.Core.Constants;
using SecureBank.Core.Entities;

namespace SecureBank.Tests;

public class Phase2CAuthorizationTests
{
    private static async Task<string> ExtractAntiForgeryTokenAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        response.EnsureSuccessStatusCode();
        var html = await response.Content.ReadAsStringAsync();
        var match = Regex.Match(html, @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""");
        Assert.True(match.Success);
        return match.Groups[1].Value;
    }

    [Fact]
    public async Task AuditLogController_AdminAllowed_CustomerDenied()
    {
        await using var factory = new SecureBankWebFactory();
        await factory.SeedRolesAndStaffAsync();

        // Admin login
        var adminClient = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });
        var loginToken = await ExtractAntiForgeryTokenAsync(adminClient, "/Account/Login");
        var adminLogin = await adminClient.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = loginToken,
            ["Email"] = "admin@test.bd",
            ["Password"] = "Admin@1234!"
        }));
        Assert.Equal(HttpStatusCode.Redirect, adminLogin.StatusCode);

        var adminAuditResponse = await adminClient.GetAsync("/AuditLog");
        Assert.Equal(HttpStatusCode.OK, adminAuditResponse.StatusCode);

        var adminListResponse = await adminClient.GetAsync("/AuditLog/List");
        Assert.Equal(HttpStatusCode.OK, adminListResponse.StatusCode);

        // Customer registration & attempt to access /AuditLog
        var custClient = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });
        var regToken = await ExtractAntiForgeryTokenAsync(custClient, "/Account/Register");
        var regResponse = await custClient.PostAsync("/Account/Register", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = regToken,
            ["FullName"] = "Audit Test Customer",
            ["Email"] = "auditcust@example.com",
            ["Password"] = "Secure@1234!",
            ["ConfirmPassword"] = "Secure@1234!"
        }));
        Assert.Equal(HttpStatusCode.Redirect, regResponse.StatusCode);

        var custAuditResponse = await custClient.GetAsync("/AuditLog");
        Assert.Equal(HttpStatusCode.Redirect, custAuditResponse.StatusCode);
        Assert.StartsWith("/Account/AccessDenied", custAuditResponse.Headers.Location?.AbsolutePath);
    }
}
