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
    public void Redact_pkcs8_private_key_without_key_type_word()
    {
        var pem = "-----BEGIN PRIVATE KEY-----\nMIIEPKCS8BODY\n-----END PRIVATE KEY-----";

        var result = _redactor.Redact(pem);

        Assert.DoesNotContain("MIIEPKCS8BODY", result, StringComparison.Ordinal);
    }

    [Fact]
    public void RedactLines_masks_pgp_private_key_block()
    {
        string[] lines =
        [
            "-----BEGIN PGP PRIVATE KEY BLOCK-----",
            "lQPGBBODYLINE",
            "-----END PGP PRIVATE KEY BLOCK-----",
        ];

        var result = _redactor.RedactLines(lines);

        Assert.All(result, line => Assert.DoesNotContain("BODYLINE", line, StringComparison.Ordinal));
    }

    [Fact]
    public void RedactLines_masks_pkcs8_private_key_without_key_type_word()
    {
        string[] lines = ["-----BEGIN PRIVATE KEY-----", "MIIEPKCS8BODY", "-----END PRIVATE KEY-----"];

        var result = _redactor.RedactLines(lines);

        Assert.All(result, line => Assert.DoesNotContain("MIIEPKCS8BODY", line, StringComparison.Ordinal));
    }

    [Fact]
    public void RedactLines_masks_every_line_of_a_pem_block_and_keeps_line_count()
    {
        string[] lines =
        [
            "public class Keys {",
            "-----BEGIN RSA PRIVATE KEY-----",
            "MIIEBODYLINEONE",
            "MIIEBODYLINETWO",
            "-----END RSA PRIVATE KEY-----",
            "}",
        ];

        var result = _redactor.RedactLines(lines);

        Assert.Equal(lines.Length, result.Length);
        Assert.Equal("public class Keys {", result[0]);
        Assert.All(result[1..5], line => Assert.DoesNotContain("MIIEBODY", line, StringComparison.Ordinal));
        Assert.Equal("}", result[5]);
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
