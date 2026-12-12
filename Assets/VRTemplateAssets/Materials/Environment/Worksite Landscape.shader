Shader "Excavator/Worksite Landscape"
{
    Properties
    {
        _BaseMap ("Edge ground texture", 2D) = "white" {}
        _BaseColor ("Edge ground tint", Color) = (0.34, 0.33, 0.27, 1)
        _GrassColorA ("Meadow grass primary", Color) = (0.23, 0.34, 0.15, 1)
        _GrassColorB ("Meadow grass warm patch", Color) = (0.34, 0.39, 0.18, 1)
        _GrassColorDark ("Meadow grass deep shade", Color) = (0.15, 0.23, 0.10, 1)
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
                half4 _GrassColorA;
                half4 _GrassColorB;
                half4 _GrassColorDark;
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

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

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

                // World-space triplanar rock projection avoids stretched stone on mountain slopes.
                half3 weights = pow(abs(normal), 4);
                weights /= max(weights.x + weights.y + weights.z, 0.0001h);
                float3 p = input.positionWS / max(_RockScale, 0.1);
                half3 rock = SAMPLE_TEXTURE2D(_RockMap, sampler_RockMap, p.zy).rgb * weights.x
                    + SAMPLE_TEXTURE2D(_RockMap, sampler_RockMap, p.xz).rgb * weights.y
                    + SAMPLE_TEXTURE2D(_RockMap, sampler_RockMap, p.xy).rgb * weights.z;

                // Worksite edge ground (dirt/soil) right along the fence line.
                half3 ground = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb * _BaseColor.rgb;

                // Multi-scale organic meadow grass texture with subtle turf detail.
                float2 xz = input.positionWS.xz;
                half fineDetail = (half)ValueNoise(xz * 3.1);
                half turfClump = (half)ValueNoise(xz * 0.52 + float2(17.3, 9.1));
                half macroPatch = (half)ValueNoise(xz * 0.11 + float2(41.7, 23.4));
                half rockGrain = dot(SAMPLE_TEXTURE2D(_RockMap, sampler_RockMap, xz * 0.42).rgb, half3(0.3h, 0.59h, 0.11h));

                half3 grass = lerp(_GrassColorA.rgb, _GrassColorB.rgb, saturate(macroPatch * 0.7h + input.color.b * 0.3h));
                grass = lerp(_GrassColorDark.rgb, grass, saturate(0.32h + turfClump * 0.68h));
                grass *= (0.86h + fineDetail * 0.16h + (rockGrain - 0.5h) * 0.18h);

                // Organic ragged transition from worksite dirt into lush meadow grass.
                half rawGrass = saturate(input.color.r);
                half edgeNoise = (turfClump - 0.5h) * 0.38h + (fineDetail - 0.5h) * 0.14h;
                half grassWeight = smoothstep(0.06h, 0.88h, rawGrass + edgeNoise * rawGrass * (1.0h - rawGrass) * 3.2h);
                half3 soilToGrass = lerp(ground, grass, grassWeight);

                // Gentle slopes stay grassy meadows; steeper mountain slopes & ridges reveal weathered rock.
                half slope = smoothstep(0.08h, 0.34h, 1.0h - saturate(normal.y));
                half distRock = saturate(input.color.g);
                half rockMask = saturate(distRock * (0.24h + 0.85h * slope) + slope * 0.58h * smoothstep(0.04h, 0.42h, distRock));
                rockMask = smoothstep(0.15h, 0.82h, rockMask + (turfClump - 0.5h) * 0.22h);

                half variation = lerp(0.88h, 1.12h, saturate(input.color.a));
                half3 albedo = lerp(soilToGrass, rock * _RockTint.rgb, rockMask) * variation;

                Light sun = GetMainLight();
                half3 lighting = EvaluateAmbientProbeSRGB(normal) + sun.color * saturate(dot(normal, sun.direction));
                return half4(MixFog(albedo * lighting, input.fog), 1);
            }
            ENDHLSL
        }
    }
}
