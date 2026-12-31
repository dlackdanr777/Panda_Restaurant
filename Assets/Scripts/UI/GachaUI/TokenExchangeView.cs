using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;

public enum TokenExchangeTab { Tickets, Staff, Items, Mixed }
public enum TokenExchangeAvailability { Unavailable, Available, Busy, SoldOut, InsufficientTokens, Owned }

/// <summary>A retained display projection; the service validates the product, price and display version.</summary>
public sealed class TokenExchangeProductView
{
    public string Id, Name, Description, Status;
    public string DataKind, DataId;
    public TokenExchangeAvailability Availability;
    public TokenExchangeTab Category;
    public Sprite Sprite;
    public Rank Rank;
    public long Price;
    public int Quantity, DisplayVersion;
    public bool CanPurchase, SoldOut;
}

public sealed class TokenExchangeSnapshot
{
    public long PandaTokens;
    public bool Busy, CanRefresh;
    public int DisplayVersion, RemainingRefreshes, RefreshLimit = 3;
    public string RefreshMessage;
    public IReadOnlyList<TokenExchangeProductView> Products = Array.Empty<TokenExchangeProductView>();
}

/// <summary>One hanging modal. The view never rolls a catalog, grants a product or alters a wallet.</summary>
public sealed class TokenExchangeView : MonoBehaviour
{
    public const string PrefabResourcePath = "UI/GachaCollection/TokenExchangeView";

    [SerializeField] private GachaCollectionUiTheme _theme;
    private Func<TokenExchangeSnapshot> _read;
    private Action<string, int, Action<bool, string>> _purchase;
    private Action<TokenExchangeTab, int, Action<bool, string>> _refreshCatalog;
    private Action _closed;
    [SerializeField] private RectTransform _board, _content, _balanceFrame, _priceRow, _priceTokenRow;
    [SerializeField] private TextMeshProUGUI _balance, _name, _description, _quantity, _price, _buyLabel, _refreshLabel;
    [SerializeField] private Image _priceToken, _art;
    [SerializeField] private Button _closeButton, _buy, _refresh;
    private string _requestError;
    [SerializeField] private List<ProductCard> _cards = new List<ProductCard>();

    [Header("State appearance (multiplied by the authored frame color)")]
    [SerializeField] private Color _normalTint = Color.white;
    [SerializeField] private Color _selectedTint = new Color32(255, 234, 173, 255);
    [SerializeField] private Color _emptyTint = new Color(1, 1, 1, .4f);
    [Header("Status text")]
    [SerializeField] private string _buyText = "교환하기", _busyText = "확인 중…";
    [SerializeField] private string _emptySlotText = "판매 상품 없음", _emptySelectionText = "판매 상품이 없습니다";
    [SerializeField] private string _emptyDescriptionText = "다음 진열을 기다려 주세요.";
    [SerializeField] private string _quantityPrefix = "교환 수량  ", _refreshPrefix = "남은 새로고침 ";
    [SerializeField] private string _insufficientText = "잔액부족", _ownedText = "보유중", _unavailableText = "교환불가";
    [SerializeField] private string _requestFailedText = "요청을 완료할 수 없습니다.";
    [Header("Presentation (relative to the saved transforms)")]
    [SerializeField] private float _entranceHeight = 1250f, _entranceOvershoot = 14f, _entranceSwing = 2.2f;
    [SerializeField, Min(0)] private float _stampSeconds = .3f;
    [SerializeField] private float _stampStartScale = 1.7f, _stampImpactScale = .94f;

