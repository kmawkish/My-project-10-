// Cartoon sea: flat blue body, lighter shallows, a bright shoreline and drifting white blobs.
Shader "Drift/Stylized Water"
{
    Properties
    {
        _DeepColor ("Deep", Color) = (0.07, 0.42, 0.58, 0.95)
        _ShallowColor ("Shallow", Color) = (0.20, 0.68, 0.74, 0.55)
        _FoamColor ("Foam", Color) = (0.82, 0.95, 0.95, 1)
        _DepthRange ("Shallow depth (m)", Float) = 3.5
        _ShoreWidth ("Shoreline depth (m)", Float) = 0.45
        _BlobScale ("Blob size", Float) = 0.45
        _BlobAmount ("Blob amount", Range(0,1)) = 0.5
        _Speed ("Flow speed", Float) = 0.35
        _WaveHeight ("Wave height", Float) = 0.12
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            float4 _SeaDim; // how much the weather and time of day darken the sea

            CBUFFER_START(UnityPerMaterial)
                float4 _DeepColor, _ShallowColor, _FoamColor;
                float _DepthRange, _ShoreWidth, _BlobScale, _BlobAmount, _Speed, _WaveHeight;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float fog : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 p = TransformObjectToWorld(v.positionOS.xyz);
                float t = _Time.y;
                p.y += (sin(p.x * 0.21 + t * 1.1) + sin(p.z * 0.17 + t * 0.8)) * 0.5 * _WaveHeight;
                o.positionWS = p;
                o.positionCS = TransformWorldToHClip(p);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

            float noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x),
                            lerp(hash(i + float2(0, 1)), hash(i + float2(1, 1)), f.x), f.y);
            }

            float4 frag(Varyings i) : SV_Target
            {
                float2 uv = i.positionCS.xy / _ScaledScreenParams.xy;
                float raw = SampleSceneDepth(uv);
                #if !UNITY_REVERSED_Z
                    raw = lerp(UNITY_NEAR_CLIP_VALUE, 1, raw);
                #endif
                float3 bed = ComputeWorldSpacePosition(uv, raw, UNITY_MATRIX_I_VP);
                float depth = max(0, i.positionWS.y - bed.y);

                float t = _Time.y * _Speed;
                float2 w = i.positionWS.xz;
                float2 warp = float2(noise(w * 0.35 + t), noise(w * 0.35 - t + 19.7)) - 0.5;

                float shallow = saturate(depth / _DepthRange);
                float4 col = lerp(_ShallowColor, _DeepColor, shallow);

                // Rounded blobs, dense near the shore and rare out at sea.
                float2 q = w * _BlobScale + warp * 1.8;
                float n = noise(q + float2(t, t * 0.4)) * 0.65 + noise(q * 2.1 - t) * 0.35;
                float near = 1 - saturate(depth / _DepthRange);
                float cut = lerp(0.86, 0.72 - _BlobAmount * 0.2, near);
                float blob = smoothstep(cut, cut + 0.015, n);

                // Solid line where water meets anything, with a wobbly edge.
                float wobble = noise(w * 1.6 + t * 2.0);
                float shore = 1 - smoothstep(0.8, 1.0, depth / (_ShoreWidth * (0.5 + wobble)));

                float foam = saturate(max(shore, blob * 0.85));
                col.rgb = lerp(col.rgb, _FoamColor.rgb, foam);
                col.a = lerp(col.a, 0.95, foam);
                col.rgb *= 1 - _SeaDim.rgb;
                col.rgb = MixFog(col.rgb, i.fog);
                return col;
            }
            ENDHLSL
        }
    }
}
