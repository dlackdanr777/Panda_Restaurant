#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class SessionExpiryPreviewWindow : EditorWindow
{
    private Scene _scene;
    private Camera _camera;
    private RenderTexture _target;

    [MenuItem("Tools/Panda Restaurant/Session Expiry/Preview (Offline)")]
    private static void Open()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("미리보기는 Edit Mode에서만 사용할 수 있습니다.");
        var window = GetWindow<SessionExpiryPreviewWindow>("로그인 만료 미리보기");
        window.minSize = new Vector2(640, 400);
        window.InitializePreview();
        window.Show();
    }

    private void InitializePreview()
    {
        if (_camera != null) return;
        var canvasAsset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/UI/PopupManager Canvas.prefab");
        var popupAsset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/UI/UIPopup.prefab");
        if (canvasAsset == null || popupAsset == null)
            throw new InvalidOperationException("기존 팝업 프리팹을 불러올 수 없습니다.");
        _scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var canvasObject = (GameObject)PrefabUtility.InstantiatePrefab(canvasAsset, _scene);
            var popupObject = (GameObject)PrefabUtility.InstantiatePrefab(popupAsset, _scene);
            popupObject.transform.SetParent(canvasObject.transform, false);
            var cameraObject = new GameObject("Session Expiry Preview Camera") { hideFlags = HideFlags.HideAndDontSave };
            SceneManager.MoveGameObjectToScene(cameraObject, _scene);
            _camera = cameraObject.AddComponent<Camera>();
            _camera.enabled = false;
            _camera.scene = _scene;
            _camera.orthographic = true;
            _camera.orthographicSize = 540;
            _camera.transform.position = new Vector3(0, 0, -100);
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color32(55, 32, 27, 255);
            _camera.cullingMask = 1 << 31;
            _target = new RenderTexture(1920, 1080, 24) { hideFlags = HideFlags.HideAndDontSave };
            _target.Create();
            _camera.targetTexture = _target;
            foreach (Transform child in canvasObject.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 31;
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = _camera;
            canvas.planeDistance = 10;
            var popup = popupObject.GetComponent<UIPopup>();
            popup.Init();
            popup.ShowSessionExpired(UIPopup.SessionExpiredTitle, UIPopup.SessionExpiredDescription);
            popup.SetButton2(UIPopup.SessionExpiredExit, () => { });
        }
        catch
        {
            DisposePreview();
            throw;
        }
    }

    private void OnGUI()
    {
        EditorGUILayout.HelpBox("오프라인 미리보기입니다. 세션을 변경하거나 앱을 종료하지 않습니다.", MessageType.Info);
        if (_camera == null || _target == null) return;
        Canvas.ForceUpdateCanvases();
        _camera.Render();
        Rect area = GUILayoutUtility.GetAspectRect(16f / 9f);
        GUI.DrawTexture(area, _target, ScaleMode.ScaleToFit, false);
    }

    private void OnDisable() => DisposePreview();

    private void DisposePreview()
    {
        if (_camera != null) _camera.targetTexture = null;
        _camera = null;
        if (_target != null) { _target.Release(); DestroyImmediate(_target); _target = null; }
        if (_scene.IsValid()) EditorSceneManager.ClosePreviewScene(_scene);
        _scene = default;
    }
}
#endif
