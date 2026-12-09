#if UNITY_EDITOR
using System;
using System.Collections.Generic;

namespace PandaRestaurant.Editor.QAMachine
{
    /// <summary>
    /// The product checklist is kept independently of executable coverage. An entry only
    /// becomes runnable when an audited adapter explicitly registers its evidence scope.
    /// IDs are stable group/ordinal IDs from the QA.01 directive, including repeated labels.
    /// </summary>
    public static class QAScenarioRegistry
    {
        private static readonly IReadOnlyList<QAScenarioDefinition> Definitions = Build();

        public static IReadOnlyList<QAScenarioDefinition> All => Definitions;

        public static QAScenarioDefinition Find(string id)
        {
            for (int i = 0; i < Definitions.Count; i++)
                if (string.Equals(Definitions[i].Id, id, StringComparison.Ordinal))
                    return Definitions[i];
            return null;
        }

        private static IReadOnlyList<QAScenarioDefinition> Build()
        {
            var entries = new List<QAScenarioDefinition>();
            Add(entries, 1, "일반층 기본 플레이",
                "일반층 홀|일반층 주방|손님 호출|손님 대기열|테이블 안내|주문|추가 주문|조리|서빙|식사|정산|퇴장|청소|테이블 점유·해제|가구 배치|가구 제거·교체|홀↔주방 이동|UI 열기·닫기|업무 진행 중 화면 이동");
            Add(entries, 2, "VIP층 기본 플레이",
                "VIP층 홀|VIP층 주방|손님 호출|직원 배치|주문·조리·서빙|청소·계산·퇴장|VIP 가구 구매|가구 배치·교체|VIP 평점 반영|일반층↔VIP층 이동|층 이동 시 업무 복구|UI 잠금·해금|VIP층 가구 중복 구매|잔액 부족 상태");
            Add(entries, 3, "3층 기본 플레이",
                "요정집|단계별 요정 등장|최대 수용 한도|자동 귀가|요정 상세보기|요정 드래그|던지기·낙하|바닥·벽·천장 충돌|요정 간 충돌|물리 종료 후 AI 복귀|놀이터 가구 터치|세계지도 열기·닫기|미니게임 버튼|팝업스토어 진입|포기·계속하기|포기 후 재진입|점수 게이지|미니게임 결과|지도·층 이동·재진입");
            Add(entries, 4, "직원 AI 6역할",
                "매니저|웨이터|셰프|청소부|경호원|마케터|직원 배치|해제|교체|같은 역할 재배치|다른 층 이동|업무 중 대상 제거|업무 예약|업무 완료|다른 직원과 업무 경합|업무 취소·복구|장시간 고착|화면 이동 후 상태 복원|업무 중 테이블 제거|경호원 공격 중 해제·교체|수동 청소와 청소부 경합|만석 해제 후 마케터 호출 재개|카메라 드래그와 업무 입력 충돌");
            Add(entries, 5, "손님 등장·행동",
                "수동 손님 호출|자동 손님 호출|1인 손님|자연 2인 손님|같은 음식 주문 2인|다른 음식 주문 2인|추가 주문|진상 손님|만석|대기열 최대치|테이블 제거|주문 실패|손님 퇴장|테이블 점유 복원|손님 중복 생성|대기열 고착|손님 등장과 직원 업무 동시 진행|직원 호출 스킬과 손님 등장 경합");
            Add(entries, 6, "직원 가챠 머신 · UIStaffGacha",
                "단일 뽑기|10+1 뽑기|뽑기 반복 횟수 지정|등급 확률|신규 직원|중복 직원|중복 토큰 처리|다이아 차감 정합성|결과 카드|애니메이션|스킵|빠른 반복 입력|뽑기 도중 종료|재진입|보유 직원 도감 반영|저장 실패|중복 구매 차단");
            Add(entries, 7, "아이템 가챠 머신 · UIItemGacha",
                "단일 뽑기|10+1 뽑기|사용자 지정 반복|아이템 종류|신규 아이템|중복 아이템|등급 확률|토큰 전환|캡슐 애니메이션|결과 카드|스킵|도감 반영|연속 입력|중복 요청|구매 취소|재진입|저장 실패");
            Add(entries, 8, "상점·가구 구매",
                "일반층 코인 구매|VIP층 다이아 구매|가구 종류별 구매|주방 가구 구매|재화 충분|재화 부족|보유 중인 가구 재구매|구매 직후 배치|배치 취소|가구 제거|가구 교체|구매 도중 상점 닫기|구매 도중 층 이동|연속 구매|빠른 중복 터치|구매 후 평점 반영|구매 실패 후 잔액 보존|구매 성공 후 보유 수량 반영|가짜 저장 실패·재시도");
            Add(entries, 9, "아이템·토큰 교환창 · TokenExchangeView",
                "티켓 탭|직원 탭|아이템 탭|혼합 탭|상품 선택|정상 교환|잔액 부족|품절|상품 수량 제한|상품 목록 갱신|갱신 횟수 제한|빠른 연속 교환|중복 요청|교환 도중 닫기|화면 재진입|가짜 토큰 차감|아이템 지급|교환 실패 후 잔액 보존|저장 실패·재시도");
            Add(entries, 10, "레시피·미니게임",
                "레시피 제작|재료 선택|성공|실패|신규 레시피 학습|히든 레시피 조건|레시피 저장|팝업스토어 6단계|손님 주문|재료 선택|포장|배달|점수|단계별 목표 게이지|타이머 종료|포기·계속하기|정상 결과|포기 결과|나가기|재진입|영업권 안전성|보상 중복 지급 차단");
            Add(entries, 11, "메인 UI 전체",
                "상점|가챠|도감|할 일 목록|우편함|출석|설정|재화 HUD|층 이동|메뉴 열기·닫기|빠른 반복 터치|버튼 연타|화면 전환|중복 팝업|숨은 Canvas Raycast|닫기 후 입력 복구|카메라 드래그|버튼 효과음|해상도별 UI 배치");
            Add(entries, 12, "퀘스트·튜토리얼·보상",
                "신규 계정 튜토리얼|주요 퀘스트|퀘스트 완료|보상 수령|중복 수령 차단|출석 보상|우편 수령|지급 실패|저장 실패|재접속|튜토리얼 중 UI 종료|단계 순서 오류|튜토리얼 대상 버튼 누락|진행 상태 복구");
            Add(entries, 13, "메모리 전용 경제·저장·서버 실패 모의검사",
                "가짜 코인|가짜 다이아|가짜 토큰|가짜 영업권|구매·교환 원자성|저장 성공|저장 실패|지연 응답|중복 응답|역순 응답|요청 타임아웃|계정 전환 상황 모의|중복 보상 차단|결과 재처리|재접속 상태 복구");
            Add(entries, 14, "성능·안정성",
                "장시간 반복|오브젝트 수 누적|메모리 증가|관리 힙 할당|GC 발생|이벤트 구독 누적|UI 객체 잔류|오디오 동시 재생|객체 풀 반환|잘못된 Sprite 참조|누락 Prefab·GUID|비정상 Console 로그|입력 차단 고착|장시간 AI 업무 고착|화면 전환 후 상태 불일치");

            QAIsolatedScenarios.Configure(entries);
            entries.Add(new QAScenarioDefinition
            {
                Id = "stage1.memory.observe",
                GroupId = "01",
                GroupName = "일반층 기본 플레이",
                Name = "원본 Stage1 · PlayerLoop 상태 관찰",
                Description = "기존 Manual Play (Original)로 시작한 SDK 비연결 메모리 검수에 부착합니다. 실제 5개 PlayerLoop 프레임에서 손님 대기열 중복·인원 합계와 테이블 점유·주문 소유권을 관찰합니다. 조작·AI 업무 완주·화면 이동 검사는 포함하지 않습니다.",
                Environment = QAEnvironment.Stage1MemoryPlay,
                SupportReason = "연결 · 읽기 전용 관찰; 물리·PlayerLoop 타이밍의 완전한 재현은 보장하지 않습니다.",
                IterationUnit = "실제 PlayerLoop 5프레임 상태 관찰 (5초 제한)",
                MaxIterations = 1000,
                SupportedModes = QAMode.Normal,
                AdapterKey = "stage1.memory.observe"
            });
            return entries.AsReadOnly();
        }

        private static void Add(List<QAScenarioDefinition> entries, int group, string groupName, string labels)
        {
            string[] names = labels.Split('|');
            for (int i = 0; i < names.Length; i++)
            {
                entries.Add(new QAScenarioDefinition
                {
                    Id = "g" + group.ToString("00") + "." + (i + 1).ToString("00"),
                    GroupId = group.ToString("00"),
                    GroupName = groupName,
                    Name = names[i],
                    Description = "요청된 검사 항목입니다. 연결된 어댑터가 없는 항목은 실행하지 않습니다.",
                    Environment = QAEnvironment.Isolated,
                    SupportReason = "미연결 — 안전한 자동 검사 어댑터와 관찰 규칙이 아직 없습니다.",
                    IterationUnit = "미지원",
                    MaxIterations = 100,
                    SupportedModes = 0,
                    AdapterKey = null
                });
            }
        }
    }
}
#endif
