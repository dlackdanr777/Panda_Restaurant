using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

public static class Utility
{
    private static readonly string[] MoneySuffix = { "A", "B", "C", "D", "E", "F", "G", "H", "I", "J" };

    /// <summary>모든 열이 비어 CSV 데이터 구간이 끝났는지 확인합니다.</summary>
    public static bool IsCsvDataEndRow(string[] row)
    {
        if (row == null || row.Length == 0)
            return true;

        for (int i = 0; i < row.Length; i++)
        {
            if (!string.IsNullOrWhiteSpace(row[i]))
                return false;
        }

        return true;
    }

    public static string ConvertToMoney(long value)
    {
        if (value < 100_000)
            return value.ToString("N0");

        string[] suffix = MoneySuffix;
        int index = 0;
        double displayValue = value;

        // 10만(a) 이후 0이 6개씩 늘어날 때마다 b, c, d...
        displayValue = value / 100_000d;
        while (displayValue >= 1000000 && index < suffix.Length - 1)
        {
            displayValue /= 1000000d;
            index++;
        }

        return $"{displayValue:0.#}{suffix[index]}";
    }

    /// <summary>총문자열 갯수와 문자열을 받아 문자열 앞쪽에 -를 넣어주는 함수</summary>
    public static string StringAddHyphen(string str, int strLength)
    {
        if (strLength <= str.Length)
            return str;

        StringBuilder strBuilder = new StringBuilder();
        int cnt = strLength - str.Length;

        for (int i = 0; i < cnt; ++i)
            strBuilder.Append("-");

        strBuilder.Append(str);
        return strBuilder.ToString();
    }

    public static string SetStringColor(string str, ColorType colorType)
    {
        return "<color=" + ColorToHex(GetColor(colorType)) + ">" + str + "</color>";
    }


    // Known client shop failure messages only; arbitrary server text remains unchanged.
    public static string GetShopFailureDisplay(string korean)
    {
        string key = korean switch
        {
            "다시 시도해 주세요." => "shop.retry",
            "평점이 부족합니다..." => "shop.lowRating",
            "골드가 부족합니다..." => "shop.lowCoins",
            "다이아가 부족합니다..." => "shop.lowDiamonds",
            "골드가 부족하거나 가격이 올바르지 않습니다." => "shop.invalidPrice",
            _ => string.Empty
        };
        return string.IsNullOrEmpty(key) ? korean : PandaEnglish.Text(key, korean);
    }

    public static string FurnitureTypeStringConverter(FurnitureType type)
    {
        return type switch
        {
            FurnitureType.Table1 => PandaEnglish.Text("category.furniture.Table1", "테이블1"),
            FurnitureType.Table2 => PandaEnglish.Text("category.furniture.Table2", "테이블2"),
            FurnitureType.Table3 => PandaEnglish.Text("category.furniture.Table3", "테이블3"),
            FurnitureType.Table4 => PandaEnglish.Text("category.furniture.Table4", "테이블4"),
            FurnitureType.Table5 => PandaEnglish.Text("category.furniture.Table5", "테이블5"),
            FurnitureType.Counter => PandaEnglish.Text("category.furniture.Counter", "카운터"),
            FurnitureType.Rack => PandaEnglish.Text("category.furniture.Rack", "선반"),
            FurnitureType.Frame => PandaEnglish.Text("category.furniture.Frame", "액자"),
            FurnitureType.Flower => PandaEnglish.Text("category.furniture.Flower", "화분"),
            FurnitureType.Acc => PandaEnglish.Text("category.furniture.Acc", "조명"),
            FurnitureType.Wallpaper => PandaEnglish.Text("category.furniture.Wallpaper", "벽지"),
            _ => string.Empty
        };
    }

    public static string KitchenUtensilTypeStringConverter(KitchenUtensilType type)
    {
        return type switch
        {
            KitchenUtensilType.Burner1 => PandaEnglish.Text("category.kitchen.Burner1", "조리기1"),
            KitchenUtensilType.Burner2 => PandaEnglish.Text("category.kitchen.Burner2", "조리기2"),
            KitchenUtensilType.Burner3 => PandaEnglish.Text("category.kitchen.Burner3", "조리기3"),
            KitchenUtensilType.Burner4 => PandaEnglish.Text("category.kitchen.Burner4", "조리기4"),
            KitchenUtensilType.Burner5 => PandaEnglish.Text("category.kitchen.Burner5", "조리기5"),
            KitchenUtensilType.Fridge => PandaEnglish.Text("category.kitchen.Fridge", "냉장고"),
            KitchenUtensilType.Cabinet => PandaEnglish.Text("category.kitchen.Cabinet", "장식장"),
            KitchenUtensilType.Window => PandaEnglish.Text("category.kitchen.Window", "창문"),
            KitchenUtensilType.Sink => PandaEnglish.Text("category.kitchen.Sink", "싱크대"),
            KitchenUtensilType.CookingTools => PandaEnglish.Text("category.kitchen.CookingTools", "조리 기구"),
            KitchenUtensilType.Kitchenrack => PandaEnglish.Text("category.kitchen.Kitchenrack", "주방 선반"),
            _ => string.Empty
        };
    }

    public static bool EqualStaffType(this EquipStaffType type1, EquipStaffType type2)
    {
        return type1 == type2;
    }

    public static void BindStaffRole(TMPro.TMP_Text target, EquipStaffType type)
    {
        string korean = type switch
        {
            EquipStaffType.Manager => "매니저",
            EquipStaffType.Marketer => "치어리더",
            EquipStaffType.Waiter => "웨이터",
            EquipStaffType.Cleaner => "청소부",
            EquipStaffType.Guard => "경호원",
            EquipStaffType.Chef => "주방장",
            _ => string.Empty
        };
        if (korean.Length == 0) PandaEnglish.Clear(target);
        else PandaEnglish.Bind(target, "staff.role:" + type, "category.staff." + type, korean);
    }

