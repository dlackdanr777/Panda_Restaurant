> **EN-03 후속 결과 안내:** 이 파일은 EN-02/EN-02A 당시의 검사 범위를 보존한 역사 기록입니다. 정상 게임에서 제보된 3층 요정 팝업·층 목적지·주방 문구 문제는 별도 [L10N_EN_03_Result.md](L10N_EN_03_Result.md)에 기록합니다. 과거6,871연결과 넘침0을 이번에 빠져 있던 런타임 사용처의 통과나 전체 게임 완료 근거로 재사용하지 않습니다.

# L10N-EN-02A — 영어 마감 보정 결과

현재 판정 기준: 2026-12-30 15:33:38 KST. 프로젝트: C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant

## 최종 판정

**직원 역할 두 곳의 가독성 보정과 미확정 이미지3개 분류, 가능한 독립 UI 회귀를 완료했다. 영어 전체 완료 판정은 보류한다.** 인트로·로딩 브랜드2개는 사용자 정책 대기이며, 정상 Unity Play·Stop/Play·일반 앱 재실행·Android는 미실시이다. 서버 자유 원문과 SDK·스토어 자체 화면은 영어 번역 성공으로 집계하지 않는다.

이 문서 상단과 현재 Coverage.csv가 EN-02A의 현재 결과이다. 아래 접힌 EN-02 기록의 193개와 역할 실패12개는 과거 기준이며 현재 Changes/잔여가 아니다. 작업 시작 HEAD는 cb68112e152791125b304c6d8e9b9102dd7d067b이고 이전 EN-02가 커밋된 상태였다. 이전193개를 이번 집계에 재사용하지 않았다. 번역 정본은 Assets/Resources/PandaLocale.json 한 곳이며 이 문서에 전체 번역문을 복제하지 않았다.

## 직원 역할 두 위치의 수정 전후

| 정확한 대상 | 원래 표시 | 최종 표시 |
|---|---|---|
| Assets/Scenes/Stage1.unity / TMP1570410103 | Rect150×10, 기본12·Auto8–12, 실제영어11.45 | Rect150×30, 영어 Auto22–24·실제24, 영어 Dovemayo, margin0, Geometry·NoWrap |
| Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurantStaffSlot.prefab / TMP1206591898654958714 | 같은 원래 설정, 실제영어11.45 | 같은 최종 설정, 목록의 원래0.75배율 유지 |

카드 외곽·부모 배치·리본115×115·이름·수치·아이콘·하단 Assigned는 유지했다. 영어 역할 위치는(4.46,4.46), 리본 상태 위치는(19.59,19.59)로 Inspector에서 편집한다. 역할의 공유 원래 위치(21.7,21.7)와 상태의 원래 위치(7.2,7.2)는 유지하며 영어 전용 위치 설정을 해제·언어 복귀하면 복원한다. 리본 상태 두 연결만 Assigned→In Use로 줄였고 다른 Assigned 문구는 유지했다. 상태는 기존25 크기를 유지하고 영어 Dovemayo를 사용한다.

글꼴은 기존 Dovemayo_gothic SDF 자산을 참조하며 새 글꼴이나 글꼴 자산 수정은 없다. PandaLocalizedLabel에 기본 null인 라벨별 영어 글꼴과 기본 off인 위치 설정을 추가하고, 모델 resolver도 같은 Inspector 설정을 사용한다. 미설정 라벨의 선택 동작을 유지한다. 한국어·일본어·간체·번체의 기존 fallback 표시로 복귀할 때 원래 영덕 글꼴·material·정렬·margin·위치를 검사했다.

| 한국어 원문 | 최종 영어 | 근거 |
|---|---|---|
| 매니저 | Manager | 기존 직무 유지 |
| 주방장 | Chef | 기존 직무 유지 |
| 웨이터 | Waiter | 기존 직무 유지 |
| 청소부 | Cleaner | 기존 직무 유지 |
| 치어리더 | Promoter | MarketerAction.PerformAction→CustomerController.AddTabCount의 손님 유치 기능에 맞는 짧은 표기. Enum·ID·능력치·동작은 유지 |
| 경호원 | Guard | 기존 직무 유지 |

1차 큰 영덕 글꼴 배치는 Manager와 상태가 겹쳐 반려했다. 2차 순서·좌표 변경은 TMP 측정상 통과했으나 흰 리본 테두리와 글자가 합쳐져 반려했다. 3차는 **같은24/25 크기**에서 기존 Dovemayo의 Latin 획과 위치를 사용했다. 실제 캡처에서 두 줄·붉은 내부·흰 외곽선이 분리되고 이름·별·상태·인접 카드 침범이 없어 수용했다. 줄임말·Ellipsis·역할 숨김·마스크 가림·추가 축소로 통과시키지 않았다.

### 화면 배율과 실제 크기

원래 높이10은 local units이며 화면10픽셀이 아니다. 저장된 CanvasScaler와 Main0.9, 실제 목록 Content/Grid/Viewport mask 및 기존 세 카드 Prefab을 사용했다. 아래는 Manager의 영어24 크기 실제 투영값이다.

| 해상도 | Canvas scale | 상세 nominal / ink px | 목록 nominal / ink px | 목록 두 줄 gap px |
|---|---:|---:|---:|---:|
| 1920×1080 | 1.000000 | 21.601 /18.923 | 16.198 /14.190 | 1.778 |
| 1280×720 | 0.666667 | 14.400 /12.615 | 10.800 /9.461 | 1.185 |
| 1024×768 | 0.564920 | 12.202 /10.690 | 9.152 /8.018 | 1.004 |

1024의 원래 목록 카드는 여전히 작다. 여섯 역할 중 최소 ink는 Promoter 목록의 약6.078px이며 이 값을 숨기지 않는다. 실제 원본 해상도에서 역할 단어와 두 줄이 구분되는지 확인했고 기존11.45 크기보다 명확해졌다. 화면 확대 캡처만으로 통과시키지 않았다.

최종 실행은 2026-12-30 15:27:06 KST. **고유14연결=역할12(2곳×6직무)+리본상태2**. 역할36회+상태36회=72 영어 after 관측이며 해상도별 반복을 고유 연결에 더하지 않는다. before 역할36회도 별도이다. 영어 누락·한글 대체·글리프 누락·넘침·잘림·이웃 겹침0, 재사용·비활성 재진입·KO/기존 외국어 font/material/위치 복원은 통과했다.

근거는 Logs/Localization/L10N_EN_02A/roles-result.json, role-final-visual-review.json/.md, role-source-edits.json이다. 수정 전후 캡처는 roles-before-직무-해상도.png / roles-after-직무-해상도.png, 한국어 복귀는 roles-korean-restored-해상도.png다. 반려2차는 roles-attempt-02-result.json과 roles-attempt-02-*.png로 구분했다. Scene/Prefab 사본·백업은 만들지 않았다.

## 고유 연결 분모와 현재 잔여

| 항목 | 현재 값 | 해석 |
|---|---:|---|
| 등록 키 / 실제 연결 canonical 키 | 3,186 /2,999 | 기존 값을 유지. 등록 자체가 화면 통과를 뜻하지 않음 |
| authored / factory 연결 | 6,859 /12 | 전체 실제 발견 연결6,871 |
| 가독성까지 통과한 연결 | 6,871 | EN-02의 기존 통과6,859를 유지하고 원래 실패 역할12개를 이번에 해결. 전역 검사를 다시 실행했다는 뜻은 아님 |
| 기존 가독성 실패12 | 0 잔여 | 원래6,871 분모에 포함되어 있었다. factory12개와 다른 집합 |
| 활성 확정 텍스트 누락 /미연결 /한글 대체 | 각각0 | 기존 생산자·소비자 확인 범위와 이번14연결 회귀 결과 |
| 글리프 누락 /넘침 /필수 잘림 /가독성 실패 | 각각0 | 이번 역할 두 곳 보정 및 기존 EN-02 독립 표시 결과. 기기 전체 완료 의미 아님 |
| 출처 분류 잔여 등록 키 | 187 | UI 초기/휴면145+그 밖의 휴면·레거시·미사용42, 미분류0. 통과 연결 분모 밖 |
| 브랜드 로고 | 2 대기 | 활성 한글 이미지, 영문 브랜드 정책 없음 |
| 이미지 사용 미확정 | 0 | 아래3개는 근거 있는 현재 미사용 분류 |
| 외부·과거 임의 원문 | 건수 확정 불가 | 의도된 원문 보존, 영어 성공 제외 |

숫자·키 없는 표시24와 추가 튜토리얼 스트레스264도 번역 연결 분모에 더하지 않는다. 현재 Coverage.csv는 통과·실패·미실시·의도된 제외를 구분한다.

## 미확정 이미지3개와 브랜드2개

| 파일 | 현재 판정 | 확인 근거 |
|---|---|---|
| Assets/Sprites/배경/입간판.png | 현재 사용하지 않는다는 근거 있음 | 실제 그림은 OPEN. GUID 직접 참조·동적 이름·Resources·bundle·atlas 연결0 |
| Assets/Sprites/Intro/UI_인트로_3번씬_팝업.png | 현재 사용하지 않는다는 근거 있음 | 글자 없는 녹색 바탕. 동일 경로 조사0 |
| Assets/Sprites/UI/UIAttendance/출석부_상위 타이틀.png | 현재 사용하지 않는다는 근거 있음 | 글자 없는 제목판. AttendanceUI_Atlas_.spriteatlasv2:22 packable 멤버1만 있고 표시 소비자0. atlas 포함 자체를 현재 표시로 보지 않음 |

