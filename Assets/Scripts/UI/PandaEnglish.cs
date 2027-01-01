using System;
using System.Globalization;
using TMPro;
using UnityEngine;

// Display-only bindings. Raw model names, identifiers and numeric values remain unchanged.
public static class PandaEnglish
{
    public static string SourceKey(string context, string korean)
    {
        unchecked
        {
            uint hash = 2166136261;
            foreach (char value in korean ?? string.Empty) { hash ^= value; hash *= 16777619; }
            return "source." + context + "." + hash.ToString("x8", CultureInfo.InvariantCulture);
        }
    }
    public static string SourceText(string context, string korean) => Text(SourceKey(context, korean), korean);
    public static PandaLocalizedLabel BindSource(TMP_Text target, string context, string korean)
        => Bind(target, context, SourceKey(context, korean), korean);

    public static void Clear(TMP_Text target, string value = "")
    {
        if (!target) return;
        var resolver = target.GetComponent<PandaEnglishResolver>();
        if (resolver) resolver.Unbind();
        var label = target.GetComponent<PandaLocalizedLabel>();
        if (label) label.Unbind();
        target.text = value ?? string.Empty;
    }

    public static string ChallengeText(ChallengeData data)
    {
        if (data == null) return Text("challenge.none", "현재 메인 과제가 없습니다.");
        string id = data.Id ?? string.Empty;
        if (id.StartsWith("AllTimeRepeatCoin", StringComparison.Ordinal) && data is Type11ChallengeData coins)
            return Format("challenge.repeat.coins", "누적 코인 수익 {0} 달성", Utility.ConvertToMoney(coins.MoneyCount));
        if (id.StartsWith("AllTimeRepeatVisit", StringComparison.Ordinal) && data is Type09ChallengeData guests)
            return Format("challenge.repeat.visits", "누적 방문 손님 {0}명 달성", Utility.ConvertToMoney(guests.CustomerCount));
        if (id.StartsWith("AllTimeRepeatScore", StringComparison.Ordinal) && data is Type08ChallengeData rating)
            return Format("challenge.repeat.rating", "누적 평점 {0} 달성", Utility.ConvertToMoney(rating.Rank));
        if (id.StartsWith("AllTimeRepeatGatcha", StringComparison.Ordinal) && data is Type25ChallengeData draws)
            return Format("challenge.repeat.draws", "누적 캡슐 머신 사용 {0}회 달성", Utility.ConvertToMoney(draws.Count));
        return DataText("challenge", data.Id, "description", data.Description);
    }

    public static string DataKey(string kind, object id, string field)
        => "data." + kind + "." + Convert.ToString(id, CultureInfo.InvariantCulture) + "." + field;

    public static string DataText(string kind, object id, string field, string korean)
        => PandaLocale.Text(DataKey(kind, id, field), korean);

    public static string Text(string key, string korean) => PandaLocale.Text(key, korean);
    public static string Format(string key, string korean, params object[] args) => PandaLocale.Format(key, korean, args);

    public static PandaLocalizedLabel Bind(TMP_Text target, string dataId, string key, string korean, params object[] args)
    {
        if (!target) return null;
        var resolver = target.GetComponent<PandaEnglishResolver>();
        if (resolver) resolver.Unbind();
        var label = target.GetComponent<PandaLocalizedLabel>();
        if (!label) label = target.gameObject.AddComponent<PandaLocalizedLabel>();
        label.enabled = true;
        label.Bind(target, key);
        label.SetContent(dataId, key, korean, args);
        return label;
    }

    public static PandaLocalizedLabel BindData(TMP_Text target, string kind, object id, string field, string korean, params object[] args)
        => Bind(target, kind + ":" + Convert.ToString(id, CultureInfo.InvariantCulture), DataKey(kind, id, field), korean, args);

    // For pure display builders with language-dependent arguments (for example equipment effects).
    // The delegate retains the current model and its explicit template keys, never a rendered source string.
    public static PandaEnglishResolver BindResolver(TMP_Text target, string dataId, Func<string> display)
    {
        if (!target) return null;
        var label = target.GetComponent<PandaLocalizedLabel>();
        var font = label ? label.OriginalFont : target.font;
        var material = label ? label.OriginalMaterial : target.fontSharedMaterial;
        if (label) label.Unbind();
        var resolver = target.GetComponent<PandaEnglishResolver>();
        if (!resolver) resolver = target.gameObject.AddComponent<PandaEnglishResolver>();
        resolver.Bind(target, dataId, display, font, material);
        return resolver;
    }
}
