using SecureBank.Core.DTOs;

namespace SecureBank.Core.Interfaces;

public interface IStatementService
{
    Task<BankStatementDto?> GetStatementAsync(
        StatementRequestDto request,
        string actorUserId,
        bool isStaff,
        CancellationToken cancellationToken = default);

    Task<byte[]?> ExportCsvAsync(
        StatementRequestDto request,
        string actorUserId,
        bool isStaff,
        CancellationToken cancellationToken = default);

    Task<byte[]?> ExportPdfAsync(
        StatementRequestDto request,
        string actorUserId,
        bool isStaff,
        CancellationToken cancellationToken = default);
}
