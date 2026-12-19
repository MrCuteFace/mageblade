// ============================================================
// Audio.cs — procedural sound effects + generative music.
// A port of the original WebAudio synth: every sound is rendered
// at startup from oscillators and filtered noise (no asset files).
// ============================================================
using System.Collections.Generic;
using UnityEngine;

namespace MageBlade
{
    // ---------------- offline synth ----------------
    public class Synth
    {
        public const int SR = 44100;
        public enum Wave { Sine, Square, Saw, Triangle }
        public enum FType { Low, Band, High }

        readonly List<float[]> layers = new List<float[]>();
        float[] buf = new float[1];

        float[] Ensure(float seconds)
        {
            int n = Mathf.CeilToInt(seconds * SR) + 64;
            if (buf.Length < n) System.Array.Resize(ref buf, n);
            return buf;
        }

        static float Env(float t, float attack, float dur, float vol)
        {
            if (t < 0f || t > dur) return 0f;
            if (t < attack) return vol * (t / attack);
            float f = (t - attack) / Mathf.Max(1e-4f, dur - attack);
            return vol * Mathf.Pow(0.0001f / vol, f);
        }

        // RBJ biquad, coefficients refreshed as the cutoff slides
        struct Biquad
        {
            float b0, b1, b2, a1, a2, x1, x2, y1, y2;
            public void Set(FType type, float f, float q)
            {
                f = Mathf.Clamp(f, 10f, SR * 0.45f);
                float w = 2f * Mathf.PI * f / SR, cs = Mathf.Cos(w), sn = Mathf.Sin(w);
                float alpha = sn / (2f * q), a0;
                switch (type)
                {
                    case FType.High:
                        b0 = (1 + cs) / 2; b1 = -(1 + cs); b2 = (1 + cs) / 2; break;
                    case FType.Band:
                        b0 = alpha; b1 = 0; b2 = -alpha; break;
                    default:
                        b0 = (1 - cs) / 2; b1 = 1 - cs; b2 = (1 - cs) / 2; break;
                }
                a0 = 1 + alpha; a1 = -2 * cs; a2 = 1 - alpha;
                b0 /= a0; b1 /= a0; b2 /= a0; a1 /= a0; a2 /= a0;
            }
            public float Run(float x)
            {
                float y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                x2 = x1; x1 = x; y2 = y1; y1 = y;
                return y;
            }
        }

        public Synth Tone(float freq, float dur = 0.2f, Wave type = Wave.Sine, float vol = 0.2f, float slide = 0f,
                          float filter = 0f, FType ft = FType.Low, float attack = 0.005f, float delay = 0f)
        {
            var o = new float[Mathf.CeilToInt((delay + dur + 0.02f) * SR)];
            float phase = 0f;
            var bq = new Biquad();
            if (filter > 0f) bq.Set(ft, filter, 0.707f);
            int start = Mathf.FloorToInt(delay * SR);
            for (int i = start; i < o.Length; i++)
            {
                float t = (i - start) / (float)SR;
                if (t > dur) break;
                float f = slide > 0f ? freq * Mathf.Pow(slide / freq, Mathf.Min(1f, t / dur)) : freq;
                phase += f / SR; phase -= Mathf.Floor(phase);
                float s;
                switch (type)
                {
                    case Wave.Square: s = phase < 0.5f ? 1f : -1f; break;
                    case Wave.Saw: s = 2f * phase - 1f; break;
                    case Wave.Triangle: s = 1f - 4f * Mathf.Abs(phase - 0.5f); break;
                    default: s = Mathf.Sin(phase * 2f * Mathf.PI); break;
                }
                if (filter > 0f) s = bq.Run(s);
                o[i] = s * Env(t, attack, dur, vol);
            }
            layers.Add(o);
            return this;
        }

        public Synth Noise(float dur = 0.2f, float filter = 2000f, float filterSlide = 0f, FType ft = FType.Low,
                           float q = 0.707f, float vol = 0.2f, float attack = 0.004f, float delay = 0f)
        {
            var o = new float[Mathf.CeilToInt((delay + dur + 0.02f) * SR)];
            var bq = new Biquad();
            bq.Set(ft, filter, q);
            int start = Mathf.FloorToInt(delay * SR);
            for (int i = start; i < o.Length; i++)
            {
                float t = (i - start) / (float)SR;
                if (t > dur) break;
                if (filterSlide > 0f && (i & 15) == 0)
                    bq.Set(ft, filter * Mathf.Pow(filterSlide / filter, Mathf.Min(1f, t / dur)), q);
                float s = bq.Run(Random.value * 2f - 1f);
                o[i] = s * Env(t, attack, dur, vol);
            }
            layers.Add(o);
            return this;
        }

