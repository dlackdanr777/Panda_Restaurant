using UnityEngine;
using UnityEngine.UI;
using TMPro;

// The animated root stays under the screen controller. Author all references in Stage1.
[DefaultExecutionOrder(-30), DisallowMultipleComponent]
public sealed class PandaPage19 : MonoBehaviour
{
    public enum Page { Book, Quests, MainQuest }
    public Page page;
    public Canvas canvas;
    public RectTransform motion, sheet, title, close, skin, illustration, summary;
    public RectTransform[] buttons, indicators, details, lists, wallets, actions, reward;
    public Image[] legacy;
    public PandaPaper19 paper;
    public TMP_Text summaryLabel;
    public UIChallengeTab[] sources;
    public RectTransform description;
    public Vector2 restingOffset;
    public Vector2 authoredScale=Vector2.one;
    [Range(.35f,.49f)] public float bookShare=.416f;
    [Range(.24f,.35f)] public float questShare=.281f;
    [Range(12,40)] public float margin=26;
    [System.Serializable] public class Shape
    {
        public RectTransform node;
        public Vector2 natural;
        public Vector3 scale;
    }
    public Shape[] calibrated;

    public struct Plan
    {
        public float w,h;
        public Rect left,right;
        public static bool Make(float width,float height,float fraction,float pad,out Plan p)
        {
            p=default;
            if(!(width>0 && height>0 && width/height>=1 && width/height<=3.2f))return false;
            p.w=Mathf.Max(1240,800*width/height);
            p.h=p.w*height/width;
            float spine=p.w*fraction;
            p.left=Rect.MinMaxRect(pad,124,spine-14,p.h-36);
            p.right=Rect.MinMaxRect(spine+14,124,p.w-pad,p.h-36);
            return p.left.width>220 && p.right.width>450;
        }
    }

    readonly Vector2[] tabOffsets=new Vector2[3];
    Rect lastSafe,lastCanvas;
    Vector2 lastSize;
    bool dirty=true;
    int previous=-1,shown=-1,finished=-1;
    void OnEnable(){dirty=true;}
    void OnDisable()
    {
        if(paper)paper.enabled=false;
        dirty=true;
    }
    void LateUpdate()
    {
        if(!motion || !paper || !canvas || !motion.gameObject.activeInHierarchy)return;
        Rect b=canvas.rootCanvas.pixelRect;
        Rect s=Screen.safeArea;
        if(b.width<=0 || b.height<=0)return;
        s=Rect.MinMaxRect(Mathf.Max(b.x,s.x),Mathf.Max(b.y,s.y),Mathf.Min(b.xMax,s.xMax),Mathf.Min(b.yMax,s.yMax));
        var parent=(RectTransform)motion.parent;
        int selected=0;
        for(int i=0;i<indicators.Length;i++)
            if(indicators[i] && indicators[i].gameObject.activeInHierarchy){selected=i;break;}
        if(page==Page.Quests && summaryLabel && sources.Length==3 && sources[selected])
        {
            int total=sources[selected].R19Total,ready=sources[selected].R19Finished;
            if(total!=shown || ready!=finished || dirty)
            {
                shown=total;finished=ready;
                summaryLabel.SetText("{0} / {1}",(float)ready,(float)total);
            }
        }
        if(page==Page.Book && !dirty)
            for(int i=0;i<buttons.Length;i++)
                if(tabOffsets[i]!=buttons[i].anchoredPosition){dirty=true;break;}
        if(!dirty && lastSafe==s && lastCanvas==b && previous==selected && parent.rect.size==lastSize)return;
        bool book=page==Page.Book;
        if(!Plan.Make(s.width,s.height,book?bookShare:questShare,margin,out Plan p))return;
        var root=(RectTransform)canvas.rootCanvas.transform;
        Vector3 local=parent.InverseTransformVector(root.TransformVector(Vector3.right*root.rect.width/b.width));
        float unit=Mathf.Abs(local.x)*s.width/p.w;
        if(unit<=0 || authoredScale.x<=0 || authoredScale.y<=0)return;
        Vector2 safeOffset=(s.center-b.center)*Mathf.Abs(local.x);
        Vector2 rootCenter=parent.InverseTransformPoint(root.TransformPoint(root.rect.center));
        Vector2 rest=(Vector2)motion.localPosition+restingOffset-motion.anchoredPosition;
        if(!book)rest=motion.localPosition;
        Vector2 anchor=rootCenter+safeOffset-rest;
        sheet.localPosition=new Vector3(anchor.x/authoredScale.x,anchor.y/authoredScale.y,0);
        sheet.localScale=new Vector3(unit/authoredScale.x,unit/authoredScale.y,1);
        sheet.sizeDelta=new Vector2(p.w,p.h);
        paper.enabled=true;
        paper.Paint(p,new Rect((b.x-s.x)*p.w/s.width,(s.yMax-b.yMax)*p.w/s.width,b.width*p.w/s.width,b.height*p.w/s.width),book);
        foreach(var image in legacy)if(image)image.enabled=false;
        Place(close,new Rect(p.w-93,6,78,76),p);
        Place(title,new Rect(24,7,page==Page.MainQuest?440:225,72),p);
        float span=Mathf.Min(212,(p.w-(book?360:740))/3);
        for(int i=0;i<buttons.Length;i++)
            Place(buttons[i],new Rect(258+i*span,selected==i?12:21,span-6,selected==i?73:64),p,true);
        for(int i=0;i<buttons.Length;i++)tabOffsets[i]=buttons[i].anchoredPosition;
        Rect left=Inset(p.left,22),right=Inset(p.right,20);
        if(book)
        {
            foreach(var view in details)Place(view,left,p);
            foreach(var list in lists)Place(list,right,p,false,true);
            Place(skin,right,p);
        }
        else
        {
            float cell=Mathf.Min(208,(p.w-115-(buttons.Length==0?470:258+span*3))/Mathf.Max(1,wallets.Length));
            for(int i=0;i<wallets.Length;i++)Place(wallets[i],new Rect(p.w-105-(wallets.Length-i)*cell,10,cell-10,64),p);
            Place(illustration,new Rect(left.x,left.y+left.height*.16f,left.width,left.height*.58f),p);
            Place(summary,new Rect(left.x,left.y+left.height*.77f,left.width,left.height*.16f),p,true);
            foreach(var list in lists)Place(list,right,p,false,true);
            if(page==Page.MainQuest)
            {
                Place(description,new Rect(right.x+20,right.y+22,right.width-40,right.height*.39f),p,true);
                for(int i=0;i<reward.Length;i++)Place(reward[i],new Rect(right.center.x+(i==0? -40:-136),right.y+right.height*.5f,i==0?194:82,80),p);
                foreach(var node in actions)Place(node,new Rect(right.center.x-176,right.y+right.height*.74f,352,right.height*.185f),p);
            }
        }
        dirty=false;previous=selected;lastSafe=s;lastCanvas=b;lastSize=parent.rect.size;
    }
    static Rect Inset(Rect r,float d)=>new Rect(r.x+d,r.y+d,r.width-2*d,r.height-2*d);

