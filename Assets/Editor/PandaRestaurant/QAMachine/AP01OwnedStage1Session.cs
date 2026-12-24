#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using Muks.BackEnd;
using UnityEditor;
using UnityEngine;

namespace PandaRestaurant.Editor.QAMachine.AutoPlay
{
    // Explicit AP-owned lifecycle for the existing original Stage1 memory
    // bootstrap. No window calls this yet: Unity startup and the offline/cleanup
    // boundary must first be verified in the actual Editor.
    internal static class AP01OwnedStage1Session
    {
        private const string BeforeKey = "Panda.AP01.WorkspaceBefore";
        internal const string StopKey = "Panda.AP01.StopRequested";
        internal const string PoolCleanupKey = "Panda.AP01.PoolCleanupConfirmedOwner";
        internal const string PoolStopErrorKey = "Panda.AP01.PoolStopErrorOwner";
        private const string GoalKey = "Panda.AP01.GoalId";
        private const string ProjectPath = "C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant";

        internal static bool TryStart(string goalId, out string id, out string reason)
        {
            id = null; reason = null;
            if (string.IsNullOrWhiteSpace(goalId)) { reason = "목표 가구 ID가 없습니다."; return false; }
            if (!string.Equals(Path.GetFullPath(Path.Combine(Application.dataPath, "..")), Path.GetFullPath(ProjectPath), StringComparison.OrdinalIgnoreCase))
            { reason = "대상 원본 프로젝트가 아닙니다."; return false; }
            if (!string.IsNullOrEmpty(SessionState.GetString(AP01Stage1Bridge.OwnedSessionKey, "")))
            { reason = "이전 자동 플레이 소유 기록이 남아 있어 새 실행을 차단합니다."; return false; }
            if (!string.IsNullOrEmpty(SessionState.GetString(PoolCleanupKey, "")))
            { reason = "이전 자동 플레이의 풀 정리 확인 기록이 남아 있습니다."; return false; }
            if (!string.IsNullOrEmpty(SessionState.GetString(PoolStopErrorKey, "")))
            { reason = "이전 자동 플레이의 풀 중단 오류가 남아 있습니다."; return false; }
            if (CustomerPartyManualPlayBootstrap.ApProtectionRequired)
            { reason = "이전 자동 플레이의 보호 또는 메모리 표식이 남아 있어 새 실행을 차단합니다."; return false; }
            if (EditorAccountCloseReview.Active || EditorAccountCloseReview.HasPendingRequest
                || EditorAccountCloseReview.OwnsAccountMode)
            { reason = "실제 계정 검수 또는 대기 요청이 있어 자동 플레이를 시작할 수 없습니다."; return false; }
            if (!QAExecutionSafety.CanRun(false, out reason) || !CustomerPartyStage1Preview.CanStart(out reason)) return false;
            var before = GachaCollectionPreviewSceneWitness.Capture();
            if (before.DirtySceneCount != 0 || !before.HasUndoHistoryEvidence)
            { reason = "사용자 Scene 또는 Undo 보호 증거를 확인할 수 없습니다."; return false; }
            var flags = BindingFlags.NonPublic | BindingFlags.Static;
            var staff = typeof(CustomerPartyStage1Preview).GetField("staffAi", flags);
            var natural = typeof(CustomerPartyStage1Preview).GetField("naturalAi", flags);
            if (staff == null || natural == null) { reason = "기존 메모리 검수 옵션을 확인할 수 없습니다."; return false; }
            bool oldStaff = (bool)staff.GetValue(null), oldNatural = (bool)natural.GetValue(null);
            id = "AP01B-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N");
            SessionState.SetString(AP01Stage1Bridge.OwnedSessionKey, id);
            SessionState.SetString(BeforeKey, before.Fingerprint);
            SessionState.SetString(GoalKey, goalId);
            SessionState.SetBool(StopKey, false);
            try
            {
                if (!ObjectPoolManager.TryBeginApPreStart(id))
                    throw new InvalidOperationException("AP pre-start ownership evidence is unavailable.");
                staff.SetValue(null, false); natural.SetValue(null, false);
                // From this point onward we cannot conclude that no owned
                // runtime resource was created, even if launch later fails.
                if (!ObjectPoolManager.MarkApMayCreate(id))
                    throw new InvalidOperationException("AP pre-start transition could not be recorded.");
                CustomerPartyStage1Preview.StartManual(ERestaurantFloorType.Floor1, false, false, null, 0,
                    prepareFairies: false, noSelectionRestore: true, apOwnerNonce: id);
                if (!SessionState.GetBool(CustomerPartyManualPlayBootstrap.SessionKey, false)
                    || !string.Equals(SessionState.GetString(CustomerPartyStage1Preview.OwnerNonceKey, ""), id, StringComparison.Ordinal)
                    || !EditorApplication.isPlayingOrWillChangePlaymode)
                    throw new InvalidOperationException("메모리 Play 진입 요청이 접수되지 않았습니다.");
                return true;
            }
            catch (Exception error)
            {
                reason = "소유 세션 시작 실패: " + error.GetType().Name;
                // Do not erase evidence or stop a session if Play transition began.
                if (!EditorApplication.isPlayingOrWillChangePlaymode
                    && !SessionState.GetBool(CustomerPartyManualPlayBootstrap.SessionKey, false))
                {
                    string bootstrapId = SessionState.GetString(CustomerPartyStage1Preview.OwnerNonceKey, "");
                    if (!Matches(id) || (!string.IsNullOrEmpty(bootstrapId)
                        && !string.Equals(bootstrapId, id, StringComparison.Ordinal)))
                    { reason += "; 시작 전 소유권 불일치로 보호 상태를 유지합니다."; return false; }
                    if (!ObjectPoolManager.TryConfirmApPreStartUncreated(id))
                    { reason += "; 동일 도메인의 풀 미생성 증거가 없어 보호 상태를 유지합니다."; return false; }
                    if (CustomerPartyManualPlayBootstrap.ApExternalFenceArmed)
                    {
                        if (!CustomerPartyManualPlayBootstrap.HasExactApFenceOwner(id))
                        { reason += "; 외부 서비스 보호 소유자가 달라 보호 상태를 유지합니다."; return false; }
                        try { CustomerPartyManualPlayBootstrap.ReleaseApExternalFence(id); }
                        catch (Exception) { reason += "; 보호 해제를 확인할 수 없어 표식을 유지합니다."; return false; }
                    }
                    if (!ObjectPoolManager.TryClearApPreStartUncreated(id))
                    { reason += "; 시작 전 풀 증거를 정리하지 못해 소유 표식을 유지합니다."; return false; }
                    if (string.Equals(bootstrapId, id, StringComparison.Ordinal))
                        SessionState.EraseString(CustomerPartyStage1Preview.OwnerNonceKey);
                    ClearOwnMarkers(id);
                }
                return false;
            }
            finally { staff.SetValue(null, oldStaff); natural.SetValue(null, oldNatural); }
        }

