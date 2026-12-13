namespace CodebaseIntelligence.Application.Abstractions.Ingestion;

/// <summary>Never retried: missing commit, git not installed, invalid location, unique violation inside a batch.</summary>
public sealed class IngestionPermanentException(string message, Exception? inner = null) : Exception(message, inner);