    public static string StaffTypeStringConverter(EquipStaffType type)
    {
        return type switch
        {
            EquipStaffType.Manager => PandaEnglish.Text("category.staff.Manager", "매니저"),
            EquipStaffType.Marketer => PandaEnglish.Text("category.staff.Marketer", "치어리더"),
            EquipStaffType.Waiter => PandaEnglish.Text("category.staff.Waiter", "웨이터"),
            //EquipStaffType.Waiter2 => "웨이터2",
            EquipStaffType.Cleaner => PandaEnglish.Text("category.staff.Cleaner", "청소부"),
            EquipStaffType.Guard => PandaEnglish.Text("category.staff.Guard", "경호원"),
            EquipStaffType.Chef => PandaEnglish.Text("category.staff.Chef", "주방장"),
            //EquipStaffType.Chef2 => "부주방장",
            _ => string.Empty
        };
    }

    public static string StaffTypeStringConverter(StaffGroupType type)
    {
        return type switch
        {
            StaffGroupType.Manager => PandaEnglish.Text("category.staff.Manager", "매니저"),
            StaffGroupType.Marketer => PandaEnglish.Text("category.staff.Marketer", "치어리더"),
            StaffGroupType.Waiter => PandaEnglish.Text("category.staff.Waiter", "웨이터"),
            StaffGroupType.Cleaner => PandaEnglish.Text("category.staff.Cleaner", "청소부"),
            StaffGroupType.Guard => PandaEnglish.Text("category.staff.Guard", "경호원"),
            StaffGroupType.Chef => PandaEnglish.Text("category.staff.Chef", "주방장"),
            _ => string.Empty
        };
    }

    public static string FoodTypeStringConverter(FoodType type)
    {
        return type switch
        {
            FoodType.None => PandaEnglish.Text("category.food.None", "없음"),
            FoodType.Natural => PandaEnglish.Text("category.food.Natural", "내추럴"),
            FoodType.Traditional => PandaEnglish.Text("category.food.Traditional", "전통적"),
            FoodType.Vintage => PandaEnglish.Text("category.food.Vintage", "빈티지"),
            FoodType.Luxury => PandaEnglish.Text("category.food.Luxury", "럭셔리"),
            FoodType.Modern => PandaEnglish.Text("category.food.Modern", "모던"),
            FoodType.Cozy => PandaEnglish.Text("category.food.Cozy", "코지"),
            FoodType.Tropical => PandaEnglish.Text("category.food.Tropical", "트로피컬"),
            _ => throw new System.Exception("해당 타입이 이상합니다: " + type)
        };
    }

    public static FoodType GetFoodType(string foodTypeStr)
    {
        return foodTypeStr switch
        {
            "내추럴" => FoodType.Natural,
            "전통적" => FoodType.Traditional,
            "빈티지" => FoodType.Vintage,
            "럭셔리" => FoodType.Luxury,
            "모던" => FoodType.Modern,
            "코지" => FoodType.Cozy,
            "트로피컬" => FoodType.Tropical,
            _ => throw new System.Exception("해당 음식 문자열이 이상합니다: " + foodTypeStr)
        };
    }


    public static string GachaItemRankStringConverter(Rank rank)
    {
        return rank switch
        {
            Rank.Normal1 => PandaEnglish.Text("category.rank.Normal1", "노말"),
            Rank.Normal2 => PandaEnglish.Text("category.rank.Normal2", "노말"),
            Rank.Rare => PandaEnglish.Text("category.rank.Rare", "레어"),
            Rank.Unique => PandaEnglish.Text("category.rank.Unique", "유니크"),
            Rank.Special => PandaEnglish.Text("category.rank.Special", "스페셜"),
            _ => string.Empty
        };
    }