    [Serializable]
    private sealed class ProductCard
    {
        [NonSerialized] public string Id;
        public Button Button;
        public RectTransform PriceGroup;
        public Image Frame, Artwork, Token;
        public Image[] Stars;
        public TextMeshProUGUI Name, Price, Availability;
        public RectTransform Stamp;
        public CanvasGroup StampGroup;
        [NonSerialized] public string OfferId;
        [NonSerialized] public int OfferVersion;
        [NonSerialized] public bool SoldOut;
        [NonSerialized] public bool StampSoundPending;
        [NonSerialized] public float StampStarted = -1;
        // Once the stamp animation finishes and the sound is done, it is not posed again every frame.
        [NonSerialized] public bool StampSettled;
        // Last applied values. Bound=false forces a full apply on the next RebuildCards.
        [NonSerialized] public bool Bound;
        [NonSerialized] public string AppliedNameId;
        [NonSerialized] public bool HasAppliedPrice;
        [NonSerialized] public long AppliedPrice;
        [NonSerialized] public Vector3 BaseStampScale;
        [NonSerialized] public Quaternion BaseStampRotation;
        [NonSerialized] public float BaseStampAlpha;
        [NonSerialized] public Color BaseFrameColor;
    }
    private TokenExchangeSnapshot _snapshot;
    private string _selectedId;
    private bool _requesting, _entering;
    private int _requestVersion;
    private float _refreshAt, _openedAt;
    // Last applied state for the balance/detail area. _detailBound=false forces a full apply on the next Refresh.
    private bool _detailBound;
    private long _appliedBalance;
    private bool _hasAppliedSelectedPrice;
    private long _appliedSelectedPrice;
    private int _appliedQuantity;
    private int _appliedRefreshRemaining, _appliedRefreshLimit;
    private static readonly Unity.Profiling.ProfilerMarker RebuildCardsMarker =
        new Unity.Profiling.ProfilerMarker("TokenExchangeView.RebuildCards");
    private readonly HashSet<string> _confirmedStampSounds = new HashSet<string>();
    private readonly object _chainAudioOwner = new object(), _stampAudioOwner = new object();
    private readonly List<(Button button, UnityAction action)> _listeners = new List<(Button, UnityAction)>();
    private bool _posesCaptured;
    private Vector2 _boardPosition;
    private Vector3 _boardScale;
    private Quaternion _boardRotation;
    private TokenExchangeViewportFitter _viewportFitter;
    public bool IsConfigured { get; private set; }
    public string ConfigurationError { get; private set; }
    public GachaCollectionUiTheme Theme => _theme;
    public bool IsOpen => gameObject.activeSelf;
    public bool IsEntering => _entering;
    public string SelectedProductId => _selectedId;
    public RectTransform Board => _board;

#if UNITY_EDITOR
    // Nonserialized, one-shot ownership. Only an inactive instance in an owned preview scene is admitted.
    private string _editorOwnedSession;
    private GameObject _editorOwnedRoot;
    public bool IsEditorOwnedPresentation => !string.IsNullOrEmpty(_editorOwnedSession);
    public int EditorOwnedListenerCount => IsEditorOwnedPresentation ? _listeners.Count : -1;
    public bool EditorOwnedCloseInputReady => IsEditorOwnedPresentation && _closeButton != null &&
        _closeButton.IsActive() && _closeButton.IsInteractable();
    public bool EditorOwnedAuthoredPoseSettled => IsEditorOwnedPresentation && _posesCaptured && !_entering &&
        (_board.anchoredPosition - _boardPosition).sqrMagnitude < .0001f &&
        Quaternion.Angle(_board.localRotation, _boardRotation) < .001f &&
        (_board.localScale - _boardScale).sqrMagnitude < .0001f;

    public void ConfigureEditorOwnedPresentation(string sessionId, GameObject ownedRoot)
    {
        if (string.IsNullOrEmpty(sessionId) || ownedRoot == null || ownedRoot.activeInHierarchy ||
            !UnityEditor.SceneManagement.EditorSceneManager.IsPreviewScene(ownedRoot.scene) ||
            !transform.IsChildOf(ownedRoot.transform) || gameObject.activeInHierarchy ||
            IsEditorOwnedPresentation || IsConfigured || _posesCaptured ||
            (ownedRoot.hideFlags & HideFlags.HideAndDontSave) != HideFlags.HideAndDontSave ||
            (gameObject.hideFlags & HideFlags.HideAndDontSave) != HideFlags.HideAndDontSave)
            throw new InvalidOperationException("A new inactive QA-owned preview exchange is required before Bind.");
        _editorOwnedSession = sessionId; _editorOwnedRoot = ownedRoot;
        foreach (var feedback in GetComponentsInChildren<GachaButtonInputSound>(true)) feedback.enabled = false;
    }

    public void InvokeEditorOwnedCloseInput(string sessionId)
    {
        RequireEditorOwnedSession(sessionId);
        if (!EditorOwnedCloseInputReady) throw new InvalidOperationException("The owned close input is not ready.");
        _closeButton.onClick.Invoke(); // Production input handler; not pointer/raycast evidence.
    }

    public void ReleaseEditorOwnedPresentation(string sessionId)
    {
        RequireEditorOwnedSession(sessionId);
        ResetSession(); UnbindCallbacks();
        _read = null; _purchase = null; _refreshCatalog = null; _closed = null; IsConfigured = false;
        // Keep the silent ownership marker until destruction, including native OnDisable.
    }

    private void RequireEditorOwnedSession(string sessionId)
    {
        if (!IsEditorOwnedPresentation || _editorOwnedSession != sessionId || _editorOwnedRoot == null ||
            !transform.IsChildOf(_editorOwnedRoot.transform))
            throw new InvalidOperationException("Only the owning QA session may access this exchange hook.");
    }
#endif