        internal static bool TryBind(string id, out AP01Stage1Bridge bridge, out string reason)
        {
            bridge = null; reason = null;
            if (!Matches(id) || SessionState.GetBool(StopKey, false)) { reason = "실행 소유권이 없거나 중단됐습니다."; return false; }
            if (!QAExecutionSafety.CanRun(true, out reason)
                || !QAExecutionSafety.TryGetMemorySession(out var memory, out reason)) return false;
            if (!HasExactBootstrap(id) || !CustomerPartyManualPlayBootstrap.HasExactApFenceOwner(id)
                || !string.Equals(memory.SessionNonce, id, StringComparison.Ordinal))
            { reason = "메모리 생성 시 소유 ID가 일치하지 않습니다."; return false; }
            try
            {
                bridge = new AP01Stage1Bridge(id, memory, () => RequestStop(id), SessionState.GetString(GoalKey, ""));
                return true;
            }
            catch (Exception error) { reason = "Stage1 연결 실패: " + error.GetType().Name + ": " + error.Message; return false; }
        }

        internal static bool RequestStop(string id)
        {
            if (!Matches(id)) return false;
            // Latch before asking the existing bootstrap to leave its own Play.
            SessionState.SetBool(StopKey, true);
            if (HasExactBootstrap(id))
            {
                // A missing registry is not cleanup success. Still stop our
                // own session; the fence stays armed until cleanup is proven.
                try { ObjectPoolManager.TryStopApPoolOwnership(id); }
                catch (Exception)
                {
                    SessionState.SetString(PoolStopErrorKey, id);
                    Debug.LogError("AP pool stop could not be confirmed; protection remains armed.");
                }
                CustomerPartyStage1Preview.StopManual(); return true;
            }
            return !EditorApplication.isPlayingOrWillChangePlaymode;
        }

