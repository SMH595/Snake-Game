Shader "Snake Weather/Puddle Water"
{
    Properties { _Wetness ("Rain accumulation", Range(0, 1)) = 1 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            Offset -1, -1
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/EntityLighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Wetness;
            CBUFFER_END
            struct Attributes { float4 position : POSITION; float2 uv : TEXCOORD0; float2 seed : TEXCOORD1; };
            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 world : TEXCOORD0;
                float2 uv : TEXCOORD1;
                float2 seed : TEXCOORD2;
                half fog : TEXCOORD3;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.world = TransformObjectToWorld(input.position.xyz);
                output.position = TransformWorldToHClip(output.world);
                output.uv = input.uv;
                output.seed = input.seed;
                output.fog = ComputeFogFactor(output.position.z);
                return output;
            }

            float2 Ripple(float2 uv, float2 center, float phase)
            {
                float2 delta = uv - center;
                float d = length(delta);
                float ring = d - phase * 0.68;
                float envelope = saturate(1.0 - abs(ring) * 11.0) * (1.0 - phase);
                return delta / max(d, 0.015) * (sin(ring * 90.0) * envelope);
            }

            half4 frag(Varyings input) : SV_Target
            {
                float edge = length(input.uv);
                float shoreline = lerp(0.46, 1.0, _Wetness);
                half water = 1.0 - smoothstep(shoreline - 0.16, shoreline, edge);
                clip(water - 0.005h);
                float2 center = (input.seed - 0.5) * 0.8;
                float2 ripple = Ripple(input.uv, center, frac(_Time.y * 0.98 + input.seed.x));
                ripple += Ripple(input.uv, -center.yx, frac(_Time.y * 1.23 + input.seed.y + 0.4));
                float3 surfaceNormal = normalize(cross(ddy(input.world), ddx(input.world)));
                surfaceNormal *= surfaceNormal.y < 0 ? -1 : 1;
                float3 normal = normalize(surfaceNormal + float3(ripple.x, 0, ripple.y) * 0.16);
                float3 view = GetWorldSpaceNormalizeViewDir(input.world);
                float3 reflected = reflect(-view, normal);
                half4 sky = SAMPLE_TEXTURECUBE_LOD(unity_SpecCube0, samplerunity_SpecCube0, reflected, 1.8);
                half fresnel = pow(1.0h - saturate(dot(normal, view)), 3.0h);
                half3 color = lerp(half3(0.045, 0.085, 0.092), DecodeHDREnvironment(sky, unity_SpecCube0_HDR),
                    0.28h + 0.53h * fresnel);
                color += saturate(dot(ripple, float2(0.55, 0.75))) * half3(0.24, 0.31, 0.34);
                return half4(MixFog(color, input.fog), water * (0.52h + 0.32h * fresnel));
            }
            ENDHLSL
        }
    }
}
