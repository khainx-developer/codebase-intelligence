namespace Core;

public static class Unresolved
{
    private static readonly MissingType Field = default!;

    public static void Run() => MissingType.DoThing();
}
