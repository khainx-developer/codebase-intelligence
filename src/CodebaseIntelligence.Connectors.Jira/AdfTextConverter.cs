using System.Text;
using System.Text.Json;

namespace CodebaseIntelligence.Connectors.Jira;

/// <summary>Flattens an Atlassian Document Format tree to plain text. Unknown nodes degrade to their text content.</summary>
internal static class AdfTextConverter
{
    public static string ToText(JsonElement? adf)
    {
        if (adf is not { ValueKind: JsonValueKind.Object } root)
        {
            return string.Empty;
        }

        return string.Join('\n', Blocks(root)).Trim();
    }

    /// <summary>The text of each top-level list item, or of each non-empty paragraph when the document has no list.</summary>
    public static IReadOnlyList<string> ToItems(JsonElement adf)
    {
        if (adf.ValueKind != JsonValueKind.Object || !adf.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var items = new List<string>();
        var lists = Children(adf).Where(n => IsType(n, "bulletList") || IsType(n, "orderedList")).ToList();
        if (lists.Count > 0)
        {
            foreach (var list in lists)
            {
                foreach (var item in Children(list))
                {
                    Add(items, string.Join('\n', Blocks(item)));
                }
            }
        }
        else
        {
            foreach (var node in Children(adf))
            {
                Add(items, string.Join('\n', Block(node)));
            }
        }

        return items;
    }

    private static void Add(List<string> items, string text)
    {
        var trimmed = text.Trim();
        if (trimmed.Length > 0)
        {
            items.Add(trimmed);
        }
    }

    private static List<string> Blocks(JsonElement container)
    {
        var lines = new List<string>();
        foreach (var child in Children(container))
        {
            lines.AddRange(Block(child));
        }

        return lines;
    }

    private static List<string> Block(JsonElement node)
    {
        switch (TypeOf(node))
        {
            case "paragraph":
            case "heading":
            case "codeBlock":
                return SplitLines(Inline(node));
            case "bulletList":
                return List(node, _ => "- ");
            case "orderedList":
                var start = node.TryGetProperty("attrs", out var attrs) && attrs.TryGetProperty("order", out var order) && order.TryGetInt32(out var o) ? o : 1;
                return List(node, index => $"{start + index}. ");
            case "blockquote":
                return Blocks(node).Select(l => "> " + l).ToList();
            case "rule":
                return ["---"];
            case "table":
                return Children(node)
                    .Select(row => string.Join(" | ", Children(row).Select(cell => string.Join(' ', Blocks(cell)))))
                    .ToList();
            case "media":
            case "mediaSingle":
            case "mediaGroup":
                return [];
            default:
                return Blocks(node);
        }
    }

    private static List<string> List(JsonElement list, Func<int, string> marker)
    {
        var lines = new List<string>();
        var index = 0;
        foreach (var item in Children(list))
        {
            var prefix = marker(index++);
            var itemLines = Blocks(item);
            for (var i = 0; i < itemLines.Count; i++)
            {
                lines.Add((i == 0 ? prefix : new string(' ', prefix.Length)) + itemLines[i]);
            }
        }

        return lines;
    }

    private static string Inline(JsonElement node)
    {
        var sb = new StringBuilder();
        foreach (var child in Children(node))
        {
            switch (TypeOf(child))
            {
                case "text":
                    sb.Append(TextWithLink(child));
                    break;
                case "hardBreak":
                    sb.Append('\n');
                    break;
                case "mention":
                    sb.Append(Attr(child, "text") ?? "@" + (Attr(child, "id") ?? "unknown"));
                    break;
                case "emoji":
                    sb.Append(Attr(child, "text") ?? Attr(child, "shortName") ?? string.Empty);
                    break;
                case "inlineCard":
                    sb.Append(Attr(child, "url") ?? string.Empty);
                    break;
                case "status":
                    sb.Append(Attr(child, "text") ?? string.Empty);
                    break;
                default:
                    sb.Append(Inline(child));
                    break;
            }
        }

        return sb.ToString();
    }

    private static string TextWithLink(JsonElement textNode)
    {
        var text = textNode.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() ?? string.Empty : string.Empty;
        if (textNode.TryGetProperty("marks", out var marks) && marks.ValueKind == JsonValueKind.Array)
        {
            foreach (var mark in marks.EnumerateArray())
            {
                if (IsType(mark, "link") && Attr(mark, "href") is { Length: > 0 } href && href != text)
                {
                    return $"{text} ({href})";
                }
            }
        }

        return text;
    }

    private static List<string> SplitLines(string text) =>
        text.Length == 0 ? [] : text.Split('\n').ToList();

    private static IEnumerable<JsonElement> Children(JsonElement node) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty("content", out var c) && c.ValueKind == JsonValueKind.Array
            ? c.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object)
            : [];

    private static string? TypeOf(JsonElement node) =>
        node.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;

    private static bool IsType(JsonElement node, string type) => node.ValueKind == JsonValueKind.Object && TypeOf(node) == type;

    private static string? Attr(JsonElement node, string name) =>
        node.TryGetProperty("attrs", out var attrs) && attrs.ValueKind == JsonValueKind.Object
        && attrs.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : null;
}
