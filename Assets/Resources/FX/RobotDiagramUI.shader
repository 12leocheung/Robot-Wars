// Puts the robot diagram, which is already multiplied by its alpha, on the condition panel.
Shader "Hidden/RobotWars/RobotDiagramUI"
{
    Properties { _MainTex("Picture", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Cull Off ZWrite Off ZTest Always Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            struct V { float4 p : SV_POSITION; float2 uv : TEXCOORD0; };
            V vert(appdata_base v) { V o; o.p = UnityObjectToClipPos(v.vertex); o.uv = v.texcoord.xy; return o; }
            float4 frag(V i) : SV_Target { return tex2D(_MainTex, i.uv); }
            ENDCG
        }
    }
}
