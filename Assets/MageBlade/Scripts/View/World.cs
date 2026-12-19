// ============================================================
// World.cs — the arena: Blender-built colosseum, rune circle,
// arcane barrier, braziers with firelight, pillar ruins, moonlit
// lighting + fog, and ambient embers. Also owns the boundary
// rule (ClampInside) from world.js.
// ============================================================
using System.Collections.Generic;
using UnityEngine;

namespace MageBlade
{
    public static class World
    {
        class Brazier { public float x, y, phase; public Light light; public Vector3 top; }
        static readonly List<Brazier> braziers = new List<Brazier>();
        static Transform root;
        static Material runeMat, barrierMat;
        static Light moon, centerLight;
        static float emberTimer, bossMood, bossMoodTarget;
        static readonly Color fogNormal = M.Hex("#0d0b16"), fogBoss = M.Hex("#1c0816");

        public static void Init(Transform parent)
        {
            root = new GameObject("World").transform;
            root.SetParent(parent, false);

            BuildArena();
            BuildBarrier();
            BuildBraziers();
            BuildPillars();
            SetupLighting();
        }

        static void BuildArena()
        {
            var prefab = Lib.LoadModel("Models/Arena/Arena");
            if (prefab == null)
            {
                Debug.LogWarning("[MageBlade] Arena model missing — using a plain floor");
                var f = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Object.Destroy(f.GetComponent<Collider>());
                f.transform.SetParent(root, false);
                f.transform.localScale = new Vector3(45, 0.05f, 45);
                f.transform.localPosition = new Vector3(0, -0.05f, 0);
                f.GetComponent<Renderer>().sharedMaterial = Lib.Mat("stone_floor");
                return;
            }
            var arena = Object.Instantiate(prefab, root, false);
            arena.name = "Arena";
            var floorMat = Lib.Mat("stone_floor");
            var wallMat = Lib.Mat("stone_wall");
            var standMat = Lib.Mat("stone_stands");
            runeMat = Lib.AdditiveMat(M.Hex("#7a5adc"), Lib.White, 0.4f);
            foreach (var r in arena.GetComponentsInChildren<Renderer>())
            {
                string n = r.gameObject.name;
                r.receiveShadows = true;
                if (n.Contains("Floor")) { r.sharedMaterial = floorMat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; }
                else if (n.Contains("Rune")) { r.sharedMaterial = runeMat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false; }
                else if (n.Contains("Stand")) r.sharedMaterial = standMat;
                else r.sharedMaterial = wallMat;
            }
            // dark gate openings: a black void behind each gate
            foreach (float ga in new[] { 60f, 180f, 300f })
            {
                float a = ga * Mathf.Deg2Rad;
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Object.Destroy(q.GetComponent<Collider>());
                q.transform.SetParent(root, false);
                q.transform.position = M.W(Mathf.Cos(a) * 912, Mathf.Sin(a) * 912, 1.6f);
                q.transform.rotation = Quaternion.LookRotation(M.Dir(a));
                q.transform.localScale = new Vector3(4.4f, 3.6f, 1);
                q.GetComponent<Renderer>().sharedMaterial = Lib.LitColor(new Color(0.01f, 0.005f, 0.02f), 0f);
                // eerie glow from the gate
                var lgo = new GameObject("GateGlow");
                lgo.transform.SetParent(root, false);
                lgo.transform.position = M.W(Mathf.Cos(a) * 880, Mathf.Sin(a) * 880, 1.2f);
                var l = lgo.AddComponent<Light>();
                l.type = LightType.Point; l.range = 7f; l.intensity = 3f; l.color = M.Hex("#6a3aff");
                l.shadows = LightShadows.None;
            }
        }

