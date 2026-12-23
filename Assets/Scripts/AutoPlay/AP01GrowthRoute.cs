#if PANDA_QA_PLAYER && !UNITY_EDITOR
using System;

namespace PandaRestaurant.Editor.QAMachine.AutoPlay
{
    // Only these observed Stage1 routes are supported. This chooses a target;
    // the production shop remains responsible for every condition and purchase.
    internal static class AP01GrowthRoute
    {
        internal static string Target(string goalId, bool goalOwned, bool goalScoreValid, Func<string, bool> owns)
        {
            if (string.IsNullOrEmpty(goalId) || owns == null) throw new ArgumentException("Growth route input missing.");
            if (goalId != "TABLE01_01" && goalId != "TABLE01_02" && goalId != "TABLE01_03" && goalId != "TABLE01_05")
                throw new ArgumentException("Unsupported Stage1 growth goal: " + goalId);
            // The preparation goal uses only real shop purchases and leaves comparison items unowned.
            if (goalId == "TABLE01_05")
            {
                foreach (string id in new[] { "WALLPAPER01", "TABLE01_01", "TABLE01_02", "TABLE01_03", "TABLE01_04", "TABLE01_05" })
                    if (!owns(id)) return id;
                return goalId;
            }
            if (goalOwned || goalScoreValid) return goalId;
            if (goalId == "TABLE01_02")
                return owns("TABLE01_01") ? goalId : "TABLE01_01";
            if (goalId == "TABLE01_03")
            {
                if (!owns("TABLE01_01")) return "TABLE01_01";
                if (!owns("TABLE01_02")) return "TABLE01_02";
                if (!owns("WALLPAPER01")) return "WALLPAPER01";
            }
            return goalId;
        }
    }
}
#endif
