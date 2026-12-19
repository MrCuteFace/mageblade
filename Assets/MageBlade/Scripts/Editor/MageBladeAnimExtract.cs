// ============================================================
// MageBladeAnimExtract.cs — shrinks the build.
// Every Meshy animation FBX carries a full copy of its character
// mesh + texture. This copies each clip into a standalone .anim
// under Resources/Anim/<char>/<role>.anim and moves the source FBX
// out of Resources (to SourceArt/) so it is no longer shipped.
// ============================================================
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace MageBlade.EditorTools
{
    public static class MageBladeAnimExtract
    {
        const string CharRoot = "Assets/MageBlade/Resources/Characters";
        const string AnimRoot = "Assets/MageBlade/Resources/Anim";
        const string SourceRoot = "Assets/MageBlade/SourceArt/Characters";

        [MenuItem("MageBlade/Extract Animation Clips", priority = 41)]
        public static void Run()
        {
            int n = 0;
            foreach (var path in Directory.GetFiles(CharRoot, "*@*.fbx", SearchOption.AllDirectories).Select(p => p.Replace('\\', '/')))
            {
                string file = Path.GetFileNameWithoutExtension(path);
                string ch = file.Substring(0, file.IndexOf('@'));
                string role = file.Substring(file.IndexOf('@') + 1);
                var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));
                if (clip == null) { Debug.LogWarning("[MageBlade] no clip in " + path); continue; }

                EnsureFolder(AnimRoot + "/" + ch);
                string animPath = AnimRoot + "/" + ch + "/" + role + ".anim";
                var copy = new AnimationClip();
                EditorUtility.CopySerialized(clip, copy);
                copy.name = role;
                var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(animPath);
                if (existing != null) { EditorUtility.CopySerialized(copy, existing); EditorUtility.SetDirty(existing); }
                else AssetDatabase.CreateAsset(copy, animPath);

                EnsureFolder(SourceRoot + "/" + ch);
                string err = AssetDatabase.MoveAsset(path, SourceRoot + "/" + ch + "/" + file + ".fbx");
                if (!string.IsNullOrEmpty(err)) Debug.LogWarning("[MageBlade] move failed " + path + ": " + err);
                n++;
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[MageBlade] extracted " + n + " clips into " + AnimRoot);
        }

        public static void RunCI()
        {
            Run();
            EditorApplication.Exit(0);
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
