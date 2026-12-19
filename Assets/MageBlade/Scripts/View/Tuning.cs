// ============================================================
// Tuning.cs — presentation constants for the generated assets
// (weapon grips relative to hand bones, clip timing windows).
// Calibrated against the Meshy rigs.
// ============================================================
using UnityEngine;

namespace MageBlade
{
    public static class Tuning
    {
        // Meshy hand bones: +Y runs along the fingers, +Z out of the back of the hand.
        // A held blade points out of the fist (bone +Z rotated toward the thumb side).
        public static Vector3 SwordDir = new Vector3(0f, 0.15f, 1f);
        public static Vector3 SwordUp = new Vector3(0f, 1f, 0f);
        public static float SwordGrip = 0.12f;
        public static Vector3 SwordOffset = new Vector3(0f, 0.08f, 0.02f);

        // slash clips: normalized start + how much of the clip to cover per swing
        public static float[] SlashStart = { 0.18f, 0.12f, 0.2f };
        public static float[] SlashSpan = { 0.45f, 0.45f, 0.45f };

        public static float DodgeSpeed = 2.6f, DodgeStart = 0.08f;
        public static float RunSpeed = 1.0f;

        // directional run: hips turn toward the move direction (clamped), the spine keeps the aim;
        // moving more than BackpedalEnter degrees away from the aim plays the run clip in reverse
        public static float MaxLegTwist = 75f;
        public static float BackpedalEnter = 100f, BackpedalExit = 80f;
        public static float BackpedalSpeed = 0.85f;
        // strafe clips (archer): used when moving between StrafeMin and 180-StrafeMin degrees off
        // the facing. Meshy strafe clips play in place, so their direction can't be read from the
        // data: flip StrafeClipMovesRight if archers step against their sideways motion.
        public static float StrafeMin = 55f, MaxStrafeTwist = 35f;
        public static bool StrafeClipMovesRight = true;
        // enemies below this measured speed (px/s) stand idle instead of running in place
        public static float IdleBelowSpeed = 18f;

        // per-character model yaw correction (degrees) if a rig faces the wrong way
        public static float ModelYaw = 0f;

        // characters are drawn a bit larger than their collision radius so they read from the 3/4 camera
        public const float VS = 1.25f;
    }
}
