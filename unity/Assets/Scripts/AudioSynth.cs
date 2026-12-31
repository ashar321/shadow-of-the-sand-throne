using UnityEngine;
public class AudioSynth:MonoBehaviour{
 public static AudioSynth I; AudioSource src,music;
 void Awake(){I=this;src=gameObject.AddComponent<AudioSource>();music=gameObject.AddComponent<AudioSource>();music.loop=true;music.volume=0.18f;}
 void Start(){music.clip=Tone(110f,4f,0.25f,true);if(SaveData.Music)music.Play();}
 AudioClip Tone(float f,float dur,float vol,bool pad=false){
  int rate=44100,n=(int)(rate*dur);float[] d=new float[n];
  for(int i=0;i<n;i++){float t=(float)i/rate;float env=pad?Mathf.Min(1f,t*2f)*Mathf.Min(1f,(dur-t)*2f):Mathf.Exp(-t*6f);
   d[i]=(Mathf.Sin(2*Mathf.PI*f*t)+0.4f*Mathf.Sin(2*Mathf.PI*f*2.01f*t)+(pad?0.5f*Mathf.Sin(2*Mathf.PI*f*1.5f*t):0f))*vol*env;}
  var c=AudioClip.Create("tone",n,1,rate,false);c.SetData(d,0);return c;}
 public void Play(float f,float dur=0.18f,float vol=0.5f){if(!SaveData.Sound)return;src.PlayOneShot(Tone(f,dur,vol));}
 public void Swing(){Play(700,0.12f,0.25f);} public void Hit(){Play(140,0.2f,0.6f);}
 public void Jump(){Play(420,0.15f,0.3f);} public void Coin(){Play(1180,0.22f,0.4f);}
 public void Takedown(){Play(90,0.35f,0.7f);} public void Rewind(){Play(900,0.4f,0.35f);}
 public void ToggleMusic(){if(SaveData.Music&&!music.isPlaying)music.Play();if(!SaveData.Music)music.Stop();}
}
