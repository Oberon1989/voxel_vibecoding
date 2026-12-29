using NUnit.Framework;
using UnityEngine;

namespace VoxelComponentDCProtoStage5_3Exp.Tests
{
    public sealed class CadcProtoSmokeTests
    {
        [Test]
        public void GpuComputeAvailableAndDispatchWorks()
        {
            Assert.IsTrue(SystemInfo.supportsComputeShaders, "Compute shaders unsupported");
            ComputeShader shader = CadcProtoRuntime.LoadShader();
            Assert.IsNotNull(shader, "CadcProto.compute not loaded");
            int kClear = shader.FindKernel("ClearUint");
            int kSmoke = shader.FindKernel("Smoke");
            using (var input = new ComputeBuffer(1, sizeof(uint)))
            using (var output = new ComputeBuffer(1, sizeof(uint)))
            {
                input.SetData(new uint[] { 35u });
                shader.SetBuffer(kClear, "Out", output);
                shader.SetBuffer(kSmoke, "In", input);
                shader.SetBuffer(kSmoke, "Out", output);
                shader.Dispatch(kClear, 1, 1, 1);
                shader.Dispatch(kSmoke, 1, 1, 1);
                var result = new uint[1];
                output.GetData(result);
                Assert.AreEqual(42u, result[0]);
            }
        }
    }
}