기존 세 이미지에 한정해 실제 그림·GUID·직렬화 Scene/Prefab·Resources·SpriteAtlas·동적 사용을 대조했다. 텍스트8,421파일, 런타임 C#773후보, atlas64개 및 Unity AssetDatabase 직렬화681자산의 읽기 전용 의존성 질의가 일치했다. Assets/Resources 밖이고 bundle label이 비어 있으며 현재 동적 로드 경로와 이름 일치가 없다. 자산이나 참조를 지워 미해결 수를 줄이지 않았다. 근거: image-residual-decisions.md, image-residual-reference-audit.json, image-residuals-result.json.

기존1,964개 이미지 전수 시각 검토를 반복하지 않았다. 기존 현재 사용 추적1,961개와 이번 근거상 미사용3개를 구분한다. 기존 게임 실행용 영어8쌍은 유지했고 이번 새 실행용 이미지는0개다. Logs의 검수 캡처는 실행용 자산이 아니다.

인트로 Assets/Sprites/Intro/UI_인트로_4번씬_모두의 레스토랑.png 및 로딩 Assets/Sprites/Loading/로딩_타이틀.png는 현재 사용된다. 별도 승인된 영어 브랜드 정책이 없어 **원본 보존·브랜드 결정 대기**다. 영어 게임명과 로고 원화를 임의로 확정하지 않았다.

## 가능한 통합·저장·재실행 검수

| 환경/항목 | 실제 상태 | 범위 또는 미실시 이유 |
|---|---|---|
| 독립 EditMode UI | 통과 | 이번 역할·상태14연결, 실제 생산 binding/원래 UI 구조·데이터 재사용·재활성화·KO 복귀 |
| 공통 다섯 언어/선택기·출석 회귀 | core11+UI22 모두 통과 | 최종15:27:16 KST, 실제 picker 버튼·열기/닫기·5언어·메모리 저장/ReloadPreferences 복원. PlayerPrefs 디스크 재실행 증거가 아님 |
| Shop Furniture/Staff/Recipes/Kitchen 목록→상세→A/B교체 | 기존 EN-02 독립 표시 검수 유지 | 이번에 전역 검사를 이유 없이 재실행하지 않음. 정상 navigation 증거와 구분 |
| 정상 Unity Play | 미실시 | FirstLoadingScene은 서버 상태·로그인·데이터 복원과 광고 SDK 부팅을 요구. 일반 메모리 Play도 WatchAdButton.Awake의 SDK 준비를 보장해 차단하지 못함 |
| Editor Stop/Play 재진입 | 미실시 | 같은 정상 시작 제약. 강한 AP 검수 경로는 RuntimeValidated=false로 프로젝트가 시작을 막고 있어 우회하지 않음 |
| 일반 앱 프로세스 재실행 | 미실시 | 실제 SDK·로그인·계정 시작을 수행하지 않음. 메모리 ReloadPreferences와 구분 |
| Android 실행 | 미실시 | 기기/앱/빌드를 실행하지 않음. Android 모듈 부재를 원인으로 주장하지 않음 |
| 실계정 결제·광고·보상·뽑기·서버 저장 | 실행하지 않음 | 표시 검사만 수행. 계정·게임 저장 구조·ID·가격·능력치·보상·소유·진행 유지 |
| 원어민 최종 승인 | 미실시 | 독립 표시 수용과 별도 |

기존 검수환경을 조사했으며 새 QA 시뮬레이터·대형 격리 시스템을 만들지 않았다. 정상 시작 제약과 실제 소스 위치는 integration-investigation.md에 기록했다. 자유 우편 본문·과거 저장 원문·알 수 없는 외부 오류 상세는 의도된 원문 보존이고, SDK·스토어 자체 화면은 미실시다. 둘 다 게임 고정 문구의 영어 성공에 합산하지 않는다.

사용자가 허용된 정상 환경에서 확인할 최소 순서(저장된 Scene·handler 확인, 이번 실행 완료 아님): FirstLoadingScene 정상 시작 → 튜토리얼 완료 계정 Stage1(미완료는 IntroScene 기존 완료/건너뛰기) → 메인 펼침 메뉴 → 설정 → 언어 → English → Shop의 Furniture / Staff / Recipes / Kitchen에서 상품A 상세 후B 선택 → 닫고 다시 열기 → 한국어 후English 재선택. 마지막으로 Unity Stop/Play, 일반 앱 종료/재실행을 각각 확인한다. 기대 결과는 최신 상품 영어 유지와 English 선택 복원이며 구매·보상·광고·뽑기는 필요 없다.

## 원본 보존과 현재 커밋 집계

Git 명령은 읽기 전용도 실행하지 않았다. HEAD/tree/blob/index를 직접 읽어 추적12,064파일 전체와 ignore 밖 새 파일을 비교하는 동등한 읽기 전용 수단을 사용했다. GitHub Desktop 선택·스테이징·커밋·브랜치·ref/index는 조작하지 않았다. 작업 시작197경로는 HEAD canonical과 일치했고 별도 기존 사용자 미커밋 변경은 발견되지 않았다.

**전체 Changes 10개 / 커밋 포함 10개 / 제외·보류 0개**

수정10·신규0·삭제0·이름변경0. .meta도 전체에 포함하는 방식이며 이번 변경 .meta는0개다. N=M+K(10=10+0), 경로 중복0, staged0이며 사용자 선택 상태를 조작하지 않았다. 현재 목록은 이전193개와 별개이며 전부 이번 EN-02A 변경이다. 확인 시각은2026-12-30 15:33:38 KST이고 최종 문서 반영 후 같은 전체 스캔으로 재확인한다.

포함 파일 전체 목록:

- AGENTS.md
- Assets/Editor/PandaRestaurant/Localization/EN02StaffChecks.cs
- Assets/Editor/PandaRestaurant/Localization/PandaEnglishVerification.cs
- Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurantStaffSlot.prefab
- Assets/Resources/PandaLocale.json
- Assets/Scenes/Stage1.unity
- Assets/Scripts/UI/PandaEnglishResolver.cs
- Assets/Scripts/UI/PandaLocalizedLabel.cs
- Docs/Localization/L10N_EN_02_Coverage.csv
- Docs/Localization/L10N_EN_02_Result.md

제외·보류 변경 파일 전체 목록: **없음(0개)**. Logs·검수 캡처·집계 도구·Library·Temp는 ignore된 검수/생성물로 현재 Changes 밖이다. 변경 없는 원본 글꼴3개와 브랜드2개도 제외 Changes 숫자에 더하지 않는다. 포함 목록은 기능 소스·Prefab·Scene뿐 아니라 기존 검수 코드·AGENTS·결과 문서·Coverage를 포함한다.

근거: Logs/Localization/L10N_EN_02A/changes-final.json 및 read-only-changes-method.md. authoritative=true, errors0, HEAD/index 전후 동일, 전체12,064개 추적파일과 ignore 밖 새 파일을 읽었다.

기존 세 글꼴의 원시 SHA256은 작업 시작과 종료에 동일하고, 검수 중 source font memory glyph/atlas/dirty도 보존했다. 사용자 Scene setup·dirty·선택 보존 검사도 통과했다. Unity가 자산 본문이 없는 package meta를 자동 제거한 부작용은 최종 종료 후 그 한 파일만 검증된 원래 HEAD/index 내용과 CRLF162bytes로 보존했으며 현재 변경 후보가 아니다. 근거 orphan-meta-preservation.json. 다른 기존 사용자 변경·미저장 Scene·글꼴을 임의 원복하지 않았다.

AGENTS.md에 앞으로도 전체 Changes·포함·제외·수정/신규/삭제/rename·meta·전체 복사 가능한 경로를 최종 채팅에 보고하는 규칙을 추가했고 원래 규칙은 보존했다.

한국어 Commit Summary: 직원 영어 리본 가독성과 현지화 마감 보고 보정

Description:
- 기존 카드 안에서 여섯 직무와 In Use 리본의 영어 글꼴·위치·높이를 보정하고 다섯 언어 복원 및 재사용 회귀를 확인한다.
- 미확정 이미지3개를 근거상 현재 미사용으로 분류하고 브랜드·외부 원문·정상 실행·기기 미실시를 구분한다.
- Coverage와 결과 문서, 전체 Changes·전체 파일 목록 보고 규칙을 갱신한다.

## 이전 EN-02 기록

<details>
<summary>2026-12-30 05:17:54 KST의 EN-02 과거 기록 — 아래193개와 실패12개는 현재 집계가 아님</summary>

# L10N-EN-02 — 영어 전체 적용 및 기존 UI 영역 표시 결과

확인 기준: 2026-12-30 05:17:54 KST. 프로젝트: C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant

## 판정

**영어 구현과 확정 텍스트 대상의 독립 UI 검수는 진행 완료했으나, 전체 영어 완료 판정은 보류한다.** 한글 브랜드 로고 2개와 기존 높이10인 직원 역할 칸 2곳의 가독성 문제가 남아 있다. 정상 게임 시작·실계정 진행을 거친 Unity Play, 정상 앱 프로세스 재실행, Android 및 원어민 최종 승인은 수행하지 않았다. 아래 수치는 실제로 확인한 현재 로더·생산자·표시 컴포넌트에 대한 결과이며, 기존 조사 수2,035나 등록 키 수를 분모로 전체 게임 완료율을 만들지 않았다.

번역문 정본은 Assets/Resources/PandaLocale.json 한 곳이다. 이 보고서와 Coverage.csv는 전체 영어 번역문을 복제하지 않는다. Logs에는 수정 전 실패 결과도 보존되어 있다. 최종 근거는 아래의 최종 실행 시각과 각 *-result.json, *-checks.json을 따른다.

## 확정 고유 수와 집계 방법

