// Runtime shaded/normals/LOD-colors shader for the multi-region demo.
// Geometry comes from the GPU compute-written vertex/index buffers.
Shader "VoxelTerrainDeliveryMultiRegion/TerrainShaded"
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
        _FlashlightRange ("Flashlight Range", Float) = 18
        _FlashlightConeInner ("Flashlight Cone Inner", Float) = 0.92
        _FlashlightConeOuter ("Flashlight Cone Outer", Float) = 0.78
        _FlashlightIntensity ("Flashlight Intensity", Float) = 3.5
        _Scenario ("Scenario Id", Float) = 8
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "MultiRegionTerrainForward"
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
            StructuredBuffer<float4> _CornerNormals;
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
            float _Scenario;

            float Hash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float ValueNoise(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float n000 = Hash31(i + float3(0, 0, 0));
                float n100 = Hash31(i + float3(1, 0, 0));
                float n010 = Hash31(i + float3(0, 1, 0));
                float n110 = Hash31(i + float3(1, 1, 0));
                float n001 = Hash31(i + float3(0, 0, 1));
                float n101 = Hash31(i + float3(1, 0, 1));
                float n011 = Hash31(i + float3(0, 1, 1));
                float n111 = Hash31(i + float3(1, 1, 1));
                float x00 = lerp(n000, n100, f.x);
                float x10 = lerp(n010, n110, f.x);
                float x01 = lerp(n001, n101, f.x);
                float x11 = lerp(n011, n111, f.x);
                return lerp(lerp(x00, x10, f.y), lerp(x01, x11, f.y), f.z);
            }

            // Mask for the carved cave/tunnel interior only. The old radial proxy
            // (25 - length(p)) darkened every noise valley below the mean radius,
            // which produced dark patches unrelated to the actual cave geometry.
            float ComputeCaveMask(float3 p)
            {
                int scenario = (int)round(_Scenario);
                if (scenario != 3 && scenario != 4 && scenario != 8) return 0.0;
                float dy = p.y - ((scenario == 4) ? 24.0 : 23.0);
                float dz = p.z - ((scenario == 4) ? 1.5 : -1.5);
                float baseRadius = (scenario == 4) ? 1.1 : 1.0;
                float radius = baseRadius + 0.08 * (ValueNoise(p * 0.8 + float3(7.3, 7.3, 7.3)) - 0.5);
                float dist = sqrt(dy * dy + dz * dz);
                return 1.0 - smoothstep(radius - 0.10, radius + 0.45, dist);
            }

            struct Attributes
            {
                uint vertexId : SV_VertexID;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float lodLevel : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                uint index = _Indices[input.vertexId];
                float4 p = _VertexPositions[index];
                float4 n = _VertexNormals[index];
                float4 cn = _CornerNormals[input.vertexId];
                Varyings o;
                o.positionCS = TransformWorldToHClip(p.xyz);
                o.positionWS = p.xyz;
                o.normalWS = cn.xyz;
                o.lodLevel = n.w;
                return o;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 N = normalize(input.normalWS);

                // 3) Normals: actual generated vertex normals.
                if (_RenderMode > 2.5 && _RenderMode < 3.5)
                {
                    return half4(N * 0.5 + 0.5, 1.0);
                }

                float3 L = normalize(_SunDirection.xyz);

                // 4) Distinct LOD colors: fine blue, medium green, coarse orange.
                if (_RenderMode > 3.5)
                {
                    float lod = input.lodLevel;
                    float3 fineColor = float3(0.18, 0.50, 1.00);
                    float3 mediumColor = float3(0.20, 0.86, 0.34);
                    float3 coarseColor = float3(1.00, 0.44, 0.10);
                    float3 lodColor = fineColor;
                    if (lod > 0.5 && lod < 1.5) lodColor = mediumColor;
                    else if (lod > 1.5) lodColor = coarseColor;
                    float shade = 0.55 + 0.45 * saturate(dot(N, L));
                    return half4(lodColor * shade, 1.0);
                }

                // 0) Shaded.
                float3 V = normalize(_WorldSpaceCameraPos - input.positionWS);
                float up = saturate(N.y * 0.5 + 0.5);
                float3 rock = lerp(float3(0.22, 0.20, 0.18), float3(0.52, 0.47, 0.40), up);
                float grassMask = smoothstep(0.58, 0.84, N.y);
                float3 albedo = lerp(rock, float3(0.23, 0.40, 0.16), grassMask * 0.72);

                float caveMask = ComputeCaveMask(input.positionWS);
                albedo *= lerp(1.0, 0.50, caveMask);

                float ndl = saturate(dot(N, L));
                float3 ambient = _Ambient.rgb * (0.55 + 0.60 * up);
                float3 color = albedo * (ambient + _SunColor.rgb * (0.12 + 0.88 * ndl));

                float bounce = saturate(dot(N, normalize(float3(0.0, -1.0, 0.3))) * 0.5 + 0.5);
                color += albedo * float3(1.0, 0.72, 0.45) * bounce * 0.12 * caveMask;
                color += albedo * float3(0.90, 0.95, 1.0) * caveMask * 0.75;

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