    public static TokenExchangeView Attach(Transform parent, GachaCollectionUiTheme theme,
        Func<TokenExchangeSnapshot> snapshot, Action<string, Action<bool, string>> requestPurchase, Action closed = null)
        => Attach(parent, theme, snapshot, requestPurchase == null ? null :
            (Action<string, int, Action<bool, string>>)((id, version, reply) => requestPurchase(id, reply)), null, closed);

    // Compatibility adapter for previews and callers without a scene reference. Never builds UI.
    public static TokenExchangeView Attach(Transform parent, GachaCollectionUiTheme theme,
        Func<TokenExchangeSnapshot> snapshot, Action<string, int, Action<bool, string>> requestPurchase,
        Action<TokenExchangeTab, int, Action<bool, string>> requestRefresh, Action closed = null)
    {
        if (parent == null) { Debug.LogError("TokenExchangeView: parent is missing."); return null; }
        var existing = parent.GetComponentsInChildren<TokenExchangeView>(true);
        if (existing.Length > 1)
        { Debug.LogError("TokenExchangeView: multiple exchange views are connected beneath " + parent.name, parent); return null; }
        TokenExchangeView view;
        bool created = existing.Length == 0;
        if (!created) view = existing[0];
        else
        {
            var prefab = Resources.Load<TokenExchangeView>(PrefabResourcePath);
            if (prefab == null)
            { Debug.LogError("TokenExchangeView: missing prefab Resources/" + PrefabResourcePath); return null; }
            if (!prefab.ValidateLayout(out string error))
            { Debug.LogError("TokenExchangeView: invalid prefab Resources/" + PrefabResourcePath + ": " + error, prefab); return null; }
            view = Instantiate(prefab, parent, false);
            view.gameObject.name = "Token Exchange";
        }
        if (view.Bind(theme, snapshot, requestPurchase, requestRefresh, closed)) return view;
        if (created)
        {
            if (Application.isPlaying) Destroy(view.gameObject);
            else DestroyImmediate(view.gameObject);
        }
        return null;
    }

    // Check the references the view actually uses, independent of names and layout components.
    public bool ValidateLayout(out string error)
    {
        var errors = new List<string>();
        var used = new HashSet<Component>();
        var fitter = GetComponent<TokenExchangeViewportFitter>();
        if (fitter != null && !fitter.ValidateLayout(out string fitError)) errors.Add(fitError);
        void Check(Component value, string field, Transform owner)
        {
            if (value == null) { errors.Add(field + " is missing"); return; }
            if (owner == null || !value.transform.IsChildOf(owner)) errors.Add(field + " belongs to another object hierarchy");
            if (!used.Add(value)) errors.Add(field + " is a duplicate reference");
        }
        Check(_board, nameof(_board), transform); Check(_content, nameof(_content), _board);
        Check(_balanceFrame, nameof(_balanceFrame), transform);
        Check(_priceRow, nameof(_priceRow), _board); Check(_priceTokenRow, nameof(_priceTokenRow), _priceRow);
        Check(_balance, nameof(_balance), _balanceFrame); Check(_name, nameof(_name), _board);
        Check(_description, nameof(_description), _board); Check(_quantity, nameof(_quantity), _board);
        Check(_price, nameof(_price), _priceTokenRow); Check(_priceToken, nameof(_priceToken), _priceTokenRow);
        Check(_art, nameof(_art), _board); Check(_buy, nameof(_buy), _board);
        Check(_buyLabel, nameof(_buyLabel), _buy != null ? _buy.transform : null);
        Check(_refreshLabel, nameof(_refreshLabel), _board); Check(_closeButton, nameof(_closeButton), _board);
        Check(_refresh, nameof(_refresh), _board);
        if (_theme == null) errors.Add("_theme is missing");
        else if (_theme.NormalProductFrame == null || _theme.RareProductFrame == null ||
                 _theme.UniqueProductFrame == null || _theme.SpecialProductFrame == null)
            errors.Add("_theme product frame references are missing");
        if (_cards == null || _cards.Count != 6) errors.Add("_cards must contain the six display slots");
        if (_cards != null)
            for (int i = 0; i < _cards.Count; i++)
            {
                var card = _cards[i]; string path = "_cards[" + i + "]";
                if (card == null) { errors.Add(path + " is missing"); continue; }
                Check(card.Button, path + ".Button", _content);
                var owner = card.Button != null ? card.Button.transform : null;
                Check(card.Frame, path + ".Frame", owner); Check(card.Artwork, path + ".Artwork", owner);
                Check(card.Token, path + ".Token", owner); Check(card.PriceGroup, path + ".PriceGroup", owner);
                Check(card.Name, path + ".Name", owner); Check(card.Price, path + ".Price", owner);
                Check(card.Availability, path + ".Availability", owner); Check(card.Stamp, path + ".Stamp", owner);
                Check(card.StampGroup, path + ".StampGroup", card.Stamp);
                if (card.Stars == null || card.Stars.Length != 5) errors.Add(path + ".Stars must contain five images");
                if (card.Stars != null)
                    for (int j = 0; j < card.Stars.Length; j++) Check(card.Stars[j], path + ".Stars[" + j + "]", owner);
            }
        error = string.Join("; ", errors);
        return errors.Count == 0;
    }