    public static string GetGachaItemUpgradeTypeName(UpgradeType type)
    {
        switch (type)
        {
            case UpgradeType.UPGRADE01: return PandaEnglish.Text("effect.upgrade.UPGRADE01", "전체 손님 기본 속도");
            case UpgradeType.UPGRADE02: return PandaEnglish.Text("effect.upgrade.UPGRADE02", "모든 메뉴 제작 시간");
            case UpgradeType.UPGRADE03: return PandaEnglish.Text("effect.upgrade.UPGRADE03", "내추럴 메뉴 제작 시간");
            case UpgradeType.UPGRADE04: return PandaEnglish.Text("effect.upgrade.UPGRADE04", "모던 메뉴 제작 시간");
            case UpgradeType.UPGRADE05: return PandaEnglish.Text("effect.upgrade.UPGRADE05", "빈티지 메뉴 제작 시간");
            case UpgradeType.UPGRADE06: return PandaEnglish.Text("effect.upgrade.UPGRADE06", "전통적 메뉴 제작 시간");
            case UpgradeType.UPGRADE07: return PandaEnglish.Text("effect.upgrade.UPGRADE07", "트로피컬 메뉴 제작 시간");
            case UpgradeType.UPGRADE08: return PandaEnglish.Text("effect.upgrade.UPGRADE08", "럭셔리 메뉴 제작 시간");
            case UpgradeType.UPGRADE09: return PandaEnglish.Text("effect.upgrade.UPGRADE09", "코지 메뉴 제작 시간");
            case UpgradeType.UPGRADE10: return PandaEnglish.Text("effect.upgrade.UPGRADE10", "모든 메뉴 판매 가격");
            case UpgradeType.UPGRADE11: return PandaEnglish.Text("effect.upgrade.UPGRADE11", "내추럴 메뉴 수익");
            case UpgradeType.UPGRADE12: return PandaEnglish.Text("effect.upgrade.UPGRADE12", "모던 메뉴 수익");
            case UpgradeType.UPGRADE13: return PandaEnglish.Text("effect.upgrade.UPGRADE13", "빈티지 메뉴 수익");
            case UpgradeType.UPGRADE14: return PandaEnglish.Text("effect.upgrade.UPGRADE14", "전통적 메뉴 수익");
            case UpgradeType.UPGRADE15: return PandaEnglish.Text("effect.upgrade.UPGRADE15", "트로피컬 메뉴 수익");
            case UpgradeType.UPGRADE16: return PandaEnglish.Text("effect.upgrade.UPGRADE16", "럭셔리 메뉴 수익");
            case UpgradeType.UPGRADE17: return PandaEnglish.Text("effect.upgrade.UPGRADE17", "코지 메뉴 수익");
            case UpgradeType.UPGRADE18: return PandaEnglish.Text("effect.upgrade.UPGRADE18", "전체 스텝 스킬 시간");
            case UpgradeType.UPGRADE19: return PandaEnglish.Text("effect.upgrade.UPGRADE19", "매니저 스텝 스킬 시간");
            case UpgradeType.UPGRADE20: return PandaEnglish.Text("effect.upgrade.UPGRADE20", "웨이터 스텝 스킬 시간");
            case UpgradeType.UPGRADE21: return PandaEnglish.Text("effect.upgrade.UPGRADE21", "주방장 스텝 스킬 시간");
            case UpgradeType.UPGRADE22: return PandaEnglish.Text("effect.upgrade.UPGRADE22", "치어리더 스텝 스킬 시간");
            case UpgradeType.UPGRADE23: return PandaEnglish.Text("effect.upgrade.UPGRADE23", "청소부 스텝 스킬 시간");
            case UpgradeType.UPGRADE24: return PandaEnglish.Text("effect.upgrade.UPGRADE24", "가드 스텝 스킬 시간");
            case UpgradeType.UPGRADE25: return PandaEnglish.Text("effect.upgrade.UPGRADE25", "매니저 스텝 이동 속도");
            case UpgradeType.UPGRADE26: return PandaEnglish.Text("effect.upgrade.UPGRADE26", "주방장 스텝 이동 속도");
            case UpgradeType.UPGRADE27: return PandaEnglish.Text("effect.upgrade.UPGRADE27", "청소부 스텝 이동 속도");
            case UpgradeType.UPGRADE28: return PandaEnglish.Text("effect.upgrade.UPGRADE28", "가드 스텝 이동 속도");
            case UpgradeType.UPGRADE29: return PandaEnglish.Text("effect.upgrade.UPGRADE29", "피버 타임 시간");
            case UpgradeType.UPGRADE30: return PandaEnglish.Text("effect.upgrade.UPGRADE30", "최대 줄서기 손님");
            default: throw new System.Exception("알 수 없는 업그레이드 타입입니다.");
        }
    }

    public static ERestaurantFloorType GetFloorTypeByStr(string str)
    {
        return str switch
        {
            "FLOOR01" => ERestaurantFloorType.Floor1,
            "FLOOR02" => ERestaurantFloorType.Floor2,
            "FLOOR03" => ERestaurantFloorType.Floor3,
            _ => throw new System.Exception("해당 층 수 문자열이 이상합니다: " + str)
        };
    }

    public static string GetFloorStrKrByType(ERestaurantFloorType type)
    {
        return type switch
        {
            ERestaurantFloorType.Floor1 => PandaEnglish.Text("category.floor.Floor1", "1층"),
            ERestaurantFloorType.Floor2 => PandaEnglish.Text("category.floor.Floor2", "VIP룸"),
            ERestaurantFloorType.Floor3 => PandaEnglish.Text("category.floor.Floor3", "3층"),
            _ => throw new System.Exception("해당 층 수 타입이 이상합니다: " + type)
        };
    }

    public static string GetFloorStrEngByType(ERestaurantFloorType type)
    {
        return type switch
        {
            ERestaurantFloorType.Floor1 => PandaLocale.Current == "en" ? "1F" : "1f",
            ERestaurantFloorType.Floor2 => PandaLocale.Current == "en" ? "VIP" : "vip",
            ERestaurantFloorType.Floor3 => PandaLocale.Current == "en" ? "3F" : "3f",
            _ => throw new System.Exception("해당 층 수 타입이 이상합니다: " + type)
        };
    }


    public static void BindFloorDisplay(TMPro.TMP_Text target, ERestaurantFloorType floor)
    {
        PandaEnglish.BindResolver(target, "floor.status:" + floor, () => GetFloorStrEngByType(floor));
    }

    public static Color GetFloorColor(ERestaurantFloorType floor)
    {
        return floor switch
        {
            ERestaurantFloorType.Floor1 => HexToColor(new Vector3Int(183, 209, 150)),
            ERestaurantFloorType.Floor2 => HexToColor(new Vector3Int(150, 215, 237)),
            ERestaurantFloorType.Floor3 => HexToColor(new Vector3Int(255, 212, 144)),
            _ => throw new System.Exception("해당 층 수 타입이 이상합니다: " + floor)
        };
    }

    public static Color GetFloorBoldColor(ERestaurantFloorType floor)
    {
        return floor switch
        {
            ERestaurantFloorType.Floor1 => HexToColor(new Vector3Int(148, 213, 23)),
            ERestaurantFloorType.Floor2 => HexToColor(new Vector3Int(40, 193, 237)),
            ERestaurantFloorType.Floor3 => HexToColor(new Vector3Int(254, 191, 75)),
            _ => throw new System.Exception("해당 층 수 타입이 이상합니다: " + floor)
        };
    }

    public static string GetGachaItemEffectDescription(GachaItemData data)
    {
        if (data == null) throw new System.Exception("전달 받은 가챠 아이템 데이터가 null 입니다.");
        int level = UserInfo.GetGachaItemLevel(data);
        return GetGachaItemEffectDescription(data, level <= 0 ? 1 : level, UserInfo.IsGachaItemMaxLevel(data));
    }

