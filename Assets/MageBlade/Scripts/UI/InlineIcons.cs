// ============================================================
// InlineIcons.cs — small ability / boon medallions inside rich text.
// uGUI Text can't embed images, so each keyword gets an invisible
// placeholder glyph in front of it; the text is laid out with a
// TextGenerator, the placeholder quads are found by their zero alpha,
// and an Image is placed on each one. Works on inactive panels too.
// ============================================================
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;

namespace MageBlade
{
    public static class InlineIcons
    {
        // the glyph that reserves room for an icon (about one em wide), drawn fully transparent
        const string Slot = "<color=#00000000>W</color>";

        struct Rule { public Regex re; public string icon; }
        static List<Rule> rules;
        // explicit icon with no keyword, e.g. a price: "120 {icon:ember}"
        static readonly Regex Token = new Regex(@"\{icon:([a-z_]+)\}");

        static void Build()
        {
            rules = new List<Rule>();
            void Add(string pattern, string icon) =>
                rules.Add(new Rule { re = new Regex(@"\b(" + pattern + @")\b", RegexOptions.IgnoreCase), icon = icon });
            // boon names first, so "Static Edge" is never split into a generic keyword
            foreach (var u in Upgrades.All)
                if (u.rarity != Rarity.Altar) Add(Regex.Escape(u.name), u.id);
            Add("blade wave", "spell_wave");
            Add("frost nova", "spell_nova");
            Add("skyfall", "spell_skyfall");
            Add("dash(?:ing|es)?", "spell_dash");
            Add("sword|combo hit", "spell_sword");
        }

        /// <summary>Set `rich` on the text with a medallion before each ability or boon name
        /// (and in place of each {icon:name} token).</summary>
        public static void Apply(Text text, string rich)
        {
            if (rules == null) Build();
            // one icon per keyword match; never touch text inside <...> tags
            var icons = new List<string>();
            var parts = Regex.Split(rich, "(<[^>]*>)");
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].StartsWith("<")) continue;
                parts[i] = Tag(parts[i], icons);
            }
            text.text = string.Concat(parts);
            foreach (Transform c in text.transform) if (c.name == "InlineIcon") Object.Destroy(c.gameObject);
            if (icons.Count == 0) return;

            var size = text.rectTransform.rect.size;
            var settings = text.GetGenerationSettings(size);
            var gen = new TextGenerator();
            gen.Populate(text.text, settings);
            float ppu = settings.scaleFactor > 0 ? settings.scaleFactor : 1f;
            var verts = gen.verts;
            int k = 0;
            float icon = text.fontSize * 1.15f;
            for (int v = 0; v + 3 < verts.Count && k < icons.Count; v += 4)
            {
                if (verts[v].color.a != 0) continue;
                Vector2 c = (verts[v].position + verts[v + 2].position) * 0.5f / ppu;
                var spr = Icons.Art(icons[k++]);
                if (spr == null) continue;
                var go = new GameObject("InlineIcon", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(text.transform, false);
                var im = go.GetComponent<Image>();
                im.sprite = spr; im.raycastTarget = false; im.preserveAspect = true;
                var rt = im.rectTransform;
                rt.anchorMin = rt.anchorMax = text.rectTransform.pivot;
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(icon, icon);
                // glyph quads sit on the baseline box; nudge up a touch to centre on lowercase text
                rt.anchoredPosition = c + new Vector2(0, text.fontSize * 0.04f);
            }
        }

        static string Tag(string s, List<string> icons)
        {
            // find the earliest match of any rule, tag it, continue after it
            var sb = new System.Text.StringBuilder();
            int pos = 0;
            while (pos < s.Length)
            {
                Match best = null; string bestIcon = null;
                var tok = Token.Match(s, pos);
                if (tok.Success) { best = tok; bestIcon = tok.Groups[1].Value; }
                foreach (var r in rules)
                {
                    var m = r.re.Match(s, pos);
                    if (m.Success && (best == null || m.Index < best.Index || (m.Index == best.Index && m.Length > best.Length)))
                    { best = m; bestIcon = r.icon; }
                }
                if (best == null) break;
                sb.Append(s, pos, best.Index - pos);
                if (best == tok) sb.Append(Slot);
                else sb.Append(Slot).Append(' ').Append(best.Value);
                icons.Add(bestIcon);
                pos = best.Index + best.Length;
            }
            sb.Append(s, pos, s.Length - pos);
            return sb.ToString();
        }
    }
}
