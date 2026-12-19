// ============================================================
// Enemies.cs — enemy types, AI, damage pipeline, and the boss.
// Each type is built to force a different player response:
//   imp     — swarms, punishes standing still
//   archer  — kites, punishes passivity (dash in!)
//   brute   — telegraphed charge, wall-slam punish window
//   warden  — front shield, dash behind or freeze/AoE
//   cultist — summons + teleports, priority target
// Logic is a direct port of enemies.js.
// ============================================================
using System.Collections.Generic;
using UnityEngine;

namespace MageBlade
{
    public enum EType { Imp, Archer, Brute, Warden, Cultist, Boss }

    public struct DmgOpts
    {
        public float ang, kb;
        public bool hasAng, heavy, isMelee, fromSpell, shock;
    }

    // elite curses (appear from wave 5, or from wave 1 at Heat 5+)
    public enum Affix { None, Hasted, Volatile, Splitting, Warded }

    public class Enemy
    {
        public Affix affix;
        public float ward, wardMax;     // Warded: a barrier that soaks damage before health
        public float hitReact;          // brief flinch animation after taking a hit
        public int id;
        public EType type;
        public float x, y, r, hp, maxHp, speed;
        public Color color, glow;
        public bool elite, boss, dead;
        public string state = "chase";
        public float st, atkCd, facing, kx, ky, flash, frozen, stun, touchCd, spawnT, wob;
        public bool burning; public float burnT, burnDps, burnAcc;
        public float aimX, aimY, chargeDir;
        public float strafeDir;
        public float summonCd, boltCd;
        public bool locked;
        // boss
        public int phase;
        public float cdCleave, cdCharge, cdRing, cdSummon, cdStorm;
        // view
        public CharacterView view;
        public float blockFlash, castFlash;
        public float hpTrail = -1f, trailHold;   // hp bar "recent damage" trail (fraction)
        public float viewX = float.NaN, viewY, moveVx, moveVy;   // measured movement for locomotion anims
        public Light orbLight;
    }

    public static class Enemies
    {
        static int nextId = 1;

        struct Def { public float r, hp, speed, height; public string color, glow, model; }
        static Def D(EType t)
        {
            switch (t)
            {
                case EType.Imp: return new Def { r = 12, hp = 22, speed = 168, color = "#e0523f", glow = "#ff7a5a", model = "imp", height = 1.15f };
                case EType.Archer: return new Def { r = 13, hp = 30, speed = 132, color = "#7aa845", glow = "#c9e07a", model = "archer", height = 1.75f };
                case EType.Brute: return new Def { r = 26, hp = 118, speed = 76, color = "#c07a30", glow = "#ffb35a", model = "brute", height = 2.45f };
                case EType.Warden: return new Def { r = 20, hp = 85, speed = 106, color = "#3f6fb5", glow = "#7ab5ff", model = "warden", height = 2.05f };
                case EType.Cultist: return new Def { r = 15, hp = 46, speed = 122, color = "#8a4fc9", glow = "#c98aff", model = "cultist", height = 1.85f };
                default: return new Def { r = 34, hp = 800, speed = 92, color = "#3a2d55", glow = "#b44fff", model = "boss", height = 3.4f };
            }
        }

        // boss lightning (blast = false) or a Volatile elite's death explosion (blast = true)
        public class Hazard { public float x, y, r, t, delay, dmg; public bool blast; }
        public static readonly List<Hazard> hazards = new List<Hazard>();

        public static void Reset()
        {
            hazards.Clear();
            foreach (var e in Game.Enemies) if (e.view != null) Object.Destroy(e.view.gameObject);
            foreach (var c in corpses) if (c.view != null) Object.Destroy(c.view.gameObject);
            corpses.Clear();
        }

        public static Color AffixColor(Affix a)
        {
            switch (a)
            {
                case Affix.Hasted: return M.Hex("#7affd4");
                case Affix.Volatile: return M.Hex("#ff8a3a");
                case Affix.Splitting: return M.Hex("#ff5a7a");
                case Affix.Warded: return M.Hex("#7ad4ff");
                default: return Color.white;
            }
        }

        public static Enemy Spawn(EType type, float x, float y, bool elite, float bossHpMult = 1f)
        {
            var def = D(type);
            float hpScale = (1 + 0.05f * (Game.Wave - 1)) * Run.EnemyHpMult;
            var e = new Enemy
            {
                id = nextId++, type = type, x = x, y = y,
                r = def.r * (elite ? 1.25f : 1),
                hp = def.hp * hpScale * (elite ? 2.2f : 1),
                maxHp = def.hp * hpScale * (elite ? 2.2f : 1),
                speed = def.speed * (elite ? 1.08f : 1) * M.Rand(0.92f, 1.08f),
                color = M.Hex(def.color), glow = M.Hex(def.glow),
                elite = elite, boss = type == EType.Boss,
                state = "chase", st = 0,
                atkCd = M.Rand(0.4f, 1.4f),
                facing = M.Rand(0, M.TAU),
                spawnT = 0.3f,
                wob = M.Rand(0, M.TAU),
                strafeDir = Random.value < 0.5f ? 1 : -1,
                summonCd = M.Rand(2, 4), boltCd = M.Rand(1.5f, 3),
            };
            e.speed *= Run.EnemySpeedMult;
            if (e.boss)
            {
                // boss ignores wave scaling; Heat 6 (Tyrant) and Endless cycles make him tougher
                e.hp = e.maxHp = def.hp * bossHpMult * (Run.H(6) ? 1.3f : 1f) * Run.AltarHpMult;
                if (Run.H(6)) e.speed *= 1.15f;
                e.phase = 1;
                e.cdCleave = 1.5f; e.cdCharge = 3.5f; e.cdRing = 5; e.cdSummon = 8; e.cdStorm = 6;
                e.state = "pursue";
            }
            else if (elite && (Game.Wave >= 5 || Run.H(5)))
            {
                e.affix = (Affix)(1 + Run.Rng.Next(4));
                if (e.affix == Affix.Hasted) e.speed *= 1.35f;
                if (e.affix == Affix.Warded) e.ward = e.wardMax = e.maxHp * 0.45f;
            }
            // face the player on arrival
            e.facing = M.AngTo(x, y, Player.x, Player.y);
            Game.Enemies.Add(e);
            CreateView(e, def);
            return e;
        }

        public static void Freeze(Enemy e, float dur)
        {
            if (e.dead) return;
            if (e.boss) dur *= 0.3f;
            bool was = e.frozen > 0;
            e.frozen = Mathf.Max(e.frozen, dur);
            if (!was)
            {
                FX.Burst(e.x, e.y, M.Hex("#bfeaff"), 8, 200, 3);
                FX.Ring(e.x, e.y, e.r + 14, M.Hex("#bfeaff"), 0.3f, 3);
            }
        }

        public static void Ignite(Enemy e, float dur, float dps)
        {
            if (e.dead) return;
            e.burning = true; e.burnT = dur; e.burnDps = dps; e.burnAcc = 0;
        }

