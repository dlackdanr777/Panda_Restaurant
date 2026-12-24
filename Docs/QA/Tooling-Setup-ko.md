# 원본 프로젝트 QA 도구 설정

이 도구는 Unity Editor의 기존 통합 QA 시뮬레이터에 독립 QA Player 준비·실행·분석을 연결한다. 다른 개발자도 원본 저장소와 필요한 Unity 모듈을 받아 같은 화면을 사용한다. Player 실행 파일만 전달하면 Editor 화면까지 제공되는 구조는 아니다.

현재 권장 통합 빌드는 **a71838c8bec841318e20455decbaa470**이다(2026-12-23 실제 신규 상품 진단, 12-24 분석 UI 확인). 기존 ea4의 이식·사본 정리 완료 근거는 유지하며 아래 표에서 이번 직접 검증과 재사용 범위를 구분한다. 이 PC의 원본 위치는 `C:\Users\MOONAIN\Downloads\CookingProject01\Panda_Restaurant`다. 다른 PC에서는 체크아웃한 프로젝트의 같은 Tools 메뉴를 사용하며 이 절대경로를 설정에 복사하지 않는다. 소스를 수정하면 현재 원본으로 새 QA Player를 준비하고 새 빌드 ID의 검증 범위를 기록한다. 이전 빌드가 목록에 남아 있다는 이유로 최신 소스의 실행 결과로 취급하지 않는다.

## 설치 조건

- 프로젝트 Unity 버전: **6000.0.16f1**, Windows Standalone Build Support와 Mono 빌드 지원.
- Node.js **24.24.0**, PowerShell **7.7.0**. 현재 검토한 실행 파일의 SHA256은 `Tools/QA/toolchain-trust.json`에 기록돼 있다.
- Cecil은 현재 Unity 설치의 `Editor/Data/MonoBleedingEdge/lib/mono/gac/Mono.Cecil/0.11.1.0__0738eb9f132ed756/Mono.Cecil.dll`을 사용한다. 옛 QA 프로젝트나 Library에서 DLL을 복사하지 않는다.

도구 실행 파일을 PATH에서 찾을 수 있으면 추가 설정이 필요 없다. 설치 위치를 직접 지정하려면 `Tools/QA/developer-tools.example.json`을 참고해 로컬 `UserSettings/PandaRestaurantQATools.json`에 `node`, `powershell` 키로 각각 실행 파일의 절대경로를 입력한다. 이 로컬 파일은 공유 대상이 아니다. `PANDA_QA_NODE`, `PANDA_QA_PWSH` 환경변수도 같은 용도로 사용할 수 있으며 환경변수 → 로컬 파일 → PATH 순서로 찾는다.

경로를 바꾸어도 검토된 실행 파일 해시는 확인한다. 해시가 다른 버전을 선택하면 자동으로 신뢰하지 않고 중단한다. 다른 버전을 팀에서 사용하려면 `toolchain-trust.json`의 버전/해시를 명시적으로 검토해 갱신하고 해당 실행·분석 경로를 확인한다. Node는 Editor의 기존 이미지 핀도 함께 갱신해야 한다. 스크립트 및 분석 모듈의 핀을 제거해서 해결하지 않는다.

공유 도구는 `Tools/QA/runtime`, `Tools/QA/analysis`, `Tools/QA/build`에 있다. `Tools/QA/qa-project.json`은 현재 저장소의 통합 도구 표식이다. 개인 `.codex` 작업공간, 기존 QA 사본, 임시 컴파일 DLL을 실행 경로로 사용하지 않는다.

저장소 `.gitattributes`는 `Tools/QA/**`와 `Assets/QAResources/Resources/qa-psychology*.json`에 `-text`를 적용한다. 검토된 도구에는 LF·CRLF가 섞여 있고 모델 설정도 원본 바이트 해시를 확인하므로, Git이 줄바꿈을 자동 변환하지 않도록 한다. 이 규칙을 함께 공유해야 한다. 체크아웃 후 에디터의 자동 줄바꿈 변환으로 해당 파일을 다시 저장하면 무결성 검사가 차단할 수 있다.

## Editor에서 사용

