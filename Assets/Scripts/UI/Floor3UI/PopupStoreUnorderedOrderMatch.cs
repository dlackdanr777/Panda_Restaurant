using System;
using System.Collections.Generic;

/// <summary>
/// Packing and icon guidance compare counted material identities, never mutable list order.
/// Snapshot integrity continues to use PopupStoreExactOrderMatch's strict comparison.
/// </summary>
public static class PopupStoreUnorderedOrderMatch
{
    public static bool IsExact(PopupStoreMaterialCatalog catalog,
        IReadOnlyList<PopupStoreMaterialEntry> order, IReadOnlyList<PopupStoreMaterialEntry> counter)
    {
        if (order == null || counter == null || order.Count < 3 || order.Count > 5
            || order.Count != counter.Count || catalog == null || !catalog.TryGetRegisteredKinds(out var registered)) return false;
        return MatchesRegisteredOrder(registered, order, counter);
    }

    public static IReadOnlyList<int> FindExactSlots(PopupStoreMaterialCatalog catalog,
        IReadOnlyList<IReadOnlyList<PopupStoreMaterialEntry>> orders,
        IReadOnlyList<PopupStoreMaterialEntry> counter)
    {
        if (orders == null || orders.Count == 0 || orders.Count > 3 || counter == null
            || counter.Count < 3 || counter.Count > 5 || catalog == null || !catalog.TryGetRegisteredKinds(out var registered))
            return Array.Empty<int>();
        var matches = new List<int>();
        for (int i = 0; i < orders.Count; i++)
            if (MatchesRegisteredOrder(registered, orders[i], counter)) matches.Add(i);
        return matches.AsReadOnly();
    }

    /// <summary>Each duplicate consumes one available unit, from the leftmost order icon.</summary>
    public static bool[] MatchMask(IReadOnlyList<PopupStoreMaterialEntry> order,
        IReadOnlyList<PopupStoreMaterialEntry> counter)
    {
        if (order == null) return Array.Empty<bool>();
        var mask = new bool[order.Count];
        int bits = MatchBits(order, counter);
        for (int i = 0; i < mask.Length && i < 5; i++) mask[i] = (bits & (1 << i)) != 0;
        return mask;
    }

    internal static int MatchBits(IReadOnlyList<PopupStoreMaterialEntry> order,
        IReadOnlyList<PopupStoreMaterialEntry> counter)
    {
        if (order == null) return 0;
        if (order.Count < 3 || order.Count > 5 || counter == null || counter.Count > 5
            || !IsCanonicalOrder(order, null)) return 0;
        for (int i = 0; i < counter.Count; i++)
            if (!IsRegistered(counter[i], null)) return 0;
        int used = 0, matched = 0;
        for (int i = 0; i < order.Count; i++)
        {
            for (int j = 0; j < counter.Count; j++)
                if ((used & (1 << j)) == 0 && SameIdentity(order[i], counter[j]))
                {
                    used |= 1 << j;
                    matched |= 1 << i;
                    break;
                }
        }
        return matched;
    }

    internal static bool MatchesRegisteredOrder(IReadOnlyDictionary<string, PopupStoreMaterialKind> registered,
        IReadOnlyList<PopupStoreMaterialEntry> order, IReadOnlyList<PopupStoreMaterialEntry> counter)
    {
        if (order == null || counter.Count != order.Count || !IsCanonicalOrder(order, registered)) return false;
        int used = 0;
        for (int i = 0; i < counter.Count; i++)
        {
            var actual = counter[i];
            if (!IsRegistered(actual, registered)) return false;
            bool found = false;
            for (int j = 0; j < order.Count; j++)
                if ((used & (1 << j)) == 0 && SameIdentity(order[j], actual))
                {
                    used |= 1 << j;
                    found = true;
                    break;
                }
            if (!found) return false;
        }
        return true;
    }

    private static bool IsCanonicalOrder(IReadOnlyList<PopupStoreMaterialEntry> order,
        IReadOnlyDictionary<string, PopupStoreMaterialKind> registered)
    {
        if (order.Count < 3 || order.Count > 5) return false;
        int plushCount = order.Count - 2;
        for (int i = 0; i < order.Count; i++)
        {
            var kind = i < plushCount ? PopupStoreMaterialKind.Plush
                : i == plushCount ? PopupStoreMaterialKind.Box : PopupStoreMaterialKind.Ribbon;
            if (!IsRegistered(order[i], registered) || order[i].Kind != kind) return false;
        }
        return true;
    }

    private static bool IsRegistered(PopupStoreMaterialEntry material,
        IReadOnlyDictionary<string, PopupStoreMaterialKind> registered)
        => material != null && PopupStoreMaterialCatalog.IsKnownId(material.Id, material.Kind)
            && (registered == null || registered.TryGetValue(material.Id, out var kind) && kind == material.Kind);

    private static bool SameIdentity(PopupStoreMaterialEntry a, PopupStoreMaterialEntry b)
        => a.Kind == b.Kind && string.Equals(a.Id, b.Id, StringComparison.Ordinal);
}
