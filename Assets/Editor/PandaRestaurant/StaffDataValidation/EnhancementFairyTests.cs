#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Muks.UI;

public sealed class EnhancementFairyTests
{
    [Test]
    public void EligibilityUsesActualUpgradeTypeAndRejectsRecipesAndInvalidTypes()
    {
        using (var f = new Fixture())
        {
            Assert.That(EnhancementFairyCatalog.IsEligible(f.Items[0]), Is.True);
            Assert.That(EnhancementFairyCatalog.IsEligible(f.Recipe), Is.False);
            Set(f.Items[0], "_upgradeType", UpgradeType.Length);
            Assert.That(EnhancementFairyCatalog.IsEligible(f.Items[0]), Is.False);
            Set(f.Items[0], "_upgradeType", (UpgradeType)(-1));
            Assert.That(EnhancementFairyCatalog.IsEligible(f.Items[0]), Is.False);
            Assert.That(EnhancementFairyCatalog.IsEligible(null), Is.False);
        }
    }

    [Test]
    public void OwnershipRestoreIsSilentAndDuplicateMaterialsCreateOnlyOneFairy()
    {
        using (var f = new Fixture())
        {
            f.Habitat.RestoreOwnership(new[] { "ITEM0", "ITEM0", "ITEM1", "RECIPE" });
            Assert.That(f.Habitat.OwnedTypeCount, Is.EqualTo(2));
            Assert.That(f.Habitat.ActiveCount, Is.EqualTo(2));
            Assert.That(f.Habitat.ArrivalPresentationCount, Is.Zero);
            f.Habitat.RestoreOwnership(new[] { "ITEM0", "ITEM1" });
            Assert.That(f.Habitat.PooledObjectCount, Is.EqualTo(2));
            Assert.That(f.Habitat.ArrivalPresentationCount, Is.Zero);
        }
    }

    [Test]
    public void ConfirmedFirstAcquisitionPopsOnceAndRecipeNeverEntersTheHabitat()
    {
        using (var f = new Fixture())
        {
            Assert.That(f.Habitat.ConfirmAcquisition("transaction-a", f.Items[0]), Is.True);
            Assert.That(f.Habitat.ConfirmAcquisition("transaction-a", f.Items[0]), Is.False);
            Assert.That(f.Habitat.ConfirmAcquisition("transaction-b", f.Items[0]), Is.False);
            Assert.That(f.Habitat.ConfirmAcquisition("recipe", f.Recipe), Is.False);
            Assert.That(f.Habitat.ActiveCount, Is.EqualTo(1));
            Assert.That(f.Habitat.ArrivalPresentationCount, Is.EqualTo(1));
            Assert.That(f.Arrivals.PendingCount, Is.EqualTo(1), "A started birth is pending until landing");
            Advance(f, BirthSeconds(f) + .1f);
            Assert.That(f.Arrivals.PendingCount, Is.Zero);
        }
    }

    [Test]
    public void LockAndHiddenFloorDeferArrivalAndSuspendSimulation()
    {
        using (var f = new Fixture())
        {
            f.Habitat.SetFloorVisible(false, true);
            f.Habitat.ConfirmAcquisition("new", f.Items[0]);
            Assert.That(f.Habitat.ActiveCount, Is.Zero);
            Assert.That(f.Habitat.enabled, Is.False);
            Assert.That(f.Arrivals.PendingCount, Is.EqualTo(1));
            f.Habitat.SetFloorVisible(true, false);
            Assert.That(f.Habitat.ArrivalPresentationCount, Is.Zero);
            f.Habitat.SetFloorVisible(true, true);
            Assert.That(f.Habitat.ArrivalPresentationCount, Is.EqualTo(1));
            var brain = f.Habitat.GetActiveBrain(0);
            f.Habitat.AdvancePreview(0.1f);
            float elapsed = brain.ElapsedSeconds;
            f.Habitat.SetFloorVisible(true, false);
            for (int i = 0; i < 100; i++) f.Habitat.AdvancePreview(0.1f);
            Assert.That(brain.ElapsedSeconds, Is.EqualTo(elapsed));
            Assert.That(f.Habitat.GetComponentsInChildren<SpriteRenderer>().Length, Is.Zero);
            f.Habitat.SetFloorVisible(true, true);
            Assert.That(f.Habitat.ArrivalPresentationCount, Is.EqualTo(1));
            Assert.That(f.Arrivals.PendingCount, Is.EqualTo(1), "Interrupted birth restarts without consuming the confirmed arrival");
            Advance(f, BirthSeconds(f) + .1f);
            Assert.That(f.Arrivals.PendingCount, Is.Zero);
        }
    }

    [Test]
    public void BirthEffectsToggleOnlyAtTransitionsAndResetOnHideAndPoolReuse()
    {
        using (var f = new Fixture())
        {
            f.Habitat.ConfirmAcquisition("birth", f.Items[0]);
            var view = FairyView(f, "ITEM0");
            var stars = (SpriteRenderer[])EnhancementFairyStage1Host.Get(view, "Stars");
            var puff = (SpriteRenderer)EnhancementFairyStage1Host.Get(view, "Puff");
            var body = (SpriteRenderer)EnhancementFairyStage1Host.Get(view, "Body");
            void CheckEffect(int count, bool visible)
            {
                for (int i = 0; i < stars.Length; i++) Assert.That(stars[i].enabled, Is.EqualTo(i < count));
                Assert.That(puff.enabled, Is.EqualTo(visible));
                int writes = f.Habitat.EffectToggleCount;
                RenderView(f, view);
                Assert.That(f.Habitat.EffectToggleCount, Is.EqualTo(writes));
            }

            CheckEffect(3, false);
            int trailWrites = f.Habitat.EffectToggleCount;
            Advance(f, f.Settings.TrailSeconds + f.Settings.GatherSeconds + .05f);
            CheckEffect(5, true);
            Assert.That(f.Habitat.EffectToggleCount - trailWrites, Is.EqualTo(3), "Keep the three trail stars enabled");
            f.Habitat.SetFloorVisible(true, false);
            CheckEffect(0, false);
            f.Habitat.SetFloorVisible(true, true);
            CheckEffect(5, true);
            f.Habitat.ResetOfflineSession(new[] { "ITEM1" });
            Assert.That(FairyView(f, "ITEM1"), Is.SameAs(view));
            Advance(f, 1f);
            CheckEffect(0, false);
            Assert.That(body.color.a, Is.GreaterThan(0f));
        }
    }

