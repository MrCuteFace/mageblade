// ============================================================
// Projectiles.cs — player & enemy projectiles, spell effects,
// storms, frost zones, pickups. Port of projectiles.js with 3D
// visuals: glowing crescents, trailed arrows/bolts/shards, ice
// spikes, sky lightning and bobbing orbs.
// ============================================================
using System.Collections.Generic;
using UnityEngine;

namespace MageBlade
{
    public enum ShotKind { Arrow, Bolt, Shard }

    public static class Projectiles
    {
        public class Crescent { public float x, y, vx, vy, ang, r, dmg, life, t, scale = 1f; public bool echo; public readonly HashSet<int> hit = new HashSet<int>(); public GameObject go; }
        public class Shot { public float x, y, vx, vy, ang, r, dmg, life, t; public ShotKind kind; public GameObject go; }
        public class Storm { public float x, y, r, t, delay, strikeTimer, cadence; public int strikesLeft; }
        public class Frost { public float x, y, r, t, dur; }
        public class Pickup { public float x, y, vx, vy, t; public bool mana; public GameObject go; }
        class Spike { public GameObject go; public float t, dur, h; public Vector3 basePos; }

        public static readonly List<Crescent> player = new List<Crescent>();
        public static readonly List<Shot> enemy = new List<Shot>();
        public static readonly List<Storm> storms = new List<Storm>();
        public static readonly List<Frost> frost = new List<Frost>();
        public static readonly List<Pickup> pickups = new List<Pickup>();
        static readonly List<Spike> spikes = new List<Spike>();

        static Mesh crescentMesh;
        static Material waveMat, echoMat, arrowMat, boltMat, shardMat, healMat, manaMat, iceMat;
        static readonly Dictionary<string, Stack<GameObject>> pool = new Dictionary<string, Stack<GameObject>>();
        static Transform root;

        public static void Init(Transform parent)
        {
            root = new GameObject("Projectiles").transform;
            root.SetParent(parent, false);
            crescentMesh = Lib.MakeCrescent(34 * M.S * 1.25f, 1.1f, 0.42f);
            waveMat = Lib.AdditiveMat(M.Hex("#b48cff"), Lib.White, 3.2f);
            echoMat = Lib.AdditiveMat(M.Hex("#8fd4ff"), Lib.White, 3.2f);
            arrowMat = Lib.AdditiveMat(M.Hex("#c9e07a"), Lib.White, 2.5f);
            boltMat = Lib.AdditiveMat(M.Hex("#d98cff"), Lib.SoftDot, 4f);
            shardMat = Lib.AdditiveMat(M.Hex("#ff9a5a"), Lib.White, 3f);
            healMat = Lib.AdditiveMat(M.Hex("#5aff85"), Lib.SoftDot, 4f);
            manaMat = Lib.AdditiveMat(M.Hex("#58b7ff"), Lib.SoftDot, 4f);
            iceMat = Lib.LitColor(M.Hex("#9fdcff"), 0.9f, 0.1f, M.Hex("#3aa0ff") * 1.6f);
        }

        public static void Reset()
        {
            foreach (var p in player) Release(p.go);
            foreach (var s in enemy) Release(s.go);
            foreach (var o in pickups) Release(o.go);
            foreach (var s in spikes) Release(s.go);
            player.Clear(); enemy.Clear(); storms.Clear(); frost.Clear(); pickups.Clear(); spikes.Clear();
            novaEchoes.Clear();
        }

        // ---------------- pooled visuals ----------------
        static GameObject Get(string key, System.Func<GameObject> make)
        {
            if (!pool.TryGetValue(key, out var st)) pool[key] = st = new Stack<GameObject>();
            var go = st.Count > 0 ? st.Pop() : make();
            go.name = key;
            go.SetActive(true);
            foreach (var tr in go.GetComponentsInChildren<TrailRenderer>()) tr.Clear();
            return go;
        }

        static void Release(GameObject go)
        {
            if (go == null) return;
            go.SetActive(false);
            if (!pool.TryGetValue(go.name, out var st)) pool[go.name] = st = new Stack<GameObject>();
            st.Push(go);
        }