    public bool Bind(GachaCollectionUiTheme theme, Func<TokenExchangeSnapshot> snapshot,
        Action<string, int, Action<bool, string>> requestPurchase,
        Action<TokenExchangeTab, int, Action<bool, string>> requestRefresh, Action closed = null)
    {
        // A service rebind must never capture a partially animated pose as the authored pose.
        ResetSession();
        UnbindCallbacks();
        if (theme != null) _theme = theme;
        if (!ValidateLayout(out string error)) return RejectConfiguration(error);
        if (snapshot == null || requestPurchase == null) return RejectConfiguration("snapshot or purchase callback is missing");
        CaptureAuthoredPoses();
        _read = snapshot; _purchase = requestPurchase; _refreshCatalog = requestRefresh; _closed = closed;
        _viewportFitter = GetComponent<TokenExchangeViewportFitter>();
        IsConfigured = true; ConfigurationError = null;
        BindCallbacks();
#if UNITY_EDITOR
        var sound = IsEditorOwnedPresentation ? null : SoundManager.TryGetExistingInstance();
#else
        var sound = SoundManager.TryGetExistingInstance();
#endif
        if (sound != null)
        { sound.PreloadAudioClip(_theme.ExchangeChainSound); sound.PreloadAudioClip(_theme.SoldOutStampSound); }
        return true;
    }

    private bool RejectConfiguration(string error)
    {
        IsConfigured = false;
        UnbindCallbacks();
        SetVisible(false);
        _read = null; _purchase = null; _refreshCatalog = null;
        if (ConfigurationError != error)
            Debug.LogError("TokenExchangeView '" + name + "' (Resources/" + PrefabResourcePath + "): " + error, this);
        ConfigurationError = error;
        return false;
    }

    private void CaptureAuthoredPoses()
    {
        if (_posesCaptured) return;
        _boardPosition = _board.anchoredPosition; _boardRotation = _board.localRotation; _boardScale = _board.localScale;
        foreach (var card in _cards)
        {
            card.BaseStampScale = card.Stamp.localScale; card.BaseStampRotation = card.Stamp.localRotation;
            card.BaseStampAlpha = card.StampGroup.alpha; card.BaseFrameColor = card.Frame.color;
        }
        _posesCaptured = true;
    }

    private void RestoreAuthoredPoses()
    {
        if (!_posesCaptured) return;
        if (_board != null && _board.IsChildOf(transform))
        { _board.anchoredPosition = _boardPosition; _board.localRotation = _boardRotation; _board.localScale = _boardScale; }
        if (_cards != null) foreach (var card in _cards)
        {
            if (card == null) continue;
            if (card.Stamp != null && card.Stamp.IsChildOf(transform))
            { card.Stamp.localScale = card.BaseStampScale; card.Stamp.localRotation = card.BaseStampRotation; }
            if (card.StampGroup != null && card.StampGroup.transform.IsChildOf(transform)) card.StampGroup.alpha = card.BaseStampAlpha;
            card.StampStarted = -1;
            card.StampSettled = false;
        }
    }

    private void BindCallbacks()
    {
        void Listen(Button button, UnityAction action)
        { button.onClick.AddListener(action); _listeners.Add((button, action)); }
#if UNITY_EDITOR
        if (!IsEditorOwnedPresentation)
        {
#endif
            GachaButtonInputSound.Bind(_closeButton, SoundEffectType.ButtonExitSound);
            GachaButtonInputSound.Bind(_buy); GachaButtonInputSound.Bind(_refresh);
#if UNITY_EDITOR
        }
#endif
        Listen(_closeButton, () => SetVisible(false)); Listen(_buy, RequestPurchase); Listen(_refresh, RequestRefresh);
        for (int i = 0; i < _cards.Count; i++)
        {
            int index = i;
#if UNITY_EDITOR
            if (!IsEditorOwnedPresentation)
#endif
            GachaButtonInputSound.Bind(_cards[index].Button, canPlay: () => index < _cards.Count && !_cards[index].SoldOut);
            Listen(_cards[index].Button, () => SelectCard(index));
        }
    }