    // Preserve the original grid width and the virtualizer's cell metrics. Only expand
    // the vertical viewport. Do not touch content offsets or a recycled row.
    void Place(RectTransform t,Rect region,Plan p,bool stretch=false,bool scroll=false)
    {
        if(!t)return;
        Shape shape=null;
        foreach(var c in calibrated)if(c.node==t){shape=c;break;}
        if(shape==null)return;
        var parent=(RectTransform)t.parent;
        Vector2 mid=region.center;
        Vector3 dst=parent.InverseTransformPoint(sheet.TransformPoint(new Vector3(mid.x-p.w*.5f,p.h*.5f-mid.y,0)));
        float dx=parent.InverseTransformVector(sheet.TransformVector(Vector3.right)).magnitude;
        float dy=parent.InverseTransformVector(sheet.TransformVector(Vector3.up)).magnitude;
        if(dx<.0001f || dy<.0001f || dx>100 || dy>100){return;}
        float w=region.width*dx,h=region.height*dy;
        float sx=Mathf.Abs(shape.scale.x),sy=Mathf.Abs(shape.scale.y);
        if(sx<.0001f || sy<.0001f)return;
        if(stretch)
        {
            t.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,w/sx);
            t.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,h/sy);
        }
        else
        {
            float factor=w/(shape.natural.x*sx);
            if(scroll)
            {
                factor=Mathf.Min(factor,h/(shape.natural.y*sy*.81f));
                t.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,shape.natural.x);
                t.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,h/(sy*factor));
            }
            else
            {
                factor=Mathf.Min(factor,h/(shape.natural.y*sy));
                t.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,shape.natural.x);
                t.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,shape.natural.y);
            }
            t.localScale=new Vector3(shape.scale.x*factor,shape.scale.y*factor,shape.scale.z);
        }
        var offset=Vector3.Scale(t.rect.center,t.localScale);
        t.localPosition=new Vector3(dst.x-offset.x,dst.y-offset.y,t.localPosition.z);
    }
}
