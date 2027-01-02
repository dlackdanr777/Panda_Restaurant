using System;
using UnityEngine;

public class TableFurniture : Furniture
{
    public event Action OnTouchEventHandler;
    [Space]
    [Header("Table Furniture")]
    [SerializeField] private Sprite _defalutLeftChairSprite;
    [SerializeField] private Sprite _defalutRightChairSprite;
    [SerializeField] private SpriteRenderer _leftChairSpriteRenderer;
    [SerializeField] private SpriteRenderer _rightChairSpriteRenderer;
    [SerializeField] private SpriteRenderer _leftChairArmrestSpriteRenderer;
    [SerializeField] private SpriteRenderer _rightChairArmrestSpriteRenderer;
    [SerializeField] private PointerDownSpriteRenderer _pointerDownSpriteRenderer;
    [SerializeField] private SpriteRenderer _bowlRenderer;

    [Space]
    [Header("Sounds")]
    [SerializeField] private AudioClip _cleanSound;

    private TableFurnitureData _tableFurnitureData;
    private TableData _tableData;
    private SaveTableData _saveTableData;
    private bool _cleaningCommit;
    private EStage _boundStage;
    private bool IsCleaningBindingCurrent => UserInfo.CurrentStage == _boundStage && _saveTableData != null && _tableData != null
        && ReferenceEquals(UserInfo.GetTableData(_boundStage, _floor, _tableData.TableType), _saveTableData);
    internal bool CanClean => IsCleaningBindingCurrent && !_cleaningCommit && _tableData != null && _saveTableData != null
        && _tableData.TableState == ETableState.NeedCleaning
        && (_saveTableData.CleaningBowlProcessed || UserInfo.GetBowlAddEnabled(UserInfo.CurrentStage, _floor));

    internal void BeginPartyCleaning(TableUseIdentity use)
    {
        if (_cleaningCommit || !IsCleaningBindingCurrent || !use.IsPartyCurrent(_tableData)) return;
        _cleaningCommit = true;
        try
        {
            _saveTableData.SetNeedCleaning(true);
            try { _tableData.TableState = ETableState.NeedCleaning; }
            catch (Exception error) { _tableData.LastServiceDiagnostic = error.ToString(); }
            if (IsCleaningBindingCurrent && use.IsPartyCurrent(_tableData)) UserInfo.TryProcessCleaningBowl(_boundStage, _floor, _tableData.TableType, _saveTableData);
        }
        finally { _cleaningCommit = false; }
    }

    private bool CompleteCleaning(object expected)
    {
        if (!CanClean || (expected != null && !ReferenceEquals(expected, _tableData.CleaningCycle))) return false;
        _cleaningCommit = true;
        try
        {
            if (!_saveTableData.CleaningBowlProcessed)
            {
                try { UserInfo.TryProcessCleaningBowl(_boundStage, _floor, _tableData.TableType, _saveTableData); }
                catch (Exception error) { _tableData.LastServiceDiagnostic = error.ToString(); }
                if (!_saveTableData.CleaningBowlProcessed) return false;
            }
            if (!IsCleaningBindingCurrent) return false;
            _saveTableData.SetNeedCleaning(false);
            try { _tableData.TableState = ETableState.Empty; }
            catch (Exception error) { _tableData.LastServiceDiagnostic = error.ToString(); }
            return true;
        }
        finally { _cleaningCommit = false; }
    }

    internal ETableState AvailableTableState => _saveTableData != null && _saveTableData.NeedCleaning
        ? ETableState.NeedCleaning : ETableState.Empty;

    public override void Init(TableManager manager, ERestaurantFloorType floor)
    {
        base.Init(manager, floor);
        manager.OnTableUpdateHandler += OnTableUpdateEvent;
        _pointerDownSpriteRenderer.AddEvent(OnTouchEvent);
    }


