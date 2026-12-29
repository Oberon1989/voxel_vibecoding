using System;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using VoxelV2;

namespace VoxelPlanetEngine.Tests
{
    public sealed class V2CapturePlayTests
    {
        const string ScenePath = "Assets/VoxelV2/VoxelV2Demo.unity";

        [UnityTest]
        public System.Collections.IEnumerator CapturesTheV2SceneFrames()
        {
            if (!TryReadCaptureRequest(out string directory))
                yield break;

#if UNITY_EDITOR
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(
                ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            Directory.CreateDirectory(directory);

            yield return V2FrameCapture.Capture(directory, V2FrameCapture.DefaultWidth,
                V2FrameCapture.DefaultHeight);

            string[] frames = Directory.GetFiles(directory, "*.png");
            Assert.Greater(frames.Length, 0, "The V2 capture produced no frames.");
            Debug.Log($"[V2Capture] {frames.Length} frame(s) in {Path.GetFullPath(directory)}");
#else
            Assert.Ignore("Frame capture needs the editor.");
            yield break;
#endif
        }

        static bool TryReadCaptureRequest(out string directory)
        {
            directory = Path.GetFullPath(Path.Combine("Logs", "Captures"));
            string[] arguments = Environment.GetCommandLineArgs();
            for (int i = 0; i < arguments.Length; i++)
            {
                if (arguments[i] != "-voxelcapture") continue;
                if (i + 1 < arguments.Length && !arguments[i + 1].StartsWith("-"))
                    directory = Path.GetFullPath(arguments[i + 1]);
                return true;
            }
            return false;
        }
    }
}