아래 메뉴는 원본 Editor에서 직접 열어 확인했다. 분석 파일 선택창에서 최신 원본 통합 빌드의 결과를 선택하고 화면의 실행·빌드 ID를 확인한 뒤 내보내기까지 수행했다. 빌드와 실행별 확인 범위는 아래 통합 검증 기준을 함께 읽는다.

1. 이 원본 프로젝트를 지정 Unity 버전으로 열고, 변경 중인 Scene이 있다면 사용자가 직접 저장한다. QA 빌드는 dirty Scene이면 차단하며 사용자 Scene을 저장하거나 폐기하지 않는다.
2. **Tools → Panda Restaurant → QA Machine → 통합 QA 시뮬레이터**를 연다.
3. **자동 플레이** 영역의 **현재 원본으로 QA Player 준비**를 누른다. 같은 작업은 Tools 메뉴의 **현재 원본으로 QA Player 준비**에서도 실행할 수 있다.
4. 빌드는 새 GUID를 발급한다. 일반 전역 define은 바꾸지 않고 빌드 입력에 QA define을 전달한다. QA 회사/제품 identity는 빌드 동안만 사용한 뒤 복원한다. 사용자의 열린 Scene은 유지하며 빌드 입력인 QA launch Scene만 Additive로 작성해 저장하고 닫는다.
5. 준비가 끝나면 **사용 가능한 QA 빌드 목록 새로고침**에서 새 빌드를 선택하고 **QA 로컬 실행 · 검증 조건 적용**을 선택한다. 목표·성향·시간·횟수·시드와 슬롯 조건을 선택한다. 지원하지 않는 조합은 시작 전에 차단한다.
6. **독립 QA Player 시작**을 누른다. 요청 접수, 실제 Player 생성, 영업 진행, 종료·정리 결과는 서로 다른 기록으로 표시한다.
7. 중단할 때는 **현재 단일 실행 중단 요청 · 정리 후 종료** 또는 반복 실행 중단 버튼을 사용한다. 창의 Escape도 기존 중단 경로를 사용한다. 신호 전달을 실제 정리 완료로 해석하지 않는다.
8. 실행·수집이 끝나면 **최근 수집 회차 분석하기** 또는 **이 창의 묶음 실행 분석하기**를 사용한다. 이미 분석한 결과는 **개별 실행 분석 선택 (summary.json)**에서 해당 파일을 고른다. 파일 선택창을 닫은 뒤 표시된 **선택한 실행**, **게임 빌드 ID**, **선택한 분석 폴더**가 원하는 자료인지 확인한다.
9. **선택한 분석 CSV·JSON 내보내기**를 누르면 프로젝트 `QAExports/analysis-<고유값>`에 새 폴더를 만든다. 원래 분석은 변경하지 않는다. 출력 개수는 선택한 분석의 실제 CSV·JSON에 따라 달라지며 HTML까지 내보낸다는 뜻은 아니다.

일반 V1 기능 검사·경제·성장 준비·실행 기록 기능은 기존 창에서 계속 사용한다. 독립 Player 실행을 Editor Play 모드 자동 플레이로 바꾸지 않는다. 실제 운영 계정·서버·광고·결제로 서비스 경계를 시험하지 않는다.

## 처음 실행할 때의 조건

짧은 성장 관찰은 **성장 플레이**, **효율 투자형**, 목표 **우든 클래식 테이블02 (TABLE01_02)**를 선택한 뒤 **선택한 성향의 검증 조건 채우기 · 1분 / 1회 / 새 계정**을 사용한다. 시드 20261215, 1분, 1회, 불러오기·저장 없음으로 채워진다. 동적 심리는 처음에는 OFF·기본·계속 관찰을 사용한다. 화면에서 최종 조건과 선택한 빌드 ID를 다시 확인하고 시작한다.

여기서 1분은 Stage1이 준비된 뒤 성장 플레이를 관찰하는 시간이다. 게임 준비와 종료·수집 시간이 더해지므로 버튼을 누른 뒤 1분 만에 창이 닫힌다는 뜻이 아니다. 수거·구매 등은 게임이 실제로 허용한 후보에서 선택하며, 짧은 실행에서 모든 행동이 반드시 발생하지는 않는다.

