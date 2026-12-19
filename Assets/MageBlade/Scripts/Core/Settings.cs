// ============================================================
// Settings.cs — player options, persisted in PlayerPrefs.
// ============================================================
using UnityEngine;

namespace MageBlade
{
    public static class Settings
    {
        // audio defaults were lowered in settings v2 (the mix was too loud out of the box)
        public static float Master = 0.7f, MusicVol = 0.7f, SfxVol = 0.8f;
        // per-category effect volumes, applied on top of SfxVol
        public static float CombatVol = 1f, SpellVol = 1f, EnemyVol = 1f, UiVol = 1f;
        const int Version = 2;
        public static float Shake = 1f;            // 0..1 multiplier on screen shake
        public static bool Flashes = true;          // full-screen flashes / chromatic pulses
        public static bool DamageNumbers = true;
        public static bool Fullscreen = true;
        public static bool VSync = true;
        public static int ResIndex = -1;            // index into Screen.resolutions, -1 = native

        const string K = "mb_settings_";

        public static void Load()
        {
            // saved before v2: keep the player's other options but move to the new, quieter audio defaults
            if (PlayerPrefs.GetInt(K + "ver", 1) >= Version)
            {
                Master = PlayerPrefs.GetFloat(K + "master", Master);
                MusicVol = PlayerPrefs.GetFloat(K + "music", MusicVol);
                SfxVol = PlayerPrefs.GetFloat(K + "sfx", SfxVol);
            }
            CombatVol = PlayerPrefs.GetFloat(K + "combat", CombatVol);
            SpellVol = PlayerPrefs.GetFloat(K + "spells", SpellVol);
            EnemyVol = PlayerPrefs.GetFloat(K + "enemies", EnemyVol);
            UiVol = PlayerPrefs.GetFloat(K + "ui", UiVol);
            Shake = PlayerPrefs.GetFloat(K + "shake", Shake);
            Flashes = PlayerPrefs.GetInt(K + "flashes", 1) == 1;
            DamageNumbers = PlayerPrefs.GetInt(K + "dmgnum", 1) == 1;
            Fullscreen = PlayerPrefs.GetInt(K + "fullscreen", Screen.fullScreen ? 1 : 0) == 1;
            VSync = PlayerPrefs.GetInt(K + "vsync", 1) == 1;
            ResIndex = PlayerPrefs.GetInt(K + "res", -1);
        }

        public static void Save()
        {
            PlayerPrefs.SetFloat(K + "master", Master);
            PlayerPrefs.SetFloat(K + "music", MusicVol);
            PlayerPrefs.SetFloat(K + "sfx", SfxVol);
            PlayerPrefs.SetFloat(K + "combat", CombatVol);
            PlayerPrefs.SetFloat(K + "spells", SpellVol);
            PlayerPrefs.SetFloat(K + "enemies", EnemyVol);
            PlayerPrefs.SetFloat(K + "ui", UiVol);
            PlayerPrefs.SetInt(K + "ver", Version);
            PlayerPrefs.SetFloat(K + "shake", Shake);
            PlayerPrefs.SetInt(K + "flashes", Flashes ? 1 : 0);
            PlayerPrefs.SetInt(K + "dmgnum", DamageNumbers ? 1 : 0);
            PlayerPrefs.SetInt(K + "fullscreen", Fullscreen ? 1 : 0);
            PlayerPrefs.SetInt(K + "vsync", VSync ? 1 : 0);
            PlayerPrefs.SetInt(K + "res", ResIndex);
            PlayerPrefs.Save();
        }

        public static string ResolutionLabel()
        {
            var rs = Screen.resolutions;
            if (ResIndex < 0 || ResIndex >= rs.Length) return "Native";
            return rs[ResIndex].width + " × " + rs[ResIndex].height;
        }

        public static void CycleResolution(int dir)
        {
            var rs = Screen.resolutions;
            if (rs.Length == 0) return;
            ResIndex += dir;
            if (ResIndex < -1) ResIndex = rs.Length - 1;
            if (ResIndex >= rs.Length) ResIndex = -1;
        }

        /// <summary>Apply display settings (audio is read live by SFX/Music).</summary>
        public static void ApplyDisplay()
        {
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            if (Application.isEditor) return;
            var mode = Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
            var rs = Screen.resolutions;
            if (ResIndex >= 0 && ResIndex < rs.Length)
                Screen.SetResolution(rs[ResIndex].width, rs[ResIndex].height, mode);
            else if (Fullscreen)
                Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, mode);
            else
                Screen.SetResolution(1600, 900, mode);
        }
    }
}
