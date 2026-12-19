// ============================================================
// Gfx.cs — immediate-mode drawing of ground decals and lines.
// Systems "draw" telegraphs, rings, zones and aim lines every
// frame (exactly like the original canvas code); pooled objects
// are reused and anything not drawn this frame is hidden.
// ============================================================
using System.Collections.Generic;
using UnityEngine;

namespace MageBlade
{
    public static class Gfx
    {
        class Decal { public GameObject go; public MeshRenderer mr; }
        class Line { public GameObject go; public LineRenderer lr; }

        static readonly List<Decal> decals = new List<Decal>();
        static readonly List<Line> lines = new List<Line>();
        static int decalUsed, lineUsed;
        static Transform root;
        static MaterialPropertyBlock mpb;
        static Material lineMat, dashMat, boltMat;

        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int FillId = Shader.PropertyToID("_Fill");
        static readonly int FillRId = Shader.PropertyToID("_FillR");
        static readonly int EdgeId = Shader.PropertyToID("_Edge");
        static readonly int EdgeAlphaId = Shader.PropertyToID("_EdgeAlpha");
        static readonly int InnerId = Shader.PropertyToID("_Inner");
        static readonly int ArcId = Shader.PropertyToID("_ArcHalf");
        static readonly int SpinId = Shader.PropertyToID("_Spin");
        static readonly int GlowId = Shader.PropertyToID("_Glow");

        public static void Init(Transform parent)
        {
            root = new GameObject("Gfx").transform;
            root.SetParent(parent, false);
            mpb = new MaterialPropertyBlock();
            lineMat = Lib.AdditiveMat(Color.white, Lib.Streak);
            dashMat = Lib.AdditiveMat(Color.white, Lib.DashLine);
            dashMat.mainTextureScale = new Vector2(1, 1);
            // vertex colours clamp at 1, so lightning gets its HDR punch from the material
            boltMat = Lib.AdditiveMat(Color.white, Lib.Beam, 5f);
        }

        public static void Begin() { decalUsed = 0; lineUsed = 0; }

        public static void End()
        {
            for (int i = decalUsed; i < decals.Count; i++) if (decals[i].go.activeSelf) decals[i].go.SetActive(false);
            for (int i = lineUsed; i < lines.Count; i++) if (lines[i].go.activeSelf) lines[i].go.SetActive(false);
        }

        /// <summary>Ground circle at plane coords (x,y) with radius r (px).</summary>
        public static void Disc(float x, float y, float r, Color color, float fill = 0f, float edgePx = 3f, float edgeAlpha = 1f,
                                float fillR = 1f, float inner = 0f, float arcHalf = 4f, float dirAng = 0f, float spin = -100f,
                                float h = 0.03f, float glow = 0.12f)
        {
            if (r <= 0.5f) return;
            if (decalUsed >= decals.Count)
            {
                var go = new GameObject("Decal");
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = Lib.Quad;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = Lib.GroundFX;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                decals.Add(new Decal { go = go, mr = mr });
            }
            var d = decals[decalUsed++];
            if (!d.go.activeSelf) d.go.SetActive(true);
            float size = r * 2f * M.S;
            d.go.transform.SetPositionAndRotation(M.W(x, y, h), M.Yaw(dirAng) * Quaternion.Euler(0, -90, 0));
            d.go.transform.localScale = new Vector3(size, 1, size);
            mpb.Clear();
            mpb.SetColor(ColorId, color);
            mpb.SetFloat(FillId, fill);
            mpb.SetFloat(FillRId, fillR);
            mpb.SetFloat(EdgeId, Mathf.Clamp(edgePx / r, 0.004f, 1f));
            mpb.SetFloat(EdgeAlphaId, edgeAlpha);
            mpb.SetFloat(InnerId, inner);
            mpb.SetFloat(ArcId, arcHalf);
            mpb.SetFloat(SpinId, spin);
            mpb.SetFloat(GlowId, glow);
            d.mr.sortingOrder = decalUsed;
            d.mr.SetPropertyBlock(mpb);
        }

        /// <summary>Flat line on the ground between plane points; width in px.</summary>
        public static void GroundLine(float x1, float y1, float x2, float y2, float widthPx, Color c, bool dashed = false, float h = 0.04f)
        {
            var l = GetLine();
            l.lr.sharedMaterial = dashed ? dashMat : lineMat;
            l.lr.alignment = LineAlignment.TransformZ;
            l.go.transform.rotation = Quaternion.Euler(90, 0, 0);
            l.lr.textureMode = dashed ? LineTextureMode.Tile : LineTextureMode.Stretch;
            l.lr.positionCount = 2;
            l.lr.SetPosition(0, M.W(x1, y1, h));
            l.lr.SetPosition(1, M.W(x2, y2, h));
            l.lr.widthMultiplier = widthPx * M.S;
            l.lr.startColor = l.lr.endColor = c;
        }

        /// <summary>Free 3D polyline (lightning etc.).</summary>
        public static void Poly(Vector3[] pts, int count, float widthW, Color c)
        {
            var l = GetLine();
            l.lr.sharedMaterial = boltMat;
            l.lr.alignment = LineAlignment.View;
            l.lr.textureMode = LineTextureMode.Stretch;
            l.lr.positionCount = count;
            for (int i = 0; i < count; i++) l.lr.SetPosition(i, pts[i]);
            l.lr.widthMultiplier = widthW;
            l.lr.startColor = l.lr.endColor = c;
        }

        static Line GetLine()
        {
            if (lineUsed >= lines.Count)
            {
                var go = new GameObject("Line");
                go.transform.SetParent(root, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.numCapVertices = 2;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.widthCurve = AnimationCurve.Constant(0, 1, 1);
                lines.Add(new Line { go = go, lr = lr });
            }
            var l = lines[lineUsed++];
            if (!l.go.activeSelf) l.go.SetActive(true);
            l.lr.widthCurve = AnimationCurve.Constant(0, 1, 1);
            return l;
        }
    }
}
