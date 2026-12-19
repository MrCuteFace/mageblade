// ============================================================
// FX.cs — particles, damage numbers, screen shake, hitstop,
// lightning, rings, dash afterimages, screen flashes, light pops.
// API mirrors the original fx.js (plane px coords); everything is
// rendered in 3D: particles get height + gravity, lightning falls
// from the sky, rings are ground decals, ghosts are baked meshes.
// ============================================================
using System.Collections.Generic;
using UnityEngine;

namespace MageBlade
{
    public static class FX
    {
        // ---- game-feel state ----
        public static float Trauma, HitstopT, Flash, Slowmo;
        public static Color FlashColor = Color.white;
        public static Vector3 ShakeOffset;

        // ---- particles ----
        static ParticleSystem sparkPS, burstPS, wispPS, dustPS, emberPS;

        // ---- rings ----
        class RingFx { public float x, y, r0, r1, t, dur, w; public Color c; }
        static readonly List<RingFx> rings = new List<RingFx>();

        // ---- floating combat text ----
        public class FText { public Vector3 pos; public float vy, t, dur, size; public string str; public Color c; }
        public static readonly List<FText> Texts = new List<FText>();

        // ---- lightning ----
        class Bolt { public Vector3[] pts; public float t, dur, w; public Color c; }
        static readonly List<Bolt> bolts = new List<Bolt>();

        // ---- dash afterimages ----
        class GhostFx { public GameObject go; public Mesh mesh; public MeshRenderer mr; public float t, dur; }
        static readonly List<GhostFx> ghosts = new List<GhostFx>();
        static readonly Stack<GhostFx> ghostPool = new Stack<GhostFx>();

        // ---- light pops ----
        class Pop { public Light l; public float t, dur, i0; }
        static readonly List<Pop> pops = new List<Pop>();
        static readonly Stack<Light> lightPool = new Stack<Light>();

        static Transform root;
        static MaterialPropertyBlock mpb;

        public static void Init(Transform parent)
        {
            root = new GameObject("FX").transform;
            root.SetParent(parent, false);
            mpb = new MaterialPropertyBlock();
            sparkPS = MakePS("Sparks", drag: 6f, gravity: 1.6f, shrink: true, stretch: true);
            burstPS = MakePS("Burst", drag: 4.5f, gravity: 0.5f, shrink: true, stretch: false);
            wispPS = MakePS("Wisps", drag: 1f, gravity: -0.12f, shrink: true, stretch: false);
            dustPS = MakePS("Dust", drag: 3f, gravity: 0.2f, shrink: true, stretch: false);
            emberPS = MakePS("Embers", drag: 0.6f, gravity: -0.25f, shrink: true, stretch: false);
        }

