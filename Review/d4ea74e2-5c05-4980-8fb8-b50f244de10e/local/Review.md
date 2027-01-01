# Panda Restaurant R16 UI Before capture recovery

- Correlation: `d4ea74e2-5c05-4980-8fb8-b50f244de10e`
- Previous recovery source: `dec944674fc645e34c2de059514c76172d27ee10`
- Environment: Unity 6000.0.16f1, original project, existing Editor

## Recovered work

- Restored `PerformanceVerification` album capture configuration support.
- Restored exact GameView fixed-resolution selection, temporary size ownership, original selection/zoom restoration, and failed-start rollback.
- Restored `PandaLocale.BeginPreview` isolation and capture filenames/CSV language columns.
- Fixed all old `UISettingUserId.Init(string, bool)` calls to the current one-argument API.
- Added automatic staging from completed album PNGs to `Review/d4ea74e2-5c05-4980-8fb8-b50f244de10e/publish/before|after`.
- Added PNG-only validation, per-file 100,000,000-byte limit, actual IHDR dimension checks, SHA-256 manifest, and GitHub Review links.
- Added `Tools/QA/publish-r16-ui-evidence.ps1`; `-Push` uses a temporary Git index and publishes only the task's `publish/` path to the dedicated QA branch.

## Verification

- `git diff --check`: PASS.
- `dotnet build Assembly-CSharp-Editor.csproj --no-restore`: PASS, 0 errors.
- Publish PowerShell parser: PASS.
- Publish dry path without captures: PASS as safe `PUBLISH_PENDING`; no branch or commit was created.
- The previous CS0029/CS0176 `PerformanceVerification` errors are absent from the current source and the direct build.
- The active Unity Editor did not refresh its `Assembly-CSharp-Editor.dll` after the source recovery, so no new Play capture was accepted in this turn.
- No `publish/manifest.csv` exists yet, so the dedicated GitHub branch was not created or updated.

## Safety and scope

- No Scene, Prefab, resource, GUID, product runtime, account, SDK, ads, or payment data was changed.
- Existing `Temp/PerformanceVerification/capture-config.json` remains `2000x1000`, `ko`.
- No commit, branch creation, merge, push, or publication was attempted.
- The previous recovery was committed by the current branch owner as `dec944674fc645e34c2de059514c76172d27ee10`.
- This follow-up changes no user branch and performs no commit/push by itself.

## Resume point

- A normal Unity `Assets > Refresh` must load the compiled source.
- Repeat `album-inspect`, then `album-core-before` at 2000x1000/ko.
- Continue only if `result.json` is `COMPLETE`, PNG dimensions and requested/rendered language match, and GameView/locale restoration is `true`.
- After a capture completes, the Editor stages the actual PNGs under `publish/`; run `Tools/QA/publish-r16-ui-evidence.ps1 -Push` to publish only that evidence folder.
