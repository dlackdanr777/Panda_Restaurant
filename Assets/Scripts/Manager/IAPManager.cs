#if PANDA_QA_PLAYER
using System;
using System.Collections.Generic;
using UnityEngine;

// QA-copy-only fail-closed payment surface. There is no store connection,
// receipt processing, successful callback, or synthetic currency grant here.
// The original .meta is retained to preserve serialized references.
public sealed class IAPManager : MonoBehaviour
{
    public static IAPManager Instance => null;
    public static readonly Dictionary<string, int> ProductDiaMap = new Dictionary<string, int>();
    public bool IsInitialized => false;

    public void BuyProduct(string productId, Action<int> onSuccess)
    {
        Debug.LogWarning("[QA] Real-money purchases are disabled.");
    }
}

#else
using BackEnd;
using Muks.BackEnd;
using Muks.PathFinding;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.Purchasing;

public class IAPManager : MonoBehaviour
{
    public static IAPManager Instance { get; private set; }
    public static readonly IReadOnlyDictionary<string, int> ProductDiaMap = IapPurchaseFlow.ProductDiaMap;

    // Only digests, never receipts. Not a durable server transaction ledger.
    private static readonly HashSet<string> AttemptedTransactions = new HashSet<string>();
    private readonly IapPurchaseFlow _flow = new IapPurchaseFlow(AttemptedTransactions,
        () => Time.realtimeSinceStartupAsDouble, Debug.LogWarning);
    private StoreController _storeController;
    public bool IsInitialized { get; private set; }