실행 요청이 접수돼도 실제 Player 생성 전일 수 있다. **실행 완료 (COMPLETE)**는 실행 관리와 결과 수집이 끝났다는 의미다. 원 Player의 **판정 보류 (INCONCLUSIVE)**, 개별 검사 결과, 성장 목표 달성 여부는 따로 확인한다. 오류 0개 표시도 미실행·자료 부족·미지원 검사를 합격으로 바꾸지 않는다.

다른 실행이 끝났는데 창에 이전 잠금 표시가 남아 있으면 **실행 상태·잠금 다시 확인 (읽기 전용)**을 누른다. 기존 실행 기록과 배타적 잠금을 다시 확인할 뿐 예약 파일을 삭제하지 않는다. 실제 작업이 남아 있거나 현재 상태를 확인할 수 없으면 계속 차단한다. 이 버튼으로 실행 중인 작업을 종료하거나 미확정 과거 정리를 성공으로 바꾸지 않는다.

이 버튼은 실제 외부 실행이 진행 중일 때 차단을 유지했고, 그 실행의 종료·Job 비움·예약 해제가 확인된 뒤 같은 Editor에서 **현재 공유 자원 점유 없음 · 이전 게임 판정 별도**로 갱신됐다. 이어 빌드 목록 새로고침에서 ea4 빌드가 표시되는 것을 확인했다.

## 슬롯과 이전 자료

공개 슬롯은 1~3이다. **기존 슬롯 저장 제안 확인**에서 현재 슬롯의 빌드·실행·저장 내용을 읽고 선택한다. 슬롯에 표시된 잔액과 직원 상태는 그 저장본의 값이며 영구 고정된 시작값이 아니다. 저장하지 않은 추가 영업 잔액을 다음 불러오기의 기대값으로 사용하지 않는다.

불러오기는 저장한 빌드의 호환성·내용 검사를 통과해야 한다. 이전 개발 사본에서 이관한 슬롯이 있다는 사실만으로 새 통합 빌드에서 호환된다고 안내하지 않는다. 기존 슬롯이 있는 곳에 새 실행을 저장하면 확인 대기 제안으로 보존되며, 사용자가 취소하거나 명시적으로 교체한다. 자동으로 세 슬롯을 덮어쓰지 않는다.

이번 통합의 저장 검증은 공개 슬롯을 바꾸지 않고 검증 전용 scope에서 실제 저장한 뒤 새 Player로 불러왔다. 준비 직후의 UNKNOWN과 Stage 준비 후의 일치 결과는 구분한다. 선언한 Stage 59항목과 별도 직원 11항목 범위이며 전체 게임 메모리 복원을 뜻하지 않는다.

## 파일과 결과 위치

| 경로 | 내용 | 공유 구분 |
|---|---|---|
| `Assets/Scripts/AutoPlay`, 필요한 게임 연결 변경 | 공통 실행·관측·연결부 및 QA 전용 runtime | 소스·메타 공유 |
| `Assets/Editor/PandaRestaurant/QAMachine` | 기존 창, QA 빌드·실행·분석 도구 | 소스·메타 공유 |
| `Assets/QAResources/Resources` | 기본 심리 설정, 명시 진단 설정 | 설정·메타 공유 |
| `Tools/QA` | 실행기·분석기·빌드 스크립트와 입력, 무결성 기준 | 공유 |
| `Docs/QA` | 설정·사용 문서 | 공유 |
| `QABuilds/<buildId>` | 준비한 QA Player 전체, build-result·manifest·선택 소스 identity | 로컬 출력 |
| `QARuns/<runId>` | 실제 실행 요청·로그·이벤트·수집·종료 기록 | 로컬 출력 |
| `QARuns/evidence/sequential-<requestId>` | 공유 관리자 요청·계획·회차 요약·해제 기록 | 로컬 출력 |
| `QARuns/evidence/ui-analysis-*` 등 | 명시 결과 분석과 분석 실행 영수증 | 로컬 출력 |
| `QASlots` | 공개 슬롯 3개, history, pending | 로컬 사용자 자료 |
| `QASlots/verification/<scopeId>` | 같은 정상 저장 경로를 쓰는 명시 검증 전용 슬롯 | 로컬 검증 자료 |
| `QAExports`, `QADiagnosticBuilds`, `QAFixtureBuilds`, `QASmokeRuns`, `QAArchive` | 내보내기·진단·검증·이관 자료 | 로컬 출력 |