        public static void Damage(Enemy e, float dmg, DmgOpts o)
        {
            if (e == null || e.dead || e.hp <= 0) return;
            int d = Mathf.Max(1, Mathf.RoundToInt(dmg));
            // Warded elites: the barrier soaks damage first and shatters when emptied
            if (e.ward > 0)
            {
                float soak = Mathf.Min(e.ward, d);
                e.ward -= soak;
                d -= Mathf.RoundToInt(soak);
                e.flash = 0.1f;
                if (e.ward <= 0)
                {
                    SFX.Shatter();
                    FX.Ring(e.x, e.y, e.r + 40, AffixColor(Affix.Warded), 0.35f, 5);
                    FX.Burst(e.x, e.y, AffixColor(Affix.Warded), 16, 320, 4);
                    FX.Text(e.x, e.y - e.r - 16, "WARD BROKEN", AffixColor(Affix.Warded), 14, ViewHeight(e) + 0.6f);
                }
                else FX.Text(e.x, e.y - e.r - 4, Mathf.RoundToInt(soak).ToString(), AffixColor(Affix.Warded), 13, ViewHeight(e) + 0.4f);
                if (d <= 0) return;
            }
            e.hp -= d;
            e.flash = 0.1f;
            if (!e.boss) e.hitReact = 0.22f;
            Game.stats.damage += d;

            float kb = o.kb * (e.boss ? 0.12f : 1);
            if (kb != 0 && o.hasAng)
            {
                e.kx += Mathf.Cos(o.ang) * kb;
                e.ky += Mathf.Sin(o.ang) * kb;
            }

            Color col = Color.white; float size = 15;
            if (o.fromSpell) col = M.Hex("#c9a0ff");
            if (o.shock) col = M.Hex("#ffe27a");
            if (e.frozen > 0) col = M.Hex("#bfeaff");
            if (o.heavy) size = 20;
            FX.Text(e.x, e.y - e.r - 4, d.ToString(), col, size, ViewHeight(e) + 0.4f);

            if (e.hp <= 0) Kill(e, o);
        }

        static void Kill(Enemy e, DmgOpts o)
        {
            if (e.dead) return;
            e.dead = true;
            Game.stats.kills++;

            SFX.Kill();
            FX.Burst(e.x, e.y, e.glow, e.boss ? 60 : (e.r > 20 ? 26 : 16), e.boss ? 560 : 360, e.boss ? 7 : 5);
            FX.Burst(e.x, e.y, Color.white, 6, 280, 3);
            FX.Ring(e.x, e.y, e.r + 30, e.glow, 0.35f, 4);
            FX.Shake(e.boss ? 1 : (e.r > 20 ? 0.3f : 0.15f));
            FX.LightPop(M.W(e.x, e.y, 1.2f), e.glow, 6f, 5f, 0.35f);

            if (o.isMelee) Player.OnMeleeKill();
            if (e.elite) Run.ElitesSlain++;
            if (e.boss) Run.BossSlain = true;
            if (o.fromSpell && Player.mods.vampSpell && Player.alive)
            {
                Player.Heal(3);
                FX.Text(Player.x, Player.y - 20, "+3", M.Hex("#7dff9a"), 13);
            }

            // elite curses trigger on death
            if (e.affix == Affix.Volatile)
            {
                hazards.Add(new Hazard { x = e.x, y = e.y, r = 95, t = 0, delay = 0.75f, dmg = 14, blast = true });
                FX.Text(e.x, e.y - e.r - 14, "VOLATILE!", AffixColor(Affix.Volatile), 15, ViewHeight(e) + 0.5f);
            }
            if (e.affix == Affix.Splitting)
                for (int i = 0; i < 2; i++)
                {
                    float a = M.Rand(0, M.TAU);
                    Waves.QueueSpawn(EType.Imp, e.x + Mathf.Cos(a) * 40, e.y + Mathf.Sin(a) * 40, false, 0f);
                }

            // Shatterpoint: frozen enemies detonate (Absolute Zero widens the blast)
            if (e.frozen > 0 && Player.mods.shatter)
            {
                float sr = Player.mods.absZero ? 158 : 105;
                SFX.Shatter();
                FX.Ring(e.x, e.y, sr, M.Hex("#bfeaff"), 0.4f, 6);
                FX.Burst(e.x, e.y, M.Hex("#e0f7ff"), 18, 420, 4);
                FX.Hitstop(0.05f);
                Projectiles.IceSpikes(e.x, e.y, sr, 7);
                foreach (var other in Game.Enemies.ToArray())
                {
                    if (other == e || other.dead) continue;
                    float rr = sr + other.r;
                    if (M.Dist2(e.x, e.y, other.x, other.y) < rr * rr)
                    {
                        Freeze(other, 1.2f);
                        Damage(other, 26, new DmgOpts { ang = M.AngTo(e.x, e.y, other.x, other.y), hasAng = true, kb = 160, fromSpell = true });
                    }
                }
            }

            if (e.elite) Projectiles.DropPickup(e.x, e.y, false);
            if (Player.mods.soulShards && !e.boss && Random.value < 0.6f) Projectiles.DropPickup(e.x, e.y, true);

            MakeCorpse(e);

            if (e.boss)
            {
                SFX.BossDie();
                FX.Hitstop(0.35f);
                FX.ScreenFlash(0.6f, Color.white);
                FX.Shake(1);
                for (int i = 0; i < 5; i++) FX.Ring(e.x, e.y, 120 + i * 90, M.Hex("#b44fff"), 0.7f + i * 0.15f, 6);
                FX.LightPop(M.W(e.x, e.y, 2f), M.Hex("#b44fff"), 30f, 18f, 1.6f);
                Game.I.OnBossDeath();
            }
        }

        // ======================================================================

