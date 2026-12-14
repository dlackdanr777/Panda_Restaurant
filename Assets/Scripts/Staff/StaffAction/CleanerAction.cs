using Muks.Tween;
using Unity.Profiling;
using UnityEngine;

public class CleanerAction : IStaffAction
{
    private static readonly ProfilerMarker SearchMarker = new ProfilerMarker("CleanerAction.FindTarget");
    private readonly System.Func<RestaurantType, Vector3, Vector3> _doorPosition;
    private const float _duration = 1f;

    private TableManager _tableManager;
    private bool _isUsed = false;
    private bool _isNoAction;
    private float _time;
    private float _durationMul;
    private TweenWait _tweenData;
    private Vector3 _cleanerPos;
    private StaffCleaner _cleaner;


    public CleanerAction(Staff staff, TableManager tableManager)
    {
        _cleaner = (StaffCleaner)staff;

        _tableManager = tableManager;
        _doorPosition = tableManager.GetDoorPos;
        _isUsed = false;
        _isNoAction = false;
        _time = 0;
        _cleanerPos = _tableManager.GetStaffPos(staff.EquipFloorType, EquipStaffType.Cleaner);
        staff.transform.position = _cleanerPos;

        _durationMul = 6f / staff.StaffData.GetSpeed(staff.Level);

        staff.SetAlpha(1);

        _cleaner.OnLevelUpEventHandler += OnLevelUpEvent;
    }

    public void Destructor()
    {
        _cleaner.OnLevelUpEventHandler -= OnLevelUpEvent;
        _tweenData?.TweenStop();
    }

    public void PerformAction(Staff staff)
    {
        if (_isUsed)
            return;

        float speedMul = staff.SpeedMul;

        if (_time < _duration * _durationMul)
        {
            _time += Time.deltaTime * speedMul;
            return;
        }

        _isUsed = true;

        DropGarbageArea garbage;
        DropCoinArea coin;
        TableData table;
        CleanerTarget target;
        using (SearchMarker.Auto())
        {
            Vector3 position = staff.transform.position;
            var floor = staff.EquipFloorType;
            garbage = _tableManager.GetMinDistanceGarbageArea(floor, position);
            coin = _tableManager.GetMinDistanceCoinArea(floor, position);
            table = _tableManager.FindCleanableTable(position, floor);
            target = UserInfo.IsTutorialStart ? CleanerTarget.None : CleanerTargetSelection.Choose(
                position, garbage != null ? garbage.transform.position : (Vector3?)null,
                coin != null ? coin.transform.position : (Vector3?)null,
                table != null ? table.transform.position : (Vector3?)null, _doorPosition);
        }

        switch (target)
        {
            case CleanerTarget.Garbage:
                CleanGarbageAction(staff, garbage);
                break;
            case CleanerTarget.Coin:
                GiveCoinAction(staff, coin);
                break;
            case CleanerTarget.Table:
                CleanTableAction(staff, table);
                break;
            default:
                ResetStaffState(staff);
                break;
        }
    }


    private void ResetStaffState(Staff staff)
    {
        _isUsed = false;
        _time = 0;

        if (_isNoAction)
            return;

        _isNoAction = true;
        if (Vector2.Distance(staff.transform.position, _cleanerPos) > 0.1f)
            staff.Move(_cleanerPos, -1);
    }


    private void CleanGarbageAction(Staff staff, DropGarbageArea area)
    {
        float speedMul = staff.SpeedMul;
        _isNoAction = false;
        staff.Move(area.transform.position, 0, () =>
        {
            if (UserInfo.IsTutorialStart|| area.Count <= 0)
            {
                ResetStaffState(staff);
                return;
            }

            staff.SetStaffState(EStaffState.Action);
            _tweenData = Tween.Wait((_duration * _durationMul) / speedMul, () =>
            {
                area.CleanGarbage();
                _tweenData = Tween.Wait((_duration * _durationMul) / speedMul, () =>
                {
                    staff.SetStaffState(EStaffState.None);
                    _isUsed = false;
                    _time = 0;
                });
            });
        });
    }