| 구분 | 최종 수 | 집계 기준 |
|---|---:|---|
| 영어 등록 키 | 3,186 | 기존88키 유지, 문맥과 데이터ID별 키. 등록 자체는 화면 완료가 아님 |
| 실제 표시를 확인한 고유 번역 단위 | 2,999 | 실제 연결의 canonical key 합집합. 같은 키의 반복 데이터·해상도는 중복 제외 |
| 원본 Scene/Prefab의 실제 연결 | 6,859 | source asset + 정확한 TMP component localID + key. 출석·언어 선택기3개 포함 |
| 기존 런타임 생성 UI 연결 | 12 | 소스 factory + 명시적 필드/템플릿 + key, 원본 컴포넌트 연결과 구분 |
| 전체 실제 연결 | 6,871 | 위 두 연결의 합. 416개 authored TMP와7개 factory 위치 |
| 가독성까지 통과한 실제 연결 | 6,859 | 나머지12개는 같은2개 역할 칸×6직무이며 완료 제외 |
| 사용 경로로 분류한 잔여 등록 키 | 187 | UI 초기 표본/휴면145 + 그 밖의 휴면·레거시·미사용42. 활성 미연결로 숨기지 않고 별도 표기 |
| 숫자·키 없는 표시 대상 | 24 | 번역 단위/연결 분모에서 제외하고 실제 수치 표시 검수 |
| 추가 튜토리얼 영역 스트레스 | 264 | 실제 생산자 연결이 아닌 추가 조합이므로 연결 분모에서 제외 |

고유 연결 집계는 64비트 localID를 JS Number로 변환하지 않고 정확한 10진수 문자열로 정규화했다. 모델·인수·레벨·해상도에 따른 관측 수는 연결 수와 구분한다. 근거: Working/normalized-binding-counts.json, Working/final-connected-counts.json. 등록187키는 Working/unobserved-ui-source-proof-final.json과 Working/unobserved-nonui-key-proof-final.json에서 전부 소스 근거로 분류했고 미분류는0이다. Coverage.csv에는 등록3,186행, authored6,859행, factory12행 및 이미지·외부·통합 검수 상태를 기록했다.

## 분야별 구현·검수

분야 간 공유 키와 공유 컴포넌트가 있으므로 이 표의 키/연결 수를 단순 합산하지 않는다. 연결 수는 해당 분야의 실제 생산자 기록을 정규화한 수다.

| 분야 | 실제 적용 데이터·형식 | 고유 연결 / 키 | 갱신 및 표시 판정 |
|---|---|---:|---|
| 상점·상품 | 가구348, 주방286, 레시피43; 목록·상세·보관/배치·구매 상태·효과·세트·레시피43종 업그레이드 | 1,513 /1,104 | 23,817회 측정. 언어/데이터/비활성 재진입·재사용·KO복원 통과. 누락·넘침·잘림·행 겹침0 |
| 직원·스킬·뽑기·교환·관리 | 직원92, 직원 스킨60, 아이템104; 스킬/레벨/보유/직무/결과/중복/보장/교환/관리 상태 | 3,685 /676 + factory12 /11 | 28,383회 측정. 누락·넘침·잘림·행 겹침0. 역할 칸2곳의12연결 가독성 제외 |
| 공통 고정 UI·할일/진행·층 | 직렬화431대상=고정280/실제 동적147/휴면4; 현재 challenge CSV334행과 반복 생성400상태 | 957 /589 | 5,247회 측정. 빈 할일/동일ID 재바인딩·층 투영 포함. 누락·넘침·마스크 잘림·인수0 |
| 공통 팝업·오류·토스트·광고 자체 문구·문의·층 잠금 | 실제 UIPopup/UITimeDisplay/UIAdPopup/UIUserReport/UIFloorLock; backend26연산×5실패 형식, 뽑기 오류63형식, 상점/레시피 토스트 및 실제 필수 아이템14개 | 201 /201 | 1,323회 측정. locale/재사용/콜백 보존 통과. 누락·넘침·잘림0. 광고·문의 제출·SDK 실행 안 함 |
| 우편·설정 | 운영 역할·정렬·수령 상태·알려진 오류·설정 버전/연결 상태/로그인 안내; 외부 원문 보존 별도 | 104 /93 | 348회 측정. 실제 UI에서 전부 통과. 수령·로그인·계정 연결·복사 실행 안 함 |
| 손님·대사·튜토리얼·미니게임 | 현재 손님15/스킨33, 레시피 결과43, 다시 표시 가능한 encounter85줄, tutorial/guide88형식, popup56형식, 방문 조건·젓기·현재 account HUD/결과 형식 | 396 /378 | 2,761회 측정. 498개 모델별 실제 연결과36TMP. Seen/Pending·원본 모델 유지. 누락·글리프·넘침·잘림·최소크기 문제0 |
| 출석·언어 선택기 회귀 | 실제28일 보상 CSV 및 특별 보상, 실제 선택기 버튼·원어명·재선택·열기/닫기·메모리 저장/복원 | 3 /3 | 기존 core11 + 실제UI22검사 통과. 기존5언어 동작·글꼴·선택 구조 유지 |
| 이미지 | 영어8쌍, 실제 정적 Image7연결 + 동적 소비자 + tutorial RawImage page0/2 | 텍스트 연결 수와 별도 | locale/재사용/KO·외국어 원본복원/crop/page 유지 통과. 브랜드2개 잔여 |

현재 customer skin 로더는 SKIN_CUSTOMER33 다음 빈 행에서 종료한다. 이후34–66의33개 미출시 이름은 현재 로더/스프라이트/목록에 공급되지 않으므로 현재 데이터 전체 검수로 허위 집계하지 않았다. 33개 계획 스킨 키와 내부/Editor 전용 진단135키는 이번 추가분에서 제거했다. 일반 사용자에게 실제 도달하는 입장 불가 안내는 유지·연결했다. 현재 로더 증거는 Working/customer-skin-current-loader-proof.json, 진단 경로 증거는 Working/popupstore-status-scope.json에 있다. 레거시 popupstore14형식과 추가264영역 측정은 현재 account 연결에 합산하지 않았다.

## 잔여 수

| 항목 | 확인된 잔여 | 범위와 해석 |
|---|---:|---|
| 활성 확정 텍스트의 영어 누락 / 미연결 / 한글 대체 | 각각0 | 실제 생산자와 소비자가 확인된 검사 대상. 외부 임의 원문과 한글 로고는 아래 별도 잔여 |
| 키 노출 / 형식 인수 불일치 / 빈 번역 / 중복 키 | 각각0 | 등록3,186키와 실제 관측 및266개의 원문 해시 키 대조 |
| 누락 글리프 / 지정 영역 넘침 / 필수 문구 잘림 | 각각0 | 1920×1080,1280×720,지원4:3의1024×768. TMP의 투명 SDF 여백 경고는 실제 ink와 분리 기록 |
| 가독성 | 2개 위치,6직무 키,12연결 | 36관측. 해당 연결은 표시 완료에서 제외 |
| 현재 사용 한글 이미지 | 2개 | 인트로·로딩 브랜드 로고. 승인된 영문 명칭/원화 필요 |
| 이미지 사용 경로 미확정 | 3개 | 실제 그림은 검토했으나 현재 사용을 증명하지 못함. 미사용으로 단정하지 않음 |
| 외부/과거 저장 임의 문구 | 건수 확정 불가 | 신규 서버 본문·알 수 없는 오류·과거 원문은 원문 유지. 클라이언트 고정 문구와 구분 |
| 정상 Play / 정상 앱 재실행 / Android / 원어민 승인 | 모두 미실시 | 독립 미리보기 성공으로 대체하지 않음 |

## 남은 작은 역할 칸의 정확한 기록

- Stage1.unity의 직원 미리보기 TMP1570410103.
- Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurantStaffSlot.prefab의 TMP1206591898654958714.
- 두 곳 모두 기존 영역150×10, 원래 글꼴12/AutoSize8–12, 기존 아래 여백−3.1843을 그대로 유지했다. 영어 Geometry 정렬에서 실제11.45이며 가독성 기준을 충족하지 못한다. 음수 여백 추가·영역 확장·내용 삭제로 통과시키지 않았다. 폭보다 높이 제한이 원인이어서 직무를 약어로 바꿔도 가독성 해결로 단정할 수 없다.

| 키 | 한국어 원문 | 영어 |
|---|---|---|
| category.staff.Manager | 매니저 | Manager |
| category.staff.Marketer | 치어리더 | Cheerleader |
| category.staff.Waiter | 웨이터 | Waiter |
| category.staff.Cleaner | 청소부 | Cleaner |
| category.staff.Guard | 경호원 | Guard |
| category.staff.Chef | 주방장 | Chef |

## 표현·상품명·효과 의미 보존

- 가구 Place와 직원 Assign을 구분했고, Claim은 보상 받기, Done/Completed는 완료 상태로 구분했다. 공통 재화는 Diamonds/Coins/Tokens, 전체 식당 평가는 Rating, 미니게임 수치는 Score를 사용한다. 직원 직무는 위6개 용어로 통일했다.
- 출석 개근 보상은 실제 특별 보상을 뜻하는 Perfect Bonus로 줄였다. 확인하지 않은 일수나 새 지급 조건을 만들지 않았다. 기존 Perfect attendance가 약15.9까지 줄던 사례를 실제 특별 보상 칸에서21.8로 개선했다.
- 전체 상품의 정본 이름과 설명을 ID별로 유지했다. 카드의 폭140×높이26.7046에만 명시적 cardName342개(가구170/주방160/레시피12)를 연결했다. 677상품의 각 종류 안에서 전체/카드 표시 이름 중복은0이다. full name이 보이는 상세·구매·효과는 같은 데이터ID의 정본을 쓴다.
- FOOD32는 전체 Steamed Mushrooms & Squash, 작은 비카드 표시 Squash & Mushrooms, 카드 Steamed Squash로 같은 재료/요리 관계를 유지했다. 일반적인 Steamed Veg로 특성을 지우지 않았다. FOOD02 Dried Persimmon Milk 등의 고유성을 유지했다.
- 교환소120×24 카드6개에는 같은 itemID의 shortName22개를 명시했고 선택 상세에는 전체 이름과 설명을 유지했다. 이름 표시형을 바꿔도 ID·검색·정렬·가격·보유 판정은 원본 모델을 따른다.
- Utility 효과는 대상·증가/감소·수치·확률·기간·횟수·조건을 문장 전체 템플릿과 인수로 표시한다. 수치/통계/보상 계산은 변경하지 않았다. 원래 CSV의 따옴표 처리를 실제 Utility.SplitCsvLine과 동일하게 읽었으며 CSV를 재작성하지 않았다.
- 원문 오기와 실제 조건이 다른 challenge 표시18곳, 필수 재료 GOTCHA94–98 설명, UPGRADE30의 대기 팀 수 문맥은 실제 ID/조건/단위를 기준으로 영어 표시를 교정했다. 원본 CSV/계산/조건은 그대로다. 상세 근거는 Working/challenge-data-display-corrections.json 및 각 분야 메타데이터에 있다.
- 현재 최고 목표3900을 점수 상한으로 오인하지 않았다. 실제 시간/입장 주기/재료당 점수 정책에서 보수적 현 설정 envelope18,260을 도출해 전체5자리 수를 유지했다. 정확한 달성 가능 최고점이라고 주장하지 않는다. 실제 Score18,260 최소26.25, Passes200/200 최소20.1로3크기에서 통과했다. 팝업스토어1024 HUD fixture는 account 전이를 실행한 장면이 아닌 표시 형식 검사다.