        public static void Update(float dt)
        {
            var list = Game.Enemies;
            for (int i = 0; i < list.Count; i++)
            {
                var e = list[i];
                if (e.dead) continue;

                e.flash = Mathf.Max(0, e.flash - dt);
                e.touchCd = Mathf.Max(0, e.touchCd - dt);
                e.atkCd = Mathf.Max(0, e.atkCd - dt);
                e.blockFlash = Mathf.Max(0, e.blockFlash - dt);
                e.castFlash = Mathf.Max(0, e.castFlash - dt);
                e.hitReact = Mathf.Max(0, e.hitReact - dt);
                if (e.affix == Affix.Hasted && Random.value < dt * 10)
                    FX.Wisp(e.x + M.Rand(-e.r, e.r) * 0.6f, e.y, AffixColor(Affix.Hasted), 0.3f);
                if (e.spawnT > 0) { e.spawnT -= dt; continue; }

                // burn damage
                if (e.burning)
                {
                    e.burnT -= dt;
                    e.burnAcc += e.burnDps * dt;
                    if (e.burnAcc >= 4)
                    {
                        int chunk = Mathf.FloorToInt(e.burnAcc);
                        e.burnAcc -= chunk;
                        Damage(e, chunk, new DmgOpts());
                    }
                    if (Random.value < dt * 14) FX.Wisp(e.x + M.Rand(-e.r, e.r) * 0.6f, e.y, Random.value < 0.5f ? M.Hex("#ff9a5a") : M.Hex("#ffb347"), ViewHeight(e) * 0.5f);
                    if (e.burnT <= 0) e.burning = false;
                    if (e.dead) continue;
                }

                float kdrag = Mathf.Exp(-8 * dt);
                e.kx *= kdrag; e.ky *= kdrag;
                e.x += e.kx * dt; e.y += e.ky * dt;

                if (e.frozen > 0)
                {
                    e.frozen -= dt;
                    if (Random.value < dt * 5) FX.Wisp(e.x + M.Rand(-e.r, e.r) * 0.5f, e.y, M.Hex("#bfeaff"), ViewHeight(e) * 0.6f);
                    World.ClampInside(ref e.x, ref e.y, e.r);
                    continue;
                }
                if (e.stun > 0)
                {
                    e.stun -= dt;
                    if (Random.value < dt * 8)
                        FX.Particle(e.x + M.Rand(-e.r, e.r), e.y, ViewHeight(e) + 0.2f, M.Rand(-30, 30), 0, 0.8f, 0.4f, 2.5f, M.Hex("#ffe27a"));
                    World.ClampInside(ref e.x, ref e.y, e.r);
                    continue;
                }

                e.st += dt;
                float d = M.Dist(e.x, e.y, Player.x, Player.y);
                float toP = M.AngTo(e.x, e.y, Player.x, Player.y);

                switch (e.type)
                {
                    case EType.Imp: UpdateImp(e, dt, d, toP); break;
                    case EType.Archer: UpdateArcher(e, dt, d, toP); break;
                    case EType.Brute: UpdateBrute(e, dt, d, toP); break;
                    case EType.Warden: UpdateWarden(e, dt, d, toP); break;
                    case EType.Cultist: UpdateCultist(e, dt, d, toP); break;
                    case EType.Boss: UpdateBoss(e, dt, d, toP); break;
                }
                World.ClampInside(ref e.x, ref e.y, e.r);
            }

            // soft separation so enemies don't stack into one blob
            for (int i = 0; i < list.Count; i++)
            {
                var a = list[i];
                if (a.dead) continue;
                for (int j = i + 1; j < list.Count; j++)
                {
                    var b = list[j];
                    if (b.dead) continue;
                    float minD = a.r + b.r - 4;
                    float dx = b.x - a.x, dy = b.y - a.y;
                    float d2 = dx * dx + dy * dy;
                    if (d2 < minD * minD && d2 > 0.01f)
                    {
                        float dd = Mathf.Sqrt(d2);
                        float push = (minD - dd) * 0.5f;
                        float nx = dx / dd, ny = dy / dd;
                        float aw = a.boss ? 0.1f : 1, bw = b.boss ? 0.1f : 1;
                        a.x -= nx * push * aw; a.y -= ny * push * aw;
                        b.x += nx * push * bw; b.y += ny * push * bw;
                    }
                }
            }

            // soft push player out of enemies (dash passes through)
            if (Player.alive && !Player.dashing)
            {
                foreach (var e in list)
                {
                    if (e.dead || e.spawnT > 0) continue;
                    float minD = e.r + Player.r - 4;
                    float dx = Player.x - e.x, dy = Player.y - e.y;
                    float d2 = dx * dx + dy * dy;
                    if (d2 < minD * minD && d2 > 0.01f)
                    {
                        float dd = Mathf.Sqrt(d2);
                        Player.x += dx / dd * (minD - dd) * 0.7f;
                        Player.y += dy / dd * (minD - dd) * 0.7f;
                    }
                }
            }

            // boss ground hazards
            for (int i = hazards.Count - 1; i >= 0; i--)
            {
                var h = hazards[i];
                h.t += dt;
                if (h.t >= h.delay)
                {
                    var hc = h.blast ? AffixColor(Affix.Volatile) : M.Hex("#c98aff");
                    if (h.blast) { SFX.Slam(); FX.Burst(h.x, h.y, M.Hex("#ffd27a"), 24, 460, 5, 0.4f); }
                    else { SFX.Strike(); FX.SkyBolt(h.x, h.y, M.Hex("#d98aff"), 4); }
                    FX.Burst(h.x, h.y, hc, 12, 360, 4, 0.2f);
                    FX.Ring(h.x, h.y, h.r, hc, 0.3f, 5);
                    FX.LightPop(M.W(h.x, h.y, 1.5f), hc, 14f, 8f, 0.3f);
                    FX.Shake(h.blast ? 0.35f : 0.2f);
                    float rr = h.r + Player.r * 0.5f;
                    if (Player.alive && M.Dist2(h.x, h.y, Player.x, Player.y) < rr * rr)
                        Player.Damage(h.dmg, M.AngTo(h.x, h.y, Player.x, Player.y));
                    hazards.RemoveAt(i);
                }
            }

            // sweep the dead
            for (int i = list.Count - 1; i >= 0; i--)
                if (list[i].dead) list.RemoveAt(i);

            UpdateViews(dt);
        }

        // walk toward a point at the enemy's speed with a bit of wobble
        static void Seek(Enemy e, float tx, float ty, float dt, float mult = 1f)
        {
            float a = M.AngTo(e.x, e.y, tx, ty) + Mathf.Sin(Game.NowMs / 400f + e.wob) * 0.25f;
            float sp = e.speed * mult;
            e.x += Mathf.Cos(a) * sp * dt;
            e.y += Mathf.Sin(a) * sp * dt;
            e.facing += M.AngDiff(e.facing, a) * Mathf.Min(1, dt * 8);
        }

        // ---------------- imp ----------------
        static void UpdateImp(Enemy e, float dt, float d, float toP)
        {
            if (e.state == "chase")
            {
                Seek(e, Player.x, Player.y, dt);
                e.facing = toP;
                if (d < 54 && e.atkCd <= 0) { e.state = "windup"; e.st = 0; }
            }
            else if (e.state == "windup")
            {
                e.facing = toP;
                if (e.st >= 0.34f)
                {
                    e.state = "lunge"; e.st = 0;
                    e.chargeDir = toP;
                    SFX.Arrow();
                }
            }
            else if (e.state == "lunge")
            {
                e.x += Mathf.Cos(e.chargeDir) * 470 * dt;
                e.y += Mathf.Sin(e.chargeDir) * 470 * dt;
                float rr = e.r + Player.r;
                if (Player.alive && M.Dist2(e.x, e.y, Player.x, Player.y) < rr * rr)
                {
                    Player.Damage(8, e.chargeDir);
                    e.state = "recover"; e.st = 0;
                }
                if (e.st >= 0.17f) { e.state = "recover"; e.st = 0; }
            }
            else
            {
                if (e.st >= 0.45f) { e.state = "chase"; e.atkCd = 1.1f; }
            }
        }

