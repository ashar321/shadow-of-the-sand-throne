using System.Collections.Generic;
using UnityEngine;
public class Player:MonoBehaviour{
 public Rigidbody2D rb; public float health=100f,sand=100f; public int facing=1,combo=0;
 public bool crouching,blocking,wallRunning,dead; public float moveInput;
 float attackCd,invuln,wallTime; Transform cloak,arm,legL,legR,body; float animT;
 List<Vector3> history=new List<Vector3>(); List<float> histT=new List<float>();
 public void Build(){
  rb=gameObject.AddComponent<Rigidbody2D>();rb.freezeRotation=true;rb.gravityScale=3.2f;
  rb.collisionDetectionMode=CollisionDetectionMode2D.Continuous;
  var col=gameObject.AddComponent<CapsuleCollider2D>();col.size=new Vector2(0.55f,1.5f);col.offset=new Vector2(0,0.75f);
  body=new GameObject("body").transform;body.SetParent(transform,false);
  cloak=Art.Rect(body,"cloak",new Vector3(-0.18f,0.75f,0),new Vector2(0.55f,1.25f),new Color(0.08f,0.08f,0.22f),5).transform;
  Art.Rect(body,"torso",new Vector3(0,0.95f,0),new Vector2(0.42f,0.7f),new Color(0.13f,0.13f,0.35f),6);
  Art.Rect(body,"sash",new Vector3(0,0.78f,0),new Vector2(0.46f,0.14f),new Color(0.75f,0.12f,0.12f),7);
  Art.Circle(body,"hood",new Vector3(0.03f,1.48f,0),0.24f,new Color(0.1f,0.1f,0.3f),7);
  Art.Circle(body,"face",new Vector3(0.1f,1.44f,0),0.15f,new Color(0.85f,0.62f,0.45f),8);
  Art.Rect(body,"mask",new Vector3(0.12f,1.38f,0),new Vector2(0.24f,0.1f),new Color(0.05f,0.05f,0.12f),9);
  arm=Art.Rect(body,"arm",new Vector3(0.3f,1.05f,0),new Vector2(0.55f,0.13f),new Color(0.13f,0.13f,0.35f),8).transform;
  Art.Rect(arm,"dagger",new Vector3(0.45f,0,0),new Vector2(0.42f,0.06f),new Color(0.85f,0.88f,0.95f),9);
  legL=Art.Rect(body,"legL",new Vector3(-0.12f,0.3f,0),new Vector2(0.15f,0.6f),new Color(0.1f,0.1f,0.25f),6).transform;
  legR=Art.Rect(body,"legR",new Vector3(0.14f,0.3f,0),new Vector2(0.15f,0.6f),new Color(0.1f,0.1f,0.25f),6).transform;
 }
 public bool Grounded(){
  var hit=Physics2D.Raycast(transform.position+Vector3.up*0.1f,Vector2.down,0.25f);
  return hit.collider!=null&&!hit.collider.isTrigger;}
 bool WallAhead(out float dir){
  dir=facing;
  var hit=Physics2D.Raycast(transform.position+Vector3.up*0.9f,new Vector2(facing,0),0.55f);
  return hit.collider!=null&&!hit.collider.isTrigger&&hit.collider.CompareTag("WallRun");}
 void Update(){
  if(dead)return; animT+=Time.deltaTime*(Mathf.Abs(rb.velocity.x)>0.5f?11f:3f);
  attackCd-=Time.deltaTime;invuln-=Time.deltaTime;
  sand=Mathf.Min(100f,sand+Time.deltaTime*2.5f);
  history.Add(transform.position);histT.Add(Time.time);
  while(histT.Count>0&&Time.time-histT[0]>4f){history.RemoveAt(0);histT.RemoveAt(0);}
  float swing=Mathf.Sin(animT)*0.5f;
  legL.localRotation=Quaternion.Euler(0,0,swing*40f);legR.localRotation=Quaternion.Euler(0,0,-swing*40f);
  cloak.localRotation=Quaternion.Euler(0,0,-rb.velocity.x*2.2f);
  body.localScale=new Vector3(facing,crouching?0.68f:1f,1f);
  body.localRotation=Quaternion.Euler(0,0,wallRunning?-facing*55f:0f);
 }
 void FixedUpdate(){
  if(dead)return;
  float speed=crouching?2.2f:6.2f;
  if(wallRunning){
    wallTime-=Time.fixedDeltaTime;
    rb.velocity=new Vector2(facing*1.2f,5.2f);
    if(wallTime<=0||moveInput*facing<0)EndWallRun();
    return;}
  rb.velocity=new Vector2(moveInput*speed,rb.velocity.y);
  if(Mathf.Abs(moveInput)>0.1f)facing=moveInput>0?1:-1;
  float dir;
  if(!Grounded()&&Mathf.Abs(moveInput)>0.6f&&WallAhead(out dir)){
    wallRunning=true;wallTime=1.15f;AudioSynth.I.Play(500,0.15f,0.25f);}
 }
 void EndWallRun(){wallRunning=false;rb.velocity=new Vector2(-facing*2f,3f);}
 public void Jump(){
  if(dead)return;
  if(wallRunning){wallRunning=false;rb.velocity=new Vector2(-facing*5.5f,9.5f);facing=-facing;AudioSynth.I.Jump();return;}
  if(Grounded()){rb.velocity=new Vector2(rb.velocity.x,10.5f);AudioSynth.I.Jump();}}
 public void Attack(){
  if(dead||attackCd>0)return;attackCd=0.34f;combo=(combo+1)%3;AudioSynth.I.Swing();
  arm.localRotation=Quaternion.Euler(0,0,-70f-combo*35f);
  foreach(var g in FindObjectsOfType<Guard>()){
    float dx=g.transform.position.x-transform.position.x;
    if(Mathf.Abs(dx)<1.7f&&Mathf.Sign(dx)==facing&&Mathf.Abs(g.transform.position.y-transform.position.y)<1.6f)
      g.TakeDamage(34f+combo*8f,false);}}
 public void Takedown(){
  foreach(var g in FindObjectsOfType<Guard>()){
    float dx=g.transform.position.x-transform.position.x;
    if(Mathf.Abs(dx)<1.5f&&g.facing!=facing&&!g.alerted){g.TakeDamage(999f,true);AudioSynth.I.Takedown();return;}}
  Attack();}
 public void Rewind(){
  if(sand<35f||history.Count<10)return;sand-=35f;
  transform.position=history[0];rb.velocity=Vector2.zero;health=Mathf.Min(100f,health+25f);
  history.Clear();histT.Clear();AudioSynth.I.Rewind();}
 public void TakeDamage(float dmg){
  if(invuln>0||dead)return;if(blocking)dmg*=0.25f;
  health-=dmg;invuln=0.6f;AudioSynth.I.Hit();
  if(SaveData.Vibrate)Handheld.Vibrate();
  if(health<=0){dead=true;GameManager.I.OnPlayerDead();}}
}
