using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;

namespace CodebaseIntelligence.Knowledge.Summaries;

internal sealed class ExtractiveSummaryGenerator : ISummaryGenerator
{
    public const string PromptId = "extractive-v1";
    public const string PromptVersion = "1";
    public const string ModelName = "extractive";

    public Task<IReadOnlyList<SummaryDraft>> GenerateAsync(SummaryInput input, CancellationToken ct)
    {
        var drafts = new List<SummaryDraft>();
        var modules = input.Symbols.Where(s => s.Kind is SymbolKind.Module or SymbolKind.Project).ToList();
        foreach (var module in modules)
        {
            var children = input.Symbols
                .Where(s => s.QualifiedName.StartsWith(module.QualifiedName + ".", StringComparison.Ordinal)
                            || s.QualifiedName.StartsWith(module.QualifiedName + "/", StringComparison.Ordinal))
                .Where(s => s.Kind is not SymbolKind.Module and not SymbolKind.Project and not SymbolKind.Namespace and not SymbolKind.Parameter)
                .Take(12)
                .ToList();
            if (children.Count == 0)
            {
                continue;
            }

            var names = string.Join(", ", children.Select(c => c.Name).Distinct().Take(8));
            var summary = $"{module.Name}: {names}.";
            var evidence = children.Take(3).Select(c => new EvidenceRef(
                input.RepositoryId,
                c.CommitSha,
                c.Path,
                c.StartLine,
                c.EndLine)).ToList();
            var details = JsonSerializer.Serialize(new { childCount = children.Count });
            var inputHash = Hash(module.QualifiedName, input.KnowledgeVersion.ToString(CultureInfo.InvariantCulture), details);
            drafts.Add(new SummaryDraft(
                module.Kind == SymbolKind.Project ? InterpretationSubjectKind.Module : InterpretationSubjectKind.Module,
                module.Id,
                ModelName,
                PromptId,
                PromptVersion,
                inputHash,
                summary,
                details,
                evidence));
        }

        var repoSymbols = input.Symbols.Count;
        var repoFiles = input.Files.Count;
        var repoSummary = $"Repository {input.RepositoryId}: {repoSymbols} symbols, {repoFiles} markdown files indexed.";
        var repoEvidence = input.Symbols.Take(2).Select(s => new EvidenceRef(
            input.RepositoryId,
            s.CommitSha,
            s.Path,
            s.StartLine,
            s.EndLine)).ToList();
        if (repoEvidence.Count == 0 && input.Files.Count > 0)
        {
            var f = input.Files[0];
            repoEvidence = [new EvidenceRef(input.RepositoryId, f.CommitSha, f.Path, 1, 1)];
        }

        if (repoEvidence.Count > 0)
        {
            var repoInputHash = Hash(input.RepositoryId.ToString(), input.KnowledgeVersion.ToString(CultureInfo.InvariantCulture), repoSummary);
            drafts.Add(new SummaryDraft(
                InterpretationSubjectKind.Repository,
                null,
                ModelName,
                PromptId,
                PromptVersion,
                repoInputHash,
                repoSummary,
                "{}",
                repoEvidence));
        }

        return Task.FromResult<IReadOnlyList<SummaryDraft>>(drafts);
    }

    private static string Hash(params string[] parts)
    {
        var joined = string.Join('\u001f', parts);
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(Encoding.UTF8.GetBytes(joined), hash);
        return Convert.ToHexStringLower(hash);
    }
}