        // ---------------- archer ----------------
        static void UpdateArcher(Enemy e, float dt, float d, float toP)
        {
            e.facing = toP;
            if (e.state == "aim")
            {
                if (e.st >= 0.42f && !e.locked)
                {
                    e.locked = true;
                    e.aimX = Player.x; e.aimY = Player.y;
                }
                if (e.st >= 0.58f)
                {
                    float a = M.AngTo(e.x, e.y, e.aimX, e.aimY);
                    Projectiles.EnemyShot(e.x + Mathf.Cos(a) * 14, e.y + Mathf.Sin(a) * 14, a, 470, 10, ShotKind.Arrow);
                    SFX.Arrow();
                    e.state = "kite"; e.st = 0; e.locked = false;
                    e.atkCd = 2.2f;
                    e.strafeDir = Random.value < 0.5f ? 1 : -1;
                }
                return;
            }
            if (d < 260) Seek(e, e.x - Mathf.Cos(toP) * 100, e.y - Mathf.Sin(toP) * 100, dt, d < 140 ? 1.5f : 1.1f);
            else if (d > 430) Seek(e, Player.x, Player.y, dt);
            else
            {
                float sa = toP + Mathf.PI / 2 * e.strafeDir;
                e.x += Mathf.Cos(sa) * e.speed * 0.7f * dt;
                e.y += Mathf.Sin(sa) * e.speed * 0.7f * dt;
                if (Random.value < dt * 0.5f) e.strafeDir *= -1;
            }
            e.facing = toP;
            if (e.atkCd <= 0 && d < 520) { e.state = "aim"; e.st = 0; }
        }

        // ---------------- brute ----------------
        static void UpdateBrute(Enemy e, float dt, float d, float toP)
        {
            if (e.state == "windup")
            {
                e.facing += M.AngDiff(e.facing, toP) * Mathf.Min(1, dt * 2.4f);
                if (Random.value < dt * 18)
                    FX.Particle(e.x - Mathf.Cos(e.facing) * e.r, e.y, 0.1f, M.Rand(-50, 50), M.Rand(-40, 40), M.Rand(0.3f, 1f), 0.4f, 3, M.Hex("#8a6a4a"), false);
                if (e.st >= 0.68f)
                {
                    e.state = "charge"; e.st = 0;
                    e.chargeDir = e.facing;
                    SFX.ChargeUp();
                }
                return;
            }
            if (e.state == "charge")
            {
                e.x += Mathf.Cos(e.chargeDir) * 640 * dt;
                e.y += Mathf.Sin(e.chargeDir) * 640 * dt;
                if (Random.value < dt * 40)
                    FX.Particle(e.x - Mathf.Cos(e.chargeDir) * e.r, e.y, 0.1f, M.Rand(-60, 60), M.Rand(-60, 60), M.Rand(0.4f, 1.2f), 0.35f, 3.5f, M.Hex("#7a5a3a"), false);
                float rr = e.r + Player.r;
                if (Player.alive && M.Dist2(e.x, e.y, Player.x, Player.y) < rr * rr)
                    if (Player.Damage(22, e.chargeDir)) { e.state = "recover"; e.st = 0; e.atkCd = 2.6f; }
                // wall slam = stun (the punish window)
                if (World.ClampInside(ref e.x, ref e.y, e.r + 2))
                {
                    e.stun = 1.5f;
                    e.state = "chase"; e.atkCd = 2.6f;
                    SFX.Slam();
                    FX.Shake(0.45f);
                    FX.Hitstop(0.04f);
                    FX.Burst(e.x, e.y, M.Hex("#c9a06a"), 18, 380, 4, 0.4f);
                    FX.Ring(e.x, e.y, 90, M.Hex("#c9a06a"), 0.4f, 5);
                    FX.Text(e.x, e.y - e.r - 12, "STUNNED!", M.Hex("#ffe27a"), 15, ViewHeight(e) + 0.5f);
                }
                if (e.st >= 0.95f) { e.state = "recover"; e.st = 0; e.atkCd = 2.6f; }
                return;
            }
            if (e.state == "recover")
            {
                if (e.st >= 0.55f) e.state = "chase";
                return;
            }
            Seek(e, Player.x, Player.y, dt);
            if (d < 340 && e.atkCd <= 0) { e.state = "windup"; e.st = 0; }
            if (e.touchCd <= 0 && d < e.r + Player.r + 2)
                if (Player.Damage(8, toP)) e.touchCd = 0.9f;
        }

        // ---------------- warden ----------------
        static void UpdateWarden(Enemy e, float dt, float d, float toP)
        {
            float turnRate = e.state == "bash" ? 0 : 2.3f;
            e.facing += M.Clamp(M.AngDiff(e.facing, toP), -turnRate * dt, turnRate * dt);

            if (e.state == "windup")
            {
                if (e.st >= 0.42f)
                {
                    e.state = "bash"; e.st = 0;
                    e.chargeDir = e.facing;
                }
                return;
            }
            if (e.state == "bash")
            {
                e.x += Mathf.Cos(e.chargeDir) * 430 * dt;
                e.y += Mathf.Sin(e.chargeDir) * 430 * dt;
                float rr = e.r + Player.r + 6;
                if (Player.alive && M.Dist2(e.x, e.y, Player.x, Player.y) < rr * rr)
                    if (Player.Damage(14, e.chargeDir)) { e.state = "chase"; e.atkCd = 1.9f; e.st = 0; }
                if (e.st >= 0.18f) { e.state = "chase"; e.atkCd = 1.9f; }
                return;
            }
            // walk without letting Seek turn the shield (facing is turn-rate limited above)
            float keep = e.facing;
            Seek(e, Player.x, Player.y, dt, 1);
            e.facing = keep;
            if (d < 76 && e.atkCd <= 0 && Mathf.Abs(M.AngDiff(e.facing, toP)) < 0.7f)
            {
                e.state = "windup"; e.st = 0;
            }
        }