        public AudioClip Build(string name)
        {
            int n = 1;
            foreach (var l in layers) n = Mathf.Max(n, l.Length);
            var mix = new float[n];
            foreach (var l in layers)
                for (int i = 0; i < l.Length; i++) mix[i] += l[i];
            for (int i = 0; i < n; i++) mix[i] = (float)System.Math.Tanh(mix[i] * 1.1f); // soft clip
            var clip = AudioClip.Create(name, n, 1, SR, false);
            clip.SetData(mix, 0);
            return clip;
        }
    }

    // ---------------- SFX ----------------
    public static class SFX
    {
        static readonly Dictionary<string, AudioClip[]> clips = new Dictionary<string, AudioClip[]>();
        static readonly Dictionary<string, float> lastPlayed = new Dictionary<string, float>();
        static AudioSource[] pool;
        static int next;
        // effect categories, each with its own volume slider (Settings.*Vol)
        public enum Cat { Combat, Spells, Enemies, Interface }
        static Cat cat;
        static float CatVol(Cat c) => c == Cat.Combat ? Settings.CombatVol : c == Cat.Spells ? Settings.SpellVol
                                    : c == Cat.Enemies ? Settings.EnemyVol : Settings.UiVol;
        public static float Master => Settings.Master * Settings.SfxVol * CatVol(cat);

        // recorded CC0 samples (Kenney), grouped by name without the trailing index
        static readonly Dictionary<string, List<AudioClip>> samples = new Dictionary<string, List<AudioClip>>();

        static void LoadSamples()
        {
            foreach (var c in Resources.LoadAll<AudioClip>("Audio"))
            {
                string key = System.Text.RegularExpressions.Regex.Replace(c.name, @"_?\d+$", "");
                if (!samples.TryGetValue(key, out var l)) samples[key] = l = new List<AudioClip>();
                l.Add(c);
            }
        }

        static bool HasSample(string group) => samples.TryGetValue(group, out var l) && l.Count > 0;

        static void Sample(string group, float vol, float pitchVar = 0.08f)
        {
            if (pool == null || !samples.TryGetValue(group, out var l) || l.Count == 0) return;
            var src = pool[next]; next = (next + 1) % pool.Length;
            src.pitch = 1f + Random.Range(-pitchVar, pitchVar);
            src.PlayOneShot(l[Random.Range(0, l.Count)], vol * Master);
        }

        static Synth N() => new Synth();
        const Synth.Wave SIN = Synth.Wave.Sine, SQR = Synth.Wave.Square, SAW = Synth.Wave.Saw, TRI = Synth.Wave.Triangle;
        const Synth.FType LP = Synth.FType.Low, BP = Synth.FType.Band, HP = Synth.FType.High;

        static void Add(string name, int variants, System.Func<int, Synth> make)
        {
            var arr = new AudioClip[variants];
            for (int i = 0; i < variants; i++) arr[i] = make(i).Build(name + i);
            clips[name] = arr;
        }

