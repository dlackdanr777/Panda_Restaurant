using UnityEngine;
using UnityEngine.UI;

// One untextured UI mesh. No new materials, textures, masks or layout rebuilds while idle.
[DisallowMultipleComponent]
public sealed class PandaDetailSurface17 : MaskableGraphic
{
    [SerializeField] Color32 _line = new Color32(96, 57, 31, 255);
    [SerializeField] Color32 _paper = new Color32(255, 250, 234, 255);
    [SerializeField] Color32 _wood = new Color32(200, 137, 83, 255);
    [SerializeField] Color32 _staffPaper = new Color32(255, 231, 182, 255);
    PandaDetailPlan17 _plan;
    Rect _full;
    int _kind;
    bool _wallet, _vip;
    static Color32 RGB(byte r, byte g, byte b) => new Color32(r, g, b, 255);

    Rect selection;
    readonly Vector3[] corners = new Vector3[4];

    public void MarkSelection(RectTransform slot)
    {
        Rect next = default;
        if (slot && slot.gameObject.activeInHierarchy && _kind == 0)
        {
            slot.GetWorldCorners(corners);
            var a = rectTransform.InverseTransformPoint(corners[1]);
            var b = rectTransform.InverseTransformPoint(corners[3]);
            var clip = _plan.list;
            next = Rect.MinMaxRect(Mathf.Max(clip.xMin, Mathf.Round(a.x + _plan.width*.5f) - 9),
                Mathf.Max(clip.yMin, Mathf.Round(_plan.height*.5f - a.y) - 10),
                Mathf.Min(clip.xMax, Mathf.Round(b.x + _plan.width*.5f) + 9),
                Mathf.Min(clip.yMax, Mathf.Round(_plan.height*.5f - b.y) + 10));
            if (next.width < 40 || next.height < 40) next = default;
        }
        if (next == selection) return;
        selection = next;
        SetVerticesDirty();
    }

    public void Present(PandaDetailPlan17 plan, Rect full, int kind, bool wallet, bool vip)
    {
        _plan = plan;
        _full = full;
        _kind = kind;
        _wallet = wallet;
        _vip = vip;
        raycastTarget = false;
        enabled = true;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        var p = _plan;
        if (p.width <= 0) return;
        Color32 cream = RGB(255, 239, 205);
        Color32 baseColor = _vip ? RGB(253, 231, 216) :
            _kind == 0 ? RGB(237, 242, 208) : _kind == 1 ? RGB(220, 240, 242) : RGB(255, 235, 192);
        // The shop wallet lives on another Canvas. Do not draw over its four controls.
        Box(mesh, _full.x, 91, _full.width, _full.yMax - 91, baseColor);
        if (_wallet)
        {
            Box(mesh, _full.x, _full.y, _full.width, p.wallet.y - _full.y, cream);
            Box(mesh, _full.x, p.wallet.y, p.wallet.x - _full.x, p.wallet.height, cream);
            Box(mesh, p.wallet.xMax, p.wallet.y, _full.xMax - p.wallet.xMax, p.wallet.height, cream);
            Box(mesh, _full.x, p.wallet.yMax, _full.width, 91 - p.wallet.yMax, cream);
        }
        else Box(mesh, _full.x, _full.y, _full.width, 91 - _full.y, cream);
        Box(mesh, _full.x, 89, _full.width, 8, RGB(189, 130, 83));
        Box(mesh, _full.x, 90, _full.width, 4, _line);
        Round(mesh, new Rect(111, 10, Mathf.Min(242, p.wallet.x - 121), 73), 18, _line);
        Round(mesh, new Rect(114, 13, Mathf.Min(236, p.wallet.x - 127), 67), 16, RGB(142, 85, 48));
        Panel(mesh, p.stage, _kind == 2 ? _staffPaper : RGB(255, 242, 211));
        Panel(mesh, p.card, _kind == 2 ? _wood : _paper);
        if (_kind == 2)
        {
            Round(mesh, p.selector, 14, _paper);
            Round(mesh, p.list, 14, RGB(255, 240, 205));
            for (float x = p.stage.x + 24; x < p.stage.xMax - 20; x += 37)
                Box(mesh, x, p.stage.y + 9, 10, p.stage.height * .49f, RGB(255, 221, 160));
            Round(mesh, new Rect(p.stage.x + 5, p.stage.center.y - 4, p.stage.width - 10, p.stage.height / 2 - 1), 15, _paper);
        }
        else
        {
            float y = p.selector.y - 18;
            Box(mesh, _full.x, y, _full.width, _full.yMax - y, _wood);
            Box(mesh, _full.x, y, _full.width, 4, _line);
            Box(mesh, _full.x, y + 5, _full.width, 5, RGB(255, 210, 142));
            for (float r = y + 84; r < _full.yMax; r += 86)
                Box(mesh, _full.x, r, _full.width, 3, RGB(158, 96, 57));
            Panel(mesh, p.selector, _paper);
            if (_kind == 0 && selection.width > 0)
            {
                Round(mesh, selection, 16, RGB(83, 139, 48));
                Round(mesh, new Rect(selection.x+4,selection.y+4,selection.width-8,selection.height-8),
                    12, RGB(201, 237, 146));
                float x=selection.center.x, checkY=selection.y+1;
                if(checkY-12 >= p.list.yMin)
                {
                    Round(mesh,new Rect(x-12,checkY-12,24,24),12,RGB(67,123,31));
                    for(int i=0;i<6;i++) Box(mesh,x-8+i,checkY-1+i,3,3,Color.white);
                    for(int i=0;i<10;i++) Box(mesh,x-3+i,checkY+4-i,3,3,Color.white);
                }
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
        v.AddVert(new Vector3(x - _plan.width * .5f, _plan.height * .5f - y, 0), c, Vector2.zero);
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
