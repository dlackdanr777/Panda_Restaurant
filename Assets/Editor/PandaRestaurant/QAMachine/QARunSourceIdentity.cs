#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace PandaRestaurant.Editor.QAMachine
{
    /// <summary>Uses the completed safety snapshot; no account reads, extra scans or UI-time IO.</summary>
    internal static class QARunSourceIdentity
    {
        private static bool Included(string path) =>
            path.StartsWith("Assets/Editor/PandaRestaurant/QAMachine/", StringComparison.Ordinal)
            || path == "Assets/Resources/GachaEconomySettings.asset"
            || path == "Assets/Resources/CustomerPartySettings.asset"
            || path == "ProjectSettings/ProjectVersion.txt";

        internal static void Capture(QARunReport report, IReadOnlyDictionary<string, string> files)
        {
            var values = files.Where(pair => Included(pair.Key)).OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => pair.Key + "=" + pair.Value).ToList();
            report.SourceIdentity = new QASourceIdentity
            {
                Algorithm = "SHA-256", Files = values,
                Scope = "실행 준비 시 완료된 Workspace snapshot 중 QA 전용 코드/meta + GachaEconomySettings + CustomerPartySettings + Unity 버전 파일",
                Value = Digest(values),
                Limit = "전체 게임·자산 판본 식별이 아닙니다. 기존 SourceBaseline은 더 넓은 Assets/Packages/ProjectSettings 보존 해시입니다. Git·계정·인증정보는 수집하지 않습니다."
            };
        }

        internal static void Compare(QARunReport report, IReadOnlyDictionary<string, string> files)
        {
            if (report.SourceIdentity?.Value == null)
            {
                report.Notes.Add("관련 코드·설정 시작 해시 미수집: 실행 중 버전 일관성은 확인하지 못했습니다.");
                return;
            }
            var values = files.Where(pair => Included(pair.Key)).OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => pair.Key + "=" + pair.Value).ToList();
            bool same = report.SourceIdentity.Value == Digest(values);
            report.SourceIdentity.Limit += same ? " 종료 snapshot과 지정 범위 일치." : " 종료 snapshot과 지정 범위 불일치: 단일 판본 실행으로 해석할 수 없습니다.";
            if (!same) report.Notes.Add("관련 코드·설정 해시 변경 감지. 시작 해시를 유지하며 과거 기록에 현재 해시를 붙이지 않습니다.");
        }

        private static string Digest(IEnumerable<string> values)
        {
            using (var hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", values)))).Replace("-", "");
        }
    }
}
#endif
