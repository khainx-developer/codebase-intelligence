using CodebaseIntelligence.Knowledge.Redaction;

namespace CodebaseIntelligence.UnitTests.Knowledge;

public sealed class SecretRedactorTests
{
    private readonly SecretRedactor _redactor = new();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Redact_empty_input_unchanged(string? text)
    {
        Assert.Equal(text, _redactor.Redact(text!));
    }

    [Fact]
    public void Redact_api_key_assignment()
    {
        var result = _redactor.Redact("config api_key: supersecretvalue12345");
        Assert.Contains("[REDACTED]", result, StringComparison.Ordinal);
        Assert.DoesNotContain("supersecretvalue12345", result, StringComparison.Ordinal);
    }

    [Fact]
    public void Redact_pem_private_key_block()
    {
        var pem = """
            -----BEGIN RSA PRIVATE KEY-----
            MIIEowIBAAKCAQEA
            -----END RSA PRIVATE KEY-----
            """;
        var result = _redactor.Redact(pem);
        Assert.Equal("[REDACTED]", result.Trim());
    }

    [Fact]
    public void Redact_connection_string_password_preserves_prefix()
    {
        var result = _redactor.Redact("Server=db;Password=NotSafe;Trusted=true");
        Assert.Contains("Password=[REDACTED]", result, StringComparison.Ordinal);
        Assert.DoesNotContain("NotSafe", result, StringComparison.Ordinal);
    }
}
