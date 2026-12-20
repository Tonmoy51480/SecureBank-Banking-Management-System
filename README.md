# SecureBank — Banking Management System

A full-stack corporate and retail banking management web application built with **ASP.NET Core MVC (.NET 8)**, **Entity Framework Core 8**, **SQL Server**, **ASP.NET Core Identity**, **Bootstrap 5**, and **Chart.js**.

> **Disclaimer:** SecureBank is a demonstration banking management system. All seeded users, balances, office addresses, and financial records are fictional demonstration data.

---

## 1. Project Objectives

- Demonstrate a clean four-layer ASP.NET Core MVC architecture (`Core`, `Infrastructure`, `Web`, `Tests`).
- Enforce ACID-compliant financial transactions with SQL Server transactions, `RowVersion` optimistic concurrency, and idempotency-key replay protection.
- Implement role-separated portals for **Customers**, **Employees (Branch Officers)**, and **Administrators**.
- Provide reducing-balance loan EMI calculation, approval/disbursement workflows, official CSV/PDF bank statements, notifications, and immutable audit logging.

---

## 2. Key Features

- **Public Corporate Banking Website:** Responsive homepage, About Us, Services (with live EMI calculator), Personal Banking, Business Banking, Contact (validated form), and FAQ accordion.
- **Customer Portal (`/Customer/*`):** Real-time balance overview, masked account cards, fund transfers, deposits, withdrawals, filterable/paginated transaction history, CSV/PDF statement exports, notification center, loan application/repayment, and profile view.
- **Employee Portal (`/Employee/*`):** Customer search & details, masked account monitoring, loan review/approval/rejection/disbursement, and read-only transaction monitoring.
- **Admin Portal (`/Admin/*`):** Executive KPIs, Chart.js analytics, user & employee management (with self/last-admin protection), account status control, transaction monitoring, and read-only audit logs.

---

## 3. Technology Stack

| Layer | Technologies |
| :--- | :--- |
| **Backend** | C#, ASP.NET Core MVC (.NET 8), Entity Framework Core 8, ASP.NET Core Identity |
| **Database** | SQL Server / SQL Server Express |
| **Frontend** | Razor Views, HTML5, CSS3, Bootstrap 5, Bootstrap Icons, JavaScript, Chart.js |
| **PDF Export** | QuestPDF (`2024.10.3`) |
| **Testing** | xUnit, `Microsoft.AspNetCore.Mvc.Testing`, EF Core InMemory & SQL Server Express integration tests |
| **CI/CD** | GitHub Actions (`.github/workflows/dotnet.yml`) |

---

## 4. Architecture Overview

SecureBank follows a four-layer architecture:
- **`SecureBank.Core`**: Domain entities, enums, constants (`AppRoles`, `BankingRules`), DTOs, and service/repository interfaces.
- **`SecureBank.Infrastructure`**: `ApplicationDbContext`, EF Core migrations, repositories, `DbInitializer`, and concrete banking services (`TransactionService`, `LoanService`, `EmiCalculatorService`, `StatementService`, `AuditService`, `NotificationService`, `StaffAdminService`).
- **`SecureBank.Web`**: MVC controllers, authorization policies (`AppPolicies`), ViewModels, Razor views, and static assets.
- **`SecureBank.Tests`**: Unit tests, HTTP authorization/end-to-end tests, and SQL Server integration tests.

See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for detailed diagrams and design notes.

---

## 5. Project Folder Structure

```text
SecureBank.slnx
├── .github/workflows/dotnet.yml
├── docs/
│   ├── ARCHITECTURE.md
│   ├── DATABASE.md
│   └── DEPLOYMENT.md
├── src/
│   ├── SecureBank.Core/
│   ├── SecureBank.Infrastructure/
│   └── SecureBank.Web/
└── tests/
    └── SecureBank.Tests/
```

---

## 6. Database Design Overview

Core entities persisted in SQL Server:
- `ApplicationUser` (extends `IdentityUser` with `FullName`, `NationalId`, `KycVerified`, `IsActive`)
- `BankAccount` (`Balance` `decimal(18,2)`, `RowVersion` concurrency token, unique `AccountNumber`)
- `BankTransaction` (`Amount`, `BalanceBefore`, `BalanceAfter` `decimal(18,2)`, unique `ReferenceNumber`, filtered unique `IdempotencyKey`)
- `LoanApplication`, `LoanInstallment`, `LoanRepayment`
- `Notification`, `AuditLog`

See [docs/DATABASE.md](docs/DATABASE.md) for the entity-relationship diagram and constraints.

---

## 7. Authentication & Authorization

