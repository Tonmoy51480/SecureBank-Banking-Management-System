# SecureBank Deployment & Hosting Guide

## 1. Hosting Options & Cost Estimates

> **Note:** Monthly costs below are rough **estimates** (USD) for planning and vary by region, traffic, and database tier.

| Option | Configuration Difficulty | Database Support | HTTPS & CI/CD | Maintenance | Estimated Monthly Cost |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **Azure App Service (B1/S1) + Azure SQL Database (Basic / S0)** *(Recommended)* | Low–Medium | Managed Azure SQL (automated backups, TDE) | Built-in managed TLS + GitHub Actions publish | Low (PaaS managed OS & SQL) | **~\$20–\$85 / mo (estimate)** |
| **Windows VPS / Dedicated Server with IIS + SQL Server Express/Standard** | Medium–High | Local SQL Server Express (up to 10 GB DB) or Standard | Manual IIS + Win-ACME/Let's Encrypt TLS | High (OS, IIS, SQL patching & backups) | **~\$20–\$60 / mo (estimate)** |
| **Linux Container (App Service / Container Apps) + Managed SQL Server** | Medium | Azure SQL or managed SQL Server | Built-in TLS + container registry | Low–Medium | **~\$25–\$90 / mo (estimate)** |

### Recommended Architecture
**Azure App Service (Linux or Windows, .NET 8)** paired with **Azure SQL Database** provides managed TLS, automated point-in-time database backups, transparent data encryption (TDE), and native environment-variable secret injection without managing OS or SQL Server patches.

---

## 2. Production Configuration

`src/SecureBank.Web/appsettings.Production.json` sets:
- `Database:SeedOnStartup: false` (prevents seeding demo accounts in production)
- `ConnectionStrings:DefaultConnection: ""` (must be injected at runtime)

Set required production settings via hosting environment variables or Key Vault:
- `ASPNETCORE_ENVIRONMENT=Production`
- `ConnectionStrings__DefaultConnection="Server=...;Database=SecureBankDb;..."`

For multi-instance scaling, configure persistent ASP.NET Core Data Protection keys (e.g., Azure Blob Storage + Key Vault, or `PersistKeysToDbContext`).

---

## 3. Production Security Checklist

- [x] ASP.NET Core Identity password complexity & 5-attempt lockout enabled
- [x] Role-based authorization (`AdminOnly`, `EmployeeOrAdmin`, `CustomerOnly`) enforced server-side
- [x] `[ValidateAntiForgeryToken]` on all state-changing POST actions
- [x] Parameterized EF Core queries (and interpolated `FormattableString` SQL where locking is used)
- [x] Razor HTML encoding + CSV formula-injection escaping
- [x] `Content-Security-Policy`, `X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, `Permissions-Policy`
- [x] `UseHttpsRedirection()` + `UseHsts()` in non-Development environments
- [x] `appsettings.Production.json` free of hardcoded secrets and startup seeding disabled
- [ ] Configure production TLS certificate, WAF/rate limiting, and automated SQL backups before go-live
- [ ] Perform independent security/penetration testing before handling real customer funds

---

## 4. Screenshot Plan for GitHub Portfolio

Use fictional demonstration data only and store captures under `docs/screenshots/`:
1. `01-public-homepage.png` — Public landing page (`/`)
2. `02-login.png` — Online Banking Sign In (`/Account/Login`)
3. `03-customer-dashboard.png` — Customer Overview (`/Customer/Dashboard`)
4. `04-customer-accounts.png` — Masked Accounts (`/Customer/Accounts`)
5. `05-customer-transfer.png` — Fund Transfer (`/Customer/Transfer`)
6. `06-customer-transactions.png` — Transaction History (`/Customer/Transactions`)
7. `07-customer-loans.png` — Loan Details & EMI Schedule (`/Customer/LoanDetails/{id}`)
8. `08-employee-dashboard.png` — Employee Overview & Loan Review (`/Employee/Dashboard`, `/Employee/Loans`)
9. `09-admin-dashboard.png` — Admin Overview & Chart.js Analytics (`/Admin/Dashboard`)
10. `10-admin-audit-logs.png` — Admin Audit Monitoring (`/Admin/AuditLogs`)
