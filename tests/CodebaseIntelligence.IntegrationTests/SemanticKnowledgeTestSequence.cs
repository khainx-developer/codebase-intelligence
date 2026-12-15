namespace CodebaseIntelligence.IntegrationTests;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SemanticKnowledgeTestSequence : ICollectionFixture<PostgresFixture>
{
    public const string Name = nameof(SemanticKnowledgeTestSequence);
}
