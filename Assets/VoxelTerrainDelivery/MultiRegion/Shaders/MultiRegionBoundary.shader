// Procedural overlay lines for the internal region boundaries (F3 toggle).
// This is a visualization overlay only; it is not terrain geometry and does not
// cover or patch any mesh seam.
Shader "VoxelTerrainDeliveryMultiRegion/BoundaryLines"
{
    Properties
    {
        _LineColor ("Line Color", Color) = (1.0, 0.90, 0.20, 0.92)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "MultiRegionBoundaryLines"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite Off
            ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma exclude_renderers gles gles3

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 _LineColor;

            struct Attributes
            {
                uint vertexId : SV_VertexID;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings vert(Attributes input)
            {
                int vid = int(input.vertexId);
                int lineIndex = vid / 2;
                int end = vid % 2;
                float3 p = float3(0.0, 0.0, 0.0);
                float y0 = 14.0;
                float y1 = 30.0;
                float x0 = -12.0;
                float x1 = 12.0;
                float z0 = -12.0;
                float z1 = 12.0;

                if (lineIndex < 4)
                {
                    // Four vertical internal corner lines at x = +/-4, z = +/-4.
                    float x = (lineIndex == 0 || lineIndex == 1) ? -4.0 : 4.0;
                    float z = (lineIndex == 0 || lineIndex == 2) ? -4.0 : 4.0;
                    p = float3(x, end == 0 ? y0 : y1, z);
                }
                else if (lineIndex < 8)
                {
                    // Horizontal lines along Z at x = +/-4, y = 14 or 30.
                    int q = lineIndex - 4;
                    float x = (q % 2 == 0) ? -4.0 : 4.0;
                    float y = (q < 2) ? y0 : y1;
                    p = float3(x, y, end == 0 ? z0 : z1);
                }
                else
                {
                    // Horizontal lines along X at z = +/-4, y = 14 or 30.
                    int q = lineIndex - 8;
                    float z = (q % 2 == 0) ? -4.0 : 4.0;
                    float y = (q < 2) ? y0 : y1;
                    p = float3(end == 0 ? x0 : x1, y, z);
                }

                Varyings o;
                o.positionCS = TransformWorldToHClip(p);
                return o;
            }

            half4 frag(Varyings input) : SV_Target
            {
                return half4(_LineColor.rgb, _LineColor.a);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
