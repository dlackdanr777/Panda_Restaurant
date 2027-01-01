using UnityEngine;
using UnityEngine.UI;

public sealed class PandaPaper19 : MaskableGraphic
{
    PandaPage19.Plan plan;
    Rect full;
    bool book;
    static Color32 RGB(byte r,byte g,byte b)=>new Color32(r,g,b,255);
    static readonly Color32 _line=RGB(96,57,31);
    public void Paint(PandaPage19.Plan p,Rect all,bool isBook)
    {
        plan=p;full=all;book=isBook;SetVerticesDirty();
    }
    protected override void OnPopulateMesh(VertexHelper v)
    {
        v.Clear();
        if(plan.w<1)return;
        Box(v,full.x,full.y,full.width,full.height,RGB(201,138,85));
        for(float y=95;y<full.yMax;y+=86)
        {
            Box(v,full.x,y,full.width,4,RGB(158,92,53));
            Box(v,full.x,y+4,full.width,3,RGB(239,181,122));
        }
        Box(v,full.x,full.y,full.width,87-full.y,RGB(255,240,204));
        Box(v,full.x,84,full.width,7,_line);
        Rect a=plan.left,b=plan.right;
        if(book)Round(v,new Rect(a.x-10,109,b.xMax-a.x+20,a.height+34),22,RGB(124,69,39));
        Panel(v,a,book?RGB(255,246,222):RGB(251,231,188));
        Panel(v,b,RGB(255,251,234));
        if(book)
        {
            for(int i=0;i<6;i++)
            {
                float y=a.y+45+(a.height-94)*i/5;
                Round(v,new Rect(a.xMax-13,y,54,16),8,_line);
                Round(v,new Rect(a.xMax-10,y+3,48,9),4,RGB(169,202,197));
            }
        }
        else
        {
            Round(v,new Rect(a.center.x-84,105,168,48),12,_line);
            Round(v,new Rect(a.center.x-79,110,158,38),9,RGB(172,134,99));
            for(float x=a.x+20;x<a.xMax-22;x+=16)Box(v,x,a.y+a.height*.76f,9,2,RGB(193,144,90));
        }
    }
    void Panel(VertexHelper v, Rect r, Color32 c)
    {
        Round(v, new Rect(r.x, r.y + 6, r.width, r.height), 22, RGB(145, 90, 51));
        Round(v, r, 22, _line);
        Round(v, new Rect(r.x + 4, r.y + 4, r.width - 8, r.height - 8), 18, c);
    }

    void Point(VertexHelper v, float x, float y, Color32 c)
    {
        v.AddVert(new Vector3(x - plan.w * .5f, plan.h * .5f - y, 0), c, Vector2.zero);
    }

    void Box(VertexHelper v, float x, float y, float w, float h, Color32 c)
    {
        if (w <= 0 || h <= 0) return;
        int k = v.currentVertCount;
        Point(v,x,y,c); Point(v,x+w,y,c); Point(v,x+w,y+h,c); Point(v,x,y+h,c);
        v.AddTriangle(k,k+1,k+2); v.AddTriangle(k,k+2,k+3);
    }

    void Round(VertexHelper v, Rect r, float radius, Color32 c)
    {
        int k = v.currentVertCount;
        Point(v,r.center.x,r.center.y,c);
        for (int corner = 0; corner < 4; corner++)
        {
            float x = corner < 2 ? r.xMax - radius : r.x + radius;
            float y = corner == 0 || corner == 3 ? r.y + radius : r.yMax - radius;
            for (int j = 0; j <= 6; j++)
            {
                float a = (corner - 1 + j / 6f) * (Mathf.PI / 2f);
                int i = v.currentVertCount;
                Point(v,x+Mathf.Cos(a)*radius,y+Mathf.Sin(a)*radius,c);
                if (i > k + 1) v.AddTriangle(k,i-1,i);
            }
        }
        v.AddTriangle(k,v.currentVertCount-1,k+1);
    }
}
