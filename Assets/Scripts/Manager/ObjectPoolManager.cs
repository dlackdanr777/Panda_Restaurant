using Muks.Tween;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;


public partial class ObjectPoolManager : MonoBehaviour
{
    public static ObjectPoolManager Instance
    {
        get
        {
            if (_instance == null)
            {
                GuardApPoolAllocation();
                GameObject obj = new GameObject("ObjectPoolManager");
                _instance = obj.AddComponent<ObjectPoolManager>();
                DontDestroyOnLoad(obj);
            }

            return _instance;
        }
    }

    private static ObjectPoolManager _instance;
    public static ObjectPoolManager ExistingInstance =>
        _instance && !_instance._isQuitting && _uiCanvas ? _instance : null;

    // Block unverified AP allocation; cleanup can still fail if the instance is missing.
    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    private static void GuardApPoolAllocation()
    {
#if UNITY_EDITOR
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired)
        {
            TryPrepareApOwnershipFromMarkers();
            throw new System.InvalidOperationException("AP pool creation or borrowing is not validated.");
        }
#endif
    }


    // Unsupported pool types have no AP lease/owner return contract yet.
    // Refuse stale callbacks before they touch objects or shared queues.
    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    private static void GuardApUnverifiedPoolReturn()
    {
#if UNITY_EDITOR
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired)
            throw new System.InvalidOperationException("AP pool return has no verified ownership and lease contract.");