현재 실행의 소유권은 기존 `QARuns/launch.lock`, `active-run.json`, `active-batch.json`과 불변 요청으로 관리한다. 기록이 있다고 프로세스를 새로 소유하거나 PID를 다시 열지 않는다. 실행·복구 예약이 남으면 기록을 보존하고 새 실행을 차단한다.

## 명시 빌드 호출

자동화에서 필요한 경우 `Tools/QA/build/invoke-qa-unity-build.ps1`에 현재 설치의 Unity.exe 경로를 `-UnityExe`로 지정한다. `-VerifyNormalScripts`를 더하면 QA define 없는 일반 Windows 스크립트 컴파일을 먼저 기록한 뒤 QA Player를 준비한다. 첫 통합 검증에 이 옵션을 사용할 수 있다. 일반 메뉴 빌드가 매번 일반 스크립트 전체 검증을 추가 수행하지는 않는다.

호출기는 현재 원본 경로를 유도하고 지정 프로젝트로 batch Unity를 한 번 생성한다. 고유 로그·원래 process handle/PID/start·실행 파일 identity·종료 코드와 설정 해시 전후를 기록한다. 시간 초과 시 Unity를 임의 종료하지 않고 해당 소유 기록을 남긴다. 원본을 다른 Editor에서 사용 중이라 Unity가 거절하면 그 결과를 확인하고 사용자가 열린 Editor와 Scene을 정리한 후 다시 실행한다.

빌드 출력의 `selected-source-inputs.json`은 명시된 Scripts C#·메타, AP01 Editor·창 C#·메타, QA 설정, Tools/QA 및 지정 프로젝트/패키지 설정의 바이트 identity다. 모든 게임 자산과 native 입력까지 같은 내용임을 보장하는 전체 프로젝트 해시는 아니다. build-result에는 QA 빌드 설정 identity와 원본 설정 복원 결과가 별도로 기록된다. 회사/제품과 사전 로드 자산 배열은 메모리에서 원복하고, 해당 PlayerSettings 객체만 저장한다. 디스크의 나머지 설정이 같음을 확인한 뒤 메모리의 원본 바이트로 BOM·줄바꿈까지 복원한다. 원래 PlayerSettings가 dirty이면 사용자 저장을 기다리며 빌드를 차단하고, 확인하지 않은 설정 변경이 섞이면 `RESTORATION_FAILED`로 거절한다. 사용자 Scene이나 다른 자산을 일괄 저장하지 않는다.

## 통제된 진단 입력

개발 검증 호출은 `AP01QaPlayerLaunchController`의 명시 verification 속성을 설정해 기존 공유 시작 경로를 사용한다. 기본값은 runtime 진단 `none`, 검증 슬롯 scope와 게임칩 입력은 빈 값이다. 자동으로 진단을 켜거나 공개 슬롯을 덮어쓰지 않는다.

- `DevelopmentRuntimeDiagnostic`: `business-stall`, `growth-stall`, `model-end`. 단일·fixed seed·목표02·skip·fresh/no-slots·최대 240초만 허용한다. 대표 입력은 각각 60초, 240초, 60초다. growth-stall은 정상 팝업 제외를 유지하면서 실제 정책의 구매 화면 요청을 최대 215초 유보한다. 실제 적격 창이 120초 연속 성립했는지는 결과에서 따로 확인한다. 기존 180초 시험의 DATA_MISSING은 유지한다. model-end는 persona 성향, `on/base/stop-at-threshold`와 별도 고정 진단 설정을 사용한다. 원래 기본 설정은 변경하지 않는다.
- `DevelopmentVerificationSlotScope`: 비어 있지 않은 lowercase GUID를 지정하고 정상 단일 슬롯 저장/불러오기 요청을 사용한다. 같은 새 빌드·같은 scope에서 저장 후 다른 회차로 불러온다. 공개 슬롯 경로와 분리하며 선언된 Stage 59·직원 11 항목 범위 밖의 전체 복원을 주장하지 않는다.
- `DevelopmentChipDiagnosticInput`, `DevelopmentChipDiagnosticSha256`: 저장소 `Tools/QA/Inputs`의 명시 JSON 이름과 그 SHA256을 함께 전달한다. runtime 진단·슬롯과 혼합하지 않는다. 기존 형식 데이터·연결부 차이·미지원 행동의 통제된 예시이며 실제 출시 버전 두 개의 검증이 아니다.

