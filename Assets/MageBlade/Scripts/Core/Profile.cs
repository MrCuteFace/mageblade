// ============================================================
// Profile.cs — persistent meta progression (embers, sanctum
// upgrades, unlocked forms, heat records, run records).
// Stored as JSON in PlayerPrefs.
// ============================================================
using System;
using System.Collections.Generic;
using UnityEngine;

namespace MageBlade
{
    [Serializable]
    public class ProfileData
    {
        public int embers;
        public int lifetimeEmbers;
        public int runs, wins, bossKills, totalKills;
        public int bestWave;               // standard mode
        public int bestEndlessWave;
        public float bestWinTime;          // seconds, 0 = none
        public int highestHeatCleared = -1;
        public List<string> upgradeIds = new List<string>();
        public List<int> upgradeLevels = new List<int>();
        public List<string> forms = new List<string> { "arcblade" };
        public List<string> boonsSeen = new List<string>();
        public string lastForm = "arcblade";
        public int lastHeat;
        public string dailyDate = "";
        public int dailyBestWave;
        public float dailyBestTime;
    }

    public static class Profile
    {
        public static ProfileData D = new ProfileData();
        static string Key = "mb_profile_v1";

        /// <summary>The -mbauto verification run uses its own slot so it never touches real progress.</summary>
        public static void UseTestSlot() => Key = "mb_profile_autotest";

        public static void Load()
        {
            try
            {
                var json = PlayerPrefs.GetString(Key, "");
                D = string.IsNullOrEmpty(json) ? new ProfileData() : JsonUtility.FromJson<ProfileData>(json) ?? new ProfileData();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[MageBlade] profile reset: " + e.Message);
                D = new ProfileData();
            }
            if (!D.forms.Contains("arcblade")) D.forms.Add("arcblade");
        }

        public static void Save()
        {
            PlayerPrefs.SetString(Key, JsonUtility.ToJson(D));
            PlayerPrefs.Save();
        }

        public static int Level(string upgradeId)
        {
            int i = D.upgradeIds.IndexOf(upgradeId);
            return i < 0 ? 0 : D.upgradeLevels[i];
        }

        public static void SetLevel(string upgradeId, int lv)
        {
            int i = D.upgradeIds.IndexOf(upgradeId);
            if (i < 0) { D.upgradeIds.Add(upgradeId); D.upgradeLevels.Add(lv); }
            else D.upgradeLevels[i] = lv;
        }

        public static bool HasForm(string id) => D.forms.Contains(id);

        public static void MarkSeen(string boonId)
        {
            if (!D.boonsSeen.Contains(boonId)) D.boonsSeen.Add(boonId);
        }

        public static bool EndlessUnlocked => D.bestWave >= 10 || D.wins > 0;
        public static int MaxHeat => Mathf.Clamp(D.highestHeatCleared + 1, 0, Meta.Heat.Length);

        public static void ResetAll()
        {
            D = new ProfileData();
            Save();
        }
    }
}
