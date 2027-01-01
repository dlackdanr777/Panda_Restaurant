# Panda UI R15 결과

- correlation_id: `0fc6138c-5f47-465b-ad14-dee7926d8a00`
- feature_run_id: `09e95ae5-3d1c-4f96-ae27-1151149b0d97`
- 기준 HEAD: `ea5fa5c2a6e8aaa5c068083b08d39118ecd535cf`
- 종료 HEAD: 동일, 제품 코드 9경로 미커밋
- 상태: **부분 완료**. ID 조회 세션 경계·단일 완료·안전 표시/복사와 R14 값/icon 여백은 수정·검증했다. Settings/Login/SessionExpired 실제 15화면, 100다이아 지속성, QA Player 전체 빌드와 기기는 미실행/차단이다.

## ID 세션과 비동기 완료

- `FetchGamerIdAsync`는 request token을 시작 시 교체하고 `Interlocked`로 한 번만 완료한다.
- callback은 token, `canApply`, AccountInDate, authentication generation, live owner가 모두 현재일 때만 success/failure를 전달한다.
- 오래된 A 요청 뒤 새 B 요청, 실패 후 지연 성공, 성공 후 중복 실패는 두 번째 callback을 소비하지 않는다.
- `canApply == null`도 account/generation/owner 검사를 그대로 거치며, 유효한 세션의 빈 ID는 UI receipt를 남기지 않지만 현재 요청의 성공 완료 계약은 유지한다.
- ID/닉네임·email/account/error 본문은 로그에서 제거했다. 실제 계정·토큰·이메일은 출력하지 않았다.
- FirstLoadingScene의 기존 단일 조회와 loading flow는 유지했다. 조회 횟수를 늘리지 않았다.

## Settings 표시와 복사

- `UISetting`은 nickname/로그인안됨 문자열을 ID 소스로 전달하지 않고 `UISettingUserId`가 Backend receipt만 읽도록 했다.
- ID 없음/세션 불일치/QA는 복사 비활성이다. 일반 화면은 `ID 확인 불가`, QA Player 표시는 `QA`다.
- 복사는 bound ID, 화면 text, 현재 receipt가 모두 같은 비공백 값일 때만 1회 허용한다.
- Init은 기존 listener를 제거한 뒤 1개만 등록하고, 0.5초 폴링은 메모리 receipt만 읽는다. Google 인증·GetUserInfo를 호출하지 않는다.
- 실제 클립보드나 사용자 입력은 실행하지 않았다. fixture에서 유효 ID 1회 가능, fallback/stale 0회 조건을 확인했다.

## R14 화면 보완

- Furniture/Kitchen의 icon과 첫 글리프가 실제 GameView에서 연결된 R14 화면을 재현했다.
- `PandaUiPolish.AbsoluteValue`는 값 TMP의 왼쪽 margin만 Canvas scale 기준으로 추가해 화면상 약 3px 여백을 확보했다. Rect/폰트/비교 기호 숨김/세트 보너스는 유지했다.
- 첫 구현은 animation 중 lossyScale 0에 가까워 `OUTSIDE`로 실패했다. Canvas.scaleFactor로 수정해 같은 6화면을 재시험했다.
- 최종 실제 2000×1000에서 Furniture/Kitchen trace1/7/8/final required는 16/16 `DRAW_CANDIDATE`.
- Daily/Weekly 목표 150×18 영역은 완전한 빈 행 0개였고 R14 기준과 픽셀 차이가 없었다. `UIChallengeTabSlot` 보정은 불필요하다고 판단해 제품 변경을 남기지 않았다.
- TYPE01 0/2·1/2·2/2, 0/10,000, 99,999/100,000, 100,001/100,000은 R14 fixture와 기존 실제 화면에서 확인 범위를 나눴다. TYPE01 실제 account slot은 미실행이다.

## 검증

- R15 fixture: 인계 15건 + 단일 token/canApply/session 통합 4건 = 19/19 PASS.
- 기존 `GoogleDisplayCache` 4/4, `SessionExpiry` 7/7, R14 stats 6/6, R14 challenge 12/12, UI Refresh 21/21 PASS.
- 원본 Stage1 GameView: value album 6/6, core 16/16, 총 22개 화면 2000×1000 COMPLETE, 각각 종료 후 ID/SDK/owner/dirty Scene 복원 PASS.
- 일반 Android define C# 0 오류/94 경고, Editor C# 0 오류/98 경고.
- `PANDA_QA_PLAYER` Player 전체 빌드는 기존 AP/Tween 15개 오류로 BLOCKED이며 R15 경로 진단은 없다. QA Editor root는 0 오류다.

## 100다이아 및 미실행

- `REWARD_RISK_OPEN`: UI 순서는 ConfirmNewLink → 화면 갱신 → `AddDia(100)` → 완료 안내다.
- ConfirmNewLink는 재시작/logout 경로를 먼저 요청하고 온라인 LogOut은 save를 끈다. 서버 grant receipt, 계정별 idempotency, 재시작 잔액 복원 근거는 없다.
- 실제 지급·저장·잔액·네트워크는 실행하지 않았고, 로컬 지급을 앞으로 옮기거나 자동 재지급하지 않았다.
- Settings/Login/SessionExpired × 5해상도 15행은 안전한 자동 진입기가 없어 `NOT_RUN`이다.
- Settings 20회 실제 재진입, clipboard, 사용자 pointer, Android device/profiler, 6단계 account Play와 실제 login 보상 통합도 `NOT_RUN`이다.
- R15 전용 이미지·로그에는 실제 계정/이메일/ID를 포함하지 않았다.

## Git

- 제품 9경로: 인계 8경로 + 실제 R14 icon/value 여백 1경로.
- 신규 GUID 2개, 전역 충돌 0건. `PopupStoreVerificationRunner`와 R14 audit/encoding은 수정하지 않았다.
- `Check15.py` PACKAGE_OK, 최종 manual merge는 REVIEW_REQUIRED, reward risk는 REWARD_RISK_OPEN이다.
- 상세 Tracker JSON: `../local/20261230T050824911Z-f4d92a5c-a428-463e-8745-3d25fa863464.json`.
- Scene/Prefab/font/material 변경, stage/commit/push/업로드 없음. `git diff --check` PASS.

