using CodebaseIntelligence.Application.Abstractions.Query;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.Registration;

public enum ServiceOutcome
{
    Ok,
    Created,
    NotFound,
    Conflict,
    Invalid,
}

public sealed record ServiceResult<T>(ServiceOutcome Outcome, T? Value, string? Error);

public sealed record WorkspaceDto(WorkspaceId Id, string Name, DateTimeOffset CreatedAt);

public sealed record RepositoryDto(
    RepositoryId Id,
    WorkspaceId WorkspaceId,
    string Name,
    string Location,
    string DefaultBranch,
    string? LastIndexedCommit,
    DateTimeOffset CreatedAt);

public sealed record RepositorySummaryDto(RepositoryId Id, string Name, string DefaultBranch, string? LastIndexedCommit);

public sealed record IngestionJobDto(
    IngestionJobId Id,
    RepositoryId RepositoryId,
    IngestionJobStatus Status,
    IngestionPhase Phase,
    string TargetCommitSha,
    int Attempts,
    DateTimeOffset? NextAttemptAt,
    string? Error,
    DateTimeOffset CreatedAt,
    DateTimeOffset? CompletedAt);

public interface IWorkspaceService
{
    Task<ServiceResult<WorkspaceDto>> CreateAsync(string name, CancellationToken ct);

    Task<ServiceResult<WorkspaceDto>> GetAsync(WorkspaceId id, CancellationToken ct);

    Task<ServiceResult<Page<WorkspaceDto>>> ListAsync(PageRequest page, CancellationToken ct);
}

public interface IRepositoryService
{
    Task<ServiceResult<RepositoryDto>> RegisterAsync(
        WorkspaceId workspace,
        string name,
        string location,
        string defaultBranch,
        CancellationToken ct);

    Task<ServiceResult<RepositoryDto>> GetAsync(WorkspaceId workspace, RepositoryId id, CancellationToken ct);

    Task<ServiceResult<Page<RepositorySummaryDto>>> ListAsync(WorkspaceId workspace, CancellationToken ct);
}

public interface IIngestionService
{
    Task<ServiceResult<IngestionJobDto>> EnqueueAsync(
        WorkspaceId workspace,
        RepositoryId repository,
        string? commitSha,
        CancellationToken ct);

    Task<ServiceResult<IngestionJobDto>> GetJobAsync(
        WorkspaceId workspace,
        RepositoryId repository,
        IngestionJobId job,
        CancellationToken ct);

    Task<ServiceResult<Page<IngestionJobDto>>> ListJobsAsync(
        WorkspaceId workspace,
        RepositoryId repository,
        PageRequest page,
        CancellationToken ct);
}
