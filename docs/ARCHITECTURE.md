# SecureBank Architecture

## 1. Four-Layer Architecture

```mermaid
flowchart LR
    Web["SecureBank.Web (MVC Controllers, Razor Views, Policies)"] --> Core["SecureBank.Core (Entities, Enums, DTOs, Interfaces)"]
    Web --> Infra["SecureBank.Infrastructure (EF Core, Identity, Services, Repositories)"]
    Infra --> Core
    Tests["SecureBank.Tests (xUnit, WebApplicationFactory, SQL Server Tests)"] --> Web
    Tests --> Infra
    Tests --> Core
```

### Layer Responsibilities

| Project | Responsibilities |
| :--- | :--- |
| **`SecureBank.Core`** | Domain entities (`ApplicationUser`, `BankAccount`, `BankTransaction`, `LoanApplication`, `LoanInstallment`, `LoanRepayment`, `Notification`, `AuditLog`), enums, `AppRoles`, `BankingRules`, DTOs, and service/repository contracts. |
| **`SecureBank.Infrastructure`** | `ApplicationDbContext`, EF Core SQL Server configuration & migrations, `Repository<T>`, `UnitOfWork`, `DbInitializer`, and business services (`TransactionService`, `LoanService`, `EmiCalculatorService`, `StatementService`, `AuditService`, `NotificationService`, `StaffAdminService`). |
| **`SecureBank.Web`** | ASP.NET Core MVC controllers, authorization policies (`AppPolicies`), ViewModels, Razor views/layouts, security headers/CSP middleware, and static assets. |
| **`SecureBank.Tests`** | Unit tests (`EmiCalculatorTests`), HTTP integration/security tests (`AuthenticationTests`, `Phase2CAuthorizationTests`, `Phase2DAuthorizationTests`, `Phase2ESecurityAuditTests`, `Phase3PublicWebsiteTests`, `Phase4CustomerDashboardTests`, `Phase5DashboardsTests`, `Phase6EndToEndQaTests`), and SQL Server Express integration tests. |

---

## 2. Dependency Injection

`AddInfrastructure(IConfiguration)` in `SecureBank.Infrastructure/DependencyInjection.cs` registers:
- `ApplicationDbContext` with SQL Server retry-on-failure (`maxRetryCount: 3`)
- ASP.NET Core Identity (`ApplicationUser`, `IdentityRole`) with password complexity and 15-minute lockout
- `IRepository<>`, `IUnitOfWork`
- Scoped services: `ITransactionService`, `IAuditService`, `INotificationService`, `IStatementService`, `IEmiCalculatorService`, `ILoanService`, `IStaffAdminService`

---

## 3. Financial Transaction & Concurrency Flow

```mermaid
sequenceDiagram
    participant C as Customer / Staff
    participant W as Web Controller
    participant T as TransactionService
    participant DB as SQL Server

    C->>W: POST /Customer/Transfer (AntiForgery + IdempotencyKey)
    W->>T: TransferAsync(request, actorUserId, isStaff)
    T->>DB: Check IdempotencyKey replay
    T->>DB: BeginTransaction (ReadCommitted)
    T->>DB: Lock accounts in ascending Id order (UPDLOCK, ROWLOCK)
    T->>T: Validate ownership, Active status, MinBalance, DailyLimit
    T->>DB: Debit source, Credit dest, Insert TransferOut & TransferIn
    T->>DB: SaveChanges (RowVersion check) & Commit
    T-->>W: TransactionResultDto (post-commit AuditLog & Notifications)
```

### Key Safety Mechanisms
- **Atomic Transactions:** All multi-record updates (transfers, loan disbursements, EMI repayments) run inside `CreateExecutionStrategy().ExecuteAsync(...)` + `BeginTransactionAsync`.
- **Deadlock Prevention:** Transfers lock accounts in ascending `AccountId` order using `WITH (UPDLOCK, ROWLOCK)` on SQL Server.
- **Optimistic Concurrency:** `BankAccount`, `LoanApplication`, and `LoanInstallment` carry `[Timestamp] byte[] RowVersion` tokens.
- **Idempotency:** Filtered unique indexes on `BankTransactions.IdempotencyKey` and `LoanRepayments.IdempotencyKey` prevent duplicate processing.
- **Post-Commit Side Effects:** Audit logs and notifications are emitted after transaction commit; notification errors are caught and logged so committed financial state is never misrepresented.
