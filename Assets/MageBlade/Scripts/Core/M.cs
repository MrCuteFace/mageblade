// ============================================================
// M.cs — math helpers shared by everything.
// Gameplay runs in the original game's 2D "pixel" space (x right,
// y down) so every tuning number carries over unchanged. W()/Dir()
// map that plane onto the 3D world (1 m = 40 px, y-down -> -Z).
// ============================================================
using UnityEngine;

namespace MageBlade
{
    public static class M
    {
        public const float TAU = Mathf.PI * 2f;
        public const float PI = Mathf.PI;
        public const float S = 1f / 40f;          // px -> meters
        public const float ARENA_R = 840f;

        public static float Clamp(float v, float a, float b) => v < a ? a : (v > b ? b : v);
        public static float Lerp(float a, float b, float t) => a + (b - a) * t;
        public static float Rand(float a, float b) => a + Random.value * (b - a);
        public static int RandI(int a, int b) => Mathf.FloorToInt(Rand(a, b + 1));
        public static bool Chance(float p) => Random.value < p;
        public static T Choice<T>(T[] arr) => arr[Random.Range(0, arr.Length)];

        public static float Dist(float x1, float y1, float x2, float y2)
        {
            float dx = x2 - x1, dy = y2 - y1;
            return Mathf.Sqrt(dx * dx + dy * dy);
        }
        public static float Dist2(float x1, float y1, float x2, float y2)
        {
            float dx = x2 - x1, dy = y2 - y1;
            return dx * dx + dy * dy;
        }
        public static float AngTo(float x1, float y1, float x2, float y2) => Mathf.Atan2(y2 - y1, x2 - x1);

        // shortest signed angular difference a -> b, in [-PI, PI]
        public static float AngDiff(float a, float b)
        {
            float d = (b - a) % TAU;
            if (d > PI) d -= TAU;
            if (d < -PI) d += TAU;
            return d;
        }

        // frame-rate independent exponential approach
        public static float Damp(float cur, float target, float rate, float dt) => Lerp(cur, target, 1f - Mathf.Exp(-rate * dt));

        public static float EaseOutCubic(float t) => 1f - Mathf.Pow(1f - t, 3f);
        public static float EaseOutQuad(float t) => 1f - (1f - t) * (1f - t);

        public static string FmtTime(float sec)
        {
            int m = Mathf.FloorToInt(sec / 60f), s = Mathf.FloorToInt(sec % 60f);
            return m + ":" + (s < 10 ? "0" : "") + s;
        }

        // ---- plane <-> world ----
        public static Vector3 W(float x, float y, float h = 0f) => new Vector3(x * S, h, -y * S);
        public static Vector3 Dir(float a) => new Vector3(Mathf.Cos(a), 0f, -Mathf.Sin(a));
        public static Quaternion Yaw(float a) => Quaternion.Euler(0f, 90f + a * Mathf.Rad2Deg, 0f);
        public static Vector2 ToPlane(Vector3 w) => new Vector2(w.x / S, -w.z / S);

        public static Color Hex(string hex, float a = 1f)
        {
            ColorUtility.TryParseHtmlString(hex, out var c);
            c.a = a;
            return c;
        }
    }
}
