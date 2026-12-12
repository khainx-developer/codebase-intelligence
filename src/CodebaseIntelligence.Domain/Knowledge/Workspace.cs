namespace CodebaseIntelligence.Domain.Knowledge;

public sealed class Workspace
{
    public required Common.WorkspaceId Id { get; init; }
    public required string Name { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
}
