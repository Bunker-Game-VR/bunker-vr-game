Shader "BunkerVR/ProceduralHouseSurface"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.8, 0.8, 0.8, 1)
        _SecondaryColor ("Secondary Color", Color) = (0.68, 0.68, 0.68, 1)
        [Enum(Plaster,0,WoodPlanks,1,Tiles,2,Siding,3,Shingles,4,Grass,5)] _PatternType ("Pattern Type", Float) = 0
        _PatternScale ("Pattern Scale", Float) = 2.0
        _PatternStrength ("Pattern Strength", Range(0, 1)) = 0.35
        _Smoothness ("Smoothness", Range(0, 1)) = 0.25
        _Metallic ("Metallic", Range(0, 1)) = 0.0
        [PerRendererData] _Highlight ("Hover Highlight", Range(0, 1)) = 0.0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" "DisableBatching"="True" }
        LOD 200

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS     : SV_POSITION;
                float3 positionWS     : TEXCOORD0;
                float3 normalWS       : TEXCOORD1;
                float3 localPosMeters : TEXCOORD2;
                float3 localNormal    : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _SecondaryColor;
                float _PatternType;
                float _PatternScale;
                half _PatternStrength;
                half _Smoothness;
                half _Metallic;
                half _Highlight;
            CBUFFER_END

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

            float EvalPattern(float2 uv, int type)
            {
                if (type == 0) // Plaster / Concrete subtle organic noise
                {
                    float n = ValueNoise(uv * 2.5) * 0.65 + ValueNoise(uv * 7.0) * 0.35;
                    return n;
                }
                else if (type == 1) // Wood Planks
                {
                    float2 p = float2(uv.x * 1.2, uv.y * 5.0);
                    float row = floor(p.y);
                    p.x += Hash21(float2(row, 1.7)) * 2.0;
                    float plankId = Hash21(float2(floor(p.x), row));
                    float2 f = frac(p);
                    float seam = smoothstep(0.0, 0.05, f.y) * smoothstep(0.0, 0.05, 1.0 - f.y)
                               * smoothstep(0.0, 0.015, f.x) * smoothstep(0.0, 0.015, 1.0 - f.x);
                    float grain = ValueNoise(float2(p.x * 2.0, p.y * 12.0)) * 0.35;
                    return saturate(lerp(0.15, 0.55 + plankId * 0.35 + grain * 0.2, seam));
                }
                else if (type == 2) // Tiles / Grid
                {
                    float2 p = uv * 2.5;
                    float2 f = frac(p);
                    float grout = smoothstep(0.0, 0.05, f.x) * smoothstep(0.0, 0.05, 1.0 - f.x)
                                * smoothstep(0.0, 0.05, f.y) * smoothstep(0.0, 0.05, 1.0 - f.y);
                    float tileVar = Hash21(floor(p)) * 0.25;
                    return lerp(0.1, 0.75 + tileVar, grout);
                }
                else if (type == 3) // Horizontal Clapboard Siding / Fence Planks
                {
                    float y = frac(uv.y * 4.5);
                    float lineMask = smoothstep(0.0, 0.12, y);
                    float shade = lerp(0.25, 0.95, y) * lineMask;
                    return shade;
                }
                else if (type == 4) // Roof Shingles
                {
                    float2 p = float2(uv.x * 3.0, uv.y * 5.0);
                    float row = floor(p.y);
                    p.x += (fmod(row, 2.0)) * 0.5;
                    float2 f = frac(p);
                    float edge = smoothstep(0.0, 0.08, f.y) * smoothstep(0.0, 0.05, f.x);
                    float v = Hash21(floor(p)) * 0.35;
                    return lerp(0.2, 0.65 + v, edge);
                }
                else // Grass / Foliage mottled
                {
                    float n = ValueNoise(uv * 1.6) * 0.5 + ValueNoise(uv * 5.2) * 0.35 + ValueNoise(uv * 12.0) * 0.15;
                    return n;
                }
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);

                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = normInputs.normalWS;

                // Scale-independent object-space coordinates in meters (DisableBatching=True keeps unity_ObjectToWorld
                // exact under SRP Batcher -> zero camera/frustum texture jumping AND zero swimming on movable props!)
                float3 axisX = float3(unity_ObjectToWorld._m00, unity_ObjectToWorld._m10, unity_ObjectToWorld._m20);
                float3 axisY = float3(unity_ObjectToWorld._m01, unity_ObjectToWorld._m11, unity_ObjectToWorld._m21);
                float3 axisZ = float3(unity_ObjectToWorld._m02, unity_ObjectToWorld._m12, unity_ObjectToWorld._m22);
                float3 objScale = float3(length(axisX), length(axisY), length(axisZ));
                OUT.localPosMeters = IN.positionOS.xyz * objScale;
                OUT.localNormal = normalize(IN.normalOS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float3 n = normalize(IN.normalWS);
                float3 ln = abs(normalize(IN.localNormal));

                // Object-space meter triplanar UVs (glued to movable props, zero stretching on scaled boxes!)
                float2 uv;
                if (ln.y >= ln.x && ln.y >= ln.z)
                    uv = IN.localPosMeters.xz;
                else if (ln.x >= ln.z)
                    uv = IN.localPosMeters.zy;
                else
                    uv = IN.localPosMeters.xy;

                float pat = EvalPattern(uv * _PatternScale, (int)round(_PatternType));
                half3 albedo = lerp(_SecondaryColor.rgb, _BaseColor.rgb, lerp(0.5, pat, _PatternStrength));

                InputData inputData = (InputData)0;
                inputData.positionWS = IN.positionWS;
                inputData.normalWS = n;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(IN.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                inputData.bakedGI = SampleSH(n);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionCS);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.metallic = _Metallic;
                surfaceData.specular = half3(0.0, 0.0, 0.0);
                surfaceData.smoothness = _Smoothness;
                surfaceData.occlusion = 1.0;
                surfaceData.alpha = 1.0;
                half ndotv = saturate(dot(n, inputData.viewDirectionWS));
                half rim = pow(1.0 - ndotv, 2.0);
                surfaceData.emission = half3(1.0, 0.90, 0.45) * _Highlight * (0.28 + rim * 0.65);

                return UniversalFragmentPBR(inputData, surfaceData);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