#endif
    }
    private static int _staffCount = (int)ERestaurantFloorType.Length;
    private static GameObject _staffParent;
    private static GameObject[] _staffParents = new GameObject[(int)EquipStaffType.Length];
    private static Staff[] _staffPrefabs = new Staff[(int)EquipStaffType.Length];
    private static Queue<Staff>[] _staffPools = new Queue<Staff>[(int)EquipStaffType.Length];

    private static int _customerCount = 30;
    private static int _specialCustomerCount = 5;
    private static int _gatecrasherCustomerCount = 5;
    private static GameObject _customerParent;
    private static NormalCustomer _normalCustomerPrefab;
    private static SpecialCustomer _specialCustomerPrefab;
    private static GatecrasherCustomer _gatecrasherCustomerPrefab;
    private static Queue<NormalCustomer> _normalCustomerPool = new Queue<NormalCustomer>();
    private static Queue<SpecialCustomer> _specialCustomerPool = new Queue<SpecialCustomer>();
    private static Queue<GatecrasherCustomer> _gatecrasherCustomerPool = new Queue<GatecrasherCustomer>();


    private static int _coinCount = 50;
    private static GameObject _coinParent;
    private static PointerDownSpriteRenderer _coinPrefab;
    private static Queue<PointerDownSpriteRenderer> _coinPool = new Queue<PointerDownSpriteRenderer>();
    private static List<PointerDownSpriteRenderer> _enabledCoinPool = new List<PointerDownSpriteRenderer>();


    private static int _garbageCount = 100;
    private static GameObject _garbageParent;
    private static PointerDownSpriteRenderer _garbagePrefab;
    private static Queue<PointerDownSpriteRenderer> _garbagePool = new Queue<PointerDownSpriteRenderer>();
    private static List<PointerDownSpriteRenderer> _enabledGarbagePool = new List<PointerDownSpriteRenderer>();

    private static int _tmpCount = 20;
    private static GameObject _tmpParent;
    private static TextMeshProUGUI _tmpPrefab;
    private static Queue<TextMeshProUGUI> _tmpPool = new Queue<TextMeshProUGUI>();
    private static List<TextMeshProUGUI> _enabledTmpPool = new List<TextMeshProUGUI>();

    private static int _smokeParitcleCount = 10;
    private GameObject _particleParent;
    private static SmokeParticle _smokeParticlePrefab;
    private Queue<SmokeParticle> _smokeParitclePool = new Queue<SmokeParticle>();

    private static int _uiCoinCount = 50;
    private static RectTransform _uiCoinPrefab;
    private static Queue<RectTransform> _uiCoinPool = new Queue<RectTransform>();

    private static int _uiDiaCount = 50;
    private static RectTransform _uiDiaPrefab;
    private static Queue<RectTransform> _uiDiaPool = new Queue<RectTransform>();

    private static int _uiScoreCount = 50;
    private static RectTransform _uiScorePrefab;
    private static Queue<RectTransform> _uiScorePool = new Queue<RectTransform>();

    private static int _uiEffectCount = 10;
    private static UIParticleEffect[] _uiEffectPrefabs = new UIParticleEffect[(int)UIEffectType.Length];
    private Queue<UIParticleEffect>[] _uiEffectPool;
    private Transform _uiEffectParent;
    private readonly List<UIParticleEffect> _disabledUIEffects = new List<UIParticleEffect>();
    private readonly List<SmokeParticle> _disabledSmokeParticles = new List<SmokeParticle>();
    private bool _isQuitting;


    private static int _touchEffectCount = 10;
    private static GameObject _touchEffectParent;
    private static TouchEffect _touchEffectPrefab;
    private static Queue<TouchEffect> _touchEffectPool = new Queue<TouchEffect>();


    private static Sprite[] _garbageImages;
    private static Canvas _uiCanvas;


    private void Awake()
    {
        // In AP protection, reject a duplicate before ordinary destruction.
        GuardApPoolAllocation();
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        DontDestroyOnLoad(gameObject);

        _uiCanvas = new GameObject("UI Canvas").AddComponent<Canvas>();
        _uiCanvas.transform.parent = _instance.transform;
        _uiCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _uiCanvas.sortingOrder = 10;
        _uiEffectParent = _uiCanvas.transform;

        CanvasScaler scaler = _uiCanvas.gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 1;

        StaffPooling();
        CustomerPooling();
        CoinPooling();
        UICoinPooling();
        UIDiaPooling();
        UIScorePooling();
        GarbagePooling();
        TmpPooling();
        UIEffectPooling();
        SmokeParticlePooling();
        TouchEffectPooling();
    }


    private static void StaffPooling()
    {
        _staffParent = new GameObject("StaffParent");
        _staffParent.transform.parent = _instance.transform;

        for (int i = 0, cnt = (int)EquipStaffType.Length; i < cnt; ++i)
        {
            if (_staffParents[i] == null)
            {
                _staffParents[i] = new GameObject((EquipStaffType)i + "_Parent");
                _staffParents[i].transform.parent = _staffParent.transform;
            }

            _staffPools[i] = new Queue<Staff>();

            if (_staffPrefabs[i] == null)
                _staffPrefabs[i] = Resources.Load<Staff>("ObjectPool/Staff/Staff");
        }

        _staffPrefabs[(int)EquipStaffType.Cleaner] = Resources.Load<StaffCleaner>("ObjectPool/Staff/Cleaner");
        _staffPrefabs[(int)EquipStaffType.Waiter] = Resources.Load<StaffWaiter>("ObjectPool/Staff/Waiter");
        //_staffPrefabs[(int)EquipStaffType.Waiter2] = Resources.Load<StaffWaiter>("ObjectPool/Staff/Waiter");
        _staffPrefabs[(int)EquipStaffType.Chef] = Resources.Load<StaffChef>("ObjectPool/Staff/Chef");
        //_staffPrefabs[(int)EquipStaffType.Chef2] = Resources.Load<StaffChef>("ObjectPool/Staff/Chef");
        _staffPrefabs[(int)EquipStaffType.Marketer] = Resources.Load<StaffMarketer>("ObjectPool/Staff/Marketer");
        _staffPrefabs[(int)EquipStaffType.Guard] = Resources.Load<StaffGuard>("ObjectPool/Staff/Guard");
        _staffCount = (int)ERestaurantFloorType.Length;
        for (int i = 0, cnt = (int)EquipStaffType.Length; i < cnt; ++i)
        {
            for (int j = 0; j < _staffCount; ++j)
            {
                Staff staff = Instantiate(_staffPrefabs[i], _staffParents[i].transform);
                _staffPools[i].Enqueue(staff);
                staff.gameObject.SetActive(false);
            }
        }
    }


    private static void CustomerPooling()
    {
        _customerParent = new GameObject("CustomerParent");
        _customerParent.transform.parent = _instance.transform;

        if (_normalCustomerPrefab == null)
            _normalCustomerPrefab = Resources.Load<NormalCustomer>("ObjectPool/NormalCustomer");

        if (_specialCustomerPrefab == null)
            _specialCustomerPrefab = Resources.Load<SpecialCustomer>("ObjectPool/SpecialCustomer");

        if (_gatecrasherCustomerPrefab == null)
            _gatecrasherCustomerPrefab = Resources.Load<GatecrasherCustomer>("ObjectPool/GatecrasherCustomer");

        for (int i = 0, count = _customerCount; i < count; i++)
        {
            NormalCustomer normalCustomer = Instantiate(_normalCustomerPrefab, _customerParent.transform);
            normalCustomer.Init();
            _normalCustomerPool.Enqueue(normalCustomer);
            normalCustomer.gameObject.SetActive(false);
        }

        for (int i = 0; i < _specialCustomerCount; ++i)
        {
            SpecialCustomer specialCustomer = Instantiate(_specialCustomerPrefab, _customerParent.transform);
            specialCustomer.Init();
            _specialCustomerPool.Enqueue(specialCustomer);
            specialCustomer.gameObject.SetActive(false);
        }

        for (int i = 0; i < _gatecrasherCustomerCount; ++i)
        {
            GatecrasherCustomer gatecrasherCustomer = Instantiate(_gatecrasherCustomerPrefab, _customerParent.transform);
            gatecrasherCustomer.Init();
            _gatecrasherCustomerPool.Enqueue(gatecrasherCustomer);
            gatecrasherCustomer.gameObject.SetActive(false);
        }
    }


    private static void CoinPooling()
    {
        _coinParent = new GameObject("CoinParent");
        _coinParent.transform.parent = _instance.transform;

        if (_coinPrefab == null)
            _coinPrefab = Resources.Load<PointerDownSpriteRenderer>("ObjectPool/Coin");

        for (int i = 0, count = _coinCount; i < count; i++)
        {
            PointerDownSpriteRenderer coin;
#if UNITY_EDITOR
            if (CustomerPartyManualPlayBootstrap.ApProtectionRequired) coin = CreateApCoinBeforeActivation();
            else
#endif
            coin = Instantiate(_coinPrefab, _coinParent.transform);
            coin.name = "Coin";
            _coinPool.Enqueue(coin);
            coin.gameObject.SetActive(false);
        }
    }

    private static void UICoinPooling()
    {
#if UNITY_EDITOR
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired && (!ApVisualCurrencyAssetSupported(ApUiCoinKey) || !IsApPrefabApprovedBeforeCreation(ApUiCoinKey)))
            throw new System.InvalidOperationException("AP UI currency asset is not approved before load.");
