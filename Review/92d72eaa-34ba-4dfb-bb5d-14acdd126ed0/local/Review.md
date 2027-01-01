# R20.2 Live partial review

- `test_live.py`: 10/10 PASS.
- `Apply20.py --check/apply/check`: READY 2, 2 WROTE, READY 0.
- Added only the Live changes to `PandaFinish20.cs` and `PerformanceVerification.cs`.
- Current Unity PID 30488 did not load the new bridge. One probe `c95cacc5511941fa9b63dd3f64866da1` expired with no reply and was not resent.
- Direct generated build initially omitted the new R20.2 sources. Temporary Compile Include validation compiled all actual new runtime/Editor sources with 0 errors, then generated projects were restored.
- Stage1, UI GachaItem Slot Prefab, R19 Slot patch and R19 3-star shader mask remain unchanged.
- No bind, save, reopen, Play, or capture was performed.
- External evidence/report: `D:\R20_2_Live_Evidence_92d72eaa-34ba-4dfb-bb5d-14acdd126ed0`, `D:\R20_2_Live_Report_92d72eaa-34ba-4dfb-bb5d-14acdd126ed0`.
- Tracker report: `%LOCALAPPDATA%\CopilotUsageTracker\reports\20270101T175239862Z-2c1936dd-6b55-4319-a09a-5b9896d59b1d.json`.
