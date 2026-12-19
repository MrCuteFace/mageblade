// ============================================================
// Meta.cs — everything that makes runs different from each other:
// Sanctum upgrades (permanent, bought with Embers), Blade Forms
// (starting builds), Heat (opt-in difficulty with better rewards),
// run modes (Standard / Endless / Daily), and the per-run state.
// ============================================================
using System;
using System.Collections.Generic;
using UnityEngine;

namespace MageBlade
{
    public enum RunMode { Standard, Endless, Daily }

    public class SanctumUpgrade
    {
        public string id, name, desc, icon;
        public int maxLevel;
        public Func<int, int> cost;          // cost of buying level (current+1)
    }

    public class BladeForm
    {
        public string id, name, desc, icon;
        public int cost;
        public Color tint;
        public string[] startBoons;
        public Action<Mods> apply;
    }

    public class HeatLevel { public string name, desc; }

    public static class Meta
    {
        // ------------------------------------------------------------ Sanctum
        public static readonly SanctumUpgrade[] Sanctum =
        {
            new SanctumUpgrade { id = "vigor", name = "Vigor", icon = "heart", maxLevel = 5, cost = l => 40 + 40 * l,
                desc = "+10 max health per rank." },
            new SanctumUpgrade { id = "edge", name = "Keen Edge", icon = "sword", maxLevel = 5, cost = l => 50 + 50 * l,
                desc = "+6% sword damage per rank." },
            new SanctumUpgrade { id = "arcana", name = "Arcana", icon = "orb", maxLevel = 5, cost = l => 50 + 50 * l,
                desc = "+6% spell damage per rank." },
            new SanctumUpgrade { id = "reservoir", name = "Reservoir", icon = "gem", maxLevel = 3, cost = l => 40 + 40 * l,
                desc = "Start each run with +15 mana per rank." },
            new SanctumUpgrade { id = "fleet", name = "Fleetfoot", icon = "chevrons", maxLevel = 3, cost = l => 60 + 60 * l,
                desc = "Dash recharges 7% faster per rank." },
            new SanctumUpgrade { id = "fortune", name = "Fortune", icon = "shard", maxLevel = 3, cost = l => 80 + 80 * l,
                desc = "+1 boon reroll per run, per rank." },
            new SanctumUpgrade { id = "tithe", name = "Ember Tithe", icon = "flame", maxLevel = 3, cost = l => 100 + 100 * l,
                desc = "+10% Embers earned per rank." },
            new SanctumUpgrade { id = "insight", name = "Insight", icon = "steps", maxLevel = 1, cost = l => 400,
                desc = "Boon choices show 4 options instead of 3." },
            new SanctumUpgrade { id = "wind", name = "Second Wind", icon = "drop", maxLevel = 1, cost = l => 500,
                desc = "Once per run, survive a fatal blow at 40% health." },
        };

        public static SanctumUpgrade SanctumById(string id) => Array.Find(Sanctum, s => s.id == id);

        // ------------------------------------------------------------ Blade Forms
        public static readonly BladeForm[] Forms =
        {
            new BladeForm { id = "arcblade", name = "Arcblade", icon = "sword", cost = 0, tint = M.Hex("#9a7aff"),
                desc = "The balanced battle mage.", startBoons = new string[0], apply = m => { } },
            new BladeForm { id = "stormcaller", name = "Stormcaller", icon = "bolt", cost = 250, tint = M.Hex("#ffd76a"),
                desc = "Starts with <b>Static Edge</b> and <b>Storm Conduit</b>.\n<color=#ff8a8a>-20 max health.</color>",
                startBoons = new[] { "static", "conduit" }, apply = m => { Player.maxHp -= 20; Player.hp = Player.maxHp; } },
            new BladeForm { id = "frostwarden", name = "Frostwarden", icon = "snow", cost = 300, tint = M.Hex("#8fdcff"),
                desc = "Starts with <b>Winter's Grasp</b> and <b>Shatterpoint</b>.\n<color=#ff8a8a>-8% move speed.</color>",
                startBoons = new[] { "winters", "shatter" }, apply = m => m.speed -= 0.08f },
            new BladeForm { id = "cinderdancer", name = "Cinderdancer", icon = "flame", cost = 300, tint = M.Hex("#ff8a4a"),
                desc = "Starts with <b>Cinder Step</b> and <b>Third Step</b>.\n<color=#ff8a8a>-20 max mana.</color>",
                startBoons = new[] { "ignite", "thirddash" }, apply = m => { Player.maxMana -= 20; } },
            new BladeForm { id = "bloodsworn", name = "Bloodsworn", icon = "candle", cost = 400, tint = M.Hex("#ff4a6a"),
                desc = "Starts with <b>Blood Ritual</b> and <b>Siphoning Edge</b>.\n<color=#7dff9a>+30 max health.</color> <color=#ff8a8a>-25% mana from hits.</color>",
                startBoons = new[] { "blood", "siphon" }, apply = m => { Player.maxHp += 30; Player.hp = Player.maxHp; m.manaGain -= 2; } },
        };