        // ---------------- cultist ----------------
        static void UpdateCultist(Enemy e, float dt, float d, float toP)
        {
            e.facing = toP;
            e.summonCd -= dt;
            e.boltCd -= dt;

            if (e.state == "channel")
            {
                if (Random.value < dt * 20)
                {
                    float a = M.Rand(0, M.TAU);
                    FX.Particle(e.x + Mathf.Cos(a) * 30, e.y + Mathf.Sin(a) * 30, 0.3f, -Mathf.Cos(a) * 60, -Mathf.Sin(a) * 60, 1.2f, 0.4f, 2.5f, M.Hex("#c98aff"));
                }
                if (e.st >= 1.25f)
                {
                    e.state = "drift"; e.summonCd = 6.5f;
                    for (int i = 0; i < 2; i++)
                    {
                        float a = M.Rand(0, M.TAU);
                        Waves.QueueSpawn(EType.Imp, e.x + Mathf.Cos(a) * 60, e.y + Mathf.Sin(a) * 60, false, 0);
                    }
                    FX.Ring(e.x, e.y, 70, M.Hex("#c98aff"), 0.4f, 4);
                }
            }

            // emergency teleport
            if (d < 190 && e.state != "tele")
            {
                e.state = "tele"; e.st = 0;
                SFX.Teleport();
                FX.Burst(e.x, e.y, M.Hex("#c98aff"), 14, 300, 4);
                FX.Ring(e.x, e.y, 50, M.Hex("#c98aff"), 0.3f, 4);
                for (int tries = 0; tries < 12; tries++)
                {
                    float a = M.Rand(0, M.TAU), rr = M.Rand(0.3f, 0.72f) * M.ARENA_R;
                    float nx = Mathf.Cos(a) * rr, ny = Mathf.Sin(a) * rr;
                    if (M.Dist2(nx, ny, Player.x, Player.y) > 400 * 400 || tries == 11)
                    {
                        e.aimX = nx; e.aimY = ny;
                        break;
                    }
                }
                return;
            }
            if (e.state == "tele")
            {
                if (e.st >= 0.32f)
                {
                    e.x = e.aimX; e.y = e.aimY;
                    e.kx = e.ky = 0;
                    e.state = "drift";
                    SFX.Teleport();
                    FX.Burst(e.x, e.y, M.Hex("#c98aff"), 14, 300, 4);
                    FX.Ring(e.x, e.y, 50, M.Hex("#c98aff"), 0.3f, 4);
                    FX.LightPop(M.W(e.x, e.y, 1.2f), M.Hex("#c98aff"), 8f, 5f, 0.3f);
                }
                return;
            }

            if (d < 330) Seek(e, e.x - Mathf.Cos(toP) * 100, e.y - Mathf.Sin(toP) * 100, dt, 1.15f);
            else if (d > 480) Seek(e, Player.x, Player.y, dt, 0.9f);
            e.facing = toP;

            if (e.summonCd <= 0 && Game.Enemies.Count < 11)
            {
                e.state = "channel"; e.st = 0;
                SFX.Summon();
                return;
            }
            if (e.boltCd <= 0 && d < 560)
            {
                e.boltCd = 3.2f;
                Projectiles.EnemyShot(e.x + Mathf.Cos(toP) * 16, e.y + Mathf.Sin(toP) * 16, toP + M.Rand(-0.06f, 0.06f), 330, 12, ShotKind.Bolt);
                FX.Sparks(e.x, e.y, toP, M.Hex("#c98aff"), 5, 200, 1.3f);
                e.castFlash = 0.45f;
            }
        }

        // ---------------- boss: The Hollow King ----------------
        static void UpdateBoss(Enemy e, float dt, float d, float toP)
        {
            float hpf = e.hp / e.maxHp;
            if (e.phase == 1 && hpf < 0.62f) BossPhaseUp(e, 2);
            else if (e.phase == 2 && hpf < 0.32f) BossPhaseUp(e, 3);

            e.cdCleave -= dt; e.cdCharge -= dt; e.cdRing -= dt; e.cdSummon -= dt; e.cdStorm -= dt;
            float spd = e.phase == 3 ? 1.35f : (e.phase == 2 ? 1.15f : 1f);

            switch (e.state)
            {
                case "roar":
                    if (e.st > 0.9f) e.state = "pursue";
                    return;

                case "pursue":
                    Seek(e, Player.x, Player.y, dt, spd);
                    e.facing = toP;
                    if (d < 110 && e.cdCleave <= 0) { e.state = "cleave_wind"; e.st = 0; e.chargeDir = toP; }
                    else if (e.cdCharge <= 0 && d > 180) { e.state = "charge_wind"; e.st = 0; }
                    else if (e.cdRing <= 0) { e.state = "ring_wind"; e.st = 0; }
                    else if (e.phase >= 2 && e.cdSummon <= 0) { e.state = "summon"; e.st = 0; SFX.Summon(); }
                    else if (e.phase >= 3 && e.cdStorm <= 0)
                    {
                        e.cdStorm = 6.5f;
                        for (int i = 0; i < 5; i++)
                        {
                            float a = M.Rand(0, M.TAU), rr = M.Rand(0, 170);
                            hazards.Add(new Hazard
                            {
                                x = Player.x + Mathf.Cos(a) * rr, y = Player.y + Mathf.Sin(a) * rr,
                                r = 74, t = 0, delay = 0.85f + i * 0.14f, dmg = 16,
                            });
                        }
                    }
                    if (e.touchCd <= 0 && d < e.r + Player.r + 2)
                        if (Player.Damage(10, toP)) e.touchCd = 0.9f;
                    return;

                case "cleave_wind":
                    e.facing += M.AngDiff(e.facing, toP) * Mathf.Min(1, dt * 3);
                    if (e.st >= 0.5f)
                    {
                        e.state = "pursue"; e.cdCleave = e.phase == 3 ? 1.6f : 2.4f;
                        SFX.Slam();
                        FX.Shake(0.35f);
                        const float arcR = 128;
                        FX.Ring(e.x + Mathf.Cos(e.facing) * 40, e.y + Mathf.Sin(e.facing) * 40, 80, M.Hex("#b44fff"), 0.3f, 6);
                        FX.Sparks(e.x + Mathf.Cos(e.facing) * 70, e.y + Mathf.Sin(e.facing) * 70, e.facing, M.Hex("#d98aff"), 16, 420, 0.4f);
                        FX.LightPop(M.W(e.x + Mathf.Cos(e.facing) * 60, e.y + Mathf.Sin(e.facing) * 60, 1f), M.Hex("#b44fff"), 10f, 6f, 0.3f);
                        if (Player.alive && d < arcR + Player.r && Mathf.Abs(M.AngDiff(e.facing, toP)) < 1.5f)
                            Player.Damage(24, toP);
                    }
                    return;

                case "charge_wind":
                    e.facing += M.AngDiff(e.facing, toP) * Mathf.Min(1, dt * 2.6f);
                    if (Random.value < dt * 20)
                        FX.Particle(e.x - Mathf.Cos(e.facing) * e.r, e.y, 0.2f, M.Rand(-60, 60), M.Rand(-60, 60), M.Rand(0.3f, 1f), 0.4f, 3.5f, M.Hex("#6a4fa0"));
                    if (e.st >= 0.62f)
                    {
                        e.state = "charge"; e.st = 0;
                        e.chargeDir = e.facing;
                        SFX.ChargeUp();
                    }
                    return;

                case "charge":
                    e.x += Mathf.Cos(e.chargeDir) * 700 * dt;
                    e.y += Mathf.Sin(e.chargeDir) * 700 * dt;
                    if (Random.value < dt * 30) FX.Wisp(e.x - Mathf.Cos(e.chargeDir) * e.r, e.y, M.Hex("#b44fff"), 1f);
                    float cr = e.r + Player.r;
                    if (Player.alive && M.Dist2(e.x, e.y, Player.x, Player.y) < cr * cr)
                        if (Player.Damage(24, e.chargeDir)) { e.state = "pursue"; e.cdCharge = 5; e.st = 0; }
                    if (World.ClampInside(ref e.x, ref e.y, e.r + 2))
                    {
                        e.stun = 1.3f;
                        e.state = "pursue"; e.cdCharge = 5;
                        SFX.Slam();
                        FX.Shake(0.6f);
                        FX.Burst(e.x, e.y, M.Hex("#b44fff"), 24, 440, 5, 0.6f);
                        FX.Ring(e.x, e.y, 110, M.Hex("#b44fff"), 0.45f, 6);
                        FX.Text(e.x, e.y - e.r - 14, "STUNNED!", M.Hex("#ffe27a"), 17, ViewHeight(e) + 0.5f);
                    }
                    if (e.st >= 1.0f) { e.state = "pursue"; e.cdCharge = 5; }
                    return;

                case "ring_wind":
                    if (e.st >= 0.45f)
                    {
                        e.state = "pursue";
                        e.cdRing = e.phase >= 2 ? 4.5f : 6;
                        SFX.Wave();
                        FX.Ring(e.x, e.y, 70, M.Hex("#ff9a5a"), 0.3f, 5);
                        FX.LightPop(M.W(e.x, e.y, 1.5f), M.Hex("#ff9a5a"), 10f, 8f, 0.4f);
                        int n = e.phase >= 2 ? 16 : 11;
                        float off = M.Rand(0, M.TAU);
                        for (int i = 0; i < n; i++)
                        {
                            float a = off + (i / (float)n) * M.TAU;
                            Projectiles.EnemyShot(e.x + Mathf.Cos(a) * e.r, e.y + Mathf.Sin(a) * e.r, a, 290, 10, ShotKind.Shard);
                        }
                        if (e.phase == 3)
                            for (int i = 0; i < n; i++)
                            {
                                float a = off + ((i + 0.5f) / n) * M.TAU;
                                Projectiles.EnemyShot(e.x + Mathf.Cos(a) * e.r, e.y + Mathf.Sin(a) * e.r, a, 210, 10, ShotKind.Shard);
                            }
                    }
                    return;

                case "summon":
                    if (Random.value < dt * 16) FX.Wisp(e.x + M.Rand(-30, 30), e.y + M.Rand(-30, 30), M.Hex("#c98aff"), 1.5f);
                    if (e.st >= 0.85f)
                    {
                        e.state = "pursue"; e.cdSummon = 11;
                        for (int i = 0; i < 3; i++)
                        {
                            float a = (i / 3f) * M.TAU + M.Rand(0, 1);
                            Waves.QueueSpawn(EType.Imp, e.x + Mathf.Cos(a) * 90, e.y + Mathf.Sin(a) * 90, false, i * 0.15f);
                        }
                        FX.Ring(e.x, e.y, 100, M.Hex("#c98aff"), 0.5f, 5);
                    }
                    return;
            }
        }