## 표시 연결과 기능 보존

PandaEnglish/PandaEnglishResolver는 데이터 종류·ID·필드 키 또는 문맥별 원문 해시를 현재 모델 원문/인수와 함께 보관한다. PandaLocalizedLabel의 기존 SetContent/Changed/lifecycle을 활용하며 이전 소유 바인딩을 종료해 중복 구독을 막는다. 활성·비활성·데이터 A→B·특수→일반·같은ID·KO복귀를 각 실제 표시 형식에서 검증했다. 표시 갱신으로 화면 Init/전체 SetData·서버 조회·구매·뽑기·보상·대사 소비를 다시 실행하지 않는다.

- UIChallengeTabSlot의 같은 Description 재바인딩 생략을 교정했고 빈 주 임무 상태도 실제 대상에서 검사했다.
- GachaEconomyService/TokenExchangeView는 스냅샷의 안정된 모델ID로 표시하며, 한국어 Contains 소유 판별을 명시적 상태로 분리했다. 교환 버튼은 요청 중/준비 상태의 bool 캡처 resolver 하나가 소유한다. 언어 변경과 비활성 재진입에서 상태 유지와 추가 구매/스냅샷 호출0을 검사했다.
- QuestProgressGuidance의 닫기 문자열 비교는 실제 결과 Summary 상태로 분리했다. 우편의 운영 역할·재화 판정은 원본 역할/ID/알려진 원문 별칭을 사용하며 번역문으로 판정하지 않는다.
- 현재 catalog에서 실제 쓰는 TMP 태그 종류는 color이며 기존 VisibleCharacters가 처리한다. 태그를 삭제해 검사만 통과시키지 않았다. 원문 키의 UTF-16 해시266개, 형식 인수, 이름 충돌 검사는0문제다.
- 개별 대상의 영어 AutoSize·wrap·line spacing·정렬·margin을 Prefab/Inspector에서 조절한다. 설정한 속성만 복원하는 소유 비트로 원래 런타임 글꼴 값을 보존한다. 한국어 typography/material/font 복귀를 검사했다. 전 화면 최소 크기·일괄 축소·Ellipsis·마스크 숨김·패널 확대는 도입하지 않았다. 상점 카드 이름의 허용 최소14는 해당 카드만의 설정이며 다른 라벨에 적용하지 않았다.
- 기존 우편20자 미리보기 기능은 유지하고 전체 본문은 상세 화면에서 접근한다. 새로운 영어 넘침을 숨기는 용도로 확장하지 않았다.

## 이미지 검토와 자산

25개 contact sheet로 원본1,964개를 실제 시각 검토했다. 기존 미리보지 않은797개도 전부 분류했다. 현재4개 enabled Scene과99개 literal Resources 경로에서1,961개를 추적했으며3개는 사용 미확정으로 남겼다. 구성은 영어 변형8개 대상, 한글 브랜드2개, 한글이 없는1,954개(문자 없음1,910/영어·기호44)다. Fever 이미지는 별/발광 그래픽이며 한글 안내가 아니었다.

| 원본 유지 자산 | 영어 표시 자산 |
|---|---|
| Assets/Sprites/UI/UIGacha/가챠UI/가챠UI_버튼_등장 아이템.png | Assets/Resources/LocalizationImages/GachaAvailableItems.en.png |
| Assets/Resources/FoodData/Sprites/Food19.png | Assets/Resources/LocalizationImages/Food19-en.png |
| Assets/Resources/FoodData/ThumbnailSprites/Food19_컵라면.PNG | Assets/Resources/LocalizationImages/Food19-thumbnail-en.png |
| Assets/Sprites/MiniGame/MiniGame1/Item/MINIGAMECARD44_우유.png | Assets/Resources/LocalizationImages/Milk.en.png |
| Assets/Sprites/UI/UIMail/UI_기호_선물 받음.png | Assets/Resources/LocalizationImages/MailClaimed.en.png |
| Assets/Sprites/UI/UIMail/UI_기호_편지 읽음.png | Assets/Resources/LocalizationImages/MailRead.en.png |
| Assets/Resources/GachaCollection/Art/exchange-title.png | Assets/Resources/LocalizationImages/TokenExchangeTitle.en.png |
| Assets/Resources/UI/PopupStore/Account/PopupStoreTutorialGameplayV4.png | Assets/Resources/LocalizationImages/PopupStoreTutorialGameplay.en.png |

Token Exchange 표지는 글자 없는 나무 바탕에 기존 편집 가능한 TMP 제목을 연결했다. 원본 한글을 덮어 칠하거나 영문 이미지를 겹쳐 가리지 않았다. 영어에서만 해당 빈 바탕용 기존 lettering overlay를 제외하고 한국어/다른 언어의 원래 그림·상태를 복원한다. 우유·도장·컵라면 등의 일반 영어 변형7개는 imagegen 스킬로 생성/편집했으며 원본은 유지했다. 정확한 생성문과 수용/반려 근거는 Working/image-final-prompts.json에 있으며 보존하지 못한 초기 가챠 생성문은 추정 복원하지 않았다.

튜토리얼8번째 이미지는 기존 실제 게임 엔진의 격리 fake-account memory host에서 영어 UI를 다시 캡처했다. 실제 주문·중앙 손님 Pack·점수 엔진을 사용한 RenderTexture이며 정상 Play/GameView는 아니다. 기존 두 crop의 주문/배달 구도를 원본과 나란히 확인했다. 실제 PhasePreviewView RawImage page0/2에 대해 영어 텍스처 선택, 원래 UV/crop/page, KO복원, 언어 변경, 비활성 재진입, 요청0이 모두 통과했다. 원본 PopupStoreTutorialGameplayV4.png는 그대로다. 시각 근거: Working/popupstore-crop-correspondence.png, popupstore-gameplay-en-1920x1080.png, popupstore-hud-format-fixture-1024x768.png.

남은 브랜드:

| 파일 | 사용 화면/문구 | 필요한 작업 |
|---|---|---|
| Assets/Sprites/Intro/UI_인트로_4번씬_모두의 레스토랑.png | IntroScene L06036 /모두의 레스토랑 | 승인된 영문 브랜드명·영문 로고 원화 |
| Assets/Sprites/Loading/로딩_타이틀.png | LoadingScene L06053 /모두의 레스토랑 | 같은 승인 브랜드의 로딩 로고 |

사용 미확정3개는 Assets/Sprites/배경/입간판.png(OPEN), Assets/Sprites/Intro/UI_인트로_3번씬_팝업.png(빈 녹색 팝업), Assets/Sprites/UI/UIAttendance/출석부_상위 타이틀.png(빈 제목 바탕)이다. 원본 그림을 검토했지만 현재 사용하지 않는다고 확정하지 않았다. Working/image-review.csv에 개별 근거가 있다.

## 외부 문구와 미실시 통합 검수

알려진 게임 자체 고정 오류·우편 상태·버튼·운영 역할·로그인/로딩 안내는 번역했다. 임의 서버 우편 제목/본문, 알 수 없는 서버 오류 상세, 과거 저장 원문은 새 자동 번역이나 서버 계약 없이 원문을 유지한다. 외부 원문 잔여는 미래에 새로 올 수 있어 확정 건수를0으로 만들 수 없다. 사용자 이름/ID/이메일과 언어 목록의 원어명은 유지한다. SDK·스토어 자체 화면은 미실행·미검수이며 결제 가격/통화/지역은 변경하지 않았다.

| 검증 | 수행 여부와 방법 |
|---|---|
| 컴파일·EditMode | Unity6000.0.16f1 원본 프로젝트 batchmode 실행, D3D 실제 TMP/Canvas/마스크/폰트. 최종 errorLogs0 |
| 실제 저장 UI·데이터 | 실제 Prefab/Scene의 명시적 직렬화 영역을 passive preview에 구성. 전체 현재 모델/표시 형식/최대 레벨·가격·수량 검사 |
| 해상도·캡처 | 1920×1080/1280×720/지원4:3의1024×768, 대표 최장/수치/수정 사례 capture+시각 검토 |
| 5언어 회귀·저장 | 실제 선택기·출석 Prefab, 기존 원어명 glyph, 닫기/재열기/재선택, 분리 MemoryPreferenceStore 저장·복원 |
| 현재 월드 문구 | saved camera/부모 transform/정렬을 사용한3대상×3해상도 투영,0넘침. Locked actual ink18.56/12.37/9.90px. 정상 씬 조명·배경·층해금 전이 검수는 아님 |
| 기존 실제 팝업스토어 엔진 | 기존 격리 memory host로 admission/pack/score/result 실행, 실제 SDK·운영 저장 없음. 정상 시작 Play는 아님 |
| Unity Play·정상 로그인·진행 | 미실시. 정상 부팅은 서버/계정 초기화를 동반하므로 실제 계정·진행 데이터를 임의 실행/변경하지 않음 |
| 정상 앱 프로세스 재실행 | 미실시. Unity batch 프로세스 종료 후 새 Editor 실행과 memory-store reload는 수행했으나 일반 게임 저장·재실행으로 주장하지 않음 |
| Android | 빌드·기기 실행 미실시 |
| 원어민 최종 승인 | 미실시 |