        public static void Init(GameObject host)
        {
            pool = new AudioSource[36];
            for (int i = 0; i < pool.Length; i++)
            {
                var s = host.AddComponent<AudioSource>();
                s.playOnAwake = false; s.spatialBlend = 0f;
                pool[i] = s;
            }
            LoadSamples();

            Add("swing0", 3, _ => N().Noise(0.14f, 800 + 900, 250, BP, 1.4f, 0.28f));
            Add("swing1", 3, _ => N().Noise(0.14f, 700 + 900, 250, BP, 1.4f, 0.28f));
            Add("swing2", 3, _ => N().Noise(0.14f, 550 + 900, 250, BP, 1.4f, 0.28f).Noise(0.2f, 500, 120, LP, 0.707f, 0.22f));
            Add("hit", 3, _ => N().Tone(210, 0.1f, TRI, 0.36f, 70).Noise(0.07f, 3600, 700, LP, 0.707f, 0.2f));
            Add("hitHeavy", 2, _ => N().Tone(150, 0.17f, TRI, 0.5f, 42).Noise(0.07f, 3600, 700, LP, 0.707f, 0.3f));
            Add("kill", 3, _ => N().Tone(300, 0.24f, SQR, 0.16f, 48, 900).Noise(0.22f, 1500, 180, LP, 0.707f, 0.26f));
            Add("dash", 2, _ => N().Noise(0.18f, 1400, 4500, BP, 1.2f, 0.24f));
            Add("wave", 1, _ => N().Tone(880, 0.22f, SAW, 0.14f, 240, 2400).Tone(1320, 0.16f, SIN, 0.12f, 340));
            Add("nova", 1, _ => N().Noise(0.5f, 6500, 900, HP, 0.707f, 0.2f).Tone(1900, 0.35f, SIN, 0.14f, 2900).Tone(130, 0.3f, TRI, 0.34f, 55));
            Add("stormCast", 1, _ => N().Tone(420, 0.4f, SAW, 0.09f, 900, 1200));
            Add("strike", 3, _ => N().Noise(0.3f, 5200, 350, LP, 0.707f, 0.4f).Tone(100, 0.35f, TRI, 0.42f, 34).Tone(2400, 0.09f, SQR, 0.07f, 300));
            Add("hurt", 2, _ => N().Tone(190, 0.3f, SAW, 0.36f, 46, 700).Noise(0.16f, 900, 150, LP, 0.707f, 0.3f));
            Add("block", 2, _ => N().Tone(1500, 0.1f, SQR, 0.12f, 900, 3000).Noise(0.08f, 5000, 0, HP, 0.707f, 0.2f));
            Add("fizzle", 1, _ => N().Tone(260, 0.14f, SQR, 0.1f, 130, 1000));
            Add("arrow", 3, _ => N().Noise(0.12f, 2600, 5200, BP, 2f, 0.14f));
            Add("chargeUp", 1, _ => N().Noise(0.55f, 200, 1400, LP, 0.707f, 0.2f));
            Add("slam", 2, _ => N().Tone(90, 0.4f, TRI, 0.5f, 30).Noise(0.35f, 700, 90, LP, 0.707f, 0.4f));
            Add("teleport", 1, _ => N().Tone(700, 0.2f, SIN, 0.14f, 2200).Noise(0.18f, 4000, 0, HP, 0.707f, 0.1f));
            Add("summon", 1, _ => N().Tone(160, 0.5f, SAW, 0.1f, 320, 800));
            Add("freezeHit", 2, _ => N().Tone(2600, 0.12f, SIN, 0.13f, 1300).Noise(0.1f, 7000, 0, HP, 0.707f, 0.14f));
            Add("shatter", 2, _ => N().Noise(0.3f, 6000, 1200, HP, 0.707f, 0.3f).Tone(1800, 0.2f, TRI, 0.16f, 500));
            Add("chain", 2, _ => N().Tone(1600, 0.13f, SQR, 0.09f, 220, 2600).Noise(0.1f, 4500, 0, HP, 0.707f, 0.12f));
            Add("pickup", 1, _ => N().Tone(620, 0.16f, SIN, 0.16f, 1250).Tone(930, 0.2f, SIN, 0.1f, 1860, delay: 0.05f));
            Add("waveClear", 1, _ => N().Tone(523, 0.3f, SIN, 0.16f).Tone(659, 0.3f, SIN, 0.14f, delay: 0.1f).Tone(784, 0.5f, SIN, 0.14f, delay: 0.2f));
            Add("upgrade", 1, _ => N().Tone(440, 0.35f, SIN, 0.18f, 880).Tone(660, 0.45f, SIN, 0.13f, 1320, delay: 0.08f).Noise(0.4f, 6000, 0, HP, 0.707f, 0.08f));
            Add("click", 1, _ => N().Tone(900, 0.06f, SQR, 0.07f, 500, 2000));
            Add("bossRoar", 1, _ => N().Tone(90, 1.2f, SAW, 0.3f, 55, 450).Noise(1.0f, 400, 120, LP, 0.707f, 0.28f).Tone(55, 1.4f, TRI, 0.28f));
            Add("bossDie", 1, _ => N().Tone(220, 1.6f, SAW, 0.24f, 28, 800).Noise(1.4f, 2400, 100, LP, 0.707f, 0.34f));
            Add("playerDie", 1, _ => N().Tone(300, 1.4f, SAW, 0.25f, 40, 900).Tone(150, 1.8f, TRI, 0.3f, 25));
        }

