using System.Globalization;
using CodebaseIntelligence.Application.Abstractions.Linking;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Linking;

public sealed class ExplicitLinkService(ILinkStore store) : IExplicitLinkService
{
    private const string RefsHeads = "refs/heads/";

    public async Task<LinkResult> LinkGitAsync(GitLinkInput input, CancellationToken ct)
    {
        EnforceCap(input.Commits.Count, "commits");
        EnforceCap(input.BranchNames.Count, "branches");
        EnforceCap(input.PullRequests.Count, "pull requests");

        var run = new Run(input.Workspace, input.Repository);
        var repository = input.Repository.ToString();

        foreach (var commit in input.Commits)
        {
            run.AddJiraMentions(
                EntityKind.Commit,
                LinkSourceIds.ForCommit(repository, commit.Sha),
                null,
                commit.Message,
                (key, startLine) => new LinkEvidence(repository, EntityKind.Commit, commit.Sha, null, commit.Sha, startLine, startLine, key));
        }

        foreach (var rawName in input.BranchNames)
        {
            var name = rawName.StartsWith(RefsHeads, StringComparison.Ordinal) ? rawName[RefsHeads.Length..] : rawName;
            run.AddJiraMentions(
                EntityKind.Branch,
                LinkSourceIds.ForBranch(repository, name),
                null,
                name,
                (key, startLine) => new LinkEvidence(repository, EntityKind.Branch, name, null, null, startLine, startLine, key));
        }

        foreach (var pr in input.PullRequests)
        {
            var reference = "#" + pr.Number.ToString(CultureInfo.InvariantCulture);

            // The title is line 1 and the body starts on line 2.
            var text = pr.Body is null ? pr.Title : pr.Title + "\n" + pr.Body;
            run.AddJiraMentions(
                EntityKind.PullRequest,
                LinkSourceIds.ForPullRequest(repository, pr.Number),
                null,
                text,
                (key, startLine) => new LinkEvidence(repository, EntityKind.PullRequest, reference, null, null, startLine, startLine, key));
        }

        return await FinishAsync(run, ct);
    }

    /// <summary>
    /// Jira keys written in the comments of the repository's current source. The source is the file at the commit
    /// that the chunk was read from, so a link stays commit-scoped.
    /// </summary>
    public async Task<LinkResult> LinkSourceCommentsAsync(WorkspaceId workspace, RepositoryId repository, CancellationToken ct)
    {
        var run = new Run(workspace, repository);
        var repositoryText = repository.ToString();
        var chunks = await store.GetCurrentSourceChunksAsync(workspace, repository, ct);

        foreach (var chunk in chunks)
        {
            var path = DeterministicId.NormalizePath(chunk.Path);
            var sourceId = LinkSourceIds.ForSourceFile(repositoryText, path, chunk.CommitSha);
            var text = run.Cap(chunk.Text, path);
            foreach (var comment in SourceCommentScanner.Scan(chunk.Language, text, chunk.StartLine))
            {
                foreach (var (key, _) in JiraKeyExtractor.Extract(comment.Text))
                {
                    run.AddJiraMention(
                        EntityKind.File,
                        sourceId,
                        null,
                        key,
                        new LinkEvidence(repositoryText, EntityKind.File, path, null, chunk.CommitSha, comment.Line, comment.Line, key));
                }
            }
        }

        return await FinishAsync(run, ct);
    }

