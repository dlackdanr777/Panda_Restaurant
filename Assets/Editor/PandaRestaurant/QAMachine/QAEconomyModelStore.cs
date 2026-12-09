#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PandaRestaurant.Editor.QAMachine
{
    // Session-owned model artifacts only. Schema-1 intake delegates to the unchanged 05A reader.
    public sealed class QAEconomyModelStore
    {
        public const string RelativeOutputRoot = "Logs/QAMachineDevelopment/Expansion/05_Economy/05B_ModelEngine";
        readonly string projectRoot, outputDirectory;
        public string OutputDirectory => outputDirectory;
        public QAEconomyModelStore(string projectRoot, string outputDirectory)
        {
            this.projectRoot = Path.GetFullPath(projectRoot ?? throw new ArgumentNullException(nameof(projectRoot)));
            this.outputDirectory = RequireOutputDirectory(this.projectRoot, outputDirectory);
            QAEconomyStore.RejectReparse(this.outputDirectory, this.projectRoot);
        }
        public string SavePlan(QAEconomyModelPlan plan)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            RequireOutputDirectory(projectRoot, outputDirectory, plan.Purpose);
            var copy = JsonConvert.DeserializeObject<QAEconomyModelPlan>(QAEconomyStore.ToJson(plan), QAEconomyStore.JsonSettings);
            SafeId(copy.ModelId);
            int highest = string.IsNullOrEmpty(copy.RevisionId) ? 0 : Math.Max(0, copy.Revision ?? 0);
            foreach (string path in ListPlans())
            {
                var prior = LoadPlan(path);
                if (prior.ModelId == copy.ModelId) highest = Math.Max(highest, prior.Revision ?? 0);
            }
            copy.ParentRevisionId = copy.RevisionId ?? copy.ParentRevisionId;
            copy.RevisionId = Guid.NewGuid().ToString("N");
            copy.Revision = checked(highest + 1);
            if (copy.Experiment != null) foreach (var change in copy.Experiment.Overrides) change.ScenarioRevision = copy.Revision;
            // Identity and revision belong to the document. Do not repeat long IDs in
            // the 05I workbench path: Unity's Windows file API may still use MAX_PATH.
            string filename = UsesCompactArtifactNames ? "p-" + copy.RevisionId
                : copy.ModelId + "-v" + copy.Revision + "-" + copy.RevisionId;
            return WriteDocument("model-scenarios/" + filename + ".json", copy);
        }
        public QAEconomyModelPlan LoadPlan(string path)
        {
            var json = ReadModelObject(path);
            // Never turn omitted schema/time/order into the constructor's apparently valid defaults.
            if (json.GetValue("schemaVersion", StringComparison.OrdinalIgnoreCase) == null) json["schemaVersion"] = 0;
            if (json.GetValue("revision", StringComparison.OrdinalIgnoreCase) == null) json["revision"] = null;
            foreach (string key in new[] { "modelVersion", "timeUnit", "boundaries" })
                if (json.GetValue(key, StringComparison.OrdinalIgnoreCase) == null) json[key] = null;
            return json.ToObject<QAEconomyModelPlan>(JsonSerializer.Create(QAEconomyStore.JsonSettings));
        }
        public string SaveSnapshot(QAEconomySnapshot snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            var copy = JsonConvert.DeserializeObject<QAEconomySnapshot>(QAEconomyStore.ToJson(snapshot), QAEconomyStore.JsonSettings);
            string hash = QAEconomyStore.ComputeContentHash(copy);
            if (!string.IsNullOrEmpty(copy.ContentHash) && copy.ContentHash != hash) throw new InvalidDataException("Snapshot content hash mismatch.");
            copy.ContentHash = hash;
            string id = SafeId(copy.SnapshotId), unique = Guid.NewGuid().ToString("N");
            return WriteDocument("model-snapshots/" + (UsesCompactArtifactNames ? "s-" : id + "-") + unique + ".json", copy);
        }
        public QAEconomySnapshot LoadSnapshot(string path)
        {
            string oldRoot = Path.GetFullPath(Path.Combine(projectRoot, QAEconomyStore.RelativeOutputRoot));
            string full = Path.GetFullPath(path);
            if (full.StartsWith(oldRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                return new QAEconomyStore(projectRoot, Path.GetDirectoryName(full)).LoadSnapshot(full);
            var json = ReadModelObject(full);
            if (json.GetValue("schemaVersion", StringComparison.OrdinalIgnoreCase) == null) json["schemaVersion"] = null;
            var snapshot = json.ToObject<QAEconomySnapshot>(JsonSerializer.Create(QAEconomyStore.JsonSettings));
            if (!string.IsNullOrEmpty(snapshot.ContentHash) && snapshot.ContentHash != QAEconomyStore.ComputeContentHash(snapshot))
                throw new InvalidDataException("Snapshot content hash mismatch.");
            return snapshot;
        }
        public string WriteDocument(string relativePath, object value) => WriteNew(relativePath, QAEconomyStore.ToJson(value));
        public string WriteNew(string relativePath, string text)
        {
            if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath)) throw new ArgumentException("A relative artifact path is required.");
            string path = QAEconomyStore.RequireChild(Path.Combine(outputDirectory, relativePath), outputDirectory);
            QAEconomyStore.RejectReparse(path, projectRoot);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            QAEconomyStore.RejectReparse(path, projectRoot);
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false))) writer.Write(text);
            return path;
        }
        public List<string> ListPlans()
        {
            string directory = QAEconomyStore.RequireChild(Path.Combine(outputDirectory, "model-scenarios"), outputDirectory);
            QAEconomyStore.RejectReparse(directory, projectRoot);
            return Directory.Exists(directory) ? Directory.GetFiles(directory, "*.json").OrderBy(x => x, StringComparer.Ordinal).ToList() : new List<string>();
        }
        public List<QAEconomySource> ReadCurrentSources(QAEconomySnapshot snapshot, QAEconomyModelPlan plan)
        {
            var result = new List<QAEconomySource>();
            foreach (string relative in QAEconomyModelValidator.RequiredSourcePaths(snapshot, plan))
            {
                var source = new QAEconomySource { Path = relative, ReadUtc = DateTime.UtcNow.ToString("o") };
                try
                {
                    string normalized = relative.Replace('\\', '/');
                    if (!(normalized.StartsWith("Assets/Scripts/", StringComparison.Ordinal) || normalized.StartsWith("Assets/Resources/", StringComparison.Ordinal)
                        || normalized.StartsWith("Assets/Scenes/", StringComparison.Ordinal) || normalized.StartsWith("Assets/Prefabs/", StringComparison.Ordinal)
                        || normalized.StartsWith("Logs/QAMachineDevelopment/", StringComparison.Ordinal))) throw new InvalidDataException("Source is outside permitted static input roots.");
                    string path = QAEconomyStore.RequireChild(Path.Combine(projectRoot, relative), projectRoot);
                    QAEconomyStore.RejectReparse(path, projectRoot);
                    source.Sha256 = QAEconomyStore.Hash(File.ReadAllBytes(path));
                    source.AfterSha256 = QAEconomyStore.Hash(File.ReadAllBytes(path));
                    source.Status = source.Sha256 == source.AfterSha256 ? "Stable" : "ChangedDuringRead";
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
                { source.Error = ex.GetType().Name + ": " + ex.Message; source.Status = "Unreadable"; }
                result.Add(source);
            }
            return result;
        }
        JObject ReadModelObject(string path)
        {
            path = RequireOutputDirectory(projectRoot, path);
            QAEconomyStore.RejectReparse(path, projectRoot);
            if (!path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Only JSON model history is supported.");
            using (var reader = new JsonTextReader(new StreamReader(path, Encoding.UTF8)))
            {
                reader.DateParseHandling = DateParseHandling.None;
                reader.FloatParseHandling = FloatParseHandling.Decimal;
                return JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            }
        }
        static string SafeId(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || id.Length > 120 || id.Contains("..") || id.Any(c => !(char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == '.')))
                throw new ArgumentException("A safe immutable identifier is required.");
            return id;
        }
        public static string RequireOutputDirectory(string root, string path, string purpose = null)
        {
            root = Path.GetFullPath(root); path = Path.GetFullPath(path);
            string relative = (purpose == "EXPERIMENT" || purpose == null) && IsDirectory(root, path, "Logs/QAMachineRuns") ? "Logs/QAMachineRuns"
                : purpose == "EXPERIMENT" || (purpose == null && IsDirectory(root, path, QAEconomyExperiments.RelativeOutputRoot)) ? QAEconomyExperiments.RelativeOutputRoot
                : purpose == "EARLY_FLOW" || (purpose == null && IsDirectory(root, path, QAEconomyEarlyFlow.RelativeOutputRoot))
                ? QAEconomyEarlyFlow.RelativeOutputRoot : purpose == "SOURCE_REVIEW" || (purpose == null && IsSourceDirectory(root, path))
                ? QAEconomySourceReview.RelativeOutputRoot : RelativeOutputRoot;
            string result = QAEconomyStore.RequireChild(path, Path.Combine(root, relative));
            QAEconomyStore.RejectReparse(result, root); return result;
        }
        static bool IsSourceDirectory(string root, string path)
            => IsDirectory(root, path, QAEconomySourceReview.RelativeOutputRoot);
        bool UsesCompactArtifactNames => IsDirectory(projectRoot, outputDirectory, QAEconomyExperiments.RelativeOutputRoot);
        static bool IsDirectory(string root, string path, string relative)
        {
            string prefix = Path.GetFullPath(Path.Combine(root, relative)) + Path.DirectorySeparatorChar;
            return Path.GetFullPath(path).StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }
    }
}
#endif
