# Panda UI R2~R4 적용 인계

- 상태: 부분 완료. 입력 `Panda_UI_R234.zip`의 11개 파일 체크섬과 패치 SHA-256을 확인했고, 01~11단계를 순서대로 원본에 적용했다. 25경로는 모두 `DONE`, `git diff --check`는 통과했다.
- 실제 수정 범위: 패키지 대상 25경로(21개 수정, 4개 신규 파일)만 적용했다. Scene, Prefab, 리소스, 기존 GUID, SDK, 빌드 설정, 가격·무료 여부·결제수단·가챠 확률은 변경하지 않았다. 전체 점검 범위는 106개 정적 UI 계획, 기존 48개 `ui-refresh`, 별도 9사례 `PandaUiR4Tests`, Editor/Android 조건부 컴파일, Play 앨범이다.
- Git 기준: 시작·종료 HEAD `e1bfc794370262d1a09f84fc45eaf482975c8286`, `main`, `origin/main` 동일, commit/stage/push/branch 변경 없음. 사용자 작업은 시작 시 폰트 자산 2개와 `ProjectSettings/ProjectSettings.asset`에 있었고 최종에는 작업 트리에 남지 않았으며, 이 실행의 패치 대상은 아니었다.
- 정적 검증: 신규 2개 C# 파일을 외부 MSBuild targets로 주입한 Unity 6000.0.16f1/Android define 컴파일은 오류 0, 경고 192로 성공했다. 신규 `.meta` GUID 충돌 0건, 동일 클래스 0건, 정적 UI 계획 106페이지/3,724노드/중복 ID 0건이다.
- 현재 Editor 제한: 원본 소스는 2026-12-28T09:58:46Z에 기록됐지만 `Library/ScriptAssemblies`의 Editor/Runtime DLL은 2026-12-26T18:40Z 이후 갱신되지 않았다. 기존 Unity Editor가 새 소스를 로드하지 않았으므로 `ui-refresh` 45 PASS / 3 FAIL 결과는 변경 전 DLL 기준이며, 새 코드의 최종 판정으로 사용하지 않는다.
- `StaffAiShutdownTests` 3개 실패는 `UIChallengeTab.OnUpdateEvent`를 찾지 못한 기존 어셈블리 실행이다. 패치 소스는 이미 `OnPercentUpdated`와 정확히 1개 구독 검증으로 갱신됐지만, 새 Editor 어셈블리에서 재시험하지 못했다. `PandaUiR4Tests` 9사례는 발견 가능한 소스로 컴파일했으나 실행 0건이다.
- 앨범: Before는 QA `BackendManager 객체가 남아 있습니다. 격리 초기화 조건이 아닙니다.` 거절로 시작하지 않았고, 허용된 역사적 Before ZIP도 프로젝트에서 사라져 대안이 불가했다. After와 `pack`도 Play 안전 선행 조건과 Before가 없으므로 실행하지 않았다. PNG가 포함된 최종 ZIP은 생성하지 않았다.
- 정적 누락: 과거 인계의 정적 95장/누락 11개는 기록으로 확인했지만 원본 ZIP이 없어 11개 ID를 파일 단위로 대조할 수 없다. 현재 106개 레시피에서 기하·활성도 기반 후보 10개만 식별했으며, 이를 과거 11개와 동일하다고 판정하지 않는다.
- 안전: 모든 검사는 Play 종료, 단일 Scene, dirty 0, SDK 초기화/로그인/GamerId/계정 보호 false 상태에서 수행했다. 실계정, 저장, 광고, 결제, 추첨, 운영 서버, 가챠 실행은 하지 않았다. Editor Scene은 저장·교체하지 않았다.
- 필요한 다음 조치: 사용자 원본 Editor가 안전한 시점에 `Assets > Refresh`로 신규 C# 어셈블리를 1회 로드한 뒤, 25경로 `DONE` 상태를 유지한 채 `ui-refresh`, `PandaUiR4Tests`, 2000×1000 Before/After 앨범, `pack`을 재개해야 한다.
- 상세 기록: `20261228T101452364Z-16d36734-f408-4343-b355-e4b08d241e95.json` (Tracker 필수 키·JSON 파싱·correlation/history 연결 확인).
