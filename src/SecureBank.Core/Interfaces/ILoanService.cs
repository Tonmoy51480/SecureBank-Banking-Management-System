using SecureBank.Core.DTOs;

namespace SecureBank.Core.Interfaces;

public interface ILoanService
{
    Task<LoanOperationResultDto> SubmitApplicationAsync(
        LoanApplicationRequestDto request,
        string customerUserId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LoanApplicationDto>> GetMyApplicationsAsync(
        string customerUserId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LoanApplicationDto>> GetPendingApplicationsAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LoanApplicationDto>> GetApprovedApplicationsAsync(
        CancellationToken cancellationToken = default);

    Task<LoanSummaryDto?> GetLoanSummaryAsync(
        int loanApplicationId,
        string actorUserId,
        bool isStaff,
        CancellationToken cancellationToken = default);

    Task<LoanOperationResultDto> ApproveAsync(
        LoanDecisionDto decision,
        string staffUserId,
        CancellationToken cancellationToken = default);

    Task<LoanOperationResultDto> RejectAsync(
        LoanDecisionDto decision,
        string staffUserId,
        CancellationToken cancellationToken = default);

    Task<LoanOperationResultDto> DisburseAsync(
        int loanApplicationId,
        string staffUserId,
        CancellationToken cancellationToken = default);

    Task<LoanOperationResultDto> RepayAsync(
        LoanRepaymentRequestDto request,
        string actorUserId,
        bool isStaff,
        CancellationToken cancellationToken = default);
}