    private void UnbindCallbacks()
    {
        foreach (var listener in _listeners)
            if (listener.button != null) listener.button.onClick.RemoveListener(listener.action);
        _listeners.Clear();
    }

    public bool SetVisible(bool visible)
    {
        if (!visible)
        {
            bool wasOpen = IsOpen;
            _entering = false; RestoreAuthoredPoses();
            gameObject.SetActive(false);
            if (wasOpen) _closed?.Invoke();
            return true;
        }
        if (!IsConfigured) return false;
        if (!ValidateLayout(out string error)) return RejectConfiguration(error);
        if (IsOpen) return true;
        _openedAt = Time.realtimeSinceStartup; _refreshAt = 0; _entering = true;
        InvalidateAppliedState();
        gameObject.SetActive(true); transform.SetAsLastSibling(); Refresh();
        // This Refresh already shows the latest state, so the first TickPresentation does not refresh again.
        _refreshAt = _openedAt + .5f;
        TickPresentation(_openedAt);
#if UNITY_EDITOR
        if (!IsEditorOwnedPresentation)
#endif
        SoundManager.TryGetExistingInstance()?.PlayPresentationEffect(EffectType.None,
            _theme.ExchangeChainSound, _theme.ExchangeChainVolume, owner: _chainAudioOwner, maxConcurrent: 1);
        return true;
    }
    /// <summary>A service replacement invalidates view callbacks without cancelling an in-flight save.</summary>
    public void ResetSession()
    {
        ++_requestVersion; _requesting = false; _snapshot = null; _selectedId = null; _refreshAt = 0; _requestError = null;
        InvalidateAppliedState();
        if (_cards != null) foreach (var card in _cards)
        {
            if (card == null) continue;
            card.OfferId = null; card.OfferVersion = 0; card.SoldOut = false; card.StampStarted = -1; card.StampSettled = false;
            if (card.Stamp != null && card.Stamp.IsChildOf(transform)) card.Stamp.gameObject.SetActive(false);
        }
        SetVisible(false);
    }

    private void InvalidateAppliedState()
    {
        _detailBound = false;
        if (_cards != null) foreach (var card in _cards) if (card != null) card.Bound = false;
    }

    public void SelectProduct(string id)
    {
        if (_requesting || _entering || _snapshot == null || FindProduct(_snapshot.Products, id) == null) return;
        _selectedId = id; _requestError = null; RebuildCards();
    }

    private static TokenExchangeProductView FindProduct(IReadOnlyList<TokenExchangeProductView> products, string id)
    {
        if (products == null) return null;
        for (int i = 0; i < products.Count; i++)
            if (products[i] != null && products[i].Id == id) return products[i];
        return null;
    }

    public void Refresh()
    {
        if (!IsConfigured || _read == null) return;
        _snapshot = _read() ?? new TokenExchangeSnapshot { Busy = true };
        if (!_detailBound || _appliedBalance != _snapshot.PandaTokens)
        {
            _appliedBalance = _snapshot.PandaTokens;
            _balance.text = _snapshot.PandaTokens.ToString("N0");
        }
        RebuildCards();
    }