#endif
        if (_uiCoinPrefab == null)
            _uiCoinPrefab = Resources.Load<RectTransform>("ObjectPool/UICoin");

        for (int i = 0, count = _uiCoinCount; i < count; i++)
        {
            RectTransform coin;
#if UNITY_EDITOR
            if (CustomerPartyManualPlayBootstrap.ApProtectionRequired) coin = CreateApVisualCurrency(ApUiCoinKey, _uiCoinPrefab);
            else
#endif
            coin = Instantiate(_uiCoinPrefab, _uiCanvas.transform);
            _uiCoinPool.Enqueue(coin);
            coin.gameObject.SetActive(false);
        }
    }

    private static void UIDiaPooling()
    {
#if UNITY_EDITOR
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired && (!ApVisualCurrencyAssetSupported(ApUiDiaKey) || !IsApPrefabApprovedBeforeCreation(ApUiDiaKey)))
            throw new System.InvalidOperationException("AP UI currency asset is not approved before load.");
#endif
        if (_uiDiaPrefab == null)
            _uiDiaPrefab = Resources.Load<RectTransform>("ObjectPool/UIDia");

        for (int i = 0, count = _uiDiaCount; i < count; i++)
        {
            RectTransform dia;
#if UNITY_EDITOR
            if (CustomerPartyManualPlayBootstrap.ApProtectionRequired) dia = CreateApVisualCurrency(ApUiDiaKey, _uiDiaPrefab);
            else
#endif
            dia = Instantiate(_uiDiaPrefab, _uiCanvas.transform);
            _uiDiaPool.Enqueue(dia);
            dia.gameObject.SetActive(false);
        }
    }

    private static void UIScorePooling()
    {
#if UNITY_EDITOR
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired && (!ApVisualCurrencyAssetSupported(ApUiScoreKey) || !IsApPrefabApprovedBeforeCreation(ApUiScoreKey)))
            throw new System.InvalidOperationException("AP UI currency asset is not approved before load.");
#endif
        if (_uiScorePrefab == null)
            _uiScorePrefab = Resources.Load<RectTransform>("ObjectPool/UIScore");

        for (int i = 0, count = _uiScoreCount; i < count; i++)
        {
            RectTransform score;
#if UNITY_EDITOR
            if (CustomerPartyManualPlayBootstrap.ApProtectionRequired) score = CreateApVisualCurrency(ApUiScoreKey, _uiScorePrefab);
            else
#endif
            score = Instantiate(_uiScorePrefab, _uiCanvas.transform);
            _uiScorePool.Enqueue(score);
            score.gameObject.SetActive(false);
        }
    }



    private static void GarbagePooling()
    {
#if UNITY_EDITOR
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired)
            throw new System.InvalidOperationException("AP garbage prewarm remains blocked until asset and complete ownership validation.");
