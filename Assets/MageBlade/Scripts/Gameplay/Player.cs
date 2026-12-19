// ============================================================
// Player.cs — the battle mage: movement, dash, melee combo,
// mana economy, spellcasting. Logic is a direct port of
// player.js; the 3D presentation lives in the View region.
// ============================================================
using System.Collections.Generic;
using UnityEngine;

namespace MageBlade
{
    public class Mods
    {
        public float meleeDmg = 1, spellDmg = 1, manaGain = 8, speed = 1;
        public int maxDash = 2;
        public float dashCd = 1.15f;
        public bool bladeEcho, staticEdge, shatter, frostDash, igniteDash, overflow,
                    bloodRitual, twinWave, novaPlus, stormPlus, frenzyOn, siphon, soulShards;
        // expansion boons
        public float dmgTaken = 1f;
        public bool phantom, echoNova, gale, vampSpell, thunderstep, orbit, glacial, overcharge;
        // legendary duos
        public bool tempest, absZero, phoenix, bladestorm;
    }

    public class Swing
    {
        public int step; public bool heavy; public float ang; public int side; public float t, dur; public bool didHit;
    }

    public static class Player
    {
        public static float x, y, vx, vy, r = 15f;
        public static bool alive = true;
        public static float hp = 100, maxHp = 100, mana = 30, maxMana = 100, shield;
        public static float aim, facing;

        public static int dashCharges = 2;
        public static float dashRegen;
        public static bool dashing;
        public static float dashT;
        public const float DASH_DUR = 0.17f, DASH_SPEED = 950f;
        public static float dashDir, ghostTimer;
        static readonly HashSet<int> dashHitSet = new HashSet<int>();

        public static Swing swing;
        public static int combo;
        public static float comboTimer, bufAtk, bufDash;
        public static float iframes, hurtFlash, manaFlash;
        public static float cdWave, cdNova, cdStorm;
        public static int frenzy;
        public static float frenzyT, stepT;
        public static Mods mods = new Mods();

        public static void Reset()
        {
            x = 0; y = 120; vx = 0; vy = 0;
            alive = true;
            maxHp = 100; hp = 100;
            maxMana = 100; mana = 30;
            shield = 0;
            dashCharges = 2; dashRegen = 0;
            dashing = false; swing = null;
            combo = 0; comboTimer = 0;
            bufAtk = 0; bufDash = 0;
            iframes = 0; hurtFlash = 0; manaFlash = 0;
            cdWave = cdNova = cdStorm = 0;
            frenzy = 0; frenzyT = 0;
            mods = new Mods();
            orbitHit.Clear(); orbitAng = 0;
            castT = 0; deathT = 0;
            ViewReset();
        }

        public static float FrenzyDmg => 1 + frenzy * 0.08f;
        public static float FrenzySpd => 1 + frenzy * 0.05f;

        // --- resources ---------------------------------------------------------

        public static void GainMana(float n)
        {
            float before = mana;
            mana = Mathf.Min(maxMana, mana + n);
            float spill = n - (mana - before);
            if (spill > 0 && mods.overflow) shield = Mathf.Min(40, shield + spill * 0.5f);
        }

        public static void Heal(float n) => hp = Mathf.Min(maxHp, hp + n);

        // pay for a spell; supports Blood Ritual (pay missing mana with HP)
        public static bool SpendMana(float cost)
        {
            if (mana >= cost) { mana -= cost; return true; }
            if (mods.bloodRitual)
            {
                float missing = cost - mana;
                int hpCost = Mathf.CeilToInt(missing * 0.6f);
                if (hp > hpCost + 1)
                {
                    mana = 0;
                    hp -= hpCost;
                    hurtFlash = Mathf.Max(hurtFlash, 0.12f);
                    FX.Text(x, y - 26, "-" + hpCost + " hp", M.Hex("#ff6a7a"), 14);
                    FX.Burst(x, y, M.Hex("#c33a55"), 6, 180, 3);
                    return true;
                }
            }
            manaFlash = 0.35f;
            SFX.Fizzle();
            return false;
        }

        // =======================================================================

