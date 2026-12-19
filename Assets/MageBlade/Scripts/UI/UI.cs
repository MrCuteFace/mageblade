// ============================================================
// UI.cs — HUD (bars, dash pips, spell slots, banners, boss bar,
// damage numbers, enemy hp bars, reticle) and overlay screens
// (title, boons, pause, death, victory). Built in code with uGUI.
// ============================================================
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace MageBlade
{
    // vertical two-colour gradient for big titles
    public class UIGradient : BaseMeshEffect
    {
        public Color top = Color.white, bottom = Color.black;
        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || vh.currentVertCount == 0) return;
            var v = new UIVertex();
            float minY = float.MaxValue, maxY = float.MinValue;
            for (int i = 0; i < vh.currentVertCount; i++) { vh.PopulateUIVertex(ref v, i); minY = Mathf.Min(minY, v.position.y); maxY = Mathf.Max(maxY, v.position.y); }
            for (int i = 0; i < vh.currentVertCount; i++)
            {
                vh.PopulateUIVertex(ref v, i);
                float t = Mathf.InverseLerp(minY, maxY, v.position.y);
                var c = Color.Lerp(bottom, top, t);
                c.a *= v.color.a / 255f;
                v.color = c;
                vh.SetUIVertex(v, i);
            }
        }
    }

    public static partial class UI
    {
        static Canvas canvas;
        static RectTransform canvasRT, hud, worldLayer;
        static Image flash, reticle, lowHp;

        // HUD widgets
        static Image hpFill, hpTrail, hpShield, manaFill, manaGlow, manaWarn, bossTrail;
        static float hpTrailV = -1f, hpTrailHold, bossTrailV = -1f, bossTrailHold;
        static Text hpText, manaText, waveText, subText, hintText, bossName;
        static RectTransform bossBar;
        static Image bossFill;
        static Image portrait; static string portraitId;
        static readonly List<Image> pips = new List<Image>();
        static readonly List<Image> pipFill = new List<Image>();
        class Slot { public Image frame, icon, cd; public Text cost; public float costV, cdMax; }
        static readonly Slot[] slots = new Slot[3];

        class BannerItem { public Text text; public float t, dur; }
        static readonly List<BannerItem> banners = new List<BannerItem>();
        static string hintStr; static float hintT;

        // pools
        static readonly List<Text> dmgPool = new List<Text>();
        class HpBar { public RectTransform rt; public Image fill, trail, ward; public Text label; }
        static readonly List<HpBar> hpPool = new List<HpBar>();

        // overlays
        static GameObject upgradeOv;
        static Text upgradeTitle, upgradeHint;
        static UIGradient upgradeGrad;
        static Shadow upgradeGlow;
        static Button rerollBtn;
        static RectTransform cardRow;
        static List<Upgrade> picks;
        static Action<Upgrade> onPick;

        static readonly Color Ink = M.Hex("#e8e2f0");

        // =================================================================
        public static void Init(Transform parent)
        {
            Icons.Init();
            var cgo = new GameObject("UI");
            cgo.transform.SetParent(parent, false);
            canvas = cgo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = cgo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            cgo.AddComponent<GraphicRaycaster>();
            canvasRT = (RectTransform)cgo.transform;

            if (UnityEngine.Object.FindFirstObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem");
                es.transform.SetParent(parent, false);
                es.AddComponent<EventSystem>();
                es.AddComponent<InputSystemUIInputModule>();
            }

            worldLayer = Layer("World");
            hud = Layer("HUD");
            lowHp = Img(canvasRT, "Vignette", Icons.Vignette, new Color(0, 0, 0, 0.38f));
            Stretch(lowHp.rectTransform);
            lowHp.raycastTarget = false;
            lowHp.transform.SetSiblingIndex(0);
            BuildHUD();
            flash = Img(canvasRT, "Flash", null, new Color(1, 1, 1, 0));
            Stretch(flash.rectTransform);
            flash.raycastTarget = false;
            BuildOverlays();
            reticle = Img(canvasRT, "Reticle", Icons.Reticle, new Color(0.9f, 0.86f, 1f, 0.9f));
            reticle.rectTransform.sizeDelta = new Vector2(56, 56);
            reticle.raycastTarget = false;
        }

        // ---------------- builders ----------------
        static RectTransform Layer(string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(canvasRT, false);
            var rt = (RectTransform)go.transform;
            Stretch(rt);
            return rt;
        }

        static void Stretch(RectTransform rt) { rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero; }

        static RectTransform RT(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = anchor; rt.pivot = pivot;
            rt.anchoredPosition = pos; rt.sizeDelta = size;
            return rt;
        }

        static Image Img(Transform parent, string name, Sprite sprite, Color c, Image.Type type = Image.Type.Simple)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var im = go.GetComponent<Image>();
            im.sprite = sprite; im.color = c; im.type = sprite != null && sprite.border != Vector4.zero ? Image.Type.Sliced : type;
            im.raycastTarget = false;
            return im;
        }

        static Text Txt(Transform parent, string name, string s, Font f, int size, Color c, TextAnchor align = TextAnchor.MiddleCenter, float outline = 2f)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.text = s; t.font = f; t.fontSize = size; t.color = c; t.alignment = align;
            t.supportRichText = true;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            if (outline > 0)
            {
                var o = go.AddComponent<Outline>();
                o.effectColor = new Color(0, 0, 0, 0.75f);
                o.effectDistance = new Vector2(outline, -outline);
            }
            return t;
        }

        static void Place(RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = anchor; rt.pivot = pivot; rt.anchoredPosition = pos; rt.sizeDelta = size;
        }

        // Filled images need a sprite: with none, uGUI ignores fillAmount and draws the full rect.
        static Image FillImg(Transform parent, string name, Color c, Image.FillMethod method = Image.FillMethod.Horizontal)
        {
            var im = Img(parent, name, Icons.White, c);
            im.type = Image.Type.Filled;
            im.fillMethod = method;
            return im;
        }

        static void Inset(RectTransform rt, float px)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(px, px); rt.offsetMax = new Vector2(-px, -px);
        }

        // "Recent damage" trail: on a hit it holds for a moment, then drains
        // smoothly down to the real value. Heals snap up instantly.
        // hold > 0: holding, hold < 0: draining, hold == 0: idle.
        static float StepTrail(float trail, ref float hold, float actual, float dt)
        {
            if (trail < 0f || actual >= trail) { hold = 0f; return actual; }
            if (hold == 0f) hold = 0.35f;
            if (hold > 0f) { hold -= dt; if (hold <= 0f) hold = -1f; return trail; }
            float next = M.Damp(trail, actual, 5f, dt) - dt * 0.08f;
            if (next <= actual) { hold = 0f; return actual; }
            return next;
        }

        static Image Bar(Transform parent, string name, Vector2 pos, Vector2 size, Color fillCol, out Image back, out Image trail)
        {
            back = Img(parent, name + "Back", Icons.Rounded, new Color(0.02f, 0.016f, 0.04f, 0.88f));
            Place(back.rectTransform, new Vector2(0, 1), new Vector2(0, 1), pos, size + new Vector2(8, 8));
            trail = FillImg(back.transform, name + "Trail", new Color(1f, 0.92f, 0.85f, 0.75f));
            Inset(trail.rectTransform, 4);
            var fill = FillImg(back.transform, name + "Fill", fillCol);
            Inset(fill.rectTransform, 4);
            // bevelled rim matching the medallions (falls back to the plain rounded back)
            var frameSpr = Icons.Art("hud_frame", new Vector4(16, 16, 16, 16));
            if (frameSpr != null)
            {
                var frame = Img(back.transform, name + "Frame", frameSpr, Color.white);
                frame.type = Image.Type.Sliced; frame.pixelsPerUnitMultiplier = 1.6f;
                Inset(frame.rectTransform, -3);
            }
            return fill;
        }

        static void BuildHUD()
        {
            // --- Blade Form medallion: anchors the bars (set per run in UpdateHUD) ---
            const float bx = 132;   // bars start right of the medallion
            portrait = Img(hud, "Portrait", Icons.Glow, Color.white);
            Place(portrait.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(20, -16), new Vector2(104, 104));
            portrait.preserveAspect = true;
            portraitId = null;

            // --- health ---
            hpFill = Bar(hud, "HP", new Vector2(bx, -30), new Vector2(420, 30), M.Hex("#e0404a"), out var hpBack, out hpTrail);
            var hpGrad = hpFill.gameObject.AddComponent<UIGradient>();
            hpGrad.top = M.Hex("#ff6a5a"); hpGrad.bottom = M.Hex("#a01e30");
            hpShield = FillImg(hpBack.transform, "Shield", M.Hex("#7ad4ff", 0.9f));
            var srt = hpShield.rectTransform; srt.anchorMin = new Vector2(0, 0); srt.anchorMax = new Vector2(1, 0);
            srt.pivot = new Vector2(0.5f, 0); srt.offsetMin = new Vector2(4, 4); srt.offsetMax = new Vector2(-4, 11);
            hpText = Txt(hpBack.transform, "HPText", "100 / 100", Lib.Rajdhani, 21, M.Hex("#ffe6e6"), TextAnchor.MiddleLeft);
            Place(hpText.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(14, 0), new Vector2(300, 30));

            // --- mana ---
            manaFill = Bar(hud, "Mana", new Vector2(bx, -76), new Vector2(420, 22), M.Hex("#58b7ff"), out var manaBack, out var manaTrail);
            manaTrail.enabled = false; // mana is spent on purpose; no damage trail
            var mg = manaFill.gameObject.AddComponent<UIGradient>();
            mg.top = M.Hex("#7fd0ff"); mg.bottom = M.Hex("#2a6ad0");
            manaGlow = Img(manaBack.transform, "Glow", Icons.RoundedOutline, M.Hex("#bfeaff", 0f));
            Stretch(manaGlow.rectTransform);
            manaWarn = Img(manaBack.transform, "Warn", Icons.RoundedOutline, M.Hex("#ff4a5a", 0f));
            Stretch(manaWarn.rectTransform);
            manaText = Txt(manaBack.transform, "ManaText", "30 / 100", Lib.Rajdhani, 17, M.Hex("#dff0ff"), TextAnchor.MiddleLeft);
            Place(manaText.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(14, 0), new Vector2(300, 22));

            // --- wave title ---
            waveText = Txt(hud, "Wave", "WAVE 1", Lib.Cinzel, 40, M.Hex("#cfc0f0"), TextAnchor.UpperCenter, 2.5f);
            Place(waveText.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -22), new Vector2(600, 50));
            subText = Txt(hud, "Sub", "", Lib.RajdhaniSemi, 22, M.Hex("#9f8fc8"), TextAnchor.UpperCenter);
            Place(subText.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -70), new Vector2(600, 30));

            // --- boss bar ---
            var bb = Img(hud, "BossBar", Icons.Rounded, new Color(0.03f, 0.024f, 0.06f, 0.8f));
            bossBar = bb.rectTransform;
            Place(bossBar, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -108), new Vector2(820, 22));
            bossTrail = FillImg(bossBar, "Trail", new Color(1f, 0.9f, 1f, 0.7f));
            Inset(bossTrail.rectTransform, 4);
            bossFill = FillImg(bossBar, "Fill", Color.white);
            Inset(bossFill.rectTransform, 4);
            var bg = bossFill.gameObject.AddComponent<UIGradient>(); bg.top = M.Hex("#d97aff"); bg.bottom = M.Hex("#6a1ac0");
            bossName = Txt(bossBar, "Name", "THE HOLLOW KING", Lib.Cinzel, 24, M.Hex("#e0c9ff"), TextAnchor.UpperCenter);
            Place(bossName.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 1), new Vector2(0, -6), new Vector2(600, 30));
            bossBar.gameObject.SetActive(false);

            // --- spell slots ---
            string[] keys = { "RMB", "Q", "E" };
            string[] ic = { "wave", "snow", "bolt" };
            string[] icArt = { "spell_wave", "spell_nova", "spell_skyfall" };
            Color[] icc = { M.Hex("#b48cff"), M.Hex("#9fe8ff"), M.Hex("#ffe27a") };
            float[] costs = { 20, 35, 50 }, cds = { 0.3f, 0.9f, 1.4f };
            const float ss = 92, gap = 18;
            float total = 3 * ss + 2 * gap;
            for (int i = 0; i < 3; i++)
            {
                var s = new Slot { costV = costs[i], cdMax = cds[i] };
                var back = Img(hud, "Slot" + i, Icons.Rounded, new Color(0.04f, 0.03f, 0.08f, 0.85f));
                Place(back.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 0), new Vector2(-total / 2 + i * (ss + gap), 28), new Vector2(ss, ss));
                s.frame = Img(back.transform, "Frame", Icons.RoundedOutline, M.Hex("#8c6edc"));
                Stretch(s.frame.rectTransform);
                var glow = Img(back.transform, "Glow", Icons.Glow, new Color(icc[i].r, icc[i].g, icc[i].b, 0.25f));
                Stretch(glow.rectTransform);
                var spr = Icons.ForId(icArt[i], ic[i], out bool art);
                s.icon = Img(back.transform, "Icon", spr, Icons.Tint(art, icc[i]));
                Place(s.icon.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 2), new Vector2(56, 56));
                s.cd = FillImg(back.transform, "CD", new Color(0, 0, 0, 0.6f), Image.FillMethod.Vertical);
                s.cd.fillOrigin = (int)Image.OriginVertical.Top;
                Stretch(s.cd.rectTransform);
                var key = Txt(back.transform, "Key", keys[i], Lib.Rajdhani, 17, M.Hex("#b8a8e0"), TextAnchor.UpperLeft);
                Place(key.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(8, -4), new Vector2(60, 20));
                s.cost = Txt(back.transform, "Cost", costs[i].ToString(), Lib.Rajdhani, 19, M.Hex("#58b7ff"), TextAnchor.LowerRight);
                Place(s.cost.rectTransform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-8, 4), new Vector2(60, 22));
                slots[i] = s;
            }

            hintText = Txt(hud, "Hint", "", Lib.RajdhaniSemi, 27, M.Hex("#c9bce8"), TextAnchor.MiddleCenter, 2.5f);
            Place(hintText.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 160), new Vector2(1400, 40));
        }

        // =================================================================
        // overlays
        static GameObject Overlay(string name, Color bg)
        {
            var im = Img(canvasRT, name, null, bg);
            Stretch(im.rectTransform);
            im.raycastTarget = true;
            im.gameObject.SetActive(false);
            return im.gameObject;
        }

        static Button MenuButton(Transform parent, string label, Vector2 pos, Vector2 size, Action onClick, int fontSize = 30)
        {
            var im = Img(parent, "Btn_" + label, Icons.Rounded, new Color(0.18f, 0.12f, 0.34f, 0.85f));
            im.raycastTarget = true;
            Place(im.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, size);
            var ol = Img(im.transform, "Outline", Icons.RoundedOutline, M.Hex("#9a7aff", 0.8f));
            Stretch(ol.rectTransform);
            var t = Txt(im.transform, "Label", label, Lib.Cinzel, fontSize, M.Hex("#efe6ff"));
            Stretch(t.rectTransform);
            var b = im.gameObject.AddComponent<Button>();
            var cb = b.colors; cb.highlightedColor = new Color(1.5f, 1.4f, 1.8f); cb.pressedColor = new Color(0.8f, 0.8f, 0.9f); b.colors = cb;
            b.onClick.AddListener(() => { SFX.Click(); onClick(); });
            return b;
        }

        static void BuildOverlays()
        {
            // ---------- boon / altar cards ----------
            upgradeOv = Overlay("Upgrade", new Color(0.02f, 0.016f, 0.05f, 0.72f));
            upgradeTitle = Txt(upgradeOv.transform, "Title", "CHOOSE A BOON", Lib.Cinzel, 68, Color.white, TextAnchor.MiddleCenter, 0);
            Place(upgradeTitle.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 330), new Vector2(1400, 96));
            upgradeGrad = upgradeTitle.gameObject.AddComponent<UIGradient>(); upgradeGrad.top = M.Hex("#f4ecff"); upgradeGrad.bottom = M.Hex("#8a65f0");
            upgradeGlow = upgradeTitle.gameObject.AddComponent<Shadow>(); upgradeGlow.effectDistance = new Vector2(0, -5);
            cardRow = RT(upgradeOv.transform, "Cards", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -10), new Vector2(1600, 470));
            upgradeHint = Txt(upgradeOv.transform, "Hint", "", Lib.RajdhaniSemi, 26, M.Hex("#a898d0"));
            Place(upgradeHint.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -300), new Vector2(1200, 40));
            rerollBtn = MenuButton(upgradeOv.transform, "REROLL", new Vector2(0, -365), new Vector2(300, 58), () => Game.I.Reroll(), 24);

            BuildMenus();   // Menus.cs: title, run setup, sanctum, settings, pause, results
        }

        public static void Banner(string text, Color c, float dur = 1.6f)
        {
            var t = Txt(hud, "Banner", text, Lib.Cinzel, 92, c, TextAnchor.MiddleCenter, 4f);
            Place(t.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 210), new Vector2(1800, 130));
            var s = t.gameObject.AddComponent<Shadow>(); s.effectColor = new Color(c.r, c.g, c.b, 0.35f); s.effectDistance = new Vector2(0, -8);
            banners.Add(new BannerItem { text = t, t = 0, dur = dur });
        }

        public static void Hint(string text, float dur = 4f) { hintStr = text; hintT = dur; }

        public static void Reset()
        {
            foreach (var b in banners) UnityEngine.Object.Destroy(b.text.gameObject);
            banners.Clear();
            hintStr = null; hintT = 0;
        }

        /// <summary>Show boon (or altar) cards. allowReroll shows the reroll button when rerolls remain.</summary>
        public static void ShowUpgrades(List<Upgrade> ps, Action<Upgrade> cb, string title, bool allowReroll)
        {
            foreach (Transform c in cardRow) UnityEngine.Object.Destroy(c.gameObject);
            picks = ps; onPick = cb;
            bool altar = ps.Count > 0 && ps[0].rarity == Rarity.Altar;
            upgradeTitle.text = title;
            upgradeGrad.top = altar ? M.Hex("#ffe6ea") : M.Hex("#f4ecff");
            upgradeGrad.bottom = altar ? M.Hex("#d8304e") : M.Hex("#8a65f0");
            upgradeGlow.effectColor = altar ? new Color(0.9f, 0.15f, 0.3f, 0.45f) : new Color(0.4f, 0.25f, 0.9f, 0.45f);
            float w = ps.Count >= 4 ? 300 : 340, gap = ps.Count >= 4 ? 28 : 40, total = ps.Count * w + (ps.Count - 1) * gap;
            Button first = null;
            for (int i = 0; i < ps.Count; i++)
            {
                var u = ps[i];
                var rc = Upgrades.RarityColor(u.rarity);
                bool legend = u.rarity == Rarity.Legendary;
                var card = Img(cardRow, "Card" + i, Icons.Rounded, legend ? new Color(0.12f, 0.09f, 0.03f, 0.97f) : new Color(0.06f, 0.045f, 0.12f, 0.96f));
                card.raycastTarget = true;
                Place(card.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-total / 2 + w / 2 + i * (w + gap), 0), new Vector2(w, 460));
                var glow = Img(card.transform, "Glow", Icons.Glow, new Color(rc.r, rc.g, rc.b, legend ? 0.4f : 0.22f));
                Place(glow.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, -120), new Vector2(300, 300));
                var ol = Img(card.transform, "Outline", Icons.RoundedOutline, rc); Stretch(ol.rectTransform);
                var key = Txt(card.transform, "Key", "[" + (i + 1) + "]", Lib.Rajdhani, 22, M.Hex("#8f7fb8"), TextAnchor.UpperLeft, 0);
                Place(key.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(18, -14), new Vector2(80, 30));
                if (!altar && u.rarity != Rarity.Legendary && !Profile.D.boonsSeen.Contains(u.id))
                {
                    var nw = Txt(card.transform, "New", "NEW", Lib.Rajdhani, 20, M.Hex("#7dff9a"), TextAnchor.UpperRight, 0);
                    Place(nw.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-18, -14), new Vector2(80, 30));
                }
                var icSpr = Icons.ForId(u.id, u.icon, out bool icArt);
                var icon = Img(card.transform, "Icon", icSpr, Icons.Tint(icArt, Color.Lerp(rc, Color.white, 0.35f)));
                Place(icon.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, -120), new Vector2(120, 120));
                var rar = Txt(card.transform, "Rarity", Upgrades.RarityLabel(u.rarity), Lib.Rajdhani, 20, rc, TextAnchor.MiddleCenter, 0);
                Place(rar.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, -212), new Vector2(300, 28));
                var nm = Txt(card.transform, "Name", u.name, Lib.Cinzel, 32, legend ? M.Hex("#ffe9a0") : M.Hex("#f2ecff"), TextAnchor.MiddleCenter, 1.5f);
                Place(nm.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, -256), new Vector2(w - 20, 50));
                var desc = Txt(card.transform, "Desc", u.desc, Lib.RajdhaniSemi, 24, M.Hex("#cbbfe8"), TextAnchor.UpperCenter, 0);
                desc.horizontalOverflow = HorizontalWrapMode.Wrap;
                Place(desc.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -292), new Vector2(w - 50, 150));
                InlineIcons.Apply(desc, u.desc);
                var btn = card.gameObject.AddComponent<Button>();
                var cb2 = btn.colors; cb2.highlightedColor = new Color(1.25f, 1.2f, 1.45f); cb2.selectedColor = new Color(1.25f, 1.2f, 1.45f); btn.colors = cb2;
                card.gameObject.AddComponent<CardHover>();
                var captured = u;
                btn.onClick.AddListener(() => Pick(captured));
                if (first == null) first = btn;
            }
            string keys = ps.Count >= 4 ? "1  2  3  4" : (ps.Count == 2 ? "1  2" : "1  2  3");
            upgradeHint.text = GameInput.UsingPad ? "choose with the D-pad · confirm with A" : "click a card   ·   or press  " + keys;
            bool canReroll = allowReroll && Run.Rerolls > 0;
            rerollBtn.gameObject.SetActive(canReroll);
            if (canReroll) rerollBtn.GetComponentInChildren<Text>().text = "REROLL  (" + Run.Rerolls + ")" + (GameInput.UsingPad ? "  · Y" : "  · R");
            ShowOverlay("upgrade");
            Focus(first);
        }

        static void Pick(Upgrade u)
        {
            if (picks == null) return;
            picks = null;
            var cb = onPick; onPick = null;
            cb?.Invoke(u);
        }

        public static void HandleUpgradeKeys()
        {
            if (picks == null) return;
            for (int i = 0; i < picks.Count; i++)
                if (GameInput.Just(UnityEngine.InputSystem.Key.Digit1 + i) || GameInput.Just(UnityEngine.InputSystem.Key.Numpad1 + i))
                {
                    Pick(picks[i]);
                    return;
                }
            if (rerollBtn.gameObject.activeSelf && GameInput.RerollJust) Game.I.Reroll();
        }

        public static void ClearUpgradeState() { picks = null; onPick = null; }

        // =================================================================
        public static void Update(float realDt, float gameDt, Game.GState state)
        {
            // reticle (hidden over overlays that use the system cursor)
            // gamepad players aim with the stick (ground indicator), so hide both cursor and reticle
            bool showReticle = state == Game.GState.Play && !GameInput.UsingPad;
            Cursor.visible = state != Game.GState.Play && !GameInput.UsingPad;
            reticle.enabled = showReticle;
            if (showReticle && ScreenToCanvas(GameInput.MouseScreen, out var rp)) reticle.rectTransform.anchoredPosition = rp;

            UpdateMenus(realDt);

            // full-screen flash
            var fc = FX.FlashColor; fc.a = FX.Flash;
            flash.color = fc;

            // banners
            for (int i = banners.Count - 1; i >= 0; i--)
            {
                var b = banners[i];
                b.t += realDt;
                float f = b.t / b.dur;
                if (f >= 1) { UnityEngine.Object.Destroy(b.text.gameObject); banners.RemoveAt(i); continue; }
                float a = 1;
                if (f < 0.12f) a = f / 0.12f;
                if (f > 0.75f) a = (1 - f) / 0.25f;
                float scale = 1 + M.EaseOutCubic(Mathf.Min(1, f * 4)) * 0.06f;
                var c = b.text.color; c.a = a; b.text.color = c;
                b.text.rectTransform.localScale = Vector3.one * scale;
            }
            if (hintT > 0) hintT -= realDt;
            hintText.text = hintT > 0 && hintStr != null ? hintStr : "";
            hintText.color = new Color(0.79f, 0.74f, 0.91f, Mathf.Clamp01(hintT));

            if (!hud.gameObject.activeSelf) { HideWorldUI(); return; }

            // --- bars ---
            float hpF = Mathf.Clamp01(Player.hp / Player.maxHp);
            hpFill.fillAmount = hpF;
            hpTrailV = StepTrail(hpTrailV, ref hpTrailHold, hpF, realDt);
            hpTrail.fillAmount = hpTrailV;
            if (portraitId != Run.FormId)
            {
                portraitId = Run.FormId;
                var f = Meta.FormById(portraitId);
                portrait.sprite = Icons.ForId(f.id, f.icon, out bool pArt);
                portrait.color = Icons.Tint(pArt, f.tint);
            }
            hpText.text = Mathf.CeilToInt(Player.hp) + " / " + Mathf.RoundToInt(Player.maxHp);
            hpShield.fillAmount = Mathf.Clamp01(Player.shield / 40f);
            float mF = Mathf.Clamp01(Player.mana / Player.maxMana);
            manaFill.fillAmount = mF;
            manaText.text = Mathf.FloorToInt(Player.mana) + " / " + Mathf.RoundToInt(Player.maxMana);
            bool full = Player.mana >= Player.maxMana;
            manaGlow.color = M.Hex("#bfeaff", full ? 0.45f + 0.3f * Mathf.Sin(Time.unscaledTime * 7f) : 0f);
            manaWarn.color = M.Hex("#ff4a5a", Mathf.Clamp01(Player.manaFlash * 2.8f));

            // --- dash pips ---
            while (pips.Count < Player.mods.maxDash)
            {
                int i = pips.Count;
                var socket = Icons.Art("pip_empty"); var gem = Icons.Art("pip_full");
                var p = Img(hud, "Pip" + i, socket != null ? socket : Icons.Diamond, Color.white);
                if (socket != null) Place(p.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(136 + i * 34, -104), new Vector2(30, 30));
                else Place(p.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(136 + i * 40, -112), new Vector2(32, 18));
                var pf = Img(p.transform, "Fill", gem != null ? gem : Icons.Diamond, gem != null ? Color.white : M.Hex("#7ad4ff", 0.45f));
                pf.type = Image.Type.Filled; pf.fillMethod = gem != null ? Image.FillMethod.Vertical : Image.FillMethod.Horizontal;
                Stretch(pf.rectTransform);
                pips.Add(p); pipFill.Add(pf);
            }
            for (int i = 0; i < pips.Count; i++)
            {
                bool vis = i < Player.mods.maxDash;
                pips[i].enabled = vis; pipFill[i].enabled = vis;
                bool have = i < Player.dashCharges;
                float regen = (!have && i == Player.dashCharges && Player.dashRegen > 0) ? 1 - Player.dashRegen / Player.mods.dashCd : 0;
                if (pips[i].sprite == Icons.Diamond)
                {
                    pips[i].color = have ? M.Hex("#7ad4ff") : new Color(0.24f, 0.24f, 0.35f, 0.6f);
                    pipFill[i].fillAmount = regen;
                }
                else
                {
                    // rendered gem in its socket: a recharging gem fills bottom-up, dimmed until ready
                    pipFill[i].fillAmount = have ? 1f : regen;
                    pipFill[i].color = have ? Color.white : new Color(0.55f, 0.6f, 0.75f, 0.8f);
                }
            }

            // --- wave / kills ---
            waveText.text = "WAVE " + Game.Wave;
            subText.text = Game.stats.kills + " slain   ·   " + M.FmtTime(Game.RunTime)
                           + (Run.Mode == RunMode.Endless ? "   ·   ENDLESS" : (Run.Mode == RunMode.Daily ? "   ·   DAILY RITE" : ""))
                           + (Run.HeatLv > 0 ? "   ·   <color=#ff8a5a>HEAT " + Run.HeatLv + "</color>" : "");

            // --- boss bar ---
            Enemy boss = null;
            foreach (var e in Game.Enemies) if (e.boss && !e.dead) { boss = e; break; }
            bossBar.gameObject.SetActive(boss != null);
            if (boss != null)
            {
                float bf = Mathf.Clamp01(boss.hp / boss.maxHp);
                bossFill.fillAmount = bf;
                bossTrailV = StepTrail(bossTrailV, ref bossTrailHold, bf, realDt);
                bossTrail.fillAmount = bossTrailV;
            }
            else { bossTrailV = -1f; bossTrailHold = 0f; }

            // --- spell slots ---
            float[] cdv = { Player.cdWave, Player.cdNova, Player.cdStorm };
            for (int i = 0; i < 3; i++)
            {
                var s = slots[i];
                bool afford = Player.mana >= s.costV || Player.mods.bloodRitual;
                s.frame.color = afford ? M.Hex("#9a7ae8") : new Color(0.27f, 0.23f, 0.4f, 0.6f);
                var ic = s.icon.color; ic.a = afford ? 1f : 0.3f; s.icon.color = ic;
                s.cd.fillAmount = cdv[i] > 0 ? cdv[i] / s.cdMax : 0;
                s.cost.color = afford ? M.Hex("#58b7ff") : M.Hex("#ff5a6a");
            }

            UpdateWorldUI();
        }

        static bool ScreenToCanvas(Vector2 screen, out Vector2 local)
            => RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRT, screen, null, out local);

        static void HideWorldUI()
        {
            foreach (var t in dmgPool) if (t.enabled) t.enabled = false;
            foreach (var h in hpPool) if (h.rt.gameObject.activeSelf) h.rt.gameObject.SetActive(false);
        }

        static void UpdateWorldUI()
        {
            var cam = CameraRig.Cam;
            // damage numbers
            int n = 0;
            foreach (var ft in FX.Texts)
            {
                var sp = cam.WorldToScreenPoint(ft.pos);
                if (sp.z < 0) continue;
                if (n >= dmgPool.Count)
                {
                    var t = Txt(worldLayer, "Dmg", "", Lib.Rajdhani, 20, Color.white, TextAnchor.MiddleCenter, 2.2f);
                    t.rectTransform.sizeDelta = new Vector2(200, 40);
                    dmgPool.Add(t);
                }
                var tx = dmgPool[n++];
                tx.enabled = true;
                tx.text = ft.str;
                tx.fontSize = Mathf.RoundToInt(ft.size * 1.75f);
                float f = 1 - ft.t / ft.dur;
                var c = ft.c; c.a = Mathf.Min(1, f * 2); tx.color = c;
                float pop = 1f + Mathf.Max(0, 0.35f - ft.t) * 1.6f;
                tx.rectTransform.localScale = Vector3.one * pop;
                if (ScreenToCanvas(sp, out var lp)) tx.rectTransform.anchoredPosition = lp;
            }
            for (int i = n; i < dmgPool.Count; i++) if (dmgPool[i].enabled) dmgPool[i].enabled = false;

            // enemy hp bars (only when damaged)
            int h = 0;
            foreach (var e in Game.Enemies)
            {
                if (e.dead || e.boss || e.spawnT > 0) continue;
                // cursed elites always show their bar + curse name; others only once damaged
                if (e.hp >= e.maxHp && e.affix == Affix.None) continue;
                var sp = cam.WorldToScreenPoint(M.W(e.x, e.y, Enemies.ViewHeight(e) + 0.35f));
                if (sp.z < 0) continue;
                if (h >= hpPool.Count)
                {
                    var bg = Img(worldLayer, "EHP", Icons.White, new Color(0, 0, 0, 0.65f));
                    var trail = FillImg(bg.transform, "Trail", new Color(1f, 0.92f, 0.8f, 0.85f));
                    Inset(trail.rectTransform, 2);
                    var fill = FillImg(bg.transform, "Fill", M.Hex("#e0523f"));
                    Inset(fill.rectTransform, 2);
                    var ward = FillImg(bg.transform, "Ward", M.Hex("#7ad4ff", 0.95f));
                    Inset(ward.rectTransform, 2);
                    var label = Txt(bg.transform, "Affix", "", Lib.Rajdhani, 17, Color.white, TextAnchor.LowerCenter, 1.5f);
                    Place(label.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 0), new Vector2(0, 2), new Vector2(200, 22));
                    hpPool.Add(new HpBar { rt = bg.rectTransform, fill = fill, trail = trail, ward = ward, label = label });
                }
                var hb = hpPool[h++];
                if (!hb.rt.gameObject.activeSelf) hb.rt.gameObject.SetActive(true);
                float w = e.r * 2.1f * 2.0f;
                hb.rt.sizeDelta = new Vector2(w, 9);
                float fr = Mathf.Clamp01(e.hp / e.maxHp);
                hb.fill.fillAmount = fr;
                if (e.hpTrail < 0f) e.hpTrail = 1f;   // first hit: drain from full
                e.hpTrail = StepTrail(e.hpTrail, ref e.trailHold, fr, Time.unscaledDeltaTime);
                hb.trail.fillAmount = e.hpTrail;
                hb.ward.fillAmount = e.wardMax > 0 ? Mathf.Clamp01(e.ward / e.wardMax) : 0f;
                bool cursed = e.affix != Affix.None;
                hb.label.enabled = cursed;
                if (cursed) { hb.label.text = e.affix.ToString().ToUpperInvariant(); hb.label.color = Enemies.AffixColor(e.affix); }
                hb.fill.color = fr > 0.4f ? M.Hex("#e0523f") : M.Hex("#ff2a3a");
                if (ScreenToCanvas(sp, out var lp)) hb.rt.anchoredPosition = lp;
            }
            for (int i = h; i < hpPool.Count; i++) if (hpPool[i].rt.gameObject.activeSelf) hpPool[i].rt.gameObject.SetActive(false);
        }
    }

    // gentle lift + scale on hover for boon cards
    public class CardHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        bool over;
        public void OnPointerEnter(PointerEventData e) { over = true; SFX.Click(); }
        public void OnPointerExit(PointerEventData e) { over = false; }
        void Update()
        {
            float target = over ? 1.06f : 1f;
            float s = Mathf.Lerp(transform.localScale.x, target, 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime));
            transform.localScale = Vector3.one * s;
        }
    }
}