    // Explicit-level display path for isolated inspection and current-model callers.
    public static string GetGachaItemEffectDescription(GachaItemData data, int level)
    {
        if (data == null) throw new System.ArgumentNullException(nameof(data));
        level = level <= 0 ? 1 : level;
        return GetGachaItemEffectDescription(data, level, data.MaxLevel <= level);
    }

    public static string GetGachaItemEffectDescription(GachaItemData data, int level, bool isMaxLevel)
    {
        float value = Mathf.Abs(data.DefaultValue + data.UpgradeValue * (level - 1));
        float upgradeValue = isMaxLevel ? 0 : Mathf.Abs(data.UpgradeValue);
        string color = ColorToHex(GetColor(ColorType.AddValue));
        return data.UpgradeType switch
        {
            UpgradeType.UPGRADE01 => PandaEnglish.Format("effect.gacha.UPGRADE01", "전체 손님 기본 속도\n{0}%(<color={2}>+{1}%</color>) 증가", value, upgradeValue, color),
            UpgradeType.UPGRADE02 => PandaEnglish.Format("effect.gacha.UPGRADE02", "모든 메뉴 제작 시간\n{0}%(<color={2}>+{1}%</color>) 단축", value, upgradeValue, color),
            UpgradeType.UPGRADE03 => PandaEnglish.Format("effect.gacha.UPGRADE03", "내추럴 메뉴 제작 시간\n{0}%(<color={2}>+{1}%</color>) 단축", value, upgradeValue, color),
            UpgradeType.UPGRADE04 => PandaEnglish.Format("effect.gacha.UPGRADE04", "모던 메뉴 제작 시간\n{0}%(<color={2}>+{1}%</color>) 단축", value, upgradeValue, color),
            UpgradeType.UPGRADE05 => PandaEnglish.Format("effect.gacha.UPGRADE05", "빈티지 메뉴 제작 시간\n{0}%(<color={2}>+{1}%</color>) 단축", value, upgradeValue, color),
            UpgradeType.UPGRADE06 => PandaEnglish.Format("effect.gacha.UPGRADE06", "전통적 메뉴 제작 시간\n{0}%(<color={2}>+{1}%</color>) 단축", value, upgradeValue, color),
            UpgradeType.UPGRADE07 => PandaEnglish.Format("effect.gacha.UPGRADE07", "트로피컬 메뉴 제작 시간\n{0}%(<color={2}>+{1}%</color>) 단축", value, upgradeValue, color),
            UpgradeType.UPGRADE08 => PandaEnglish.Format("effect.gacha.UPGRADE08", "럭셔리 메뉴 제작 시간\n{0}%(<color={2}>+{1}%</color>) 단축", value, upgradeValue, color),
            UpgradeType.UPGRADE09 => PandaEnglish.Format("effect.gacha.UPGRADE09", "코지 메뉴 제작 시간\n{0}%(<color={2}>+{1}%</color>) 단축", value, upgradeValue, color),
            UpgradeType.UPGRADE10 => PandaEnglish.Format("effect.gacha.UPGRADE10", "전체 메뉴 판매 수익\n{0}%(<color={2}>+{1}%</color>) 증가", value, upgradeValue, color),
            UpgradeType.UPGRADE11 => PandaEnglish.Format("effect.gacha.UPGRADE11", "내추럴 메뉴 판매 수익\n{0}%(<color={2}>+{1}%</color>) 증가", value, upgradeValue, color),
            UpgradeType.UPGRADE12 => PandaEnglish.Format("effect.gacha.UPGRADE12", "모던 메뉴 판매 수익\n{0}%(<color={2}>+{1}%</color>) 증가", value, upgradeValue, color),
            UpgradeType.UPGRADE13 => PandaEnglish.Format("effect.gacha.UPGRADE13", "빈티지 메뉴 판매 수익\n{0}%(<color={2}>+{1}%</color>) 증가", value, upgradeValue, color),
            UpgradeType.UPGRADE14 => PandaEnglish.Format("effect.gacha.UPGRADE14", "전통적 메뉴 판매 수익\n{0}%(<color={2}>+{1}%</color>) 증가", value, upgradeValue, color),
            UpgradeType.UPGRADE15 => PandaEnglish.Format("effect.gacha.UPGRADE15", "트로피컬 메뉴 판매 수익\n{0}%(<color={2}>+{1}%</color>) 증가", value, upgradeValue, color),
            UpgradeType.UPGRADE16 => PandaEnglish.Format("effect.gacha.UPGRADE16", "럭셔리 메뉴 판매 수익\n{0}%(<color={2}>+{1}%</color>) 증가", value, upgradeValue, color),
            UpgradeType.UPGRADE17 => PandaEnglish.Format("effect.gacha.UPGRADE17", "코지 메뉴 판매 수익\n{0}%(<color={2}>+{1}%</color>) 증가", value, upgradeValue, color),
            UpgradeType.UPGRADE18 => PandaEnglish.Format("effect.gacha.UPGRADE18", "전체 직원 스킬 지속 시간\n{0}%(<color={2}>+{1}%</color>) 증가", value, upgradeValue, color),
            UpgradeType.UPGRADE19 => PandaEnglish.Format("effect.gacha.UPGRADE19", "매니저 스킬 지속 시간\n{0}%(<color={2}>+{1}%</color>) 증가", value, upgradeValue, color),
            UpgradeType.UPGRADE20 => PandaEnglish.Format("effect.gacha.UPGRADE20", "웨이터 스킬 지속 시간\n{0}%(<color={2}>+{1}%</color>) 증가", value, upgradeValue, color),
            UpgradeType.UPGRADE21 => PandaEnglish.Format("effect.gacha.UPGRADE21", "주방장 스킬 지속 시간\n{0}%(<color={2}>+{1}%</color>) 증가", value, upgradeValue, color),
            UpgradeType.UPGRADE22 => PandaEnglish.Format("effect.gacha.UPGRADE22", "치어리더 스킬 지속 시간\n{0}%(<color={2}>+{1}%</color>) 증가", value, upgradeValue, color),
            UpgradeType.UPGRADE23 => PandaEnglish.Format("effect.gacha.UPGRADE23", "청소부 스킬 지속 시간\n{0}%(<color={2}>+{1}%</color>) 증가", value, upgradeValue, color),
            UpgradeType.UPGRADE24 => PandaEnglish.Format("effect.gacha.UPGRADE24", "경호원 스킬 지속 시간\n{0}%(<color={2}>+{1}%</color>) 증가", value, upgradeValue, color),
            UpgradeType.UPGRADE25 => PandaEnglish.Format("effect.gacha.UPGRADE25", "매니저 이동 속도\n{0}%(<color={2}>+{1}%</color>) 증가", value, upgradeValue, color),
            UpgradeType.UPGRADE26 => PandaEnglish.Format("effect.gacha.UPGRADE26", "주방장 이동 속도\n{0}%(<color={2}>+{1}%</color>) 증가", value, upgradeValue, color),
            UpgradeType.UPGRADE27 => PandaEnglish.Format("effect.gacha.UPGRADE27", "청소부 이동 속도\n{0}%(<color={2}>+{1}%</color>) 증가", value, upgradeValue, color),
            UpgradeType.UPGRADE28 => PandaEnglish.Format("effect.gacha.UPGRADE28", "경호원 이동 속도\n{0}%(<color={2}>+{1}%</color>) 증가", value, upgradeValue, color),
            UpgradeType.UPGRADE29 => PandaEnglish.Format("effect.gacha.UPGRADE29", "피버 타임 시간\n{0}초(<color={2}>+{1}초</color>) 증가", value, upgradeValue, color),
            UpgradeType.UPGRADE30 => PandaEnglish.Format("effect.gacha.UPGRADE30", "최대 대기 팀\n{0}팀(<color={2}>+{1}팀</color>) 증가", (int)value, (int)upgradeValue, color),
            _ => PandaEnglish.Text("effect.none", "효과 없음")
        };
    }

