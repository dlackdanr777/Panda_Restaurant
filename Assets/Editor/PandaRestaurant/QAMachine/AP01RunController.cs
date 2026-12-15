#if UNITY_EDITOR
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace PandaRestaurant.Editor.QAMachine.AutoPlay
{
    // Editor integration remains disabled in the user UI until this lifecycle
    // and the external-request fence have been validated in real Unity Play.
    [InitializeOnLoad]
    internal static class AP01RunController
    {
        private const string DurationKey = "Panda.AP01.Duration";
        private const string ArmedAtKey = "Panda.AP01.ArmedAt";
        private const string ReportKey = "Panda.AP01.ReportDirectory";
        private const string BoundKey = "Panda.AP01.BoundOnce";
        private static APOwnedRunner runner;
        private static AP01Stage1Bridge bridge;
        private static AP01GoldLedger goldLedger;
        private static JObject initial;
        private static readonly JArray errors = new JArray();
        private static bool logAttached;
        private static string reportedTransactionFailure;
        private static double nextTick, editCleanupDeadline;
        private static string note = "실제 실행 경로 검증 전 · 시작 차단";
        internal static bool RuntimeValidated => false;
        internal static string CurrentId => SessionState.GetString(AP01Stage1Bridge.OwnedSessionKey, "");
        internal static bool HasOwnedRun => !string.IsNullOrEmpty(CurrentId);
        internal static string Status => note;
        internal static string ReportDirectory => SessionState.GetString(ReportKey, "");
        internal static APObservation Current => runner?.Session.LastObservation;
        internal static string LastEvent => runner?.Session.Events.LastOrDefault()?.Detail;

        // Read-only: an environment check is not proof that every SDK path is
        // fenced, and must never itself request Play or change any owner marker.
        internal static string CheckDevelopmentReadiness()
        {
            if (HasOwnedRun) return "기존 자동 플레이 소유 기록이 남아 있습니다.";
            if (CustomerPartyManualPlayBootstrap.ApProtectionRequired) return "이전 자동 플레이의 소유 또는 보호 표식이 남아 있습니다.";
            if (EditorAccountCloseReview.Active || EditorAccountCloseReview.HasPendingRequest || EditorAccountCloseReview.OwnsAccountMode)
                return "별도 실계정 검수 또는 대기 요청이 있어 시작할 수 없습니다.";
            if (!QAExecutionSafety.CanRun(false, out string reason)) return reason;
            if (!CustomerPartyStage1Preview.CanStart(out reason)) return reason;
            return "기본 Editor 조건 확인됨. 외부 SDK의 전체 진입 차단과 소유 세션의 실제 검증이 아직 완료되지 않아 Play를 시작하지 않습니다.";
        }

        static AP01RunController()
        {
            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged += PlayChanged;
            EditorApplication.delayCall += CheckInterruptedEditor;
        }

        internal static bool Start(double durationSeconds, string goalId, out string reason)
        {
            reason = null;
            if (!RuntimeValidated) { reason = "실제 Unity Play와 오프라인 보호 검증이 완료되지 않았습니다."; return false; }
            if (durationSeconds <= 0 || durationSeconds > 1800 || double.IsNaN(durationSeconds) || double.IsInfinity(durationSeconds))
            { reason = "플레이 시간은 0초 초과 30분 이하로 설정하세요."; return false; }
            if (HasOwnedRun) { reason = "기존 자동 플레이 소유 실행이 남아 있습니다."; return false; }
            // A prior run's cleanup must have released its token before any
            // in-memory state is discarded, including with domain reload off.
            DetachLog();
            goldLedger?.Dispose();
            goldLedger = null;
            runner = null;
            bridge = null;
            initial = null;
            errors.Clear();
            reportedTransactionFailure = null;
            nextTick = 0;
            editCleanupDeadline = 0;
            SessionState.SetString(DurationKey, durationSeconds.ToString("R", CultureInfo.InvariantCulture));
            SessionState.SetString(ArmedAtKey, EditorApplication.timeSinceStartup.ToString("R", CultureInfo.InvariantCulture));
            SessionState.EraseString(ReportKey);
            SessionState.EraseString(BoundKey);
            if (!AP01OwnedStage1Session.TryStart(goalId, out _, out reason)) return false;
            note = "원본 Stage1 메모리 준비 중";
            return true;
        }

        internal static void Stop()
        {
            string id = CurrentId;
            if (string.IsNullOrEmpty(id))
            {
                if (goldLedger != null) { goldLedger.Seal(); goldLedger.Dispose(); goldLedger = null; note = "소유 ID가 사라져 원장 기록을 중단했습니다."; }
                DetachLog(); return;
            }
            goldLedger?.Seal();
            if (runner != null)
            {
                runner.Stop();
                // The runner can already be finished. Only request the fallback
                // stop if the original memory owner still matches this run.
                if (bridge != null && bridge.IsSameSessionForStop()) AP01OwnedStage1Session.RequestStop(id);
            }
            else AP01OwnedStage1Session.RequestStop(id);
            note = "중단 요청됨 · 소유 세션 정리 대기";
        }

        private static void Tick()
        {
            string id = CurrentId;
            if (string.IsNullOrEmpty(id))
            {
                if (goldLedger != null) { goldLedger.Seal(); goldLedger.Dispose(); goldLedger = null; note = "소유 ID가 사라져 원장 기록을 중단했습니다."; }
                DetachLog(); return;
            }
            if (!EditorApplication.isPlaying)
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode && editCleanupDeadline > 0) CheckCleanup(id);
                return;
            }
            // A transaction may have partially applied before a callback or
            // settlement operation threw. Record uncertainty and stop only
            // the same AP-owned Play; never retry or adjust the player's Gold.
            string failedOwner = SessionState.GetString("Panda.AP01.TransactionFailureOwner", "");
            if (!string.IsNullOrEmpty(failedOwner))
            {
                // A different run's retained failure is an unsafe conflict,
                // not permission to erase it or ignore the current failure.
                string failure = string.Equals(failedOwner, id, StringComparison.Ordinal)
                    ? SessionState.GetString("Panda.AP01.TransactionFailureReason", "unknown")
                    : "transaction-failure-owner-conflict";
                if (reportedTransactionFailure != id)
                {
                    reportedTransactionFailure = id;
                    errors.Add(new JObject { ["type"] = "AP_TRANSACTION_INCONCLUSIVE",
                        ["message"] = QAReportWriter.Sanitize(failure),
                        ["classification"] = "거래 확정 여부 미확인 · 재시도와 보정 금지" });
                }
                note = "거래 상태 미확정 · 소유 세션 중단 및 판정 보류: " + QAReportWriter.Sanitize(failure);
                goldLedger?.MarkTransactionInconclusive(failure);
                goldLedger?.Seal();
                if (AP01OwnedStage1Session.HasExactBootstrap(id))
                    AP01OwnedStage1Session.RequestStop(id);
                return;
            }
            if (!logAttached) { Application.logMessageReceived += Logged; logAttached = true; }
            if (Input.GetKeyDown(KeyCode.Escape)) { Stop(); return; }
            if (EditorApplication.isPaused || Math.Abs(Time.timeScale - 1f) > 0.0001f)
            { note = "일시정지 또는 배속 변경으로 자동 행동 대기 중 · 중단 가능"; return; }
            if (EditorApplication.timeSinceStartup < nextTick) return;
            nextTick = EditorApplication.timeSinceStartup + 0.25;
            if (runner == null)
            {
                if (SessionState.GetString(BoundKey, "") == id)
                {
                    note = "실행 중 Domain Reload로 이전 기록을 잃어 안전 중단 · 판정 보류";
                    AP01OwnedStage1Session.RequestStop(id);
                    return;
                }
                if (!AP01OwnedStage1Session.TryBind(id, out bridge, out string reason))
                {
                    note = "메모리 준비 중: " + reason;
                    if (double.TryParse(SessionState.GetString(ArmedAtKey, ""), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out double armed) && EditorApplication.timeSinceStartup - armed > 180)
                    { note = "준비 시간 초과: " + reason; AP01OwnedStage1Session.RequestStop(id); }
                    return;
                }
                if (!double.TryParse(SessionState.GetString(DurationKey, ""), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out double duration)) { note = "시간 설정 미수집"; AP01OwnedStage1Session.RequestStop(id); return; }
                try
                {
                    goldLedger = new AP01GoldLedger(id, () => bridge != null && bridge.IsExactOwnedSession());
                    runner = new APOwnedRunner(bridge, duration, () => goldLedger?.Seal());
                    initial = CaptureInitial(bridge.Observe());
                    SessionState.SetString(BoundKey, id);
                }
                catch (Exception ex)
                {
                    note = "시작 상태 수집 실패: " + ex.GetType().Name;
                    goldLedger?.Seal();
                    if (runner != null) runner.Stop(); else AP01OwnedStage1Session.RequestStop(id);
                    return;
                }
                note = "실제 Stage1 플레이 실행 중";
            }
            runner.Tick();
            if (runner.End == APRunnerEnd.OwnershipLost)
            {
                goldLedger?.Seal();
                // Stop only the original memory Play when its identity can
                // still be proved. If ownership cannot be identified, leave
                // the other session untouched and retain the safety markers.
                if (bridge != null && bridge.IsSameSessionForStop()
                    && !SessionState.GetBool(AP01OwnedStage1Session.StopKey, false))
                    AP01OwnedStage1Session.RequestStop(id);
            }
            if (runner.End != APRunnerEnd.None) note = runner.End + ": " + runner.Detail;
            foreach (var window in Resources.FindObjectsOfTypeAll<QAMachineWindow>()) window.Repaint();
        }

        private static JObject CaptureInitial(APObservation state)
        {
            var stage = UserInfo.CurrentStage;
            return new JObject {
                ["profile"] = "기존 Stage1 수동 검수용 통제 상태; 신규 상태 아님",
                ["scene"] = CustomerPartyStage1Preview.ScenePath, ["stage"] = stage.ToString(),
                ["gold"] = state.Gold, ["diamonds"] = state.Diamonds, ["score"] = state.Score,
                ["positiveGoldTotal"] = state.LifetimeIncome,
                ["firstTutorialClear"] = UserInfo.IsFirstTutorialClear,
                ["tutorialFlags"] = new JObject {
                    ["inProgress"] = UserInfo.IsTutorialStart, ["first"] = UserInfo.IsFirstTutorialClear,
                    ["miniGame"] = UserInfo.IsMiniGameTutorialClear, ["fever"] = UserInfo.IsFeverTutorialClear,
                    ["gatecrasher1"] = UserInfo.IsGatecrasher1TutorialClear, ["gatecrasher2"] = UserInfo.IsGatecrasher2TutorialClear,
                    ["specialCustomer1"] = UserInfo.IsSpecialCustomer1TutorialClear, ["specialCustomer2"] = UserInfo.IsSpecialCustomer2TutorialClear,
                    ["furniture"] = UserInfo.IsFurnitureTutorialClear, ["recipe"] = UserInfo.IsRecipeTutorialClear },
                ["satisfaction"] = UserInfo.GetSatisfaction(stage),
                ["recipes"] = new JArray(UserInfo.GetGiveRecipeList()),
                ["availableCustomers"] = new JArray(CustomerDataManager.Instance.GetAppearNormalCustomerList().Select(x => x.Id)),
                ["ownedFurniture"] = new JArray(UserInfo.GetGiveFurnitureDataList(stage).Select(x => x.Id)),
                ["ownedKitchen"] = new JArray(UserInfo.GetGiveKitchenUtensilDataList(stage).Select(x => x.Id)),
                ["equippedFurnitureFloor1"] = new JArray(Enum.GetValues(typeof(FurnitureType)).Cast<FurnitureType>()
                    .Where(x => x != FurnitureType.Length).Select(x => new JObject { ["type"] = x.ToString(),
                        ["id"] = UserInfo.GetEquipFurniture(stage, ERestaurantFloorType.Floor1, x)?.Id })),
                ["equippedKitchenFloor1"] = new JArray(Enum.GetValues(typeof(KitchenUtensilType)).Cast<KitchenUtensilType>()
                    .Where(x => x != KitchenUtensilType.Length).Select(x => new JObject { ["type"] = x.ToString(),
                        ["id"] = UserInfo.GetEquipKitchenUtensil(stage, ERestaurantFloorType.Floor1, x)?.Id })),
                ["equippedStaffFloor1"] = new JArray(Enum.GetValues(typeof(EquipStaffType)).Cast<EquipStaffType>()
                    .Where(x => x != EquipStaffType.Length).Select(x => new JObject { ["role"] = x.ToString(),
                        ["id"] = UserInfo.GetEquipStaff(stage, ERestaurantFloorType.Floor1, x)?.Id })),
                ["runtimeOverrides"] = "검수용 튜토리얼 완료·손님/레시피/가구/기구 지정 및 CUSTOMER01/02 런타임 복제; 상세 원천은 CustomerPartyOwnedMemory/Stage1Preview",
                ["inputPath"] = "생산 코드 명령 및 UI Button.onClick; 실제 포인터/터치 아님" };
        }

        private static void Logged(string condition, string stack, LogType type)
        {
            if (!HasOwnedRun || !EditorApplication.isPlaying || (type != LogType.Exception && type != LogType.Error) || errors.Count >= 100) return;
            errors.Add(new JObject { ["type"] = type.ToString(), ["message"] = QAReportWriter.Sanitize(condition),
                ["stack"] = QAReportWriter.Sanitize(stack), ["classification"] = "게임/봇/환경 원인 미분류" });
        }

        private static void PlayChanged(PlayModeStateChange state)
        {
            string id = CurrentId;
            if (string.IsNullOrEmpty(id)) return;
            if (state == PlayModeStateChange.ExitingPlayMode)
            {
                goldLedger?.Seal();
                if (runner != null) runner.Session.Stop(null);
                WriteObserved(id, note);
                DetachLog();
            }
            else if (state == PlayModeStateChange.EnteredEditMode)
            { editCleanupDeadline = EditorApplication.timeSinceStartup + 30; EditorApplication.delayCall += () => CheckCleanup(id); }
        }

        private static void CheckInterruptedEditor()
        {
            if (!string.IsNullOrEmpty(CurrentId) && !EditorApplication.isPlayingOrWillChangePlaymode)
            { editCleanupDeadline = EditorApplication.timeSinceStartup + 30; EditorApplication.delayCall += () => CheckCleanup(CurrentId); }
        }

        private static void WriteObserved(string id, string end)
        {
            if (!string.IsNullOrEmpty(ReportDirectory)) return;
            try
            {
                var session = runner?.Session ?? new APPlaySession(600);
                string directory = AP01RunReport.Write(id, session, end, initial,
                    new JObject { ["status"] = "PENDING", ["reason"] = "Editor 복귀 후 확인" }, errors, goldLedger?.Snapshot());
                SessionState.SetString(ReportKey, directory);
            }
            catch (Exception ex) { note = "보고서 기록 실패: " + ex.GetType().Name; }
        }

        private static void CheckCleanup(string id)
        {
            if (string.IsNullOrEmpty(id) || id != CurrentId || EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (AP01OwnedStage1Session.TryConfirmCleanup(id, out string reason))
            { WriteCleanup("OBSERVED_MATCH", "선택·Undo를 자동 복원하지 않고 사전/사후 관찰 지문 일치"); editCleanupDeadline = 0; note = "소유 세션 정리 관찰 완료"; }
            else if (EditorApplication.timeSinceStartup >= editCleanupDeadline)
            { WriteCleanup("INCONCLUSIVE", reason); editCleanupDeadline = 0; note = "정리 확인 보류: " + reason; }
        }

        private static void WriteCleanup(string status, string reason)
        {
            string directory = ReportDirectory;
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory)) return;
            string path = Path.Combine(directory, "autoplay-cleanup.json");
            if (File.Exists(path)) return;
            File.WriteAllText(path, new JObject { ["status"] = status, ["reason"] = QAReportWriter.Sanitize(reason),
                ["utc"] = DateTime.UtcNow.ToString("o"), ["scope"] = "관찰 가능한 소유/Workspace 지문; 누락된 콜백 전수 증명 아님" }.ToString());
        }
        private static void DetachLog()
        {
            if (!logAttached) return;
            Application.logMessageReceived -= Logged;
            logAttached = false;
        }
    }
}
#endif
