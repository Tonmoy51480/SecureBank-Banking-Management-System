using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SecureBank.Core.Constants;
using SecureBank.Core.Entities;
using SecureBank.Core.Enums;

namespace SecureBank.Infrastructure.Data;

public static class DbInitializer
{
    public static async Task SeedAsync(IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();

        await context.Database.MigrateAsync();

        foreach (var roleName in AppRoles.All)
        {
            if (!await roleManager.RoleExistsAsync(roleName))
            {
                await roleManager.CreateAsync(new IdentityRole(roleName));
            }
        }

        // Demo credentials must be supplied via User Secrets or environment variables in Development.
        var adminPassword = configuration["SeedUsers:AdminPassword"];
        if (!string.IsNullOrWhiteSpace(adminPassword))
        {
            await EnsureUserAsync(
                userManager,
                email: "admin@securebank.com.bd",
                password: adminPassword,
                fullName: "System Administrator",
                role: AppRoles.Admin,
                kycVerified: true);
        }

        var employeePassword = configuration["SeedUsers:EmployeePassword"];
        if (!string.IsNullOrWhiteSpace(employeePassword))
        {
            await EnsureUserAsync(
                userManager,
                email: "employee@securebank.com.bd",
                password: employeePassword,
                fullName: "Tanvir Ahmed (Branch Officer)",
                role: AppRoles.Employee,
                kycVerified: true);
        }

        var customerPassword = configuration["SeedUsers:CustomerPassword"];
        ApplicationUser? demoCustomer = null;
        if (!string.IsNullOrWhiteSpace(customerPassword))
        {
            demoCustomer = await EnsureUserAsync(
                userManager,
                email: "customer@securebank.com.bd",
                password: customerPassword,
                fullName: "Nusrat Jahan",
                role: AppRoles.Customer,
                kycVerified: true);
        }

        if (demoCustomer is not null && !await context.BankAccounts.AnyAsync(a => a.UserId == demoCustomer.Id))
        {
            var savingsAccount = new BankAccount
            {
                AccountNumber = "SB-1001-000101",
                UserId = demoCustomer.Id,
                AccountType = AccountType.Savings,
                Status = AccountStatus.Active,
                Balance = 125000.00m,
                Currency = "BDT",
                BranchCode = "DHK-001",
                InterestRate = 4.50m,
                OpenedAt = DateTime.UtcNow.AddMonths(-6)
            };

            context.BankAccounts.Add(savingsAccount);
            await context.SaveChangesAsync();

            context.BankTransactions.Add(new BankTransaction
            {
                ReferenceNumber = "TXN-INIT-000001",
                BankAccountId = savingsAccount.Id,
                Type = TransactionType.Deposit,
                Status = TransactionStatus.Completed,
                Amount = 125000.00m,
                BalanceBefore = 0.00m,
                BalanceAfter = 125000.00m,
                Description = "Initial demonstration opening deposit",
                CreatedAt = DateTime.UtcNow.AddMonths(-6),
                CreatedByUserId = demoCustomer.Id
            });

            context.Notifications.Add(new Notification
            {
                UserId = demoCustomer.Id,
                Title = "Welcome to SecureBank",
                Message = "Your SecureBank Savings Account SB-1001-000101 is active and ready for online banking.",
                Type = NotificationType.Success,
                IsRead = false
            });

            await context.SaveChangesAsync();
        }
    }

    private static async Task<ApplicationUser?> EnsureUserAsync(
        UserManager<ApplicationUser> userManager,
        string email,
        string password,
        string fullName,
        string role,
        bool kycVerified)
    {
        var user = await userManager.FindByEmailAsync(email);
        if (user is not null)
        {
            return user;
        }

        user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = fullName,
            KycVerified = kycVerified,
            IsActive = true
        };

        var result = await userManager.CreateAsync(user, password);
        if (result.Succeeded)
        {
            await userManager.AddToRoleAsync(user, role);
            return user;
        }

        return null;
    }
}