        static void BossPhaseUp(Enemy e, int phase)
        {
            e.phase = phase;
            e.state = "roar"; e.st = 0;
            e.frozen = 0; e.stun = 0;
            SFX.BossRoar();
            FX.Shake(0.8f);
            FX.Hitstop(0.12f);
            FX.ScreenFlash(0.25f, M.Hex("#b44fff"));
            FX.Ring(e.x, e.y, 260, M.Hex("#b44fff"), 0.7f, 8);
            FX.Burst(e.x, e.y, M.Hex("#b44fff"), 30, 480, 5, 1.5f);
            FX.LightPop(M.W(e.x, e.y, 2f), phase == 3 ? M.Hex("#ff3a5a") : M.Hex("#b44fff"), 20f, 14f, 0.8f);
            UI.Banner(phase == 2 ? "THE KING STIRS" : "THE KING RAGES", M.Hex("#c98aff"));
        }

        // ======================================================================
        #region View
        static readonly MaterialPropertyBlock mpb = new MaterialPropertyBlock();

        class Corpse { public CharacterView view; public float t; public bool boss; }
        static readonly List<Corpse> corpses = new List<Corpse>();

        public static float ViewHeight(Enemy e) => D(e.type).height * (e.elite ? 1.25f : 1f) * Tuning.VS;

        static void CreateView(Enemy e, Def def)
        {
            var v = CharacterView.Create(def.model, def.height, Game.I.EntityRoot);
            e.view = v;
            v.transform.localScale = Vector3.one * (e.elite ? 1.25f : 1f) * Tuning.VS;
            v.transform.SetPositionAndRotation(M.W(e.x, e.y), M.Yaw(e.facing));
            switch (e.type)
            {
                case EType.Archer:
                    v.Attach("bow", v.LeftHand, 1.25f, new Vector3(0, 1, 0.1f), new Vector3(0, 0, 1), 0.5f, new Vector3(0, 0.06f, 0.03f));
                    break;
                case EType.Warden:
                    v.Attach("shield", v.LeftHand, 1.15f, new Vector3(0, 1, 0), new Vector3(0, 0, -1), 0.5f, new Vector3(0, 0.05f, -0.12f));
                    break;
                case EType.Boss:
                    v.Attach("greatsword", v.RightHand, 2.3f, Tuning.SwordDir, Tuning.SwordUp, 0.1f, Tuning.SwordOffset);
                    break;
                case EType.Cultist:
                    if (v.RightHand != null)
                    {
                        var orb = new GameObject("Orb");
                        orb.transform.SetParent(v.RightHand, false);
                        orb.transform.localPosition = new Vector3(0, 0.12f, 0.05f);
                        var ls = v.RightHand.lossyScale;
                        orb.transform.localScale = new Vector3(0.22f / ls.x, 0.22f / ls.y, 0.22f / ls.z);
                        orb.AddComponent<MeshFilter>().sharedMesh = Lib.Sphere;
                        var mr = orb.AddComponent<MeshRenderer>();
                        mr.sharedMaterial = Lib.AdditiveMat(M.Hex("#d98cff"), Lib.White, 2.5f);
                        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        var l = orb.AddComponent<Light>();
                        l.type = LightType.Point; l.range = 3.5f; l.intensity = 2.5f; l.color = M.Hex("#c98aff");
                        e.orbLight = l;
                    }
                    break;
            }
            if (e.boss)
            {
                var lgo = new GameObject("BossAura");
                lgo.transform.SetParent(v.transform, false);
                lgo.transform.localPosition = new Vector3(0, 2.2f, 0);
                var l = lgo.AddComponent<Light>();
                l.type = LightType.Point; l.range = 9f; l.intensity = 6f; l.color = M.Hex("#b44fff");
                e.orbLight = l;
            }
        }

