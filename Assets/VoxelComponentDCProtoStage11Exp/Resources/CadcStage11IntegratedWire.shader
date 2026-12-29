Shader "Stage11/IntegratedTriangleWire"
{
    Properties
    {
        _TerrainColor ("Terrain Color", Color) = (0.42, 0.56, 0.34, 1)
        _WireColor ("Wire Color", Color) = (0.03, 0.03, 0.03, 1)
        _UseVertexColor ("Use Vertex Color", Float) = 0
        _WireWidth ("Wire Width", Float) = 1.35
        _WireOnly ("Wire Only", Float) = 0
        _Ambient ("Ambient", Float) = 0.34
        _LightDir ("Light Dir", Vector) = (0.35, 0.80, 0.48, 0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Cull Off
        ZWrite On
        ZTest LEqual
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _TerrainColor;
            fixed4 _WireColor;
            float _UseVertexColor;
            float _WireWidth;
            float _WireOnly;
            float _Ambient;
            float4 _LightDir;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 color : COLOR;
                float3 uv0 : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 normal : TEXCOORD0;
                float4 color : COLOR;
                float3 bary : TEXCOORD1;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.color = v.color;
                o.bary = v.uv0;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 n = normalize(i.normal);
                float3 l = normalize(_LightDir.xyz);
                float diff = saturate(dot(n, l));
                float shade = _Ambient + (1.0 - _Ambient) * diff;
                fixed3 baseCol = (_UseVertexColor > 0.5) ? i.color.rgb : _TerrainColor.rgb;
                fixed3 shaded = baseCol * shade;
                if (_WireOnly > 0.5) shaded = fixed3(0.035, 0.040, 0.050);

                float d = min(i.bary.x, min(i.bary.y, i.bary.z));
                float w = max(fwidth(d), 1e-6) * _WireWidth;
                float edge = 1.0 - smoothstep(0.0, w, d);
                fixed3 wireCol = (_WireOnly > 0.5) ? fixed3(0.86, 0.88, 0.92) : _WireColor.rgb;
                fixed3 col = lerp(shaded, wireCol, edge);
                if (_WireOnly > 0.5) col = lerp(shaded, wireCol, edge);
                return fixed4(col, 1.0);
            }
            ENDCG
        }
    }
    Fallback "Diffuse"
}
