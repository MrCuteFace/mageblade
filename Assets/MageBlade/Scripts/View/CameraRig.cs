// ============================================================
// CameraRig.cs — 3/4 top-down follow camera. Chases the player,
// leads slightly toward the cursor (as in main.js), applies
// trauma shake, and slowly orbits the arena on the title screen.
// ============================================================
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace MageBlade
{
    public static class CameraRig
    {
        public static Camera Cam;
        public static float cx, cy;       // camera focus in plane px (camera.x / camera.y)
        const float Pitch = 62f, Dist = 17.5f, Fov = 40f;
        static float orbit;

        public static void Init(Transform parent)
        {
            var go = new GameObject("MainCamera");
            go.tag = "MainCamera";
            go.transform.SetParent(parent, false);
            Cam = go.AddComponent<Camera>();
            Cam.clearFlags = CameraClearFlags.SolidColor;
            Cam.backgroundColor = M.Hex("#07060c");
            Cam.fieldOfView = Fov;
            Cam.nearClipPlane = 0.3f;
            Cam.farClipPlane = 140f;
            Cam.allowHDR = true;
            Cam.allowMSAA = true;
            go.AddComponent<AudioListener>();
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;
            data.renderShadows = true;
        }

        // close-up framing used by the autotest character photos
        public static bool Photo;
        public static Vector3 PhotoFocus;
        public static float PhotoYaw, PhotoDist = 4f, PhotoPitch = 10f;

        public static void Follow(float dt)
        {
            if (Photo)
            {
                var r = Quaternion.Euler(PhotoPitch, PhotoYaw, 0);
                Cam.transform.SetPositionAndRotation(PhotoFocus - r * Vector3.forward * PhotoDist, r);
                return;
            }
            const float lead = 0.13f;
            float tx = Player.x + (GameInput.MouseWX - Player.x) * lead;
            float ty = Player.y + (GameInput.MouseWY - Player.y) * lead;
            cx = M.Damp(cx, tx, 8, dt);
            cy = M.Damp(cy, ty, 8, dt);
            Place(0f, 0f);
        }

        public static void Snap() { cx = Player.x; cy = Player.y; Place(0f, 0f); }

        // slow ambient drift on the menu: high, wide orbit over the arena
        public static void Title(float realDt)
        {
            orbit += realDt * 0.05f;
            cx = Mathf.Sin(Time.unscaledTime / 5f) * 130;
            cy = Mathf.Cos(Time.unscaledTime / 6.3f) * 100;
            Place(orbit * Mathf.Rad2Deg, 9f);
        }

        static void Place(float yaw, float extra)
        {
            var focus = M.W(cx, cy, 0.8f);
            var rot = Quaternion.Euler(Pitch - extra * 0.6f, yaw, 0);
            var pos = focus - rot * Vector3.forward * (Dist + extra);
            Cam.transform.SetPositionAndRotation(pos + FX.ShakeOffset, rot);
        }
    }
}