        static void BuildBarrier()
        {
            const int seg = 128;
            float R = M.ARENA_R * M.S + 0.02f, H = 3.2f;
            var mesh = new Mesh { name = "Barrier" };
            var v = new Vector3[(seg + 1) * 2];
            var uv = new Vector2[v.Length];
            var tris = new int[seg * 6];
            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * M.TAU;
                v[i * 2] = new Vector3(Mathf.Cos(a) * R, 0, Mathf.Sin(a) * R);
                v[i * 2 + 1] = new Vector3(Mathf.Cos(a) * R, H, Mathf.Sin(a) * R);
                uv[i * 2] = new Vector2(i / (float)seg, 0);
                uv[i * 2 + 1] = new Vector2(i / (float)seg, 1);
                if (i < seg)
                {
                    int b = i * 2, t = i * 6;
                    tris[t] = b; tris[t + 1] = b + 1; tris[t + 2] = b + 3;
                    tris[t + 3] = b; tris[t + 4] = b + 3; tris[t + 5] = b + 2;
                }
            }
            mesh.vertices = v; mesh.uv = uv; mesh.triangles = tris;
            mesh.RecalculateBounds();
            var go = new GameObject("Barrier");
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            barrierMat = new Material(Lib.BarrierSh);
            barrierMat.SetColor("_Color", M.Hex("#7a52ff"));
            barrierMat.SetFloat("_Intensity", 0.9f);
            mr.sharedMaterial = barrierMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static void BuildBraziers()
        {
            braziers.Clear();
            var prefab = Lib.LoadModel("Props/brazier");
            var flameMat = Lib.AdditiveMat(Color.white, Lib.SoftDot, 2.2f);
            for (int i = 0; i < 6; i++)
            {
                float a = (i / 6f) * M.TAU + M.TAU / 12f;
                float bx = Mathf.Cos(a) * (M.ARENA_R - 42), by = Mathf.Sin(a) * (M.ARENA_R - 42);
                var b = new Brazier { x = bx, y = by, phase = M.Rand(0, M.TAU) };
                float h = 1.7f;
                var holder = new GameObject("Brazier" + i).transform;
                holder.SetParent(root, false);
                holder.position = M.W(bx, by);
                holder.rotation = M.Yaw(a + Mathf.PI);
                if (prefab != null)
                {
                    var inst = Object.Instantiate(prefab, holder, false).transform;
                    Lib.ApplyMat(inst, Lib.Mat("prop_brazier"));
                    FitHeight(inst, h);
                }
                b.top = M.W(bx, by, h * 0.92f);

                // flame particles
                var fgo = new GameObject("Flame");
                fgo.transform.SetParent(holder, false);
                fgo.transform.position = b.top;
                var ps = fgo.AddComponent<ParticleSystem>();
                var main = ps.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.6f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
                main.startColor = new ParticleSystem.MinMaxGradient(M.Hex("#ffcf7a"), M.Hex("#ff7a2a"));
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 200;
                var em = ps.emission; em.rateOverTime = 45;
                var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 0.18f;
                sh.rotation = new Vector3(-90, 0, 0);
                var col = ps.colorOverLifetime; col.enabled = true;
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(M.Hex("#fff0b0"), 0), new GradientColorKey(M.Hex("#ff8a3a"), 0.4f), new GradientColorKey(M.Hex("#a02a10"), 1) },
                          new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.15f), new GradientAlphaKey(0, 1) });
                col.color = g;
                var sz = ps.sizeOverLifetime; sz.enabled = true;
                sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0.6f), new Keyframe(0.3f, 1f), new Keyframe(1, 0.1f)));
                var pr = fgo.GetComponent<ParticleSystemRenderer>();
                pr.sharedMaterial = flameMat;
                pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                var lgo = new GameObject("Fire");
                lgo.transform.SetParent(holder, false);
                lgo.transform.position = b.top + Vector3.up * 0.4f;
                var l = lgo.AddComponent<Light>();
                l.type = LightType.Point; l.color = M.Hex("#ff9a48"); l.range = 11f; l.intensity = 9f;
                l.shadows = i % 2 == 0 ? LightShadows.Soft : LightShadows.None;
                l.shadowStrength = 0.7f;
                b.light = l;
                braziers.Add(b);
            }
        }

        static void BuildPillars()
        {
            var prefab = Lib.LoadModel("Props/pillar");
            if (prefab == null) return;
            // three ruins along each wall section between the gates (gates at 60/180/300 deg)
            foreach (float deg in new[] { 90f, 120f, 150f, 210f, 240f, 270f, 330f, 0f, 30f })
            {
                float a = deg * Mathf.Deg2Rad;
                var holder = new GameObject("Pillar").transform;
                holder.SetParent(root, false);
                holder.position = M.W(Mathf.Cos(a) * 1265, Mathf.Sin(a) * 1265, 7.1f);
                holder.rotation = M.Yaw(a) * Quaternion.Euler(0, M.Rand(-20, 20), 0);
                var inst = Object.Instantiate(prefab, holder, false).transform;
                Lib.ApplyMat(inst, Lib.Mat("prop_pillar"));
                FitHeight(inst, M.Rand(4.2f, 5.2f));
                foreach (var r in inst.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
        }

        // scale an instantiated prop so its bounds are `h` tall and rest on the holder origin
        static void FitHeight(Transform inst, float h)
        {
            var rs = inst.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return;
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            float k = h / Mathf.Max(0.01f, b.size.y);
            inst.localScale *= k;
            b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            var parent = inst.parent;
            var offset = parent.position - new Vector3(b.center.x, b.min.y, b.center.z);
            inst.position += offset;
        }

        static void SetupLighting()
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = M.Hex("#5e5a80");
            RenderSettings.ambientEquatorColor = M.Hex("#3a3550");
            RenderSettings.ambientGroundColor = M.Hex("#18141e");
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = fogNormal;
            RenderSettings.fogDensity = 0.011f;
            RenderSettings.skybox = null;

            var mgo = new GameObject("Moon");
            mgo.transform.SetParent(root, false);
            mgo.transform.rotation = Quaternion.Euler(52f, -35f, 0f);
            moon = mgo.AddComponent<Light>();
            moon.type = LightType.Directional;
            moon.color = M.Hex("#d6d4ff");
            moon.intensity = 1.9f;
            moon.shadows = LightShadows.Soft;
            moon.shadowStrength = 0.85f;
            RenderSettings.sun = moon;

            var cgo = new GameObject("RuneLight");
            cgo.transform.SetParent(root, false);
            cgo.transform.position = new Vector3(0, 3.5f, 0);
            centerLight = cgo.AddComponent<Light>();
            centerLight.type = LightType.Point; centerLight.range = 16f; centerLight.intensity = 3f;
            centerLight.color = M.Hex("#7a52ff");
            centerLight.shadows = LightShadows.None;
        }

        public static void BossMood(bool on) => bossMoodTarget = on ? 1f : 0f;

        public static void Update(float dt)
        {
            float t = Time.unscaledTime;
            bossMood = M.Damp(bossMood, bossMoodTarget, 1.2f, Time.unscaledDeltaTime);

            // brazier flicker + embers
            emberTimer -= dt;
            bool emit = emberTimer <= 0;
            if (emit) emberTimer = 0.09f;
            foreach (var b in braziers)
            {
                float fl = 1 + Mathf.Sin(t * 9 + b.phase) * 0.12f + Mathf.Sin(t * 23 + b.phase * 2) * 0.08f;
                b.light.intensity = 9f * fl;
                if (emit && Random.value < 0.75f)
                    FX.Ember(b.top + new Vector3(M.Rand(-0.2f, 0.2f), 0.2f, M.Rand(-0.2f, 0.2f)), Random.value < 0.5f ? M.Hex("#ffb347") : M.Hex("#ff8c42"), M.Rand(0.05f, 0.1f));
            }
            // drifting arcane motes over the whole arena
            if (Random.value < dt * 10)
            {
                float a = M.Rand(0, M.TAU), r = Mathf.Sqrt(Random.value) * M.ARENA_R;
                FX.Ember(M.W(Mathf.Cos(a) * r, Mathf.Sin(a) * r, M.Rand(0f, 0.6f)), bossMood > 0.5f ? M.Hex("#ff5a8a") : M.Hex("#9a7aff"), M.Rand(0.04f, 0.09f));
            }

            // rune circle breathes; turns blood-violet during the boss
            if (runeMat != null)
            {
                var c = Color.Lerp(M.Hex("#7a5adc"), M.Hex("#d0306a"), bossMood);
                runeMat.SetColor("_Color", c);
                runeMat.SetFloat("_Intensity", 0.32f + 0.12f * Mathf.Sin(t * 1.4f) + bossMood * 0.25f);
            }
            if (barrierMat != null) barrierMat.SetColor("_Color", Color.Lerp(M.Hex("#7a52ff"), M.Hex("#ff3a6a"), bossMood));
            if (centerLight != null)
            {
                centerLight.color = Color.Lerp(M.Hex("#7a52ff"), M.Hex("#ff2a5a"), bossMood);
                centerLight.intensity = 2.6f + 0.8f * Mathf.Sin(t * 1.4f) + bossMood * 2f;
            }
            if (moon != null)
            {
                moon.intensity = Mathf.Lerp(1.9f, 1.3f, bossMood);
                moon.color = Color.Lerp(M.Hex("#d6d4ff"), M.Hex("#d0a0ff"), bossMood);
            }
            RenderSettings.fogColor = Color.Lerp(fogNormal, fogBoss, bossMood);
        }

        // keep a position inside the arena; returns true if it was clamped
        public static bool ClampInside(ref float x, ref float y, float margin)
        {
            float m = M.ARENA_R - margin;
            float d2 = x * x + y * y;
            if (d2 > m * m)
            {
                float d = Mathf.Sqrt(d2);
                x = x / d * m;
                y = y / d * m;
                return true;
            }
            return false;
        }
    }
}
