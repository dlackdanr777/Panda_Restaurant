#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using BackEnd;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace PandaRestaurant.Editor.QAMachine
{
    // QA-only SDK boundary. No initialization, authentication, network or Unity object access.
    public static class QAEconomySdkValues
    {
        static readonly JsonSerializerSettings CopySettings = new JsonSerializerSettings
        {
            ContractResolver = new DefaultContractResolver
            {
                NamingStrategy = new CamelCaseNamingStrategy { ProcessDictionaryKeys = false, OverrideSpecifiedNames = false }
            },
            FloatParseHandling = FloatParseHandling.Decimal,
            DateParseHandling = DateParseHandling.None,
            TypeNameHandling = TypeNameHandling.None,
            Culture = CultureInfo.InvariantCulture,
            NullValueHandling = NullValueHandling.Include,
            ReferenceLoopHandling = ReferenceLoopHandling.Error
        };
        public static T Clone<T>(T value) where T : class
            => value == null ? null : JsonConvert.DeserializeObject<T>(JsonConvert.SerializeObject(value, CopySettings), CopySettings);

        public static JObject ReadObject(string json)
        {
            if (json == null) throw new ArgumentNullException(nameof(json));
            using (var reader = new JsonTextReader(new StringReader(json))
            { DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Decimal })
            {
                var result = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                if (reader.Read()) throw new InvalidDataException("Trailing SDK JSON data is not allowed.");
                return result;
            }
        }

        public static Param ToParam(JObject values)
        {
            if (values == null || !values.HasValues) throw new ArgumentException("Explicit nonempty SDK input is required.");
            var frozen = (JObject)values.DeepClone();
            // Validate/convert the complete input before publishing any SDK Param to the caller.
            var plain = (Dictionary<string, object>)ToPlainValue(frozen);
            foreach (string name in plain.Keys)
                if (string.IsNullOrEmpty(name) || char.IsDigit(name[0]))
                    throw new ArgumentException("Unsupported SDK field name: " + name);
            var result = new Param();
            foreach (var item in plain) result.Add(item.Key, item.Value);
            // The installed SDK is the authority on supported values; never accept a lossy/partial save.
            var serialized = ReadObject(result.GetJson());
            if (!SameValue(frozen, serialized))
                throw new InvalidDataException("SDK input roundtrip changed a field, type, value or precision; no Param was published.");
            return result;
        }

        static bool SameValue(JToken expected, JToken actual)
        {
            if (expected == null || actual == null || expected.Type != actual.Type) return false;
            if (expected is JObject obj)
            {
                var other = (JObject)actual;
                return obj.Count == other.Count && obj.Properties().All(p => SameValue(p.Value, other[p.Name]));
            }
            if (expected is JArray array)
            {
                var other = (JArray)actual;
                return array.Count == other.Count && array.Select((v, i) => SameValue(v, other[i])).All(x => x);
            }
            if (expected.Type == JTokenType.Float)
            {
                // JToken's floating comparison permits an approximate equality. The SDK boundary
                // requires the exact original scalar value, with no tolerance or precision fallback.
                object value = ((JValue)expected).Value;
                string raw = actual.ToString(Formatting.None);
                if (value is decimal dec) return decimal.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedDecimal) && parsedDecimal == dec;
                if (value is double dbl) return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedDouble) && parsedDouble.Equals(dbl);
                if (value is float single) return float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedSingle) && parsedSingle.Equals(single);
                return false;
            }
            return JToken.DeepEquals(expected, actual);
        }

        public static object ToPlainValue(JToken token)
        {
            if (token is JObject obj)
            {
                var dictionary = new Dictionary<string, object>(StringComparer.Ordinal);
                foreach (var field in obj.Properties()) dictionary.Add(field.Name, ToPlainValue(field.Value));
                return dictionary;
            }
            if (token is JArray array) return array.Select(ToPlainValue).ToArray();
            if (!(token is JValue scalar)) throw new ArgumentException("Unsupported SDK token container.");
            if (token.Type == JTokenType.Null) return null;
            object value = scalar.Value;
            if (token.Type == JTokenType.String && value is string || token.Type == JTokenType.Boolean && value is bool) return value;
            if (token.Type == JTokenType.Integer && (value is byte || value is sbyte || value is short || value is ushort
                || value is int || value is uint || value is long || value is ulong)) return value;
            if (token.Type == JTokenType.Float)
            {
                if (value is decimal) return value;
                if (value is double d && !double.IsNaN(d) && !double.IsInfinity(d)) return value;
                if (value is float f && !float.IsNaN(f) && !float.IsInfinity(f)) return value;
            }
            throw new ArgumentException("Unsupported SDK scalar: " + token.Type + "/" + value?.GetType().FullName);
        }

        // Runs the same installed SDK attribute-row reader used by the existing memory response.
        // This is a value conversion, not a global account/profile restore or server request.
        public static JObject ReadMemoryRow(JObject values, string account, string row)
        {
            if (values == null || string.IsNullOrEmpty(account) || string.IsNullOrEmpty(row))
                throw new ArgumentException("Committed row and explicit memory identifiers are required.");
            var response = MemoryRows(values, account, row);
            var flattened = response.FlattenRows();
            if (flattened == null || flattened.Count != 1) throw new InvalidDataException("SDK memory row readback count differs.");
            var result = ReadObject(flattened[0].ToJson());
            if ((string)result["owner_inDate"] != account || (string)result["inDate"] != row)
                throw new InvalidDataException("SDK memory row identity differs.");
            result.Remove("owner_inDate"); result.Remove("inDate");
            return result;
        }
        public static BackendReturnObject MemoryRows(JObject values, string account, string row)
        {
            var data = new JObject { ["owner_inDate"] = Attribute(new JValue(account)), ["inDate"] = Attribute(new JValue(row)) };
            foreach (var field in values.Properties())
            {
                if (field.Name == "owner_inDate" || field.Name == "inDate") throw new ArgumentException("Row values cannot replace memory identifiers.");
                data.Add(field.Name, Attribute(field.Value));
            }
            var response = new BackendReturnObject();
            var fields = new Dictionary<string, string> { ["StatusCode"] = "200", ["ReturnValue"] = new JObject
                { ["rows"] = new JArray(data), ["firstKey"] = JValue.CreateNull() }.ToString(Formatting.None), ["ErrorCode"] = "", ["Message"] = "QA owned memory response" };
            foreach (var pair in fields)
            {
                var property = typeof(BackendReturnObject).GetProperty(pair.Key, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (property == null) throw new InvalidOperationException("Installed SDK response boundary unavailable.");
                property.SetValue(response, Convert.ChangeType(pair.Value, property.PropertyType, CultureInfo.InvariantCulture));
            }
            return response;
        }
        static JObject Attribute(JToken value)
        {
            if (value is JObject obj) return new JObject { ["M"] = new JObject(obj.Properties().Select(p => new JProperty(p.Name, Attribute(p.Value)))) };
            if (value is JArray array) return new JObject { ["L"] = new JArray(array.Select(Attribute)) };
            ToPlainValue(value); // Reject unsupported scalars rather than fabricating a numeric attribute.
            if (value.Type == JTokenType.String) return new JObject { ["S"] = value.DeepClone() };
            if (value.Type == JTokenType.Boolean) return new JObject { ["BOOL"] = value.DeepClone() };
            if (value.Type == JTokenType.Null) return new JObject { ["NULL"] = true };
            return new JObject { ["N"] = value.ToString(Formatting.None) };
        }
    }
}
#endif
