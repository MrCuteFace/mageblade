// ============================================================
// Icons.cs — UI sprites. Panels, diamonds, the reticle and the
// vignette are rasterised from signed-distance shapes at startup.
// Boon / Sanctum / Blade Form / spell icons are rendered medallions
// in Resources/UI/Icons (Tools/Icons/make_icons.py), looked up by
// id; the old procedural glyphs remain as a fallback.
// ============================================================
using System.Collections.Generic;
using UnityEngine;

namespace MageBlade
{
    public static class Icons
    {
        public static Sprite Rounded, RoundedOutline, Diamond, Circle, Reticle, Vignette, Glow, White;
        static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();

        public static void Init()
        {
            White = MakeShape(4, (x, y) => 1f);
            Rounded = Make9(64, 16, false);
            RoundedOutline = Make9(64, 16, true);
            Diamond = MakeShape(64, (x, y) => Fill(1f - (Mathf.Abs(x) + Mathf.Abs(y) * 1.9f) / 0.95f, 64));
            Circle = MakeShape(64, (x, y) => Fill(0.95f - Mathf.Sqrt(x * x + y * y), 64));
            Glow = MakeShape(64, (x, y) => { float r = Mathf.Sqrt(x * x + y * y); float a = Mathf.Clamp01(1 - r); return a * a; });
            Reticle = MakeShape(96, (x, y) =>
            {
                float r = Mathf.Sqrt(x * x + y * y) * 96 / 2f; // px from center
                float v = Stroke(Mathf.Abs(r - 16f), 1.7f);
                v = Mathf.Max(v, Fill(3.2f - r, 1f));
                for (int i = 0; i < 4; i++)
                {
                    float a = i * Mathf.PI / 2 + Mathf.PI / 4;
                    v = Mathf.Max(v, Seg(x * 48, y * 48, Mathf.Cos(a) * 21, Mathf.Sin(a) * 21, Mathf.Cos(a) * 29, Mathf.Sin(a) * 29, 1.7f));
                }
                return v;
            });
            Vignette = MakeShape(128, (x, y) =>
            {
                float r = Mathf.Sqrt(x * x + y * y);
                return Mathf.Clamp01((r - 0.35f) / 0.75f);
            });
        }

        // ---------------- raster helpers (coords in -1..1) ----------------
        static float Fill(float sd, float res) => Mathf.Clamp01(sd * res * 0.5f + 0.5f);
        static float Stroke(float d, float w) => Mathf.Clamp01(w - d + 0.5f);

        // distance-based capsule in pixel units
        static float Seg(float px, float py, float ax, float ay, float bx, float by, float w)
        {
            float pax = px - ax, pay = py - ay, bax = bx - ax, bay = by - ay;
            float h = Mathf.Clamp01((pax * bax + pay * bay) / Mathf.Max(1e-5f, bax * bax + bay * bay));
            float dx = pax - bax * h, dy = pay - bay * h;
            return Stroke(Mathf.Sqrt(dx * dx + dy * dy), w);
        }

