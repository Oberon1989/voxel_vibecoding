Shader "Stage17/SphereDrawE3"
{
    Properties { _Wire ("Wire opacity", Range(0,1)) = 1 }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "UnityCG.cginc"
        StructuredBuffer<float4> _Vertices;
        StructuredBuffer<uint> _Indices;
        float _Wire;
        struct Vary { float4 pos:SV_POSITION; float3 world:TEXCOORD0; float level:TEXCOORD1;
                      float3 bary:TEXCOORD2; };
        Vary Vert(uint id:SV_VertexID) {
            Vary o;
            float4 p=_Vertices[_Indices[id]];
            o.pos=UnityWorldToClipPos(p.xyz);o.world=p.xyz;o.level=p.w;
            uint c=id%3;o.bary=float3(c==0?1:0,c==1?1:0,c==2?1:0);
            return o;
        }
        float3 LevelColor(float level) {
            const float3 colors[9]={float3(.23,.36,.85),float3(.08,.65,.90),float3(.08,.78,.62),
              float3(.27,.75,.22),float3(.73,.82,.16),float3(1,.65,.10),
              float3(1,.39,.10),float3(.96,.20,.22),float3(.87,.18,.65)};
            return colors[clamp((int)round(level)-5,0,8)];
        }
        float4 Solid(Vary i):SV_Target {
            float3 n=normalize(cross(ddy(i.world),ddx(i.world)));
            if(dot(n,i.world)<0)n=-n;
            float3 light=normalize(float3(.4,.8,-.6));
            float d=.24+.76*saturate(dot(n,light));
            return float4(LevelColor(i.level)*d,1);
        }
        float4 Wire(Vary i):SV_Target {
            float3 width=max(fwidth(i.bary),1e-6);
            float3 edge=smoothstep(0,width*1.25,i.bary);
            float a=(1-min(edge.x,min(edge.y,edge.z)))*_Wire;
            return float4(.025,.035,.055,a);
        }
        ENDHLSL
        Pass
        {
            Name "Shaded"
            Cull Back ZWrite On
            HLSLPROGRAM
            #pragma target 5.0
            #pragma vertex Vert
            #pragma fragment Solid
            ENDHLSL
        }
        Pass
        {
            Name "Triangle overlay"
            Cull Back ZWrite Off ZTest LEqual Offset -1,-1
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 5.0
            #pragma vertex Vert
            #pragma fragment Wire
            ENDHLSL
        }
    }
}