#endif
        _garbageParent = new GameObject("GarbageParent");
        _garbageParent.transform.parent = _instance.transform;

        _garbageImages = Resources.LoadAll<Sprite>("ObjectPool/Garbage/GarbageImage");

        if (_garbagePrefab == null)
            _garbagePrefab = Resources.Load<PointerDownSpriteRenderer>("ObjectPool/Garbage/Garbage");

        for (int i = 0, count = _garbageCount; i < count; i++)
        {
            PointerDownSpriteRenderer garbage = Instantiate(_garbagePrefab, _garbageParent.transform);
            garbage.name = "Garbage";
            _garbagePool.Enqueue(garbage);
            garbage.gameObject.SetActive(false);
        }
    }


    private static void TmpPooling()
    {
#if UNITY_EDITOR
        bool apTmpPrewarm = CustomerPartyManualPlayBootstrap.ApProtectionRequired;
        if (apTmpPrewarm)
        {
            // Refuse before creating a parent or loading a TMP asset.
            if (!ApTmpPrewarmApproved())
                throw new System.InvalidOperationException("AP TMP prewarm asset is not approved before load.");
            CreateApTmpPoolParent();
            try
            {
                if (!ApTmpPrewarmApproved()) throw new System.InvalidOperationException("AP TMP prewarm approval changed.");
                if (_tmpPrefab == null) _tmpPrefab = Resources.Load<TextMeshProUGUI>("ObjectPool/TMP");
                if (!ApTmpPrewarmApproved()) throw new System.InvalidOperationException("AP TMP prewarm owner changed during load.");
            }
            catch { apTmpUncertain = true; throw; }
        }
        else
#endif
        {
            _tmpParent = new GameObject("TmpParent");
            _tmpParent.transform.parent = _instance.transform;
            if (_tmpPrefab == null)
                _tmpPrefab = Resources.Load<TextMeshProUGUI>("ObjectPool/TMP");
        }

        for (int i = 0, count = _tmpCount; i < count; i++)
        {
#if UNITY_EDITOR
            if (apTmpPrewarm)
            {
                var ownedTmp = CreateApTmp();
                if (!ApTmpPrewarmApproved())
                {
                    apTmpUncertain = true;
                    throw new System.InvalidOperationException("AP TMP prewarm owner changed before queueing.");
                }
                _tmpPool.Enqueue(ownedTmp);
                continue;
            }
#endif
            TextMeshProUGUI tmp = Instantiate(_tmpPrefab, _tmpParent.transform);
            _tmpPool.Enqueue(tmp);
            tmp.gameObject.SetActive(false);
        }
    }

    private void OnApplicationQuit()
    {
        _isQuitting = true;
    }

    private void OnDestroy()
    {
        if (!ReferenceEquals(_instance, this))
            return;

        _instance = null;
        _touchEffectPool.Clear();
    }

    private void LateUpdate()
    {
        FlushDisabledEffects();
    }

    private void FlushDisabledEffects()
    {
        // SetActive must run outside a parent's disable or scene teardown callback.
        FlushDisabledUIEffects();
        FlushDisabledSmokeParticles();
    }

    private void FlushDisabledUIEffects()
    {
        for (int i = 0; i < _disabledUIEffects.Count; i++)
        {
            UIParticleEffect effect = _disabledUIEffects[i];
            if (effect)
                StoreEffect(_uiEffectPool[(int)effect.Type], effect);
        }
        _disabledUIEffects.Clear();
    }

    private void FlushDisabledSmokeParticles()
    {
        for (int i = 0; i < _disabledSmokeParticles.Count; i++)
            StoreEffect(_smokeParitclePool, _disabledSmokeParticles[i]);
        _disabledSmokeParticles.Clear();
    }

    private void UIEffectPooling()
    {
#if UNITY_EDITOR
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired)
            throw new System.InvalidOperationException("AP effect prewarm and asset loading are not approved.");
#endif
        _uiEffectPool = new Queue<UIParticleEffect>[(int)UIEffectType.Length];
        System.Array.Clear(_uiEffectPrefabs, 0, _uiEffectPrefabs.Length);
        foreach (var prefab in Resources.LoadAll<UIParticleEffect>("ObjectPool/Effect/"))
        {
            int index = (int)prefab.Type;
            if (index < 0 || index >= _uiEffectPrefabs.Length || _uiEffectPrefabs[index])
            {
                DebugLog.LogError($"Invalid or duplicate UI effect: {prefab.name} ({prefab.Type})");
                continue;
            }
            _uiEffectPrefabs[index] = prefab;
        }
        for (int i = 0, cnt = (int)UIEffectType.Length; i < cnt; i++)
        {
            _uiEffectPool[i] = new Queue<UIParticleEffect>();
            if (_uiEffectPrefabs[i] == null)
            {
                if (i != (int)UIEffectType.Type4 && i != (int)UIEffectType.Type5)
                    DebugLog.LogError("해당 위치에 프리팹이 존재하지 않습니다: " + "ObjectPool/Effect/" + (UIEffectType)i);
                continue;
            }

            for (int j = 0, count = _uiEffectCount; j < count; j++)
            {
                _uiEffectPool[i].Enqueue(CreateUIEffect(i));
            }

        }
    }


    private UIParticleEffect CreateUIEffect(int index)
    {
        UIParticleEffect effect = Instantiate(_uiEffectPrefabs[index], _uiEffectParent);
        effect.gameObject.SetActive(false);
        effect.Init(this);
        return effect;
    }

    private void SmokeParticlePooling()
    {
#if UNITY_EDITOR
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired)
            throw new System.InvalidOperationException("AP effect prewarm and asset loading are not approved.");