    public static string GetCurrentGachaItemEffectDescription(GachaItemData data)
    {
        return CurrentGachaEffectText(GetGachaItemEffectDescription(data));
    }

    // Only the collection view omits the upgrade preview. Keep the upgrade dialog intact.
    public static string CurrentGachaEffectText(string description)
    {
        if (string.IsNullOrEmpty(description)) return description;
        int start = description.IndexOf("\nNext level: <color=", System.StringComparison.Ordinal);
        if (start >= 0) return description.Substring(0, start);
        string suffix = "</color>)";
        start = description.IndexOf("(<color=", System.StringComparison.Ordinal);
        if (start < 0)
        {
            start = description.IndexOf("\uFF08<color=", System.StringComparison.Ordinal);
            suffix = "</color>\uFF09";
        }
        if (start < 0) return description;
        int end = description.IndexOf(suffix, start, System.StringComparison.Ordinal);
        return end < 0 ? description : description.Remove(start, end - start + suffix.Length);
    }


    public static float GetGachaItemEffectValue(GachaItemData data)
    {
        if (data == null)
            throw new System.Exception("전달 받은 가챠 아이템 데이터가 null 입니다.");

        int level = UserInfo.GetGachaItemLevel(data);
        level = level <= 0 ? 1 : level;
        float upgradeValue = UserInfo.IsGachaItemMaxLevel(data) ? 0 : data.UpgradeValue;
        return Mathf.Abs(data.DefaultValue + upgradeValue * (level - 1));
    }



    public static float GetGachaItemRankRange(Rank rank)
    {
        switch (rank)
        {
            case Rank.Normal1:
                return 0.375f;
            case Rank.Normal2:
                return 0.375f;
            case Rank.Rare:
                return 0.125f;
            case Rank.Unique:
                return 0.0938f;
            case Rank.Special:
                return 0.0313f;
        }
        return 0;
    }

    public static string GetCustomerSkinEffectDescription(CustomerSkinData data)
    {
        if (data == null)
            return PandaEnglish.Text("effect.none", "효과 없음");

        SkinCustomerUpgradeType upgradeType = data.UpgradeType;
        string description = upgradeType switch
        {
            SkinCustomerUpgradeType.None => PandaEnglish.Text("effect.none", "효과 없음"),
            SkinCustomerUpgradeType.Type1 => PandaEnglish.Format("effect.skin.speed", "이동 속도 <color={0}>+{1}%</color> 증가", ColorToHex(GetColor(ColorType.Positive)), data.UpgradeValue),
            SkinCustomerUpgradeType.Type2 => PandaEnglish.Format("effect.customerSkin.payment", "지불 금액 <color={0}>+{1}%</color> 증가", ColorToHex(GetColor(ColorType.Positive)), data.UpgradeValue),
            SkinCustomerUpgradeType.Type3 => PandaEnglish.Format("effect.customerSkin.orders", "주문 횟수 <color={0}>+{1}</color> 증가", ColorToHex(GetColor(ColorType.Positive)), (int)data.UpgradeValue),
            SkinCustomerUpgradeType.Type4 => PandaEnglish.Format("effect.customerSkin.satisfaction", "가게 만족도 <color={0}>+{1}%</color> 증가", ColorToHex(GetColor(ColorType.Positive)), data.UpgradeValue),
            SkinCustomerUpgradeType.Type5 => PandaEnglish.Format("effect.customerSkin.fever", "피버 게이지 <color={0}>+{1}</color> 증가", ColorToHex(GetColor(ColorType.Positive)), (int)data.UpgradeValue),
            _ => PandaEnglish.Text("effect.unknown", "알 수 없는 업그레이드 타입")
        };
        return description;
    }


