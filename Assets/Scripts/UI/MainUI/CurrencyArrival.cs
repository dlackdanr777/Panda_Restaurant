using UnityEngine;

// No balances, transaction state, or pool ownership. The host owns each flight.
internal static class CurrencyArrival
{
    // Muks.Tween.OutQuad implements t*t in this project.
    internal static float Rise(float distance, int index, bool gem)
    {
        float fraction = (gem ? .135f : .18f) + (index % 3) * .027f;
        return Mathf.Max(0f, distance) * fraction;
    }

    internal static float Duration(float seconds, int index)
    {
        int slot = Mathf.Max(0, index);
        return Mathf.Max(.08f, seconds) + Mathf.Min(8, slot) * .027f + Mathf.Max(0, slot - 8) * .009f;
    }

    internal static bool Ready(double now, double last, double interval)
    {
        return now < last || now - last >= interval;
    }

    internal static void RingHall(ERestaurantFloorType floor)
    {
        try
        {
            var sound = SoundManager.TryGetExistingInstance();
            if (sound == null) return;
            var type = UserInfo.IsFirstTutorialClear ? sound.GetHallEffectType(floor, RestaurantType.Hall) : EffectType.UI;
            sound.PlayCurrencyLanding(false, type, null);
        }
        catch (System.Exception ex) { Debug.LogException(ex); }
    }

    internal static void Ring(bool gem, EffectType type, AudioClip fallback = null)
    {
        try
        {
            var sound = SoundManager.TryGetExistingInstance();
            if (sound != null) sound.PlayCurrencyLanding(gem, type, fallback);
        }
        catch (System.Exception ex) { Debug.LogException(ex); }
    }
}
