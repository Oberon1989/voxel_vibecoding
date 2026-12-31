using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VoxelPlanetStage17.Stage19;

namespace VoxelPlanetStage17.PhaseE3.Editor
{
    [InitializeOnLoad]
    public static class Stage19Runner
    {
        const string Active = "Stage19.Active", Begun = "Stage19.Begun", Started = "Stage19.Started", Code = "Stage19.Code";
        static Stage19Runner()
        {
            EditorApplication.update += Poll;
            EditorApplication.playModeStateChanged += Changed;
        }
        public static void Run()
        {
            if (!Application.isBatchMode || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("STAGE19_RUN")))
                throw new InvalidOperationException("Background run ID required");
            EditorSceneManager.OpenScene("Assets/VoxelPlanetStage17/PhaseE3/Stage19/Scenes/Stage19PlanetaryGameplay.unity");
            var go = GameObject.Find("Stage19Gameplay");
            if (go == null) go = new GameObject("Stage19Gameplay");
            if (go.GetComponent<Stage19Gameplay>() == null) go.AddComponent<Stage19Gameplay>();
            SessionState.SetBool(Active, true); SessionState.SetBool(Begun, false);
            SessionState.SetInt(Code, 1); SessionState.SetString(Started, DateTime.UtcNow.Ticks.ToString());
            EditorApplication.delayCall += () => EditorApplication.isPlaying = true;
        }
        static void Stop(int code, string reason)
        {
            SessionState.SetInt(Code, code); Debug.Log("Stage19 result " + code + " " + reason);
            if (EditorApplication.isPlaying) { EditorApplication.isPlaying = false; return; }
            SessionState.SetBool(Active, false); EditorApplication.Exit(code);
        }
        static void Changed(PlayModeStateChange s)
        {
            if (SessionState.GetBool(Active, false) && s == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(Begun, false))
            {
                SessionState.SetBool(Active, false); EditorApplication.Exit(SessionState.GetInt(Code, 1));
            }
        }
        static void Poll()
        {
            if (!SessionState.GetBool(Active, false)) return;
            if (long.TryParse(SessionState.GetString(Started, ""), out long ticks) && DateTime.UtcNow.Ticks - ticks > TimeSpan.FromMinutes(45).Ticks)
            { Stop(1, "Timeout"); return; }
            if (!EditorApplication.isPlaying) return;
            SessionState.SetBool(Begun, true);
            var game = UnityEngine.Object.FindAnyObjectByType<Stage19Gameplay>();
            if (!game) return;
            if (game.Failed) { Stop(1, game.Error); return; }
            if (game.Done) { Stop(0, "Stage19 tests complete"); return; }
            if (game.Ready && !SessionState.GetBool(Begun + ".Tests", false))
            {
                SessionState.SetBool(Begun + ".Tests", true); game.Begin();
            }
            EditorApplication.QueuePlayerLoopUpdate();
        }
    }
}
