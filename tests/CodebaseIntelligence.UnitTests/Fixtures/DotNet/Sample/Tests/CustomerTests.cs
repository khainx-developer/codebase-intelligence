using Core;

namespace Tests;

public class CustomerTests
{
    [Xunit.Fact]
    public void FormatterTrims() => Formatter.Format(" a ");

    [Xunit.Theory]
    public void TheoryExample(string input) => Formatter.Format(" " + input + " ");

    public void PlainMethod() => Formatter.Format("plain");
}
