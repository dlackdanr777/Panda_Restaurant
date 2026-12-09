#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PandaRestaurant.Editor.QAMachine
{
    // Read-only observations supplied by the existing QA window/controller. This class never
    // samples or changes Unity state. Seconds uses the same monotonic Editor clock throughout.
    public sealed class QAUndoObservation
    {
        public string RunId, Phase, EventType, Utc;
        public double Seconds;
        public int? Group;
        public bool InsideStopButton;
    }

    public sealed class QAUndoInputEvidence
    {
        public string RunId;
        public QAUndoObservation Previous, MouseDown, MouseUp, Handler, AfterCancel, AfterCleanup;
        public bool ConflictingInput;
        public string Error;
    }

    public sealed class QAWorkspaceProtectionInput
    {
        public string RunId;
        // Copied captured fields: SHA-256 digests, except the numeric undo.group value.
        public Dictionary<string, string> Before, After;
        public bool BeforeComplete, AfterComplete;
        public bool BeforeUndoHistoryAvailable, AfterUndoHistoryAvailable;
        public bool FilesObserved, FilesEqual, EditorConfigurationEqual, CleanupConfirmed;
        // The caller must establish these from the owned session outcome and audited call path;
        // a button event by itself cannot establish successful cancellation or isolation.
        public bool IsolatedStopConfirmed, UndoCallPathReviewed;
        public QAUndoInputEvidence Input;
    }

    public sealed class QAWorkspaceProtectionResult
    {
        public bool RawEqual;
        public string[] ChangedKeys = new string[0];
        public string[] ProtectedChangedKeys = new string[0];
        public string[] MissingKeys = new string[0];
        public string ProtectedStatus = "INCONCLUSIVE";
        public string UndoDiagnostic = "OBSERVATION_FAILED";
        public string Reason;
        public string ObservedScope = "캡처된 Scene·Selection·Editor 상태, 보호 파일 및 관찰 가능한 Undo 이름 목록·커서입니다. Undo 내부 복원 데이터 전체는 포함하지 않습니다.";
        public int? BeforeGroup, AfterGroup;
        public long? GroupDelta;
    }

    /// <summary>
    /// Narrow protection contract for the opt-in Basic Shop manual-stop review only.
    /// It does not replace the existing general Workspace/Fingerprint comparison.
    /// Raw changes remain visible; only one evidenced input-associated group increment may
    /// be distinguished from protected content. Unknown fields remain protected.
    /// </summary>
    public static class QAWorkspaceProtection
    {
        private static readonly string[] RequiredKeys =
        {
            "workspace.sceneOrder", "workspace.activeScene", "workspace.setup", "workspace.prefabStage",
            "selection.objects", "selection.active", "selection.context",
            "undo.group", "undo.name", "undo.history",
            "editor.playing", "editor.playTransition", "editor.playStartScene"
        };

        public static QAWorkspaceProtectionResult Evaluate(QAWorkspaceProtectionInput input)
        {
            var result = new QAWorkspaceProtectionResult();
            if (input == null)
            {
                result.Reason = "Workspace 판정 입력이 없습니다.";
                return result;
            }

            var before = input.Before ?? new Dictionary<string, string>(StringComparer.Ordinal);
            var after = input.After ?? new Dictionary<string, string>(StringComparer.Ordinal);
            var keys = before.Keys.Union(after.Keys, StringComparer.Ordinal)
                .OrderBy(key => key, StringComparer.Ordinal).ToArray();
            result.ChangedKeys = keys.Where(key => !before.TryGetValue(key, out string previous)
                || !after.TryGetValue(key, out string current)
                || !string.Equals(previous, current, StringComparison.Ordinal)).ToArray();
            result.ProtectedChangedKeys = result.ChangedKeys.Where(key => key != "undo.group").ToArray();
            result.MissingKeys = RequiredKeys.Where(key => !before.ContainsKey(key) || !after.ContainsKey(key))
                .Concat(keys.Where(key => !before.ContainsKey(key) || !after.ContainsKey(key)))
                .Distinct(StringComparer.Ordinal).OrderBy(key => key, StringComparer.Ordinal).ToArray();
            // Raw equality includes the existing file/configuration protection dimensions.
            // Completion/history availability is checked separately, never inferred from equality.
            result.RawEqual = input.Before != null && input.After != null && result.ChangedKeys.Length == 0
                && input.FilesObserved && input.FilesEqual && input.EditorConfigurationEqual;

            result.BeforeGroup = ReadGroup(before);
            result.AfterGroup = ReadGroup(after);
            if (result.BeforeGroup.HasValue && result.AfterGroup.HasValue)
                result.GroupDelta = (long)result.AfterGroup.Value - result.BeforeGroup.Value;

            string observationFailure = ObservationFailure(input, before, after, result);
            if (observationFailure != null)
            {
                result.Reason = observationFailure;
                return result;
            }

            long delta = result.GroupDelta.Value;
            result.UndoDiagnostic = delta == 0 ? "SAME"
                : delta < 0 ? "DECREASE_OR_RESET"
                : delta != 1 ? "UNEXPECTED_CHANGE" : "UNEXPLAINED_CHANGE";

            if (result.ProtectedChangedKeys.Length != 0 || !input.FilesEqual || !input.EditorConfigurationEqual)
            {
                result.Reason = "Undo 그룹 외 보호 성분 또는 보호 파일·Editor 설정이 변경되었습니다. 입력 증가로 정상 처리하지 않습니다.";
                return result;
            }
            if (!input.CleanupConfirmed)
            {
                result.Reason = "소유 자원 정리가 확인되지 않아 보호 인수를 보류합니다.";
                return result;
            }
            if (delta == 0)
            {
                result.ProtectedStatus = "PASS";
                result.Reason = "관찰 가능한 보호 성분과 Undo 그룹이 동일하며 소유 정리가 확인되었습니다.";
                return result;
            }
            if (delta != 1)
            {
                result.Reason = delta < 0
                    ? "Undo 그룹 감소·초기화가 관찰되어 정상 입력 증가로 분류하지 않습니다."
                    : "Undo 그룹 증가 폭이 이번 단일 입력 계약과 달라 원인을 확정하지 않습니다.";
                return result;
            }
            if (!input.IsolatedStopConfirmed || !input.UndoCallPathReviewed)
            {
                result.Reason = "격리된 실제 중단 결과 또는 Undo 변경 호출 경로 검토 근거가 부족합니다.";
                return result;
            }
            string inputFailure = InputFailure(input, result.BeforeGroup.Value, result.AfterGroup.Value);
            if (inputFailure != null)
            {
                result.Reason = inputFailure;
                return result;
            }

            result.UndoDiagnostic = "INPUT_ASSOCIATED_INCREASE";
            result.ProtectedStatus = "PASS";
            result.Reason = "단일 실제 Stop 입력 구간의 Undo 그룹 증가와 관찰 가능한 보호 성분 보존·격리 중단·소유 정리가 함께 확인되었습니다. 원시 불일치는 보존합니다.";
            return result;
        }

        private static string ObservationFailure(QAWorkspaceProtectionInput input,
            Dictionary<string, string> before, Dictionary<string, string> after,
            QAWorkspaceProtectionResult result)
        {
            if (string.IsNullOrWhiteSpace(input.RunId) || input.Before == null || input.After == null
                || !input.BeforeComplete || !input.AfterComplete || result.MissingKeys.Length != 0)
                return "실행 ID 또는 필수 전후 보호 관찰이 누락·불완전합니다.";
            if (!input.BeforeUndoHistoryAvailable || !input.AfterUndoHistoryAvailable)
                return "관찰 가능한 Undo 이름 목록·커서를 전후 모두 확인하지 못했습니다.";
            if (!input.FilesObserved)
                return "보호 파일 관찰이 완료되지 않았습니다.";
            if (!result.GroupDelta.HasValue)
                return "Undo 그룹 번호 관찰값이 없거나 유효하지 않습니다.";
            if (before.Any(pair => pair.Key != "undo.group" && !IsDigest(pair.Value))
                || after.Any(pair => pair.Key != "undo.group" && !IsDigest(pair.Value)))
                return "보호 성분의 캡처 해시가 없거나 유효하지 않습니다.";
            return null;
        }

        private static string InputFailure(QAWorkspaceProtectionInput input, int before, int after)
        {
            QAUndoInputEvidence evidence = input.Input;
            if (evidence == null || evidence.RunId != input.RunId || evidence.ConflictingInput
                || !string.IsNullOrEmpty(evidence.Error))
                return "Stop 입력 증거가 없거나 실행 ID·입력 충돌·관찰 오류가 있습니다.";
            QAUndoObservation[] observations = { evidence.Previous, evidence.MouseDown, evidence.MouseUp,
                evidence.Handler, evidence.AfterCancel, evidence.AfterCleanup };
            if (observations.Any(item => !ValidObservation(item, input.RunId)))
                return "Stop 입력 전후의 그룹·실행 ID·시각 관찰이 누락되었거나 유효하지 않습니다.";
            if (evidence.MouseDown.EventType != "MouseDown" || evidence.MouseUp.EventType != "MouseUp"
                || !evidence.MouseDown.InsideStopButton || !evidence.MouseUp.InsideStopButton
                || evidence.Handler.EventType != "StopButton")
                return "실제 Stop 버튼의 MouseDown·MouseUp·handler 접수 연결을 확인하지 못했습니다.";
            for (int i = 1; i < observations.Length; i++)
                if (observations[i].Seconds < observations[i - 1].Seconds
                    || ParseUtc(observations[i].Utc) < ParseUtc(observations[i - 1].Utc))
                    return "Stop 입력·Cancel·정리 관찰의 시각 순서가 충돌합니다.";
            if (evidence.MouseDown.Seconds - evidence.Previous.Seconds > 1.0)
                return "입력 전 가장 가까운 유효 관찰이 1초를 초과하여 입력 증가 대응을 확정하지 않습니다.";
            if (evidence.Previous.Group != before || observations.Skip(1).Any(item => item.Group != after))
                return "직전 관찰부터 입력·handler·Cancel·정리까지의 그룹 값이 전후 캡처와 대응하지 않습니다.";
            return null;
        }

        private static bool ValidObservation(QAUndoObservation observation, string runId)
        {
            DateTimeOffset utc;
            return observation != null && observation.RunId == runId && observation.Group.HasValue
                && observation.Group.Value >= 0 && !string.IsNullOrEmpty(observation.Phase)
                && !string.IsNullOrEmpty(observation.EventType)
                && !double.IsNaN(observation.Seconds) && !double.IsInfinity(observation.Seconds)
                && observation.Seconds >= 0 && DateTimeOffset.TryParse(observation.Utc,
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out utc) && utc.Offset == TimeSpan.Zero;
        }

        private static DateTimeOffset ParseUtc(string utc)
            => DateTimeOffset.Parse(utc, CultureInfo.InvariantCulture, DateTimeStyles.None);

        private static int? ReadGroup(Dictionary<string, string> fields)
        {
            int group;
            return fields.TryGetValue("undo.group", out string value)
                && int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out group)
                && group >= 0 ? group : (int?)null;
        }

        private static bool IsDigest(string value)
            => value != null && value.Length == 64 && value.All(character => character >= '0' && character <= '9'
                || character >= 'a' && character <= 'f' || character >= 'A' && character <= 'F');
    }
}
#endif
