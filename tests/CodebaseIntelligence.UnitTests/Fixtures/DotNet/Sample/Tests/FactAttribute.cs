namespace Xunit;

/// <summary>Stand-in for the xunit attribute so the fixture needs no NuGet restore; the analyzer matches by full name.</summary>
public sealed class FactAttribute : System.Attribute;
