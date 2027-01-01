using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class PandaShopSurface18 : MaskableGraphic
{
    static Color32 RGB(byte r,byte g,byte b) => new Color32(r,g,b,255);
    static readonly Color32 _line=RGB(96,57,31);
    PandaShopLayout18.Plan plan;
    Rect full;
    public void Present(PandaShopLayout18.Plan p, Rect bounds)
    {
        plan=p;
        full=bounds;
        SetVerticesDirty();
    }
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        if(plan.w<=0) return;
        Box(mesh,full.x,full.y,full.width,full.height,
            plan.tab==0?RGB(228,239,208):plan.tab==1?RGB(215,237,244):RGB(255,230,194));
        Box(mesh,full.x,full.y,full.width,plan.top-24-full.y,RGB(255,240,207));
        Box(mesh,full.x,plan.top-26,full.width,6,RGB(186,119,71));
        Box(mesh,full.x,plan.top-28,full.width,4,_line);
        if(plan.tab==0 || plan.tab==1)
        {
            Panel(mesh,plan.panel,RGB(237,200,151));
            return;
        }
        if(plan.tab==2)
        {
            Panel(mesh,plan.left,RGB(255,243,211));
            Panel(mesh,plan.panel,RGB(255,250,235));
        }
        else
        {
            Rect r=plan.panel;
            Panel(mesh,r,RGB(206,142,87));
            for(float y=r.y+89;y<r.yMax-16;y+=90)
            {
                Box(mesh,r.x+6,y,r.width-12,3,RGB(176,107,62));
                Box(mesh,r.x+6,y+3,r.width-12,2,RGB(238,177,113));
            }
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
