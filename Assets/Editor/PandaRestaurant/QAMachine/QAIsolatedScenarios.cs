#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework.Api;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;
using NUnit.Framework.Internal.Execution;
using NUnit.Framework.Internal.Filters;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PandaRestaurant.Editor.QAMachine
{
    /// <summary>
    /// Explicit, audited adapters only. Never discover/run a whole fixture, invoke a legacy
    /// runner, save an asset, or resolve a live game singleton from this adapter.
    /// </summary>
    public static class QAIsolatedScenarios
    {
        private const QAMode SeededModes = QAMode.Normal | QAMode.Boundary | QAMode.Random | QAMode.Combined;
        private static readonly HashSet<string> FixtureAllowList = new HashSet<string>(StringComparer.Ordinal);

        public static void Configure(IList<QAScenarioDefinition> definitions)
        {
            void Bind(string group, string name, string key, string scope, int maximum = 100,
                QAMode modes = QAMode.Normal | QAMode.Boundary, string unit = "기존 NUnit 검사 사례 1개 (테스트 입력 고정, 실제 PlayerLoop 아님)")
            {
                foreach (var item in definitions.Where(d => d.GroupId == group && d.Name == name))
                {
                    item.AdapterKey = key; item.MaxIterations = maximum; item.SupportedModes = modes;
                    item.IterationUnit = unit; item.Environment = QAEnvironment.Isolated;
                    item.Description = scope;
                    item.SupportReason = "연결 — " + scope + " 화면 전체/기기 입력/실서버는 검증하지 않습니다.";
                }
                if (key.StartsWith("fixture:", StringComparison.Ordinal)) FixtureAllowList.Add(key);
            }
            void Fixture(string group, string name, string method, string scope, int maximum = 100)
                => Bind(group, name, "fixture:" + method, scope, maximum);
            void Draw(string group, string name, string key)
                => Bind(group, name, key, "실제 GachaEconomyService.SelectWithRandom + 원본 직원 Resources/아이템 CSV 카탈로그 + 메모리 저장. 구매 요청/획득 개수 별도 기록. UIStaffGacha의 서버 승인 경로·애니메이션은 별도 검사가 필요합니다.",
                    10000, SeededModes, "독립 메모리 세션에서 구매 요청 1건; 10+1 성공은 획득 11개 (경계 모드는 거절·재시도 포함)");

            Fixture("01", "일반층 주방", "CustomerPartyOrderTests.DistinctJobsCompleteIndividually_AndStayReadyWithoutRewards", "실제 조리 큐에서 2개 주문이 각각 완료되고 조기 보상이 없는지 검사합니다.");
            Fixture("01", "테이블 안내", "CustomerPartyQueueTests.PairGuide_ReservesDistinctSeats_WaitsForBoth_AndStopsBeforeEverySingleMealEntry", "실제 2인 안내 예약·도착 콜백·중복 안내 방지 검사.");
            Fixture("01", "주문", "CustomerPartyOrderTests.EitherAuthoredButton_DuplicateSameFrameInput_RegistersWholeBatchOnce", "기존 주문 버튼의 같은 프레임 중복 입력이 주문 배치를 한 번만 등록하는지 검사.");
            Fixture("01", "서빙", "CustomerPartyServingTests.PlateReservationPickupCancelAndDelivery_CountIndividualOrders", "생산 서빙 예약·수령·취소·전달 상태 전환. 이동 완료 콜백은 명시적으로 진행합니다.");
            Fixture("01", "청소", "CustomerPartyCompletionTests.CleaningAndExit_EitherOrder_OneDish_AndNextSingleUse", "청소/퇴장 순서 양방향에서 그릇 1개 및 다음 사용 상태 검사.");
            Fixture("01", "가구 제거·교체", "CustomerPartyFailureBoundaryTests.FurnitureFinalRemoval_StopsUnfinishedWorkAndExitsBothOnce", "업무 중 가구 최종 제거 시 진행 중 주문 취소·2인 퇴장·중복 정산 방지.");
            Fixture("02", "VIP층 주방", "CustomerPartyOrderTests.VipKitchenUsesOnlyItsConnectedFloor", "VIP층 테이블 주문이 연결된 VIP 주방에만 등록되는 실제 격리 검사.");
            Fixture("02", "직원 배치", "CustomerPartyQueueTests.RealManagerEntry_GuidesWholePairOnlyOnAssignedFloor_AndRejectsDuplicate#Floor2", "VIP 매니저 배치 층 일치·두 손님 안내·중복 요청 거절 검사.");
            Fixture("03", "던지기·낙하", "EnhancementFairyPhysicsTests.DropFromDifferentHeightsBouncesThenRestoresFiniteGroundPose", "생산 요정 물리 solver를 30/60/120 Hz의 고정 delta로 진행합니다. 실제 화면 프레임 검사가 아닙니다.", 1000);
            Fixture("03", "바닥·벽·천장 충돌", "EnhancementFairyPhysicsTests.VerticalBoundaryReportsIncomingNormalSpeedAndConsumesOnce", "부분 검증: 생산 solver의 바닥/천장 충돌 강도 및 이벤트 1회 소비. 이 어댑터는 측면 벽을 검증하지 않습니다.", 1000);
            Fixture("03", "요정 간 충돌", "EnhancementFairyPhysicsTests.PairImpulsePropagatesThroughNeighboursAndNeverMakesMoreThanFivePhysical", "생산 solver의 요정 간 충격 전파와 동시 물리 5개 상한을 검사합니다.", 1000);
            Fixture("03", "물리 종료 후 AI 복귀", "EnhancementFairyPhysicsTests.DropFromDifferentHeightsBouncesThenRestoresFiniteGroundPose", "solver BodyMode.Autonomous 및 정상 지상 pose 복귀까지만 검사합니다. 실제 AI 이동 재개는 미검증.", 1000);
            Fixture("04", "매니저", "CustomerPartyQueueTests.RealManagerEntry_GuidesWholePairOnlyOnAssignedFloor_AndRejectsDuplicate", "실제 매니저 안내 진입점, 배치 층, 2인 도착, 중복 안내 거절.");
            Fixture("04", "웨이터", "CustomerPartyServingTests.OneWaiterVisit_AcceptsStableWholeBatch_AndManualCannotDuplicate", "실제 웨이터 2인 주문 배치 수락 및 수동 주문 경합 방지.");
            Fixture("04", "셰프", "StaffAiLifecycleTests.RemovedChefReequippedDuringTravel_IgnoresOldArrivalAndCanWork", "실제 셰프 이동 중 해제/재배치 후 구 콜백 무효화 및 조리 재개.");
            Fixture("04", "청소부", "StaffAiLifecycleTests.RemovedCleanerReequippedDuringTravel_IgnoresOldArrivalAndCanClean", "실제 청소부 이동 중 해제/재배치 후 구 콜백 무효화 및 청소 재개.");
            Fixture("04", "경호원", "StaffAiGuardLifecycleTests.PriorGuardCallback_CannotMoveOrAttackAfterAssignment", "실제 경호원 이동/공격 중 교체 후 구 콜백 차단 및 새 업무 가능 여부.");
            Fixture("04", "마케터", "CustomerNaturalPartyTests.ExistingCallEntryPoints_CreateOneNaturalTeamForTheOriginalTapAmount#marketer", "실제 MarketerAction 호출 횟수와 자연 2인 팀 생성. 만석 해제 후 자동 재개는 별도 미연결.");
            Fixture("04", "같은 역할 재배치", "StaffAiLifecycleTests.SameChefAssignmentDuringTravel_CanResumeAndApplyCookingWork", "같은 셰프 재배치 시 이동 완료 후 업무 복구.");
            Fixture("04", "업무 중 테이블 제거", "CustomerPartyFailureBoundaryTests.FurnitureFinalRemoval_StopsUnfinishedWorkAndExitsBothOnce", "실제 테이블 제거 경계의 주문 취소 및 손님 정리.");
            Fixture("04", "경호원 공격 중 해제·교체", "StaffAiGuardLifecycleTests.PriorGuardCallback_CannotMoveOrAttackAfterAssignment#attack", "공격 중 배치 변경 뒤 지연 공격 콜백이 현재 직원을 바꾸지 않는지 검사.");
            Fixture("05", "수동 손님 호출", "CustomerNaturalPartyTests.ExistingCallEntryPoints_CreateOneNaturalTeamForTheOriginalTapAmount#manual", "실제 수동 호출 버튼의 누적 입력으로 자연 팀 1개 생성.");
            Fixture("05", "자동 손님 호출", "CustomerNaturalPartyTests.ExistingCallEntryPoints_CreateOneNaturalTeamForTheOriginalTapAmount#auto-skill", "실제 직원 호출 스킬의 누적 시간으로 자연 팀 1개 생성. 실제 프레임 타이밍 아님.");
            Fixture("05", "자연 2인 손님", "CustomerNaturalPartyTests.NaturalPair_ReservesOneTeamSlot_WhileStillEntering", "자연 2인 손님 진입 중 1팀 대기열 예약과 용량 거절.");
            Fixture("05", "같은 음식 주문 2인", "CustomerPartyOrderTests.OwnMenusVisitsAndAdditionalRemainder_AreStableAcrossRefresh#True", "같은 음식 2인 주문/방문/추가 주문 상태 보존.");
            Fixture("05", "다른 음식 주문 2인", "CustomerPartyOrderTests.OwnMenusVisitsAndAdditionalRemainder_AreStableAcrossRefresh#False", "다른 음식 2인 주문/방문/추가 주문 상태 보존.");
            Fixture("05", "테이블 제거", "CustomerPartyFailureBoundaryTests.FurnitureFinalRemoval_StopsUnfinishedWorkAndExitsBothOnce", "테이블 제거 뒤 취소와 퇴장 중복 처리 방지.");
            Fixture("05", "주문 실패", "CustomerPartyFailureBoundaryTests.SecondMenuLookupFailure_DoesNotPartiallyCommitFirstMember", "2번째 메뉴 조회 실패 시 1번째 손님 주문도 부분 반영되지 않는지 검사.");
            Fixture("05", "손님 퇴장", "CustomerPartyCompletionTests.DuplicateAndReversedDropCallbacks_PreserveBothPersonalResults", "중복/역순 퇴장 콜백에서 각 손님 정산 보존.");

            Draw("06", "단일 뽑기", "draw:staff:single"); Draw("06", "10+1 뽑기", "draw:staff:eleven");
            Draw("06", "뽑기 반복 횟수 지정", "draw:staff:mixed");
            Draw("06", "신규 직원", "draw:staff:new"); Draw("06", "중복 직원", "draw:staff:duplicate");
            Draw("06", "중복 토큰 처리", "draw:staff:duplicate"); Draw("06", "다이아 차감 정합성", "draw:staff:mixed");
            Draw("06", "저장 실패", "draw:staff:save-failure");
            Fixture("06", "등급 확률", "StaffGachaRandomSelectorTests.GradeSelection_UsesApprovedBoundaries", "생산 직원 선택기의 확률 구간 경계 검사. 표본 통계 검정/분포 이상 확정은 하지 않습니다.", 1000);
            Fixture("06", "중복 구매 차단", "StaffGachaOfflineSessionTests.OfflineSession_RegisteredSingleElevenDuplicatesAndUpperRanksCommitOnceAndReuseCalculatedResults", "실제 직원 구매 승인 실행기와 메모리 Backend owner: 단일/11개·중복 요청·중복 응답·고정 결과 재사용. fixture 내부 여러 요청은 대량 구매 통계에 합산하지 않습니다.", 100);
            Draw("07", "단일 뽑기", "draw:item:single"); Draw("07", "10+1 뽑기", "draw:item:eleven");
            Draw("07", "사용자 지정 반복", "draw:item:mixed"); Draw("07", "아이템 종류", "draw:item:mixed");
            Draw("07", "신규 아이템", "draw:item:new"); Draw("07", "중복 아이템", "draw:item:duplicate");
            Draw("07", "저장 실패", "draw:item:save-failure");
            Fixture("07", "등급 확률", "GachaExchangeCatalogTests.SharedItemDrawSelectorUsesOriginalRankAndUniformWithinRankPolicy", "실제 아이템 선택기의 원본 등급 구간/등급 내 균등 선택 정책. 통계 표본 검정 아님.", 1000);
            Fixture("08", "VIP층 다이아 구매", "DiamondConsumerRegressionTests.ShopConsumers_RejectInvalidOrReservedProductsAndGuardActualGrantReentry", "생산 가구/주방/레시피 구매 핸들러를 분리된 UserInfo·지갑으로 호출: 다이아 충분·예약·보유·잘못된 가격/상품·재진입. 실제 VIP 화면/배치 제외.");
            Fixture("08", "보유 중인 가구 재구매", "DiamondConsumerRegressionTests.ShopConsumers_RejectInvalidOrReservedProductsAndGuardActualGrantReentry", "생산 가구·주방 구매에서 기보유 재구매 및 재진입 중복 차감 거절. fixture 21개 경계 조합 1묶음.");
            Fixture("08", "구매 실패 후 잔액 보존", "DiamondConsumerRegressionTests.ShopConsumers_RejectInvalidOrReservedProductsAndGuardActualGrantReentry", "생산 가구·주방 구매 거절의 분리된 메모리 다이아 보존. 코인 구매는 별도 미검증.");
            Fixture("08", "가구 제거", "CustomerPartyIntegrationTests.ExistingUnequipButton_FinalKeepOrRemovalPreservesCompletedMoney#True", "기존 해제 버튼의 가구 최종 제거 및 완료된 정산 보존. Scene/Prefab 저장 없음.");
            foreach (string label in new[] { "정상 교환", "가짜 토큰 차감", "아이템 지급", "잔액 부족", "품절", "상품 수량 제한", "교환 실패 후 잔액 보존", "저장 실패·재시도" })
                Bind("09", label, "exchange:" + (label == "잔액 부족" ? "poor" : label == "상품 수량 제한" ? "quantity" : label == "저장 실패·재시도" ? "failure" : "transaction"),
                    "생산 교환 서비스의 저장된 단일 진열 상품, 토큰 차감, 지급, 품절·수량/잔액 거절 및 저장 재시도. 화면 탭은 별도 미검증.", 10000, SeededModes,
                    "독립 메모리 상품 1건 교환 + 재교환 거절 검사 (요청 수 별도 기록)");
            Fixture("09", "화면 재진입", "TokenExchangeInspectorTests.ProductionBindingAndAccountRebindingPreserveTheInspectorTheme", "원본 교환 Prefab 메모리 인스턴스에 분리된 경제 2개를 차례로 바인딩하고 열기→닫기→재진입에서 테마/진입 상태/지갑을 검사합니다. 저장 Prefab 사본 없음.");
            Fixture("09", "상품 목록 갱신", "GachaExchangeCatalogTests.MixedDisplay_ThreeRefreshesExhaustQuota_LegacyCategoryRequestRejected", "메모리 교환 진열 갱신 3회 제한 및 옛 카테고리 요청 거절.");
            Bind("09", "상품 선택", "fixture:GachaExchangeCatalogTests.RemovedOrUndisplayedOfferAndWrongVersionCannotBePurchased",
                "부분 검증: 기존 고정 NUnit 사례로 진열 버전 불일치와 미진열 직원 상품의 교환 요청 거절을 확인합니다. 상품 선택 UI·모든 상품 조합은 미검증입니다.",
                1, QAMode.Normal, "고정 NUnit 사례 1개; fixture 내부 Random(1717), QA 시드는 입력에 미사용; 구매 요청·획득 수는 미수집");
            Fixture("10", "팝업스토어 6단계", "PopupStorePhaseScoreCoreTests.SuccessfulAllSixStagesFreezeEachPhaseAndCumulativeScoreOnce", "생산 팝업스토어 점수 세션 6단계, 타이머/정리 승인, 단계 점수/최종화 1회. 영업권·화면·보상 지급 없음.", 1000);
            Fixture("10", "점수", "PopupStorePhaseScoreCoreTests.DuplicateReceiptOrOrderCannotIncreaseTheCumulativeAward", "중복 주문/영수증의 누적 점수 중복 반영 차단.", 1000);
            Fixture("10", "타이머 종료", "PopupStorePhaseScoreCoreTests.ExactDeadlineBoundaryUsesGreaterThanOrEqualCumulativeScore", "마감 시 목표 점수 직전/동일/초과의 완료 판정.", 1000);
            Fixture("10", "포기 결과", "PopupStorePhaseSessionTests.PlayingAbandonKeepsCommittedProgressAndRequiresCleanupBeforeFinalResult", "생산 세션 포기 후 정리 승인 이전 최종 결과 차단·기존 진행 보존.", 1000);
            Fixture("11", "우편함", "StaffAiLifecycleTests.MailSubscribersDestroyedAfterManager_DoNotRecreateMailManager", "우편 UI 종료 후 관리자 재생성/구독 잔류를 검사합니다. 우편 수령/네트워크 없음.");
            Fixture("12", "튜토리얼 중 UI 종료", "StaffAiLifecycleTests.FurnitureTutorialDestroyedAfterSubscriptionSource_DoesNotRecreateChallengeManager", "가구 튜토리얼 UI 종료 시 구독원 종료 뒤 관리자 재생성 방지. 튜토리얼 전체 진행은 미검증.");
            foreach (string label in new[] { "가짜 다이아", "저장 성공", "저장 실패", "지연 응답", "중복 응답" })
                Draw("13", label, "draw:staff:" + (label == "저장 실패" ? "save-failure" : label == "지연 응답" || label == "중복 응답" ? "deferred" : "mixed"));
            Bind("13", "구매·교환 원자성", "exchange:failure", "생산 교환 서비스 저장 거절 뒤 지갑·보유 보존, 같은 거래 재시도 후 1회 지급.", 10000, SeededModes, "교환 실패/재시도 및 중복 구매 차단 1세션");
            Fixture("13", "재접속 상태 복구", "GachaEconomyTests.ExchangeAndTicketState_RoundTripReceiptAndNewFlags", "실제 메모리 JSON 직렬화/복원에서 티켓·보장 카운터·결과 신규 플래그 보존. 네트워크 재접속 아님.", 1000);
            Bind("13", "결과 재처리", "fixture:GachaExchangeCatalogTests.EveryMixedSlot_TicketsStaffItemsCommitOnceAndRestoreSoldOut",
                "부분 검증: 기존 고정 NUnit 사례로 여섯 진열 슬롯의 1회 교환·중복 요청 거절과 메모리 JSON 복원 후 PurchaseCount=1·CanExchange 거절을 확인합니다. 복원 후 실제 재교환 요청·서버 영수증 재처리는 미검증입니다.",
                1, QAMode.Normal, "고정 NUnit 사례 1개; fixture 내부 Random(1717), QA 시드는 입력에 미사용; 구매 요청·획득 수는 미수집");
            Fixture("14", "이벤트 구독 누적", "StaffAiLifecycleTests.UIMainDestroyedAfterTimeManager_DoesNotRecreateTimeManager", "메인 UI 종료 시 타이머 관리자 재생성 및 구독 참조 제거. 전체 이벤트/GC 성능 검사는 아님.");
            QACoreTransactionScenarios.Configure(definitions);
            QACoreFunctionEconomyScenarios.Configure(definitions);
            foreach (var item in definitions.Where(d => d.Id == "g09.07" || d.Id == "g09.19"))
            {
                string extension = item.Id == "g09.07"
                    ? " 03B 추가: 원본 GOTCHA01·40토큰·수량1·저장 진열version1의 잔액39/40/41을 각각 독립 메모리에서 검사합니다. 다른 상품/재화는 일반화하지 않습니다."
                    : " 03B 추가: 커밋 전 저장 거절 이후 토큰만41→42로 변경하고 원래 거래의 RetryRejected 거절·추가 저장/지급 없음을 검사합니다. 대기/커밋 후 응답 불확정은 미검증입니다.";
                item.Description += extension;
                item.SupportReason += extension + " 추가 조건은 고정 입력이며 시드·모드 변경으로 다양해지지 않습니다.";
                item.IterationUnit = item.Id == "g09.07"
                    ? "QA 반복1회 = 기존 잔액0 검사1세션 + 고정 잔액경계3세션; 구매 요청/획득 별도"
                    : "QA 반복1회 = 기존 저장실패·동일상태 재시도1세션 + 고정 토큰변경 재시도1세션; 재시도는 구매 요청과 별도";
            }
        }

        public static bool Supports(string key) => key != null &&
            (DrawKeys.Contains(key) || ExchangeKeys.Contains(key) || FixtureAllowList.Contains(key) || QACoreTransactionScenarios.Supports(key) || QACoreFunctionEconomyScenarios.Supports(key));

        private static readonly HashSet<string> DrawKeys = new HashSet<string>(
            new[] { "staff", "item" }.SelectMany(machine => new[] { "single", "eleven", "mixed", "new", "duplicate", "save-failure", "deferred" }
                .Select(kind => "draw:" + machine + ":" + kind)), StringComparer.Ordinal);
        private static readonly HashSet<string> ExchangeKeys = new HashSet<string>(
            new[] { "exchange:poor", "exchange:quantity", "exchange:failure", "exchange:transaction" }, StringComparer.Ordinal);

        public static IEnumerator Execute(string key, QAIterationContext context)
        {
            if (!Supports(key)) { context.Mark(QAStatus.BLOCKED, "등록되지 않은 격리 검사 어댑터", "환경 문제"); yield break; }
            if (context.Random == null) context.Random = new System.Random(context.Seed);
            if (QACoreFunctionEconomyScenarios.Supports(key))
            {
                var core = QACoreFunctionEconomyScenarios.Execute(key, context);
                try { while (core.MoveNext()) yield return core.Current; }
                finally { (core as IDisposable)?.Dispose(); }
                yield break;
            }
            if (QACoreTransactionScenarios.Supports(key))
            {
                var iterator = QACoreTransactionScenarios.Execute(key, context);
                try { while (iterator.MoveNext()) yield return iterator.Current; }
                finally { (iterator as IDisposable)?.Dispose(); }
                yield break;
            }
            if (key.StartsWith("fixture:", StringComparison.Ordinal))
            {
                RunFixture(key, context);
                yield break;
            }
            using (var catalog = new ResourceCatalog(context))
            {
                var settings = Resources.Load<GachaEconomySettings>("GachaEconomySettings");
                if (settings == null) { context.Mark(QAStatus.BLOCKED, "원본 경제 설정 Resources 누락", "환경 문제"); yield break; }
                if (key.StartsWith("draw:", StringComparison.Ordinal))
                {
                    var iterator = DrawTransaction(key, context, catalog.Items, settings);
                    try { while (iterator.MoveNext()) yield return iterator.Current; }
                    finally { (iterator as IDisposable)?.Dispose(); }
                }
                else
                {
                    ExchangeTransaction(key, context, catalog.Items, settings);
                    QABoundaryRetryScenarios.ExecuteExtension(context, catalog.Items, settings);
                }
            }
        }

        private static GachaEconomySnapshot Initial(IReadOnlyList<GachaData> catalog, GachaEconomySettings settings,
            int diamonds = 1000, long tokens = 10000, int staffCounter = 0, int itemCounter = 0, bool allOwned = false, string displayedItemId = null)
        {
            var offers = new List<GachaExchangeSlotSaveData>
            {
                new GachaExchangeSlotSaveData("ticket:staff", settings.StaffTicketPrice, settings.TicketBundleQuantity),
                new GachaExchangeSlotSaveData("ticket:item", settings.ItemTicketPrice, settings.TicketBundleQuantity)
            };
            // A previously persisted display is deliberate: display generation is a separately audited fixture.
            var item = catalog.OfType<GachaItemData>().OrderBy(x => x.Id, StringComparer.Ordinal).FirstOrDefault(x => displayedItemId == null || x.Id == displayedItemId);
            if (item != null) offers.Add(new GachaExchangeSlotSaveData("item:" + item.Id, settings.ItemPrice(item.Rank), 1));
            var staff = catalog.OfType<GachaStaffData>().FirstOrDefault(x => GachaEconomyService.CanPurchaseStaff(x.Rank));
            if (staff != null) offers.Add(new GachaExchangeSlotSaveData("staff:" + staff.Id, GachaEconomyService.StaffPrice(staff.Rank), 1));
            var account = new StaffAccountSaveData(StaffAccountSaveConverter.CurrentVersion,
                allOwned ? catalog.OfType<GachaStaffData>().Select(x => new StaffAccountStaffRecord(x.Id, 1)).ToArray() : Array.Empty<StaffAccountStaffRecord>(), tokens,
                new GachaEconomySaveData(0, 0, itemCounter, staffCounter, exchange: new GachaExchangeCatalogSaveData(
                    mixed: new GachaExchangeDisplaySaveData(1, offers))));
            var counts = allOwned ? catalog.OfType<GachaItemData>().ToDictionary(x => x.Id, _ => 1) : null;
            return new GachaEconomySnapshot("offline:qa-machine", account, diamonds, counts);
        }

        private static IEnumerator DrawTransaction(string key, QAIterationContext c, IReadOnlyList<GachaData> catalog, GachaEconomySettings settings)
        {
            string[] parts = key.Split(':'); string variant = parts[2];
            GachaMachineKind machine = parts[1] == "staff" ? GachaMachineKind.Staff : GachaMachineKind.Item;
            bool varying = c.Mode == QAMode.Random || c.Mode == QAMode.Combined;
            bool boundary = c.Mode == QAMode.Boundary || c.Mode == QAMode.Combined;
            bool eleven = variant == "eleven" || variant == "duplicate" || variant == "save-failure" || variant == "deferred" ||
                variant == "mixed" && (varying ? c.Random.Next(2) == 1 : c.Iteration % 2 == 0);
            var payment = eleven ? GachaPaymentKind.DiamondsEleven : GachaPaymentKind.DiamondsSingle;
            var plan = GachaDrawPlan.ForPayment(payment);
            int counter = variant == "new" ? 0 : boundary ? new[] { 89, 90, 98, 99 }[(c.Iteration - 1) % 4] : varying ? c.Random.Next(100) : 0;
            // Keep explicit new/duplicate scenarios truthful even when boundary mode is selected.
            bool poor = boundary && variant != "new" && variant != "duplicate" && variant != "save-failure" && variant != "deferred" && c.Iteration % 5 == 0;
            bool failure = variant == "save-failure" || c.Mode == QAMode.Combined && variant != "deferred" && c.Random.Next(4) == 0;
            bool deferred = variant == "deferred" || c.Mode == QAMode.Combined && !failure && c.Random.Next(4) == 0;
            var before = Initial(catalog, settings, poor ? plan.DiamondCost - 1 : 1000, 10000,
                machine == GachaMachineKind.Staff ? counter : 37, machine == GachaMachineKind.Item ? counter : 37, variant == "duplicate");
            var store = new GachaEconomyMemoryStore(before) { FailNextSave = failure, DeferNextSave = deferred };
            int selected = 0, notifications = 0;
            var selectorRandom = new TracedRandom(c.Random, c);
            var service = new GachaEconomyService(store, catalog, settings, (m, pool, guarantee) =>
            {
                var result = GachaEconomyService.SelectWithRandom(m, pool, guarantee, selectorRandom); selected++;
                c.Record("추첨", "index=" + selected + "; machine=" + m + "; guaranteed=" + guarantee,
                    "등록 카탈로그 결과; 보장 시 Special", result == null ? "null" : result.Id + "; rank=" + result.Rank);
                return result;
            }, displayRandom: new System.Random(c.Seed ^ 0x1717));
            service.Committed += _ => notifications++;
            c.Components = "GachaEconomyService; GachaEconomyMemoryStore; StaffGachaRandomSelector; ItemManager.SelectGachaData";
            c.Record("초기 메모리 상태", "seed=" + c.Seed + "; variant=" + variant + "; counter=" + counter,
                "실제 계정 연결 없음", Snapshot(before));
            c.PurchaseRequests++;
            bool accepted = service.TryDraw(machine, payment, null, out string error);
            c.Record("구매 요청", payment + "; failSave=" + failure + "; deferred=" + deferred,
                poor || failure ? "거절; 원본 상태 보존" : "요청 수락", "accepted=" + accepted + "; status=" + service.LastTransaction?.Status + "; " + error);
            if (poor)
            {
                c.Check(!accepted && before.HasSameState(service.Snapshot) && store.SaveAttempts == 0 && selected == 0,
                    "잔액 부족은 선택·저장·차감 이전 거절", "accepted=False, saves=0, selections=0, state unchanged",
                    "accepted=" + accepted + "; saves=" + store.SaveAttempts + "; selections=" + selected + "; " + Snapshot(service.Snapshot), "P0");
                yield break;
            }
            if (failure)
            {
                c.Check(!accepted && before.HasSameState(service.Snapshot) && store.CommitCount == 0,
                    "저장 거절은 지갑/보유 상태 보존", "accepted=False; commits=0; state unchanged", "accepted=" + accepted + "; commits=" + store.CommitCount + "; " + Snapshot(service.Snapshot), "P0");
                var retained = service.LastTransaction; int selections = selected;
                yield return null;
                bool retried = service.RetryRejected(null, out error);
                c.Record("같은 거래 재시도", "새 구매 요청 아님", "같은 결과; 재추첨 없음; 1회 commit", "accepted=" + retried + "; selections=" + selected + "; commits=" + store.CommitCount);
                c.Check(retried && ReferenceEquals(retained, service.LastTransaction) && selected == selections,
                    "저장 재시도 결과 동결", "same transaction; same selections", "same=" + ReferenceEquals(retained, service.LastTransaction) + "; selections=" + selected, "P0");
            }
            else c.Check(accepted, "유효 구매 요청 수락", "True", accepted + "; " + error, "P0");
            if (deferred)
            {
                c.Check(before.HasSameState(service.Snapshot) && service.IsBusy, "지연 저장 중 차감 금지", "state unchanged; busy", Snapshot(service.Snapshot) + "; busy=" + service.IsBusy, "P0");
                c.PurchaseRequests++;
                bool repeated = service.TryDraw(machine, payment, null, out error);
                c.Check(!repeated && store.SaveAttempts == 1, "진행 중 중복 구매 차단", "False; saves=1", repeated + "; saves=" + store.SaveAttempts, "P0");
                store.CompletePending(GachaStoreResult.Indeterminate);
                c.Check(service.IsBusy && before.HasSameState(service.Snapshot), "미확정 응답은 새 거래 차단", "busy; unchanged", "busy=" + service.IsBusy + "; " + Snapshot(service.Snapshot), "P0");
                yield return null;
                store.CompletePending(GachaStoreResult.Confirmed); store.CompletePending(GachaStoreResult.Confirmed);
                c.Record("지연/중복 응답", "Indeterminate → Confirmed → Confirmed", "commit=1; notification=1", "commit=" + store.CommitCount + "; notification=" + notifications);
            }
            var tx = service.LastTransaction; var after = service.Snapshot;
            if (tx == null) { c.Check(false, "구매 결과 존재", "transaction", "null", "P0"); yield break; }
            c.AcquisitionCount = tx.IsCompleted ? tx.Results.Count : 0;
            c.Check(tx.IsCompleted && store.CommitCount == 1 && notifications == 1, "구매 1회 반영", "Completed; commits=1; notifications=1",
                tx.Status + "; commits=" + store.CommitCount + "; notifications=" + notifications, "P0");
            c.Check(tx.Results.Count == plan.ResultCount && tx.BaseDrawCount == plan.BaseCount && tx.BonusDrawCount == plan.BonusCount,
                "기본/보너스 결과 수량", plan.BaseCount + "+" + plan.BonusCount + "=" + plan.ResultCount,
                tx.BaseDrawCount + "+" + tx.BonusDrawCount + "=" + tx.Results.Count, "P0");
            c.Check(after.Diamonds == before.Diamonds - plan.DiamondCost && after.TotalDrawCount == plan.ResultCount,
                "가짜 지갑 및 누적 획득 정합성", "diamonds=" + (before.Diamonds - plan.DiamondCost) + "; acquired=" + plan.ResultCount, Snapshot(after), "P0");
            c.Check(after.Account.GachaEconomy.Counter(machine) == (counter + plan.BaseCount) % 100,
                "보장 카운터는 기본 뽑기만 누적", ((counter + plan.BaseCount) % 100).ToString(), after.Account.GachaEconomy.Counter(machine).ToString(), "P0");
            int expectedGuarantees = (counter + plan.BaseCount) / 100;
            int expectedGuaranteeIndex = expectedGuarantees == 0 ? -1 : 99 - counter;
            int[] actualGuaranteeIndices = tx.Results.Select((result, index) => new { result, index })
                .Where(x => x.result.IsGuaranteedSpecial).Select(x => x.index).ToArray();
            c.Check(actualGuaranteeIndices.Length == expectedGuarantees &&
                (expectedGuarantees == 0 || actualGuaranteeIndices[0] == expectedGuaranteeIndex),
                "정확한 100번째 기본 추첨 보장", "count=" + expectedGuarantees + "; index=" + expectedGuaranteeIndex,
                "count=" + actualGuaranteeIndices.Length + "; indices=" + string.Join(",", actualGuaranteeIndices), "P0");
            c.Check(tx.Results.Select(r => r.DrawRole).SequenceEqual(plan.Roles), "기본 추첨 뒤 보너스 순서",
                string.Join(",", plan.Roles), string.Join(",", tx.Results.Select(r => r.DrawRole)), "P0");
            var other = machine == GachaMachineKind.Staff ? GachaMachineKind.Item : GachaMachineKind.Staff;
            c.Check(after.Account.GachaEconomy.Counter(other) == 37, "다른 머신 카운터 보존", "37", after.Account.GachaEconomy.Counter(other).ToString());
            c.Check(tx.Results.All(r => !r.IsGuaranteedSpecial || r.Rank == Rank.Special && !r.IsBonus), "보장 결과 등급/역할", "Special; base", string.Join(",", tx.Results.Where(r => r.IsGuaranteedSpecial).Select(r => r.Rank + "/" + r.DrawRole)));
            int rewards = 0; var seen = new HashSet<string>(before.Account.Staff.Select(s => "Staff:" + s.Id), StringComparer.Ordinal);
            foreach (var item in before.ItemCounts.Keys) seen.Add(GachaAcquisitionResult.KindOf(catalog.First(x => x.Id == item)) + ":" + item);
            foreach (var result in tx.Results)
            {
                bool expectedNew = seen.Add(result.Kind + ":" + result.Id);
                int expectedReward = machine == GachaMachineKind.Staff && !expectedNew ? GachaEconomyService.DuplicateReward(result.Rank) : 0;
                rewards += expectedReward;
                c.Check(result.IsNew == expectedNew && result.PandaTokenReward == expectedReward, "획득 신규/중복 보상", result.Id + "; new=" + expectedNew + "; tokens=" + expectedReward,
                    result.Id + "; new=" + result.IsNew + "; tokens=" + result.PandaTokenReward, "P0");
            }
            c.Check(after.Account.PandaTokens == before.Account.PandaTokens + rewards, "중복 토큰 총량", (before.Account.PandaTokens + rewards).ToString(), after.Account.PandaTokens.ToString(), "P0");
            if (machine == GachaMachineKind.Staff)
            {
                var expectedStaff = before.Account.Staff.ToDictionary(s => s.Id, s => s.Level, StringComparer.Ordinal);
                foreach (var result in tx.Results)
                    if (!expectedStaff.ContainsKey(result.Id)) expectedStaff.Add(result.Id, 1);
                bool exactStaff = after.Account.Staff.Count == expectedStaff.Count &&
                    after.Account.Staff.Select(s => s.Id).Distinct(StringComparer.Ordinal).Count() == expectedStaff.Count &&
                    after.Account.Staff.All(s => expectedStaff.TryGetValue(s.Id, out int level) && s.Level == level);
                c.Check(exactStaff, "직원 보유 ID·레벨 1회 반영",
                    string.Join(",", expectedStaff.OrderBy(s => s.Key, StringComparer.Ordinal).Select(s => s.Key + ":" + s.Value)),
                    string.Join(",", after.Account.Staff.OrderBy(s => s.Id, StringComparer.Ordinal).Select(s => s.Id + ":" + s.Level)), "P0");
            }
            if (machine == GachaMachineKind.Item)
                foreach (var group in tx.Results.GroupBy(r => r.Id))
                {
                    before.ItemCounts.TryGetValue(group.Key, out int previous); after.ItemCounts.TryGetValue(group.Key, out int actual);
                    c.Check(actual == previous + group.Count(), "아이템 보유 수량", group.Key + "=" + (previous + group.Count()), group.Key + "=" + actual, "P0");
                }
            c.Check(GachaEconomyMemoryStore.Restore(store.SavedJson).HasSameState(after), "메모리 저장 복원", "same state", "restore equality=" + GachaEconomyMemoryStore.Restore(store.SavedJson).HasSameState(after), "P0");
            if (c.Status == QAStatus.PASS)
            { c.Expected = "요청/결과/차감/신규·중복/보장/저장 불변식 충족"; c.Actual = Snapshot(after); }
            c.Record("최종 메모리 상태", "production policy; no UI animation", "요청/결과/차감/보장/저장 불변식 충족", Snapshot(after));
        }

        private static void ExchangeTransaction(string key, QAIterationContext c, IReadOnlyList<GachaData> catalog, GachaEconomySettings settings)
        {
            var items = catalog.OfType<GachaItemData>().OrderBy(x => x.Id, StringComparer.Ordinal).ToArray();
            bool varied = c.Mode == QAMode.Random || c.Mode == QAMode.Combined;
            var item = items.Length == 0 ? null : items[varied ? c.Random.Next(items.Length) : (c.Iteration - 1) % items.Length];
            if (item == null) { c.Mark(QAStatus.BLOCKED, "원본 아이템 카탈로그 없음", "환경 문제"); return; }
            bool poor = key == "exchange:poor", badQuantity = key == "exchange:quantity";
            bool failure = key == "exchange:failure" || c.Mode == QAMode.Combined && c.Random.Next(2) == 0;
            var before = Initial(catalog, settings, tokens: poor ? 0 : 10000, displayedItemId: item.Id);
            var store = new GachaEconomyMemoryStore(before) { FailNextSave = failure };
            var service = new GachaEconomyService(store, catalog, settings,
                (m, p, g) => GachaEconomyService.SelectWithRandom(m, p, g, c.Random), displayRandom: new System.Random(c.Seed ^ 0x1717));
            string product = "item:" + item.Id; int quantity = badQuantity ? new[] { 0, -1, 2, int.MaxValue }[(c.Iteration - 1) % 4] : 1;
            c.Components = "GachaEconomyService.TryExchange; GachaEconomyMemoryStore";
            c.PurchaseRequests++; bool accepted = service.TryExchange(product, quantity, null, out string error);
            c.Record("교환", product + "; quantity=" + quantity + "; tokens=" + before.Account.PandaTokens + "; failSave=" + failure,
                poor || badQuantity || failure ? "거절; 변경 없음" : "토큰 차감/아이템 1개", "accepted=" + accepted + "; " + Snapshot(service.Snapshot) + "; " + error);
            if (poor || badQuantity)
            {
                c.Check(!accepted && before.HasSameState(service.Snapshot) && store.SaveAttempts == 0, "잘못된 교환은 무변경 거절", "False; unchanged; saves=0", "accepted=" + accepted + "; saves=" + store.SaveAttempts + "; " + Snapshot(service.Snapshot), "P0");
                QABoundaryRetryScenarios.RecordLegacyPoor(c, before, store, service, accepted);
                return;
            }
            if (failure)
            {
                c.Check(!accepted && before.HasSameState(service.Snapshot), "실패 교환 지갑 보존", "unchanged", Snapshot(service.Snapshot), "P0");
                var retained = service.LastTransaction;
                QABoundaryRetryScenarios.BeforeLegacyRetry(c, before, store, service, retained);
                bool retry = service.RetryRejected(null, out error);
                c.Check(retry && ReferenceEquals(retained, service.LastTransaction), "실패 교환 동일 거래 재시도", "same; accepted", "same=" + ReferenceEquals(retained, service.LastTransaction) + "; accepted=" + retry, "P0");
                QABoundaryRetryScenarios.AfterLegacyRetry(c, before, store, service, retained, retry);
            }
            else c.Check(accepted, "교환 수락", "True", accepted + "; " + error, "P0");
            var after = service.Snapshot; after.ItemCounts.TryGetValue(item.Id, out int count);
            c.AcquisitionCount = count;
            c.Check(after.Account.PandaTokens == 10000 - settings.ItemPrice(item.Rank) && count == 1 && store.CommitCount == 1,
                "교환 원자성", "tokens=" + (10000 - settings.ItemPrice(item.Rank)) + "; items=1; commits=1", Snapshot(after) + "; itemCount=" + count + "; commits=" + store.CommitCount, "P0");
            c.PurchaseRequests++; bool duplicate = service.TryExchange(product, 1, null, out error);
            c.Check(!duplicate && after.HasSameState(service.Snapshot) && store.CommitCount == 1, "품절 상품 재교환 거절", "False; unchanged; commits=1", "accepted=" + duplicate + "; commits=" + store.CommitCount, "P0");
            c.Check(GachaEconomyMemoryStore.Restore(store.SavedJson).HasSameState(after), "교환 저장 복원", "same state", "restore equality=" + GachaEconomyMemoryStore.Restore(store.SavedJson).HasSameState(after), "P0");
            if (c.Status == QAStatus.PASS)
            { c.Expected = "토큰/아이템 1회 반영 및 중복 교환 무변경"; c.Actual = Snapshot(after); }
        }

        private sealed class TracedRandom : System.Random
        {
            private readonly System.Random _source; private readonly QAIterationContext _context;
            internal TracedRandom(System.Random source, QAIterationContext context) { _source = source; _context = context; }
            public override int Next(int maximum)
            {
                int value = _source.Next(maximum);
                _context.Record("생산 선택기 난수 입력", "Next(" + maximum + ")", "0 <= value < " + maximum, value.ToString());
                return value;
            }
            public override double NextDouble()
            {
                double value = _source.NextDouble();
                _context.Record("생산 선택기 난수 입력", "NextDouble()", "0 <= value < 1", value.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                return value;
            }
        }

        /// <summary>
        /// Same Resources and CSV columns as ItemManager.InitCsv and the established offline
        /// catalog. The original helper invokes new GachaItemData (a ScriptableObject), which
        /// emits a Unity constructor warning for every row. Only this QA-owned loader uses
        /// CreateInstance and sets the exact constructor fields; no game/helper asset is edited.
        /// </summary>
        private sealed class ResourceCatalog : IDisposable
        {
            private readonly List<GachaData> _items = new List<GachaData>();
            private readonly QAIterationContext _context;
            private bool _disposed;
            internal IReadOnlyList<GachaData> Items => _items;
            private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;
            private static readonly FieldInfo Id = typeof(BasicData).GetField("_id", Fields);
            private static readonly FieldInfo Name = typeof(BasicData).GetField("_name", Fields);
            private static readonly FieldInfo Description = typeof(BasicData).GetField("_description", Fields);
            private static readonly FieldInfo Sprite = typeof(BasicData).GetField("_sprite", Fields);
            private static readonly FieldInfo Thumbnail = typeof(BasicData).GetField("_thumbnailSprite", Fields);
            private static readonly FieldInfo RankField = typeof(GachaData).GetField("_rank", Fields);
            private static readonly FieldInfo Score = typeof(GachaItemData).GetField("_addScore", Fields);
            private static readonly FieldInfo Tip = typeof(GachaItemData).GetField("_tipPerMinute", Fields);
            private static readonly FieldInfo Upgrade = typeof(GachaItemData).GetField("_upgradeType", Fields);
            private static readonly FieldInfo DefaultValue = typeof(GachaItemData).GetField("_defaultValue", Fields);
            private static readonly FieldInfo UpgradeValue = typeof(GachaItemData).GetField("_upgradeValue", Fields);
            private static readonly FieldInfo MaxLevel = typeof(GachaItemData).GetField("_maxLevel", Fields);

            internal ResourceCatalog(QAIterationContext context)
            {
                _context = context;
                try
                {
                    if (new[] { Id, Name, Description, Sprite, Thumbnail, RankField, Score, Tip, Upgrade, DefaultValue, UpgradeValue, MaxLevel }.Any(f => f == null))
                        throw new InvalidOperationException("원본 아이템 데이터 필드가 변경되어 QA 카탈로그 어댑터 갱신이 필요합니다.");
                    StaffData[] staff = Resources.LoadAll<StaffData>("StaffData").OrderBy(value => value.Id, StringComparer.Ordinal).ToArray();
                    foreach (var source in staff)
                    {
                        var wrapper = GachaStaffData.Create(source); _items.Add(wrapper); wrapper.hideFlags = HideFlags.HideAndDontSave;
                        if (wrapper.StaffData != source || wrapper.Id != source.Id || wrapper.Rank != source.Rank)
                            throw new InvalidOperationException("직원 Resources와 QA 래퍼 값이 다릅니다.");
                    }
                    var sprites = Resources.LoadAll<UnityEngine.Sprite>("ItemData/GachaItemData/Sprites")
                        .Where(value => value.name.StartsWith("GOTCHA", StringComparison.Ordinal))
                        .GroupBy(value => value.name.Split('_')[0], StringComparer.Ordinal)
                        .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
                    TextAsset csv = Resources.Load<TextAsset>("ItemData/GachaItemData/GachaItemList");
                    if (csv == null) throw new InvalidOperationException("원본 아이템 CSV Resources가 없습니다.");
                    int rows = 0;
                    foreach (string line in csv.text.Split('\n').Skip(1))
                    {
                        if (string.IsNullOrWhiteSpace(line)) continue;
                        string[] cells = line.TrimEnd('\r').Split(',');
                        if (cells.Length < 12) throw new InvalidOperationException("원본 아이템 CSV 열이 부족합니다.");
                        string id = cells[0].Trim(); if (string.IsNullOrWhiteSpace(id)) continue;
                        if (!sprites.TryGetValue(id, out var sprite)) throw new InvalidOperationException("원본 아이템 Sprite 누락: " + id);
                        if (!Enum.TryParse(cells[8].Trim(), true, out UpgradeType upgrade)) upgrade = UpgradeType.None;
                        int score = Integer(cells[4]), tip = Integer(cells[5]), maxLevel = Math.Max(1, Integer(cells[11]));
                        Rank rank = (Rank)(Integer(cells[6]) - 1);
                        float initial = Decimal(cells[9]), step = Decimal(cells[10]);
                        var item = ScriptableObject.CreateInstance<GachaItemData>(); _items.Add(item);
                        item.hideFlags = HideFlags.HideAndDontSave;
                        Id.SetValue(item, id); Name.SetValue(item, cells[1]); Description.SetValue(item, cells[2]);
                        Sprite.SetValue(item, sprite); Thumbnail.SetValue(item, sprite); RankField.SetValue(item, rank);
                        Score.SetValue(item, score); Tip.SetValue(item, tip); Upgrade.SetValue(item, upgrade);
                        DefaultValue.SetValue(item, initial); UpgradeValue.SetValue(item, step); MaxLevel.SetValue(item, maxLevel);
                        if (item.Id != id || item.Name != cells[1] || item.Description != cells[2] || item.Rank != rank ||
                            item.Sprite != sprite || item.ThumbnailSprite != sprite || item.AddScore != score || item.TipPerMinute != tip ||
                            item.UpgradeType != upgrade || item.DefaultValue != initial || item.UpgradeValue != step || item.MaxLevel != maxLevel)
                            throw new InvalidOperationException("원본 CSV 값과 QA 아이템 값이 다릅니다: " + id);
                        rows++;
                    }
                    if (staff.Length == 0 || rows == 0 || _items.Count != staff.Length + rows ||
                        _items.Any(item => string.IsNullOrWhiteSpace(item.Id) || item.Rank < Rank.Normal1 || item.Rank >= Rank.Length) ||
                        _items.GroupBy(item => item.Id, StringComparer.Ordinal).Any(group => group.Count() > 1))
                        throw new InvalidOperationException("원본 카탈로그 개수/등급/ID 검증 실패");
                    context.Record("원본 카탈로그 검증", "Resources StaffData + ItemData/GachaItemData/GachaItemList.csv",
                        "원본 필드/개수/등급/ID 일치; CreateInstance 메모리 객체만 생성",
                        "staff=" + staff.Length + "; itemRows=" + rows + "; total=" + _items.Count + "; ranks=" +
                        string.Join(",", _items.GroupBy(item => item.Rank).OrderBy(group => group.Key).Select(group => group.Key + ":" + group.Count())));
                }
                catch { Dispose(); throw; }
            }

            private static int Integer(string value) => int.TryParse(value.Trim(), System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out int parsed) ? parsed : 0;
            private static float Decimal(string value) => float.TryParse(value.Trim(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float parsed) ? parsed : 0f;

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true; int owned = _items.Count;
                foreach (var item in _items) if (item != null) UnityEngine.Object.DestroyImmediate(item);
                int remaining = _items.Count(item => item != null);
                _context.Check(remaining == 0, "QA 카탈로그 객체 정리", "owned=" + owned + "; remaining=0", "owned=" + owned + "; remaining=" + remaining);
                _items.Clear();
            }
        }

        private static string Snapshot(GachaEconomySnapshot snapshot) => snapshot == null ? "null" :
            "diamonds=" + snapshot.Diamonds + "; tokens=" + snapshot.Account.PandaTokens + "; staff=" + snapshot.Account.Staff.Count +
            "; itemUnits=" + snapshot.ItemCounts.Values.Sum() + "; staffCounter=" + snapshot.Account.GachaEconomy.StaffCounter +
            "; itemCounter=" + snapshot.Account.GachaEconomy.ItemCounter + "; totalDraws=" + snapshot.TotalDrawCount;

        private static void RunFixture(string key, QAIterationContext c)
        {
            string selection = key.Substring("fixture:".Length); string[] spec = selection.Split('#');
            string fullMethod = spec[0]; int dot = fullMethod.LastIndexOf('.');
            Type fixture = typeof(GachaEconomyTests).Assembly.GetType(fullMethod.Substring(0, dot), true);
            string method = fullMethod.Substring(dot + 1);
            c.Components = fullMethod;
            var runner = new NUnitTestAssemblyRunner(new DefaultTestAssemblyBuilder());
            ITest tree = runner.Load(fixture.Assembly, new Dictionary<string, object>
            { { "NumberOfTestWorkers", 0 }, { "TestNames", new[] { fullMethod } }, { "RunOnMainThread", true } });
            ITest[] leaves = Flatten(tree).Where(t => !t.IsSuite && t.ClassName == fixture.FullName && t.MethodName == method &&
                (spec.Length == 1 || t.FullName.IndexOf(spec[1], StringComparison.OrdinalIgnoreCase) >= 0)).ToArray();
            if (leaves.Length == 0) { c.Mark(QAStatus.BLOCKED, "감사한 NUnit 사례를 발견하지 못했습니다: " + selection, "환경 문제"); return; }
            int ordinal = (c.Iteration - 1) % leaves.Length;
            ITest chosen = leaves[c.Mode == QAMode.Boundary ? leaves.Length - 1 - ordinal : ordinal];
            c.Record("기존 NUnit 사례", chosen.FullName, "setup → 실제 검사 → teardown; 모든 assertion 통과", "실행 시작 (사례 1개)");
            var previousContext = TestExecutionContext.CurrentContext;
            Scene owned = default; IDisposable logScope = null;
            bool priorLogOwnership = c.ExistingFixtureOwnsLogs;
            try
            {
                owned = EditorSceneManager.NewPreviewScene();
                using (new CreationTarget(owned))
                {
                    Type logType = typeof(UnityEngine.TestTools.LogAssert).Assembly.GetType("UnityEngine.TestTools.Logging.LogScope", true);
                    logScope = (IDisposable)Activator.CreateInstance(logType, true);
                    c.ExistingFixtureOwnsLogs = true;
                    typeof(NUnitTestAssemblyRunner).GetMethod("CreateTestExecutionContext", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(runner, new object[] { new QuietListener() });
                    var execution = (TestExecutionContext)typeof(NUnitTestAssemblyRunner).GetProperty("Context", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(runner);
                    execution.Dispatcher = new InlineDispatcher(); execution.IsSingleThreaded = true;
                    execution.ParallelScope = NUnit.Framework.ParallelScope.None; execution.TestCaseTimeout = 0;
                    WorkItem work = WorkItem.CreateWorkItem(tree, new FullNameFilter(chosen.FullName));
                    work.InitializeContext(execution); work.Execute();
                    if (work.State.ToString() != "Complete") throw new InvalidOperationException("감사한 동기 NUnit 사례가 종료되지 않았습니다. 블로킹 대기는 하지 않습니다.");
                    ITestResult result = ResultLeaves(work.Result).SingleOrDefault(r => r.FullName == chosen.FullName);
                    if (result == null) c.Mark(QAStatus.INCONCLUSIVE, "선택한 NUnit 사례의 결과 없음");
                    else
                    {
                        QAStatus status = result.ResultState.Status == TestStatus.Passed ? QAStatus.PASS :
                            result.ResultState.Status == TestStatus.Failed ? QAStatus.FAIL : QAStatus.INCONCLUSIVE;
                        c.Mark(status, status == QAStatus.PASS ? "기존 검사 사례 통과: " + chosen.FullName : "기존 검사 사례 " + status + ": " + chosen.FullName);
                        c.Expected = "기존 테스트의 명시적 assertions 모두 통과";
                        c.Actual = result.ResultState + "; " + result.Message; c.StackTrace = result.StackTrace;
                        c.Record("NUnit 결과", chosen.FullName, c.Expected, c.Actual);
                    }
                    logScope.GetType().GetMethod("EvaluateLogScope", BindingFlags.Instance | BindingFlags.Public).Invoke(logScope, new object[] { true });
                }
            }
            finally
            {
                typeof(TestExecutionContext).GetProperty("CurrentContext", BindingFlags.Public | BindingFlags.Static).GetSetMethod(true).Invoke(null, new object[] { previousContext });
                try { logScope?.Dispose(); }
                finally
                {
                    c.ExistingFixtureOwnsLogs = priorLogOwnership;
                    if (owned.IsValid()) EditorSceneManager.ClosePreviewScene(owned);
                }
            }
        }

        private static IEnumerable<ITest> Flatten(ITest test)
        { yield return test; foreach (ITest child in test.Tests ?? new List<ITest>()) foreach (ITest leaf in Flatten(child)) yield return leaf; }
        private static IEnumerable<ITestResult> ResultLeaves(ITestResult result)
        { if (!result.Test.IsSuite) yield return result; foreach (var child in result.Children) foreach (var leaf in ResultLeaves(child)) yield return leaf; }
        private sealed class QuietListener : ITestListener
        { public void TestStarted(ITest test) { } public void TestFinished(ITestResult result) { } public void TestOutput(TestOutput output) { } }
        private sealed class InlineDispatcher : IWorkItemDispatcher
        {
            private bool _cancelled;
            public void Dispatch(WorkItem work) { if (_cancelled) work.Cancel(false); else work.Execute(); }
            public void CancelRun(bool force) { _cancelled = true; }
        }

        // Mirrors the already-audited GachaReviewTestRunner routing contract, without
        // opening/replacing/saving a user scene. The scope lasts only one synchronous case.
        private sealed class CreationTarget : IDisposable
        {
            private const BindingFlags Flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            private static readonly MethodInfo Get = typeof(EditorSceneManager).GetMethod("GetTargetSceneForNewGameObjects", Flags, null, Type.EmptyTypes, null);
            private static readonly MethodInfo Set = typeof(EditorSceneManager).GetMethod("SetTargetSceneForNewGameObjects", Flags, null, new[] { typeof(Scene) }, null);
            private static readonly MethodInfo Clear = typeof(EditorSceneManager).GetMethod("ClearTargetSceneForNewGameObjects", Flags, null, Type.EmptyTypes, null);
            private readonly Scene _previous; private readonly bool _wasActive;
            internal CreationTarget(Scene target)
            {
                if (Get == null || Set == null || Clear == null) throw new NotSupportedException("안전한 임시 객체 Scene 라우팅 API 없음");
                _previous = (Scene)Get.Invoke(null, null); _wasActive = _previous == SceneManager.GetActiveScene();
                if (!EditorSceneManager.IsPreviewScene(target)) throw new InvalidOperationException("QA 소유 PreviewScene만 허용합니다.");
                Set.Invoke(null, new object[] { target });
            }
            public void Dispose() { if (_previous.IsValid() && !_wasActive) Set.Invoke(null, new object[] { _previous }); else Clear.Invoke(null, null); }
        }
    }
}
#endif
