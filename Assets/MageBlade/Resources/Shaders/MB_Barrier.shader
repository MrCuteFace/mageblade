// Arcane boundary wall: an open cylinder of rising energy bands that fades with height.
// uv.x runs around the ring, uv.y from ground (0) to top (1).
Shader "MageBlade/Barrier"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (0.55,0.4,1,1)
        _Intensity ("Intensity", Float) = 1
        _Bands ("Bands", Float) = 60
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Blend One One
        ZWrite Off
        Cull Off
        Pass
        {
            Name "Barrier"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Intensity, _Bands;
            CBUFFER_END

            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

            V vert (A i)
            {
                V o;
                o.pos = TransformObjectToHClip(i.pos.xyz);
                o.uv = i.uv;
                return o;
            }

            half4 frag (V i) : SV_Target
            {
                float t = _Time.y;
                float h = i.uv.y;
                float x = i.uv.x * _Bands;
                // vertical streaks drifting around the ring, plus rising horizontal pulses
                float streak = pow(saturate(sin(x * 6.2831 + t * 0.7) * 0.5 + 0.5), 8) * 0.8
                             + pow(saturate(sin(x * 2.7 * 6.2831 - t * 1.3) * 0.5 + 0.5), 14) * 0.6;
                float pulse = pow(saturate(sin((h * 6 - t * 1.6) * 3.14159) * 0.5 + 0.5), 10) * 0.5;
                float fade = pow(1 - h, 2.2);
                float baseLine = smoothstep(0.08, 0.0, h) * 2.0;
                float v = (0.18 + streak + pulse) * fade + baseLine;
                return half4(_Color.rgb * v * _Intensity, 0);
            }
            ENDHLSL
        }
    }
}
