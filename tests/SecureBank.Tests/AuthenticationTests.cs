using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SecureBank.Core.Constants;
using SecureBank.Core.Entities;
using SecureBank.Infrastructure.Data;

namespace SecureBank.Tests;

public class SecureBankWebFactory : WebApplicationFactory<Program>
{
    private readonly string _dbName = $"SecureBankTestDb_{Guid.NewGuid()}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:SeedOnStartup"] = "false"
            });
        });

        builder.ConfigureServices(services =>
        {
            var descriptors = services
                .Where(d => d.ServiceType == typeof(DbContextOptions<ApplicationDbContext>) ||
                            d.ServiceType == typeof(DbContextOptions) ||
                            (d.ServiceType.IsGenericType &&
                             d.ServiceType.GetGenericTypeDefinition().Name.Contains("DbContextOptionsConfiguration")))
                .ToList();

            foreach (var descriptor in descriptors)
            {
                services.Remove(descriptor);
            }

            services.AddDbContext<ApplicationDbContext>(options =>
                options.UseInMemoryDatabase(_dbName));

            services.AddDataProtection()
                .UseEphemeralDataProtectionProvider();
        });
    }

    public async Task SeedRolesAndStaffAsync()
    {
        using var scope = Services.CreateScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        foreach (var role in AppRoles.All)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new IdentityRole(role));
            }
        }

        if (await userManager.FindByEmailAsync("admin@test.bd") is null)
        {
            var admin = new ApplicationUser
            {
                UserName = "admin@test.bd",
                Email = "admin@test.bd",
                FullName = "Test Admin",
                EmailConfirmed = true,
                IsActive = true
            };
            await userManager.CreateAsync(admin, "Admin@1234!");
            await userManager.AddToRoleAsync(admin, AppRoles.Admin);
        }
    }
}

public class AuthenticationTests
{
    private static async Task<string> ExtractAntiForgeryTokenAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        var html = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"GET {url} returned {(int)response.StatusCode}: {html[..Math.Min(500, html.Length)]}");
        var match = Regex.Match(html, @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""");
        Assert.True(match.Success, $"Anti-forgery token not found on {url}");
        return match.Groups[1].Value;
    }

    [Fact]
    public async Task Register_ValidCustomer_CreatesUserWithCustomerRoleOnly()
    {
        await using var factory = new SecureBankWebFactory();
        await factory.SeedRolesAndStaffAsync();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

        var token = await ExtractAntiForgeryTokenAsync(client, "/Account/Register");

        var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["FullName"] = "Ayesha Rahman",
            ["Email"] = "ayesha@example.com",
            ["PhoneNumber"] = "+8801711000001",
            ["NationalId"] = "1995123456",
            ["Password"] = "Secure@1234!",
            ["ConfirmPassword"] = "Secure@1234!"
        });

        var response = await client.PostAsync("/Account/Register", form);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Customer/Dashboard", response.Headers.Location?.OriginalString);

        using var scope = factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var created = await userManager.FindByEmailAsync("ayesha@example.com");
        Assert.NotNull(created);
        Assert.True(await userManager.IsInRoleAsync(created, AppRoles.Customer));
        Assert.False(await userManager.IsInRoleAsync(created, AppRoles.Admin));
        Assert.False(await userManager.IsInRoleAsync(created, AppRoles.Employee));
    }

    [Fact]
    public async Task Register_DuplicateEmail_ReturnsValidationError()
    {
        await using var factory = new SecureBankWebFactory();
        await factory.SeedRolesAndStaffAsync();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

        var token = await ExtractAntiForgeryTokenAsync(client, "/Account/Register");

        var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["FullName"] = "Duplicate Admin",
            ["Email"] = "admin@test.bd",
            ["Password"] = "Secure@1234!",
            ["ConfirmPassword"] = "Secure@1234!"
        });

        var response = await client.PostAsync("/Account/Register", form);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("already exists", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Login_ValidAdminCredentials_RedirectsToAdminDashboard()
    {
        await using var factory = new SecureBankWebFactory();
        await factory.SeedRolesAndStaffAsync();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

        var token = await ExtractAntiForgeryTokenAsync(client, "/Account/Login");

        var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["Email"] = "admin@test.bd",
            ["Password"] = "Admin@1234!"
        });

        var response = await client.PostAsync("/Account/Login", form);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Admin/Dashboard", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Login_InvalidPassword_ReturnsErrorAndDoesNotRedirect()
    {
        await using var factory = new SecureBankWebFactory();
        await factory.SeedRolesAndStaffAsync();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

        var token = await ExtractAntiForgeryTokenAsync(client, "/Account/Login");

        var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["Email"] = "admin@test.bd",
            ["Password"] = "WrongPassword@999!"
        });

        var response = await client.PostAsync("/Account/Login", form);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("Invalid email address or password", body);
    }

    [Theory]
    [InlineData("/Customer/Dashboard")]
    [InlineData("/Employee/Dashboard")]
    [InlineData("/Admin/Dashboard")]
    public async Task ProtectedEndpoints_UnauthenticatedUser_RedirectsToLogin(string path)
    {
        await using var factory = new SecureBankWebFactory();
        await factory.SeedRolesAndStaffAsync();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/Account/Login", response.Headers.Location?.AbsolutePath);
    }

    [Fact]
    public async Task Customer_AccessingAdminAndEmployeeDashboards_TriggersAccessDenied()
    {
        await using var factory = new SecureBankWebFactory();
        await factory.SeedRolesAndStaffAsync();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true
        });

        var token = await ExtractAntiForgeryTokenAsync(client, "/Account/Register");
        var registerForm = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["FullName"] = "Customer User",
            ["Email"] = "cust@example.com",
            ["Password"] = "Secure@1234!",
            ["ConfirmPassword"] = "Secure@1234!"
        });
        var regResponse = await client.PostAsync("/Account/Register", registerForm);
        Assert.Equal(HttpStatusCode.Redirect, regResponse.StatusCode);

        var adminResponse = await client.GetAsync("/Admin/Dashboard");
        Assert.Equal(HttpStatusCode.Redirect, adminResponse.StatusCode);
        Assert.StartsWith("/Account/AccessDenied", adminResponse.Headers.Location?.AbsolutePath);

        var employeeResponse = await client.GetAsync("/Employee/Dashboard");
        Assert.Equal(HttpStatusCode.Redirect, employeeResponse.StatusCode);
        Assert.StartsWith("/Account/AccessDenied", employeeResponse.Headers.Location?.AbsolutePath);

        var deniedPage = await client.GetAsync("/Account/AccessDenied");
        Assert.Equal(HttpStatusCode.Forbidden, deniedPage.StatusCode);
    }
}
