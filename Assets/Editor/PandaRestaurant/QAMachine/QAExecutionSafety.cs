#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Muks.BackEnd;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PandaRestaurant.Editor.QAMachine
{
    /// <summary>Read-only admission checks. Never authenticates, saves, resets or starts/stops Play.</summary>
    internal static class QAExecutionSafety
    {
        private const BindingFlags StaticFields = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        internal static bool CanRun(bool memoryPlay, out string reason)
            => CanRunCore(memoryPlay, false, out reason);

        internal static bool CanRunLifecycle(bool playing, out string reason)
            => CanRunCore(playing, true, out reason);

        private static bool CanRunCore(bool memoryPlay, bool lifecycle, out string reason)
        {
            reason = null;
            try
            {
                if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorUtility.scriptCompilationFailed)
                    return Block("컴파일/자산 갱신 중이거나 컴파일 오류가 있습니다.", out reason);
                if (EditorApplication.isPlaying != EditorApplication.isPlayingOrWillChangePlaymode)
                    return Block("Play 전환 중에는 실행할 수 없습니다.", out reason);
                if (BackEnd.Backend.IsInitialized || BackEnd.Backend.IsLogin)
                    return Block("실제 SDK 초기화/로그인 세션이 있습니다. 계정을 자동 해제하지 않습니다.", out reason);
                if (PrefabStageUtility.GetCurrentPrefabStage() != null)
                    return Block("Prefab 편집 모드가 열려 있습니다. 사용자 검수 후 닫아 주세요.", out reason);
                if (Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt)
                    .Any(scene => !EditorSceneManager.IsPreviewScene(scene) && scene.isDirty))
                    return Block("미저장 Scene이 있습니다. 저장/폐기는 사용자가 직접 결정합니다.", out reason);
                if (OtherRunnerActive(out reason)) return false;
                var owner = BackendManager.ExistingInstance;
                if (memoryPlay)
                {
                    if (!EditorApplication.isPlaying || EditorApplication.isPaused)
                        return Block("MODE B는 실행 중인 원본 Stage1 메모리 Play(일시정지 해제)에만 부착합니다.", out reason);
                    if (lifecycle)
                    {
                        if (!CustomerPartyManualPlayBootstrap.Lifecycle || !CustomerPartyManualPlayBootstrap.Active
                            || !SessionState.GetBool(CustomerPartyManualPlayBootstrap.SessionKey, false)
                            || SceneManager.GetActiveScene().path != CustomerPartyManualPlayBootstrap.LoadingPath
                            || LevelPlayBoot.Instance || AdManager.HasInstance || IAPManager.Instance
                            || !SceneManager.GetActiveScene().GetRootGameObjects().Any(root => root.GetComponentInChildren<FirstLoadingScene>(true))
                            || SceneManager.GetActiveScene().GetRootGameObjects().Any(root => root.activeSelf
                                && (CustomerPartyStage1Preview.IsExternalRoot(root) || root.GetComponentInChildren<AdManager>(true)))
                            || !(ReadRequired(typeof(CustomerPartyStage1Preview), "memory") is CustomerPartyOwnedMemory fixture)
                            || !fixture.LoggedIn || !owner || !owner.IsEditorOfflineOwner || !ReferenceEquals(owner, fixture.Owner))
                            return Block("FirstLoadingScene offline ownership or root fence missing.", out reason);
                    }
                    else if (!TryGetMemorySession(out _, out reason)) return false;
                }
                else
                {
                    if (EditorApplication.isPlayingOrWillChangePlaymode)
                        return Block("MODE A는 Play가 꺼진 Editor에서 실행합니다.", out reason);
                    // ReferenceEquals also catches destroyed-but-retained singleton references.
                    if (!ReferenceEquals(owner, null) || !string.IsNullOrEmpty(UserInfo.GamerId)
                        || CustomerPartyManualPlayBootstrap.Active
                        || SessionState.GetBool(CustomerPartyManualPlayBootstrap.SessionKey, false))
                        return Block("계정/메모리 검수 세션이 연결되어 있습니다. 세션을 덮어쓰지 않습니다.", out reason);
                    if (Resources.FindObjectsOfTypeAll<BackendManager>().Any(item => item != null
                        && !EditorUtility.IsPersistent(item) && item.gameObject.scene.IsValid()
                        && !(lifecycle && item.gameObject.scene.path == CustomerPartyManualPlayBootstrap.LoadingPath
                            && !Application.IsPlaying(item))))
                        return Block("BackendManager 객체가 남아 있습니다. 격리 초기화 조건이 아닙니다.", out reason);
                    var protectedWrites = ReadRequired(typeof(GameDataSaveCoordinator), "BlockedCoordinators") as IEnumerable;
                    if (protectedWrites == null)
                        return Block("저장 보호 상태를 확인할 수 없습니다.", out reason);
                    foreach (var ignored in protectedWrites)
                        return Block("보호 중인 저장 요청이 있습니다. 계정/저장 상태를 변경하지 않습니다.", out reason);
                }
                return true;
            }
            catch (Exception error)
            {
                return Block("안전 조건 확인 실패: " + Unwrap(error).GetType().Name + ". 실행을 차단합니다.", out reason);
            }
        }

        internal static bool TryGetMemorySession(out CustomerPartyOwnedMemory memory, out string reason)
        {
            memory = null;
            reason = null;
            if (!EditorApplication.isPlaying || !CustomerPartyManualPlayBootstrap.Active
                || !SessionState.GetBool(CustomerPartyManualPlayBootstrap.SessionKey, false)
                || BackEnd.Backend.IsInitialized || BackEnd.Backend.IsLogin
                || !SceneManager.GetSceneByPath(CustomerPartyStage1Preview.ScenePath).isLoaded)
                return Block("원본 Stage1의 메모리 전용 세션 증거가 없습니다.", out reason);
            if (!(bool)ReadRequired(typeof(CustomerPartyStage1Preview), "ready"))
                return Block("원본 Stage1 메모리 초기화가 완료되지 않았습니다.", out reason);
            memory = ReadRequired(typeof(CustomerPartyStage1Preview), "memory") as CustomerPartyOwnedMemory;
            var owner = BackendManager.ExistingInstance;
            if (memory == null || !memory.LoggedIn || owner == null || !owner.IsEditorOfflineOwner
                || !ReferenceEquals(owner, memory.Owner))
                return Block("메모리 transport 소유권을 확인할 수 없습니다.", out reason);
            return true;
        }

        private static bool OtherRunnerActive(out string reason)
        {
            reason = null;
            if (GachaReviewTestRunner.IsRunning || (bool)ReadRequired(typeof(PopupStoreVerificationRunner), "_running")
                || GachaCollectionFairyReviewCapture.IsRunning || PopupStoreGameViewCapture.IsActive
                || Resources.FindObjectsOfTypeAll<GachaCollectionPreviewWindow>().Any(view => view.IsRecordingVideo)
                || ReadRequired(typeof(CustomerPartyStage1Preview), "aiBoundary") != null
                || ReadRequired(typeof(PopupStoreVerificationRunner), "_pausePlay") != null
                || PopupStoreVerificationRunner.PhasePreviewReviewActive
                || SessionState.GetBool("Panda.PopupStore.ResultReviewOnce", false)
                || SessionState.GetBool("Panda.PopupStore.PausePlayReview", false)
                || SessionState.GetString("Panda.PopupStore.PlannerReview.State", "") == "starting"
                || SessionState.GetString("Panda.PopupStore.PlannerReview.State", "") == "active")
            {
                reason = "다른 회귀검사/경계검수/촬영 Runner가 실행 중입니다.";
                return true;
            }
            var activeMethod = typeof(TestRunnerApi).GetMethod("IsRunActive", StaticFields, null, Type.EmptyTypes, null);
            if (activeMethod == null || activeMethod.ReturnType != typeof(bool))
            {
                reason = "Unity Test Framework 실행 상태 API를 확인할 수 없습니다.";
                return true;
            }
            if ((bool)activeMethod.Invoke(null, null))
            {
                reason = "Unity Test Framework의 다른 검사가 실행 중입니다.";
                return true;
            }
            if (File.Exists("Temp/PopupStoreVerification/request.txt")
                || File.Exists("Temp/GachaReview20260917-2213/tests-request.txt"))
            {
                reason = "다른 Runner의 대기 요청이 있습니다. 요청 파일을 자동 삭제하지 않습니다.";
                return true;
            }
            return false;
        }

        private static object ReadRequired(Type type, string field)
            => (type.GetField(field, StaticFields) ?? throw new MissingFieldException(type.Name, field)).GetValue(null);
        private static bool Block(string message, out string reason) { reason = message; return false; }
        private static Exception Unwrap(Exception error)
            => error is TargetInvocationException invocation && invocation.InnerException != null ? invocation.InnerException : error;

        internal static QAWorkspaceSnapshot CaptureWorkspace(bool includeRuntimeSceneState = true)
        {
            // Unity API access stays on the main thread. Only ordinary file IO runs in the worker.
            var snapshot = new QAWorkspaceSnapshot
            {
                SceneWitness = includeRuntimeSceneState ? GachaCollectionPreviewSceneWitness.Capture() : null,
                EditorConfiguration = ReadEditorConfiguration(),
                IncludesSceneObjects = includeRuntimeSceneState
            };
            snapshot.Start(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
            return snapshot;
        }

        internal static bool CompareSceneWorkspace(QAWorkspaceSnapshot snapshot, out string reason)
        {
            reason = null;
            if (snapshot == null) return Block("검사 전 Workspace 증거가 없습니다.", out reason);
            try
            {
                if (snapshot.EditorConfiguration != ReadEditorConfiguration())
                    return Block("Editor 시작 Scene/Play 설정/Prefab 편집 상태가 변경되었습니다. 자동 복원하지 않습니다.", out reason);
                if (snapshot.SceneWitness == null) return true;
                var differences = snapshot.SceneWitness.Differences();
                if (differences.Length != 0)
                    return Block("사용자 Scene/Selection/Undo 상태가 변경되었습니다. 자동 복원하지 않습니다. "
                        + string.Join("; ", differences.Take(12).Select(DifferenceKeyOnly)), out reason);
                return true;
            }
            catch (Exception error) { return Block("Workspace 증거 비교 실패: " + error.GetType().Name, out reason); }
        }

        // This overload deliberately compares main-thread scene evidence only. File hashes require two completed snapshots.
        internal static bool CompareWorkspace(QAWorkspaceSnapshot snapshot, out string reason)
            => CompareSceneWorkspace(snapshot, out reason);

        internal static bool CompareWorkspace(QAWorkspaceSnapshot before, QAWorkspaceSnapshot after, out string reason)
        {
            reason = null;
            if (before == null || after == null || !before.IsComplete || !after.IsComplete)
                return Block("파일 해시 스캔이 완료되지 않았습니다.", out reason);
            if (!string.IsNullOrEmpty(before.Error) || !string.IsNullOrEmpty(after.Error))
                return Block("파일 해시 증거가 불완전합니다: " + (before.Error ?? after.Error), out reason);
            if (before.EditorConfiguration != after.EditorConfiguration)
                return Block("Editor 시작 Scene/Play 설정/Prefab 편집 상태가 변경되었습니다. 자동 복원하지 않습니다.", out reason);
            if (before.SceneWitness != null && (after.SceneWitness == null
                || before.SceneWitness.Fingerprint != after.SceneWitness.Fingerprint))
                return Block("Scene/Selection/Undo Workspace가 변경되었습니다. 자동 복원하지 않습니다.", out reason);
            if (before.Fingerprint == after.Fingerprint) return true;
            var changed = before.Files.Keys.Union(after.Files.Keys).OrderBy(path => path, StringComparer.Ordinal)
                .Where(path => !before.Files.TryGetValue(path, out string previous)
                    || !after.Files.TryGetValue(path, out string current) || previous != current).Take(20);
            return Block("Assets/Packages/ProjectSettings 파일이 변경되었습니다. 자동 복원하지 않습니다: "
                + string.Join(", ", changed), out reason);
        }

        private static string ReadEditorConfiguration()
        {
            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            return AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene) + "|"
                + EditorSettings.enterPlayModeOptionsEnabled + "|" + EditorSettings.enterPlayModeOptions + "|"
                + (stage == null ? "" : stage.assetPath);
        }

        // Existing witnesses include serialized before/after values. QA only emits the changed
        // field key, because arbitrary user component JSON can contain identifiers or secrets.
        internal static string DifferenceKeyOnly(string difference)
        {
            int separator = difference?.IndexOf(": ", StringComparison.Ordinal) ?? -1;
            return separator < 0 ? "workspace field changed" : difference.Substring(0, separator);
        }
    }

    /// <summary>Source contents are never stored. Complete pre/post SHA-256 scans run without blocking Editor updates.</summary>
    internal sealed class QAWorkspaceSnapshot
    {
        internal GachaCollectionPreviewSceneWitness SceneWitness;
        internal string EditorConfiguration;
        internal bool IncludesSceneObjects;
        private readonly CancellationTokenSource cancellation = new CancellationTokenSource();
        private Task scan;
        private int fileCount;
        private string error;
        private string fingerprint;
        internal readonly SortedDictionary<string, string> Files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        internal bool IsComplete => scan != null && scan.IsCompleted;
        internal string Error => IsComplete ? error : null;
        internal int FileCount => Volatile.Read(ref fileCount);
        internal string Fingerprint => IsComplete ? fingerprint : null;
        internal void Cancel() => cancellation.Cancel();

        internal void Start(string projectRoot)
        {
            scan = Task.Run(() =>
            {
                try
                {
                    foreach (string rootName in new[] { "Assets", "Packages", "ProjectSettings" })
                    {
                        string root = Path.Combine(projectRoot, rootName);
                        if (!Directory.Exists(root)) throw new DirectoryNotFoundException(rootName);
                        foreach (string path in EnumerateOrdinaryFiles(root))
                        {
                            cancellation.Token.ThrowIfCancellationRequested();
                            var info = new FileInfo(path);
                            long length = info.Length;
                            DateTime lastWrite = info.LastWriteTimeUtc;
                            byte[] digest;
                            using (var sha = SHA256.Create())
                            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
                                65536, FileOptions.SequentialScan)) digest = sha.ComputeHash(stream);
                            info.Refresh();
                            if (!info.Exists || info.Length != length || info.LastWriteTimeUtc != lastWrite)
                                throw new IOException("File changed during SHA-256 scan: " + Path.GetFileName(path));
                            string relative = path.Substring(projectRoot.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Replace('\\', '/');
                            Files.Add(relative, BitConverter.ToString(digest).Replace("-", ""));
                            Interlocked.Increment(ref fileCount);
                        }
                    }
                    using (var sha = SHA256.Create())
                        fingerprint = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(
                            string.Join("\n", Files.Select(pair => pair.Key + "=" + pair.Value))))).Replace("-", "");
                }
                catch (OperationCanceledException) { error = "Source hash scan cancelled; workspace preservation is unverified."; }
                catch (Exception failure) { error = failure.GetType().Name + ": " + failure.Message; }
            });
        }

        private IEnumerable<string> EnumerateOrdinaryFiles(string root)
        {
            var pending = new Stack<string>();
            pending.Push(root);
            while (pending.Count != 0)
            {
                cancellation.Token.ThrowIfCancellationRequested();
                string directory = pending.Pop();
                if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Reparse point is outside source-hash coverage: " + Path.GetFileName(directory));
                foreach (string path in Directory.EnumerateFiles(directory))
                {
                    if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                        throw new IOException("Reparse point is outside source-hash coverage: " + Path.GetFileName(path));
                    yield return path;
                }
                foreach (string child in Directory.EnumerateDirectories(directory)) pending.Push(child);
            }
        }
    }
}
#endif
