using Microsoft.Build.Locator;

namespace CodebaseIntelligence.Analysis.DotNet;

internal static class MSBuildRegistration
{
    private static readonly object Gate = new();
    private static bool _registered;

    /// <remarks>
    /// MSBuild must be registered before any MSBuild type is loaded, and registering twice throws, so this runs once
    /// per process. It fails loudly when no .NET SDK is installed: that is an environment problem, not a bad project.
    /// </remarks>
    public static void EnsureRegistered()
    {
        lock (Gate)
        {
            if (_registered)
            {
                return;
            }

            if (!MSBuildLocator.IsRegistered)
            {
                MSBuildLocator.RegisterDefaults();
            }

            _registered = true;
        }
    }
}
