// ============================================================
// Lib.cs — runtime asset library. Loads models, animation clips,
// textures and shaders from Resources and builds shared materials,
// meshes and procedural textures used by the view layer.
// ============================================================
using System.Collections.Generic;
using UnityEngine;

namespace MageBlade
{
    public static class Lib
    {
        public static Shader AdditiveSh, GroundSh, FresnelSh, BarrierSh, LitSh;
        public static Material Additive, AdditiveGlow, GroundFX, Fresnel;
        public static Texture2D SoftDot, Streak, DashLine, White, Beam;
        public static Mesh Quad, Sphere, Octa, Cylinder;
        public static Font Cinzel, Rajdhani, RajdhaniSemi;
        static readonly Dictionary<string, Material> litCache = new Dictionary<string, Material>();

        public static void Init()
        {
            AdditiveSh = Resources.Load<Shader>("Shaders/MB_Additive") ?? Shader.Find("MageBlade/Additive");
            GroundSh = Resources.Load<Shader>("Shaders/MB_GroundFX") ?? Shader.Find("MageBlade/GroundFX");
            FresnelSh = Resources.Load<Shader>("Shaders/MB_Fresnel") ?? Shader.Find("MageBlade/Fresnel");
            BarrierSh = Resources.Load<Shader>("Shaders/MB_Barrier") ?? Shader.Find("MageBlade/Barrier");
            LitSh = Shader.Find("Universal Render Pipeline/Lit");

            White = Texture2D.whiteTexture;
            SoftDot = MakeSoftDot(64);
            Streak = MakeStreak(64, 16);
            DashLine = MakeDash(64, 8);
            Beam = MakeBeam(4, 32);

            Additive = new Material(AdditiveSh) { name = "MB_Additive" };
            Additive.SetTexture("_MainTex", White);
            AdditiveGlow = new Material(AdditiveSh) { name = "MB_AdditiveGlow" };
            AdditiveGlow.SetTexture("_MainTex", SoftDot);
            GroundFX = new Material(GroundSh) { name = "MB_GroundFX" };
            Fresnel = new Material(FresnelSh) { name = "MB_Fresnel" };

            Quad = MakeGroundQuad();
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Sphere = tmp.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(tmp);
            tmp = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Cylinder = tmp.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(tmp);
            Octa = MakeOcta();

            Cinzel = Resources.Load<Font>("Fonts/Cinzel");
            Rajdhani = Resources.Load<Font>("Fonts/Rajdhani-Bold");
            RajdhaniSemi = Resources.Load<Font>("Fonts/Rajdhani-SemiBold");
            var fallback = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (Cinzel == null) Cinzel = fallback;
            if (Rajdhani == null) Rajdhani = fallback;
            if (RajdhaniSemi == null) RajdhaniSemi = Rajdhani;
        }

        public static Material AdditiveMat(Color c, Texture tex = null, float intensity = 1f)
        {
            var m = new Material(AdditiveSh);
            m.SetTexture("_MainTex", tex != null ? tex : SoftDot);
            m.SetColor("_Color", c);
            m.SetFloat("_Intensity", intensity);
            return m;
        }

        // ---------------- PBR materials ----------------
        // Built at runtime in the editor; MageBladeMaterials (editor) saves the same
        // materials as assets under Resources/Materials so player builds keep their
        // shader variants. Runtime prefers the saved asset when present.

        public static Material PbrMat(string name, Texture2D baseTex, Texture2D nrm, Texture2D ms, Color tint, float smoothScale, float bump = 1f)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            if (baseTex != null) m.SetTexture("_BaseMap", baseTex);
            m.SetColor("_BaseColor", tint);
            if (nrm != null)
            {
                m.SetTexture("_BumpMap", nrm);
                m.SetFloat("_BumpScale", bump);
                m.EnableKeyword("_NORMALMAP");
            }
            if (ms != null)
            {
                m.SetTexture("_MetallicGlossMap", ms);
                m.EnableKeyword("_METALLICSPECGLOSSMAP");
            }
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Smoothness", smoothScale);
            m.SetFloat("_EnvironmentReflections", 1f);
            return m;
        }