    public async Task<LinkResult> LinkDocumentsAsync(
        WorkspaceId workspace,
        RepositoryId repository,
        IReadOnlyList<DocumentLinkInput> documents,
        CancellationToken ct)
    {
        EnforceCap(documents.Count, "documents");

        var run = new Run(workspace, repository);
        var repositoryText = repository.ToString();

        foreach (var document in documents)
        {
            var info = await store.GetDocumentAsync(workspace, repository, document.SourcePath, ct);
            if (info is null)
            {
                run.Warn($"Skipped links for {document.SourcePath}: no active stored document.");
                continue;
            }

            // Line numbers only mean something against the exact text the sections were split from.
            if (!string.Equals(info.ContentHash, document.ContentHash, StringComparison.Ordinal))
            {
                run.Warn($"Skipped links for {document.SourcePath}: the stored document changed since it was read.");
                continue;
            }

            var text = run.Cap(document.NormalizedText, document.SourcePath);
            var path = DeterministicId.NormalizePath(document.SourcePath);

            (EntityKind Kind, Guid Id) SourceAt(int line)
            {
                var section = info.Sections.FirstOrDefault(s => s.Level > 0 && s.StartLine <= line && line <= s.EndLine);
                return section is null ? (EntityKind.Document, info.Id.Value) : (EntityKind.Section, section.Id.Value);
            }

            var sectionKeys = new List<SectionKey>();
            foreach (var (key, line) in JiraKeyExtractor.Extract(text))
            {
                var (kind, id) = SourceAt(line);
                var evidence = new LinkEvidence(repositoryText, kind, path, info.Version, null, line, line, key);
                run.AddJiraMention(kind, id, info.Version, key, evidence);
                sectionKeys.Add(new SectionKey(kind, id, key));
            }

            await AddSymbolCandidatesAsync(workspace, repository, info, text, path, sectionKeys, SourceAt, run, ct);

            var mentions = MarkdownPathExtractor.Extract(text);
            if (mentions.Count == 0)
            {
                continue;
            }

            var files = await store.GetIndexedFilesAsync(workspace, repository, mentions.Select(m => m.Path).Distinct(StringComparer.Ordinal).ToArray(), ct);
            var sectionPaths = new List<SectionPath>();
            foreach (var (mentionedPath, line) in mentions)
            {
                var (kind, id) = SourceAt(line);
                files.TryGetValue(mentionedPath, out var fileId);
                var evidence = new LinkEvidence(repositoryText, kind, path, info.Version, null, line, line, null);
                run.AddPathMention(kind, id, info.Version, mentionedPath, fileId == Guid.Empty ? null : fileId, evidence);
                if (fileId != Guid.Empty)
                {
                    sectionPaths.Add(new SectionPath(kind, id, mentionedPath, fileId, evidence));
                }
            }

            // A key and a file path in the same section is a candidate, never a stated link.
            foreach (var key in sectionKeys)
            {
                foreach (var target in sectionPaths.Where(p => p.Kind == key.Kind && p.Id == key.Id))
                {
                    run.AddCandidate(key.Key, target.Path, target.FileId, target.Evidence with { JiraKey = key.Key });
                }
            }
        }

        return await FinishAsync(run, ct);
    }

    /// <summary>
    /// A Jira key and a type name that one document section names together is a candidate for the file that
    /// declares the type. A name declared in more than one file is skipped, since the file is then unknown.
    /// </summary>
    private async Task AddSymbolCandidatesAsync(
        WorkspaceId workspace,
        RepositoryId repository,
        LinkDocumentInfo info,
        string text,
        string documentPath,
        List<SectionKey> sectionKeys,
        Func<int, (EntityKind Kind, Guid Id)> sourceAt,
        Run run,
        CancellationToken ct)
    {
        if (sectionKeys.Count == 0)
        {
            return;
        }

        var mentions = SymbolNameExtractor.Extract(text);
        if (mentions.Count == 0)
        {
            return;
        }

        var declared = await store.GetTypeSymbolFilePathsAsync(
            workspace, repository, mentions.Select(m => m.Name).Distinct(StringComparer.Ordinal).ToArray(), ct);

        var named = new List<(EntityKind Kind, Guid Id, string Path, int Line, string Name)>();
        foreach (var (name, line) in mentions)
        {
            if (!declared.TryGetValue(name, out var paths) || paths.Count != 1)
            {
                continue;
            }

            var (kind, id) = sourceAt(line);
            named.Add((kind, id, paths[0], line, name));
        }

        if (named.Count == 0)
        {
            return;
        }

        // Only a file that is current in the repository can be a candidate target, as for file-path candidates.
        var currentFiles = await store.GetIndexedFilesAsync(
            workspace, repository, named.Select(n => n.Path).Distinct(StringComparer.Ordinal).ToArray(), ct);
        var repositoryText = repository.ToString();
        foreach (var key in sectionKeys)
        {
            foreach (var target in named.Where(n => n.Kind == key.Kind && n.Id == key.Id && currentFiles.ContainsKey(n.Path)))
            {
                var evidence = new LinkEvidence(repositoryText, key.Kind, documentPath, info.Version, null, target.Line, target.Line, key.Key);
                run.AddCandidate(key.Key, target.Path, currentFiles[target.Path], evidence);
            }
        }
    }

