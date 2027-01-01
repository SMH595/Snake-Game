Shader "Snake Weather/Snow Patches"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+1" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 position : POSITION;
                float3 normal : NORMAL;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float4 color : COLOR;
                float2 uv : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(input.position.xyz);
                output.position = position.positionCS;
                output.world = position.positionWS;
                output.normal = TransformObjectToWorldNormal(input.normal);
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float edge = length(input.uv);
                float edgeNoise = sin(input.world.x * 2.7 + sin(input.world.z * 3.1)) * 0.035;
                clip(1.0 - edge + edgeNoise - 0.012);

                half3 normal = normalize(input.normal);
                Light light = GetMainLight();
                half diffuse = saturate(dot(normal, light.direction));
                half3 lighting = SampleSH(normal) + light.color * (0.28h + diffuse * 0.62h);
                half3 color = input.color.rgb * lighting;
                return half4(color, 1.0h);
            }
            ENDHLSL
        }
    }
}