        // paused / death screens: keep views and corpses animating without running AI
        public static void TickCorpsesOnly(float dt) => UpdateViews(dt, false);

        static void UpdateViews(float dt, bool live = true)
        {
            foreach (var e in Game.Enemies)
            {
                var v = e.view;
                if (v == null) continue;
                // AI moves x/y directly: measure the velocity so the run clip matches the motion
                if (float.IsNaN(e.viewX)) { e.viewX = e.x; e.viewY = e.y; }
                if (live && dt > 0f)
                {
                    float k = 1f - Mathf.Exp(-12f * dt);
                    e.moveVx = Mathf.Lerp(e.moveVx, (e.x - e.viewX) / dt, k);
                    e.moveVy = Mathf.Lerp(e.moveVy, (e.y - e.viewY) / dt, k);
                }
                e.viewX = e.x; e.viewY = e.y;
                var tr = v.transform;
                tr.position = M.W(e.x, e.y);
                float turn = e.type == EType.Warden ? 30f : 14f;
                tr.rotation = Quaternion.Slerp(tr.rotation, M.Yaw(e.facing), 1f - Mathf.Exp(-turn * dt));

                // spawn grow-in
                float baseScale = (e.elite ? 1.25f : 1f) * Tuning.VS;
                float grow = e.spawnT > 0 ? Mathf.Clamp01(1f - e.spawnT / 0.3f) : 1f;
                tr.localScale = Vector3.one * baseScale * Mathf.Max(0.05f, M.EaseOutQuad(grow));

                PickAnim(e, v);

                // overlays
                Color flash = Color.clear, rim = e.glow * 0.45f;
                if (e.elite) rim = M.Hex("#ffd76a") * (0.7f + 0.3f * Mathf.Sin(Time.unscaledTime * 4f));
                if (e.affix != Affix.None) rim = AffixColor(e.affix) * (0.9f + 0.4f * Mathf.Sin(Time.unscaledTime * 5f));
                if (e.ward > 0) { rim = AffixColor(Affix.Warded) * 2.2f; flash += AffixColor(Affix.Warded) * 0.12f; }
                if (e.burning) rim = M.Hex("#ff8a3a") * 1.5f;
                if (e.boss) rim = (e.phase == 3 ? M.Hex("#ff3a5a") : M.Hex("#b44fff")) * (0.8f + 0.3f * Mathf.Sin(Time.unscaledTime * 3f));
                if (e.stun > 0) rim = M.Hex("#ffe27a") * 1.2f;
                if (e.frozen > 0)
                {
                    rim = M.Hex("#bfeaff") * 2.2f;
                    flash = M.Hex("#7ccfff") * 0.35f;
                }
                if (e.blockFlash > 0) flash += M.Hex("#ffd76a") * e.blockFlash * 2f;
                if (e.type == EType.Warden && e.state == "windup") flash += Color.white * (0.3f + 0.3f * Mathf.Sin(e.st * 40f));
                if (e.flash > 0) flash += Color.white * e.flash * 10f;
                if (e.type == EType.Cultist && e.state == "tele") flash += M.Hex("#c98aff") * (e.st / 0.32f) * 3f;
                v.FlashAdd = flash;
                v.RimColor = rim;

                // cultist dissolve during teleport
                if (e.type == EType.Cultist && e.state == "tele")
                    tr.localScale = new Vector3(1f - e.st / 0.32f * 0.8f, 1f + e.st / 0.32f * 0.5f, 1f - e.st / 0.32f * 0.8f) * baseScale;

                if (e.orbLight != null)
                {
                    float target = e.boss ? (e.phase == 3 ? 9f : 6f) : (e.state == "channel" ? 7f : (e.castFlash > 0 ? 6f : 2.5f));
                    e.orbLight.intensity = M.Damp(e.orbLight.intensity, target, 8f, dt);
                    if (e.boss) e.orbLight.color = e.phase == 3 ? M.Hex("#ff3a5a") : M.Hex("#b44fff");
                }

                // frozen/stunned enemies hold their pose
                float adt = e.frozen > 0 ? 0f : (e.stun > 0 && e.type != EType.Brute ? dt * 0.25f : dt);
                v.Evaluate(adt);
            }

            // corpses play their death clip, then sink into the floor
            for (int i = corpses.Count - 1; i >= 0; i--)
            {
                var c = corpses[i];
                c.t += dt;
                float hold = c.boss ? 3.2f : 1.3f;
                if (c.t > hold)
                {
                    float f = (c.t - hold) / 0.9f;
                    c.view.transform.position += Vector3.down * dt * (c.boss ? 1.6f : 1.1f);
                    c.view.RimColor = Color.Lerp(c.view.RimColor, Color.clear, f);
                    if (f >= 1f) { Object.Destroy(c.view.gameObject); corpses.RemoveAt(i); continue; }
                }
                else c.view.RimColor = Color.Lerp(c.view.RimColor, Color.clear, dt * 3f);
                c.view.FlashAdd = Color.Lerp(c.view.FlashAdd, Color.clear, dt * 8f);
                c.view.Evaluate(dt);
            }
        }

        static void PickAnim(Enemy e, CharacterView v)
        {
            if (e.spawnT > 0) { v.Play("idle", 0f); return; }
            string s = e.state;
            // flinch on hit while moving around (attacks are never interrupted visually)
            bool neutral = s == "chase" || s == "kite" || s == "drift" || s == "recover";
            if (e.hitReact > 0 && neutral && e.stun <= 0 && v.Has("hit"))
            {
                v.Play("hit", 0.04f, 1.8f, false, 0.08f);
                return;
            }
            switch (e.type)
            {
                case EType.Imp:
                    if (s == "windup") v.Play("attack", 0.06f, 1.4f, false, 0f);
                    else if (s == "lunge") v.Play("attack", 0.06f, 2.2f);
                    else if (s == "recover") v.Play("idle", 0.15f);
                    else Move(e, v, e.speed / 168f * 1.1f, 0.12f);
                    break;
                case EType.Archer:
                    if (s == "aim")
                        v.Play("shoot", 0.08f, v.ClipLength("shoot") * 0.6f / 0.58f, false, 0f);
                    else Move(e, v, 1.1f, 0.15f, "strafe");
                    break;
                case EType.Brute:
                    if (e.stun > 0) v.Play("stun", 0.1f);
                    else if (s == "windup") v.Play("windup", 0.1f, v.ClipLength("windup") * 0.7f / 0.68f, false, 0f);
                    else if (s == "charge") v.Play("charge", 0.08f, 1.6f);
                    else if (s == "recover") v.Play("idle", 0.15f);
                    else Move(e, v, 1.1f, 0.15f);
                    break;
                case EType.Warden:
                    if (s == "windup") v.Play("bash", 0.06f, 1.0f, false, 0f);
                    else if (s == "bash") v.Play("bash", 0.06f, 1.8f);
                    else if (e.blockFlash > 0) v.Play("block", 0.05f, 1.5f);
                    else Move(e, v, 1.0f, 0.15f);
                    break;
                case EType.Cultist:
                    if (s == "channel") v.Play("channel", 0.12f, 1f);
                    else if (e.castFlash > 0) v.Play("cast", 0.06f, 2f, false, 0.15f);
                    else if (s == "tele") v.Play("idle", 0.1f);
                    else Move(e, v, 1f, 0.15f);
                    break;
                case EType.Boss:
                    if (e.stun > 0) v.Play("hit", 0.1f, 0.6f);
                    else if (s == "roar") v.Play("roar", 0.1f, v.ClipLength("roar") / 1.1f, false, 0f);
                    else if (s == "cleave_wind") v.Play("cleave", 0.08f, v.ClipLength("cleave") * 0.55f / 0.5f, false, 0.05f);
                    else if (s == "charge_wind") v.Play("roar", 0.1f, 1.4f, false, 0.1f);
                    else if (s == "charge") v.Play("charge", 0.08f, 1.8f);
                    else if (s == "ring_wind") v.Play("slam", 0.08f, v.ClipLength("slam") * 0.6f / 0.45f, false, 0.05f);
                    else if (s == "summon") v.Play("summon", 0.1f, 1.4f, false, 0f);
                    else Move(e, v, 0.9f + (e.phase - 1) * 0.2f, 0.15f);
                    break;
            }
        }