    // Values are compared on every call, because callers may change products inside the same snapshot.
    // Only properties that actually changed are applied, and strings are built only on change.
    private void RebuildCards()
    {
        if (_snapshot == null) return;
        using (RebuildCardsMarker.Auto())
        {
        var products = _snapshot.Products ?? Array.Empty<TokenExchangeProductView>();
        int productCount = Mathf.Min(products.Count, 6);
        TokenExchangeProductView selected = null;
        for (int i = 0; i < productCount; i++)
            if (products[i] != null && products[i].Id == _selectedId) { selected = products[i]; break; }
        if (selected == null && productCount > 0) selected = products[0];
        _selectedId = selected?.Id;
        bool locked = _entering || _requesting || _snapshot.Busy;
        bool visible = IsOpen && gameObject.activeInHierarchy;
        float now = Time.realtimeSinceStartup;
        for (int i = 0; i < _cards.Count; i++)
        {
            ProductCard card = _cards[i];
            if (!card.Button.gameObject.activeSelf) card.Button.gameObject.SetActive(true);
            TokenExchangeProductView product = i < productCount ? products[i] : null;
            card.Id = product?.Id;
            if (!card.Bound || card.AppliedNameId != card.Id)
            {
                card.Button.name = product == null ? "Unavailable Slot " + i : "Product " + product.Id;
                card.AppliedNameId = card.Id;
            }
            card.Button.interactable = !_entering && !_requesting && product != null;
            card.Frame.sprite = _theme.ProductFrame(product?.Rank ?? Rank.Normal1);
            card.Frame.color = card.BaseFrameColor * (product == null ? _emptyTint :
                product.Id == _selectedId ? _selectedTint : _normalTint);
            PandaLocalizedImage.SetSprite(card.Artwork, product?.Sprite); card.Artwork.enabled = card.Artwork.sprite != null;
            PandaEnglish.BindResolver(card.Name, "exchange:" + (product == null ? "empty" : product.DataKind + ":" + product.DataId) + ":name",
                () => product == null ? PandaEnglish.Text("exchange.empty.slot", _emptySlotText) : ProductCardName(product));
            if (product == null)
            {
                if (!card.Bound || card.HasAppliedPrice) { card.Price.text = ""; card.HasAppliedPrice = false; }
            }
            else if (!card.Bound || !card.HasAppliedPrice || card.AppliedPrice != product.Price)
            {
                card.Price.text = product.Price.ToString("N0");
                card.HasAppliedPrice = true; card.AppliedPrice = product.Price;
            }
            card.Token.enabled = product != null;
            PandaEnglish.BindResolver(card.Availability, "exchange:" + (product?.Id ?? "empty") + ":availability",
                () => product == null ? "" : CompactAvailability(product));
            bool sameOffer = product == null
                ? card.OfferId == null
                : card.OfferId == product.Id && card.OfferVersion == product.DisplayVersion;
            bool soldOut = product?.SoldOut == true;
            bool animate = visible && sameOffer && soldOut && !card.SoldOut;
            if (!sameOffer || !soldOut || !visible) card.StampStarted = -1;
            if (animate) card.StampStarted = now;
            if (!sameOffer || !soldOut) card.StampSoundPending = false;
            // The service's successful save callback is the only source of this token.
            // A retained/restored SOLD OUT snapshot by itself cannot produce sound.
            if (soldOut && card.StampStarted >= 0 && _confirmedStampSounds.Count != 0 &&
                _confirmedStampSounds.Remove(OfferKey(product.DisplayVersion, product.Id)))
                card.StampSoundPending = true;
            if (!sameOffer || soldOut != card.SoldOut || animate || card.StampSoundPending) card.StampSettled = false;
            card.OfferId = product?.Id; card.OfferVersion = product?.DisplayVersion ?? 0; card.SoldOut = soldOut;
            if (card.Stamp.gameObject.activeSelf != soldOut) card.Stamp.gameObject.SetActive(soldOut);
            UpdateStamp(card, now);
            for (int star = 0; star < card.Stars.Length; star++)
                card.Stars[star].enabled = product != null && product.Category != TokenExchangeTab.Tickets && star <= (int)product.Rank;
            card.Bound = true;
        }
        string selectedIdentity = selected?.Id ?? "empty";
        PandaEnglish.BindResolver(_name, "exchange:" + selectedIdentity + ":detail-name",
            () => selected == null ? PandaEnglish.Text("exchange.empty.selection", _emptySelectionText) : ProductText(selected, "name"));
        string shownError = _requestError;
        bool isDefaultError = shownError == _requestFailedText;
        PandaEnglish.BindResolver(_description, "exchange:" + selectedIdentity + ":description",
            () => (shownError == null ? null : isDefaultError ? PandaEnglish.Text("exchange.failed", _requestFailedText) : PandaEnglish.SourceText("gacha.error", shownError))
                ?? (selected == null ? PandaEnglish.Text("exchange.empty.description", _emptyDescriptionText) : ProductText(selected, "description")));
        int quantity = selected == null ? int.MinValue : selected.Quantity;
        if (!_detailBound || _appliedQuantity != quantity)
        {
            bool hasQuantity = selected != null;
            int shownQuantity = quantity;
            PandaEnglish.BindResolver(_quantity, "exchange:quantity",
                () => hasQuantity ? PandaEnglish.Format("exchange.quantity", _quantityPrefix + "{0}", shownQuantity) : "");
            _appliedQuantity = quantity;
        }
        SetSelectedPrice(selected);
        PandaLocalizedImage.SetSprite(_art, selected?.Sprite); _art.enabled = _art.sprite != null;
        _buy.interactable = !locked && selected != null && selected.CanPurchase && !selected.SoldOut;
        bool busyForLabel = _requesting || _snapshot.Busy;
        PandaEnglish.BindResolver(_buyLabel,"exchange.action",()=>busyForLabel ? PandaEnglish.Text("exchange.busy",_busyText) : PandaEnglish.Text("exchange.buy",_buyText));
        _refresh.interactable = !locked && _refreshCatalog != null && _snapshot.CanRefresh;
        if (!_detailBound || _appliedRefreshRemaining != _snapshot.RemainingRefreshes ||
            _appliedRefreshLimit != _snapshot.RefreshLimit)
        {
            int shownRemaining = _snapshot.RemainingRefreshes, shownLimit = _snapshot.RefreshLimit;
            PandaEnglish.BindResolver(_refreshLabel, "exchange:refresh-remaining",
                () => PandaEnglish.Format("exchange.refresh.remaining", _refreshPrefix + "{0}/{1}", shownRemaining, shownLimit));
            _appliedRefreshRemaining = _snapshot.RemainingRefreshes; _appliedRefreshLimit = _snapshot.RefreshLimit;
        }
        _detailBound = true;
        }
    }

