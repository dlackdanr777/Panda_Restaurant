using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// The shop owns selection and unlock state. This component only draws the visible furniture.
[DefaultExecutionOrder(120),DisallowMultipleComponent]
public sealed class PandaTablePreview20 : MonoBehaviour
{
    public PandaDetailLayout17 layout;
    public Image icon;
    public Image[] parts;
    public PandaTableLivePreview20 live;
    [Range(.55f,.96f)] public float widthFraction=.84f;
    [Range(.05f,.30f)] public float floorLine=.20f;
    bool shown;
    TableFurnitureData previous;
    Vector2 lastSize;
    Color tint;
    bool presentationSaved;
    bool originalIconEnabled, originalCardEnabled, originalRoomPreserveAspect;
    bool originalNameAutoSize;
    float originalNameMinSize,originalNameMaxSize;
    Graphic cardGraphic;
    readonly Vector3[] roomCorners=new Vector3[4],infoCorners=new Vector3[4];
    bool wasLive;
    TMPro.TextMeshProUGUI nameLabel;
    RectSnapshot card, nameState, attribute;
    readonly Dictionary<Sprite,Sprite> cropped=new();

    struct RectSnapshot
    {
        Vector2 anchorMin, anchorMax, pivot, sizeDelta, anchoredPosition;
        Vector3 localScale, localPosition;
        Quaternion localRotation;
        bool ready;

        public static RectSnapshot Capture(RectTransform target)
        {
            if(!target)return default;
            return new RectSnapshot{
                anchorMin=target.anchorMin,anchorMax=target.anchorMax,pivot=target.pivot,
                sizeDelta=target.sizeDelta,anchoredPosition=target.anchoredPosition,
                localScale=target.localScale,localPosition=target.localPosition,localRotation=target.localRotation,
                ready=true
            };
        }
        public bool Restore(RectTransform target)
        {
            if(!ready||!target)return false;
            target.anchorMin=anchorMin;target.anchorMax=anchorMax;target.pivot=pivot;
            target.sizeDelta=sizeDelta;target.anchoredPosition=anchoredPosition;
            target.localScale=localScale;target.localPosition=localPosition;target.localRotation=localRotation;
            return true;
        }
    }

