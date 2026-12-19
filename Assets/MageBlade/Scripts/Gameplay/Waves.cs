// ============================================================
// Waves.cs — wave composition, spawn scheduling, spawn portals.
// Standard/Daily: the original 9 authored waves + the Hollow King.
// Endless: authored waves, then generated waves from a point
// budget, with a stronger Hollow King every 10th wave.
// Heat adds elites and bigger waves. Composition uses the run RNG
// so a Daily run is the same for everyone.
// ============================================================
using System.Collections.Generic;
using UnityEngine;

namespace MageBlade
{
    public static class Waves
    {
        // [type, count, eliteCount]; wave 10 is the boss
        static readonly (EType type, int count, int elites)[][] Defs =
        {
            /* 1 */ new[] { (EType.Imp, 5, 0) },
            /* 2 */ new[] { (EType.Imp, 6, 0), (EType.Archer, 1, 0) },
            /* 3 */ new[] { (EType.Imp, 4, 0), (EType.Archer, 2, 0), (EType.Brute, 1, 0) },
            /* 4 */ new[] { (EType.Imp, 4, 0), (EType.Warden, 2, 0), (EType.Archer, 1, 0) },
            /* 5 */ new[] { (EType.Imp, 3, 0), (EType.Cultist, 1, 0), (EType.Brute, 1, 0), (EType.Archer, 2, 0) },
            /* 6 */ new[] { (EType.Imp, 5, 0), (EType.Archer, 2, 1), (EType.Warden, 2, 0) },
            /* 7 */ new[] { (EType.Imp, 4, 0), (EType.Cultist, 2, 0), (EType.Brute, 2, 1) },
            /* 8 */ new[] { (EType.Imp, 4, 0), (EType.Warden, 2, 1), (EType.Archer, 3, 0), (EType.Cultist, 1, 0) },
            /* 9 */ new[] { (EType.Imp, 5, 0), (EType.Brute, 2, 0), (EType.Warden, 2, 0), (EType.Archer, 2, 0), (EType.Cultist, 2, 1) },
            /* 10 */ null,
        };

        /// <summary>Last wave of a Standard/Daily run (Endless never ends).</summary>
        public static int FINAL_WAVE => Defs.Length;
        public static bool IsBossWave(int n) => n % 10 == 0;
        public static bool IsFinal(int n) => Run.Mode != RunMode.Endless && n >= FINAL_WAVE;

        public class Pending { public EType type; public float x, y, t, delay, bossHp = 1f; public bool elite; }
        public static readonly List<Pending> pending = new List<Pending>();
        public static bool active;

        public static void Reset()
        {
            pending.Clear();
            active = false;
        }

        public static void Start(int n)
        {
            Game.Wave = n;
            active = true;
            Music.Intensity = Mathf.Min(1f, 0.25f + (Mathf.Min(n, 10) / 10f) * 0.75f);

            if (IsBossWave(n))
            {
                int cycle = n / 10;
                UI.Banner(cycle > 1 ? "THE HOLLOW KING RETURNS" : "THE HOLLOW KING", M.Hex("#c98aff"), 2.4f);
                SFX.BossRoar();
                FX.Shake(0.5f);
                World.BossMood(true);
                Music.SetMode(MusicMode.Boss);
                float a = M.AngTo(0, 0, Player.x, Player.y) + Mathf.PI;
                QueueSpawn(EType.Boss, Mathf.Cos(a) * 380, Mathf.Sin(a) * 380, false, 0.6f, 1f + 0.6f * (cycle - 1));
                // later cycles bring an escort
                for (int i = 0; i < (cycle - 1) * 3; i++)
                {
                    var p = PickSpawnPos();
                    QueueSpawn(i % 3 == 0 ? EType.Warden : EType.Archer, p.x, p.y, i % 3 == 0, 2.5f + i * 0.6f);
                }
                return;
            }

            World.BossMood(false);
            Music.SetMode(MusicMode.Combat);
            UI.Banner("WAVE " + n, M.Hex("#e8dcff"), 1.6f);

            var entries = new List<(EType type, bool elite)>();
            if (n - 1 < Defs.Length && Defs[n - 1] != null)
                foreach (var (type, count, elites) in Defs[n - 1])
                {
                    int c = Mathf.CeilToInt(count * Run.WaveSizeMult);
                    for (int i = 0; i < c; i++) entries.Add((type, i < elites));
                }
            else
                entries = Generate(n);

            // Heat 2 (Veterans): promote one more enemy to elite
            if (Run.H(2))
                for (int i = 0; i < entries.Count; i++)
                    if (!entries[i].elite && entries[i].type != EType.Imp) { entries[i] = (entries[i].type, true); break; }

            for (int i = entries.Count - 1; i > 0; i--)
            {
                int j = Run.Rng.Next(i + 1);
                (entries[i], entries[j]) = (entries[j], entries[i]);
            }
            float gap = Mathf.Lerp(0.5f, 0.3f, Mathf.Clamp01((entries.Count - 10) / 20f));
            for (int i = 0; i < entries.Count; i++)
            {
                var pos = PickSpawnPos();
                QueueSpawn(entries[i].type, pos.x, pos.y, entries[i].elite, 0.3f + i * gap);
            }
        }