    [Test]
    public void ActiveCapKeepsAllOwnershipAndReusesBoundedPoolWhileRotating()
    {
        using (var f = new Fixture())
        {
            f.Settings.MaxActive = 2;
            f.Settings.RotationSeconds = 1f;
            f.Habitat.RestoreOwnership(new[] { "ITEM0", "ITEM1", "ITEM2", "ITEM3", "ITEM4" });
            var seen = new HashSet<string>();
            for (int frame = 0; frame < 250; frame++)
            {
                f.Habitat.AdvancePreview(0.1f);
                Assert.That(f.Habitat.ActiveCount, Is.LessThanOrEqualTo(2));
                Assert.That(f.Habitat.PooledObjectCount, Is.LessThanOrEqualTo(2));
                for (int i = 0; i < f.Habitat.ActiveCount; i++) seen.Add(f.Habitat.GetActiveBrain(i).ItemId);
            }
            Assert.That(f.Habitat.OwnedTypeCount, Is.EqualTo(5));
            Assert.That(seen.Count, Is.EqualTo(5), "Every owned type must get a turn without allocating more views.");
        }
    }

    [Test]
    public void NewArrivalsHavePriorityAndOverflowArrivalsWaitForTheirOwnPop()
    {
        using (var f = new Fixture())
        {
            f.Settings.MaxActive = 1;
            f.Settings.NewArrivalPrioritySeconds = 1f;
            f.Habitat.RestoreOwnership(new[] { "ITEM0" });
            f.Habitat.ConfirmAcquisition("new1", f.Items[1]);
            Assert.That(f.Habitat.GetActiveBrain(0).ItemId, Is.EqualTo("ITEM1"));
            f.Habitat.ConfirmAcquisition("new2", f.Items[2]);
            Assert.That(f.Habitat.GetActiveBrain(0).ItemId, Is.EqualTo("ITEM1"));
            Assert.That(f.Arrivals.PendingCount, Is.EqualTo(2), "The active and queued births remain pending");
            Advance(f, BirthSeconds(f) + f.Settings.BirthStartDelay.y + .4f);
            Assert.That(f.Habitat.GetActiveBrain(0).ItemId, Is.EqualTo("ITEM2"));
            Assert.That(f.Habitat.ArrivalPresentationCount, Is.EqualTo(2));
            Assert.That(f.Habitat.PooledObjectCount, Is.EqualTo(1));
            Assert.That(f.Arrivals.PendingCount, Is.EqualTo(1), "Only the first completed birth was consumed");
            Advance(f, BirthSeconds(f) + .1f);
            Assert.That(f.Arrivals.PendingCount, Is.Zero);
        }
    }

    [Test]
    public void SceneReconstructionDoesNotReplayConsumedArrivalOrDuplicateObjects()
    {
        using (var f = new Fixture())
        {
            f.Habitat.ConfirmAcquisition("new", f.Items[0]);
            Advance(f, BirthSeconds(f) + .1f);
            Assert.That(f.Arrivals.PendingCount, Is.Zero, "Only a completed birth is silent on scene reconstruction");
            UnityEngine.Object.DestroyImmediate(f.Host);
            f.Host = new GameObject("Recreated floor");
            f.Habitat = f.Host.AddComponent<EnhancementFairyHabitat>();
            f.Habitat.ConfigureOffline(f.Items, new[] { "ITEM0" }, f.Settings, f.Arrivals);
            Assert.That(f.Habitat.ActiveCount, Is.EqualTo(1));
            Assert.That(f.Habitat.ArrivalPresentationCount, Is.Zero);
            Assert.That(f.Habitat.PooledObjectCount, Is.EqualTo(1));
            Assert.That(f.Habitat.ConfirmAcquisition("retry", f.Items[0]), Is.False);
        }
    }

    [Test]
    public void UnseenArrivalSurvivesSceneReplacementUntilFloorBecomesVisible()
    {
        using (var f = new Fixture())
        {
            f.Habitat.SetFloorVisible(false, false);
            f.Habitat.ConfirmAcquisition("new", f.Items[0]);
            UnityEngine.Object.DestroyImmediate(f.Host);
            f.Host = new GameObject("Recreated floor");
            f.Habitat = f.Host.AddComponent<EnhancementFairyHabitat>();
            f.Habitat.ConfigureOffline(f.Items, new[] { "ITEM0" }, f.Settings, f.Arrivals);
            Assert.That(f.Habitat.ArrivalPresentationCount, Is.EqualTo(1));
            Assert.That(f.Arrivals.PendingCount, Is.EqualTo(1));
            Advance(f, BirthSeconds(f) + .1f);
            Assert.That(f.Arrivals.PendingCount, Is.Zero);
        }
    }

    [Test]
    public void InactiveHierarchyDefersPopAndOfflineAccountResetClearsDeduplication()
    {
        using (var f = new Fixture())
        {
            f.Host.SetActive(false);
            f.Habitat.ConfirmAcquisition("hidden", f.Items[0]);
            Assert.That(f.Habitat.ArrivalPresentationCount, Is.Zero);
            Assert.That(f.Arrivals.PendingCount, Is.EqualTo(1));
            f.Host.SetActive(true);
            // EditMode does not schedule ordinary MonoBehaviour lifecycle callbacks.
            // The explicit resume is also the public path used by the integrated offline host.
            f.Habitat.SetFloorVisible(true, true);
            Assert.That(f.Habitat.ArrivalPresentationCount, Is.EqualTo(1));
            f.Habitat.ResetOfflineSession(Array.Empty<string>());
            Assert.That(f.Habitat.ActiveCount, Is.Zero);
            Assert.That(f.Habitat.ConfirmAcquisition("fresh-account", f.Items[0]), Is.True);
            Assert.That(f.Habitat.ArrivalPresentationCount, Is.EqualTo(1));
            Assert.That(f.Habitat.PooledObjectCount, Is.EqualTo(1));
        }
    }

