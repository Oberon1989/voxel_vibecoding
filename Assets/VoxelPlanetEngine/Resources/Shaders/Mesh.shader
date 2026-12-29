// GPU-driven mesh shader for the Dual Contouring output (Universal Render Pipeline).
//
// The mesh lives entirely in GraphicsBuffers: positions, normals and a triangle index
// buffer produced by DualContouring.compute. The vertex stage fetches its own index from
// SV_VertexID, so the indirect draw only needs a vertex count (== index count) and no
// vertex/index resource has to be bound to the Mesh.
Shader "VoxelPlanet/Mesh"
{
    Properties
    {
        _SunDirection ("Sun Direction (world)", Vector) = (-0.35, 0.72, 0.6, 0)
        _SunColor ("Sun Color", Vector) = (1.05, 1.0, 0.92, 1)
        _AmbientTop ("Ambient Top", Vector) = (0.30, 0.38, 0.50, 1)
        _AmbientBottom ("Ambient Bottom", Vector) = (0.09, 0.10, 0.12, 1)
        _GrassColor ("Lowland", Vector) = (0.22, 0.28, 0.17, 1)
        _RockColor ("Rock", Vector) = (0.34, 0.32, 0.30, 1)
        _SnowColor ("Snow", Vector) = (0.84, 0.87, 0.92, 1)
        _SnowLine ("Snow Line (m above sea)", Float) = 1400
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "VoxelPlanetMeshForward"
            Tags { "LightMode" = "UniversalForward" }

            // Quad winding of the DC output is not validated yet (Stage 4 fixes the quad
            // orientation together with the LOD seams), so both faces are drawn. Lighting
            // uses the stored vertex normals, so the surface still shades correctly.
            Cull Off
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma exclude_renderers gles gles3

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            StructuredBuffer<float4> _VertexPositions; // xyz: world position
            StructuredBuffer<float4> _VertexNormals;   // xyz: outward normal
            StructuredBuffer<uint>   _MeshIndices;

            float4 _SunDirection;
            float4 _SunColor;
            float4 _AmbientTop;
            float4 _AmbientBottom;
            float4 _GrassColor;
            float4 _RockColor;
            float4 _SnowColor;
            float4 _PlanetCenterRadius; // xyz: planet centre (planet space), w: reference radius
            float4 _PlanetOffset;       // xyz: world position of the planet root (floating origin)
            float  _SnowLine;

            struct Attributes
            {
                uint vertexId : SV_VertexID;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
            };

            Varyings vert(Attributes input)
            {
                uint index = _MeshIndices[input.vertexId];
                // Vertices are planet-local: the floating origin moves the planet root, not the
                // vertices, so the draw has to apply that offset here.
                float3 positionWS = _VertexPositions[index].xyz + _PlanetOffset.xyz;
                float3 normalWS = _VertexNormals[index].xyz;

                Varyings output;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.positionWS = positionWS;
                output.normalWS = normalWS;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 N = normalize(input.normalWS);
                float3 L = normalize(_SunDirection.xyz);
                float3 V = normalize(_WorldSpaceCameraPos - input.positionWS);

                float slope = saturate(1.0 - N.y);
                float3 albedo = lerp(_GrassColor.rgb, _RockColor.rgb, smoothstep(0.18, 0.55, slope));

                float3 localPosition = input.positionWS - _PlanetOffset.xyz;
                float altitude = saturate((length(localPosition - _PlanetCenterRadius.xyz) -
                                          _PlanetCenterRadius.w) / max(_SnowLine, 1.0));
                albedo = lerp(albedo, _SnowColor.rgb, smoothstep(0.55, 1.0, altitude));

                float ndl = saturate(dot(N, L));
                float3 ambient = lerp(_AmbientBottom.rgb, _AmbientTop.rgb, saturate(N.y * 0.5 + 0.5));
                float3 color = albedo * (ambient + _SunColor.rgb * ndl);

                float wrap = saturate(dot(N, L) * 0.5 + 0.5);
                color += albedo * _SunColor.rgb * wrap * 0.10;

                float fresnel = pow(1.0 - saturate(dot(N, V)), 4.0);
                color += fresnel * 0.05 * _AmbientTop.rgb;

                return half4(color, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vertDepth
            #pragma fragment fragDepth
            #pragma exclude_renderers gles gles3

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            StructuredBuffer<float4> _VertexPositions;
            StructuredBuffer<uint>   _MeshIndices;
            float4 _PlanetOffset;

            struct Attributes
            {
                uint vertexId : SV_VertexID;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings vertDepth(Attributes input)
            {
                uint index = _MeshIndices[input.vertexId];
                Varyings output;
                output.positionCS = TransformWorldToHClip(_VertexPositions[index].xyz + _PlanetOffset.xyz);
                return output;
            }

            half4 fragDepth(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }

    Fallback Off
}
