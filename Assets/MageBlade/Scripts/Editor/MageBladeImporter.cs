// ============================================================
// MageBladeImporter.cs — import settings for the Meshy-generated
// characters, animations and props so they work out of the box.
//   Characters/<name>/<name>.fbx        rigged model (Generic rig)
//   Characters/<name>/<name>@<role>.fbx animation for that role
//   Props/<name>.fbx                    static prop
// ============================================================
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace MageBlade.EditorTools
{
    public class MageBladeImporter : AssetPostprocessor
    {
        static readonly string[] LoopRoles = { "idle", "run", "strafe", "stun", "channel", "block", "charge" };

        static bool IsOurs(string p)
        {
            p = p.Replace('\\', '/');
            return p.Contains("MageBlade/Resources/") || p.Contains("MageBlade/SourceArt/");
        }

        // bump when the rules below change so existing assets reimport with them
        public override uint GetVersion() => 5;

        void OnPreprocessModel()
        {
            if (!IsOurs(assetPath)) return;
            var mi = (ModelImporter)assetImporter;
            string file = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            bool isChar = assetPath.Contains("/Characters/");   // Resources/Characters or SourceArt/Characters
            bool isAnim = file.Contains("@");

            mi.isReadable = false;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importBlendShapes = false;
            mi.meshCompression = ModelImporterMeshCompression.Off;

            if (isChar)
            {
                mi.animationType = ModelImporterAnimationType.Generic;
                mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                mi.importAnimation = isAnim;
                mi.optimizeGameObjects = false;
                // animation files only donate their clip; the base model owns the materials
                // materials are replaced at runtime (Lib.Mat), so skip Meshy's emissive ones
                mi.materialImportMode = ModelImporterMaterialImportMode.None;
                mi.resampleCurves = true;
                mi.animationCompression = ModelImporterAnimationCompression.Optimal;
            }
            else
            {
                mi.animationType = ModelImporterAnimationType.None;
                mi.importAnimation = false;
                bool meshy = assetPath.Contains("/Props/");
                mi.materialImportMode = meshy ? ModelImporterMaterialImportMode.None
                                              : ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            }
        }

        void OnPreprocessAnimation()
        {
            if (!IsOurs(assetPath)) return;
            string file = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            int at = file.IndexOf('@');
            if (at < 0) return;
            string role = file.Substring(at + 1);
            var mi = (ModelImporter)assetImporter;
            var clips = mi.defaultClipAnimations;
            if (clips == null || clips.Length == 0) return;
            bool loop = LoopRoles.Contains(role);
            foreach (var c in clips)
            {
                c.name = role;
                c.loopTime = loop;
                c.loopPose = false;
            }
            mi.clipAnimations = clips;
        }

        // music: compressed in memory so the three combat stems start sample-aligned
        // (streamed clips can start late); short effects decompress on load
        void OnPreprocessAudio()
        {
            if (!IsOurs(assetPath)) return;
            var ai = (AudioImporter)assetImporter;
            var st = ai.defaultSampleSettings;
            bool music = assetPath.Contains("/Music/");
            st.loadType = music ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
            st.compressionFormat = AudioCompressionFormat.Vorbis;
            st.quality = music ? 0.7f : 0.6f;
            st.preloadAudioData = true;
            ai.defaultSampleSettings = st;
            ai.loadInBackground = music;
        }

        // texture sets: *_normal -> normal map, *_ms (metallic/smoothness) -> linear
        void OnPreprocessTexture()
        {
            if (!IsOurs(assetPath)) return;
            var ti = (TextureImporter)assetImporter;
            string file = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            if (assetPath.Contains("/Fonts/")) return;
            if (assetPath.Contains("/UI/Icons/"))
            {
                // rendered medallion icons (Tools/Icons/make_icons.py): shown from 40 to 120 px
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.alphaIsTransparency = true;
                ti.mipmapEnabled = true;
                ti.maxTextureSize = 256;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                return;
            }
            ti.mipmapEnabled = true;
            // arena stone fills the screen; characters/props are a few hundred pixels tall at most
            bool large = assetPath.Contains("/Textures/");
            ti.maxTextureSize = large ? 2048 : 1024;
            ti.textureCompression = TextureImporterCompression.Compressed;
            ti.anisoLevel = large ? 8 : 4;
            if (file.EndsWith("_normal")) ti.textureType = TextureImporterType.NormalMap;
            else if (file.EndsWith("_ms")) { ti.textureType = TextureImporterType.Default; ti.sRGBTexture = false; }
        }
    }

    // Saves the runtime PBR materials (Lib.AllMatSpecs) as assets under
    // Resources/Materials so standalone builds include their shader variants.
    [InitializeOnLoad]
    public static class MageBladeMaterials
    {
        const string Dir = "Assets/MageBlade/Resources/Materials";

        static MageBladeMaterials()
        {
            EditorApplication.delayCall += () =>
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode && !AssetDatabase.IsValidFolder(Dir)) EnsureAll();
            };
        }

        [MenuItem("MageBlade/Rebuild Materials", priority = 40)]
        public static void EnsureAll()
        {
            if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder("Assets/MageBlade/Resources", "Materials");
            foreach (var spec in Lib.AllMatSpecs())
            {
                var m = Lib.BuildFromSpec(spec);
                string path = Dir + "/" + spec.name + ".mat";
                var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (existing != null) { existing.CopyPropertiesFromMaterial(m); existing.shaderKeywords = m.shaderKeywords; EditorUtility.SetDirty(existing); }
                else AssetDatabase.CreateAsset(m, path);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[MageBlade] materials written to " + Dir);
        }
    }
}
