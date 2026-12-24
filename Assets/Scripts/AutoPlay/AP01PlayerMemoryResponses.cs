#if PANDA_QA_PLAYER
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using BackEnd;
using LitJson;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

// Synthetic responses are registered against one live in-memory owner. This
// does not instantiate or authenticate the SDK or authorize Player execution.
internal sealed class AP01PlayerMemoryResponses
{
    private static AP01PlayerMemoryResponses active;
    internal static AP01PlayerMemoryResponses Active
    {
        get
        {
            var value = active;
            if (value == null) throw new InvalidOperationException("QA memory response owner is not installed.");
            value.Guard(); return value;
        }
    }
    internal void Bind()
    {
        Guard();
        if (active != null) throw new InvalidOperationException("A QA response owner is already installed.");
        active = this;
    }
    internal void Unbind()
    {
        if (!ReferenceEquals(active, this)) throw new InvalidOperationException("Different QA response owner.");
        active = null;
    }
    private sealed class Snapshot { internal bool Stage; internal JObject Row; internal string Raw; internal bool Revoked; }
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<BackendReturnObject, Snapshot> records =
        new System.Runtime.CompilerServices.ConditionalWeakTable<BackendReturnObject, Snapshot>();
    private readonly Func<bool> current;
    internal AP01QaPlayerContract.OwnerToken OwnerIdentity { get; }
    private readonly int thread = System.Threading.Thread.CurrentThread.ManagedThreadId;
    internal AP01PlayerMemoryResponses(AP01QaPlayerContract.OwnerToken owner, Func<bool> current)
    {
        OwnerIdentity = owner ?? throw new ArgumentNullException(nameof(owner));
        this.current = current ?? throw new ArgumentNullException(nameof(current)); Guard();
    }
    private void Guard()
    {
        if (thread != System.Threading.Thread.CurrentThread.ManagedThreadId || !current())
            throw new InvalidOperationException("Synthetic response owner is no longer current.");
    }
    internal void Register(BackendReturnObject response, JObject data, string account, string row, bool stage)
    {
        Guard();
        if (response == null || data == null || data.GetType() != typeof(JObject)
            || string.IsNullOrWhiteSpace(account) || string.IsNullOrWhiteSpace(row)
            || data.Property("owner_inDate") != null || data.Property("inDate") != null
            || (stage && (!data.TryGetValue(WaitingPartySaveData.FieldName, out var waiting)
                || waiting.Type != JTokenType.String)))
            throw new InvalidOperationException("Invalid synthetic response registration.");
        int count = 0; Convert(data, 0, ref count);
        string expected = CreateRow(data, account, row).GetReturnValue();
        if (!response.IsSuccess() || !string.Equals(response.GetReturnValue(), expected, StringComparison.Ordinal))
            throw new InvalidOperationException("Synthetic response payload differs from its registered row.");
        var copy = (JObject)data.DeepClone(); copy.Add("owner_inDate", account); copy.Add("inDate", row);
        records.Add(response, new Snapshot { Stage = stage, Row = copy, Raw = response.GetReturnValue() });
        Guard();
    }
    internal void Revoke(BackendReturnObject response)
    {
        // Revocation remains possible after the owner stops. Keep a weak-key
        // tombstone so an old response cannot be treated as an SDK response.
        if (response != null && records.TryGetValue(response, out var record))
        { record.Revoked = true; record.Row = null; record.Raw = null; }
    }
    internal JsonData Rows(BackendReturnObject response, bool stage)
    {
        Guard();
        if (response == null || !records.TryGetValue(response, out var record) || record.Revoked
            || record.Stage != stage || !string.Equals(record.Raw, response.GetReturnValue(), StringComparison.Ordinal))
            throw new InvalidOperationException("Unknown, changed, revoked or wrong-kind synthetic response.");
        var row = (JObject)record.Row.DeepClone();
        if (stage) { row.Remove(WaitingPartySaveData.FieldName); row.Remove("WaitingCustomerIdList"); }
        int count = 0; var data = Convert(row, 0, ref count);
        var result = new JsonData(); result.SetJsonType(JsonType.Array); result.Add(data);
        Guard(); return result;
    }
    private static JsonData Convert(JToken value, int depth, ref int count)
    {
        if (++count > 100000 || depth > 32 || value == null) throw new InvalidOperationException("Invalid synthetic response data.");
        Type type = value.GetType();
        if (type == typeof(JObject))
        {
            var result = new JsonData(); result.SetJsonType(JsonType.Object);
            foreach (JProperty p in ((JObject)value).Properties())
            {
                if (p.GetType() != typeof(JProperty) || string.IsNullOrEmpty(p.Name)) throw new InvalidOperationException("Invalid response field.");
                result[p.Name] = Convert(p.Value, depth + 1, ref count);
            }
            return result;
        }
        if (type == typeof(JArray))
        {
            var result = new JsonData(); result.SetJsonType(JsonType.Array);
            foreach (JToken item in (JArray)value) result.Add(Convert(item, depth + 1, ref count));
            return result;
        }
        if (type != typeof(JValue)) throw new InvalidOperationException("Unsupported response token.");
        var scalar = (JValue)value;
        if (scalar.Type == JTokenType.Null) return null;
        if (scalar.Type == JTokenType.String && scalar.Value is string text) return new JsonData(text);
        if (scalar.Type == JTokenType.Boolean && scalar.Value is bool flag) return new JsonData(flag);
        if (scalar.Type == JTokenType.Integer && (scalar.Value is int || scalar.Value is long))
            return new JsonData(System.Convert.ToInt64(scalar.Value));
        if (scalar.Type == JTokenType.Float && (scalar.Value is float || scalar.Value is double))
        {
            double n = System.Convert.ToDouble(scalar.Value);
            if (!double.IsNaN(n) && !double.IsInfinity(n)) return new JsonData(n);
        }
        throw new InvalidOperationException("Unsupported response scalar.");
    }