    [Test]
    public void OfflineSessionResetStopsOldPuffsAndOnlyNewItemPlaysAnArrival()
    {
        using (var f = new Fixture())
        {
            f.Settings.BirthStartDelay = new Vector2(.1f, .1f);
            for (int i = 0; i < 4; i++) f.Habitat.ConfirmAcquisition("old" + i, f.Items[i]);
            Assert.That(CountEnabledPuffs(f.Host), Is.Zero, "The first arrival begins with the trail");
            Advance(f, f.Settings.TrailSeconds + f.Settings.GatherSeconds + .6f);
            Assert.That(CountEnabledPuffs(f.Host), Is.EqualTo(4), "Staggered births may overlap, so reset must stop every active puff");
            Assert.That(f.Habitat.ActiveBirthCount, Is.EqualTo(4));
            Assert.That(f.Arrivals.PendingCount, Is.EqualTo(4));
            f.Habitat.ResetOfflineSession(new[] { "ITEM0", "ITEM1", "ITEM2", "ITEM3" });
            Assert.That(CountEnabledPuffs(f.Host), Is.Zero);
            f.Habitat.ConfirmAcquisition("new-account", f.Items[4]);
            Assert.That(CountEnabledPuffs(f.Host), Is.Zero);
            Advance(f, f.Settings.TrailSeconds + f.Settings.GatherSeconds + .2f);
            Assert.That(CountEnabledPuffs(f.Host), Is.EqualTo(1));
            Assert.That(f.Habitat.ArrivalPresentationCount, Is.EqualTo(1));
            Assert.That(f.Habitat.ActiveCount, Is.EqualTo(5));
        }
    }

    private static int CountEnabledPuffs(GameObject host)
    {
        int count = 0;
        foreach (var renderer in host.GetComponentsInChildren<SpriteRenderer>())
            if (renderer.name == "Arrival puff" && renderer.enabled) count++;
        return count;
    }

    [Test]
    public void ActionWeightsAreConfigurableAndZeroWeightsSafelyRest()
    {
        using (var f = new Fixture())
        {
            f.Settings.HopProbability = f.Settings.VisitProbability = f.Settings.WalkProbability = 0f;
            f.Settings.LookProbability = f.Settings.TurnProbability = f.Settings.RestProbability = 0f;
            f.Settings.InitialWaitSeconds = new Vector2(0.1f, 0.1f);
            var brain = new EnhancementFairyBrain("ITEM0", f.Settings);
            for (int i = 0; i < 100; i++)
            {
                brain.Step(0.1f, Vector2.one, true);
                Assert.That(brain.Action, Is.EqualTo(EnhancementFairyAction.Rest));
            }
        }
    }

    [Test]
    public void ConfiguredHopDurationAndHeightControlTheActualVisualOffset()
    {
        using (var f = new Fixture())
        {
            f.Settings.HopProbability = 1f;
            f.Settings.VisitProbability = f.Settings.WalkProbability = f.Settings.LookProbability = 0f;
            f.Settings.TurnProbability = f.Settings.RestProbability = 0f;
            f.Settings.InitialWaitSeconds = new Vector2(0.1f, 0.1f);
            f.Settings.HopSeconds = 2f;
            f.Settings.MaximumHops = 1;
            f.Settings.HopHeight = 1f;
            f.Settings.IdleLift = f.Settings.IdleBobAmplitude = 0f;
            var brain = new EnhancementFairyBrain("ITEM0", f.Settings);
            brain.Step(0.1f, Vector2.zero, false);
            for (int i = 0; i < 5; i++) brain.Step(0.1f, Vector2.zero, false);
            Assert.That(brain.Action, Is.EqualTo(EnhancementFairyAction.Hop));
            Assert.That(brain.VisualHeight, Is.EqualTo(Mathf.Sqrt(0.5f)).Within(0.001f));
        }
    }

    [Test]
    public void ClosingViewStillBlocksArrivalAfterNavigationHasRemovedIt()
    {
        using (var f = new Fixture())
        {
            var viewHost = new GameObject("Closing UI");
            try
            {
                var view = viewHost.AddComponent<FairyClosingTestView>();
                Set(f.Habitat, "_sceneViews", new UIView[] { view });
                var check = typeof(EnhancementFairyHabitat).GetMethod("HasClosingViews", BindingFlags.Instance | BindingFlags.NonPublic);
                var blocking = typeof(EnhancementFairyHabitat).GetMethod("HasBlockingViews", BindingFlags.Instance | BindingFlags.NonPublic);
                view.VisibleState = VisibleState.Disappearing;
                Assert.That((bool)check.Invoke(f.Habitat, null), Is.True);
                Assert.That((bool)blocking.Invoke(f.Habitat, null), Is.True);
                view.VisibleState = VisibleState.Disappeared;
                Assert.That((bool)check.Invoke(f.Habitat, null), Is.False);
                Assert.That((bool)blocking.Invoke(f.Habitat, null), Is.False);
                view.VisibleState = VisibleState.Disappearing;
                viewHost.SetActive(false);
                Assert.That((bool)check.Invoke(f.Habitat, null), Is.False);
                Assert.That((bool)blocking.Invoke(f.Habitat, null), Is.False);
            }
            finally { UnityEngine.Object.DestroyImmediate(viewHost); }
        }
    }

    [Test]
    public void WalkingDistanceUsesElapsedSecondsAcrossDifferentVisualUpdateRates()
    {
        using (var f = new Fixture())
        {
            f.Settings.InitialWaitSeconds = new Vector2(.1f, .1f);
            f.Settings.GroundArea = new Rect(-1000, -1000, 2000, 2000);
            f.Settings.WalkRadius = new Vector2(100, 100);
            f.Settings.WalkSeconds = new Vector2(10, 10);
            f.Settings.WalkProbability = 1;
            f.Settings.HopProbability = f.Settings.VisitProbability = f.Settings.LookProbability = 0;
            f.Settings.TurnProbability = f.Settings.RestProbability = 0;
            var fast = new EnhancementFairyBrain("elapsed-walk", f.Settings);
            var slow = new EnhancementFairyBrain("elapsed-walk", f.Settings);
            fast.Step(.1f, Vector2.zero, false); slow.Step(.1f, Vector2.zero, false);
            Vector2 start = fast.GroundPosition;
            for (int i = 0; i < 30; i++) fast.Step(.01f, Vector2.zero, false);
            for (int i = 0; i < 3; i++) slow.Step(.1f, Vector2.zero, false);
            Assert.That(fast.Action, Is.EqualTo(EnhancementFairyAction.Walk));
            Assert.That(slow.Action, Is.EqualTo(EnhancementFairyAction.Walk));
            Assert.That(Vector2.Distance(start, fast.GroundPosition), Is.GreaterThan(.15f));
            Assert.That(Vector2.Distance(fast.GroundPosition, slow.GroundPosition), Is.LessThan(.002f));
            Assert.That(fast.ElapsedSeconds, Is.EqualTo(slow.ElapsedSeconds).Within(.00001f));
        }
    }

