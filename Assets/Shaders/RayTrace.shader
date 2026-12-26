// Software ray tracer: walks bounding-box trees of the real robot and arena triangles (see RayScene.cs).
Shader "Hidden/RobotWars/RayTrace"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"

        struct Node { float3 lo; int skip; float3 hi; int leaf; };
        struct Tri { float3 v0; int mat; float3 e1; float3 e2; };
        struct Inst { float4 r0, r1, r2; int start, end, pad0, pad1; };
        StructuredBuffer<Node> _RayNodes, _RayTop;
        StructuredBuffer<Tri> _RayTris;
        StructuredBuffer<Inst> _RayInst;
        StructuredBuffer<float4> _RayMats;
        int _RayTopCount;
        float _RayTurn;
        float4 _RaySunDir, _RaySun, _RaySky, _RayGround, _RayParams; // w, h, focal length in pixels, history valid
        float4x4 _RayPrevVP;
        TEXTURE2D(_RayA); TEXTURE2D(_RayB); TEXTURE2D(_RayHistory);

        struct V { float4 p : SV_POSITION; float2 uv : TEXCOORD0; };
        V vert(uint id : SV_VertexID) { V o; o.p = GetFullScreenTriangleVertexPosition(id); o.uv = GetFullScreenTriangleTexCoord(id); return o; }
        struct Out { float4 c : SV_Target0; float ao : SV_Target1; };

        float Noise(float2 p) { p += _RayTurn; return frac(52.9829189 * frac(dot(p, float2(0.06711056, 0.00583715)))); }

        bool Box(Node n, float3 ro, float3 inv, float tmax)
        {
            float3 a = (n.lo - ro) * inv, b = (n.hi - ro) * inv;
            float3 mn = min(a, b), mx = max(a, b);
            float t0 = max(max(mn.x, mn.y), max(mn.z, 0)), t1 = min(min(mx.x, mx.y), min(mx.z, tmax));
            return t0 <= t1;
        }

        float3 Inv(float3 d) { return 1.0 / (abs(d) < 1e-7 ? (d < 0 ? -1e-7 : 1e-7) : d); }

        // Nearest hit, or any hit when 'any' is set. tri < 0 means a miss.
        void Trace(float3 ro, float3 rd, float tmax, bool any, out float t, out int tri, out int inst)
        {
            t = tmax; tri = -1; inst = -1;
            float3 inv = Inv(rd);
            int i = 0;
            [loop] while (i < _RayTopCount)
            {
                Node g = _RayTop[i];
                if (!Box(g, ro, inv, t)) { i = g.skip; continue; }
                i++;
                if (g.leaf == 0) continue;
                Inst s = _RayInst[g.leaf - 1];
                float3 o = float3(dot(s.r0, float4(ro, 1)), dot(s.r1, float4(ro, 1)), dot(s.r2, float4(ro, 1)));
                float3 d = float3(dot(s.r0.xyz, rd), dot(s.r1.xyz, rd), dot(s.r2.xyz, rd));
                float3 id = Inv(d);
                int k = s.start;
                [loop] while (k < s.end)
                {
                    Node n = _RayNodes[k];
                    if (!Box(n, o, id, t)) { k = n.skip; continue; }
                    k++;
                    int cnt = n.leaf & 7, first = n.leaf >> 3;
                    [loop] for (int q = 0; q < cnt; q++)
                    {
                        Tri f = _RayTris[first + q];
                        float3 p = cross(d, f.e2);
                        float det = dot(f.e1, p);
                        float idet = 1.0 / (abs(det) < 1e-12 ? 1e-12 : det);
                        float3 s0 = o - f.v0;
                        float u = dot(s0, p) * idet;
                        float3 r = cross(s0, f.e1);
                        float v = dot(d, r) * idet, h = dot(f.e2, r) * idet;
                        if (u >= 0 && v >= 0 && u + v <= 1 && h > 1e-4 && h < t) { t = h; tri = first + q; inst = g.leaf - 1; }
                    }
                    if (any && tri >= 0) return;
                }
            }
        }

        float3 HitColour(float3 p, float3 rd, int tri, int inst)
        {
            Tri f = _RayTris[tri];
            // Visible last frame: use the finished picture.
            if (_RayParams.w > 0)
            {
                float4 c = mul(_RayPrevVP, float4(p, 1));
                float2 uv = c.xy / c.w * 0.5 + 0.5;
                if (c.w > 0.1 && all(uv > 0.005) && all(uv < 0.995))
                {
                    float4 h = SAMPLE_TEXTURE2D_LOD(_RayHistory, sampler_PointClamp, uv, 0);
                    if (abs(h.a - c.w) < 0.03 + 0.012 * c.w) return min(h.rgb, 12);
                }
            }
            Inst s = _RayInst[inst];
            float3 n = cross(f.e1, f.e2);
            n = normalize(s.r0.xyz * n.x + s.r1.xyz * n.y + s.r2.xyz * n.z);
            if (dot(n, rd) > 0) n = -n;
            float3 light = lerp(_RayGround.rgb, _RaySky.rgb, n.y * 0.5 + 0.5);
            float sun = saturate(dot(n, _RaySunDir.xyz));
            if (sun > 0.01)
            {
                float t; int a, b;
                Trace(p + n * 0.01, _RaySunDir.xyz, 4.0, true, t, a, b);
                if (a < 0) light += _RaySun.rgb * sun;
            }
            return min(_RayMats[f.mat * 2].rgb * light + _RayMats[f.mat * 2 + 1].rgb, 12);
        }
        ENDHLSL

        Pass
        {
            Name "Trace"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            Out frag(V i)
            {
                Out o; o.c = 0; o.ao = 1;
                float d = SampleSceneDepth(i.uv);
                #if UNITY_REVERSED_Z
                if (d <= 0) return o;
                #else
                if (d >= 1) return o;
                #endif
                float4 nm = SAMPLE_TEXTURE2D_X_LOD(_CameraNormalsTexture, sampler_PointClamp, i.uv, 0);
                float3 n = normalize(nm.xyz + float3(0, 1e-5, 0));
                float3 p = ComputeWorldSpacePosition(i.uv, d, UNITY_MATRIX_I_VP);
                float3 v = p - _WorldSpaceCameraPos;
                float dist = length(v); v /= dist;
                if (dist > 45) return o;
                float3 ro = p + n * (0.012 + dist * 0.0015);
                float t; int tri, inst;

                // Contact shadow: one short ray, spread over the hemisphere from pixel to pixel.
                float r1 = Noise(i.p.xy), r2 = frac(Noise(i.p.yx + 47.3) + 0.5 * r1);
                float phi = r1 * 6.2831853, z = r2 * 2 - 1, s = sqrt(1 - z * z);
                float3 dir = normalize(n * 1.02 + float3(s * cos(phi), z, s * sin(phi)));
                Trace(ro, dir, 1.3, true, t, tri, inst);
                o.ao = tri < 0 ? 1 : saturate(t / 1.3) * 0.6;

                // Mirror ray for anything polished enough to show it.
                if (nm.w > 0.3)
                {
                    float3 rd = reflect(v, n);
                    Trace(ro, rd, 40, false, t, tri, inst);
                    if (tri >= 0) o.c = float4(HitColour(ro + rd * t, rd, tri, inst), max(t, 0.01));
                }
                return o;
            }
            ENDHLSL
        }

        Pass
        {
            Name "RoughnessBlur"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float Eye(float2 uv) { return LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams); }
            Out frag(V i)
            {
                float2 px = 1.0 / _RayParams.xy;
                float z0 = Eye(i.uv);
                float smooth = SAMPLE_TEXTURE2D_X_LOD(_CameraNormalsTexture, sampler_PointClamp, i.uv, 0).w;
                float4 c0 = SAMPLE_TEXTURE2D_LOD(_RayA, sampler_PointClamp, i.uv, 0);
                float dist = c0.a;
                if (dist <= 0)
                {
                    [unroll] for (int k = 0; k < 4; k++) dist = max(dist, SAMPLE_TEXTURE2D_LOD(_RayA, sampler_PointClamp, i.uv + float2(k < 2 ? -9 : 9, k % 2 ? -9 : 9) * px, 0).a);
                }
                // The rougher the metal and the further the ray went, the softer the reflection.
                float rough = (1 - smooth) * (1 - smooth);
                float radR = clamp(rough * 0.75 * dist / (dist + z0) * _RayParams.z, 0.7, 26);
                float radA = clamp(0.2 * _RayParams.z / z0, 2, 22);
                float turn = Noise(i.p.xy) * 6.2831853;
                float4 col = 0; float ao = 0, wc = 0, wa = 0;
                [unroll] for (int k = 0; k < 9; k++)
                {
                    float r = sqrt((k + 0.5) / 9), a = turn + k * 2.3999632;
                    float2 off = float2(cos(a), sin(a)) * r;
                    float2 u1 = i.uv + off * radR * px, u2 = i.uv + off * radA * px;
                    float w1 = saturate(1 - abs(Eye(u1) - z0) / (0.08 + 0.06 * z0)), w2 = saturate(1 - abs(Eye(u2) - z0) / (0.05 + 0.035 * z0));
                    float4 q = SAMPLE_TEXTURE2D_LOD(_RayA, sampler_LinearClamp, u1, 0);
                    col += float4(q.rgb, q.a > 0 ? 1 : 0) * w1; wc += w1;
                    ao += SAMPLE_TEXTURE2D_LOD(_RayB, sampler_LinearClamp, u2, 0).r * w2; wa += w2;
                }
                Out o;
                o.c = wc > 0.01 ? col / wc : float4(c0.rgb, c0.a > 0 ? 1 : 0);
                o.ao = wa > 0.01 ? ao / wa : SAMPLE_TEXTURE2D_LOD(_RayB, sampler_PointClamp, i.uv, 0).r;
                return o;
            }
            ENDHLSL
        }

        Pass
        {
            Name "CleanUp"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            Out frag(V i)
            {
                float2 px = 1.0 / _RayParams.xy;
                float z0 = LinearEyeDepth(SampleSceneDepth(i.uv), _ZBufferParams);
                float4 c = 0; float ao = 0, w = 1e-4;
                [unroll] for (int x = -1; x <= 1; x++) [unroll] for (int y = -1; y <= 1; y++)
                {
                    float2 u = i.uv + float2(x, y) * 1.5 * px;
                    float k = saturate(1 - abs(LinearEyeDepth(SampleSceneDepth(u), _ZBufferParams) - z0) / (0.05 + 0.04 * z0)) + (x == 0 && y == 0 ? 0.01 : 0);
                    c += SAMPLE_TEXTURE2D_LOD(_RayA, sampler_LinearClamp, u, 0) * k;
                    ao += SAMPLE_TEXTURE2D_LOD(_RayB, sampler_LinearClamp, u, 0).r * k;
                    w += k;
                }
                Out o; o.c = c / w; o.ao = ao / w;
                return o;
            }
            ENDHLSL
        }

        Pass
        {
            Name "KeepPicture"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(V i) : SV_Target
            {
                return float4(SAMPLE_TEXTURE2D_LOD(_RayA, sampler_LinearClamp, i.uv, 0).rgb, LinearEyeDepth(SampleSceneDepth(i.uv), _ZBufferParams));
            }
            ENDHLSL
        }
    }
}