        // Endless: spend a point budget that grows with the wave number
        static List<(EType, bool)> Generate(int n)
        {
            var list = new List<(EType, bool)>();
            float budget = (8 + n * 1.6f) * Run.WaveSizeMult;
            var costs = new (EType t, int c, int minWave)[]
            {
                (EType.Imp, 1, 1), (EType.Archer, 2, 2), (EType.Cultist, 3, 5), (EType.Warden, 3, 4), (EType.Brute, 4, 3),
            };
            int guard = 0;
            while (budget >= 1 && guard++ < 200)
            {
                var opt = costs[Run.Rng.Next(costs.Length)];
                if (opt.c > budget || n < opt.minWave) continue;
                budget -= opt.c;
                list.Add((opt.t, false));
            }
            int elites = n / 5;
            for (int i = 0; i < list.Count && elites > 0; i++)
                if (list[i].Item1 != EType.Imp) { list[i] = (list[i].Item1, true); elites--; }
            return list;
        }

        static Vector2 PickSpawnPos()
        {
            for (int tries = 0; tries < 20; tries++)
            {
                float a = M.Rand(0, M.TAU);
                float d = M.Rand(380, 640);
                float x = Player.x + Mathf.Cos(a) * d;
                float y = Player.y + Mathf.Sin(a) * d;
                if (x * x + y * y < (M.ARENA_R - 70) * (M.ARENA_R - 70)) return new Vector2(x, y);
            }
            float aa = M.Rand(0, M.TAU);
            return new Vector2(Mathf.Cos(aa) * M.ARENA_R * 0.6f, Mathf.Sin(aa) * M.ARENA_R * 0.6f);
        }

        // delay = seconds until the portal telegraph starts; portal lasts 0.85s
        public static void QueueSpawn(EType type, float x, float y, bool elite, float delay, float bossHp = 1f)
        {
            pending.Add(new Pending { type = type, x = x, y = y, elite = elite, t = -delay, delay = 0.85f, bossHp = bossHp });
        }

        public static void Update(float dt)
        {
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                var s = pending[i];
                float before = s.t;
                s.t += dt;
                if (before < 0 && s.t >= 0)
                    FX.LightPop(M.W(s.x, s.y, 1f), s.type == EType.Boss ? M.Hex("#c98aff") : M.Hex("#9a5aff"), s.type == EType.Boss ? 10f : 4f, s.type == EType.Boss ? 9f : 4f, 0.85f);
                if (s.t > 0 && Random.value < dt * 30)
                    FX.Wisp(s.x + M.Rand(-20, 20), s.y + M.Rand(-20, 20), s.type == EType.Boss ? M.Hex("#c98aff") : M.Hex("#9a5aff"), 0.1f);
                if (s.t >= s.delay)
                {
                    Enemies.Spawn(s.type, s.x, s.y, s.elite, s.bossHp);
                    bool big = s.type == EType.Boss;
                    FX.Burst(s.x, s.y, big ? M.Hex("#b44fff") : M.Hex("#9a5aff"), big ? 40 : 14, 260, 4, 0.3f);
                    FX.LightPop(M.W(s.x, s.y, 1.5f), big ? M.Hex("#b44fff") : M.Hex("#9a5aff"), big ? 25f : 8f, big ? 14f : 6f, 0.4f);
                    pending.RemoveAt(i);
                }
            }

            if (active && pending.Count == 0 && Game.Enemies.Count == 0)
            {
                active = false;
                Game.I.OnWaveCleared();
            }
        }

        public static void Draw()
        {
            foreach (var s in pending)
            {
                if (s.t < 0) continue;
                float f = s.t / s.delay;
                bool big = s.type == EType.Boss;
                float R = (big ? 60 : 26) * (0.5f + f * 0.5f) * 1.3f;
                float a = (0.35f + 0.3f * Mathf.Sin(s.t * 22)) * 2.2f;
                var c = big ? M.Hex("#c98aff", a) : (s.elite ? M.Hex("#ffd76a", a) : M.Hex("#9a5aff", a));
                Gfx.Disc(s.x, s.y, R, c, 0.12f / Mathf.Max(0.1f, a) * 2f, 2.5f, 1f, spin: s.t * 4f, glow: 0.3f);
            }
        }
    }
}
