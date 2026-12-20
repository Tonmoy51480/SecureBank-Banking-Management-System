using SecureBank.Core.DTOs;

namespace SecureBank.Core.Interfaces;

public interface ITransactionService
{
    Task<TransactionResultDto> DepositAsync(
        TransactionRequestDto request,
        string actorUserId,
        bool isStaff,
        CancellationToken cancellationToken = default);

    Task<TransactionResultDto> WithdrawAsync(
        TransactionRequestDto request,
        string actorUserId,
        bool isStaff,
        CancellationToken cancellationToken = default);

    Task<TransactionResultDto> TransferAsync(
        TransactionRequestDto request,
        string actorUserId,
        bool isStaff,
        CancellationToken cancellationToken = default);

    Task<AccountBalanceDto?> GetBalanceAsync(
        int accountId,
        string actorUserId,
        bool isStaff,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AccountBalanceDto>> GetCustomerAccountsAsync(
        string customerUserId,
        CancellationToken cancellationToken = default);

    Task<PagedResultDto<TransactionLedgerItemDto>> GetTransactionHistoryAsync(
        TransactionHistoryFilterDto filter,
        string actorUserId,
        bool isStaff,
        CancellationToken cancellationToken = default);
}