        public static string GetStaffSkinEffectDescription(StaffSkinData data)
    {
        if (data == null)
            return PandaEnglish.Text("effect.none", "효과 없음");

        StaffSkinUpgradeType upgradeType = data.UpgradeType;
        string description = upgradeType switch
        {
            StaffSkinUpgradeType.None => PandaEnglish.Text("effect.none", "효과 없음"),
            StaffSkinUpgradeType.Type1 => PandaEnglish.Format("effect.skin.speed", "이동 속도 <color={0}>+{1}%</color> 증가", ColorToHex(GetColor(ColorType.Positive)), data.UpgradeValue),
            StaffSkinUpgradeType.Type2 => PandaEnglish.Format("effect.staffSkin.payment", "전체 손님 지불 금액 <color={0}>+{1}%</color> 증가", ColorToHex(GetColor(ColorType.Positive)), data.UpgradeValue),
            StaffSkinUpgradeType.Type3 => PandaEnglish.Format("effect.staffSkin.duration", "스킬 지속 시간 <color={0}>+{1}%</color> 증가", ColorToHex(GetColor(ColorType.Positive)), (int)data.UpgradeValue),
            StaffSkinUpgradeType.Type4 => PandaEnglish.Format("effect.staffSkin.cooldown", "스킬 쿨타임 <color={0}>+{1}%</color> 감소", ColorToHex(GetColor(ColorType.Positive)), data.UpgradeValue),
            _ => PandaEnglish.Text("effect.unknown", "알 수 없는 업그레이드 타입")
        };
        return description;
    }


    public static string GetFurnitureFoodTypeSetEffectDescription(FoodType type)
    {
        return PandaEnglish.Format("effect.set.furniture", "{0} 속성 음식 수익 증가(<color={1}>+10%</color>)", FoodTypeStringConverter(type), ColorToHex(GetColor(ColorType.Positive)));
    }

    public static string GetKitchenFoodTypeSetEffectDescription(FoodType type)
    {
        return PandaEnglish.Format("effect.set.kitchen", "{0} 속성 음식 조리 속도 증가(<color={1}>+10%</color>)", FoodTypeStringConverter(type), ColorToHex(GetColor(ColorType.Positive)));
    }


    public static string GetStaffEffectDescription(StaffData data)
    {
        string description = string.Empty;
        int level = UserInfo.IsGiveStaff(UserInfo.CurrentStage, data) ? UserInfo.GetStaffLevel(UserInfo.CurrentStage, data) : 1;

        switch (data)
        {
            case ManagerData:
                description = PandaEnglish.Format("effect.staff.manager", "테이블로 손님 자동 배치(<color={0}>{1}</color> 초)", ColorToHex(GetColor(ColorType.Positive)), data.GetActionValue(level));
                break;

            case WaiterData:
                description = PandaEnglish.Format("effect.staff.waiter", "음식을 손님에게 자동 배달(기본 속도 <color={0}>{1}</color>)", ColorToHex(GetColor(ColorType.Positive)), data.GetSpeed(level));
                break;

            case MarketerData:
                description = PandaEnglish.Format("effect.staff.marketer", "레스토랑으로 손님 자동 호출(<color={0}>{1}</color> 초)", ColorToHex(GetColor(ColorType.Positive)), data.GetActionValue(level));
                break;

            case ServerData:
                description = PandaEnglish.Format("effect.staff.server", "자동 음식 주문 받기(<color={0}>{1}</color> 초당 1테이블)", ColorToHex(GetColor(ColorType.Positive)), data.GetActionValue(level));
                break;

            case CleanerData:
                description = PandaEnglish.Format("effect.staff.cleaner", "쓰레기 & 코인 수집(기본 속도 <color={0}>{1}</color>)", ColorToHex(GetColor(ColorType.Positive)), data.GetSpeed(level));
                break;

            case GuardData:
                description = PandaEnglish.Format("effect.staff.guard", "진상 손님 퇴치(퇴치 속도 <color={0}>{1}</color>s)", ColorToHex(GetColor(ColorType.Positive)), data.GetActionValue(level));
                break;

            case ChefData:
                description = PandaEnglish.Format("effect.staff.chef", "주방 음식 제작 효율 상승(<color={0}>{1}%</color>)", ColorToHex(GetColor(ColorType.Positive)), data.GetActionValue(level));
                break;
        }

        return description;
    }

    public static string GetStaffEffectDescription(StaffData data, int level)
    {
        string description = string.Empty;
        switch (data)
        {
            case ManagerData:
                description = PandaEnglish.Format("effect.staff.manager", "테이블로 손님 자동 배치(<color={0}>{1}</color> 초)", ColorToHex(GetColor(ColorType.Positive)), data.GetActionValue(level));
                break;

            case WaiterData:
                description = PandaEnglish.Format("effect.staff.waiter", "음식을 손님에게 자동 배달(기본 속도 <color={0}>{1}</color>)", ColorToHex(GetColor(ColorType.Positive)), data.GetSpeed(level));
                break;

            case MarketerData:
                description = PandaEnglish.Format("effect.staff.marketer", "레스토랑으로 손님 자동 호출(<color={0}>{1}</color> 초)", ColorToHex(GetColor(ColorType.Positive)), data.GetActionValue(level));
                break;

            case ServerData:
                description = PandaEnglish.Format("effect.staff.server", "자동 음식 주문 받기(<color={0}>{1}</color> 초당 1테이블)", ColorToHex(GetColor(ColorType.Positive)), data.GetActionValue(level));
                break;

            case CleanerData:
                description = PandaEnglish.Format("effect.staff.cleaner", "쓰레기 & 코인 수집(기본 속도 <color={0}>{1}</color>)", ColorToHex(GetColor(ColorType.Positive)), data.GetSpeed(level));
                break;

            case GuardData:
                description = PandaEnglish.Format("effect.staff.guard", "진상 손님 퇴치(퇴치 속도 <color={0}>{1}</color>s)", ColorToHex(GetColor(ColorType.Positive)), data.GetActionValue(level));
                break;

            case ChefData:
                description = PandaEnglish.Format("effect.staff.chef", "주방 음식 제작 효율 상승(<color={0}>{1}%</color>)", ColorToHex(GetColor(ColorType.Positive)), data.GetActionValue(level));
                break;
        }

        return description;
    }


