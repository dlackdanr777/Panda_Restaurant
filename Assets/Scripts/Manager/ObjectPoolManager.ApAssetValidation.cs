#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

// Read-only asset evidence. This never creates a pool, session or GameObject.
// AssetValid is deliberately narrower than executable approval.
public static class AP01PoolAssetValidator
{
    private sealed class Candidate
    {
        internal string Group, Key, Path, Guid, Hash, MetaHash;
        internal Type RequiredType;
        internal string[] Fields;
        internal Candidate(string group, string key, string guid, string hash, string metaHash, Type type, string fields)
        { Group = group; Key = key; Path = "Assets/Resources/" + key + ".prefab"; Guid = guid; Hash = hash; MetaHash = metaHash; RequiredType = type; Fields = fields.Length == 0 ? new string[0] : fields.Split(','); }
    }
    public sealed class Row
    {
        public string Group, FirstFailure;
        public int Candidates, BasicAssetsPassed;
        public bool BasicAssetChecksPass, SourceConfigurationMatches, ExecutableOwnershipReviewed;
    }
    private static readonly Candidate[] candidates = {
        new Candidate("StaffPooling", "ObjectPool/Staff/Staff", "579b9d86b578a2a49b1c2c8828fddbf3", "1B6E2439B8E20F1C5055A569224B4ECD658B80617313857273B94F272A29BB1F", "6EA58E6E9BC98B6854757156B690B66C993A8E2C909A6FE3269B580F5A6ADB41", typeof(Staff), "_animator,_moveObj,_spriteParent,_spriteRenderer,_skillEffect"),
        new Candidate("StaffPooling", "ObjectPool/Staff/Chef", "daaa4d9b5b74eac46871aa9c554ef383", "31C4B247E47790D00E765A9005061E1D64FDFCCC92329B75B183B6FB3851FF57", "3EDF9135B73EB5E4067A306F94D11CA647C8499DE4AD4302245ACBD6FF5EA965", typeof(StaffChef), "_animator,_moveObj,_spriteParent,_spriteRenderer,_skillEffect"),
        new Candidate("StaffPooling", "ObjectPool/Staff/Waiter", "079ad5e8e5bc44043a5d2095d4ea8362", "C2CCD10A0527CDD81A9D40BB2D909BF007636C94A0F8F6FE99AB9EA550CAB5C3", "898A021DDE931545A906A1063A72449149FC05553DCC7ABF7A6E052C7C0071C5", typeof(StaffWaiter), "_animator,_moveObj,_spriteParent,_spriteRenderer,_skillEffect"),
        new Candidate("StaffPooling", "ObjectPool/Staff/Cleaner", "9feb71f694a9cb046a2913e661eb13c7", "C445347D406CD85C6B795859ECD3BC003826E77EF7F7CA0006AF0E9F6B83C359", "A4763EA2F5CA071AD23F73874CFC0A33D61D758D18DD90F285E49A71B5DDE508", typeof(StaffCleaner), "_animator,_moveObj,_spriteParent,_spriteRenderer,_skillEffect"),
        new Candidate("StaffPooling", "ObjectPool/Staff/Marketer", "c03850457aba96944a7799f2452017e8", "54AD1D80F6D4ECBA2880491F089BF4A64D28827128FB7CE5854FB55DA6A46C47", "162EAA4CA65A191C6C76436A7865B9FE423613A5E1210180767A7427C3BEEB4A", typeof(StaffMarketer), "_animator,_moveObj,_spriteParent,_spriteRenderer,_skillEffect"),
        new Candidate("StaffPooling", "ObjectPool/Staff/Guard", "21c9316b99f07a144b08309d3b33ad04", "AC4EA63C6A7B652ECF536E401531C3CA08154393FEE0584269BCA2370B47B3D8", "1956360FBECCDE22C549B2CF94B73D2A60CDF0C5DCC30799B57608FEAE4A4353", typeof(StaffGuard), "_animator,_moveObj,_spriteParent,_spriteRenderer,_skillEffect"),
        new Candidate("CustomerPooling", "ObjectPool/NormalCustomer", "6ecbff7b78d95ca4eacca5f99da75325", "E6CA744C0A80672EDFB14F27BE1B76904CEF3D98CDB3B75C9669F80EE8F38B6F", "903949A2EE04CBA0ED9D28958302E873C4CB07F20990746D7D6E22615E3AE4D1", typeof(NormalCustomer), "_animator,_moveObj,_spriteParent,_spriteRenderer"),
        new Candidate("CustomerPooling", "ObjectPool/SpecialCustomer", "c5249805ce8f3a0499cf58182f055b4c", "E62A802EF71DCB490AD4759AEB3C334C7054F5FB009C05792CA70E2DD2C08498", "A637A740F4562B0E7F755388318D8C6D41FB580C2E76DD5AFD1A6111EB2D16CD", typeof(SpecialCustomer), "_animator,_moveObj,_spriteParent,_spriteRenderer"),
        new Candidate("CustomerPooling", "ObjectPool/GatecrasherCustomer", "d8a23dd092e035343bf920ee81fd796a", "5A86F96CED85F2A3AB1D6E738368D35A7AA32FBC71C150B78562BF5F5FAEA919", "C29C6428B83B311209E0B2640F3C61EFCC19E4420038DE3F55F470CC3177507D", typeof(GatecrasherCustomer), "_animator,_moveObj,_spriteParent,_spriteRenderer"),
        new Candidate("CoinPooling", "ObjectPool/Coin", "c5ec60f07e45f2e40b4d2449645367a6", "ADC9D358D19DF7ADEE91D1624C3A9CD9BFCE3379139211EDC0D22F06E776A9BD", "346F9BCBE1B407D1836A679AE88340584F177637DFF9E401CE34FECE9B1DD0BB", typeof(PointerDownSpriteRenderer), "_spriteRenderer"),
        new Candidate("UICoinPooling", "ObjectPool/UICoin", "a94716205209e984aa82687ab96e77be", "B3BB4183DB804126E8D2FEFF05B6BBBDE6643BF3258710EA3F3D8003CD12DA5C", "1D2BED9781D39EF7DEA00ADDF9918BEE5FBF8B8C9D2A226067D97F4ED6D946FB", typeof(RectTransform), ""),
        new Candidate("UIDiaPooling", "ObjectPool/UIDia", "bda83580428ca6f4eb5e74669679c375", "76E0359FE7787EAAF05AB7FBE88984F4C531C52469EEFF18A72F2AC7AD3FAD83", "F20BE93113D75EE47214497EE0D1912740CE276406100ED30FD050B85399DB14", typeof(RectTransform), ""),
        new Candidate("UIScorePooling", "ObjectPool/UIScore", "906eada142493964bb29e1c40f1198d4", "A86EA9770B79A853A7EB7356361A48423AF393155AC92E591ED30C7AE15CAA3E", "2236D66863165D8FBEE6928960EF303FC9CD65DF456BDE1B165708A9115FE6D2", typeof(RectTransform), ""),
        new Candidate("GarbagePooling", "ObjectPool/Garbage/Garbage", "f56b9461315a81e43a796b6b11bd74e8", "E3153AB41A18F8F866C79011703FD7BAE08EC327C4B7694C1F51BD22508DCC6E", "F2ED3E290FB113CC7DC4AA238D8B10B2539A5B09AEE3AF0CDFDEC11A7A599FD6", typeof(PointerDownSpriteRenderer), "_spriteRenderer"),
        new Candidate("TmpPooling", "ObjectPool/TMP", "85ee3bcd46d4e4c428a58696921709b9", "213040AB8B55A59A972A868D9F1E87E4F73DDFF190BA8B160690B42924DA2D02", "3FF08FA2CF6447E5EC762E2221E5AE509FFC55776E98B2BCAEB8B26A6309FA03", typeof(TMPro.TextMeshProUGUI), ""),
        new Candidate("UIEffectPooling", "ObjectPool/Effect/UIEffect1", "1b9b9308e7a33ce48aed71ceed578ab2", "1405F9561A02367409D05FBA0D03EFF9D3D0C358A82FEBD3B796D36C4995103F", "3932EF7CE8824DAAECE6B67525E64C50F2D449272E49A1496757C903F2DF24F7", typeof(UIParticleEffect), "_particleSystem"),
        new Candidate("UIEffectPooling", "ObjectPool/Effect/UIEffect2", "b9cc1486ef8135b479ee16b57ed5a0f3", "779EE9FB07B3B2683B5BA523FD599D4D08384E7200B13A1767DBB29D7BDC1799", "97773E864D3735F5971C68E5D571EBB3B4981ECB2075206ED1969068422F7B9C", typeof(UIParticleEffect), "_particleSystem"),
        new Candidate("UIEffectPooling", "ObjectPool/Effect/UIEffect3", "39d523225446c5e43b4a75df6f20b2ab", "DA09D8112A14C918AB5F0BF55C520E2A06A2F2885DD2FA7E9A1C3C35D81855F7", "288D5BAEC0CDFCA29B4D3F967CE77B25E3089A61FD56C9D4BAFDFF3BCF11EA41", typeof(UIParticleEffect), "_particleSystem"),
        new Candidate("SmokeParticlePooling", "ObjectPool/SmokeParticle", "b70aa437db6a71a4996da1ada9c90a60", "7F16B1F0D67D89A9107CDEAB0D061AE38ABBBC43B3753B91DDC848C9CF22CC24", "7C247E1CF0A83DEAC562C96B0C229AF35F8E3C3E43CDC4DD6BBA1195D6AF566A", typeof(SmokeParticle), "_particleSystem"),
        new Candidate("TouchEffectPooling", "ObjectPool/TouchEffect", "92d8cb818efa90a41805e35504af17c6", "30E526489D6734A96BB04B4468363478A38A8E50B68E76002E42C02ACCB84F64", "9F328BDB84839CF613EEDD90FB54738A1329DCAB2366AFCAA8C5BEA967BA06FE", typeof(TouchEffect), "_animator,_effectTransform"),
    };
    private static readonly string[] groups = { "StaffPooling", "CustomerPooling", "CoinPooling", "UICoinPooling", "UIDiaPooling", "UIScorePooling", "GarbagePooling", "TmpPooling", "UIEffectPooling", "SmokeParticlePooling", "TouchEffectPooling" };