        static bool Gate(string name, float ms)
        {
            float now = Time.realtimeSinceStartup * 1000f;
            if (lastPlayed.TryGetValue(name, out var t) && now - t < ms) return true;
            lastPlayed[name] = now;
            return false;
        }

        static void Play(string name, float vol = 1f, float pitchVar = 0.04f)
        {
            if (pool == null || !clips.TryGetValue(name, out var arr)) return;
            var src = pool[next]; next = (next + 1) % pool.Length;
            src.pitch = 1f + Random.Range(-pitchVar, pitchVar);
            src.PlayOneShot(arr[Random.Range(0, arr.Length)], vol * Master * 0.9f);
        }

        public static void Swing(int step) { cat = Cat.Combat; if (Gate("swing", 40)) return; Play("swing" + step); Sample("kenney_cloth", 0.25f); }
        // sword-hit mix levels: measured ~3 dB quieter than the old punch/slice mix
        // (A/B renders and the measuring script: D:\Unity\Builds\Philip\audio_preview)
        const float HitSynth = 0.75f, HitEdge = 0.62f, HitBody = 0.8f;
        const float HitHeavySynth = 1.1f, HitHeavyMetal = 1.35f, HitHeavyCrack = 0.55f;

        public static void Hit(bool heavy)
        {
            cat = Cat.Combat;
            if (Gate("hit", 30)) return;
            // A blade landing: instant, bright metallic edge + a short tight body, over the synth thump.
            // (Punch/slice samples had slow, soft attacks and read as cutting fruit.)
            if (heavy)
            {
                Play("hitHeavy", HitHeavySynth);
                Sample("impactMetal_heavy", HitHeavyMetal, 0.06f);
                Sample("impactPlate_light", HitHeavyCrack, 0.1f);
            }
            else
            {
                Play("hit", HitSynth);
                Sample("impactMetal_light", HitEdge, 0.1f);
                Sample("impactGeneric_light", HitBody, 0.08f);
            }
        }
        public static void Kill() { cat = Cat.Combat; if (Gate("kill", 50)) return; Play("kill", 0.8f); Sample("impactSoft_heavy", 0.6f); }
        public static void Step() { cat = Cat.Combat; if (Gate("step", 180)) return; Sample("footstep_concrete", 0.18f, 0.12f); }
        // designed sample layers (Tools/Audio/make_sfx.py, CC0 Kenney sources) under the synth:
        // the synth keeps the original character, the sample adds body, texture and a room tail
        const float DashLayer = 0.7f;
        const float WaveSynth = 0.7f, WaveLayer = 0.6f;
        const float NovaSynth = 0.8f, NovaLayer = 0.7f;
        const float StormSynth = 0.7f, StormLayer = 0.6f;
        const float StrikeSynth = 0.8f, StrikeLayer = 0.65f;
        const float ChainLayer = 0.5f, TeleportLayer = 0.55f, SummonLayer = 0.6f;
        const float RoarLayer = 0.8f, BossDieLayer = 0.85f, PlayerDieLayer = 0.75f;
        const float ClickLayer = 0.5f, UpgradeSynth = 0.6f, UpgradeLayer = 0.6f;

