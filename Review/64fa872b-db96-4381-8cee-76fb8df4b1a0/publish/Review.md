# Panda UI R5 Play 재검증

- 상태: 부분 완료. 입력 패키지 6개 파일은 SHA256SUMS와 일치했고, `R5_PlayOnly.patch`를 관찰기 파일 1개에만 적용했다. 제품 코드, Scene, Prefab, meta, SDK, 가격·경제·확률은 변경하지 않았다.
- 실제 Play: 현재 Game View 2000×1000에서 `album-views`, `album-floor`, `album-core` 26화면과 제인 J01~04를 총 4개 메모리 Play 세션으로 실행했다. 모두 `COMPLETE`, `offline=true`, `restored=true`, SDK/login/IAP/ads false, 9표본의 마지막 간격 0.99초 이상이다.
- 판정: 자동 26화면은 `PLAY_OK` 8, `EXPECTED` 10, `REVIEW` 8, `REPRODUCED` 0, `NOT_RUN` 0이다. 반복 `RECT_CLIP`은 Scroll/Mask 영역과 직접 화면 비교 결과 의도된 클리핑이다. `SHIFT`·`RESIZE`·`TEXT_FIT` 8화면은 sample 8/최종 PNG에 시각적 오류가 없지만 원인 식별 또는 별도 재현 근거가 부족해 제품 수정 대상으로 넘기지 않고 `REVIEW`로 남겼다.
- 별도 7개: 메일 관련 EditMode 18/18 PASS, 제인 J01~04 실제 Play 12장 PASS, 팝업 보상 원본 Prefab 메모리 렌더 38프레임 PASS(workspace unchanged)다. 레시피 미니게임, 아이템/직원 결과 상세, 상품 PaymentUI는 안전한 격리 Play 또는 정상 실행 러너가 없어 4개 `NOT_RUN`이다. 이는 Stage1 GameView Play가 아니므로 popup reward 및 mail은 `REVIEW`다.
- 회귀: `ui-refresh` 45/48, 실패 3건은 `StaffAiShutdownTests.UIChallengeTab.OnPercentUpdated`; `ui-deferred-refresh` 35/36, 실패 1건은 Challenge hidden binding. `gacha-errors`는 누락 타입, `payment-layout`과 `ui`는 “selected review fixtures contain no tests”, 통합 gacha capture는 Undo witness 5→6 변화로 실패했다. `PandaUiR4Tests` 9사례는 발견·컴파일되지만 실행 요청 경로가 없어 `NOT_RUN`이다.
- 복원: 최종 Editor는 Play/compiling/updating false, dirty false, 단일 Scene, SDK/login/backend owner false, 큐·`r5-play.flag` 없음이다. 그러나 Stage1 검수 코드가 `UserInfo.SetGamerId("ORIGINAL-MANUAL-MEMORY")`를 설정하고 종료 시 복원하지 않아 최종 `gamerIdPresent=true`가 남았다. Backend owner는 폐기됐고 real SDK는 없지만 QA 거절 원문이 `계정/메모리 검수 세션이 연결되어 있습니다`이므로 완전 복원이라고 판정하지 않는다. 임의 계정 초기화는 하지 않았다.
- 해상도: 2000×1000만 실제 실행했다. 1280×720, 1920×1080, 2400×1080, 2160×1620은 현재 기존 Game View 프리셋을 비대화형으로 선택하는 경로가 없어 `MANUAL_PENDING`이다. P01~03 Panda Page Observer도 Computer Use/수동 UI 조작 금지 범위로 `MANUAL_PENDING`이다.
- 산출물: `Logs/PandaUiAlbum/play5_2000x1000_before_c2d30eafef3d45ab9be5dcc1064f22b0/Play_Reviewed_LOCAL.zip`, 246개 항목, PNG 214장, 205,107,682 bytes, CRC PASS, SHA-256 `33E714DB1F4A34FD1E4493B31F4646DEE1D36A2F2EE2DDABCE3D968C29A595AC`. 원격 전송 없음.
- Git: 시작·종료 HEAD `4c7a5db7e3d9ec9a1ab10dcf2d4d1581abb0c5f8`, 변경은 관찰기 1파일뿐이며 `git diff --check`와 역방향 패치 검사 통과. stage/commit/push/branch 변경 없음.
- 상세 기록: `20261228T110448969Z-8a027931-1aa8-432b-9a7d-9dc9e8fa5e14.json` (17개 필수 키, JSON·CSV 파싱, correlation/history 검증).
