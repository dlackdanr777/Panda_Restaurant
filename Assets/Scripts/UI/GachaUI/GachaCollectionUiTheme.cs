using TMPro;
using UnityEngine;

[CreateAssetMenu(menuName = "Panda Restaurant/Gacha Collection UI Theme")]
public sealed class GachaCollectionUiTheme : ScriptableObject
{
    public TMP_FontAsset Font;
    public TMP_FontAsset SoldOutFont;
    public Sprite PandaToken;
    public Sprite CurrencyPill;
    public Sprite Diamond;
    public Sprite PaymentFrame;
    public Sprite PaymentButton;
    public Sprite PaymentCapsuleTop;
    public Sprite PaymentCapsuleBottom;
    public Sprite PaymentLeftCapsuleTop;
    public Sprite PaymentLeftCapsuleBottom;
    public Sprite PaymentRightCapsuleTop;
    public Sprite PaymentRightCapsuleBottom;
    public Sprite PaymentBlueCapsuleTop;
    public Sprite PaymentBlueCapsuleBottom;
    public Sprite PaymentPurpleCapsuleTop;
    public Sprite PaymentPurpleCapsuleBottom;
    public Sprite PaymentClose;
    public Sprite Ticket;
    public Sprite SlotFrame;
    public Sprite ButtonPlate;
    public Sprite WoodFrame;
    public Sprite ExchangeClose;
    public Sprite ExchangeBuy;
    public Sprite ExchangeTitle;
    public Sprite LeftChain;
    public Sprite RightChain;
    public Sprite ExchangeRefresh;
    public Sprite NormalProductFrame;
    public Sprite RareProductFrame;
    public Sprite UniqueProductFrame;
    public Sprite SpecialProductFrame;
    public Sprite DetailFrame;
    public Sprite Star;
    public float EntranceSeconds = .78f;
    public AudioClip ExchangeChainSound;
    [Range(0, 1)] public float ExchangeChainVolume = .6f;
    public AudioClip SoldOutStampSound;
    [Range(0, 1)] public float SoldOutStampVolume = 1f;
    public Color Ink = new Color32(83, 48, 26, 255);
    public Color Cream = new Color32(255, 248, 226, 255);
    public Color Wood = new Color32(174, 112, 69, 255);
    public Color Accent = new Color32(230, 169, 64, 255);
    [Header("Chinese guarantee gauge typography")]
    [Min(1)] public float SimplifiedChineseGuaranteeProgressFontSize = 21.4f;
    public Vector2 SimplifiedChineseGuaranteeProgressPosition = new Vector2(0, -4.8f);
    public Vector2 SimplifiedChineseGuaranteeProgressArea = new Vector2(1036, 31);
    [Min(1)] public float TraditionalChineseGuaranteeProgressFontSize = 21.4f;
    public Vector2 TraditionalChineseGuaranteeProgressPosition = new Vector2(0, -4.8f);
    public Vector2 TraditionalChineseGuaranteeProgressArea = new Vector2(1036, 31);
    [Min(1)] public float SimplifiedChineseGuaranteeNoticeFontSize = 22;
    public Vector2 SimplifiedChineseGuaranteeNoticePosition = new Vector2(12, -31);
    public Vector2 SimplifiedChineseGuaranteeNoticeArea = new Vector2(1036, 25);
    [Min(1)] public float TraditionalChineseGuaranteeNoticeFontSize = 22;
    public Vector2 TraditionalChineseGuaranteeNoticePosition = new Vector2(12, -31);
    public Vector2 TraditionalChineseGuaranteeNoticeArea = new Vector2(1036, 25);
    public static GachaCollectionUiTheme Load() => Resources.Load<GachaCollectionUiTheme>("GachaCollectionUiTheme");
    public Sprite ProductFrame(Rank rank) => rank == Rank.Special ? SpecialProductFrame :
        rank == Rank.Unique ? UniqueProductFrame : rank == Rank.Rare ? RareProductFrame : NormalProductFrame;
}
