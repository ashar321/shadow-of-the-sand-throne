using UnityEngine;
public static class Bootstrap {
 [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
 static void Init(){
   Screen.orientation=ScreenOrientation.LandscapeLeft;
   Screen.autorotateToPortrait=false; Screen.autorotateToPortraitUpsideDown=false;
   Screen.autorotateToLandscapeLeft=true; Screen.autorotateToLandscapeRight=true;
   Application.targetFrameRate=60;
   var go=new GameObject("Game"); Object.DontDestroyOnLoad(go);
   go.AddComponent<AudioSynth>(); go.AddComponent<GameManager>();
 }
}
