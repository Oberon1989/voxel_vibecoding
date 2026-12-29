using UnityEngine;
using UnityEngine.Rendering;

namespace VoxelPlanetEngine.GPU
{
    /// <summary>
    /// Detected hardware capabilities and the feature set the engine may use.
    /// Every subsystem asks this struct instead of calling SystemInfo directly, so a
    /// fallback path can be selected once, at initialisation, and stays consistent.
    /// </summary>
    public readonly struct GPUCapabilities
    {
        public readonly bool SupportsCompute;
        public readonly bool SupportsAsyncReadback;
        public readonly bool SupportsIndirectArguments;
        public readonly bool SupportsStructuredBuffersInVertex;
        public readonly int ShaderLevel;
        public readonly int MaxWorkGroupSize;
        public readonly int MaxComputeBufferInputs;
        public readonly int GraphicsMemoryMB;
        public readonly string DeviceName;
        public readonly string GraphicsApi;
        /// <summary>Why compute is unavailable; empty when <see cref="SupportsCompute"/> is true.</summary>
        public readonly string UnsupportedReason;

        GPUCapabilities(bool compute, bool readback, bool indirect, bool structuredVertex, int shaderLevel,
            int maxWorkGroup, int maxInputs, int memoryMB, string device, string api, string reason)
        {
            SupportsCompute = compute;
            SupportsAsyncReadback = readback;
            SupportsIndirectArguments = indirect;
            SupportsStructuredBuffersInVertex = structuredVertex;
            ShaderLevel = shaderLevel;
            MaxWorkGroupSize = maxWorkGroup;
            MaxComputeBufferInputs = maxInputs;
            GraphicsMemoryMB = memoryMB;
            DeviceName = device;
            GraphicsApi = api;
            UnsupportedReason = reason;
        }

        public bool IsUsable => SupportsCompute;

        public static GPUCapabilities Detect()
        {
            bool compute = SystemInfo.supportsComputeShaders;
            bool readback = SystemInfo.supportsAsyncGPUReadback;
            int shaderLevel = SystemInfo.graphicsShaderLevel;
            int maxWorkGroup = SystemInfo.maxComputeWorkGroupSize;
            int maxInputs = SystemInfo.maxComputeBufferInputsCompute;
            int memoryMB = SystemInfo.graphicsMemorySize;
            string device = SystemInfo.graphicsDeviceName;
            string api = SystemInfo.graphicsDeviceType.ToString();

            string reason = string.Empty;
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                compute = false;
                reason = "No rendering device (GraphicsDeviceType.Null).";
            }
            else if (!compute)
            {
                reason = $"Compute shaders are not supported by {device} ({api}).";
            }
            else if (shaderLevel < 45)
            {
                compute = false;
                reason = $"Shader level {shaderLevel} is below 4.5; structured buffers are unavailable.";
            }
            else if (maxWorkGroup < 256)
            {
                compute = false;
                reason = $"Max compute work group size is {maxWorkGroup} (< 256), unsupported.";
            }
            else if (maxInputs < 8)
            {
                // The density and Dual Contouring passes bind 6-10 buffers per kernel.
                compute = false;
                reason = $"Only {maxInputs} compute buffers can be bound per kernel (>= 8 required).";
            }

            bool indirect = compute && SystemInfo.supportsInstancing;
            bool structuredVertex = compute && shaderLevel >= 45;

            return new GPUCapabilities(compute, readback, indirect, structuredVertex, shaderLevel, maxWorkGroup,
                maxInputs, memoryMB, device, api, reason);
        }

        /// <summary>
        /// Central GPU memory budget. The engine never allocates more than this; the
        /// pool rejects allocations that would exceed it instead of letting the driver
        /// silently evict resources.
        /// </summary>
        public long SuggestedBudgetBytes(float fractionOfVram)
        {
            long fromVram = (long)Mathf.Max(GraphicsMemoryMB, 256) * 1024L * 1024L;
            long budget = (long)(fromVram * Mathf.Clamp01(fractionOfVram));
            const long minBudget = 64L * 1024L * 1024L;
            return budget < minBudget ? minBudget : budget;
        }

        public override string ToString() =>
            $"{DeviceName} [{GraphicsApi}] shader={ShaderLevel} vram={GraphicsMemoryMB}MB " +
            $"wg={MaxWorkGroupSize} inputs={MaxComputeBufferInputs} compute={SupportsCompute} " +
            $"asyncReadback={SupportsAsyncReadback}" +
            (string.IsNullOrEmpty(UnsupportedReason) ? string.Empty : $" reason='{UnsupportedReason}'");
    }
}
