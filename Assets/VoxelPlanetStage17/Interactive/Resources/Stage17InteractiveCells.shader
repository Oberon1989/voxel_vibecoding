Shader "Stage17/InteractiveCells"
{
    Properties { _Wire ("Wire", Float) = 0 _DepthWrite ("Depth write", Float) = 1 }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Cull Off ZWrite [_DepthWrite] ZTest LEqual Offset -1, -1 Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Node { uint4 box; uint4 link; };
            StructuredBuffer<Node> _Nodes;
            StructuredBuffer<uint> _Selected;
            float _Wire;
            static const uint Tri[36] = {
                0,2,1,1,2,3, 4,5,6,5,7,6, 0,1,4,1,5,4,
                2,6,3,3,6,7, 0,4,2,2,4,6, 1,3,5,3,7,5
            };
            static const uint Edge[24] = {
                0,1,2,3,4,5,6,7,0,2,1,3,4,6,5,7,0,4,1,5,2,6,3,7
            };
            float3 Palette(uint level)
            {
                if(level==5)return float3(.28,.45,.95);
                if(level==6)return float3(.15,.72,.95);
                if(level==7)return float3(.10,.85,.72);
                if(level==8)return float3(.32,.83,.31);
                if(level==9)return float3(.75,.87,.18);
                if(level==10)return float3(1,.70,.13);
                if(level==11)return float3(1,.43,.12);
                if(level==12)return float3(1,.23,.27);
                return float3(.96,.27,.68);
            }
            struct V { float4 pos:SV_POSITION; float4 color:COLOR0; };
            V vert(uint vertex:SV_VertexID,uint instance:SV_InstanceID)
            {
                Node n=_Nodes[_Selected[instance]];
                uint corner=_Wire>.5 ? Edge[(vertex%24u)] : Tri[vertex];
                // The wire pass draws 36 vertices. The last 12 repeat existing edges.
                float3 bits=float3(corner&1u,(corner>>1)&1u,(corner>>2)&1u);
                float width=(float)(1u<<(13u-n.box.w))*0.5;
                float3 p=(float3)n.box.xyz*0.5-512.0+bits*width;
                V o; o.pos=UnityWorldToClipPos(p);
                float light=_Wire>.5 ? 1.25 : (0.55+0.075*(float)(vertex/6u));
                o.color=float4(Palette(n.box.w)*light,_Wire>.5 ? .95 : 1.0);
                return o;
            }
            fixed4 frag(V i):SV_Target { return i.color; }
            ENDCG
        }
    }
}