        public static void Update(float dt)
        {
            if (!alive) { UpdateDeadView(dt); return; }
            aim = Mathf.Atan2(GameInput.MouseWY - y, GameInput.MouseWX - x);
            facing += M.AngDiff(facing, aim) * Mathf.Min(1, dt * 18);

            iframes = Mathf.Max(0, iframes - dt);
            hurtFlash = Mathf.Max(0, hurtFlash - dt);
            manaFlash = Mathf.Max(0, manaFlash - dt);
            comboTimer = Mathf.Max(0, comboTimer - dt);
            if (comboTimer <= 0) combo = 0;
            cdWave = Mathf.Max(0, cdWave - dt);
            cdNova = Mathf.Max(0, cdNova - dt);
            cdStorm = Mathf.Max(0, cdStorm - dt);
            if (frenzyT > 0) { frenzyT -= dt; if (frenzyT <= 0) frenzy = 0; }

            // dash recharge (one charge at a time)
            if (dashCharges < mods.maxDash)
            {
                dashRegen -= dt;
                if (dashRegen <= 0)
                {
                    dashCharges++;
                    if (dashCharges < mods.maxDash) dashRegen = mods.dashCd;
                }
            }

            // input buffers
            if (GameInput.LmbJust) bufAtk = 0.16f;
            if (GameInput.DashJust) bufDash = 0.16f;
            bufAtk = Mathf.Max(0, bufAtk - dt);
            bufDash = Mathf.Max(0, bufDash - dt);

            // --- dash ---
            if (bufDash > 0 && !dashing && dashCharges > 0)
            {
                StartDash();
                bufDash = 0;
            }

            if (dashing)
            {
                dashT += dt;
                vx = Mathf.Cos(dashDir) * DASH_SPEED;
                vy = Mathf.Sin(dashDir) * DASH_SPEED;
                ghostTimer -= dt;
                if (ghostTimer <= 0)
                {
                    ghostTimer = 0.022f;
                    if (view != null) FX.Ghost(view.MainSkin, M.Hex("#7ad4ff"));
                    if (mods.frostDash) Projectiles.FrostZone(x, y);
                }
                foreach (var e in Game.Enemies)
                {
                    if (dashHitSet.Contains(e.id)) continue;
                    float rr = r + e.r + 6;
                    if (M.Dist2(x, y, e.x, e.y) < rr * rr)
                    {
                        dashHitSet.Add(e.id);
                        if (mods.igniteDash)
                        {
                            Enemies.Ignite(e, 3, 10);
                            FX.Burst(e.x, e.y, M.Hex("#ff9a5a"), 8, 240, 3);
                        }
                        if (mods.phantom)
                        {
                            Enemies.Damage(e, 15 * mods.meleeDmg, new DmgOpts { ang = dashDir, hasAng = true, kb = 120 });
                            FX.Sparks(e.x, e.y, dashDir, M.Hex("#7ad4ff"), 8, 300);
                        }
                    }
                }
                if (dashT >= DASH_DUR)
                {
                    dashing = false;
                    vx *= 0.25f; vy *= 0.25f;
                    if (mods.thunderstep) Projectiles.MiniStrike(x, y, 22 * mods.spellDmg, 80);
                }
            }
            else
            {
                var mv = GameInput.Move;            // keys or left stick (analog)
                float il = mv.magnitude;
                float ix = il > 0 ? mv.x / il : 0, iy = il > 0 ? mv.y / il : 0;

                float speedMult = (swing != null ? 0.45f : 1f) * mods.speed * FrenzySpd;
                float maxSpd = 300 * speedMult * Mathf.Clamp01(il * 1.15f);
                const float accel = 2800;
                if (il > 0)
                {
                    vx += ix * accel * dt;
                    vy += iy * accel * dt;
                    float sp = Mathf.Sqrt(vx * vx + vy * vy);
                    if (sp > maxSpd) { vx = vx / sp * maxSpd; vy = vy / sp * maxSpd; }
                    if (Random.value < dt * 12) FX.Dust(x, y + 4, -ix * 40);
                    stepT -= dt;
                    if (stepT <= 0 && swing == null) { stepT = 0.3f; SFX.Step(); }
                }
                else
                {
                    float d = Mathf.Exp(-14 * dt);
                    vx *= d; vy *= d;
                }
            }

            x += vx * dt;
            y += vy * dt;
            World.ClampInside(ref x, ref y, r);

            // --- melee ---
            if (swing != null)
            {
                swing.t += dt;
                if (!swing.didHit && swing.t >= 0.055f)
                {
                    swing.didHit = true;
                    MeleeHit(swing);
                }
                if (swing.t >= swing.dur) swing = null;
            }
            if (bufAtk > 0 && swing == null && !dashing)
            {
                bufAtk = 0;
                StartSwing();
            }

            // --- spells ---
            if (GameInput.RmbJust && cdWave <= 0)
            {
                if (SpendMana(20))
                {
                    cdWave = 0.3f;
                    float sx = x + Mathf.Cos(aim) * 20, sy = y + Mathf.Sin(aim) * 20;
                    if (mods.twinWave)
                    {
                        Projectiles.CastWave(sx, sy, aim - 0.13f, false);
                        Projectiles.CastWave(sx, sy, aim + 0.13f, false);
                    }
                    else Projectiles.CastWave(sx, sy, aim, false);
                    Game.stats.casts++;
                    OnCast("cast");
                }
            }
            if (GameInput.NovaJust && cdNova <= 0)
            {
                if (SpendMana(35))
                {
                    cdNova = 0.9f;
                    Projectiles.CastNova(x, y);
                    Game.stats.casts++;
                    OnCast("cast2");
                }
            }
            if (GameInput.StormJust && cdStorm <= 0)
            {
                if (SpendMana(50))
                {
                    cdStorm = 1.4f;
                    float tx = GameInput.MouseWX, ty = GameInput.MouseWY;
                    float d = M.Dist(x, y, tx, ty);
                    const float maxR = 480;
                    if (d > maxR)
                    {
                        tx = x + (tx - x) / d * maxR;
                        ty = y + (ty - y) / d * maxR;
                    }
                    Projectiles.CastStorm(tx, ty);
                    Game.stats.casts++;
                    OnCast("cast");
                }
            }

            if (mods.orbit) UpdateOrbit(dt);

            // full-mana shimmer
            if (mana >= maxMana && Random.value < dt * 14)
                FX.Wisp(x + M.Rand(-14, 14), y + M.Rand(-14, 14), M.Hex("#6ec5ff"), 0.4f);
            if (frenzy > 0 && Random.value < dt * (6 + frenzy * 4))
                FX.Wisp(x + M.Rand(-12, 12), y + M.Rand(-12, 12), M.Hex("#ff7a5a"), 0.4f);

            UpdateView(dt);
        }

