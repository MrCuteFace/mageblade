// ============================================================
// Autotest.cs — verification mode, only active when the player is
// launched with "-mbauto <outputDir>". Plays scripted scenarios
// with an autopilot, saves screenshots, then quits. Normal play
// never touches this.
// ============================================================
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MageBlade
{
    public class Autotest : MonoBehaviour
    {
        string outDir;
        float atkT, castT, dashT;
        bool pilot, godMode = true;

        public static bool Requested => System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-mbauto") >= 0;

        public static void TryStart(Game g)
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-mbauto")
                {
                    var a = g.gameObject.AddComponent<Autotest>();
                    a.outDir = args[i + 1];
                    Directory.CreateDirectory(a.outDir);
                    GameInput.Auto = true;
                    return;
                }
        }

        // the capture happens at the end of the current frame, so give it two frames
        // before the script changes what is on screen
        IEnumerator Snap(string name)
        {
            Shot(name);
            yield return null;
            yield return null;
        }

        void Shot(string name)
        {
            var p = Path.Combine(outDir, name + ".png");
            ScreenCapture.CaptureScreenshot(p);
            Debug.Log("[Autotest] shot " + p);
            Debug.Log("[Music] " + name + " :: " + Music.Describe());
        }

        IEnumerator Start()
        {
            GameInput.MouseScreen = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            // fresh test profile with some progress so every menu state is populated
            Profile.ResetAll();
            Profile.D.embers = 1260; Profile.D.runs = 7; Profile.D.wins = 2; Profile.D.bestWave = 10;
            Profile.D.highestHeatCleared = 2; Profile.D.bestEndlessWave = 13; Profile.D.bestWinTime = 682;
            Profile.D.forms.Add("frostwarden");
            Profile.SetLevel("vigor", 2); Profile.SetLevel("edge", 1); Profile.SetLevel("fortune", 2);
            Profile.Save();
            UI.ShowOverlay("title");
            yield return new WaitForSecondsRealtime(4f);
            yield return Snap("01_title");
            yield return new WaitForSecondsRealtime(0.3f);
            UI.ShowOverlay("setup");
            yield return new WaitForSecondsRealtime(0.4f);
            yield return Snap("01b_setup");
            UI.ShowOverlay("sanctum");
            yield return new WaitForSecondsRealtime(0.4f);
            yield return Snap("01c_sanctum");
            UI.ShowOverlay("settings");
            yield return new WaitForSecondsRealtime(0.4f);
            yield return Snap("01d_settings");
            UI.ShowOverlay("title");
            yield return new WaitForSecondsRealtime(0.3f);

            // ---- close-up photo of every character ----
            Run.Configure(RunMode.Standard, "arcblade", 0);
            Game.I.StartRun();
            pilot = false;
            yield return new WaitForSecondsRealtime(0.5f);
            KillAll();
            Waves.Reset();
            Player.x = 0; Player.y = 0; Player.facing = Player.aim = Mathf.PI / 2;
            AimAt(0, 200);
            CameraRig.Photo = true;
            CameraRig.PhotoFocus = M.W(0, 0, 1.0f); CameraRig.PhotoYaw = 0f; CameraRig.PhotoDist = 4.2f; CameraRig.PhotoPitch = 10f;
            yield return new WaitForSecondsRealtime(1.0f);
            yield return Snap("02_player_idle");
            GameInput.AutoLmb = true; yield return null; GameInput.AutoLmb = false;
            yield return new WaitForSecondsRealtime(0.12f);
            yield return Snap("03_player_slash1");
            yield return new WaitForSecondsRealtime(0.3f);
            GameInput.AutoLmb = true; yield return null; GameInput.AutoLmb = false;
            yield return new WaitForSecondsRealtime(0.4f);
            GameInput.AutoLmb = true; yield return null; GameInput.AutoLmb = false;
            yield return new WaitForSecondsRealtime(0.14f);
            yield return Snap("04_player_heavy");
            yield return new WaitForSecondsRealtime(0.6f);

            EType[] types = { EType.Imp, EType.Archer, EType.Brute, EType.Warden, EType.Cultist, EType.Boss };
            int k = 0;
            foreach (var t in types)
            {
                KillAll();
                Player.x = 0; Player.y = 600;
                var e = MageBlade.Enemies.Spawn(t, 0, 0, false);
                e.spawnT = 0; e.stun = 999f; e.facing = Mathf.PI / 2; // face the camera (down-screen)
                float h = MageBlade.Enemies.ViewHeight(e);
                CameraRig.PhotoFocus = M.W(0, 0, h * 0.55f); CameraRig.PhotoDist = 2.2f + h * 1.4f;
                yield return new WaitForSecondsRealtime(0.8f);
                e.stun = 0; e.atkCd = 99f;
                yield return new WaitForSecondsRealtime(0.4f);
                yield return Snap("05_char_" + (k++) + "_" + t);
                yield return null; yield return null;
            }
            KillAll();
            CameraRig.Photo = false;

            // ---- enemy health bars: chip damage, trail, drain ----
            // fresh run: killing the boss above queued the victory screen
            Game.I.StartRun();
            pilot = false;
            yield return null;
            KillAll(); Waves.Reset();
            Player.x = 0; Player.y = 300;
            var bars = new[] { EType.Brute, EType.Warden, EType.Cultist };
            var ens = new System.Collections.Generic.List<Enemy>();
            for (int i = 0; i < bars.Length; i++)
            {
                var e = MageBlade.Enemies.Spawn(bars[i], -200 + i * 200, 170, false);
                e.spawnT = 0; e.stun = 999f; e.facing = Mathf.PI / 2;
                ens.Add(e);
            }
            yield return new WaitForSecondsRealtime(0.6f);
            float[] steps = { 0.25f, 0.5f, 0.75f };
            for (int s = 0; s < steps.Length; s++)
            {
                foreach (var e in ens)
                    if (!e.dead) MageBlade.Enemies.Damage(e, e.maxHp * 0.25f, new DmgOpts());
                yield return new WaitForSecondsRealtime(0.15f);
                yield return Snap("06_hpbars_hit" + (s + 1));
                yield return new WaitForSecondsRealtime(1.3f);
                yield return Snap("06_hpbars_settled" + (s + 1));
            }
            KillAll();

            // ---- live combat: wave 1 with the autopilot ----
            Game.I.StartRun();
            pilot = true;
            yield return new WaitForSecondsRealtime(5f);
            yield return Snap("10_wave1_a");
            yield return new WaitForSecondsRealtime(3f);
            yield return Snap("11_wave1_b");
            // finish the wave to reach the boon screen
            yield return WaitClear(25f);
            yield return new WaitForSecondsRealtime(2.2f);
            yield return Snap("12_boons");
            GameInput.AutoKeys.Add(Key.Digit2); yield return null; GameInput.AutoKeys.Clear();

            // ---- mixed wave ----
            yield return new WaitForSecondsRealtime(1f);
            KillAll(); Waves.Reset();
            Game.Wave = 8; Waves.Start(9);
            yield return new WaitForSecondsRealtime(6f);
            yield return Snap("13_wave9_a");
            Player.mana = 100; GameInput.AutoKeys.Add(Key.Q); yield return null; GameInput.AutoKeys.Clear();
            yield return new WaitForSecondsRealtime(0.15f);
            yield return Snap("14_nova");
            yield return new WaitForSecondsRealtime(1.2f);
            Player.mana = 100; GameInput.AutoKeys.Add(Key.E); yield return null; GameInput.AutoKeys.Clear();
            yield return new WaitForSecondsRealtime(0.62f);
            yield return Snap("15_skyfall");
            yield return new WaitForSecondsRealtime(2.5f);
            yield return Snap("16_wave9_b");

            // ---- boss ----
            KillAll(); Waves.Reset();
            Game.Wave = 9; Waves.Start(10);
            yield return new WaitForSecondsRealtime(4f);
            yield return Snap("20_boss_a");
            yield return new WaitForSecondsRealtime(4f);
            yield return Snap("21_boss_b");
            foreach (var e in Game.Enemies) if (e.boss) e.hp = e.maxHp * 0.3f;
            yield return new WaitForSecondsRealtime(3f);
            yield return Snap("22_boss_rage");

            // ---- replayability systems ----
            Run.Mode = RunMode.Endless;   // killing the boss below must not end the run
            KillAll(); Waves.Reset();
            yield return new WaitForSecondsRealtime(1.6f);
            Upgrades.Taken.Add("static"); Upgrades.Taken.Add("conduit");   // unlocks the Tempest Crown legendary
            Run.Rerolls = 2;
            Game.State = Game.GState.Upgrade;
            UI.ShowUpgrades(Upgrades.Roll(3), _ => { }, "CHOOSE A BOON", true);
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Snap("40_boons_legendary");
            UI.ShowUpgrades(Upgrades.RollAltar(), _ => { }, "THE DARK ALTAR", false);
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Snap("41_altar");
            UI.ClearUpgradeState(); UI.ShowOverlay(null);
            Game.State = Game.GState.Play;

            // cursed elites (one of each curse) around a mage with Arcane Orbit
            Player.mods.orbit = true;
            Player.x = 0; Player.y = 220; Player.vx = Player.vy = 0;
            EType[] cursedTypes = { EType.Brute, EType.Warden, EType.Archer, EType.Cultist };
            Enemy warded = null;
            for (int i = 0; i < cursedTypes.Length; i++)
            {
                var e = MageBlade.Enemies.Spawn(cursedTypes[i], -270 + i * 180, 40, true);
                e.spawnT = 0; e.stun = 999f; e.facing = Mathf.PI / 2;
                e.affix = (Affix)(i + 1);
                if (e.affix == Affix.Warded) { e.ward = e.wardMax = e.maxHp * 0.45f; warded = e; }
                else e.ward = e.wardMax = 0;
            }
            yield return new WaitForSecondsRealtime(1.2f);
            if (warded != null) MageBlade.Enemies.Damage(warded, warded.wardMax * 0.5f, new DmgOpts());
            yield return new WaitForSecondsRealtime(0.4f);
            yield return Snap("42_affixes_orbit");

            // an Endless wave from the point-budget generator
            KillAll(); Waves.Reset();
            Player.mods.orbit = false;
            yield return new WaitForSecondsRealtime(1.8f);
            Game.Wave = 13; Waves.Start(14);
            pilot = true;
            yield return new WaitForSecondsRealtime(7f);
            yield return Snap("43_endless_w14");
            pilot = false;

            // ---- pause + death screens ----
            GameInput.AutoKeys.Add(Key.Escape); yield return null; GameInput.AutoKeys.Clear();
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Snap("30_pause");
            GameInput.AutoKeys.Add(Key.Escape); yield return null; GameInput.AutoKeys.Clear();
            godMode = false; pilot = false;
            Player.iframes = 0; Player.hp = 1;
            Player.Damage(50, 0);
            yield return new WaitForSecondsRealtime(3.5f);
            yield return Snap("31_death");
            yield return new WaitForSecondsRealtime(0.5f);
            Debug.Log("[Autotest] done");
            Application.Quit();
        }

        IEnumerator WaitClear(float timeout)
        {
            float t = 0;
            while (t < timeout && Game.State == Game.GState.Play && (Game.Enemies.Count > 0 || Waves.pending.Count > 0))
            {
                t += Time.unscaledDeltaTime;
                yield return null;
            }
            if (Game.State == Game.GState.Play && Game.Enemies.Count > 0) KillAll();
            float w = 0;
            while (Game.State != Game.GState.Upgrade && w < 5f) { w += Time.unscaledDeltaTime; yield return null; }
        }

        static void KillAll()
        {
            foreach (var e in Game.Enemies.ToArray()) MageBlade.Enemies.Damage(e, 99999, new DmgOpts());
            Waves.pending.Clear();
        }

        static void AimAt(float x, float y)
        {
            GameInput.MouseWX = x; GameInput.MouseWY = y;
        }

        void Update()
        {
            if (Game.State != Game.GState.Play) return;
            if (godMode) Player.hp = Mathf.Max(Player.hp, 60);
            if (!pilot) { GameInput.AutoX = GameInput.AutoY = 0; return; }

            // aim at the nearest enemy, otherwise ahead
            Enemy best = null; float bd = float.MaxValue;
            foreach (var e in Game.Enemies)
            {
                if (e.dead || e.spawnT > 0) continue;
                float d = M.Dist(Player.x, Player.y, e.x, e.y);
                if (d < bd) { bd = d; best = e; }
            }
            float t = Time.unscaledTime;
            if (best != null)
            {
                AimAt(best.x, best.y);
                // close in, but circle a little
                float a = M.AngTo(Player.x, Player.y, best.x, best.y);
                if (bd > 70) { GameInput.AutoX = Mathf.Cos(a + 0.4f); GameInput.AutoY = Mathf.Sin(a + 0.4f); }
                else { GameInput.AutoX = Mathf.Cos(a + 1.6f) * 0.6f; GameInput.AutoY = Mathf.Sin(a + 1.6f) * 0.6f; }
            }
            else
            {
                GameInput.AutoX = Mathf.Cos(t * 0.7f); GameInput.AutoY = Mathf.Sin(t * 0.7f);
                AimAt(Player.x + GameInput.AutoX * 200, Player.y + GameInput.AutoY * 200);
            }
            // keep away from the wall
            if (Player.x * Player.x + Player.y * Player.y > 600 * 600) { GameInput.AutoX = -Player.x / 600; GameInput.AutoY = -Player.y / 600; }

            atkT -= Time.unscaledDeltaTime; castT -= Time.unscaledDeltaTime; dashT -= Time.unscaledDeltaTime;
            GameInput.AutoLmb = false; GameInput.AutoRmb = false; GameInput.AutoDash = false;
            if (best != null && bd < 130 && atkT <= 0) { GameInput.AutoLmb = true; atkT = 0.27f; }
            if (best != null && bd > 160 && bd < 500 && Player.mana >= 20 && castT <= 0) { GameInput.AutoRmb = true; castT = 0.8f; }
            if (dashT <= 0 && Random.value < 0.01f) { GameInput.AutoDash = true; dashT = 1.5f; }
        }
    }
}