    private void Awake()
    {
#if UNITY_EDITOR
        if (CustomerPartyManualPlayBootstrap.BlockExternalStartup) { enabled = false; return; }
#endif
        if (Instance != null) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    private async void Start()
    {
        if (Instance != this || _storeController != null || IsInitialized) return;
#if UNITY_EDITOR
        IsInitialized = true;
        await System.Threading.Tasks.Task.CompletedTask;
#else
        try
        {
            var store = _storeController = UnityIAPServices.StoreController();
            store.OnPurchasePending += OnPurchasePending;
            store.OnPurchaseConfirmed += OnPurchaseConfirmed;
            store.OnPurchaseFailed += OnPurchaseFailed;
            store.OnProductsFetched += OnProductsFetched;
            store.OnProductsFetchFailed += OnProductsFetchFailed;
            await store.Connect();
            if (this == null || Instance != this || store != _storeController) return;
            store.FetchProducts(ProductDiaMap.Keys.Select(id => new ProductDefinition(id, ProductType.Consumable)).ToList());
        }
        catch (Exception) { Debug.LogWarning("[IAPManager] 결제 서비스 초기화 실패"); }
#endif
    }

    private void OnDestroy()
    {
        _flow.Cancel();
        if (ReferenceEquals(Instance, this)) Instance = null;
        IsInitialized = false;
        if (_storeController == null) return;
        _storeController.OnPurchasePending -= OnPurchasePending;
        _storeController.OnPurchaseConfirmed -= OnPurchaseConfirmed;
        _storeController.OnPurchaseFailed -= OnPurchaseFailed;
        _storeController.OnProductsFetched -= OnProductsFetched;
        _storeController.OnProductsFetchFailed -= OnProductsFetchFailed;
        _storeController = null;
    }

    private void OnProductsFetched(List<Product> products)
    {
        if (Instance != this || IsInitialized || products == null || products.Count == 0) return;
        IsInitialized = true;
        _storeController.FetchPurchases();
    }

    private void OnProductsFetchFailed(ProductFetchFailed failure) => Debug.LogWarning("[IAPManager] 상품 목록 로드 실패");

    private void Update()
    {
        if (_flow.Expire()) Debug.LogWarning("[IAPManager] 결제 응답 미확인 또는 세션 변경");
        else _flow.PollSave();
    }

    public void BuyProduct(string productId, Action<int> onSuccess)
    {
#if UNITY_EDITOR
        // AP must neither start a store transaction nor grant the Editor's
        // simulated purchase reward as if a real payment succeeded.
        CustomerPartyManualPlayBootstrap.RequireApExternalAllowed("IAPManager.BuyProduct");
#endif
        if (BackendManager.IsSessionExpired || Instance != this || string.IsNullOrEmpty(productId)
            || !ProductDiaMap.TryGetValue(productId, out int amount)) return;
        if (!IsInitialized)
        {
            PopupManager.Instance?.ShowDisplayText("결제 서비스를 불러오는 중입니다. 잠시 후 다시 시도해주세요.");
            return;
        }
#if UNITY_EDITOR
        if (EditorAccountSafety.DebugActionsBlocked) return;
        UserInfo.AddDia(amount);
        GameManager.Instance.SaveGameData();
        var editorOwner = BackendManager.ExistingInstance;
        var editorSession = editorOwner?.CaptureWriteSession();
        if (editorSession != null) PaymentInfo.RecordIapAsync(editorOwner, amount, editorSession);
        onSuccess?.Invoke(amount);
#else
        var backend = BackendManager.ExistingInstance;
        var dispatcher = MainThreadDispatcher.Instance;
        if (dispatcher == null || backend == null || !backend.CanSaveLegacyGameData
            || !UserInfo.IsFirstTutorialClear || UserInfo.IsTutorialStart) return;
        var session = backend.CaptureWriteSession();
        string owner = Backend.UserInDate;
        if (session == null || string.IsNullOrWhiteSpace(owner)) return;
        string account = IapPurchaseFlow.Digest(owner);
        bool Current() => this != null && Instance == this && backend != null && BackendManager.ExistingInstance == backend
            && !BackendManager.IsSessionExpired && Backend.IsLogin && session() && Backend.UserInDate == owner;

        if (!_flow.Begin(productId, account, Current, () =>
        {
            var product = _storeController.GetProducts().FirstOrDefault(p => p?.definition?.id == productId
                && p.definition.storeSpecificId == productId && p.availableToPurchase);
            return product == null ? null : new Cart(new CartItem(product));
        }, (cart, profile) =>
        {
            var google = _storeController.GooglePlayStoreExtendedService;
            google.SetObfuscatedAccountId(account);
            google.SetObfuscatedProfileId(profile);
            _storeController.Purchase((ICart)cart);
        }, (id, token, done) =>
        {
            // SDK 5.15: productId, purchaseToken, receiptDescription, callback. Never retry an ambiguous result.
            Backend.Receipt.IsValidateGooglePurchase(id, token, "", bro =>
                dispatcher.Enqueue(() => done(bro != null && bro.IsSuccess())));
        }, () => backend.CanSaveLegacyGameData && UserInfo.IsFirstTutorialClear && !UserInfo.IsTutorialStart,
        UserInfo.AddDia, () => backend.RequestGameDataAutosave(requireGameplay: true), dia =>
        {
            PaymentInfo.RecordIapAsync(backend, dia, Current);
            if (Current()) onSuccess?.Invoke(dia);
        }))
            PopupManager.Instance?.ShowDisplayText("결제를 시작할 수 없습니다. 잠시 후 다시 시도해주세요.");
#endif
    }

    private static string SingleProduct(Order order)
    {
        var products = order?.Info?.PurchasedProductInfo;
        var items = order?.CartOrdered?.Items();
        if (products == null || products.Count != 1 || products[0] == null
            || items == null || items.Count != 1 || items[0]?.Quantity != 1
            || items[0].Product?.definition?.id != products[0].productId) return null;
        return products[0].productId;
    }

    private void OnPurchasePending(PendingOrder order)
    {
        var info = order?.Info;
        if (Instance != this || info == null) return;
        _flow.Pending(SingleProduct(order), info.TransactionID, info.Receipt,
            info.Google?.ObfuscatedAccountId, info.Google?.ObfuscatedProfileId, () => _storeController.ConfirmPurchase(order));
    }

    private void OnPurchaseConfirmed(Order order)
    {
        var info = order?.Info;
        if (Instance != this || info == null || !(order is ConfirmedOrder || order is FailedOrder)) return;
        _flow.Confirmation(SingleProduct(order), info.TransactionID, info.Google?.ObfuscatedAccountId,
            info.Google?.ObfuscatedProfileId, order is ConfirmedOrder);
    }

    private void OnPurchaseFailed(FailedOrder order) => _flow.Fail(order?.CartOrdered);
}

// Only the main thread enters this state machine. Each callback retains its own request identity.
internal sealed class IapPurchaseFlow
{
    internal static readonly IReadOnlyDictionary<string, int> ProductDiaMap = new Dictionary<string, int>
    {
        { "dia_12", 12 }, { "dia_65", 65 }, { "dia_140", 140 },
        { "dia_450", 450 }, { "dia_800", 800 }
    };

