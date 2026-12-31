using System.Collections.Generic;
using UnityEngine;
public class GameManager:MonoBehaviour{
 public static GameManager I;
 enum State{Splash,Loading,Menu,Missions,HowTo,Settings,Playing,Paused,Dead,Complete}
 State state=State.Splash; float stateT; int mission=1,coinsRun,kills;
 Player player; Camera cam; Transform world; float levelEnd; bool bossDown;
 Vector2 touchStart; float touchT; bool touching; int touchId=-1; string toast=""; float toastT;
 string[] titles={"","Mission 1 - The Gate Captain","Mission 2 - The Dungeon Warden","Mission 3 - The Vizier"};
 string[] objectives={"","Slip past the guards. Wall-run the tower, silence the Captain.","Cross the dungeon traps. Silence the Warden.","Reach the throne hall. End the Vizier."};
 void Awake(){I=this;
  cam=Camera.main;if(cam==null){var c=new GameObject("Main Camera");c.tag="MainCamera";cam=c.AddComponent<Camera>();}
  cam.orthographic=true;cam.orthographicSize=5.4f;cam.backgroundColor=new Color(0.1f,0.05f,0.2f);
  cam.transform.position=new Vector3(0,3,-10);}
 void Update(){
  stateT+=Time.deltaTime;toastT-=Time.deltaTime;
  if(state==State.Splash&&stateT>2.1f){state=State.Loading;stateT=0;}
  else if(state==State.Loading&&stateT>1.4f){state=State.Menu;stateT=0;}
  if(state==State.Playing){
    HandleTouch();
    if(player!=null){
      float tx=Mathf.Clamp(player.transform.position.x+1.5f,4f,levelEnd);
      cam.transform.position=Vector3.Lerp(cam.transform.position,new Vector3(tx,3.2f,-10),Time.deltaTime*4f);
      if(player.transform.position.y<-4f)player.TakeDamage(999f);
      if(bossDown&&player.transform.position.x>levelEnd-2f)CompleteMission();
    }
    if(Input.GetKeyDown(KeyCode.Escape))state=State.Paused;
    float kb=Input.GetAxisRaw("Horizontal");if(Mathf.Abs(kb)>0.1f&&player!=null)player.moveInput=kb;
    if(Input.GetKeyDown(KeyCode.Space)&&player!=null)player.Jump();
    if(Input.GetKeyDown(KeyCode.J)&&player!=null)player.Attack();
    if(Input.GetKeyDown(KeyCode.K)&&player!=null)player.Takedown();
    if(Input.GetKeyDown(KeyCode.R)&&player!=null)player.Rewind();
    if(player!=null)player.crouching=Input.GetKey(KeyCode.S)||Input.GetKey(KeyCode.DownArrow);
  }
 }
 void HandleTouch(){
  if(player==null)return;
  // On-screen buttons are IMGUI (right side); gestures use left 65% of screen.
  if(Input.touchCount==2){player.Rewind();return;}
  if(Input.touchCount==0){if(touching){touching=false;player.moveInput=0;}return;}
  Touch t=Input.GetTouch(0);
  if(t.position.x>Screen.width*0.68f)return;
  if(t.phase==TouchPhase.Began){touching=true;touchId=t.fingerId;touchStart=t.position;touchT=Time.time;}
  else if(t.phase==TouchPhase.Moved||t.phase==TouchPhase.Stationary){
    Vector2 d=t.position-touchStart;
    player.moveInput=Mathf.Clamp(d.x/90f,-1f,1f);
    player.crouching=d.y<-70f;
    if(d.y>90f){player.Jump();touchStart=t.position;}
  }else if(t.phase==TouchPhase.Ended||t.phase==TouchPhase.Canceled){
    Vector2 d=t.position-touchStart;float dt=Time.time-touchT;
    if(d.magnitude<35f&&dt<0.25f)player.Attack();
    else if(d.magnitude<35f&&dt>=0.45f)player.Takedown();
    else if(d.y>70f)player.Jump();
    touching=false;player.moveInput=0;player.crouching=false;
  }
 }
 void StartMission(int m){
  mission=m;coinsRun=0;kills=0;bossDown=false;
  if(world!=null)Destroy(world.gameObject);
  world=new GameObject("World").transform;
  BuildBackground();BuildLevel(m);
  var pgo=new GameObject("Player");pgo.transform.SetParent(world,false);
  pgo.transform.position=new Vector3(1f,1.2f,0);player=pgo.AddComponent<Player>();player.Build();
  cam.transform.position=new Vector3(4f,3.2f,-10);
  state=State.Playing;stateT=0;toast="Swipe to move - swipe up jump - tap attack";toastT=4f;
 }
 void BuildBackground(){
  var bg=new GameObject("Background");bg.transform.SetParent(world,false);
  for(int i=0;i<14;i++){
    float x=i*7f-4f;float h=3.5f+((i*37)%4);
    Art.Rect(bg.transform,"domeBase",new Vector3(x,h*0.35f,6f),new Vector2(5.5f,h),new Color(0.16f,0.09f,0.3f),-8);
    Art.Circle(bg.transform,"dome",new Vector3(x,h*0.85f+1.2f,6f),1.9f,new Color(0.19f,0.11f,0.36f),-8);
    Art.Rect(bg.transform,"minaret",new Vector3(x+2.6f,3.4f,6f),new Vector2(0.55f,6.8f),new Color(0.14f,0.08f,0.28f),-8);
    for(int w=0;w<4;w++)Art.Rect(bg.transform,"window",new Vector3(x-1.4f+w*0.95f,1.2f+((i+w)%3),5.9f),new Vector2(0.28f,0.42f),new Color(1f,0.72f,0.3f),-7);
  }
  Art.Circle(bg.transform,"moon",new Vector3(16f,8.2f,7f),0.85f,new Color(1f,0.92f,0.72f),-9);
 }
 GameObject Platform(float x,float y,float w,bool wallRun=false){
  var go=Art.Rect(world,"platform",new Vector3(x+w/2f,y-0.35f,0),new Vector2(w,0.7f),
    wallRun?new Color(0.55f,0.4f,0.18f):new Color(0.42f,0.3f,0.16f),2);
  Art.Rect(world,"trim",new Vector3(x+w/2f,y+0.03f,0),new Vector2(w,0.1f),new Color(0.85f,0.65f,0.3f),3);
  var col=go.AddComponent<BoxCollider2D>();col.size=new Vector2(1f,1f);
  if(wallRun)go.tag="WallRun";
  return go;
 }
 void Wall(float x,float h){
  var go=Art.Rect(world,"wall",new Vector3(x,h/2f,0),new Vector2(0.8f,h),new Color(0.5f,0.36f,0.2f),2);
  go.tag="WallRun";var col=go.AddComponent<BoxCollider2D>();col.size=new Vector2(1f,1f);
  for(int i=0;i<4;i++)Art.Rect(world,"chevron",new Vector3(x,0.8f+i*1.1f,-0.1f),new Vector2(0.5f,0.16f),new Color(1f,0.8f,0.25f),4);
 }
 void GuardAt(float x,float minX,float maxX,bool boss=false){
  var go=new GameObject(boss?"Boss":"Guard");go.transform.SetParent(world,false);
  go.transform.position=new Vector3(x,1.05f,0);go.AddComponent<Guard>().Build(minX,maxX,boss);}
 void Coin(float x,float y){
  var go=Art.Circle(world,"coin",new Vector3(x,y,0),0.26f,new Color(1f,0.8f,0.2f),6);
  var c=go.AddComponent<CircleCollider2D>();c.isTrigger=true;c.radius=0.5f;
  go.AddComponent<CoinPickup>();}
 void Spikes(float x){
  for(int i=0;i<5;i++){var s=Art.Rect(world,"spike",new Vector3(x+i*0.32f,0.85f,0),new Vector2(0.16f,0.7f),new Color(0.85f,0.87f,0.92f),4);
    s.transform.rotation=Quaternion.Euler(0,0,0);}
  var zone=new GameObject("spikeZone");zone.transform.SetParent(world,false);zone.transform.position=new Vector3(x+0.65f,0.9f,0);
  var c=zone.AddComponent<BoxCollider2D>();c.isTrigger=true;c.size=new Vector2(1.7f,0.8f);zone.AddComponent<SpikeTrap>();}
 void Torch(float x){
  Art.Rect(world,"torchPost",new Vector3(x,1.5f,0.5f),new Vector2(0.12f,1.1f),new Color(0.35f,0.22f,0.1f),1);
  Art.Circle(world,"flame",new Vector3(x,2.25f,0.5f),0.3f,new Color(1f,0.62f,0.2f,0.9f),4);}
 void BuildLevel(int m){
  float len=44f+m*8f;levelEnd=len;
  Platform(-4f,1f,18f);Platform(15.5f,1f,13f);Platform(30f,1f,len-26f);
  Platform(9f,3.1f,5f);Platform(21f,3.4f,5f);Platform(34f,3.2f,6f);
  Wall(14.6f,5.2f);Wall(29.1f,5.6f);
  for(float x=2f;x<len;x+=7f)Torch(x);
  for(int i=0;i<8;i++)Coin(4f+i*5.5f,2f+(i%2)*1.6f);
  Spikes(18f);if(m>1)Spikes(32f);if(m>2)Spikes(40f);
  GuardAt(11f,8f,13.5f);GuardAt(24f,20f,28f);
  if(m>1)GuardAt(36f,33f,40f);
  GuardAt(len-5f,len-9f,len-3f,true);
  var flag=Art.Rect(world,"banner",new Vector3(len-1.5f,2.6f,0),new Vector2(0.16f,3.2f),new Color(0.7f,0.55f,0.2f),3);
  Art.Rect(world,"flag",new Vector3(len-0.9f,3.8f,0),new Vector2(1.1f,0.65f),new Color(0.65f,0.1f,0.15f),4);
 }
 public void OnGuardDown(bool boss){kills++;if(boss){bossDown=true;toast="Target silenced - reach the banner!";toastT=4f;}}
 public void OnPlayerDead(){state=State.Dead;stateT=0;}
 public void AddCoin(){coinsRun++;AudioSynth.I.Coin();}
 void CompleteMission(){
  int stars=player.health>65f?3:(player.health>35f?2:1);
  SaveData.SetStars(mission,stars);SaveData.Coins+=coinsRun;
  if(mission<3&&SaveData.Unlocked<mission+1)SaveData.Unlocked=mission+1;
  state=State.Complete;stateT=0;AudioSynth.I.Play(660,0.5f,0.5f);}
 // ---------- IMGUI ----------
 GUIStyle big,mid,small,btn;
 void Styles(){
  if(big!=null)return;
  big=new GUIStyle(GUI.skin.label){fontSize=54,alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold};
  big.normal.textColor=new Color(1f,0.85f,0.45f);
  mid=new GUIStyle(GUI.skin.label){fontSize=30,alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold};
  mid.normal.textColor=Color.white;
  small=new GUIStyle(GUI.skin.label){fontSize=21,alignment=TextAnchor.MiddleCenter};
  small.normal.textColor=new Color(0.92f,0.9f,0.85f);
  btn=new GUIStyle(GUI.skin.button){fontSize=27,fontStyle=FontStyle.Bold};}
 void OnGUI(){
  Styles();
  float sx=Screen.width/1280f,sy=Screen.height/720f;
  GUI.matrix=Matrix4x4.TRS(Vector3.zero,Quaternion.identity,new Vector3(sx,sy,1f));
  float W=1280f,H=720f;
  if(state!=State.Playing&&state!=State.Paused){
    GUI.color=new Color(0.07f,0.03f,0.16f,0.92f);GUI.DrawTexture(new Rect(0,0,W,H),Texture2D.whiteTexture);GUI.color=Color.white;}
  switch(state){
   case State.Splash:
     GUI.Label(new Rect(0,240,W,80),"NOVA STUDIO",big);
     GUI.Label(new Rect(0,340,W,40),"Shadow of the Sand Throne",mid);break;
   case State.Loading:
     GUI.Label(new Rect(0,250,W,60),"Loading...",mid);
     GUI.Box(new Rect(390,340,500,26),"");
     GUI.color=new Color(0.9f,0.65f,0.25f);GUI.DrawTexture(new Rect(393,343,494*Mathf.Clamp01(stateT/1.4f),20),Texture2D.whiteTexture);GUI.color=Color.white;
     GUI.Label(new Rect(0,400,W,40),"Tip: run at a gold-chevron wall to wall-run.",small);break;
   case State.Menu:
     GUI.Label(new Rect(0,90,W,80),"SHADOW OF THE SAND THRONE",big);
     GUI.Label(new Rect(0,180,W,40),"A Nova Studio game  -  Coins: "+SaveData.Coins,small);
     if(GUI.Button(new Rect(490,270,300,64),"PLAY",btn))StartMission(Mathf.Min(SaveData.Unlocked,3));
     if(GUI.Button(new Rect(490,350,300,64),"MISSIONS",btn))state=State.Missions;
     if(GUI.Button(new Rect(490,430,300,64),"HOW TO PLAY",btn))state=State.HowTo;
     if(GUI.Button(new Rect(490,510,300,64),"SETTINGS",btn))state=State.Settings;break;
   case State.Missions:
     GUI.Label(new Rect(0,80,W,60),"MISSIONS",big);
     for(int m=1;m<=3;m++){
       bool locked=m>SaveData.Unlocked;
       string label=(locked?"LOCKED  ":"")+titles[m]+"   Stars: "+SaveData.Stars(m)+"/3";
       GUI.enabled=!locked;
       if(GUI.Button(new Rect(340,190+m*95,600,72),label,btn))StartMission(m);
       GUI.enabled=true;}
     if(GUI.Button(new Rect(490,600,300,60),"BACK",btn))state=State.Menu;break;
   case State.HowTo:
     GUI.Label(new Rect(0,60,W,60),"HOW TO PLAY",big);
     GUI.Label(new Rect(140,160,1000,340),
       "Swipe / hold-drag left side: run\nSwipe up: jump    Swipe down: crouch / slide\nTap: attack    Long-press behind a guard: silent takedown\nTwo-finger tap: sand rewind\nRun at a gold-chevron wall holding toward it: WALL RUN\nButtons: ATTACK, JUMP, BLOCK (hold), REWIND\nStay out of vision cones. Crouch to hide.",mid);
     if(GUI.Button(new Rect(490,590,300,60),"BACK",btn))state=State.Menu;break;
   case State.Settings:
     GUI.Label(new Rect(0,90,W,60),"SETTINGS",big);
     if(GUI.Button(new Rect(440,220,400,62),"Sound: "+(SaveData.Sound?"ON":"OFF"),btn))SaveData.Sound=!SaveData.Sound;
     if(GUI.Button(new Rect(440,300,400,62),"Music: "+(SaveData.Music?"ON":"OFF"),btn)){SaveData.Music=!SaveData.Music;AudioSynth.I.ToggleMusic();}
     if(GUI.Button(new Rect(440,380,400,62),"Vibration: "+(SaveData.Vibrate?"ON":"OFF"),btn))SaveData.Vibrate=!SaveData.Vibrate;
     if(GUI.Button(new Rect(490,520,300,60),"BACK",btn))state=State.Menu;break;
   case State.Playing: case State.Paused:
     DrawHud(W,H);
     if(state==State.Paused){
       GUI.color=new Color(0,0,0,0.65f);GUI.DrawTexture(new Rect(0,0,W,H),Texture2D.whiteTexture);GUI.color=Color.white;
       GUI.Label(new Rect(0,180,W,60),"PAUSED",big);
       if(GUI.Button(new Rect(490,290,300,62),"RESUME",btn))state=State.Playing;
       if(GUI.Button(new Rect(490,370,300,62),"RESTART",btn))StartMission(mission);
       if(GUI.Button(new Rect(490,450,300,62),"MAIN MENU",btn))state=State.Menu;}
     break;
   case State.Dead:
     GUI.Label(new Rect(0,200,W,70),"THE SAND CLAIMS YOU",big);
     if(GUI.Button(new Rect(490,330,300,64),"RETRY",btn))StartMission(mission);
     if(GUI.Button(new Rect(490,415,300,64),"MAIN MENU",btn))state=State.Menu;break;
   case State.Complete:
     GUI.Label(new Rect(0,170,W,70),"MISSION COMPLETE",big);
     GUI.Label(new Rect(0,270,W,45),"Stars: "+SaveData.Stars(mission)+"/3    Coins found: "+coinsRun+"    Kills: "+kills,mid);
     if(mission<3&&GUI.Button(new Rect(490,360,300,64),"NEXT MISSION",btn))StartMission(mission+1);
     if(GUI.Button(new Rect(490,445,300,64),"MAIN MENU",btn))state=State.Menu;break;
  }
 }
 void DrawHud(float W,float H){
  if(player==null)return;
  GUI.color=new Color(0,0,0,0.45f);GUI.DrawTexture(new Rect(18,14,330,74),Texture2D.whiteTexture);GUI.color=Color.white;
  GUI.Label(new Rect(28,18,60,30),"HP",small);
  GUI.color=new Color(0.85f,0.2f,0.2f);GUI.DrawTexture(new Rect(85,24,240*Mathf.Clamp01(player.health/100f),16),Texture2D.whiteTexture);
  GUI.Label(new Rect(28,48,60,30),"SAND",small);
  GUI.color=new Color(0.3f,0.8f,0.95f);GUI.DrawTexture(new Rect(85,54,240*Mathf.Clamp01(player.sand/100f),14),Texture2D.whiteTexture);
  GUI.color=Color.white;
  GUI.Label(new Rect(360,12,560,36),titles[mission],mid);
  GUI.Label(new Rect(290,50,700,32),objectives[mission],small);
  if(GUI.Button(new Rect(1180,16,76,56),"II",btn)&&state==State.Playing)state=State.Paused;
  if(toastT>0)GUI.Label(new Rect(240,600,800,40),toast,mid);
  if(state!=State.Playing)return;
  // Right-thumb buttons
  if(GUI.Button(new Rect(1060,470,190,190),"ATTACK",btn))player.Attack();
  if(GUI.Button(new Rect(905,540,140,140),"JUMP",btn))player.Jump();
  bool block=GUI.RepeatButton(new Rect(1060,330,120,120),"BLOCK",btn);
  player.blocking=block;
  if(GUI.Button(new Rect(905,400,120,120),"REWIND",btn))player.Rewind();
 }
}
public class CoinPickup:MonoBehaviour{
 void OnTriggerEnter2D(Collider2D c){if(c.GetComponent<Player>()!=null){GameManager.I.AddCoin();Destroy(gameObject);}}}
public class SpikeTrap:MonoBehaviour{
 void OnTriggerEnter2D(Collider2D c){var p=c.GetComponent<Player>();if(p!=null)p.TakeDamage(18f);}}
