using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VoxelPlanetStage17.Stage18;

namespace VoxelPlanetStage17.PhaseE3.Editor
{
    [InitializeOnLoad]
    public static class Stage18Runner
    {
        const string Active="Stage18.Active",Begun="Stage18.Begun",
            Started="Stage18.Started",Tests="Stage18.Tests",Code="Stage18.Code";
        static Stage18Runner()
        {
            EditorApplication.update+=Poll;
            EditorApplication.playModeStateChanged+=Changed;
        }
        public static void Run()
        {
            if(!Application.isBatchMode || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("STAGE18_RUN")))
                throw new InvalidOperationException("Background run ID required");
            EditorSceneManager.OpenScene("Assets/VoxelPlanetStage17/PhaseE3/Scenes/Stage17PhaseE3Demo.unity");
            var go=GameObject.Find("Stage18Demo");
            if(go==null)go=new GameObject("Stage18Demo");
            if(go.GetComponent<Stage18Demo>()==null)go.AddComponent<Stage18Demo>();
            SessionState.SetBool(Active,true);SessionState.SetBool(Begun,false);SessionState.SetBool(Tests,false);
            SessionState.SetInt(Code,1);SessionState.SetString(Started,DateTime.UtcNow.Ticks.ToString());
            EditorApplication.delayCall+=()=>EditorApplication.isPlaying=true;
        }
        static void Stop(int code,string reason)
        {
            SessionState.SetInt(Code,code);Debug.Log("Stage18 result "+code+" "+reason);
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
            var demo=UnityEngine.Object.FindAnyObjectByType<Stage18Demo>();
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
