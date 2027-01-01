using UnityEngine;

// Top-left origin. All distances are in design units inside the safe part of the Canvas.
public struct PandaDetailPlan17
{
    public float width, height;
    public Rect stage, card, list, selector, wallet;
    public int columns, rows;
    public const float CellWidth = 167.873f, CellHeight = 175.3194f;
    public const float Gap = 18f, Padding = 22f;
    public float gridScale, stride, viewport, inset;

    public static bool TryPlan(float safeWidth, float safeHeight, bool staff, out PandaDetailPlan17 p)
    {
        p = default;
        if (!(safeWidth > 0 && safeHeight > 0) || float.IsInfinity(safeWidth) || float.IsInfinity(safeHeight))
            return false;
        float ratio = safeWidth / safeHeight;
        if (ratio < 1.0f || ratio > 3.2f) return false;
        float w = Mathf.Max(1240f, 800f * ratio);
        float h = w / ratio;
        p.width = w;
        p.height = h;
        float pad = w < 1400 ? 22 : 28;
        const float top = 114, gap = 22;
        float inner = w - 2 * pad;
        float walletWidth = Mathf.Min(820, w - 455);
        p.wallet = new Rect(w - pad - 91 - walletWidth, 5, walletWidth, 84);
        if (staff)
        {
            float left = (inner - gap) * Mathf.Clamp(0.414f + 0.000102f * (1600 - w), .399f, .447f);
            p.stage = new Rect(pad, top, left, h - top - 32);
            p.card = new Rect(pad + left + gap, top, inner - left - gap, p.stage.height);
            p.selector = new Rect(p.card.x + 16, top + 12, p.card.width - 32, 84);
            p.list = new Rect(p.card.x + 16, top + 100, p.card.width - 32, p.card.height - 116);
            p.columns = ratio < 1.55f ? 2 : 3;
            p.rows = 6 / p.columns;
            float minWidth = p.columns * CellWidth + (p.columns - 1) * Gap + 2 * Padding;
            float minHeight = p.rows * CellHeight + (p.rows - 1) * Gap + 2 * Padding;
            p.gridScale = Mathf.Min(p.list.width / minWidth, p.list.height / minHeight);
            p.stride = CellHeight + Gap;
            p.viewport = p.list.height / p.gridScale;
            p.inset = Padding;
        }
        else
        {
            float band = h > 850 ? 279 : 261;
            float panelWidth = Mathf.Clamp(w * .4f, 550, 675);
            p.stage = new Rect(pad, top, inner - gap - panelWidth, h - band - top - 26);
            p.card = new Rect(p.stage.xMax + gap, top, panelWidth, p.stage.height);
            p.selector = new Rect(pad, h - band + 18, w > 1500 ? 204 : 178, band - 43);
            p.list = new Rect(p.selector.xMax + 14, p.selector.y, w - pad - p.selector.xMax - 14, p.selector.height);
            p.columns = w < 1335 ? 4 : w >= 1750 ? 6 : 5;
            p.rows = 1;
            float minWidth = p.columns * CellWidth + (p.columns - 1) * Gap + 2 * Padding;
            p.gridScale = Mathf.Min(p.list.width / minWidth, p.list.height / (CellHeight + 2 * Padding));
            p.viewport = p.list.width / p.gridScale;
            p.stride = (p.viewport - 2 * Padding - CellWidth) / (p.columns - 1);
            p.inset = Padding;
        }
        return p.gridScale > 0;
    }

    public void FitWallet(float canvasUnitsPerDesignUnit)
    {
        if (canvasUnitsPerDesignUnit <= 0f) return;
        float expanded = Mathf.Min(wallet.x, wallet.xMax - 4f * 256f / canvasUnitsPerDesignUnit);
        float origin = Mathf.Max(319f, expanded);
        wallet = new Rect(origin, 2, wallet.xMax - origin, 87);
    }

    // Move only enough to expose the selected cell. Never change which record is selected.
    public float Reveal(int index, float current, float extent, bool staff)
    {
        if (index < 0) return current;
        float start = (staff ? index / columns : index) * stride;
        float end = start + (staff ? CellHeight : CellWidth) + 2 * inset;
        float next = start < current ? start : end > current + viewport ? end - viewport : current;
        return Mathf.Clamp(next, 0f, Mathf.Max(0, extent - viewport));
    }
}
