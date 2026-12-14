#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

public sealed class IapPurchaseFlowTests
{
    private sealed class Shop
    {
        internal double Now;
        internal bool Current = true;
        internal object Cart;
        internal string Profile;
        internal int Starts, Validations, Grants, Dia, Saves, Confirmations, Presentations;
        internal Action<bool> Validated, Saved;
        internal readonly IapPurchaseFlow Flow;
        internal readonly List<string> Warnings = new List<string>();

        internal Shop(HashSet<string> ledger = null)
        {
            Flow = new IapPurchaseFlow(ledger ?? new HashSet<string>(), () => Now, Warnings.Add);
        }

        internal bool Begin(bool missing = false, bool throws = false, bool ui = true)
        {
            return Flow.Begin("dia_65", "A", () => Current, () => missing ? null : new object(),
                (cart, profile) =>
                {
                    Starts++;
                    Cart = cart;
                    Profile = profile;
                    if (throws) throw new InvalidOperationException();
                },
                (product, token, reply) =>
                {
                    Validations++;
                    Validated = reply;
                    LastProduct = product;
                    LastToken = token;
                },
                amount => { Grants++; Dia += amount; },
                reply => { Saves++; Saved = reply; },
                ui ? new Action<int>(_ => Presentations++) : null);
        }

        internal string LastProduct, LastToken;

        internal void Pending(string token = "token", string product = "dia_65", string profile = null,
            string account = "A", string raw = null, string receiptProduct = "dia_65")
        {
            var data = new JObject { ["productId"] = receiptProduct, ["purchaseToken"] = token };
            var wrapper = new JObject
            {
                ["Store"] = "GooglePlay", ["TransactionID"] = token,
                ["Payload"] = new JObject { ["json"] = data.ToString() }.ToString()
            };
            Flow.Pending(product, token, raw ?? wrapper.ToString(), account, profile ?? Profile, () => Confirmations++);
        }
    }

    [Test]
    public void MissingProductAndStartExceptionReleaseOnlyOwnRequest()
    {
        var shop = new Shop();
        Assert.IsFalse(shop.Begin(missing: true));
        Assert.IsFalse(shop.Begin(throws: true));
        Assert.AreEqual(1, shop.Warnings.Count);
        object oldCart = shop.Cart;
        string oldProfile = shop.Profile;
        Assert.IsTrue(shop.Begin());
        shop.Flow.Fail(oldCart);
        shop.Pending(profile: oldProfile);
        Assert.IsFalse(shop.Begin());
        Assert.AreEqual(2, shop.Starts);
        Assert.AreEqual(0, shop.Validations);
        shop.Flow.Fail(shop.Cart);
        Assert.IsFalse(shop.Flow.Busy);
    }

    [Test]
    public void InvalidOrUnattributedPendingNeverValidatesOrConfirms()
    {
        var shop = new Shop();
        shop.Begin();
        shop.Pending(product: null);
        shop.Pending(product: "dia_12");
        shop.Pending(product: "unknown");
        shop.Pending(account: "B");
        shop.Pending(profile: "previous");
        shop.Pending(raw: "");
        shop.Pending(raw: "{}");
        shop.Pending(raw: "malformed");
        shop.Pending(receiptProduct: "dia_12");
        shop.Pending(token: "");
        Assert.AreEqual(0, shop.Validations + shop.Grants + shop.Confirmations);
    }

    [Test]
    public void ValidationFailureAndTimeoutIgnoreLateSuccess()
    {
        foreach (bool timeout in new[] { false, true })
        {
            var shop = new Shop();
            shop.Begin();
            shop.Pending();
            var late = shop.Validated;
            if (timeout) shop.Now = 31;
            else late(false);
            Assert.IsTrue(shop.Begin());
            late(true);
            shop.Pending();
            Assert.AreEqual(1, shop.Validations);
            Assert.IsTrue(shop.Flow.Busy);
            Assert.AreEqual(0, shop.Grants + shop.Saves + shop.Confirmations);
        }
    }

    [Test]
    public void DuplicatePendingAndCallbacksGrantAndConfirmOnceEvenWithoutUi()
    {
        foreach (bool ui in new[] { true, false })
        {
            var shop = new Shop();
            shop.Begin(ui: ui);
            shop.Pending();
            shop.Pending();
            Assert.AreEqual("dia_65", shop.LastProduct);
            Assert.AreEqual("token", shop.LastToken);
            shop.Validated(true);
            shop.Validated(true);
            shop.Pending();
            Assert.AreEqual(0, shop.Confirmations);
            shop.Saved(true);
            shop.Saved(true);
            shop.Pending();
            Assert.AreEqual(1, shop.Validations);
            Assert.AreEqual(1, shop.Grants);
            Assert.AreEqual(65, shop.Dia);
            Assert.AreEqual(1, shop.Saves);
            Assert.AreEqual(1, shop.Confirmations);
            Assert.AreEqual(ui ? 1 : 0, shop.Presentations);
            Assert.IsFalse(shop.Flow.Busy);
        }
    }

    [Test]
    public void SessionChangeAndDestructionBlockOldCallbacks()
    {
        foreach (bool destroy in new[] { false, true })
        {
            var shop = new Shop();
            shop.Begin();
            shop.Pending();
            if (destroy) shop.Flow.Cancel();
            else shop.Current = false;
            shop.Validated(true);
            Assert.AreEqual(0, shop.Grants + shop.Saves + shop.Confirmations);
            shop.Current = true;
            Assert.IsTrue(shop.Begin());
            shop.Pending("second");
            shop.Validated(true);
            shop.Current = false;
            shop.Saved(true);
            Assert.AreEqual(0, shop.Presentations + shop.Confirmations);
        }
    }

    [Test]
    public void SaveFailureNeverConfirmsOrRegrantsOnRecreation()
    {
        var ledger = new HashSet<string>();
        var shop = new Shop(ledger);
        shop.Begin();
        shop.Pending();
        shop.Validated(true);
        shop.Saved(false);
        shop.Saved(true);
        Assert.AreEqual(1, shop.Grants);
        Assert.AreEqual(0, shop.Confirmations + shop.Presentations);
        var next = new Shop(ledger);
        next.Begin();
        next.Pending();
        Assert.AreEqual(0, next.Validations + next.Grants + next.Confirmations);
        next.Pending("different");
        Assert.AreEqual(1, next.Validations);
    }
}
#endif
