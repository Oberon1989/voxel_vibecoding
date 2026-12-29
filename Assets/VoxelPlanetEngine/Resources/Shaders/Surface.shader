// GPU-driven surface shader for procedural indirect draws (Universal Render Pipeline).
//
// Geometry comes from a StructuredBuffer of compacted voxel instances; the vertex stage
// expands one box per instance from SV_VertexID/SV_InstanceID, so no vertex/index buffers
// are needed. Lighting is analytic (two fixed terms plus a fresnel rim) driven by globals
// set from C#: this keeps the look identical in URP, in the depth pass and in any future
// pipeline, and needs no per-chunk UVs or textures.
Shader "VoxelPlanet/Surface"
{
    Properties
    {
        _SunDirection ("Sun Direction (world)", Vector) = (-0.35, 0.72, 0.6, 0)
        _SunColor ("Sun Color", Vector) = (1.05, 1.0, 0.92, 1)
        _AmbientTop ("Ambient Top", Vector) = (0.30, 0.38, 0.50, 1)
        _AmbientBottom ("Ambient Bottom", Vector) = (0.09, 0.10, 0.12, 1)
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
            Name "VoxelPlanetForward"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma exclude_renderers gles gles3

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct VoxelInstance
            {
                float4 positionScale; // xyz: box centre (world m), w: box size (m)
                float4 color;         // rgb: albedo
            };

            StructuredBuffer<VoxelInstance> _VoxelInstances;

            float4 _SunDirection;
            float4 _SunColor;
            float4 _AmbientTop;
            float4 _AmbientBottom;

            struct Attributes
            {
                uint vertexId   : SV_VertexID;
                uint instanceId : SV_InstanceID;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float4 color      : TEXCOORD2;
            };

            // Box expansion without vertex/index tables: vertexId 0..35 maps to
            // 6 faces x 2 triangles x 3 corners. Basis (n, t, b = cross(n, t)) gives
            // counter-clockwise winding as seen from +n.
            Varyings vert(Attributes input)
            {
                VoxelInstance inst = _VoxelInstances[input.instanceId];

                uint face = input.vertexId / 6u;
                uint k = input.vertexId % 6u;
                uint tri = k / 3u;
                uint c = k % 3u;
                uint quadIndex = (tri == 0u) ? c : ((c == 0u) ? 0u : ((c == 1u) ? 2u : 3u));

                float u = (float)(quadIndex & 1u) - 0.5;
                float w = (float)((quadIndex >> 1u) & 1u) - 0.5;

                uint axis = face / 2u;
                float sign = ((face % 2u) == 0u) ? 1.0 : -1.0;

                float3 n = (axis == 0u) ? float3(sign, 0.0, 0.0)
                         : ((axis == 1u) ? float3(0.0, sign, 0.0) : float3(0.0, 0.0, sign));
                float3 t = (axis == 0u) ? float3(0.0, 1.0, 0.0)
                         : ((axis == 1u) ? float3(0.0, 0.0, 1.0) : float3(1.0, 0.0, 0.0));
                float3 b = cross(n, t);

                float3 corner = n * 0.5 + t * u + b * w;
                float3 positionWS = inst.positionScale.xyz + corner * inst.positionScale.w;

                Varyings output;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.positionWS = positionWS;
                output.normalWS = n;
                output.color = inst.color;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 N = normalize(input.normalWS);
                float3 L = normalize(_SunDirection.xyz);
                float3 V = normalize(_WorldSpaceCameraPos - input.positionWS);

                float ndl = saturate(dot(N, L));
                float3 ambient = lerp(_AmbientBottom.rgb, _AmbientTop.rgb, saturate(N.y * 0.5 + 0.5));

                float3 albedo = input.color.rgb;
                float3 color = albedo * (ambient + _SunColor.rgb * ndl);

                // Cheap sky-facing wrap term so cliffs do not go flat black.
                float wrap = saturate(dot(N, L) * 0.5 + 0.5);
                color += albedo * _SunColor.rgb * wrap * 0.12;

                float fresnel = pow(1.0 - saturate(dot(N, V)), 4.0);
                color += fresnel * 0.06 * _AmbientTop.rgb;

                return half4(color, 1.0);
            }
            ENDHLSL
        }

        // Depth-only pass so the geometry is present in _CameraDepthTexture / depth prepass.
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vertDepth
            #pragma fragment fragDepth
            #pragma exclude_renderers gles gles3

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct VoxelInstance
            {
                float4 positionScale;
                float4 color;
            };

            StructuredBuffer<VoxelInstance> _VoxelInstances;

            struct Attributes
            {
                uint vertexId   : SV_VertexID;
                uint instanceId : SV_InstanceID;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings vertDepth(Attributes input)
            {
                VoxelInstance inst = _VoxelInstances[input.instanceId];

                uint face = input.vertexId / 6u;
                uint k = input.vertexId % 6u;
                uint tri = k / 3u;
                uint c = k % 3u;
                uint quadIndex = (tri == 0u) ? c : ((c == 0u) ? 0u : ((c == 1u) ? 2u : 3u));

                float u = (float)(quadIndex & 1u) - 0.5;
                float w = (float)((quadIndex >> 1u) & 1u) - 0.5;

                uint axis = face / 2u;
                float sign = ((face % 2u) == 0u) ? 1.0 : -1.0;

                float3 n = (axis == 0u) ? float3(sign, 0.0, 0.0)
                         : ((axis == 1u) ? float3(0.0, sign, 0.0) : float3(0.0, 0.0, sign));
                float3 t = (axis == 0u) ? float3(0.0, 1.0, 0.0)
                         : ((axis == 1u) ? float3(0.0, 0.0, 1.0) : float3(1.0, 0.0, 0.0));
                float3 b = cross(n, t);

                float3 positionWS = inst.positionScale.xyz + (n * 0.5 + t * u + b * w) * inst.positionScale.w;

                Varyings output;
                output.positionCS = TransformWorldToHClip(positionWS);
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