        // Run only after the original bootstrap's EnteredEditMode cleanup. A
        // mismatch is evidence, never a request to restore Selection or Undo.
        internal static bool TryConfirmCleanup(string id, out string reason)
        {
            reason = null;
            if (!Matches(id)) { reason = "소유 ID 불일치"; return false; }
            if (!string.Equals(SessionState.GetString(PoolCleanupKey, ""), id, StringComparison.Ordinal))
            { reason = "이 실행의 풀 정리 완료 증거가 없습니다."; return false; }
            if (!string.IsNullOrEmpty(SessionState.GetString(PoolStopErrorKey, "")))
            { reason = "풀 중단 오류가 남아 정리를 확인할 수 없습니다."; return false; }
            if (EditorApplication.isPlayingOrWillChangePlaymode || CustomerPartyManualPlayBootstrap.Active
                || SessionState.GetBool(CustomerPartyManualPlayBootstrap.SessionKey, false)
                || CustomerPartyManualPlayBootstrap.ApExternalFenceArmed
                || BackEnd.Backend.IsInitialized || BackEnd.Backend.IsLogin || BackendManager.ExistingInstance != null)
            { reason = "Play 또는 메모리/SDK 소유자가 아직 정리되지 않았습니다."; return false; }
            // The fence bit alone is insufficient: a lost bit or another
            // memory owner must not be reported as a clean release. The AP
            // bootstrap records 'released' only after disposing its owner.
            if (!string.Equals(SessionState.GetString(CustomerPartyStage1Preview.ApMemoryOwnerKey, ""), id, StringComparison.Ordinal)
                || !string.Equals(SessionState.GetString(CustomerPartyStage1Preview.ApMemoryStateKey, ""), "released", StringComparison.Ordinal)
                || !string.IsNullOrEmpty(SessionState.GetString("Panda.AP01.ExternalFenceOwner", ""))
                || !string.IsNullOrEmpty(SessionState.GetString(CustomerPartyStage1Preview.OwnerNonceKey, "")))
            { reason = "메모리 소유자·해제 기록 또는 외부 보호 표식이 일치하지 않습니다."; return false; }
            if (!QAExecutionSafety.CanRun(false, out reason)) return false;
            var after = GachaCollectionPreviewSceneWitness.Capture();
            string before = SessionState.GetString(BeforeKey, "");
            if (string.IsNullOrEmpty(before) || !after.HasUndoHistoryEvidence || before != after.Fingerprint)
            { reason = "사용자 Workspace 전후 증거가 같지 않거나 불완전합니다. 자동 복원하지 않습니다."; return false; }
            ClearOwnMarkers(id);
            return true;
        }
        private static bool Matches(string id) => !string.IsNullOrEmpty(id)
            && string.Equals(SessionState.GetString(AP01Stage1Bridge.OwnedSessionKey, ""), id, StringComparison.Ordinal);
        internal static bool HasExactBootstrap(string id) => Matches(id)
            && SessionState.GetBool(CustomerPartyManualPlayBootstrap.SessionKey, false)
            && string.Equals(SessionState.GetString(CustomerPartyStage1Preview.OwnerNonceKey, ""), id, StringComparison.Ordinal);
        private static void ClearOwnMarkers(string id)
        {
            if (!Matches(id)) return;
            if (string.Equals(SessionState.GetString(PoolCleanupKey, ""), id, StringComparison.Ordinal))
                SessionState.EraseString(PoolCleanupKey);
            if (string.Equals(SessionState.GetString(CustomerPartyStage1Preview.ApMemoryOwnerKey, ""), id, StringComparison.Ordinal))
            {
                SessionState.EraseString(CustomerPartyStage1Preview.ApMemoryOwnerKey);
                SessionState.EraseString(CustomerPartyStage1Preview.ApMemoryStateKey);
            }
            SessionState.EraseString(AP01Stage1Bridge.OwnedSessionKey);
            SessionState.EraseString(BeforeKey); SessionState.EraseString(GoalKey); SessionState.EraseBool(StopKey);
        }
    }
}
#endif