        static void StartDash()
        {
            var mv = GameInput.Move;
            dashDir = mv.sqrMagnitude > 0.01f ? Mathf.Atan2(mv.y, mv.x) : aim;
            dashing = true;
            dashT = 0;
            dashCharges--;
            if (dashRegen <= 0) dashRegen = mods.dashCd;
            iframes = Mathf.Max(iframes, DASH_DUR + 0.05f);
            dashHitSet.Clear();
            ghostTimer = 0;
            swing = null; // dash cancels the swing
            SFX.Dash();
            FX.Ring(x, y, 34, M.Hex("#7ad4ff"), 0.25f, 3);
            FX.Burst(x, y, M.Hex("#7ad4ff"), 8, 200, 3, 0.5f);
        }

        static void StartSwing()
        {
            int step = combo;
            bool heavy = step == 2;
            swing = new Swing
            {
                step = step, heavy = heavy, ang = aim,
                side = step % 2 == 0 ? 1 : -1,   // alternate sweep direction
                t = 0, dur = heavy ? 0.3f : 0.24f, didHit = false,
            };
            combo = (combo + 1) % 3;
            comboTimer = 0.9f;
            float lunge = heavy ? 330 : 250;
            vx += Mathf.Cos(aim) * lunge;
            vy += Mathf.Sin(aim) * lunge;
            SFX.Swing(step);
            OnSwingView(swing);
        }

        static readonly List<Enemy> victims = new List<Enemy>();

