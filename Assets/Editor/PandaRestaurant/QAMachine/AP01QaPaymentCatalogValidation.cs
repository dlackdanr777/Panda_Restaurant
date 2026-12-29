#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

// Extract only reviewed local prices/grants. The SDK catalog itself, including
// initialization flags, is intentionally never restored to the QA Player.
internal static class AP01QaPaymentCatalogValidation
{
    internal const string SourcePath = "Assets/Resources/IAPProductCatalog.json";
    internal static JObject Capture(string project)
    {
        string path = Path.Combine(Path.GetFullPath(project), SourcePath);
        AP01QaProjectPaths.NoReparse(path);
        byte[] bytes;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (stream.Length <= 0 || stream.Length > 256 * 1024) throw new IOException("Local payment source exceeds the bound.");
            bytes = new byte[(int)stream.Length]; int offset = 0;
            while (offset < bytes.Length) { int count = stream.Read(bytes, offset, bytes.Length - offset); if (count == 0) throw new IOException("Local payment source ended early."); offset += count; }
            if (stream.Length != bytes.Length) throw new IOException("Local payment source changed during capture.");
        }
        JObject raw;
        using (var reader = new JsonTextReader(new StringReader(new UTF8Encoding(false, true).GetString(bytes))) { DateParseHandling = DateParseHandling.None, MaxDepth = 32 })
        {
            raw = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (reader.Read()) throw new IOException("Unexpected trailing local payment source data.");
        }
        if (!(raw["products"] is JArray registered) || registered.Count != PaymentProductCatalog.DiamondProducts.Count)
            throw new InvalidOperationException("Local registered payment product count differs from the shared catalog.");
        var products = new JArray();
        foreach (var item in PaymentProductCatalog.DiamondProducts)
        {
            var matches = registered.OfType<JObject>().Where(x => x["id"]?.Type == JTokenType.String && (string)x["id"] == item.Id).ToArray();
            var price = matches.Length == 1 ? matches[0]["googlePrice"]?["num"] : null;
            if (price == null || (price.Type != JTokenType.Integer && price.Type != JTokenType.Float) || price.Value<decimal>() != item.PriceKrw ||
                !PaymentProductCatalog.ProductDiaMap.TryGetValue(item.Id, out int grant) || grant != item.Diamonds)
                throw new InvalidOperationException("Local payment price/grant registration mismatch: " + item.Id);
            products.Add(new JObject { ["id"] = item.Id, ["priceKrw"] = item.PriceKrw, ["diamonds"] = item.Diamonds });
        }
        var result = new JObject { ["schemaVersion"] = 1, ["status"] = "VALID", ["sourcePath"] = SourcePath,
            ["sourceSha256"] = Hash(bytes), ["catalogVersion"] = PaymentProductCatalog.Version, ["products"] = products,
            ["exchanges"] = new JArray(PaymentProductCatalog.GoldExchanges.Select(x => new JObject { ["id"] = x.Id, ["diamondCost"] = x.DiamondCost, ["gold"] = x.Gold })) };
        result["catalogSha256"] = Hash(Encoding.UTF8.GetBytes(result.ToString(Formatting.None)));
        return result;
    }
    private static string Hash(byte[] bytes)
    { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }
}
#endif
