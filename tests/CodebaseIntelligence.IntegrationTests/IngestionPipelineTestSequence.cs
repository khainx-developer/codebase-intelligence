namespace CodebaseIntelligence.IntegrationTests;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class IngestionPipelineTestSequence : ICollectionFixture<PostgresFixture>
{
    public const string Name = nameof(IngestionPipelineTestSequence);
}
