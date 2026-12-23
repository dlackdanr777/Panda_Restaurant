#if PANDA_QA_PLAYER && !UNITY_EDITOR
using System;
using Newtonsoft.Json.Linq;

public static partial class UserInfo
{
#if PANDA_QA_EXPERIMENTAL_ACTIONS
    internal static bool QaRawStaffSlotCanAssign(EStage stage, ERestaurantFloorType floor, EquipStaffType role, StaffData staff)
    {
        return stage >= EStage.Stage1 && stage < EStage.Length && _stageInfos != null &&
            (int)stage < _stageInfos.Length && _stageInfos[(int)stage] != null &&
            _stageInfos[(int)stage].QaRawStaffSlotCanAssign(floor, role, staff);
    }
#endif
    // Persisted fields only; not a snapshot of live Unity objects or animations.
    internal static JObject QaSlotStageValues(EStage stage)
    {
        if (stage < EStage.Stage1 || stage >= EStage.Length || _stageInfos == null
            || _stageInfos[(int)stage] == null || !_stageInfos[(int)stage].WaitingParties.CanSave)
            throw new InvalidOperationException("Stage or waiting data is not available for a complete slot.");
        return PlayerApParamObject(_stageInfos[(int)stage].SaveData().GetParam(true));
    }
#if PANDA_QA_REPLAY_DIAGNOSTICS
    // Diagnostic projection only. The complete-slot accessor above retains its CanSave guard.
    internal static JObject QaStageValuesForObservation(EStage stage, out string waitingStatus)
    {
        if (stage < EStage.Stage1 || stage >= EStage.Length || _stageInfos == null
            || _stageInfos[(int)stage] == null || _stageInfos[(int)stage].WaitingParties == null)
            throw new InvalidOperationException("Stage observation is not available.");
        var waiting = _stageInfos[(int)stage].WaitingParties;
        waitingStatus = waiting.IsProtected ? "PROTECTED" : waiting.NeedsValidation ? "PENDING_RUNTIME_VALIDATION" : "AVAILABLE";
        // Existing partial projection omits BOTH waiting fields while CanSave is false; no validation or save occurs.
        return PlayerApParamObject(_stageInfos[(int)stage].SaveData().GetParam(true));
    }
#endif
}
#endif
