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


    public static string FurnitureTypeStringConverter(FurnitureType type)
    {
        return type switch
        {
            FurnitureType.Table1 => "테이블1",
            FurnitureType.Table2 => "테이블2",
            FurnitureType.Table3 => "테이블3",
            FurnitureType.Table4 => "테이블4",
            FurnitureType.Table5 => "테이블5",
            FurnitureType.Counter => "카운터",
            FurnitureType.Rack => "선반",
            FurnitureType.Frame => "액자",
            FurnitureType.Flower => "화분",
            FurnitureType.Acc => "조명",
            FurnitureType.Wallpaper => "벽지",
            _ => string.Empty
        };
    }

    public static string KitchenUtensilTypeStringConverter(KitchenUtensilType type)
    {
        return type switch
        {
            KitchenUtensilType.Burner1 => "조리기1",
            KitchenUtensilType.Burner2 => "조리기2",
            KitchenUtensilType.Burner3 => "조리기3",
            KitchenUtensilType.Burner4 => "조리기4",
            KitchenUtensilType.Burner5 => "조리기5",
            KitchenUtensilType.Fridge => "냉장고",
            KitchenUtensilType.Cabinet => "장식장",
            KitchenUtensilType.Window => "창문",
            KitchenUtensilType.Sink => "싱크대",
            KitchenUtensilType.CookingTools => "조리 기구",
            KitchenUtensilType.Kitchenrack => "주방 선반",
            _ => string.Empty
        };
    }

    public static bool EqualStaffType(this EquipStaffType type1, EquipStaffType type2)
    {
        return type1 == type2;
    }

    public static string StaffTypeStringConverter(EquipStaffType type)
    {
        return type switch
        {
            EquipStaffType.Manager => "매니저",
            EquipStaffType.Marketer => "치어리더",
            EquipStaffType.Waiter => "웨이터",
            //EquipStaffType.Waiter2 => "웨이터2",
            EquipStaffType.Cleaner => "청소부",
            EquipStaffType.Guard => "경호원",
            EquipStaffType.Chef => "주방장",
            //EquipStaffType.Chef2 => "부주방장",
            _ => string.Empty
        };
    }

    public static string StaffTypeStringConverter(StaffGroupType type)
    {
        return type switch
        {
            StaffGroupType.Manager => "매니저",
            StaffGroupType.Marketer => "치어리더",
            StaffGroupType.Waiter => "웨이터",
            StaffGroupType.Cleaner => "청소부",
            StaffGroupType.Guard => "경호원",
            StaffGroupType.Chef => "주방장",
            _ => string.Empty
        };
    }

    public static string FoodTypeStringConverter(FoodType type)
    {
        return type switch
        {
            FoodType.None => "없음",
            FoodType.Natural => "내추럴",
            FoodType.Traditional => "전통적",
            FoodType.Vintage => "빈티지",
            FoodType.Luxury => "럭셔리",
            FoodType.Modern => "모던",
            FoodType.Cozy => "코지",
            FoodType.Tropical => "트로피컬",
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
            Rank.Normal1 => "노말",
            Rank.Normal2 => "노말",
            Rank.Rare => "레어",
            Rank.Unique => "유니크",
            Rank.Special => "스페셜",
            _ => string.Empty
        };
    }

    public static string GetGachaItemUpgradeTypeName(UpgradeType type)
    {
        switch (type)
        {
            case UpgradeType.UPGRADE01: return "전체 손님 기본 속도";
            case UpgradeType.UPGRADE02: return "모든 메뉴 제작 시간";
            case UpgradeType.UPGRADE03: return "내추럴 메뉴 제작 시간";
            case UpgradeType.UPGRADE04: return "모던 메뉴 제작 시간";
            case UpgradeType.UPGRADE05: return "빈티지 메뉴 제작 시간";
            case UpgradeType.UPGRADE06: return "전통적 메뉴 제작 시간";
            case UpgradeType.UPGRADE07: return "트로피컬 메뉴 제작 시간";
            case UpgradeType.UPGRADE08: return "럭셔리 메뉴 제작 시간";
            case UpgradeType.UPGRADE09: return "코지 메뉴 제작 시간";
            case UpgradeType.UPGRADE10: return "모든 메뉴 판매 가격";
            case UpgradeType.UPGRADE11: return "내추럴 메뉴 수익";
            case UpgradeType.UPGRADE12: return "모던 메뉴 수익";
            case UpgradeType.UPGRADE13: return "빈티지 메뉴 수익";
            case UpgradeType.UPGRADE14: return "전통적 메뉴 수익";
            case UpgradeType.UPGRADE15: return "트로피컬 메뉴 수익";
            case UpgradeType.UPGRADE16: return "럭셔리 메뉴 수익";
            case UpgradeType.UPGRADE17: return "코지 메뉴 수익";
            case UpgradeType.UPGRADE18: return "전체 스텝 스킬 시간";
            case UpgradeType.UPGRADE19: return "매니저 스텝 스킬 시간";
            case UpgradeType.UPGRADE20: return "웨이터 스텝 스킬 시간";
            case UpgradeType.UPGRADE21: return "주방장 스텝 스킬 시간";
            case UpgradeType.UPGRADE22: return "치어리더 스텝 스킬 시간";
            case UpgradeType.UPGRADE23: return "청소부 스텝 스킬 시간";
            case UpgradeType.UPGRADE24: return "가드 스텝 스킬 시간";
            case UpgradeType.UPGRADE25: return "웨이터 스텝 이동 속도";
            case UpgradeType.UPGRADE26: return "주방장 스텝 이동 속도";
            case UpgradeType.UPGRADE27: return "청소부 스텝 이동 속도";
            case UpgradeType.UPGRADE28: return "가드 스텝 이동 속도";
            case UpgradeType.UPGRADE29: return "피버 타임 시간";
            case UpgradeType.UPGRADE30: return "최대 줄서기 손님";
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
            ERestaurantFloorType.Floor1 => "1층",
            ERestaurantFloorType.Floor2 => "VIP룸",
            ERestaurantFloorType.Floor3 => "3층",
            _ => throw new System.Exception("해당 층 수 타입이 이상합니다: " + type)
        };
    }

    public static string GetFloorStrEngByType(ERestaurantFloorType type)
    {
        return type switch
        {
            ERestaurantFloorType.Floor1 => "1f",
            ERestaurantFloorType.Floor2 => "vip",
            ERestaurantFloorType.Floor3 => "3f",
            _ => throw new System.Exception("해당 층 수 타입이 이상합니다: " + type)
        };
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
        if (data == null)
            throw new System.Exception("전달 받은 가챠 아이템 데이터가 null 입니다.");

        int level = UserInfo.GetGachaItemLevel(data);
        level = level <= 0 ? 1 : level;
        float upgradeValue = UserInfo.IsGachaItemMaxLevel(data) ? 0 : Mathf.Abs(data.UpgradeValue);
        string effectDescription = data.UpgradeType switch
        {
            UpgradeType.UPGRADE01 => "전체 손님 기본 속도\n" + Mathf.Abs(data.DefaultValue + data.UpgradeValue * (level - 1)) + "%(<color=" + ColorToHex(GetColor(ColorType.AddValue)) + ">+" + upgradeValue + "%</color>) 증가",

            UpgradeType.UPGRADE02 => "모든 메뉴 제작 시간\n" + Mathf.Abs(data.DefaultValue + data.UpgradeValue * (level - 1)) + "%(<color=" + ColorToHex(GetColor(ColorType.AddValue)) + ">+" + upgradeValue + "%</color>) 단축",
            UpgradeType.UPGRADE03 => FoodTypeStringConverter(FoodType.Natural) + " 메뉴 제작 시간\n" + Mathf.Abs(data.DefaultValue + data.UpgradeValue * (level - 1)) + "%(<color=" + ColorToHex(GetColor(ColorType.AddValue)) + ">+" + upgradeValue + "%</color>) 단축",
            UpgradeType.UPGRADE04 => FoodTypeStringConverter(FoodType.Modern) + " 메뉴 제작 시간\n" + Mathf.Abs(data.DefaultValue + data.UpgradeValue * (level - 1)) + "%(<color=" + ColorToHex(GetColor(ColorType.AddValue)) + ">+" + upgradeValue + "%</color>) 단축",
            UpgradeType.UPGRADE05 => FoodTypeStringConverter(FoodType.Vintage) + " 메뉴 제작 시간\n" + Mathf.Abs(data.DefaultValue + data.UpgradeValue * (level - 1)) + "%(<color=" + ColorToHex(GetColor(ColorType.AddValue)) + ">+" + upgradeValue + "%</color>) 단축",
            UpgradeType.UPGRADE06 => FoodTypeStringConverter(FoodType.Traditional) + " 메뉴 제작 시간\n" + Mathf.Abs(data.DefaultValue + data.UpgradeValue * (level - 1)) + "%(<color=" + ColorToHex(GetColor(ColorType.AddValue)) + ">+" + upgradeValue + "%</color>) 단축",
            UpgradeType.UPGRADE07 => FoodTypeStringConverter(FoodType.Tropical) + " 메뉴 제작 시간\n" + Mathf.Abs(data.DefaultValue + data.UpgradeValue * (level - 1)) + "%(<color=" + ColorToHex(GetColor(ColorType.AddValue)) + ">+" + upgradeValue + "%</color>) 단축",
            UpgradeType.UPGRADE08 => FoodTypeStringConverter(FoodType.Luxury) + " 메뉴 제작 시간\n" + Mathf.Abs(data.DefaultValue + data.UpgradeValue * (level - 1)) + "%(<color=" + ColorToHex(GetColor(ColorType.AddValue)) + ">+" + upgradeValue + "%</color>) 단축",
            UpgradeType.UPGRADE09 => FoodTypeStringConverter(FoodType.Cozy) + " 메뉴 제작 시간\n" + Mathf.Abs(data.DefaultValue + data.UpgradeValue * (level - 1)) + "%(<color=" + ColorToHex(GetColor(ColorType.AddValue)) + ">+" + upgradeValue + "%</color>) 단축",

            UpgradeType.UPGRADE10 => "전체 메뉴 판매 수익\n" + Mathf.Abs(data.DefaultValue + data.UpgradeValue * (level - 1)) + "%(<color=" + ColorToHex(GetColor(ColorType.AddValue)) + ">+" + upgradeValue + "%</color>) 증가",
            UpgradeType.UPGRADE11 => FoodTypeStringConverter(FoodType.Natural) + " 메뉴 판매 수익\n" + Mathf.Abs(data.DefaultValue + data.UpgradeValue * (level - 1)) + "%(<color=" + ColorToHex(GetColor(ColorType.AddValue)) + ">+" + upgradeValue + "%</color>) 증가",
            UpgradeType.UPGRADE12 => FoodTypeStringConverter(FoodType.Modern) + " 메뉴 판매 수익\n" + Mathf.Abs(data.DefaultValue + data.UpgradeValue * (level - 1)) + "%(<color=" + ColorToHex(GetColor(ColorType.AddValue)) + ">+" + upgradeValue + "%</color>) 증가",
            UpgradeType.UPGRADE13 => FoodTypeStringConverter(FoodType.Vintage) + " 메뉴 판매 수익\n" + Mathf.Abs(data.DefaultValue + data.UpgradeValue * (level - 1)) + "%(<color=" + ColorToHex(GetColor(ColorType.AddValue)) + ">+" + upgradeValue + "%</color>) 증가",
            UpgradeType.UPGRADE14 => FoodTypeStringConverter(FoodType.Traditional) + " 메뉴 판매 수익\n" + Mathf.Abs(data.DefaultValue + data.UpgradeValue * (level - 1)) + "%(<color=" + ColorToHex(GetColor(ColorType.AddValue)) + ">+" + upgradeValue + "%</color>) 증가",
            UpgradeType.UPGRADE15 => FoodTypeStringConverter(FoodType.Tropical) + " 메뉴 판매 수익\n" + Mathf.Abs(data.DefaultValue + data.UpgradeValue * (level - 1)) + "%(<color=" + ColorToHex(GetColor(ColorType.AddValue)) + ">+" + upgradeValue + "%</color>) 증가",
            UpgradeType.UPGRADE16 => FoodTypeStringConverter(FoodType.Luxury) + " 메뉴 판매 수익\n" + Mathf.Abs(data.DefaultValue + data.UpgradeValue * (level - 1)) + "%(<color=" + ColorToHex(GetColor(ColorType.AddValue)) + ">+" + upgradeValue + "%</color>) 증가",
            UpgradeType.UPGRADE17 => FoodTypeStringConverter(FoodType.Cozy) + " 메뉴 판매 수익\n" + Mathf.Abs(data.DefaultValue + data.UpgradeValue * (level - 1)) + "%(<color=" + ColorToHex(GetColor(ColorType.AddValue)) + ">+" + upgradeValue + "%</color>) 증가",

            UpgradeType.UPGRADE18 => "전체 직원 스킬 지속 시간\n" + Mathf.Abs(data.DefaultValue + data.UpgradeValue * (level - 1)) + "%(<color=" + ColorToHex(GetColor(ColorType.AddValue)) + ">+" + upgradeValue + "%</color>) 증가",
            UpgradeType.UPGRADE19 => StaffTypeStringConverter(StaffGroupType.Manager) + " 스킬 지속 시간\n" + Mathf.Abs(data.DefaultValue + data.UpgradeValue * (level - 1)) + "%(<color=" + ColorToHex(GetColor(ColorType.AddValue)) + ">+" + upgradeValue + "%</color>) 증가",
            UpgradeType.UPGRADE20 => StaffTypeStringConverter(StaffGroupType.Waiter) + " 스킬 지속 시간\n" + Mathf.Abs(data.DefaultValue + data.UpgradeValue * (level - 1)) + "%(<color=" + ColorToHex(GetColor(ColorType.AddValue)) + ">+" + upgradeValue + "%</color>) 증가",
            UpgradeType.UPGRADE21 => StaffTypeStringConverter(StaffGroupType.Chef) + " 스킬 지속 시간\n" + Mathf.Abs(data.DefaultValue + data.UpgradeValue * (level - 1)) + "%(<color=" + ColorToHex(GetColor(ColorType.AddValue)) + ">+" + upgradeValue + "%</color>) 증가",
            UpgradeType.UPGRADE22 => StaffTypeStringConverter(StaffGroupType.Marketer) + " 스킬 지속 시간\n" + Mathf.Abs(data.DefaultValue + data.UpgradeValue * (level - 1)) + "%(<color=" + ColorToHex(GetColor(ColorType.AddValue)) + ">+" + upgradeValue + "%</color>) 증가",
            UpgradeType.UPGRADE23 => StaffTypeStringConverter(StaffGroupType.Cleaner) + " 스킬 지속 시간\n" + Mathf.Abs(data.DefaultValue + data.UpgradeValue * (level - 1)) + "%(<color=" + ColorToHex(GetColor(ColorType.AddValue)) + ">+" + upgradeValue + "%</color>) 증가",
            UpgradeType.UPGRADE24 => StaffTypeStringConverter(StaffGroupType.Guard) + " 스킬 지속 시간\n" + Mathf.Abs(data.DefaultValue + data.UpgradeValue * (level - 1)) + "%(<color=" + ColorToHex(GetColor(ColorType.AddValue)) + ">+" + upgradeValue + "%</color>) 증가",

            UpgradeType.UPGRADE25 => StaffTypeStringConverter(StaffGroupType.Waiter) + " 이동 속도\n" + Mathf.Abs(data.DefaultValue + data.UpgradeValue * (level - 1)) + "%(<color=" + ColorToHex(GetColor(ColorType.AddValue)) + ">+" + upgradeValue + "%</color>) 증가",
            UpgradeType.UPGRADE26 => StaffTypeStringConverter(StaffGroupType.Waiter) + " 이동 속도\n" + Mathf.Abs(data.DefaultValue + data.UpgradeValue * (level - 1)) + "%(<color=" + ColorToHex(GetColor(ColorType.AddValue)) + ">+" + upgradeValue + "%</color>) 증가",
            UpgradeType.UPGRADE27 => StaffTypeStringConverter(StaffGroupType.Waiter) + " 이동 속도\n" + Mathf.Abs(data.DefaultValue + data.UpgradeValue * (level - 1)) + "%(<color=" + ColorToHex(GetColor(ColorType.AddValue)) + ">+" + upgradeValue + "%</color>) 증가",
            UpgradeType.UPGRADE28 => StaffTypeStringConverter(StaffGroupType.Waiter) + " 이동 속도\n" + Mathf.Abs(data.DefaultValue + data.UpgradeValue * (level - 1)) + "%(<color=" + ColorToHex(GetColor(ColorType.AddValue)) + ">+" + upgradeValue + "%</color>) 증가",

            UpgradeType.UPGRADE29 => "피버 타임 시간\n" + Mathf.Abs(data.DefaultValue + data.UpgradeValue * (level - 1)) + "초(<color=" + ColorToHex(GetColor(ColorType.AddValue)) + ">+" + upgradeValue + "초</color>) 증가",
            UpgradeType.UPGRADE30 => "최대 대기 팀\n" + (int)Mathf.Abs(data.DefaultValue + data.UpgradeValue * (level - 1)) + "팀(<color=" + ColorToHex(GetColor(ColorType.AddValue)) + ">+" + (int)upgradeValue + "팀</color>) 증가",
            _ => "효과 없음"
        };
        return effectDescription;
    }

    public static string GetCurrentGachaItemEffectDescription(GachaItemData data)
    {
        string description = GetGachaItemEffectDescription(data);
        int start = description.IndexOf("(<color=", System.StringComparison.Ordinal);
        if (start < 0) return description;
        int end = description.IndexOf("</color>)", start, System.StringComparison.Ordinal);
        return end < 0 ? description : description.Remove(start, end - start + "</color>)".Length);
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
            return "효과 없음";

        SkinCustomerUpgradeType upgradeType = data.UpgradeType;
        string description = upgradeType switch
        {
            SkinCustomerUpgradeType.None => "효과 없음",
            SkinCustomerUpgradeType.Type1 => $"이동 속도 <color={ColorToHex(GetColor(ColorType.Positive))}>+{data.UpgradeValue}%</color> 증가",
            SkinCustomerUpgradeType.Type2 => $"지불 금액 <color={ColorToHex(GetColor(ColorType.Positive))}>+{data.UpgradeValue}%</color> 증가",
            SkinCustomerUpgradeType.Type3 => $"주문 횟수 <color={ColorToHex(GetColor(ColorType.Positive))}>+{(int)data.UpgradeValue}</color> 증가",
            SkinCustomerUpgradeType.Type4 => $"가게 만족도 <color={ColorToHex(GetColor(ColorType.Positive))}>+{data.UpgradeValue}%</color> 증가",
            SkinCustomerUpgradeType.Type5 => $"피버 게이지 <color={ColorToHex(GetColor(ColorType.Positive))}>+{(int)data.UpgradeValue}</color> 증가",
            _ => "알 수 없는 업그레이드 타입"
        };
        return description;
    }


        public static string GetStaffSkinEffectDescription(StaffSkinData data)
    {
        if (data == null)
            return "효과 없음";

        StaffSkinUpgradeType upgradeType = data.UpgradeType;
        string description = upgradeType switch
        {
            StaffSkinUpgradeType.None => "효과 없음",
            StaffSkinUpgradeType.Type1 => $"이동 속도 <color={ColorToHex(GetColor(ColorType.Positive))}>+{data.UpgradeValue}%</color> 증가",
            StaffSkinUpgradeType.Type2 => $"전체 손님 지불 금액 <color={ColorToHex(GetColor(ColorType.Positive))}>+{data.UpgradeValue}%</color> 증가",
            StaffSkinUpgradeType.Type3 => $"스킬 지속 시간 <color={ColorToHex(GetColor(ColorType.Positive))}>+{(int)data.UpgradeValue}%</color> 증가",
            StaffSkinUpgradeType.Type4 => $"스킬 쿨타임 <color={ColorToHex(GetColor(ColorType.Positive))}>+{data.UpgradeValue}%</color> 감소",
            _ => "알 수 없는 업그레이드 타입"
        };
        return description;
    }


    public static string GetFurnitureFoodTypeSetEffectDescription(FoodType type)
    {

        string description = FoodTypeStringConverter(type) + $" 속성 음식 수익 증가(<color={ColorToHex(GetColor(ColorType.Positive))}>+10%</color>)"; ;
        return description;
    }

    public static string GetKitchenFoodTypeSetEffectDescription(FoodType type)
    {
        string description = FoodTypeStringConverter(type) + $" 속성 음식 조리 속도 증가(<color={ColorToHex(GetColor(ColorType.Positive))}>+10%</color>)";
        return description;
    }


    public static string GetStaffEffectDescription(StaffData data)
    {
        string description = string.Empty;
        int level = UserInfo.IsGiveStaff(UserInfo.CurrentStage, data) ? UserInfo.GetStaffLevel(UserInfo.CurrentStage, data) : 1;

        switch (data)
        {
            case ManagerData:
                description = $"테이블로 손님 자동 배치(<color={ColorToHex(GetColor(ColorType.Positive))}>{data.GetActionValue(level)}</color> 초)";
                break;

            case WaiterData:
                description = $"음식을 손님에게 자동 배달(기본 속도 <color={ColorToHex(GetColor(ColorType.Positive))}>{data.GetSpeed(level)}</color>)";
                break;

            case MarketerData:
                description = $"레스토랑으로 손님 자동 호출(<color={ColorToHex(GetColor(ColorType.Positive))}>{data.GetActionValue(level)}</color> 초)";
                break;

            case ServerData:
                description = $"자동 음식 주문 받기(<color={ColorToHex(GetColor(ColorType.Positive))}>{data.GetActionValue(level)}</color> 초당 1테이블)";
                break;

            case CleanerData:
                description = $"쓰레기 & 코인 수집(기본 속도 <color={ColorToHex(GetColor(ColorType.Positive))}>{data.GetSpeed(level)}</color>)";
                break;

            case GuardData:
                description = $"진상 손님 퇴치(퇴치 속도 <color={ColorToHex(GetColor(ColorType.Positive))}>{data.GetActionValue(level)}</color>s)";
                break;

            case ChefData:
                description = $"주방 음식 제작 효율 상승(<color={ColorToHex(GetColor(ColorType.Positive))}>{data.GetActionValue(level)}%</color>)";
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
                description = $"테이블로 손님 자동 배치(<color={ColorToHex(GetColor(ColorType.Positive))}>{data.GetActionValue(level)}</color> 초)";
                break;

            case WaiterData:
                description = $"음식을 손님에게 자동 배달(기본 속도 <color={ColorToHex(GetColor(ColorType.Positive))}>{data.GetSpeed(level)}</color>)";
                break;

            case MarketerData:
                description = $"레스토랑으로 손님 자동 호출(<color={ColorToHex(GetColor(ColorType.Positive))}>{data.GetActionValue(level)}</color> 초)";
                break;

            case ServerData:
                description = $"자동 음식 주문 받기(<color={ColorToHex(GetColor(ColorType.Positive))}>{data.GetActionValue(level)}</color> 초당 1테이블)";
                break;

            case CleanerData:
                description = $"쓰레기 & 코인 수집(기본 속도 <color={ColorToHex(GetColor(ColorType.Positive))}>{data.GetSpeed(level)}</color>)";
                break;

            case GuardData:
                description = $"진상 손님 퇴치(퇴치 속도 <color={ColorToHex(GetColor(ColorType.Positive))}>{data.GetActionValue(level)}</color>s)";
                break;

            case ChefData:
                description = $"주방 음식 제작 효율 상승(<color={ColorToHex(GetColor(ColorType.Positive))}>{data.GetActionValue(level)}%</color>)";
                break;
        }

        return description;
    }


    public static string GetStaffSkillDescription(StaffData data)
    {
        int level = UserInfo.IsGiveStaff(UserInfo.CurrentStage, data) ? UserInfo.GetStaffLevel(UserInfo.CurrentStage, data) : 1;
        return data.Skill switch
        {
            SpeedUpSkill => $"기본 능력 속도 <color={ColorToHex(GetColor(ColorType.Positive))}>{data.Skill.FirstValue}%</color> UP! (<color={ColorToHex(GetColor(ColorType.Positive))}>{data.Skill.Duration}</color>초)",
            FoodPriceUpSkill => $"주문 당 음식 가격 <color={ColorToHex(GetColor(ColorType.Positive))}>{data.Skill.FirstValue}%</color> 증가",
            AutoCustomerGuideSkill => $"손님 자동 안내 ({data.Skill.Duration}s)",
            AddPromotionCustomerSkill => $"홍보당 손님 호출 인원 <color={ColorToHex(GetColor(ColorType.Positive))}>{(int)data.Skill.FirstValue}</color>명 증가",
            TouchAddCustomerButtonSkill => $"레스토랑 손님 자동 호출 (<color={ColorToHex(GetColor(ColorType.Positive))}>{data.Skill.FirstValue}</color>초)",
            _ => string.Empty
        };

    }


    public static string GetCustomerEffectDescription(CustomerData data)
    {
        string description = string.Empty;
        if (data is SpecialCustomerData)
        {
            SpecialCustomerData specialCustomerData = (SpecialCustomerData)data;
            description = $"{specialCustomerData.ActiveDuration}초 동안 돌아다니며 \n터치시 골드를 획득한다";
        }

        else if (data is GatecrasherCustomerData)
        {
            GatecrasherCustomerData gatecrasherCustomerData = (GatecrasherCustomerData)data;
            description = data is GatecrasherCustomer1Data ? $"{gatecrasherCustomerData.ActiveDuration}초 동안 돌아다니며 골드를 훔친다" : $"{gatecrasherCustomerData.ActiveDuration}초 동안 고성방가로 손님들을 쫒아낸다";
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
            CustomerTendencyType.Normal => "무난함",
            CustomerTendencyType.Sensitive => "예민함",
            CustomerTendencyType.HighlySensitive => "초예민",
            _ => string.Empty
        };
    }

    public static string GetEquipEffectDescription(EquipEffectType type, float value)
    {
        return type switch
        {
            EquipEffectType.AddScore => $"평점 <color={ColorToHex(GetColor(ColorType.Positive))}>{(int)value}</color> 점 증가",
            EquipEffectType.AddTipPerMinute => $"분당 획득 팁 <color={ColorToHex(GetColor(ColorType.Positive))}>{(int)value}</color> 증가",
            EquipEffectType.AddCookSpeed => $"요리 효율 <color={ColorToHex(GetColor(ColorType.Positive))}>{value}%</color> 증가",
            EquipEffectType.AddMaxTip => $"팁 저장량 <color={ColorToHex(GetColor(ColorType.Positive))}>{(int)value}</color> 증가",
            EquipEffectType.AddDishWashSpeedMul => $"설거지 속도 <color={ColorToHex(GetColor(ColorType.Positive))}>{value}%</color> 증가",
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
