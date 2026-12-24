#if UNITY_EDITOR
using System;
using System.Runtime.CompilerServices;
using BackEnd;
using LitJson;
using Muks.BackEnd;
using Newtonsoft.Json.Linq;

public static partial class UserInfo
{
    // A response produced by the AP memory transport is bound to the exact
    // response object, session and snapshot. Arbitrary SDK responses never
    // become AP-owned merely because an AP marker is present.
    private sealed class ApMemoryResponse
    {
        internal string Owner;
        internal bool IsStage;
        internal JObject Row;
        internal string Raw;
        internal BackendManager Manager;
        internal bool Revoked;
    }

    private static readonly ConditionalWeakTable<BackendReturnObject, ApMemoryResponse> ApMemoryResponses =
        new ConditionalWeakTable<BackendReturnObject, ApMemoryResponse>();

    public static void EditorApRegisterMemoryResponse(BackendReturnObject response, string owner, bool isStage, JObject row,
        string account, string rowId)
    {
        EditorApParamObject(new Param(), owner);
        var manager = BackendManager.ExistingInstance;
        if (response == null || row == null || row.GetType() != typeof(JObject)
            || manager == null || !manager.IsEditorOfflineOwner
            || string.IsNullOrEmpty(account) || string.IsNullOrEmpty(rowId)
            || row.ContainsKey("owner_inDate") || row.ContainsKey("inDate")
            || (isStage && (!row.TryGetValue(WaitingPartySaveData.FieldName, out var waiting)
                || waiting.Type != JTokenType.String)))
            throw new InvalidOperationException("Invalid AP memory response");
        // Validate before copying so unknown token subclasses cannot run custom
        // conversion or cloning behavior inside the AP path.
        int nodes = 0;
        ApMemoryJson(row, 0, ref nodes);
        EditorApParamObject(new Param(), owner);
        if (!ReferenceEquals(BackendManager.ExistingInstance, manager))
            throw new InvalidOperationException("AP backend owner changed before response registration");
        var copy = (JObject)row.DeepClone();
        copy.Add("owner_inDate", account);
        copy.Add("inDate", rowId);
        ApMemoryResponses.Add(response, new ApMemoryResponse { Owner = owner, IsStage = isStage,
            Row = copy, Raw = response.GetReturnValue(), Manager = manager });
    }

    public static void EditorApRevokeMemoryResponse(BackendReturnObject response)
    {
        // Keep a weak-key tombstone while a stale response is still referenced;
        // otherwise marker loss could incorrectly route it into the SDK branch.
        if (response != null && ApMemoryResponses.TryGetValue(response, out var snapshot))
        {
            snapshot.Revoked = true;
            snapshot.Row = null;
            snapshot.Raw = null;
            snapshot.Owner = null;
            snapshot.Manager = null;
        }
    }

    private static bool EditorApIsKnownMemoryResponse(BackendReturnObject response) =>
        response != null && ApMemoryResponses.TryGetValue(response, out _);

    private static ApMemoryResponse EditorApValidateMemoryResponse(BackendReturnObject response, bool isStage)
    {
        if (response == null || !ApMemoryResponses.TryGetValue(response, out var snapshot)
            || snapshot.Revoked || snapshot.IsStage != isStage) throw new InvalidOperationException("Unknown AP memory response");
        EditorApParamObject(new Param(), snapshot.Owner);
        if (snapshot.Manager == null || !snapshot.Manager.IsEditorOfflineOwner
            || !ReferenceEquals(BackendManager.ExistingInstance, snapshot.Manager))
            throw new InvalidOperationException("AP backend owner changed");
        if (!string.Equals(response.GetReturnValue(), snapshot.Raw, StringComparison.Ordinal))
            throw new InvalidOperationException("AP memory response was changed");
        return snapshot;
    }

    private static JsonData EditorApLocalRows(BackendReturnObject response, bool isStage)
    {
        var snapshot = EditorApValidateMemoryResponse(response, isStage);
        var copy = (JObject)snapshot.Row.DeepClone();
        if (isStage) { copy.Remove(WaitingPartySaveData.FieldName); copy.Remove("WaitingCustomerIdList"); }
        int nodes = 0;
        JsonData row = ApMemoryJson(copy, 0, ref nodes);
        var result = new JsonData();
        result.SetJsonType(JsonType.Array);
        result.Add(row);
        EditorApValidateMemoryResponse(response, isStage);
        return result;
    }

    // This uses only exact JToken types and LitJson.JsonData's reviewed local
    // constructors, collection setters and Add; JsonMapper/SDK Flatten and
    // user-configurable JSON serializers are not invoked.
    private static JsonData ApMemoryJson(JToken value, int depth, ref int nodes)
    {
        if (++nodes > 100000 || depth > 32) throw new InvalidOperationException("AP response data limit exceeded");
        if (value == null) throw new InvalidOperationException("Invalid AP response token");
        Type t = value.GetType();
        if (t == typeof(JObject))
        {
            var result = new JsonData();
            result.SetJsonType(JsonType.Object);
            foreach (var property in ((JObject)value).Properties())
            {
                if (property.GetType() != typeof(JProperty) || string.IsNullOrEmpty(property.Name))
                    throw new InvalidOperationException("Invalid AP response property");
                result[property.Name] = ApMemoryJson(property.Value, depth + 1, ref nodes);
            }
            return result;
        }
        if (t == typeof(JArray))
        {
            var result = new JsonData();
            result.SetJsonType(JsonType.Array);
            foreach (var item in (JArray)value) result.Add(ApMemoryJson(item, depth + 1, ref nodes));
            return result;
        }
        if (t != typeof(JValue)) throw new InvalidOperationException("Unsupported AP response token");
        var scalar = (JValue)value;
        if (scalar.Type == JTokenType.Null) return null;
        if (scalar.Type == JTokenType.String && scalar.Value is string text) return new JsonData(text);
        if (scalar.Type == JTokenType.Boolean && scalar.Value is bool flag) return new JsonData(flag);
        if (scalar.Type == JTokenType.Integer && (scalar.Value is int || scalar.Value is long))
            return new JsonData(Convert.ToInt64(scalar.Value));
        if (scalar.Type == JTokenType.Float && (scalar.Value is float || scalar.Value is double))
        {
            double number = Convert.ToDouble(scalar.Value);
            if (!double.IsNaN(number) && !double.IsInfinity(number)) return new JsonData(number);
        }
        throw new InvalidOperationException("Unsupported AP response value");
    }
}
#endif
