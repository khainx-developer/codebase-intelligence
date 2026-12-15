using System.Text.RegularExpressions;
using CodebaseIntelligence.Application.Abstractions.Knowledge;

namespace CodebaseIntelligence.Knowledge.Redaction;

internal sealed partial class SecretRedactor : ISecretRedactor
{
    [GeneratedRegex(@"(?i)\b(api[_-]?key|apikey)\s*[:=]\s*['""]?[a-z0-9\-_]{8,}['""]?", RegexOptions.CultureInvariant)]
    private static partial Regex ApiKeyPattern();

    [GeneratedRegex(@"-----BEGIN (?:[^-]+ )?PRIVATE KEY(?: BLOCK)?-----[\s\S]*?-----END (?:[^-]+ )?PRIVATE KEY(?: BLOCK)?-----", RegexOptions.CultureInvariant)]
    private static partial Regex PemPrivateKeyPattern();

    [GeneratedRegex(@"(?i)(Password|Pwd)\s*=\s*[^;""'\s]+", RegexOptions.CultureInvariant)]
    private static partial Regex ConnectionStringPasswordPattern();

    [GeneratedRegex(@"-----BEGIN (?:[^-]+ )?PRIVATE KEY(?: BLOCK)?-----", RegexOptions.CultureInvariant)]
    private static partial Regex PemBeginLine();

    [GeneratedRegex(@"-----END (?:[^-]+ )?PRIVATE KEY(?: BLOCK)?-----", RegexOptions.CultureInvariant)]
    private static partial Regex PemEndLine();

    public string Redact(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        var redacted = ApiKeyPattern().Replace(text, "[REDACTED]");
        redacted = PemPrivateKeyPattern().Replace(redacted, "[REDACTED]");
        redacted = ConnectionStringPasswordPattern().Replace(redacted, "Password=[REDACTED]");
        return redacted;
    }

    // Line-preserving, so chunk line ranges stay aligned with the artifact. A key that is split
    // across chunks must be masked before splitting, or its body reaches storage and the embedder.
    // An unterminated BEGIN masks to end of file: failing closed beats leaking a key body.
    public string[] RedactLines(string[] lines)
    {
        var result = new string[lines.Length];
        var inPem = false;
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (!inPem && PemBeginLine().IsMatch(line))
            {
                inPem = true;
            }

            if (inPem)
            {
                result[i] = "[REDACTED]";
                if (PemEndLine().IsMatch(line))
                {
                    inPem = false;
                }

                continue;
            }

            result[i] = Redact(line);
        }

        return result;
    }
}