진단 요청은 `recordKind=CONTROLLED_QA`, 실제 진단 관측은 `DIAGNOSTIC`으로 기록한다. 분석은 자연 발생 오류와 분리하며 미지원 기능은 `evaluated=false`, `passed=null`로 남긴다. 기존 INCONCLUSIVE/실패와 검사 미실행·자료 부족을 PASS로 바꾸지 않는다.

동일 형식 신규 상품의 통제 입력은 `Tools/QA/Inputs/chip-new-product-v1.json`이다. `NEW_PRODUCT_V1`은 실제 게임의 `TableFurnitureData` 형식으로 미등록 ID `TABLE32_01`(QA 통제 우든 클래식 테이블01)을 메모리 카탈로그에 추가한다. 기존 `TABLE01_01`의 가격 500G·평점 조건·증가 평점·SET01·스프라이트·배치 타입을 그대로 사용하며 기존 상품을 제거하거나 값을 바꾸지 않는다. 공통 정책이 새 ID를 적격 후보로 발견하고 기존 상점 구매·소유·배치 경로를 사용할 수 있는지 확인하는 진단이다. 상품별 정책 코드나 강제 구매·재화 지급은 추가하지 않는다.

이 진단은 기존 자산 연결을 사용하는 동일 형식 데이터 행의 지원 범위만 확인한다. 신규 CSV 파일 파싱, 새 아트 import, 새 가구 종류·배치 타입 또는 다른 출시 버전의 호환성을 확인한 것은 아니다. 새 입력은 현재 빌드에서 검토한 입력 SHA와 함께 지정하고, 단일 실행·skip·최대 240초·심리 OFF·불러오기/저장 없음의 기존 통제 조건을 유지한다. 종료 시 해당 프로세스의 카탈로그를 원래 참조로 복원하며 운영용 상품 파일이나 공개 슬롯은 변경하지 않는다.

개발 자동화에서 실행기를 직접 부를 때는 현재 검토한 Unity의 Cecil 경로를 `PANDA_QA_CECIL_PATH`에 프로세스 범위로 전달한다. Editor 시작 경로는 이를 자동으로 전달한다. 설정이 없거나 해시가 맞지 않으면 Player를 만들기 전에 차단한다. 시스템 환경변수를 영구 변경할 필요는 없다.

미지원 게임칩 선언은 `summary.json`, `issues.html`, `issues.csv`에서 확인한다. CSV의 `rowType=GAME_CHIP_FEATURE_SUPPORT`는 게임 오류 발생 행이 아니라 지원 범위 선언이다. `declaredAction`에서 미지원 기능을 확인하고, `support=UNSUPPORTED`, `evaluated=false`, `judgementStatus=NOT_EVALUATED`, `executionStatus=NOT_ATTEMPTED_UNSUPPORTED`를 함께 읽는다. 해당 행의 오류 발생 수는 비워 두며 게임 오류 집계에 더하지 않는다. 기존 CSV 앞 13열은 유지하고 상태 해석·선언 기능·진단 입력 등의 열을 뒤에 추가했다.

| 상태 | 사용자가 읽어야 할 의미 |
|---|---|
| `UNSUPPORTED` | 연결부가 지원하지 않아 해당 기능을 실행·검사하지 않음. 게임 오류나 합격이 아님 |
| `NOT_REACHED` | 검사에 필요한 상황에 도달하지 않음 |
| `DATA_MISSING` | 판단에 필요한 관측 자료가 부족함 |
| `CHECKED_NO_FINDING` | 정의된 검사 범위에서 징후가 관측되지 않음. 게임 전체 PASS가 아님 |

내보내기는 선택한 분석에서 현재 지원하는 보고서의 CSV·JSON을 복사한다. 개수는 실제 생성된 파일로 확인하며 과거의 “CSV 8개”를 맞추려고 결과를 생략하지 않는다. `psychology-config.json`은 분석 설정 입력으로 현재 보고서 내보내기 대상에 포함되지 않는다. 새 분석을 만들어도 기존 회차와 이전 분석은 덮어쓰지 않는다.

## 통합본에서 직접 확인한 범위

