#if UNITY_EDITOR
using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace PandaRestaurant.Editor.QAMachine
{
    public sealed class QAEconomyObservationPanel
    {
        QAEconomyObservationMemoryContract contract;
        JObject evidence;
        string evidencePath, message, identity = "증거 미선택";
        bool showContract, showEvidence;
        QAEconomySkipProductionBridge ownedBridge = null;
        QAEconomyCenterController.Readiness readiness;

        // Only the explicit normal-Editor controller may attach this panel's owned bridge.
        internal void AttachOwnedBridge(QAEconomySkipProductionBridge bridge)
        {
            if (bridge == null || !bridge.OwnsWindow(this) || ownedBridge != null)
                throw new InvalidOperationException("Only this panel's single owned bridge may be attached.");
            ownedBridge = bridge;
        }
        public void OnOwnerWindowClosed()
        {
            QAEconomyCenterController.Stop(this, "Owning QA window closed");
        }
        internal void DetachOwnedBridge(QAEconomySkipProductionBridge bridge)
        { if (ReferenceEquals(ownedBridge, bridge)) ownedBridge = null; }
        internal void StartExplicit(string source = "UserButton", string readinessPath = null)
            => QAEconomyCenterController.Start(this, source, readinessPath);
        public void Stop() => QAEconomyCenterController.Stop(this);

        public void Draw(string root, GUIStyle wrap)
        {
            EditorGUILayout.LabelField("05H · 초기 상태·Skip 관찰", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("명시적 실행마다 새 소유 메모리 프로필에서 Stage1/2/3 → 준비 → 직접 Skip → 저장 내용 → 정리·Workspace를 확인합니다. 실제 계정/서버 저장, Play, 게임 화면 연출, 장기 무과금/과금·경제 밸런스는 범위 밖입니다.", MessageType.Info);
            if (readiness == null) readiness = QAEconomyCenterController.GetReadiness(root);
            if (GUILayout.Button("실행 준비 증거 다시 확인")) Run(() => readiness = QAEconomyCenterController.GetReadiness(root));
            string blocker = QAEconomyCenterController.CanStart(root, readiness);
            EditorGUILayout.HelpBox(blocker ?? readiness.Reason, blocker == null ? MessageType.Info : MessageType.Warning);
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(blocker != null))
                if (GUILayout.Button("초기 상태·Skip 관찰 실행")) Run(() => StartExplicit());
            using (new EditorGUI.DisabledScope(!QAEconomyCenterController.IsRunning))
                if (GUILayout.Button("관찰 중단 (Esc)")) Stop();
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(QAEconomyCenterController.LastReportDirectory)))
                if (GUILayout.Button("마지막 보고서 열기")) Run(QAEconomyCenterController.OpenLastReport);
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.LabelField("현재 단계: " + QAEconomyCenterController.Phase + " · 새 프로필 시도 " + QAEconomyCenterController.ProfileAttempts, wrap);
            var live = QAEconomyCenterController.CurrentRecord;
            if (live != null)
                EditorGUILayout.LabelField("실제 Bridge: Stage 적용 " + live.StageApplications.Count + " · 준비 완료 "
                    + live.Points.FindAll(x => x.Kind == "PreparationConfirmedBeforeSkip").Count + " · Skip " + live.ActualSkipInvocations
                    + " · 저장 요청 " + live.ProductionRequests.Count + " · 성공 응답 " + live.ProductionRequests.FindAll(x => x.Status == "Success" && x.CallbackCompleted).Count, wrap);
            var final = QAEconomyCenterController.LastExecution;
            if (final != null)
            {
                EditorGUILayout.LabelField("실행 " + (string)final["Execution"] + " · 응답 " + (string)final["SaveResponses"] + " · 저장 내용 " + (string)final["SaveContent"]
                    + " · 정리 " + (string)final["Cleanup"] + " · Workspace " + (string)final["Workspace"], wrap);
                EditorGUILayout.LabelField("실행 출처: " + (string)final["RequestSource"] + " · 전체 프로필 재로드: 미검증 · " + QAEconomyCenterController.LastReportDirectory, wrap);
            }
            if (!string.IsNullOrEmpty(QAEconomyCenterController.LastError)) EditorGUILayout.HelpBox(QAEconomyCenterController.LastError, MessageType.Warning);
            if (GUILayout.Button("신규 저장 원천 계약 읽기 · 정적 파일만")) Run(() => contract = QAEconomyObservationMemory.ReadContract(root));
            if (GUILayout.Button("05E / 05F 공통 증거 보고서 선택")) Run(() =>
            {
                string path = EditorUtility.OpenFilePanel("05E / 05F report.json", Path.Combine(root, QAEconomyProductionPreparation.RelativeOutputRoot), "json");
                if (string.IsNullOrEmpty(path)) return;
                var loaded = QAEconomyObservationReport.ReadCompatible(root, path);
                bool match = QAEconomyObservationReport.SourcesMatch(root, loaded)
                    && (loaded["EconomyObservation"]?["ProductionBridge"] == null || QAEconomyProductionPreparation.ProductionSourcesMatch(root, loaded));
                evidence = loaded; evidencePath = path;
                identity = match ? "선택 기록의 소스와 현재 지문 일치 (DLL·검사 범위는 연결 증거 참조)" : "과거/미확인 소스 대응 · 선택 기록을 현재 검증으로 승격하지 않음";
            });
            if (!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message, MessageType.Info);
            EditorGUILayout.LabelField(identity, wrap);
            if (evidence != null)
            {
                EditorGUILayout.LabelField("선택 외부 검사: " + (string)evidence["EconomyObservation"]?["ToolVerification"], wrap);
                EditorGUILayout.LabelField("선택 당시 연결: " + (string)evidence["EconomyObservation"]?["ProductionConnection"] + " · 격리: " + (string)evidence["EconomyObservation"]?["ProductionIsolation"], wrap);
                EditorGUILayout.LabelField(evidencePath, wrap);
                if (GUILayout.Button("선택 증거 위치 열기")) EditorUtility.RevealInFinder(evidencePath);
                showEvidence = EditorGUILayout.Foldout(showEvidence, "선택 상세 · 합성 입력과 예상 계약 (실제 결과 아님)");
                if (showEvidence) EditorGUILayout.TextArea(evidence.ToString(), wrap);
            }
            showContract = EditorGUILayout.Foldout(showContract, "입력 상세 · 신규 저장과 Skip 직전 구분");
            if (showContract)
                EditorGUILayout.LabelField(contract == null ? "원천 계약을 아직 읽지 않았습니다. 미확정값은 null로 유지합니다."
                    : QAEconomyStore.ToJson(contract), wrap);
        }

        void Run(Action action) { try { action(); message = null; } catch (Exception e) { message = QAReportWriter.Sanitize(e.Message); } }
    }
}
#endif
