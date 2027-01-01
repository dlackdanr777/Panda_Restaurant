using UnityEngine;
using UnityEngine.UI;

// Bind to Main only. Its parent and its open/close animation remain owned by the shop.
[DefaultExecutionOrder(60),DisallowMultipleComponent]
public sealed class PandaShopLayout18 : MonoBehaviour
{
    public RectTransform root, pages, floor, preview, recipeTitle, description;
    public RectTransform[] tabs, groups, buttons, exits, balances, scrolls, actions, captions;
    public GridLayoutGroup[] grids;
    public Image[] oldPanels;
    public PandaShopSurface18 surface;
    public Canvas owner;
    public struct Plan
    {
        public float w,h,top,cell,barStart,barY,buttonWidth;
        public int tab,columns;
        public Rect left,panel;
    }
    public static bool TryPlan(float width,float height,float canvasWidth,int tab,out Plan p)
    {
        p=default;
        if(!(width>0 && height>0 && canvasWidth>0 && canvasWidth<100000 && tab>=0 && tab<4))return false;
        float ratio=width/height;
        if(!(ratio>=1 && ratio<=3.2f))return false;
        p.w=Mathf.Max(1240,800*ratio);
        p.h=p.w/ratio;
        p.tab=tab;
        float unit=canvasWidth/p.w;
        p.cell=Mathf.Max(148,223/unit);
        bool stack=p.w-4*p.cell<810;
        if(4*p.cell+32>p.w)return false;
        p.barStart=p.w-4*p.cell-(stack?16:106);
        p.barY=stack?97+45/unit:46;
        p.top=stack?p.barY+45/unit+20:118;
        p.buttonWidth=((stack?p.w-106:p.barStart)-194)/4;
        float x=24;
        if(tab==2)
        {
            p.left=new Rect(24,p.top,Mathf.Clamp(p.w*.424f,500,785),p.h-p.top-28);
            x=p.left.xMax+22;
        }
        p.panel=new Rect(x,p.top,p.w-x-24,p.h-p.top-28);
        if(tab==0 || tab==1)
        {
            float widthIn=Mathf.Min(p.w*.89f,1530f);
            float heightIn=Mathf.Min(Mathf.Min(p.h-p.top-69f,676f),.4f*(widthIn-62f)+66f);
            p.panel=new Rect((p.w-widthIn)*.5f,p.top-22f+(p.h-p.top+22f-heightIn)*.5f,widthIn,heightIn);
        }
        p.columns=tab==3?3:tab==2?3:5;
        return p.panel.height>360;
    }