        // a dodge is air moving past, so the designed whoosh replaces the old rising synth "zip"
        public static void Dash() { cat = Cat.Spells; if (Gate("dash", 60)) return; if (HasSample("sfx_dash")) Sample("sfx_dash", DashLayer, 0.06f); else Play("dash"); }
        public static void Wave() { cat = Cat.Spells; if (Gate("wave", 50)) return; Play("wave", WaveSynth); Sample("sfx_wave", WaveLayer, 0.05f); }
        public static void Nova() { cat = Cat.Spells; Play("nova", NovaSynth, 0f); Sample("sfx_nova", NovaLayer, 0.03f); }
        public static void StormCast() { cat = Cat.Spells; Play("stormCast", StormSynth); Sample("sfx_stormcast", StormLayer, 0.04f); }
        public static void Strike()
        {
            cat = Cat.Spells;
            if (Gate("strike", 40)) return;
            Play("strike", StrikeSynth);
            // Skyfall drops 3-5 bolts at once: one thunder roll per volley, not a stack of them
            if (!Gate("strikeLayer", 220)) Sample("sfx_strike", StrikeLayer, 0.08f);
        }
        public static void Hurt() { cat = Cat.Combat; if (Gate("hurt", 120)) return; Play("hurt"); Sample("impactPunch_heavy", 0.8f); }
        public static void Block() { cat = Cat.Combat; if (Gate("block", 60)) return; Play("block", 0.7f); Sample("impactMetal_medium", 0.8f); }
        public static void Fizzle() { cat = Cat.Spells; if (Gate("fizzle", 150)) return; Play("fizzle"); }
        public static void Arrow() { cat = Cat.Enemies; if (Gate("arrow", 60)) return; Play("arrow"); }
        public static void ChargeUp() { cat = Cat.Enemies; Play("chargeUp"); }
        public static void Slam() { cat = Cat.Enemies; Play("slam"); Sample("impactPlate_heavy", 0.85f); Sample("impactWood_heavy", 0.5f); }
        public static void Teleport() { cat = Cat.Enemies; if (Gate("teleport", 100)) return; Play("teleport"); Sample("sfx_teleport", TeleportLayer, 0.06f); }
        public static void Summon() { cat = Cat.Enemies; Play("summon"); Sample("sfx_summon", SummonLayer, 0.04f); }
        public static void FreezeHit() { cat = Cat.Combat; if (Gate("freezeHit", 60)) return; Play("freezeHit"); Sample("impactGlass_light", 0.6f); }
        public static void Shatter() { cat = Cat.Combat; if (Gate("shatter", 60)) return; Play("shatter", 0.8f); Sample("impactGlass_heavy", 0.8f); }
        public static void Chain() { cat = Cat.Spells; if (Gate("chain", 70)) return; Play("chain"); Sample("sfx_chain", ChainLayer, 0.1f); }
        public static void Pickup() { cat = Cat.Interface; if (Gate("pickup", 80)) return; Play("pickup"); Sample("kenney_handleCoins", 0.4f); }
        public static void WaveClear() { cat = Cat.Interface; Play("waveClear", 1f, 0f); Sample("impactBell_heavy", 0.45f, 0f); }
        public static void Buy() { cat = Cat.Interface; Play("upgrade", 0.8f, 0f); Sample("kenney_handleCoins", 0.7f); }
        public static void Upgrade() { cat = Cat.Interface; Play("upgrade", UpgradeSynth, 0f); Sample("sfx_upgrade", UpgradeLayer, 0f); }
        public static void Click() { cat = Cat.Interface; if (HasSample("sfx_click")) Sample("sfx_click", ClickLayer, 0.03f); else Play("click", 1f, 0f); }
        public static void BossRoar() { cat = Cat.Enemies; Play("bossRoar", 1f, 0f); Sample("sfx_bossroar", RoarLayer, 0f); }
        public static void BossDie() { cat = Cat.Enemies; Play("bossDie", 1f, 0f); Sample("sfx_bossdie", BossDieLayer, 0f); }
        public static void PlayerDie() { cat = Cat.Combat; Play("playerDie", 1f, 0f); Sample("sfx_playerdie", PlayerDieLayer, 0f); }
    }

    // ---------------- Music ----------------
    // The original score (Tools/Music/compose.py) as streamed tracks:
    //   menu      "Embers of the Arena"
    //   combat    "Steel Feeds the Storm", three sample-aligned stems that fade in
    //             with wave intensity: base (always) · drums · heroic
    //   boss      "The Hollow King"
    //   stings    victory / defeat, ducking the score while they play
    // If the clips are missing, the original generative loop is used instead.
    public enum MusicMode { None, Menu, Combat, Boss }

    public static class Music
    {
        public static float Intensity;
        public static MusicMode Mode { get; private set; } = MusicMode.None;
        static float level = 0.5f;

        class Track
        {
            public AudioSource src;
            public float vol;
            public Track(GameObject host, AudioClip clip, bool loop)
            {
                src = host.AddComponent<AudioSource>();
                src.clip = clip; src.loop = loop; src.playOnAwake = false;
                src.spatialBlend = 0f; src.priority = 0; src.volume = 0f;
            }
        }