        static void MeleeHit(Swing sw)
        {
            bool heavy = sw.heavy;
            float range = heavy ? 96 : 80;
            float arc = heavy ? 1.5f : 1.15f;
            float baseDmg = (sw.step == 2 ? 20 : 11) * mods.meleeDmg * FrenzyDmg;
            bool hitAny = false, anyFrozen = false;
            bool wasFull = mana >= maxMana;
            victims.Clear();

            foreach (var e in Game.Enemies.ToArray())
            {
                if (e.dead) continue;
                float d = M.Dist(x, y, e.x, e.y);
                if (d > range + e.r) continue;
                float a = M.AngTo(x, y, e.x, e.y);
                if (Mathf.Abs(M.AngDiff(sw.ang, a)) > arc) continue;

                // warden shield blocks frontal melee
                if (e.type == EType.Warden && e.frozen <= 0 && e.stun <= 0 &&
                    Mathf.Abs(M.AngDiff(e.facing, M.AngTo(e.x, e.y, x, y))) < 1.15f)
                {
                    SFX.Block();
                    FX.Sparks(e.x - Mathf.Cos(a) * e.r, e.y - Mathf.Sin(a) * e.r, a + Mathf.PI, M.Hex("#ffd76a"), 9, 300);
                    FX.Text(e.x, e.y - e.r - 8, "BLOCKED", M.Hex("#ffd76a"), 13);
                    e.blockFlash = 0.25f;
                    vx -= Mathf.Cos(a) * 190;
                    vy -= Mathf.Sin(a) * 190;
                    continue;
                }

                float dmg = baseDmg;
                if (e.frozen > 0)
                {
                    dmg *= mods.shatter ? 2f : 1.5f;
                    anyFrozen = true;
                }
                Enemies.Damage(e, dmg, new DmgOpts { ang = a, hasAng = true, kb = heavy ? 400 : 230, heavy = heavy, isMelee = true });
                victims.Add(e);
                hitAny = true;
                GainMana(mods.manaGain);
                if (mods.siphon) Heal(1);
                FX.Sparks(e.x - Mathf.Cos(a) * e.r * 0.5f, e.y - Mathf.Sin(a) * e.r * 0.5f, a,
                          heavy ? M.Hex("#ffd6a0") : M.Hex("#ffe9c9"), heavy ? 14 : 8, heavy ? 460 : 340);
            }

            if (hitAny)
            {
                SFX.Hit(heavy);
                if (anyFrozen) SFX.FreezeHit();
                FX.Hitstop(heavy ? 0.085f : 0.04f);
                FX.Shake(heavy ? 0.3f : 0.13f);
                if (heavy) { vx *= 0.4f; vy *= 0.4f; }
            }

            // finisher effects
            if (heavy && hitAny && mods.staticEdge)
            {
                var src = victims[0];
                Enemy last = src;
                int chains = 0;
                var zapped = new HashSet<int>();
                foreach (var v in victims) zapped.Add(v.id);
                SFX.Chain();
                foreach (var e in Game.Enemies.ToArray())
                {
                    if (chains >= 3) break;
                    if (e.dead || zapped.Contains(e.id)) continue;
                    if (M.Dist2(last.x, last.y, e.x, e.y) < 280 * 280)
                    {
                        FX.Lightning(last.x, last.y, e.x, e.y, M.Hex("#aee6ff"), 3);
                        Enemies.Damage(e, 14 * mods.meleeDmg, new DmgOpts { ang = M.AngTo(last.x, last.y, e.x, e.y), hasAng = true, kb = 80, shock = true });
                        zapped.Add(e.id);
                        last = e;
                        chains++;
                    }
                }
            }
            float ex = x + Mathf.Cos(sw.ang) * 24, ey = y + Mathf.Sin(sw.ang) * 24;
            if (heavy && mods.bladeEcho)
            {
                Projectiles.CastWave(ex, ey, sw.ang, true);
                if (mods.bladestorm)
                {
                    Projectiles.CastWave(ex, ey, sw.ang - 0.45f, true);
                    Projectiles.CastWave(ex, ey, sw.ang + 0.45f, true);
                }
            }
            // Overcharge: brimming with mana, every connecting swing throws a free crescent
            else if (hitAny && mods.overcharge && wasFull)
                Projectiles.CastWave(ex, ey, sw.ang, true);
        }

        // ---- Arcane Orbit: two blades circle the mage and cut what they touch ----
        public const float ORBIT_R = 66f;
        public static float orbitAng;
        static readonly Dictionary<int, float> orbitHit = new Dictionary<int, float>();

        static void UpdateOrbit(float dt)
        {
            orbitAng += dt * 4.4f;
            float now = Game.RunTime;
            for (int b = 0; b < 2; b++)
            {
                float a = orbitAng + b * Mathf.PI;
                float bx = x + Mathf.Cos(a) * ORBIT_R, by = y + Mathf.Sin(a) * ORBIT_R;
                foreach (var e in Game.Enemies.ToArray())
                {
                    if (e.dead || e.spawnT > 0) continue;
                    float rr = 18 + e.r;
                    if (M.Dist2(bx, by, e.x, e.y) > rr * rr) continue;
                    if (orbitHit.TryGetValue(e.id, out var last) && now - last < 0.45f) continue;
                    orbitHit[e.id] = now;
                    float tang = a + Mathf.PI / 2;
                    Enemies.Damage(e, 8 * mods.meleeDmg, new DmgOpts { ang = tang, hasAng = true, kb = 90 });
                    FX.Sparks(bx, by, tang, M.Hex("#b9a0ff"), 5, 260);
                    SFX.Hit(false);
                }
            }
        }

