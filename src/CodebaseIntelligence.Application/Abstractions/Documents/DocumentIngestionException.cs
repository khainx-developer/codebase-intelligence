namespace CodebaseIntelligence.Application.Abstractions.Documents;

/// <summary>A run was refused because it would exceed a configured limit; nothing is truncated or stored.</summary>
public sealed class DocumentIngestionException(string message) : Exception(message);