        public static BladeForm FormById(string id) => Array.Find(Forms, f => f.id == id) ?? Forms[0];

        // ------------------------------------------------------------ Heat
        // each level adds its rule on top of all lower levels
        public static readonly HeatLevel[] Heat =
        {
            new HeatLevel { name = "Hardened", desc = "Enemies have +15% health." },
            new HeatLevel { name = "Veterans", desc = "Every wave brings an extra elite." },
            new HeatLevel { name = "Frenzied", desc = "Enemies move 10% faster." },
            new HeatLevel { name = "Keen Eyes", desc = "Enemy projectiles fly 20% faster." },
            new HeatLevel { name = "Cursed Elites", desc = "Every elite carries a curse from wave 1." },
            new HeatLevel { name = "Tyrant", desc = "The Hollow King has +30% health and moves faster." },
            new HeatLevel { name = "Scant Mercy", desc = "Healing after each wave is halved." },
            new HeatLevel { name = "Narrow Fate", desc = "One fewer boon is offered." },
            new HeatLevel { name = "Ironhide", desc = "Enemies have a further +25% health." },
            new HeatLevel { name = "Overrun", desc = "Waves contain 40% more enemies." },
        };
    }

    // ================================================================ per-run state
    public static class Run
    {
        public static RunMode Mode = RunMode.Standard;
        public static string FormId = "arcblade";
        public static int HeatLv;
        public static int Seed;
        public static System.Random Rng = new System.Random();   // run structure (waves, boons, altars, affixes)

        public static int Rerolls;
        public static bool SecondWindReady, PhoenixReady;
        public static float EmberMult = 1f, AltarHpMult = 1f;
        public static int ElitesSlain, WavesCleared;
        public static bool BossSlain;
        public static int EmbersAwarded;
        public static bool Ended;
        public static readonly List<string> UnlockNotes = new List<string>();   // shown on the results screen

        public static bool H(int lv) => HeatLv >= lv;
        public static float R() => (float)Rng.NextDouble();
        public static int RI(int a, int bInclusive) => Rng.Next(a, bInclusive + 1);
        public static T Pick<T>(IList<T> list) => list[Rng.Next(list.Count)];

        public static float EnemyHpMult => (H(1) ? 1.15f : 1f) * (H(9) ? 1.25f : 1f) * AltarHpMult;
        public static float EnemySpeedMult => H(3) ? 1.1f : 1f;
        public static float ShotSpeedMult => H(4) ? 1.2f : 1f;
        public static float WaveHealMult => H(7) ? 0.5f : 1f;
        public static int BoonChoices => (Profile.Level("insight") > 0 ? 4 : 3) - (H(8) ? 1 : 0);
        public static float WaveSizeMult => H(10) ? 1.4f : 1f;

        public static int TodaySeed => int.Parse(DateTime.Now.ToString("yyyyMMdd"));

