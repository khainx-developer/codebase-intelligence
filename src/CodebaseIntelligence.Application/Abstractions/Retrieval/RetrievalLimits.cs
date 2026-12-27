namespace CodebaseIntelligence.Application.Abstractions.Retrieval;

public static class RetrievalLimits
{
    public const int RrfK = 60;
    public const double ExactWeight = 2.0;
    public const double ListWeight = 1.0;
    public const int DefaultMaxResults = 20;
    public const int MaxResults = 50;
    public const int DefaultGraphDepth = 1;
    public const int MaxGraphDepth = 2;
    public const int DefaultTokenBudget = 2000;
    public const int MaxTokenBudget = 8000;
    public const int CharsPerToken = 4;
    /// <summary>Default vector similarity floor, tuned for the hashing provider. Other providers override <c>IEmbeddingProvider.MinSimilarity</c>.</summary>
    public const double MinVectorSimilarity = 0.15;
    public const int MaxArchitectureModules = 100;
}
