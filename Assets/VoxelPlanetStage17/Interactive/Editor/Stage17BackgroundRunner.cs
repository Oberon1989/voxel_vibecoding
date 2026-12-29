using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace VoxelPlanetStage17.Interactive.Editor
{
    // The session state survives the edit/play domain reload. No desktop UI is used.
    [InitializeOnLoad]
    public static class Stage17BackgroundRunner
    {
        const string Active="Stage17.Background.Active", Code="Stage17.Background.Code";
        const string Started="Stage17.Background.Started", Begun="Stage17.Background.Begun";
        static Stage17BackgroundRunner()
        {
            EditorApplication.update+=Poll;
            EditorApplication.playModeStateChanged+=Changed;
        }
        public static void Run()
        {
            if(!Application.isBatchMode)throw new InvalidOperationException("Batch mode required");
            if(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("STAGE17_INTERACTIVE_RUN")))
                throw new InvalidOperationException("Missing run identifier");
            EditorSceneManager.OpenScene("Assets/VoxelPlanetStage17/Scenes/VoxelPlanetStage17Demo.unity");
            SessionState.SetBool(Active,true);SessionState.SetBool(Begun,false);
            SessionState.SetInt(Code,1);SessionState.SetString(Started,DateTime.UtcNow.Ticks.ToString());
            Debug.Log("Stage17 background runner opening scene and entering Play Mode");
            EditorApplication.delayCall+=()=>EditorApplication.isPlaying=true;
        }
        static void Changed(PlayModeStateChange state)
        {
            if(!SessionState.GetBool(Active,false))return;
            if(state==PlayModeStateChange.EnteredEditMode && SessionState.GetBool(Begun,false)){
                int code=SessionState.GetInt(Code,1);SessionState.SetBool(Active,false);
                Debug.Log("Stage17 background runner exiting code="+code);
                EditorApplication.Exit(code);
            }
        }
        static void Stop(int code,string reason)
        {
            SessionState.SetInt(Code,code);Debug.Log("Stage17 background result: "+reason);
            if(EditorApplication.isPlaying){EditorApplication.isPlaying=false;return;}
            SessionState.SetBool(Active,false);EditorApplication.Exit(code);
        }
        static void Poll()
        {
            if(!SessionState.GetBool(Active,false))return;
            if(long.TryParse(SessionState.GetString(Started,""),out long ticks) &&
                DateTime.UtcNow.Ticks-ticks>TimeSpan.FromMinutes(90).Ticks){
                Stop(1,"Timeout");return;
            }
            if(!EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode==false)return;
            SessionState.SetBool(Begun,true);
            var demo=UnityEngine.Object.FindFirstObjectByType<Stage17InteractiveDemo>();
            if(!demo)return;
            if(demo.BackgroundFailed){Stop(1,demo.BackgroundError);return;}
            if(demo.BackgroundDone){Stop(0,"All camera tests passed");return;}
            if(demo.BackgroundReady && !SessionState.GetBool("Stage17.Background.TestsStarted",false)){
                SessionState.SetBool("Stage17.Background.TestsStarted",true);
                demo.BeginBackgroundTests();
            }
            EditorApplication.QueuePlayerLoopUpdate();
        }
    }
}