    private enum Step { Store, Verify, Save, Confirm }
    private sealed class Request
    {
        internal string Product, Account, Profile, Transaction;
        internal int Amount;
        internal object Cart;
        internal Func<bool> Current, CanGrant;
        internal Action<string, string, Action<bool>> Verify;
        internal Action<int> Grant, Present;
        internal Func<GameDataSaveRequest> Save;
        internal GameDataSaveRequest Ticket;
        internal Action Confirm;
        internal double Deadline;
        internal Step Step;
    }

    private readonly HashSet<string> _attempted;
    private readonly Func<double> _now;
    private readonly Action<string> _warn;
    private Request _active;
    internal bool Busy => _active != null;

    internal IapPurchaseFlow(HashSet<string> attempted, Func<double> now, Action<string> warn)
    {
        _attempted = attempted ?? throw new ArgumentNullException(nameof(attempted));
        _now = now ?? throw new ArgumentNullException(nameof(now));
        _warn = warn ?? throw new ArgumentNullException(nameof(warn));
    }

    internal static string Digest(string value)
    {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", "");
    }

    internal bool Begin(string product, string account, Func<bool> current, Func<object> lookup,
        Action<object, string> purchase, Action<string, string, Action<bool>> verify, Func<bool> canGrant,
        Action<int> grant, Func<GameDataSaveRequest> save, Action<int> present)
    {
        if (current == null || lookup == null || purchase == null || verify == null || canGrant == null || grant == null || save == null)
            throw new ArgumentNullException("Purchase dependencies required");
        Expire();
        if (Busy || string.IsNullOrWhiteSpace(account) || string.IsNullOrEmpty(product)
            || !ProductDiaMap.TryGetValue(product, out int amount) || amount <= 0 || !current()) return false;
        var request = _active = new Request
        {
            Product = product, Amount = amount, Account = account, Current = current,
            Profile = Guid.NewGuid().ToString("N"), Deadline = _now() + 300,
            Verify = verify, CanGrant = canGrant, Grant = grant, Save = save, Present = present
        };
        try
        {
            request.Cart = lookup();
            if (request.Cart != null && Accept(request, Step.Store))
            {
                purchase(request.Cart, request.Profile);
                return true;
            }
        }
        catch (Exception) { _warn("[IAPManager] 구매 요청 시작 실패"); }
        if (_active == request && request.Step == Step.Store) Cancel();
        return false;
    }

    internal void Cancel() => _active = null;

    internal bool Expire()
    {
        if (!Busy || (_now() < _active.Deadline && _active.Current())) return false;
        Cancel();
        return true;
    }

    private bool Accept(Request request, Step step) =>
        request != null && request == _active && request.Step == step && !Expire();

    internal void Fail(object cart)
    {
        // Google can rebuild a FailedOrder without a transaction ID. A SKU match alone is unsafe.
        if (cart != null && _active?.Step == Step.Store && ReferenceEquals(cart, _active.Cart)) Cancel();
    }

