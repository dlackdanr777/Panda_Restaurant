#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PandaRestaurant.Editor.QAMachine
{
    // Detached records only. No game/Unity object, reflection, subscription, file IO or execution entry point.
    [Serializable] public sealed class QAEconomySkipObservationRecord
    {
        public int? SchemaVersion = 1;
        public string ObservationId, RecordKind, BranchId, Evidence;
        public string HookStatus = "UNAPPLIED", IsolationStatus = "NOT_AVAILABLE", ExecutionAuthorizationStatus = "NOT_GRANTED";
        public string PreparationStatus, PreparationSaveDisposition, CompletionStatus, CompletionSaveDisposition;
        public bool? PreparationPlacementConfirmed, CompletionSkipped;
        public int? CompletionCount;
        public QAEconomySkipObservationFrame Before, After;
    }
    [Serializable] public sealed class QAEconomySkipObservationFrame
    {
        public string CapturedUtc, Point, ScenePath, UnlockFloor;
        public decimal? Gold, TotalAddMoney, DailyAddMoney, WeeklyAddMoney, Score, Tip;
        // Preserve source Single text (ToString("R", InvariantCulture)); never reinterpret it as currency precision.
        public string SatisfactionRaw, FeverGaugeRaw;
        public bool? IsTutorialStart, IsFirstTutorialClear, FirstTutorialStartRewardGranted, OperationCurrent;
        public List<string> OwnedFurnitureIds, OwnedKitchenIds, EquippedFurnitureIds, EquippedKitchenIds;
        public List<QAEconomySkipObservedLevel> Recipes;
        public List<QAEconomySkipObservedStaff> Staff;
    }
    [Serializable] public sealed class QAEconomySkipObservedLevel { public string Id; public int? Level; }
    [Serializable] public sealed class QAEconomySkipObservedStaff { public string Id, Floor, Role; public int? Level; }
    [Serializable] public sealed class QAEconomySkipObservationValidation
    {
        public bool FormatValid;
        public string Status = "FORMAT_BLOCKED", Scope = "FORMAT_ONLY_NOT_RUNTIME_VERIFIED";
        public string GameComparison = "NOT_VERIFIED";
        public List<QAEconomyModelProblem> Issues = new List<QAEconomyModelProblem>();
    }
    public static class QAEconomySkipObservation
    {
        public const string Branch = "FIRST_DESCRIPTION_PLAYER_SKIP_CONFIRMED_BEFORE_FIRST_CUSTOMER";
        public const string BeforePoint = "BEFORE_SKIP_GIVE_RECIPE";
        public const string AfterPoint = "AFTER_CONFIRMED_COMPLETION_AND_CLOSE";
        public static QAEconomySkipObservationValidation Validate(QAEconomySkipObservationRecord record)
        {
            var result = new QAEconomySkipObservationValidation();
            Action<string, string, string> issue = (code, field, message) => result.Issues.Add(new QAEconomyModelProblem { Code = code, Field = field, Message = message });
            if (record == null) { issue("OBS_RECORD_MISSING", "Record", "기록이 없습니다."); return result; }
            if (record.SchemaVersion != 1) issue("OBS_SCHEMA", "SchemaVersion", "버전 1이 필요합니다.");
            Required(record.ObservationId, "ObservationId", issue); Required(record.Evidence, "Evidence", issue);
            if (record.RecordKind != "FIXED_INPUT_FORMAT_TEST" && record.RecordKind != "RUNTIME_RECORD_UNVERIFIED")
                issue("OBS_RECORD_KIND", "RecordKind", "고정 입력 형식 검사와 미검증 런타임 기록을 구분하십시오.");
            if (record.BranchId != Branch) issue("OBS_BRANCH", "BranchId", "첫 설명의 플레이어 Skip 범위가 아닙니다.");
            Required(record.HookStatus, "HookStatus", issue); Required(record.IsolationStatus, "IsolationStatus", issue);
            Required(record.ExecutionAuthorizationStatus, "ExecutionAuthorizationStatus", issue);
            Required(record.PreparationStatus, "PreparationStatus", issue); Required(record.PreparationSaveDisposition, "PreparationSaveDisposition", issue);
            Required(record.CompletionStatus, "CompletionStatus", issue); Required(record.CompletionSaveDisposition, "CompletionSaveDisposition", issue);
            Present(record.PreparationPlacementConfirmed, "PreparationPlacementConfirmed", issue); Present(record.CompletionSkipped, "CompletionSkipped", issue);
            if (!record.CompletionCount.HasValue || record.CompletionCount.Value < 0) issue("OBS_FIELD_MISSING_OR_RANGE", "CompletionCount", "관찰된 비음수 완료 건수가 필요합니다.");
            Frame(record.Before, "Before", BeforePoint, issue); Frame(record.After, "After", AfterPoint, issue);
            if (record.Before != null && record.After != null && TryTime(record.Before.CapturedUtc, out var before) && TryTime(record.After.CapturedUtc, out var after) && after < before)
                issue("OBS_TIME_ORDER", "After.CapturedUtc", "후 기록이 전 기록보다 빠릅니다.");
            result.FormatValid = result.Issues.Count == 0;
            result.Status = result.FormatValid ? "FORMAT_VALID" : "FORMAT_BLOCKED";
            // Format validity never verifies source equivalence, supplied permission/isolation labels, or actual play.
            return result;
        }
        static void Frame(QAEconomySkipObservationFrame frame, string field, string point, Action<string, string, string> issue)
        {
            if (frame == null) { issue("OBS_FRAME_MISSING", field, "전후 프레임이 필요합니다."); return; }
            if (frame.Point != point) issue("OBS_POINT", field + ".Point", "관찰 위치를 명시된 전/후 지점과 연결하십시오.");
            if (!TryTime(frame.CapturedUtc, out _)) issue("OBS_TIME", field + ".CapturedUtc", "UTC 오프셋을 포함한 ISO 시각이 필요합니다.");
            if (frame.ScenePath != "Assets/Scenes/Stage1.unity") issue("OBS_SCENE", field + ".ScenePath", "원본 Stage1 경로가 필요합니다.");
            Required(frame.UnlockFloor, field + ".UnlockFloor", issue);
            Number(frame.Gold, long.MaxValue, field + ".Gold", issue); Number(frame.TotalAddMoney, long.MaxValue, field + ".TotalAddMoney", issue);
            Number(frame.DailyAddMoney, long.MaxValue, field + ".DailyAddMoney", issue); Number(frame.WeeklyAddMoney, long.MaxValue, field + ".WeeklyAddMoney", issue);
            Number(frame.Score, int.MaxValue, field + ".Score", issue); Number(frame.Tip, int.MaxValue, field + ".Tip", issue);
            SingleText(frame.SatisfactionRaw, field + ".SatisfactionRaw", issue); SingleText(frame.FeverGaugeRaw, field + ".FeverGaugeRaw", issue);
            Present(frame.IsTutorialStart, field + ".IsTutorialStart", issue); Present(frame.IsFirstTutorialClear, field + ".IsFirstTutorialClear", issue);
            Present(frame.FirstTutorialStartRewardGranted, field + ".FirstTutorialStartRewardGranted", issue); Present(frame.OperationCurrent, field + ".OperationCurrent", issue);
            Ids(frame.OwnedFurnitureIds, field + ".OwnedFurnitureIds", issue); Ids(frame.OwnedKitchenIds, field + ".OwnedKitchenIds", issue);
            Ids(frame.EquippedFurnitureIds, field + ".EquippedFurnitureIds", issue); Ids(frame.EquippedKitchenIds, field + ".EquippedKitchenIds", issue);
            if (frame.Recipes == null) issue("OBS_LIST_MISSING", field + ".Recipes", "미수집과 실제 빈 목록을 구분하십시오.");
            else
            {
                Ids(frame.Recipes.Select(x => x?.Id).ToList(), field + ".Recipes", issue);
                foreach (var item in frame.Recipes) if (item == null || !item.Level.HasValue || item.Level.Value < 1) issue("OBS_LEVEL", field + ".Recipes", "명시적인 메뉴 레벨이 필요합니다.");
            }
            if (frame.Staff == null) issue("OBS_LIST_MISSING", field + ".Staff", "미수집과 실제 빈 목록을 구분하십시오.");
            else
            {
                Ids(frame.Staff.Select(x => x?.Id).ToList(), field + ".Staff", issue);
                foreach (var item in frame.Staff)
                    if (item == null || !item.Level.HasValue || item.Level.Value < 1 || String.IsNullOrWhiteSpace(item.Floor) || String.IsNullOrWhiteSpace(item.Role))
                        issue("OBS_STAFF", field + ".Staff", "직원 레벨·층·역할(미배치면 명시값)이 필요합니다.");
            }
        }
        static void Number(decimal? value, decimal max, string field, Action<string, string, string> issue)
        {
            if (!value.HasValue) issue("OBS_VALUE_MISSING", field, "미수집을 0으로 채우지 않습니다.");
            else if (value < 0 || value > max || decimal.Truncate(value.Value) != value.Value) issue("OBS_INTEGER_PRECISION", field, "원천 비음수 정수 저장 범위가 필요합니다. 반올림하지 않습니다.");
        }
        static void SingleText(string text, string field, Action<string, string, string> issue)
        {
            if (String.IsNullOrWhiteSpace(text) || !float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || float.IsNaN(value) || float.IsInfinity(value))
                issue("OBS_SINGLE_TEXT", field, "유한한 원천 Single의 invariant 문자열이 필요합니다.");
        }
        static void Ids(List<string> ids, string field, Action<string, string, string> issue)
        {
            if (ids == null) issue("OBS_LIST_MISSING", field, "미수집과 실제 빈 목록을 구분하십시오.");
            else if (ids.Any(String.IsNullOrWhiteSpace) || ids.Distinct(StringComparer.Ordinal).Count() != ids.Count) issue("OBS_IDS", field, "비어 있지 않은 중복 없는 ID가 필요합니다.");
        }
        static bool TryTime(string text, out DateTimeOffset time)
        {
            time = default(DateTimeOffset);
            return !String.IsNullOrWhiteSpace(text) && (text.EndsWith("Z", StringComparison.Ordinal) || text.EndsWith("+00:00", StringComparison.Ordinal))
                && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out time);
        }
        static void Present(bool? value, string field, Action<string, string, string> issue)
        { if (!value.HasValue) issue("OBS_FLAG_MISSING", field, "미수집 플래그를 false로 바꾸지 않습니다."); }
        static void Required(string value, string field, Action<string, string, string> issue)
        { if (String.IsNullOrWhiteSpace(value)) issue("OBS_FIELD_MISSING", field, "필수 기록 근거가 없습니다."); }
    }
}
#endif
