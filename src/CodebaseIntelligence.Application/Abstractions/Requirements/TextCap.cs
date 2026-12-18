namespace CodebaseIntelligence.Application.Abstractions.Requirements;

internal static class TextCap
{
    public static string Cap(string text, int max, out bool truncated)
    {
        if (text.Length <= max)
        {
            truncated = false;
            return text;
        }

        truncated = true;

        // Do not leave half a surrogate pair at the cut.
        var end = char.IsHighSurrogate(text[max - 1]) ? max - 1 : max;
        return text[..end];
    }
}
