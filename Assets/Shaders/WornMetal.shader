// Painted / bare metal surface for robots and arena. Mesh UVs are in metres.
// Vertex colour (white = untouched): 1-R edge wear, 1-G scraped to bare metal, 1-B scorched.
Shader "RobotWars/WornMetal"
{
    Properties
    {
        [MainColor] _BaseColor("Base Color", Color) = (0.5,0.5,0.5,1)
        _Metallic("Metallic", Range(0,1)) = 0
        _Smoothness("Smoothness", Range(0,1)) = 0.55
        _BareColor("Bare Metal Color", Color) = (0.56,0.57,0.58,1)
        _EdgeWear("Edge Wear", Range(0,1)) = 0.6
        _Scratches("Scratches", Range(0,1)) = 0.4
        _Grime("Grime", Range(0,1)) = 0.4
        [NoScaleOffset] _SurfaceMap("Surface (R chips G grime B scratches A grain)", 2D) = "gray" {}
        [NoScaleOffset][Normal] _BumpMap("Normal", 2D) = "bump" {}
        _BumpScale("Normal Scale", Range(0,2)) = 0.5
        _Tiling("Tiles per metre", Float) = 1
        _StripeColor("Stripe Color", Color) = (0.03,0.03,0.03,1)
        _StripeWidth("Stripe Width (0 = off)", Float) = 0
        _PanelSize("Floor Plate Size (0 = off)", Float) = 0
        [HDR] _EmissionColor("Emission", Color) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor; half4 _BareColor; half4 _StripeColor; half4 _EmissionColor;
            half _Metallic; half _Smoothness; half _EdgeWear; half _Scratches; half _Grime; half _BumpScale;
            float _Tiling; float _StripeWidth; float _PanelSize;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_SurfaceMap); SAMPLER(sampler_SurfaceMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);

            struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; float2 uv:TEXCOORD0; half4 color:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS:SV_POSITION; float3 positionWS:TEXCOORD0; half3 normalWS:TEXCOORD1; float2 uv:TEXCOORD2; half4 color:TEXCOORD3; half fog:TEXCOORD4; UNITY_VERTEX_INPUT_INSTANCE_ID };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = v.uv;
                o.color = v.color;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            // Tangent frame from screen derivatives, so dented meshes need no tangents.
            half3 PerturbNormal(half3 n, half3 ts, float3 p, float2 uv)
            {
                float3 dp1 = ddx(p), dp2 = ddy(p);
                float2 du1 = ddx(uv), du2 = ddy(uv);
                float3 dp2perp = cross(dp2, n), dp1perp = cross(n, dp1);
                float3 T = dp2perp * du1.x + dp1perp * du2.x;
                float3 B = dp2perp * du1.y + dp1perp * du2.y;
                float inv = rsqrt(max(max(dot(T,T), dot(B,B)), 1e-12));
                return normalize(T * inv * ts.x + B * inv * ts.y + n * ts.z);
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float2 uv = i.uv * _Tiling;
                half4 s = SAMPLE_TEXTURE2D(_SurfaceMap, sampler_SurfaceMap, uv);
                half4 big = SAMPLE_TEXTURE2D(_SurfaceMap, sampler_SurfaceMap, uv * 0.23 + 0.37);
                half3 nTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uv), _BumpScale);

                half edge = saturate(1 - i.color.r);
                half scraped = saturate(1 - i.color.g);
                half scorch = saturate(1 - i.color.b);

                half3 baseCol = _BaseColor.rgb;
                if (_StripeWidth > 0)
                {
                    float d = (i.uv.x + i.uv.y) / _StripeWidth;
                    float tri = abs(frac(d) - 0.5);
                    float aa = max(fwidth(d), 1e-4);
                    baseCol = lerp(baseCol, _StripeColor.rgb, saturate((tri - 0.25) / aa + 0.5));
                }

                // Paint chips on edges and dents, long scratches everywhere.
                half chip = saturate((s.r * 0.6 + big.r * 0.4) + edge * _EdgeWear * 0.75 + scraped * 0.9 - 0.92) * 6;
                half scratch = s.b * _Scratches * saturate(big.r * 1.6 - 0.25);
                half bare = saturate(chip + scratch);

                half grime = saturate((big.g * 0.75 + s.g * 0.5) * _Grime);
                half metallic = lerp(_Metallic, 1, bare);
                half smooth = lerp(_Smoothness, 0.62, bare) * lerp(1, 0.75 + 0.5 * s.a, 0.8);
                half3 albedo = lerp(baseCol * (0.9 + 0.2 * s.a), _BareColor.rgb * (0.75 + 0.5 * s.a), bare);
                half occ = 1;

                if (_PanelSize > 0)
                {
                    float2 cell = i.uv / _PanelSize;
                    float2 id = floor(cell);
                    float2 f = abs(frac(cell) - 0.5) * _PanelSize;          // metres from plate centre
                    float2 toEdge = _PanelSize * 0.5 - f;
                    float e = min(toEdge.x, toEdge.y);
                    float w = max(fwidth(i.uv.x) + fwidth(i.uv.y), 1e-4);
                    half seam = 1 - saturate((e - 0.0035) / w);
                    half rnd = frac(sin(dot(id, float2(12.9898, 78.233))) * 43758.5453);
                    albedo *= 0.82 + 0.36 * rnd;
                    smooth *= 0.85 + 0.3 * rnd;
                    float2 b = toEdge - 0.09;
                    half bolt = 1 - saturate((length(b) - 0.018) / w);
                    half ring = (1 - saturate((length(b) - 0.026) / w)) * (1 - bolt);
                    albedo = lerp(albedo, 0.38, bolt * 0.45);
                    occ *= 1 - 0.85 * saturate(seam + ring);
                    albedo *= occ;
                }

                albedo = lerp(albedo, half3(0.035, 0.03, 0.026), grime * 0.75);
                metallic *= 1 - grime * 0.6;
                smooth *= 1 - grime * 0.55;
                albedo = lerp(albedo, 0.012, scorch * (0.6 + 0.4 * s.g));
                metallic *= 1 - scorch; smooth *= 1 - 0.7 * scorch;

                InputData d = (InputData)0;
                d.positionWS = i.positionWS;
                d.positionCS = i.positionCS;
                d.normalWS = PerturbNormal(normalize(i.normalWS), nTS, i.positionWS, uv);
                d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                d.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                d.fogCoord = InitializeInputDataFog(float4(i.positionWS, 1), i.fog);
                d.bakedGI = SampleSH(d.normalWS);
                d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                d.shadowMask = half4(1,1,1,1);

                SurfaceData o = (SurfaceData)0;
                o.albedo = albedo;
                o.metallic = saturate(metallic);
                o.smoothness = saturate(smooth);
                o.occlusion = occ;
                o.emission = _EmissionColor.rgb;
                o.alpha = 1;
                half4 c = UniversalFragmentPBR(d, o);
                c.rgb = MixFog(c.rgb, d.fogCoord);
                return half4(c.rgb, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection; float3 _LightPosition;
            struct A { float4 p:POSITION; float3 n:NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 vert(A v) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float3 w = TransformObjectToWorld(v.p.xyz);
                float3 n = TransformObjectToWorldNormal(v.n);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 l = normalize(_LightPosition - w);
                #else
                    float3 l = _LightDirection;
                #endif
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(w, n, l)));
            }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct A { float4 p:POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 vert(A v) : SV_POSITION { UNITY_SETUP_INSTANCE_ID(v); return TransformObjectToHClip(v.p.xyz); }
            half4 frag(float4 p : SV_POSITION) : SV_Target { return p.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct A { float4 p:POSITION; float3 n:NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 p:SV_POSITION; half3 n:TEXCOORD0; };
            V vert(A v) { V o; UNITY_SETUP_INSTANCE_ID(v); o.p = TransformObjectToHClip(v.p.xyz); o.n = TransformObjectToWorldNormal(v.n); return o; }
            half4 frag(V i) : SV_Target { return half4(normalize(i.n), 0); }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