    private async Task<LinkResult> FinishAsync(Run run, CancellationToken ct)
    {
        var known = await store.GetKnownProjectKeysAsync(run.Workspace, ct);

        var unknownPrefixes = new SortedSet<string>(StringComparer.Ordinal);
        var jira = new List<Pending>();
        foreach (var pending in run.Pending.Where(p => p.Type == RelationshipType.MentionsIssue))
        {
            var prefix = JiraKeyExtractor.ProjectOf(pending.TargetKey);
            if (known.Contains(prefix))
            {
                jira.Add(pending);
            }
            else
            {
                unknownPrefixes.Add(prefix);
            }
        }

        if (unknownPrefixes.Count > 0)
        {
            run.Warn("Ignored key-like text with unknown Jira project prefixes: " + string.Join(", ", unknownPrefixes) + ".");
        }

        // Candidates need the same issue check as stated links: only an ingested issue can be a candidate target.
        var keysToCheck = jira.Select(p => p.TargetKey).Concat(run.Candidates.Select(c => c.IssueKey)).Distinct(StringComparer.Ordinal).ToArray();
        var existing = keysToCheck.Length == 0
            ? new HashSet<string>(StringComparer.Ordinal)
            : (await store.GetExistingIssueKeysAsync(run.Workspace, keysToCheck, ct)).ToHashSet(StringComparer.Ordinal);

        var records = new List<LinkRecord>();
        var resolved = 0;
        var unresolved = 0;
        foreach (var pending in jira)
        {
            if (existing.Contains(pending.TargetKey))
            {
                resolved++;
                records.Add(pending.ToRecord(run.Repository, EntityKind.Issue, IssueId.For(run.Workspace, pending.TargetKey).Value));
            }
            else
            {
                unresolved++;
                records.Add(pending.ToRecord(run.Repository, null, null));
            }
        }

        var unresolvedPaths = new List<string>();
        foreach (var pending in run.Pending.Where(p => p.Type == RelationshipType.MentionsFile))
        {
            if (pending.TargetId is { } fileId)
            {
                records.Add(pending.ToRecord(run.Repository, EntityKind.File, fileId));
            }
            else
            {
                unresolvedPaths.Add(pending.TargetKey);
            }
        }

        if (unresolvedPaths.Count > 0)
        {
            var sample = string.Join(", ", unresolvedPaths.Distinct(StringComparer.Ordinal).Take(5));
            run.Warn($"{unresolvedPaths.Count} path mention(s) match no indexed file and were not stored, for example: {sample}.");
        }

        var candidates = run.Candidates
            .Where(c => existing.Contains(c.IssueKey))
            .Select(c => new CandidateLinkRecord(run.Repository, c.IssueKey, c.FileId, c.Path, c.Evidence, CandidateLinkRules.SharedDocumentSectionConfidence))
            .ToList();

        var stored = records.Count == 0 ? 0 : await store.SaveLinksAsync(run.Workspace, records, ct);
        var storedCandidates = candidates.Count == 0 ? 0 : await store.SaveCandidatesAsync(run.Workspace, candidates, ct);
        return new LinkResult(stored, resolved, unresolved, unknownPrefixes.Count, unresolvedPaths.Count, run.Warnings, storedCandidates);
    }