        static GameObject MeshGO(string name, Mesh mesh, Material mat, Vector3 scale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            var vis = new GameObject("vis");
            vis.transform.SetParent(go.transform, false);
            vis.transform.localScale = scale;
            vis.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = vis.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        static void AddTrail(GameObject go, Color c, float width, float time)
        {
            var tr = go.AddComponent<TrailRenderer>();
            tr.sharedMaterial = Lib.AdditiveMat(Color.white, Lib.SoftDot, 2.5f);
            tr.time = time;
            tr.widthMultiplier = width;
            tr.widthCurve = new AnimationCurve(new Keyframe(0, 1), new Keyframe(1, 0));
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(c, 0), new GradientColorKey(c, 1) },
                      new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1) });
            tr.colorGradient = g;
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.minVertexDistance = 0.05f;
        }

        static void AddLight(GameObject go, Color c, float intensity, float range)
        {
            var l = go.AddComponent<Light>();
            l.type = LightType.Point; l.color = c; l.intensity = intensity; l.range = range;
            l.shadows = LightShadows.None;
        }

        // ---------------- player spells ----------------

        public static void CastWave(float x, float y, float ang, bool isEcho)
        {
            float dmg = (isEcho ? 16 : 26) * Player.mods.spellDmg;
            const float speed = 620;
            float scale = Player.mods.gale ? 1.4f : 1f;   // Piercing Gale: bigger + longer-lived
            string key = isEcho ? "Echo" : "Wave";
            var go = Get(key, () =>
            {
                var g = MeshGO(key, crescentMesh, isEcho ? echoMat : waveMat, Vector3.one);
                // stacked copies for a thick glowing blade of light
                var vis = g.transform.GetChild(0);
                for (int i = 1; i <= 2; i++)
                {
                    var c = Object.Instantiate(vis.gameObject, g.transform);
                    c.transform.localPosition = new Vector3(0, i * 0.12f, 0);
                    c.transform.localScale = Vector3.one * (1f - i * 0.12f);
                }
                vis.localPosition = Vector3.zero;
                AddLight(g, isEcho ? M.Hex("#8fd4ff") : M.Hex("#b48cff"), 5f, 4f);
                return g;
            });
            go.transform.SetPositionAndRotation(M.W(x, y, 0.75f), M.Yaw(ang) * Quaternion.Euler(0, -90, 0));
            player.Add(new Crescent
            {
                x = x, y = y, vx = Mathf.Cos(ang) * speed, vy = Mathf.Sin(ang) * speed,
                ang = ang, r = 34 * scale, dmg = dmg, life = 0.62f * scale, t = 0, echo = isEcho, go = go, scale = scale,
            });
            if (!isEcho)
            {
                SFX.Wave();
                FX.Shake(0.12f);
                FX.Sparks(x, y, ang, M.Hex("#a67cff"), 8, 300);
            }
        }

        public static void CastNova(float x, float y)
        {
            bool plus = Player.mods.novaPlus;
            float radius = plus ? 225 : 155;
            NovaPulse(x, y, radius, plus ? 3.4f : 2.3f, 14 * Player.mods.spellDmg);
            // Echoing Nova: a second, smaller pulse follows (centred on the mage when it fires)
            if (Player.mods.echoNova) novaEchoes.Add(0.6f);
        }

        static readonly List<float> novaEchoes = new List<float>();

        static void NovaPulse(float x, float y, float radius, float freezeDur, float dmg)
        {
            bool plus = Player.mods.novaPlus;
            SFX.Nova();
            FX.Shake(0.3f);
            FX.Hitstop(0.05f);
            FX.Ring(x, y, radius, M.Hex("#9fe8ff"), 0.4f, 7);
            FX.Ring(x, y, radius * 0.6f, M.Hex("#e0f7ff"), 0.3f, 4);
            FX.ScreenFlash(0.12f, M.Hex("#bfeaff"));
            FX.Burst(x, y, M.Hex("#bfeaff"), 30, 420, 4, 0.5f);
            FX.LightPop(M.W(x, y, 1.2f), M.Hex("#9fe8ff"), 18f, radius * M.S * 2.2f, 0.45f);
            IceSpikes(x, y, radius, plus ? 22 : 16);
            foreach (var e in Game.Enemies.ToArray())
            {
                float rr = radius + e.r;
                if (M.Dist2(x, y, e.x, e.y) < rr * rr)
                {
                    // Absolute Zero: already-frozen foes take triple damage
                    float d = Player.mods.absZero && e.frozen > 0 ? dmg * 3f : dmg;
                    Enemies.Freeze(e, freezeDur);
                    Enemies.Damage(e, d, new DmgOpts { ang = M.AngTo(x, y, e.x, e.y), hasAng = true, kb = 120, fromSpell = true });
                }
            }
        }

        // ring of ice crystals that erupt from the floor and melt away
        public static void IceSpikes(float x, float y, float radius, int n)
        {
            for (int i = 0; i < n; i++)
            {
                float a = (i / (float)n) * M.TAU + M.Rand(-0.15f, 0.15f);
                float rr = radius * M.Rand(0.45f, 0.95f);
                var go = Get("Spike", () => MeshGO("Spike", Lib.Octa, iceMat, Vector3.one));
                float h = M.Rand(0.6f, 1.4f);
                var basePos = M.W(x + Mathf.Cos(a) * rr, y + Mathf.Sin(a) * rr, 0f);
                go.transform.position = basePos;
                go.transform.rotation = Quaternion.LookRotation(M.Dir(a)) * Quaternion.Euler(M.Rand(-25, -5), 0, 0);
                go.transform.GetChild(0).localScale = new Vector3(0.28f, h, 0.28f) * M.Rand(0.8f, 1.2f);
                spikes.Add(new Spike { go = go, t = 0, dur = M.Rand(0.9f, 1.3f), h = h, basePos = basePos });
            }
        }

        public static void CastStorm(float tx, float ty)
        {
            bool plus = Player.mods.stormPlus;
            storms.Add(new Storm { x = tx, y = ty, r = 115, t = 0, delay = 0.5f, strikesLeft = plus ? 5 : 3, strikeTimer = 0, cadence = 0.13f });
            SFX.StormCast();
            FX.Ring(tx, ty, 115, M.Hex("#ffe27a"), 0.5f, 3);
        }

        static void DoStrike(Storm s)
        {
            float a = M.Rand(0, M.TAU), d = M.Rand(0, s.r * 0.55f);
            float sx = s.x + Mathf.Cos(a) * d, sy = s.y + Mathf.Sin(a) * d;
            float dmg = 26 * Player.mods.spellDmg;
            SFX.Strike();
            FX.Shake(0.32f);
            FX.ScreenFlash(0.16f, M.Hex("#fff3c8"));
            FX.SkyBolt(sx, sy, M.Hex("#fff0b0"), 6);
            FX.SkyBolt(sx, sy, M.Hex("#ffd76a"), 3);
            FX.Burst(sx, sy, M.Hex("#ffe27a"), 16, 380, 4, 0.2f);
            FX.Sparks(sx, sy, M.Rand(0, M.TAU), M.Hex("#fff3c8"), 10, 500, 0.1f);
            FX.Ring(sx, sy, 85, M.Hex("#ffe27a"), 0.3f, 5);
            FX.LightPop(M.W(sx, sy, 2.5f), M.Hex("#fff0b0"), 40f, 14f, 0.25f);
            foreach (var e in Game.Enemies.ToArray())
            {
                float rr = 88 + e.r;
                if (M.Dist2(sx, sy, e.x, e.y) < rr * rr)
                {
                    e.stun = Mathf.Max(e.stun, e.boss ? 0.25f : 0.7f);
                    Enemies.Damage(e, dmg, new DmgOpts { ang = M.AngTo(sx, sy, e.x, e.y), hasAng = true, kb = 90, fromSpell = true, shock = true });
                }
            }
            if (Player.mods.tempest) ChainFrom(sx, sy, 2, 14 * Player.mods.spellDmg, 88);
        }

        // Tempest Crown: arc lightning from a strike point to the nearest enemies outside the blast
        static void ChainFrom(float sx, float sy, int count, float dmg, float skipR)
        {
            var targets = new List<Enemy>();
            foreach (var e in Game.Enemies)
            {
                if (e.dead) continue;
                float d2 = M.Dist2(sx, sy, e.x, e.y);
                if (d2 < (skipR + e.r) * (skipR + e.r) || d2 > 320 * 320) continue;
                targets.Add(e);
            }
            targets.Sort((a, b) => M.Dist2(sx, sy, a.x, a.y).CompareTo(M.Dist2(sx, sy, b.x, b.y)));
            if (targets.Count > 0) SFX.Chain();
            for (int i = 0; i < Mathf.Min(count, targets.Count); i++)
            {
                var e = targets[i];
                FX.Lightning(sx, sy, e.x, e.y, M.Hex("#ffe9a0"), 3.5f);
                Enemies.Damage(e, dmg, new DmgOpts { ang = M.AngTo(sx, sy, e.x, e.y), hasAng = true, kb = 60, fromSpell = true, shock = true });
            }
        }

        // Thunderstep: a single, smaller bolt at a point
        public static void MiniStrike(float sx, float sy, float dmg, float radius)
        {
            SFX.Strike();
            FX.Shake(0.18f);
            FX.SkyBolt(sx, sy, M.Hex("#cfe9ff"), 4);
            FX.Burst(sx, sy, M.Hex("#aee6ff"), 12, 320, 4, 0.2f);
            FX.Ring(sx, sy, radius, M.Hex("#aee6ff"), 0.3f, 4);
            FX.LightPop(M.W(sx, sy, 2f), M.Hex("#cfe9ff"), 20f, 9f, 0.2f);
            foreach (var e in Game.Enemies.ToArray())
            {
                float rr = radius + e.r;
                if (M.Dist2(sx, sy, e.x, e.y) < rr * rr)
                {
                    e.stun = Mathf.Max(e.stun, e.boss ? 0.15f : 0.4f);
                    Enemies.Damage(e, dmg, new DmgOpts { ang = M.AngTo(sx, sy, e.x, e.y), hasAng = true, kb = 140, fromSpell = true, shock = true });
                }
            }
        }

        // ---------------- enemy shots ----------------

        public static void EnemyShot(float x, float y, float ang, float speed, float dmg, ShotKind kind)
        {
            speed *= Run.ShotSpeedMult;   // Heat 4: Keen Eyes
            GameObject go;
            switch (kind)
            {
                case ShotKind.Arrow:
                    go = Get("Arrow", () =>
                    {
                        var g = MeshGO("Arrow", Lib.Cylinder, arrowMat, new Vector3(0.05f, 0.35f, 0.05f));
                        g.transform.GetChild(0).localRotation = Quaternion.Euler(90, 0, 0);
                        AddTrail(g, M.Hex("#c9e07a"), 0.12f, 0.18f);
                        return g;
                    });
                    break;
                case ShotKind.Bolt:
                    go = Get("Bolt", () =>
                    {
                        var g = MeshGO("Bolt", Lib.Sphere, boltMat, Vector3.one * 0.45f);
                        var core = Object.Instantiate(g.transform.GetChild(0).gameObject, g.transform);
                        core.transform.localScale = Vector3.one * 0.2f;
                        core.GetComponent<MeshRenderer>().sharedMaterial = Lib.AdditiveMat(Color.white, Lib.SoftDot, 4f);
                        AddTrail(g, M.Hex("#d98cff"), 0.3f, 0.3f);
                        AddLight(g, M.Hex("#d98cff"), 3f, 3f);
                        return g;
                    });
                    break;
                default:
                    go = Get("Shard", () =>
                    {
                        var g = MeshGO("Shard", Lib.Octa, shardMat, new Vector3(0.22f, 0.22f, 0.55f));
                        AddTrail(g, M.Hex("#ff9a5a"), 0.18f, 0.22f);
                        return g;
                    });
                    break;
            }
            go.transform.SetPositionAndRotation(M.W(x, y, 1.1f), M.Yaw(ang));
            enemy.Add(new Shot
            {
                x = x, y = y, vx = Mathf.Cos(ang) * speed, vy = Mathf.Sin(ang) * speed,
                ang = ang, r = kind == ShotKind.Shard ? 8 : 6, dmg = dmg, life = 3.5f, t = 0, kind = kind, go = go,
            });
        }

        // ---------------- pickups ----------------

        public static void DropPickup(float x, float y, bool mana)
        {
            string key = mana ? "PickMana" : "PickHeal";
            var go = Get(key, () =>
            {
                var g = MeshGO(key, Lib.Sphere, mana ? manaMat : healMat, Vector3.one * 0.55f);
                var core = Object.Instantiate(g.transform.GetChild(0).gameObject, g.transform);
                core.transform.localScale = Vector3.one * 0.22f;
                core.GetComponent<MeshRenderer>().sharedMaterial = Lib.AdditiveMat(Color.white, Lib.SoftDot, 3f);
                AddLight(g, mana ? M.Hex("#58b7ff") : M.Hex("#5aff85"), 3f, 3f);
                return g;
            });
            pickups.Add(new Pickup { x = x + M.Rand(-14, 14), y = y + M.Rand(-14, 14), mana = mana, t = 0, vx = M.Rand(-60, 60), vy = M.Rand(-60, 60), go = go });
        }

        public static void FrostZone(float x, float y) => frost.Add(new Frost { x = x, y = y, r = 58, t = 0, dur = 2.4f });

        // ======================================================================

        public static void Update(float dt)
        {
            // player crescents
            for (int i = player.Count - 1; i >= 0; i--)
            {
                var p = player[i];
                p.t += dt;
                p.x += p.vx * dt; p.y += p.vy * dt;
                if (p.t >= p.life || Mathf.Sqrt(p.x * p.x + p.y * p.y) > M.ARENA_R + 40) { Release(p.go); player.RemoveAt(i); continue; }
                foreach (var e in Game.Enemies.ToArray())
                {
                    if (e.dead || p.hit.Contains(e.id)) continue;
                    float rr = p.r + e.r;
                    if (M.Dist2(p.x, p.y, e.x, e.y) < rr * rr)
                    {
                        if (e.type == EType.Warden && e.frozen <= 0 && e.stun <= 0 && Mathf.Abs(M.AngDiff(e.facing, M.AngTo(e.x, e.y, p.x, p.y))) < 1.15f)
                        {
                            SFX.Block();
                            FX.Sparks(p.x, p.y, p.ang + Mathf.PI, M.Hex("#ffd76a"), 8, 260);
                            e.blockFlash = 0.25f;
                            p.hit.Add(e.id);
                            continue;
                        }
                        p.hit.Add(e.id);
                        if (Player.mods.glacial) Enemies.Freeze(e, 1.2f);   // Glacial Wake
                        Enemies.Damage(e, p.dmg, new DmgOpts { ang = p.ang, hasAng = true, kb = 200, fromSpell = true });
                        FX.Sparks(e.x, e.y, p.ang, M.Hex("#c9a0ff"), 8, 320);
                    }
                }
                if (Random.value < 0.6f)
                    FX.Particle(p.x + M.Rand(-14, 14), p.y + M.Rand(-14, 14), 0.75f + M.Rand(-0.2f, 0.3f), -p.vx * 0.08f, -p.vy * 0.08f, 0.3f, 0.3f, M.Rand(1.5f, 3f),
                                p.echo ? M.Hex("#8fd4ff") : M.Hex("#b48cff"));
                float f = 1 - p.t / p.life;
                p.go.transform.position = M.W(p.x, p.y, 0.75f);
                p.go.transform.localScale = new Vector3(1f, 1f, 0.85f + 0.3f * (1 - f)) * p.scale;
            }

            // Echoing Nova follow-up pulses
            for (int i = novaEchoes.Count - 1; i >= 0; i--)
            {
                novaEchoes[i] -= dt;
                if (novaEchoes[i] > 0) continue;
                novaEchoes.RemoveAt(i);
                if (!Player.alive) continue;
                float radius = (Player.mods.novaPlus ? 225 : 155) * 0.65f;
                NovaPulse(Player.x, Player.y, radius, 1.4f, 10 * Player.mods.spellDmg);
            }

            // storms
            for (int i = storms.Count - 1; i >= 0; i--)
            {
                var s = storms[i];
                s.t += dt;
                if (s.t < s.delay) continue;
                s.strikeTimer -= dt;
                if (s.strikeTimer <= 0 && s.strikesLeft > 0)
                {
                    s.strikesLeft--;
                    s.strikeTimer = s.cadence;
                    DoStrike(s);
                }
                if (s.strikesLeft <= 0) storms.RemoveAt(i);
            }

            // frost zones
            for (int i = frost.Count - 1; i >= 0; i--)
            {
                var z = frost[i];
                z.t += dt;
                if (z.t >= z.dur) { frost.RemoveAt(i); continue; }
                if (Random.value < 0.35f) FX.Wisp(z.x + M.Rand(-z.r, z.r) * 0.7f, z.y + M.Rand(-z.r, z.r) * 0.7f, M.Hex("#bfeaff"), 0.1f);
                foreach (var e in Game.Enemies)
                {
                    if (e.boss) continue; // bosses resist perma-freeze zones
                    float rr = z.r + e.r;
                    if (M.Dist2(z.x, z.y, e.x, e.y) < rr * rr)
                    {
                        if (e.frozen <= 0) Enemies.Freeze(e, 0.9f);
                        else e.frozen = Mathf.Max(e.frozen, 0.5f);
                    }
                }
            }

            // enemy projectiles
            for (int i = enemy.Count - 1; i >= 0; i--)
            {
                var p = enemy[i];
                p.t += dt;
                p.x += p.vx * dt; p.y += p.vy * dt;
                if (p.t >= p.life || Mathf.Sqrt(p.x * p.x + p.y * p.y) > M.ARENA_R + 30) { Release(p.go); enemy.RemoveAt(i); continue; }
                float rr = p.r + Player.r - 3;
                if (Player.alive && M.Dist2(p.x, p.y, Player.x, Player.y) < rr * rr)
                {
                    if (Player.Damage(p.dmg, p.ang))
                    {
                        Release(p.go);
                        enemy.RemoveAt(i);
                        continue;
                    }
                }
                p.go.transform.position = M.W(p.x, p.y, 1.1f);
                if (p.kind == ShotKind.Shard) p.go.transform.GetChild(0).localRotation = Quaternion.Euler(0, 0, p.t * 720f);
            }

            // pickups drift toward the player when close
            for (int i = pickups.Count - 1; i >= 0; i--)
            {
                var o = pickups[i];
                o.t += dt;
                float d = M.Dist(o.x, o.y, Player.x, Player.y);
                if (d < 150)
                {
                    float a = M.AngTo(o.x, o.y, Player.x, Player.y);
                    float pull = (1 - d / 150) * 900;
                    o.vx += Mathf.Cos(a) * pull * dt;
                    o.vy += Mathf.Sin(a) * pull * dt;
                }
                float drag = Mathf.Exp(-3 * dt);
                o.vx *= drag; o.vy *= drag;
                o.x += o.vx * dt; o.y += o.vy * dt;
                if (d < Player.r + 12)
                {
                    SFX.Pickup();
                    if (!o.mana)
                    {
                        Player.Heal(15);
                        FX.Text(Player.x, Player.y - 20, "+15", M.Hex("#7dff9a"), 16);
                    }
                    else
                    {
                        Player.GainMana(15);
                        FX.Text(Player.x, Player.y - 20, "+15 mana", M.Hex("#58b7ff"), 14);
                    }
                    FX.Burst(o.x, o.y, o.mana ? M.Hex("#58b7ff") : M.Hex("#7dff9a"), 10, 200, 3, 0.6f);
                    Release(o.go);
                    pickups.RemoveAt(i);
                    continue;
                }
                float bob = Mathf.Sin(Time.unscaledTime * 5 + o.x) * 0.08f;
                o.go.transform.position = M.W(o.x, o.y, 0.6f + bob);
            }

            // ice spikes erupt, hold, then sink
            for (int i = spikes.Count - 1; i >= 0; i--)
            {
                var s = spikes[i];
                s.t += dt;
                if (s.t >= s.dur) { Release(s.go); spikes.RemoveAt(i); continue; }
                float up = M.EaseOutCubic(Mathf.Clamp01(s.t / 0.12f));
                float down = Mathf.Clamp01((s.t - s.dur * 0.6f) / (s.dur * 0.4f));
                s.go.transform.position = s.basePos + Vector3.up * (s.h * 0.35f * up - s.h * 0.9f * down);
            }
        }

        // immediate-mode: frost zones, storm telegraphs, pickup glows
        public static void Draw()
        {
            foreach (var z in frost)
            {
                float f = 1 - z.t / z.dur;
                Gfx.Disc(z.x, z.y, z.r, M.Hex("#7ccfff", 1f), (0.24f * f + 0.08f) * 0.9f, 2f, 0.5f * f * 2f);
            }
            foreach (var s in storms)
            {
                float f = M.Clamp(s.t / s.delay, 0, 1);
                float a = 0.35f + 0.3f * Mathf.Sin(s.t * 24);
                Gfx.Disc(s.x, s.y, s.r, M.Hex("#ffe27a", a * 2.2f), 0.12f * f * 1.5f, 3, 1f, fillR: Mathf.Max(0.02f, f));
            }
            foreach (var o in pickups)
                Gfx.Disc(o.x, o.y, 18, o.mana ? M.Hex("#58b7ff", 0.8f) : M.Hex("#5aff85", 0.8f), 0.25f, 2f, glow: 0.6f);
        }
    }
}
