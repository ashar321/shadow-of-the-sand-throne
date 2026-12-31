using UnityEngine;
public static class Art{
 static Texture2D white;
 public static Sprite Box(Color c){
  if(white==null){white=new Texture2D(4,4);var px=new Color[16];for(int i=0;i<16;i++)px[i]=Color.white;white.SetPixels(px);white.Apply();}
  var s=Sprite.Create(white,new Rect(0,0,4,4),new Vector2(0.5f,0.5f),4f);
  return s;}
 public static GameObject Rect(Transform parent,string name,Vector3 pos,Vector2 size,Color color,int order=0){
  var go=new GameObject(name);go.transform.SetParent(parent,false);go.transform.position=pos;
  go.transform.localScale=new Vector3(size.x,size.y,1f);
  var sr=go.AddComponent<SpriteRenderer>();sr.sprite=Box(color);sr.color=color;sr.sortingOrder=order;return go;}
 public static GameObject Circle(Transform parent,string name,Vector3 pos,float r,Color color,int order=0){
  int n=64;var tex=new Texture2D(n,n);var px=new Color[n*n];
  for(int y=0;y<n;y++)for(int x=0;x<n;x++){float dx=x-n/2f,dy=y-n/2f;px[y*n+x]=(dx*dx+dy*dy<=(n/2f)*(n/2f))?Color.white:Color.clear;}
  tex.SetPixels(px);tex.Apply();
  var go=new GameObject(name);go.transform.SetParent(parent,false);go.transform.position=pos;
  go.transform.localScale=new Vector3(r*2,r*2,1f);
  var sr=go.AddComponent<SpriteRenderer>();sr.sprite=Sprite.Create(tex,new Rect(0,0,n,n),new Vector2(0.5f,0.5f),n);sr.color=color;sr.sortingOrder=order;return go;}
}
