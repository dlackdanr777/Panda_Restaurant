#if UNITY_EDITOR
using System;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace PandaRestaurant.Editor.QAMachine
{
    internal sealed class QAUiCenterPanel
    {
        string readiness, message;
        bool inspected, manualStopReview;
        QAUiCenterScenario selected = QAUiCenterScenario.BasicShop;
        public void Draw(GUIStyle wrap)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField(QAUiCenterController.IsRunning ? "화면 검사 현재 진행 중" : "화면 검사 현재 실행 없음", EditorStyles.boldLabel);
            if (QAUiCenterController.IsRunning)
            {
                EditorGUILayout.LabelField("현재 화면 실행 ID: " + QAUiCenterController.RunningRunId + " · " + Label(QAUiCenterController.Phase), wrap);
                const string stopLabel = "화면 관찰 중단·소유 정리 (Esc)";
                Rect stopRect = GUILayoutUtility.GetRect(new GUIContent(stopLabel), GUI.skin.button, GUILayout.ExpandWidth(true));
                QAUiCenterController.ObserveStopButtonInput(Event.current, stopRect);
                if (GUI.Button(stopRect, stopLabel)) QAUiCenterController.Stop("User requested Stop", "StopButton");
                if (QAUiCenterController.IsManualStopCheckpointWaiting)
                {
                    EditorGUILayout.HelpBox("QA 수동 중단 검수 지점입니다. 실제 구매·저장이 확정됐으며 다음 사례는 아직 시작하지 않았습니다. 위 중단 버튼을 눌러 정리하십시오. 기존 120초 제한은 계속 적용됩니다.", MessageType.Info);
                    if (GUILayout.Button("중단 없이 확인 지점 해제·기존 흐름 계속")) QAUiCenterController.ContinueManualStopReview();
                }
            }
            using (new EditorGUI.DisabledScope(QAUiCenterController.IsRunning))
            {
                var next = (QAUiCenterScenario)EditorGUILayout.Popup("관찰할 화면", (int)selected,
                    new[] { "06A · 토큰 교환소 열기·닫기", "06D · 기본 상점 Gold·구매 버튼", "06D · 구매 버튼 오류 보완 1사례" });
                if (next != selected) { selected = next; inspected = false; message = null; manualStopReview = false; }
            }
            bool shop = selected != QAUiCenterScenario.TokenExchange;
            bool correction = selected == QAUiCenterScenario.BasicShopButtonCorrection;
            EditorGUILayout.LabelField(correction ? "06D · 구매 버튼 오류 보완" : shop ? "06D · 기본 상점 최소 UI 검사" : "06A · 토큰 교환소 화면 관찰", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(correction ? "새 소유 상태 준비 → 구매 버튼 정상 표시 확인 → 버튼 숨김 오류 1개 검출 → 닫기·정리" : shop ? "정상 상태: 구매 전 표시 → 구매 이벤트 1회 → Gold 갱신 → 닫기; 별도 상태 2개에서 표시 오류 검출 → 정리" : "열기 → 입장 완료 → 닫기 → 같은 메모리 상태로 재진입 → 최종 닫기·정리", wrap);
            EditorGUILayout.LabelField(correction ? "구매 버튼 오류만 독립 소유 상태 1개에서 보완합니다. 구매·저장은 0회입니다. 정상 구매와 Gold 오류는 최초 보고서 증거를 재사용하며 이번 횟수·판정에 병합하지 않습니다." : shop ? "Gold와 TABLE01_01 필수 구매 버튼만 검사합니다. 독립 소유 메모리 상태 3개, 정상 구매 1회, 표시 오류 주입 2개로 고정합니다. Skip·정산·실계정은 호출하지 않습니다." : "실제 토큰 교환소 객체를 비 Play 소유 미리보기에서 관찰합니다. 구매·지급·광고·결제는 실행하지 않습니다.", wrap);
            EditorGUILayout.LabelField(correction ? "오류 화면 FAIL과 검사기 검출 PASS를 구분합니다. 실제 소유 UI의 표시 오류만 관찰하며 구매 이벤트는 전달하지 않습니다." : shop ? "오류 화면의 FAIL과 의도한 오류 검출의 도구 PASS를 구분합니다. 실제 UI 이벤트 전달이며 물리 터치·모든 픽셀 가림 검사가 아닙니다." : "표시 상태·완료 신호 검사와 미술·잘림·터치의 시각 검수는 별도입니다.", wrap);
            if (!inspected && !QAUiCenterController.IsRunning) Inspect();
            using (new EditorGUI.DisabledScope(QAUiCenterController.IsRunning))
                if (GUILayout.Button("화면 실행 준비 다시 확인")) Inspect();
            EditorGUILayout.HelpBox(readiness == null ? "선택 화면 준비됨 · 실행 요청 시 다시 확인합니다." : "사전 차단: " + readiness,
                readiness == null ? MessageType.Info : MessageType.Warning);
            if (selected == QAUiCenterScenario.BasicShop)
                using (new EditorGUI.DisabledScope(QAUiCenterController.IsRunning))
                    manualStopReview = EditorGUILayout.ToggleLeft("06F 검수용 · 구매·저장 확정 뒤 수동 중단 확인 지점 사용 (이번 1회)", manualStopReview);
            using (new EditorGUI.DisabledScope(QAUiCenterController.IsRunning || readiness != null))
                if (GUILayout.Button(correction ? "구매 버튼 오류 보완 1사례 검사 1회" : shop ? manualStopReview ? "기본 상점 수동 중단 검수 1회" : "기본 상점 정상·오류 3사례 검사 1회" : "토큰 교환소 열기·닫기·재진입 1회", GUILayout.Height(28)))
                {
                    try { message = null; QAUiCenterController.Start("UserButton", selected, manualStopReview); manualStopReview = false; }
                    catch (Exception error) { message = QAReportWriter.Sanitize(error.Message); Inspect(); }
                }
            if (QAUiCenterController.IsRunning)
            {
                EditorGUILayout.LabelField("현재 단계: " + (QAUiCenterController.IsManualStopCheckpointWaiting ? "QA 수동 검수 지점 · 실제 중단 버튼 입력 대기" : shop && QAUiCenterController.Phase == "ObserveEntrance" ? (correction ? "구매 버튼 정상 표시·오류 검출 관찰" : "정상·오류 표시 및 구매 갱신 관찰") : Label(QAUiCenterController.Phase)), wrap);
                var texture = QAUiCenterController.PreviewTexture;
                if (texture != null)
                {
                    Rect rect = GUILayoutUtility.GetRect(360, 260, GUILayout.ExpandWidth(true));
                    GUI.DrawTexture(rect, texture, ScaleMode.ScaleToFit, false);
                }
            }
            if (!string.IsNullOrEmpty(message ?? QAUiCenterController.LastError)) EditorGUILayout.HelpBox(message ?? QAUiCenterController.LastError, MessageType.Warning);
            var result = QAUiCenterController.LastExecution;
            if (result != null)
            {
                EditorGUILayout.LabelField("상태 검사 " + result["Checks"] + " · 소유 정리 " + result["Cleanup"] + " · Workspace " + result["Workspace"], wrap);
                if (result["WorkspaceProtection"] is JObject)
                {
                    EditorGUILayout.LabelField("원시 Workspace " + result["RawWorkspace"] + " · 관찰 보호 " + result["Workspace"]
                        + " · Undo 그룹 " + result["UndoGroupDiagnostic"], wrap);
                    EditorGUILayout.LabelField((string)result["WorkspaceObservedScope"], wrap);
                }
                EditorGUILayout.LabelField("마지막 화면 실행 ID: " + ((string)result["RunId"] ?? "이전 형식: 보고서에서 확인"), wrap);
                var recordedCases = result["SelectedCases"] as JArray;
                string kind = (bool?)result["ManualStopReview"] == true ? "QA 수동 중단 검수 지점 사용"
                    : (string)result["ScenarioId"] != "UI.BASIC_SHOP.GOLD_TABLE01_01" ? "토큰 교환소 관찰"
                    : recordedCases != null && recordedCases.Count == 1 && (string)recordedCases[0] == "fault-button" ? "구매 버튼 오류 보완 1사례"
                    : recordedCases != null && recordedCases.Count == 3 ? "기본 상점 정상·오류 3사례" : "선택 사례: 보고서에서 확인";
                EditorGUILayout.LabelField("마지막 실행 범위: " + kind + " / " + result["ScenarioId"], wrap);
                EditorGUILayout.LabelField("화면 증거: " + result["ScreenVerification"] + " · 경제 적정성: 평가하지 않음", wrap);
                foreach (var value in result["Cases"] as JArray ?? new JArray())
                {
                    var item = value as JObject; if (item == null) continue;
                    EditorGUILayout.LabelField((string)item["Id"] + ((bool?)item["Injected"] == true ? " · 의도한 오류" : " · 정상 화면") +
                        " / 화면 " + item["ScreenStatus"] + " / 검사기 " + item["ToolVerification"], wrap);
                }
                EditorGUILayout.LabelField((string)result["Reason"], wrap);
                if (GUILayout.Button("최근 화면 관찰 보고서 열기")) QAUiCenterController.OpenLastReport();
            }
            EditorGUILayout.EndVertical();
        }
        void Inspect() { readiness = QAUiCenterController.CanStart(selected); inspected = true; }
        public void OnOwnerWindowClosed() { QAUiCenterController.Stop("QA center owner window closed"); }
        static string Label(string value)
        {
            switch (value)
            {
                case "PREPARING": case "Preparing": return "소유 준비";
                case "OpenRequested": return "열기 요청";
                case "ObserveEntrance": return "입장 완료 관찰";
                case "CloseRequested": return "닫기 요청";
                case "ObserveClosed": return "닫힘 관찰";
                case "ReenterRequested": return "재진입 요청";
                case "ObserveReentry": return "재입장 완료 관찰";
                case "FinalClose": return "최종 닫기";
                case "CLEANUP": case "Cleanup": return "소유 정리";
                default: return "종료";
            }
        }
    }
}
#endif
