#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;

namespace PandaRestaurant.Editor.QAMachine
{
    // Detached source calculation only. Never fills or modifies observed frames.
    public static class QAEconomySkipSourceExpectation
    {
        public static QAEconomySkipExpectation Build(QAEconomyObservationMemoryContract memory, QAEconomySourceStartContract source)
        {
            var completed = QAEconomySourceStartBuilder.Build(source);
            if (!completed.CanUse) throw new InvalidOperationException("Independent source start calculation failed.");
            var result = new QAEconomySkipExpectation { Id = "source-early-skip-05g-r1", SourceFingerprint = memory.SourceFingerprint,
                Evidence = source.Facts.SelectMany(x => x.Evidence).ToList() };
            foreach (string point in new[] { "BeforeSkip", "AfterRecipeGrant", "Completed", "PresentationClosed" })
            {
                var f = QAEconomyObservationMemory.Copy(memory.NewSaveState);
                f.ScenePath = "Assets/Scenes/Stage1.unity";
                f.Point = QAEconomySkipCollector.PointFor(point); f.CapturedUtc = null;
                f.Gold = source.InitialGold + source.TutorialGold;
                f.TotalAddMoney += source.TutorialGold; f.DailyAddMoney += source.TutorialGold; f.WeeklyAddMoney += source.TutorialGold;
                f.FirstTutorialStartRewardGranted = true; f.OperationCurrent = true;
                f.IsTutorialStart = point != "PresentationClosed";
                f.IsFirstTutorialClear = point == "Completed" || point == "PresentationClosed";
                f.Staff = completed.Staff.Select(x => new QAEconomySkipObservedStaff { Id = x.Id, Level = x.Level, Floor = x.Floor, Role = x.Role }).ToList();
                f.Recipes = point == "BeforeSkip" ? new List<QAEconomySkipObservedLevel>()
                    : completed.Recipes.Select(x => new QAEconomySkipObservedLevel { Id = x.Id, Level = x.Level }).ToList();
                result.Frames.Add(new QAEconomySkipExpectedFrame { Signal = point, Frame = f });
            }
            return result;
        }
    }
}
#endif