    public static string GetStaffSkillDescription(StaffData data)
    {
        return data.Skill switch
        {
            SpeedUpSkill => PandaEnglish.Format("effect.skill.speed", "기본 능력 속도 <color={0}>{1}%</color> UP! (<color={2}>{3}</color>초)", ColorToHex(GetColor(ColorType.Positive)), data.Skill.FirstValue, ColorToHex(GetColor(ColorType.Positive)), data.Skill.Duration),
            FoodPriceUpSkill => PandaEnglish.Format("effect.skill.price", "주문 당 음식 가격 <color={0}>{1}%</color> 증가", ColorToHex(GetColor(ColorType.Positive)), data.Skill.FirstValue),
            AutoCustomerGuideSkill => PandaEnglish.Format("effect.skill.guide", "손님 자동 안내 ({0}s)", data.Skill.Duration),
            AddPromotionCustomerSkill => PandaEnglish.Format("effect.skill.promotion", "홍보당 손님 호출 인원 <color={0}>{1}</color>명 증가", ColorToHex(GetColor(ColorType.Positive)), (int)data.Skill.FirstValue),
            TouchAddCustomerButtonSkill => PandaEnglish.Format("effect.skill.autoCall", "레스토랑 손님 자동 호출 (<color={0}>{1}</color>초)", ColorToHex(GetColor(ColorType.Positive)), data.Skill.FirstValue),
            NormalCustomerMoveSpeedUpSkill => PandaEnglish.Format("effect.skill.guestMove", "일반 손님 이동 속도 <color={0}>+{1}%</color> ({2}초)", ColorToHex(GetColor(ColorType.Positive)), data.Skill.FirstValue, data.Skill.Duration),
            FoodPaymentTipUpSkill => PandaEnglish.Format("effect.skill.foodTips", "음식 결제 팁 <color={0}>+{1}%</color> ({2}초)", ColorToHex(GetColor(ColorType.Positive)), data.Skill.FirstValue, data.Skill.Duration),
            AssignedCookingSpeedUpSkill => PandaEnglish.Format("effect.skill.assignedCooking", "담당 조리기 요리 속도 <color={0}>+{1}%</color> ({2}초)", ColorToHex(GetColor(ColorType.Positive)), data.Skill.FirstValue, data.Skill.Duration),
            GlobalRemainingCookingTimeReductionSkill => PandaEnglish.Format("effect.skill.remainingCookTime", "현재 조리 중인 모든 음식의 남은 시간 <color={0}>-{1}%</color>", ColorToHex(GetColor(ColorType.Positive)), data.Skill.FirstValue),
            AllStaffMoveSpeedUpSkill => PandaEnglish.Format("effect.skill.allStaffMove", "전체 직원 이동 속도 <color={0}>+{1}%</color> ({2}초)", ColorToHex(GetColor(ColorType.Positive)), data.Skill.FirstValue, data.Skill.Duration),
            _ => string.Empty
        };

    }


    public static string GetCustomerEffectDescription(CustomerData data)
    {
        string description = string.Empty;
        if (data is SpecialCustomerData)
        {
            SpecialCustomerData specialCustomerData = (SpecialCustomerData)data;
            description = PandaEnglish.Format("effect.customer.special", "{0}초 동안 돌아다니며 \n터치시 골드를 획득한다", specialCustomerData.ActiveDuration);
        }

        else if (data is GatecrasherCustomerData)
        {
            GatecrasherCustomerData gatecrasherCustomerData = (GatecrasherCustomerData)data;
            description = data is GatecrasherCustomer1Data ? PandaEnglish.Format("effect.customer.thief", "{0}초 동안 돌아다니며 골드를 훔친다", gatecrasherCustomerData.ActiveDuration) : PandaEnglish.Format("effect.customer.noisy", "{0}초 동안 고성방가로 손님들을 쫒아낸다", gatecrasherCustomerData.ActiveDuration);
        }

        else if (data is NormalCustomerData)
        {

        }

        return description;
    }


    public static string GetTendencyTypeToStr(CustomerTendencyType type)
    {
        return type switch
        {
            CustomerTendencyType.Normal => PandaEnglish.Text("customer.tendency.Normal", "무난함"),
            CustomerTendencyType.Sensitive => PandaEnglish.Text("customer.tendency.Sensitive", "예민함"),
            CustomerTendencyType.HighlySensitive => PandaEnglish.Text("customer.tendency.HighlySensitive", "초예민"),
            _ => string.Empty
        };
    }

    public static string GetEquipEffectDescription(EquipEffectType type, float value)
    {
        return type switch
        {
            EquipEffectType.AddScore => PandaEnglish.Format("effect.equip.rating", "평점 <color={0}>{1}</color> 점 증가", ColorToHex(GetColor(ColorType.Positive)), (int)value),
            EquipEffectType.AddTipPerMinute => PandaEnglish.Format("effect.equip.tips", "분당 획득 팁 <color={0}>{1}</color> 증가", ColorToHex(GetColor(ColorType.Positive)), (int)value),
            EquipEffectType.AddCookSpeed => PandaEnglish.Format("effect.equip.cooking", "요리 효율 <color={0}>{1}%</color> 증가", ColorToHex(GetColor(ColorType.Positive)), value),
            EquipEffectType.AddMaxTip => PandaEnglish.Format("effect.equip.capacity", "팁 저장량 <color={0}>{1}</color> 증가", ColorToHex(GetColor(ColorType.Positive)), (int)value),
            EquipEffectType.AddDishWashSpeedMul => PandaEnglish.Format("effect.equip.washing", "설거지 속도 <color={0}>{1}%</color> 증가", ColorToHex(GetColor(ColorType.Positive)), value),
            _ => string.Empty
        };
    }


