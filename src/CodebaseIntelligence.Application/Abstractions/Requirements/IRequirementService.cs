using CodebaseIntelligence.Application.Abstractions.Query;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.Requirements;

public interface IRequirementService
{
    Task<ServiceResult<Page<RequirementHit>>> SearchRequirementsAsync(
        WorkspaceId ws,
        string query,
        RequirementFilter filter,
        PageRequest page,
        CancellationToken ct);

    Task<ServiceResult<IssueContext>> GetIssueContextAsync(
        WorkspaceId ws,
        string issueKey,
        bool includeComments,
        CancellationToken ct);

    Task<ServiceResult<Page<RelatedIssue>>> GetRelatedIssuesAsync(
        WorkspaceId ws,
        string issueKey,
        PageRequest page,
        CancellationToken ct);
}
