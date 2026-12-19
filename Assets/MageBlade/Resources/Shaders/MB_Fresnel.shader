// Additive fresnel overlay. Rendered as an extra material on character meshes
// (hit flash, frozen/elite/full-mana rims), and on its own for dash afterimages,
// the overflow shield bubble and ice shells.
Shader "MageBlade/Fresnel"
{
    Properties
    {
        [HDR] _Color ("Flat add", Color) = (0,0,0,0)
        [HDR] _RimColor ("Rim", Color) = (0,0,0,0)
        _RimPower ("Rim power", Float) = 2.5
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Blend One One
        ZWrite Off
        ZTest LEqual
        Cull Back
        Pass
        {
            Name "Fresnel"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float4 _RimColor;
                float _RimPower;
            CBUFFER_END

            struct A { float4 pos : POSITION; float3 n : NORMAL; };
            struct V { float4 pos : SV_POSITION; float3 n : TEXCOORD0; float3 v : TEXCOORD1; };

            V vert (A i)
            {
                V o;
                float3 w = TransformObjectToWorld(i.pos.xyz);
                o.pos = TransformWorldToHClip(w);
                o.n = TransformObjectToWorldNormal(i.n);
                o.v = GetWorldSpaceViewDir(w);
                return o;
            }

            half4 frag (V i) : SV_Target
            {
                float f = pow(1 - saturate(abs(dot(normalize(i.n), normalize(i.v)))), _RimPower);
                float3 c = _Color.rgb * _Color.a + _RimColor.rgb * _RimColor.a * f;
                return half4(c, 0);
            }
            ENDHLSL
        }
    }
}
