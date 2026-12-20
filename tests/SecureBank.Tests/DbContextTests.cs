using Microsoft.EntityFrameworkCore;
using SecureBank.Core.Entities;
using SecureBank.Core.Enums;
using SecureBank.Infrastructure.Data;

namespace SecureBank.Tests;

public class DbContextTests
{
    [Fact]
    public async Task ApplicationDbContext_CanCreateAndQueryBankAccount()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        await using var context = new ApplicationDbContext(options);

        var user = new ApplicationUser
        {
            Id = "user-1",
            UserName = "test@securebank.com.bd",
            Email = "test@securebank.com.bd",
            FullName = "Test Customer"
        };

        var account = new BankAccount
        {
            AccountNumber = "SB-1001-999001",
            UserId = user.Id,
            AccountType = AccountType.Savings,
            Status = AccountStatus.Active,
            Balance = 5000.00m,
            Currency = "BDT"
        };

        context.Users.Add(user);
        context.BankAccounts.Add(account);
        await context.SaveChangesAsync();

        var saved = await context.BankAccounts.FirstOrDefaultAsync(a => a.AccountNumber == "SB-1001-999001");
        Assert.NotNull(saved);
        Assert.Equal(5000.00m, saved.Balance);
        Assert.Equal(AccountType.Savings, saved.AccountType);
    }
}