        // Phoenix Rite (legendary) first, then Second Wind (Sanctum). Each works once per run.
        static bool TryRevive()
        {
            bool phoenix = mods.phoenix && Run.PhoenixReady;
            if (!phoenix && !Run.SecondWindReady) return false;
            if (phoenix) Run.PhoenixReady = false; else Run.SecondWindReady = false;
            hp = maxHp * (phoenix ? 0.5f : 0.4f);
            iframes = 1.6f;
            hurtFlash = 0;
            var c = phoenix ? M.Hex("#ff8a3a") : M.Hex("#7dff9a");
            UI.Banner(phoenix ? "PHOENIX RITE" : "SECOND WIND", c, 1.6f);
            FX.ScreenFlash(0.45f, c);
            FX.Hitstop(0.2f);
            FX.Shake(0.8f);
            FX.Ring(x, y, 220, c, 0.6f, 8);
            FX.Burst(x, y, c, 50, 520, 6);
            FX.LightPop(M.W(x, y, 1.5f), c, 30f, 14f, 0.8f);
            SFX.Upgrade();
            // the revival blast pushes back and scorches everything nearby
            foreach (var e in Game.Enemies.ToArray())
            {
                float d = M.Dist(x, y, e.x, e.y);
                if (d > 220 + e.r) continue;
                float a = M.AngTo(x, y, e.x, e.y);
                Enemies.Damage(e, phoenix ? 40 : 15, new DmgOpts { ang = a, hasAng = true, kb = 500, fromSpell = true });
                if (phoenix && !e.dead) Enemies.Ignite(e, 4, 12);
            }
            return true;
        }

        public static void OnMeleeKill()
        {
            if (mods.frenzyOn)
            {
                frenzy = Mathf.Min(5, frenzy + 1);
                frenzyT = 4;
                if (frenzy == 5) FX.Text(x, y - 30, "FRENZY MAX", M.Hex("#ff7a5a"), 16);
            }
        }

        // hurt the player. Returns true if damage connected
        public static bool Damage(float dmg, float ang, bool hasAng = true)
        {
            if (!alive) return false;
            if (iframes > 0 || dashing) return false;

            float left = dmg * mods.dmgTaken;
            if (shield > 0)
            {
                float absorbed = Mathf.Min(shield, left);
                shield -= absorbed;
                left -= absorbed;
                FX.Ring(x, y, 30, M.Hex("#7ad4ff"), 0.3f, 4);
                FX.Text(x, y - 24, "ABSORB", M.Hex("#7ad4ff"), 13);
            }
            if (left > 0)
            {
                hp -= left;
                hurtFlash = 0.22f;
                FX.Text(x, y - 24, "-" + Mathf.RoundToInt(left), M.Hex("#ff5a6a"), 17);
            }
            iframes = 0.7f;
            SFX.Hurt();
            FX.Shake(0.5f);
            FX.Hitstop(0.07f);
            FX.ScreenFlash(0.22f, M.Hex("#ff2a3a"));
            FX.Burst(x, y, M.Hex("#ff5a6a"), 10, 260, 4);
            if (hasAng)
            {
                vx += Mathf.Cos(ang) * 320;
                vy += Mathf.Sin(ang) * 320;
            }
            Game.stats.hitsTaken++;
            PostFX.HurtPulse();

            if (hp <= 0 && TryRevive()) return true;
            if (hp <= 0)
            {
                hp = 0;
                alive = false;
                SFX.PlayerDie();
                FX.Shake(1);
                FX.Hitstop(0.25f);
                FX.ScreenFlash(0.5f, M.Hex("#ff2a3a"));
                FX.Burst(x, y, M.Hex("#b48cff"), 40, 520, 6);
                FX.Burst(x, y, M.Hex("#ff5a6a"), 30, 420, 5);
                if (view != null) view.Play("death", 0.1f, 1f, true);
                Game.I.OnPlayerDeath();
            }
            else if (view != null && swing == null && castT <= 0)
            {
                hitReactT = 0.25f;
                view.Play("hit", 0.05f, 1.6f, true, 0.1f);
            }
            return true;
        }

        // =======================================================================
        #region View
        public static CharacterView view;
        static Transform swordHolder;
        static Renderer[] swordRenderers;
        static Light swordLight, auraLight;
        static GameObject shieldBubble, slashGO;
        static GameObject[] orbitGO;
        static Mesh slashMesh, orbitMesh;
        static Color formTint = M.Hex("#9a7aff");
        static MaterialPropertyBlock vmpb;
        static float castT, hitReactT, deathT;
        static string castRole = "cast";

