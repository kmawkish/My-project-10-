// Gradient sky with a sun or moon, stars at night and clouds that thicken with the weather.
Shader "Drift/Weather Sky"
{
    Properties
    {
        _Top ("Top", Color) = (0.25, 0.45, 0.75, 1)
        _Horizon ("Horizon", Color) = (0.66, 0.74, 0.82, 1)
        _CloudColor ("Cloud", Color) = (0.9, 0.9, 0.92, 1)
        _SunColor ("Sun or moon", Color) = (1, 0.95, 0.85, 1)
        _Clouds ("Cloud cover", Range(0,1)) = 0.2
        _Stars ("Stars", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Pass
        {
            Cull Off
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 _Top, _Horizon, _CloudColor, _SunColor, _SunDirection;
            float _Clouds, _Stars;

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.dir = v.positionOS.xyz;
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
                float3 d = normalize(i.dir);
                float up = saturate(d.y);
                float3 col = lerp(_Horizon.rgb, _Top.rgb, pow(up, 0.55));

                float facing = saturate(dot(d, _SunDirection.xyz));
                col += _SunColor.rgb * (smoothstep(0.9993, 0.9996, facing) * 1.5 + pow(facing, 60) * 0.25) * (1 - _Clouds);

                float2 starCell = floor(d.xz / (d.y + 0.25) * 220);
                col += step(0.9975, hash(starCell)) * _Stars * (1 - _Clouds) * up;

                float2 q = d.xz / (up + 0.18) * 1.6 + _Time.y * 0.012;
                float n = noise(q) * 0.55 + noise(q * 2.3) * 0.3 + noise(q * 5.1) * 0.15;
                float cover = smoothstep(0.78 - _Clouds * 0.75, 1.02 - _Clouds * 0.6, n) * saturate(up * 6);
                float3 cloud = _CloudColor.rgb * (1 - _Clouds * 0.25 * n);
                col = lerp(col, cloud, cover);
                // Full overcast closes the gaps with flat grey.
                col = lerp(col, cloud, saturate((_Clouds - 0.6) * 2) * 0.8);
                return float4(col, 1);
            }
            ENDHLSL
        }
    }
}
