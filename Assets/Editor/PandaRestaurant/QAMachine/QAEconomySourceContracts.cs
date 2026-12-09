#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace PandaRestaurant.Editor.QAMachine
{
    [Serializable] public sealed class QAEconomySourceFact
    {
        public string Id, Classification, Status, Unit, Text, Condition;
        public decimal? Number;
        public List<QAEconomyProvenance> Evidence = new List<QAEconomyProvenance>();
    }

    // Static text/data inspection only. Never loads a game assembly, singleton, scene or user save.
    public sealed class QAEconomySourceReader
    {
        readonly string root;
        readonly Dictionary<string, string> texts = new Dictionary<string, string>(StringComparer.Ordinal);
        readonly List<QAEconomySource> sources = new List<QAEconomySource>();
        public IList<QAEconomySource> Sources => sources.AsReadOnly();
        public QAEconomySourceReader(string projectRoot) { root = Path.GetFullPath(projectRoot); }
        public string Text(string relative)
        {
            relative = Normalize(relative);
            if (texts.TryGetValue(relative, out string cached)) return cached;
            if (!(relative.StartsWith("Assets/Scripts/", StringComparison.Ordinal) || relative.StartsWith("Assets/Resources/", StringComparison.Ordinal)
                || relative.StartsWith("Assets/Scenes/", StringComparison.Ordinal) || relative.StartsWith("Assets/Prefabs/", StringComparison.Ordinal)))
                throw new InvalidDataException("Source outside selected static project roots: " + relative);
            string full = QAEconomyStore.RequireChild(Path.Combine(root, relative), root);
            QAEconomyStore.RejectReparse(full, root);
            byte[] before = File.ReadAllBytes(full);
            string hash = QAEconomyStore.Hash(before), after = QAEconomyStore.Hash(File.ReadAllBytes(full));
            if (hash != after) throw new InvalidDataException("Source changed while reading: " + relative);
            string text;
            using (var stream = new MemoryStream(before)) using (var reader = new StreamReader(stream, Encoding.UTF8, true)) text = reader.ReadToEnd();
            sources.Add(new QAEconomySource { Path = relative, Sha256 = hash, AfterSha256 = after, Status = "Stable", ReadUtc = DateTime.UtcNow.ToString("o") });
            texts.Add(relative, text); return text;
        }
        public void RequireContains(string path, string needle, string member)
        {
            if (string.IsNullOrEmpty(needle) || Text(path).IndexOf(needle, StringComparison.Ordinal) < 0)
                throw new InvalidDataException("Selected source rule is not confirmed: " + path + " / " + member + " / " + needle);
        }
        public QAEconomyProvenance Evidence(string path, string needle, string member, string kind = "SourceFact")
        {
            path = Normalize(path); string text = Text(path);
            int at = text.IndexOf(needle ?? "", StringComparison.Ordinal);
            if (string.IsNullOrEmpty(needle) || at < 0) throw new InvalidDataException("Evidence location not found: " + path + " / " + member);
            int line = 1; for (int i = 0; i < at; i++) if (text[i] == '\n') line++;
            var source = sources.Single(x => x.Path == path);
            return new QAEconomyProvenance { SourcePath = path, SourceSha256 = source.Sha256, ExtractedUtc = source.ReadUtc,
                Line = line, Member = member, Location = "L" + line + ": " + needle, EvidenceKind = kind };
        }
        static string Normalize(string p) => (p ?? "").Replace('\\', '/');
    }
}
#endif
