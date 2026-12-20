using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace SecureBank.Tests;

public class Phase2DAuthorizationTests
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
    public async Task StaffLoanEndpoints_CustomerDenied_AdminAllowed()
    {
        await using var factory = new SecureBankWebFactory();
        await factory.SeedRolesAndStaffAsync();

        var custClient = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });
        var regToken = await ExtractAntiForgeryTokenAsync(custClient, "/Account/Register");
        await custClient.PostAsync("/Account/Register", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = regToken,
            ["FullName"] = "Loan Cust",
            ["Email"] = "loancust@example.com",
            ["Password"] = "Secure@1234!",
            ["ConfirmPassword"] = "Secure@1234!"
        }));

        var custReview = await custClient.GetAsync("/Loan/Review");
        Assert.Equal(HttpStatusCode.Redirect, custReview.StatusCode);
        Assert.StartsWith("/Account/AccessDenied", custReview.Headers.Location?.AbsolutePath);

        var adminClient = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });
        var loginToken = await ExtractAntiForgeryTokenAsync(adminClient, "/Account/Login");
        await adminClient.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = loginToken,
            ["Email"] = "admin@test.bd",
            ["Password"] = "Admin@1234!"
        }));

        var adminReview = await adminClient.GetAsync("/Loan/Review");
        Assert.Equal(HttpStatusCode.OK, adminReview.StatusCode);
    }
}
