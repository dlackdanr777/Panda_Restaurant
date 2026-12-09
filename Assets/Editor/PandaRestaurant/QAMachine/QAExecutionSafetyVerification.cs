#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using Muks.BackEnd;
using UnityEditor;
using UnityEngine;

namespace PandaRestaurant.Editor.QAMachine
{
    /// <summary>Read-only guard probes; never fabricates an SDK login, account owner or dirty user scene.</summary>
    public static class QAExecutionSafetyVerification
    {
        public static List<string> RunSelfChecks()
        {
            var results = new List<string>();
            var witness = GachaCollectionPreviewSceneWitness.Capture();
            bool initialized = BackEnd.Backend.IsInitialized;
            bool loggedIn = BackEnd.Backend.IsLogin;
            bool saving = BackendManager.IsSaveEnabled;
            var owner = BackendManager.ExistingInstance;
            string gamerId = UserInfo.GamerId;
            var random = UnityEngine.Random.state;
            bool playing = EditorApplication.isPlaying;
            bool transitioning = EditorApplication.isPlayingOrWillChangePlaymode;
            bool first = QAExecutionSafety.CanRun(false, out string firstReason);
            bool second = QAExecutionSafety.CanRun(false, out string secondReason);
            results.Add((first ? "PASS" : "BLOCKED") + " | MODE_A_CURRENT_PREFLIGHT | "
                + (first ? "현재 Editor의 실제 사전 안전 점검 통과" : firstReason));
            Add(results, "REPEATED_GUARD_STABLE", first == second && firstReason == secondReason,
                "동일 호출에서 허용/차단 판정과 이유가 일치");
            bool modeB = QAExecutionSafety.CanRun(true, out string modeBReason);
            if (!playing && !transitioning)
                Add(results, "MODE_B_NO_PLAY_BLOCKED", !modeB && !string.IsNullOrEmpty(modeBReason),
                    "Play가 없는 실제 Editor에서 MODE B 차단");
            else
                results.Add("NOT RUN | MODE_B_NO_PLAY_BLOCKED | 사용자 Play 상태를 변경하지 않아 해당 조건 미검증");
            Add(results, "SDK_STATE_PRESERVED", initialized == BackEnd.Backend.IsInitialized && loggedIn == BackEnd.Backend.IsLogin,
                "SDK 초기화/로그인 플래그 불변");
            Add(results, "ACCOUNT_REFERENCE_PRESERVED", ReferenceEquals(owner, BackendManager.ExistingInstance)
                && gamerId == UserInfo.GamerId && saving == BackendManager.IsSaveEnabled,
                "기존 owner·계정 식별자·저장 허용 상태 불변 (식별자는 기록하지 않음)");
            Add(results, "UNITY_RANDOM_PRESERVED", random.Equals(UnityEngine.Random.state), "UnityEngine.Random.state 불변");
            Add(results, "PLAY_STATE_PRESERVED", playing == EditorApplication.isPlaying
                && transitioning == EditorApplication.isPlayingOrWillChangePlaymode, "Play 실행/전환 상태 불변");
            string[] differences = witness.Differences();
            Add(results, "SCENE_WORKSPACE_PRESERVED", differences.Length == 0,
                differences.Length == 0 ? "Scene·Prefab 편집 상태·Selection·Undo 불변"
                    : string.Join("; ", differences.Take(5).Select(QAExecutionSafety.DifferenceKeyOnly)));
            results.Add("NOT RUN | REAL_LOGGED_IN_SDK_BLOCK | 실제 로그인 상태를 만들지 않아 로그인=true 분기 동적 검증 미실행");
            results.Add("NOT RUN | USER_DIRTY_SCENE_BLOCK | 사용자 Scene을 dirty로 만들지 않아 해당 분기 동적 검증 미실행");
            return results;
        }

        private static void Add(List<string> results, string key, bool passed, string detail)
            => results.Add((passed ? "PASS" : "FAIL") + " | " + key + " | " + detail);
    }
}
#endif
