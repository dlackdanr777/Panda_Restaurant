# Panda UI R14 결과

- correlation_id: `db364d76-9eb2-475e-a127-27139defc931`
- feature_run_id: `09e95ae5-3d1c-4f96-ae27-1151149b0d97`
- 기준 HEAD: `29b92292772ed73b511d3909cb30a75bb45eebc5`
- 종료 HEAD: 동일, 제품 코드 15경로 미커밋
- 상태: **부분 완료**. R14의 가구·주방 빈 칸과 TYPE01 진행 오류, 일/주간 표시 오류는 수정했다. 2000×1000의 기존 26개 화면을 실제 Play에서 재검증했고, 17개 신규 화면·다른 해상도 172행·실기기·실제 after 영상은 미실행이다.

## 적용

- `UIImageAndImage`는 값 TMP 아래의 비교용 Image 두 개만 끈다. 값 부모, 제목, 세트 보너스와 좌표를 보존한다.
- `UIKitchenPreview`는 현재 효과 종류 그룹에만 값을 쓰고, 잠금 `???`도 그 그룹에만 표시한다.
- `ChallengeManager` TYPE01은 주방기구가 아니라 보유 가구 ID를 센다. TYPE02와 보상·조건·통신·저장 코드는 변경하지 않았다.
- 일간 10,000개, 주간 100,000개의 표시값은 천 단위로 정렬했고, 현재값이 999,999,999보다 크고 목표보다 큰 경우에만 기존 축약을 유지한다.
- CSV는 일간·주간 설명 각 1필드만 수정했다. 다른 필드는 원본과 동일하다.
- Scene/Prefab/폰트/Material/상용 자산 이동·삭제는 없다. 신규 Editor C#/meta 3쌍만 추가했다.

## 네 칸 전후

- R13.2 기준은 같은 2000×1000 실제 GameView 두 장이다. 패치 적용 후 원본을 되돌려 만든 Before가 아니며, 기준 파일을 과거 실제 증거로만 사용했다.
- Furniture score/effect crop: Before 각 1색, After 각각 287색. 실제 텍스트와 두 `DRAW_CANDIDATE`를 trace1/7/8/final에서 확인했다.
- Kitchen score/effect crop: Before 각 1색, After 261/342색. 실제 텍스트, 활성 effect group과 두 `DRAW_CANDIDATE`를 trace1/7/8/final에서 확인했다.
- 동일 조건의 1×/4× 전후는 `details/`에 있다. 선택값, 글리프, alpha, overflow, mask, 좌표 판정은 `required.tsv`로 보존했다.

## 도전과제

- TYPE01 판정은 0/2, 1/2, 2/2 소유 사례와 `BURNER01_01` 오분류 반례를 12건 fixture에 포함했고 전부 통과했다.
- `9,999 / 10,000`, `99,999 / 100,000`, `100,000 / 100,000`, `100,001 / 100,000`을 확인했다.
- 실제 2000×1000 도전과제 화면에서 `0 / 10,000`과 `0 / 100,000`이 잘리지 않으며 게이지 경계를 넘지 않았다.
- TYPE01 0/1/2의 실제 계정 UI 상태는 직접 열지 않았다. 공개 메서드가 실제 사용하는 동일 furniture ID helper fixture만 검증했다.
- Account stage asset은 정적 기준으로 첫 단계 `Seconds=22`, `TargetScore=200`임을 재확인했다. 실제 6단계 account Play는 실행하지 않았다.

## Unity 실측

- R14 `PandaStatDisplay14Tests` 6/6, `PandaChallengeDisplay14Tests` 12/12 PASS.
- 관련 R12/R13/Popup 회귀 415/415, Python audit 19/19, 최종 정상 실행 기준 총 452건 PASS.
- Unity Android define 제품 C# 빌드 0 오류/94 경고, Editor C# 빌드 0 오류/98 경고. 경고는 이번 변경의 컴파일 실패가 아니다.
- 실제 Stage1 GameView 2000×1000: views 6/6, core 16/16, floor 4/4, 총 26/26 `COMPLETE`.
- 세 Play 모두 `restored=true`, SDK/login/ads/IAP false, GamerId/Backend owner/dirty Scene false.
- 각 화면 0/1/4/7/8/final PNG 6장과 trace1/7/8/final TSV를 보존했다. 이번 현재 runId에서 총 156개 PNG를 생성했다.
- Furniture/Kitchen의 required 결과는 16/16 `DRAW_CANDIDATE`, 비활성 비교 기호·빈 칸·wrong effect group 후보는 0건이다.

## 전체 UI 감사

- `Audit14.py` 계획은 215행 그대로 유지했다. 26행은 2000×1000 `REVIEW`, 189행은 `NOT_RUN`이다.
- R14 직접 검토 대상 6화면의 layout/overlap/copy/dynamicText/dynamicUI/style 36축은 PASS 근거가 있다. input은 실제 포인터가 없어 UNVERIFIED다.
- Collect14는 26개 trace7/8 쌍, Problems 0건, Furniture/Kitchen 픽셀 검사 4/4 `NONFLAT_REVIEW`.
- Audit14 최종 gate는 errors 0, exit 2, 215 outstanding이다. 미승인을 모두 통과로 바꾸지 않았다.
- context TSV의 5지점은 Raycast 후보 5,433건이며 실제 사용자 입력 판정이 아니다. Intercept/outside/visibility candidate는 PNG와 context로 별도 보류했다.

## 미실행

- 17개 FIRST 화면: Login/Payment/Reward/Session 등 안전한 기존 오프라인 진입이 없어 `NOT_RUN`.
- 172개 다른 해상도 행: 기존 26화면 앨범은 실제 2000×1000만 지원해 `NOT_RUN`. Popup 전용 기존 4해상도 캡처를 전체 26화면으로 확대하지 않았다.
- 20회 실제 reopen, 5점 사용자 입력, narrow overflow 반복: `NOT_RUN`.
- TYPE01 actual 0/1/2 account UI와 account 6단계: `NOT_RUN`.
- Android device/profiler와 실제 3~8초 after video: `NOT_RUN`. HTML/CONCEPT는 실제 실행 증거가 아니다.

## 기록과 Git

- 신규 GUID 3개, 전역 충돌 0건. `.meta`는 C#와 함께 추가했다.
- ZIP 13개 SHA, PNG 헤더/크기, CSV/JSON, GUID, `git diff --check`를 검증했다.
- 상세 Tracker JSON: `../local/20261230T041531046Z-f0e16b76-e695-4cc8-88b9-ff8c9516bffd.json`. 로컬 수집 경로에도 동일 JSON을 저장했다.
- stage/commit/push/branch 변경 없음. 사용자 Scene을 저장하거나 다른 사람 파일을 덮어쓰지 않았다.
- 확인된 제품 결함 잔여는 0건이다. 남은 항목은 검증 범위와 실기기 미실행이다.