    // Construct the installed SDK's local response data shape without using any
    // of its authentication, initialization, persistence or transport APIs.
    internal static BackendReturnObject CreateRow(JObject data, string account, string row)
    {
        if (data == null || string.IsNullOrWhiteSpace(account) || string.IsNullOrWhiteSpace(row)
            || data.Property("owner_inDate") != null || data.Property("inDate") != null)
            throw new InvalidOperationException("Synthetic response row identity is invalid.");
        int count = 0; Convert(data, 0, ref count);
        var fields = new JObject { ["owner_inDate"] = Attribute(new JValue(account)), ["inDate"] = Attribute(new JValue(row)) };
        foreach (JProperty property in data.Properties()) fields.Add(property.Name, Attribute(property.Value));
        return Create("200", new JObject { ["rows"] = new JArray(fields), ["firstKey"] = JValue.CreateNull() }.ToString(Formatting.None));
    }
    internal static BackendReturnObject CreateWriteSuccess() => Create("204", "");
    internal static BackendReturnObject CreateAuthenticationSuccess() => Create("200", "");
    private static BackendReturnObject Create(string status, string raw)
    {
        var response = new BackendReturnObject();
        foreach (var pair in new Dictionary<string, string> { ["StatusCode"] = status, ["ReturnValue"] = raw,
            ["ErrorCode"] = "", ["Message"] = "QA synthetic memory response" })
        {
            var property = typeof(BackendReturnObject).GetProperty(pair.Key, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (property == null || !property.CanWrite) throw new InvalidOperationException("SDK local response shape is unavailable.");
            property.SetValue(response, System.Convert.ChangeType(pair.Value, property.PropertyType, CultureInfo.InvariantCulture));
        }
        return response;
    }
    private static JObject Attribute(JToken value)
    {
        if (value is JObject obj)
        {
            var properties = new JObject();
            foreach (JProperty p in obj.Properties()) properties.Add(p.Name, Attribute(p.Value));
            return new JObject { ["M"] = properties };
        }
        if (value is JArray array)
        {
            var values = new JArray(); foreach (JToken item in array) values.Add(Attribute(item));
            return new JObject { ["L"] = values };
        }
        if (value.Type == JTokenType.String) return new JObject { ["S"] = value.DeepClone() };
        if (value.Type == JTokenType.Boolean) return new JObject { ["BOOL"] = value.DeepClone() };
        if (value.Type == JTokenType.Null) return new JObject { ["NULL"] = true };
        if (value.Type == JTokenType.Integer || value.Type == JTokenType.Float)
            return new JObject { ["N"] = value.ToString(Formatting.None) };
        throw new InvalidOperationException("Unsupported synthetic attribute.");
    }
}
#endif