    public void SetTableData(TableData data, SaveTableData saveData)
    {
        _boundStage = UserInfo.CurrentStage;
        _tableData = data;
        _saveTableData = saveData;
        _tableData.TableFurniture = this;
        _saveTableData.SetNeedCleaning(_tableData.TableState == ETableState.NeedCleaning);
    }


    private void OnTableUpdateEvent()
    {
        if (_tableData == null)
        {
            DebugLog.LogError("테이블 데이터가 없습니다.");
            return;
        }

        if(_tableFurnitureData == null && _type != FurnitureType.Table1)
        {
            DebugLog.Log("현재 장착되어있는 가구 데이터가 없습니다.");
            _bowlRenderer.gameObject.SetActive(false);
            return;
        }

        // An unavailable slot retains its saved cleaning cycle for later re-equipping.
        if (_tableData.TableState == ETableState.DontUse)
        { _bowlRenderer.gameObject.SetActive(false); return; }

        if (_tableData.TableState == ETableState.NeedCleaning)
        {
            _bowlRenderer.gameObject.SetActive(true);
            _saveTableData.SetNeedCleaning(true);
        }

        else
        {
            _bowlRenderer.gameObject.SetActive(false);
            _saveTableData.SetNeedCleaning(false);
        }
    }


    public override void SetFurnitureData(FurnitureData data)
    {
        if (data == null)
        {
            _tableFurnitureData = null;

            if (_defalutSprite == null)
            {
                _spriteRenderer.gameObject.SetActive(false);
                _leftChairSpriteRenderer.gameObject.SetActive(false);
                _rightChairSpriteRenderer.gameObject.SetActive(false);
                _leftChairArmrestSpriteRenderer.gameObject.SetActive(false);
                _rightChairArmrestSpriteRenderer.gameObject.SetActive(false);
            }

            else
            {
                _spriteRenderer.sprite = _defalutSprite;
                _leftChairSpriteRenderer.sprite = _defalutLeftChairSprite;
                _rightChairSpriteRenderer.sprite = _defalutRightChairSprite;
                _leftChairArmrestSpriteRenderer.sprite = null;
                _rightChairArmrestSpriteRenderer.sprite = null;
                SetRendererScale();
            }

            return;
        }

        if(!(data is TableFurnitureData))
        {
            DebugLog.LogError("TableFurniture 컴포넌트에선 TableFurnitureData만 사용할 수 있습니다.");
            return;
        }

        _tableFurnitureData = (TableFurnitureData)data;

        _spriteRenderer.gameObject.SetActive(true);
        _leftChairSpriteRenderer.gameObject.SetActive(true);
        _rightChairSpriteRenderer.gameObject.SetActive(true);
        _spriteRenderer.sprite = data.Sprite;
        _leftChairSpriteRenderer.sprite = _tableFurnitureData.ChairSprite;
        _rightChairSpriteRenderer.sprite = _tableFurnitureData.RightChairSprite == null ? _tableFurnitureData.ChairSprite : _tableFurnitureData.RightChairSprite;
        _rightChairSpriteRenderer.flipX = _tableFurnitureData.RightChairSprite == null ? true : false;

        _leftChairSpriteRenderer.sortingLayerID = _tableFurnitureData.IsChairForward ?
            SortingLayer.NameToID("ForwardChair") : SortingLayer.NameToID("Chair");
        _rightChairSpriteRenderer.sortingLayerID = _tableFurnitureData.IsChairForward ?
            SortingLayer.NameToID("ForwardChair") : SortingLayer.NameToID("Chair");

        _leftChairArmrestSpriteRenderer.sprite = _tableFurnitureData.LeftChairArmrestSprite;
        _rightChairArmrestSpriteRenderer.sprite = _tableFurnitureData.RightChairArmrestSprite;
        
        OnTableUpdateEvent();
        SetRendererScale();
    }

