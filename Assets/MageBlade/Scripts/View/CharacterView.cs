// ============================================================
// CharacterView.cs — a Meshy-generated rigged character.
// Plays role clips ("idle", "run", "slash1", ...) through a
// manually evaluated PlayableGraph (so hitstop / slow-mo freeze
// animation in lockstep with gameplay), crossfades between them,
// pins hip drift so clips play in place, attaches weapon props to
// hand bones, and renders an additive fresnel overlay pass for
// hit flashes, freezing, burning, elites and full mana.
// ============================================================
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace MageBlade
{
    public class CharacterView : MonoBehaviour
    {
        public string CharName;
        public Transform Model;            // instantiated FBX root (child of this)
        public Transform Hips, Head, RightHand, LeftHand;
        readonly List<Transform> spine = new List<Transform>();   // Spine, Spine01, Spine02 (root -> chest)
        public SkinnedMeshRenderer MainSkin;
        public float Height = 1.8f;

        readonly Dictionary<string, AnimationClip> clips = new Dictionary<string, AnimationClip>();
        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        AnimationClipPlayable cur, prev;
        bool hasCur, hasPrev;
        float fadeT, fadeDur;
        public string CurRole { get; private set; } = "";
        float curSpeed = 1f;

        Vector3 hipsBind;           // hips position in this transform's local space at bind
        readonly List<Renderer> renderers = new List<Renderer>();
        readonly List<int> overlayIndex = new List<int>();
        MaterialPropertyBlock mpb;
        bool visible = true;

        // overlay inputs (set by owners each frame)
        public Color FlashAdd, RimColor;
        public float RimPower = 2.2f;

        // lower-body twist (degrees about world up): hips turn toward the move direction,
        // the spine unwinds it so the chest/arms keep facing this transform's forward.
        // Driven by Locomote(); eases back to 0 on any frame Locomote() isn't called.
        public float LegTwist { get; private set; }
        float twistTarget;
        bool backpedal;

        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int RimId = Shader.PropertyToID("_RimColor");
        static readonly int RimPowId = Shader.PropertyToID("_RimPower");

        static readonly Dictionary<string, Dictionary<string, AnimationClip>> clipCache =
            new Dictionary<string, Dictionary<string, AnimationClip>>();

        public static readonly string[] AllRoles =
        {
            "idle", "run", "slash1", "slash2", "slash3", "dodge", "cast", "cast2", "hit", "death",
            "attack", "shoot", "strafe", "charge", "windup", "stun", "bash", "block", "channel",
            "cleave", "slam", "roar", "summon",
        };

        public static CharacterView Create(string charName, float height, Transform parent)
        {
            var prefab = Lib.LoadModel("Characters/" + charName + "/" + charName);
            var go = new GameObject("CV_" + charName);
            go.transform.SetParent(parent, false);
            var cv = go.AddComponent<CharacterView>();
            cv.CharName = charName;
            cv.Height = height;
            cv.mpb = new MaterialPropertyBlock();
            if (prefab == null)
            {
                Debug.LogWarning("[MageBlade] missing model for " + charName + ", using placeholder");
                cv.BuildPlaceholder();
                return cv;
            }
            cv.Model = Instantiate(prefab, go.transform, false).transform;
            cv.Model.name = "Model";
            cv.Setup();
            return cv;
        }

        void BuildPlaceholder()
        {
            var cap = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Destroy(cap.GetComponent<Collider>());
            cap.transform.SetParent(transform, false);
            cap.transform.localScale = new Vector3(Height * 0.35f, Height * 0.5f, Height * 0.35f);
            cap.transform.localPosition = new Vector3(0, Height * 0.5f, 0);
            Model = cap.transform;
            renderers.Add(cap.GetComponent<Renderer>());
            AddOverlays();
        }

        void Setup()
        {
            foreach (var t in Model.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name;
                if (Hips == null && n.EndsWith("Hips")) Hips = t;
                else if (Head == null && n == "Head") Head = t;
                else if (RightHand == null && n == "RightHand") RightHand = t;
                else if (LeftHand == null && n == "LeftHand") LeftHand = t;
                else if (n.StartsWith("Spine")) spine.Add(t);
            }
            spine.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            MainSkin = Model.GetComponentInChildren<SkinnedMeshRenderer>();
            // Meshy's rigged export routes the base colour into emission; use our own PBR material
            Lib.ApplyMat(Model, Lib.Mat("char_" + CharName));
            foreach (var r in Model.GetComponentsInChildren<Renderer>(true))
            {
                renderers.Add(r);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;
            }

            // normalise height (bind pose): use the skinned mesh bounds
            float h = 0f;
            if (MainSkin != null)
            {
                var b = MainSkin.sharedMesh.bounds;
                // rough world height of the bind mesh
                var ls = MainSkin.transform.lossyScale;
                var size = MainSkin.transform.rotation * Vector3.Scale(b.size, ls);
                h = Mathf.Abs(size.y);
            }
            if (h > 0.05f && Mathf.Abs(h - Height) / Height > 0.08f)
                Model.localScale *= Height / h;

            // animation
            var animator = Model.GetComponent<Animator>();
            if (animator == null) animator = Model.gameObject.AddComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            LoadClips();
            graph = PlayableGraph.Create("CV_" + CharName);
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var output = AnimationPlayableOutput.Create(graph, "Anim", animator);
            mixer = AnimationMixerPlayable.Create(graph, 2);
            output.SetSourcePlayable(mixer);
            graph.Play();

            if (Hips != null) hipsBind = transform.InverseTransformPoint(Hips.position);
            AddOverlays();
            Play("idle", 0f);
            Evaluate(0f);
        }

        void LoadClips()
        {
            if (!clipCache.TryGetValue(CharName, out var dict))
            {
                dict = new Dictionary<string, AnimationClip>();
                foreach (var role in AllRoles)
                {
                    // extracted clip (MageBlade ▸ Extract Animation Clips), else the source FBX
                    var c = Resources.Load<AnimationClip>("Anim/" + CharName + "/" + role)
                            ?? Lib.LoadClip("Characters/" + CharName + "/" + CharName + "@" + role);
                    if (c != null) dict[role] = c;
                }
                clipCache[CharName] = dict;
            }
            foreach (var kv in dict) clips[kv.Key] = kv.Value;
        }

        void AddOverlays()
        {
            foreach (var r in renderers)
            {
                var mats = r.sharedMaterials;
                var list = new List<Material>(mats) { Lib.Fresnel };
                r.sharedMaterials = list.ToArray();
                overlayIndex.Add(list.Count - 1);
            }
        }

        public bool Has(string role) => clips.ContainsKey(role);

        public float ClipLength(string role) => clips.TryGetValue(role, out var c) ? c.length : 1f;

        /// <summary>Crossfade to a role clip. normStart picks where in the clip to begin.</summary>
        public void Play(string role, float fade = 0.12f, float speed = 1f, bool restart = false, float normStart = 0f)
        {
            if (!graph.IsValid()) return;
            if (!clips.TryGetValue(role, out var clip))
            {
                if (role != "idle" && clips.TryGetValue("idle", out clip)) role = "idle";
                else return;
            }
            if (role == CurRole && !restart && hasCur)
            {
                SetSpeed(speed);
                return;
            }
            if (hasPrev) { graph.Disconnect(mixer, 1); prev.Destroy(); hasPrev = false; }
            if (hasCur)
            {
                graph.Disconnect(mixer, 0);
                prev = cur; hasPrev = true;
                graph.Connect(prev, 0, mixer, 1);
            }
            cur = AnimationClipPlayable.Create(graph, clip);
            cur.SetApplyFootIK(false);
            cur.SetTime(normStart * clip.length);
            cur.SetSpeed(speed);
            hasCur = true;
            curSpeed = speed;
            graph.Connect(cur, 0, mixer, 0);
            fadeDur = hasPrev ? Mathf.Max(0.0001f, fade) : 0f;
            fadeT = 0f;
            mixer.SetInputWeight(0, hasPrev && fade > 0f ? 0f : 1f);
            mixer.SetInputWeight(1, hasPrev && fade > 0f ? 1f : 0f);
            CurRole = role;
        }

        public void SetSpeed(float s)
        {
            if (hasCur && !Mathf.Approximately(s, curSpeed)) { cur.SetSpeed(s); curSpeed = s; }
        }

        public float NormTime
        {
            get
            {
                if (!hasCur) return 0f;
                var c = cur.GetAnimationClip();
                return c == null || c.length <= 0f ? 0f : (float)(cur.GetTime() / c.length);
            }
        }

        public void Evaluate(float dt)
        {
            if (!graph.IsValid()) { ApplyOverlay(); return; }
            if (hasPrev && fadeDur > 0f)
            {
                fadeT += dt;
                float w = Mathf.Clamp01(fadeT / fadeDur);
                mixer.SetInputWeight(0, w);
                mixer.SetInputWeight(1, 1f - w);
                if (w >= 1f) { graph.Disconnect(mixer, 1); prev.Destroy(); hasPrev = false; }
            }
            // clamp non-looping clips at their last frame
            if (hasCur)
            {
                var c = cur.GetAnimationClip();
                if (c != null && !c.isLooping && cur.GetTime() > c.length - 0.001f) cur.SetTime(c.length - 0.001f);
                // reversed loops (backpedal): keep time positive so the clip wraps
                if (c != null && c.isLooping && c.length > 0f && cur.GetTime() + curSpeed * dt < 0) cur.SetTime(cur.GetTime() + c.length);
            }
            graph.Evaluate(dt);
            LegTwist = Mathf.Lerp(LegTwist, twistTarget, 1f - Mathf.Exp(-14f * dt));
            twistTarget = 0f;
            PinHips();
            ApplyTwist();
            ApplyOverlay();
        }

        // keep clips in place: lock the hips' horizontal offset to the bind pose
        void PinHips()
        {
            if (Hips == null) return;
            var p = transform.InverseTransformPoint(Hips.position);
            p.x = hipsBind.x; p.z = hipsBind.z;
            Hips.position = transform.TransformPoint(p);
        }

        /// <summary>
        /// Directional locomotion from a single forward run clip: legs point along the movement
        /// (clamped twist, the spine keeps the aim), the run plays in reverse when moving away
        /// from where the body faces, and a strafe clip (if given) covers sideways movement.
        /// moveAng is the movement direction on the gameplay plane. Call every frame you move.
        /// </summary>
        public void Locomote(float moveAng, float playback, string runRole = "run", string strafeRole = null, float fade = 0.12f)
        {
            float off = Mathf.DeltaAngle(transform.eulerAngles.y, M.Yaw(moveAng).eulerAngles.y); // + = to the right
            float a = Mathf.Abs(off);
            if (strafeRole != null && Has(strafeRole) && a > Tuning.StrafeMin && a < 180f - Tuning.StrafeMin)
            {
                bool right = off > 0f;
                twistTarget = Mathf.Clamp(off - (right ? 90f : -90f), -Tuning.MaxStrafeTwist, Tuning.MaxStrafeTwist);
                backpedal = a > 90f;
                Play(strafeRole, fade, right == Tuning.StrafeClipMovesRight ? playback : -playback);
                return;
            }
            backpedal = backpedal ? a > Tuning.BackpedalExit : a > Tuning.BackpedalEnter;
            float legs = backpedal ? off - Mathf.Sign(off) * 180f : off;
            twistTarget = Mathf.Clamp(legs, -Tuning.MaxLegTwist, Tuning.MaxLegTwist);
            Play(runRole, fade, backpedal ? -playback * Tuning.BackpedalSpeed : playback);
        }

        void ApplyTwist()
        {
            if (Hips == null || Mathf.Abs(LegTwist) < 0.01f) return;
            Hips.rotation = Quaternion.AngleAxis(LegTwist, Vector3.up) * Hips.rotation;
            if (spine.Count == 0) return;
            // unwind evenly over the spine chain (parent first, so each bone inherits the previous step)
            var step = Quaternion.AngleAxis(-LegTwist / spine.Count, Vector3.up);
            foreach (var b in spine) b.rotation = step * b.rotation;
        }

        void ApplyOverlay()
        {
            for (int i = 0; i < renderers.Count; i++)
            {
                var r = renderers[i];
                if (r == null) continue;
                mpb.Clear();
                mpb.SetColor(ColorId, FlashAdd);
                mpb.SetColor(RimId, RimColor);
                mpb.SetFloat(RimPowId, RimPower);
                r.SetPropertyBlock(mpb, overlayIndex[i]);
            }
        }

        public void SetVisible(bool v)
        {
            if (v == visible) return;
            visible = v;
            foreach (var r in renderers) if (r != null) r.enabled = v;
            foreach (var w in weapons) foreach (var r in w.GetComponentsInChildren<Renderer>()) r.enabled = v;
        }

        // ---------------- weapons ----------------
        readonly List<Transform> weapons = new List<Transform>();

        /// <summary>
        /// Attach a prop to a bone. The prop's longest axis is aligned with
        /// boneDir (in bone space), it is scaled so that axis spans `length` m,
        /// and gripAt (0..1 along that axis, from its negative end) sits on the bone.
        /// </summary>
        public Transform Attach(string prop, Transform bone, float length, Vector3 boneDir, Vector3 boneUp, float gripAt, Vector3 offset, bool flip = false)
        {
            if (bone == null) return null;
            var prefab = Lib.LoadModel("Props/" + prop);
            if (prefab == null) return null;
            var holder = new GameObject("W_" + prop).transform;
            holder.SetParent(bone, false);
            holder.localPosition = offset;
            holder.localRotation = Quaternion.LookRotation(boneDir, boneUp);
            // compensate bone scale so the weapon size is in world meters
            var ls = bone.lossyScale;
            holder.localScale = new Vector3(1f / ls.x, 1f / ls.y, 1f / ls.z);

            var inst = Instantiate(prefab, holder, false).transform;
            Lib.ApplyMat(inst, Lib.Mat("prop_" + prop));
            var b = PropBounds(inst);
            // longest axis of the prop in its own space
            Vector3 s = b.size;
            Vector3 axis = s.x >= s.y && s.x >= s.z ? Vector3.right : (s.y >= s.z ? Vector3.up : Vector3.forward);
            float len = Mathf.Max(s.x, Mathf.Max(s.y, s.z));
            float k = length / Mathf.Max(0.001f, len);
            // rotate so that axis -> +Z of holder (holder +Z = boneDir)
            var rot = Quaternion.FromToRotation(flip ? -axis : axis, Vector3.forward);
            inst.localRotation = rot;
            inst.localScale = Vector3.one * k;
            // move the grip point to the holder origin
            var center = rot * (b.center * k);
            float along = (gripAt - 0.5f) * length;
            inst.localPosition = -center + Vector3.forward * -along;
            foreach (var r in inst.GetComponentsInChildren<Renderer>())
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                renderers.Add(r);
                var mats = new List<Material>(r.sharedMaterials) { Lib.Fresnel };
                r.sharedMaterials = mats.ToArray();
                overlayIndex.Add(mats.Count - 1);
            }
            weapons.Add(holder);
            return holder;
        }

        static Bounds PropBounds(Transform inst)
        {
            var mfs = inst.GetComponentsInChildren<MeshFilter>();
            bool first = true;
            var b = new Bounds();
            foreach (var mf in mfs)
            {
                if (mf.sharedMesh == null) continue;
                var mb = mf.sharedMesh.bounds;
                // bring mesh-local bounds into inst-local space
                var m = inst.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                var c = m.MultiplyPoint3x4(mb.center);
                var e = mb.extents;
                var ax = m.MultiplyVector(new Vector3(e.x, 0, 0));
                var ay = m.MultiplyVector(new Vector3(0, e.y, 0));
                var az = m.MultiplyVector(new Vector3(0, 0, e.z));
                var ext = new Vector3(Mathf.Abs(ax.x) + Mathf.Abs(ay.x) + Mathf.Abs(az.x),
                                      Mathf.Abs(ax.y) + Mathf.Abs(ay.y) + Mathf.Abs(az.y),
                                      Mathf.Abs(ax.z) + Mathf.Abs(ay.z) + Mathf.Abs(az.z));
                var bb = new Bounds(c, ext * 2);
                if (first) { b = bb; first = false; } else b.Encapsulate(bb);
            }
            return b;
        }

        public Transform FirstWeapon => weapons.Count > 0 ? weapons[0] : null;

        void OnDestroy()
        {
            if (graph.IsValid()) graph.Destroy();
        }
    }
}