        public static void CreateView(Transform parent)
        {
            vmpb = new MaterialPropertyBlock();
            view = CharacterView.Create("player", 1.8f, parent);
            view.transform.localScale = Vector3.one * Tuning.VS;
            // arcane longsword in the right hand, blade along the thumb axis
            swordHolder = view.Attach("sword", view.RightHand, 1.15f, Tuning.SwordDir, Tuning.SwordUp, Tuning.SwordGrip, Tuning.SwordOffset);
            if (swordHolder != null) swordRenderers = swordHolder.GetComponentsInChildren<Renderer>();
            if (swordHolder != null)
            {
                var lgo = new GameObject("SwordLight");
                lgo.transform.SetParent(swordHolder, false);
                lgo.transform.localPosition = new Vector3(0, 0, 0.55f);
                swordLight = lgo.AddComponent<Light>();
                swordLight.type = LightType.Point; swordLight.range = 3f; swordLight.intensity = 0f;
                swordLight.color = M.Hex("#58b7ff");
                swordLight.shadows = LightShadows.None;
            }
            // soft personal light so the hero always reads in the dark arena
            var agO = new GameObject("PlayerLight");
            agO.transform.SetParent(view.transform, false);
            agO.transform.localPosition = new Vector3(0, 2.6f, -0.6f);
            auraLight = agO.AddComponent<Light>();
            auraLight.type = LightType.Point; auraLight.range = 7f; auraLight.intensity = 3.5f;
            auraLight.color = M.Hex("#8a7aff");
            auraLight.shadows = LightShadows.None;

            shieldBubble = new GameObject("ShieldBubble");
            shieldBubble.transform.SetParent(view.transform, false);
            shieldBubble.transform.localPosition = new Vector3(0, 0.95f, 0);
            shieldBubble.transform.localScale = Vector3.one * 2.1f;
            shieldBubble.AddComponent<MeshFilter>().sharedMesh = Lib.Sphere;
            var sbr = shieldBubble.AddComponent<MeshRenderer>();
            sbr.sharedMaterial = Lib.Fresnel;
            sbr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            shieldBubble.SetActive(false);

            // Arcane Orbit blades (hidden until the boon is taken)
            orbitMesh = Lib.MakeCrescent(0.42f, 1.0f, 0.16f);
            var orbitMat = Lib.AdditiveMat(M.Hex("#b9a0ff"), Lib.White, 3.2f);
            orbitGO = new GameObject[2];
            for (int i = 0; i < 2; i++)
            {
                var o = new GameObject("OrbitBlade" + i);
                o.transform.SetParent(parent, false);
                o.AddComponent<MeshFilter>().sharedMesh = orbitMesh;
                var omr = o.AddComponent<MeshRenderer>();
                omr.sharedMaterial = orbitMat;
                omr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var ol = o.AddComponent<Light>();
                ol.type = LightType.Point; ol.range = 2.5f; ol.intensity = 2f; ol.color = M.Hex("#b9a0ff"); ol.shadows = LightShadows.None;
                o.SetActive(false);
                orbitGO[i] = o;
            }

            slashGO = new GameObject("SlashArc");
            slashGO.transform.SetParent(parent, false);
            slashMesh = new Mesh { name = "SlashArc" };
            slashMesh.MarkDynamic();
            slashGO.AddComponent<MeshFilter>().sharedMesh = slashMesh;
            var smr = slashGO.AddComponent<MeshRenderer>();
            smr.sharedMaterial = Lib.AdditiveMat(Color.white, Lib.Streak, 1f);
            smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            slashGO.SetActive(false);
        }

        static void ViewReset()
        {
            if (view == null) return;
            view.gameObject.SetActive(true);
            view.SetVisible(true);
            view.Play("idle", 0f, 1f, true);
            castT = 0; hitReactT = 0;
            view.transform.SetPositionAndRotation(M.W(x, y), M.Yaw(facing));
            if (orbitGO != null) foreach (var o in orbitGO) o.SetActive(false);
        }

        // called by Game.StartRun once the Blade Form is known
        public static void ApplyFormLook()
        {
            formTint = Meta.FormById(Run.FormId).tint;
            if (swordLight != null) swordLight.color = Color.Lerp(formTint, M.Hex("#58b7ff"), 0.35f);
            if (auraLight != null) auraLight.color = Color.Lerp(formTint, M.Hex("#8a7aff"), 0.5f);
        }

        public static void SetViewActive(bool on) { if (view != null) view.gameObject.SetActive(on); }

