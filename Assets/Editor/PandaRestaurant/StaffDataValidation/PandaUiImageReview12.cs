#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public static class PandaUiImageReview12
{
    const string Root = "Logs/PandaUI12";
    const string Menu = "Tools/Panda Restaurant/UI Detail R12/";

    static string Folder()
    {
        string path = Root + "/" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff") + "_"
            + Guid.NewGuid().ToString("N").Substring(0, 6);
        Directory.CreateDirectory(path);
        return path;
    }

    static string Row(params object[] cells) => string.Join("\t", cells.Select(c =>
        (Convert.ToString(c, CultureInfo.InvariantCulture) ?? string.Empty)
            .Replace("\t", " ").Replace("\r", " ").Replace("\n", " ")));

    static string Rel(Transform transform, Transform root)
    {
        string name = transform.GetSiblingIndex().ToString();
        while (transform != root && transform.parent)
        {
            transform = transform.parent;
            name = transform.GetSiblingIndex() + "/" + name;
        }
        return name;
    }

    [MenuItem(Menu + "1 Capture selected Canvas")]
    static void Capture()
    {
        var go = Selection.activeGameObject;
        if (!EditorApplication.isPlaying || !go || !go.scene.IsValid() || !go.activeInHierarchy)
            throw new InvalidOperationException("Select a live UI root in offline Play.");
        string dir = Folder();
        var corners = new Vector3[4];
        using (var writer = new StreamWriter(dir + "/screen.tsv"))
        {
            writer.WriteLine("index\tpath\tguid\tfileId\tmode\tscreenW\tscreenH\twidth\theight\tspriteW\tspriteH\tmaxRatio\tfilter\tpacked\tformat\tX\tY\tW\tH\ttexW\ttexH\tflags");
            foreach (var graphic in go.GetComponentsInChildren<Graphic>(false))
            {
                if (!graphic.isActiveAndEnabled || !graphic.canvas || !(graphic is Image || graphic is RawImage)) continue;
                var image = graphic as Image;
                Sprite sprite = image ? image.overrideSprite : null;
                Texture texture = sprite ? sprite.texture : graphic.mainTexture;
                Object source = sprite ? (Object)sprite : texture;
                string path = AssetDatabase.GetAssetPath(source);
                string guid = string.Empty;
                long fileId = 0;
                if (source) AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source, out guid, out fileId);
                var canvas = graphic.canvas.rootCanvas;
                Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                graphic.rectTransform.GetWorldCorners(corners);
                for (int index = 0; index < 4; index++)
                    corners[index] = RectTransformUtility.WorldToScreenPoint(camera, corners[index]);
                float width = Vector2.Distance(corners[0], corners[3]);
                float height = Vector2.Distance(corners[0], corners[1]);
                Rect rect = sprite ? sprite.rect : new Rect(0, 0, texture ? texture.width : 0, texture ? texture.height : 0);
                bool simple = image && sprite && image.type == Image.Type.Simple && !image.useSpriteMesh
                    && (canvas.renderMode == RenderMode.ScreenSpaceOverlay || camera);
                float ratio = simple && rect.width > 0 && rect.height > 0
                    ? (image.preserveAspect ? Mathf.Min(width / rect.width, height / rect.height)
                        : Mathf.Max(width / rect.width, height / rect.height))
                    : -1f;
                string flags = (graphic.canvasRenderer.cull ? "CULLED " : string.Empty)
                    + (graphic.color.a <= 0 ? "ALPHA0 " : string.Empty)
                    + (ratio < 0 ? "MANUAL " : ratio > 1.25f ? "CHECK_SCALE " : string.Empty)
                    + (string.IsNullOrEmpty(path) ? "RUNTIME_OR_EMPTY" : string.Empty);
                writer.WriteLine(Row(Rel(graphic.transform, go.transform), path, guid, fileId,
                    image ? image.type.ToString() : "Raw", Screen.width, Screen.height, width, height,
                    rect.width, rect.height, ratio, texture ? texture.filterMode.ToString() : string.Empty,
                    sprite && sprite.packed, texture ? texture.graphicsFormat.ToString() : string.Empty,
                    rect.x, rect.y, rect.width, rect.height, texture ? texture.width : 0,
                    texture ? texture.height : 0, flags));
            }
        }
        Debug.Log("R12 screen: " + dir);
    }

    [MenuItem(Menu + "2 Index direct references in Edit Mode")]
    static void Index() => RunIndex(true);

    public static string RunIndex() => RunIndex(false);

    static string RunIndex(bool showProgress)
    {
        Idle();
        var all = AssetDatabase.GetAllAssetPaths().Where(path => path.StartsWith("Assets/", StringComparison.Ordinal)
            && !AssetDatabase.IsValidFolder(path)).OrderBy(path => path).ToArray();
        string dir = Folder();
        try
        {
            using (var writer = new StreamWriter(dir + "/refs.tmp"))
            {
                writer.WriteLine("image\towner");
                for (int index = 0; index < all.Length; index++)
                {
                    if (showProgress && index % 64 == 0
                        && EditorUtility.DisplayCancelableProgressBar("UI image references", all[index], (float)index / all.Length))
                        throw new OperationCanceledException();
                    foreach (string dependency in AssetDatabase.GetDependencies(all[index], false))
                        if (dependency != all[index] && AssetImporter.GetAtPath(dependency) is TextureImporter)
                            writer.WriteLine(Row(dependency, all[index]));
                }
            }
            File.Move(dir + "/refs.tmp", dir + "/refs.tsv");
            Debug.Log("R12 references: " + dir);
            return dir;
        }
        finally
        {
            if (showProgress) EditorUtility.ClearProgressBar();
        }
    }

    static void Idle()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling
            || EditorApplication.isUpdating
            || UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty)
            throw new InvalidOperationException("Wait for a clean, idle Editor.");
    }

    [MenuItem(Menu + "3 Move one reviewed UI texture")]
    static void Move()
    {
        Idle();
        var selected = Selection.activeObject as Texture2D;
        if (!selected) throw new InvalidOperationException("Select one source texture.");
        string sourcePath = AssetDatabase.GetAssetPath(selected);
        string plan = Root + "/reviewed.tsv";
        string[] line = File.ReadLines(plan).Skip(1).Select(value => value.Split('\t'))
            .Single(cells => cells.Length == 6 && cells[1] == sourcePath);
        string guid = line[0];
        string group = line[2];
        string target = "Assets/Art/UI/" + group;
        var importer = AssetImporter.GetAtPath(sourcePath) as TextureImporter;
        if (!importer || !sourcePath.StartsWith("Assets/", StringComparison.Ordinal)
            || !sourcePath.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
            || importer.textureType != TextureImporterType.Sprite
            || importer.spriteImportMode != SpriteImportMode.Single
            || sourcePath.Split('/').Any(value => new[] {
                "resources", "editor", "streamingassets", "plugins", "packages", "addressableassetsdata", "gizmos"
            }.Contains(value.ToLowerInvariant()))
            || !new[] { "Shared", "Recipe", "Furniture", "Kitchen", "Staff", "Gacha", "Quarantine" }.Contains(group)
            || guid != AssetDatabase.AssetPathToGUID(sourcePath) || line[3] != "REVIEWED_UI_ONLY"
            || string.IsNullOrWhiteSpace(line[4]) || line[5] != Hash(sourcePath)
            || !AssetDatabase.IsValidFolder(target) || !AssetDatabase.IsOpenForEdit(sourcePath))
            throw new InvalidOperationException("Invalid plan, stale hash, protected source or missing target folder.");
        string destination = target + "/" + Path.GetFileName(sourcePath);
        string error = AssetDatabase.ValidateMoveAsset(sourcePath, destination);
        if (File.Exists(destination) || File.Exists(destination + ".meta") || !string.IsNullOrEmpty(error))
            throw new InvalidOperationException("Cannot move: " + error);
        if (!EditorUtility.DisplayDialog("R12 reviewed UI", sourcePath + " → " + destination + "\n" + line[4],
            "Move", "Cancel")) return;
        string log = Root + "/moves.tsv";
        File.AppendAllText(log, Row("BEGIN", guid, sourcePath, destination) + "\n");
        error = AssetDatabase.MoveAsset(sourcePath, destination);
        if (!string.IsNullOrEmpty(error) || guid != AssetDatabase.AssetPathToGUID(destination)
            || Hash(destination) != line[5])
            throw new InvalidOperationException("Check move before continuing: " + error);
        File.AppendAllText(log, Row("OK", guid, sourcePath, destination) + "\n");
    }

    static string Hash(string path)
    {
        using (var sha = System.Security.Cryptography.SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path)))
                .Replace("-", string.Empty).ToLowerInvariant();
    }
}
#endif