최종 실행 UTC: shop19:33:07, staff20:02:25, dialogue20:03:03, common20:03:10, images20:03:48, baseline20:03:53(모두2026-12-29). 각각 commandSucceeded=true, 보호 글꼴 파일/메모리·Scene/선택/시작 Scene 보존=true. baseline core11/UI22검사 모두 통과했다. 명시적 Editor 진입점은 Tools → Panda Restaurant → Localization → EN-02 Verify이다. 이 메뉴의 all은 텍스트4분야이며 이미지/5언어는 PandaEnglishVerification.BatchImages/BatchBaseline 또는 BatchFinalFormats로 구분 실행한다.

## 사용자 게임 확인 경로

다음은 Build Settings·실제 saved 버튼 참조·생산 handler를 확인한 경로다. 정상 로그인/Play로 직접 조작 완료한 경로로 표현하지 않는다. 자세한 source 위치와 버튼ID는 Working/user-review-route.md에 있다. 소유·진행·해금 조건을 바꿔 경로를 열지 않았다.

1. 첫 enabled 시작 Scene은 Assets/Scenes/FirstLoadingScene.unity이다. FirstLoadingScene → LoadingScene → 튜토리얼 완료 계정은 Stage1, 미완료는 IntroScene의 완료/건너뛰기 → Stage1이다.
2. Stage1의 MainUI 펼침 메뉴 → Settings → Language → English. 실제 영어 선택 버튼을 누르면 즉시 적용 후 선택기가 닫힌다. 한국어 복귀/재열기도 같은 경로다.
3. 메인 Shop → Furniture/Staff/Recipes/Kitchen → 상품 선택. 목록·상세·효과·구매 상태·다른 카드 재사용·열린 화면 언어 전환을 확인한다.
4. Recipes → 레시피 선택 → Start Cooking. 미보유 레시피, Rating 조건, 필수 아이템 보유, cooldown0이라는 원래 조건을 충족해야 버튼이 요리 미니게임으로 이어진다. cooldown 중이면 Time Skip 경로다. 예시FOOD04는 GOTCHA91/Rating15이지만 사용자 소유 상태를 주장하지 않는다.
5. 메인 Catalog → Customers → 손님 선택 → 원래 스킨 경로. 기존 발견·소유 조건은 유지한다.
6. 식당 배경을 세로로 드래그해3F → 3F map sign → Floor3 패널의 Shop. 현재 일반 navigation/층 진행 조건을 충족해야 열린다. 코드에서 연결이 주석 처리된 3F 메뉴 버튼을 실행 경로로 안내하지 않는다.
7. 작은 역할 칸은 Shop의 Staff 직원 상세와 직원 보관/배치 카드에서 확인한다. 인트로/로딩 브랜드 한글 로고2개는 아직 남아 있다.

## 원본 보존·인코딩·검수 중 글꼴 처리

작업 시작 때7,218파일의 크기/SHA256 기준을 확보하고 메타데이터로 refs/heads/26/12/28_QA.03 및 HEAD807968ad3c5fce40fb60933c62265dd5c14b5f8e를 읽었다. 로컬 전체가 해당 커밋과 같다고 가정하지 않았다. Git 명령·커밋·브랜치·롤백·Discard·프로젝트 복사·worktree·백업 Scene/Prefab을 만들지 않았다. 원본3개 Scene의 표시 연결은 필요한 범위만 텍스트 편집했으며 사용자 Scene을 강제 저장/폐기하지 않았다.

파일별 CP949/UTF-8/BOM/CRLF를 구분해 수정했다. 기존 전체 CSV/asset/json 중 번역 정본을 제외한350개는 시작 SHA256과 전부 같다. 시작 해시 기준에 포함된 기존 이미지·meta·데이터·Package/ProjectSettings·조사 문서는 동일하다. 원본 아트는 수정하지 않고 별도의 영어 자산을 추가했다. JSON 번역 정본의 LF를 유지했으며 새 Coverage.csv는 한국어 열람용 UTF-8 BOM/CRLF다. 신규 자산29파일과 폴더1개의 meta30개가 정상이며 GUID30개는 전체 Assets에서 각1개만 매칭된다.

초기 캡처가 원본 동적 TMP 글꼴 캐시에 일부 문자를 추가하는 문제를 발견했다. 시작 해시와 정확히 일치하는 바이트를 확인해 보존 상태로 복구하고, 최초 활성화와 지연 생성되는 입장 불가 UI 이전에 fresh font/material을 분리했다. 각 분야의 glyph/character/dirty 메모리 가드와 종료 후 파일 해시를 추가했고 최종 새 프로세스에서도3글꼴이 모두 시작 상태와 같다. 전역 TMP/패키지 설정이나 종료 callback은 수정하지 않았다.

| 보존 파일 | 작업 시작=최종 SHA256 |
|---|---|
| Dovemayo_gothic SDF.asset | d08f187b847139a4977dce1768abfaac13180af48b68fc2755abba46c0e61e36 |
| 영덕대게체(상점 타이틀).asset | 9bdf9844a715af0218f33d951b44cfdbe58a471b22889671c78414247ad31f95 |
| 영덕대게체.asset | 0d29b8e76f375ee57e5982389e9b9b359ca6e65e836e961ccae6ec639a57eb69 |

직전 커밋 제외 대상이던 앞의2글꼴을 포함해 시작 때 있던 사용자 변경을 이번 기능 파일 후보에 넣지 않았다. 다른 원본 파일도 시작 상태와 동일한 것은 이번 작업 변경으로 집계하지 않았다. Working/held-font-preservation.json, data-preservation-audit.json 및 functional-change-audit-final.json이 근거다.

## 커밋 후보와 제외 후보

**기능·문서 후보193파일 = 기존 수정132 + 신규61, 필요한 meta30개 포함. 삭제0.** 이는 Git 상태가 아닌 작업 시작 SHA256과의 차이이며 이미 존재하던 사용자 변경은 분리했다. 실제 커밋은 사용자가 한다.

| 묶음 | 수정 | 신규 | 합계 |
|---|---:|---:|---:|
| Editor 검수 코드·입력·메타 | 3 | 24 | 27 |
| UI Prefab | 15 | 0 | 15 |
| 런타임 번역·이미지·메타 | 7 | 19 | 26 |
| Scene 표시 연결 | 3 | 0 | 3 |
| 런타임 코드·메타 | 104 | 16 | 120 |
| 결과 문서 | 0 | 2 | 2 |

포함 후보는 아래193파일 전부다. 실행용 영어 tutorial PNG와 그 meta는 Resources에 있어 포함한다. Logs/Localization/L10N_EN_02의 보고서/원본 캡처/작업 조각/임시 패치/프롬프트/정규화 스크립트, Temp, Library, 생성 도구의 외부 출력은 기능 파일 수와 커밋 후보에서 제외한다. 원본 글꼴3개, 승인 미정 원본 브랜드2개, 기존 L10N-00/01A 문서, 무관한 사용자 변경도 제외한다. Logs는 현 로컬 검수 근거로 보존했다.

### 전체 변경 파일 목록

