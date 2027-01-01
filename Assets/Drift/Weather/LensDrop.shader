// A water droplet sitting on the camera: see-through, bends and flips what's behind it,
// with a dark edge and a glint like a real bead of water.
Shader "Drift/Lens Drop"
{
    Properties
    {
        _Refraction ("Bend strength", Float) = 1.6
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Overlay" }
        Pass
        {
            ZTest Always
            ZWrite Off
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_RainSceneColor);
            float _Refraction, _DropFade, _DropSize;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalOS : TEXCOORD0; float edge : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.normalOS = v.normalOS;
                o.edge = v.uv.x;   // 0 in the middle, 1 on the rim
                return o;
            }

            float3 Scene(float2 uv) { return SAMPLE_TEXTURE2D(_RainSceneColor, sampler_LinearClamp, uv).rgb; }

            float4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalOS);   // the mesh faces the camera, so this is screen space
                float2 uv = GetNormalizedScreenSpaceUV(i.positionCS);
                float aspect = _ScreenParams.y / _ScreenParams.x;
                // Look through the far side of the bead, which flips the picture like a tiny lens.
                float2 bend = -n.xy * _DropSize * _Refraction * float2(aspect, 1);
                float2 blur = 1.5 / _ScreenParams.xy;
                float3 col = (Scene(uv + bend) * 2
                    + Scene(uv + bend + blur) + Scene(uv + bend - blur)
                    + Scene(uv + bend + float2(blur.x, -blur.y)) + Scene(uv + bend - float2(blur.x, -blur.y))) / 6;

                float rim = smoothstep(0.62, 1.0, i.edge);
                col *= 1.06 - rim * 0.42;
                // Light gathers along the bottom of a drop and glints near the top.
                col += saturate(-n.y) * smoothstep(0.35, 0.85, i.edge) * (1 - rim) * 0.16;
                float glint = pow(saturate(dot(n, normalize(float3(-0.45, 0.6, -0.66)))), 40);
                col += glint * 0.75;

                float alpha = (1 - smoothstep(0.9, 1.0, i.edge)) * _DropFade;
                return float4(col, alpha);
            }
            ENDHLSL
        }
    }
}