    private static void EnforceCap(int count, string what)
    {
        if (count > LinkLimits.MaxItemsPerCall)
        {
            throw new ArgumentException($"At most {LinkLimits.MaxItemsPerCall} {what} may be linked in one call.");
        }
    }

    private sealed record Pending(
        EntityKind SourceKind,
        Guid SourceId,
        int? SourceVersion,
        RelationshipType Type,
        string TargetKey,
        Guid? TargetId,
        LinkEvidence Evidence)
    {
        public LinkRecord ToRecord(RepositoryId repository, EntityKind? targetKind, Guid? targetId) =>
            new(repository, SourceKind, SourceId, SourceVersion, Type, TargetKey, targetKind, targetId, Evidence);
    }

    private sealed record SectionKey(EntityKind Kind, Guid Id, string Key);

    private sealed record SectionPath(EntityKind Kind, Guid Id, string Path, Guid FileId, LinkEvidence Evidence);

    private sealed record CandidateSeed(string IssueKey, string Path, Guid FileId, LinkEvidence Evidence);

    private sealed class Run(WorkspaceId workspace, RepositoryId repository)
    {
        // First occurrence wins, so a key repeated in one source keeps its first line.
        private readonly Dictionary<(EntityKind, Guid, RelationshipType, string), Pending> _byKey = [];
        private readonly Dictionary<(string, string), CandidateSeed> _candidates = [];
        private readonly List<string> _warnings = [];

        public WorkspaceId Workspace { get; } = workspace;
        public RepositoryId Repository { get; } = repository;
        public IEnumerable<Pending> Pending => _byKey.Values;
        public IEnumerable<CandidateSeed> Candidates => _candidates.Values;
        public IReadOnlyList<string> Warnings => _warnings;

        public void Warn(string message)
        {
            if (_warnings.Count < LinkLimits.MaxWarnings)
            {
                _warnings.Add(message);
            }
        }

        public string Cap(string text, string name)
        {
            if (text.Length <= LinkLimits.MaxTextChars)
            {
                return text;
            }

            Warn($"Only the first {LinkLimits.MaxTextChars} characters of {name} were scanned.");
            return text[..LinkLimits.MaxTextChars];
        }

        public void AddJiraMentions(
            EntityKind sourceKind,
            Guid sourceId,
            int? sourceVersion,
            string text,
            Func<string, int, LinkEvidence> evidence)
        {
            foreach (var (key, line) in JiraKeyExtractor.Extract(Cap(text, sourceKind.ToString())))
            {
                AddJiraMention(sourceKind, sourceId, sourceVersion, key, evidence(key, line));
            }
        }

        public void AddJiraMention(EntityKind sourceKind, Guid sourceId, int? sourceVersion, string key, LinkEvidence evidence) =>
            Add(new Pending(sourceKind, sourceId, sourceVersion, RelationshipType.MentionsIssue, key, null, evidence));

        public void AddPathMention(EntityKind sourceKind, Guid sourceId, int? sourceVersion, string path, Guid? fileId, LinkEvidence evidence) =>
            Add(new Pending(sourceKind, sourceId, sourceVersion, RelationshipType.MentionsFile, path, fileId, evidence));

        // One candidate per issue and file: the first section that names both keeps its evidence.
        public void AddCandidate(string issueKey, string path, Guid fileId, LinkEvidence evidence) =>
            _candidates.TryAdd((issueKey, path), new CandidateSeed(issueKey, path, fileId, evidence));

        private void Add(Pending pending) =>
            _byKey.TryAdd((pending.SourceKind, pending.SourceId, pending.Type, pending.TargetKey), pending);
    }
}
