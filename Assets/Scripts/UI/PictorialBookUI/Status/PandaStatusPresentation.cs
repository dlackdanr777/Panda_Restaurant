using System;
using UnityEngine;
using TMPro;

public static class PandaStatusPresentation
{
    // Keep the production value, sign policy, precision and units; translate complete display templates.
    public static string Description(UpgradeType type, float rawValue)
    {
        if (type == UpgradeType.UPGRADE30)
        {
            int count = (int)Math.Abs(rawValue);
            string value = Utility.SetStringColor(count.ToString(), ColorType.Positive);
            return PandaEnglish.Format(count == 1 ? "status.effect.guest" : "status.effect.guests", "{0}명 증가", value);
        }
        string number = Utility.SetStringColor(Mathf.Abs(rawValue).ToString("F3"), ColorType.Positive);
        if (type == UpgradeType.UPGRADE29) return PandaEnglish.Format("status.effect.seconds", "{0}초 증가", number);
        bool reduction = type >= UpgradeType.UPGRADE02 && type <= UpgradeType.UPGRADE09;
        return PandaEnglish.Format(reduction ? "status.effect.reduction" : "status.effect.increase", reduction ? "{0}% 단축" : "{0}% 증가", number);
    }
    public static void BindCategory(TMP_Text name,TMP_Text description,UpgradeType type,float value)
    {
        PandaEnglish.BindResolver(name,"status:"+type,()=>Utility.GetGachaItemUpgradeTypeName(type));
        PandaEnglish.BindResolver(description,"status:"+type,()=>Description(type,value));
    }
    public static void BindItem(TMP_Text name,TMP_Text description,GachaItemData data,float value)
    {
        PandaEnglish.BindData(name,"item",data.Id,"name",data.Name);
        PandaEnglish.BindResolver(description,"item:"+data.Id+":status",()=>Description(data.UpgradeType,value));
    }
}
