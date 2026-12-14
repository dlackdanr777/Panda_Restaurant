using System.Collections.Generic;
using UnityEngine;


public class KitchenSystem : MonoBehaviour
{
    [Header("Components")]
    [SerializeField] private KitchenUtensilGroup[] _kitchenUtensilGroups;


    private Dictionary<ERestaurantFloorType, KitchenUtensilGroup> _kitchenUtensilGroupDic = new Dictionary<ERestaurantFloorType, KitchenUtensilGroup>();


    private void Awake()
    {   
        for (int i = 0, cnt = _kitchenUtensilGroups.Length; i < cnt; ++i)
        {
            KitchenUtensilGroup group = _kitchenUtensilGroups[i];

            if(_kitchenUtensilGroupDic.ContainsKey(group.FloorType))
            {
                DebugLog.LogError("해당 타입이 이미 등록되어 있습니다: " + group.name + "("+ group.FloorType + ")");
                continue;
            }

            group.Init();
            _kitchenUtensilGroupDic.Add(group.FloorType, group);
        }
    }


    internal bool TryGetOrderKitchen(ERestaurantFloorType floorType, out KitchenUtensilGroup group)
    {
        return _kitchenUtensilGroupDic.TryGetValue(floorType, out group) && group != null
            && group.FloorType == floorType && group.IsOrderKitchenReady
            && UserInfo.IsFloorValid(UserInfo.CurrentStage, floorType);
    }

    public void EqueueFood(ERestaurantFloorType floorType, CookingData foodData)
    {
        if (!_kitchenUtensilGroupDic.TryGetValue(floorType, out KitchenUtensilGroup group))
        {
            DebugLog.LogError("해당 타입은 없는 타입입니다: " + floorType);
            return;
        }

        group.EqueueFood(foodData);
    }

    public List<KitchenBurnerData> GetCookingBurnerDataList(ERestaurantFloorType floorType)
    {
        return _kitchenUtensilGroupDic[floorType].GetCookingBurnerDataList();
    }

    internal void FillCookingBurners(ERestaurantFloorType floorType, List<KitchenBurnerData> burners)
        => _kitchenUtensilGroupDic[floorType].FillCookingBurners(burners);

    public SinkKitchenUtensil GetSinkKitchenUtensil(ERestaurantFloorType floorType)
    {
        return _kitchenUtensilGroupDic[floorType].GetSinkKitchenUtensil();
    }

    public CookingRemainingTimeReductionBatchResult ApplyGlobalRemainingCookingTimeReduction(
        float reductionPercent)
    {
        CookingRemainingTimeReductionBatchResult result = default;
        result = ApplyRemainingCookingTimeReductionForFloor(
            result,
            ERestaurantFloorType.Floor1,
            reductionPercent);
        result = ApplyRemainingCookingTimeReductionForFloor(
            result,
            ERestaurantFloorType.Floor2,
            reductionPercent);
        return result;
    }

    private CookingRemainingTimeReductionBatchResult ApplyRemainingCookingTimeReductionForFloor(
        CookingRemainingTimeReductionBatchResult current,
        ERestaurantFloorType floorType,
        float reductionPercent)
    {
        KitchenUtensilGroup group;
        if (!UserInfo.IsFloorValid(UserInfo.CurrentStage, floorType)
            || !_kitchenUtensilGroupDic.TryGetValue(floorType, out group)
            || group == null)
        {
            return current;
        }

        return current.Add(
            group.ApplyRemainingCookingTimeReductionToActiveBurners(reductionPercent));
    }

    public Vector3 GetStaffPos(ERestaurantFloorType floorType, EquipStaffType type)
    {
        return _kitchenUtensilGroupDic[floorType].GetStaffPos(type);
    }

    public Vector3 GetDoorPos(Vector3 pos)
    {
        foreach (KitchenUtensilGroup group in _kitchenUtensilGroupDic.Values)
        {
            Vector3 doorPos = group.GetDoorPos(pos);
            if (doorPos == Vector3.zero)
                continue;

            return doorPos;
        }

        DebugLog.LogError("해당 위치값에 맞는 문 위치값이 없습니다: " + pos);
        return Vector3.zero;
    }
}
