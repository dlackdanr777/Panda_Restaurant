# Panda Restaurant R16 UI Before capture recovery

- Correlation: `d4ea74e2-5c05-4980-8fb8-b50f244de10e`
- Current source: `014a5c2d2f67e30f7410b2e4441ab3f02bce2fa4`
- Environment: Unity 6000.0.16f1, original project, existing Editor

## Recovered work

- Restored `PerformanceVerification` album capture configuration support.
- Restored exact GameView fixed-resolution selection, temporary size ownership, original selection/zoom restoration, and failed-start rollback.
- Restored `PandaLocale.BeginPreview` isolation and capture filenames/CSV language columns.
- Fixed all old `UISettingUserId.Init(string, bool)` calls to the current one-argument API.

## Verification

- `git diff --check`: PASS.
- `dotnet build Assembly-CSharp-Editor.csproj --no-restore`: PASS, 0 errors.
- The previous CS0029/CS0176 `PerformanceVerification` errors are absent from the current source and the direct build.
- The active Unity Editor did not refresh its `Assembly-CSharp-Editor.dll` after the source recovery, so no new Play capture was accepted in this turn.

## Safety and scope

- No Scene, Prefab, resource, GUID, product runtime, account, SDK, ads, or payment data was changed.
- Existing `Temp/PerformanceVerification/capture-config.json` remains `2000x1000`, `ko`.
- No commit, branch creation, merge, push, or publication was attempted.

## Resume point

- A normal Unity `Assets > Refresh` must load the compiled source.
- Repeat `album-inspect`, then `album-core-before` at 2000x1000/ko.
- Continue only if `result.json` is `COMPLETE`, PNG dimensions and requested/rendered language match, and GameView/locale restoration is `true`.
