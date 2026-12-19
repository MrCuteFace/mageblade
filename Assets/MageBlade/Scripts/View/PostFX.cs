// ============================================================
// PostFX.cs — URP post-processing stack (bloom, ACES, grading,
// vignette) plus game-driven pulses: chromatic aberration on
// hits and the original's low-health red vignette.
// ============================================================
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace MageBlade
{
    public static class PostFX
    {
        static Volume volume;
        static Bloom bloom;
        static Vignette vignette;
        static ChromaticAberration chroma;
        static ColorAdjustments color;
        static float hurtPulse;

        public static void Init(Transform parent)
        {
            var go = new GameObject("PostFX");
            go.transform.SetParent(parent, false);
            volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 100;
            var p = ScriptableObject.CreateInstance<VolumeProfile>();
            volume.sharedProfile = p;

            var tm = p.Add<Tonemapping>(true);
            tm.mode.Override(TonemappingMode.ACES);

            bloom = p.Add<Bloom>(true);
            bloom.threshold.Override(0.85f);
            bloom.intensity.Override(1.35f);
            bloom.scatter.Override(0.72f);
            bloom.tint.Override(M.Hex("#e8deff"));
            bloom.highQualityFiltering.Override(true);

            color = p.Add<ColorAdjustments>(true);
            color.postExposure.Override(0.45f);
            color.contrast.Override(18f);
            color.saturation.Override(6f);

            var lgg = p.Add<LiftGammaGain>(true);
            lgg.lift.Override(new Vector4(0.98f, 0.95f, 1.06f, -0.02f));
            lgg.gain.Override(new Vector4(1.03f, 1.0f, 0.97f, 0f));

            vignette = p.Add<Vignette>(true);
            vignette.intensity.Override(0.36f);
            vignette.smoothness.Override(0.45f);
            vignette.color.Override(Color.black);

            chroma = p.Add<ChromaticAberration>(true);
            chroma.intensity.Override(0.05f);

            var grain = p.Add<FilmGrain>(true);
            grain.type.Override(FilmGrainLookup.Thin1);
            grain.intensity.Override(0.12f);
        }

        public static void HurtPulse() => hurtPulse = Settings.Flashes ? 1f : 0.3f;

        public static void Update(float realDt, bool playing)
        {
            if (volume == null) return;
            hurtPulse = Mathf.Max(0, hurtPulse - realDt * 3f);
            chroma.intensity.value = 0.05f + hurtPulse * 0.6f + FX.Trauma * 0.25f;

            bool low = playing && Player.alive && Player.hp / Player.maxHp < 0.3f;
            float pulse = low ? 0.14f + 0.08f * Mathf.Sin(Time.unscaledTime * 1000f / 220f) : 0f;
            vignette.color.value = Color.Lerp(Color.black, M.Hex("#a01428"), low ? 0.85f : hurtPulse * 0.6f);
            vignette.intensity.value = 0.36f + pulse * 1.4f + hurtPulse * 0.12f;
            bloom.intensity.value = 1.35f + FX.Flash * 2f;
        }
    }
}
