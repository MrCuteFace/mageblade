// ============================================================
// GameInput.cs — keyboard + mouse and gamepad (Input System).
// Whichever device was touched last is "active": with a gamepad
// the right stick aims (or the move direction when it rests) and
// spells target a point ahead of the mage.
//
// Gamepad: L-stick move · R-stick aim · X / RT sword · A / LT dash
//          RB Blade Wave · LB Frost Nova · Y Skyfall · Start pause
// ============================================================
using UnityEngine;
using UnityEngine.InputSystem;

namespace MageBlade
{
    public static class GameInput
    {
        public static Vector2 MouseScreen;   // pixels, origin bottom-left (Unity convention)
        public static float MouseWX, MouseWY; // aim point on the arena plane, in px units
        public static bool BlockGameplayClick; // set while a UI button consumed the click
        public static bool UsingPad;
        public static Vector2 PadAim = new Vector2(1, 0);   // plane direction (x right, y down)

        // scripted input for the -mbauto verification mode (see Autotest.cs)
        public static bool Auto;
        public static float AutoX, AutoY;              // move direction
        public static bool AutoLmb, AutoRmb, AutoDash;
        public static readonly System.Collections.Generic.HashSet<Key> AutoKeys = new System.Collections.Generic.HashSet<Key>();

        static Keyboard Kb => Keyboard.current;
        static Mouse Ms => Mouse.current;
        static Gamepad Pad => Gamepad.current;
        const float Dead = 0.3f;

        public static bool Down(Key k) => Kb != null && Kb[k].isPressed;
        public static bool Just(Key k) => (Kb != null && Kb[k].wasPressedThisFrame) || (Auto && AutoKeys.Contains(k));

        static bool PadJust(System.Func<Gamepad, UnityEngine.InputSystem.Controls.ButtonControl> b) => Pad != null && b(Pad).wasPressedThisFrame;

        // ---- actions ----
        public static bool AttackJust => (((Ms != null && Ms.leftButton.wasPressedThisFrame) || (Auto && AutoLmb)) && !BlockGameplayClick)
                                         || PadJust(p => p.buttonWest) || PadJust(p => p.rightTrigger);
        public static bool WaveJust => (Ms != null && Ms.rightButton.wasPressedThisFrame) || (Auto && AutoRmb) || PadJust(p => p.rightShoulder);
        public static bool NovaJust => Just(Key.Q) || PadJust(p => p.leftShoulder);
        public static bool StormJust => Just(Key.E) || PadJust(p => p.buttonNorth);
        public static bool DashJust => Just(Key.Space) || Just(Key.LeftShift) || (Auto && AutoDash) || PadJust(p => p.buttonSouth) || PadJust(p => p.leftTrigger);
        public static bool PauseJust => Just(Key.Escape) || Just(Key.P) || PadJust(p => p.startButton);
        public static bool RerollJust => Just(Key.R) || PadJust(p => p.buttonNorth);

        // legacy names used by older code paths
        public static bool LmbJust => AttackJust;
        public static bool RmbJust => WaveJust;

        /// <summary>Movement intent on the arena plane (x right, y down), length 0..1.</summary>
        public static Vector2 Move
        {
            get
            {
                float ix = 0, iy = 0;
                if (Down(Key.W) || Down(Key.UpArrow) || (Auto && AutoY < -0.3f)) iy -= 1;
                if (Down(Key.S) || Down(Key.DownArrow) || (Auto && AutoY > 0.3f)) iy += 1;
                if (Down(Key.A) || Down(Key.LeftArrow) || (Auto && AutoX < -0.3f)) ix -= 1;
                if (Down(Key.D) || Down(Key.RightArrow) || (Auto && AutoX > 0.3f)) ix += 1;
                var v = new Vector2(ix, iy);
                if (Pad != null)
                {
                    var s = Pad.leftStick.ReadValue();
                    if (s.magnitude > Dead) v += new Vector2(s.x, -s.y);
                }
                return v.sqrMagnitude > 1f ? v.normalized : v;
            }
        }

        public static void Update(Camera cam)
        {
            DetectDevice();
            if (Auto) return; // autotest drives the cursor directly

            if (UsingPad)
            {
                var r = Pad != null ? Pad.rightStick.ReadValue() : Vector2.zero;
                if (r.magnitude > 0.35f) PadAim = new Vector2(r.x, -r.y).normalized;
                else { var m = Move; if (m.magnitude > 0.3f) PadAim = m.normalized; }
                MouseWX = Player.x + PadAim.x * 240f;
                MouseWY = Player.y + PadAim.y * 240f;
                if (cam != null) MouseScreen = cam.WorldToScreenPoint(M.W(MouseWX, MouseWY));
                return;
            }

            if (Ms != null) MouseScreen = Ms.position.ReadValue();
            if (cam == null) return;
            // project the cursor onto the ground plane (y = 0)
            var ray = cam.ScreenPointToRay(new Vector3(MouseScreen.x, MouseScreen.y, 0f));
            if (Mathf.Abs(ray.direction.y) > 1e-4f)
            {
                float t = -ray.origin.y / ray.direction.y;
                if (t > 0f)
                {
                    var p = ray.origin + ray.direction * t;
                    var pl = M.ToPlane(p);
                    MouseWX = pl.x; MouseWY = pl.y;
                }
            }
        }

        static void DetectDevice()
        {
            if (Auto) { UsingPad = false; return; }
            if (Pad != null)
            {
                bool padActive = Pad.leftStick.ReadValue().magnitude > Dead || Pad.rightStick.ReadValue().magnitude > Dead
                                 || Pad.buttonSouth.wasPressedThisFrame || Pad.buttonWest.wasPressedThisFrame
                                 || Pad.buttonNorth.wasPressedThisFrame || Pad.buttonEast.wasPressedThisFrame
                                 || Pad.rightTrigger.wasPressedThisFrame || Pad.leftTrigger.wasPressedThisFrame
                                 || Pad.startButton.wasPressedThisFrame || Pad.dpad.ReadValue().sqrMagnitude > 0.1f;
                if (padActive && !UsingPad) { UsingPad = true; UI.OnDeviceChanged(); }
            }
            bool kbm = (Ms != null && (Ms.delta.ReadValue().sqrMagnitude > 4f || Ms.leftButton.wasPressedThisFrame || Ms.rightButton.wasPressedThisFrame))
                       || (Kb != null && Kb.anyKey.wasPressedThisFrame);
            if (kbm && UsingPad) { UsingPad = false; UI.OnDeviceChanged(); }
        }
    }
}