    private static bool HashMatches(string path, string hash)
    {
        try { using (var input = File.OpenRead(path)) using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(input)).Replace("-", "") == hash; }
        catch (Exception) { return false; }
    }
    private static bool Check(Candidate c, out string reason, out int effectType)
    {
        effectType = -1;
        reason = "";
        if (!HashMatches(c.Path, c.Hash) || !HashMatches(c.Path + ".meta", c.MetaHash)
            || AssetDatabase.AssetPathToGUID(c.Path) != c.Guid) { reason = c.Key + ": asset identity changed or unavailable"; return false; }
        var obj = AssetDatabase.LoadAssetAtPath<GameObject>(c.Path);
        if (obj == null) { reason = c.Key + ": prefab unavailable"; return false; }
        Component[] parts = obj.GetComponentsInChildren<Component>(true);
        if (parts.Any(p => p == null)) { reason = c.Key + ": missing component"; return false; }
        var required = obj.GetComponent(c.RequiredType);
        if (required == null) { reason = c.Key + ": root component " + c.RequiredType.Name + " missing"; return false; }
        var serialized = new SerializedObject(required);
        foreach (var field in c.Fields)
        {
            var value = serialized.FindProperty(field);
            if (value == null || value.propertyType != SerializedPropertyType.ObjectReference || value.objectReferenceValue == null)
            { reason = c.Key + ": required reference " + field + " missing"; return false; }
        }
        if (required is UIParticleEffect effect) effectType = (int)effect.Type;
        return true;
    }
    // Basic checks do not establish safe callbacks, pool lifecycle, or operation
    // in the current session. No candidate is automatically approved here.
    public static Row[] InspectAll()
    {
        var result = new List<Row>();
        foreach (string group in groups)
        {
            var row = new Row { Group = group, SourceConfigurationMatches = false, ExecutableOwnershipReviewed = false };
            var effects = new HashSet<int>();
            foreach (var c in candidates.Where(x => x.Group == group))
            {
                row.Candidates++;
                try
                {
                    if (Check(c, out var reason, out var effect)) { row.BasicAssetsPassed++; if (effect >= 0) effects.Add(effect); }
                    else if (string.IsNullOrEmpty(row.FirstFailure)) row.FirstFailure = reason;
                }
                catch (Exception ex)
                {
                    if (string.IsNullOrEmpty(row.FirstFailure)) row.FirstFailure = c.Key + ": asset check unavailable (" + ex.GetType().Name + ")";
                }
            }
            if (group == "StaffPooling" && (int)EquipStaffType.Length != 6 && string.IsNullOrEmpty(row.FirstFailure)) row.FirstFailure = "staff slot count changed";
            if (group == "UIEffectPooling")
            {
                try
                {
                    var expected = new HashSet<string>(candidates.Where(x => x.Group == group).Select(x => x.Path), StringComparer.Ordinal);
                    var discovered = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Resources/ObjectPool/Effect" })
                        .Select(AssetDatabase.GUIDToAssetPath).ToArray();
                    if (discovered.Any(path => !expected.Contains(path)) && string.IsNullOrEmpty(row.FirstFailure))
                        row.FirstFailure = "UI effect resources changed; additional prefab requires review";
                }
                catch (Exception ex) { if (string.IsNullOrEmpty(row.FirstFailure)) row.FirstFailure = "UI effect resource list unavailable (" + ex.GetType().Name + ")"; }
                for (int i = 0; i < (int)UIEffectType.Length; i++)
                    if (!effects.Contains(i) && string.IsNullOrEmpty(row.FirstFailure)) row.FirstFailure = "UI effect slot missing: " + (UIEffectType)i;
            }
            row.BasicAssetChecksPass = row.Candidates > 0 && row.BasicAssetsPassed == row.Candidates && string.IsNullOrEmpty(row.FirstFailure);
            if (string.IsNullOrEmpty(row.FirstFailure)) row.FirstFailure = "source/configuration and complete lifecycle not yet approved";
            result.Add(row);
        }
        return result.ToArray();
    }
    // Explicit user-triggered Edit Mode evidence only. The ordinary approval
    // path continues to use InspectAll() and never writes an evidence file.
    [Serializable] private sealed class AssetEvidence
    {
        public string utc, unityVersion, limitation;
        public AP01EvidenceBasis.Assessment basis;
        public GroupEvidence[] groups;
        public PrefabEvidence[] prefabs;
    }
    [Serializable] private sealed class GroupEvidence
    {
        public string group, firstFailure;
        public int candidates, basicAssetsPassed;
        public bool basicAssetChecksPass, sourceConfigurationMatches, executableOwnershipReviewed;
    }
    [Serializable] private sealed class PrefabEvidence
    {
        public string group, key, path, expectedGuid, actualGuid, prefabSha256, metaSha256, unityDependencyHash;
        public bool basicPass;
        public string reason, requiredComponent, error;
        public int effectType = -1;
        public ObjectEvidence[] objects;
        public string[] requiredFields, assetDependencies, scriptableObjectDependencies;
    }
    [Serializable] private sealed class ObjectEvidence
    {
        public string path, nestedSourcePath;
        public ComponentEvidence[] components;
    }
    [Serializable] private sealed class ComponentEvidence
    {
        public string type, error;
        public bool missing;
        public ReferenceEvidence[] references;
    }
    [Serializable] private sealed class ReferenceEvidence
    {
        public string field, targetType, targetName, assetPath, assetGuid, localFileId;
        public bool isNull, missingReference;
    }
    public static string LastEvidencePath { get; private set; }
    public static string LastEvidenceError { get; private set; }

    private static string ComputeHash(string path)
    {
        try { using (var input = File.OpenRead(path)) using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(input)).Replace("-", ""); }
        catch (Exception ex) { return "unavailable:" + ex.GetType().Name; }
    }
    private static ObjectEvidence DescribeObject(Transform transform, string parentPath)
    {
        var go = transform.gameObject;
        string path = string.IsNullOrEmpty(parentPath) ? go.name : parentPath + "/" + go.name;
        var result = new ObjectEvidence { path = path, nestedSourcePath = "" };
        if (PrefabUtility.IsAnyPrefabInstanceRoot(go))
        {
            var source = PrefabUtility.GetCorrespondingObjectFromSource(go);
            if (source != null) result.nestedSourcePath = AssetDatabase.GetAssetPath(source);
        }
        var components = new List<ComponentEvidence>();
        foreach (var component in go.GetComponents<Component>())
        {
            var item = new ComponentEvidence { missing = component == null, type = component == null ? "missing" : component.GetType().FullName };
            var references = new List<ReferenceEvidence>();
            if (component != null)
            {
                try
                {
                    var property = new SerializedObject(component).GetIterator();
                    while (property.Next(true))
                    {
                        if (property.propertyType != SerializedPropertyType.ObjectReference) continue;
                        var value = property.objectReferenceValue;
                        string guid = "", fileId = "";
                        if (value != null && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value, out string actualGuid, out long actualId))
                        { guid = actualGuid; fileId = actualId.ToString(); }
                        references.Add(new ReferenceEvidence {
                            field = property.propertyPath, isNull = value == null,
                            missingReference = value == null && property.objectReferenceInstanceIDValue != 0,
                            targetType = value == null ? "" : value.GetType().FullName,
                            targetName = value == null ? "" : value.name, assetGuid = guid, localFileId = fileId,
                            assetPath = value == null ? "" : AssetDatabase.GetAssetPath(value) });
                    }
                }
                catch (Exception ex) { item.error = ex.GetType().Name; }
            }
            item.references = references.ToArray();
            components.Add(item);
        }
        result.components = components.ToArray();
        return result;
    }
    private static void DescribeHierarchy(Transform transform, string parentPath, List<ObjectEvidence> output)
    {
        var item = DescribeObject(transform, parentPath);
        output.Add(item);
        for (int i = 0; i < transform.childCount; i++) DescribeHierarchy(transform.GetChild(i), item.path, output);
    }
    private static PrefabEvidence DescribeCandidate(Candidate candidate)
    {
        var item = new PrefabEvidence { group = candidate.Group, key = candidate.Key, path = candidate.Path,
            expectedGuid = candidate.Guid, prefabSha256 = ComputeHash(candidate.Path), metaSha256 = ComputeHash(candidate.Path + ".meta"),
            requiredComponent = candidate.RequiredType.FullName, requiredFields = candidate.Fields };
        try
        {
            item.actualGuid = AssetDatabase.AssetPathToGUID(candidate.Path);
            item.unityDependencyHash = AssetDatabase.GetAssetDependencyHash(candidate.Path).ToString();
            item.basicPass = Check(candidate, out item.reason, out item.effectType);
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(candidate.Path);
            if (go != null)
            {
                var objects = new List<ObjectEvidence>();
                DescribeHierarchy(go.transform, "", objects);
                item.objects = objects.ToArray();
            }
            item.assetDependencies = AssetDatabase.GetDependencies(candidate.Path, true);
            item.scriptableObjectDependencies = item.assetDependencies.Where(path => {
                var type = AssetDatabase.GetMainAssetTypeAtPath(path);
                return type != null && typeof(ScriptableObject).IsAssignableFrom(type);
            }).ToArray();
        }
        catch (Exception ex) { item.error = ex.GetType().Name; }
        return item;
    }
    public static Row[] InspectAllAndRecord()
    {
        LastEvidencePath = null;
        LastEvidenceError = null;
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Edit Mode required");
        var rows = InspectAll();
        try
        {
            var evidence = new AssetEvidence {
                utc = DateTime.UtcNow.ToString("o"), unityVersion = Application.unityVersion,
                basis = AP01EvidenceBasis.Inspect(),
                limitation = "Read-only prefab inspection; no creation, execution or lifecycle approval. Per-object inspection errors remain unresolved.",
                groups = rows.Select(r => new GroupEvidence { group = r.Group, firstFailure = r.FirstFailure,
                    candidates = r.Candidates, basicAssetsPassed = r.BasicAssetsPassed, basicAssetChecksPass = r.BasicAssetChecksPass,
                    sourceConfigurationMatches = r.SourceConfigurationMatches, executableOwnershipReviewed = r.ExecutableOwnershipReviewed }).ToArray(),
                prefabs = candidates.Select(DescribeCandidate).ToArray()
            };
            string directory = Path.Combine("Logs", "QAMachineDevelopment", "AutoPlay", "AP-01L", "asset-inspections");
            Directory.CreateDirectory(directory);
            string file = Path.Combine(directory, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N") + ".json");
            using (var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            using (var writer = new StreamWriter(output, new System.Text.UTF8Encoding(false)))
                writer.Write(JsonUtility.ToJson(evidence, true));
            LastEvidencePath = Path.GetFullPath(file);
        }
        catch (Exception ex) { LastEvidenceError = ex.GetType().Name; }
        return rows;
    }
    public static bool IsPrefabCreationApproved(string key)
    {
        var c = candidates.FirstOrDefault(x => x.Key == key);
        if (c == null) return false;
        var group = InspectAll().FirstOrDefault(x => x.Group == c.Group);
        if (group == null || !group.BasicAssetChecksPass || !group.SourceConfigurationMatches || !group.ExecutableOwnershipReviewed)
            return false;
        // A future approval also needs the pinned source/configuration basis
        // and proof tying the loaded code to it; hash equality alone is not
        // that proof. No current path sets either approval flag.
        var basis = AP01EvidenceBasis.Inspect();
        return basis.FilesMatch && basis.LoadedSourceCorrespondenceVerified;
    }
}
#endif
