# Panda UI R11 실행 결과

- 프로젝트: `Panda_Restaurant`
- feature: `unity.uiux.panda.067`
- correlation_id: `359b7c60-68b9-4e5b-a723-49c55c586a58`
- feature_run_id: `09e95ae5-3d1c-4f96-ae27-1151149b0d97`
- 시작/종료 HEAD: `80e83569f9ef8cf4adb10f0d0b91465402e7c3a9` / 동일, 미커밋 작업
- 상태: **부분 완료**. 제품 코드와 EditMode/Prefab 메모리 검증은 완료했으나 실제 Stage1 GameView Play와 UI01~03 화면 캡처는 R5 `GamerId` 복원 결함 때문에 실행하지 않았다.

## 적용

- UI05: 마지막 짧은 구간을 별도 페이지 앵커로 계산해 `7 -> 6` 역이동을 구현했고, 이동 계산과 표시점 계산을 동일 함수로 통일했다. 폭 0, 폭만 변경, 0/6점, 슬롯 재사용, 20회 재진입을 검증했다.
- UI01: `book.tipPerMinute` 키와 한국어 안전 문자열을 적용했다. Stage1 Scene 저장 금지로 3개 Scene 인스턴스에 `_minuteCaption` 직렬화 참조를 기록하지 않았고, 명시 필드가 있으면 우선하며 정확히 1개인 `Per minutes` TMP만 허용하는 안전 탐색을 사용한다.
- UI02: 가구명 오른쪽 여백 3, 관리 수익 4개 오른쪽 여백 4, 긴 숫자 자동 맞춤과 줄바꿈 금지를 적용했다.
- UI03: `Percent Bar` RectTransform을 Prefab에 명시 연결하고 높이를 30.272에서 35.11552 Canvas 단위로 한 번만 조정했다. 숨김 완료 후 실제 설명이 stale한 경우 1회 복원하는 캐시 유효성 검사를 추가했다.
- UI04: 사업권 안내 fileID `2200041~2200083`만 수정했다. 티켓/도움말/갱신/주의/상태 Y는 `164/100/55/-5/-78`, 상태는 시작 가능 시 `#1F6256`이다.
- QA: R11/R4/Refresh/Deferred 필터와 5개 해상도 메모리 증거 실행 경로를 기존 원본 검증 브리지에 추가했다.

## 검증

- Unity 6000.0.16f1 Android 컴파일: 최종 PASS. Unity RSP에 `UNITY_ANDROID` 확인.
- R11: 8/8 PASS. 최초 1건은 비활성 메모리 객체에 `SendMessage`를 쓴 테스트 원인으로, 반영과 무관한 호출을 Reflection 직접 호출로 수정 후 재통과했다.
- PandaUiR4: 9/9 PASS.
- 재료·표시점·주문/포장 핫패스: 250/250 PASS, 워크스페이스 불변.
- UI Refresh: 21/21 PASS.
- Deferred Refresh: 최초 5/6, 숨김 Challenge stale 설명 1건 재현 후 수정; 최종 6/6 PASS.
- 입장 집중: 173/175 PASS, 2건은 수정하지 않은 `PopupStorePhasePreviewView.prefab`와 `PopupStorePhaseRewardView.prefab`의 바이트 고정 검증이다. 광범위 `run-entry`는 2438/2467 PASS, 29건은 기존 자산 해시·좌표·최신 Entry 계약의 불일치다.
- 메모리 RenderTexture: 5해상도 × 6상태 = 30 PNG, 180 layout 행 PASS. 워크스페이스 불변. 이것은 실제 GameView/Stage1 Play가 아니다.

## 증거 구분

- `before/`: 인계 ZIP의 `BASELINE / CONCEPT` 비교 이미지. 실제 R11 수정 전 캡처로 표기하지 않는다.
- `video/CONCEPT-Panda_UI_R11.mp4`: 인계 시안. 마지막 6초는 계산 시뮬레이션이다.
- `after/`: 원본 Popup Prefab의 EditMode 메모리 렌더. UI04/05 실제 상태만 포함한다.
- UI05 `material-last`와 `material-previous`는 버튼 `Invoke` 결과이며 사용자 입력은 아니다.
- 실제 GameView, 사용자 조작, UI01~03 화면, UI05 정상속도 GameView MP4, Android 기기/프로파일러: **NOT_RUN**.

## 위험과 제한

- R5 QA가 `UserInfo.SetGamerId("ORIGINAL-MANUAL-MEMORY")`를 남겼다는 기존 복원 결함 때문에 실제 Play는 시작하지 않았다. 계정 상태는 초기화하지 않았다.
- Scene 직렬화/저장 금지로 UI01의 3개 Scene 인스턴스에 Inspector 참조를 저장하지 못했다. 런타임은 모호성·소속 검사를 수행하지만 실제 Inspector 연결 확인은 사용자가 다음 Scene 저장 허용 후 필요하다.
- `PopupStorePhasePreviewView.prefab`, `PopupStorePhaseRewardView.prefab`와 R10 자산 해시/좌표 고정 실패는 R11 대상 파일과 직접 관련되지 않으므로 수정하지 않았다.
- `local/`은 원시 시험 JSON과 입력 패치이며 공유 publish 후보가 아니다.

## Git

- stage/commit/push/branch 변경 없음.
- 적용 파일: 12개 수정.
- `git diff --check` PASS. Unity 관련 기존 LF/CRLF 안내 1건은 오류가 아니며 해당 파일은 수정되지 않았다.
- 상세 기록: `%LOCALAPPDATA%\CopilotUsageTracker\reports\20261229T132203857Z-d53ef89e-79d3-4de9-937a-b4dde68fdbf7.json`
- 실제 모델·노력·크레딧 원장은 런타임에서 제공되지 않아 `Unknown/Unmeasured`로 기록했다. 추천은 `mai-code-2 / xhigh / Precision / Director First`다.

