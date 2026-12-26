#if UNITY_EDITOR
using System;
using System.IO;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;

// Opt-in only. No screenshots, label contents, account names or hierarchy paths on disk.
internal static class PandaTypeSnapshot
{
    [MenuItem("Tools/Panda Restaurant/Typography/Before CSV")]
    static void Before() => Write("before");
    [MenuItem("Tools/Panda Restaurant/Typography/After CSV")]
    static void After() => Write("after");
    static string Id(Transform item)
    {
        var a = new StringBuilder();
        for (var t = item; t; t = t.parent) a.Append('/').Append(t.GetSiblingIndex());
        return Hash128.Compute(item.gameObject.scene.path+a.ToString()).ToString();
    }
    static void Write(string phase)
    {
        if (!EditorApplication.isPlaying || EditorApplication.isCompiling || EditorApplication.isUpdating)
            throw new InvalidOperationException("Use a stable offline Play frame after layout.");
        var csv = new StringBuilder("id,screenW,screenH,width,height,fontSize,min,max,auto,align,rgba,lines,characters,overflow,truncated,fontId\n");
        int n = 0, risk = 0;
        foreach (var t in UnityEngine.Object.FindObjectsByType<TextMeshProUGUI>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (!t || !t.isActiveAndEnabled || !t.canvas || !t.canvas.isActiveAndEnabled || t.canvasRenderer.cull ||
                t.canvasRenderer.GetInheritedAlpha() <= .001f || !t.gameObject.scene.isLoaded || t.textInfo.characterCount == 0) continue;
            var r = t.rectTransform.rect;
            bool overflow = t.isTextOverflowing;
            if (overflow || t.isTextTruncated) risk++;
            string font = t.font ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(t.font)) : "";
            csv.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "{0},{1},{2},{3:F2},{4:F2},{5:F2},{6:F2},{7:F2},{8},{9},{10},{11},{12},{13},{14},{15}",
                Id(t.transform), Screen.width, Screen.height,r.width,r.height,t.fontSize,t.fontSizeMin,t.fontSizeMax,
                t.enableAutoSizing,(int)t.alignment,ColorUtility.ToHtmlStringRGBA(t.color),t.textInfo.lineCount,
                t.textInfo.characterCount,overflow,t.isTextTruncated,font));
            n++;
        }
        if (n == 0) throw new InvalidOperationException("No visible TMP UI samples.");
        const string dir = "Logs/PandaTypography";
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir,phase+"-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff")+".csv");
        File.WriteAllText(path,csv.ToString(),new UTF8Encoding(true));
        Debug.Log("PANDA_TYPE_CAPTURE "+path+" rows="+n+" review="+risk);
    }
}
#endif