| 대상 | 실제 확인 내용 | 해석 범위 |
|---|---|---|
| a71838c8bec841318e20455decbaa470 신규 상품 진단 | 실행 `5e3e1f35161f470aa853e7c5278e702d`, 효율 투자형·시드 20261215·skip·성장 실측 60.123초·새 임시 계정·슬롯 없음·심리 OFF. 실제 카탈로그 348→349, 적격 후보 4→5, TABLE32_01 구매 500G(5,000→4,500), 소유·배치·활성 Stage 객체와 스프라이트 일치, 종료 시 원 카탈로그 복원 | DIAGNOSTIC 1회. COMPLETE·exit 0·내부 정리·Job 비움·점유 해제. 원 Player INCONCLUSIVE 유지. 동일 형식·기존 자산 연결의 지원 범위이며 다른 출시 버전 검증 아님 |
| c235 미지원 선언 실제 기록의 새 분석 | 실행 `f74078be865542118dc27ddb33355073`을 새 분석 폴더로 재분석. CSV에 미지원 선언 1행, 미도달 2행·자료 부족 1행·검사 후 징후 없음 3행. 게임 오류 0건과 기존 JSON·HTML 의미 유지 | 새 Player 실행 아님. 과거 원본 분석을 덮어쓰지 않음. `Logs/QAMachineDevelopment/Integration/20261223-required-residual-csv-ea0b3900/chip-unsupported-reanalysis/summary.json`에서 선택 |
| 2026-12-24 보완 분석의 직접 UI 확인 | 원본 Editor의 개별 분석 파일 선택창에서 위 재분석을 선택. 실행 f740·빌드 c235·INCONCLUSIVE 표시 확인 후 CSV·JSON 내보내기, 후속 스크롤·탭 이동·정상 X 종료 | `QAExports/analysis-56063be465a3451ab96b3e982e5fe65b`에 CSV 8개·JSON 7개, 이름·크기·SHA256 모두 원 분석과 일치. 미지원 선언 포함. 이 개수는 이번 예시이며 모든 분석의 고정 기준이 아님 |
| ea4 최종 보완 빌드 | QA 빌드 성공, 실제 240초 성장 정체 진단 1회 COMPLETE, 정상 종료·정리·예약 해제 | E601 후보 1건: 정상 팝업 이후 120.429초 연속 적격 상태에서 검출. 진단 해제 후 구매·배치·영업 행동 접수. 자연 발생 버그 아님 |
| c2354d4526c1436fb35fea6e443f87d8 | 실제 Player 11회: COMPLETE 9회, 의도한 STOPPED 2회 | 초기 설정 누락으로 Player를 만들지 않은 별도 1회는 성공 횟수에서 제외. 원 Player INCONCLUSIVE 유지 |
| c235 저장·새 Player 불러오기 | 검증 전용 저장 후 새 회차에서 Stage 준비 후 59항목·직원 11항목 일치, 복원 뒤 영업·수입 | 준비 전 Stage 2항목 UNKNOWN과 구분. 전체 StaffAccount·씬·메모리 복원 아님 |
| c235 실제 Editor 사용 | 메뉴 열기, 빌드 선택·조건 전달, 실제 시작·Stop·다음 실행, 최근 회차 분석, 분석 선택창, CSV·JSON 내보내기, 스크롤·탭 이동·정상 X 종료 | 선택 분석은 저장 회차 9d10b7ca992b476b9cea1cf39ce59ac9. 내보낸 CSV 8개·JSON 7개가 원 분석과 이름·크기·SHA256 일치. 출력 개수는 이 예시에 한함 |
| c235 심리·종료 진단 | 실제 사건·상태 평가→모델 WAIT→행동 대기 및 재개, 모델 END_REQUEST→기존 Stop→정리→독립 다음 실행 | 구매 선택 변경 0건을 그대로 유지. 모델 종료는 충돌·시간 초과로 집계하지 않음 |
| c235 게임칩 A/B/C | 메모리 가격·상품 목록 입력으로 실제 구매 반영, 연결부 래퍼 경유 실행·정리, 미지원 행동 선언 후 기존 행동 계속 | 공통 소스·정책·분석 38개가 시험 전후 일치. 실제 출시 버전 두 개를 비교한 결과 아님 |