    public static UnlockConditionType GetUnlockConditionType(string str)
    {
        switch (str)
        {
            case "TYPE01":
                return UnlockConditionType.UnlockTargetFloor;

            case "TYPE02":
                return UnlockConditionType.NeedItem;

            case "TYPE03":
                return UnlockConditionType.NeedRecipe;

            case "TYPE04":
                return UnlockConditionType.NeedCustomer;

            case "TYPE05":
                return UnlockConditionType.NeedStaff;

            case "TYPE06":
                return UnlockConditionType.NeedFurniture;

            case "TYPE07":
                return UnlockConditionType.NeedKitchenUtensil;

            default:
                return UnlockConditionType.None;
        }
    }


    /// <summary>Image의 Sprite 피벗값에 맞춰 Image 컴포넌트 피벗값을 이동하는 함수</summary>
    public static void ChangeImagePivot(Image image)
    {
        // 스프라이트의 현재 피벗과 크기를 구함
        Vector2 spritePivot = image.sprite.pivot;
        Vector2 spriteSize = image.sprite.rect.size;
        Vector2 normalizedPivot = new Vector2(spritePivot.x / spriteSize.x, spritePivot.y / spriteSize.y);

        // 현재 RectTransform의 크기 저장
        RectTransform rectTransform = image.rectTransform;
        Vector2 originalSize = rectTransform.rect.size;

        // 피벗을 새로 설정하기 전의 anchoredPosition 계산
        Vector2 oldPivotOffset = new Vector2(rectTransform.pivot.x * originalSize.x, rectTransform.pivot.y * originalSize.y);
        Vector2 newPivotOffset = new Vector2(normalizedPivot.x * originalSize.x, normalizedPivot.y * originalSize.y);
        Vector2 pivotDelta = newPivotOffset - oldPivotOffset;

        // 새로운 피벗 설정
        rectTransform.pivot = normalizedPivot;

        // Stretch 모드인지 확인 (anchorMin과 anchorMax가 같지 않으면 Stretch 모드임)
        bool isStretch = rectTransform.anchorMin != rectTransform.anchorMax;

        // Stretch 모드일 때만 anchoredPosition을 조정하여 피벗 변경에 따른 위치 변화를 상쇄함
        if (isStretch)
            rectTransform.anchoredPosition -= pivotDelta;
    }


    public static Color GetColor(ColorType type)
    {
        return type switch
        {
            ColorType.None => Color.white,
            ColorType.NoGive => new Color(0.2f, 0.2f, 0.2f),
            ColorType.Give => Color.white,
            ColorType.Negative => new Color(0.16f, 0.41f, 0.72f),
            ColorType.Positive => new Color(0.83f, 0.28f, 0.25f),
            ColorType.AddValue => new Color(0.141f, 0.569f, 0.247f),
            _ => Color.black
        };
    }

    public static Color HexToColor(Vector3Int hex)
    {
        return new Color(
            Mathf.Clamp01(hex.x / 255f),
            Mathf.Clamp01(hex.y / 255f),
            Mathf.Clamp01(hex.z / 255f)
        );
    }

    public static string ColorToHex(Color color)
    {
        int r = Mathf.Clamp(Mathf.FloorToInt(color.r * 255), 0, 255);
        int g = Mathf.Clamp(Mathf.FloorToInt(color.g * 255), 0, 255);
        int b = Mathf.Clamp(Mathf.FloorToInt(color.b * 255), 0, 255);
        return $"#{r:X2}{g:X2}{b:X2}";
    }

    public static string CutStringUpToChar(string str, char delimiter)
    {
        str = str.ToUpper();
        int index = str.IndexOf(delimiter);

        if (index >= 0)
            return str.Substring(0, index);
        else
            return str;
    }

    public static string GetStringAfterChar(string str, char delimiter)
    {
        int index = str.IndexOf(delimiter);

        if (index >= 0 && index < str.Length - 1)
            return str.Substring(index + 1);
        else
            return string.Empty;
    }


    /// <summary>
    /// 초 단위 시간을 "00:00" 형식의 문자열로 변환합니다.
    /// </summary>
    /// <param name="totalSeconds">변환할 초 단위 시간</param>
    /// <returns>"00:00" 형식의 시간 문자열</returns>
    public static string SecondsToTimeString(int totalSeconds)
    {
        // 음수 시간 처리
        if (totalSeconds < 0)
            totalSeconds = 0;

        // 분과 초 계산
        int minutes = totalSeconds / 60;
        int seconds = totalSeconds % 60;

        // 두 자리 숫자 형식으로 변환 (00:00)
        return $"{minutes:D2}:{seconds:D2}";
    }


    public static int StrToInt(string str)
    {
        if (string.IsNullOrWhiteSpace(str))
            return 0;

        str = str.Trim();
        str = str.Replace("%", "");
        if (int.TryParse(str, out int result))
            return result;
        else
            return 0;
    }

    public static float StrToFloat(string str)
    {
        if (string.IsNullOrWhiteSpace(str))
            return 0f;

        str = str.Trim();
        str = str.Replace("%", "");
        if (float.TryParse(str, out float result))
            return result;
        else
            return 0f;
    }

    public static string[] SplitCsvLine(string line)
    {
        var result = new List<string>();
        bool insideQuotes = false;
        var current = new StringBuilder();

        foreach (char c in line)
        {
            if (c == '\"')
            {
                // 따옴표는 내용에 추가하지 않고 상태만 변경
                insideQuotes = !insideQuotes;
            }
            else if (c == ',' && !insideQuotes)
            {
                // 따옴표 밖의 콤마 → 분리
                result.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }

        // 마지막 값 추가
        result.Add(current.ToString());

        return result.ToArray();
    }

}
