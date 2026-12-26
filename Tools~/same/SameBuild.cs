using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;

public static class SameBuild
{
    public static void Editor() { EditorApplication.Exit(SameInUnity.Run()); }

    // A player for both kinds of Mac processor.
    public static void Player()
    {
        EditorUserBuildSettings.SetPlatformSettings("Standalone", "OSXUniversal", "Architecture", "x64ARM64");
        EditorSceneManager.SaveScene(EditorSceneManager.NewScene(NewSceneSetup.EmptyScene), "Assets/Empty.unity");
        PlayerSettings.productName = "Same";
        BuildReport report = BuildPipeline.BuildPlayer(new[] { "Assets/Empty.unity" }, "Build/Same.app", BuildTarget.StandaloneOSX, BuildOptions.None);
        EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
    }
}
