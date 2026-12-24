using System;

/// <summary>
/// Engine independent helpers for HUD number counters (gold, dia, score, tokens).
/// </summary>
internal sealed class HudNumberDisplay
{
    public long Shown { get; private set; }
    public bool HasShown { get; private set; }
    public int AppliedCount { get; private set; }
    public int SkippedCount { get; private set; }

    /// <summary>Returns true only when the text for this value is not already shown.</summary>
    public bool Show(long value)
    {
        if (HasShown && Shown == value)
        {
            SkippedCount++;
            return false;
        }
        Shown = value;
        HasShown = true;
        AppliedCount++;
        return true;
    }

    public void Forget()
    {
        HasShown = false;
    }

    /// <summary>Where a new animation should start so it continues from what is on screen.</summary>
    public long StartFor(long fallbackStart)
    {
        return HasShown ? Shown : fallbackStart;
    }

    /// <summary>Exact 64-bit interpolation. Mathf.Lerp and FloorToInt overflow int and lose precision on large long values.</summary>
    public static long Lerp(long start, long target, float t)
    {
        if (t <= 0f) return start;
        if (t >= 1f) return target;
        return (long)decimal.Floor(start + ((decimal)target - start) * (decimal)t);
    }
}
