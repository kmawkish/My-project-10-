// Thin falling rain streaks.
Shader "Drift/Rain Streak"
{
    Properties { _Color ("Colour", Color) = (0.75, 0.82, 0.9, 0.32) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" "RenderType"="Transparent" }
        Pass
        {
            ZWrite Off
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 _Color;
            float4 _SeaDim;

            struct Attributes { float4 positionOS : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.color = v.color;
                o.uv = v.uv;
                return o;
            }

            float4 frag(Varyings i) : SV_Target
            {
                float4 c = _Color * i.color;
                c.rgb *= 1 - _SeaDim.rgb * 0.7;
                c.a *= saturate(1 - abs(i.uv.x - 0.5) * 2) * saturate(1 - abs(i.uv.y - 0.5) * 2) * 1.6;
                return c;
            }
            ENDHLSL
        }
    }
}