        static Sprite MakeShape(int n, System.Func<float, float, float> f)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2 - 1, v = (y + 0.5f) / n * 2 - 1;
                    px[y * n + x] = new Color(1, 1, 1, Mathf.Clamp01(f(u, v)));
                }
            t.SetPixels(px); t.Apply();
            return Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100);
        }

        static Sprite Make9(int n, int radius, bool outline)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float qx = Mathf.Max(Mathf.Abs(x + 0.5f - n / 2f) - (n / 2f - radius), 0);
                    float qy = Mathf.Max(Mathf.Abs(y + 0.5f - n / 2f) - (n / 2f - radius), 0);
                    float d = Mathf.Sqrt(qx * qx + qy * qy) - radius; // <0 inside
                    float a = outline ? Mathf.Clamp01(2.5f - Mathf.Abs(d + 1.5f)) : Mathf.Clamp01(0.5f - d);
                    px[y * n + x] = new Color(1, 1, 1, a);
                }
            t.SetPixels(px); t.Apply();
            return Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect,
                                 new Vector4(radius + 2, radius + 2, radius + 2, radius + 2));
        }

        // ---------------- rendered medallions ----------------
        static readonly Dictionary<string, Sprite> art = new Dictionary<string, Sprite>();

        /// <summary>Full-colour medallion for an id (boon, sanctum upgrade, form, spell_*),
        /// else the procedural glyph for fallbackKey. Medallions are drawn with a white tint.</summary>
        public static Sprite ForId(string id, string fallbackKey, out bool isArt)
        {
            var s = Art(id);
            isArt = s != null;
            return s != null ? s : Get(fallbackKey);
        }

        /// <summary>A rendered sprite from Resources/UI/Icons, or null. border (px) makes it 9-sliceable.</summary>
        public static Sprite Art(string name, Vector4 border = default)
        {
            if (art.TryGetValue(name, out var s)) return s;
            var tex = Resources.Load<Texture2D>("UI/Icons/" + name);
            if (tex != null)
                s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, border);
            art[name] = s;
            return s;
        }

        /// <summary>Tint for an icon image: medallions keep their own colours (dimmed by `dim`),
        /// fallback glyphs take the caller's colour.</summary>
        public static Color Tint(bool isArt, Color glyphColor, float dim = 1f) =>
            isArt ? new Color(dim, dim, dim, glyphColor.a) : glyphColor;

        // ---------------- icon library (128px, white on transparent) ----------------
        public static Sprite Get(string key)
        {
            if (cache.TryGetValue(key, out var s)) return s;
            s = MakeShape(128, (u, v) => Icon(key, u * 64, v * 64));
            cache[key] = s;
            return s;
        }

        static float Arc(float x, float y, float cx, float cy, float r, float a0, float a1, float w)
        {
            float a = Mathf.Atan2(y - cy, x - cx);
            float d = Mathf.Abs(Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) - r);
            bool inside = a >= a0 && a <= a1;
            if (!inside) return 0f;
            return Stroke(d, w);
        }

        static float Disc(float x, float y, float cx, float cy, float r) => Mathf.Clamp01(r - Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) + 0.5f);

        static float Poly(float x, float y, params float[] p)
        {
            bool inside = false;
            int n = p.Length / 2;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                float xi = p[i * 2], yi = p[i * 2 + 1], xj = p[j * 2], yj = p[j * 2 + 1];
                if (((yi > y) != (yj > y)) && (x < (xj - xi) * (y - yi) / (yj - yi + 1e-6f) + xi)) inside = !inside;
            }
            return inside ? 1f : 0f;
        }

        static float Max(params float[] v) { float m = 0; foreach (var f in v) m = Mathf.Max(m, f); return m; }

        // x right, y up, roughly -56..56 usable
        static float Icon(string k, float x, float y)
        {
            switch (k)
            {
                case "sword":
                    return Max(Seg(x, y, -30, -30, 30, 30, 4.5f), Seg(x, y, -36, -18, -18, -36, 4f), Seg(x, y, -44, -44, -33, -33, 4f));
                case "orb":
                    return Max(Stroke(Mathf.Abs(Mathf.Sqrt(x * x + y * y) - 26), 3.5f), Disc(x, y, -8, 8, 9) * 0.9f, Disc(x, y, 0, 0, 14) * 0.45f);
                case "gem":
                    return Max(Poly(x, y, 0, 40, 28, 12, 0, -40, -28, 12) * 0.85f, Seg(x, y, -28, 12, 28, 12, 2f));
                case "chevrons":
                    return Max(Seg(x, y, -34, 24, -10, 0, 5), Seg(x, y, -10, 0, -34, -24, 5), Seg(x, y, 0, 24, 24, 0, 5), Seg(x, y, 24, 0, 0, -24, 5));
                case "heart":
                    return Max(Disc(x, y, -14, 10, 17), Disc(x, y, 14, 10, 17), Poly(x, y, -30, 2, 30, 2, 0, -36));
                case "swirl":
                    return Max(Arc(x, y, 0, 0, 30, -2.6f, 2.2f, 3.5f), Arc(x, y, 0, 0, 18, -0.6f, 3.1f, 3.5f), Arc(x, y, 0, 0, 7, -3f, 1f, 3f));
                case "steps":
                    return Max(Poly(x, y, -30, -10, -16, -10, -14, 18, -26, 22), Poly(x, y, 8, -26, 22, -26, 24, 2, 12, 6), Disc(x, y, -22, -18, 6), Disc(x, y, 16, -34, 6));
                case "drop":
                    return Max(Disc(x, y, 0, -10, 22), Poly(x, y, -19, -2, 19, -2, 0, 40));
                case "shard":
                    return Max(Poly(x, y, 0, 42, 16, 0, 0, -42, -16, 0) * 0.9f, Poly(x, y, 26, 20, 34, 6, 26, -8, 18, 6) * 0.7f, Poly(x, y, -26, 18, -20, 6, -26, -6, -32, 6) * 0.7f);
                case "twin":
                    return Max(Arc(x, y, -16, 0, 26, -1.0f, 1.0f, 4f), Arc(x, y, 6, 0, 26, -1.0f, 1.0f, 4f));
                case "snow":
                {
                    float v = 0;
                    for (int i = 0; i < 6; i++)
                    {
                        float a = i / 6f * Mathf.PI * 2;
                        float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                        v = Max(v, Seg(x, y, ca * 6, sa * 6, ca * 40, sa * 40, 3.5f));
                        float bx = ca * 26, by = sa * 26;
                        v = Max(v, Seg(x, y, bx, by, bx + Mathf.Cos(a + 2.2f) * 11, by + Mathf.Sin(a + 2.2f) * 11, 3f),
                                   Seg(x, y, bx, by, bx + Mathf.Cos(a - 2.2f) * 11, by + Mathf.Sin(a - 2.2f) * 11, 3f));
                    }
                    return v;
                }
                case "bolt":
                    return Poly(x, y, 6, 44, -22, -2, -4, -2, -12, -44, 22, 8, 4, 8);
                case "shield":
                    return Max(Poly(x, y, -30, 34, 30, 34, 30, 0, 0, -40, -30, 0) * 0.35f, Seg(x, y, -30, 34, 30, 34, 3.5f), Seg(x, y, -30, 34, -30, 0, 3.5f),
                               Seg(x, y, 30, 34, 30, 0, 3.5f), Seg(x, y, -30, 0, 0, -40, 3.5f), Seg(x, y, 30, 0, 0, -40, 3.5f));
                case "wave":
                    return Max(Arc(x, y, -14, 0, 32, -1.1f, 1.1f, 6f), Arc(x, y, -14, 0, 32, -0.8f, 0.8f, 2.5f));
                case "chain":
                    return Max(Seg(x, y, -36, 30, -8, 8, 3.5f), Seg(x, y, -8, 8, -18, -4, 3.5f), Seg(x, y, -18, -4, 14, -26, 3.5f), Disc(x, y, -36, 30, 6), Disc(x, y, 30, -34, 7), Seg(x, y, 14, -26, 30, -34, 3.5f));
                case "crack":
                    return Max(Poly(x, y, 0, 40, 34, 0, 0, -40, -34, 0) * 0.35f, Seg(x, y, 0, 40, 34, 0, 3), Seg(x, y, 34, 0, 0, -40, 3), Seg(x, y, 0, -40, -34, 0, 3), Seg(x, y, -34, 0, 0, 40, 3),
                               Seg(x, y, -6, 30, 4, 6, 3), Seg(x, y, 4, 6, -8, -10, 3), Seg(x, y, -8, -10, 6, -30, 3));
                case "trail":
                    return Max(Disc(x, y, 24, 20, 12), Disc(x, y, 0, 0, 9) * 0.75f, Disc(x, y, -20, -16, 7) * 0.55f, Disc(x, y, -36, -30, 5) * 0.35f);
                case "flame":
                    return Max(Disc(x, y, 0, -14, 22), Poly(x, y, -21, -8, 21, -8, 6, 44, 0, 20, -10, 30), Disc(x, y, 0, -18, 10) * 0.3f);
                case "fang":
                    return Max(Poly(x, y, -32, 30, -8, 30, -20, -26), Poly(x, y, 8, 30, 32, 30, 20, -26), Seg(x, y, -40, 34, 40, 34, 3.5f));
                case "candle":
                    return Max(Poly(x, y, -12, -40, 12, -40, 12, 8, -12, 8), Disc(x, y, 0, 22, 9), Poly(x, y, -8, 20, 8, 20, 0, 40));
                default:
                    return Disc(x, y, 0, 0, 24);
            }
        }
    }
}
