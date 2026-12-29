using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace VoxelPlanetStage17.PhaseE1.Editor
{
    [InitializeOnLoad]
    public static class Stage17PhaseE1Runner
    {
        const string Active="Stage17.PhaseE1.Active",Begun="Stage17.PhaseE1.Begun",
            Started="Stage17.PhaseE1.Started",Tests="Stage17.PhaseE1.Tests",Code="Stage17.PhaseE1.Code";
        static Stage17PhaseE1Runner()
        {
            EditorApplication.update+=Poll;
            EditorApplication.playModeStateChanged+=Changed;
        }
        public static void Run()
        {
            if(!Application.isBatchMode || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("STAGE17_PHASE_E1_RUN")))
                throw new InvalidOperationException("Background run ID required");
            EditorSceneManager.OpenScene("Assets/VoxelPlanetStage17/PhaseE1/Scenes/Stage17PhaseE1Demo.unity");
            SessionState.SetBool(Active,true);SessionState.SetBool(Begun,false);SessionState.SetBool(Tests,false);
            SessionState.SetInt(Code,1);SessionState.SetString(Started,DateTime.UtcNow.Ticks.ToString());
            EditorApplication.delayCall+=()=>EditorApplication.isPlaying=true;
        }
        static void Stop(int code,string reason)
        {
            SessionState.SetInt(Code,code);Debug.Log("Stage17 Phase E.1 result "+code+" "+reason);
            if(EditorApplication.isPlaying){EditorApplication.isPlaying=false;return;}
            SessionState.SetBool(Active,false);EditorApplication.Exit(code);
        }
        static void Changed(PlayModeStateChange s)
        {
            if(SessionState.GetBool(Active,false) && s==PlayModeStateChange.EnteredEditMode && SessionState.GetBool(Begun,false)){
                SessionState.SetBool(Active,false);EditorApplication.Exit(SessionState.GetInt(Code,1));
            }
        }
        static void Poll()
        {
            if(!SessionState.GetBool(Active,false))return;
            if(long.TryParse(SessionState.GetString(Started,""),out long ticks) && DateTime.UtcNow.Ticks-ticks>TimeSpan.FromMinutes(90).Ticks){
                Stop(1,"Timeout");return;
            }
            if(!EditorApplication.isPlaying)return;
            SessionState.SetBool(Begun,true);
            var demo=UnityEngine.Object.FindAnyObjectByType<Stage17PhaseE1Demo>();
            if(!demo)return;
            if(demo.Failed){Stop(1,demo.Error);return;}
            if(demo.Done){Stop(0,"All requested tests passed");return;}
            if(demo.Ready && !SessionState.GetBool(Tests,false)){
                SessionState.SetBool(Tests,true);demo.Begin();
            }
            EditorApplication.QueuePlayerLoopUpdate();
        }
    }
}
