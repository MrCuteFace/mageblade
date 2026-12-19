// Unlit additive glow (particles, trails, lines, crescents, billboards, runes).
// Output = tex * vertexColor * _Color * _Intensity, faded by alpha and fog.
Shader "MageBlade/Additive"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        [HDR] _Color ("Color", Color) = (1,1,1,1)
        _Intensity ("Intensity", Float) = 1
        _ScrollU ("Scroll U", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Blend One One
        ZWrite Off
        Cull Off
        Pass
        {
            Name "Unlit"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Color;
                float _Intensity;
                float _ScrollU;
            CBUFFER_END

            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; float4 col : COLOR; };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 col : COLOR; float fog : TEXCOORD1; };

            V vert (A i)
            {
                V o;
                o.pos = TransformObjectToHClip(i.pos.xyz);
                o.uv = TRANSFORM_TEX(i.uv, _MainTex) + float2(_ScrollU * _Time.y, 0);
                o.col = i.col;
                o.fog = ComputeFogFactor(o.pos.z);
                return o;
            }

            half4 frag (V i) : SV_Target
            {
                half4 t = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                half4 c = t * i.col * _Color;
                half3 rgb = c.rgb * c.a * _Intensity;
                rgb = MixFogColor(rgb, half3(0,0,0), i.fog);
                return half4(rgb, 0);
            }
            ENDHLSL
        }
    }
}