        static void OnCast(string role)
        {
            if (view == null || swing != null) return;
            castT = 0.38f;
            castRole = role;
            view.Play(role, 0.06f, 2.0f, true, 0.18f);
        }

        static void OnSwingView(Swing sw)
        {
            if (view == null) return;
            castT = 0;
            string role = sw.step == 0 ? "slash1" : (sw.step == 1 ? "slash2" : "slash3");
            // jump into the clip near its wind-up and play fast so the strike lands with the logic hit
            float len = view.ClipLength(role);
            float startN = Tuning.SlashStart[sw.step];
            float span = Tuning.SlashSpan[sw.step];
            float speed = len * span / (sw.dur + 0.12f);
            view.Play(role, 0.05f, speed, true, startN);
        }

        static void UpdateView(float dt)
        {
            if (view == null) return;
            castT = Mathf.Max(0, castT - dt);
            hitReactT = Mathf.Max(0, hitReactT - dt);
            var tr = view.transform;
            tr.position = M.W(x, y);
            float faceAng = dashing ? dashDir : (swing != null ? swing.ang : facing);
            tr.rotation = Quaternion.Slerp(tr.rotation, M.Yaw(faceAng), 1f - Mathf.Exp(-(dashing || swing != null ? 30f : 16f) * dt));

            float spd = Mathf.Sqrt(vx * vx + vy * vy);
            if (dashing)
            {
                if (view.CurRole != "dodge") view.Play("dodge", 0.04f, Tuning.DodgeSpeed, true, Tuning.DodgeStart);
            }
            else if (swing != null) { /* slash clip already playing */ }
            else if (castT > 0) { }
            else if (hitReactT > 0) { }
            else if (spd > 60f)
            {
                // legs follow the movement, the torso keeps the aim (see CharacterView.Locomote)
                view.Locomote(Mathf.Atan2(vy, vx), Mathf.Clamp(spd / 300f, 0.6f, 1.6f) * Tuning.RunSpeed);
            }
            else view.Play("idle", 0.2f, 1f);

            // overlay: hurt flash, frenzy, full mana
            Color flash = Color.clear, rim = Color.Lerp(new Color(0.45f, 0.6f, 1f, 1f), formTint, 0.6f) * 0.6f;
            if (hurtFlash > 0) flash = new Color(1f, 0.25f, 0.3f, 1f) * (hurtFlash / 0.22f) * 1.2f;
            bool full = mana >= maxMana;
            if (full) rim = new Color(0.35f, 0.75f, 1f, 1f) * (1.1f + 0.4f * Mathf.Sin(Time.unscaledTime * 6f));
            if (frenzy > 0) rim = Color.Lerp(rim, new Color(1f, 0.45f, 0.3f, 1f) * 1.4f, frenzy / 5f);
            view.FlashAdd = flash;
            view.RimColor = rim;
            // i-frame flicker (not while dashing)
            bool vis = !(iframes > 0 && !dashing && Mathf.FloorToInt(Time.unscaledTime * 1000f / 60f) % 2 == 0);
            view.SetVisible(vis);

            if (swordLight != null)
                swordLight.intensity = M.Damp(swordLight.intensity, full ? 6f : (swing != null ? 2.5f : 0.6f), 10f, dt);

            // orbit blades follow the logic positions, spinning as they go
            if (orbitGO != null)
                for (int i = 0; i < 2; i++)
                {
                    orbitGO[i].SetActive(mods.orbit);
                    if (!mods.orbit) continue;
                    float a = orbitAng + i * Mathf.PI;
                    orbitGO[i].transform.SetPositionAndRotation(
                        M.W(x + Mathf.Cos(a) * ORBIT_R, y + Mathf.Sin(a) * ORBIT_R, 1.0f),
                        M.Yaw(a + Mathf.PI / 2) * Quaternion.Euler(0, -90, 0) * Quaternion.Euler(0, Time.unscaledTime * 900f, 0));
                }

            // shield bubble
            shieldBubble.SetActive(shield > 0);
            if (shield > 0)
            {
                vmpb.Clear();
                float a = 0.5f + 0.2f * Mathf.Sin(Time.unscaledTime * 7.7f);
                vmpb.SetColor("_Color", new Color(0.2f, 0.5f, 0.8f, 1f) * 0.05f);
                vmpb.SetColor("_RimColor", new Color(0.48f, 0.83f, 1f, 1f) * a * (0.6f + shield / 40f));
                vmpb.SetFloat("_RimPower", 3f);
                shieldBubble.GetComponent<MeshRenderer>().SetPropertyBlock(vmpb);
            }
            view.Evaluate(dt);
        }

