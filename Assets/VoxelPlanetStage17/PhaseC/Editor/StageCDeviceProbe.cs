#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace VoxelPlanetStage17.PhaseC
{
    public static class StageCDeviceProbe
    {
        [Serializable]
        public sealed class Result
        {
            public bool passed;
            public bool computeSupported;
            public string device, api, driver, error;
            public int checkedValues;
        }

        // Run only in the isolated batch project. The caller supplies the evidence path.
        public static void Run()
        {
            var result = new Result {
                computeSupported = SystemInfo.supportsComputeShaders,
                device = SystemInfo.graphicsDeviceName,
                api = SystemInfo.graphicsDeviceType.ToString(),
                driver = SystemInfo.graphicsDeviceVersion
            };
            try
            {
                if (!result.computeSupported) throw new InvalidOperationException("Compute shaders unavailable");
                var shader = AssetDatabase.LoadAssetAtPath<ComputeShader>(
                    "Assets/VoxelPlanetStage17/PhaseC/Resources/StageCDeviceProbe.compute");
                if (shader == null) throw new InvalidOperationException("Probe shader unavailable");
                using (var buffer = new ComputeBuffer(32, 4))
                {
                    int kernel = shader.FindKernel("Probe");
                    shader.SetBuffer(kernel, "_Result", buffer);
                    shader.Dispatch(kernel, 1, 1, 1);
                    var values = new uint[32];
                    buffer.GetData(values);
                    for (uint i = 0; i < values.Length; i++)
                    {
                        if (values[i] != ((i * 1664525u + 1013904223u) ^ 0x17c0u))
                            throw new InvalidOperationException("GPU value mismatch at " + i);
                        result.checkedValues++;
                    }
                }
                result.passed = true;
            }
            catch (Exception e) { result.error = e.ToString(); }
            string path = Environment.GetEnvironmentVariable("STAGE17_PHASEC_PROBE_RESULT");
            if (!string.IsNullOrEmpty(path)) File.WriteAllText(path, JsonUtility.ToJson(result, true));
            Debug.Log("STAGE17_PHASEC_DEVICE_PROBE " + JsonUtility.ToJson(result));
            EditorApplication.Exit(result.passed ? 0 : 2);
        }
    }
}
#endif