#endif
        _particleParent = new GameObject("ParticleParent");
        _particleParent.transform.parent = transform;

        if (_smokeParticlePrefab == null)
            _smokeParticlePrefab = Resources.Load<SmokeParticle>("ObjectPool/SmokeParticle");

        for (int i = 0, count = _smokeParitcleCount; i < count; i++)
        {
            _smokeParitclePool.Enqueue(CreateSmokeParticle());
        }
    }

    private SmokeParticle CreateSmokeParticle()
    {
        SmokeParticle particle = Instantiate(_smokeParticlePrefab, _particleParent.transform);
        particle.gameObject.SetActive(false);
        particle.Init(this);
        return particle;
    }


    public Staff SpawnStaff(EquipStaffType type, Vector3 pos, Transform parent)
    {
#if UNITY_EDITOR
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired) return SpawnApStaff(type, pos, parent);
#endif
        GuardApPoolAllocation();
        Staff staff;
        int typeIndex = (int)type;
        if (_staffPools[typeIndex].Count == 0)
        {
            staff = Instantiate(_staffPrefabs[typeIndex], pos, Quaternion.identity, parent);
            staff.gameObject.SetActive(true);
            staff.ObjectPoolSpawnEvent();
            return staff;
        }

        staff = _staffPools[typeIndex].Dequeue();
        staff.gameObject.SetActive(true);
        staff.transform.position = pos;
        staff.transform.rotation = Quaternion.identity;
        staff.transform.SetParent(parent);
        staff.ObjectPoolSpawnEvent();
        return staff;
    }


    public void DespawnStaff(EquipStaffType type, Staff staff)
    {
#if UNITY_EDITOR
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired) RejectApTokenlessActorReturn();
#endif
        int typeIndex = (int)type;
        if (staff == null) return;
        if (_staffPools[typeIndex].Contains(staff))
        {
            DebugLog.LogWarning("[ObjectPoolManager] Staff 이중 Despawn 무시: " + type);
            return;
        }
        staff.gameObject.SetActive(false);
        staff.ObjectPoolDespawnEvent();
        staff.transform.SetParent(_staffParents[typeIndex].transform);
        _staffPools[typeIndex].Enqueue(staff);
    }


    public NormalCustomer SpawnNormalCustomer(Vector3 pos, Quaternion rot)
    {
#if UNITY_EDITOR
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired) return SpawnApNormalCustomer(pos, rot);
#endif
        GuardApPoolAllocation();
        NormalCustomer customer;

        if (_normalCustomerPool.Count == 0)
        {
            customer = Instantiate(_normalCustomerPrefab, _customerParent.transform);
            customer.Init();
        }
        else
        {
            customer = _normalCustomerPool.Dequeue();
        }

        customer.gameObject.SetActive(true);
        customer.transform.SetPositionAndRotation(pos, rot);
        return customer;
    }


    public void DespawnNormalCustomer(NormalCustomer customer)
    {
#if UNITY_EDITOR
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired) RejectApTokenlessActorReturn();
#endif
        if (customer == null) return;
        if (_normalCustomerPool.Contains(customer))
        {
            DebugLog.LogWarning("[ObjectPoolManager] NormalCustomer 이중 Despawn 무시");
            return;
        }
        customer.gameObject.SetActive(false);
        customer.transform.SetParent(_customerParent.transform);
        _normalCustomerPool.Enqueue(customer);
    }


    public SpecialCustomer SpawnSpecialCustomer(Vector3 pos, Quaternion rot)
    {
#if UNITY_EDITOR
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired) return SpawnApSpecialCustomer(pos, rot);
#endif
        GuardApPoolAllocation();
        SpecialCustomer customer;

        if (_specialCustomerPool.Count == 0)
        {
            customer = Instantiate(_specialCustomerPrefab, _customerParent.transform);
            customer.Init();
        }
        else
        {
            customer = _specialCustomerPool.Dequeue();
        }

        customer.gameObject.SetActive(true);
        customer.transform.SetPositionAndRotation(pos, rot);
        return customer;
    }

    public GatecrasherCustomer SpawnGatecrasherCustomer(Vector3 pos, Quaternion rot)
    {
#if UNITY_EDITOR
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired) return SpawnApGatecrasherCustomer(pos, rot);
#endif
        GuardApPoolAllocation();
        GatecrasherCustomer customer;

        if (_gatecrasherCustomerPool.Count == 0)
        {
            customer = Instantiate(_gatecrasherCustomerPrefab, _customerParent.transform);
            customer.Init();
        }
        else
        {
            customer = _gatecrasherCustomerPool.Dequeue();
        }

        customer.gameObject.SetActive(true);
        customer.transform.SetPositionAndRotation(pos, rot);
        return customer;
    }



    public void DespawnSpecialCustomer(SpecialCustomer customer)
    {
        GuardApUnverifiedPoolReturn();
        if (customer == null) return;
        if (_specialCustomerPool.Contains(customer))
        {
            DebugLog.LogWarning("[ObjectPoolManager] SpecialCustomer 이중 Despawn 무시");
            return;
        }
        customer.gameObject.SetActive(false);
        customer.transform.SetParent(_customerParent.transform);
        _specialCustomerPool.Enqueue(customer);
    }

    public void DespawnGatecrasherCustomer(GatecrasherCustomer customer)
    {
        GuardApUnverifiedPoolReturn();
        if (customer == null) return;
        if (_gatecrasherCustomerPool.Contains(customer))
        {
            DebugLog.LogWarning("[ObjectPoolManager] GatecrasherCustomer 이중 Despawn 무시");
            return;
        }
        customer.gameObject.SetActive(false);
        customer.transform.SetParent(_customerParent.transform);
        _gatecrasherCustomerPool.Enqueue(customer);
    }


    public PointerDownSpriteRenderer SpawnCoin(Vector3 pos, Quaternion rot)
    {
#if UNITY_EDITOR
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired) return SpawnApCoin(pos, rot);
#endif
        GuardApPoolAllocation();
        PointerDownSpriteRenderer coin;

        if (_coinPool.Count == 0)
        {
            coin = Instantiate(_coinPrefab, pos, rot, _coinParent.transform);
            _enabledCoinPool.Add(coin);
#if PANDA_QA_PLAYER && !UNITY_EDITOR
            AP01PlayerCoinObservation.Spawned(coin);
#endif
            return coin;
        }

        coin = _coinPool.Dequeue();
        coin.gameObject.SetActive(true);
        coin.transform.position = pos;
        coin.transform.rotation = rot;
        _enabledCoinPool.Add(coin);
