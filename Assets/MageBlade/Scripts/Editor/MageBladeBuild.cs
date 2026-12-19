// ============================================================
// MageBladeBuild.cs — editor helpers: create/open the game scene
// and build a Windows player (also used headless via -executeMethod).
// ============================================================
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MageBlade.EditorTools
{
    public static class MageBladeBuild
    {
        const string ScenePath = "Assets/MageBlade/MageBlade.unity";

        [MenuItem("MageBlade/Open Game Scene", priority = 0)]
        public static void OpenScene()
        {
            EnsureScene();
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorSceneManager.OpenScene(ScenePath);
        }

        // An empty scene: the game builds itself at runtime (see Game.Bootstrap).
        public static void EnsureScene()
        {
            if (!File.Exists(ScenePath))
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                EditorSceneManager.SaveScene(scene, ScenePath);
            }
            var scenes = EditorBuildSettings.scenes;
            if (scenes.Length == 0 || scenes[0].path != ScenePath)
                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }

        [MenuItem("MageBlade/Build Windows Player", priority = 20)]
        public static void BuildMenu() => Build("Builds/MageBlade/MageBlade.exe");

        // headless: -executeMethod MageBlade.EditorTools.MageBladeBuild.BuildCI -mbout <path>
        public static void BuildCI()
        {
            string outPath = "Builds/MageBlade/MageBlade.exe";
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-mbout") outPath = args[i + 1];
            bool ok = Build(outPath);
            EditorApplication.Exit(ok ? 0 : 1);
        }

        static bool Build(string outPath)
        {
            EnsureScene();
            MageBladeMaterials.EnsureAll();
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1600;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
            PlayerSettings.productName = "MAGEBLADE";
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = outPath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            });
            Debug.Log("[MageBladeBuild] " + report.summary.result + " -> " + outPath + " (" + report.summary.totalSize / (1024 * 1024) + " MB)");
            return report.summary.result == BuildResult.Succeeded;
        }
    }
}
