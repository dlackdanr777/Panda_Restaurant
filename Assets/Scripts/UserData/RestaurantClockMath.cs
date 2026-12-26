using System;

public static class RestaurantClockMath
{
    public static int ElapsedSeconds(TimeSpan difference)
    {
        long seconds = difference.Ticks / TimeSpan.TicksPerSecond;
        return seconds <= 0 ? 0 : (int)Math.Min(seconds, int.MaxValue);
    }

    public static int RemainingSeconds(int saved, int elapsed)
    {
        int consumed = Math.Max(0, elapsed);
        return saved <= consumed ? 0 : saved - consumed;
    }

    public static float CookingSeconds(float seconds)
    {
        if (float.IsNaN(seconds)) return 0.5f;
        return Math.Max(0.5f, Math.Min(seconds, 100000f));
    }
}
