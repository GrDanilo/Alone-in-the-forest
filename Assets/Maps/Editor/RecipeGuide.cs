using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using Forest.Maps;

internal static class RecipeGuide
{
    [PostProcessBuild]
    static void CopyGuide(BuildTarget target,string path)
    {
        if(target!=BuildTarget.StandaloneWindows64 && target!=BuildTarget.StandaloneWindows)return;
        var folder=Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(path),"docs"));
        File.Copy(MapRecipe.GuidePath,Path.Combine(folder.FullName,MapRecipe.Guide),true);
    }
}
