// Parametric ground decal drawn on a unit quad (uv 0..1, radius 1 at the quad edge).
// One shader covers every circle-ish effect in the game: expanding rings, telegraph
// discs that fill up, boss cleave sectors, frost zones, spawn portals with spinning
// glyphs, and pickup/elite markers.
Shader "MageBlade/GroundFX"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (1,1,1,1)
        _Fill ("Fill alpha", Float) = 0.1
        _FillR ("Fill radius (0..1)", Float) = 1
        _Edge ("Edge width (0..1)", Float) = 0.04
        _EdgeAlpha ("Edge alpha", Float) = 1
        _Inner ("Inner cutoff (0..1)", Float) = 0
        _ArcHalf ("Sector half angle (rad, >=3.15 = full)", Float) = 4
        _Spin ("Glyph angle (rad, < -50 = off)", Float) = -100
        _Glow ("Soft glow width", Float) = 0.12
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent-10" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Blend One One
        ZWrite Off
        Cull Off
        Pass
        {
            Name "GroundFX"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Fill, _FillR, _Edge, _EdgeAlpha, _Inner, _ArcHalf, _Spin, _Glow;
            CBUFFER_END

            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; };
            struct V { float4 pos : SV_POSITION; float2 p : TEXCOORD0; };

            V vert (A i)
            {
                V o;
                o.pos = TransformObjectToHClip(i.pos.xyz);
                o.p = i.uv * 2 - 1;
                return o;
            }

            half4 frag (V i) : SV_Target
            {
                float r = length(i.p);
                if (r > 1.0) discard;
                float a = atan2(i.p.y, i.p.x);
                // sector mask (sector is centred on +x of the quad)
                float sector = _ArcHalf >= 3.15 ? 1 : smoothstep(_ArcHalf + 0.02, _ArcHalf - 0.02, abs(a));
                float aa = fwidth(r) * 1.5;
                // crisp edge band at the rim plus a soft inner glow
                float edgeIn = 1.0 - _Edge;
                float edge = smoothstep(edgeIn - aa, edgeIn, r) * smoothstep(1.0, 1.0 - aa, r);
                float glow = saturate(1 - (1 - r) / max(_Glow, 1e-3)) * 0.35;
                float fill = (r < _FillR ? 1 : 0) * smoothstep(_FillR, _FillR - aa * 2, r);
                float inner = smoothstep(_Inner - aa, _Inner, r);
                float v = (edge * _EdgeAlpha + glow * _EdgeAlpha + fill * _Fill) * inner * sector;
                // spinning cross glyph for spawn portals
                if (_Spin > -50)
                {
                    float2 q = float2(cos(-_Spin) * i.p.x - sin(-_Spin) * i.p.y, sin(-_Spin) * i.p.x + cos(-_Spin) * i.p.y);
                    float w = 0.035;
                    float cross = (smoothstep(w, w * 0.4, abs(q.x)) + smoothstep(w, w * 0.4, abs(q.y))) * step(r, 0.62);
                    v += saturate(cross) * _EdgeAlpha;
                }
                return half4(_Color.rgb * _Color.a * v, 0);
            }
            ENDHLSL
        }
    }
}
