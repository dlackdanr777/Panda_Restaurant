#if UNITY_EDITOR
using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

// Preserve readonly evidence lists without traversing Unity vector computed properties.
public static class EN02Json
{
    public static JToken Token(object value) => JToken.FromObject(value, JsonSerializer.Create(new JsonSerializerSettings
    {
        Converters = { new VectorConverter() }
    }));
    sealed class VectorConverter : JsonConverter
    {
        public override bool CanConvert(Type type) => type == typeof(Vector2) || type == typeof(Vector3) || type == typeof(Vector4);
        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
        {
            writer.WriteStartObject();
            if (value is Vector2 v2)
            { writer.WritePropertyName("x"); writer.WriteValue(v2.x); writer.WritePropertyName("y"); writer.WriteValue(v2.y); }
            else if (value is Vector3 v3)
            { writer.WritePropertyName("x"); writer.WriteValue(v3.x); writer.WritePropertyName("y"); writer.WriteValue(v3.y); writer.WritePropertyName("z"); writer.WriteValue(v3.z); }
            else if (value is Vector4 v4)
            { writer.WritePropertyName("x"); writer.WriteValue(v4.x); writer.WritePropertyName("y"); writer.WriteValue(v4.y); writer.WritePropertyName("z"); writer.WriteValue(v4.z); writer.WritePropertyName("w"); writer.WriteValue(v4.w); }
            writer.WriteEndObject();
        }
        public override object ReadJson(JsonReader reader, Type type, object existingValue, JsonSerializer serializer)
        {
            var v = JObject.Load(reader);
            return type == typeof(Vector2) ? (object)new Vector2((float)v["x"], (float)v["y"])
                : type == typeof(Vector3) ? (object)new Vector3((float)v["x"], (float)v["y"], (float)v["z"])
                : new Vector4((float)v["x"], (float)v["y"], (float)v["z"], (float)v["w"]);
        }
    }
}
#endif
