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
        [HideInInspector][NoScaleOffset] _DecalMap("Decal", 2D) = "white" {}
        [HideInInspector] _DecalOn("Decal On", Float) = 0
        [HideInInspector] _HoleCount("Holes", Float) = 0
        [HideInInspector] _ScuffCount("Scuffs", Float) = 0
        [HideInInspector] _Hole0("Hole 0", Vector) = (0,0,0,0)
        [HideInInspector] _Hole1("Hole 1", Vector) = (0,0,0,0)
        [HideInInspector] _Hole2("Hole 2", Vector) = (0,0,0,0)
        [HideInInspector] _Hole3("Hole 3", Vector) = (0,0,0,0)
        [HideInInspector] _Hole4("Hole 4", Vector) = (0,0,0,0)
        [HideInInspector] _Hole5("Hole 5", Vector) = (0,0,0,0)
        [HideInInspector] _Hole6("Hole 6", Vector) = (0,0,0,0)
        [HideInInspector] _Hole7("Hole 7", Vector) = (0,0,0,0)
        [HideInInspector] _Scuff0("Scuff 0", Vector) = (0,0,0,0)
        [HideInInspector] _ScuffDir0("Scuff Dir 0", Vector) = (0,0,1,0)
        [HideInInspector] _Scuff1("Scuff 1", Vector) = (0,0,0,0)
        [HideInInspector] _ScuffDir1("Scuff Dir 1", Vector) = (0,0,1,0)
        [HideInInspector] _Scuff2("Scuff 2", Vector) = (0,0,0,0)
        [HideInInspector] _ScuffDir2("Scuff Dir 2", Vector) = (0,0,1,0)
        [HideInInspector] _Scuff3("Scuff 3", Vector) = (0,0,0,0)
        [HideInInspector] _ScuffDir3("Scuff Dir 3", Vector) = (0,0,1,0)
        [HideInInspector] _Scuff4("Scuff 4", Vector) = (0,0,0,0)
        [HideInInspector] _ScuffDir4("Scuff Dir 4", Vector) = (0,0,1,0)
        [HideInInspector] _Scuff5("Scuff 5", Vector) = (0,0,0,0)
        [HideInInspector] _ScuffDir5("Scuff Dir 5", Vector) = (0,0,1,0)
        [HideInInspector] _Scuff6("Scuff 6", Vector) = (0,0,0,0)
        [HideInInspector] _ScuffDir6("Scuff Dir 6", Vector) = (0,0,1,0)
        [HideInInspector] _Scuff7("Scuff 7", Vector) = (0,0,0,0)
        [HideInInspector] _ScuffDir7("Scuff Dir 7", Vector) = (0,0,1,0)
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
            float4 _Hole0, _Hole1, _Hole2, _Hole3, _Hole4, _Hole5, _Hole6, _Hole7;
            float4 _Scuff0, _Scuff1, _Scuff2, _Scuff3, _Scuff4, _Scuff5, _Scuff6, _Scuff7;
            float4 _ScuffDir0, _ScuffDir1, _ScuffDir2, _ScuffDir3, _ScuffDir4, _ScuffDir5, _ScuffDir6, _ScuffDir7;
            float _DecalOn; float _HoleCount; float _ScuffCount;
        CBUFFER_END
        #if defined(_HOLED)
        // Holes torn through the plate (xyz = place on the part, w = radius). Returns how near the torn edge is.
        half CutHoles(float3 p)
        {
            float4 h[8] = { _Hole0, _Hole1, _Hole2, _Hole3, _Hole4, _Hole5, _Hole6, _Hole7 };
            half torn = 0;
            [loop] for (int k = 0; k < (int)_HoleCount; k++)
            {
                float3 d = p - h[k].xyz;
                if (dot(d, d) > h[k].w * h[k].w * 3.7) continue;
                float l = max(length(d), 1e-5);
                float3 n = d / l;
                float ragged = 0.87 + 0.07 * sin(n.x * 9 + n.y * 7 + k * 5) + 0.05 * sin(n.y * 17 - n.z * 15 + n.x * 5 + k * 3);
                clip(l - h[k].w * ragged);
                torn = max(torn, saturate(1.9 - l / h[k].w));
            }
            return torn;
        }
        #else
        #define CutHoles(p) 0
        #endif
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local_fragment _ _MARKED _HOLED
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
            // Ray-traced reflection (a = how much of it hit something) and contact shadow, see RayTracingFeature.
            TEXTURE2D(_RWReflection); TEXTURE2D(_RWOcclusion); float4 _RWRay;
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            TEXTURE2D(_DecalMap); SAMPLER(sampler_DecalMap);

            struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; float2 uv:TEXCOORD0; half4 color:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS:SV_POSITION; float3 positionWS:TEXCOORD0; half3 normalWS:TEXCOORD1; float2 uv:TEXCOORD2; half4 color:TEXCOORD3; half fog:TEXCOORD4; float3 positionOS:TEXCOORD5; UNITY_VERTEX_INPUT_INSTANCE_ID };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.positionOS = v.positionOS.xyz;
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
                // Floor plates are laid out in the arena, not per floor piece; the joints meet the pit's edges.
                if (_PanelSize > 0) i.uv = i.positionWS.xz - float2(0, 5.9);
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

                half lost = 0, burnt = 0;
                #if defined(_MARKED) || defined(_HOLED)
                {
                    half torn = CutHoles(i.positionOS);
                    if (_DecalOn > 0)
                    {
                        half4 pic = SAMPLE_TEXTURE2D(_DecalMap, sampler_DecalMap, i.uv);
                        clip(pic.a - 0.5);
                        baseCol = pic.rgb;
                    }
                    // Paint scraped off along the direction of the blow: first down to the primer, then to the metal.
                    float4 sc[8] = { _Scuff0, _Scuff1, _Scuff2, _Scuff3, _Scuff4, _Scuff5, _Scuff6, _Scuff7 };
                    float4 sd[8] = { _ScuffDir0, _ScuffDir1, _ScuffDir2, _ScuffDir3, _ScuffDir4, _ScuffDir5, _ScuffDir6, _ScuffDir7 };
                    float3 nOS = normalize(TransformWorldToObjectDir(i.normalWS));
                    [loop] for (int k = 0; k < (int)_ScuffCount; k++)
                    {
                        float3 r = i.positionOS - sc[k].xyz;
                        if (dot(r, r) > sc[k].w * sc[k].w * 3.4) continue;
                        float along = dot(r, sd[k].xyz);
                        float3 side = cross(sd[k].xyz, nOS);
                        float across = dot(r, side / max(length(side), 0.05));
                        // The mark is longer than it is wide.
                        float l = length(r - sd[k].xyz * along * 0.45) / sc[k].w;
                        if (l >= 1) continue;
                        half streak = SAMPLE_TEXTURE2D_LOD(_SurfaceMap, sampler_SurfaceMap, float2(across * 5 + k * 0.37, along * 0.7), 0).r;
                        lost = max(lost, saturate((1 - l * l) * sd[k].w + (streak * 0.6 + s.r * 0.4 - 0.5) * 1.5 - 0.12));
                    }
                    lost = max(lost, smoothstep(0.25, 0.75, torn));
                    burnt = torn * torn * 0.75;
                }
                #endif

                // Paint chips on edges and dents, long scratches everywhere.
                half chip = saturate((s.r * 0.6 + big.r * 0.4) + edge * _EdgeWear * 0.75 + scraped * 0.9 - 0.92) * 6;
                half scratch = s.b * _Scratches * saturate(big.r * 1.6 - 0.25);
                half bare = saturate(chip + scratch);
                bare = max(bare, smoothstep(0.42, 0.52, lost));
                baseCol = lerp(baseCol, half3(0.30, 0.29, 0.27), smoothstep(0.24, 0.3, lost));
                scorch = max(scorch, burnt);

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
                    float w = max(fwidth(i.uv.x) + fwidth(i.uv.y), 1e-4);
                    // A joint thinner than a pixel fades instead of getting thicker.
                    float2 px = max(fwidth(i.uv), 1e-4);
                    float2 line2 = saturate((0.006 - toEdge) / px + 0.5) * saturate(0.02 / px);
                    half seam = max(line2.x, line2.y);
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
                half4 ray = 0; half contact = 1;
                if (_RWRay.x > 0)
                {
                    // Scratches and dents bend the reflection a little.
                    float2 bend = (d.normalWS.xz - normalize(i.normalWS).xz) * 0.03;
                    ray = SAMPLE_TEXTURE2D_LOD(_RWReflection, sampler_LinearClamp, d.normalizedScreenSpaceUV + bend, 0);
                    contact = SAMPLE_TEXTURE2D_LOD(_RWOcclusion, sampler_LinearClamp, d.normalizedScreenSpaceUV, 0).r;
                    o.occlusion *= contact;
                }
                half4 c = UniversalFragmentPBR(d, o);
                if (_RWRay.x > 0)
                {
                    c.rgb = lerp(o.emission, c.rgb, 0.55 + 0.45 * contact);
                    // Swap the pre-rendered reflection for the traced one wherever a ray hit something.
                    BRDFData b;
                    half al = 1;
                    InitializeBRDFData(o.albedo, o.metallic, 0, o.smoothness, al, b);
                    half3 probe = GlossyEnvironmentReflection(reflect(-d.viewDirectionWS, d.normalWS), i.positionWS, b.perceptualRoughness, 1.0h, d.normalizedScreenSpaceUV);
                    half3 traced = ray.rgb / max(ray.a, 0.001);
                    c.rgb += (traced - probe) * ray.a * EnvironmentBRDFSpecular(b, Pow4(1 - saturate(dot(d.normalWS, d.viewDirectionWS)))) * occ;
                    c.rgb = max(c.rgb, 0);
                }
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
            struct V { float4 p:SV_POSITION; float3 os:TEXCOORD0; };
            V vert(A v)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 w = TransformObjectToWorld(v.p.xyz);
                float3 n = TransformObjectToWorldNormal(v.n);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 l = normalize(_LightPosition - w);
                #else
                    float3 l = _LightDirection;
                #endif
                o.p = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(w, n, l)));
                o.os = v.p.xyz;
                return o;
            }
            half4 frag(V i) : SV_Target { return 0; }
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
            #pragma multi_compile_local_fragment _ _HOLED
            struct A { float4 p:POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 p:SV_POSITION; float3 os:TEXCOORD0; };
            V vert(A v) { V o; UNITY_SETUP_INSTANCE_ID(v); o.p = TransformObjectToHClip(v.p.xyz); o.os = v.p.xyz; return o; }
            half4 frag(V i) : SV_Target { CutHoles(i.os); return i.p.z; }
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
            #pragma multi_compile_local_fragment _ _HOLED
            struct A { float4 p:POSITION; float3 n:NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 p:SV_POSITION; half3 n:TEXCOORD0; float3 os:TEXCOORD1; };
            V vert(A v) { V o; UNITY_SETUP_INSTANCE_ID(v); o.p = TransformObjectToHClip(v.p.xyz); o.n = TransformObjectToWorldNormal(v.n); o.os = v.p.xyz; return o; }
            half4 frag(V i) : SV_Target { CutHoles(i.os); return half4(normalize(i.n), _Smoothness); /* the ray tracer reads the polish from alpha */ }
            ENDHLSL
        }

        // Tells the temporal upscaler how far each part moved since the last picture.
        Pass
        {
            Name "MotionVectors"
            Tags { "LightMode"="MotionVectors" }
            ColorMask RG
            HLSLPROGRAM
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ObjectMotionVectors.hlsl"
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