        public struct MatSpec { public string name, baseP, nrmP, msP; public Color tint; public float smooth, bump; }

        public static IEnumerable<MatSpec> AllMatSpecs()
        {
            foreach (var c in new[] { "player", "imp", "archer", "brute", "warden", "cultist", "boss" })
                yield return new MatSpec { name = "char_" + c, baseP = $"Characters/{c}/{c}_base", nrmP = $"Characters/{c}/{c}_normal", msP = $"Characters/{c}/{c}_ms", tint = Color.white, smooth = 0.85f, bump = 1f };
            foreach (var p in new[] { "sword", "bow", "shield", "greatsword", "brazier", "pillar" })
                yield return new MatSpec { name = "prop_" + p, baseP = $"Props/Tex/{p}_base", nrmP = $"Props/Tex/{p}_normal", msP = $"Props/Tex/{p}_ms", tint = Color.white, smooth = 0.9f, bump = 1f };
            yield return new MatSpec { name = "stone_floor", baseP = "Textures/stone_tiles_02_diff", nrmP = "Textures/stone_tiles_02_normal", tint = M.Hex("#aaa2b8"), smooth = 0.38f, bump = 1.3f };
            yield return new MatSpec { name = "stone_wall", baseP = "Textures/castle_wall_slates_diff", nrmP = "Textures/castle_wall_slates_normal", tint = M.Hex("#9a90b0"), smooth = 0.2f, bump = 1.2f };
            yield return new MatSpec { name = "stone_stands", baseP = "Textures/castle_brick_07_diff", nrmP = "Textures/castle_brick_07_normal", tint = M.Hex("#8a8098"), smooth = 0.15f, bump = 1.2f };
        }

        public static Material BuildFromSpec(MatSpec s) =>
            PbrMat(s.name, Resources.Load<Texture2D>(s.baseP), Resources.Load<Texture2D>(s.nrmP),
                   s.msP != null ? Resources.Load<Texture2D>(s.msP) : null, s.tint, s.smooth, s.bump);

        public static Material Mat(string name)
        {
            if (litCache.TryGetValue(name, out var cached)) return cached;
            var m = Resources.Load<Material>("Materials/" + name);
            if (m == null)
                foreach (var s in AllMatSpecs())
                    if (s.name == name) { m = BuildFromSpec(s); break; }
            litCache[name] = m;
            return m;
        }

