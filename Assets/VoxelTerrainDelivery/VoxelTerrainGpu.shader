// Render shader for GPU-generated adaptive surface-nets terrain.
// Geometry comes entirely from compute-written vertex/index StructuredBuffers.
Shader "VoxelTerrainDelivery/TerrainGpu"
{
    Properties
    {
        _SunDirection ("Sun Direction", Vector) = (0.35, 0.85, -0.4, 0)
        _SunColor ("Sun Color", Vector) = (1.0, 0.96, 0.88, 1)
        _Ambient ("Ambient", Vector) = (0.20, 0.24, 0.30, 1)
        _LodTint ("LOD diagnostic tint", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "TerrainForward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma exclude_renderers gles gles3

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            StructuredBuffer<float4> _VertexPositions;
            StructuredBuffer<float4> _VertexNormals;
            StructuredBuffer<uint> _Indices;

            float4 _SunDirection;
            float4 _SunColor;
            float4 _Ambient;
            float _LodTint;

            struct Attributes
            {
                uint vertexId : SV_VertexID;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            Varyings vert(Attributes input)
            {
                uint index = _Indices[input.vertexId];
                float3 positionWS = _VertexPositions[index].xyz;
                float3 normalWS = _VertexNormals[index].xyz;

                Varyings o;
                o.positionCS = TransformWorldToHClip(positionWS);
                o.positionWS = positionWS;
                o.normalWS = normalWS;
                return o;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 N = normalize(input.normalWS);
                float3 L = normalize(_SunDirection.xyz);
                float3 V = normalize(_WorldSpaceCameraPos - input.positionWS);

                // Rock / earth with mossy grass on upward-facing surfaces.
                float up = saturate(N.y * 0.5 + 0.5);
                float3 rock = lerp(float3(0.22, 0.20, 0.18), float3(0.52, 0.47, 0.40), up);
                float grassMask = smoothstep(0.58, 0.84, N.y);
                float3 albedo = lerp(rock, float3(0.23, 0.40, 0.16), grassMask * 0.72);

                // Optional diagnostic tint: fine LOD on x < 0 (cool), coarse
                // LOD on x >= 0 (warm). It does not alter geometry.
                float coarseSide = step(0.0, input.positionWS.x);
                float3 lodTint = lerp(float3(0.78, 0.93, 1.12), float3(1.14, 0.96, 0.80), coarseSide);
                albedo *= lerp(float3(1.0, 1.0, 1.0), lodTint, saturate(_LodTint));

                // Darken cave interiors and tunnel ceilings.
                float depthBelowSurface = 25.0 - length(input.positionWS);
                float caveMask = smoothstep(0.35, 1.8, depthBelowSurface);
                albedo *= lerp(1.0, 0.34, caveMask);

                float ndl = saturate(dot(N, L));
                float3 ambient = _Ambient.rgb * (0.45 + 0.55 * up);
                float3 color = albedo * (ambient + _SunColor.rgb * (0.12 + 0.88 * ndl));

                // Slight warm bounce and cool fill so enclosed cave walls stay readable.
                float bounce = saturate(dot(N, normalize(float3(0.0, -1.0, 0.3))) * 0.5 + 0.5);
                color += albedo * float3(1.0, 0.72, 0.45) * bounce * 0.10 * caveMask;
                color += albedo * float3(0.90, 0.95, 1.0) * caveMask * 0.55;

                float rim = pow(1.0 - saturate(dot(N, V)), 4.0);
                color += rim * float3(0.05, 0.07, 0.10);

                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