        static ParticleSystem MakePS(string name, float drag, float gravity, bool shrink, bool stretch)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 4000;
            main.playOnAwake = false;
            main.loop = false;
            main.gravityModifier = gravity;
            main.startSpeed = 0;
            var em = ps.emission; em.enabled = false;
            var sh = ps.shape; sh.enabled = false;
            var lv = ps.limitVelocityOverLifetime;
            lv.enabled = true; lv.drag = drag; lv.multiplyDragByParticleSize = false; lv.multiplyDragByParticleVelocity = false;
            lv.limit = 1000f;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                      new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0, 1) });
            col.color = g;
            if (shrink)
            {
                var sz = ps.sizeOverLifetime; sz.enabled = true;
                sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 1), new Keyframe(1, 0.3f)));
            }
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = Lib.AdditiveMat(Color.white, Lib.SoftDot, 1.6f);
            r.renderMode = stretch ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            if (stretch) { r.velocityScale = 0.04f; r.lengthScale = 1.2f; }
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.maxParticleSize = 2f;
            ps.Play();
            return ps;
        }

        public static void Reset()
        {
            foreach (var ps in new[] { sparkPS, burstPS, wispPS, dustPS })
                ps.Clear();
            rings.Clear(); Texts.Clear(); bolts.Clear();
            foreach (var g in ghosts) { g.go.SetActive(false); ghostPool.Push(g); }
            ghosts.Clear();
            Trauma = 0; HitstopT = 0; Flash = 0; Slowmo = 0;
        }

        public static void Shake(float amt) => Trauma = Mathf.Min(1f, Trauma + amt * Settings.Shake);
        public static void Hitstop(float t) => HitstopT = Mathf.Max(HitstopT, t);
        public static void ScreenFlash(float alpha, Color c)
        {
            if (!Settings.Flashes) alpha *= 0.2f;   // accessibility: keep a hint, drop the strobe
            Flash = Mathf.Max(Flash, alpha); FlashColor = c;
        }

        // ---------------------------------------------------------------- spawners
        static void Emit(ParticleSystem ps, Vector3 pos, Vector3 vel, float dur, float sizeW, Color c)
        {
            var ep = new ParticleSystem.EmitParams
            {
                position = pos, velocity = vel, startLifetime = dur, startSize = sizeW, startColor = c,
                applyShapeToPosition = false,
            };
            ps.Emit(ep, 1);
        }

        // size in original px "radius" units -> world diameter (boosted a bit for 3D glow)
        static float SW(float sizePx) => sizePx * 2f * M.S * 1.7f;

        public static void Particle(float x, float y, float h, float vx, float vy, float vh, float dur, float size, Color c, bool glow = true)
        {
            Emit(glow ? burstPS : dustPS, M.W(x, y, h), new Vector3(vx * M.S, vh, -vy * M.S), dur, SW(size), glow ? c : c * 0.6f);
        }

        // directional sparks from a hit
        public static void Sparks(float x, float y, float ang, Color c, int n = 8, float speed = 380f, float h = 1.0f)
        {
            for (int i = 0; i < n; i++)
            {
                float a = ang + M.Rand(-0.7f, 0.7f);
                float s = M.Rand(0.4f, 1.1f) * speed * M.S;
                var v = M.Dir(a) * s + Vector3.up * M.Rand(0.5f, 3.5f);
                Emit(sparkPS, M.W(x, y, h + M.Rand(-0.2f, 0.25f)), v, M.Rand(0.15f, 0.4f), SW(M.Rand(1.5f, 3.5f)) * 0.8f, c);
            }
        }

        // omnidirectional burst (deaths, explosions)
        public static void Burst(float x, float y, Color c, int n = 14, float speed = 320f, float size = 5f, float h = 0.9f)
        {
            for (int i = 0; i < n; i++)
            {
                float a = M.Rand(0, M.TAU);
                float s = M.Rand(0.2f, 1f) * speed * M.S;
                var v = M.Dir(a) * s + Vector3.up * M.Rand(-0.5f, 4.5f) * (speed / 320f);
                Emit(burstPS, M.W(x, y, h + M.Rand(-0.3f, 0.4f)), v, M.Rand(0.25f, 0.6f), SW(M.Rand(2f, size)), c);
            }
        }

        // soft rising embers / wisps
        public static void Wisp(float x, float y, Color c, float h = 0.6f)
        {
            Emit(wispPS, M.W(x + M.Rand(-6, 6), y + M.Rand(-6, 6), h + M.Rand(-0.2f, 0.4f)),
                 new Vector3(M.Rand(-0.5f, 0.5f), M.Rand(0.6f, 1.4f), M.Rand(-0.5f, 0.5f)), M.Rand(0.5f, 1.1f), SW(M.Rand(1.5f, 3f)), c);
        }

        public static void Ember(Vector3 pos, Color c, float size = 0.08f)
        {
            Emit(emberPS, pos, new Vector3(M.Rand(-0.3f, 0.3f), M.Rand(1.2f, 2.6f), M.Rand(-0.3f, 0.3f)), M.Rand(0.8f, 1.8f), size, c);
        }

        public static void Dust(float x, float y, float vx)
        {
            Emit(dustPS, M.W(x + M.Rand(-6, 6), y + M.Rand(-4, 4), 0.08f), new Vector3(vx * M.S, M.Rand(0.2f, 0.6f), M.Rand(-0.3f, 0.3f)),
                 0.45f, SW(M.Rand(2.5f, 4f)), new Color(0.35f, 0.3f, 0.5f, 0.5f));
        }

        public static void Ring(float x, float y, float r, Color c, float dur = 0.35f, float width = 4f)
        {
            rings.Add(new RingFx { x = x, y = y, r0 = 8, r1 = r, t = 0, dur = dur, c = c, w = width });
        }

        public static void Text(float x, float y, string str, Color c, float size = 15f, float h = 2.2f)
        {
            // plain numbers are damage numbers; words (BLOCKED, STUNNED, +20...) always show
            if (!Settings.DamageNumbers && str.Length > 0 && char.IsDigit(str[0])) return;
            Texts.Add(new FText { pos = M.W(x + M.Rand(-8, 8), y, h), vy = 1.9f, str = str, c = c, size = size, t = 0, dur = 0.75f });
        }

        // lightning between two 3D points
        public static void Lightning(Vector3 a, Vector3 b, Color c, float widthPx = 3f, float jag = 26f)
        {
            const int segs = 9;
            var pts = new Vector3[segs + 1];
            pts[0] = a;
            var dir = (b - a);
            var side = Vector3.Cross(dir.normalized, Vector3.up);
            if (side.sqrMagnitude < 0.01f) side = Vector3.right;
            side.Normalize();
            var side2 = Vector3.Cross(dir.normalized, side).normalized;
            for (int i = 1; i < segs; i++)
            {
                float f = i / (float)segs;
                float off = Mathf.Sin(f * Mathf.PI) * jag * M.S;
                pts[i] = Vector3.Lerp(a, b, f) + side * M.Rand(-off, off) + side2 * M.Rand(-off, off) * 0.6f;
            }
            pts[segs] = b;
            bolts.Add(new Bolt { pts = pts, t = 0, dur = 0.2f, c = c, w = widthPx * M.S * 2.2f });
        }

        // plane-coords convenience: bolt between two points at chest height
        public static void Lightning(float x1, float y1, float x2, float y2, Color c, float w = 3f)
            => Lightning(M.W(x1, y1, 1.1f), M.W(x2, y2, 1.1f), c, w);

        // bolt from the sky onto a ground point
        public static void SkyBolt(float x, float y, Color c, float w = 5f)
        {
            var top = M.W(x + M.Rand(-60, 60), y + M.Rand(-60, 60), 16f);
            Lightning(top, M.W(x, y, 0.05f), c, w, 70f);
        }

        // afterimage: bake the skinned mesh pose and fade it out
        public static void Ghost(SkinnedMeshRenderer smr, Color c, float dur = 0.28f)
        {
            if (smr == null) return;
            GhostFx g = ghostPool.Count > 0 ? ghostPool.Pop() : null;
            if (g == null)
            {
                var go = new GameObject("Ghost");
                go.transform.SetParent(root, false);
                var mesh = new Mesh();
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = Lib.Fresnel;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                g = new GhostFx { go = go, mesh = mesh, mr = mr };
            }
            smr.BakeMesh(g.mesh, true);
            g.go.transform.SetPositionAndRotation(smr.transform.position, smr.transform.rotation);
            g.go.transform.localScale = Vector3.one;
            g.go.SetActive(true);
            g.t = 0; g.dur = dur;
            mpb.Clear();
            mpb.SetColor("_Color", c * 0.25f);
            mpb.SetColor("_RimColor", c);
            g.mr.SetPropertyBlock(mpb);
            ghosts.Add(g);
        }

        // brief point light (spell impacts, lightning strikes)
        public static void LightPop(Vector3 pos, Color c, float intensity, float range, float dur)
        {
            Light l = lightPool.Count > 0 ? lightPool.Pop() : null;
            if (l == null)
            {
                var go = new GameObject("LightPop");
                go.transform.SetParent(root, false);
                l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.shadows = LightShadows.None;
            }
            l.gameObject.SetActive(true);
            l.transform.position = pos;
            l.color = c; l.range = range; l.intensity = intensity;
            pops.Add(new Pop { l = l, t = 0, dur = dur, i0 = intensity });
        }

        // ---------------------------------------------------------------- update
        public static void Update(float dt, float realDt)
        {
            Trauma = Mathf.Max(0f, Trauma - realDt * 2.4f);
            Flash = Mathf.Max(0f, Flash - realDt * 4f);
            float mag = Trauma * Trauma * 22f * M.S * 1.4f;
            ShakeOffset = new Vector3(M.Rand(-mag, mag), M.Rand(-mag, mag) * 0.5f, M.Rand(-mag, mag));

            for (int i = Texts.Count - 1; i >= 0; i--)
            {
                var t = Texts[i];
                t.t += dt;
                t.pos.y += t.vy * dt; t.vy *= Mathf.Exp(-3f * dt);
                if (t.t >= t.dur) Texts.RemoveAt(i);
            }
            for (int i = rings.Count - 1; i >= 0; i--)
            {
                rings[i].t += dt;
                if (rings[i].t >= rings[i].dur) rings.RemoveAt(i);
            }
            for (int i = bolts.Count - 1; i >= 0; i--)
            {
                bolts[i].t += realDt;
                if (bolts[i].t >= bolts[i].dur) bolts.RemoveAt(i);
            }
            for (int i = ghosts.Count - 1; i >= 0; i--)
            {
                var g = ghosts[i];
                g.t += dt;
                if (g.t >= g.dur) { g.go.SetActive(false); ghostPool.Push(g); ghosts.RemoveAt(i); continue; }
                float f = 1f - g.t / g.dur;
                mpb.Clear();
                mpb.SetColor("_Color", new Color(0.48f, 0.83f, 1f, 1f) * 0.22f * f);
                mpb.SetColor("_RimColor", new Color(0.48f, 0.83f, 1f, 1f) * 1.4f * f);
                g.mr.SetPropertyBlock(mpb);
            }
            for (int i = pops.Count - 1; i >= 0; i--)
            {
                var p = pops[i];
                p.t += realDt;
                if (p.t >= p.dur) { p.l.gameObject.SetActive(false); lightPool.Push(p.l); pops.RemoveAt(i); continue; }
                float f = 1f - p.t / p.dur;
                p.l.intensity = p.i0 * f * f;
            }
        }

        // immediate-mode part, called between Gfx.Begin/End
        public static void Draw()
        {
            foreach (var r in rings)
            {
                float f = r.t / r.dur;
                float rad = M.Lerp(r.r0, r.r1, M.EaseOutCubic(f));
                var c = r.c; c.a = (1f - f) * 0.9f * 2.2f;
                Gfx.Disc(r.x, r.y, rad, c, 0f, r.w * (1f - f * 0.6f) * 1.4f, 1f, glow: 0.18f, h: 0.05f);
            }
            foreach (var b in bolts)
            {
                float f = 1f - b.t / b.dur;
                var c = b.c * 3.5f; c.a = f;
                Gfx.Poly(b.pts, b.pts.Length, b.w * f + 0.02f, c);
                var core = Color.white * 3f; core.a = f;
                Gfx.Poly(b.pts, b.pts.Length, (b.w * f + 0.02f) * 0.35f, core);
            }
        }
    }
}
