using UnityEngine;
public class Guard:MonoBehaviour{
 public float health=100f,patrolMin,patrolMax; public int facing=-1; public bool alerted,boss,dead;
 float speed=1.6f,attackCd,stun; Transform cone,body,arm; Rigidbody2D rb; Player player;
 public void Build(float minX,float maxX,bool isBoss){
  patrolMin=minX;patrolMax=maxX;boss=isBoss;if(boss){health=260f;speed=2.1f;}
  rb=gameObject.AddComponent<Rigidbody2D>();rb.freezeRotation=true;rb.gravityScale=3.2f;
  var col=gameObject.AddComponent<CapsuleCollider2D>();col.size=new Vector2(0.6f,1.6f);col.offset=new Vector2(0,0.8f);
  body=new GameObject("body").transform;body.SetParent(transform,false);
  Color armor=boss?new Color(0.45f,0.3f,0.08f):new Color(0.32f,0.34f,0.42f);
  Art.Rect(body,"legs",new Vector3(0,0.32f,0),new Vector2(0.42f,0.64f),new Color(0.16f,0.14f,0.2f),5);
  Art.Rect(body,"armor",new Vector3(0,1.0f,0),new Vector2(0.55f,0.75f),armor,6);
  Art.Rect(body,"belt",new Vector3(0,0.68f,0),new Vector2(0.56f,0.12f),new Color(0.5f,0.35f,0.1f),7);
  Art.Circle(body,"head",new Vector3(0,1.56f,0),0.21f,new Color(0.82f,0.6f,0.44f),7);
  Art.Rect(body,"helmet",new Vector3(0,1.68f,0),new Vector2(0.46f,0.2f),armor,8);
  Art.Rect(body,"plume",new Vector3(-0.05f,1.88f,0),new Vector2(0.1f,0.3f),new Color(0.8f,0.1f,0.1f),8);
  Art.Rect(body,"shield",new Vector3(0.36f,0.95f,0),new Vector2(0.14f,0.8f),new Color(0.55f,0.42f,0.15f),9);
  arm=Art.Rect(body,"spearArm",new Vector3(0.3f,1.15f,0),new Vector2(0.5f,0.12f),armor,8).transform;
  Art.Rect(arm,"spear",new Vector3(0.55f,0.25f,0),new Vector2(0.07f,1.5f),new Color(0.6f,0.45f,0.25f),8);
  cone=Art.Rect(transform,"vision",new Vector3(facing*2.6f,1.1f,0.1f),new Vector2(5.2f,1.5f),new Color(1f,0.85f,0.3f,0.13f),3).transform;
  player=FindObjectOfType<Player>();
 }
 void Update(){
  if(dead)return;attackCd-=Time.deltaTime;stun-=Time.deltaTime;
  if(player==null)player=FindObjectOfType<Player>();if(player==null)return;
  float dx=player.transform.position.x-transform.position.x;
  float dy=Mathf.Abs(player.transform.position.y-transform.position.y);
  bool sees=Mathf.Abs(dx)<5.2f&&Mathf.Sign(dx)==facing&&dy<1.8f&&!player.crouching;
  if(sees&&!alerted){alerted=true;AudioSynth.I.Play(880,0.2f,0.4f);}
  cone.gameObject.SetActive(!alerted);
  cone.position=transform.position+new Vector3(facing*2.6f,1.1f,0.1f);
  body.localScale=new Vector3(facing*(boss?1.18f:1f),boss?1.18f:1f,1f);
  if(stun>0){rb.velocity=new Vector2(0,rb.velocity.y);return;}
  if(alerted){
    facing=dx>0?1:-1;
    if(Mathf.Abs(dx)>1.25f)rb.velocity=new Vector2(facing*speed*1.7f,rb.velocity.y);
    else{rb.velocity=new Vector2(0,rb.velocity.y);
      if(attackCd<=0){attackCd=boss?0.8f:1.15f;arm.localRotation=Quaternion.Euler(0,0,-60f);
        if(dy<1.7f)player.TakeDamage(boss?22f:13f);}}
  }else{
    rb.velocity=new Vector2(facing*speed,rb.velocity.y);
    if(transform.position.x<patrolMin)facing=1;
    if(transform.position.x>patrolMax)facing=-1;}
 }
 public void TakeDamage(float dmg,bool silent){
  if(dead)return;health-=dmg;stun=silent?0f:0.35f;alerted=!silent;
  AudioSynth.I.Hit();
  if(health<=0){dead=true;cone.gameObject.SetActive(false);
    body.localRotation=Quaternion.Euler(0,0,88f);body.localPosition=new Vector3(0,0.25f,0);
    var c=GetComponent<Collider2D>();if(c!=null)c.enabled=false;
    rb.velocity=Vector2.zero;rb.isKinematic=true;
    GameManager.I.OnGuardDown(boss);}}
}