    internal int LivePreviewPartCount => 5;
    internal bool IsLivePreviewCurrent(TableFurnitureData data)
    {
        if(_tableFurnitureData)return data && data.Id==_tableFurnitureData.Id;
        return data && _type==FurnitureType.Table1 && data.Sprite==_defalutSprite;
    }
    internal SpriteRenderer GetLivePreviewRenderer(int index)
    {
        return index switch
        {
            0 => _spriteRenderer,
            1 => _leftChairSpriteRenderer,
            2 => _rightChairSpriteRenderer,
            3 => _leftChairArmrestSpriteRenderer,
            4 => _rightChairArmrestSpriteRenderer,
            _ => null
        };
    }
    internal Sprite GetLivePreviewSprite(TableFurnitureData data,int index)
    {
        if(!data)return null;
        return index switch
        {
            0 => data.Sprite,
            1 => data.ChairSprite,
            2 => data.RightChairSprite?data.RightChairSprite:data.ChairSprite,
            3 => data.LeftChairArmrestSprite,
            4 => data.RightChairArmrestSprite,
            _ => null
        };
    }
    internal bool GetLivePreviewFlipX(TableFurnitureData data,int index)
        => index==2 && !data.RightChairSprite;
    internal Vector3 GetLivePreviewWorldPosition(int index,TableFurnitureData data)
    {
        var renderer=GetLivePreviewRenderer(index);
        var sprite=GetLivePreviewSprite(data,index);
        if(!renderer||!sprite)return renderer?renderer.transform.position:Vector3.zero;
        var chairIndex=index>=3?index-2:index;
        var reference=GetLivePreviewRenderer(chairIndex);
        if(!reference||!reference.transform.parent)return renderer.transform.position;
        if(index>=3)sprite=GetLivePreviewSprite(data,chairIndex);
        float x=GetBatchXOffset(sprite,reference.transform);
        float y=GetBatchYOffset(_batchType,sprite,reference.transform);
        return reference.transform.parent.TransformPoint(new Vector3(x,y,reference.transform.localPosition.z));
    }

    private void SetRendererScale()
    {
        // Vector3 scale = tableData == null || tableData.Scale <= 0 ? _tmpScale : tableData.Scale * _tmpScale;

        // _spriteRenderer.transform.localScale = scale;
        // _leftChairSpriteRenderer.transform.localScale = scale;
        // _rightChairSpriteRenderer.transform.localScale = scale;

        float mainY = GetBatchYOffset(_batchType, _spriteRenderer);
        float leftY = GetBatchYOffset(_batchType, _leftChairSpriteRenderer);
        float rightY = GetBatchYOffset(_batchType, _rightChairSpriteRenderer);

        float mainX = GetBatchXOffset(_spriteRenderer);
        float leftX = GetBatchXOffset(_leftChairSpriteRenderer);
        float rightX = GetBatchXOffset(_rightChairSpriteRenderer);

        _spriteRenderer.transform.localPosition = new Vector3(mainX, mainY, 0);
        _leftChairSpriteRenderer.transform.localPosition = new Vector3(leftX, leftY, 0);
        _rightChairSpriteRenderer.transform.localPosition = new Vector3(rightX, rightY, 0);

        if(_leftChairArmrestSpriteRenderer != null && _leftChairArmrestSpriteRenderer.sprite != null)
        {
            _leftChairArmrestSpriteRenderer.gameObject.SetActive(true);
            _leftChairArmrestSpriteRenderer.transform.localPosition = new Vector3(leftX, leftY, 0);
        }
        else
        {
            _leftChairArmrestSpriteRenderer.gameObject.SetActive(false);
        }

        if(_rightChairArmrestSpriteRenderer != null && _rightChairArmrestSpriteRenderer.sprite != null)
        {
            _rightChairArmrestSpriteRenderer.gameObject.SetActive(true);
            _rightChairArmrestSpriteRenderer.transform.localPosition = new Vector3(rightX, rightY, 0);
        }
        else
        {
            _rightChairArmrestSpriteRenderer.gameObject.SetActive(false);
        }

        // 그릇 위치 = 테이블 위치에 그대로 맞춤
        if (_bowlRenderer != null && _spriteRenderer.sprite != null)
        {
            _bowlRenderer.transform.localPosition = _spriteRenderer.transform.localPosition;
        }

        if(_tableData != null)
        {
            _tableData.SetLeftChairTrPos(_leftChairSpriteRenderer.transform.position);
            _tableData.SetRightChairTrPos(_rightChairSpriteRenderer.transform.position);
        }
    }