        static Track menu, cBase, cDrums, cHero, boss;
        static AudioSource sting;
        static AudioClip victory, defeat;
        static bool hasTracks;
        static float duck = 1f, duckT;

        public static void Init(GameObject host)
        {
            var mc = Resources.Load<AudioClip>("Music/menu");
            var cb = Resources.Load<AudioClip>("Music/combat_base");
            var cd = Resources.Load<AudioClip>("Music/combat_drums");
            var ch = Resources.Load<AudioClip>("Music/combat_heroic");
            var bc = Resources.Load<AudioClip>("Music/boss");
            hasTracks = mc != null && cb != null && cd != null && ch != null && bc != null;
            if (!hasTracks) { Debug.LogWarning("[MageBlade] music tracks missing, using generative music"); Gen.Init(host); return; }
            menu = new Track(host, mc, true);
            cBase = new Track(host, cb, true);
            cDrums = new Track(host, cd, true);
            cHero = new Track(host, ch, true);
            boss = new Track(host, bc, true);
            sting = host.AddComponent<AudioSource>();
            sting.playOnAwake = false; sting.spatialBlend = 0f; sting.priority = 0;
            victory = Resources.Load<AudioClip>("Music/sting_victory");
            defeat = Resources.Load<AudioClip>("Music/sting_defeat");
        }

        public static void Start() { if (!hasTracks) Gen.Start(); }

        /// <summary>Overall music level (menus, pause dimming).</summary>
        public static void SetLevel(float v) => level = v;

        /// <summary>Crossfade to a mode. restart = begin the combat stems from bar 1 (new run).</summary>
        public static void SetMode(MusicMode m, bool restart = false)
        {
            if (!hasTracks) { Mode = m; return; }
            if (m == Mode && !restart) return;
            Mode = m;
            double t = AudioSettings.dspTime + 0.08;
            switch (m)
            {
                case MusicMode.Menu:
                    if (!menu.src.isPlaying) menu.src.PlayScheduled(t);
                    break;
                case MusicMode.Combat:
                    if (restart || !cBase.src.isPlaying)
                        foreach (var tr in new[] { cBase, cDrums, cHero })
                        {
                            tr.src.Stop();
                            tr.vol = 0f;
                            tr.src.PlayScheduled(t);   // same dspTime -> sample-aligned stems
                        }
                    break;
                case MusicMode.Boss:
                    boss.src.Stop();
                    boss.vol = 0f;
                    boss.src.PlayScheduled(t);
                    break;
            }
        }

        public static void Sting(bool win)
        {
            var c = win ? victory : defeat;
            if (!hasTracks || c == null) return;
            sting.clip = c;
            sting.volume = Settings.Master * Settings.MusicVol;
            sting.Play();
            duckT = c.length * 0.85f;
        }

        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }

        /// <summary>Human-readable mixer state (used by the autotest log).</summary>
        public static string Describe()
        {
            if (!hasTracks) return "generative";
            string T(string n, Track t) => n + (t.src.isPlaying ? "▶" : "■") + t.vol.ToString("0.00") + "@" + t.src.timeSamples;
            return "mode=" + Mode + " int=" + Intensity.ToString("0.00") + " | " + T("menu", menu) + " " + T("base", cBase) + " "
                   + T("drums", cDrums) + " " + T("hero", cHero) + " " + T("boss", boss) + " | sting " + (sting.isPlaying ? sting.clip.name : "-");
        }

        public static void Update(float realDt)
        {
            if (!hasTracks) { Gen.Update(realDt, level, Intensity); return; }

            duckT = Mathf.Max(0f, duckT - realDt);
            duck = M.Damp(duck, duckT > 0 ? 0.2f : 1f, duckT > 0 ? 8f : 0.8f, realDt);
            float master = level * Settings.Master * Settings.MusicVol * duck;

            bool combat = Mode == MusicMode.Combat;
            Fade(menu, Mode == MusicMode.Menu ? 0.85f : 0f, master, realDt, 0.7f);
            Fade(boss, Mode == MusicMode.Boss ? 1f : 0f, master, realDt, 1.4f);
            Fade(cBase, combat ? 1f : 0f, master, realDt, 1.2f);
            Fade(cDrums, combat ? Smooth(0.3f, 0.55f, Intensity) : 0f, master, realDt, 0.6f);
            Fade(cHero, combat ? Smooth(0.55f, 0.85f, Intensity) : 0f, master, realDt, 0.5f);

            // release tracks that are silent and not coming back soon
            if (Mode != MusicMode.Menu) StopIfSilent(menu);
            if (Mode != MusicMode.Boss) StopIfSilent(boss);
            if (Mode == MusicMode.Menu || Mode == MusicMode.None)
                foreach (var tr in new[] { cBase, cDrums, cHero }) StopIfSilent(tr);
            if (sting.isPlaying) sting.volume = Settings.Master * Settings.MusicVol;
        }

