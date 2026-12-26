// See-through view of a robot for the condition panel (see RobotDiagram.cs). Draws premultiplied colour, so the panel shows through.
Shader "Hidden/RobotWars/RobotDiagram"
{
    Properties
    {
        _BaseMap("Print", 2D) = "white" {}
        _BaseColor("Colour", Color) = (0.5,0.5,0.5,1)
        _StripeColor("Stripe Colour", Color) = (0,0,0,1)
        _StripeWidth("Stripe Width", Float) = 0
        [HDR] _Glow("Glow", Color) = (0,0,0,0)
        _Gloss("Gloss", Float) = 0.5
        _Metal("Metal", Float) = 0
        _Clear("Clear Plastic", Float) = 0
        _Cut("Cut Out", Float) = 0
    }
    SubShader
    {
        Cull Off

        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _BaseMap;
        float4 _BaseColor, _StripeColor, _Glow, _Damage; // _Damage: colour, strength
        float _StripeWidth, _Gloss, _Metal, _Clear, _Cut, _Gone;
        float4x4 _DiagramVP;
        float4 _DiagramEye, _DiagramKey;

        struct A { float4 p : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; float4 c : COLOR; };
        struct V { float4 p : SV_POSITION; float3 w : TEXCOORD0; float3 n : TEXCOORD1; float2 uv : TEXCOORD2; float4 c : COLOR; };

        V vert(A v)
        {
            V o;
            float4 w = mul(unity_ObjectToWorld, float4(v.p.xyz, 1));
            o.w = w.xyz;
            o.p = mul(_DiagramVP, w);
            o.n = mul((float3x3)unity_ObjectToWorld, v.n);
            o.uv = v.uv; o.c = v.c;
            return o;
        }

        // rgb = lit colour, a = how much the surface faces away from the eye.
        float4 Shade(V i)
        {
            float4 tex = tex2D(_BaseMap, i.uv);
            clip(tex.a - _Cut);
            float3 view = normalize(_DiagramEye.xyz - i.w), n = normalize(i.n);
            if (dot(n, view) < 0) n = -n;
            float3 col = _BaseColor.rgb * tex.rgb;
            if (_StripeWidth > 0) col = lerp(col, _StripeColor.rgb, step(0.25, abs(frac((i.uv.x + i.uv.y) / _StripeWidth) - 0.5)));
            // Scraped and burnt places, as on the robot itself.
            col = lerp(col, 0.45, saturate(1 - i.c.g) * 0.7);
            col = lerp(col, 0.015, saturate(1 - i.c.b) * 0.8);
            col = lerp(col, _Damage.rgb, _Damage.a);
            float key = saturate(dot(n, _DiagramKey.xyz));
            float3 light = lerp(float3(0.42, 0.44, 0.5), float3(0.85, 0.9, 1.0), n.y * 0.5 + 0.5) + key * 1.3;
            float spec = pow(saturate(dot(n, normalize(view + _DiagramKey.xyz))), lerp(8, 70, _Gloss)) * lerp(0.1, 0.8, _Gloss);
            float rim = pow(1 - saturate(dot(n, view)), 2.5);
            float3 rgb = col * light + spec * lerp(1, col * 2, _Metal) + min(_Glow.rgb, 1.5) + _Damage.rgb * _Damage.a * 0.35;
            // A cold edge light keeps black tyres readable on the dark panel.
            rgb += rim * lerp(float3(0.34, 0.44, 0.55), _Damage.rgb, _Damage.a);
            return float4(rgb, rim);
        }
        ENDCG

        Pass // 0: the parts inside
        {
            ZWrite On ZTest LEqual Blend Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(V i) : SV_Target { float4 s = Shade(i); return float4(s.rgb * 0.9, 0.9); }
            ENDCG
        }
        Pass // 1: front of the shell, depth only, so that one layer of it is seen and not all of them
        {
            ZWrite On ZTest LEqual ColorMask 0
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(V i) : SV_Target { clip(tex2D(_BaseMap, i.uv).a - _Cut); return 0; }
            ENDCG
        }
        Pass // 2: the shell, see-through
        {
            ZWrite Off ZTest LEqual Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(V i) : SV_Target
            {
                float4 s = Shade(i);
                float a = lerp(0.42, 0.9, s.a);
                a = max(a, _Damage.a * 0.62);
                a = lerp(a, 0.05 + s.a * 0.25, _Clear);
                if (_Gone > 0) return float4(float3(0.5, 0.05, 0.03) * s.a, 0.16 + 0.3 * s.a);
                return float4(s.rgb * a, a);
            }
            ENDCG
        }
    }
}
