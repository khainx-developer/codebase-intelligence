namespace Xunit;

/// <summary>Stand-in for the xunit attribute so the fixture needs no NuGet restore.</summary>
public sealed class TheoryAttribute : System.Attribute;