    [Test]
    public void HopOffsetUsesElapsedSecondsAcrossDifferentVisualUpdateRates()
    {
        using (var f = new Fixture())
        {
            f.Settings.InitialWaitSeconds = new Vector2(.1f, .1f);
            f.Settings.HopProbability = 1;
            f.Settings.WalkProbability = f.Settings.VisitProbability = f.Settings.LookProbability = 0;
            f.Settings.TurnProbability = f.Settings.RestProbability = 0;
            f.Settings.HopSeconds = 2;
            f.Settings.MaximumHops = 1;
            var fast = new EnhancementFairyBrain("elapsed-hop", f.Settings);
            var slow = new EnhancementFairyBrain("elapsed-hop", f.Settings);
            fast.Step(.1f, Vector2.zero, false); slow.Step(.1f, Vector2.zero, false);
            for (int i = 0; i < 30; i++) fast.Step(.01f, Vector2.zero, false);
            for (int i = 0; i < 3; i++) slow.Step(.1f, Vector2.zero, false);
            Assert.That(fast.Action, Is.EqualTo(EnhancementFairyAction.Hop));
            Assert.That(fast.VisualHeight, Is.EqualTo(slow.VisualHeight).Within(.00001f));
            Assert.That(fast.Squash, Is.EqualTo(slow.Squash).Within(.00001f));
        }
    }

