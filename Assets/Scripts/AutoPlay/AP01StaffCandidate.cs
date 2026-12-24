#if PANDA_QA_PLAYER && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using Muks.BackEnd;

namespace PandaRestaurant.Editor.QAMachine.AutoPlay
{
    // Closed internal candidate: no policy, command-line argument or user UI
    // calls this class. It delegates mutations to the actual game methods.
    internal static class AP01StaffCandidate
    {
        internal sealed class Result
        {
            internal string Status, Detail, StaffId, StaffName;
            internal int BeforeLevel, AfterLevel;
            internal long BeforeGold, AfterGold, ExpectedGoldCost;
        }

        private static bool Ready(AP01PlayerStage1Bridge bridge) => bridge != null &&
            bridge.IsExactOwnedSession() && Math.Abs(UnityEngine.Time.timeScale - 1f) <= 0.0001f && UserInfo.CurrentStage == EStage.Stage1 &&
            UserInfo.IsFirstTutorialClear && !UserInfo.IsTutorialStart;

        private static StaffData OwnedStaff(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            List<StaffData> owned = UserInfo.GetGiveStaffDataList(EStage.Stage1);
            if (owned == null) return null;
            StaffData match = null;
            foreach (var item in owned)
            {
                if (item == null || !string.Equals(item.Id, id, StringComparison.Ordinal)) continue;
                if (match != null) return null;
                match = item;
            }
            return match;
        }

        internal static Result TryGrantCurrentQuestStaff(AP01PlayerStage1Bridge bridge, string questId, string id)
        {
            var result = new Result { Status = "REJECTED", StaffId = id };
            bool requested = false;
            try
            {
                if (!Ready(bridge)) { result.Detail = "Owned Stage1 session is unavailable."; return result; }
                var backend = Muks.BackEnd.BackendManager.Instance;
                if (backend == null || !backend.QaStageSaveQueuesIdle || backend.CurrentGameDataSaveCoordinator == null ||
                    !backend.CurrentGameDataSaveCoordinator.CanStartPurchase || backend.StaffRuntime.Mode != StaffAccountRuntimeMode.Common ||
                    !backend.TryGetCurrentQuestStaffOffer(out var offer, out string error) ||
                    !string.Equals(offer.QuestId, questId, StringComparison.Ordinal) || !string.Equals(offer.StaffId, id, StringComparison.Ordinal) ||
                    UserInfo.IsGiveStaff(EStage.Stage1, id))
                { result.Detail = "The current real quest staff offer is unavailable or changed."; return result; }
                result.StaffName = offer.StaffData.Name;
                result.BeforeGold = UserInfo.Money;
                int beforeDiamonds = UserInfo.Dia;
                if (!Ready(bridge)) { result.Detail = "Owner changed before current quest grant."; return result; }
                requested = true;
                bool accepted = backend.TryStartQuestStaffGrant(out var operation, out error);
                result.AfterGold = UserInfo.Money;
                bool complete = accepted && operation != null && operation.LocalCompleted && operation.CompletionCount == 1 &&
                    operation.Request != null && operation.Request.Status == GameDataSaveRequestStatus.SuccessConfirmed &&
                    operation.QuestId == questId && operation.Before.RequiredStaffId == id &&
                    operation.DiamondCost == 0 && ReferenceEquals(backend.LastCompletedQuestStaffGrant, operation) &&
                    UserInfo.IsGiveStaff(EStage.Stage1, id) && UserInfo.GetStaffLevel(EStage.Stage1, id) == 1 &&
                    result.AfterGold == result.BeforeGold && UserInfo.Dia == beforeDiamonds && Ready(bridge);
                result.Status = complete ? "OBSERVED_GRANTED" : "UNCONFIRMED";
                result.AfterLevel = complete ? UserInfo.GetStaffLevel(EStage.Stage1, id) : 0;
                result.Detail = "Existing current-quest offer and save receipt used; request=" + operation?.Request?.Status +
                    "; completed=" + operation?.LocalCompleted + "; count=" + operation?.CompletionCount +
                    "; grant mask=" + operation?.GrantedMask + "; Gold=" + result.BeforeGold + "→" + result.AfterGold +
                    "; no random draw, price override, currency grant or quest reward claim; notification=" + operation?.NotificationError;
            }
            catch (Exception ex) { result.Status = requested ? "UNCONFIRMED" : "REJECTED"; result.Detail = ex.GetType().Name; }
            return result;
        }

