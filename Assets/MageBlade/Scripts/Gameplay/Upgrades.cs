// ============================================================
// Upgrades.cs — the boon pool. Weighted toward upgrades that
// change *how* you play rather than flat number bumps.
// ============================================================
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MageBlade
{
    public enum Rarity { Common, Rare, Epic, Legendary, Altar }

    public class Upgrade
    {
        public string id, name, desc, icon;
        public Rarity rarity;
        public bool repeat;
        public string[] requires;          // legendary: both of these must be owned
        public Action<Mods> apply;
    }

    public static class Upgrades
    {
        public static Color RarityColor(Rarity r)
        {
            switch (r)
            {
                case Rarity.Common: return M.Hex("#8fa2c0");
                case Rarity.Rare: return M.Hex("#58b7ff");
                case Rarity.Epic: return M.Hex("#c97aff");
                case Rarity.Legendary: return M.Hex("#ffcf5a");
                default: return M.Hex("#ff4a6a");
            }
        }
        public static string RarityLabel(Rarity r) => r == Rarity.Altar ? "DARK ALTAR" : r.ToString().ToUpperInvariant();
        static float Weight(Rarity r) => r == Rarity.Common ? 1f : (r == Rarity.Rare ? 0.75f : (r == Rarity.Epic ? 0.5f : 0.9f));

        // desc uses <b>..</b>, which uGUI rich text renders directly
        public static readonly Upgrade[] All =
        {
            // ---- commons: honest stat boosts, repeatable ----
            new Upgrade { id = "whetstone", name = "Whetstone", icon = "sword", rarity = Rarity.Common, repeat = true,
                desc = "Sword damage <b>+25%</b>.", apply = m => m.meleeDmg += 0.25f },
            new Upgrade { id = "focus", name = "Arcane Focus", icon = "orb", rarity = Rarity.Common, repeat = true,
                desc = "Spell damage <b>+25%</b>.", apply = m => m.spellDmg += 0.25f },
            new Upgrade { id = "attuned", name = "Attuned Blade", icon = "gem", rarity = Rarity.Common, repeat = true,
                desc = "Sword hits build <b>+50% mana</b>.", apply = m => m.manaGain += 4 },
            new Upgrade { id = "boots", name = "Windstep Boots", icon = "chevrons", rarity = Rarity.Common, repeat = true,
                desc = "Move speed <b>+12%</b>.", apply = m => m.speed += 0.12f },
            new Upgrade { id = "vital", name = "Vital Core", icon = "heart", rarity = Rarity.Common, repeat = true,
                desc = "<b>+25 max health</b> and heal 25.", apply = m => { Player.maxHp += 25; Player.Heal(25); } },
            new Upgrade { id = "quickdash", name = "Slipstream", icon = "swirl", rarity = Rarity.Common, repeat = true,
                desc = "Dash recharges <b>30% faster</b>.", apply = m => m.dashCd *= 0.7f },

            // ---- rares: new behaviors ----
            new Upgrade { id = "thirddash", name = "Third Step", icon = "steps", rarity = Rarity.Rare,
                desc = "Gain a <b>third dash charge</b>.", apply = m => m.maxDash += 1 },
            new Upgrade { id = "siphon", name = "Siphoning Edge", icon = "drop", rarity = Rarity.Rare,
                desc = "Every sword hit <b>restores 1 health</b>.", apply = m => m.siphon = true },
            new Upgrade { id = "soulshards", name = "Soul Harvest", icon = "shard", rarity = Rarity.Rare,
                desc = "Slain enemies often drop <b>mana shards</b> (+15 mana).", apply = m => m.soulShards = true },
            new Upgrade { id = "twinwave", name = "Twin Wave", icon = "twin", rarity = Rarity.Rare,
                desc = "Blade Wave fires <b>two crescents</b>.", apply = m => m.twinWave = true },
            new Upgrade { id = "winters", name = "Winter's Grasp", icon = "snow", rarity = Rarity.Rare,
                desc = "Frost Nova is <b>50% larger</b> and freezes <b>longer</b>.", apply = m => m.novaPlus = true },
            new Upgrade { id = "conduit", name = "Storm Conduit", icon = "bolt", rarity = Rarity.Rare,
                desc = "Skyfall calls <b>5 bolts</b> instead of 3.", apply = m => m.stormPlus = true },
            new Upgrade { id = "overflow", name = "Mana Overflow", icon = "shield", rarity = Rarity.Rare,
                desc = "Mana gained while full becomes a <b>shield</b> (up to 40).", apply = m => m.overflow = true },

            // ---- epics: build-defining synergies ----
            new Upgrade { id = "echo", name = "Blade Echo", icon = "wave", rarity = Rarity.Epic,
                desc = "Your <b>3rd combo hit</b> launches a free blade wave.", apply = m => m.bladeEcho = true },
            new Upgrade { id = "static", name = "Static Edge", icon = "chain", rarity = Rarity.Epic,
                desc = "Your <b>3rd combo hit</b> chains lightning to nearby enemies.", apply = m => m.staticEdge = true },
            new Upgrade { id = "shatter", name = "Shatterpoint", icon = "crack", rarity = Rarity.Epic,
                desc = "Frozen enemies take <b>double damage</b> from your sword and <b>explode</b> on death.", apply = m => m.shatter = true },
            new Upgrade { id = "frostdash", name = "Hoarfrost Trail", icon = "trail", rarity = Rarity.Epic,
                desc = "Dashing leaves a <b>freezing trail</b> behind you.", apply = m => m.frostDash = true },
            new Upgrade { id = "ignite", name = "Cinder Step", icon = "flame", rarity = Rarity.Epic,
                desc = "Dashing <b>through enemies</b> sets them ablaze.", apply = m => m.igniteDash = true },
            new Upgrade { id = "frenzy", name = "Battle Trance", icon = "fang", rarity = Rarity.Epic,
                desc = "Sword kills grant stacking <b>speed & damage</b> for 4s (max 5).", apply = m => m.frenzyOn = true },
            new Upgrade { id = "blood", name = "Blood Ritual", icon = "candle", rarity = Rarity.Epic,
                desc = "Out of mana? Spells can be paid with <b>health</b> instead.", apply = m => m.bloodRitual = true },

            // ---- expansion: commons ----
            new Upgrade { id = "manafont", name = "Mana Font", icon = "orb", rarity = Rarity.Common, repeat = true,
                desc = "<b>+25 max mana</b>.", apply = m => { Player.maxMana += 25; } },
            new Upgrade { id = "ironskin", name = "Ironskin", icon = "shield", rarity = Rarity.Common, repeat = true,
                desc = "Take <b>12% less damage</b>.", apply = m => m.dmgTaken *= 0.88f },

            // ---- expansion: rares ----
            new Upgrade { id = "phantom", name = "Phantom Step", icon = "trail", rarity = Rarity.Rare,
                desc = "Dashing <b>through enemies</b> deals <b>15 damage</b>.", apply = m => m.phantom = true },
            new Upgrade { id = "echonova", name = "Echoing Nova", icon = "snow", rarity = Rarity.Rare,
                desc = "Frost Nova <b>pulses again</b> a moment later.", apply = m => m.echoNova = true },
            new Upgrade { id = "gale", name = "Piercing Gale", icon = "wave", rarity = Rarity.Rare,
                desc = "Blade Wave is <b>40% larger</b> and flies <b>40% further</b>.", apply = m => m.gale = true },
            new Upgrade { id = "vampspell", name = "Soul Drinker", icon = "drop", rarity = Rarity.Rare,
                desc = "Spell kills <b>restore 3 health</b>.", apply = m => m.vampSpell = true },

            // ---- expansion: epics ----
            new Upgrade { id = "thunderstep", name = "Thunderstep", icon = "bolt", rarity = Rarity.Epic,
                desc = "Ending a dash calls <b>lightning</b> where you land.", apply = m => m.thunderstep = true },
            new Upgrade { id = "orbit", name = "Arcane Orbit", icon = "swirl", rarity = Rarity.Epic,
                desc = "Two <b>spectral blades</b> orbit you, cutting anything they touch.", apply = m => m.orbit = true },
            new Upgrade { id = "glacial", name = "Glacial Wake", icon = "snow", rarity = Rarity.Epic,
                desc = "Blade Wave <b>freezes</b> everything it hits.", apply = m => m.glacial = true },
            new Upgrade { id = "overcharge", name = "Overcharge", icon = "gem", rarity = Rarity.Epic,
                desc = "At <b>full mana</b>, every sword hit launches a free blade wave.", apply = m => m.overcharge = true },

            // ---- legendary duos: appear only when both halves are owned ----
            new Upgrade { id = "tempest", name = "Tempest Crown", icon = "bolt", rarity = Rarity.Legendary, requires = new[] { "static", "conduit" },
                desc = "Every Skyfall bolt <b>chains</b> to 2 more enemies.", apply = m => m.tempest = true },
            new Upgrade { id = "abszero", name = "Absolute Zero", icon = "crack", rarity = Rarity.Legendary, requires = new[] { "shatter", "winters" },
                desc = "Frost Nova deals <b>triple damage</b> to frozen foes; shatter blasts are <b>50% larger</b>.", apply = m => m.absZero = true },
            new Upgrade { id = "phoenix", name = "Phoenix Rite", icon = "flame", rarity = Rarity.Legendary, requires = new[] { "ignite", "blood" },
                desc = "Once per run, a fatal blow instead <b>revives you at 50%</b> in a firestorm.", apply = m => m.phoenix = true },
            new Upgrade { id = "bladestorm", name = "Bladestorm", icon = "twin", rarity = Rarity.Legendary, requires = new[] { "echo", "twinwave" },
                desc = "Blade Echo fires <b>three crescents</b> in a fan.", apply = m => m.bladestorm = true },
        };

        // ---- Dark Altar bargains, offered between some waves ----
        public static readonly Upgrade[] Altar =
        {
            new Upgrade { id = "a_blood", name = "Blood Pact", icon = "candle", rarity = Rarity.Altar,
                desc = "Lose <b>20 max health</b>.\nGain a random <b>Epic</b> boon.", apply = m =>
                {
                    Player.maxHp = Mathf.Max(30, Player.maxHp - 20); Player.hp = Mathf.Min(Player.hp, Player.maxHp);
                    var epic = Pool().Where(u => u.rarity == Rarity.Epic).ToList();
                    if (epic.Count > 0) GrantFree(Run.Pick(epic));
                } },
            new Upgrade { id = "a_tithe", name = "Ember Tithe", icon = "flame", rarity = Rarity.Altar,
                desc = "Enemies gain <b>+12% health</b>.\nEarn <b>+50% Embers</b> this run.", apply = m => { Run.AltarHpMult *= 1.12f; Run.EmberMult += 0.5f; } },
            new Upgrade { id = "a_rest", name = "Respite", icon = "heart", rarity = Rarity.Altar,
                desc = "Restore <b>all health</b>.", apply = m => Player.hp = Player.maxHp },
            new Upgrade { id = "a_gamble", name = "Gambler's Coin", icon = "shard", rarity = Rarity.Altar,
                desc = "Gain <b>two random boons</b>.\nTake <b>25 damage</b>.", apply = m =>
                {
                    for (int i = 0; i < 2; i++) { var p = Pool(); if (p.Count > 0) GrantFree(Run.Pick(p)); }
                    Player.hp = Mathf.Max(1, Player.hp - 25);
                } },
            new Upgrade { id = "a_will", name = "Steady Hand", icon = "steps", rarity = Rarity.Altar,
                desc = "Gain <b>2 boon rerolls</b>.", apply = m => Run.Rerolls += 2 },
        };

        public static List<Upgrade> RollAltar()
        {
            var opts = Altar.ToList();
            var picks = new List<Upgrade>();
            while (picks.Count < 3 && opts.Count > 0) { var u = Run.Pick(opts); opts.Remove(u); picks.Add(u); }
            return picks;
        }

        static void GrantFree(Upgrade u)
        {
            Taken.Add(u.id);
            u.apply(Player.mods);
            Profile.MarkSeen(u.id);
            FX.Text(Player.x, Player.y - 40, u.name, RarityColor(u.rarity), 15);
        }

        public static readonly List<string> Taken = new List<string>();

        public static void Reset() => Taken.Clear();

        // eligible boons: repeatables, unowned ones, and legendaries whose two halves are owned
        static List<Upgrade> Pool() => All.Where(u =>
            (u.repeat || !Taken.Contains(u.id)) &&
            (u.requires == null || u.requires.All(r => Taken.Contains(r)))).ToList();

        // n distinct options, weighted by rarity. Uses the run RNG so Daily runs are identical for everyone.
        public static List<Upgrade> Roll(int n)
        {
            var pool = Pool();
            var picks = new List<Upgrade>();
            // an unlocked legendary is always offered
            var legend = pool.FirstOrDefault(u => u.rarity == Rarity.Legendary);
            if (legend != null) picks.Add(legend);
            while (picks.Count < n && picks.Count < pool.Count)
            {
                float total = 0;
                foreach (var u in pool) if (!picks.Contains(u)) total += Weight(u.rarity);
                if (total <= 0) break;
                float roll = Run.R() * total;
                foreach (var u in pool)
                {
                    if (picks.Contains(u)) continue;
                    roll -= Weight(u.rarity);
                    if (roll <= 0) { picks.Add(u); break; }
                }
            }
            return picks;
        }

        public static void Take(Upgrade u)
        {
            if (u.rarity != Rarity.Altar) Taken.Add(u.id);
            u.apply(Player.mods);
            Profile.MarkSeen(u.id);
            SFX.Upgrade();
        }

        public static string Summary()
        {
            if (Taken.Count == 0) return "<i>No boons yet.</i>";
            var counts = new Dictionary<string, int>();
            var order = new List<string>();
            foreach (var id in Taken)
            {
                if (!counts.ContainsKey(id)) { counts[id] = 0; order.Add(id); }
                counts[id]++;
            }
            return string.Join("   ·   ", order.Select(id =>
            {
                var u = All.First(x => x.id == id);
                return "<b>" + u.name + (counts[id] > 1 ? " ×" + counts[id] : "") + "</b>";
            }));
        }
    }
}
