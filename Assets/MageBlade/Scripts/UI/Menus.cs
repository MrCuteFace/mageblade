// ============================================================
// Menus.cs — front-end screens: main menu, run setup (mode, Blade
// Form, Heat), Sanctum (permanent upgrades + form unlocks),
// settings, pause, and the end-of-run results with Ember rewards.
// Screens are rebuilt each time they open so they always reflect
// the current profile. All are mouse- and gamepad-navigable.
// ============================================================
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MageBlade
{
    public static partial class UI
    {
        static readonly Dictionary<string, GameObject> screens = new Dictionary<string, GameObject>();
        static readonly Dictionary<string, Action<Transform>> builders = new Dictionary<string, Action<Transform>>();
        static string current;
        static string settingsReturn = "title";
        static int lastEmbers;
        static bool lastWin;
        static bool confirmReset;

        // run-setup selections
        static RunMode setupMode = RunMode.Standard;
        static string setupForm = "arcblade";
        static int setupHeat;

        static readonly Color Gold = M.Hex("#ffd76a");
        static readonly Color Panel = new Color(0.06f, 0.045f, 0.12f, 0.94f);

        static void BuildMenus()
        {
            MakeScreen("title", new Color(0, 0, 0, 0), BuildTitle);
            MakeScreen("setup", new Color(0.02f, 0.016f, 0.05f, 0.86f), BuildSetup);
            MakeScreen("sanctum", new Color(0.02f, 0.016f, 0.05f, 0.9f), BuildSanctum);
            MakeScreen("settings", new Color(0.02f, 0.016f, 0.05f, 0.9f), BuildSettings);
            MakeScreen("pause", new Color(0.02f, 0.016f, 0.05f, 0.72f), BuildPause);
            MakeScreen("death", new Color(0.02f, 0.016f, 0.05f, 0.78f), t => BuildResults(t, false));
            MakeScreen("win", new Color(0.02f, 0.016f, 0.05f, 0.78f), t => BuildResults(t, true));
        }

        static void MakeScreen(string id, Color bg, Action<Transform> build)
        {
            var ov = Overlay("Screen_" + id, bg);
            var content = new GameObject("Content", typeof(RectTransform));
            content.transform.SetParent(ov.transform, false);
            Stretch((RectTransform)content.transform);
            screens[id] = ov;
            builders[id] = build;
        }

        static void Rebuild(string id)
        {
            var content = screens[id].transform.Find("Content");
            foreach (Transform c in content) UnityEngine.Object.Destroy(c.gameObject);
            builders[id](content);
        }

        public static void ShowOverlay(string which)
        {
            current = which;
            upgradeOv.SetActive(which == "upgrade");
            foreach (var kv in screens) kv.Value.SetActive(kv.Key == which);
            if (which != null && screens.ContainsKey(which)) Rebuild(which);
            hud.gameObject.SetActive(which == null || which == "upgrade" || which == "pause");
            if (which == null || which == "upgrade") return;
            FocusFirst();
        }

        // ---------------- gamepad focus ----------------
        static void Focus(Selectable s)
        {
            if (EventSystem.current == null) return;
            if (GameInput.UsingPad && s != null) EventSystem.current.SetSelectedGameObject(s.gameObject);
            else EventSystem.current.SetSelectedGameObject(null);
        }

        static void FocusFirst()
        {
            if (current == null || !screens.ContainsKey(current)) return;
            var sel = screens[current].GetComponentsInChildren<Selectable>().FirstOrDefault(x => x.interactable && x.gameObject.name.StartsWith("Btn_"));
            Focus(sel);
        }

        public static void OnDeviceChanged()
        {
            if (current == "upgrade") { Focus(cardRow.GetComponentInChildren<Button>()); return; }
            FocusFirst();
        }

        static void UpdateMenus(float realDt)
        {
            // keep something selected while navigating with a pad
            if (GameInput.UsingPad && EventSystem.current != null && EventSystem.current.currentSelectedGameObject == null && current != null)
                OnDeviceChanged();
        }

        // ---------------- small widgets ----------------
        static Text Label(Transform p, string s, Vector2 pos, Vector2 size, int fs, Color c, TextAnchor a = TextAnchor.MiddleCenter, Font f = null)
        {
            var t = Txt(p, "L", s, f ?? Lib.RajdhaniSemi, fs, c, a, 1.5f);
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            Place(t.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, size);
            return t;
        }

        static Text Heading(Transform p, string s, float y, int fs = 72)
        {
            var t = Txt(p, "Heading", s, Lib.Cinzel, fs, Color.white, TextAnchor.MiddleCenter, 0);
            Place(t.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, y), new Vector2(1600, fs * 1.4f));
            var g = t.gameObject.AddComponent<UIGradient>(); g.top = M.Hex("#f4ecff"); g.bottom = M.Hex("#8a65f0");
            var sh = t.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0.4f, 0.25f, 0.9f, 0.45f); sh.effectDistance = new Vector2(0, -5);
            return t;
        }

        static void EmberCounter(Transform p)
        {
            var ic = Img(p, "EmberIcon", Icons.ForId("ember", "flame", out bool emberArt), Icons.Tint(emberArt, M.Hex("#ff9a4a")));
            Place(ic.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-250, -30), new Vector2(46, 46));
            var t = Txt(p, "Embers", Profile.D.embers + "  EMBERS", Lib.Rajdhani, 34, M.Hex("#ffcf8a"), TextAnchor.MiddleLeft, 2);
            Place(t.rectTransform, new Vector2(1, 1), new Vector2(0, 1), new Vector2(-196, -30), new Vector2(300, 46));
        }

        static Image PanelBox(Transform p, Vector2 pos, Vector2 size, Color outline)
        {
            var b = Img(p, "Panel", Icons.Rounded, Panel);
            Place(b.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, size);
            var o = Img(b.transform, "Outline", Icons.RoundedOutline, outline); Stretch(o.rectTransform);
            return b;
        }

        static Button SmallButton(Transform p, string label, Vector2 pos, Vector2 size, Action click, bool enabled = true, int fs = 22)
        {
            var b = MenuButton(p, label, pos, size, click, fs);
            b.interactable = enabled;
            var txt = b.GetComponentInChildren<Text>();
            if (label.Contains("{icon:")) InlineIcons.Apply(txt, label);
            if (!enabled)
            {
                b.GetComponent<Image>().color = new Color(0.12f, 0.1f, 0.18f, 0.7f);
                txt.color = new Color(0.6f, 0.55f, 0.7f, 0.8f);
                foreach (var im in txt.GetComponentsInChildren<Image>()) im.color = new Color(0.6f, 0.6f, 0.6f, 0.7f);
            }
            return b;
        }

        static void Highlight(Button b, Color c)
        {
            var o = b.transform.Find("Outline")?.GetComponent<Image>();
            if (o != null) o.color = c;
            b.GetComponent<Image>().color = new Color(c.r * 0.3f, c.g * 0.25f, c.b * 0.35f + 0.1f, 0.95f);
        }

        static Slider MakeSlider(Transform p, Vector2 pos, float value, Action<float> onChange)
        {
            var root = new GameObject("Btn_Slider", typeof(RectTransform));
            root.transform.SetParent(p, false);
            var rt = (RectTransform)root.transform;
            Place(rt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, new Vector2(420, 34));
            var bg = Img(root.transform, "BG", Icons.Rounded, new Color(0.1f, 0.08f, 0.18f, 0.95f));
            Place(bg.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), Vector2.zero, new Vector2(420, 14));
            bg.rectTransform.anchorMax = new Vector2(1, 0.5f); bg.rectTransform.offsetMin = new Vector2(0, -7); bg.rectTransform.offsetMax = new Vector2(0, 7);
            var fillArea = new GameObject("FillArea", typeof(RectTransform)).GetComponent<RectTransform>();
            fillArea.SetParent(root.transform, false);
            fillArea.anchorMin = new Vector2(0, 0.5f); fillArea.anchorMax = new Vector2(1, 0.5f); fillArea.offsetMin = new Vector2(0, -7); fillArea.offsetMax = new Vector2(0, 7);
            var fill = Img(fillArea, "Fill", Icons.Rounded, M.Hex("#8a65f0"));
            fill.rectTransform.anchorMin = Vector2.zero; fill.rectTransform.anchorMax = new Vector2(0, 1); fill.rectTransform.sizeDelta = Vector2.zero;
            var handleArea = new GameObject("HandleArea", typeof(RectTransform)).GetComponent<RectTransform>();
            handleArea.SetParent(root.transform, false);
            handleArea.anchorMin = Vector2.zero; handleArea.anchorMax = Vector2.one; handleArea.offsetMin = new Vector2(12, 0); handleArea.offsetMax = new Vector2(-12, 0);
            var handle = Img(handleArea, "Handle", Icons.Circle, M.Hex("#f2ecff"));
            handle.rectTransform.sizeDelta = new Vector2(30, 30);
            handle.raycastTarget = true;
            var s = root.AddComponent<Slider>();
            s.fillRect = fill.rectTransform;
            s.handleRect = handle.rectTransform;
            s.targetGraphic = handle;
            s.direction = Slider.Direction.LeftToRight;
            s.minValue = 0; s.maxValue = 1;
            s.value = value;
            var cb = s.colors; cb.highlightedColor = Gold; cb.selectedColor = Gold; s.colors = cb;
            s.onValueChanged.AddListener(v => onChange(v));
            return s;
        }

        // ================================================================== TITLE
        static void BuildTitle(Transform t)
        {
            var vig = Img(t, "Shade", Icons.Vignette, new Color(0.02f, 0.015f, 0.04f, 0.92f)); Stretch(vig.rectTransform);
            var dim = Img(t, "Dim", null, new Color(0.03f, 0.02f, 0.06f, 0.3f)); Stretch(dim.rectTransform);
            var title = Txt(t, "Title", "MAGEBLADE", Lib.Cinzel, 168, Color.white, TextAnchor.MiddleCenter, 0);
            Place(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 300), new Vector2(1600, 200));
            var grad = title.gameObject.AddComponent<UIGradient>(); grad.top = M.Hex("#f4ecff"); grad.bottom = M.Hex("#6a45e0");
            var sh = title.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0.5f, 0.3f, 1f, 0.5f); sh.effectDistance = new Vector2(0, -6);
            Label(t, "S T E E L   F E E D S   T H E   S T O R M", new Vector2(0, 190), new Vector2(1200, 40), 30, M.Hex("#b9a6e8"));

            EmberCounter(t);

            MenuButton(t, "BEGIN RUN", new Vector2(0, 60), new Vector2(440, 76), () => ShowOverlay("setup"), 34);
            MenuButton(t, "SANCTUM", new Vector2(0, -32), new Vector2(440, 64), () => ShowOverlay("sanctum"), 28);
            MenuButton(t, "SETTINGS", new Vector2(0, -112), new Vector2(440, 64), () => { settingsReturn = "title"; ShowOverlay("settings"); }, 28);
            MenuButton(t, "QUIT", new Vector2(0, -192), new Vector2(440, 64), QuitGame, 28);

            var d = Profile.D;
            string rec = d.runs == 0 ? "Sword strikes build <color=#58b7ff><b>MANA</b></color>. Spells spend it. Stay aggressive."
                : "Runs <b>" + d.runs + "</b>   ·   Victories <b>" + d.wins + "</b>   ·   Best wave <b>" + d.bestWave + "</b>"
                  + (d.highestHeatCleared >= 0 ? "   ·   Heat cleared <b>" + d.highestHeatCleared + "</b>" : "")
                  + (d.bestEndlessWave > 0 ? "   ·   Endless <b>" + d.bestEndlessWave + "</b>" : "")
                  + (d.bestWinTime > 0 ? "   ·   Fastest win <b>" + M.FmtTime(d.bestWinTime) + "</b>" : "");
            Label(t, rec, new Vector2(0, -300), new Vector2(1500, 40), 26, M.Hex("#cbbfe8"));
            Label(t, ControlsLine(), new Vector2(0, -380), new Vector2(1700, 70), 22, M.Hex("#8f7fb8"));
        }

        static string ControlsLine() => GameInput.UsingPad
            ? "L-stick move  ·  R-stick aim  ·  X / RT sword  ·  A / LT dash  ·  RB Blade Wave  ·  LB Frost Nova  ·  Y Skyfall  ·  Start pause"
            : "WASD move  ·  Mouse aim  ·  LMB sword  ·  SPACE dash  ·  RMB Blade Wave  ·  Q Frost Nova  ·  E Skyfall  ·  ESC pause";

        static void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ================================================================== RUN SETUP
        static void BuildSetup(Transform t)
        {
            Heading(t, "PREPARE FOR THE ARENA", 410, 60);
            EmberCounter(t);
            var d = Profile.D;
            if (!Profile.HasForm(setupForm)) setupForm = Profile.HasForm(d.lastForm) ? d.lastForm : "arcblade";
            setupHeat = Mathf.Clamp(setupHeat, 0, Profile.MaxHeat);
            if (setupMode == RunMode.Endless && !Profile.EndlessUnlocked) setupMode = RunMode.Standard;

            // ---- mode ----
            (RunMode m, string label, bool ok)[] modes =
            {
                (RunMode.Standard, "STANDARD", true),
                (RunMode.Endless, Profile.EndlessUnlocked ? "ENDLESS" : "ENDLESS  (locked)", Profile.EndlessUnlocked),
                (RunMode.Daily, "DAILY RITE", true),
            };
            for (int i = 0; i < modes.Length; i++)
            {
                var md = modes[i];
                var b = SmallButton(t, md.label, new Vector2(-380 + i * 380, 320), new Vector2(340, 62), () => { setupMode = md.m; Rebuild("setup"); FocusFirst(); }, md.ok, 26);
                if (setupMode == md.m) Highlight(b, Gold);
            }
            string modeDesc;
            int dailyHeat = 0; string dailyForm = null;
            if (setupMode == RunMode.Daily)
            {
                var r = new System.Random(Run.TodaySeed);
                dailyForm = Meta.Forms[r.Next(Meta.Forms.Length)].id;
                dailyHeat = 2 + r.Next(4);
                string best = d.dailyDate == Run.TodaySeed.ToString() && d.dailyBestWave > 0
                    ? "   ·   Your best today: wave " + d.dailyBestWave + (d.dailyBestTime > 0 ? " (cleared in " + M.FmtTime(d.dailyBestTime) + ")" : "")
                    : "";
                modeDesc = "Today's rite is the same for every mage: a fixed form, Heat and seed. <color=#ffcf8a>+50% Embers.</color>" + best;
            }
            else if (setupMode == RunMode.Endless)
                modeDesc = "Waves never stop. The Hollow King returns stronger every 10 waves. Best: wave " + d.bestEndlessWave + ".";
            else
                modeDesc = "Ten waves and the Hollow King. Clear it to raise your Heat ceiling.";
            Label(t, modeDesc, new Vector2(0, 255), new Vector2(1500, 40), 24, M.Hex("#cbbfe8"));

            // ---- blade forms ----
            Label(t, "BLADE FORM", new Vector2(0, 200), new Vector2(600, 36), 26, M.Hex("#9f8fc8"), TextAnchor.MiddleCenter, Lib.Cinzel);
            float w = 290, gap = 18, total = Meta.Forms.Length * w + (Meta.Forms.Length - 1) * gap;
            for (int i = 0; i < Meta.Forms.Length; i++)
            {
                var f = Meta.Forms[i];
                bool owned = Profile.HasForm(f.id);
                bool selected = setupMode == RunMode.Daily ? f.id == dailyForm : f.id == setupForm;
                bool selectable = owned && setupMode != RunMode.Daily;
                var pos = new Vector2(-total / 2 + w / 2 + i * (w + gap), 50);
                var card = MenuButton(t, "", pos, new Vector2(w, 250), () => { setupForm = f.id; Rebuild("setup"); FocusFirst(); }, 20);
                card.interactable = selectable;
                card.gameObject.name = "Btn_Form_" + f.id;
                if (selected) Highlight(card, Gold);
                else if (!owned) card.GetComponent<Image>().color = new Color(0.05f, 0.04f, 0.08f, 0.9f);
                var ic = Img(card.transform, "Icon", Icons.ForId(f.id, f.icon, out bool fArt), Icons.Tint(fArt, owned ? f.tint : new Color(0.4f, 0.37f, 0.5f), owned ? 1f : 0.45f));
                Place(ic.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -14), new Vector2(64, 64));
                var nm = Txt(card.transform, "Name", f.name, Lib.Cinzel, 26, owned ? M.Hex("#f2ecff") : M.Hex("#8a80a0"), TextAnchor.MiddleCenter, 1);
                Place(nm.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -88), new Vector2(w - 10, 34));
                string ds = owned ? f.desc : "<color=#ffcf8a>Unlock in the Sanctum\n" + f.cost + " Embers</color>";
                var dt = Txt(card.transform, "Desc", ds, Lib.RajdhaniSemi, 19, M.Hex("#cbbfe8"), TextAnchor.UpperCenter, 0);
                dt.horizontalOverflow = HorizontalWrapMode.Wrap;
                Place(dt.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -124), new Vector2(w - 26, 120));
                if (owned) InlineIcons.Apply(dt, ds);
            }

            // ---- heat ----
            int heat = setupMode == RunMode.Daily ? dailyHeat : setupHeat;
            Label(t, "HEAT", new Vector2(-150, -130), new Vector2(200, 50), 34, M.Hex("#ff8a5a"), TextAnchor.MiddleCenter, Lib.Cinzel);
            bool heatEditable = setupMode != RunMode.Daily && Profile.MaxHeat > 0;
            SmallButton(t, "−", new Vector2(-30, -130), new Vector2(60, 56), () => { setupHeat = Mathf.Max(0, setupHeat - 1); Rebuild("setup"); FocusFirst(); }, heatEditable && setupHeat > 0, 30);
            Label(t, heat.ToString(), new Vector2(40, -130), new Vector2(80, 56), 40, heat > 0 ? M.Hex("#ff8a5a") : M.Hex("#cbbfe8"), TextAnchor.MiddleCenter, Lib.Cinzel);
            SmallButton(t, "+", new Vector2(110, -130), new Vector2(60, 56), () => { setupHeat = Mathf.Min(Profile.MaxHeat, setupHeat + 1); Rebuild("setup"); FocusFirst(); }, heatEditable && setupHeat < Profile.MaxHeat, 30);
            float mult = 1f + 0.2f * heat + 0.1f * Profile.Level("tithe") + (setupMode == RunMode.Daily ? 0.5f : 0f);
            Label(t, "Ember reward  ×" + mult.ToString("0.0#"), new Vector2(320, -130), new Vector2(320, 50), 26, M.Hex("#ffcf8a"));
            string rules;
            if (heat == 0)
                rules = Profile.MaxHeat == 0 ? "<color=#8f7fb8>Win a Standard run to unlock Heat — optional rules that make the arena harder and pay more Embers.</color>"
                                             : "<color=#8f7fb8>No Heat. Raise it for harder runs and bigger rewards (max " + Profile.MaxHeat + ").</color>";
            else
                rules = string.Join("   ", Meta.Heat.Take(heat).Select((h, i) => "<color=#ff8a5a>" + (i + 1) + "</color> <b>" + h.name + "</b>: " + h.desc));
            Label(t, rules, new Vector2(0, -230), new Vector2(1600, 120), 21, M.Hex("#d8cff0"));

            // ---- go ----
            MenuButton(t, "BACK", new Vector2(-260, -400), new Vector2(300, 64), () => ShowOverlay("title"), 26);
            var go = MenuButton(t, "BEGIN", new Vector2(220, -400), new Vector2(420, 76), () =>
            {
                Profile.D.lastForm = setupForm; Profile.D.lastHeat = setupHeat; Profile.Save();
                Run.Configure(setupMode, setupForm, setupHeat);
                Game.I.StartRun();
            }, 34);
            go.transform.SetSiblingIndex(1); // focused first with a gamepad
            go.gameObject.name = "Btn_0Begin";
        }

        // ================================================================== SANCTUM
        static void BuildSanctum(Transform t)
        {
            Heading(t, "THE SANCTUM", 420, 64);
            Label(t, "Embers earned in the arena buy permanent power.", new Vector2(0, 350), new Vector2(1200, 36), 24, M.Hex("#b9a6e8"));
            EmberCounter(t);
            var d = Profile.D;

            for (int i = 0; i < Meta.Sanctum.Length; i++)
            {
                var u = Meta.Sanctum[i];
                int col = i % 3, row = i / 3;
                var pos = new Vector2(-500 + col * 500, 225 - row * 168);
                int lv = Profile.Level(u.id);
                bool maxed = lv >= u.maxLevel;
                int cost = maxed ? 0 : u.cost(lv);
                var box = PanelBox(t, pos, new Vector2(480, 152), maxed ? Gold : M.Hex("#5a4a90"));
                var ic = Img(box.transform, "Icon", Icons.ForId(u.id, u.icon, out bool uArt), Icons.Tint(uArt, maxed ? Gold : M.Hex("#b9a0ff")));
                Place(ic.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(18, 10), new Vector2(64, 64));
                var nm = Txt(box.transform, "Name", u.name, Lib.Cinzel, 26, M.Hex("#f2ecff"), TextAnchor.UpperLeft, 1);
                Place(nm.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(96, -12), new Vector2(240, 34));
                var ds = Txt(box.transform, "Desc", u.desc, Lib.RajdhaniSemi, 19, M.Hex("#cbbfe8"), TextAnchor.UpperLeft, 0);
                ds.horizontalOverflow = HorizontalWrapMode.Wrap;
                Place(ds.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(96, -48), new Vector2(228, 60));  // stops short of the price button
                InlineIcons.Apply(ds, u.desc);
                // rank pips
                for (int k = 0; k < u.maxLevel; k++)
                {
                    // gold gems in sockets, matching the HUD's dash charges
                    var gem = Icons.Art(k < lv ? "rank_full" : "pip_empty");
                    var pip = Img(box.transform, "Pip", gem != null ? gem : Icons.Diamond, gem != null ? Color.white : (k < lv ? Gold : new Color(0.25f, 0.22f, 0.35f)));
                    if (gem != null) Place(pip.rectTransform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(94 + k * 26, 8), new Vector2(24, 24));
                    else Place(pip.rectTransform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(96 + k * 30, 14), new Vector2(24, 14));
                }
                bool afford = !maxed && d.embers >= cost;
                var captured = u;
                var b = SmallButton(box.transform, maxed ? "MAX" : cost + " {icon:ember}", new Vector2(160, 0), new Vector2(130, 56), () =>
                {
                    int c = captured.cost(Profile.Level(captured.id));
                    if (Profile.D.embers < c) return;
                    Profile.D.embers -= c;
                    Profile.SetLevel(captured.id, Profile.Level(captured.id) + 1);
                    Profile.Save();
                    SFX.Buy();
                    Rebuild("sanctum"); FocusFirst();
                }, afford, 22);
                b.gameObject.name = "Btn_Buy_" + u.id;
                if (afford) Highlight(b, M.Hex("#ffb36a"));
            }

            Label(t, "BLADE FORMS", new Vector2(0, -255), new Vector2(600, 36), 26, M.Hex("#9f8fc8"), TextAnchor.MiddleCenter, Lib.Cinzel);
            var locked = Meta.Forms.Where(f => f.cost > 0).ToArray();
            for (int i = 0; i < locked.Length; i++)
            {
                var f = locked[i];
                bool owned = Profile.HasForm(f.id);
                var pos = new Vector2(-630 + i * 420, -330);
                var box = PanelBox(t, pos, new Vector2(400, 96), owned ? f.tint : M.Hex("#5a4a90"));
                var ic = Img(box.transform, "Icon", Icons.ForId(f.id, f.icon, out bool fArt), Icons.Tint(fArt, f.tint));
                Place(ic.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(14, 0), new Vector2(50, 50));
                var nm = Txt(box.transform, "Name", f.name, Lib.Cinzel, 22, M.Hex("#f2ecff"), TextAnchor.MiddleLeft, 1);
                Place(nm.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(74, 0), new Vector2(190, 40));
                bool afford = !owned && d.embers >= f.cost;
                var captured = f;
                var b = SmallButton(box.transform, owned ? "OWNED" : f.cost + " {icon:ember}", new Vector2(132, 0), new Vector2(116, 52), () =>
                {
                    if (Profile.HasForm(captured.id) || Profile.D.embers < captured.cost) return;
                    Profile.D.embers -= captured.cost;
                    Profile.D.forms.Add(captured.id);
                    Profile.Save();
                    SFX.Buy();
                    Rebuild("sanctum"); FocusFirst();
                }, afford, 20);
                b.gameObject.name = "Btn_Form_" + f.id;
                if (afford) Highlight(b, M.Hex("#ffb36a"));
            }

            MenuButton(t, "BACK", new Vector2(0, -440), new Vector2(320, 64), () => ShowOverlay("title"), 26);
        }

        // ================================================================== SETTINGS
        static void BuildSettings(Transform t)
        {
            Heading(t, "SETTINGS", 420, 64);
            // two columns: audio on the left, display & feel on the right
            float step = 60, y = 300;
            float labelX = -660, ctrlX = -300;              // current column
            void Row(string label, int fs = 28, float indent = 0) =>
                Label(t, label, new Vector2(labelX + indent, y), new Vector2(300, 50), fs, fs < 28 ? M.Hex("#b9a6e8") : M.Hex("#d8cff0"), TextAnchor.MiddleLeft);
            void Section(string title)
            {
                Label(t, title, new Vector2(labelX + 60, y + 6), new Vector2(420, 44), 30, M.Hex("#9a7aff"), TextAnchor.MiddleLeft, Lib.Cinzel);
                y -= step * 0.85f;
            }
            void Vol(string label, float v, Action<float> set, bool sub = false)
            {
                Row(label, sub ? 24 : 28, sub ? 28 : 0);
                MakeSlider(t, new Vector2(ctrlX, y), v, x => { set(x); Settings.Save(); });
                y -= step;
            }

            Section("AUDIO");
            Vol("Master Volume", Settings.Master, v => Settings.Master = v);
            Vol("Music", Settings.MusicVol, v => Settings.MusicVol = v);
            Vol("Effects", Settings.SfxVol, v => Settings.SfxVol = v);
            Vol("Combat", Settings.CombatVol, v => Settings.CombatVol = v, true);
            Vol("Spells", Settings.SpellVol, v => Settings.SpellVol = v, true);
            Vol("Enemies", Settings.EnemyVol, v => Settings.EnemyVol = v, true);
            Vol("Interface", Settings.UiVol, v => Settings.UiVol = v, true);

            labelX = 150; ctrlX = 560; y = 300;
            Section("DISPLAY & FEEL");
            Vol("Screen Shake", Settings.Shake, v => Settings.Shake = v);

            void Toggle(string label, Func<bool> get, Action<bool> set)
            {
                Row(label);
                float yy = y;
                MenuButton(t, get() ? "ON" : "OFF", new Vector2(ctrlX, yy), new Vector2(200, 52), () => { set(!get()); Settings.Save(); Settings.ApplyDisplay(); Rebuild("settings"); FocusAt(label); }, 24)
                    .gameObject.name = "Btn_" + label;
                y -= step;
            }
            Toggle("Screen Flashes", () => Settings.Flashes, v => Settings.Flashes = v);
            Toggle("Damage Numbers", () => Settings.DamageNumbers, v => Settings.DamageNumbers = v);
            Toggle("Fullscreen", () => Settings.Fullscreen, v => Settings.Fullscreen = v);
            Toggle("VSync", () => Settings.VSync, v => Settings.VSync = v);

            Row("Resolution");
            SmallButton(t, "<", new Vector2(ctrlX - 150, y), new Vector2(60, 52), () => { Settings.CycleResolution(-1); Settings.Save(); Settings.ApplyDisplay(); Rebuild("settings"); }, true, 26);
            Label(t, Settings.ResolutionLabel(), new Vector2(ctrlX, y), new Vector2(220, 52), 26, M.Hex("#f2ecff"));
            SmallButton(t, ">", new Vector2(ctrlX + 150, y), new Vector2(60, 52), () => { Settings.CycleResolution(1); Settings.Save(); Settings.ApplyDisplay(); Rebuild("settings"); }, true, 26);
            y -= step + 20;

            var reset = MenuButton(t, confirmReset ? "CONFIRM — ERASE ALL PROGRESS" : "RESET PROGRESS", new Vector2(-250, -390), new Vector2(460, 60), () =>
            {
                if (!confirmReset) { confirmReset = true; Rebuild("settings"); return; }
                confirmReset = false;
                Profile.ResetAll();
                Rebuild("settings");
            }, 22);
            if (confirmReset) Highlight(reset, M.Hex("#ff4a6a"));
            MenuButton(t, "BACK", new Vector2(250, -390), new Vector2(300, 60), () => { confirmReset = false; ShowOverlay(settingsReturn); }, 26);
        }

        static void FocusAt(string label)
        {
            var b = screens["settings"].GetComponentsInChildren<Button>().FirstOrDefault(x => x.gameObject.name == "Btn_" + label);
            if (b != null) Focus(b);
        }

        // ================================================================== PAUSE
        public static void ShowPause() => ShowOverlay("pause");

        static void BuildPause(Transform t)
        {
            PanelBox(t, Vector2.zero, new Vector2(980, 640), M.Hex("#7a5adc", 0.7f));
            Heading(t, "PAUSED", 240, 64);
            var form = Meta.FormById(Run.FormId);
            string info = Run.Mode.ToString().ToUpperInvariant() + "   ·   <color=#" + ColorUtility.ToHtmlStringRGB(form.tint) + ">" + form.name + "</color>"
                          + (Run.HeatLv > 0 ? "   ·   <color=#ff8a5a>Heat " + Run.HeatLv + "</color>" : "")
                          + "   ·   Rerolls " + Run.Rerolls
                          + "   ·   Embers so far <color=#ffcf8a>" + Run.EmbersForRun() + "</color>";
            Label(t, info, new Vector2(0, 160), new Vector2(900, 40), 24, M.Hex("#cbbfe8"));
            Label(t, "Boons:  " + Upgrades.Summary(), new Vector2(0, 85), new Vector2(880, 100), 22, M.Hex("#cbbfe8"));
            MenuButton(t, "RESUME", new Vector2(0, -20), new Vector2(400, 70), () => Game.I.Unpause(), 30);
            MenuButton(t, "RESTART RUN", new Vector2(0, -105), new Vector2(400, 58), () => Game.I.RestartRun(), 24);
            MenuButton(t, "SETTINGS", new Vector2(0, -175), new Vector2(400, 58), () => { settingsReturn = "pause"; ShowOverlay("settings"); }, 24);
            MenuButton(t, "MAIN MENU", new Vector2(0, -245), new Vector2(400, 58), () => Game.I.QuitToMenu(), 24);
        }

        // ================================================================== RESULTS
        public static void ShowDeath(int embers) { lastEmbers = embers; lastWin = false; ShowOverlay("death"); }
        public static void ShowWin(int embers) { lastEmbers = embers; lastWin = true; ShowOverlay("win"); }

        // the run's boons as a row of medallions (×N badge for repeats), wrapping to two rows if long
        static void BoonRow(Transform t, Vector2 pos)
        {
            var order = new List<string>(); var counts = new Dictionary<string, int>();
            foreach (var id in Upgrades.Taken)
            {
                if (!counts.ContainsKey(id)) { counts[id] = 0; order.Add(id); }
                counts[id]++;
            }
            if (order.Count == 0)
            {
                Label(t, "<i>No boons this run.</i>", pos, new Vector2(600, 40), 22, M.Hex("#8f7fb8"));
                return;
            }
            int perRow = Mathf.Min(order.Count, 16);
            int rows = (order.Count + perRow - 1) / perRow;
            float size = rows > 1 ? 50 : 62, gap = 10;
            for (int i = 0; i < order.Count; i++)
            {
                int r = i / perRow, c = i % perRow;
                int inRow = Mathf.Min(perRow, order.Count - r * perRow);
                float x = (c - (inRow - 1) * 0.5f) * (size + gap);
                float y = pos.y + (rows - 1) * (size + gap) * 0.5f - r * (size + gap);
                var u = System.Array.Find(Upgrades.All, b => b.id == order[i]);
                if (u == null) continue;
                var im = Img(t, "Boon_" + u.id, Icons.ForId(u.id, u.icon, out bool art), Icons.Tint(art, Upgrades.RarityColor(u.rarity)));
                Place(im.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(x, y), new Vector2(size, size));
                if (counts[u.id] > 1)
                {
                    var badge = Txt(im.transform, "Count", "×" + counts[u.id], Lib.Rajdhani, 20, M.Hex("#ffe9a0"), TextAnchor.LowerRight, 2f);
                    Place(badge.rectTransform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(6, -4), new Vector2(60, 26));
                }
            }
        }

        static void BuildResults(Transform t, bool win)
        {
            // dark plate behind the stats so they read over the battlefield
            var plate = PanelBox(t, new Vector2(0, 40), new Vector2(1420, 420), win ? new Color(1f, 0.81f, 0.35f, 0.55f) : new Color(1f, 0.35f, 0.42f, 0.5f));
            plate.color = new Color(0.02f, 0.016f, 0.04f, 0.82f);
            var title = Txt(t, "T", win ? (Run.Mode == RunMode.Daily ? "THE RITE IS COMPLETE" : "THE ARENA IS SILENCED") : "YOU HAVE FALLEN",
                            Lib.Cinzel, 84, Color.white, TextAnchor.MiddleCenter, 0);
            Place(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 330), new Vector2(1700, 110));
            var g = title.gameObject.AddComponent<UIGradient>();
            g.top = win ? M.Hex("#ffe9a0") : M.Hex("#ff5a6a"); g.bottom = win ? M.Hex("#c08a2a") : M.Hex("#8a1a2a");
            var sh = title.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0, 0, 0, 0.8f); sh.effectDistance = new Vector2(0, -5);

            var s = Game.stats;
            var form = Meta.FormById(Run.FormId);
            string waveLine = Run.Mode == RunMode.Endless ? "Wave reached: <b>" + Game.Wave + "</b>" : "Wave reached: <b>" + Game.Wave + " / " + Waves.FINAL_WAVE + "</b>";
            string stats = Run.Mode.ToString().ToUpperInvariant() + "  ·  " + form.name + (Run.HeatLv > 0 ? "  ·  Heat " + Run.HeatLv : "") + "\n" +
                           waveLine + "   ·   Time: <b>" + M.FmtTime(Game.RunTime) + "</b>\n" +
                           "Enemies slain: <b>" + s.kills + "</b>   ·   Spells cast: <b>" + s.casts + "</b>   ·   Hits taken: <b>" + s.hitsTaken + "</b>";
            var st = Label(t, stats, new Vector2(0, 185), new Vector2(1300, 130), 28, M.Hex("#d8cff0"));
            st.lineSpacing = 1.15f;
            BoonRow(t, new Vector2(0, 92));

            // ember payout
            var ic = Img(t, "EmberIcon", Icons.ForId("ember", "flame", out bool emberArt), Icons.Tint(emberArt, M.Hex("#ff9a4a")));
            Place(ic.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-200, 10), new Vector2(64, 64));
            Label(t, "+" + lastEmbers + " EMBERS", new Vector2(40, 10), new Vector2(420, 70), 52, M.Hex("#ffcf8a"), TextAnchor.MiddleCenter, Lib.Cinzel);
            Label(t, "Total: " + Profile.D.embers + "   ·   spend them in the Sanctum", new Vector2(0, -50), new Vector2(900, 36), 24, M.Hex("#b9a6e8"));

            if (Run.UnlockNotes.Count > 0)
                Label(t, string.Join("     ", Run.UnlockNotes.Select(n => "<color=#7dff9a>✦ " + n + "</color>")), new Vector2(0, -110), new Vector2(1500, 40), 26, Color.white);
            else if (Meta.Sanctum.Any(u => Profile.Level(u.id) < u.maxLevel && Profile.D.embers >= u.cost(Profile.Level(u.id))))
                Label(t, "<color=#ffcf8a>You can afford a Sanctum upgrade.</color>", new Vector2(0, -110), new Vector2(1200, 40), 26, Color.white);

            MenuButton(t, win ? "FIGHT AGAIN" : "RISE AGAIN", new Vector2(-230, -230), new Vector2(400, 76), () => Game.I.RestartRun(), 32);
            MenuButton(t, "MAIN MENU", new Vector2(230, -230), new Vector2(400, 76), () => Game.I.QuitToMenu(), 30);
        }
    }
}
