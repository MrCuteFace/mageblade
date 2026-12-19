// ============================================================
// Game.cs — state machine, run lifecycle, frame loop, rendering
// orchestration. Port of main.js. The game builds itself at
// runtime: press Play in any scene and it takes over.
// ============================================================
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MageBlade
{
    public class Stats { public int kills, casts, hitsTaken; public float damage; }

    [DefaultExecutionOrder(-100)]
    public class Game : MonoBehaviour
    {
        public enum GState { Title, Play, Upgrade, Pause, Dead, Win }

        public static Game I;
        public static GState State = GState.Title;
        public static int Wave;
        public static float RunTime;
        public static readonly List<Enemy> Enemies = new List<Enemy>();
        public static Stats stats = new Stats();
        public static float NowMs => Time.realtimeSinceStartup * 1000f;

        public Transform EntityRoot;
        readonly List<(float t, Action fn)> timers = new List<(float, Action)>();
        float slowmoT;
        bool hintMana, hintBig, hintDash;
        int clickBlock;

        // ---------------------------------------------------------- bootstrap
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (FindFirstObjectByType<Game>() != null) return;
            new GameObject("MageBlade").AddComponent<Game>();
        }

        void Awake()
        {
            if (I != null && I != this) { Destroy(gameObject); return; }
            I = this;
            Application.targetFrameRate = 144;
            QualitySettings.vSyncCount = 1;
            DisableSceneDefaults();
            Settings.Load();
            Settings.ApplyDisplay();
            if (Autotest.Requested) Profile.UseTestSlot();
            Profile.Load();

            Lib.Init();
            SFX.Init(gameObject);
            Music.Init(gameObject);
            CameraRig.Init(transform);
            PostFX.Init(transform);
            World.Init(transform);
            Gfx.Init(transform);
            FX.Init(transform);
            Projectiles.Init(transform);
            EntityRoot = new GameObject("Entities").transform;
            EntityRoot.SetParent(transform, false);
            UI.Init(transform);

            Player.Reset();
            Player.CreateView(EntityRoot);
            Player.SetViewActive(false);

            UI.ShowOverlay("title");
            State = GState.Title;
            Music.Start();
            Music.SetLevel(0.5f);
            Music.Intensity = 0f;
            Music.SetMode(MusicMode.Menu);
            Autotest.TryStart(this);
        }

        // the template scene's own camera / light / volume would fight ours
        void DisableSceneDefaults()
        {
            foreach (var c in FindObjectsByType<Camera>(FindObjectsSortMode.None)) if (!c.transform.IsChildOf(transform)) c.gameObject.SetActive(false);
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (!l.transform.IsChildOf(transform)) l.gameObject.SetActive(false);
            foreach (var v in FindObjectsByType<Volume>(FindObjectsSortMode.None)) if (!v.transform.IsChildOf(transform)) v.enabled = false;
            foreach (var a in FindObjectsByType<AudioListener>(FindObjectsSortMode.None)) if (!a.transform.IsChildOf(transform)) a.enabled = false;
        }

        public void After(float t, Action fn) => timers.Add((t, fn));

        // ---------------------------------------------------------- run lifecycle
        /// <summary>Start a run with the current Run configuration (set by the run setup screen).</summary>
        public void StartRun()
        {
            State = GState.Play;
            Wave = 0;
            RunTime = 0;
            stats = new Stats();
            timers.Clear();
            slowmoT = 0;
            hintMana = hintBig = hintDash = false;
            clickBlock = 2;

            MageBlade.Enemies.Reset();
            Enemies.Clear();
            Projectiles.Reset();
            Upgrades.Reset();
            Waves.Reset();
            FX.Reset();
            UI.Reset();
            UI.ClearUpgradeState();
            UI.ShowOverlay(null);
            Player.Reset();
            Run.Begin();                 // Sanctum bonuses + Blade Form + starting boons
            Player.ApplyFormLook();
            Player.SetViewActive(true);
            CameraRig.Snap();
            World.BossMood(false);

            Music.Intensity = 0.3f;
            Music.SetLevel(1);
            Music.SetMode(MusicMode.Combat, true);   // the score starts from bar 1 each run
            Waves.Start(1);
            UI.Hint(GameInput.UsingPad ? "Slash with X — sword hits build MANA" : "Slash with LMB — sword hits build MANA", 5);
        }

        /// <summary>Restart with the same mode / form / heat (counts the abandoned run).</summary>
        public void RestartRun()
        {
            if (State == GState.Play || State == GState.Pause || State == GState.Upgrade) Run.Finish(false);
            Run.Configure(Run.Mode, Run.FormId, Run.HeatLv);
            StartRun();
        }

        /// <summary>Leave the arena for the main menu (an unfinished run still pays out its embers).</summary>
        public void QuitToMenu()
        {
            if (State == GState.Play || State == GState.Pause || State == GState.Upgrade) Run.Finish(false);
            timers.Clear();
            slowmoT = 0;
            MageBlade.Enemies.Reset();
            Enemies.Clear();
            Projectiles.Reset();
            Waves.Reset();
            FX.Reset();
            UI.Reset();
            UI.ClearUpgradeState();
            Player.SetViewActive(false);
            World.BossMood(false);
            State = GState.Title;
            Music.Intensity = 0f;
            Music.SetLevel(0.5f);
            Music.SetMode(MusicMode.Menu);
            UI.ShowOverlay("title");
        }

        public void OnWaveCleared()
        {
            if (State != GState.Play || !Player.alive) return;
            Run.WavesCleared++;
            if (Waves.IsFinal(Wave)) return; // the final boss has its own victory path
            SFX.WaveClear();
            UI.Banner("WAVE CLEARED", M.Hex("#7dff9a"), 1.4f);
            int heal = Mathf.RoundToInt(20 * Run.WaveHealMult);
            Player.Heal(heal);
            FX.Text(Player.x, Player.y - 28, "+" + heal, M.Hex("#7dff9a"), 16);
            FX.Ring(Player.x, Player.y, 60, M.Hex("#7dff9a"), 0.5f, 4);
            After(1.2f, ShowUpgradeChoice);
        }

        List<Upgrade> currentPicks;

        void ShowUpgradeChoice()
        {
            if (State != GState.Play || !Player.alive) return;
            currentPicks = Upgrades.Roll(Run.BoonChoices);
            if (currentPicks.Count == 0) { AfterBoon(); return; }
            State = GState.Upgrade;
            UI.ShowUpgrades(currentPicks, OnBoonPicked, "CHOOSE A BOON", true);
        }

        /// <summary>Spend a reroll on the current boon offer.</summary>
        public void Reroll()
        {
            if (State != GState.Upgrade || Run.Rerolls <= 0 || currentPicks == null) return;
            Run.Rerolls--;
            SFX.Click();
            currentPicks = Upgrades.Roll(Run.BoonChoices);
            UI.ShowUpgrades(currentPicks, OnBoonPicked, "CHOOSE A BOON", true);
        }

        void OnBoonPicked(Upgrade u)
        {
            currentPicks = null;
            Upgrades.Take(u);
            UI.ClearUpgradeState();
            UI.ShowOverlay(null);
            UI.Banner(u.name, Upgrades.RarityColor(u.rarity), 1.5f);
            FX.Ring(Player.x, Player.y, 70, Upgrades.RarityColor(u.rarity), 0.6f, 5);
            FX.Burst(Player.x, Player.y, Upgrades.RarityColor(u.rarity), 24, 300, 4);
            State = GState.Play;
            clickBlock = 2;
            AfterBoon();
        }

        // Dark Altar bargains after waves 3 and 6 (every 4th wave in Endless)
        bool AltarDue() => Run.Mode == RunMode.Endless ? Wave % 4 == 3 : (Wave == 3 || Wave == 6);

        void AfterBoon()
        {
            if (AltarDue()) After(0.7f, ShowAltar);
            else After(1.0f, () => Waves.Start(Wave + 1));
        }

        void ShowAltar()
        {
            if (State != GState.Play || !Player.alive) return;
            State = GState.Upgrade;
            SFX.Summon();
            UI.ShowUpgrades(Upgrades.RollAltar(), u =>
            {
                Upgrades.Take(u);
                UI.ClearUpgradeState();
                UI.ShowOverlay(null);
                UI.Banner(u.name, Upgrades.RarityColor(Rarity.Altar), 1.5f);
                FX.Ring(Player.x, Player.y, 90, Upgrades.RarityColor(Rarity.Altar), 0.7f, 6);
                FX.Burst(Player.x, Player.y, Upgrades.RarityColor(Rarity.Altar), 30, 340, 4);
                State = GState.Play;
                clickBlock = 2;
                After(1.0f, () => Waves.Start(Wave + 1));
            }, "THE DARK ALTAR", false);
        }

        public void OnBossDeath()
        {
            slowmoT = 1.4f;
            Music.Intensity = 0.15f;
            // Endless continues with the combat score; a final victory falls silent for the sting
            Music.SetMode(Waves.IsFinal(Wave) ? MusicMode.None : MusicMode.Combat);
            World.BossMood(false);
            if (!Waves.IsFinal(Wave)) return; // Endless: the wave-clear flow continues the run
            After(2.4f, () =>
            {
                if (State != GState.Play) return;
                State = GState.Win;
                SFX.WaveClear();
                int e = Run.Finish(true);
                UI.ShowWin(e);
                Music.SetLevel(0.5f);
                Music.Sting(true);
                Music.SetMode(MusicMode.Menu);
            });
        }

        public void OnPlayerDeath()
        {
            slowmoT = 1.0f;
            Music.SetMode(MusicMode.None);
            After(1.8f, () =>
            {
                State = GState.Dead;
                int e = Run.Finish(false);
                UI.ShowDeath(e);
                Music.SetLevel(0.4f);
                Music.Sting(false);
                Music.SetMode(MusicMode.Menu);
            });
        }

        public void Pause()
        {
            if (State != GState.Play) return;
            State = GState.Pause;
            UI.ShowPause();
            Music.SetLevel(0.35f);
        }

        public void Unpause()
        {
            if (State != GState.Pause) return;
            State = GState.Play;
            clickBlock = 2;
            UI.ShowOverlay(null);
            Music.SetLevel(1);
        }

        void OnApplicationFocus(bool focus)
        {
            if (!focus && State == GState.Play && !Application.isEditor) Pause();
        }

        // ---------------------------------------------------------- frame
        void Update()
        {
            float realDt = Mathf.Min(0.033f, Time.unscaledDeltaTime);

            // hitstop: world nearly freezes for a few frames
            float dt = realDt;
            if (FX.HitstopT > 0) { FX.HitstopT -= realDt; dt = realDt * 0.05f; }
            if (slowmoT > 0) { slowmoT -= realDt; dt *= 0.3f; }

            GameInput.BlockGameplayClick = clickBlock > 0;
            if (clickBlock > 0) clickBlock--;
            GameInput.Update(CameraRig.Cam);

            Gfx.Begin();
            float visDt = dt;
            switch (State)
            {
                case GState.Play:
                    Step(dt, realDt);
                    break;
                case GState.Upgrade:
                    UI.HandleUpgradeKeys();
                    visDt = dt * 0.2f;
                    FX.Update(visDt, realDt);
                    Player.TickViewOnly(visDt);
                    CameraRig.Follow(realDt);
                    break;
                case GState.Title:
                    World.Update(dt);
                    FX.Update(dt, realDt);
                    CameraRig.Title(realDt);
                    break;
                default:
                    visDt = dt * 0.4f;
                    FX.Update(visDt, realDt);
                    if (State == GState.Pause) visDt = 0f;
                    MageBlade.Enemies.TickCorpsesOnly(visDt);
                    if (!Player.alive) Player.Update(visDt);
                    CameraRig.Follow(realDt * 0.5f);
                    World.Update(visDt);
                    break;
            }
            // particles/trails follow game time (frozen in pause, crawling during hitstop)
            Time.timeScale = State == GState.Pause ? 0f : Mathf.Clamp(visDt / Mathf.Max(1e-4f, realDt), 0f, 1f);

            if (GameInput.PauseJust)
            {
                if (State == GState.Play) Pause();
                else if (State == GState.Pause) Unpause();
            }

            // immediate-mode ground fx
            Waves.Draw();
            MageBlade.Enemies.Draw();
            Projectiles.Draw();
            if (State != GState.Title) Player.Draw();
            FX.Draw();
            Gfx.End();

            Music.Update(realDt);
            PostFX.Update(realDt, State == GState.Play);
            UI.Update(realDt, dt, State);
        }

        void Step(float dt, float realDt)
        {
            RunTime += dt;
            for (int i = timers.Count - 1; i >= 0; i--)
            {
                var (t, fn) = timers[i];
                t -= dt;
                if (t <= 0) { timers.RemoveAt(i); fn(); }
                else timers[i] = (t, fn);
            }

            World.Update(dt);
            Player.Update(dt);
            MageBlade.Enemies.Update(dt);
            Projectiles.Update(dt);
            Waves.Update(dt);
            FX.Update(dt, realDt);
            CameraRig.Follow(dt);

            if (!hintMana && Player.mana >= 20) { hintMana = true; UI.Hint("Mana ready — RMB to cast BLADE WAVE", 4.5f); }
            if (!hintBig && Player.mana >= 50) { hintBig = true; UI.Hint("Q — Frost Nova around you   ·   E — Skyfall at your cursor", 5); }
            if (!hintDash && Wave == 2) { hintDash = true; UI.Hint("SPACE to dash — you are invulnerable while dashing", 4.5f); }
        }

        void OnDestroy()
        {
            if (I == this) { I = null; Time.timeScale = 1f; Cursor.visible = true; }
        }
    }
}