        static void Fade(Track tr, float target, float master, float dt, float rate)
        {
            tr.vol = M.Damp(tr.vol, target, rate, dt);
            if (Mathf.Abs(tr.vol - target) < 0.002f) tr.vol = target;
            tr.src.volume = tr.vol * master;
        }

        static void StopIfSilent(Track tr)
        {
            if (tr.src.isPlaying && tr.vol <= 0.002f) tr.src.Stop();
        }

        // ---------------- fallback: the original generative loop ----------------
        // Sparse dark loop: a slow bass pulse and an arpeggio that gets busier
        // at higher intensity, plus hats once the fighting starts.
        static class Gen
        {
            static float gain;
            static AudioSource[] pool;
            static int next, step;
            static double nextTime;
            const double StepDur = 60.0 / 110.0 / 2.0;
            static readonly float[] chords = { 55.0f, 43.65f, 65.41f, 49.0f };
            static readonly int[] arpNotes = { 0, 3, 7, 12, 7, 3 };
            static AudioClip[] bass;
            static Dictionary<int, AudioClip> arp;
            static AudioClip hat;
            static bool started;

            public static void Init(GameObject host)
            {
                pool = new AudioSource[20];
                for (int i = 0; i < pool.Length; i++)
                {
                    var s = host.AddComponent<AudioSource>();
                    s.playOnAwake = false; s.spatialBlend = 0f;
                    pool[i] = s;
                }
                bass = new AudioClip[4];
                arp = new Dictionary<int, AudioClip>();
                for (int b = 0; b < 4; b++)
                {
                    float root = chords[b];
                    bass[b] = new Synth().Tone(root, 0.7f, Synth.Wave.Triangle, 0.5f, attack: 0.02f)
                                         .Tone(root * 2, 0.5f, Synth.Wave.Saw, 0.12f, filter: 300).Build("bass" + b);
                    foreach (int semi in new[] { 0, 3, 7, 12 })
                    {
                        float f = root * 4f * Mathf.Pow(2f, semi / 12f);
                        arp[b * 100 + semi] = new Synth().Tone(f, 0.22f, Synth.Wave.Sine, 0.22f, attack: 0.01f)
                                                         .Tone(f * 2f, 0.12f, Synth.Wave.Sine, 0.03f).Build("arp");
                    }
                }
                hat = new Synth().Noise(0.05f, 8000, 0, Synth.FType.High, 0.707f, 1f).Build("hat");
            }

            public static void Start()
            {
                if (started || pool == null) return;
                started = true;
                nextTime = AudioSettings.dspTime + 0.1;
            }

            static void Sched(AudioClip c, double t, float vol)
            {
                var s = pool[next]; next = (next + 1) % pool.Length;
                s.clip = c;
                s.volume = vol * gain * Settings.Master * Settings.MusicVol;
                s.PlayScheduled(t);
            }

            public static void Update(float realDt, float level, float inten)
            {
                if (!started) return;
                gain = M.Damp(gain, level * 0.13f * 4.5f, 1f / 0.8f, realDt);
                double now = AudioSettings.dspTime;
                if (nextTime < now) nextTime = now + 0.05;
                while (nextTime < now + 0.15)
                {
                    int bar = (step / 16) % 4, inBar = step % 16;
                    if (inBar == 0 || (inBar == 10 && inten > 0.3f)) Sched(bass[bar], nextTime, 1f);
                    if (step % 2 == 0 && Random.value < 0.15f + inten * 0.55f)
                        Sched(arp[bar * 100 + M.Choice(arpNotes)], nextTime, 1f);
                    if (inten > 0.25f && inBar % 4 == 2) Sched(hat, nextTime, 0.05f + inten * 0.06f);
                    nextTime += StepDur;
                    step = (step + 1) % 64;
                }
            }
        }
    }
}
