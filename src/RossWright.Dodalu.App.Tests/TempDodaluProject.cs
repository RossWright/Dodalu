using RossWright.Dodalu.Core;
using RossWright.Dodalu.Core.Models;

namespace RossWright.Dodalu.App.Tests;

internal static class TempDodaluProject
{
    public static void Delete(string projectRoot)
    {
        if (Directory.Exists(projectRoot))
        {
            Directory.Delete(projectRoot, recursive: true);
        }

        var id = DodaluBoardRules.CreateProjectId(projectRoot);
        var shadow = DodaluLocalState.GetBoardShadowDirectory(id);
        if (Directory.Exists(shadow))
        {
            Directory.Delete(shadow, recursive: true);
        }
    }
}
