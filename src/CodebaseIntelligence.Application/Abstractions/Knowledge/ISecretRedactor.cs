namespace CodebaseIntelligence.Application.Abstractions.Knowledge;

public interface ISecretRedactor
{
    string Redact(string text);

    string[] RedactLines(string[] lines);
}
