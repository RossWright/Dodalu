using System.Runtime.CompilerServices;
using RossWright.Dodalu.Core;

namespace RossWright.Dodalu.Core.Tests;

internal static class DodaluTestLocalState
{
    [ModuleInitializer]
    internal static void RedirectLocalState()
    {
        var root = Path.Combine(Path.GetTempPath(), "dodalu-test-local-state");
        Directory.CreateDirectory(root);
        DodaluLocalState.SetRootOverride(root);
    }
}