        /// <summary>Replace every material on an instantiated model with one shared material.</summary>
        public static void ApplyMat(Transform root, Material m)
        {
            if (m == null) return;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
                var arr = r.sharedMaterials;
                for (int i = 0; i < arr.Length; i++) arr[i] = m;
                r.sharedMaterials = arr;
            }
        }

        public static Material LitColor(Color c, float smooth = 0.4f, float metal = 0f, Color? emission = null)
        {
            var m = new Material(LitSh);
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", metal);
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            return m;
        }

        // ---------------- models & clips ----------------

        public static GameObject LoadModel(string path) => Resources.Load<GameObject>(path);

        public static AnimationClip LoadClip(string path)
        {
            var all = Resources.LoadAll<AnimationClip>(path);
            foreach (var c in all)
                if (c != null && !c.name.StartsWith("__preview__")) return c;
            return null;
        }

        // ---------------- procedural textures ----------------

        static Texture2D MakeSoftDot(int n)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "SoftDot" };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2 - 1, dy = (y + 0.5f) / n * 2 - 1;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1 - r);
                    a = a * a * (0.6f + 0.4f * Mathf.Clamp01(1 - r * 2.2f) * 2.5f);
                    px[y * n + x] = new Color(1, 1, 1, Mathf.Clamp01(a));
                }
            t.SetPixels(px); t.Apply();
            return t;
        }

        static Texture2D MakeStreak(int w, int h)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Streak" };
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w, v = (y + 0.5f) / h * 2 - 1;
                    float a = Mathf.Clamp01(1 - Mathf.Abs(v)) * Mathf.Sin(u * Mathf.PI);
                    px[y * w + x] = new Color(1, 1, 1, a * a);
                }
            t.SetPixels(px); t.Apply();
            return t;
        }

        // glow profile across the width only (lightning, beams)
        static Texture2D MakeBeam(int w, int h)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Beam" };
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                float v = (y + 0.5f) / h * 2 - 1;
                float core = Mathf.Clamp01(1 - Mathf.Abs(v) * 3.2f);
                float a = Mathf.Clamp01(Mathf.Pow(1 - Mathf.Abs(v), 2.2f) * 0.55f + core);
                for (int x = 0; x < w; x++) px[y * w + x] = new Color(1, 1, 1, a);
            }
            t.SetPixels(px); t.Apply();
            return t;
        }

        static Texture2D MakeDash(int w, int h)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, name = "Dash" };
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float v = (y + 0.5f) / h * 2 - 1;
                    float on = x < w / 2 ? 1 : 0;
                    px[y * w + x] = new Color(1, 1, 1, on * Mathf.Clamp01(1.4f - Mathf.Abs(v) * 1.4f));
                }
            t.SetPixels(px); t.Apply();
            return t;
        }

        // ---------------- procedural meshes ----------------

        // XZ-plane quad of size 1 (-0.5..0.5) facing up
        static Mesh MakeGroundQuad()
        {
            var m = new Mesh { name = "GroundQuad" };
            m.vertices = new[] { new Vector3(-0.5f, 0, -0.5f), new Vector3(0.5f, 0, -0.5f), new Vector3(0.5f, 0, 0.5f), new Vector3(-0.5f, 0, 0.5f) };
            m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateNormals();
            m.bounds = new Bounds(Vector3.zero, new Vector3(1, 0.2f, 1));
            return m;
        }

        static Mesh MakeOcta()
        {
            var m = new Mesh { name = "Octa" };
            var v = new[] { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back };
            int[] tris = { 0, 4, 3, 0, 3, 5, 0, 5, 2, 0, 2, 4, 1, 3, 4, 1, 5, 3, 1, 2, 5, 1, 4, 2 };
            var verts = new Vector3[tris.Length];
            var idx = new int[tris.Length];
            for (int i = 0; i < tris.Length; i++) { verts[i] = v[tris[i]] * 0.5f; idx[i] = i; }
            m.vertices = verts; m.triangles = idx;
            m.RecalculateNormals();
            return m;
        }

        // crescent ribbon in the XZ plane, opening toward -X, centered so its arc bulges toward +X
        public static Mesh MakeCrescent(float radius, float halfArc, float thick, int seg = 24)
        {
            var m = new Mesh { name = "Crescent" };
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var cols = new List<Color>();
            var tris = new List<int>();
            for (int i = 0; i <= seg; i++)
            {
                float f = i / (float)seg;
                float a = -halfArc + 2 * halfArc * f;
                float taper = Mathf.Sin(f * Mathf.PI);
                float ro = radius + thick * 0.5f * taper, ri = radius - thick * 0.5f * taper;
                verts.Add(new Vector3(Mathf.Cos(a) * ri - radius, 0, Mathf.Sin(a) * ri));
                verts.Add(new Vector3(Mathf.Cos(a) * ro - radius, 0, Mathf.Sin(a) * ro));
                uvs.Add(new Vector2(f, 0)); uvs.Add(new Vector2(f, 1));
                var c = new Color(1, 1, 1, taper);
                cols.Add(c); cols.Add(c);
                if (i < seg)
                {
                    int b = i * 2;
                    tris.AddRange(new[] { b, b + 1, b + 3, b, b + 3, b + 2 });
                }
            }
            m.SetVertices(verts); m.SetUVs(0, uvs); m.SetColors(cols); m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }
    }
}
