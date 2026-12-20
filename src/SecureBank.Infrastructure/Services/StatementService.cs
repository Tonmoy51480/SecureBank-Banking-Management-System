using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SecureBank.Core.DTOs;
using SecureBank.Core.Enums;
using SecureBank.Core.Interfaces;
using SecureBank.Infrastructure.Data;

namespace SecureBank.Infrastructure.Services;

public class StatementService : IStatementService
{
    private readonly ApplicationDbContext _context;

    static StatementService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public StatementService(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<BankStatementDto?> GetStatementAsync(
        StatementRequestDto request,
        string actorUserId,
        bool isStaff,
        CancellationToken cancellationToken = default)
    {
        return await BuildStatementInternalAsync(request, actorUserId, isStaff, unpaged: false, cancellationToken);
    }

    public async Task<byte[]?> ExportCsvAsync(
        StatementRequestDto request,
        string actorUserId,
        bool isStaff,
        CancellationToken cancellationToken = default)
    {
        var statement = await BuildStatementInternalAsync(request, actorUserId, isStaff, unpaged: true, cancellationToken);
        if (statement is null) return null;

        var sb = new StringBuilder();
        sb.AppendLine("SecureBank Official Account Statement");
        sb.AppendLine($"Account Number,{EscapeCsv(statement.MaskedAccountNumber)}");
        sb.AppendLine($"Account Holder,{EscapeCsv(statement.AccountHolderName)}");
        sb.AppendLine($"Account Type,{EscapeCsv(statement.AccountType.ToString())}");
        sb.AppendLine($"Currency,{EscapeCsv(statement.Currency)}");
        sb.AppendLine($"Period (UTC),{statement.StartDateUtc:yyyy-MM-dd HH:mm:ss} to {statement.EndDateUtc:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine($"Opening Balance,{statement.OpeningBalance.ToString("F2", CultureInfo.InvariantCulture)}");
        sb.AppendLine($"Total Deposits,{statement.TotalDeposits.ToString("F2", CultureInfo.InvariantCulture)}");
        sb.AppendLine($"Total Withdrawals,{statement.TotalWithdrawals.ToString("F2", CultureInfo.InvariantCulture)}");
        sb.AppendLine($"Closing Balance,{statement.ClosingBalance.ToString("F2", CultureInfo.InvariantCulture)}");
        sb.AppendLine();
        sb.AppendLine("Date (UTC),Reference Number,Type,Description,Amount,Balance Before,Balance After,Status");

        foreach (var tx in statement.Transactions.Items)
        {
            sb.AppendLine(string.Join(",",
                tx.CreatedAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                EscapeCsv(tx.ReferenceNumber),
                EscapeCsv(tx.Type.ToString()),
                EscapeCsv(tx.Description),
                tx.Amount.ToString("F2", CultureInfo.InvariantCulture),
                tx.BalanceBefore.ToString("F2", CultureInfo.InvariantCulture),
                tx.BalanceAfter.ToString("F2", CultureInfo.InvariantCulture),
                EscapeCsv(tx.Status.ToString())));
        }

        return Encoding.UTF8.GetBytes(sb.ToString());
    }

    public async Task<byte[]?> ExportPdfAsync(
        StatementRequestDto request,
        string actorUserId,
        bool isStaff,
        CancellationToken cancellationToken = default)
    {
        var statement = await BuildStatementInternalAsync(request, actorUserId, isStaff, unpaged: true, cancellationToken);
        if (statement is null) return null;

        var navy = "#172B4D";
        var red = "#B5121B";
        var lightBg = "#F3F5F8";

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(32);
                page.DefaultTextStyle(x => x.FontSize(9.5f).FontColor("#1E293B"));

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(left =>
                        {
                            left.Item().Text("SecureBank PLC").FontSize(18).Bold().FontColor(navy);
                            left.Item().Text("Official Account Statement").FontSize(10).FontColor(red).SemiBold();
                        });
                        row.ConstantItem(180).AlignRight().Column(right =>
                        {
                            right.Item().Text($"Account: {statement.MaskedAccountNumber}").SemiBold();
                            right.Item().Text($"Holder: {statement.AccountHolderName}").FontSize(8.5f);
                            right.Item().Text($"Period: {statement.StartDateUtc:yyyy-MM-dd} to {statement.EndDateUtc:yyyy-MM-dd}").FontSize(8.5f);
                        });
                    });
                    col.Item().PaddingTop(8).LineHorizontal(1.5f).LineColor(red);
                });

                page.Content().PaddingVertical(12).Column(col =>
                {
                    col.Item().Background(lightBg).Padding(10).Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text("Opening Balance").FontSize(8).FontColor("#64748B");
                            c.Item().Text($"{statement.Currency} {statement.OpeningBalance:N2}").Bold();
                        });
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text("Total Deposits").FontSize(8).FontColor("#64748B");
                            c.Item().Text($"{statement.Currency} {statement.TotalDeposits:N2}").Bold().FontColor("#15803D");
                        });
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text("Total Withdrawals").FontSize(8).FontColor("#64748B");
                            c.Item().Text($"{statement.Currency} {statement.TotalWithdrawals:N2}").Bold().FontColor(red);
                        });
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text("Closing Balance").FontSize(8).FontColor("#64748B");
                            c.Item().Text($"{statement.Currency} {statement.ClosingBalance:N2}").Bold().FontColor(navy);
                        });
                    });

                    col.Item().PaddingTop(14).Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.ConstantColumn(82);
                            columns.ConstantColumn(115);
                            columns.ConstantColumn(65);
                            columns.RelativeColumn();
                            columns.ConstantColumn(68);
                            columns.ConstantColumn(72);
                        });

                        table.Header(header =>
                        {
                            header.Cell().Background(navy).Padding(5).Text("Date (UTC)").FontColor("#FFFFFF").Bold().FontSize(8.5f);
                            header.Cell().Background(navy).Padding(5).Text("Reference").FontColor("#FFFFFF").Bold().FontSize(8.5f);
                            header.Cell().Background(navy).Padding(5).Text("Type").FontColor("#FFFFFF").Bold().FontSize(8.5f);
                            header.Cell().Background(navy).Padding(5).Text("Description").FontColor("#FFFFFF").Bold().FontSize(8.5f);
                            header.Cell().Background(navy).Padding(5).AlignRight().Text("Amount").FontColor("#FFFFFF").Bold().FontSize(8.5f);
                            header.Cell().Background(navy).Padding(5).AlignRight().Text("Balance").FontColor("#FFFFFF").Bold().FontSize(8.5f);
                        });

                        foreach (var tx in statement.Transactions.Items)
                        {
                            table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(tx.CreatedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)).FontSize(8);
                            table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(tx.ReferenceNumber).FontSize(8);
                            table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(tx.Type.ToString()).FontSize(8);
                            table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(tx.Description).FontSize(8);
                            table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).AlignRight().Text(tx.Amount.ToString("N2", CultureInfo.InvariantCulture)).FontSize(8);
                            table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).AlignRight().Text(tx.BalanceAfter.ToString("N2", CultureInfo.InvariantCulture)).FontSize(8);
                        }
                    });
                });

                page.Footer().AlignCenter().Text(text =>
                {
                    text.Span("SecureBank PLC • Generated UTC ").FontSize(8).FontColor("#64748B");
                    text.Span($"{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} • Page ").FontSize(8).FontColor("#64748B");
                    text.CurrentPageNumber().FontSize(8).FontColor("#64748B");
                    text.Span(" of ").FontSize(8).FontColor("#64748B");
                    text.TotalPages().FontSize(8).FontColor("#64748B");
                });
            });
        });

        return document.GeneratePdf();
    }

    private async Task<BankStatementDto?> BuildStatementInternalAsync(
        StatementRequestDto request,
        string actorUserId,
        bool isStaff,
        bool unpaged,
        CancellationToken cancellationToken)
    {
        var query = _context.BankAccounts
            .AsNoTracking()
            .Include(a => a.User)
            .Where(a => a.Id == request.AccountId);

        if (!isStaff)
        {
            query = query.Where(a => a.UserId == actorUserId);
        }

        var account = await query.FirstOrDefaultAsync(cancellationToken);
        if (account is null) return null;

        var endUtc = request.EndDateUtc ?? DateTime.UtcNow;
        var startUtc = request.StartDateUtc ?? endUtc.AddMonths(-1);
        if (startUtc > endUtc)
        {
            (startUtc, endUtc) = (endUtc, startUtc);
        }

        var lastBeforeStart = await _context.BankTransactions
            .AsNoTracking()
            .Where(t => t.BankAccountId == account.Id && t.Status == TransactionStatus.Completed && t.CreatedAt < startUtc)
            .OrderByDescending(t => t.CreatedAt)
            .ThenByDescending(t => t.Id)
            .Select(t => (decimal?)t.BalanceAfter)
            .FirstOrDefaultAsync(cancellationToken);

        decimal openingBalance;
        if (lastBeforeStart.HasValue)
        {
            openingBalance = lastBeforeStart.Value;
        }
        else
        {
            var firstOnOrAfterStart = await _context.BankTransactions
                .AsNoTracking()
                .Where(t => t.BankAccountId == account.Id && t.Status == TransactionStatus.Completed && t.CreatedAt >= startUtc)
                .OrderBy(t => t.CreatedAt)
                .ThenBy(t => t.Id)
                .Select(t => (decimal?)t.BalanceBefore)
                .FirstOrDefaultAsync(cancellationToken);

            openingBalance = firstOnOrAfterStart ?? account.Balance;
        }

        var lastInOrBeforePeriod = await _context.BankTransactions
            .AsNoTracking()
            .Where(t => t.BankAccountId == account.Id && t.Status == TransactionStatus.Completed && t.CreatedAt <= endUtc)
            .OrderByDescending(t => t.CreatedAt)
            .ThenByDescending(t => t.Id)
            .Select(t => (decimal?)t.BalanceAfter)
            .FirstOrDefaultAsync(cancellationToken);

        var closingBalance = lastInOrBeforePeriod ?? openingBalance;

        var periodQuery = _context.BankTransactions
            .AsNoTracking()
            .Where(t => t.BankAccountId == account.Id
                        && t.Status == TransactionStatus.Completed
                        && t.CreatedAt >= startUtc
                        && t.CreatedAt <= endUtc);

        var totalDeposits = await periodQuery
            .Where(t => t.Type == TransactionType.Deposit || t.Type == TransactionType.TransferIn || t.Type == TransactionType.LoanDisbursement)
            .SumAsync(t => (decimal?)t.Amount, cancellationToken) ?? 0m;

        var totalWithdrawals = await periodQuery
            .Where(t => t.Type == TransactionType.Withdrawal || t.Type == TransactionType.TransferOut || t.Type == TransactionType.LoanRepayment)
            .SumAsync(t => (decimal?)t.Amount, cancellationToken) ?? 0m;

        var totalCount = await periodQuery.CountAsync(cancellationToken);
        var page = unpaged ? 1 : Math.Max(1, request.Page);
        var pageSize = unpaged ? Math.Max(1, totalCount) : Math.Clamp(request.PageSize, 1, 100);

        var itemsQuery = periodQuery
            .OrderBy(t => t.CreatedAt)
            .ThenBy(t => t.Id);

        var items = await (unpaged ? itemsQuery : itemsQuery.Skip((page - 1) * pageSize).Take(pageSize))
            .Select(t => new TransactionLedgerItemDto
            {
                Id = t.Id,
                ReferenceNumber = t.ReferenceNumber,
                BankAccountId = t.BankAccountId,
                AccountNumber = account.AccountNumber,
                CounterpartyAccountNumber = t.CounterpartyAccountNumber,
                Type = t.Type,
                Status = t.Status,
                Amount = t.Amount,
                BalanceBefore = t.BalanceBefore,
                BalanceAfter = t.BalanceAfter,
                Description = t.Description,
                CreatedAt = t.CreatedAt
            })
            .ToListAsync(cancellationToken);

        return new BankStatementDto
        {
            AccountId = account.Id,
            MaskedAccountNumber = MaskAccountNumber(account.AccountNumber),
            AccountHolderName = account.User?.FullName ?? "Customer",
            AccountType = account.AccountType,
            Currency = account.Currency,
            StartDateUtc = startUtc,
            EndDateUtc = endUtc,
            OpeningBalance = openingBalance,
            ClosingBalance = closingBalance,
            TotalDeposits = totalDeposits,
            TotalWithdrawals = totalWithdrawals,
            Transactions = new PagedResultDto<TransactionLedgerItemDto>
            {
                Items = items,
                TotalCount = totalCount,
                Page = page,
                PageSize = pageSize
            }
        };
    }

    private static string MaskAccountNumber(string accountNumber)
    {
        if (string.IsNullOrWhiteSpace(accountNumber)) return "****";
        return accountNumber.Length <= 4
            ? new string('*', accountNumber.Length)
            : $"****{accountNumber[^4..]}";
    }

    private static string EscapeCsv(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "\"\"";
        var sanitized = value;
        var trimmed = sanitized.TrimStart();
        if (trimmed.Length > 0 && trimmed[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            sanitized = "'" + sanitized;
        }
        return $"\"{sanitized.Replace("\"", "\"\"")}\"";
    }
}
