#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
using Muks.BackEnd;
using NUnit.Framework;
using Unity.Services.LevelPlay;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class AdvertisementSessionExpiryTests
{
    [Test]
    public void RewardedThenClosed_GrantsOnce()
    {
        using (var scope = new Scope(AdType.Reward))
        {
            scope.Reward(); scope.Close(); scope.Reward(); scope.Close();
            scope.AssertOutcome(1, 1, 1, 1);
            CollectionAssert.AreEqual(new[] { "reward", "view", "close" }, scope.Events);
        }
    }

    [Test]
    public void ClosedThenRewarded_GrantsOnceAndCancelsWait()
    {
        using (var scope = new Scope(AdType.Reward))
        {
            scope.Close(); scope.Close();
            Assert.That(scope.Started, Is.EqualTo(1));
            scope.Reward(); scope.Reward();
            scope.AssertOutcome(1, 1, 1, 1);
            Assert.That(scope.Stopped, Is.EqualTo(1));
            CollectionAssert.AreEqual(new[] { "close", "reward", "view" }, scope.Events);
        }
    }

    [Test]
    public void NormalInterstitialClose_GrantsOnceBeforeClose()
    {
        using (var scope = new Scope(AdType.Interstitial))
        {
            scope.Close(); scope.Close();
            scope.AssertOutcome(1, 1, 1, 1);
            CollectionAssert.AreEqual(new[] { "reward", "view", "close" }, scope.Events);
        }
    }

    [Test]
    public void RewardTimeout_EndsOnlyItsUnrewardedSession()
    {
        using (var scope = new Scope(AdType.Reward))
        {
            scope.Close();
            Assert.That(scope.Timeout.Current, Is.TypeOf<WaitForSeconds>());
            Assert.That(scope.Timeout.MoveNext(), Is.False);
            scope.AssertOutcome(0, 0, 0, 1);
            Assert.That(scope.Stopped, Is.Zero);
        }
    }

    [Test]
    public void ExpirySignalBeforeBackendUpdate_BlocksRewardAndClose()
    {
        using (var scope = new Scope(AdType.Reward))
        {
            scope.SignalExpiry();
            scope.Reward(); scope.Close(); scope.Reward();
            scope.AssertOutcome(0, 0, 0, 0);
            Assert.That(scope.Failed, Is.Zero);
        }
    }

    [Test]
    public void ExpiredInterstitialClose_DoesNotGrantOrNotify()
    {
        using (var scope = new Scope(AdType.Interstitial))
        {
            scope.SignalExpiry();
            scope.Close(); scope.Close();
            scope.AssertOutcome(0, 0, 0, 0);
        }
    }

    [Test]
    public void ExpiryWhileWaitingForReward_CancelsWaitWithoutReward()
    {
        using (var scope = new Scope(AdType.Reward))
        {
            scope.Close();
            scope.SignalExpiry();
            scope.Reward(); scope.Close();
            scope.AssertOutcome(0, 0, 0, 1);
            Assert.That(scope.Stopped, Is.EqualTo(1));
        }
    }

    [Test]
    public void RewardBeforeExpiry_IsNotRepeatedOrReversed()
    {
        using (var scope = new Scope(AdType.Reward))
        {
            scope.Reward();
            scope.SignalExpiry();
            scope.Close(); scope.Reward();
            scope.AssertOutcome(1, 1, 1, 0);
        }
    }

    [Test]
    public void PausedExpiry_CancelsWaitAndLateCallbacksCannotTouchAnotherSession()
    {
        float originalScale = Time.timeScale;
        try
        {
            Time.timeScale = 0;
            using (var scope = new Scope(AdType.Reward))
            {
                scope.Close();
                var oldTimeout = scope.Timeout;
                scope.SignalExpiry();
                scope.TickAdManager();
                Assert.That(scope.Stopped, Is.EqualTo(1));
                scope.Reward(); scope.Close(); scope.TickAdManager();
                Assert.That(oldTimeout.MoveNext(), Is.False);
                scope.AssertOutcome(0, 0, 0, 1);
            }
        }
        finally { Time.timeScale = originalScale; }

        using (var scope = new Scope(AdType.Reward))
        {
            scope.Close();
            var oldTimeout = scope.Timeout;
            scope.Reward();
            scope.StartAnother();
            Assert.That(oldTimeout.MoveNext(), Is.False);
            Assert.That(scope.Active, Is.True);
            scope.Reward(); scope.Close();
            scope.AssertOutcome(2, 2, 2, 2);
            Assert.That(scope.Stopped, Is.EqualTo(1));
        }
    }

    [Test]
    public void ReentrantCallbacksAndExpiry_DoNotFinalizeReplacementOrSendFailure()
    {
        using (var scope = new Scope(AdType.Reward))
        {
            scope.OnClose = () => { scope.Reward(); scope.StartAnother(); };
            scope.Close();
            Assert.That(scope.Active, Is.True);
            scope.OnClose = null;
            scope.Reward(); scope.Close();
            scope.AssertOutcome(2, 2, 2, 2);
        }
        using (var scope = new Scope(AdType.Reward))
        {
            scope.OnClose = scope.SignalExpiry;
            scope.Close(); scope.Reward();
            scope.AssertOutcome(0, 0, 0, 1);
            Assert.That(scope.Failed, Is.Zero);
        }
    }

    [Test]
    public void FailureCallbacks_AreDeliveredNormallyButNotAfterExpiry()
    {
        using (var scope = new Scope(AdType.Reward))
        {
            scope.DisplayFailed();
            Assert.That(scope.Failed, Is.EqualTo(1));
            Assert.That(scope.Active, Is.False);
        }
        using (var scope = new Scope(AdType.Reward))
        {
            scope.SignalExpiry();
            scope.StartAnother();
            scope.DisplayFailed();
            Assert.That(scope.Failed, Is.Zero);
            Assert.That(scope.Active, Is.False);
        }
        using (var scope = new Scope(AdType.Reward))
        {
            scope.SignalExpiry();
            scope.LoadFailed();
            Assert.That(scope.Failed, Is.Zero);
            Assert.That(scope.Active, Is.False);
        }
    }

    [Test]
    public void ExpiryDuringRewardOrViewCallback_StopsLaterEffects()
    {
        using (var scope = new Scope(AdType.Interstitial))
        {
            scope.OnReward = scope.SignalExpiry;
            scope.Close();
            scope.AssertOutcome(1, 0, 1, 0);
        }
        using (var scope = new Scope(AdType.Interstitial))
        {
            scope.OnView = scope.SignalExpiry;
            scope.Close();
            scope.AssertOutcome(1, 1, 1, 0);
        }
    }

    private sealed class Scope : IDisposable
    {
        private const string Unit = "isolated-ad";
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private readonly AdManager _ad;
        private readonly WatchAdButton _button;
        private readonly BackendManager _backend;
        private readonly FieldInfo _backendInstance;
        private readonly object _originalBackend;
        private readonly LevelPlayReward _reward;
        public int Rewards, Views, Saves, Closed, Failed, Started, Stopped;
        public readonly List<string> Events = new List<string>();
        public Action OnClose, OnReward, OnView;
        public IEnumerator Timeout;
        public bool Active => Field(typeof(AdManager), "_activeSession").GetValue(_ad) != null;

        public Scope(AdType type)
        {
            Assert.That(BackEnd.Backend.IsInitialized || BackEnd.Backend.IsLogin, Is.False);
            Assert.That(BackendManager.IsSessionExpired, Is.False);
            _backendInstance = Field(typeof(BackendManager), "_instance");
            _originalBackend = _backendInstance.GetValue(null);
            Assert.That(ReferenceEquals(_originalBackend, null), Is.True);
            _backend = (BackendManager)FormatterServices.GetUninitializedObject(typeof(BackendManager));
            Field(typeof(BackendManager), "_isLogin").SetValue(_backend, true);
            _ad = (AdManager)FormatterServices.GetUninitializedObject(typeof(AdManager));
            _button = (WatchAdButton)FormatterServices.GetUninitializedObject(typeof(WatchAdButton));
            _reward = (LevelPlayReward)Activator.CreateInstance(typeof(LevelPlayReward), Flags, null,
                new object[] { "fake", 1 }, null);
            Set(_ad, "_sdkReady", true);
            Set(_ad, "_adTypes", new Dictionary<string, AdType> { [Unit] = type });
            Set(_ad, "_isLoading", new Dictionary<string, bool> { [Unit] = true });
            Set(_ad, "_lastFailedTime", new Dictionary<string, float>());
            Set(_ad, "_rewardedAds", new Dictionary<string, LevelPlayRewardedAd>());
            Set(_ad, "_interstitialAds", new Dictionary<string, LevelPlayInterstitialAd>());
            Set(_ad, "_loadedTime", new Dictionary<string, float>());
            Set(_ad, "_editorAdvertisingViewCount", new Action(() => { Views++; Events.Add("view"); OnView?.Invoke(); }));
            Set(_ad, "_editorStartRewardTimeout", new Action<IEnumerator>(routine =>
            {
                Started++; Timeout = routine;
                Assert.That(routine.MoveNext(), Is.True);
            }));
            Set(_ad, "_editorStopRewardTimeout", new Action<IEnumerator>(_ => Stopped++));
            Set(_button, "_adUnitId", Unit);
            _button.OnAdRewarded += () => { Rewards++; Saves++; Events.Add("reward"); OnReward?.Invoke(); };
            _button.OnAdClosed += () => { Closed++; Events.Add("close"); OnClose?.Invoke(); };
            _button.OnAdDisplayFailed += () => Failed++;
            _backendInstance.SetValue(null, _backend);
            try { StartAnother(); }
            catch { _backendInstance.SetValue(null, _originalBackend); throw; }
        }

        public void StartAnother() => Invoke(_button, "ShowAd", _ad);
        public void Reward() => Invoke(_ad, "OnAdRewarded", Unit, null, _reward);
        public void Close() => Invoke(_ad, "OnAdClosed", Unit, null);
        public void DisplayFailed()
        {
            LogAssert.Expect(LogType.Error, new Regex("\\[AdManager\\].*isolated-ad"));
            Invoke(_ad, "OnAdDisplayFailed", Unit, null, Error());
        }
        public void LoadFailed()
        {
            LogAssert.Expect(LogType.Error, new Regex("\\[AdManager\\].*isolated-ad"));
            Invoke(_ad, "OnAdLoadFailed", Unit, Error());
        }
        private static LevelPlayAdError Error() => (LevelPlayAdError)Activator.CreateInstance(
            typeof(LevelPlayAdError), Flags, null, new object[] { Unit, 1, "fake" }, null);
        public void TickAdManager() => Invoke(_ad, "Update");
        public void SignalExpiry()
        {
            Invoke(_backend, "OnOtherDeviceLoginDetected");
            Assert.That(BackendManager.IsSessionExpired, Is.True);
        }
        public void AssertOutcome(int rewards, int views, int saves, int closed)
        {
            Assert.That(Rewards, Is.EqualTo(rewards));
            Assert.That(Views, Is.EqualTo(views));
            Assert.That(Saves, Is.EqualTo(saves));
            Assert.That(Closed, Is.EqualTo(closed));
            Assert.That(Active, Is.False);
        }
        public void Dispose() => _backendInstance.SetValue(null, _originalBackend);
        private static FieldInfo Field(Type type, string name)
            => type.GetField(name, Flags) ?? throw new MissingFieldException(type.Name, name);
        private static void Set(object target, string name, object value)
            => Field(target.GetType(), name).SetValue(target, value);
        private static void Invoke(object target, string name, params object[] args)
            => (target.GetType().GetMethod(name, Flags) ?? throw new MissingMethodException(name)).Invoke(target, args);
    }
}
#endif
