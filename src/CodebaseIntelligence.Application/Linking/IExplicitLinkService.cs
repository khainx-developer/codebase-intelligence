using CodebaseIntelligence.Application.Abstractions.Linking;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Linking;

public interface IExplicitLinkService
{
    Task<LinkResult> LinkGitAsync(GitLinkInput input, CancellationToken ct);

    Task<LinkResult> LinkSourceCommentsAsync(WorkspaceId workspace, RepositoryId repository, CancellationToken ct);

    Task<LinkResult> LinkDocumentsAsync(
        WorkspaceId workspace,
        RepositoryId repository,
        IReadOnlyList<DocumentLinkInput> documents,
        CancellationToken ct);
}
