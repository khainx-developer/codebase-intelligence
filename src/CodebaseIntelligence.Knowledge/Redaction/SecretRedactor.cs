using System.Text.RegularExpressions;
using CodebaseIntelligence.Application.Abstractions.Knowledge;

namespace CodebaseIntelligence.Knowledge.Redaction;

internal sealed partial class SecretRedactor : ISecretRedactor
{
    [GeneratedRegex(@"(?i)\b(api[_-]?key|apikey)\s*[:=]\s*['""]?[a-z0-9\-_]{8,}['""]?", RegexOptions.CultureInvariant)]
    private static partial Regex ApiKeyPattern();

    [GeneratedRegex(@"-----BEGIN [^-]+ PRIVATE KEY-----[\s\S]*?-----END [^-]+ PRIVATE KEY-----", RegexOptions.CultureInvariant)]
    private static partial Regex PemPrivateKeyPattern();

    [GeneratedRegex(@"(?i)(Password|Pwd)\s*=\s*[^;""'\s]+", RegexOptions.CultureInvariant)]
    private static partial Regex ConnectionStringPasswordPattern();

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
}
