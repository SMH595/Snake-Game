Shader "Snake/Performance Skin"
{
    Properties
    {
        [MainTexture] _BaseMap ("Skin Texture", 2D) = "white" {}
        [MainColor] _BaseColor ("Skin Tint", Color) = (0.72, 0.92, 0.72, 1)
        _StripeColor ("Stripe Color", Color) = (0.10, 0.20, 0.14, 1)
        _StripeScale ("Stripe Scale", Range(0.5, 8)) = 3.4
        _StripeStrength ("Stripe Strength", Range(0, 1)) = 0.27
        _ScaleColor ("Scale Glint", Color) = (0.50, 0.96, 0.74, 1)
        _ScaleDensity ("Scale Density", Range(6, 64)) = 28
        _ScaleStrength ("Scale Strength", Range(0, 1)) = 0.2
        _Smoothness ("Smoothness", Range(0, 1)) = 0.72
        _RimColor ("Rim Color", Color) = (0.20, 0.85, 0.60, 1)
        _RimPower ("Rim Power", Range(0.5, 8)) = 2.4
        _RimStrength ("Rim Strength", Range(0, 1)) = 0.38
        _GlowColor ("Glow Color", Color) = (0.14, 0.76, 0.48, 1)
        _GlowStrength ("Glow Strength", Range(0, 1)) = 0.08
        _PulseSpeed ("Glow Pulse Speed", Range(0, 5)) = 1.2
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
            "RenderType" = "Opaque"
        }

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _StripeColor;
                half4 _ScaleColor;
                half4 _RimColor;
                half4 _GlowColor;
                half _StripeScale;
                half _StripeStrength;
                half _ScaleDensity;
                half _ScaleStrength;
                half _Smoothness;
                half _RimPower;
                half _RimStrength;
                half _GlowStrength;
                half _PulseSpeed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half3 viewDirWS : TEXCOORD2;
                float2 uv : TEXCOORD3;
                float4 shadowCoord : TEXCOORD4;
                half fogFactor : TEXCOORD5;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normal = GetVertexNormalInputs(input.normalOS);

                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = normal.normalWS;
                output.viewDirWS = GetWorldSpaceNormalizeViewDir(position.positionWS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.shadowCoord = TransformWorldToShadowCoord(position.positionWS);
                output.fogFactor = ComputeFogFactor(position.positionCS.z);
                return output;
            }

            half3 SkinColor(float2 uv)
            {
                half3 baseColor = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).rgb * _BaseColor.rgb;

                half stripe = 0.5h + 0.5h * sin(uv.y * _StripeScale * 6.2831853h);
                stripe = smoothstep(0.30h, 0.70h, stripe);
                baseColor = lerp(baseColor, baseColor * _StripeColor.rgb, stripe * _StripeStrength);

                float2 scaleUV = uv * float2(_ScaleDensity * 0.48h, _ScaleDensity);
                scaleUV.x += fmod(floor(scaleUV.y), 2.0) * 0.5;
                float2 cell = (frac(scaleUV) - 0.5) * float2(1.0, 1.22);
                half radius = length(cell);
                half scaleFill = 1.0h - smoothstep(0.20h, 0.53h, radius);
                half scaleEdge = smoothstep(0.28h, 0.36h, radius) *
                    (1.0h - smoothstep(0.44h, 0.50h, radius));
                baseColor *= lerp(1.0h, _ScaleColor.rgb, scaleFill * _ScaleStrength * 0.42h);
                baseColor += _ScaleColor.rgb * scaleEdge * _ScaleStrength * 0.18h;
                return baseColor;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half3 normal = normalize(input.normalWS);
                half3 viewDir = normalize(input.viewDirWS);
                Light mainLight = GetMainLight(input.shadowCoord);
                half diffuse = saturate(dot(normal, mainLight.direction));
                half attenuation = mainLight.distanceAttenuation * mainLight.shadowAttenuation;
                half3 ambient = SampleSH(normal);
                half3 color = SkinColor(input.uv);
                color *= ambient + mainLight.color * (0.20h + diffuse * attenuation * 0.80h);

                half3 halfVector = normalize(mainLight.direction + viewDir);
                half specular = pow(saturate(dot(normal, halfVector)), lerp(10.0h, 88.0h, _Smoothness));
                color += mainLight.color * specular * _Smoothness * 0.22h;

                half rim = pow(1.0h - saturate(dot(normal, viewDir)), _RimPower);
                color += _RimColor.rgb * rim * _RimStrength;
                half pulse = 0.88h + 0.12h * sin(_Time.y * _PulseSpeed);
                color += _GlowColor.rgb * _GlowStrength * pulse * (0.18h + rim * 0.45h);
                color = MixFog(color, input.fogFactor);
                return half4(color, 1);
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}
