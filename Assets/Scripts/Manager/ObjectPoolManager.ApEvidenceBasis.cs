#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

// Identity-only comparison against the explicitly recorded AP-01K source set
// and AP-01L observed package/settings files. Matching is not an approval:
// loaded code/source correspondence and complete lifecycle remain unproved.
public static class AP01EvidenceBasis
{
    private sealed class EvidenceFile
    {
        public readonly string Path, Hash;
        public EvidenceFile(string path, string hash) { Path = path; Hash = hash; }
    }
    [Serializable] public sealed class Assessment
    {
        public string BasisVersion, UnityVersion, LoadedAssembly, LoadedModuleId;
        public bool FilesMatch, LoadedSourceCorrespondenceVerified;
        public string[] ChangedOrUnavailable;
    }
    private static readonly EvidenceFile[] pinned = {
        new EvidenceFile("Assets/Editor/PandaRestaurant/QAMachine/AP01GoldLedger.cs", "7925BB28C8B7D1D91F0886090F25621E8A7CA4B020B5F2B53693AB8AD24CA677"),
        new EvidenceFile("Assets/Editor/PandaRestaurant/QAMachine/AP01RunController.cs", "4D3F1F040B399D1B8A5E13DF1424678A1C4C0A91CE435625AFFB09D782B8EFE0"),
        new EvidenceFile("Assets/Editor/PandaRestaurant/QAMachine/QAMachineWindow.cs", "ACB6618521D332891580C6502CE5C9A73C7719D07C28552029C61AC3C72E98CD"),
        new EvidenceFile("Assets/Editor/PandaRestaurant/StaffDataValidation/CustomerPartyStage1Preview.cs", "8197251D470976F27D47E367F9F607A43DAA23F6288C2CEA595B19E022D931C6"),
        new EvidenceFile("Assets/Scripts/Manager/ObjectPoolManager.ApOwnership.cs", "A5C5CE8057BE6CE73459C78B417D899559CCCF73AB5FF69928050D38518A629E"),
        new EvidenceFile("Assets/Scripts/Manager/ObjectPoolManager.cs", "5A9B1BFB37BD35D73E0BEB4C4069BF05066C8B30A6AF79E002478D243067B3A0"),
        new EvidenceFile("Assets/Scripts/NPC/Customer.cs", "E2D4EF60037191C3C469645D2FDF01AC1DB4AA30138E8C0A83B594181476886B"),
        new EvidenceFile("Assets/Scripts/NPC/NormalCustomer.cs", "0E861F0303D321E57FE1AD62E1A912933C8DD8289B23ADB3A0E0975DC3155C78"),
        new EvidenceFile("Assets/Scripts/Restaurant/DropCoinArea.cs", "BE8B7F4941205EE760952A71BA3E06F34D5F96702C1DDE2B73A2A1270A700232"),
        new EvidenceFile("Assets/Scripts/Staff/Staff.cs", "AA184704BB67A3C2887A13076DFE33AC4613C3CD5EF48A76CF7A16434C9CDCD4"),
        new EvidenceFile("Assets/Scripts/Table/TablePartyCompletion.cs", "205BAA3291DB2F57CEC00BFF4FDAF69B2AFFD358D962E968B49F4EB342E6E509"),
        new EvidenceFile("Assets/Scripts/Table/TablePartyInterruption.cs", "E3AD0C65964614F92165594D8735DAE3538819187FEFCB08D200B7C5D709D881"),
        new EvidenceFile("Assets/Scripts/Manager/ObjectPoolManager.ApActorCallbacks.cs", "11BEC9A08BAB2CAFC7C188D349F67385623F602BB08D3E5C45676E5A135D806C"),
        new EvidenceFile("Assets/Scripts/Manager/ObjectPoolManager.ApActors.cs", "BB94B0E4644FC301A2C2811963A7E205C62282021E623BCDE2579496AEC8586E"),
        new EvidenceFile("Assets/Scripts/Manager/ObjectPoolManager.ApAssetValidation.cs", "3825AC0655CEB237549D95699D4151432B17ADAFB8C68BD98F51128D270E73FA"),
        new EvidenceFile("Assets/Scripts/Manager/ObjectPoolManager.ApCleanup.cs", "846B4D48907A5CA4E30245BBF269125890B368398925AA79DC4E0FAD7D4A987E"),
        new EvidenceFile("Packages/manifest.json", "42F1D27ABAFC1FD7DA499B3A10554F7BA0CC7591E48278305D45CCEB3C156E91"),
        new EvidenceFile("Packages/packages-lock.json", "25464934388235B891B5FBFBE85BEA34B3FD05FC131A16901E721958E26BE7F2"),
        new EvidenceFile("ProjectSettings/ProjectVersion.txt", "AF02B993419996524F2D58CD29DF23FB5DF29C5D94CC2299DDDD6EFE66FBE326"),
        new EvidenceFile("ProjectSettings/ProjectSettings.asset", "75BCC21115E1473043319DA4D59BAD987A762114A5B208BDE6025152F36615C7"),
        new EvidenceFile("Assets/TheBackend/Plugins/Backend.dll", "B5188DDB3A5A7454632D4391C945409266B6ED16CB020A866ED81F857B39195C"),
        new EvidenceFile("Assets/TheBackend/Plugins/LitJSON.dll", "31D231A3C00BF225B3B8AC80EB42AAE80C729762B679F9059DADD066E3F80D67"),
    };
    // AP-01K did not contain these AP-01L source files. Their presence is
    // therefore an explicit basis change, never an automatic new approval.
    private static readonly string[] absentAtK = {
        "Assets/Scripts/Manager/ObjectPoolManager.ApEvidenceBasis.cs",
        "Assets/Scripts/Manager/ObjectPoolManager.ApGarbage.cs"
    };
    public static Assessment Inspect()
    {
        var changed = new List<string>();
        foreach (var item in pinned)
        {
            try
            {
                using (var file = File.OpenRead(item.Path))
                using (var sha = SHA256.Create())
                    if (!string.Equals(BitConverter.ToString(sha.ComputeHash(file)).Replace("-", ""), item.Hash, StringComparison.Ordinal))
                        changed.Add(item.Path);
            }
            catch (Exception) { changed.Add(item.Path + " (unavailable)"); }
        }
        foreach (var path in absentAtK)
            if (File.Exists(path)) changed.Add(path + " (new since AP-01K)");
        var module = typeof(AP01EvidenceBasis).Assembly.ManifestModule;
        return new Assessment {
            BasisVersion = "AP-01K-observed-sources_AP-01L-observed-settings-v1",
            UnityVersion = Application.unityVersion,
            LoadedAssembly = typeof(AP01EvidenceBasis).Assembly.FullName,
            LoadedModuleId = module.ModuleVersionId.ToString(),
            FilesMatch = changed.Count == 0 && !EditorApplication.isCompiling && !EditorApplication.isUpdating,
            // MVID records identity but alone cannot prove source/loaded-binary correspondence.
            LoadedSourceCorrespondenceVerified = false,
            ChangedOrUnavailable = changed.ToArray()
        };
    }
}
#endif