    public void OnCleanAction() => OnCleanAction(null);
    internal void OnCleanAction(object expected)
    {
        if (!CompleteCleaning(expected)) return;
        EffectType effectType = SoundManager.Instance.GetHallEffectType(_floor, RestaurantType.Hall);
        SoundManager.Instance.PlayEffectAudio(effectType, _cleanSound);
        _tableManager.UpdateTable();
    }


    private void OnTouchEvent()
    {
        if (!CompleteCleaning(null))
        {
            if (_tableData.TableState == ETableState.NeedCleaning && !_cleaningCommit && !CanClean)
            PopupManager.Instance.ShowDisplayText("싱크대가 꽉 차 정리할 수 없습니다.");
            return;
        }
        if (UserInfo.IsFirstTutorialClear)
        {
            EffectType effectType = SoundManager.Instance.GetHallEffectType(_floor, RestaurantType.Hall);
            SoundManager.Instance.PlayEffectAudio(effectType, _cleanSound);
        }
        else
        {
            SoundManager.Instance.PlayEffectAudio(EffectType.UI, _cleanSound);
        }

        _tableManager.UpdateTable();
        OnTouchEventHandler?.Invoke();
    }


    private float GetBatchYOffset(FurnitureBatchTypeY typeY, SpriteRenderer renderer)
        => GetBatchYOffset(typeY,renderer?renderer.sprite:null,renderer?renderer.transform:null);
    private float GetBatchYOffset(FurnitureBatchTypeY typeY, Sprite sprite, Transform transform)
    {
        if (!sprite || !transform)
            return 0f;

        float height = sprite.bounds.size.y;
        float scaleY = transform.lossyScale.y;

        float pivotY = sprite.pivot.y / sprite.rect.height;

        switch (typeY)
        {
            case FurnitureBatchTypeY.Lower:
                // 바닥 정렬: 피벗이 0일 때 기준 → 현재 피벗만큼 위로 올려야 함
                return height * pivotY * scaleY - 1.4f;

            case FurnitureBatchTypeY.Upper:
                // 천장 정렬: 피벗이 1일 때 기준 → (1 - pivotY) 만큼 내려야 함
                return -height * (1f - pivotY) * scaleY - 1.4f;

            case FurnitureBatchTypeY.Center:
                // 중앙 정렬: 피벗이 0.5일 때 기준 → (0.5 - pivotY) 보정
                return (0.5f - pivotY) * height * scaleY - 1.4f;

            case FurnitureBatchTypeY.None:
            default:
                return transform.localPosition.y;
        }
    }

/// <summary> 스프라이트의 피벗을 고려하여 X 좌표 오프셋을 계산하고 반환하는 함수 </summary>>
    private float GetBatchXOffset(SpriteRenderer renderer)
        => GetBatchXOffset(renderer?renderer.sprite:null,renderer?renderer.transform:null);
    private float GetBatchXOffset(Sprite sprite, Transform transform)
    {
        if (!sprite || !transform)
            return 0f;
        float width = sprite.bounds.size.x;
        float scaleX = transform.lossyScale.x;

        // 실제 피벗 X 비율 (0~1 사이 값)
        float pivotX = sprite.pivot.x / sprite.rect.width;
    
        // 피벗이 0.5(중앙)이 아닌 경우 보정
        // 피벗이 0.5보다 작으면 오른쪽으로, 크면 왼쪽으로 이동
        return -(0.5f - pivotX) * width * scaleX;
    }
}
