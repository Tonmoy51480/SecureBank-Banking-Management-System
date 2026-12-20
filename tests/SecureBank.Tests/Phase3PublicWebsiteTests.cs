using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace SecureBank.Tests;

public class Phase3PublicWebsiteTests
{
    [Theory]
    [InlineData("/")]
    [InlineData("/Home/About")]
    [InlineData("/Home/Services")]
    [InlineData("/Home/PersonalBanking")]
    [InlineData("/Home/BusinessBanking")]
    [InlineData("/Home/Contact")]
    [InlineData("/Home/FAQ")]
    [InlineData("/Home/Privacy")]
    public async Task PublicPages_ReturnSuccessAndContainSecureBankBranding(string path)
    {
        await using var factory = new SecureBankWebFactory();
        var client = factory.CreateClient();

        var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("SecureBank", html);
    }

    [Fact]
    public async Task ContactForm_InvalidSubmission_ReturnsValidationErrors()
    {
        await using var factory = new SecureBankWebFactory();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

        var getResp = await client.GetAsync("/Home/Contact");
        getResp.EnsureSuccessStatusCode();
        var getHtml = await getResp.Content.ReadAsStringAsync();
        var match = System.Text.RegularExpressions.Regex.Match(getHtml, @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""");
        Assert.True(match.Success);

        var postResp = await client.PostAsync("/Home/Contact", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = match.Groups[1].Value,
            ["FullName"] = "",
            ["Email"] = "not-an-email",
            ["Subject"] = "",
            ["Message"] = "short"
        }));

        Assert.Equal(HttpStatusCode.OK, postResp.StatusCode);
        var body = await postResp.Content.ReadAsStringAsync();
        Assert.Contains("Full name is required", body);
    }
}