    [Test]
    public void InvalidElapsedTimeDoesNotCorruptHabitatOrMoveFairies()
    {
        using (var f = new Fixture())
        {
            f.Habitat.RestoreOwnership(new[] { "ITEM0" });
            f.Habitat.AdvancePreview(.02f);
            var brain = f.Habitat.GetActiveBrain(0);
            float elapsed = brain.ElapsedSeconds;
            Vector2 position = brain.GroundPosition;
            foreach (float invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, -1f, 0f })
                f.Habitat.AdvancePreview(invalid);
            Assert.That(brain.ElapsedSeconds, Is.EqualTo(elapsed));
            Assert.That(brain.GroundPosition, Is.EqualTo(position));
            f.Habitat.AdvancePreview(.02f);
            Assert.That(brain.ElapsedSeconds, Is.EqualTo(elapsed + .02f).Within(.00001f));
        }
    }

    public sealed class FairyClosingTestView : UIView
    {
        public override void Init() { }
        public override void Show() { }
        public override void Hide() { }
    }

    [Test]
    public void FairiesHaveNoInputPhysicsOrGameplayComponents()
    {
        using (var f = new Fixture())
        {
            f.Habitat.RestoreOwnership(new[] { "ITEM0", "ITEM1" });
            Assert.That(f.Host.GetComponentsInChildren<Collider>(true), Is.Empty);
            Assert.That(f.Host.GetComponentsInChildren<Collider2D>(true), Is.Empty);
            Assert.That(f.Host.GetComponentsInChildren<Graphic>(true), Is.Empty);
            Assert.That(f.Host.GetComponentsInChildren<Rigidbody2D>(true), Is.Empty);
            Assert.That(f.Host.GetComponentsInChildren<MonoBehaviour>(true).Length, Is.EqualTo(1));
            foreach (var renderer in f.Host.GetComponentsInChildren<SpriteRenderer>(true))
                Assert.That(renderer.gameObject.layer, Is.EqualTo(2));
        }
    }

    [Test]
    public void BehaviourStaysInsideFloorAndDoesNotConsumeGachaRandomness()
    {
        using (var f = new Fixture())
        {
            var randomBefore = UnityEngine.Random.state;
            f.Habitat.RestoreOwnership(new[] { "ITEM0", "ITEM1", "ITEM2" });
            var observedActions = new HashSet<EnhancementFairyAction>();
            for (int frame = 0; frame < 2000; frame++)
            {
                f.Habitat.AdvancePreview(0.1f);
                for (int i = 0; i < f.Habitat.ActiveCount; i++)
                {
                    var brain = f.Habitat.GetActiveBrain(i);
                    var bounds = f.Settings.SafeGroundArea;
                    Assert.That(brain.GroundPosition.x, Is.InRange(bounds.xMin, bounds.xMax));
                    Assert.That(brain.GroundPosition.y, Is.InRange(bounds.yMin, bounds.yMax));
                    observedActions.Add(brain.Action);
                }
            }
            Assert.That(UnityEngine.Random.state, Is.EqualTo(randomBefore));
            Assert.That(observedActions, Does.Contain(EnhancementFairyAction.Rest));
            Assert.That(observedActions, Does.Contain(EnhancementFairyAction.Walk));
            Assert.That(observedActions, Does.Contain(EnhancementFairyAction.Hop));
            Assert.That(observedActions, Does.Contain(EnhancementFairyAction.Visit));
        }
    }

    [Test]
    public void EachIdHasReproducibleIndependentBehaviour()
    {
        using (var f = new Fixture())
        {
            var first = new EnhancementFairyBrain("ITEM0", f.Settings);
            var duplicate = new EnhancementFairyBrain("ITEM0", f.Settings);
            var other = new EnhancementFairyBrain("ITEM1", f.Settings);
            Assert.That(first.GroundPosition, Is.Not.EqualTo(other.GroundPosition));
            for (int i = 0; i < 100; i++)
            {
                first.Step(0.1f, Vector2.zero, false);
                other.Step(0.1f, Vector2.zero, false);
                duplicate.Step(0.1f, Vector2.zero, false);
                Assert.That(first.GroundPosition, Is.EqualTo(duplicate.GroundPosition));
                Assert.That(first.Action, Is.EqualTo(duplicate.Action));
                Assert.That(first.VisualHeight, Is.EqualTo(duplicate.VisualHeight));
            }
        }
    }

    [Test]
    public void AllGroundActionsStayOnTheirBaselineWhileExplicitHopsLeaveIt()
    {
        using (var f = new Fixture())
        {
            f.Habitat.RestoreOwnership(new[] { "ITEM0", "ITEM1", "ITEM2" });
            var observed = new HashSet<EnhancementFairyAction>();
            bool airborne = false;
            for (int frame = 0; frame < 1800; frame++)
            {
                f.Habitat.AdvancePreview(.1f);
                for (int i = 0; i < f.Habitat.ActiveCount; i++)
                {
                    var brain = f.Habitat.GetActiveBrain(i);
                    var body = f.Host.transform.Find("Fairy " + brain.ItemId + "/Item sprite").GetComponent<SpriteRenderer>();
                    float bottom = MeshBottom(body);
                    float baseline = body.transform.parent.position.y;
                    observed.Add(brain.Action);
                    Assert.That(brain.GroundPosition.y, Is.EqualTo(7.85f).Within(.0001f));
                    Assert.That(bottom - baseline, Is.EqualTo(brain.VisualHeight).Within(.0001f), "Actual transformed mesh contact, including flip and tilt");
                    if (brain.Action != EnhancementFairyAction.Hop) Assert.That(brain.VisualHeight, Is.Zero);
                    else if (bottom > baseline + .1f) airborne = true;
                }
            }
            CollectionAssert.AreEquivalent(Enum.GetValues(typeof(EnhancementFairyAction)), observed);
            Assert.That(airborne, Is.True, "Explicit jump animation must remain");
        }
    }

    [Test]
    public void ConfirmedBirthUsesPuffAndForcedHopThenResumesTheSameBrain()
    {
        using (var f = new Fixture())
        {
            f.Settings.HopProbability = 0f;
            f.Habitat.ConfirmAcquisition("birth", f.Items[0]);
            var brain = f.Habitat.GetActiveBrain(0);
            var position = brain.GroundPosition;
            var body = f.Host.transform.Find("Fairy ITEM0/Item sprite").GetComponent<SpriteRenderer>();
            Assert.That(f.Settings.BirthArea.Contains(f.Habitat.GetBirthPosition(brain.ItemId)), Is.True,
                "The birth is distributed inside the authored wall area");
            Advance(f, f.Settings.TrailSeconds + f.Settings.GatherSeconds + .2f);
            Assert.That(MeshBottom(body) - body.transform.parent.position.y, Is.GreaterThan(.25f));
            Assert.That(brain.ElapsedSeconds, Is.Zero, "Birth does not consume the ordinary behavior loop");
            Assert.That(brain.GroundPosition, Is.EqualTo(position));
            Assert.That(f.Host.transform.Find("Fairy ITEM0/Arrival puff").GetComponent<SpriteRenderer>().enabled, Is.True);
            Advance(f, f.Settings.ArrivalSeconds + f.Settings.BirthSettleSeconds + .1f);
            Assert.That(f.Habitat.GetActiveBrain(0), Is.SameAs(brain));
            Assert.That(brain.ElapsedSeconds, Is.GreaterThan(0f));
            Assert.That(MeshBottom(body), Is.EqualTo(body.transform.parent.position.y).Within(.0001f));
            Assert.That(f.Host.transform.Find("Fairy ITEM0/Arrival puff").GetComponent<SpriteRenderer>().enabled, Is.False);
        }
    }

    [Test]
    public void FloorMinYIsReusedForUnchangedPoseButPositionAndLiftStillUpdate()
    {
        using (var f = new Fixture())
        {
            f.Habitat.RestoreOwnership(new[] { "ITEM0" });
            object view = FairyView(f, "ITEM0");
            var brain = f.Habitat.GetActiveBrain(0);
            var body = f.Host.transform.Find("Fairy ITEM0/Item sprite").GetComponent<SpriteRenderer>();
            RenderView(f, view);
            int count = f.Habitat.FloorMinYRecalculationCount;
            for (int i = 0; i < 5; i++) RenderView(f, view);
            Assert.That(f.Habitat.FloorMinYRecalculationCount, Is.EqualTo(count), "Identical pose must not rescan vertices");

            var ground = brain.GroundPosition + new Vector2(1.25f, 0f);
            Set(brain, "<GroundPosition>k__BackingField", ground);
            EnhancementFairyStage1Host.Set(view, "HouseLift", .3f);
            RenderView(f, view);
            Assert.That(f.Habitat.FloorMinYRecalculationCount, Is.EqualTo(count), "Position and lift do not transform the mesh");
            Assert.That((Vector2)body.transform.parent.localPosition, Is.EqualTo(ground));
            AssertFloorContact(body, brain.VisualHeight + .3f);
        }
    }

    [Test]
    public void FloorMinYRecomputesForFlipRotationScaleSquashAndTouchPress()
    {
        var texture = new Texture2D(4, 4);
        var offset = Sprite.Create(texture, new Rect(0f, 0f, 4f, 4f), new Vector2(.1f, .5f));
        try
        {
            using (var f = new Fixture())
            {
                Set(f.Items[0], "_sprite", offset);
                f.Habitat.RestoreOwnership(new[] { "ITEM0" });
                object view = FairyView(f, "ITEM0");
                var brain = f.Habitat.GetActiveBrain(0);
                var body = f.Host.transform.Find("Fairy ITEM0/Item sprite").GetComponent<SpriteRenderer>();
                Set(brain, "<Tilt>k__BackingField", 12f);
                var changes = new Action[]
                {
                    () => Set(brain, "<FacingLeft>k__BackingField", !brain.FacingLeft),
                    () => Set(brain, "<Tilt>k__BackingField", -9f),
                    () => EnhancementFairyStage1Host.Set(view, "Scale", (float)EnhancementFairyStage1Host.Get(view, "Scale") * 1.3f),
                    () => EnhancementFairyStage1Host.Set(view, "HouseScale", .7f),
                    () => Set(brain, "<Squash>k__BackingField", .08f),
                    () => { Set(f.Habitat, "_touchView", view); Set(f.Habitat, "_touchElapsed", f.Settings.SafeTouchPressSeconds); },
                };
                RenderView(f, view);
                foreach (var change in changes)
                {
                    int count = f.Habitat.FloorMinYRecalculationCount;
                    change();
                    RenderView(f, view);
                    Assert.That(f.Habitat.FloorMinYRecalculationCount, Is.EqualTo(count + 1));
                    AssertFloorContact(body, brain.VisualHeight);
                }
                Set(f.Habitat, "_touchView", null);
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(offset);
            UnityEngine.Object.DestroyImmediate(texture);
        }
    }

    [Test]
    public void PooledViewReusedForAnotherFairyDoesNotKeepTheOldFloorMinY()
    {
        var texture = new Texture2D(4, 4);
        var offset = Sprite.Create(texture, new Rect(0f, 0f, 4f, 4f), new Vector2(.1f, .5f));
        try
        {
            using (var f = new Fixture())
            {
                Set(f.Items[1], "_sprite", offset);
                f.Habitat.RestoreOwnership(new[] { "ITEM0" });
                object view = FairyView(f, "ITEM0");
                RenderView(f, view);
                f.Habitat.RestoreOwnership(Array.Empty<string>());
                Assert.That((bool)EnhancementFairyStage1Host.Get(view, "FloorMinYValid"), Is.False);
                Assert.That(EnhancementFairyStage1Host.Get(view, "FloorMinYVertices"), Is.Null);
                int count = f.Habitat.FloorMinYRecalculationCount;
                f.Habitat.RestoreOwnership(new[] { "ITEM1" });
                Assert.That(FairyView(f, "ITEM1"), Is.SameAs(view));
                Assert.That(f.Habitat.FloorMinYRecalculationCount, Is.GreaterThan(count), "A new sprite must rescan its own vertices");
                var brain = f.Habitat.GetActiveBrain(0);
                Set(brain, "<FacingLeft>k__BackingField", true);
                Set(brain, "<Tilt>k__BackingField", 15f);
                RenderView(f, view);
                var body = f.Host.transform.Find("Fairy ITEM1/Item sprite").GetComponent<SpriteRenderer>();
                Assert.That(body.sprite, Is.SameAs(offset));
                AssertFloorContact(body, brain.VisualHeight);
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(offset);
            UnityEngine.Object.DestroyImmediate(texture);
        }
    }

    [Test]
    public void OneActiveBirthDoesNotReconcileEachFrameAndPausedBirthResumes()
    {
        using (var f = new Fixture())
        {
            Assert.That(f.Habitat.ConfirmAcquisition("single", f.Items[0]), Is.True);
            Assert.That(f.Habitat.ActiveBirthCount, Is.EqualTo(1));
            int calls = f.Habitat.ReconcileCount;
            for (int i = 0; i < 10; i++) f.Habitat.AdvancePreview(.02f);
            Assert.That(f.Habitat.ReconcileCount, Is.EqualTo(calls));
            float elapsed = f.Habitat.BirthElapsed;
            f.Habitat.SetFloorVisible(true, false);
            f.Habitat.SetFloorVisible(true, true);
            Assert.That(f.Habitat.ActiveBirthCount, Is.EqualTo(1));
            Assert.That(f.Habitat.BirthElapsed, Is.EqualTo(elapsed));
            Advance(f, BirthSeconds(f) + .1f);
            Assert.That(f.Arrivals.PendingCount, Is.Zero);
            Assert.That(f.Habitat.ArrivalPresentationCount, Is.EqualTo(1));
        }
    }

    [Test]
    public void ThirtyVisibilityCyclesKeepViewsBoundedAndSuspendHiddenSimulation()
    {
        using (var f = new Fixture())
        {
            f.Settings.RotationSeconds = 1000f;
            f.Habitat.RestoreOwnership(new[] { "ITEM0", "ITEM1", "ITEM2", "ITEM3", "ITEM4" });
            var brain = f.Habitat.GetActiveBrain(0);
            int creates = f.Habitat.ViewCreateCount;
            for (int i = 0; i < 30; i++)
            {
                f.Habitat.SetFloorVisible(true, false);
                float elapsed = brain.ElapsedSeconds;
                f.Habitat.AdvancePreview(.1f);
                Assert.That(brain.ElapsedSeconds, Is.EqualTo(elapsed));
                f.Habitat.SetFloorVisible(true, true);
                f.Habitat.AdvancePreview(.1f);
                Assert.That(f.Habitat.GetActiveBrain(0), Is.SameAs(brain));
                Assert.That(f.Habitat.PooledObjectCount, Is.EqualTo(5));
            }
            Assert.That(f.Habitat.ViewCreateCount, Is.EqualTo(creates));
        }
    }

    [Test]
    public void FiveActiveBirthsRetainTheNextWaitingArrival()
    {
        using (var f = new Fixture())
        {
            var sixth = UnityEngine.Object.Instantiate(f.Items[0]);
            Set(sixth, "_id", "ITEM5");
            f.Items.Insert(5, sixth);
            f.Settings.GroundArea = new Rect(-40f, 0f, 80f, 0f);
            f.Settings.BirthArea = new Rect(-35f, 1f, 70f, 6f);
            f.Settings.BirthStartDelay = new Vector2(.02f, .02f);
            f.Habitat.ConfigureOffline(f.Items, Array.Empty<string>(), f.Settings, f.Arrivals);
            for (int i = 0; i < 6; i++)
            {
                Assert.That(f.Habitat.ConfirmAcquisition("birth-" + i, f.Items[i]), Is.True);
                f.Habitat.AdvancePreview(.04f);
            }
            Assert.That(f.Habitat.ActiveBirthCount, Is.EqualTo(5));
            Assert.That(f.Arrivals.PendingCount, Is.EqualTo(6));
            int calls = f.Habitat.ReconcileCount;
            for (int i = 0; i < 10; i++) f.Habitat.AdvancePreview(.02f);
            Assert.That(f.Habitat.ReconcileCount, Is.EqualTo(calls));
            Advance(f, BirthSeconds(f) * 2f + 1f);
            Assert.That(f.Arrivals.PendingCount, Is.Zero);
            Assert.That(f.Habitat.ArrivalPresentationCount, Is.EqualTo(6));
        }
    }

    [Test]
    public void PhysicsGeometryReusesUnchangedInputsAndTracksLiveSettings()
    {
        using (var f = new Fixture())
        {
            f.Habitat.RestoreOwnership(new[] { "ITEM0" });
            object view = FairyView(f, "ITEM0");
            int initial = f.Habitat.PhysicsGeometryCalculationCount;
            for (int i = 0; i < 10; i++) EnhancementFairyStage1Host.Invoke(f.Habitat, "SyncPhysicsBody", view);
            Assert.That(f.Habitat.PhysicsGeometryCalculationCount, Is.EqualTo(initial));
            f.Settings.Physics.CollisionRadiusScale = .5f;
            EnhancementFairyStage1Host.Invoke(f.Habitat, "SyncPhysicsBody", view);
            Assert.That(f.Habitat.PhysicsGeometryCalculationCount, Is.EqualTo(initial + 1));
            f.Settings.Physics.AngularReactionLimit = 20f;
            EnhancementFairyStage1Host.Invoke(f.Habitat, "SyncPhysicsBody", view);
            Assert.That(f.Habitat.PhysicsGeometryCalculationCount, Is.EqualTo(initial + 2));
        }
    }

    [Test]
    public void PooledAssetMeshIsReusedOnlyForTheSameSpriteAndSession()
    {
        using (var f = new Fixture())
        {
            var first = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(
                "Assets/Resources/ItemData/GachaItemData/Sprites/UpgradeSprites/UPGRADE01.png");
            var second = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(
                "Assets/Resources/ItemData/GachaItemData/Sprites/UpgradeSprites/UPGRADE02.png");
            Assert.That(first, Is.Not.Null);
            Assert.That(second, Is.Not.Null);
            Set(f.Items[0], "_sprite", first);
            Set(f.Items[1], "_sprite", second);
            f.Habitat.RestoreOwnership(new[] { "ITEM0" });
            object view = FairyView(f, "ITEM0");
            object vertices = EnhancementFairyStage1Host.Get(view, "SpriteVertices");
            int reads = f.Habitat.SpriteMeshReadCount, reuses = f.Habitat.SpriteMeshReuseCount;
            f.Habitat.RestoreOwnership(Array.Empty<string>());
            f.Habitat.RestoreOwnership(new[] { "ITEM0" });
            Assert.That(FairyView(f, "ITEM0"), Is.SameAs(view));
            Assert.That(EnhancementFairyStage1Host.Get(view, "SpriteVertices"), Is.SameAs(vertices));
            Assert.That(f.Habitat.SpriteMeshReadCount, Is.EqualTo(reads));
            Assert.That(f.Habitat.SpriteMeshReuseCount, Is.EqualTo(reuses + 1));
            f.Habitat.RestoreOwnership(Array.Empty<string>());
            EnhancementFairyStage1Host.Set(view, "CachedMeshDependencyHash", default(Hash128));
            f.Habitat.RestoreOwnership(new[] { "ITEM0" });
            Assert.That(f.Habitat.SpriteMeshReadCount, Is.EqualTo(reads + 1));
            f.Habitat.RestoreOwnership(Array.Empty<string>());
            f.Habitat.RestoreOwnership(new[] { "ITEM1" });
            Assert.That(f.Habitat.SpriteMeshReadCount, Is.EqualTo(reads + 2));
            Assert.That(EnhancementFairyStage1Host.Get(view, "SpriteVertices"), Is.Not.SameAs(vertices));
            f.Habitat.ResetOfflineSession(Array.Empty<string>());
            f.Habitat.RestoreOwnership(new[] { "ITEM1" });
            Assert.That(f.Habitat.SpriteMeshReadCount, Is.EqualTo(reads + 3));
        }
    }

    [Test]
    public void FloorMinimumMatchesQuaternionReferenceAcrossFlipScaleAndAngles()
    {
        using (var f = new Fixture())
        {
            f.Habitat.RestoreOwnership(new[] { "ITEM0" });
            object view = FairyView(f, "ITEM0");
            var brain = f.Habitat.GetActiveBrain(0);
            var body = f.Host.transform.Find("Fairy ITEM0/Item sprite").GetComponent<SpriteRenderer>();
            foreach (bool flipped in new[] { false, true })
                foreach (float angle in new[] { -180f, -45f, -9f, 0f, 15f, 90f, 180f })
                    foreach (float scale in new[] { .35f, 1f, 2.3f })
                    {
                        Set(brain, "<FacingLeft>k__BackingField", flipped);
                        Set(brain, "<Tilt>k__BackingField", angle);
                        EnhancementFairyStage1Host.Set(view, "Scale", scale);
                        RenderView(f, view);
                        AssertFloorContact(body, brain.VisualHeight);
                    }
        }
    }

    [Test]
    public void TargetSearchSnapshotMatchesLiveValuesAndRefreshesBetweenSearches()
    {
        using (var f = new Fixture())
        {
            f.Habitat.RestoreOwnership(new[] { "ITEM0", "ITEM1" });
            var entrance = new GameObject("Detached entrance").transform;
            entrance.SetParent(f.Host.transform, false);
            f.Habitat.RegisterHouse(f, entrance, new EnhancementFairyHouseSettings());
            var approach = new GameObject("Approach").transform;
            var activity = new GameObject("Activity").transform;
            var exit = new GameObject("Exit").transform;
            approach.SetParent(f.Host.transform, false);
            activity.SetParent(f.Host.transform, false);
            exit.SetParent(f.Host.transform, false);
            approach.localPosition = Vector3.left;
            activity.localPosition = Vector3.zero;
            exit.localPosition = Vector3.right;
            var point = new FairyFurniturePoint { Approach = approach, Activity = activity, Exit = exit };
            var area = f.Host.AddComponent<ThirdFloorFairyPlayArea>();
            area.ConfigureOffline(f.Habitat, new[] { point });
            object view = FairyView(f, "ITEM0");
            Type viewType = view.GetType();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var clearance = typeof(EnhancementFairyHabitat).GetMethod("TargetClearance", flags, null,
                new[] { viewType, typeof(float), typeof(Vector2) }, null);
            var blocked = typeof(EnhancementFairyHabitat).GetMethod("BlocksFurniture", flags, null,
                new[] { typeof(float), typeof(Vector2) }, null);
            Assert.That(clearance, Is.Not.Null);
            Assert.That(blocked, Is.Not.Null);
            void ComparePass()
            {
                var candidates = new[] { new Vector2(-1f, 0f), new Vector2(0f, 0f),
                    new Vector2(1f, 0f), new Vector2(8f, 0f) };
                var expectedGaps = new float[candidates.Length];
                var expectedBlocks = new bool[candidates.Length];
                for (int i = 0; i < candidates.Length; i++)
                {
                    expectedGaps[i] = (float)clearance.Invoke(f.Habitat, new object[] { null, .5f, candidates[i] });
                    expectedBlocks[i] = (bool)blocked.Invoke(f.Habitat, new object[] { .5f, candidates[i] });
                }
                int conversions = f.Habitat.FurnitureCoordinateConversionCount;
                EnhancementFairyStage1Host.Invoke(f.Habitat, "BeginTargetSearch");
                try
                {
                    for (int i = 0; i < candidates.Length; i++)
                    {
                        Assert.That((float)clearance.Invoke(f.Habitat, new object[] { null, .5f, candidates[i] }),
                            Is.EqualTo(expectedGaps[i]));
                        Assert.That((bool)blocked.Invoke(f.Habitat, new object[] { .5f, candidates[i] }),
                            Is.EqualTo(expectedBlocks[i]));
                    }
                    Assert.That(f.Habitat.FurnitureCoordinateConversionCount - conversions,
                        Is.EqualTo(point.Enabled ? 3 : 0));
                }
                finally { EnhancementFairyStage1Host.Invoke(f.Habitat, "EndTargetSearch"); }
            }
            ComparePass();
            approach.localPosition += Vector3.right * 5f;
            f.Habitat.GetActiveBrain(1).PlaceForHouse(new Vector2(6f, 0f));
            ComparePass();
            point.Enabled = false;
            ComparePass();
        }
    }

    private static object FairyView(Fixture f, string id)
    {
        foreach (object view in (System.Collections.IList)EnhancementFairyStage1Host.Get(f.Habitat, "_views"))
            if (((EnhancementFairyBrain)EnhancementFairyStage1Host.Get(view, "Brain")).ItemId == id) return view;
        throw new InvalidOperationException(id);
    }

    private static void RenderView(Fixture f, object view) => EnhancementFairyStage1Host.Invoke(f.Habitat, "Render", view);

    // Reference: the original per-vertex scan over the rendered flip/scale/rotation.
    private static void AssertFloorContact(SpriteRenderer body, float lift)
    {
        var transform = body.transform;
        float expected = float.PositiveInfinity;
        foreach (var vertex in body.sprite.vertices)
        {
            var point = new Vector3((body.flipX ? -vertex.x : vertex.x) * transform.localScale.x,
                vertex.y * transform.localScale.y, 0f);
            expected = Mathf.Min(expected, (transform.localRotation * point).y);
        }
        Assert.That(transform.localPosition.y, Is.EqualTo(-expected + lift).Within(1e-5f));
        Assert.That(MeshBottom(body) - transform.parent.position.y, Is.EqualTo(lift).Within(1e-4f));
    }

    internal static float MeshBottom(SpriteRenderer body)
    {
        float result = float.PositiveInfinity;
        foreach (var vertex in body.sprite.vertices)
            result = Mathf.Min(result, body.transform.TransformPoint(new Vector3(body.flipX ? -vertex.x : vertex.x, vertex.y, 0f)).y);
        return result;
    }

    private static float BirthSeconds(Fixture f) => f.Settings.BirthDuration;

    private static void Advance(Fixture f, float seconds)
    {
        for (int i = 0; i < Mathf.CeilToInt(seconds * 20f); i++) f.Habitat.AdvancePreview(.05f);
    }

    private static void Set(object instance, string name, object value)
    {
        for (Type type = instance.GetType(); type != null; type = type.BaseType)
        {
            var field = type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (field == null) continue;
            field.SetValue(instance, value);
            return;
        }
        throw new MissingFieldException(name);
    }

    private sealed class Fixture : IDisposable
    {
        public GameObject Host;
        public EnhancementFairyHabitat Habitat;
        public readonly EnhancementFairySettings Settings;
        public readonly EnhancementFairyArrivalQueue Arrivals = new EnhancementFairyArrivalQueue();
        public readonly List<GachaItemData> Items = new List<GachaItemData>();
        public readonly GachaItemData Recipe;
        private readonly Texture2D _texture;
        private readonly Sprite _sprite;

        public Fixture()
        {
            Settings = ScriptableObject.CreateInstance<EnhancementFairySettings>();
            _texture = new Texture2D(4, 4);
            _sprite = Sprite.Create(_texture, new Rect(0f, 0f, 4f, 4f), Vector2.one * 0.5f);
            for (int i = 0; i < 5; i++) Items.Add(Item("ITEM" + i, UpgradeType.UPGRADE01));
            Recipe = Item("RECIPE", UpgradeType.None);
            Items.Add(Recipe);
            Host = new GameObject("Detached fairy test host");
            Habitat = Host.AddComponent<EnhancementFairyHabitat>();
            Habitat.ConfigureOffline(Items, Array.Empty<string>(), Settings, Arrivals);
        }

        private GachaItemData Item(string id, UpgradeType type)
        {
            var item = ScriptableObject.CreateInstance<GachaItemData>();
            Set(item, "_id", id);
            Set(item, "_upgradeType", type);
            Set(item, "_sprite", _sprite);
            return item;
        }

        public void Dispose()
        {
            UnityEngine.Object.DestroyImmediate(Host);
            foreach (var item in Items) UnityEngine.Object.DestroyImmediate(item);
            UnityEngine.Object.DestroyImmediate(Settings);
            UnityEngine.Object.DestroyImmediate(_sprite);
            UnityEngine.Object.DestroyImmediate(_texture);
        }
    }
}
#endif
