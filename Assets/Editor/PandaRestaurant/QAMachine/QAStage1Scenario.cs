#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PandaRestaurant.Editor.QAMachine
{
    /// <summary>Samples an already-running original memory Play. Does not own its lifecycle or inject gameplay.</summary>
    internal static class QAStage1Scenario
    {
        internal static IEnumerator Execute(QAIterationContext context)
        {
            context.Components = "CustomerPartyStage1Preview, CustomerPartyOwnedMemory, CustomerController, TableData";
            if (!QAExecutionSafety.CanRun(true, out string reason))
            {
                context.Mark(QAStatus.BLOCKED, reason, "환경 문제");
                yield break;
            }
            if (!QAExecutionSafety.TryGetMemorySession(out CustomerPartyOwnedMemory expectedMemory, out reason))
            {
                context.Mark(QAStatus.BLOCKED, reason, "환경 문제");
                yield break;
            }
            var scene = SceneManager.GetSceneByPath(CustomerPartyStage1Preview.ScenePath);
            var controllers = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<CustomerController>(true)).ToArray();
            if (controllers.Length != 1)
            {
                context.Mark(QAStatus.INCONCLUSIVE, "Stage1의 단일 CustomerController를 확인할 수 없습니다.", "환경 문제");
                yield break;
            }
            CustomerController controller = controllers[0];
            int lastFrame = Time.frameCount;
            int samples = 0, observedParties = 0, observedOccupiedTables = 0;
            double deadline = EditorApplication.timeSinceStartup + 5;
            context.Record("원본 메모리 Play 관찰 시작", "seed=" + context.Seed,
                "서로 다른 실제 PlayerLoop 5프레임에서 불변식 표본 관찰",
                "게임 입력/시간/난수/손님/직원 상태 주입 없음. 물리·PlayerLoop·사용자 입력은 시드로 재현 보장 불가.");
            while (samples < 5)
            {
                yield return null;
                if (!QAExecutionSafety.CanRun(true, out reason))
                {
                    context.Mark(QAStatus.BLOCKED, reason, "환경 문제");
                    yield break;
                }
                if (!QAExecutionSafety.TryGetMemorySession(out CustomerPartyOwnedMemory currentMemory, out reason)
                    || !ReferenceEquals(expectedMemory, currentMemory))
                {
                    context.Mark(QAStatus.BLOCKED, reason ?? "관찰 중 메모리 세션 소유자가 변경되었습니다.", "환경 문제");
                    yield break;
                }
                if (EditorApplication.timeSinceStartup > deadline)
                {
                    context.Mark(QAStatus.INCONCLUSIVE, "5초 안에 실제 PlayerLoop 5프레임을 관찰하지 못했습니다.", "환경 문제");
                    yield break;
                }
                if (Time.frameCount == lastFrame) continue;
                lastFrame = Time.frameCount;
                if (controller == null || !scene.IsValid() || !scene.isLoaded)
                {
                    context.Mark(QAStatus.BLOCKED, "관찰 중 원본 Stage1 실행 환경이 해제되었습니다.", "환경 문제");
                    yield break;
                }
                samples++;
                // Do not read IsActive / CurrentTable / CurrentParty / OccupantCount / WaitCount:
                // those seemingly read-only getters can end stale gameplay ownership.
                var waiting = controller.WaitingParties.ToArray();
                context.Check(controller.Count >= waiting.Length, "대기열 예약 수 >= 생성된 일행 수",
                    ">= " + waiting.Length, controller.Count.ToString());
                context.Check(controller.WaitingPersonCount == waiting.Sum(party => party.Members.Count),
                    "대기 인원 합계 일치", waiting.Sum(party => party.Members.Count).ToString(), controller.WaitingPersonCount.ToString());
                context.Check(waiting.Distinct().Count() == waiting.Length, "동일 일행의 대기열 중복 없음",
                    waiting.Length.ToString(), waiting.Distinct().Count().ToString());
                var waitingMembers = new HashSet<NormalCustomer>();
                foreach (var party in waiting)
                {
                    observedParties++;
                    context.Check(party.Members.Count >= 1 && party.Members.Count <= 2,
                        "대기 일행 인원 범위", "1 또는 2", party.Members.Count.ToString());
                    foreach (var member in party.Members)
                    {
                        context.Check(member != null && ReferenceEquals(member.Party, party),
                            "대기 멤버 소유 일행 일치", "same party", member == null ? "null member" : "same=" + ReferenceEquals(member.Party, party));
                        if (member == null) continue;
                        context.Check(member.Customer != null && waitingMembers.Add(member.Customer),
                            "대기열 손님 객체 중복/유실 없음", "non-null unique customer",
                            member.Customer == null ? "null" : "customer instance=" + member.Customer.GetInstanceID());
                    }
                }
                int occupied = 0;
                var tableParties = new HashSet<CustomerVisitParty>();
                var tables = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<TableData>(true));
                foreach (var table in tables)
                {
                    var use = table.CurrentUse;
                    if (use == null) continue;
                    occupied++;
                    string tableLabel = table.FloorType + "/" + table.TableType;
                    context.Check(ReferenceEquals(use.Table, table), "테이블 점유 소유권 일치",
                        "same table", tableLabel + ": same=" + ReferenceEquals(use.Table, table));
                    context.Check(use.Party != null && ReferenceEquals(use.Party.CurrentUse, use),
                        "일행 점유 소유권 일치", "same use", tableLabel + ": party/use reference match="
                        + (use.Party != null && ReferenceEquals(use.Party.CurrentUse, use)));
                    if (use.Party == null) continue;
                    context.Check(tableParties.Add(use.Party), "동일 일행의 복수 테이블 점유 없음",
                        "unique table per party", tableLabel);
                    var batch = use.Orders;
                    if (batch == null) continue;
                    context.Check(ReferenceEquals(batch.Use, use), "주문 묶음 점유 소유권 일치", "same use",
                        tableLabel + ": same=" + ReferenceEquals(batch.Use, use));
                    context.Check(batch.Orders.All(order => order != null && ReferenceEquals(order.Batch, batch)),
                        "주문별 묶음 소유권 일치", "all orders reference current batch", tableLabel + ": orders=" + batch.Orders.Count);
                    var members = batch.Orders.Where(order => order != null).Select(order => order.Member).ToArray();
                    context.Check(members.All(member => member != null) && members.Distinct().Count() == members.Length,
                        "같은 주문 묶음에 멤버 중복 없음", "unique non-null member per order", tableLabel + ": orders=" + members.Length);
                }
                observedOccupiedTables += occupied;
                context.Record("PlayerLoop 표본", "sample=" + samples + "; frame=" + lastFrame,
                    "순수 참조 불변식", "waitingParties=" + waiting.Length + "; occupiedTables=" + occupied);
                if (context.Status == QAStatus.FAIL) yield break;
            }
            // Preserve a Console/budget anomaly recorded by the controller between PlayerLoop samples.
            if (context.Status != QAStatus.PASS) yield break;
            if (observedParties == 0 && observedOccupiedTables == 0)
                context.Mark(QAStatus.INCONCLUSIVE, "PlayerLoop 5프레임 진행 확인. 손님/점유 테이블이 없어 해당 행동 불변식은 미검증.", "미확정");
            else
                context.Mark(QAStatus.PASS, "PlayerLoop 5프레임 표본의 대기열·점유·주문 참조 불변식 충족. AI 완주/이동/화면 전환/거래는 미검증.");
        }
    }
}
#endif
