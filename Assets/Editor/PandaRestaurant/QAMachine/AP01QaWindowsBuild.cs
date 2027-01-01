#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Explicit batch-mode build entry point. It is not an import hook and never
// starts the resulting Player. The caller must establish that Editor import
// and all build hooks are safe before invoking it; building does not approve
// the unverified scene, external-service boundary, or Player execution.
internal static class AP01QaWindowsBuild
{
    [Serializable]
    private sealed class Result
    {
        public string buildId;
        public string unityVersion;
        public string status;
        public string output;
        public string startupScene;
        public string error;
        public int errors;
        public int warnings;
        public bool playerExecutionApproved;
        public bool watchdogFixtureBuild;
        public bool developmentValidationBuild;
        public string[] extraScriptingDefines;
        public string scriptingDefinesSha256;
        public string sourceManifestPath;
        public string sourceManifestSha256;
        public string sourceManifestScope;
        public string gameInputsPath, gameInputsSha256, gameInputsFingerprint;
        public bool gameInputsUnchanged;
        public bool selectedSourceInputsUnchanged;
        public SettingsIdentity settingsIdentity;
        public string settingsIdentitySha256;
        public bool settingsIdentityUnchanged;
        public string originalSettingsSha256, restoredSettingsSha256, projectSettingsFileBeforeSha256, projectSettingsFileAfterSha256;
        public bool originalSettingsRestored, preloadedAssetsRestored, originalSettingsObjectWasDirty;
        public string originalPreloadedAssetsSha256, restoredPreloadedAssetsSha256, settingsFileRestoration;
        public string diagnosticKind, serviceIsolationEvidencePath, serviceIsolationEvidenceSha256;
        public string serviceIsolationJournalPath, serviceIsolationEvidenceStatus, serviceIsolationEvidenceBinding;
    }

    [Serializable] private sealed class SettingsIdentity
    {
        public string companyName, productName, globalScriptingDefines, target, scriptingBackend, apiCompatibility;
    }
    [Serializable] private sealed class SourceRecord { public string path, sha256; }
    [Serializable] private sealed class ScopeReceiptIdentity { public string buildId, scope, status; }
    [Serializable] private sealed class SourceManifest
    {
        public string scope;
        public SourceRecord[] files;
    }
    private const string SelectedSourceScope = "Selected source identity: all Assets/Scripts C# and adjacent meta; SDK SendQueueMgr source and meta; AP01 QA Editor C#, QAMachineWindow and adjacent meta; QA psychology JSON and meta; repository Tools/QA files; ProjectVersion, EditorBuildSettings and package manifests. Excludes other assets, generated launch scenes, caches, native inputs and user data. PlayerSettings identity is recorded separately.";

    // -executeMethod AP01QaWindowsBuild.Build
    public static void Build() => BuildInternal(false);

    // Explicit, bounded development validation input. It retains the normal
    // QABuilds payload/service checks and does not approve Player execution.
    // No global QA defines are written. QA identity is scoped to this build;
    // original settings and preloaded assets are restored before acceptance.
    [MenuItem("Tools/Panda Restaurant/QA Machine/현재 원본으로 QA Player 준비")]
    public static void BuildDevelopment() => BuildInternal(false, true);

    // Explicit test-only entry point. It never changes the normal QA build
    // options and produces a build outside QABuilds, which normal launchers use.
    public static void BuildWatchdogFixture() => BuildInternal(true);

    internal static void BuildDiagnostic(string symbol) => BuildInternal(false, false, symbol);