| 번호 | 상태 | 파일 |
|---:|---|---|
| 1 | 신규 | [Assets/Editor/PandaRestaurant/Localization/EN02CommonChecks.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02CommonChecks.cs>) |
| 2 | 신규 | [Assets/Editor/PandaRestaurant/Localization/EN02CommonChecks.cs.meta](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02CommonChecks.cs.meta>) |
| 3 | 신규 | [Assets/Editor/PandaRestaurant/Localization/EN02CommonMailChecks.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02CommonMailChecks.cs>) |
| 4 | 신규 | [Assets/Editor/PandaRestaurant/Localization/EN02CommonMailChecks.cs.meta](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02CommonMailChecks.cs.meta>) |
| 5 | 신규 | [Assets/Editor/PandaRestaurant/Localization/EN02CommonPresentationChecks.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02CommonPresentationChecks.cs>) |
| 6 | 신규 | [Assets/Editor/PandaRestaurant/Localization/EN02CommonPresentationChecks.cs.meta](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02CommonPresentationChecks.cs.meta>) |
| 7 | 신규 | [Assets/Editor/PandaRestaurant/Localization/EN02DialogueChecks.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02DialogueChecks.cs>) |
| 8 | 신규 | [Assets/Editor/PandaRestaurant/Localization/EN02DialogueChecks.cs.meta](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02DialogueChecks.cs.meta>) |
| 9 | 신규 | [Assets/Editor/PandaRestaurant/Localization/EN02ImageChecks.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02ImageChecks.cs>) |
| 10 | 신규 | [Assets/Editor/PandaRestaurant/Localization/EN02ImageChecks.cs.meta](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02ImageChecks.cs.meta>) |
| 11 | 신규 | [Assets/Editor/PandaRestaurant/Localization/EN02Json.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02Json.cs>) |
| 12 | 신규 | [Assets/Editor/PandaRestaurant/Localization/EN02Json.cs.meta](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02Json.cs.meta>) |
| 13 | 신규 | [Assets/Editor/PandaRestaurant/Localization/EN02SerializedLayout.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02SerializedLayout.cs>) |
| 14 | 신규 | [Assets/Editor/PandaRestaurant/Localization/EN02SerializedLayout.cs.meta](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02SerializedLayout.cs.meta>) |
| 15 | 신규 | [Assets/Editor/PandaRestaurant/Localization/EN02ShopChecks.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02ShopChecks.cs>) |
| 16 | 신규 | [Assets/Editor/PandaRestaurant/Localization/EN02ShopChecks.cs.meta](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02ShopChecks.cs.meta>) |
| 17 | 신규 | [Assets/Editor/PandaRestaurant/Localization/EN02StaffChecks.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02StaffChecks.cs>) |
| 18 | 신규 | [Assets/Editor/PandaRestaurant/Localization/EN02StaffChecks.cs.meta](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02StaffChecks.cs.meta>) |
| 19 | 신규 | [Assets/Editor/PandaRestaurant/Localization/EN02VerificationInputs.json](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02VerificationInputs.json>) |
| 20 | 신규 | [Assets/Editor/PandaRestaurant/Localization/EN02VerificationInputs.json.meta](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02VerificationInputs.json.meta>) |
| 21 | 신규 | [Assets/Editor/PandaRestaurant/Localization/EN02WorldSignChecks.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02WorldSignChecks.cs>) |
| 22 | 신규 | [Assets/Editor/PandaRestaurant/Localization/EN02WorldSignChecks.cs.meta](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02WorldSignChecks.cs.meta>) |
| 23 | 신규 | [Assets/Editor/PandaRestaurant/Localization/PandaEnglishVerification.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/PandaEnglishVerification.cs>) |
| 24 | 신규 | [Assets/Editor/PandaRestaurant/Localization/PandaEnglishVerification.cs.meta](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/PandaEnglishVerification.cs.meta>) |
| 25 | 수정 | [Assets/Editor/PandaRestaurant/Localization/PandaLocalizationPreviewWindow.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/PandaLocalizationPreviewWindow.cs>) |
| 26 | 수정 | [Assets/Editor/PandaRestaurant/StaffDataValidation/PopupStoreApprovedUiEvidence.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/StaffDataValidation/PopupStoreApprovedUiEvidence.cs>) |
| 27 | 수정 | [Assets/Editor/PandaRestaurant/StaffDataValidation/PopupStoreResultTests.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/StaffDataValidation/PopupStoreResultTests.cs>) |
| 28 | 수정 | [Assets/Prefabs/UI/UIChallenge/UI Challenge Tab Slot.prefab](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Prefabs/UI/UIChallenge/UI Challenge Tab Slot.prefab>) |
| 29 | 수정 | [Assets/Prefabs/UI/UIGacha/GachaCard Slot.prefab](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Prefabs/UI/UIGacha/GachaCard Slot.prefab>) |
| 30 | 수정 | [Assets/Prefabs/UI/UIMailbox/MailBox Slot.prefab](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Prefabs/UI/UIMailbox/MailBox Slot.prefab>) |
| 31 | 수정 | [Assets/Prefabs/UI/UIManagement/Set Count Group.prefab](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Prefabs/UI/UIManagement/Set Count Group.prefab>) |
| 32 | 수정 | [Assets/Prefabs/UI/UIManagement/UI Management Layout Staff Slot.prefab](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Prefabs/UI/UIManagement/UI Management Layout Staff Slot.prefab>) |
| 33 | 수정 | [Assets/Prefabs/UI/UIPictorialBook/UI Customer Skin Slot.prefab](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Prefabs/UI/UIPictorialBook/UI Customer Skin Slot.prefab>) |
| 34 | 수정 | [Assets/Prefabs/UI/UIPictorialBook/UI Customer Slot.prefab](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Prefabs/UI/UIPictorialBook/UI Customer Slot.prefab>) |
| 35 | 수정 | [Assets/Prefabs/UI/UIPictorialBook/UI Order Food Slot.prefab](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Prefabs/UI/UIPictorialBook/UI Order Food Slot.prefab>) |
| 36 | 수정 | [Assets/Prefabs/UI/UIPictorialBook/UIStatusPreview Slot.prefab](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Prefabs/UI/UIPictorialBook/UIStatusPreview Slot.prefab>) |
| 37 | 수정 | [Assets/Prefabs/UI/UIPictorialBook/UIStatusSlot.prefab](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Prefabs/UI/UIPictorialBook/UIStatusSlot.prefab>) |
| 38 | 수정 | [Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurant FoodType Slot.prefab](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurant FoodType Slot.prefab>) |
| 39 | 수정 | [Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurantAdminTabSlot.prefab](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurantAdminTabSlot.prefab>) |
| 40 | 수정 | [Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurantStaffSlot.prefab](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurantStaffSlot.prefab>) |
| 41 | 수정 | [Assets/Prefabs/UI/UIStaffSkin/UIStaffSkinSlot.prefab](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Prefabs/UI/UIStaffSkin/UIStaffSkinSlot.prefab>) |
| 42 | 수정 | [Assets/Prefabs/UI/UserReport UI .prefab](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Prefabs/UI/UserReport UI .prefab>) |
| 43 | 신규 | [Assets/Resources/LocalizationImages.meta](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages.meta>) |
| 44 | 신규 | [Assets/Resources/LocalizationImages/Food19-en.png](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/Food19-en.png>) |
| 45 | 신규 | [Assets/Resources/LocalizationImages/Food19-en.png.meta](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/Food19-en.png.meta>) |
| 46 | 신규 | [Assets/Resources/LocalizationImages/Food19-thumbnail-en.png](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/Food19-thumbnail-en.png>) |
| 47 | 신규 | [Assets/Resources/LocalizationImages/Food19-thumbnail-en.png.meta](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/Food19-thumbnail-en.png.meta>) |
| 48 | 신규 | [Assets/Resources/LocalizationImages/GachaAvailableItems.en.png](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaAvailableItems.en.png>) |
| 49 | 신규 | [Assets/Resources/LocalizationImages/GachaAvailableItems.en.png.meta](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaAvailableItems.en.png.meta>) |
| 50 | 신규 | [Assets/Resources/LocalizationImages/MailClaimed.en.png](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MailClaimed.en.png>) |
| 51 | 신규 | [Assets/Resources/LocalizationImages/MailClaimed.en.png.meta](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MailClaimed.en.png.meta>) |
| 52 | 신규 | [Assets/Resources/LocalizationImages/MailRead.en.png](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MailRead.en.png>) |
| 53 | 신규 | [Assets/Resources/LocalizationImages/MailRead.en.png.meta](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MailRead.en.png.meta>) |
| 54 | 신규 | [Assets/Resources/LocalizationImages/Milk.en.png](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/Milk.en.png>) |
| 55 | 신규 | [Assets/Resources/LocalizationImages/Milk.en.png.meta](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/Milk.en.png.meta>) |
| 56 | 신규 | [Assets/Resources/LocalizationImages/PopupStoreTutorialGameplay.en.png](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/PopupStoreTutorialGameplay.en.png>) |
| 57 | 신규 | [Assets/Resources/LocalizationImages/PopupStoreTutorialGameplay.en.png.meta](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/PopupStoreTutorialGameplay.en.png.meta>) |
| 58 | 신규 | [Assets/Resources/LocalizationImages/TokenExchangeTitle.en.png](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/TokenExchangeTitle.en.png>) |
| 59 | 신규 | [Assets/Resources/LocalizationImages/TokenExchangeTitle.en.png.meta](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/TokenExchangeTitle.en.png.meta>) |
| 60 | 수정 | [Assets/Resources/PandaLocale.json](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/PandaLocale.json>) |
| 61 | 신규 | [Assets/Resources/PandaLocalizedSprites.asset](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/PandaLocalizedSprites.asset>) |
| 62 | 신규 | [Assets/Resources/PandaLocalizedSprites.asset.meta](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/PandaLocalizedSprites.asset.meta>) |
| 63 | 수정 | [Assets/Resources/UI/GachaCollection/TokenExchangeEntryButton.prefab](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/UI/GachaCollection/TokenExchangeEntryButton.prefab>) |
| 64 | 수정 | [Assets/Resources/UI/GachaCollection/TokenExchangeView.prefab](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/UI/GachaCollection/TokenExchangeView.prefab>) |
| 65 | 수정 | [Assets/Resources/UI/PopupStore/Account/PopupStorePhasePreviewView.prefab](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/UI/PopupStore/Account/PopupStorePhasePreviewView.prefab>) |
| 66 | 수정 | [Assets/Resources/UI/PopupStore/Account/PopupStorePhaseRewardView.prefab](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/UI/PopupStore/Account/PopupStorePhaseRewardView.prefab>) |
| 67 | 수정 | [Assets/Resources/UI/PopupStore/UIPopupStore.prefab](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/UI/PopupStore/UIPopupStore.prefab>) |
| 68 | 수정 | [Assets/Resources/UI/UIPopup.prefab](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/UI/UIPopup.prefab>) |
| 69 | 수정 | [Assets/Scenes/IntroScene.unity](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scenes/IntroScene.unity>) |
| 70 | 수정 | [Assets/Scenes/LoadingScene.unity](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scenes/LoadingScene.unity>) |
| 71 | 수정 | [Assets/Scenes/Stage1.unity](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scenes/Stage1.unity>) |
| 72 | 수정 | [Assets/Scripts/Manager/MailManager.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/Manager/MailManager.cs>) |
| 73 | 수정 | [Assets/Scripts/Manager/PopupManager.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/Manager/PopupManager.cs>) |
| 74 | 수정 | [Assets/Scripts/Manager/UnlockConditionManager.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/Manager/UnlockConditionManager.cs>) |
| 75 | 수정 | [Assets/Scripts/MiniGame/MiniGame1/MiniGame1_ButtonSlot.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/MiniGame/MiniGame1/MiniGame1_ButtonSlot.cs>) |
| 76 | 수정 | [Assets/Scripts/MiniGame/MiniGame1/MiniGame1.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/MiniGame/MiniGame1/MiniGame1.cs>) |
| 77 | 수정 | [Assets/Scripts/MiniGame/MiniGame1/MiniGame1SelectFrameItemImage.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/MiniGame/MiniGame1/MiniGame1SelectFrameItemImage.cs>) |
| 78 | 수정 | [Assets/Scripts/MiniGame/UIMiniGameResultGroup.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/MiniGame/UIMiniGameResultGroup.cs>) |
| 79 | 수정 | [Assets/Scripts/NPC/CustomerEncounterPresentation.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/NPC/CustomerEncounterPresentation.cs>) |
| 80 | 수정 | [Assets/Scripts/Server/BackendManager.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/Server/BackendManager.cs>) |
| 81 | 수정 | [Assets/Scripts/Staff/StaffWaiter.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/Staff/StaffWaiter.cs>) |
| 82 | 수정 | [Assets/Scripts/Table/TableButton.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/Table/TableButton.cs>) |
| 83 | 수정 | [Assets/Scripts/Tutorial/FeverTutorial.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/Tutorial/FeverTutorial.cs>) |
| 84 | 수정 | [Assets/Scripts/Tutorial/FirstTutorial.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/Tutorial/FirstTutorial.cs>) |
| 85 | 수정 | [Assets/Scripts/Tutorial/FloorUnlockTutorial.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/Tutorial/FloorUnlockTutorial.cs>) |
| 86 | 수정 | [Assets/Scripts/Tutorial/FurnitureTutorial.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/Tutorial/FurnitureTutorial.cs>) |
| 87 | 수정 | [Assets/Scripts/Tutorial/GachaTutorial.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/Tutorial/GachaTutorial.cs>) |
| 88 | 수정 | [Assets/Scripts/Tutorial/QuestProgressGuidance.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/Tutorial/QuestProgressGuidance.cs>) |
| 89 | 수정 | [Assets/Scripts/Tutorial/RecipeTutorial.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/Tutorial/RecipeTutorial.cs>) |
| 90 | 수정 | [Assets/Scripts/Tutorial/UITutorialDescriptionNPC.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/Tutorial/UITutorialDescriptionNPC.cs>) |
| 91 | 수정 | [Assets/Scripts/UI/층잠금/UIFloorLock.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/층잠금/UIFloorLock.cs>) |
| 92 | 수정 | [Assets/Scripts/UI/Ad/UIAdPopup.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/Ad/UIAdPopup.cs>) |
| 93 | 수정 | [Assets/Scripts/UI/ChallengeUI/UIChallengeTabSlot.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/ChallengeUI/UIChallengeTabSlot.cs>) |
| 94 | 수정 | [Assets/Scripts/UI/ChallengeUI/UIMainChallenge.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/ChallengeUI/UIMainChallenge.cs>) |
| 95 | 수정 | [Assets/Scripts/UI/Floor3UI/PopupStoreBusinessClock.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/Floor3UI/PopupStoreBusinessClock.cs>) |
| 96 | 수정 | [Assets/Scripts/UI/Floor3UI/PopupStoreCurrentGradeHud.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/Floor3UI/PopupStoreCurrentGradeHud.cs>) |
| 97 | 신규 | [Assets/Scripts/UI/Floor3UI/PopupStoreEnglishPresentation.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/Floor3UI/PopupStoreEnglishPresentation.cs>) |
| 98 | 신규 | [Assets/Scripts/UI/Floor3UI/PopupStoreEnglishPresentation.cs.meta](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/Floor3UI/PopupStoreEnglishPresentation.cs.meta>) |
| 99 | 수정 | [Assets/Scripts/UI/Floor3UI/PopupStoreGradeSession.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/Floor3UI/PopupStoreGradeSession.cs>) |
| 100 | 수정 | [Assets/Scripts/UI/Floor3UI/PopupStorePhasePreview.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/Floor3UI/PopupStorePhasePreview.cs>) |
| 101 | 수정 | [Assets/Scripts/UI/Floor3UI/PopupStorePhasePreviewPolish.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/Floor3UI/PopupStorePhasePreviewPolish.cs>) |
| 102 | 수정 | [Assets/Scripts/UI/Floor3UI/PopupStorePhasePreviewView.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/Floor3UI/PopupStorePhasePreviewView.cs>) |
| 103 | 수정 | [Assets/Scripts/UI/Floor3UI/PopupStorePhaseRewardPresentation.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/Floor3UI/PopupStorePhaseRewardPresentation.cs>) |
| 104 | 수정 | [Assets/Scripts/UI/Floor3UI/PopupStoreResultPanel.AccountRecovery.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/Floor3UI/PopupStoreResultPanel.AccountRecovery.cs>) |
| 105 | 수정 | [Assets/Scripts/UI/Floor3UI/PopupStoreResultPanel.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/Floor3UI/PopupStoreResultPanel.cs>) |
| 106 | 수정 | [Assets/Scripts/UI/Floor3UI/PopupStoreResultPanel.PhasePreview.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/Floor3UI/PopupStoreResultPanel.PhasePreview.cs>) |
| 107 | 수정 | [Assets/Scripts/UI/Floor3UI/PopupStoreScore.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/Floor3UI/PopupStoreScore.cs>) |
| 108 | 수정 | [Assets/Scripts/UI/Floor3UI/PopupStoreStartPanel.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/Floor3UI/PopupStoreStartPanel.cs>) |
| 109 | 수정 | [Assets/Scripts/UI/Floor3UI/UIFloor3.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/Floor3UI/UIFloor3.cs>) |
| 110 | 수정 | [Assets/Scripts/UI/FurnitureUI/UIFurniture.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/FurnitureUI/UIFurniture.cs>) |
| 111 | 수정 | [Assets/Scripts/UI/FurnitureUI/UIFurniturePreview.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/FurnitureUI/UIFurniturePreview.cs>) |
| 112 | 수정 | [Assets/Scripts/UI/GachaUI/GachaAcquisitionBadge.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/GachaUI/GachaAcquisitionBadge.cs>) |
| 113 | 수정 | [Assets/Scripts/UI/GachaUI/GachaCollectionMachineHud.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/GachaUI/GachaCollectionMachineHud.cs>) |
| 114 | 수정 | [Assets/Scripts/UI/GachaUI/GachaPaymentChoiceView.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/GachaUI/GachaPaymentChoiceView.cs>) |
| 115 | 수정 | [Assets/Scripts/UI/GachaUI/StaffGachaResultPresentation.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/GachaUI/StaffGachaResultPresentation.cs>) |
| 116 | 수정 | [Assets/Scripts/UI/GachaUI/TokenExchangeView.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/GachaUI/TokenExchangeView.cs>) |
| 117 | 수정 | [Assets/Scripts/UI/GachaUI/UIGachaCardSlot.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/GachaUI/UIGachaCardSlot.cs>) |
| 118 | 수정 | [Assets/Scripts/UI/GachaUI/UIGachaCollection.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/GachaUI/UIGachaCollection.cs>) |
| 119 | 수정 | [Assets/Scripts/UI/GachaUI/UIGachaPayment.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/GachaUI/UIGachaPayment.cs>) |
| 120 | 수정 | [Assets/Scripts/UI/GachaUI/UIItemGacha.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/GachaUI/UIItemGacha.cs>) |
| 121 | 수정 | [Assets/Scripts/UI/GachaUI/UISkinGacha.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/GachaUI/UISkinGacha.cs>) |
| 122 | 수정 | [Assets/Scripts/UI/GachaUI/UISkinGachaCard.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/GachaUI/UISkinGachaCard.cs>) |
| 123 | 수정 | [Assets/Scripts/UI/GachaUI/UIStaffGacha.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/GachaUI/UIStaffGacha.cs>) |
| 124 | 수정 | [Assets/Scripts/UI/Kitchen/UIBurnerTimer.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/Kitchen/UIBurnerTimer.cs>) |
| 125 | 수정 | [Assets/Scripts/UI/Kitchen/UIKitchen.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/Kitchen/UIKitchen.cs>) |
| 126 | 수정 | [Assets/Scripts/UI/Kitchen/UIKitchenPreview.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/Kitchen/UIKitchenPreview.cs>) |
| 127 | 신규 | [Assets/Scripts/UI/MailUI/PandaMailPresentation.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/MailUI/PandaMailPresentation.cs>) |
| 128 | 신규 | [Assets/Scripts/UI/MailUI/PandaMailPresentation.cs.meta](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/MailUI/PandaMailPresentation.cs.meta>) |
| 129 | 수정 | [Assets/Scripts/UI/MailUI/UIMailbox.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/MailUI/UIMailbox.cs>) |
| 130 | 수정 | [Assets/Scripts/UI/MailUI/UIMailDetailPopup.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/MailUI/UIMailDetailPopup.cs>) |
| 131 | 수정 | [Assets/Scripts/UI/MailUI/UIMailSlot.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/MailUI/UIMailSlot.cs>) |
| 132 | 수정 | [Assets/Scripts/UI/ManagementUI/StaffPreview/UIManagementStaffPreview.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/ManagementUI/StaffPreview/UIManagementStaffPreview.cs>) |
| 133 | 수정 | [Assets/Scripts/UI/ManagementUI/UIManagement.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/ManagementUI/UIManagement.cs>) |
| 134 | 수정 | [Assets/Scripts/UI/ManagementUI/UIManagementLayoutStaffSlot.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/ManagementUI/UIManagementLayoutStaffSlot.cs>) |
| 135 | 수정 | [Assets/Scripts/UI/ManagementUI/UIManagementSetCount.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/ManagementUI/UIManagementSetCount.cs>) |
| 136 | 수정 | [Assets/Scripts/UI/ManagementUI/UIManagementSetEffect.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/ManagementUI/UIManagementSetEffect.cs>) |
| 137 | 수정 | [Assets/Scripts/UI/MiniGameUI/UIMiniGame.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/MiniGameUI/UIMiniGame.cs>) |
| 138 | 신규 | [Assets/Scripts/UI/PandaBackendPresentation.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PandaBackendPresentation.cs>) |
| 139 | 신규 | [Assets/Scripts/UI/PandaBackendPresentation.cs.meta](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PandaBackendPresentation.cs.meta>) |
| 140 | 신규 | [Assets/Scripts/UI/PandaEnglish.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PandaEnglish.cs>) |
| 141 | 신규 | [Assets/Scripts/UI/PandaEnglish.cs.meta](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PandaEnglish.cs.meta>) |
| 142 | 신규 | [Assets/Scripts/UI/PandaEnglishResolver.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PandaEnglishResolver.cs>) |
| 143 | 신규 | [Assets/Scripts/UI/PandaEnglishResolver.cs.meta](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PandaEnglishResolver.cs.meta>) |
| 144 | 신규 | [Assets/Scripts/UI/PandaLocalizedImage.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PandaLocalizedImage.cs>) |
| 145 | 신규 | [Assets/Scripts/UI/PandaLocalizedImage.cs.meta](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PandaLocalizedImage.cs.meta>) |
| 146 | 수정 | [Assets/Scripts/UI/PandaLocalizedLabel.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PandaLocalizedLabel.cs>) |
| 147 | 신규 | [Assets/Scripts/UI/PandaLocalizedSpriteCatalog.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PandaLocalizedSpriteCatalog.cs>) |
| 148 | 신규 | [Assets/Scripts/UI/PandaLocalizedSpriteCatalog.cs.meta](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PandaLocalizedSpriteCatalog.cs.meta>) |
| 149 | 신규 | [Assets/Scripts/UI/PictorialBookUI/Status/PandaStatusPresentation.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PictorialBookUI/Status/PandaStatusPresentation.cs>) |
| 150 | 신규 | [Assets/Scripts/UI/PictorialBookUI/Status/PandaStatusPresentation.cs.meta](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PictorialBookUI/Status/PandaStatusPresentation.cs.meta>) |
| 151 | 수정 | [Assets/Scripts/UI/PictorialBookUI/Status/UIStatusItemPreview.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PictorialBookUI/Status/UIStatusItemPreview.cs>) |
| 152 | 수정 | [Assets/Scripts/UI/PictorialBookUI/Status/UIStatusPreview.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PictorialBookUI/Status/UIStatusPreview.cs>) |
| 153 | 수정 | [Assets/Scripts/UI/PictorialBookUI/Status/UIStatusPreviewSlot.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PictorialBookUI/Status/UIStatusPreviewSlot.cs>) |
| 154 | 수정 | [Assets/Scripts/UI/PictorialBookUI/Status/UIStatusSlot.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PictorialBookUI/Status/UIStatusSlot.cs>) |
| 155 | 수정 | [Assets/Scripts/UI/PictorialBookUI/UICustomerView.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PictorialBookUI/UICustomerView.cs>) |
| 156 | 수정 | [Assets/Scripts/UI/PictorialBookUI/UIOrderFoodSlot.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PictorialBookUI/UIOrderFoodSlot.cs>) |
| 157 | 수정 | [Assets/Scripts/UI/PictorialBookUI/UIPictorialBookCustomerSkin.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PictorialBookUI/UIPictorialBookCustomerSkin.cs>) |
| 158 | 수정 | [Assets/Scripts/UI/PictorialBookUI/UIPictorialBookCustomerSkinSlot.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PictorialBookUI/UIPictorialBookCustomerSkinSlot.cs>) |
| 159 | 수정 | [Assets/Scripts/UI/PictorialBookUI/UIPictorialBookGachaItemView.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PictorialBookUI/UIPictorialBookGachaItemView.cs>) |
| 160 | 수정 | [Assets/Scripts/UI/PopupUI/UIPopup.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PopupUI/UIPopup.cs>) |
| 161 | 수정 | [Assets/Scripts/UI/RecipeUI/UIFoodType.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/RecipeUI/UIFoodType.cs>) |
| 162 | 수정 | [Assets/Scripts/UI/RecipeUI/UIRecipePreview.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/RecipeUI/UIRecipePreview.cs>) |
| 163 | 수정 | [Assets/Scripts/UI/RecipeUI/UIRecipeSelectSlot.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/RecipeUI/UIRecipeSelectSlot.cs>) |
| 164 | 수정 | [Assets/Scripts/UI/RecipeUI/UIRecipeTab.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/RecipeUI/UIRecipeTab.cs>) |
| 165 | 수정 | [Assets/Scripts/UI/RestaurantAdminUI/UIFloorButtonGroup.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/RestaurantAdminUI/UIFloorButtonGroup.cs>) |
| 166 | 수정 | [Assets/Scripts/UI/RestaurantAdminUI/UIFurnitureTab.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/RestaurantAdminUI/UIFurnitureTab.cs>) |
| 167 | 수정 | [Assets/Scripts/UI/RestaurantAdminUI/UIKitchenTab.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/RestaurantAdminUI/UIKitchenTab.cs>) |
| 168 | 수정 | [Assets/Scripts/UI/RestaurantAdminUI/UIRestaurantAdminSlot.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/RestaurantAdminUI/UIRestaurantAdminSlot.cs>) |
| 169 | 수정 | [Assets/Scripts/UI/RestaurantAdminUI/UIStaffTab.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/RestaurantAdminUI/UIStaffTab.cs>) |
| 170 | 수정 | [Assets/Scripts/UI/RestaurantAdminUI/UIStaffTabSlot.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/RestaurantAdminUI/UIStaffTabSlot.cs>) |
| 171 | 수정 | [Assets/Scripts/UI/SettingUI/UISetting.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/SettingUI/UISetting.cs>) |
| 172 | 수정 | [Assets/Scripts/UI/SettingUI/UISettingUserId.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/SettingUI/UISettingUserId.cs>) |
| 173 | 수정 | [Assets/Scripts/UI/StaffUI/UIRestaurantAdminStaffSlot.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/StaffUI/UIRestaurantAdminStaffSlot.cs>) |
| 174 | 수정 | [Assets/Scripts/UI/StaffUI/UIStaff.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/StaffUI/UIStaff.cs>) |
| 175 | 수정 | [Assets/Scripts/UI/StaffUI/UIStaffPreview.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/StaffUI/UIStaffPreview.cs>) |
| 176 | 수정 | [Assets/Scripts/UI/StaffUI/UIStaffSelectSlot.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/StaffUI/UIStaffSelectSlot.cs>) |
| 177 | 수정 | [Assets/Scripts/UI/StaffUI/UIStaffSkillEffect.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/StaffUI/UIStaffSkillEffect.cs>) |
| 178 | 수정 | [Assets/Scripts/UI/StaffUI/UIStaffSkin.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/StaffUI/UIStaffSkin.cs>) |
| 179 | 수정 | [Assets/Scripts/UI/StaffUI/UIStaffSkinSlot.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/StaffUI/UIStaffSkinSlot.cs>) |
| 180 | 수정 | [Assets/Scripts/UI/UIButtonImageText.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/UIButtonImageText.cs>) |
| 181 | 수정 | [Assets/Scripts/UI/UIFloorEquipButton.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/UIFloorEquipButton.cs>) |
| 182 | 수정 | [Assets/Scripts/UI/UIImageAndText.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/UIImageAndText.cs>) |
| 183 | 수정 | [Assets/Scripts/UI/UIImageSlot.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/UIImageSlot.cs>) |
| 184 | 수정 | [Assets/Scripts/UI/UITabSlot.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/UITabSlot.cs>) |
| 185 | 수정 | [Assets/Scripts/UI/UITimeDisplay.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/UITimeDisplay.cs>) |
| 186 | 수정 | [Assets/Scripts/UI/UpgradeUI/UIRecipeUpgrade.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/UpgradeUI/UIRecipeUpgrade.cs>) |
| 187 | 수정 | [Assets/Scripts/UI/UpgradeUI/UIStaffUpgrade.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/UpgradeUI/UIStaffUpgrade.cs>) |
| 188 | 수정 | [Assets/Scripts/UI/UpgradeUI/UIUpgradeAreaGroup.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/UpgradeUI/UIUpgradeAreaGroup.cs>) |
| 189 | 수정 | [Assets/Scripts/UI/UpgradeUI/UIUpgradeStaffLevelArea.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/UpgradeUI/UIUpgradeStaffLevelArea.cs>) |
| 190 | 수정 | [Assets/Scripts/UI/UserReportUI/UIUserReport.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/UserReportUI/UIUserReport.cs>) |
| 191 | 수정 | [Assets/Scripts/Utility/Utility.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/Utility/Utility.cs>) |
| 192 | 신규 | [Docs/Localization/L10N_EN_02_Coverage.csv](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Docs/Localization/L10N_EN_02_Coverage.csv>) |
| 193 | 신규 | [Docs/Localization/L10N_EN_02_Result.md](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Docs/Localization/L10N_EN_02_Result.md>) |

## 제안 Commit Summary / Description

Summary: 영어 전역 표시 연결과 실제 UI 영역 검수 적용

Description:

- 상품·직원·아이템·손님·대사·공통 화면을 안정된 ID와 전체 문장 템플릿으로 영어 연결
- 언어/데이터/재사용 갱신과 원래 기능 판정을 분리하고 한국어·기존3외국어 동작 보존
- 개별 UI typography, 카드 표시형, 영어 이미지8쌍과 실제 tutorial 캡처 연결
- 실제 TMP/Prefab/Canvas의3해상도 검수와5언어 회귀·데이터/글꼴 보존 근거 추가
- 브랜드 로고2개와 높이10인 직무 칸2곳의 가독성 및 정상 Play/Android/원어민 승인 잔여 명시

실제 커밋·푸시·머지·브랜치 변경은 수행하지 않았다.


</details>
