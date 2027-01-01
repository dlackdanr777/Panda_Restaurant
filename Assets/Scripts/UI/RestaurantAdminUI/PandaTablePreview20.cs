using UnityEngine;
using UnityEngine.UI;

// The shop owns selection and unlock state. This component only draws the visible furniture.
[DefaultExecutionOrder(120),DisallowMultipleComponent]
public sealed class PandaTablePreview20 : MonoBehaviour
{
    public PandaDetailLayout17 layout;
    public Image icon;
    public Image[] parts;
    [Range(.55f,.96f)] public float widthFraction=.81f;
    [Range(.05f,.30f)] public float floorLine=.13f;
    bool shown;
    TableFurnitureData previous;
    Vector2 lastSize;
    Color tint;
    void OnDisable() => Restore();
    void Restore()
    {
        if (!shown) return;
        if (icon) icon.enabled=true;
        if(parts!=null) foreach(var part in parts) if(part)part.enabled=false;
        previous=null; shown=false;
    }
    void LateUpdate()
    {
        if(!layout || !layout.isActiveAndEnabled || !layout.room || !layout.room.isActiveAndEnabled ||
            !layout.furniture || !icon || !icon.gameObject.activeInHierarchy || (!shown && !icon.enabled) ||
            !(layout.furniture.SelectedData is TableFurnitureData t) || !t.Sprite || !t.ChairSprite ||
            !t.ThumbnailSprite || icon.overrideSprite!=t.ThumbnailSprite || icon.color.a<=0 ||
            parts==null || parts.Length!=5) { Restore(); return; }
        var size=layout.room.rectTransform.rect.size;
        if(size.x<=0 || size.y<=0){ Restore();return; }
        if(shown && previous==t && lastSize==size && tint==icon.color && !icon.enabled)return;
        for(int i=0;i<5;i++)if(!parts[i]){Restore();return;}
        var a=t.ChairSprite; var b=t.RightChairSprite?t.RightChairSprite:a;
        var left=a.bounds.size;var right=b.bounds.size;var table=t.Sprite.bounds.size;
        var room=layout.room.sprite.rect.size;
        float factor=Mathf.Min(size.x/room.x,size.y/room.y);
        float w=room.x*factor,h=room.y*factor;
        float span=left.x+right.x+table.x*1.06f;
        float height=Mathf.Max(left.y,Mathf.Max(right.y,table.y));
        if(span<=0 || height<=0){Restore();return;}
        float k=Mathf.Min(w*widthFraction/span,h*.52f/height);
        float y=h*(floorLine-.5f);
        float x0=-span*.5f+left.x*.5f,x1=span*.5f-right.x*.5f;
        tint=icon.color;
        Draw(0,t.Sprite,(left.x-right.x)*.5f*k,y,k,false);
        Draw(1,a,x0*k,y,k,false);
        Draw(2,b,x1*k,y,k,!t.RightChairSprite);
        Arm(3,t.LeftChairArmrestSprite,a,x0*k,y,k,false);
        Arm(4,t.RightChairArmrestSprite,b,x1*k,y,k,false);
        previous=t;lastSize=size;shown=true;icon.enabled=false;
    }
    void Arm(int i,Sprite s,Sprite chair,float x,float y,float k,bool flip)
    {
        if(!s){parts[i].enabled=false;return;}
        var d=s.bounds.center-chair.bounds.center;
        Draw(i,s,x+d.x*k,y+(s.bounds.min.y-chair.bounds.min.y)*k,k,flip);
    }
    void Draw(int i,Sprite s,float x,float y,float k,bool flip)
    {
        var p=parts[i]; var r=p.rectTransform;
        p.sprite=s;p.color=tint;
        r.sizeDelta=(Vector2)s.bounds.size*k;
        r.localScale=new Vector3(flip?-1:1,1,1);
        r.anchoredPosition=new Vector2(x,y);
        p.enabled=true;
    }
}
