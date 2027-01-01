# Panda UI R13.2 전체 UI 검사 결과

- 프로젝트: `Panda_Restaurant`
- correlation_id: `1a343efb-21f5-4ce4-a4b3-e5644069dffc`
- feature_run_id: `09e95ae5-3d1c-4f96-ae27-1151149b0d97`
- 시작 HEAD: `19198a0b48955edf92bb4635c87171cb892a4fad`
- 종료 HEAD: 동일, 미커밋 작업
- 상태: **부분 완료**. R13 확정 결함, Identity 복원, 관련 회귀, 5해상도 popup RT, 26개 실제 GameView 화면은 완료했다. 전체 215행과 5해상도 실제 GameView는 미완료다.

## 적용

- `UIPopupStore.prefab`: Next Grade Rect를 `(-110, 435) 500×32`, Track를 `(-110, 397) 565×40`로 조정했다. TMP 자동맞춤 `24~28`과 기존 HUD 참조/fileID를 유지했다.
- Box/Ribbon Panel Title 높이를 `33 -> 35`로 조정했다.
- `CustomerPartyStage1Preview`: 임시 Preview ID는 빈 ID일 때만 설치하고, 소유한 offline memory와 Backend owner가 정확히 일치할 때만 원래 빈 상태로 복원한다. 기존 ID·SDK가 있으면 시작을 거부한다.
- `FurnitureKitchenRefreshTests`: 실제 데이터 파일 종료 빈 행을 제품 CSV 파서와 동일하게 건너뛰도록 fixture만 수정했다. 예상 로그 삭제나 전역 무시는 하지 않았다.
- `PandaUiClearance13`/`PandaUiReview13`: grade 간격·중심, glyph/overflow, 투명 raycast, 정렬/크기 변화를 PNG와 동일 프레임 TSV로 수집한다.
- 확정 오탈자: Gacha 일반 도감의 `보유 갯수 -> 보유 개수`는 Scene 저장 없이 `_giveCountGroup`의 유일한 제목 TMP에서 런타임 교정했다. 설정 UserID 복사 완료 문구의 깨진 바이트도 수정했다.
- R12.1 Inspector 미영구 연결은 유지했다. Scene 저장은 하지 않았다.

## Identity 복원

- 정책 사례: 8/8 PASS.
- 실제 수동 Play 2회: 두 회차 모두 종료 후 `GamerId=false`, Backend owner=false, SDK/login=false, `CanStart=true`.
- 최종 workspace snapshot 비교: `workspaceComparable=true`, `workspaceUnchanged=true`.
- 수동 Play/AP·Session 회귀: 57/57 PASS.
- 초기 2회 자동 폴링 헬퍼는 Play domain reload에서 Editor update 구독을 잃어 소스에서 제거했다. 실제 두 회차 판정은 정상 Stop, Manager witness와 identity/workspace snapshot으로 기록했다.

## Gauge 및 popup

- R11 before 30/30: `FIX_REQUIRED`.
- R13 after 30/30: `PASS`.
- 대표 2000×1000 Gap: before `-4~-5px`, after `12~13px`; 중심 offset before `75.90px`, after `-0.60px`.
- 실제 GameView `P_PopupBusiness` trace1/trace8/final: `PASS gap=12px offset=-0.60px`.
- Clearance 6/6, Review 10/10, popup hotpaths 250/250, R11 8/8, R4 9/9.
- `details/grade-before|after-{1x,4x}.png`는 실제 RT/GameView crop이며 CONCEPT와 구별된다.

## 전체 UI 실제 GameView

- 2000×1000에서 R5 minimum 26/26 화면 `COMPLETE`, `restored=true`, SDK/login/ads/IAP false.
- 각 화면 6 PNG(0/1/4/7/8/final)와 trace1/trace8/final 간섭·details TSV를 생성했다.
- 실제 `Samples.csv`: 52 stable rows, 26 화면.
- `ReviewUI.compare` 종료값 2: 323 후보. 282 `TRANSPARENT_RAYCAST`, 29 `SHIFT_OR_RESIZE`, 6 SPACE, 4 EMPTY, 2 ZERO.
- PNG/TSV 대조 후 추가 확정 결함은 0건. SHIFT는 progress/Gacha animation, transparent raycast는 의도된 터치 영역으로 보류했다.
- Coverage 215행 중 26 `REVIEW`, 189 `NOT_RUN`이다. 5해상도 실제 GameView 전체는 수행하지 않았다.

## R12.1/R13 관련 회귀

- `FurnitureKitchenRefreshTests`: 10/10 PASS. 빈 terminal CSV 행은 실제 parser와 같은 종료 판정으로 fixture를 수정했다.
- R12 Detail 7/7, Recipe 6/6, Fairy 38/38, UI Refresh 21/21, R11 8/8, R4 9/9.
- 누적 판매량 영구 Inspector 연결은 Scene 저장 금지로 미영구 상태다. runtime exact-child discovery와 UIRefresh는 PASS다.

## 이미지 및 자산

- ImageReviewQueue 104/104 파일 존재, GUID 일치. 모두 REVIEW_ONLY/HOLD.
- 실행 화면의 asset path/GUID 연결 근거가 없으므로 이동 0, Quarantine 0, 삭제 0.
- `sameBytes`만으로 판정하지 않았다.
- UI02~05 상세 품질은 2000 GameView와 R11/R12 이전 검사에서 확인 범위만 유지하고 5해상도 전체 판정은 미완료다.

## 미실행과 제한

- 5해상도 실제 GameView 전체 26화면: NOT_RUN. 5해상도 30장은 메모리 RenderTexture다.
- 215행 전체 상태·언어·재진입 20회·복귀/입력 7열: NOT_RUN.
- Android device/profiler: NOT_RUN.
- 실제 after 동영상 3~8초: NOT_RUN. `Panda_UI_R13.mp4`는 CONCEPT다.
- 104개 이미지 이동/격리: HOLD. 실제 Canvas asset-path observation이 없고 공유/동적 참조가 남는다.
- 기능 PASS와 시안 일치 PASS는 분리 기록한다.

## Git

- 신규 GUID 5개, 중복 0건.
- Scene/Prefab fileID는 R13 patch 범위 외 변경 없음. 기존 참조와 GUID를 유지했다.
- stage/commit/push/branch 변경 없음.
- `git diff --check` PASS.
- 상세 Tracker JSON: `../local/20261229T161600328Z-87d531c7-9f57-4e09-8dfb-abbed33eac10.json`.
- 로컬 Tracker 원본도 `%LOCALAPPDATA%\CopilotUsageTracker\reports\20261229T161600328Z-87d531c7-9f57-4e09-8dfb-abbed33eac10.json`에 같은 JSON으로 저장했다.