        // locomotion: idle when (nearly) still, otherwise the run clip scaled by the measured speed
        // relative to the type's top speed, with legs pointed along the motion
        static void Move(Enemy e, CharacterView v, float playback, float fade, string strafe = null)
        {
            float spd = Mathf.Sqrt(e.moveVx * e.moveVx + e.moveVy * e.moveVy);
            if (spd < Tuning.IdleBelowSpeed) { v.Play("idle", 0.2f); return; }
            float rel = Mathf.Clamp(spd / Mathf.Max(1f, e.speed), 0.45f, 1.4f);
            v.Locomote(Mathf.Atan2(e.moveVy, e.moveVx), playback * rel, "run", strafe, fade);
        }

        static void MakeCorpse(Enemy e)
        {
            var v = e.view;
            if (v == null) return;
            e.view = null;
            v.transform.localScale = Vector3.one * (e.elite ? 1.25f : 1f) * Tuning.VS;
            v.Play("death", 0.06f, e.boss ? 0.7f : 1.2f, true);
            v.FlashAdd = Color.white * 2f;
            v.RimColor = e.glow * 2f;
            if (e.orbLight != null) e.orbLight.enabled = false;
            corpses.Add(new Corpse { view = v, t = 0, boss = e.boss });
        }

        // immediate-mode telegraphs (ported from the canvas draw code)
        public static void Draw()
        {
            foreach (var h in hazards)
            {
                float f = M.Clamp(h.t / h.delay, 0, 1);
                float a = 0.3f + 0.25f * Mathf.Sin(h.t * 26);
                var hc = h.blast ? AffixColor(Affix.Volatile) : M.Hex("#d98aff");
                hc.a = a * 2.4f;
                Gfx.Disc(h.x, h.y, h.r, hc, 0.14f * f / Mathf.Max(a, 0.01f), 3, 1f, fillR: f);
            }

            foreach (var e in Game.Enemies)
            {
                if (e.dead) continue;
                if (e.spawnT > 0) continue;
                // soft ground ring in the enemy's signature colour keeps silhouettes readable
                { var gc = e.glow; gc.a = 0.55f; Gfx.Disc(e.x, e.y, e.r + 5, gc, 0.07f, 2f, 1f, glow: 0.5f); }
                if (e.elite) Gfx.Disc(e.x, e.y, e.r + 10, M.Hex("#ffd76a", 1.2f), 0.06f, 2.5f);
                if (e.boss) Gfx.Disc(e.x, e.y, e.r + 22 + Mathf.Sin(Time.unscaledTime * 3f) * 4, e.phase == 3 ? M.Hex("#ff3c5a", 0.9f) : M.Hex("#b44fff", 0.9f), 0.12f, 3f, glow: 0.4f);
                if (e.frozen > 0) Gfx.Disc(e.x, e.y, e.r + 12, M.Hex("#bfeaff", 1.4f), 0.2f, 3f);

                switch (e.type)
                {
                    case EType.Archer:
                        if (e.state == "aim")
                        {
                            float f = e.st / 0.58f;
                            float tx = e.locked ? e.aimX : Player.x, ty = e.locked ? e.aimY : Player.y;
                            var c = e.locked ? M.Hex("#ff5a3a") : M.Hex("#c9e07a");
                            c.a = (0.25f + f * 0.4f) * 2.5f;
                            Gfx.GroundLine(e.x, e.y, tx, ty, e.locked ? 7f : 4.5f, c, true);
                        }
                        break;
                    case EType.Brute:
                        if (e.state == "windup")
                        {
                            float f = e.st / 0.68f;
                            var c = M.Hex("#ff7a3a"); c.a = (0.2f + f * 0.25f) * 1.8f;
                            Gfx.GroundLine(e.x, e.y, e.x + Mathf.Cos(e.facing) * 420 * f, e.y + Mathf.Sin(e.facing) * 420 * f, e.r * 1.4f, c);
                        }
                        break;
                    case EType.Cultist:
                        if (e.state == "channel")
                        {
                            float f = e.st / 1.25f;
                            Gfx.Disc(e.x, e.y, 34 + Mathf.Sin(e.st * 10) * 4, M.Hex("#c98aff", 1.2f), 0.05f, 2.5f);
                            Gfx.Disc(e.x, e.y, Mathf.Max(1f, 46 * f), M.Hex("#c98aff", 0.7f), 0f, 2.5f, spin: e.st * 4f);
                        }
                        break;
                    case EType.Boss:
                        if (e.state == "charge_wind")
                        {
                            float f = e.st / 0.62f;
                            var c = M.Hex("#b44fff"); c.a = (0.18f + f * 0.25f) * 1.8f;
                            Gfx.GroundLine(e.x, e.y, e.x + Mathf.Cos(e.facing) * 500 * f, e.y + Mathf.Sin(e.facing) * 500 * f, e.r * 1.6f, c);
                        }
                        if (e.state == "cleave_wind")
                        {
                            float f = e.st / 0.5f;
                            Gfx.Disc(e.x, e.y, 128, M.Hex("#b44fff", 1.6f), (0.25f + f * 0.3f) * 0.6f, 4f, 1f, fillR: Mathf.Max(0.05f, f), arcHalf: 1.5f, dirAng: e.facing);
                        }
                        if (e.state == "ring_wind")
                        {
                            float f = e.st / 0.45f;
                            Gfx.Disc(e.x, e.y, 70 * f + 10, M.Hex("#ff9a5a", 1.4f), 0.1f, 4f);
                        }
                        break;
                }
            }
        }
        #endregion
    }
}
