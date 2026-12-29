# Panda UI R12 실행 결과

- 프로젝트: `Panda_Restaurant`
- correlation_id: `af8f5970-7e9f-4231-af76-ac06472567e8`
- feature_run_id: `09e95ae5-3d1c-4f96-ae27-1151149b0d97`
- 시작 HEAD: `5502dbbfee486a6a7feb407ac70834431d46e15b`
- 종료 HEAD: 동일, 미커밋 작업
- 상태: **부분 완료**. 제품 로직·EditMode 회귀·정적 이미지 검수는 완료했지만 실제 GameView/Play, 영구 Scene Inspector 연결, 자산 이동은 안전 근거 부족으로 미실행이다.

## 적용

- UI06 가구/주방: 장착 비교 화살표와 비교용 장착 조회를 제거했다. 값 그룹은 부모 `LayoutGroup`이 없을 때만 X를 중앙으로 이동하고, 기존 아이콘·Y·수치·소유/배치/해금/가격 경로를 유지한다.
- UI06 요정 도감: R11 `_minuteCaption` 로직을 그대로 유지했다. 실제 3개 Stage1 인스턴스에서 확인한 유일한 leaf `Arrow Image`만 숨기고, 일반 도감 효과 문구에서 다음 레벨 증가 괄호만 제거한다. 강화 미리보기·가챠·가챠 카드·충전 `+`는 기존 함수를 유지한다.
- UI01/02 레시피: 조리 시간을 `recipe.cook.seconds`로 현지화했고, 미니게임 시작 문구를 `recipe.cook.start`로 현지화했다. 선택된 레시피 ID의 타이머만 갱신하며 숨김·null·다른 ID는 조용히 건너뛴다.
- 레시피 제목: 실제 `UIRecipePreview` 컴포넌트는 Stage1 fileID `276378050`, 누적 판매량 제목 TMP는 `1565733534`다. Scene 저장 금지로 `_sellCountCaption` 영구 Inspector 참조는 추가하지 않았고, 동일 `UIImageAndText` 자식에서 정확히 1개인 `누적 판매량` TMP만 찾는다. 15에서 상한 19 TMP 단위로 자동 맞춤한다.
- 조리 시간 값은 가격 TMP의 자동맞춤 범위를 공유한다. 실제 authored fontSizeMax는 가격 35, 조리 26에서 조리 35로 갱신된다.
- R12 이미지 검수 메뉴와 `InspectUI.py` 실행 경로를 추가했다. EditMode direct-reference index는 2880개 참조 행을 생성했다.

## 검증

- Unity 6000.0.16f1 최종 컴파일 PASS, Android 조건. `PandaLocale.json` 파싱 PASS.
- `PandaUiDetail12Tests`: 7/7 PASS.
- `KimchiRecipeGuidanceTests`: 6/6 PASS.
- 요정 강화/Stage1: 38/38 PASS.
- `UIRefreshRegressionTests`: 21/21 PASS.
- R11 페이지: 8/8 PASS.
- PandaUiR4: 9/9 PASS.
- `FurnitureKitchenRefreshTests`: 제품 상태·배치·이벤트 9/10 PASS. 1건은 CSV 빈 ID에 대해 더 이상 출력되지 않는 기존 로그를 `LogAssert.Expect`하는 fixture 문제다. R12 제품 변경과 인과관계 없음.
- 이미지 인덱스: 2880 ref 행, inventory 700개. OBSERVED 0, REFERENCED 588, REVIEW_ONLY 104, HOLD 8, sameBytes 62, Pillow 지원.

## 이미지 폴더·품질 판정

- 이동 0, Quarantine 0, 영구 삭제 0.
- `reviewed.tsv`에는 헤더만 있고 검토 확정 행 0개다.
- 8개 HOLD는 Resources/Editor/Scenes 또는 직접 확정 불가 경로다.
- 104개 REVIEW_ONLY는 실행 화면 OBSERVED 근거가 없거나 다중/동적 사용처라 보류했다.
- UI 단독 결함으로 입증된 이미지 보정은 0개다. 확대/원본 누끼 판단은 실제 화면과 다중 사용처 증거 없이 수행하지 않았다.

## 증거 구분

- `before/CONCEPT-UI01~06.png`와 영상은 ZIP의 합성/검수 시안이다. 실제 현재 GameView 전후 캡처가 아니다.
- 실제 R12 GameView Play/사용자 입력/1×/4× 전후/짧은 재진입 영상: **NOT_RUN**.
- R5 `GamerId` 잔류 이력 때문에 안전한 격리 오프라인 Play를 시작하지 않았고, 계정·저장·광고·결제는 실행하지 않았다.

## 위험과 미완료

- Scene 저장 금지로 `_sellCountCaption`과 요정 `Arrow Image`의 영구 Inspector 참조를 추가하지 못했다. 런타임은 유일 후보·소속·leaf·Button 없는 조건을 검증해 안전 탐색한다. 영구 Inspector 연결은 미완료다.
- 실제 UI06 중심 오차 2px, 5해상도, 20회 장착 전환, 실제 캡처는 NOT_RUN이다.
- 700개 전체 UI 화질 검수 중 실제 화면 OBSERVED 수는 0이다. 정적 참고와 HOLD로만 남겼다.
- R10/기타 자산 이동은 수행하지 않았다.

## Git

- Scene, Prefab, `.meta` 기존 자산 참조, GUID 변경 없음. 신규 2개 파일 GUID는 중복 0건.
- stage/commit/push/branch 변경 없음.
- `git diff --check` PASS.
- 상세 기록: `%LOCALAPPDATA%\CopilotUsageTracker\reports\20261229T143103953Z-71eae60c-c0d1-4ac3-a44b-c7f5bd79ccb9.json`
- 실제 모델·노력·크레딧은 런타임에서 제공되지 않아 `Unknown/Unmeasured`로 기록했다. 추천은 `mai-code-2 / xhigh / Precision / Director First`다.

