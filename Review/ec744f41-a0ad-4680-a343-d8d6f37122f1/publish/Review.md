# Panda UI 전체 앨범

- 시작 HEAD: `dce558069aae741741b7a9ab413e2853d4c9ad44` (`main`, `origin/main` 동일). 기존 34경로와 `GachaItemData.CreateInstance`는 유지했다. 작업 트리의 Android Build Profile 사용자 변경은 수정하지 않았다.
- 입력: `Panda_UI_Album.zip` 9개 SHA-256 모두 일치. `Panda_UI_Album.patch` SHA-256 `2c9fa510cba55f9a4a3f4c89ce2e2f374103d8d027858e90ccb428a636c48b24`. Album의 12개 UI 섹션은 이전 Next의 12개 섹션과 바이트 단위 동일하여 재적용하지 않았다.
- 안전: 현재 진단 `isPlaying=false`, `isPaused=false`, compile/update false, SDK/login false, Backend owner/GamerId 없음, Session/Performance/Lifecycle false, PrefabStage/dirty scene false, TestRunner false, EditorAccountSafety false. 메모리 Play 6개 실행은 모두 `restored=true`, `offline=true`, SDK/login/ads/iap false였다.
- 캡처: Before 12장(Jane 1~4형 × first/half/full)과 After 133장(실제 Play 38장, Jane 12장 포함 + STATIC_PREVIEW 95장), 총 145 PNG. 현재 GameView 2000×1000. 1280×720/2400×1080/2160×1620은 사용자 창 자동 전환 근거가 없어 NOT_RUN.
- Jane: 새 4형 배경은 초상화·이름표·본문·다음 표시가 보이고 텍스트 경계 overflow/truncated 없음. Before J04에는 다음 커서가 원래 없었고 After에는 `JaneNext`가 보여 수정됐다.
- Gacha: 실제 캡처에서 데이터 104개·풀 14개는 정상이었지만 `ScrollRect.content.x=-358.07`로 슬롯이 viewport 밖이었다. X를 0으로 초기화했다. 최종 캡처는 content X 0, 첫 슬롯 중심 1713.65/1859.14, viewport 1635.70..1937.10이며 슬롯 8개가 실제 표시된다. 관련 EditMode 회귀는 PASS.
- 누락: album-core/views/floor/static의 true Before는 현재 UI 적용 전에 없으므로 `MISSING/AFTER_ONLY`. STATIC_PREVIEW 11개는 표시 가능한 Graphic이 없어 누락 기록. 모든 후속 실행은 기존 Floor3 가구 그룹 오류 로그 때문에 `PARTIAL`이지만 캡처·복원·보안은 성공했다.
- 검증: Editor/런타임 빌드 오류 0개. `ui-refresh` 48개 중 45개 PASS, 3개는 변경하지 않은 `StaffAiShutdownTests.UIChallengeTab.OnUpdateEvent` 시험 실패. Gacha X축 회귀 포함 UIRefresh 시험은 통과했다. scene witness 동일, dirty 0. `git diff --check` PASS.
- 산출물: `D:\unity\Panda_Restaurant\Logs\PandaUiAlbum\qa_bf921bffe4084104b6296c8363c55811\Panda_UI_Review.zip` (160개 파일, PNG 145장, CRC PASS, 60,613,712 bytes). 실제 계정/메일/로그/토큰/소스는 넣지 않았다.
- 미검증: Android 실기기 빌드·4개 추가 해상도·실계정/결제/광고/뽑기·동적 자연 진행은 NOT_RUN. 커밋/Push/stage 없음.
