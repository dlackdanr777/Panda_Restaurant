#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

// Deliberately opt-in. No action during import, scene load or play.
internal static class PandaBookFoilInstaller
{
    private const string Root = "Assets/PandaBookFX/";
    private const string Target = "Assets/Prefabs/UI/UIPictorialBook/UI GachaItem Slot.prefab";
    private const string Menu = "Tools/Panda Restaurant/Book FX/";
    private static readonly string[] Fields = { "_normalFrameImage", "_rareFrameImage", "_uniqueFrameImage", "_specialFrameImage" };
    private static readonly int[] Map = { 0, 2, 3, 4 };
    private static readonly string[] Original = {
        "bcd95d4fde0dab24e8f30ccc9343262f", "8b9363c739fe8d141a33b721f8108c0e",
        "42a52b8d29cf8ff4c8e269fe32051de0", "65d6ca0623c1ca549a21a94637654dab" };
    private static readonly string[] Bindings = { "_bookOneSprite", "_bookTwoSprite", "_bookOneMaterial", "_bookTwoMaterial" };
    private static string Frame(int i) => Root + "Frames/BookSlot_0" + (i+1) + ".png";
    private static string Mat(int i) => Root + "BookFoil_0" + (i+1) + ".mat";

    private static void Check(bool ok, string what)
    {
        if (!ok) throw new InvalidOperationException("Book FX R2: " + what);
    }

    [MenuItem(Menu + "1 Prepare R2 materials")]
    private static void Prepare()
    {
        Check(!EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling, "Edit Mode required");
        Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(Root + "BookFoil.shader");
        Check(shader && shader.isSupported && !ShaderUtil.ShaderHasError(shader), "Check shader import and Console");
        for (int i=0; i<5; ++i)
        {
            var tex = AssetImporter.GetAtPath(Frame(i)) as TextureImporter;
            Check(tex != null, Frame(i));
            if (tex.textureType != TextureImporterType.Sprite || tex.spriteImportMode != SpriteImportMode.Single ||
                tex.spritePixelsPerUnit != 100f || tex.mipmapEnabled || !tex.sRGBTexture || tex.isReadable ||
                !tex.alphaIsTransparency || tex.npotScale != TextureImporterNPOTScale.None ||
                tex.wrapMode != TextureWrapMode.Clamp || tex.filterMode != FilterMode.Bilinear ||
                tex.textureCompression != TextureImporterCompression.Uncompressed)
            {
                tex.textureType = TextureImporterType.Sprite;
                tex.spriteImportMode = SpriteImportMode.Single;
                tex.spritePixelsPerUnit = 100;
                tex.npotScale = TextureImporterNPOTScale.None;
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                tex.mipmapEnabled = tex.isReadable = false;
                tex.sRGBTexture = tex.alphaIsTransparency = true;
                tex.textureCompression = TextureImporterCompression.Uncompressed;
                tex.SaveAndReimport();
            }
            var existing = AssetDatabase.LoadAssetAtPath<Material>(Mat(i));
            if (existing) { Check(existing.shader == shader && existing.GetFloat("_Grade") == i+1, "Material already in use: " + Mat(i)); continue; }
            Check(!File.Exists(Mat(i)), "File exists: " + Mat(i));
            var m = new Material(shader);
            m.SetFloat("_Grade", i+1);
            AssetDatabase.CreateAsset(m, Mat(i));
        }
        Debug.Log("BOOK_FX_R2: five frame imports and five materials ready. No prefab changed.");
    }

    [MenuItem(Menu + "2 Apply R2 to item book only")]
    private static void Apply() => Process(true);

    [MenuItem(Menu + "3 Verify R2 binding")]
    private static void Verify() => Process(false);

    private static void Process(bool apply)
    {
        Check(!EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling, "Edit Mode required");
        Check(AssetDatabase.AssetPathToGUID(Target) == "0279a54fd54202842a51f6b2f61d3022", "Unexpected target");
        if (apply)
        {
            var stage = UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage();
            Check(stage == null || stage.assetPath != Target, "Target is open in Prefab Mode");
        }
        var sp = new Sprite[5];
        var mt = new Material[5];
        var shader = AssetDatabase.LoadAssetAtPath<Shader>(Root + "BookFoil.shader");
        Check(shader && shader.isSupported && !ShaderUtil.ShaderHasError(shader), "Shader unavailable");
        for (int i=0; i<5; ++i)
        {
            sp[i] = AssetDatabase.LoadAssetAtPath<Sprite>(Frame(i));
            mt[i] = AssetDatabase.LoadAssetAtPath<Material>(Mat(i));
            Check(sp[i] && !sp[i].packed && sp[i].texture.width==522 && sp[i].texture.height==579, "Check unpacked R2 sprite " + Frame(i));
            Check(mt[i] && mt[i].shader==shader && mt[i].GetFloat("_Grade")==i+1, Mat(i));
        }
        var root = PrefabUtility.LoadPrefabContents(Target);
        bool dirty = false;
        try
        {
            var component = root.GetComponent<UIPictorialBookGachaItemSlot>();
            Check(component, "Missing book script");
            var data = new SerializedObject(component);
            UnityEngine.Object[] refs = {sp[0],sp[1],mt[0],mt[1]};
            for (int j=0;j<Bindings.Length;++j)
            {
                var f = data.FindProperty(Bindings[j]);
                Check(f != null, "Apply BookSlot.patch first");
                if (f.objectReferenceValue == refs[j]) continue;
                Check(apply && f.objectReferenceValue == null, "Unexpected binding: " + Bindings[j]);
                f.objectReferenceValue=refs[j];
                dirty=true;
            }
            for (int j=0;j<Fields.Length;++j)
            {
                int i=Map[j];
                var im=data.FindProperty(Fields[j])?.objectReferenceValue as UnityEngine.UI.Image;
                Check(im && im.transform.IsChildOf(root.transform) && im.type==UnityEngine.UI.Image.Type.Simple &&
                      !im.preserveAspect && !im.useSpriteMesh && im.maskable, Fields[j]);
                var img=new SerializedObject(im);
                var mat=img.FindProperty("m_Material");
                if (im.sprite==sp[i] && mat.objectReferenceValue==mt[i]) continue;
                Check(apply && im.sprite && AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(im.sprite))==Original[j]
                      && mat.objectReferenceValue==null, "Previously edited frame: " + Fields[j]);
                im.sprite=sp[i];
                im.material=mt[i];
                dirty=true;
            }
            if (apply && dirty)
            {
                data.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root,Target,out bool ok);
                Check(ok,"Could not save target");
            }
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        Debug.Log("BOOK_FX_R2: " + (apply ? (dirty ? "applied" : "already current") : "binding verified"));
    }
}
#endif
