using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using CodebaseIntelligence.Application.Abstractions.Jira;
using Microsoft.Extensions.Logging;

namespace CodebaseIntelligence.Connectors.Jira;

internal sealed partial class IssueNormalizer(ILogger<IssueNormalizer> logger)
{
    public IssueSnapshot Normalize(JsonElement issue, string siteUrl, string acceptanceCriteriaFieldId, JsonElement? extraComments)
    {
        var key = RequiredString(issue, "key");
        if (key.Length > JiraEvidence.MaxKeyLength)
        {
            throw new InvalidOperationException($"Jira key '{key}' is longer than the {JiraEvidence.MaxKeyLength} characters evidence can hold.");
        }

        var fields = issue.TryGetProperty("fields", out var f) && f.ValueKind == JsonValueKind.Object
            ? f
            : throw new InvalidOperationException($"Jira issue {key} has no fields object.");

        var parentKey = (string?)null;
        var epicKey = (string?)null;
        if (fields.TryGetProperty("parent", out var parent) && parent.ValueKind == JsonValueKind.Object
            && parent.TryGetProperty("key", out var pk) && pk.ValueKind == JsonValueKind.String)
        {
            if (IsEpic(parent))
            {
                epicKey = pk.GetString();
            }
            else
            {
                parentKey = pk.GetString();
            }
        }

        return new IssueSnapshot(
            key,
            Nested(fields, "project", "key") ?? key[..key.LastIndexOf('-')],
            Nested(fields, "issuetype", "name") ?? "Unknown",
            Nested(fields, "status", "name") ?? "Unknown",
            Str(fields, "summary") ?? string.Empty,
            fields.TryGetProperty("description", out var d) ? AdfTextConverter.ToText(d) : string.Empty,
            $"{siteUrl.TrimEnd('/')}/browse/{key}",
            ParseJiraDate(RequiredString(fields, "updated")),
            AcceptanceCriteria(key, fields, acceptanceCriteriaFieldId),
            Comments(fields, extraComments),
            epicKey,
            parentKey,
            Links(fields));
    }

    private static bool IsEpic(JsonElement parent)
    {
        if (!parent.TryGetProperty("fields", out var f) || !f.TryGetProperty("issuetype", out var t))
        {
            return false;
        }

        if (t.TryGetProperty("hierarchyLevel", out var level) && level.TryGetInt32(out var l))
        {
            return l == 1;
        }

        return string.Equals(Str(t, "name"), "Epic", StringComparison.OrdinalIgnoreCase);
    }

    private List<string> AcceptanceCriteria(string key, JsonElement fields, string fieldId)
    {
        if (!fields.TryGetProperty(fieldId, out var field) || field.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return [];
        }

        switch (field.ValueKind)
        {
            case JsonValueKind.String:
                return FromLines(field.GetString());
            case JsonValueKind.Object when field.TryGetProperty("type", out _):
                return [.. AdfTextConverter.ToItems(field)];
            case JsonValueKind.Array:
                var items = new List<string>();
                foreach (var element in field.EnumerateArray())
                {
                    if (element.ValueKind == JsonValueKind.String)
                    {
                        items.AddRange(FromLines(element.GetString()));
                    }
                    else if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty("type", out _))
                    {
                        var text = AdfTextConverter.ToText(element);
                        if (text.Length > 0)
                        {
                            items.Add(text);
                        }
                    }
                    else
                    {
                        logger.LogWarning("Acceptance Criteria field {FieldId} of {Key} has an unsupported array element; ignoring the field", fieldId, key);
                        return [];
                    }
                }

                return items;
            default:
                logger.LogWarning("Acceptance Criteria field {FieldId} of {Key} has an unsupported shape {Kind}; no criteria extracted", fieldId, key, field.ValueKind);
                return [];
        }
    }

    private static List<string> FromLines(string? text) =>
        (text ?? string.Empty)
            .Split('\n')
            .Select(l => BulletPrefix().Replace(l.Trim(), string.Empty))
            .Where(l => l.Length > 0)
            .ToList();

    private static List<IssueCommentSnapshot> Comments(JsonElement fields, JsonElement? extra)
    {
        JsonElement? source = null;
        if (extra is { ValueKind: JsonValueKind.Array } e)
        {
            source = e;
        }
        else if (fields.TryGetProperty("comment", out var c) && c.TryGetProperty("comments", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            source = list;
        }

        if (source is null)
        {
            return [];
        }

        var comments = new List<IssueCommentSnapshot>();
        foreach (var comment in source.Value.EnumerateArray())
        {
            comments.Add(new IssueCommentSnapshot(
                RequiredString(comment, "id"),
                Nested(comment, "author", "displayName") ?? "Unknown",
                ParseJiraDate(RequiredString(comment, "created")),
                comment.TryGetProperty("body", out var body) ? AdfTextConverter.ToText(body) : string.Empty));
        }

        return comments;
    }

    private static List<IssueLinkSnapshot> Links(JsonElement fields)
    {
        var links = new List<IssueLinkSnapshot>();
        if (!fields.TryGetProperty("issuelinks", out var raw) || raw.ValueKind != JsonValueKind.Array)
        {
            return links;
        }

        foreach (var link in raw.EnumerateArray())
        {
            var linkType = Nested(link, "type", "name") ?? "Relates";
            if (Nested(link, "outwardIssue", "key") is { } outward)
            {
                links.Add(new IssueLinkSnapshot(outward, linkType));
            }
            else if (Nested(link, "inwardIssue", "key") is { } inward)
            {
                links.Add(new IssueLinkSnapshot(inward, linkType));
            }
        }

        return links;
    }

    /// <summary>Jira sends <c>2024-05-01T10:00:00.000+0000</c>; the offset has no colon, which .NET's parser rejects.</summary>
    internal static DateTimeOffset ParseJiraDate(string value)
    {
        var normalized = OffsetWithoutColon().Replace(value, "$1:$2");
        return DateTimeOffset.Parse(normalized, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal).ToUniversalTime();
    }

    private static string RequiredString(JsonElement e, string name) =>
        Str(e, name) is { Length: > 0 } s ? s : throw new InvalidOperationException($"Jira payload is missing '{name}'.");

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string? Nested(JsonElement e, string outer, string inner) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(outer, out var o) ? Str(o, inner) : null;

    [GeneratedRegex(@"^(?:[-*•]|\d+[.)])\s+")]
    private static partial Regex BulletPrefix();

    [GeneratedRegex(@"([+-]\d{2})(\d{2})$")]
    private static partial Regex OffsetWithoutColon();
}