    void OnDisable() => Restore();
    void Restore()
    {
        if(live)live.Stop();
        RestorePresentation();
        ReleaseCrops();
        if(parts!=null) foreach(var part in parts) if(part)part.enabled=false;
        previous=null;shown=false;
    }
    void RestorePresentation()
    {
        if(!presentationSaved)return;
        if(icon)icon.enabled=originalIconEnabled;
        if(cardGraphic)cardGraphic.enabled=originalCardEnabled;
        card.Restore(layout&&layout.selected?layout.selected:null);
        nameState.Restore(nameLabel?nameLabel.rectTransform:null);
        if(nameLabel)
        {
            nameLabel.enableAutoSizing=originalNameAutoSize;
            nameLabel.fontSizeMin=originalNameMinSize;
            nameLabel.fontSizeMax=originalNameMaxSize;
        }
        attribute.Restore(layout&&layout.attribute?layout.attribute:null);
        if(layout&&layout.room)layout.room.preserveAspect=originalRoomPreserveAspect;
        presentationSaved=false;
    }
    void SavePresentation()
    {
        if(presentationSaved)return;
        cardGraphic=layout.selected?layout.selected.GetComponent<Graphic>():null;
        nameLabel=layout.selected?layout.selected.GetComponentInChildren<TMPro.TextMeshProUGUI>(true):null;
        originalIconEnabled=icon&&icon.enabled;
        originalCardEnabled=cardGraphic&&cardGraphic.enabled;
        originalRoomPreserveAspect=layout.room&&layout.room.preserveAspect;
        card=RectSnapshot.Capture(layout.selected);
        nameState=RectSnapshot.Capture(nameLabel?nameLabel.rectTransform:null);
        if(nameLabel)
        {
            originalNameAutoSize=nameLabel.enableAutoSizing;
            originalNameMinSize=nameLabel.fontSizeMin;
            originalNameMaxSize=nameLabel.fontSizeMax;
        }
        attribute=RectSnapshot.Capture(layout.attribute);
        presentationSaved=true;
    }
    void ReleaseCrops()
    {
        foreach(var crop in cropped.Values)
            if(crop)
            {
                if(Application.isPlaying)Destroy(crop);
                else DestroyImmediate(crop);
            }
        cropped.Clear();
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
        bool liveReady=live&&live.TryRender(t);
        if(shown && previous==t && lastSize==size && tint==icon.color && !icon.enabled && wasLive==liveReady)
        {
            if(cardGraphic)cardGraphic.enabled=false;
            return;
        }
        wasLive=liveReady;
        for(int i=0;i<5;i++)if(!parts[i]){Restore();return;}
        SavePresentation();
        ApplyPresentation();
        if(liveReady)
        {
            foreach(var part in parts)if(part)part.enabled=false;
            previous=t;lastSize=size;shown=true;icon.enabled=false;
            tint=icon.color;
            return;
        }
        if(live)live.Stop();
        var a=t.ChairSprite; var b=t.RightChairSprite?t.RightChairSprite:a;
        var tableSprite=Tight(t.Sprite);
        var leftSprite=Tight(a);
        var rightSprite=Tight(b);
        if(!tableSprite||!leftSprite||!rightSprite){Restore();return;}
        var left=VisualBounds(a).size;var right=VisualBounds(b).size;var table=VisualBounds(t.Sprite).size;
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
        Draw(0,tableSprite,(left.x-right.x)*.5f*k,y,k,false);
        Draw(1,leftSprite,x0*k,y,k,false);
        Draw(2,rightSprite,x1*k,y,k,!t.RightChairSprite);
        Arm(3,t.LeftChairArmrestSprite,a,x0*k,y,k,false);
        Arm(4,t.RightChairArmrestSprite,b,x1*k,y,k,false);
        previous=t;lastSize=size;shown=true;icon.enabled=false;
    }
    void Arm(int i,Sprite s,Sprite chair,float x,float y,float k,bool flip)
    {
        if(!s){parts[i].enabled=false;return;}
        var cropped=Tight(s);
        if(!cropped){parts[i].enabled=false;return;}
        var sourceBounds=VisualBounds(s);
        var chairBounds=VisualBounds(chair);
        var d=sourceBounds.center-chairBounds.center;
        Draw(i,cropped,x+d.x*k,y+(sourceBounds.min.y-chairBounds.min.y)*k,k,flip);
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

    Sprite Tight(Sprite source)
    {
        if(!source||!source.texture)return source;
        if(cropped.TryGetValue(source,out var cached))return cached;
        float ppu=source.pixelsPerUnit;
        var bounds=VisualBounds(source);
        Vector2 min=source.pivot+bounds.min*ppu;
        Vector2 max=source.pivot+bounds.max*ppu;
        Rect textureRect=source.rect;
        var visible=Rect.MinMaxRect(textureRect.xMin+min.x,textureRect.yMin+min.y,
            textureRect.xMin+max.x,textureRect.yMin+max.y);
        visible.xMin=Mathf.Clamp(visible.xMin,textureRect.xMin,textureRect.xMax);
        visible.yMin=Mathf.Clamp(visible.yMin,textureRect.yMin,textureRect.yMax);
        visible.xMax=Mathf.Clamp(visible.xMax,visible.xMin,textureRect.xMax);
        visible.yMax=Mathf.Clamp(visible.yMax,visible.yMin,textureRect.yMax);
        if(visible.width<=.5f||visible.height<=.5f)return source;
        cached=Sprite.Create(source.texture,visible,new Vector2(.5f,0),ppu,0,
            SpriteMeshType.FullRect,source.border,false);
        cached.name=source.name+" (R205 tight)";
        cached.hideFlags=HideFlags.HideAndDontSave;
        cropped.Add(source,cached);
        return cached;
    }

    static Rect VisualBounds(Sprite source)
    {
        if(!source)return default;
        var vertices=source.vertices;
        if(vertices==null||vertices.Length==0)
        {
            var bounds=source.bounds;
            return new Rect(bounds.min,bounds.size);
        }
        Vector2 min=new Vector2(float.MaxValue,float.MaxValue),max=new Vector2(float.MinValue,float.MinValue);
        foreach(var vertex in vertices){min=Vector2.Min(min,vertex);max=Vector2.Max(max,vertex);}
        return Rect.MinMaxRect(min.x,min.y,max.x,max.y);
    }

    void ApplyPresentation()
    {
        var roomRect=layout.room.rectTransform;
        roomRect.GetWorldCorners(roomCorners);
        layout.effects.GetWorldCorners(infoCorners);
        Vector3 roomBottomLeft=roomCorners[0],roomTopLeft=roomCorners[1],roomTopRight=roomCorners[2];
        Vector3 infoBottomLeft=infoCorners[0],infoTopLeft=infoCorners[1],infoTopRight=infoCorners[2];
        var selected=layout.selected;
        selected.pivot=new Vector2(.5f,.5f);
        selected.anchorMin=selected.anchorMax=new Vector2(.5f,.5f);
        selected.localScale=Vector3.one;
        var scale=selected.parent.lossyScale;
        selected.sizeDelta=new Vector2(
            Vector3.Distance(infoTopLeft,infoTopRight)*.68f/Mathf.Max(scale.x,.0001f),
        Vector3.Distance(roomBottomLeft,roomTopLeft)*.115f/Mathf.Max(scale.y,.0001f));
        selected.position=Vector3.Lerp(infoTopLeft,infoTopRight,.62f);
        selected.position=new Vector3(selected.position.x,Mathf.Lerp(roomTopLeft.y,roomBottomLeft.y,.092f),selected.position.z);
        if(cardGraphic)cardGraphic.enabled=false;
        if(nameLabel)
        {
            var label=nameLabel.rectTransform;
            label.anchorMin=label.anchorMax=label.pivot=new Vector2(.5f,.5f);
            label.sizeDelta=selected.sizeDelta-new Vector2(24,4);
            label.anchoredPosition=Vector2.zero;
            label.localScale=Vector3.one;
            nameLabel.enableAutoSizing=true;
            nameLabel.fontSizeMin=18;
            nameLabel.fontSizeMax=30;
        }
        layout.room.preserveAspect=false;
        var attributeRect=layout.attribute;
        if(attributeRect)
        {
            attributeRect.pivot=new Vector2(1,1);
            attributeRect.anchorMin=attributeRect.anchorMax=new Vector2(.5f,.5f);
            Vector3 target=infoTopLeft+(infoTopRight-infoTopLeft)*.18f-(infoTopLeft-infoBottomLeft)*.08f;
            attributeRect.position=target;
        }
    }

}