- **ASP.NET Core Identity** with hashed passwords, complexity rules (min 8 chars, upper/lower/digit/symbol), and 15-minute lockout after 5 failed attempts.
- **Roles (`AppRoles`):** `Admin`, `Employee`, `Customer`. Public registration (`/Account/Register`) assigns `Customer` only.
- **Policies (`AppPolicies`):** `AdminOnly`, `EmployeeOrAdmin`, `CustomerOnly`.
- **Anti-Forgery & Headers:** `[ValidateAntiForgeryToken]` on state-changing POST actions, HTTP-only cookies, `X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, `Permissions-Policy`, and `Content-Security-Policy`.

---

## 8. Banking Transaction Workflow

1. **Deposit / Withdrawal:** Validates positive 2-decimal `decimal` amounts, account ownership (`isStaff || account.UserId == actorUserId`), `AccountStatus.Active`, minimum balance (`Savings: 500`, `Current: 1,000`, `FixedDeposit: 10,000`), and daily debit limit (`200,000`).
2. **Fund Transfer:** Executes inside `BeginTransactionAsync(IsolationLevel.ReadCommitted)` with ascending `AccountId` lock ordering (`WITH (UPDLOCK, ROWLOCK)` on SQL Server), creating paired `TransferOut` and `TransferIn` ledger entries atomically.
3. **Idempotency & Concurrency:** Replays matching `IdempotencyKey` requests without double-debiting; `RowVersion` detects concurrent modifications.

---

## 9. Loan & EMI Functionality

- **EMI Engine (`EmiCalculatorService`):** Standard reducing-balance formula $\text{EMI} = P \cdot r \cdot (1+r)^n / ((1+r)^n - 1)$ with nominal monthly rate ($\text{APR}/12/100$), separate zero-interest handling, and final-installment rounding adjustment so closing principal reaches `0.00`.
- **Workflow:** Customer applies (`/Customer/ApplyLoan`) → Employee/Admin approves or rejects (`/Employee/Loans`) → Employee/Admin disburses (credits account + generates `LoanInstallment` schedule atomically) → Customer repays EMIs (`/Customer/LoanDetails/{id}`).

---

## 10. Dashboards

- **Customer Dashboard (`/Customer/Dashboard`):** Account balances, quick actions, recent transactions, notifications, and loan summary.
- **Employee Dashboard (`/Employee/Dashboard`):** Customer lookup, masked account monitoring, loan review/disbursement, and transaction monitoring.
- **Admin Dashboard (`/Admin/Dashboard`):** KPI cards, Chart.js analytics (monthly volume, account status, transaction types, loan statuses), user/employee management, account status control, and audit logs.

---

## 11. Installation & Local Setup

### Prerequisites
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- SQL Server Express or SQL Server Developer/LocalDB

### Configuration
Update `ConnectionStrings:DefaultConnection` in `src/SecureBank.Web/appsettings.Development.json` or via .NET User Secrets:

```powershell
dotnet user-secrets init --project src/SecureBank.Web
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=.\SQLEXPRESS05;Database=SecureBankDb;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True" --project src/SecureBank.Web
```

### Database Migration
```powershell
dotnet tool restore
dotnet tool run dotnet-ef database update --project src/SecureBank.Infrastructure --startup-project src/SecureBank.Web
```

### Run the Application
```powershell
dotnet restore SecureBank.slnx
dotnet build SecureBank.slnx --no-restore
dotnet run --project src/SecureBank.Web
```

### Run Automated Tests
```powershell
# Full suite (requires .\SQLEXPRESS05 for SQL Server integration tests)
dotnet test tests/SecureBank.Tests/SecureBank.Tests.csproj

# Unit & HTTP integration tests only (no SQL Server required)
dotnet test tests/SecureBank.Tests/SecureBank.Tests.csproj --filter "FullyQualifiedName!~SqlServer"
```

---

## 12. Development Demo Accounts

In `Development` mode (`ASPNETCORE_ENVIRONMENT=Development`) with `Database:SeedOnStartup` set to `true`, `DbInitializer` seeds roles and optional demo accounts (`admin@securebank.com.bd`, `employee@securebank.com.bd`, `customer@securebank.com.bd`) **only when their passwords are supplied via .NET User Secrets or environment variables**:

```powershell
dotnet user-secrets set "SeedUsers:AdminPassword" "<your-dev-admin-password>" --project src/SecureBank.Web
dotnet user-secrets set "SeedUsers:EmployeePassword" "<your-dev-employee-password>" --project src/SecureBank.Web
dotnet user-secrets set "SeedUsers:CustomerPassword" "<your-dev-customer-password>" --project src/SecureBank.Web
```

In `Production` (`appsettings.Production.json`), `Database:SeedOnStartup` is `false` and `Program.cs` enforces `app.Environment.IsDevelopment()` before running `DbInitializer.SeedAsync`.

---

## 13. Screenshots

Capture and add screenshots of the running local app to `docs/screenshots/` following the plan in [docs/DEPLOYMENT.md](docs/DEPLOYMENT.md#screenshot-plan-for-github-portfolio):
- Public Homepage & Login Page
- Customer Overview, Accounts, Fund Transfer, History & Loans
- Employee Dashboard & Loan Review
- Admin Dashboard & Chart.js Analytics

---

## 14. Security Considerations

- Production configuration (`appsettings.Production.json`) sets `Database:SeedOnStartup` to `false` and leaves `DefaultConnection` empty so credentials must be injected via environment variables or a secret manager.
- Automated tests verify key workflows, but independent penetration testing and infrastructure hardening (TLS, WAF/rate-limiting, DB backups, TDE) are required before live financial use.

---

## 15. Future Improvements

- Dedicated KYC document submission and verification workflow (`KycSubmission` entity + service).
- Background outbox worker for asynchronous email/SMS notifications.
- Distributed Data Protection key ring (Azure Blob / Redis / SQL) for multi-instance scaling.
- Rate limiting on authentication and calculation endpoints.

---

## 16. License

This project is provided for educational and portfolio demonstration purposes. See repository terms or add an `MIT` / `Apache-2.0` `LICENSE` file as desired.
