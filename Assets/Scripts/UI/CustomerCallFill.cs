/// <summary>Fill amount of the customer call button, safe for any total tab count.</summary>
internal static class CustomerCallFill
{
    private const float BaseFill = 0.275f;
    private const float Range = 0.725f;

    /// <summary>Same curve as before (0.275 + ratio * 0.725), but a total of 0 or 1 can no longer divide by zero.</summary>
    public static float Compute(int tabCount, int totalTabCount)
    {
        if (totalTabCount <= 0) return 0f;
        if (tabCount <= 0) return BaseFill;

        int steps = totalTabCount - 1;
        if (steps <= 0) return BaseFill;

        float ratio = (float)tabCount / steps;
        if (float.IsNaN(ratio) || float.IsInfinity(ratio)) return BaseFill;

        float value = BaseFill + ratio * Range;
        return value < 0f ? 0f : (value > 1f ? 1f : value);
    }
}