ea4는 c235에서 선택 소스 1,493개 중 **실행 상태 재확인 Editor 코드 2개와 성장 정체 진단 유보 시간 코드 1개**만 달라졌다. 저장·영업 브리지·정책·분석·실행 도구가 바뀌지 않은 범위의 c235 근거를 재사용했다. 위 c235 검증을 ea4에서 모두 다시 실측했다고 표시하지 않는다. 문서와 줄바꿈 보존 속성은 빌드 이후 정리했으며 선택 소스·도구의 내용은 변경하지 않았다.

이번 a718 보완은 미지원 CSV 선언, 분석기 무결성 핀, 명시 신규 상품 입력과 진단 연결·관측이다. 성향 정책·게임 경제 자산·실행 관리 구조는 바꾸지 않았다. 기존 영업·저장·Stop·순차 실행·10성향의 제한 인수는 변경되지 않은 경로의 근거를 재사용한다. 수집형은 수집 가중치와 실제 구매 경로를 확인했으나 효율 투자형과 구매 선택 차이는 미관측인 상태를 유지한다.

직전 f2f 진단 `97ab9c36870145d48c3eeb271630648d`의 구매·소유·배치 값과 관리 COMPLETE는 보존한다. 새 장면 계측이 base `Furniture._data`를 읽어 배치 확인을 놓친 상태는 미확정으로 남겼다. 실제 `TableFurniture._tableFurnitureData`와 렌더러를 읽도록 계측만 고친 후 a718의 위 새 실행에서 직접 확인했다. 게임 배치 결함으로 확정하거나 이전 관측을 소급 성공으로 바꾸지 않는다.

기존 180초 성장 정체 진단은 정상 팝업 때문에 120초 연속 적격 창이 형성되지 않아 E601 DATA_MISSING으로 보존한다. ea4의 후보 검출 역시 모든 관측값이 완전하다는 뜻은 아니다. 초기 의도 UNKNOWN 등으로 남은 검사 불완전 표시는 그대로 유지한다. E101·E601 후보, 실행 관리 COMPLETE, 원 Player INCONCLUSIVE는 서로 다른 결과다.

일반 Windows 조건은 QA define 없는 실제 스크립트 컴파일과 58개 어셈블리의 제한된 IL 검토를 수행했다. 일반 경로의 광고·결제·계정 코드와 QA 전용 분기의 분리를 확인했으며, 이후 SDK SendQueue 보호는 일반 분기 본문 동등성으로 보완했다. 일반 게임 전체 실행·운영 서비스 동등성·Android 실제 빌드를 검증한 것은 아니다. 다른 실제 게임 버전은 INPUT_WAITING이다.

2026-12-23 필수 보완 중 추가한 일반 Windows 저수준 스크립트 검사는 `Unity.Jobs.CodeGen.JobsILPostProcessor`의 NullReferenceException으로 산출물을 만들지 못했다. 이 추가 검사는 **NOT_PASSED**로 보존한다(`Logs/QAMachineDevelopment/NormalPlayerScriptCompilation/5ab8566ea0734dbbac83d810ef8389b0/normal-player-script-compile.json`). 이번 runtime 변경 파일 3개는 전체 본문이 QA Player 전용 조건 안에 있으며 일반 Player·Editor 분기 본문은 바뀌지 않았다. 그 범위의 기존 일반 분리 근거를 재사용하고, 표준 QA 빌드의 실제 컴파일·서비스 격리·설정 복원은 따로 확인한다. 추가 검사 실패를 일반 게임 결함으로 확정하거나 새 일반 빌드 성공으로 표시하지 않는다.

## 기존 자료

이전 QA 개발 자료는 `QAArchive/20261223-legacy-evidence`의 이관 목록에서 옛 경로와 새 보관 위치를 확인한다. 역사 문서의 옛 절대경로는 과거 출처이며 현재 실행 의존성이 아니다. 공개 슬롯·history·pending은 내용 hash를 보존해 원본 `QASlots`로 이관했다. 원본 통합과 GitHub 보존 확인 후 옛 QA 개발 사본 두 개를 삭제했고, 삭제 후 원본 실행 `ae5c8801f0c542fda631744a710e96d4`에서 실행·분석·내보내기를 확인했다. 이식·사본 정리는 완료 상태다.
