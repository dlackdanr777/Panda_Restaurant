#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;

namespace PandaRestaurant.Editor.QAMachine
{
    public sealed class QAPlanExclusion
    {
        public string ScenarioId { get; internal set; }
        public string Reason { get; internal set; }
    }

    /// <summary>A detached draft snapshot. Filtering only affects visibility counts, never the plan.</summary>
    public sealed class QASelectionPlan
    {
        private QARunSettings snapshot;
        private readonly List<QAPlanExclusion> exclusions = new List<QAPlanExclusion>();
        public int SelectedCount { get; private set; }
        public int EligibleCount { get; private set; }
        public int HiddenSelectedCount { get; private set; }
        public long RequestedIterations { get; private set; }
        public IReadOnlyList<QAPlanExclusion> Excluded => exclusions.AsReadOnly();
        public bool CanStart => SelectedCount > 0 && exclusions.Count == 0 && RequestedIterations > 0;

        public static QASelectionPlan Analyze(QARunSettings settings, IEnumerable<QASelection> selected,
            IReadOnlyList<QAScenarioDefinition> catalog, ISet<string> visibleIds = null)
        {
            var plan = new QASelectionPlan { snapshot = CloneSettings(settings) };
            plan.snapshot.Selections.Clear();
            var definitions = new Dictionary<string, QAScenarioDefinition>(StringComparer.Ordinal);
            foreach (var definition in catalog ?? Array.Empty<QAScenarioDefinition>())
                if (definition != null && !string.IsNullOrEmpty(definition.Id)) definitions[definition.Id] = definition;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var source in selected ?? Enumerable.Empty<QASelection>())
            {
                if (source == null)
                {
                    plan.exclusions.Add(new QAPlanExclusion { ScenarioId = "정보 없음", Reason = "선택 기록이 비어 있습니다. 전체 선택 해제 후 다시 선택하세요." });
                    continue;
                }
                var item = new QASelection { ScenarioId = source.ScenarioId, Iterations = source.Iterations };
                plan.snapshot.Selections.Add(item);
                plan.SelectedCount++;
                if (visibleIds != null && !visibleIds.Contains(item.ScenarioId ?? "")) plan.HiddenSelectedCount++;
                plan.RequestedIterations += Math.Max(0, item.Iterations);
                definitions.TryGetValue(item.ScenarioId ?? "", out var definition);
                string reason = !seen.Add(item.ScenarioId ?? "") ? "같은 ID가 중복 선택되어 있습니다." :
                    definition == null ? "현재 카탈로그에 없는 ID입니다." : EligibilityReason(definition, plan.snapshot);
                if (reason == null && (item.Iterations < 1 || item.Iterations > Math.Max(1, definition.MaxIterations)))
                    reason = "반복 수가 허용 범위(1~" + Math.Max(1, definition.MaxIterations) + ") 밖입니다.";
                if (reason == null) plan.EligibleCount++;
                else plan.exclusions.Add(new QAPlanExclusion { ScenarioId = item.ScenarioId ?? "정보 없음", Reason = reason });
            }
            if (plan.RequestedIterations > 100000)
                plan.exclusions.Add(new QAPlanExclusion { ScenarioId = "전체 계획", Reason = "총 요청 반복 상한 100,000회를 초과합니다." });
            return plan;
        }

        public QARunSettings CreateSettings() => CloneSettings(snapshot);

        public static QARunSettings CloneSettings(QARunSettings source)
        {
            source = source ?? new QARunSettings();
            return new QARunSettings
            {
                Environment = source.Environment, Mode = source.Mode, BaseSeed = source.BaseSeed,
                MaxSeconds = source.MaxSeconds, StopOnIssue = source.StopOnIssue, MaxIssues = source.MaxIssues,
                MaxMemoryGrowthMB = source.MaxMemoryGrowthMB, MaxStepMilliseconds = source.MaxStepMilliseconds,
                ReplayIteration = source.ReplayIteration,
                Selections = (source.Selections ?? new List<QASelection>()).Select(item => item == null ? null :
                    new QASelection { ScenarioId = item.ScenarioId, Iterations = item.Iterations }).ToList()
            };
        }

        public static string EligibilityReason(QAScenarioDefinition definition, QARunSettings settings)
        {
            if (definition == null) return "현재 카탈로그에 없는 ID입니다.";
            if (!definition.IsSupported) return "미연결: " + (definition.SupportReason ?? "실행 어댑터가 없습니다.");
            if (settings == null) return "실행 조건 정보가 없습니다.";
            if (definition.Environment != settings.Environment) return "선택한 실행 환경과 다릅니다.";
            if ((definition.SupportedModes & settings.Mode) == 0 ||
                (settings.Mode != QAMode.Normal && settings.Mode != QAMode.Boundary && settings.Mode != QAMode.Random && settings.Mode != QAMode.Combined))
                return "선택한 검사 방식을 지원하지 않습니다.";
            return null;
        }

        /// <summary>Add only visible, statically eligible entries; keep hidden and imported selections intact.</summary>
        public static void SelectVisible(IList<QASelection> selections, IEnumerable<QAScenarioDefinition> visible, QARunSettings settings)
        {
            if (selections == null) throw new ArgumentNullException(nameof(selections));
            var ids = new HashSet<string>(selections.Where(item => item != null).Select(item => item.ScenarioId), StringComparer.Ordinal);
            foreach (var definition in visible ?? Enumerable.Empty<QAScenarioDefinition>())
                if (EligibilityReason(definition, settings) == null && ids.Add(definition.Id))
                    selections.Add(new QASelection { ScenarioId = definition.Id, Iterations = Math.Min(100, Math.Max(1, definition.MaxIterations)) });
        }
    }
}
#endif