#if PANDA_QA_PLAYER && !UNITY_EDITOR
        AP01PlayerCoinObservation.Spawned(coin);
#endif
        return coin;
    }


    public void DespawnCoin(PointerDownSpriteRenderer coin)
    {
#if UNITY_EDITOR
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired)
            throw new System.InvalidOperationException("AP coin return requires its captured lease.");
#endif
        if (!_enabledCoinPool.Contains(coin))
        {
            DebugLog.LogError("반환하려는 오브젝트가 coin이 아니거나, 활성화된 Coin Pool에 등록되있지 않습니다.");
            return;
        }

        coin.gameObject.SetActive(false);
        coin.TweenStop();
        coin.RemoveAllEvent();
        _coinPool.Enqueue(coin);
        _enabledCoinPool.Remove(coin);
#if PANDA_QA_PLAYER && !UNITY_EDITOR
        AP01PlayerCoinObservation.Returned(coin);
#endif
    }


    public RectTransform SpawnUICoin(Vector3 pos, Quaternion rot)
    {
#if UNITY_EDITOR
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired)
            return SpawnApVisualCurrency(ApUiCoinKey, _uiCoinPrefab, _uiCoinPool, pos, rot);
#endif
        GuardApPoolAllocation();
        RectTransform coin;

        if (_uiCoinPool.Count == 0)
        {
            coin = Instantiate(_uiCoinPrefab, pos, rot, _uiCanvas.transform);
            return coin;
        }

        coin = _uiCoinPool.Dequeue();
        coin.gameObject.SetActive(true);
        coin.transform.position = pos;
        coin.transform.rotation = rot;
        return coin;
    }


    public void DespawnUICoin(RectTransform coin)
    {
        GuardApUnverifiedPoolReturn();
        coin.TweenStop();
        coin.SetParent(_uiCanvas.transform);
        coin.gameObject.SetActive(false);
        _uiCoinPool.Enqueue(coin);
    }


    public RectTransform SpawnUIDia(Vector3 pos, Quaternion rot)
    {
#if UNITY_EDITOR
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired)
            return SpawnApVisualCurrency(ApUiDiaKey, _uiDiaPrefab, _uiDiaPool, pos, rot);
#endif
        GuardApPoolAllocation();
        RectTransform dia;

        if (_uiDiaPool.Count == 0)
        {
            dia = Instantiate(_uiDiaPrefab, pos, rot, _uiCanvas.transform);
            return dia;
        }

        dia = _uiDiaPool.Dequeue();
        dia.gameObject.SetActive(true);
        dia.transform.position = pos;
        dia.transform.rotation = rot;
        return dia;
    }


    public void DespawnUIDia(RectTransform dia)
    {
        GuardApUnverifiedPoolReturn();
        dia.TweenStop();
        dia.SetParent(_uiCanvas.transform);
        dia.gameObject.SetActive(false);
        _uiDiaPool.Enqueue(dia);
    }

    public RectTransform SpawnUIScore(Vector3 pos, Quaternion rot)
    {
#if UNITY_EDITOR
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired)
            return SpawnApVisualCurrency(ApUiScoreKey, _uiScorePrefab, _uiScorePool, pos, rot);
