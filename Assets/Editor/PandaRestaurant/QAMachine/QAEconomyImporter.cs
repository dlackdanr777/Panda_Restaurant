#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PandaRestaurant.Editor.QAMachine
{
    // Reads text/bytes only. Never resolves, instantiates or reflects a production type.
    public static class QAEconomyImporter
    {
        public const string AuditRoot = "Logs/QAMachineDevelopment/Expansion/01_Audit/20261203-153554-4b2ba989";
        public const string HandoffPath = "Logs/QAMachineDevelopment/Expansion/03_Functional/03C_BusinessGrowth/20261207-174856-8b46515f/evidence/economy-05a-handoff.json";
        const string User = "Assets/Scripts/UserData/UserInfo.cs";
        const string Initial = "Assets/Scripts/Save/LoadUserData.cs";
        const string Tutorial = "Assets/Scripts/Server/FirstTutorialExecution.cs";
        const string Main = "Assets/Scripts/Scenes/MainScene.cs";
        const string Table = "Assets/Resources/FurnitureData/CSVData/TableData.csv";
        const string Furniture = "Assets/Scripts/Manager/FurnitureDataManager.cs";
        const string Items = "Assets/Resources/ItemData/GachaItemData/GachaItemList.csv";
        const string Settings = "Assets/Resources/GachaEconomySettings.asset";
        const string SettingsCode = "Assets/Scripts/Manager/GachaEconomySettings.cs";
        const string Service = "Assets/Scripts/Manager/GachaEconomyService.cs";
        const string ItemParser = "Assets/Scripts/Manager/ItemManager.cs";
        const string ItemType = "Assets/Scripts/Datas/Item/GachaItem/GachaItemData.cs";
        const string RankType = "Assets/Scripts/Eums/GachaItemRank.cs";
        const string StaffSave = "Assets/Scripts/Save/StaffAccountSaveConverter.cs";
        const string Money = "Assets/Scripts/Eums/MoneyType.cs";
        static readonly string[] Paths = { HandoffPath, AuditRoot + "/audit-report-ko.md", AuditRoot + "/economy-inventory.csv",
            AuditRoot + "/audit-index.json", User, Initial, Tutorial, Main, Table, Furniture, Items, Settings, SettingsCode,
            Service, ItemParser, ItemType, RankType, StaffSave, Money };
        sealed class Capture { public QAEconomySource Source; public string Text; }
        sealed class Row { public string[] Cells; public int Line; }

        public static QAEconomySource CaptureSource(string projectRoot, string relativePath, Action<string> afterRead = null)
            => CaptureFile(projectRoot, relativePath, afterRead).Source;
        static Capture CaptureFile(string projectRoot, string relativePath, Action<string> afterRead = null)
        {
            var source = new QAEconomySource { Path = relativePath, ReadUtc = DateTime.UtcNow.ToString("o"), Status = "Missing" };
            var result = new Capture { Source = source };
            try
            {
                var path = SourcePath(projectRoot, relativePath);
                var bytes = File.ReadAllBytes(path);
                source.Sha256 = QAEconomyStore.Hash(bytes);
                result.Text = Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF');
                afterRead?.Invoke(path);
                source.AfterSha256 = QAEconomyStore.Hash(File.ReadAllBytes(path));
                source.Status = source.Sha256 == source.AfterSha256 ? "Stable" : "Incomplete";
                if (source.Status == "Incomplete") source.Error = "Source bytes changed between the two bounded reads.";
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
            {
                source.Status = source.Sha256 == null ? "Missing" : "Incomplete";
                source.Error = ex.GetType().Name + ": " + ex.Message;
            }
            return result;
        }
        static string SourcePath(string root, string relative)
        {
            if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative) || relative.IndexOf(':') >= 0)
                throw new ArgumentException("A project-relative source path is required.");
            string normalized = relative.Replace('\\', '/');
            if (!(normalized.StartsWith("Assets/Scripts/", StringComparison.Ordinal) || normalized.StartsWith("Assets/Resources/", StringComparison.Ordinal)
                || normalized.StartsWith("Logs/QAMachineDevelopment/Expansion/", StringComparison.Ordinal)))
                throw new ArgumentException("Source is outside the declared static data/code/QA evidence scope.");
            string full = QAEconomyStore.RequireChild(Path.Combine(root, relative), root);
            QAEconomyStore.RejectReparse(full, Path.GetFullPath(root));
            return full;
        }
        public static List<QAEconomySource> CheckCurrent(string projectRoot, QAEconomySnapshot snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            return (snapshot.Sources ?? new List<QAEconomySource>()).Select(old =>
            {
                var current = CaptureSource(projectRoot, old.Path); current.PriorSha256 = old.Sha256;
                if (current.Status == "Stable" && !string.Equals(current.Sha256, old.Sha256, StringComparison.Ordinal)) current.Status = "Changed";
                return current;
            }).ToList();
        }
        public static QAEconomySnapshot Import(string projectRoot)
        {
            var captured = Paths.ToDictionary(p => p, p => CaptureFile(projectRoot, p), StringComparer.Ordinal);
            var snapshot = new QAEconomySnapshot
            {
                SnapshotId = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N"),
                CreatedUtc = DateTime.UtcNow.ToString("o"), Scope = "STATIC_ECONOMY_INPUT_ONLY; not runtime values, approval or economic calculation",
                Sources = captured.Values.Select(c => c.Source).ToList()
            };
            var context = new ImportContext(snapshot, captured);
            context.ReadHandoff();
            context.Currencies(); context.Starts(); context.Prices();
            // A final pass also detects changes occurring while other sources were being read/parsed.
            foreach (var source in snapshot.Sources)
            {
                try
                {
                    source.AfterSha256 = QAEconomyStore.Hash(File.ReadAllBytes(SourcePath(projectRoot, source.Path)));
                    if (source.Sha256 != source.AfterSha256) { source.Status = "Incomplete"; source.Error = "Changed during the import window."; }
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
                { source.Status = "Incomplete"; source.Error = ex.GetType().Name + ": " + ex.Message; }
            }
            snapshot.ImportStatus = snapshot.Sources.Any(s => s.Error != null || s.Sha256 == null || s.Sha256 != s.AfterSha256) ? "Incomplete" : "CompleteStaticRead";
            foreach (var input in snapshot.Inputs.Where(i => i.Value.State == "Known"))
                if (input.Provenance.Any(p => snapshot.Sources.Any(s => s.Path == p.SourcePath && (s.Status == "Incomplete" || s.Sha256 == null))))
                {
                    input.Value.Candidates.Add(new QAEconomyCandidate { Value = new QAEconomyValue { State = "Known", Number = input.Value.Number,
                        Text = input.Value.Text, Raw = input.Value.Raw, DecimalPlaces = input.Value.DecimalPlaces }, Provenance = input.Provenance.ToList() });
                    input.Value.State = "Unresolved"; input.Value.Number = null; input.Value.Text = "Source stability was not established; candidate retained.";
                }
            snapshot.SourceFingerprint = QAEconomyStore.Hash(Encoding.UTF8.GetBytes(string.Join("\n", snapshot.Sources.OrderBy(s => s.Path, StringComparer.Ordinal)
                .Select(s => s.Path + "=" + (s.Sha256 ?? "MISSING") + ";after=" + (s.AfterSha256 ?? "MISSING") + ";" + s.Status))));
            snapshot.Notes.Add("19 handoff topics are references with unresolved model inputs; the 1,637-row audit was not rebuilt.");
            snapshot.Notes.Add("Gold/coin mapping is conditional on the current TableDataParse text. All amounts are static declarations, not observed runtime balances.");
            snapshot.Notes.Add("No whole-project atomic snapshot, release approval, live account or elapsed-time income inference. No economic engine is connected.");
            snapshot.ContentHash = QAEconomyStore.ComputeContentHash(snapshot);
            return snapshot;
        }

        sealed class ImportContext
        {
            readonly QAEconomySnapshot snapshot;
            readonly Dictionary<string, Capture> captures;
            public ImportContext(QAEconomySnapshot snapshot, Dictionary<string, Capture> captures) { this.snapshot = snapshot; this.captures = captures; }
            string Text(string path) => captures[path].Text ?? "";
            QAEconomyProvenance At(string path, string location, int? line = null, string record = null, string kind = "CurrentCode")
                => new QAEconomyProvenance { SourcePath = path, SourceSha256 = captures[path].Source.Sha256,
                    Location = location, Member = kind == "CurrentCode" ? location : null, RecordId = record,
                    Line = line, EvidenceKind = kind, ExtractedUtc = snapshot.CreatedUtc };
            QAEconomyInput Add(string id, string name, string category, QAEconomyValue value, string unit, string condition,
                string currency = null, params QAEconomyProvenance[] sources)
            {
                var input = new QAEconomyInput { Id = id, Name = name, Category = category, Value = value, Unit = unit,
                    CurrencyId = currency, Condition = condition, Required = true, Approval = "Pending",
                    ApprovalEvidence = "현행 원천은 출시 승인 근거가 아님", Provenance = sources.Where(s => s != null).ToList() };
                snapshot.Inputs.Add(input); return input;
            }
            QAEconomyValue Literal(string path, string pattern, string member, out QAEconomyProvenance provenance)
            {
                var text = Text(path); var matches = Regex.Matches(text, pattern, RegexOptions.CultureInvariant);
                provenance = At(path, member, matches.Count > 0 ? (int?)LineAt(text, matches[0].Index) : null);
                if (matches.Count == 0) return QAEconomyValue.Unknown("Expected static literal was not found: " + member, "Missing");
                if (matches.Count > 1)
                {
                    return new QAEconomyValue { State = "Conflict", Text = "Multiple matching source declarations; not resolved by priority.",
                        Candidates = matches.Cast<Match>().Select(m => new QAEconomyCandidate { Value = Number(m.Groups["v"].Value),
                            Provenance = new List<QAEconomyProvenance> { At(path, member, LineAt(text, m.Index)) } }).ToList() };
                }
                return Number(matches[0].Groups["v"].Value);
            }
            public void ReadHandoff()
            {
                try
                {
                    var root = JObject.Parse(Text(HandoffPath));
                    foreach (var source in snapshot.Sources)
                    {
                        var prior = (root["source_references"] as JArray)?.FirstOrDefault(x => (string)x["path"] == source.Path);
                        source.PriorSha256 = (string)prior?["sha256"];
                        if (source.PriorSha256 != null && source.Sha256 != source.PriorSha256)
                            snapshot.Notes.Add("Changed since 03C: " + source.Path + " prior=" + source.PriorSha256 + " current=" + (source.Sha256 ?? "MISSING"));
                    }
                    var rows = root["rows"] as JArray;
                    if (rows == null || rows.Count != 19) snapshot.Notes.Add("03C handoff topic count differs from the accepted 19; no invented replacement topics.");
                    foreach (var row in rows ?? new JArray())
                    {
                        var id = (string)row["id"];
                        var input = Add("handoff." + id, (string)row["topic"], "RuleReference",
                            QAEconomyValue.Unknown((string)row["gaps_or_conflicts"]), (string)row["unit"],
                            (string)row["application_condition"], null, At(HandoffPath, "$.rows[id=" + id + "]", null, id, "PriorAudit"));
                        input.Value.Raw = row.ToString(Formatting.None); // Preserves candidates, source refs, phase1 IDs and remaining questions.
                    }
                }
                catch (JsonException ex) { snapshot.Notes.Add("Handoff JSON unreadable: " + ex.Message); }
            }
            public void Currencies()
            {
                Currency("Gold", "MoneyType.Gold / UserInfo.Money", "Gold (코인)", "Gold", User, @"private\s+static\s+long\s+_money\s*;", "Int64");
                Currency("Dia", "MoneyType.Dia / UserInfo.Dia", "다이아", "diamond", User, @"private\s+static\s+int\s+_dia\s*;", "Int32");
                Currency("PandaTokens", "StaffAccountSaveData.PandaTokens", "판다 토큰", "token", StaffSave, @"public\s+long\s+PandaTokens\s*\{", "Int64");
                snapshot.Currencies.Add(new QAEconomyCurrency { Id = "Cash", OriginalId = "scenario.cash-currency", DisplayName = "미선택 실통화",
                    Unit = "cash", StorageType = "Unresolved", Precision = null, MinimumUnit = QAEconomyValue.Unknown("플랫폼·지역·현금 통화 미선택", "Missing"),
                    ApprovalEvidence = "행동 정책용 자리; 현금 가격·환율 미수집" });
            }
            void Currency(string id, string original, string name, string unit, string path, string pattern, string storage)
            {
                var match = Regex.Match(Text(path), pattern);
                snapshot.Currencies.Add(new QAEconomyCurrency { Id = id, OriginalId = original, DisplayName = name, Unit = unit,
                    StorageType = match.Success ? storage : "Unresolved", Precision = match.Success ? (int?)0 : null,
                    MinimumUnit = match.Success ? QAEconomyValue.Known(1, "integer storage quantum") : QAEconomyValue.Unknown("Integer storage declaration missing", "Missing"),
                    ApprovalEvidence = "정수 저장형으로부터의 최소 표현 단위; 출시 가격 정책 승인 아님",
                    Provenance = new List<QAEconomyProvenance> { At(path, original + "/integer type", match.Success ? (int?)LineAt(Text(path), match.Index) : null, null, "CodeTypeContract") } });
            }
            public void Starts()
            {
                var initial = Text(Initial);
                var start = initial.IndexOf("public static Param CreateInitialGameData", StringComparison.Ordinal);
                var end = start < 0 ? -1 : initial.IndexOf("public LoadUserData", start, StringComparison.Ordinal);
                string body = start >= 0 && end > start ? initial.Substring(start, end - start) : "";
                var groups = Regex.Matches(body, @"foreach\s*\(string field in new\[\]\s*\{(?<names>[\s\S]*?)\}\)\s*param\.Add\(field,\s*(?<v>-?\d+)L?\);");
                foreach (var pair in new[] { new[] { "Money", "Gold", "Gold" }, new[] { "Dia", "Dia", "diamond" } })
                {
                    var candidates = groups.Cast<Match>().Where(m => Regex.IsMatch(m.Groups["names"].Value, "\"" + pair[0] + "\"")).ToList();
                    var value = candidates.Count == 1 ? Number(candidates[0].Groups["v"].Value) : QAEconomyValue.Unknown("Initial literal block missing/ambiguous", candidates.Count > 1 ? "Conflict" : "Missing");
                    Add("start.new." + pair[1], "신규 저장 " + pair[1], "StartBalance", value, pair[2], "CreateInitialGameData 신규 생성만; 튜토리얼·로드 후 잔액 아님", pair[1],
                        At(Initial, "CreateInitialGameData/" + pair[0], candidates.Count == 1 ? (int?)LineAt(initial, start + candidates[0].Index) : null));
                }
                Add("start.new.PandaTokens", "신규 토큰 잔액", "StartBalance", QAEconomyValue.Unknown("통합 신규 계정의 직원 이관·토큰 초기화 적용 순서 미평가"), "token", "새 계정 전체 snapshot 필요", "PandaTokens", At(StaffSave, "StaffAccountSaveData.PandaTokens"));
                Add("start.new.ownership", "신규 전체 보유 목록", "StartOwnership", QAEconomyValue.Unknown("GameData 빈 목록과 Stage/직원 초기화 결합 상태 미평가"), "item", "신규 저장과 전체 런타임 계정 상태 구분", null, At(Initial, "CreateInitialGameData/list defaults"));
                QAEconomyProvenance p;
                var reward = Literal(Tutorial, @"Gold\s*=\s*!completion\s*&&\s*Before\.RewardGranted\s*==\s*false\s*\?\s*(?<v>\d+)L\s*:\s*0L\s*;", "FirstTutorialExecution.Gold conditional grant", out p);
                var grant = Add("event.tutorial.Gold", "튜토리얼 조건부 Gold 지급", "IncomeEvent", reward, "Gold", "!completion && Before.RewardGranted == false; 준비/저장확정과 완료잔액 구분", "Gold", p);
                grant.Recurrence = "Once"; grant.EventScope = "account/tutorial/start-reward"; grant.CommitPoint = "FirstTutorialExecution core save confirmation; callback not invoked";
                var staff = Regex.Match(Text(Tutorial), @"StaffAdded\s*=\s*!completion\s*&&\s*!Source\.Staff\.Any\(s\s*=>\s*s\.Id\s*==\s*\""(?<id>[^\""\r\n]+)\""\);");
                var staffGrant = Add("event.tutorial.Staff", "튜토리얼 조건부 직원 지급", "IncomeEvent", staff.Success
                    ? new QAEconomyValue { State = "Known", Text = staff.Groups["id"].Value, Raw = staff.Value } : QAEconomyValue.Unknown("Conditional StaffAdded literal missing", "Missing"),
                    "staff-id", "!completion 및 직원 미보유; 배치/저장 완료 별도", null,
                    At(Tutorial, "FirstTutorialExecution.StaffAdded", staff.Success ? (int?)LineAt(Text(Tutorial), staff.Index) : null));
                staffGrant.Recurrence = "Once"; staffGrant.EventScope = "account/tutorial/staff"; staffGrant.CommitPoint = "공용 직원 저장 + Stage 배치 확정 필요";
                Add("start.tutorial.Gold", "튜토리얼 완료 Gold", "StartBalance", QAEconomyValue.Unknown("중간 소비·추가 지급·해금 및 완료 receipt 미확정; 지급액을 잔액으로 대입하지 않음"), "Gold", "완료 상태/사건 원장 필요", "Gold", p);
                var debugPattern = @"if\s*\(!EditorAccountSafety\.DebugActionsBlocked\)\s*\{\s*UserInfo\.AddDia\((?<dia>\d+)\);\s*UserInfo\.AddMoney\((?<gold>\d+)\);";
                var debug = Regex.Match(Text(Main), debugPattern);
                foreach (var currency in new[] { "Gold", "Dia" })
                {
                    var input = Add("event.debug." + currency, "Editor 디버그 " + currency + " 증분", "IncomeEvent", debug.Success
                        ? Number(debug.Groups[currency == "Gold" ? "gold" : "dia"].Value) : QAEconomyValue.Unknown("Editor grant block missing", "Missing"),
                        currency == "Gold" ? "Gold" : "diamond", "#if UNITY_EDITOR && !DebugActionsBlocked; 시작마다 추가, 출시 분석 제외", currency,
                        At(Main, "Start/Editor debug grants", debug.Success ? (int?)LineAt(Text(Main), debug.Index) : null));
                    input.IsDebug = true; input.Recurrence = "Repeatable"; input.EventScope = "editor/start-instance"; input.CommitPoint = "Editor-only Add* call; not executed";
                }
                snapshot.Starts.Add(new QAEconomyStart { Id = "new-save", Kind = "NewSave", Name = "신규 저장 직후", Status = "PartialStatic", Condition = "전체 계정/Stage 상태와 출시 승인 미확정",
                    BalanceInputIds = new List<string> { "start.new.Gold", "start.new.Dia", "start.new.PandaTokens" }, OwnedInputIds = new List<string> { "start.new.ownership" } });
                snapshot.Starts.Add(new QAEconomyStart { Id = "tutorial-events", Kind = "TutorialEvents", Name = "튜토리얼 구성 사건", Status = "UnresolvedFinalState", Condition = "지급 사건은 완료 잔액에 아직 포함되지 않음",
                    BalanceInputIds = new List<string> { "start.tutorial.Gold" }, PendingEventIds = new List<string> { "event.tutorial.Gold", "event.tutorial.Staff" } });
                snapshot.Starts.Add(new QAEconomyStart { Id = "editor-debug", Kind = "EditorDebug", Name = "Editor 디버그 전용", Status = "ExcludedFromRelease", IsDebug = true,
                    Condition = "디버그 지급은 증분이며 전체 시작 잔액 미확정", PendingEventIds = new List<string> { "event.debug.Gold", "event.debug.Dia" } });
            }
            public void Prices()
            {
                var gold = CsvValue(Table, "TABLE01_01", "가격", out var tableSource, out var tableRow);
                bool mapping = Text(Furniture).Contains("row[7].Trim() == \"코인\" ? MoneyType.Gold") && Text(Money).Contains("Gold");
                bool goldCurrency = tableRow != null && tableRow.Cells.Length > 8 && (tableRow.Cells[7].Trim() == "코인" || tableRow.Cells[7].Trim() == "게임 머니") && mapping;
                if (!goldCurrency) gold = QAEconomyValue.Unknown("CSV purchase currency or code-to-Gold mapping not established");
                Add("price.TABLE01_01", "TABLE01_01 가구 구매 가격", "Price", gold, "Gold", "등록 객체·미보유·평점·잔액 조건; 소유와 설치/서버저장 별도", "Gold", tableSource, At(Furniture, "TableDataParse/moneyType row[7], price row[8]"));
                var rating = CsvValue(Table, "TABLE01_01", "평점 증가", out var ratingSource, out _);
                Add("growth.TABLE01_01.rating", "TABLE01_01 보유 평점 원천", "GrowthRule", rating, "point", "보유 가구 합 재계산 규칙 참조; 반복 callback의 누적 덧셈으로 해석 금지", null, ratingSource);
                var threshold = CsvValue(Table, "TABLE01_01", "해제 최소 평점", out var thresholdSource, out _);
                Add("unlock.TABLE01_01.rating", "TABLE01_01 구매 평점 문턱", "UnlockRule", threshold, "point", "CSV 표시 최소 평점; 실제 구매 경로 미실행", null, thresholdSource);
                var stars = CsvValue(Items, "GOTCHA01", "희귀도(별)", out var rankSource, out _);
                QAEconomyProvenance settingsSource;
                var price = Literal(Settings, @"(?m)^\s*NormalItemPrice:\s*(?<v>-?\d+)\s*$", "NormalItemPrice serialized field", out settingsSource);
                settingsSource.EvidenceKind = "CurrentData";
                bool mappingVerified = stars.State == "Known" && stars.Number == 2m
                    && Regex.IsMatch(Text(ItemParser), @"int rank = ReplaceIntValue\(row\[6\]\);")
                    && Text(ItemType).Contains("_rank = (Rank)rank - 1;")
                    && Regex.IsMatch(Text(RankType), @"Normal1\s*,\s*Normal2\s*,")
                    && Regex.IsMatch(Text(SettingsCode), @"case Rank.Normal1:\s*case Rank.Normal2:\s*return NormalItemPrice;")
                    && Text(Service).Contains("_settings.ItemPrice(data.Rank), 1, data");
                if (!mappingVerified) price = QAEconomyValue.Unknown("GOTCHA01 CSV → rank → serialized-price branch mapping is missing/changed");
                Add("price.GOTCHA01", "GOTCHA01 토큰 교환 가격", "Price", price, "token",
                    "현재 serialized settings가 선택되고 같은 catalog/표시·재고·거래 조건이 충족될 때의 선언 단가; 활성 런타임 선택 미검증", "PandaTokens",
                    settingsSource, rankSource, At(ItemParser, "InitGachaItemData/rank row[6]"), At(ItemType, "constructor/_rank=(Rank)rank-1"),
                    At(RankType, "Rank ordinal values"), At(SettingsCode, "ItemPrice/Normal1,Normal2"), At(Service, "BuildProducts/item quantity 1"));
                Add("settlement.business-income", "일반 영업 수입", "IncomeEvent", QAEconomyValue.Unknown("고객·주문·효과·확정/수거 및 시간 입력 없음; fixture 202는 사용하지 않음"),
                    "Gold", "BLOCKED_ISOLATION 승계; 런타임 수익/분당 수익을 추정하지 않음", "Gold", At(HandoffPath, "$.rows[id=05A-07]", null, "05A-07", "PriorAudit"));
            }
            QAEconomyValue CsvValue(string path, string id, string column, out QAEconomyProvenance provenance, out Row selected)
            {
                selected = null; provenance = At(path, "CSV:" + id + "/" + column, null, id, "CurrentData");
                List<Row> rows;
                try { rows = ParseCsv(Text(path)); }
                catch (FormatException ex) { return QAEconomyValue.Unknown(ex.Message, "Missing"); }
                if (rows.Count == 0) return QAEconomyValue.Unknown("CSV absent/empty", "Missing");
                var indices = rows[0].Cells.Select((v, i) => new { v, i }).Where(x => x.v.Trim() == column).Select(x => x.i).ToList();
                if (indices.Count != 1) return QAEconomyValue.Unknown("CSV column missing or duplicated: " + column, indices.Count == 0 ? "Missing" : "Conflict");
                int index = indices[0]; var found = rows.Skip(1).Where(r => r.Cells.Length > 0 && r.Cells[0].Trim() == id).ToList();
                if (found.Count != 1)
                    return new QAEconomyValue { State = found.Count == 0 ? "Missing" : "Conflict", Text = "Record key missing/duplicated: " + id,
                        Candidates = found.Select(r => new QAEconomyCandidate { Value = r.Cells.Length > index ? Number(r.Cells[index]) : QAEconomyValue.Unknown("Cell missing", "Missing"),
                            Provenance = new List<QAEconomyProvenance> { At(path, "CSV column " + column, r.Line, id, "CurrentData") } }).ToList() };
                selected = found[0]; provenance.Line = selected.Line; provenance.Column = index + 1;
                return selected.Cells.Length > index ? Number(selected.Cells[index]) : QAEconomyValue.Unknown("Cell missing", "Missing");
            }
        }
        static QAEconomyValue Number(string raw)
        {
            var value = (raw ?? "").Trim(); decimal number;
            if (!decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out number))
                return new QAEconomyValue { State = "Unresolved", Raw = raw, Text = "Not a supported exact decimal literal; no zero fallback." };
            int dot = value.IndexOf('.'); return QAEconomyValue.Known(number, raw, dot < 0 ? 0 : value.Length - dot - 1);
        }
        static int LineAt(string text, int index) => 1 + text.Take(Math.Max(0, index)).Count(c => c == '\n');
        static List<Row> ParseCsv(string text)
        {
            var rows = new List<Row>(); var cells = new List<string>(); var value = new StringBuilder();
            bool quoted = false; int line = 1, rowLine = 1;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '"') { if (quoted && i + 1 < text.Length && text[i + 1] == '"') { value.Append('"'); i++; } else quoted = !quoted; }
                else if (!quoted && (c == ',' || c == '\n' || c == '\r'))
                {
                    cells.Add(value.ToString()); value.Clear();
                    if (c != ',')
                    {
                        if (cells.Any(s => s.Length > 0)) rows.Add(new Row { Cells = cells.ToArray(), Line = rowLine }); cells.Clear();
                        if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                        line++; rowLine = line;
                    }
                }
                else { value.Append(c); if (c == '\n') line++; }
            }
            if (quoted) throw new FormatException("Unclosed CSV quote; input was not repaired.");
            if (value.Length > 0 || cells.Count > 0) { cells.Add(value.ToString()); rows.Add(new Row { Cells = cells.ToArray(), Line = rowLine }); }
            return rows;
        }
    }
}
#endif