    private static string OfferKey(int version, string id) => version + ":" + id;

    // Rebuild the price-row layout immediately only when the displayed price changes.
    private void SetSelectedPrice(TokenExchangeProductView selected)
    {
        bool hasPrice = selected != null;
        long price = hasPrice ? selected.Price : 0;
        if (_detailBound && hasPrice == _hasAppliedSelectedPrice && price == _appliedSelectedPrice) return;
        _hasAppliedSelectedPrice = hasPrice; _appliedSelectedPrice = price;
        _price.text = hasPrice ? price.ToString("N0") : "";
        _price.ForceMeshUpdate();
        LayoutRebuilder.ForceRebuildLayoutImmediate(_priceTokenRow);
        LayoutRebuilder.ForceRebuildLayoutImmediate(_priceRow);
    }

    private void SelectCard(int index)
    {
        if (_entering || _requesting || _snapshot == null || index >= _cards.Count || _cards[index].Id == null)
            return;
        _selectedId = _cards[index].Id;
        _requestError = null;
        RebuildCards();
    }

    private void UpdateStamp(ProductCard card, float now)
    {
        if (!card.SoldOut || card.StampSettled) return;
        float t = card.StampStarted < 0 ? 1 : PresentationProgress(now - card.StampStarted, _stampSeconds);
        float scale = t < .65f ? Mathf.Lerp(_stampStartScale, _stampImpactScale, t / .65f) : Mathf.Lerp(_stampImpactScale, 1, (t - .65f) / .35f);
        card.Stamp.localScale = card.BaseStampScale * scale;
        card.Stamp.localRotation = card.BaseStampRotation;
        card.StampGroup.alpha = card.BaseStampAlpha * Mathf.Clamp01(t * 5);
        if (card.StampSoundPending && t >= .65f)
        {
            card.StampSoundPending = false;
            if (isActiveAndEnabled
#if UNITY_EDITOR
                && !IsEditorOwnedPresentation
#endif
                )
                SoundManager.TryGetExistingInstance()?.PlayPresentationEffect(EffectType.None,
                    _theme.SoldOutStampSound, _theme.SoldOutStampVolume, owner: _stampAudioOwner);
        }
        // Pose is final (t=1) and no sound is pending. Keep StampStarted so a late save-confirm token still works.
        if (t >= 1 && !card.StampSoundPending) card.StampSettled = true;
    }

    private string CompactAvailability(TokenExchangeProductView product)
    {
        if (product.CanPurchase || product.SoldOut) return "";
        switch (product.Availability)
        {
            case TokenExchangeAvailability.InsufficientTokens: return PandaEnglish.Text("exchange.insufficient", _insufficientText);
            case TokenExchangeAvailability.Owned: return PandaEnglish.Text("exchange.owned", _ownedText);
            case TokenExchangeAvailability.Busy: return PandaEnglish.Text("exchange.busy", _busyText);
            default: return PandaEnglish.Text("exchange.unavailable", _unavailableText);
        }
    }

    private void RequestPurchase()
    {
        if (!IsConfigured || _entering || _requesting || _snapshot == null || _snapshot.Busy) return;
        TokenExchangeProductView selected = FindProduct(_snapshot.Products, _selectedId);
        if (selected == null || !selected.CanPurchase || selected.SoldOut) return;
        string offer = OfferKey(selected.DisplayVersion, selected.Id);
        BeginRequest(reply => _purchase(selected.Id, selected.DisplayVersion, reply),
            () => { if (isActiveAndEnabled) _confirmedStampSounds.Add(offer); });
    }

    private void RequestRefresh()
    {
        if (_entering || _requesting || _snapshot == null || _snapshot.Busy || _refreshCatalog == null ||
            !_snapshot.CanRefresh) return;
        BeginRequest(reply => _refreshCatalog(TokenExchangeTab.Mixed, _snapshot.DisplayVersion, reply));
    }