        static void UpdateDeadView(float dt)
        {
            if (view == null) return;
            deathT += dt;
            view.FlashAdd = Color.clear;
            view.RimColor = new Color(1f, 0.2f, 0.3f, 1f) * Mathf.Max(0, 1 - deathT);
            view.SetVisible(true);
            if (shieldBubble != null) shieldBubble.SetActive(false);
            view.Evaluate(dt);
        }

        public static void TickViewOnly(float dt)
        {
            if (view != null) view.Evaluate(dt);
        }

        // immediate-mode extras: slash arc, full-mana ring
        public static void Draw()
        {
            if (view == null || !view.gameObject.activeSelf) { if (slashGO) slashGO.SetActive(false); return; }
            if (alive && swing != null) DrawSlash(swing);
            else if (slashGO.activeSelf) slashGO.SetActive(false);

            if (alive && mana >= maxMana)
            {
                float a = 0.16f + 0.07f * Mathf.Sin(Time.unscaledTime * 6.25f);
                Gfx.Disc(x, y, 24, M.Hex("#58b7ff", a * 4f), 0.04f, 2.5f);
            }
            if (alive && frenzy > 0)
                Gfx.Disc(x, y, 30, M.Hex("#ff7a5a", 0.25f * frenzy), 0f, 2f);

            // gamepad: aim beam on the floor, plus where Skyfall would land
            if (alive && GameInput.UsingPad)
            {
                var d = GameInput.PadAim;
                Gfx.GroundLine(x + d.x * 26, y + d.y * 26, x + d.x * 120, y + d.y * 120, 6f, M.Hex("#9fe0ff", 1.4f));
                Gfx.Disc(GameInput.MouseWX, GameInput.MouseWY, 20, M.Hex("#9fe0ff", 0.7f), 0.05f, 2f);
            }
        }

        // sweeping crescent ribbon around the player, following the original arc math
        static readonly List<Vector3> sv = new List<Vector3>();
        static readonly List<Vector2> su = new List<Vector2>();
        static readonly List<Color> sc = new List<Color>();
        static readonly List<int> st = new List<int>();

        static void DrawSlash(Swing sw)
        {
            float f = Mathf.Clamp01(sw.t / sw.dur);
            float sweep = sw.heavy ? 3.6f : 2.5f;
            float start = sw.ang - sw.side * sweep / 2;
            float cur = start + sw.side * sweep * M.EaseOutCubic(f);
            float rad = (sw.heavy ? 62 : 52) * 1.25f;
            float width = (sw.heavy ? 30 : 22) * 1.2f;
            Color col = sw.heavy ? M.Hex("#cfa8ff") : M.Hex("#e6dcff");
            float alpha = (1 - f) * 0.85f;

            sv.Clear(); su.Clear(); sc.Clear(); st.Clear();
            const int seg = 28;
            float trail = Mathf.Min(Mathf.Abs(cur - start), 2.2f);
            float h = 1.0f + (sw.heavy ? 0.1f : 0f);
            for (int i = 0; i <= seg; i++)
            {
                float k = i / (float)seg;              // 0 = tail, 1 = leading edge
                float a = cur - sw.side * trail * (1 - k);
                float w = width * (0.25f + 0.75f * k);
                float ri = rad - w * 0.5f, ro = rad + w * 0.5f;
                float tilt = (sw.step == 1 ? -0.25f : 0.25f) * (k - 0.5f); // slight diagonal sweep
                sv.Add(M.W(x + Mathf.Cos(a) * ri, y + Mathf.Sin(a) * ri, h + tilt));
                sv.Add(M.W(x + Mathf.Cos(a) * ro, y + Mathf.Sin(a) * ro, h + tilt + 0.15f));
                su.Add(new Vector2(k, 0)); su.Add(new Vector2(k, 1));
                var c = col * (1.2f + k * 2.2f); c.a = alpha * k * k;
                sc.Add(c); sc.Add(c);
                if (i < seg) { int b = i * 2; st.AddRange(new[] { b, b + 1, b + 3, b, b + 3, b + 2 }); }
            }
            slashMesh.Clear();
            slashMesh.SetVertices(sv); slashMesh.SetUVs(0, su); slashMesh.SetColors(sc); slashMesh.SetTriangles(st, 0);
            slashMesh.RecalculateBounds();
            slashGO.SetActive(true);
        }
        #endregion
    }
}
