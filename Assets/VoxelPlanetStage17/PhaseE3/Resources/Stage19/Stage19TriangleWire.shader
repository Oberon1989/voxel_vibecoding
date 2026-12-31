Shader "Stage19/TriangleWire"
{
    Properties { _Wire ("Wire opacity", Range(0,1)) = 1 }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Geometry+1" }
        Pass
        {
            Name "Triangle wire overlay"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Back ZWrite Off ZTest LEqual Offset -1,-1
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #include "UnityCG.cginc"
            StructuredBuffer<float4> _Vertices;
            StructuredBuffer<uint> _Indices;
            float _Wire;
            struct Vary { float4 pos:SV_POSITION; float3 bary:TEXCOORD0; };
            Vary Vert(uint id:SV_VertexID) {
                Vary o;
                float4 p=_Vertices[_Indices[id]];
                o.pos=UnityWorldToClipPos(p.xyz);
                uint c=id%3;o.bary=float3(c==0?1:0,c==1?1:0,c==2?1:0);
                return o;
            }
            float4 Frag(Vary i):SV_Target {
                float3 width=max(fwidth(i.bary),1e-6);
                float3 edge=smoothstep(0,width*1.25,i.bary);
                float a=(1-min(edge.x,min(edge.y,edge.z)))*_Wire;
                return float4(.025,.035,.055,a);
            }
            #pragma target 5.0
            #pragma vertex Vert
            #pragma fragment Frag
            ENDHLSL
        }
    }
}