    readonly Vector2[] before=new Vector2[4], last=new Vector2[4];
    bool borrowed,dirty;
    int previous=-1,count;
    Rect safe,screen;
    Vector2 size;
    static readonly Vector2 Mid=new Vector2(.5f,.5f);
    void OnEnable(){dirty=true;}
    void OnDisable(){Release();}
    void Release()
    {
        if(surface)surface.enabled=false;
        if(borrowed)
        {
            for(int i=0;i<4;i++)
                if(balances[i] && balances[i].anchoredPosition==last[i])balances[i].anchoredPosition=before[i];
            borrowed=false;
        }
    }
    static void Set(RectTransform node,Vector2 center,float w,float h,float scale)
    {
        node.anchorMin=node.anchorMax=node.pivot=Mid;
        node.sizeDelta=new Vector2(w,h);
        node.anchoredPosition=center;
        node.localScale=new Vector3(scale,scale,1);
    }
    void LateUpdate()
    {
        if(!surface || !root || !owner || !pages || pages.childCount!=4)return;
        int t=-1;
        for(int i=0;i<4;i++)if(tabs[i].GetSiblingIndex()==3)t=i;
        if(t<0)return;
        Rect b=owner.rootCanvas.pixelRect, s=Screen.safeArea;
        if(b.width<=0 || b.height<=0)return;
        s=Rect.MinMaxRect(Mathf.Max(b.x,s.x),Mathf.Max(b.y,s.y),Mathf.Min(b.xMax,s.xMax),Mathf.Min(b.yMax,s.yMax));
        int n=grids[t].transform.childCount;
        if(!dirty && previous==t && count==n && safe==s && screen==b && size==root.rect.size)return;
        float k=root.rect.width/b.width;
        if(!TryPlan(s.width,s.height,s.width*k,t,out var p))return;
        size=root.rect.size; safe=s; screen=b; count=n; previous=t; dirty=false;
        float u=s.width*k/p.w, m=u/.9f;
        Vector2 offset=(s.center-b.center)*k;
        Vector2 start=new Vector2(-p.w*.5f,p.h*.5f);
        Set(surface.rectTransform,offset,p.w,p.h,u);
        surface.Present(p,new Rect((b.x-s.x)*k/u,(s.yMax-b.yMax)*k/u,b.width*k/u,b.height*k/u));
        surface.enabled=true;
        Set(pages,offset/.9f,p.w,p.h,m);
        for(int j=0;j<2;j++)
        {
            Set(groups[j],offset/.9f,p.w,p.h,m);
            Set(exits[j],offset/.9f+m*(start+new Vector2(p.w-55,-46)),80,80,m*.87f);
        }
        Set(floor,offset/.9f+m*(start+new Vector2(96,-46)),135.44f,66.89f,m);
        for(int i=0;i<4;i++)
        {
            Set(tabs[i],Vector2.zero,p.w,p.h,1);
            if(oldPanels[i])oldPanels[i].enabled=false;
            Vector2 q=start+new Vector2(185+(i+.5f)*p.buttonWidth,-57);
            float bw=p.buttonWidth-6;
            Set(buttons[i],q,bw,68,1);
            Set(buttons[i+4],q,bw,68,1);
            Set(captions[i],q,bw-4,61,1);
            var r=balances[i];
            if(!borrowed)before[i]=r.anchoredPosition;
            last[i]=new Vector2((s.x-b.xMax)*k+(p.barStart+(i+.5f)*p.cell)*u,
                                (s.yMax-b.yMax)*k-p.barY*u);
            r.anchoredPosition=last[i];
        }
        borrowed=true;
        Rect panel=p.panel;
        Vector2 pos=start+new Vector2(panel.center.x,-panel.center.y);
        float w=panel.width-48,h=panel.height-44;
        var grid=grids[t];
        int cols=p.columns;
        Vector2 cell=grid.cellSize;
        bool catalogue=t==0 || t==1;
        float gap=catalogue?Mathf.Max(28,cell.x*.14f):t==2?16:24;
        float scale=Mathf.Min((w-8)/(cols*cell.x+(cols-1)*gap),(h-8)/((t==2?3:2)*(cell.y+gap)-gap));
        float vw=w/scale,vh=h/scale;
        int rows=Mathf.Max(1,(n+cols-1)/cols);
        int top=Mathf.Max(4,Mathf.FloorToInt((vh-rows*cell.y-(rows-1)*gap)*.5f));
        float gx=Mathf.Max(0,(vw-10-cols*cell.x)/(cols-1));
        if(catalogue)
        {
            gx=Mathf.Min(gx,cell.x*.24f);
            vw=Mathf.Min(vw,cols*cell.x+(cols-1)*gx+10);
        }
        Set(scrolls[t],pos,vw,vh,scale);
        var content=(RectTransform)grid.transform;
        if(t==2 || catalogue)content.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,vw);
        grid.constraint=GridLayoutGroup.Constraint.FixedColumnCount;
        grid.constraintCount=cols;
        grid.spacing=new Vector2(gx,gap);
        grid.padding=new RectOffset(4,4,top,4);
        grid.childAlignment=TextAnchor.UpperCenter;
        if(t!=2)return;
        var a=p.left;
        float z=Mathf.Min((a.width-34)/675,(a.height-90)/578);
        Set(recipeTitle,start+new Vector2(a.center.x,-a.y-44),a.width-42,62,1);
        Set(preview,start+new Vector2(a.center.x-45*z,-a.center.y-39+48*z),700,720,z);
        description.anchoredPosition=new Vector2(45,-141);
        for(int i=0;i<actions.Length;i++)actions[i].anchoredPosition=new Vector2(45,-302);
    }
}
