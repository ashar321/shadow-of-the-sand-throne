using UnityEngine;
public static class SaveData {
 public static int Unlocked{get{return PlayerPrefs.GetInt("unlocked",1);}set{PlayerPrefs.SetInt("unlocked",value);PlayerPrefs.Save();}}
 public static int Coins{get{return PlayerPrefs.GetInt("coins",0);}set{PlayerPrefs.SetInt("coins",value);PlayerPrefs.Save();}}
 public static int Stars(int m){return PlayerPrefs.GetInt("stars"+m,0);}
 public static void SetStars(int m,int s){if(s>Stars(m))PlayerPrefs.SetInt("stars"+m,s);PlayerPrefs.Save();}
 public static bool Sound{get{return PlayerPrefs.GetInt("sound",1)==1;}set{PlayerPrefs.SetInt("sound",value?1:0);PlayerPrefs.Save();}}
 public static bool Music{get{return PlayerPrefs.GetInt("music",1)==1;}set{PlayerPrefs.SetInt("music",value?1:0);PlayerPrefs.Save();}}
 public static bool Vibrate{get{return PlayerPrefs.GetInt("vibrate",1)==1;}set{PlayerPrefs.SetInt("vibrate",value?1:0);PlayerPrefs.Save();}}
}