    private static void BuildInternal(bool watchdogFixture, bool developmentValidation = false, string diagnosticSymbol = null)
    {
        if (watchdogFixture && developmentValidation)
            throw new InvalidOperationException("Development and watchdog fixture builds cannot be combined.");
        string id = Guid.NewGuid().ToString("N");
        // This checks the integrated repository marker and supplies the
        // QA output path and build-only symbol for this original project.
        BuildPlayerOptions options = AP01QaWindowsBuildPlan.DescribeOptions(id);
        string project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        if (developmentValidation)
        {
            AP01QaWindowsBuildPlan.ValidateExistingQaIdentityForDevelopmentBuild();
            options.extraScriptingDefines = new[] { AP01QaWindowsBuildPlan.QaSymbol, "PANDA_QA_EXPERIMENTAL_ACTIONS", "PANDA_QA_POLICY_COMPARE_DIAGNOSTICS", "PANDA_QA_REPLAY_DIAGNOSTICS" };
        }
        string builds = Path.Combine(project, watchdogFixture ? "QAFixtureBuilds" : diagnosticSymbol != null ? "QADiagnosticBuilds" : "QABuilds");
        if (diagnosticSymbol != null) {
            options.locationPathName = Path.Combine(builds, id, "PandaRestaurant-Autoplay-QA.exe");
            options.extraScriptingDefines = new[] { AP01QaWindowsBuildPlan.QaSymbol, diagnosticSymbol };
        }
        if (watchdogFixture)
        {
            options.locationPathName = Path.Combine(builds, id, "PandaRestaurant-Autoplay-QA.exe");
            options.extraScriptingDefines = new[] { AP01QaWindowsBuildPlan.QaSymbol, "PANDA_QA_WATCHDOG_FIXTURE" };
        }
        if (Directory.Exists(builds) && (File.GetAttributes(builds) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException("QA build directory must not be a reparse point.");
        foreach (string scene in options.scenes)
            if (!File.Exists(Path.Combine(project, scene)))
                throw new FileNotFoundException("Required QA build scene is missing.", scene);
        string buildDirectory = Path.GetDirectoryName(options.locationPathName);
        if (Directory.Exists(buildDirectory) || File.Exists(buildDirectory))
            throw new IOException("The fresh QA build output directory already exists.");
        Directory.CreateDirectory(buildDirectory);
        var result = new Result { buildId = id, unityVersion = Application.unityVersion,
            status = "STARTED", output = options.locationPathName, playerExecutionApproved = false,
            watchdogFixtureBuild = watchdogFixture, developmentValidationBuild = developmentValidation, diagnosticKind = diagnosticSymbol,
            extraScriptingDefines = (string[])options.extraScriptingDefines.Clone(),
            scriptingDefinesSha256 = Sha256(Encoding.UTF8.GetBytes(string.Join("\n", options.extraScriptingDefines) + "\n")),
            sourceManifestScope = SelectedSourceScope };
        string resultPath = Path.Combine(buildDirectory, "build-result.json");
        var originalSettings = CaptureSettingsIdentity(options.target);
        string originalSettingsHash = Sha256(Encoding.UTF8.GetBytes(JsonUtility.ToJson(originalSettings)));
        result.originalSettingsSha256 = originalSettingsHash;
        string settingsFile = Path.Combine(project, "ProjectSettings", "ProjectSettings.asset");
        byte[] originalSettingsFileBytes = File.ReadAllBytes(settingsFile);
        var gameInputs = AP01QaGameInputs.Capture(project);
        gameInputs["buildId"] = id;
        gameInputs["capturedUtc"] = DateTime.UtcNow.ToString("O");
        byte[] gameInputBytes = new UTF8Encoding(false).GetBytes(gameInputs.ToString(Newtonsoft.Json.Formatting.Indented));
        result.gameInputsPath = "game-inputs.json";
        result.gameInputsSha256 = Sha256(gameInputBytes);
        result.gameInputsFingerprint = (string)gameInputs["fingerprint"];
        WriteNew(Path.Combine(buildDirectory, result.gameInputsPath), gameInputBytes);
        result.projectSettingsFileBeforeSha256 = Sha256(originalSettingsFileBytes);
        UnityEngine.Object[] originalPreloadedAssets = (UnityEngine.Object[])PlayerSettings.GetPreloadedAssets().Clone();
        result.originalPreloadedAssetsSha256 = PreloadedAssetsHash(originalPreloadedAssets);
        PlayerSettings settingsObject = FindPlayerSettingsObject();
        result.originalSettingsObjectWasDirty = EditorUtility.IsDirty(settingsObject);
        bool qaSettingsWritten = false;
        bool scopeAttempted = false;
        Exception buildFailure = null;
        try
        {
            if (result.originalSettingsObjectWasDirty)
                throw new InvalidOperationException("QA build requires clean PlayerSettings; save pending settings explicitly before building.");
            qaSettingsWritten = true;
            PlayerSettings.companyName = AP01QaWindowsBuildPlan.QaCompany;
            PlayerSettings.productName = AP01QaWindowsBuildPlan.QaProduct;
            result.settingsIdentity = CaptureSettingsIdentity(options.target);
            result.settingsIdentitySha256 = Sha256(Encoding.UTF8.GetBytes(JsonUtility.ToJson(result.settingsIdentity)));
            SourceManifest sources = CaptureSelectedSources(project);
            string sourceJson = JsonUtility.ToJson(sources, true);
            result.sourceManifestPath = "selected-source-inputs.json";
            byte[] sourceBytes = new UTF8Encoding(false).GetBytes(sourceJson);
            result.sourceManifestSha256 = Sha256(sourceBytes);
            WriteNew(Path.Combine(buildDirectory, result.sourceManifestPath), sourceBytes);
            result.startupScene = CreateEmptyLaunchScene(project, id);
            var scenes = new string[options.scenes.Length + 1];
            scenes[0] = result.startupScene;
            Array.Copy(options.scenes, 0, scenes, 1, options.scenes.Length);
            options.scenes = scenes;
            BuildReport report;
            scopeAttempted = true;
            using (AP01QaBuildIsolationScope.Enter(id)) report = BuildPipeline.BuildPlayer(options);
            if (report == null) throw new InvalidOperationException("Unity returned no BuildReport.");
            result.status = report.summary.result.ToString();
            result.errors = report.summary.totalErrors;
            result.warnings = report.summary.totalWarnings;
            if (report.summary.result != BuildResult.Succeeded || !File.Exists(options.locationPathName))
                throw new InvalidOperationException("QA Player build did not produce a successful executable.");
            result.selectedSourceInputsUnchanged = SelectedSourcesUnchanged(project, sources);
            result.settingsIdentityUnchanged = result.settingsIdentitySha256 ==
                Sha256(Encoding.UTF8.GetBytes(JsonUtility.ToJson(CaptureSettingsIdentity(options.target))));
            if (!result.selectedSourceInputsUnchanged || !result.settingsIdentityUnchanged)
            {
                result.status = "INPUT_IDENTITY_CHANGED";
                throw new InvalidOperationException("Selected QA source or settings identity changed during the build; output is not accepted.");
            }
            Debug.Log("AP01_QA_BUILD_SUCCEEDED " + resultPath);
        }
        catch (Exception error)
        {
            buildFailure = error;
            result.error = error.GetType().FullName + ": " + error.Message;
            if (result.status == "STARTED") result.status = "EXCEPTION";
            else if (result.status == "Succeeded") result.status = "VALIDATION_EXCEPTION";
            Debug.LogError("AP01_QA_BUILD_FAILED " + result.error);
            throw;
        }
        finally
        {
            Exception restorationFailure = null;
            try
            {
                if (qaSettingsWritten)
                {
                    PlayerSettings.SetPreloadedAssets((UnityEngine.Object[])originalPreloadedAssets.Clone());
                    PlayerSettings.companyName = originalSettings.companyName;
                    PlayerSettings.productName = originalSettings.productName;
                }
                result.restoredSettingsSha256 = Sha256(Encoding.UTF8.GetBytes(JsonUtility.ToJson(CaptureSettingsIdentity(options.target))));
                result.restoredPreloadedAssetsSha256 = PreloadedAssetsHash(PlayerSettings.GetPreloadedAssets());
                result.preloadedAssetsRestored = result.originalPreloadedAssetsSha256 == result.restoredPreloadedAssetsSha256;
                bool memoryRestored = result.restoredSettingsSha256 == originalSettingsHash && result.preloadedAssetsRestored;
                if (!memoryRestored) throw new InvalidOperationException("Original PlayerSettings or preloaded object array did not restore in memory.");
                if (qaSettingsWritten)
                {
                    // Target this one settings object only. Never SaveAssets or save a user Scene.
                    AssetDatabase.SaveAssetIfDirty(settingsObject);
                    RestoreOwnedSettingsFile(settingsFile, originalSettingsFileBytes);
                    // The original object was clean. Its three owned properties and exact
                    // disk bytes are restored; prevent a later flush of QA build settings.
                    EditorUtility.ClearDirty(settingsObject);
                }
                result.projectSettingsFileAfterSha256 = AP01QaProjectPaths.HashFile(settingsFile);
                result.originalSettingsRestored = memoryRestored && result.projectSettingsFileBeforeSha256 == result.projectSettingsFileAfterSha256;
                result.settingsFileRestoration = qaSettingsWritten ? "EXACT_ORIGINAL_BYTES_AFTER_KNOWN_THREE_PROPERTY_CHECK" : "NO_QA_SETTINGS_WRITTEN";
                if (!result.originalSettingsRestored) throw new InvalidOperationException("Original PlayerSettings file bytes did not restore.");
                result.gameInputsUnchanged = (string)AP01QaGameInputs.Compare(gameInputs, AP01QaGameInputs.Capture(project))["state"] == "CURRENT";
                if (!result.gameInputsUnchanged) throw new InvalidOperationException("Game input identity changed during build; rebuild the reviewed current input.");
            }
            catch (Exception error)
            {
                restorationFailure = error;
                result.originalSettingsRestored = false;
                result.status = "RESTORATION_FAILED";
                result.error = (string.IsNullOrEmpty(result.error) ? "" : result.error + " | ") + error.GetType().FullName + ": " + error.Message;
                result.settingsFileRestoration = "FAILED_PRESERVE_UNREVIEWED_CONTENT";
                result.projectSettingsFileAfterSha256 = AP01QaProjectPaths.HashFile(settingsFile);
            }
            finally
            {
                Exception receiptFailure = TryAttachServiceIsolationEvidence(result, project, buildDirectory, scopeAttempted);
                if (restorationFailure == null) restorationFailure = receiptFailure;
                File.WriteAllText(resultPath, JsonUtility.ToJson(result, true));
            }
            if (restorationFailure != null && buildFailure == null)
                throw new InvalidOperationException("QA build finalization failed; output is not accepted.", restorationFailure);
        }
        if (!watchdogFixture && diagnosticSymbol == null)
        {
            try { PrepareBuildEvidence(id, project); }
            catch (Exception error)
            {
                result.status = "EVIDENCE_FAILED";
                result.error = error.GetType().FullName + ": " + error.Message;
                File.WriteAllText(resultPath, JsonUtility.ToJson(result, true));
                throw;
            }
        }
    }

    private static Exception TryAttachServiceIsolationEvidence(Result result, string project, string buildDirectory, bool attempted)
    {
        if (!attempted) { result.serviceIsolationEvidenceBinding = "NOT_ATTEMPTED"; return null; }
        try
        {
            if (AP01QaBuildIsolationScope.LastEvidenceBuildId != result.buildId ||
                string.IsNullOrEmpty(AP01QaBuildIsolationScope.LastEvidencePath))
                throw new InvalidOperationException("A final service isolation journal for this exact build is unavailable.");
            string journal = Path.GetFullPath(AP01QaBuildIsolationScope.LastEvidencePath);
            string folder = Path.GetFullPath(Path.Combine(project, "Logs/QAMachineDevelopment/QAServiceBuildScopes"));
            string journalId = Path.GetFileNameWithoutExtension(journal);
            if (!string.Equals(Path.GetDirectoryName(journal), folder, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(Path.GetExtension(journal), ".json", StringComparison.Ordinal) ||
                !Guid.TryParseExact(journalId, "N", out Guid parsed) || parsed == Guid.Empty || parsed.ToString("N") != journalId)
                throw new InvalidOperationException("Service isolation journal is outside the exact owned log location.");
            AP01QaProjectPaths.NoReparse(journal);
            byte[] bytes = File.ReadAllBytes(journal);
            var receipt = JsonUtility.FromJson<ScopeReceiptIdentity>(new UTF8Encoding(false, true).GetString(bytes));
            if (receipt == null || receipt.buildId != result.buildId || receipt.scope != "EXPLICIT_QA_PLAYER_BUILD_ONLY")
                throw new InvalidOperationException("Service isolation journal identity does not match this build.");
            result.serviceIsolationJournalPath = journal.Substring(project.Length + 1).Replace('\\', '/');
            result.serviceIsolationEvidenceStatus = receipt.status;
            result.serviceIsolationEvidenceBinding = "SAME_BUILD_ID_AND_OWNED_JOURNAL";
            result.serviceIsolationEvidencePath = "qa-service-isolation.json";
            WriteNew(Path.Combine(buildDirectory, result.serviceIsolationEvidencePath), bytes);
            result.serviceIsolationEvidenceSha256 = Sha256(bytes);
            if (receipt.status == "RESTORATION_FAILED") result.status = "RESTORATION_FAILED";
            if (receipt.status != "RESTORED_EXACT_CONTENT_AND_META")
                throw new InvalidOperationException("Service isolation journal does not establish complete restoration.");
            return null;
        }
        catch (Exception error)
        {
            if (string.IsNullOrEmpty(result.serviceIsolationEvidenceBinding))
                result.serviceIsolationEvidenceBinding = "UNAVAILABLE_SAME_BUILD_RECEIPT";
            if (result.status == "Succeeded") result.status = "EVIDENCE_FAILED";
            result.error = (string.IsNullOrEmpty(result.error) ? "" : result.error + " | ") + error.GetType().FullName + ": " + error.Message;
            return error;
        }
    }

    private static PlayerSettings FindPlayerSettingsObject()
    {
        var objects = Resources.FindObjectsOfTypeAll<PlayerSettings>();
        if (objects.Length != 1)
            throw new InvalidOperationException("A unique loaded PlayerSettings object is required for scoped restoration.");
        return objects[0];
    }

    private static string PreloadedAssetsHash(UnityEngine.Object[] assets)
    {
        var identities = new StringBuilder();
        foreach (var asset in assets)
        {
            if (asset == null) identities.Append("null\n");
            else if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string guid, out long localId))
                identities.Append(guid).Append(':').Append(localId).Append('\n');
            else identities.Append("instance:").Append(asset.GetInstanceID()).Append('\n');
        }
        return Sha256(Encoding.UTF8.GetBytes(identities.ToString()));
    }

    private static string WithoutOwnedSettingsValues(byte[] bytes)
    {
        string text = new UTF8Encoding(false, true).GetString(bytes).TrimStart('\ufeff').Replace("\r\n", "\n");
        foreach (string name in new[] { "companyName", "productName", "preloadedAssets" })
        {
            string key = @"(?m)^  " + name + @":";
            if (System.Text.RegularExpressions.Regex.Matches(text, key).Count != 1)
                throw new InvalidOperationException("Exact owned PlayerSettings property shape is unavailable: " + name);
            // Unity serializes preloaded PPtr entries as adjacent two-space list
            // rows. Any different/unreviewed serialized structure fails closed.
            string pattern = key + (name == "preloadedAssets" ? @"[^\n]*(?:\n  - [^\n]*)*" : @"[^\n]*");
            text = System.Text.RegularExpressions.Regex.Replace(text, pattern, "  " + name + ": <QA_OWNED_PROPERTY>");
        }
        return text;
    }

    private static void RestoreOwnedSettingsFile(string path, byte[] originalBytes)
    {
        path = Path.GetFullPath(path);
        AP01QaProjectPaths.NoReparse(path);
        string originalHash = Sha256(originalBytes), expectedCurrentHash;
        using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            byte[] currentBytes = ReadSettingsBytes(file);
            expectedCurrentHash = Sha256(currentBytes);
            if (expectedCurrentHash == originalHash) return;
            if (!string.Equals(WithoutOwnedSettingsValues(currentBytes), WithoutOwnedSettingsValues(originalBytes), StringComparison.Ordinal))
                throw new InvalidOperationException("Unowned PlayerSettings properties changed; exact-byte restoration was not applied.");
        }
        // Unity may retain a mapped view after releasing its file handle.
        // Replace the verified file atomically instead of truncating that view;
        // no backup is created, and Windows retains the destination permissions.
        string replacementPath = Path.Combine(Path.GetDirectoryName(path), ".qa-settings-restore-" + Guid.NewGuid().ToString("N") + ".tmp");
        bool replacementCreated = false;
        try
        {
            AP01QaProjectPaths.NoReparse(replacementPath);
            using (var replacement = new FileStream(replacementPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                replacementCreated = true;
                replacement.Write(originalBytes, 0, originalBytes.Length);
                replacement.Flush(true);
            }
            AP01QaProjectPaths.NoReparse(path);
            AP01QaProjectPaths.NoReparse(replacementPath);
            if (Sha256(File.ReadAllBytes(replacementPath)) != originalHash)
                throw new IOException("Owned PlayerSettings replacement bytes changed.");
            // Deny writes until replacement while allowing the standard atomic
            // rename. Recheck the exact validated bytes after the exclusive read.
            using (var guard = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            {
                if (Sha256(ReadSettingsBytes(guard)) != expectedCurrentHash)
                    throw new InvalidOperationException("PlayerSettings changed after owned-property validation; restoration was not applied.");
                AP01QaProjectPaths.NoReparse(path);
                AP01QaProjectPaths.NoReparse(replacementPath);
                File.Replace(replacementPath, path, null, false);
            }
            if (Sha256(File.ReadAllBytes(path)) != originalHash)
                throw new IOException("PlayerSettings exact-byte restoration could not be confirmed.");
        }
        finally
        {
            if (replacementCreated && File.Exists(replacementPath))
            {
                AP01QaProjectPaths.NoReparse(replacementPath);
                // Never remove an unexpectedly changed file at the owned name.
                if (Sha256(File.ReadAllBytes(replacementPath)) == originalHash)
                    File.Delete(replacementPath);
            }
        }
    }

    private static byte[] ReadSettingsBytes(Stream file)
    {
        if (file.Length > 4 * 1024 * 1024) throw new IOException("PlayerSettings file exceeds the scoped restoration limit.");
        var bytes = new byte[(int)file.Length];
        int read = 0, count;
        while (read < bytes.Length && (count = file.Read(bytes, read, bytes.Length - read)) > 0) read += count;
        if (read != bytes.Length || file.ReadByte() != -1) throw new IOException("PlayerSettings changed while reading.");
        return bytes;
    }
    internal static string LastBuildDirectory { get; private set; }
    private static void PrepareBuildEvidence(string id, string project)
    {
        AP01QaProjectPaths.VerifyToolchain();
        string tool = Path.Combine(AP01QaProjectPaths.BuildToolRoot, "qa-player-build-evidence.ps1");
        var start = new System.Diagnostics.ProcessStartInfo {
            FileName = AP01QaProjectPaths.PowerShell, UseShellExecute = false, CreateNoWindow = true,
            WorkingDirectory = project, RedirectStandardOutput = true, RedirectStandardError = true,
            Arguments = "-NoProfile -NonInteractive -File " + WindowsArgument(tool) + " -BuildId " + id +
                " -CecilPath " + WindowsArgument(AP01QaProjectPaths.CecilPath)
        };
        using (var child = new System.Diagnostics.Process { StartInfo = start })
        {
            if (!child.Start()) throw new IOException("QA build verifier process did not start.");
            var ownedHandle = child.Handle;
            var output = child.StandardOutput.ReadToEndAsync();
            var error = child.StandardError.ReadToEndAsync();
            if (!child.WaitForExit(120000))
            {
                child.Kill();
                if (!child.WaitForExit(5000)) throw new IOException("Owned QA build verifier exit is unconfirmed.");
                throw new TimeoutException("QA build verifier exceeded its bounded wait.");
            }
            if (child.ExitCode != 0) throw new IOException("QA build evidence rejected: " + error.Result);
            string manifest = Path.Combine(project, "QABuilds", id, "qa-build-evidence.json");
            if (!File.Exists(manifest)) throw new IOException("QA build verifier did not produce evidence.");
            LastBuildDirectory = Path.GetDirectoryName(manifest);
            Debug.Log("AP01_QA_BUILD_READY " + LastBuildDirectory);
        }
    }
    private static string WindowsArgument(string value)
    {
        var result = new StringBuilder("\""); int slashes = 0;
        foreach (char c in value) {
            if (c == '\\') { slashes++; continue; }
            if (c == '"') result.Append('\\', slashes * 2 + 1).Append(c);
            else result.Append('\\', slashes).Append(c);
            slashes = 0;
        }
        return result.Append('\\', slashes * 2).Append('"').ToString();
    }
    private static SettingsIdentity CaptureSettingsIdentity(BuildTarget target) => new SettingsIdentity {
        companyName = PlayerSettings.companyName, productName = PlayerSettings.productName,
        globalScriptingDefines = PlayerSettings.GetScriptingDefineSymbolsForGroup(BuildTargetGroup.Standalone) ?? "",
        target = target.ToString(), scriptingBackend = PlayerSettings.GetScriptingBackend(BuildTargetGroup.Standalone).ToString(),
        apiCompatibility = PlayerSettings.GetApiCompatibilityLevel(BuildTargetGroup.Standalone).ToString()
    };

    private static SourceManifest CaptureSelectedSources(string project)
    {
        var paths = new HashSet<string>(StringComparer.Ordinal);
        Action<string> addWithMeta = relative => {
            paths.Add(relative);
            if (File.Exists(Path.Combine(project, relative + ".meta"))) paths.Add(relative + ".meta");
        };
        foreach (string full in Directory.GetFiles(Path.Combine(project, "Assets/Scripts"), "*.cs", SearchOption.AllDirectories))
            addWithMeta(full.Substring(project.Length + 1).Replace('\\', '/'));
        const string editor = "Assets/Editor/PandaRestaurant/QAMachine";
        foreach (string full in Directory.GetFiles(Path.Combine(project, editor), "AP01*.cs", SearchOption.TopDirectoryOnly))
            addWithMeta(editor + "/" + Path.GetFileName(full));
        addWithMeta(editor + "/QAMachineWindow.cs");
        addWithMeta("Assets/QAResources/Resources/qa-psychology-default.json");
        addWithMeta("Assets/QAResources/Resources/qa-psychology-diagnostic-end.json");
        addWithMeta("Assets/TheBackend/Toolkit/SendQueueMgr.cs");
        foreach (string full in Directory.GetFiles(Path.Combine(project, "Tools/QA"), "*", SearchOption.AllDirectories))
            paths.Add(full.Substring(project.Length + 1).Replace('\\', '/'));
        foreach (string path in new[] { "ProjectSettings/ProjectVersion.txt", "ProjectSettings/EditorBuildSettings.asset", "Packages/manifest.json", "Packages/packages-lock.json" })
            if (File.Exists(Path.Combine(project, path))) paths.Add(path);
        var ordered = new List<string>(paths); ordered.Sort(StringComparer.Ordinal);
        var records = new List<SourceRecord>();
        foreach (string path in ordered)
        {
            CheckSourcePath(project, path);
            records.Add(new SourceRecord { path = path, sha256 = Sha256(File.ReadAllBytes(Path.Combine(project, path))) });
        }
        return new SourceManifest { scope = SelectedSourceScope, files = records.ToArray() };
    }
    private static bool SelectedSourcesUnchanged(string project, SourceManifest before)
    {
        SourceManifest after = CaptureSelectedSources(project);
        return string.Equals(JsonUtility.ToJson(before), JsonUtility.ToJson(after), StringComparison.Ordinal);
    }

    private static void CheckSourcePath(string project, string relative)
    {
        string cursor = project;
        if ((File.GetAttributes(cursor) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("QA source project must not be a reparse point.");
        foreach (string segment in relative.Split('/'))
        {
            cursor = Path.Combine(cursor, segment);
            if ((File.GetAttributes(cursor) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("QA source input cannot use a reparse point.");
        }
    }

    private static string Sha256(byte[] bytes)
    {
        using (var hash = SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }

    private static void WriteNew(string path, byte[] bytes)
    {
        using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
    }

    internal static string CreateEmptyLaunchScene(string project, string id)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop Play mode before preparing a QA build.");
        Scene original = SceneManager.GetActiveScene();
        if (Application.isBatchMode)
        {
            if (SceneManager.sceneCount != 1 || !original.IsValid() || !original.isLoaded ||
                !string.IsNullOrEmpty(original.path) || !(string.IsNullOrEmpty(original.name) || original.name == "Untitled") ||
                original.isDirty || original.rootCount != 0)
                throw new InvalidOperationException("Batch QA build requires one clean empty unnamed scene.");
        }
        else
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty)
                    throw new InvalidOperationException("QA 빌드 전에 변경 중인 Scene을 사용자가 직접 저장하세요. 도구가 저장하거나 폐기하지 않습니다.");
            if (!original.IsValid() || string.IsNullOrEmpty(original.path))
                throw new InvalidOperationException("QA 빌드는 저장된 Scene을 연 상태에서 준비하세요. 현재 Scene을 변경하지 않았습니다.");
        }
        string generated = Path.Combine(project, "Assets", "QAGenerated");
        AP01QaProjectPaths.NoReparse(generated);
        if (!AssetDatabase.IsValidFolder("Assets/QAGenerated") &&
            string.IsNullOrEmpty(AssetDatabase.CreateFolder("Assets", "QAGenerated")))
            throw new IOException("Could not create the QA generated-scene asset folder.");
        string folder = "Assets/QAGenerated/" + id;
        if (Directory.Exists(Path.Combine(generated, id)) || File.Exists(Path.Combine(generated, id)))
            throw new IOException("The fresh QA scene folder already exists.");
        if (string.IsNullOrEmpty(AssetDatabase.CreateFolder("Assets/QAGenerated", id)))
            throw new IOException("Could not create the unique QA launch scene folder.");
        string path = folder + "/AP01Launch.unity";
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,
            Application.isBatchMode ? NewSceneMode.Single : NewSceneMode.Additive);
        try
        {
            if (!scene.IsValid()) throw new InvalidOperationException("Could not create the QA launch scene.");
            var host = new GameObject("QA launch");
            SceneManager.MoveGameObjectToScene(host, scene);
            host.AddComponent<AP01QaLaunchScene>();
            if (!EditorSceneManager.SaveScene(scene, path)) throw new IOException("Could not save the generated QA launch scene.");
            return path;
        }
        finally
        {
            if (!Application.isBatchMode)
            {
                if (original.IsValid() && original.isLoaded) SceneManager.SetActiveScene(original);
                if (scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
#endif
