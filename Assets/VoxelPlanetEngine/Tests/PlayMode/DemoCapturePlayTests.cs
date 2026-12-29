using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VoxelPlanetEngine.Examples;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
#endif

namespace VoxelPlanetEngine.Tests
{
    /// <summary>
    /// Renders the demo scene to PNG frames for visual inspection. It is a no-op unless the editor
    /// was started with <c>-voxelcapture [directory]</c>, so the normal PlayMode suite is unaffected.
    /// </summary>
    public sealed class DemoCapturePlayTests
    {
        const string ScenePath = "Assets/VoxelPlanetEngine/Examples/PlanetDemo/PlanetDensityDemo.unity";

        [UnityTest]
        public IEnumerator CapturesTheDemoSceneFrames()
        {
            if (!TryReadCaptureRequest(out string directory))
            {
                yield break;
            }

#if UNITY_EDITOR
            EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            Directory.CreateDirectory(directory);

            yield return DemoFrameCapture.Capture(directory, DemoFrameCapture.DefaultWidth,
                DemoFrameCapture.DefaultHeight);

            string[] frames = Directory.GetFiles(directory, "*.png");
            Assert.Greater(frames.Length, 0, "The capture produced no frames.");
            Debug.Log($"[Capture] {frames.Length} frame(s) in {Path.GetFullPath(directory)}");
#else
            Assert.Ignore("Frame capture needs the editor (scene loading from the project).");
            yield break;
#endif
        }

        static bool TryReadCaptureRequest(out string directory)
        {
            directory = Path.GetFullPath(Path.Combine("Logs", "Captures"));
            string[] arguments = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < arguments.Length; i++)
            {
                if (arguments[i] != "-voxelcapture")
                {
                    continue;
                }
                if (i + 1 < arguments.Length && !arguments[i + 1].StartsWith("-"))
                {
                    directory = Path.GetFullPath(arguments[i + 1]);
                }
                return true;
            }
            return false;
        }
    }
}