        /// <summary>Configure a run. Daily runs derive form + heat from the date.</summary>
        public static void Configure(RunMode mode, string form, int heat)
        {
            Mode = mode;
            if (mode == RunMode.Daily)
            {
                Seed = TodaySeed;
                var r = new System.Random(Seed);
                FormId = Meta.Forms[r.Next(Meta.Forms.Length)].id;
                HeatLv = 2 + r.Next(4);
            }
            else
            {
                Seed = Environment.TickCount;
                FormId = form;
                HeatLv = heat;
            }
            Rng = new System.Random(Seed);
        }

        /// <summary>Called by Game.StartRun after Player.Reset.</summary>
        public static void Begin()
        {
            Ended = false;
            ElitesSlain = 0; WavesCleared = 0; BossSlain = false; EmbersAwarded = 0;
            EmberMult = 1f + 0.2f * HeatLv + 0.1f * Profile.Level("tithe") + (Mode == RunMode.Daily ? 0.5f : 0f);
            AltarHpMult = 1f;
            Rerolls = Profile.Level("fortune");
            SecondWindReady = Profile.Level("wind") > 0;
            PhoenixReady = true;

            // permanent Sanctum bonuses
            var m = Player.mods;
            Player.maxHp += 10 * Profile.Level("vigor");
            m.meleeDmg += 0.06f * Profile.Level("edge");
            m.spellDmg += 0.06f * Profile.Level("arcana");
            m.dashCd *= Mathf.Pow(0.93f, Profile.Level("fleet"));
            Player.mana = Mathf.Min(Player.maxMana, Player.mana + 15 * Profile.Level("reservoir"));

            // Blade Form: stat tweaks + free starting boons
            var form = Meta.FormById(FormId);
            form.apply(m);
            foreach (var id in form.startBoons)
            {
                var u = Array.Find(Upgrades.All, x => x.id == id);
                if (u != null) { Upgrades.Taken.Add(u.id); u.apply(m); }
            }
            Player.hp = Player.maxHp;
            Player.mana = Mathf.Min(Player.mana, Player.maxMana);
        }

        public static int EmbersForRun()
        {
            float b = Game.stats.kills * 1 + WavesCleared * 5 + ElitesSlain * 3 + (BossSlain ? 60 : 0);
            return Mathf.RoundToInt(b * EmberMult);
        }

        /// <summary>Award embers + records once per run. Returns the embers earned.</summary>
        public static int Finish(bool win)
        {
            if (Ended) return EmbersAwarded;
            Ended = true;
            int e = EmbersForRun();
            EmbersAwarded = e;
            var d = Profile.D;
            bool endlessBefore = Profile.EndlessUnlocked;
            int heatBefore = Profile.MaxHeat;
            UnlockNotes.Clear();
            d.embers += e; d.lifetimeEmbers += e;
            d.runs++;
            d.totalKills += Game.stats.kills;
            if (BossSlain) d.bossKills++;
            if (Mode == RunMode.Standard || Mode == RunMode.Daily)
                d.bestWave = Mathf.Max(d.bestWave, Game.Wave);
            if (Mode == RunMode.Endless) d.bestEndlessWave = Mathf.Max(d.bestEndlessWave, Game.Wave);
            if (win)
            {
                d.wins++;
                if (Mode == RunMode.Standard) d.highestHeatCleared = Mathf.Max(d.highestHeatCleared, HeatLv);
                if (d.bestWinTime <= 0 || Game.RunTime < d.bestWinTime) d.bestWinTime = Game.RunTime;
            }
            if (Mode == RunMode.Daily)
            {
                string today = TodaySeed.ToString();
                if (d.dailyDate != today) { d.dailyDate = today; d.dailyBestWave = 0; d.dailyBestTime = 0; }
                bool better = Game.Wave > d.dailyBestWave || (win && (d.dailyBestTime <= 0 || Game.RunTime < d.dailyBestTime));
                if (better) { d.dailyBestWave = Mathf.Max(d.dailyBestWave, Game.Wave); if (win) d.dailyBestTime = Game.RunTime; }
            }
            if (!endlessBefore && Profile.EndlessUnlocked) UnlockNotes.Add("Endless mode unlocked");
            if (Profile.MaxHeat > heatBefore) UnlockNotes.Add("Heat " + Profile.MaxHeat + " unlocked");
            Profile.Save();
            return e;
        }
    }
}
