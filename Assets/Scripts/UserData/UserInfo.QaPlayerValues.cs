#if PANDA_QA_PLAYER && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using BackEnd;
using Newtonsoft.Json.Linq;

public static partial class UserInfo
{
    internal static JObject PlayerApParamObject(Param values)
    {
        var owner = AP01PlayerMemoryResponses.Active;
        if (values == null || values.GetType() != typeof(Param)) throw new InvalidOperationException("QA Param type mismatch.");
        int nodes = 0;
        var result = (JObject)PlayerApToken(values, 0, ref nodes);
        if (!ReferenceEquals(owner, AP01PlayerMemoryResponses.Active)) throw new InvalidOperationException("QA owner changed during conversion.");
        return result;
    }
    internal static void PlayerApAdd(Param values, string key, object value)
    {
        var owner = AP01PlayerMemoryResponses.Active;
        PlayerApParamObject(values);
        if (string.IsNullOrEmpty(key) || char.IsDigit(key[0])) throw new InvalidOperationException("Invalid QA save field.");
        int nodes = 0; PlayerApToken(value, 0, ref nodes);
        if (!ReferenceEquals(owner, AP01PlayerMemoryResponses.Active)) throw new InvalidOperationException("QA owner changed during save construction.");
        ((IDictionary)values).Add(key, value);
    }
    private static JToken PlayerApToken(object value, int depth, ref int nodes)
    {
        if (++nodes > 100000 || depth > 32) throw new InvalidOperationException("AP save data limit exceeded");
        if (value == null) return JValue.CreateNull();
        Type type = value.GetType();
        if (type == typeof(string)) return new JValue((string)value);
        if (type == typeof(bool)) return new JValue((bool)value);
        if (type == typeof(int)) return new JValue((int)value);
        if (type == typeof(long)) return new JValue((long)value);
        if (type == typeof(float)) { float n = (float)value; if (float.IsNaN(n) || float.IsInfinity(n)) throw new InvalidOperationException("Non-finite AP save value"); return new JValue(n); }
        if (type == typeof(double)) { double n = (double)value; if (double.IsNaN(n) || double.IsInfinity(n)) throw new InvalidOperationException("Non-finite AP save value"); return new JValue(n); }
        if (type == typeof(ERestaurantFloorType)) return new JValue((int)(ERestaurantFloorType)value);
        if (type == typeof(TableType)) return new JValue((int)(TableType)value);
        if (type == typeof(SaveLevelData)) { var v=(SaveLevelData)value; return new JObject { ["Id"]=v.Id, ["Level"]=v.Level }; }
        if (type == typeof(SaveCountData)) { var v=(SaveCountData)value; return new JObject { ["Id"]=v.Id, ["Count"]=v.Count }; }
        if (type == typeof(SaveCustomerData)) { var v=(SaveCustomerData)value; return new JObject { ["Id"]=v.Id, ["SkinId"]=v.SkinId, ["VisitCount"]=v.VisitCount }; }
        if (type == typeof(SaveTimeData)) { var v=(SaveTimeData)value; return new JObject { ["Id"]=v.Id, ["Time"]=v.Time }; }
        if (type == typeof(SaveStaffData)) { var v=(SaveStaffData)value; return new JObject { ["Id"]=v.Id, ["Level"]=v.Level, ["SkinId"]=v.SkinId }; }
        if (type == typeof(CustomerEncounterSaveData)) { var v=(CustomerEncounterSaveData)value; return new JObject { ["CustomerId"]=v.CustomerId, ["EventKind"]=v.EventKind, ["VisitMilestone"]=v.VisitMilestone, ["State"]=v.State }; }
        if (type == typeof(CoinAreaData)) { var v=(CoinAreaData)value; return new JObject { ["CoinCount"]=v.CoinCount, ["Money"]=v.Money }; }
        if (type == typeof(GarbageAreaData)) { var v=(GarbageAreaData)value; return new JObject { ["Count"]=v.Count }; }
        if (type == typeof(SaveKitchenData)) { var v=(SaveKitchenData)value; return new JObject { ["FloorType"]=(int)v.FloorType, ["SinkBowlCount"]=v.SinkBowlCount, ["MaxSinkBowlCount"]=v.MaxSinkBowlCount }; }
        if (type == typeof(SaveTableData))
        {
            var v=(SaveTableData)value;
            return new JObject { ["FloorType"]=(int)v.FloorType, ["TableType"]=(int)v.TableType, ["NeedCleaning"]=v.NeedCleaning,
                ["CleaningBowlProcessed"]=v.CleaningBowlProcessed, ["CoinAreaDatas"]=PlayerApToken(v.CoinAreaDatas,depth+1,ref nodes),
                ["GarbageAreaData"]=PlayerApToken(v.GarbageAreaData,depth+1,ref nodes) };
        }
        if (type == typeof(Param) || type == typeof(SortedList)
            || (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Dictionary<,>) && type.GetGenericArguments()[0] == typeof(string)))
        {
            var result = new JObject();
            foreach (DictionaryEntry entry in (IDictionary)value)
            {
                if (!(entry.Key is string key)) throw new InvalidOperationException("AP save key is not a string");
                result.Add(key, PlayerApToken(entry.Value, depth+1, ref nodes));
            }
            return result;
        }
        if ((type.IsArray && type.GetArrayRank() == 1)
            || (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>)))
        {
            var result = new JArray();
            foreach (object item in (IEnumerable)value) result.Add(PlayerApToken(item, depth+1, ref nodes));
            return result;
        }
        throw new InvalidOperationException("Unreviewed AP save value type: " + type.FullName);
    }

}
#endif
