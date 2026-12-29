#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace PandaRestaurant.Editor.QAMachine
{
    public sealed partial class QAMachineWindow
    {
        [SerializeField] private bool qaSimpleInitialized, qaSimpleShowAdvanced, qaSimpleLegacy;
        [SerializeField] private bool qaEndTime = true, qaEndPurchase, qaEndCustomers, qaEndGold;
        [SerializeField] private int qaEndSeconds = 60, qaEndCustomerCount = 1, qaEndGoldBasis;
        [SerializeField] private int qaEndGoldAmount = 100, qaMaximumSeconds = 600;
        [SerializeField] private string qaEndPurchaseId = "TABLE01_02";
        [SerializeField] private bool qaSkipIntro = true, qaSkipFirstTutorial = true, qaSoundEnabled;
        [SerializeField] private bool qaTestPurchaseEnabled;
        [SerializeField] private int qaTestPurchaseBudgetKrw;
        [SerializeField] private int qaExecutionPurpose;
        [SerializeField] private bool qaUiObservationEnabled = true;
        [SerializeField] private string qaRandomSettingsSeed = "";
        [SerializeField] private string qaCurrentRequestId, qaCurrentRunId, qaBoundSettingsJson;
        [SerializeField] private string qaCurrentOverviewMetadata, qaPreviousOverviewMetadata;
        [SerializeField] private bool qaCurrentOverviewIsBatch, qaPreviousOverviewIsBatch, qaBoundIsBatch;
        [SerializeField] private string qaAnalysisAttemptedRequest, qaCurrentReportError, qaSimpleNotice;
        [SerializeField] private string qaCompletedVisibleStatus;
        [SerializeField] private bool qaUserStopRequested, qaCancelledBeforePlayer;
        private double qaNextProgressRead, qaNextBuildCapabilityCheck;
        private string qaCapabilityBuild;
        private bool qaCapabilityAvailable;
        private JObject qaLiveProgress;
        private bool qaPlayerFinishObserved;
        private string qaCancellationCheckedRequest;
        [SerializeField] private bool qaReportGenerationActive;
        private readonly List<KeyValuePair<string, string>> qaPurchaseOptions = new List<KeyValuePair<string, string>>();

        private void InitializeSimpleAutoPlay()
        {
            if (!qaSimpleInitialized)
            {
                qaSimpleInitialized = true;
                qaPlayerPolicy = 3; qaPlayerSeed = 20261215;
                qaRunCountIndex = qaSeedMode = qaLoadSlot = qaSaveSlot = 0;
                qaPsychologyOn = false; qaPsychologyScenario = qaPsychologyRiskMode = 0;
                qaEndTime = true; qaEndSeconds = 60; qaSkipIntro = qaSkipFirstTutorial = true;
            }
            // This is the same explicit local QA route selected by the previous
            // visible checkbox. Build/service/ownership checks remain in StartConfigured.
            if (AP01QaPlayerLaunchController.DevelopmentValidationEnvironmentReady)
                AP01QaPlayerLaunchController.DevelopmentValidationRequested = true;
            RefreshSimpleBuilds(false);
            LoadSimplePurchaseOptions();
        }

        private void RefreshSimpleBuilds(bool selectNewest)
        {
            string previous = SelectedSimpleBuild;
            try
            {
                qaPlayerBuilds = AP01QaPlayerLaunchController.AvailableBuildIds();
                int retained = Array.IndexOf(qaPlayerBuilds, previous);
                qaPlayerBuildIndex = !selectNewest && retained >= 0 ? retained : 0;
                qaCapabilityBuild = null; qaNextBuildCapabilityCheck = 0;
            }
            catch (Exception ex)
            { qaPlayerBuilds = Array.Empty<string>(); qaSimpleNotice = "빌드 목록을 읽지 못했습니다: " + ex.Message; }
        }

        private string SelectedSimpleBuild => qaPlayerBuilds.Length == 0 ? null
            : qaPlayerBuilds[Mathf.Clamp(qaPlayerBuildIndex, 0, qaPlayerBuilds.Length - 1)];

        private void LoadSimplePurchaseOptions()
        {
            qaPurchaseOptions.Clear();
            // Read only the existing game's furniture CSV text. Never instantiate a
            // game manager, change the catalog, or use runtime account state in Editor.
            try
            {
                foreach (string kind in new[] { "Table", "Counter", "Rack", "Frame", "Flower", "Acc", "Wallpaper" })
                foreach (string line in File.ReadLines(Path.Combine(ProjectRoot,
                    "Assets/Resources/FurnitureData/CSVData/" + kind + "Data.csv"), Encoding.UTF8).Skip(1))
                {
                    string[] row = line.Trim().Split(',');
                    if (row.Length < 10) continue;
                    string id = row[0].Trim(), name = row[1].Trim(), money = row[7].Trim();
                    string floor = row[9].Trim();
                    bool gold = (money == "코인" || money == "게임 머니") && floor == "1층";
                    bool diamond = money == "다이아" && floor == "2층";
                    if (!Regex.IsMatch(id, @"\A[A-Z][A-Z0-9_-]{0,95}\z") || string.IsNullOrWhiteSpace(name) ||
                        (!gold && !diamond) ||
                        !int.TryParse(row[8].Trim(), out int price) || price < 0) continue;
                    qaPurchaseOptions.Add(new KeyValuePair<string, string>(id, name + " / " + id + " · " + (diamond ? "VIP 2층 · " : "1층 · ") + price.ToString("N0") + (diamond ? "D" : "G")));
                }
            }
            catch (Exception ex) { qaSimpleNotice = "구매 목표 목록을 읽지 못했습니다: " + ex.Message; }
        }

        internal JObject SimpleTerminationConditions() => new JObject {
            ["schemaVersion"] = 1, ["combination"] = "OR",
            ["timeSeconds"] = qaEndTime ? qaEndSeconds : 0,
            ["purchaseId"] = qaEndPurchase ? qaEndPurchaseId : "",
            ["customerCount"] = qaEndCustomers ? qaEndCustomerCount : 0,
            ["goldBasis"] = qaEndGoldBasis == 0 ? "business-income" : "current-balance",
            ["goldAmount"] = qaEndGold ? qaEndGoldAmount : 0,
            ["maxObservationSeconds"] = qaEndTime ? qaEndSeconds : qaMaximumSeconds
        };

        internal JObject SimpleTestPurchaseOptions()
        {
            var value = AP01QaRunSettings.DefaultTestPurchaseOptions();
            value["enabled"] = qaTestPurchaseEnabled;
            value["budgetKrw"] = qaTestPurchaseEnabled ? qaTestPurchaseBudgetKrw : 0;
            return value;
        }

        private string SimpleStartBlocker()
        {
            if (!AP01QaPlayerLaunchController.IsQaProject()) return "원본 프로젝트의 QA 도구에서 열어 주세요.";
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Editor Play를 종료한 뒤 시작하세요.";
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return "Unity 컴파일·갱신이 끝나면 시작할 수 있습니다.";
            if (AP01QaPlayerLaunchController.Busy) return CurrentSimpleRequestMatches
                ? "현재 실행 또는 정리를 마친 뒤 시작할 수 있습니다."
                : "다른 QA 실행·정리를 확인 중입니다. 종료 후에도 남으면 자세히 보기의 ‘실행 상태 다시 확인’을 눌러 주세요.";
            if (SelectedSimpleBuild == null) return "QA Player가 없습니다. 아래 ‘현재 원본으로 QA Player 준비’를 눌러 주세요.";
            if (qaCapabilityBuild != SelectedSimpleBuild || EditorApplication.timeSinceStartup >= qaNextBuildCapabilityCheck)
            {
                qaCapabilityBuild = SelectedSimpleBuild;
                qaCapabilityAvailable = AP01QaPlayerLaunchController.HasTerminationCapability(qaCapabilityBuild) &&
                    AP01QaPlayerLaunchController.HasIntroSkipCapability(qaCapabilityBuild) &&
                    AP01QaPlayerLaunchController.HasTestPurchaseCapability(qaCapabilityBuild);
                qaNextBuildCapabilityCheck = EditorApplication.timeSinceStartup + 3;
            }
            if (!qaCapabilityAvailable) return "선택한 구빌드는 현재 종료 조건·인트로·테스트 과금 설정을 지원하지 않습니다. 현재 원본으로 QA Player를 준비하세요.";
            string inputState = AP01QaGameInputs.Status(ProjectRoot, SelectedSimpleBuild, out string inputLabel);
            if (inputState != "CURRENT") return inputLabel + " · 자세히 보기에서 ‘현재 원본으로 QA Player 준비’를 사용하세요.";
            if (!AP01QaPlayerLaunchController.DevelopmentValidationEnvironmentReady)
                return "현재 프로젝트의 QA 실행 조건을 확인할 수 없습니다. 자세히 보기의 실행 상태를 확인하세요.";
            if (!AP01QaPlayerLaunchController.ValidateTerminationConditions(SimpleTerminationConditions(), out string reason)) return reason;
            try { AP01QaRunSettings.ValidateTestPurchaseOptions(SimpleTestPurchaseOptions()); }
            catch (ArgumentException) { return "회차당 가상 예산을 0원부터 1,000,000,000원 사이의 정수로 설정하세요. 테스트 과금 OFF의 예산은 0원입니다."; }
            if (qaPlayerPolicy < 3 || qaPlayerPolicy >= QaPlayerPolicyIds.Length) return "지원하는 플레이 성향을 선택하세요.";
            if (qaEndPurchase && !qaPurchaseOptions.Any(item => item.Key == qaEndPurchaseId)) return "지원하는 1층 Gold 또는 VIP 2층 다이아 가구를 구매 목표로 선택하세요.";
            if (qaPlayerSeed < 1 || (qaSeedMode == 1 && (long)qaPlayerSeed + qaRunCountIndex > int.MaxValue))
                return "시드와 반복 시드의 마지막 값을 1 이상의 정수 범위로 설정하세요.";
            if (qaRunCountIndex > 0 && (qaLoadSlot != 0 || qaSaveSlot != 0)) return "슬롯은 1회 실행에서 사용하세요. 반복 실행은 새 임시 계정을 사용합니다.";
            if (!qaSkipFirstTutorial && (qaLoadSlot != 0 || qaSaveSlot != 0 || qaPsychologyOn || qaPsychologyScenario != 0 || qaPsychologyRiskMode != 0))
                return "첫 튜토리얼 자연 진행은 새 계정·슬롯 없음·심리 OFF 설정을 사용하세요.";
            if ((qaLoadSlot != 0 || qaSaveSlot != 0) && qaSeedMode != 0) return "슬롯을 사용할 때는 고정 시드를 선택하세요.";
            if (qaLoadSlot != 0 && qaSaveSlot != 0 && qaLoadSlot != qaSaveSlot)
                return "불러온 슬롯에 저장하거나 저장 안 함을 선택하세요. 다른 슬롯으로의 저장은 현재 지원하지 않습니다.";
            if ((long)(qaRunCountIndex + 1) * (qaEndTime ? qaEndSeconds : qaMaximumSeconds) > 3600)
                return "순차 실행의 최대 관찰 시간 합계는 3,600초입니다. 시간 또는 횟수를 줄이세요.";
            if (!AP01QaPlayerLaunchController.PsychologyOptionsValid(QaPlayerPolicyIds[qaPlayerPolicy], qaPsychologyOn ? "on" : "off",
                PsychologyScenarios[Mathf.Clamp(qaPsychologyScenario, 0, 2)], PsychologyRiskModes[Mathf.Clamp(qaPsychologyRiskMode, 0, 1)]))
                return "지원하는 심리 설정 조합을 선택하세요.";
            if (qaExecutionPurpose != 0 && (qaLoadSlot != 0 || qaSaveSlot != 0 || qaPsychologyOn)) return "UI 집중점검·통제 진단은 새 임시 계정·저장 안 함·심리 OFF로 사용하세요.";
            if (qaExecutionPurpose == 2 && !qaUiObservationEnabled) return "통제 문자·UI 진단은 문자·UI 관측을 켜고 사용하세요.";
            return null;
        }

        private void DrawSimpleAutoPlayToolbar()
        {
            EditorGUILayout.Space(3);
            EditorGUILayout.LabelField("가상 플레이어 자동 플레이", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(SimpleVisibleStatus(), wrapLabel);
            if (SelectedSimpleBuild != null) { AP01QaGameInputs.Status(ProjectRoot, SelectedSimpleBuild, out string inputs); EditorGUILayout.LabelField(inputs, wrapLabel); }
            string blocker = SimpleStartBlocker();
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(blocker != null))
                    if (GUILayout.Button("시작", GUILayout.Height(34))) StartSimpleAutoPlay();
                bool canStop = CurrentSimpleRequestMatches &&
                    (AP01QaPlayerLaunchController.CanRequestSingleStop || AP01QaPlayerLaunchController.CanRequestBatchStop);
                using (new EditorGUI.DisabledScope(!canStop))
                    if (GUILayout.Button("중지", GUILayout.Height(34))) StopSimpleAutoPlay();
                using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(qaCurrentOverviewMetadata)))
                    if (GUILayout.Button("결과 보고서", GUILayout.Height(34))) OpenSimpleOverview(qaCurrentOverviewMetadata, qaCurrentOverviewIsBatch);
            }
            if (blocker != null && (!AP01QaPlayerLaunchController.Busy || !CurrentSimpleRequestMatches))
                EditorGUILayout.HelpBox(blocker, MessageType.Warning);
            bool retryUnboundCompletedRecord = !qaCancelledBeforePlayer && CanonicalSimpleId(qaCurrentRequestId) && !string.IsNullOrEmpty(qaBoundSettingsJson) &&
                !CurrentSimpleRequestMatches && string.IsNullOrEmpty(qaCurrentOverviewMetadata) && !AP01QaPlayerLaunchController.Busy;
            if (!string.IsNullOrEmpty(qaCurrentReportError) || retryUnboundCompletedRecord)
            {
                if (!string.IsNullOrEmpty(qaCurrentReportError))
                    EditorGUILayout.HelpBox("보고서 생성 실패 · " + qaCurrentReportError + "\n게임 실행 기록은 보존됐습니다.", MessageType.Error);
                else
                    EditorGUILayout.HelpBox("재컴파일 후 이번 보고서 연결을 다시 확인해야 합니다. 저장된 요청·종료 기록만 확인하며 게임은 재실행하지 않습니다.", MessageType.Info);
                using (new EditorGUI.DisabledScope(AP01QaPlayerLaunchController.Busy || AP01QaOfflineAnalysisLauncher.Busy))
                    if (GUILayout.Button("저장된 이번 기록으로 보고서 다시 만들기"))
                    {
                        if (!AP01QaPlayerLaunchController.RebindReleasedSharedReportForDisplay(qaCurrentRequestId, qaBoundSettingsJson, out string retryReason))
                            qaCurrentReportError = retryReason;
                        else
                        {
                            ConnectSimpleCurrentRequest();
                            qaAnalysisAttemptedRequest = null; qaCurrentReportError = null; qaReportGenerationActive = false;
                            qaSimpleNotice = retryReason;
                        }
                    }
            }
        }

        private void DrawSimpleAutoPlayBody()
        {
            using (new EditorGUI.DisabledScope(AP01QaPlayerLaunchController.Busy))
            {
                EditorGUILayout.LabelField("1. 누가 플레이하나요?", EditorStyles.boldLabel);
                int persona = Mathf.Clamp(qaPlayerPolicy - 3, 0, QaPlayerPolicyLabels.Length - 4);
                qaPlayerPolicy = EditorGUILayout.Popup("플레이 성향", persona, QaPlayerPolicyLabels.Skip(3).ToArray()) + 3;
                EditorGUILayout.Space(5);
                EditorGUILayout.LabelField("2. 언제 끝낼까요?", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("선택한 조건 중 하나라도 충족하면 종료합니다.", wrapLabel);
                qaEndTime = EditorGUILayout.ToggleLeft("시간이 지나면 종료", qaEndTime);
                if (qaEndTime)
                {
                    qaEndSeconds = EditorGUILayout.IntField("성장 플레이 시간 (초)", qaEndSeconds);
                    EditorGUILayout.LabelField("Stage 준비가 끝난 뒤의 성장 게임 시간입니다. 인트로·튜토리얼·준비·종료 시간은 포함하지 않습니다.", wrapLabel);
                }
                qaEndPurchase = EditorGUILayout.ToggleLeft("선택한 상품을 새로 구매하면 종료", qaEndPurchase);
                if (qaEndPurchase)
                {
                    int selected = qaPurchaseOptions.FindIndex(item => item.Key == qaEndPurchaseId);
                    if (qaPurchaseOptions.Count > 0)
                    {
                        selected = EditorGUILayout.Popup("구매할 가구", Math.Max(0, selected), qaPurchaseOptions.Select(item => item.Value).ToArray());
                        qaEndPurchaseId = qaPurchaseOptions[selected].Key;
                    }
                    EditorGUILayout.LabelField("실제 구매·소유를 확인합니다. 성향을 바꾸거나 구매를 강제하지 않습니다.", wrapLabel);
                    EditorGUILayout.LabelField("해금·재화·배치 조건에 따라 이번 회차에 구매 기회가 없을 수 있습니다.", wrapLabel);
                }
                qaEndCustomers = EditorGUILayout.ToggleLeft("손님 응대·정산을 완료하면 종료", qaEndCustomers);
                if (qaEndCustomers)
                    qaEndCustomerCount = EditorGUILayout.IntField("완료한 손님 (명)", qaEndCustomerCount);
                qaEndGold = EditorGUILayout.ToggleLeft("금액 조건을 충족하면 종료", qaEndGold);
                if (qaEndGold)
                {
                    qaEndGoldBasis = EditorGUILayout.Popup("금액 기준", qaEndGoldBasis, new[] { "이번 성장 영업에서 번 Gold", "현재 보유 Gold" });
                    qaEndGoldAmount = EditorGUILayout.IntField("목표 Gold", qaEndGoldAmount);
                    EditorGUILayout.LabelField(qaEndGoldBasis == 0 ? "시작 잔액·불러온 잔액·튜토리얼 보상은 영업 수입에 포함하지 않습니다."
                        : "시작부터 충족한 잔액도 목표 달성으로 기록합니다. 새로 번 수입과는 구분합니다.", wrapLabel);
                }
                EditorGUILayout.Space(5);
                qaSkipIntro = EditorGUILayout.Toggle("인트로 건너뛰기", qaSkipIntro);
                qaSkipFirstTutorial = EditorGUILayout.Toggle("첫 튜토리얼 건너뛰기", qaSkipFirstTutorial);
                qaSoundEnabled = EditorGUILayout.Toggle("이번 실행 사운드 켜기", qaSoundEnabled);
                qaTestPurchaseEnabled = EditorGUILayout.Toggle("로컬 테스트 과금 허용", qaTestPurchaseEnabled);
                if (qaTestPurchaseEnabled)
                {
                    qaTestPurchaseBudgetKrw = EditorGUILayout.IntField("회차당 최대 가상 예산 (원)", qaTestPurchaseBudgetKrw);
                    EditorGUILayout.LabelField("실제 결제는 하지 않습니다. 필요한 지원 소비가 있을 때만 예산 안에서 패키지를 선택합니다. 예산 0원이면 충전하지 않습니다.", wrapLabel);
                }
                else qaTestPurchaseBudgetKrw = 0;
                if (GUILayout.Button("랜덤 설정 · 시작하지 않고 값만 채우기")) RandomizeSimpleAutoPlay();
            }
            EditorGUILayout.Space(7);
            EditorGUILayout.LabelField("이번 실행 설정", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(SimpleDraftSummary(), MessageType.Info);
            if (CurrentSimpleRequestMatches && AP01QaPlayerLaunchController.Busy)
            {
                EditorGUILayout.LabelField("진행 중인 실행 · 시작할 때 확정한 설정", EditorStyles.boldLabel);
                EditorGUILayout.LabelField(SimpleBoundSummary(), wrapLabel);
                DrawSimpleProgress();
            }
            if (!string.IsNullOrEmpty(qaSimpleNotice)) EditorGUILayout.HelpBox(qaSimpleNotice, MessageType.Info);
            if (SelectedSimpleBuild == null || !qaCapabilityAvailable)
                DrawSimpleBuildButton();
            EditorGUILayout.Space(7);
            qaSimpleShowAdvanced = EditorGUILayout.Foldout(qaSimpleShowAdvanced, "자세히 보기 · 빌드 / 반복 / 슬롯 / 지난 결과", true);
            if (qaSimpleShowAdvanced) DrawSimpleAdvanced();
        }

        private void DrawSimpleBuildButton()
        {
            using (new EditorGUI.DisabledScope(AP01QaPlayerLaunchController.Busy || AP01QaOfflineAnalysisLauncher.Busy ||
                EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode))
                if (GUILayout.Button("현재 원본으로 QA Player 준비"))
                {
                    try { AP01QaWindowsBuild.BuildDevelopment(); RefreshSimpleBuilds(true); qaSimpleNotice = "QA Player 준비가 끝났습니다. 실행 설정을 확인하고 시작하세요."; }
                    catch (Exception ex) { qaSimpleNotice = "QA Player 준비 실패 · " + ex.Message; }
                }
        }

        private void DrawSimpleAdvanced()
        {
            using (new EditorGUI.DisabledScope(AP01QaPlayerLaunchController.Busy))
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.LabelField("실행 설정", EditorStyles.boldLabel);
                    if (GUILayout.Button("사용 가능한 QA 빌드 목록 새로고침")) RefreshSimpleBuilds(false);
                    if (qaPlayerBuilds.Length > 0)
                        qaPlayerBuildIndex = EditorGUILayout.Popup("QA 빌드", Mathf.Clamp(qaPlayerBuildIndex, 0, qaPlayerBuilds.Length - 1),
                            qaPlayerBuilds.Select(id => id.Substring(0, 8) + "…" + id.Substring(id.Length - 4)).ToArray());
                    EditorGUILayout.LabelField("전체 빌드 ID", SelectedSimpleBuild ?? "준비 필요", wrapLabel);
                    DrawSimpleBuildButton();
                    qaExecutionPurpose = EditorGUILayout.Popup("이번 실행 목적", qaExecutionPurpose, new[] { "일반 성향 플레이", "UI 집중점검", "통제 문자·UI 진단" });
                    qaUiObservationEnabled = EditorGUILayout.Toggle("문자·UI 관측", qaUiObservationEnabled);
                    EditorGUILayout.LabelField("일반 플레이는 보이는 화면만 관찰합니다. UI 집중점검의 화면 방문은 성향의 자발적 선택과 분리합니다.", wrapLabel);
                    qaPlayerSeed = EditorGUILayout.IntField("게임 시드", qaPlayerSeed);
                    qaRunCountIndex = EditorGUILayout.IntSlider("순차 실행 횟수", qaRunCountIndex + 1, 1, 10) - 1;
                    qaSeedMode = EditorGUILayout.Popup("반복 시드", qaSeedMode, new[] { "매번 같은 시드", "회차마다 1 증가" });
                    if (!qaEndTime) qaMaximumSeconds = EditorGUILayout.IntField("최대 성장 관찰 시간 (초)", qaMaximumSeconds);
                    EditorGUILayout.LabelField("최대 관찰 시간", (qaEndTime ? qaEndSeconds : qaMaximumSeconds) + "초 / 회 · 실제 응답 감시는 별도", wrapLabel);
                    qaLoadSlot = EditorGUILayout.Popup("시작 상태", qaLoadSlot, new[] { "새 임시 계정", "슬롯 1", "슬롯 2", "슬롯 3" });
                    qaSaveSlot = EditorGUILayout.Popup("정상 종료 후 저장", qaSaveSlot, new[] { "저장 안 함", "슬롯 1", "슬롯 2", "슬롯 3" });
                    if (GUILayout.Button("슬롯 내용·저장 제안 확인")) AP01QaSlotReview.Open();
                    qaPsychologyOn = EditorGUILayout.Toggle("동적 심리 모델", qaPsychologyOn);
                    qaPsychologyScenario = EditorGUILayout.Popup("모델 가정", qaPsychologyScenario, new[] { "기본", "보수적", "긍정적" });
                    qaPsychologyRiskMode = EditorGUILayout.Popup("모델 종료 기준 도달 시", qaPsychologyRiskMode, new[] { "계속 관찰", "정상 중단 경로로 종료" });
                    EditorGUILayout.LabelField("심리 모델은 가상 판단입니다. 사람의 재미나 감정을 측정한 결과가 아닙니다.", wrapLabel);
                }
            }
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("실행·보고서 연결", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("이번 요청", qaCurrentRequestId ?? "시작 전", wrapLabel);
                EditorGUILayout.LabelField("이번 회차", qaCurrentRunId ?? "회차 준비 전", wrapLabel);
                EditorGUILayout.LabelField("실행기 상태", AP01QaPlayerLaunchController.Status, wrapLabel);
                EditorGUILayout.LabelField("순차 진행", AP01QaPlayerLaunchController.BatchProgress, wrapLabel);
                EditorGUILayout.LabelField("결과 수집", AP01QaPlayerLaunchController.CollectionStatus, wrapLabel);
                EditorGUILayout.LabelField("정리·원본 판정", AP01QaPlayerLaunchController.BatchOutcome, wrapLabel);
                if (GUILayout.Button("실행 상태 다시 확인 · 읽기 전용"))
                { AP01QaPlayerLaunchController.RefreshSharedExecutionState(out string status); qaSimpleNotice = status; }
                if (!string.IsNullOrEmpty(AP01QaPlayerLaunchController.CurrentSharedRequestId) && !CurrentSimpleRequestMatches &&
                    GUILayout.Button("이 창의 기존 요청에 다시 연결")) ConnectSimpleCurrentRequest();
                using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(qaPreviousOverviewMetadata)))
                    if (GUILayout.Button("지난 결과 보고서 · 현재 결과와 별도")) OpenSimpleOverview(qaPreviousOverviewMetadata, qaPreviousOverviewIsBatch);
            }
            EditorGUILayout.Space();
            DrawOfflineReportLinks();
            DrawOfflineAutoPlaySummary();
            DrawOfflineGrowthComparison();
            qaSimpleLegacy = EditorGUILayout.Foldout(qaSimpleLegacy, "기존 개발 검증 화면 · 기술 진단", true);
            if (qaSimpleLegacy) DrawLegacyAutoPlayPreparation();
        }

        private string SimpleDraftSummary()
        {
            var conditions = new List<string>();
            if (qaEndTime) conditions.Add("성장 " + qaEndSeconds + "초");
            if (qaEndPurchase) conditions.Add((qaPurchaseOptions.FirstOrDefault(item => item.Key == qaEndPurchaseId).Value ?? qaEndPurchaseId) + " 새 구매");
            if (qaEndCustomers) conditions.Add("손님 " + qaEndCustomerCount + "명 응대·정산 완료");
            if (qaEndGold) conditions.Add((qaEndGoldBasis == 0 ? "성장 영업 수입 " : "보유 잔액 ") + qaEndGoldAmount.ToString("N0") + "G");
            string persona = QaPlayerPolicyLabels[Mathf.Clamp(qaPlayerPolicy, 0, QaPlayerPolicyLabels.Length - 1)];
            return (qaExecutionPurpose == 1 ? "UI 집중점검" : qaExecutionPurpose == 2 ? "통제 문자·UI 진단" : "일반 성향 플레이") + " · 문자·UI 관측 " + (qaUiObservationEnabled ? "ON" : "OFF") + "\n" + persona + " · " + (qaLoadSlot == 0 ? "새 임시 계정" : "슬롯 " + qaLoadSlot + " 불러오기") + " · " + (qaRunCountIndex + 1) + "회\n" +
                (conditions.Count == 0 ? "종료 조건을 하나 이상 선택하세요." : string.Join(" 또는 ", conditions) + " 충족 시 종료") + "\n" +
                "최대 " + (qaEndTime ? qaEndSeconds : qaMaximumSeconds) + "초 / 회 · " + (qaSkipIntro ? "인트로 건너뜀" : "인트로 보기") +
                " · " + (qaSkipFirstTutorial ? "첫 튜토리얼 건너뜀" : "첫 튜토리얼 자연 진행") +
                " · 사운드 " + (qaSoundEnabled ? "ON" : "OFF") + " · 심리 " + (qaPsychologyOn ? "ON" : "OFF") +
                "\n테스트 과금 " + (qaTestPurchaseEnabled ? "ON · 회차당 최대 " + qaTestPurchaseBudgetKrw.ToString("N0") + "원" + (qaRunCountIndex > 0 ? " · 묶음 최대 " + ((long)qaTestPurchaseBudgetKrw * (qaRunCountIndex + 1)).ToString("N0") + "원" : "") : "OFF · 가상 예산 0원") +
                " · " + (qaSaveSlot == 0 ? "저장 안 함" : "정상 종료 후 슬롯 " + qaSaveSlot + " 저장/제안") +
                "\n시드 " + qaPlayerSeed + (qaSeedMode == 0 ? " 고정" : " 회차마다 증가") +
                (string.IsNullOrEmpty(qaRandomSettingsSeed) ? "" : " · 랜덤 설정 시드 " + qaRandomSettingsSeed);
        }

        private void RandomizeSimpleAutoPlay()
        {
            int seed = unchecked((int)DateTime.UtcNow.Ticks) & int.MaxValue;
            if (seed == 0) seed = 1;
            var random = new System.Random(seed);
            qaRandomSettingsSeed = seed.ToString(CultureInfo.InvariantCulture);
            qaPlayerPolicy = random.Next(3, QaPlayerPolicyIds.Length);
            // Preserve the user's finite limit when valid; repair an invalid
            // draft limit so random conditions never create an unbounded run.
            qaMaximumSeconds = Mathf.Clamp(qaMaximumSeconds, 1, 3600);
            int mask = random.Next(1, 16);
            qaEndTime = (mask & 1) != 0; qaEndPurchase = (mask & 2) != 0;
            qaEndCustomers = (mask & 4) != 0; qaEndGold = (mask & 8) != 0;
            if (!qaEndTime && (long)(qaRunCountIndex + 1) * qaMaximumSeconds > 3600) qaEndTime = true;
            qaEndSeconds = new[] { 30, 45, 60, 90, 120 }[random.Next(5)];
            qaEndCustomerCount = random.Next(1, 4); qaEndGoldAmount = new[] { 50, 100, 200 }[random.Next(3)];
            qaEndGoldBasis = random.Next(2);
            var available = qaPurchaseOptions.Where(item => item.Key.StartsWith("TABLE01_", StringComparison.Ordinal)).ToArray();
            if (available.Length > 0) qaEndPurchaseId = available[random.Next(available.Length)].Key;
            else { qaEndPurchase = false; qaEndTime = true; }
            qaSkipFirstTutorial = qaLoadSlot != 0 || qaSaveSlot != 0 || qaPsychologyOn || qaPsychologyScenario != 0 || qaPsychologyRiskMode != 0 || random.Next(2) == 0;
            qaSkipIntro = random.Next(2) == 0;
            qaSoundEnabled = random.Next(2) == 0;
            qaTestPurchaseEnabled = random.Next(2) == 0;
            var budgetOptions = PaymentProductCatalog.DiamondProducts.Where(product => product.PriceKrw > 0 && product.PriceKrw <= AP01QaRunSettings.MaximumVirtualBudgetKrw).ToArray();
            if (qaTestPurchaseEnabled && budgetOptions.Length > 0) qaTestPurchaseBudgetKrw = budgetOptions[random.Next(budgetOptions.Length)].PriceKrw;
            else { qaTestPurchaseEnabled = false; qaTestPurchaseBudgetKrw = 0; }
            qaSimpleNotice = "설정을 바꿨습니다. 내용을 확인한 뒤 ‘시작’을 눌러 주세요.";
            // Slots, game seed, repetition, psychology, services and saved data are unchanged.
        }

        private void StartSimpleAutoPlay()
        {
            string blocker = SimpleStartBlocker();
            if (blocker != null) { qaSimpleNotice = blocker; return; }
            try { blocker = AP01QaGameInputs.ValidateCurrent(ProjectRoot, SelectedSimpleBuild); }
            catch (Exception error) { blocker = "일치 여부 확인 불가 · " + error.Message; }
            if (blocker != null) { qaSimpleNotice = blocker; return; }
            if (AP01QaPlayerLaunchController.DevelopmentValidationEnvironmentReady)
                AP01QaPlayerLaunchController.DevelopmentValidationRequested = true;
            if (!AP01QaPlayerLaunchController.StartConfigured(SelectedSimpleBuild, qaPlayerSeed, "TABLE01_02", QaPlayerPolicyIds[qaPlayerPolicy],
                qaLoadSlot, qaSaveSlot, qaSkipFirstTutorial ? "skip" : "observe-complete", qaRunCountIndex + 1,
                qaSeedMode == 0 ? "fixed" : "increment", qaPsychologyOn ? "on" : "off",
                PsychologyScenarios[Mathf.Clamp(qaPsychologyScenario, 0, 2)], PsychologyRiskModes[Mathf.Clamp(qaPsychologyRiskMode, 0, 1)],
                SimpleTerminationConditions(), qaSoundEnabled, qaRandomSettingsSeed, out string reason, qaSkipIntro,
                qaExecutionPurpose == 1 ? "UI_FOCUS" : qaExecutionPurpose == 2 ? "DIAGNOSTIC" : "NORMAL_PLAY", qaUiObservationEnabled, qaExecutionPurpose == 2, SimpleTestPurchaseOptions()))
            {
                // A published request can fail while creating its owned worker.
                // Keep that request's failure separate from the preceding report.
                if (CanonicalSimpleId(AP01QaPlayerLaunchController.CurrentSharedRequestId) &&
                    AP01QaPlayerLaunchController.CurrentSharedRequestId != qaCurrentRequestId)
                    ConnectSimpleCurrentRequest();
                qaSimpleNotice = "시작하지 못했습니다: " + reason; return;
            }
            ConnectSimpleCurrentRequest();
            qaSimpleNotice = "실행을 접수했습니다. 게임 준비가 끝나면 성장 플레이가 시작됩니다.";
        }

        private void ConnectSimpleCurrentRequest()
        {
            string id = AP01QaPlayerLaunchController.CurrentSharedRequestId;
            JObject request = AP01QaPlayerLaunchController.CurrentSharedRequestForDisplay;
            if (!CanonicalSimpleId(id) || request == null) { qaSimpleNotice = "이번 실행 요청을 확인하지 못했습니다."; return; }
            if (qaCurrentRequestId != id)
            {
                if (!string.IsNullOrEmpty(qaCurrentOverviewMetadata))
                { qaPreviousOverviewMetadata = qaCurrentOverviewMetadata; qaPreviousOverviewIsBatch = qaCurrentOverviewIsBatch; }
                qaCurrentOverviewMetadata = qaCurrentRunId = qaAnalysisAttemptedRequest = qaCurrentReportError = qaCompletedVisibleStatus = null;
                qaLiveProgress = null; qaUserStopRequested = qaPlayerFinishObserved = qaReportGenerationActive = qaCancelledBeforePlayer = false;
            }
            qaCurrentRequestId = id; qaBoundSettingsJson = request.ToString(Newtonsoft.Json.Formatting.None);
            qaBoundIsBatch = ((int?)request["runCount"] ?? 1) > 1;
        }

        private bool CurrentSimpleRequestMatches => CanonicalSimpleId(qaCurrentRequestId) &&
            qaCurrentRequestId == AP01QaPlayerLaunchController.CurrentSharedRequestId;
        private static bool CanonicalSimpleId(string id) => Guid.TryParseExact(id, "N", out Guid value) && value != Guid.Empty && value.ToString("N") == id;

        private bool ReadSimpleCancellationBeforePlayer()
        {
            // Display only an already released, current owned request. Never
            // create a fictional run result for a Player that was not launched.
            if (!qaUserStopRequested || !CurrentSimpleRequestMatches || AP01QaPlayerLaunchController.Busy || qaBoundIsBatch) return false;
            try
            {
                var request = AP01QaPlayerLaunchController.CurrentSharedRequestForDisplay;
                if (!AP01SharedUiReservation.MatchesCurrentRequest(request, qaCurrentRequestId) ||
                    !JToken.DeepEquals(request, JObject.Parse(qaBoundSettingsJson))) return false;
                string folder = Path.Combine(ProjectRoot, "QARuns", "evidence", "sequential-" + qaCurrentRequestId);
                string summaryFile = Path.Combine(folder, "batch-summary.json"), receiptFile = Path.Combine(folder, "batch-release.json");
                AP01QaProjectPaths.NoReparse(summaryFile); AP01QaProjectPaths.NoReparse(receiptFile);
                if (new FileInfo(summaryFile).Length > 65536 || new FileInfo(receiptFile).Length > 65536) return false;
                byte[] bytes = File.ReadAllBytes(summaryFile);
                var summary = JObject.Parse(Encoding.UTF8.GetString(bytes));
                var receipt = JObject.Parse(File.ReadAllText(receiptFile, Encoding.UTF8));
                return (string)summary["status"] == "STOPPED_AFTER_CURRENT" && (int?)summary["requestedRuns"] == 1 &&
                    (int?)summary["recordedRuns"] == 0 && summary["runs"] is JArray runs && runs.Count == 0 &&
                    AP01SharedUiReservation.ReleasedReceiptMatches(summary, receipt, qaCurrentRequestId, AP01QaGameInputs.Hash(bytes));
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is Newtonsoft.Json.JsonException || error is ArgumentException)
            { return false; }
        }

        private string SimpleBoundSummary()
        {
            try
            {
                var request = JObject.Parse(qaBoundSettingsJson);
                return OfflinePolicy(request["policyId"]) + " · " + ((int?)request["runCount"] ?? 1) + "회 · 시작 시드 " + request["seed"] +
                    " · 실행 목적 " + ((string)request["executionPurpose"] == "UI_FOCUS" ? "UI 집중점검" : (string)request["executionPurpose"] == "DIAGNOSTIC" ? "통제 진단" : request["executionPurpose"] == null ? "미수집" : "일반 성향 플레이") +
                    " · " + (request["skipIntro"]?.Type != JTokenType.Boolean ? "인트로 설정 미수집(이전 요청)" : (bool)request["skipIntro"] ? "인트로 건너뜀" : "인트로 보기") +
                    " · " + ((string)request["tutorialMode"] == "skip" ? "튜토리얼 건너뜀" : "튜토리얼 자연 진행") +
                    " · " + (request["testPurchaseOptions"]?["enabled"]?.Type != JTokenType.Boolean ? "테스트 과금 설정 미수집" : (bool)request["testPurchaseOptions"]["enabled"] ? "테스트 과금 ON · 회차당 " + request["testPurchaseOptions"]["budgetKrw"] + "원 한도" : "테스트 과금 OFF · 예산 0원") +
                    "\n현재 입력을 바꿔도 이 실행에는 반영되지 않습니다.";
            }
            catch { return "시작할 때 확정한 설정은 요청 기록과 결과 보고서에서 확인합니다."; }
        }

        private void StopSimpleAutoPlay()
        {
            if (!CurrentSimpleRequestMatches) return;
            bool accepted;
            string reason;
            if (AP01QaPlayerLaunchController.CanRequestBatchStop) accepted = AP01QaPlayerLaunchController.RequestBatchStop(out reason);
            else accepted = AP01QaPlayerLaunchController.RequestSingleStop(out reason);
            qaUserStopRequested |= accepted;
            qaSimpleNotice = accepted ? "중지를 요청했습니다. 진행 중인 거래와 기록을 정리한 뒤 종료합니다." : reason;
        }

        private string SimpleVisibleStatus()
        {
            if (qaCancelledBeforePlayer) return "실행 전 취소 완료 · Player를 시작하지 않았습니다";
            if (!string.IsNullOrEmpty(qaCurrentReportError)) return "보고서 생성 실패 · 실행 기록 보존";
            if (AP01QaOfflineAnalysisLauncher.Busy && qaAnalysisAttemptedRequest == qaCurrentRequestId) return "보고서 만드는 중";
            if (CurrentSimpleRequestMatches && AP01QaPlayerLaunchController.Busy)
            {
                if (qaUserStopRequested) return "사용자 중지 · 종료 처리 중";
                var terminal = qaLiveProgress?["terminationSnapshot"];
                if ((string)terminal?["outcome"] == "TARGET_REACHED") return "목표 도달 · 새 자동 행동 종료 · 종료 처리 중";
                if (qaPlayerFinishObserved) return "종료 처리 중";
                if (!string.IsNullOrEmpty(AP01QaPlayerLaunchController.LastCollectionPath)) return "결과 수집 중";
                return qaLiveProgress == null ? "실행 준비 중 · 아직 성장 시간 계산 전" : "플레이 중";
            }
            if (!string.IsNullOrEmpty(qaCurrentOverviewMetadata))
                return "결과 보고서 준비 완료 · " + (qaCompletedVisibleStatus ?? "결과를 확인하세요");
            if (qaAnalysisAttemptedRequest == qaCurrentRequestId && CanonicalSimpleId(qaCurrentRequestId)) return "결과 수집 확인 중";
            return "설정 → 시작 → 결과 보고서";
        }

        private void DrawSimpleProgress()
        {
            if (qaLiveProgress == null) { EditorGUILayout.LabelField("인트로·튜토리얼·Stage 준비 중입니다. 성장 시간은 아직 계산하지 않습니다.", wrapLabel); return; }
            JObject snapshot = qaLiveProgress["terminationSnapshot"] as JObject ?? qaLiveProgress["snapshot"] as JObject ?? qaLiveProgress["targetSnapshot"] as JObject ?? qaLiveProgress;
            string target = "";
            try { int seconds = (int?)JObject.Parse(qaBoundSettingsJson)["terminationConditions"]?["timeSeconds"] ?? 0; if (seconds > 0) target = " / 목표 " + seconds + "초"; }
            catch (Newtonsoft.Json.JsonException) { }
            EditorGUILayout.LabelField("성장 게임 시간", SimpleNumber(snapshot["gameSeconds"] ?? snapshot["stageSeconds"] ?? snapshot["playSeconds"], "초") + target);
            EditorGUILayout.LabelField("같은 성장 구간의 실제 시간", SimpleNumber(snapshot["growthRealtimeSeconds"], "초"));
            EditorGUILayout.LabelField("게임 시간으로 종료를 판단합니다. 실제 시간은 같은 시작점에서 측정한 참고값입니다.", wrapLabel);
            EditorGUILayout.LabelField("현재 Gold", SimpleNumber(snapshot["gold"] ?? snapshot["currentGold"], "G"));
            EditorGUILayout.LabelField("완료한 손님", SimpleNumber(snapshot["completedCustomers"] ?? snapshot["customerCount"], "명"));
            EditorGUILayout.LabelField("성장 영업 수입", SimpleNumber(snapshot["businessIncome"], "G"));
        }

        private static string SimpleNumber(JToken value, string unit) => value == null || value.Type == JTokenType.Null ? "미수집"
            : value.Type == JTokenType.Float ? ((double)value).ToString("N1", CultureInfo.InvariantCulture) + unit
            : value.ToString() + unit;

        private void UpdateSimpleAutoPlay()
        {
            if (!CurrentSimpleRequestMatches) return;
            if (qaCancelledBeforePlayer) return;
            if (!AP01QaPlayerLaunchController.Busy && qaUserStopRequested && qaCancellationCheckedRequest != qaCurrentRequestId)
            {
                qaCancellationCheckedRequest = qaCurrentRequestId;
                if (ReadSimpleCancellationBeforePlayer())
                {
                    qaCancelledBeforePlayer = true; qaCurrentReportError = null; qaReportGenerationActive = false;
                    qaCurrentRunId = null; qaLiveProgress = null;
                    qaAnalysisAttemptedRequest = qaCurrentRequestId;
                    qaSimpleNotice = "Player 생성 전 중지를 접수해 취소했습니다. 실행 회차는 0개이며 요청·취소·점유 해제 기록은 보존했습니다. 새 설정으로 다시 시작할 수 있습니다.";
                    return;
                }
            }
            string run = AP01QaPlayerLaunchController.CurrentSharedRunIdForDisplay;
            if (CanonicalSimpleId(run) && run != qaCurrentRunId) { qaCurrentRunId = run; qaLiveProgress = null; qaPlayerFinishObserved = false; }
            if (CanonicalSimpleId(qaCurrentRunId) && EditorApplication.timeSinceStartup >= qaNextProgressRead)
            {
                qaNextProgressRead = EditorApplication.timeSinceStartup + 1;
                ReadSimpleProgressTail();
            }
            if (qaReportGenerationActive && qaAnalysisAttemptedRequest == qaCurrentRequestId && string.IsNullOrEmpty(qaCurrentOverviewMetadata))
            {
                if (!AP01QaOfflineAnalysisLauncher.Busy)
                {
                    qaReportGenerationActive = false;
                    qaCurrentReportError = "이번 보고서의 완료 결과를 확인하지 못했습니다. " + AP01QaOfflineAnalysisLauncher.Status;
                    return;
                }
                if (AP01QaOfflineAnalysisLauncher.Status.StartsWith("분석 종료 미확인", StringComparison.Ordinal))
                    qaCurrentReportError = AP01QaOfflineAnalysisLauncher.Status;
            }
            if (AP01QaPlayerLaunchController.Busy || AP01QaOfflineAnalysisLauncher.Busy || !string.IsNullOrEmpty(qaCurrentOverviewMetadata) ||
                qaAnalysisAttemptedRequest == qaCurrentRequestId) return;
            qaAnalysisAttemptedRequest = qaCurrentRequestId;
            string reason;
            bool started;
            if (qaBoundIsBatch)
            {
                if (!AP01QaOfflineAnalysisLauncher.CanStartBatch(out string id, out reason) || id != qaCurrentRequestId)
                { qaCurrentReportError = reason ?? "현재 요청과 묶음 기록이 일치하지 않습니다."; return; }
                started = AP01QaOfflineAnalysisLauncher.TryStartBatch(out reason);
            }
            else if (!CanonicalSimpleId(qaCurrentRunId))
            { qaCurrentReportError = "실제로 생성된 회차 ID를 확인하지 못했습니다. 자세히 보기의 실행 오류 기록을 확인하세요."; return; }
            else started = AP01QaOfflineAnalysisLauncher.TryStartBoundRun(qaCurrentRunId, qaCurrentRequestId, out reason);
            qaReportGenerationActive = started;
            if (!started) qaCurrentReportError = reason;
        }

        private void ReadSimpleProgressTail()
        {
            try
            {
                string path = Path.Combine(ProjectRoot, "QARuns", qaCurrentRunId, "simulation-events-v1.jsonl");
                if (!File.Exists(path)) return;
                for (string part = path; !string.Equals(part, ProjectRoot, StringComparison.OrdinalIgnoreCase); part = Path.GetDirectoryName(part))
                    if (string.IsNullOrEmpty(part) || (File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0) return;
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    long offset = Math.Max(0, stream.Length - 65536); stream.Position = offset;
                    using (var reader = new StreamReader(stream, Encoding.UTF8))
                    {
                        if (offset > 0) reader.ReadLine();
                        string line;
                        while ((line = reader.ReadLine()) != null)
                        {
                            if (line.Length == 0 || line.Length > 32768) continue;
                            try
                            {
                                var row = JObject.Parse(line);
                                string kind = (string)row["type"];
                                if (row["runId"] != null && (string)row["runId"] != qaCurrentRunId) continue;
                                if (kind == "TERMINATION_PROGRESS" || kind == "GROWTH_PROGRESS") qaLiveProgress = row;
                                if (kind == "FINISH_REQUESTED" || kind == "TERMINATION_REACHED" || kind == "END" || kind == "ABNORMAL_FINISH")
                                    qaPlayerFinishObserved = true;
                            }
                            catch (Newtonsoft.Json.JsonException) { /* A currently written tail is not a completed observation. */ }
                        }
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private void AcceptSimpleAutoPlayAnalysis(string path, string id, bool batch)
        {
            if (!batch && !CanonicalSimpleId(qaCurrentRunId))
            {
                string current = AP01QaPlayerLaunchController.CurrentSharedRunIdForDisplay;
                if (CanonicalSimpleId(current)) qaCurrentRunId = current;
            }
            if (!CurrentSimpleRequestMatches || batch != qaBoundIsBatch || id != (batch ? qaCurrentRequestId : qaCurrentRunId)) return;
            qaReportGenerationActive = false;
            if (!File.Exists(Path.Combine(Path.GetDirectoryName(path), "overview.html")))
            { qaCurrentReportError = "현재 회차의 전체 결과 보고서가 없습니다. 기록으로 다시 생성할 수 있습니다."; return; }
            qaCurrentOverviewMetadata = Path.GetFullPath(path); qaCurrentOverviewIsBatch = batch;
            try
            {
                var metadata = JObject.Parse(File.ReadAllText(path));
                if (batch)
                {
                    string status = (string)metadata["status"];
                    if (status == "STOPPED" || status == "STOPPED_AFTER_CURRENT")
                        qaCompletedVisibleStatus = "사용자 중지 · 반복 실행 결과를 확인하세요";
                    else if (status != "COMPLETE")
                        qaCompletedVisibleStatus = "실행 미완료 · 부분 반복 결과를 확인하세요";
                    else
                    {
                        var reports = metadata["executionReports"] as JArray;
                        int missed = reports == null ? 0 : reports.Count(item => (string)item["overview"]?["outcome"]?["code"] == "MAX_OBSERVATION_REACHED");
                        qaCompletedVisibleStatus = missed > 0 ? "완료 · " + missed + "회 목표 미달 · 반복 결과를 확인하세요"
                            : "완료 · 반복 실행 결과를 확인하세요";
                    }
                }
                else
                {
                    var outcome = metadata["executionOverview"]?["outcome"];
                    string state = (string)metadata["execution"]?["runnerStatus"];
                    string code = (string)outcome?["code"];
                    qaCompletedVisibleStatus = code == "USER_STOP" ? "사용자 중지 · 결과 보고서를 확인하세요"
                        : state != null && state != "COMPLETE" && state != "STOPPED" ? "실행 오류 · 부분 결과 보고서를 확인하세요"
                        : "완료 · " + ((string)outcome?["label"] ?? "결과 보고서를 확인하세요");
                }
            }
            catch (Exception ex)
            {
                qaCurrentOverviewMetadata = null;
                qaCurrentReportError = "이번 분석의 완료 상태를 읽지 못했습니다: " + ex.Message;
                return;
            }
            qaCurrentReportError = null; qaSimpleNotice = "이번 실행의 결과 보고서가 준비됐습니다.";
        }

        private void RejectSimpleAutoPlayAnalysis(string id, bool batch, string reason)
        {
            if (!CurrentSimpleRequestMatches || batch != qaBoundIsBatch || id != (batch ? qaCurrentRequestId : qaCurrentRunId)) return;
            qaReportGenerationActive = false;
            qaCurrentReportError = reason;
        }

        private void OpenSimpleOverview(string metadata, bool batch)
        {
            try
            {
                string path = ValidateOfflineReportPath(metadata, RequireOfflineQaWorkspace(), "overview.html", false, batch);
                Application.OpenURL(new Uri(path).AbsoluteUri);
            }
            catch (Exception ex) { qaSimpleNotice = "보고서를 열지 못했습니다: " + ex.Message; }
        }
    }
}
#endif
