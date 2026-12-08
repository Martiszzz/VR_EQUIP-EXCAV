Shader "Excavator/Worksite Landscape"
{
    Properties
    {
        _BaseMap ("Edge ground texture", 2D) = "white" {}
        _BaseColor ("Edge ground tint", Color) = (0.34, 0.33, 0.27, 1)
        _RockMap ("Mountain rock texture", 2D) = "white" {}
        _RockTint ("Mountain tint", Color) = (1, 1, 1, 1)
        _RockScale ("Rock repeat distance (metres)", Float) = 6
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "Landscape"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_RockMap); SAMPLER(sampler_RockMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _RockTint;
                float _RockScale;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half fog : TEXCOORD3;
                half4 color : TEXCOORD4;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.fog = ComputeFogFactor(position.positionCS.z);
                output.color = input.color;
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half3 normal = normalize(input.normalWS);
                // World-space projections avoid stretched stone on mountain slopes.
                half3 weights = pow(abs(normal), 4);
                weights /= max(weights.x + weights.y + weights.z, 0.0001h);
                float3 p = input.positionWS / max(_RockScale, 0.1);
                half3 rock = SAMPLE_TEXTURE2D(_RockMap, sampler_RockMap, p.zy).rgb * weights.x
                    + SAMPLE_TEXTURE2D(_RockMap, sampler_RockMap, p.xz).rgb * weights.y
                    + SAMPLE_TEXTURE2D(_RockMap, sampler_RockMap, p.xy).rgb * weights.z;
                half3 ground = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb * _BaseColor.rgb;
                half3 albedo = lerp(ground, rock * _RockTint.rgb, saturate(input.color.a)) * input.color.rgb;
                Light sun = GetMainLight();
                half3 lighting = EvaluateAmbientProbeSRGB(normal) + sun.color * saturate(dot(normal, sun.direction));
                return half4(MixFog(albedo * lighting, input.fog), 1);
            }
            ENDHLSL
        }
    }
}