    internal void PollSave()
    {
        var request = _active;
        if (request?.Step != Step.Save || request.Ticket == null) return;
        // Only the original ticket can transition from timeout to confirmed, even while new saves are blocked.
        var status = request.Ticket.Status;
        if (status == GameDataSaveRequestStatus.Accepted || status == GameDataSaveRequestStatus.Sending
            || status == GameDataSaveRequestStatus.Indeterminate) return;
        if (!Accept(request, Step.Save)) return;
        if (status != GameDataSaveRequestStatus.SuccessConfirmed)
        {
            Cancel();
            _warn("[IAPManager] 구매 확정 보류: " + status);
            return;
        }
        request.Step = Step.Confirm;
        request.Deadline = _now() + 30;
        try { request.Confirm(); }
        catch (Exception)
        {
            if (_active == request) Cancel();
            _warn("[IAPManager] 구매 확정 요청 실패");
        }
    }

    internal void Confirmation(string product, string transaction, string account, string profile, bool confirmed)
    {
        var request = _active;
        if (!Accept(request, Step.Confirm) || product != request.Product || account != request.Account
            || profile != request.Profile || transaction != request.Transaction) return;
        Cancel();
        if (!confirmed) { _warn("[IAPManager] 스토어 구매 확정 실패"); return; }
        try { request.Present?.Invoke(request.Amount); }
        catch (Exception) { _warn("[IAPManager] 구매 확정 후 연출 미완료"); }
    }

    internal void Pending(string product, string transaction, string receipt, string account, string profile, Action confirm)
    {
        var request = _active;
        // Unattributed restored orders need server reconciliation, not a new user's callback.
        if (!Accept(request, Step.Store) || profile != request.Profile || account != request.Account
            || product != request.Product || confirm == null || string.IsNullOrWhiteSpace(transaction)
            || !MatchesGoogleReceipt(receipt, product, transaction) || !_attempted.Add(Digest(transaction))) return;
        request.Step = Step.Verify;
        request.Deadline = _now() + 30;
        try
        {
            request.Verify(product, transaction, verified =>
            {
                if (!Accept(request, Step.Verify)) return;
                if (!verified || !request.CanGrant())
                {
                    Cancel();
                    _warn("[IAPManager] 영수증 검증 또는 지급 조건 미충족: 구매 확정 보류");
                    return;
                }
                request.Step = Step.Save;
                request.Deadline = double.PositiveInfinity;
                request.Transaction = transaction;
                request.Confirm = confirm;
                try
                {
                    request.Grant(request.Amount);
                    if (!Accept(request, Step.Save)) return;
                    request.Ticket = request.Save() ?? throw new InvalidOperationException("Missing save ticket.");
                    if (_active == request) PollSave();
                }
                catch (Exception)
                {
                    if (_active == request) Cancel();
                    _warn("[IAPManager] 보상 지급 또는 저장 실패: 구매 확정 보류");
                }
            });
        }
        catch (Exception)
        {
            if (_active == request && request.Step == Step.Verify) Cancel();
            _warn("[IAPManager] 영수증 검증 요청 실패");
        }
    }

    private static bool MatchesGoogleReceipt(string receipt, string product, string token)
    {
        if (string.IsNullOrWhiteSpace(receipt)) return false;
        try
        {
            var wrapper = JObject.Parse(receipt);
            if ((string)wrapper["Store"] != "GooglePlay" || (string)wrapper["TransactionID"] != token) return false;
            var payload = JObject.Parse((string)wrapper["Payload"]);
            var purchase = JObject.Parse((string)payload["json"]);
            if (purchase["productIds"] != null && (!(purchase["productIds"] is JArray ids)
                || ids.Count != 1 || (string)ids[0] != product)) return false;
            if (purchase["productId"] != null && (string)purchase["productId"] != product) return false;
            return (purchase["productId"] != null || purchase["productIds"] != null)
                && (string)(purchase["purchaseToken"] ?? purchase["token"]) == token;
        }
        catch (Exception) { return false; }
    }
}

#endif