        internal static Result TryEquip(AP01PlayerStage1Bridge bridge, string id, EquipStaffType role)
        {
            var result = new Result { Status = "REJECTED", StaffId = id };
            bool requested = false;
            try
            {
                if (!Ready(bridge)) { result.Detail = "Owned Stage1 session is unavailable."; return result; }
                var staff = OwnedStaff(id);
                if (staff == null || !UserInfo.IsGiveStaff(EStage.Stage1, staff) ||
                    (int)role < 0 || (int)role >= (int)EquipStaffType.Length ||
                    (staff.FloorType != ERestaurantFloorType.None && staff.FloorType != ERestaurantFloorType.Floor1) ||
                    !UserInfo.IsFloorValid(EStage.Stage1, ERestaurantFloorType.Floor1) ||
                    UserInfo.IsEquipStaff(EStage.Stage1, staff) ||
                    UserInfo.GetEquipStaff(EStage.Stage1, ERestaurantFloorType.Floor1, role) != null ||
                    !StaffDataManager.Instance.GetEquipStaffTypeList(staff).Contains(role))
                { result.Detail = "Owned staff, empty compatible role or unlocked floor was not confirmed."; return result; }
                result.StaffName = staff.Name;
                if (!Ready(bridge)) { result.Detail = "Owner changed before equip."; return result; }
#if PANDA_QA_EXPERIMENTAL_ACTIONS
                // The public accessor can hide an existing raw assignment.
                // Never replace that state based on the filtered view alone.
                if (!UserInfo.QaRawStaffSlotCanAssign(EStage.Stage1, ERestaurantFloorType.Floor1, role, staff))
                { result.Detail = "Underlying staff assignment is occupied or unconfirmed."; return result; }
#endif
                requested = true;
                UserInfo.SetEquipStaff(EStage.Stage1, ERestaurantFloorType.Floor1, role, staff);
                result.Status = ReferenceEquals(UserInfo.GetEquipStaff(EStage.Stage1, ERestaurantFloorType.Floor1, role), staff)
                    ? "OBSERVED_EQUIPPED" : "UNCONFIRMED";
                result.Detail = "Actual game equip event requested; staff action and persistence need separate observation.";
            }
            catch (Exception ex) { result.Status = requested ? "UNCONFIRMED" : "REJECTED"; result.Detail = ex.GetType().Name; }
            return result;
        }

        internal static Result TryUpgradeGold(AP01PlayerStage1Bridge bridge, string id)
        {
            var result = new Result { Status = "REJECTED", StaffId = id };
            bool requested = false;
            try
            {
                if (!Ready(bridge)) { result.Detail = "Owned Stage1 session is unavailable."; return result; }
                var staff = OwnedStaff(id);
                if (staff == null || !UserInfo.IsGiveStaff(EStage.Stage1, staff) || !UserInfo.CanUpgradeStaff(EStage.Stage1, staff))
                { result.Detail = "Owned upgradable staff was not confirmed."; return result; }
                result.StaffName = staff.Name;
                result.BeforeLevel = UserInfo.GetStaffLevel(EStage.Stage1, staff);
                var cost = staff.GetUpgradeMoneyData(result.BeforeLevel);
                int requiredScore = staff.GetUpgradeMinScore(result.BeforeLevel);
                result.BeforeGold = UserInfo.Money;
                if (cost == null || cost.MoneyType != MoneyType.Gold || cost.Price < 0 ||
                    !UserInfo.IsScoreValid(requiredScore) || !UserInfo.IsMoneyValid(cost.Price))
                { result.Detail = "Actual Gold cost or score condition was not met; no resource was granted."; return result; }
                result.ExpectedGoldCost = cost.Price;
                if (!Ready(bridge)) { result.Detail = "Owner changed before upgrade."; return result; }
                requested = true;
                bool accepted = AP01PlayerGoldLedger.ObserveStaffUpgrade(staff.Id, result.BeforeLevel, cost.Price,
                    () => UserInfo.UpgradeStaff(EStage.Stage1, staff));
                result.AfterLevel = UserInfo.GetStaffLevel(EStage.Stage1, staff);
                result.AfterGold = UserInfo.Money;
                result.Status = accepted && result.AfterLevel == result.BeforeLevel + 1 &&
                    result.AfterGold == result.BeforeGold - result.ExpectedGoldCost ? "OBSERVED_UPGRADE" : "UNCONFIRMED";
                result.Detail = "Actual game upgrade requested; complete ledger attribution and persistence need separate verification.";
            }
            catch (Exception ex) { result.Status = requested ? "UNCONFIRMED" : "REJECTED"; result.Detail = ex.GetType().Name; }
            return result;
        }
    }
}
#endif