#endif
        GuardApPoolAllocation();
        RectTransform score;

        if (_uiScorePool.Count == 0)
        {
            score = Instantiate(_uiScorePrefab, pos, rot, _uiCanvas.transform);
            return score;
        }

        score = _uiScorePool.Dequeue();
        score.gameObject.SetActive(true);
        score.transform.position = pos;
        score.transform.rotation = rot;
        return score;
    }


    public void DespawnUIScore(RectTransform score)
    {
        GuardApUnverifiedPoolReturn();
        score.TweenStop();
        score.SetParent(_uiCanvas.transform);
        score.gameObject.SetActive(false);
        _uiScorePool.Enqueue(score);
    }


    public PointerDownSpriteRenderer SpawnGarbage(Vector3 pos, Quaternion rot)
    {
#if UNITY_EDITOR
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired) return SpawnApGarbage(pos, rot);
#endif
        GuardApPoolAllocation();
        PointerDownSpriteRenderer garbage;

        if (_garbagePool.Count == 0)
        {
            garbage = Instantiate(_garbagePrefab, pos, rot, _garbageParent.transform);
            garbage.SpriteRenderer.sprite = _garbageImages[UnityEngine.Random.Range(0, _garbageImages.Length)];
            _enabledGarbagePool.Add(garbage);
            return garbage;
        }

        garbage = _garbagePool.Dequeue();
        garbage.gameObject.SetActive(true);
        garbage.transform.position = pos;
        garbage.transform.rotation = rot;
        garbage.SpriteRenderer.sprite = _garbageImages[UnityEngine.Random.Range(0, _garbageImages.Length)];
        _enabledGarbagePool.Add(garbage);
        return garbage;
    }


    public void DespawnGarbage(PointerDownSpriteRenderer garbage)
    {
#if UNITY_EDITOR
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired)
            throw new System.InvalidOperationException("AP garbage return requires the original lease.");
#endif
        if (!_enabledGarbagePool.Contains(garbage))
        {
            DebugLog.LogError("반환하려는 오브젝트가 garbarge가 아니거나, 활성화된 Garbage Pool에 등록되있지 않습니다.");
            return;
        }

        garbage.gameObject.SetActive(false);
        garbage.TweenStop();
        garbage.RemoveAllEvent();
        _garbagePool.Enqueue(garbage);
        _enabledGarbagePool.Remove(garbage);
    }


    public TextMeshProUGUI SpawnTMP(Vector3 pos, Quaternion rot, RectTransform parent)
    {
#if UNITY_EDITOR
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired) return SpawnApTmp(pos, rot, parent);
#endif
        GuardApPoolAllocation();
        TextMeshProUGUI tmp;

        if (_tmpPool.Count == 0)
        {
            tmp = Instantiate(_tmpPrefab, pos, rot, _tmpParent.transform);
            tmp.transform.parent = parent;
            _enabledTmpPool.Add(tmp);
            return tmp;
        }

        tmp = _tmpPool.Dequeue();
        tmp.gameObject.SetActive(false);
        tmp.gameObject.SetActive(true);
        tmp.transform.position = pos;
        tmp.transform.rotation = rot;
        tmp.transform.SetParent(parent);
        tmp.color = Color.white;
        _enabledTmpPool.Add(tmp);
        return tmp;
    }


    public void DespawnTmp(TextMeshProUGUI tmp)
    {
        GuardApUnverifiedPoolReturn();
        if (!_enabledTmpPool.Contains(tmp))
        {
            DebugLog.LogError("반환하려는 오브젝트가 tmp가 아니거나, 활성화된 tmp Pool에 등록되있지 않습니다.");
            return;
        }

        tmp.gameObject.SetActive(false);
        tmp.transform.SetParent(_tmpParent.transform);
        tmp.alignment = TextAlignmentOptions.Midline;
        tmp.TweenStop();
        _tmpPool.Enqueue(tmp);
        _enabledTmpPool.Remove(tmp);
    }


    public UIParticleEffect SpawnUIEffect(UIEffectType type, Vector3 pos, Quaternion rot)
    {
#if UNITY_EDITOR
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired) return SpawnApUiEffect(type, pos, rot);
#endif
        GuardApPoolAllocation();
        int index = (int)type;
        if (index < 0 || index >= _uiEffectPrefabs.Length || !_uiEffectPrefabs[index])
        {
            DebugLog.LogError($"Unregistered UI effect: {type}");
            return null;
        }

        if (_disabledUIEffects.Count > 0 && _uiEffectParent.gameObject.activeInHierarchy)
            FlushDisabledUIEffects();

        UIParticleEffect effect = TakeLiveEffect(_uiEffectPool[index]);
        if (!effect)
            effect = CreateUIEffect(index);

        effect.Rent(pos, rot);
        return effect;
    }


    public void DespawnUIEffect(UIEffectType type, UIParticleEffect effect)
    {
        GuardApUnverifiedPoolReturn();
        if (!effect || type != effect.Type || !effect.TryReturn(this) || _isQuitting)
            return;

        StoreEffect(_uiEffectPool[(int)type], effect);
    }

    internal void OnUIEffectDisabled(UIParticleEffect effect)
    {
        if (!effect.TryReturn(this) || _isQuitting)
            return;

        if (effect.gameObject.activeSelf)
            _disabledUIEffects.Add(effect);
        else
            _uiEffectPool[(int)effect.Type].Enqueue(effect);
    }

    public SmokeParticle SpawnSmokeParticle(Vector3 pos, Quaternion rot, float scale = 1)
    {
#if UNITY_EDITOR
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired) return SpawnApSmokeEffect(pos, rot, scale);
#endif
        GuardApPoolAllocation();
        if (_disabledSmokeParticles.Count > 0 && _particleParent.activeInHierarchy)
            FlushDisabledSmokeParticles();

        SmokeParticle particle = TakeLiveEffect(_smokeParitclePool);
        if (!particle)
            particle = CreateSmokeParticle();

        particle.Rent(pos, rot, scale);
        return particle;
    }


    public void DespawnSmokeParticle(SmokeParticle smokeParticle)
    {
        GuardApUnverifiedPoolReturn();
        if (!smokeParticle || !smokeParticle.TryReturn(this) || _isQuitting)
            return;

        StoreEffect(_smokeParitclePool, smokeParticle);
    }

    internal void OnSmokeParticleDisabled(SmokeParticle particle)
    {
        if (!particle.TryReturn(this) || _isQuitting)
            return;

        if (particle.gameObject.activeSelf)
            _disabledSmokeParticles.Add(particle);
        else
            _smokeParitclePool.Enqueue(particle);
    }

    private static void StoreEffect<T>(Queue<T> pool, T effect) where T : Component
    {
        if (!effect)
            return;

        if (effect.gameObject.activeSelf)
            effect.gameObject.SetActive(false);
        if (effect)
            pool.Enqueue(effect);
    }

    private static T TakeLiveEffect<T>(Queue<T> pool) where T : Component
    {
        while (pool.Count > 0)
        {
            T effect = pool.Dequeue();
            if (effect)
                return effect;
        }

        return null;
    }

    private static void TouchEffectPooling()
    {
#if UNITY_EDITOR
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired)
            throw new System.InvalidOperationException("AP effect prewarm and asset loading are not approved.");
