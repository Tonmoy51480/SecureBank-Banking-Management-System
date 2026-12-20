using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SecureBank.Core.Entities;

namespace SecureBank.Infrastructure.Data;

public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public DbSet<BankAccount> BankAccounts => Set<BankAccount>();
    public DbSet<BankTransaction> BankTransactions => Set<BankTransaction>();
    public DbSet<LoanApplication> LoanApplications => Set<LoanApplication>();
    public DbSet<LoanInstallment> LoanInstallments => Set<LoanInstallment>();
    public DbSet<LoanRepayment> LoanRepayments => Set<LoanRepayment>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<BankAccount>(entity =>
        {
            entity.HasIndex(e => e.AccountNumber).IsUnique();
            entity.Property(e => e.Balance).HasPrecision(18, 2);
            entity.Property(e => e.InterestRate).HasPrecision(5, 2);
            entity.Property(e => e.RowVersion).IsRowVersion();

            entity.HasOne(e => e.User)
                  .WithMany(u => u.BankAccounts)
                  .HasForeignKey(e => e.UserId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<BankTransaction>(entity =>
        {
            entity.HasIndex(e => e.ReferenceNumber).IsUnique();
            entity.HasIndex(e => e.IdempotencyKey)
                  .IsUnique()
                  .HasFilter("[IdempotencyKey] IS NOT NULL");

            entity.Property(e => e.Amount).HasPrecision(18, 2);
            entity.Property(e => e.BalanceBefore).HasPrecision(18, 2);
            entity.Property(e => e.BalanceAfter).HasPrecision(18, 2);

            entity.HasOne(e => e.BankAccount)
                  .WithMany(a => a.Transactions)
                  .HasForeignKey(e => e.BankAccountId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<LoanApplication>(entity =>
        {
            entity.HasIndex(e => e.ApplicationNumber).IsUnique();
            entity.Property(e => e.RequestedAmount).HasPrecision(18, 2);
            entity.Property(e => e.ApprovedAmount).HasPrecision(18, 2);
            entity.Property(e => e.OutstandingPrincipal).HasPrecision(18, 2);
            entity.Property(e => e.InterestRate).HasPrecision(5, 2);
            entity.Property(e => e.MonthlyInstallment).HasPrecision(18, 2);
            entity.Property(e => e.MonthlyIncome).HasPrecision(18, 2);
            entity.Property(e => e.RowVersion).IsRowVersion();

            entity.HasOne(e => e.User)
                  .WithMany(u => u.LoanApplications)
                  .HasForeignKey(e => e.UserId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.DisbursementAccount)
                  .WithMany()
                  .HasForeignKey(e => e.DisbursementAccountId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<LoanInstallment>(entity =>
        {
            entity.HasIndex(e => new { e.LoanApplicationId, e.InstallmentNumber }).IsUnique();
            entity.HasIndex(e => new { e.LoanApplicationId, e.Status, e.DueDateUtc });
            entity.Property(e => e.OpeningPrincipal).HasPrecision(18, 2);
            entity.Property(e => e.PrincipalComponent).HasPrecision(18, 2);
            entity.Property(e => e.InterestComponent).HasPrecision(18, 2);
            entity.Property(e => e.TotalInstallment).HasPrecision(18, 2);
            entity.Property(e => e.ClosingPrincipal).HasPrecision(18, 2);
            entity.Property(e => e.RowVersion).IsRowVersion();

            entity.HasOne(e => e.LoanApplication)
                  .WithMany(l => l.Installments)
                  .HasForeignKey(e => e.LoanApplicationId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<LoanRepayment>(entity =>
        {
            entity.HasIndex(e => e.ReferenceNumber).IsUnique();
            entity.HasIndex(e => e.IdempotencyKey)
                  .IsUnique()
                  .HasFilter("[IdempotencyKey] IS NOT NULL");
            entity.HasIndex(e => e.LoanInstallmentId).IsUnique();

            entity.Property(e => e.PrincipalPaid).HasPrecision(18, 2);
            entity.Property(e => e.InterestPaid).HasPrecision(18, 2);
            entity.Property(e => e.TotalPaid).HasPrecision(18, 2);
            entity.Property(e => e.OutstandingAfter).HasPrecision(18, 2);

            entity.HasOne(e => e.LoanApplication)
                  .WithMany(l => l.Repayments)
                  .HasForeignKey(e => e.LoanApplicationId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.LoanInstallment)
                  .WithMany()
                  .HasForeignKey(e => e.LoanInstallmentId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.BankAccount)
                  .WithMany()
                  .HasForeignKey(e => e.BankAccountId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Notification>(entity =>
        {
            entity.HasIndex(e => new { e.UserId, e.IsRead, e.CreatedAt });

            entity.HasOne(e => e.User)
                  .WithMany(u => u.Notifications)
                  .HasForeignKey(e => e.UserId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<AuditLog>(entity =>
        {
            entity.HasIndex(e => e.CreatedAt);
            entity.HasIndex(e => e.UserId);
        });
    }
}
