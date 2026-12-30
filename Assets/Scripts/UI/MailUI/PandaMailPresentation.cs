using BackEnd;
using TMPro;

// Canonical roles and reward aliases stay separate from translated display strings.
public static class PandaMailPresentation
{
    public enum SenderRole { Other, Administration }
    public enum CurrencyKind { Other, Diamonds, Coins }

    public static SenderRole Role(PostType type, string author)
        => type == PostType.Coupon || author == "운영자" || author == "운영팀"
            ? SenderRole.Administration : SenderRole.Other;

    // Preserve the exact aliases accepted by the original two mail icon presenters.
    public static CurrencyKind Currency(string id)
        => id == "Dia" || id == "다이아" ? CurrencyKind.Diamonds
            : id == "Gold" || id == "코인" ? CurrencyKind.Coins : CurrencyKind.Other;

    public static string FixedSender(string author)
        => author == "운영자" || author == "운영팀"
            ? PandaEnglish.Text("mail.sender.administration", author) : author;

    // The caller snapshots a database name during its normal data update; language events only resolve keys.
    public static void BindSender(TMP_Text target, string author, string sourceName = null)
    {
        if (string.IsNullOrEmpty(author)) { PandaEnglish.Clear(target, author); return; }
        string kind = author.StartsWith("STAFF", System.StringComparison.OrdinalIgnoreCase) ? "staff"
            : author.StartsWith("CUSTOMER", System.StringComparison.OrdinalIgnoreCase) ? "customer" : null;
        if (kind != null) PandaEnglish.BindData(target, kind, author, "name", sourceName ?? author);
        else PandaEnglish.BindResolver(target, "mail.sender:" + author, () => FixedSender(author));
    }

    public static string Status(string korean) => string.IsNullOrEmpty(korean) ? string.Empty : PandaEnglish.SourceText("mail.status", korean);
    static readonly string[] ErrorPrefixes =
    {
        "원래 Stage 확인 실패: ",
        "우편 전체 보상 사전 확인 실패: ",
        "우편 전송 이후 처리 예외: ",
        "우편 사전 확인 실패: ",
        "전송 시작 후 예외: ",
        "전송 전 우편 확인 예외: ",
        "우편 처리 중 예외: ",
        "항목 적용 결과 확인 필요: ",
        "보상/완료 처리 예외: ",
    };

    public static string Error(string korean)
    {
        if (string.IsNullOrEmpty(korean)) return string.Empty;
        foreach (string prefix in ErrorPrefixes)
            if (korean.StartsWith(prefix, System.StringComparison.Ordinal))
            {
                string source = prefix + "{0}";
                return PandaEnglish.Format(PandaEnglish.SourceKey("mail.error", source), source, Error(korean.Substring(prefix.Length)));
            }
        return PandaEnglish.SourceText("mail.error", korean);
    }
}
