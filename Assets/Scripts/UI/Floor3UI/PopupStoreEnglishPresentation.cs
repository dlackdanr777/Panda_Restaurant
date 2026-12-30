using TMPro;

// Only the six verified ordinary admission/claim/reward captions use this adapter.
public static class PopupStoreEnglishPresentation
{
    public static string Text(string korean) => string.IsNullOrEmpty(korean)
        ? korean ?? string.Empty : PandaEnglish.SourceText("popupstore.status", korean);

    public static void Bind(TMP_Text target, string korean)
    {
        if (string.IsNullOrEmpty(korean)) PandaEnglish.Clear(target);
        else PandaEnglish.BindResolver(target, "popupstore.status", () => Text(korean));
    }
}
