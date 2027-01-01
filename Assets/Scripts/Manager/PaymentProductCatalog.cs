using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

// The existing local display prices and grants, shared by the shop and QA.
// This is not a live store quote; changing a product requires a catalog version change.
public static class PaymentProductCatalog
{
    public const string Version = "local-payment-20261229-v1";
    public sealed class DiamondProduct
    {
        public string Id { get; }
        public int PriceKrw { get; }
        public int Diamonds { get; }
        internal DiamondProduct(string id, int price, int amount) { Id = id; PriceKrw = price; Diamonds = amount; }
    }
    public sealed class GoldExchange
    {
        public string Id { get; }
        public int DiamondCost { get; }
        public int Gold { get; }
        internal GoldExchange(string id, int cost, int gold) { Id = id; DiamondCost = cost; Gold = gold; }
    }
    public static IReadOnlyList<DiamondProduct> DiamondProducts { get; } = Array.AsReadOnly(new[] {
        new DiamondProduct("dia_12", 1100, 12), new DiamondProduct("dia_65", 5500, 65),
        new DiamondProduct("dia_140", 11000, 140), new DiamondProduct("dia_450", 33000, 450),
        new DiamondProduct("dia_800", 55000, 800) });
    public static IReadOnlyList<GoldExchange> GoldExchanges { get; } = Array.AsReadOnly(new[] {
        new GoldExchange("gold_100000", 10, 100000), new GoldExchange("gold_600000", 50, 600000),
        new GoldExchange("gold_1500000", 100, 1500000), new GoldExchange("gold_5000000", 300, 5000000),
        new GoldExchange("gold_10000000", 500, 10000000) });
    public static IReadOnlyDictionary<string, int> ProductDiaMap { get; } = BuildMap();
    private static IReadOnlyDictionary<string, int> BuildMap()
    {
        var map = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var product in DiamondProducts) map.Add(product.Id, product.Diamonds);
        return new ReadOnlyDictionary<string, int>(map);
    }
}
