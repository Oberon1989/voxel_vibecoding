// Runtime shaded/normals/LOD-colors shader for the playable demo.
// Geometry comes from the existing GPU compute-written vertex/index buffers.
Shader "VoxelTerrainDeliveryPlayable/TerrainShaded"
{
    Properties
    {
        _SunDirection ("Sun Direction", Vector) = (0.35, 0.85, -0.4, 0)
        _SunColor ("Sun Color", Vector) = (1.0, 0.96, 0.88, 1)
        _Ambient ("Ambient", Vector) = (0.24, 0.28, 0.34, 1)
        _RenderMode ("Render Mode (0 shaded, 3 normals, 4 LOD)", Float) = 0
        _FlashlightOn ("Flashlight On", Float) = 1
        _FlashlightPosition ("Flashlight Position", Vector) = (0, 0, 0, 1)
        _FlashlightDirection ("Flashlight Direction", Vector) = (0, 0, 1, 0)
        _FlashlightColor ("Flashlight Color", Vector) = (1.0, 0.93, 0.78, 1)
        _FlashlightRange ("Flashlight Range", Float) = 16
        _FlashlightConeInner ("Flashlight Cone Inner", Float) = 0.92
        _FlashlightConeOuter ("Flashlight Cone Outer", Float) = 0.78
        _FlashlightIntensity ("Flashlight Intensity", Float) = 4.0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "PlayableTerrainForward"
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
            float _RenderMode;
            float _FlashlightOn;
            float4 _FlashlightPosition;
            float4 _FlashlightDirection;
            float4 _FlashlightColor;
            float _FlashlightRange;
            float _FlashlightConeInner;
            float _FlashlightConeOuter;
            float _FlashlightIntensity;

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

                // 3) Normals: show the actual generated vertex normals.
                if (_RenderMode > 2.5 && _RenderMode < 3.5)
                {
                    return half4(N * 0.5 + 0.5, 1.0);
                }

                float3 L = normalize(_SunDirection.xyz);

                // 4) LOD Colors: distinguish fine (x < 0) and coarse (x >= 0)
                // without changing density, topology, or mesh generation.
                if (_RenderMode > 3.5)
                {
                    float coarseSide = step(0.0, input.positionWS.x);
                    float3 fineColor = float3(0.20, 0.52, 0.98);
                    float3 coarseColor = float3(1.00, 0.50, 0.12);
                    float3 lodColor = lerp(fineColor, coarseColor, coarseSide);
                    float shade = 0.55 + 0.45 * saturate(dot(N, L));
                    return half4(lodColor * shade, 1.0);
                }

                // 0) Shaded (also used underneath Shaded+Wireframe).
                float3 V = normalize(_WorldSpaceCameraPos - input.positionWS);
                float up = saturate(N.y * 0.5 + 0.5);
                float3 rock = lerp(float3(0.22, 0.20, 0.18), float3(0.52, 0.47, 0.40), up);
                float grassMask = smoothstep(0.58, 0.84, N.y);
                float3 albedo = lerp(rock, float3(0.23, 0.40, 0.16), grassMask * 0.72);

                // Demo-only brighter cave presentation so interior walls stay readable.
                float depthBelowSurface = 25.0 - length(input.positionWS);
                float caveMask = smoothstep(0.35, 1.8, depthBelowSurface);
                albedo *= lerp(1.0, 0.46, caveMask);

                float ndl = saturate(dot(N, L));
                float3 ambient = _Ambient.rgb * (0.55 + 0.60 * up);
                float3 color = albedo * (ambient + _SunColor.rgb * (0.12 + 0.88 * ndl));

                // Soft warm bounce and cool cave fill.
                float bounce = saturate(dot(N, normalize(float3(0.0, -1.0, 0.3))) * 0.5 + 0.5);
                color += albedo * float3(1.0, 0.72, 0.45) * bounce * 0.12 * caveMask;
                color += albedo * float3(0.90, 0.95, 1.0) * caveMask * 0.75;

                // Camera-attached flashlight (spot light evaluated in world space).
                if (_FlashlightOn > 0.5)
                {
                    float3 toFrag = input.positionWS - _FlashlightPosition.xyz;
                    float dist = length(toFrag);
                    float3 Ldir = toFrag / max(dist, 1e-4);
                    float cosAngle = dot(Ldir, normalize(_FlashlightDirection.xyz));
                    float spot = smoothstep(_FlashlightConeOuter, _FlashlightConeInner, cosAngle);
                    float atten = saturate(1.0 - dist / max(_FlashlightRange, 0.01));
                    atten *= atten;
                    float flashNdl = saturate(dot(N, -Ldir));
                    color += albedo * _FlashlightColor.rgb * spot * atten * flashNdl * _FlashlightIntensity;
                }

                float rim = pow(1.0 - saturate(dot(N, V)), 4.0);
                color += rim * float3(0.05, 0.07, 0.10);
                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