    private void BeginRequest(Action<Action<bool, string>> request, Action confirmed = null)
    {
        _requestError = null; _requesting = true; int version = ++_requestVersion; RebuildCards(); bool replied = false;
        try
        {
            request((success, message) =>
            {
                if (this == null || replied || version != _requestVersion) return;
                replied = true; _requesting = false;
                if (success) confirmed?.Invoke();
                _requestError = success ? null : string.IsNullOrEmpty(message) ? _requestFailedText : message;
                Refresh();
            });
        }
        catch (Exception exception)
        {
            if (version != _requestVersion) return;
            _requesting = false; _requestError = exception.Message; Refresh();
        }
    }

    private void OnDisable()
    {
        PandaLocale.Changed -= RefreshLanguage;
        _entering = false;
        RestoreAuthoredPoses();
        _confirmedStampSounds.Clear();
        if (_cards != null) foreach (var card in _cards) if (card != null) card.StampSoundPending = false;
#if UNITY_EDITOR
        var sound = IsEditorOwnedPresentation ? null : SoundManager.TryGetExistingInstance();
#else
        var sound = SoundManager.TryGetExistingInstance();
#endif
        if (sound != null)
        { sound.StopPresentationEffects(_chainAudioOwner); sound.StopPresentationEffects(_stampAudioOwner); }
    }

    private void OnDestroy() => UnbindCallbacks();

    private static float PresentationProgress(float elapsed, float seconds)
        => seconds <= 0 || float.IsNaN(seconds) || float.IsInfinity(seconds) ? 1 : Mathf.Clamp01(elapsed / seconds);

    /// <summary>Runtime and the isolated editor preview share the same unscaled presentation clock.</summary>
    public void TickPresentation(float now)
    {
        if (!IsConfigured || !IsOpen) return;
        _viewportFitter?.Refresh();
        if (_entering)
        {
            float t = PresentationProgress(now - _openedAt, _theme.EntranceSeconds);
            float y, angle;
            if (t < .58f) { float fall = t / .58f; y = Mathf.Lerp(_entranceHeight, -_entranceOvershoot, fall * fall); angle = 0; }
            else
            {
                float settle = (t - .58f) / .42f;
                y = -_entranceOvershoot * Mathf.Exp(-5 * settle) * Mathf.Cos(settle * Mathf.PI * 3);
                angle = _entranceSwing * Mathf.Sin(settle * Mathf.PI * 4) * Mathf.Exp(-4 * settle);
            }
            _board.anchoredPosition = _boardPosition + new Vector2(0, t >= 1 ? 0 : y);
            _board.localRotation = _boardRotation * Quaternion.Euler(0, 0, t >= 1 ? 0 : angle);
            if (t >= 1) { _entering = false; RebuildCards(); }
        }
        if (now >= _refreshAt) { _refreshAt = now + .5f; Refresh(); }
        foreach (var card in _cards) UpdateStamp(card, now);
    }

    private void Update() { if (Application.isPlaying) TickPresentation(Time.realtimeSinceStartup); }
    private void OnEnable()
    {
        PandaLocale.Changed -= RefreshLanguage;
        PandaLocale.Changed += RefreshLanguage;
        RefreshLanguage();
    }


    private void RefreshLanguage()
    {
        InvalidateAppliedState();
        RebuildCards(); // Retained display only; never re-read or transact on a language change.
    }


    private static string ProductText(TokenExchangeProductView product, string field)
    {
        string korean = field == "name" ? product.Name : product.Description;
        return !string.IsNullOrEmpty(product.DataId)
            ? PandaEnglish.DataText(product.DataKind, product.DataId, field, korean)
            : PandaEnglish.Text("exchange.product." + product.Id + "." + field, korean);
    }

    public static string ProductCardNameKey(TokenExchangeProductView product)
    {
        if (product == null) return "exchange.empty.slot";
        string key = !string.IsNullOrEmpty(product.DataId) ? PandaEnglish.DataKey(product.DataKind,product.DataId,"name") : "exchange.product."+product.Id+".name";
        if (!string.IsNullOrEmpty(product.DataId))
        {
            string card = PandaEnglish.DataKey(product.DataKind,product.DataId,"cardName");
            if (PandaLocale.Current != "en" && PandaLocale.HasTranslation(PandaLocale.Current, card)) return card;
            string compact = PandaEnglish.DataKey(product.DataKind,product.DataId,"shortName");
            if (PandaLocale.HasTranslation(PandaLocale.Current, compact)) return compact;
        }
        return key;
    }

    private static string ProductCardName(TokenExchangeProductView product)
        => PandaEnglish.Text(ProductCardNameKey(product),product.Name);

}