#endif
        _touchEffectParent = new GameObject("TouchEffectParent");
        _touchEffectParent.transform.parent = _instance.transform;

        if (_touchEffectPrefab == null)
            _touchEffectPrefab = Resources.Load<TouchEffect>("ObjectPool/TouchEffect");

        for (int i = 0, count = _touchEffectCount; i < count; i++)
        {
            TouchEffect touchEffect = Instantiate(_touchEffectPrefab, _touchEffectParent.transform);
            touchEffect.Init(DespawnTouchEffect);
            _touchEffectPool.Enqueue(touchEffect);
            touchEffect.gameObject.SetActive(false);
        }
    }


    public static TouchEffect SpawnTouchEffect(Transform parent, Vector2 pos)
    {
#if UNITY_EDITOR
        if (CustomerPartyManualPlayBootstrap.ApProtectionRequired) return SpawnApTouchEffect(parent, pos);
#endif
        GuardApPoolAllocation();
        TouchEffect touchEffect = TakeLiveEffect(_touchEffectPool);
        if (!touchEffect)
        {
            touchEffect = Instantiate(_touchEffectPrefab, parent);
            touchEffect.Init(DespawnTouchEffect);
        }
        else
        {
            touchEffect.transform.SetParent(parent);
        }
        touchEffect.gameObject.SetActive(true);
        touchEffect.StartEffect(pos);
        return touchEffect;
    }

    public static void DespawnTouchEffect(TouchEffect touchEffect)
    {
        GuardApUnverifiedPoolReturn();
        if (touchEffect == null || !ExistingInstance || !_touchEffectParent || _touchEffectPool.Contains(touchEffect))
            return;

        _touchEffectPool.Enqueue(touchEffect);
        touchEffect.gameObject.SetActive(false);
        touchEffect.transform.SetParent(_touchEffectParent.transform);
    }

    public IReadOnlyList<PointerDownSpriteRenderer> GetEnabledCoinPool()
    {
        return _enabledCoinPool;
    }

    public IReadOnlyList<PointerDownSpriteRenderer> GetEnabledGarbagePool()
    {
        return _enabledGarbagePool;
    } 


    public int GetEnabledCoinCount()
    {
        // 이미 추적 중인 활성화된 Coin 리스트 사용
        return _enabledCoinPool.Count;
    }


    public int GetEnabledGarbageCount()
    {
        // 이미 추적 중인 활성화된 Garbage 리스트 사용
        return _enabledGarbagePool.Count;
    }

}
