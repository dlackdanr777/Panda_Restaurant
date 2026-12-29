#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

// Read-only source existence check attached to the existing build input receipt.
internal static class AP01QaFeatureInventoryValidation
{
    internal static JObject Capture(string project)
    {
        var result = new JObject { ["schemaVersion"] = 1, ["scope"] = "Manual feature references: source file and declared symbol presence only, not semantic support or complete discovery." };
        foreach (string name in new[] { "game-feature-inventory", "qa-support-definitions" })
        {
            string relative = "Assets/Resources/QAFeatureScope/" + name + ".json";
            string full = Path.Combine(project, relative);
            JObject validation;
            if (!File.Exists(full)) validation = AP01FeatureScopeEvidence.Validate(null, "");
            else
            {
                AP01QaProjectPaths.NoReparse(full);
                validation = AP01FeatureScopeEvidence.Validate(File.ReadAllText(full), name == "game-feature-inventory" ? "GAME_FEATURE_INVENTORY" : "QA_SUPPORT_DEFINITIONS");
                validation["definitionSha256"] = AP01QaGameInputs.Hash(File.ReadAllBytes(full));
                if ((string)validation["status"] == "VALID")
                {
                    var missing = new JArray();
                    foreach (var row in (JArray)validation["definition"]["features"])
                        foreach (var source in (JArray)row["sourceRefs"])
                        {
                            string path = Path.Combine(project, (string)source["path"]);
                            if (!File.Exists(path)) { missing.Add((string)row["id"] + ":SOURCE_FILE_MISSING"); continue; }
                            AP01QaProjectPaths.NoReparse(path);
                            if (new FileInfo(path).Length > 4 * 1024 * 1024 || File.ReadAllText(path).IndexOf((string)source["symbol"], StringComparison.Ordinal) < 0) missing.Add((string)row["id"] + ":SOURCE_SYMBOL_UNCONFIRMED");
                        }
                    validation["sourceIssues"] = missing;
                    validation["sourceStatus"] = missing.Count == 0 ? "REFERENCES_FOUND" : "SOURCE_UNCONFIRMED";
                }
            }
            validation.Remove("definition"); validation["path"] = relative;
            result[name == "game-feature-inventory" ? "inventory" : "support"] = validation;
        }
        return result;
    }
}
#endif
