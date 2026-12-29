// Runtime wireframe shader for the multi-region demo.
// Reads the GPU _VertexPositions/_Indices buffers and draws real triangle edges
// using geometry-shader barycentric coordinates.
Shader "VoxelTerrainDeliveryMultiRegion/TerrainWireframe"
{
    Properties
    {
        _LineColor ("Line Color", Color) = (0.72, 0.94, 1.0, 0.95)
        _EdgeWidth ("Edge Width (pixels)", Range(0.25, 4.0)) = 1.05
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "MultiRegionTerrainWireframe"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma geometry geom
            #pragma fragment frag
            #pragma exclude_renderers gles gles3

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            StructuredBuffer<float4> _VertexPositions;
            StructuredBuffer<uint> _Indices;

            float4 _LineColor;
            float _EdgeWidth;

            struct Attributes
            {
                uint vertexId : SV_VertexID;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 bary : TEXCOORD0;
            };

            Varyings vert(Attributes input)
            {
                uint index = _Indices[input.vertexId];
                float3 positionWS = _VertexPositions[index].xyz;
                Varyings o;
                o.positionCS = TransformWorldToHClip(positionWS);
                o.bary = float3(0.0, 0.0, 0.0);
                return o;
            }

            struct GeomOut
            {
                float4 positionCS : SV_POSITION;
                float3 bary : TEXCOORD0;
            };

            [maxvertexcount(3)]
            void geom(triangle Varyings input[3], inout TriangleStream<GeomOut> stream)
            {
                GeomOut o;
                o.positionCS = input[0].positionCS;
                o.bary = float3(1.0, 0.0, 0.0);
                stream.Append(o);
                o.positionCS = input[1].positionCS;
                o.bary = float3(0.0, 1.0, 0.0);
                stream.Append(o);
                o.positionCS = input[2].positionCS;
                o.bary = float3(0.0, 0.0, 1.0);
                stream.Append(o);
                stream.RestartStrip();
            }

            half4 frag(GeomOut input) : SV_Target
            {
                float3 b = input.bary;
                float3 fw = max(fwidth(b), float3(1e-6, 1e-6, 1e-6));
                float3 edge = smoothstep(float3(0.0, 0.0, 0.0), fw * _EdgeWidth, b);
                float edgeFactor = 1.0 - min(edge.x, min(edge.y, edge.z));
                if (edgeFactor < 0.02) discard;
                return half4(_LineColor.rgb, _LineColor.a * edgeFactor);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