    private void GiveCoinAction(Staff staff, DropCoinArea area)
    {
        float speedMul = staff.SpeedMul;
        _isNoAction = false;
        staff.Move(area.transform.position, 0, () =>
        {
            if (UserInfo.IsTutorialStart || area.Count <= 0)
            {
                ResetStaffState(staff);
                return;
            }

            staff.SetStaffState(EStaffState.Action);
            _tweenData = Tween.Wait((_duration * _durationMul) / speedMul, () =>
            {
                area.GiveCoin();
                _tweenData = Tween.Wait((_duration * _durationMul) / speedMul, () =>
                {
                    staff.SetStaffState(EStaffState.None);
                    _isUsed = false;
                    _time = 0;
                });
            });
        });
    }


    private void CleanTableAction(Staff staff, TableData data)
    {
        object cleaningCycle = data.CleaningCycle;
        long lifetime = staff.WorkLifetime;
        var floor = staff.EquipFloorType;
        float speedMul = staff.SpeedMul;
        _isNoAction = false;
        staff.Move(data.transform.position, 0, () =>
        {
            if (!staff.IsWorkCurrent(this, lifetime, floor)) return;
            if (UserInfo.IsTutorialStart || data.TableState != ETableState.NeedCleaning)
            {
                ResetStaffState(staff);
                return;
            }

            staff.SetStaffState(EStaffState.Action);
            _tweenData = Tween.Wait((_duration * _durationMul) / speedMul, () =>
            {
                if (!staff.IsWorkCurrent(this, lifetime, floor)) return;
                data.TableFurniture.OnCleanAction(cleaningCycle);
                if (!staff.IsWorkCurrent(this, lifetime, floor)) return;
                _tweenData = Tween.Wait((_duration * _durationMul) / speedMul, () =>
                {
                    if (!staff.IsWorkCurrent(this, lifetime, floor)) return;
                    staff.SetStaffState(EStaffState.None);
                    _isUsed = false;
                    _time = 0;
                });
            });
        });
    }

    private void OnLevelUpEvent()
    {
        if(_cleaner == null)
            return;

        _durationMul = 6f / _cleaner.StaffData.GetSpeed(_cleaner.Level);
    }
}

internal enum CleanerTarget { None, Garbage, Coin, Table }

internal static class CleanerTargetSelection
{
    internal static CleanerTarget Choose(Vector3 staff, Vector3? garbage, Vector3? coin, Vector3? table,
        System.Func<RestaurantType, Vector3, Vector3> doorPosition)
    {
        const float tolerance = 1f;
        float YDistance(Vector3? position) => position.HasValue
            ? Mathf.Abs(position.Value.y - staff.y) : float.PositiveInfinity;

        float garbageY = YDistance(garbage);
        float coinY = YDistance(coin);
        float tableY = YDistance(table);
        float minY = Mathf.Min(garbageY, Mathf.Min(coinY, tableY));
        bool nearby = minY <= tolerance;
        CleanerTarget best = CleanerTarget.None;
        float bestDistance = float.PositiveInfinity;

        void Consider(CleanerTarget target, Vector3? candidate, float y)
        {
            if (!candidate.HasValue || (nearby ? y : Mathf.Abs(y - minY)) > tolerance) return;
            Vector3 position = candidate.Value;
            float distance = nearby ? Mathf.Abs(position.x - staff.x)
                : Vector3.Distance(doorPosition(RestaurantType.Hall, position), position);
            // Keep the first registered target on equal distances.
            if (best != CleanerTarget.None && distance.CompareTo(bestDistance) >= 0) return;
            best = target;
            bestDistance = distance;
        }

        Consider(CleanerTarget.Garbage, garbage, garbageY);
        Consider(CleanerTarget.Coin, coin, coinY);
        Consider(CleanerTarget.Table, table, tableY);
        return best;
    }
}
