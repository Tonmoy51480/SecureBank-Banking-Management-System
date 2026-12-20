# SecureBank Database Design

## 1. Entity-Relationship Overview

```mermaid
erDiagram
    AspNetUsers ||--o{ BankAccounts : owns
    AspNetUsers ||--o{ LoanApplications : submits
    AspNetUsers ||--o{ Notifications : receives
    BankAccounts ||--o{ BankTransactions : records
    BankAccounts ||--o{ LoanApplications : "disburses to"
    LoanApplications ||--o{ LoanInstallments : schedules
    LoanApplications ||--o{ LoanRepayments : tracks
    LoanInstallments ||--o| LoanRepayments : "settled by"
    BankAccounts ||--o{ LoanRepayments : debits
```

---

## 2. Main Entities & Precision

| Table | Key Columns | Precision / Constraints |
| :--- | :--- | :--- |
| **`AspNetUsers`** | `Id`, `Email`, `FullName`, `NationalId`, `KycVerified`, `IsActive` | Unique `NormalizedUserName`, Identity password hashes |
| **`BankAccounts`** | `Id`, `AccountNumber`, `UserId`, `AccountType`, `Status`, `Balance`, `InterestRate`, `RowVersion` | `Balance` `decimal(18,2)`, `InterestRate` `decimal(5,2)`, unique `AccountNumber`, `RowVersion` concurrency token, `Restrict` delete on `UserId` |
| **`BankTransactions`** | `Id`, `ReferenceNumber`, `IdempotencyKey`, `BankAccountId`, `Type`, `Status`, `Amount`, `BalanceBefore`, `BalanceAfter` | Monetary columns `decimal(18,2)`, unique `ReferenceNumber`, filtered unique `IdempotencyKey` (`WHERE [IdempotencyKey] IS NOT NULL`) |
| **`LoanApplications`** | `Id`, `ApplicationNumber`, `UserId`, `DisbursementAccountId`, `RequestedAmount`, `ApprovedAmount`, `OutstandingPrincipal`, `InterestRate`, `MonthlyInstallment`, `RowVersion` | Monetary columns `decimal(18,2)`, `InterestRate` `decimal(5,2)`, unique `ApplicationNumber`, `RowVersion` |
| **`LoanInstallments`** | `Id`, `LoanApplicationId`, `InstallmentNumber`, `DueDateUtc`, `OpeningPrincipal`, `PrincipalComponent`, `InterestComponent`, `TotalInstallment`, `ClosingPrincipal`, `Status`, `RowVersion` | Monetary columns `decimal(18,2)`, unique `(LoanApplicationId, InstallmentNumber)`, `RowVersion` |
| **`LoanRepayments`** | `Id`, `ReferenceNumber`, `IdempotencyKey`, `LoanApplicationId`, `LoanInstallmentId`, `BankAccountId`, `BankTransactionId`, `PrincipalPaid`, `InterestPaid`, `TotalPaid`, `OutstandingAfter` | Monetary columns `decimal(18,2)`, unique `ReferenceNumber`, unique `LoanInstallmentId`, filtered unique `IdempotencyKey` |
| **`Notifications`** | `Id`, `UserId`, `Title`, `Message`, `Type`, `IsRead`, `CreatedAt` | Composite index `(UserId, IsRead, CreatedAt)` |
| **`AuditLogs`** | `Id`, `UserId`, `UserEmail`, `Action`, `EntityName`, `EntityId`, `Details`, `IpAddress`, `CreatedAt` | Indexes on `CreatedAt` and `UserId` |

---

## 3. Migrations & Safe Deployment Procedure

Applied migrations:
1. `20261220061437_InitialCreate`
2. `20261220070411_AddLoanInstallmentsAndRepayments`

### Safe Production Migration Checklist
1. **Back up first:** Take a full SQL Server backup (`BACKUP DATABASE [SecureBankDb] TO DISK = '...' WITH CHECKSUM`) before any schema change.
2. **Inspect pending migrations:**
   ```powershell
   dotnet tool run dotnet-ef migrations list --project src/SecureBank.Infrastructure --startup-project src/SecureBank.Web
   ```
3. **Generate idempotent SQL script for DBA review:**
   ```powershell
   dotnet tool run dotnet-ef migrations script --idempotent --project src/SecureBank.Infrastructure --startup-project src/SecureBank.Web -o migrate.sql
   ```
4. **Apply only after review:** Never run `EnsureDeleted`, `DROP TABLE`, or `TRUNCATE` in production.
