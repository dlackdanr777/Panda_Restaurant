# 모두의 레스토랑 — L10N-00 다섯 언어 지원 사전 조사

작성일: 2026-12-30 KST. 조사 방식: 원본 프로젝트의 읽기 전용 정적 분석과 기존 이미지 미리보기. 구현·번역 납품·Unity 기능 검증 문서가 아닙니다.

## 1. 최종 판정

**추가 확인 필요**로 판정합니다. 지원 목표는 한국어(기준)·영어·일본어·간체·번체의 다섯 언어를 유지한 L10N-01 대표 화면 구현으로 제안합니다. 이번 조사에서 구현을 시작하지 않았습니다.

공통 언어 선택·저장·알림·키 조회 구조는 이미 있어 동일 기반의 확장이 가능합니다. 번체 전용 게임 시스템이나 광범위한 전용 UI가 필요하다는 근거는 발견하지 못했습니다. 그러나 대표 원본 폰트에 일본어 한자·중국어 통합한자 매핑이 없고, 이미지와 외부 문구의 전체 범위가 미확정입니다. 따라서 사용자의 조건부 승인을 전체 비용이 작다는 결론으로 바꾸지 않았습니다.

**CSV의 대상 분류는 고유 단위 2,035개 / 표시 공급 위치 2,343곳 / 그중 보간·서식 동적 단위 57개입니다. 전체 게임 총량이 아닌 정적 조사 범위의 문맥별 집계입니다. 후보 확인·문장 템플릿 정리·번역 문맥 승인에 따라 추가 또는 병합될 수 있어 엄밀한 수학적 하한으로도 확정하지 않습니다.** 미확인 2,495행과 제외 1,859행은 여기에 더하지 않았습니다. 동적 단위 57개도 2,035개의 부분집합이며 중복 가산하지 않습니다. 2,495행에는 미리보지 않은 참조 이미지 797개가 포함되어 있어, 이를 추가 번역 문장 2,495개로 읽으면 안 됩니다.

## 2. 환경과 조사 제한

| 항목 | 확인 내용 | 한계 |
|---|---|---|
| 작업 경로 | C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant | 원본에서 조사했습니다. 사본·worktree·백업을 만들지 않았습니다. |
| 적용 규칙 | 루트 AGENTS.md. 프로젝트 검색에서 추가 AGENTS.md는 발견하지 못했습니다. | 이번 요청의 Git 전면 금지가 루트의 조회 허용보다 좁은 작업 범위로 적용됩니다. |
| 현재 브랜치 | 26/12/28_QA.03 | .git/HEAD의 ref와 해당 loose ref를 직접 읽었습니다. Git 명령은 사용하지 않았습니다. |
| 현재 HEAD | c82e5781beef99d725a2487f8a25136320e5f8f2 | 제시된 기준과 일치합니다. 로컬 파일이 커밋 내용과 전부 같다는 증명은 아닙니다. |
| 미커밋 상태 | 미확인 | 상태 조회·diff를 하지 않았습니다. 깨끗한 작업 상태라고 판정하지 않습니다. |
| Unity 버전 기록 | ProjectSettings/ProjectVersion.txt: 6000.0.16f1 (ae37dbaefed8) | 실제 Editor 상태·열린 Scene·미저장 변경은 확인하지 않았습니다. |
| 빌드 씬 | FirstLoadingScene, Stage1, LoadingScene, IntroScene 활성. GetHashScene 비활성 | ProjectSettings/EditorBuildSettings.asset의 저장된 설정입니다. 빌드는 미실시입니다. |
| 결과 위치 | 기존 Docs에는 QA 문서가 있고 Localization 보고서는 없었습니다. 요청한 Docs/Localization에 새로 작성했습니다. | 기존 문서 덮어쓰기·Assets 아래 산출물 작성은 하지 않았습니다. |

게임 코드·자산 변경 0, Unity 실행 0, Git 명령 0입니다. 패키지·폰트·라이브러리 설치/다운로드, 서버·계정·광고·결제 호출도 0입니다. Node의 메모리 내 문자열/파일 분석만 이용했으며 조사용 스크립트·테스트 체계·관리 도구 파일을 새로 만들지 않았습니다. Python 실행 파일은 발견되지 않아 해당 분석은 수행되지 않았고, 기존 Node로 분석했습니다.

## 3. 집계의 의미와 완전성

### 3.1 집계 규칙

- 번역단위ID는 조사 문맥과 원문을 묶는 문서용 ID입니다. 최종 게임 키로 확정한 값이 아닙니다. 기존 키가 같은 라벨은 같은 단위로 묶었습니다. 일반 코드 문구는 화면군·역할·원문, 데이터는 데이터 계열·이름/설명 역할·원문으로 구분했습니다. 공통 확인/닫기처럼 의미가 확인되는 항목만 기존 공통 단위와 묶었습니다.
- 연결지점ID는 실제 원문이 있는 C# 리터럴 위치, YAML 필드, CSV의 표시 열, ScriptableObject 필드, 확인한 이미지 사용 위치를 나타냅니다. 동일 UI의 C# 기본값·Prefab 표시 필드·실제 라벨이 각각 한 위치로 기록될 수 있습니다. 따라서 화면 개수·현지화 연결 작업 건수가 아니며, 같은 데이터가 열리는 모든 UI 인스턴스 수나 모든 데이터×소비 화면 조합 수도 아닙니다. 데이터 소비 함수와 재사용 경로는 아래에 별도로 기록했습니다. 향후 키 연결 작업의 정확한 작업 건수는 소비 지점까지 확장한 뒤 확정해야 합니다.
- 동일 직원 스킨이 CSV와 Staff 자산에 중복 정의된 이름/설명 118단위, 퀘스트 needItemId와 같은 물품 이름 7단위, 같은 UI의 교환하기/영업 종료 라벨·Prefab 값·코드 기본값, 캡처와 실제 라벨의 점수/남은 시간/판매대 비우기/포장하기, 공통 오류·가격·성장 안내 등 의미가 같은 중복을 병합했습니다. 소스 위치는 보존했습니다. 반대로 루피는 고객 스킨/직원이라는 다른 캐릭터, 계속하기는 일시정지 복귀/포기 확인 취소, 직원은 상점 탭/카드 유형, 배치하기·배치중은 가구·주방·직원의 Place/Assign 문맥이 달라 별도 단위로 유지하고 CSV 비고에 이유를 남겼습니다.
- 같은 글자라도 기존 done=완료 상태와 claim=받기 행동은 다른 단위입니다. 현재 평점/rating, 가게 평점/shopRating, 평점/stars도 기존 키 구분을 유지했습니다. 코드 기본값과 Prefab 값이 같은 의미·문구이면 한 단위의 복수 위치로 처리했습니다.
- 대상은 표시 API·데이터 로더·기존 키 연결 등의 정적 근거를 확보한 원문 위치입니다. 연결상태가 미연결이면 현지화 키 연결은 아직 없다는 뜻입니다. 대상이라는 분류가 번역·표시·QA 완료를 뜻하지 않습니다.
- 이어붙이기 조각, 동적으로 덮어쓰는지 미분류한 초기 라벨, 예외가 사용자에게 전달되는지 미확인인 문구, 미리보지 않은 이미지 등은 미확인으로 남겼습니다. 특히 조각을 독립 문장 수에 가산하지 않았습니다.
- 동적 57개는 대상 중 보간 또는 {0} 같은 서식 인자를 가진 단위입니다. 이어붙이기 전체를 문장 템플릿으로 정리하면 늘어날 수 있습니다. 숫자가 다른 퀘스트 원문은 현재 원문대로 각각 기록했습니다. 향후 템플릿화하면 단위 수가 줄 수도 있습니다.
- CSV는 UTF-8 BOM, 모든 필드 인용, 쉼표·따옴표·실제 줄바꿈 이스케이프를 사용했습니다. C# 보간식·색상 태그·형식 지정자를 보존했습니다. CSV 원본 필드의 리터럴 역슬래시-n도 유지했으며, 로더의 표시 변환과 구분합니다. Utility.SplitCsvLine(:715–743)은 모든 따옴표를 제거하는 구현이므로 RFC 방식으로 추출한 원문과 런타임 정규화가 다를 수 있습니다. 예를 들어 목록의 누적 코인 10","000획득은 런타임에 누적 코인 10,000획득, 매니저 "포야" 고용하기는 매니저 포야 고용하기로 표시됩니다. L10N-01에서는 이 표시 결과를 기준으로 키 연결하되 원본 표를 자동 재작성하면 안 됩니다.

### 3.2 조사 범위

Assets/Scripts의 C# 717개를 확인했습니다. 712개는 UTF-8 strict 또는 CP949/EUC-KR strict로 읽었고, 아래 5개는 혼합/손상 바이트가 있어 일부 해독만 가능했습니다. 주된 C# 목록은 712개에서 추출한 한국어 리터럴과 명확한 영문 표시 호출 후보를 사용했습니다. 주석은 리터럴 수에서 제외했습니다. 영어 리터럴의 모든 경로를 완전 추출했다고 주장하지 않습니다.

해독 유보 파일은 Muks/Tween/Sequence.cs, NPC/Skill/CustomerFoodPriceUpSkill.cs, NPC/Skill/CustomerOrderCountUpSkill.cs, UI/SettingUI/UISettingUserId.cs, UserData/UserInfo.cs입니다. UISettingUserId.cs:28의 UserID 복사 완료 안내는 표시 호출을 확인했지만 정확한 원문은 미확인으로 기록했습니다. 손상으로 보이는 부분을 추정 복구하거나 원본 인코딩을 바꾸지 않았습니다.

Unity YAML 171개(씬 66, Prefab 105)의 TMP/기존 Text 필드 792곳을 추출했습니다. 활성 씬과 확인된 Resources 루트의 직렬화 참조망 안에는 673곳이 있습니다. 참조망에 있다는 사실은 해당 오브젝트가 활성·가시 상태라는 증명이 아닙니다. YAML의 다중 물리 줄 접힘과 Unicode escape를 복원했습니다. TMP 외의 한국어 직렬화 필드 405곳도 별도 검사했고, 직원 데이터와 중복 등록하지 않았습니다.

### 3.3 화면군별 대상 집계

공유 단위가 여러 화면군에 걸치면 집계화면군을 공통/기타로 한 번만 배정했습니다. 원래 문맥은 CSV의 문맥/화면과 객체/함수/필드에 남아 있습니다. 아래 각 열의 합계는 전체 대상 집계와 일치합니다. 이미지 열은 번역 대상/아트 검토에 넣은 고유 이미지이며, 상표·미확인 이미지는 다음 절에서 별도 집계합니다.

| 집계화면군 | 고유 단위 | 공급 위치 | 동적 단위(부분집합) | 이미지 |
|---|---:|---:|---:|---:|
| 공통/기타 | 269 | 463 | 28 | 0 |
| 광고/상점결제 | 17 | 41 | 7 | 0 |
| 도감/손님 | 39 | 39 | 0 | 0 |
| 레시피/미니게임 | 96 | 104 | 1 | 0 |
| 뽑기/스킨 | 68 | 68 | 0 | 0 |
| 뽑기/아이템 | 208 | 208 | 0 | 0 |
| 뽑기/토큰교환 | 34 | 53 | 0 | 1 |
| 상점/가구 | 350 | 354 | 0 | 0 |
| 상점/주방 | 285 | 288 | 0 | 0 |
| 상점/직원 | 81 | 89 | 0 | 0 |
| 설정/계정 | 26 | 28 | 1 | 0 |
| 시작/서버안내 | 22 | 32 | 0 | 2 |
| 우편 | 20 | 23 | 2 | 0 |
| 튜토리얼/손님대사 | 127 | 133 | 9 | 0 |
| 팝업스토어 | 55 | 80 | 9 | 1 |
| 할일/출석 | 338 | 340 | 0 | 0 |
| 합계 | 2,035 | 2,343 | 57 | 4 |

출처별 대상 공급 위치는 데이터 1,662 + 코드 505 + 기존 YAML 라벨 119 + 추가 Inspector 직렬화 문구 40 + 이미지 문구 사용 위치 17 = 2,343입니다. 이미지의 여러 문구·여러 사용 위치를 이미지 자산 수로 중복 집계하지 않았습니다.

### 3.4 미확인·제외 목록

| 출처 | 미확인 행 | 제외 행 | 의미 |
|---|---:|---:|---|
| C# | 1,098 | 1,318 | 조각/예외/전달 경로 미확인과, QA·Editor·로그·Inspector 설명·판별값 등을 구분했습니다. |
| YAML 라벨 | 404 | 269 | 미연결 라벨의 고정/초기값/동적 덮어쓰기 여부, 숫자/기호/빈값/외부 예제 등을 구분했습니다. |
| 추가 직렬화 필드 | 175 | 6 | 레거시/스킬 설명/미니게임 이름/Prefix 후보, 객체명 modification 등입니다. |
| 해독 유보 | 1 | 0 | UserID 복사 안내의 정확한 원문이 미확인입니다. |
| 미리본 이미지 | 3 | 18 | 상표 정책/OPEN 사용 여부/피버 그림 판독 유보와 문장 없는 그림입니다. |
| 미리보기 전 참조 이미지 | 797 | 0 | 글자 포함 여부가 미확인인 이미지 자산입니다. 문장 797개가 아닙니다. |
| 서버·과거 저장 문구 | 6 | 0 | Title/Content/Author 공급 슬롯입니다. 원문과 실제 레코드 수는 미확인입니다. |
| SDK·사용자 값 | 1 | 2 | SDK 화면은 미확인, 사용자 ID·이메일 등은 원문 유지입니다. |
| IAP 메타데이터 | 10 | 0 | 5상품의 title/description. 실제 게임/스토어 표시 연결 미확인입니다. |
| 데이터 보류·미로드 | 0 | 246 | ALLTIME 설명 195 + 고객 스킨 보류 필드 51입니다. |
| 합계 | 2,495 | 1,859 | CSV 대상 외 기록입니다. |

고객 스킨은 첫 빈 ID 뒤 보류 42행에 비어 있지 않은 이름/설명 51필드가 있습니다. 42×2=84로 부풀리지 않았습니다. 직원에서 참조하는 스킬 자산의 설명 77필드는 실제 표시 소비가 확인되지 않아 후보로 남겼습니다. 추가로 LegacySkill/STAFF27GlobalCookingSpeedUpSkill.asset 설명 1필드가 있습니다. Resources/CustomerData 직속 레거시 19자산의 이름/설명 38필드도 CSV 생성 경로와 별개입니다. 미니게임 Item Database의 이름 45필드는 자산 참조만 확인했으며 사용자 표시 소비는 미확인입니다.

백업 경로의 CSV 24파일은 현재 표시 데이터 후보 집계에서 제외했습니다. 이 24는 파일 수이며 위 CSV의 제외 행 1,859에 더하는 숫자가 아닙니다. QA 시뮬레이터 도구, 개발 로그, 분석 보고서는 번역 범위에서 제외했습니다. 게임에서 사용자에게 보이는 오류 안내는 내용이 기술적이어도 대상/전달 경로 후보로 남겼습니다.

## 4. 기존 언어 구조와 실제 경로

### 4.1 기존 카탈로그와 연결

Assets/Resources/PandaLocale.json에는 en 85항목/85고유키, fontResource 빈 값이 있습니다. ja·zh-Hans·zh-Hant 항목은 없습니다. ko는 PandaLocale 초기화가 기본 항목으로 추가하며 한국어 원문은 호출부/라벨에 있습니다.

PandaLocalizedLabel의 Inspector 바인딩은 120개/10파일/85키/한국어 원문 85종입니다. 등록만 되고 바인딩이 없는 키 0, 바인딩 키 중 JSON 누락 0, 같은 키에 서로 다른 한국어 원문이 달린 충돌 0을 확인했습니다. 이는 의미·영문 품질의 전면 승인이 아닙니다. unlock의 원문은 가구/주방 미리보기 제목인 해제 조건인데 영어가 Unlock으로 등록되어 있어 의미 검토가 필요합니다.

| 파일 | 바인딩 |
|---|---:|
| Assets/Scenes/Stage1.unity | 97 |
| Assets/Scenes/IntroScene.unity | 1 |
| Assets/Prefabs/UI/UIChallenge/UI Challenge Tab Slot.prefab | 3 |
| Assets/Prefabs/UI/UIMailbox/MailBox Slot.prefab | 2 |
| Assets/Prefabs/UI/UserReport UI .prefab | 1 |
| Assets/Resources/UI/GachaCollection/TokenExchangeView.prefab | 1 |
| Assets/Resources/UI/PopupStore/Account/PopupStorePhasePreviewView.prefab | 1 |
| Assets/Resources/UI/PopupStore/Account/PopupStorePhaseRewardView.prefab | 1 |
| Assets/Resources/UI/PopupStore/UIPopupStore.prefab | 12 |
| Assets/Sprites/UI/Notice/Notice.prefab | 1 |

이 중 119개는 활성 씬/Prefab 참조/Resources 로드 근거가 있습니다. Notice.prefab의 report 1개는 사용 근거 미확인입니다. report 키 자체는 사용 근거가 있는 UserReport 프리팹에도 있습니다. 전체 Assets C# 검색에서 PandaLocale.Text/Format/SetLanguage/NextLanguage/Current/Changed 사용은 PandaLocalizedLabel.cs 내부에만 있어, 동적 문자열 호출부의 Format 연결 확인 수는 0입니다. 85개를 전체 번역량이나 전체 화면 연결 완료 수로 보고하지 않습니다.

### 4.2 설정 버튼·저장·재진입

정적으로 확인한 설정 경로는 Stage1의 MainUI 드롭다운 → 설정 버튼 → UISetting → Language/Button입니다. UIDropDownButton.cs:9–17이 메뉴를 전환하며, Stage1:432582 ButtonGetter의 bindId ShowSettingUI가 일반 분기 UIMainCanvas.cs:984 등록 → :1535–1537 UISetting Push로 연결됩니다. navigation 참조는 Stage1:249636–249637, UIsetting 컴포넌트는 :157569입니다. 실제 클릭/화면 실행은 하지 않았습니다.

언어 라벨 계층은 Canvas Group/Main Canvas/Setting UI/Main/Setting Window/Language/Button/Text입니다. Stage1:35624 TMP fileID 118692178의 한국어 원문에, :636791 PandaLocalizedLabel이 language.current와 cycle Button 1104509313을 연결합니다. Button(:323259)의 persistent UnityEvent는 비어 있지만 PandaLocalizedLabel.cs:30–37이 OnEnable에서 listener를 추가합니다. UISetting.cs에는 별도 언어 필드/핸들러가 없습니다. 현재는 ko→en 순환입니다.

| 동작 | 근거 | 필요한 보완 |
|---|---|---|
| 첫 초기화 | PandaLocalizedLabel.cs:81–102. static reset 후 첫 Current/Text/SetLanguage에서 ko·Resources·PlayerPrefs lazy 로드 | 초기 언어 적용 시점을 명확히 하고 첫 화면 깜빡임을 향후 확인합니다. |
| 저장 | :74 key Panda.UI.Locale.v1, :119–127 SetString | 같은 저장키/기존 ko·en 값을 보존할 방향. 명시적 PlayerPrefs.Save는 없고 재실행 지속은 미실시입니다. |
| 저장값 오류 | :99–100 모르는 값은 ko | 저장 코드와 표시용 CultureInfo를 분리하고 fallback 발생을 완료로 세지 않습니다. |
| 알림 | :127 실제 언어가 바뀌면 Changed | 동적 화면의 구독/재표시 경로가 추가로 필요합니다. |
| 활성/비활성 | :18–41 활성 때 구독·번역·클릭 연결, 비활성 때 해제 | 기존 정적 라벨은 재진입 적용 경로가 있습니다. 데이터 표시 UI의 언어 갱신은 별도입니다. |
| 초기 원문 캐시 | :21–26 최초 source/font 한 번 보관 | 대상 교체 시 source/key/args를 함께 갱신하는 명시적 계약이 필요합니다. |
| 외부 쓰기 보호 | :45 source/rendered와 다른 문구면 번역 생략 | 재사용 화면을 단순 라벨 추가로 처리하면 번역이 건너뛰어질 수 있습니다. |
| 글자 부족 | :49–52 한국어 원문+초기 font로 복귀 | fallback을 누락으로 집계해야 합니다. |
| 서식 | :140–144 Current를 CultureInfo에 직접 전달, 오류면 한국어+Invariant | 언어 ID와 숫자/날짜 format culture 매핑을 분리하고 대상 Unity/기기에서 확인합니다. |

언어 ID 후보는 ko / en / ja / zh-Hans / zh-Hant를 유지할 것을 제안합니다. 현재는 임의 문자열 카탈로그와 case-insensitive 검색을 사용해 ID 추가가 가능한 구조입니다. 서식용 culture는 별도 매핑(예: ko-KR, en의 지역 정책, ja-JP, zh-CN, zh-TW)을 검토하되 기존 저장값을 바꾸지 않고, Unity/IL2CPP/대상 기기 CultureInfo 지원을 실행 확인해야 합니다. 이 매핑은 제안이며 호환 완료가 아닙니다.

명시적 언어 목록은 기존 SetLanguage를 호출하는 방식으로 연결할 수 있습니다. 공개 언어 목록/원어 표시명 API, Inspector에서 편집 가능한 선택 UI, 현재 선택 표시가 필요합니다. 다섯 언어에서는 순환만으로 원하는 항목을 찾기 어려울 수 있어 목록 선택을 권합니다. 번체의 초안·용어 기준은 대만식 표현으로 제안하며 최종 용어 승인으로 처리하지 않습니다.

## 5. 동적 데이터·재사용 UI

### 5.1 표시 데이터 1,662필드의 출처

| 화면/데이터 | 원문 필드 위치 | 필드 수 | 로드/표시 근거 |
|---|---|---:|---|
| 직원 | Resources/StaffData/STAFF*.asset 이름·설명 92×2 | 184 | StaffDataManager.cs:278 LoadAll → UIStaffPreview.cs:126–130 |
| 가구 | Resources/FurnitureData/CSVData 7종 이름 | 348 | FurnitureDataManager.cs:158–165 → UIFurniturePreview.cs:186–193 |
| 주방 설비 | Resources/KitchenUtensilData/CSVData 7종 이름 | 286 | KitchenUtensilDataManager.cs:94–101 → UIKitchenPreview |
| 음식 | FoodDataList.csv FOOD43행 이름·설명 | 86 | FoodDataManager.cs:110 → UIRecipePreview.cs:106–110 |
| 손님 | Normal11/Special2/Gatecrasher2 이름·설명 | 30 | CustomerDataManager.cs:220–222 → UICustomerView.cs:133–140,184–197 |
| 고객 스킨 | 빈 ID 전 33행 이름·설명 | 66 | SkinDataManager.cs:140 |
| 직원 스킨 | 60행 이름·설명 | 120 | SkinDataManager.cs:151 → UIStaffSkin.cs:71–73 |
| 뽑기 아이템 | GachaItemList.csv 104행 이름·설명 | 208 | ItemManager.cs:234 → UIGachaCardSlot/UIPictorialBookGachaItemView |
| 할일 | Main322/Daily6/Weekly6 설명 | 334 | ChallengeManager.cs:334,344,349,402 → UIChallengeTabSlot.cs:131 |
| 합계 | 표시 필드 기준 | 1,662 | 고유 번역 단위/실행 성공 수와 다른 값입니다. |

주요 로더가 요구하는 로컬 sprite/thumbnail/skill GUID·이름키 대응의 누락은 정적 검사에서 0이었습니다. 직원92의 세 참조, 음식43의 본체/썸네일, 가구348 본체와 테이블155 왼쪽 의자, 주방286, 손님15, 고객 스킨33, 직원 스킨60, 뽑기104 본체, 진상2의 AnimatorController를 확인했습니다. 이는 로드 가능 후보의 정적 자산 대응 확인입니다. 전체 CSV 숫자 파싱, Unity import, Resources.Load 결과, 매니저 초기화와 실제 표시 성공은 확인하지 않았습니다.

### 5.2 언어 변경과 데이터 변경은 별도 경로입니다

UIStaffPreview, UIFurniturePreview, UIRecipePreview, UICustomerView, UIStaffSkin, UIPictorialBookGachaItemView는 표시/대상 교체 시 Name·Description을 직접 대입합니다. 해당 소비 파일에서 PandaLocale 구독은 확인하지 못했습니다. 언어 변경 시에는 현재 ID/표시 모델을 보관한 화면이 다시 렌더링되어야 하고, 데이터 변경 시에는 새 대상 ID·args로 렌더링해야 합니다. 비활성 화면은 재활성 시 현재 locale로 다시 해석해야 합니다.

UIChallengeTabSlot.cs:109는 fixedDescription==data.Description 등을 비교해 재바인딩을 생략하며 :131에서 원문을 표시합니다. 데이터가 같아도 언어가 바뀌면 갱신하도록 캐시 기준 보완이 필요합니다. GachaEconomyService.cs:180–182는 Name/Description을 상품 카탈로그에 복사하고, TokenExchangeView.cs:459,492–493은 snapshot 문구를 표시합니다. locale 변경 때 snapshot 재생성 또는 ID 기반 표시 해석이 필요합니다.

직원/가구 Name은 StaffDataManager.cs:79–80,119–120,171–174와 FurnitureDataManager.cs:118–119,706–707의 이름 정렬에도 사용됩니다. 번역한 표시 이름으로 데이터 원문·조회키·저장값을 대체하면 정렬/판별이 달라질 수 있습니다. 내부 ID·원문 데이터는 유지하고 표시 해석 계층을 분리하는 방향을 제안합니다. 번역 언어별 정렬을 원하는지는 별도 기획 항목입니다.

문장 전체 템플릿화 우선 후보는 Utility.cs:289–323의 30종 효과 설명 연결식, :403/409 속성명+문장, :422–500 직원 효과/스킬·시간·색상, UIStatusSlot/Preview의 단위+증가/단축, GachaPaymentChoiceView.cs:150–153의 종류+횟수+질문, GachaCollectionMachineHud.cs:242 보장 진행+다음 뽑기 안내, TokenExchangeView의 수량/새로고침 Prefix, UIStaffPreview의 Lv./s, UIAttendanceSlot의 일수, UIRecipeUpgrade의 레벨 표기입니다. 한국어 단어 순서/조사에 맞춘 조각을 다른 언어에도 그대로 이어 붙이지 않아야 합니다. CSV에는 현존 조각 원문을 남겼으며 최종 문장 수와 키를 미리 확정하지 않았습니다.

실제 Prefab 문구는 코드 기본값보다 우선 확인해야 합니다. 예를 들어 TokenExchangeView.prefab:5674–5684의 11개 표시 필드, UIPopupStore.prefab:695–698 등급, :753–758 결과, :973–990 영업권, :1018–1020 다음 등급·보상 문구, PhasePreviewView.prefab:867–964 튜토리얼 제목/본문, :1035–1040 포기 확인 문구가 있습니다.

## 6. 대사·튜토리얼·우편·서버·SDK

| 유형 | 확인 근거 | 처리 선택지와 한계 |
|---|---|---|
| 내장 손님 고정 대사 | CustomerEncounterProgress.cs:48–188, 85문장. 신규 활성53, 퇴역 정의32 | CUSTOMER ID+EventKind+VisitMilestone을 안정된 키로 해석합니다. 퇴역 정의는 과거 Pending/Seen을 위해 유지하며 삭제/저장변경하지 않습니다. |
| 대사 저장 | 동일 파일:21–34,211–230는 이벤트 ID/종류/milestone/state에서 문장을 재조회 | 완성 문장 저장으로 오인하지 않습니다. CustomerEncounterPresentation.cs:98의 data.Name+message 표시를 함께 갱신해야 합니다. |
| 내장 튜토리얼 | Tutorial/FirstTutorial, FloorUnlockTutorial, FeverTutorial, FurnitureTutorial, GachaTutorial, RecipeTutorial의 ShowDescription*Text 호출 | 줄바꿈·강조색·변수를 문장 단위로 보존합니다. 85키의 tutorial.* 라벨과 별개의 코드 대사가 있습니다. |
| 서버 우편 자유 문구 | MailData.cs:65–67 title/content/author → UIMailDetailPopup.cs:50/54/60 | 신규 계약을 messageKey+args 또는 언어별 title/body로 확장할 수 있습니다. 자유 문구는 명시적 원문 표시/별도 서버 번역 승인 정책이 필요합니다. 서버 조회를 하지 않아 원문·양은 미확인입니다. |
| 과거 완성 문장 | MailData.cs:124–126 MailHistory 저장, :163–165 복원 | 기존 기록을 재작성하지 않고 원문 보존. 식별 가능한 고정 템플릿만 비파괴 표시 대응을 검토합니다. 원문으로 표시되면 번역 완료로 세지 않습니다. |
| 우편 화면의 내장 상태 | 운영 MailManager.cs:1394–1415 GetReceiveStatusText의 8문구가 본문 뒤에 결합 | 본문이 자유 문구여도 버튼·정렬·수령 안내·오류는 게임 내 번역 대상입니다. |
| 우편 미리보기 | UIMailSlot.cs:158–165 첫 줄/20 UTF-16 문자 잘라 말줄임 | 일본어·중국어뿐 아니라 이모지·결합문자 절단과 줄폭을 향후 확인합니다. |
| 사용자 값 | UISetting.cs:122–123 이메일/표시명, UISettingUserId.cs:13 ID | 이름·이메일·ID는 원문 유지입니다. 상태 fallback 구글 계정 연동됨은 별도 번역 대상입니다. |
| 외부 SDK/스토어 화면 | GoogleLoginManager, IAPManager 호출 경로 | 게임 자체 오류·확인 UI는 대상, Google/스토어/광고 SDK가 그리는 화면은 별도 locale 지원·기기 정책 확인 대상입니다. 이번에는 실행하지 않았습니다. |
| 임시 공지 | TmpNoticeManagement.cs:20–50의 공지 수신/표시 메서드는 주석 처리 | 활성 공지 경로라고 집계하지 않았습니다. 운영 BackendManager의 사용자 오류 팝업은 별도 대상입니다. |

표시와 판별이 섞인 주요 지점은 다음과 같습니다.

- UIMailDetailPopup.cs:66 및 UIMailSlot.cs:67의 운영팀/운영자, :196–197와 :189–190의 Dia/다이아·Gold/코인은 아이콘/발신자 판별입니다. 표시 번역과 비교값을 분리해야 합니다.
- QuestProgressGuidance.cs 운영 :752는 closeLabel.text==닫기로 닫기 버튼의 RectTransform을 찾습니다. 번역 전에 역할 참조로 바꾸어야 하는 주요 결합입니다.
- TokenExchangeView.cs:566–567은 상태 문자열의 부족/보유/해금을 Contains로 판별합니다. 언어별 오류 문자열을 흘려보내기 전에 상태코드와 표시문구 분리가 필요합니다.
- FoodType, 보상 재화, 구매수단, 등급 등의 CSV 한국어는 enum 변환/조건에도 쓰입니다. 표시 열인 이름/설명 외의 표 전체를 번역 대상으로 치환하면 안 됩니다.

MailManager, BackendManager, GoogleLoginManager, UIMainCanvas, QuestProgressGuidance 등에 QA/운영 이중 분기가 있습니다. 목록에서는 명확한 QA·Editor 분기를 제외했고 Android/nonAndroid 같은 기능 분기는 조건 열에 남겼습니다. 분석 도구 UI를 제외한다는 이유로 실제 사용자 오류를 누락시키지 않았습니다.

언어 선택이 실제 결제 통화·가격·지역을 바꾸면 안 됩니다. PaymentProductCatalog.cs:24–31은 현지 저장 KRW 표시 가격/지급표이고 UIPaymentSlot.cs:27–29는 해당 숫자와 원화 기호를 조합합니다. 로컬 IAPProductCatalog.json의 5상품 title/description은 게임 표시 경로가 확정되지 않아 별도 후보입니다. 번역 작업에서 상품ID·지급량·보상·PriceKrw·스토어 계정 지역을 수정하지 않아야 합니다.

## 7. 이미지 속 글자

25개를 실제 미리봤습니다. 명확한 문구 포함 6개 중 사용 근거 확인 5개, 사용 미확인 1개입니다. 문장 없음 18개, 판독 유보 1개도 분리했습니다. 아래 4개는 별도 아트 후보이며 전체 이미지/아트량의 확정 수치가 아닙니다.

| 파일 | 확인 원문 | 사용 위치 | 대응/추가 작업 |
|---|---|---|---|
| Assets/Resources/GachaCollection/Art/exchange-title.png | 티켓교환소 | TokenExchangeView.prefab:2397, TokenExchangeEntryButton.prefab:275, Theme.asset:39 | 아트 후보. 기존 글자 제거 바탕+TMP 또는 언어별 간판. 코드의 토큰교환소 명칭과 용어 통일도 검토합니다. |
| Assets/Resources/UI/PopupStore/Account/PopupStoreTutorialGameplayV4.png | 점수/확보 없음/도전 C - 목표 200점/남은 시간/영업권 0/1/POPUP STORE/판매대 비우기/포장하기/상자/봉제인형/리본/22s 등 | PhasePreviewView.prefab:866, 구성 asset:15/17, Bootstrap.cs:77 | 아트 후보. 문구가 합성된 캡처여서 언어별 캡처 또는 글자 제거 바탕+다수 TMP가 필요합니다. 그대로 덮으면 한국어가 남습니다. |
| Assets/Sprites/Loading/로딩_타이틀.png | 모두의 레스토랑 | LoadingScene.unity:367 | 아트 후보. 제목 유지 정책 또는 언어별 로고/글자 제거 바탕 필요. |
| Assets/Sprites/Intro/UI_인트로_4번씬_모두의 레스토랑.png | 모두의 레스토랑 | IntroScene.unity:462 | 아트 후보. 별도 크기/장식 변형입니다. |
| Assets/Sprites/Loading/인트로_회사로고_.png | Multiverse Studio | FirstLoadingScene.unity:1336 | 상표 원문 유지 제안. 최종 번역/아트 정책은 미승인입니다. |
| Assets/Sprites/배경/입간판.png | OPEN | 비Editor 코드/씬/Prefab/asset GUID 사용 근거 없음 | 사용 미확인. 배경 소품의 영문 유지/교체 여부는 위치 확인 뒤 결정합니다. |
| Assets/Sprites/Tutorial/MiniGameTutorial/UI_튜토리얼_미니게임_피버 예시.png | 원문 미확인 | Stage1.unity:105403 | 흰 형상/투명 영역의 판독 유보. 문자 존재부터 추가 확인해야 합니다. |

문장 없는 18개에는 설정 로그인 프레임, 상점 층/직원 버튼, 속성 네임태그, 출석부 타이틀 바탕, 인트로 팝업 바탕 등이 포함됩니다. Google 연동 전/후 프레임의 G 상표 아이콘은 있습니다. 전체 25개의 정확한 파일 경로와 분류는 CSV에 있습니다. 파일명만으로 글자를 추정하지 않았습니다.

참조망에서 연결되었으나 미리보지 않은 이미지 797개는 원문 미확인 후보로 CSV에 남겼습니다. 프로젝트에는 spriteatlasv2 64파일도 있어 packable/폴더 규칙과 동적 Resources 경로의 전체 범위는 추가 확인 대상입니다. 797은 전체 이미지도, 글자 포함 이미지 수도 아닙니다.

## 8. 글꼴과 레이아웃

### 8.1 실제 대표 글꼴 체인

TMP Settings.asset:27 기본은 영덕대게체, :36 전역 fallback은 빈 목록입니다. 실제 대표 UI가 참조하는 아래 네 TMP 자산도 개별 fallback이 모두 비어 있습니다. 즉 대표 체인은 실제 TMP → 개별 fallback 없음 → 전역 fallback 없음입니다.

| Assets/TextMesh Pro/Fonts/ 아래 TMP 자산 | Glyph/Character table | 자산 bytes | source | Atlas 설정 |
|---|---:|---:|---|---|
| 영덕대게체.asset | 807/807 | 25,534,945 | 글씨 폰트_영덕대게체.otf | 2048², 유효3+null1 |
| Dovemayo_gothic SDF.asset | 810/811 | 18,057,325 | Dovemayo_gothic.ttf | 2048², 2참조 |
| 영덕대게체(상점 타이틀).asset | 120/120 | 8,462,927 | 동일 OTF | 2048², 1참조 |
| 영덕대게체(손님 소개).asset | 65/65 | 8,432,408 | 동일 OTF | 2048², 1참조 |

모두 Population=1(Dynamic), MultiAtlas=1입니다. 프로젝트의 기존 TMP_FontAsset.cs:19–24 enum으로 의미를 확인했습니다. 개별 fallback 근거는 각각 :16022/:49152/:3264/:1803, source GUID 근거는 main/Dove :105, 상점/손님 :59입니다. Dynamic은 원본에 없는 글자를 만들어 주는 기능이 아닙니다.

원본 폰트의 Unicode cmap을 파일 바이트에서 정적으로 판독했습니다.

| 원본 | bytes | Unicode 매핑 | ASCII 95자 | 한글 음절 | 히라가나/가타카나 | CJK U+4E00–9FFF |
|---|---:|---:|---:|---:|---:|---:|
| 글씨 폰트_영덕대게체.otf | 1,023,292 | 12,343 | 95 | 11,172 | 83/86 | 0 |
| 글씨 폰트_영덕대게체.ttf | 1,689,092 | 12,343 | 95 | 11,172 | 83/86 | 0 |
| Dovemayo_gothic.ttf | 738,464 | 12,513 | 95 | 11,172 | 83/88 | 0 |
| LiberationSans.ttf | 350,200 | 2,294 | 95 | 0 | 0/0 | 0 |

Examples & Extras의 나머지 예제 폰트 6개는 대표 UI에서 사용하는 CJK 대안으로 확인하지 않았습니다. 완성 번역문이 없으므로 전체 번역 문자 지원 검증은 완료할 수 없습니다.

| 언어 | 준비 근거 | 추가 자산/미확인 |
|---|---|---|
| 한국어 | 대표 원본에 한글 음절 11,172 매핑 | 실제 모든 조합문자/특수문자·레이아웃은 미실시 |
| 영어 | 기존 en85의 고유 60코드포인트 모두 ASCII, 원본은 ASCII95 지원 | 현재 TMP table에는 영덕 W/J, Dove R/W/J 일부가 없고 Dynamic 추가 후보. 렌더링은 미실시 |
| 일본어 | 원본에 일부 가나 존재 | 대표 TMP table의 가나/CJK는 0, 원본 CJK도 0. 日本語設定店員確認 예시 한자가 미매핑. 추가 글꼴/fallback 필요 |
| 간체 | 현재 대표 연결에서 CJK 준비 근거 없음 | 简体中文设置员工确认餐厅 예시 한자가 미매핑. 추가 글꼴·fallback과 실화면 확인 필요 |
| 번체 | 현재 대표 연결에서 CJK 준비 근거 없음 | 繁體中文設定員工確認餐廳 예시 한자가 미매핑. 대만식 자형/문구를 포함한 자산·검수 필요 |

위 파일 크기를 최종 앱 증가량으로 계산하지 않았습니다. 폰트 선택·라이선스·서브셋/정적·동적 Atlas 정책·공유 여부·빌드 포함 규칙이 정해져야 용량을 측정할 수 있습니다. 어떤 폰트도 설치하거나 다운로드하지 않았습니다.

### 8.2 대표 레이아웃의 정적 수치

| 화면·실제 연결 | 크기·줄바꿈 등 저장값 | 향후 확인 |
|---|---|---|
| 설정 언어, Stage1:35624/:35646 → Dove | 25, Auto18–25, wrap0, margin0, stretch sizeDelta0/0 | 다섯 원어명 폭·목록 클릭 영역 |
| 설정 제목, Stage1:294948 → 영덕 | 50, Auto36–50, 208.7509×59.9023 | 영어 긴 제목·최소 가독성 |
| 상점 직원 탭, :285789 → 상점 타이틀 | 45, Auto33–45, 246.3246×61.1385 | 다섯 언어 탭 폭 |
| 상점 가구 탭, :467432 → 상점 타이틀 | 45, Auto off, 246.9616×61.8001 | 긴 문구 대응이 자동 축소되지 않는 후보 |
| 직원 미리보기 이름, :181744 → 영덕 | 29.95, Auto20–30, 187.4172×49.2297 | 긴 직원명·재사용 시 갱신 |
| 직원 스킬, :51128 → Dove | 28, Auto15–28, 280×162.4041 | 본문 길이·단위 순서·최소 글자 크기 |
| 공통 UIPopup.prefab 본문, :114/:147 → Dove | 637.1559×254.8348, 34, Auto20–34, wrap1 | 여러 줄 오류·긴 안내 |
| 같은 팝업 버튼, :495/:527 → 영덕 | 217.733×54.9487, 40, Auto off, wrap0 | 긴 버튼명·행동 구분 |
| 튜토리얼 Stage1:91048 → 영덕 | 42, Auto28–42, wrap1, stretch 여백 -376/-100 | 대사 길이·강조 태그·줄바꿈 |

Stage1:21851의 직원 미리보기 Per minutes는 8, Auto off, 33.1093×6.9482여서 가독성 확인 후보입니다. stretch의 sizeDelta를 실제 폭/높이로 오인하지 않았습니다. 실제 넘침·잘림·최소 가독성은 미실시입니다. 기본/최소 글자 크기·여백·행간·wrap·긴 문구 대응은 기존 상점·토큰교환소처럼 Prefab/Inspector에서 조절하는 방향을 제안합니다.

## 9. 공통 비용과 번체 추가 비용

| 작업 | 다섯 언어 공통 기반 | 번체로 추가되는 부분 |
|---|---|---|
| 추출·문맥·키 | 이번에 분류한 2,035단위와 미확인 후보를 정리하고 안정된 키·원문·변수를 확정 | 같은 키 체계에 번체 값 추가. 별도 키 시스템을 다시 만들 필요는 확인되지 않았음 |
| 선택·저장·알림 | 목록 UI/기존 SetLanguage·저장값 보존·현재/이후/재사용 화면 갱신 | 동일 API/이벤트 사용, 번체 옵션·원어 표시명 |
| 데이터 표시 | ID/저장/정렬/조건과 표시 분리, 캐시/snapshot 재렌더링 | 같은 연결을 재사용. 시스템/모든 화면 연결 비용을 다시 부과하지 않음 |
| 번역·품질 | 한국어 기준 정리, en85 재검토, 영어·일본어·간체 초안/문맥 검수 | 확정 전체 N개에 대해 번체 번역과 대만식 용어·문장·말투 검수 N개 추가 |
| 글꼴 | JA/Hans/Hant가 요구하는 CJK 자산·fallback·지역별 자형·Atlas 정책 마련 | 번체에서 추가 필요한 글자/대만식 자형, fallback·atlas·용량·기기 확인 |
| 이미지 | 확인된 아트 후보4와 추가 후보를 처리, 제목/상표 정책 확정 | 현지화 이미지가 필요한 경우 번체 변형/오버레이 문구와 검수 추가 |
| 화면 QA | 공통 오류·누락·변수/태그·갱신 테스트 경로 마련 | 같은 화면군을 번체 문구로 확인, 긴 문구·특정 글자 검수 추가 |
| 이후 콘텐츠 | 같은 키/변수 계약·변경 목록을 유지 | 새 N/변경분마다 번체 번역·검수·글리프 유지보수 |

확정 총량을 N으로 둘 때 번체 관리·검수 대상도 원칙적으로 N개 추가됩니다. 지금은 N 전체가 미확정이므로 2,035개는 이번 분류 범위의 조사 단위 수이고, 이를 전체 번체 견적으로 확정할 수 없습니다. 간체 초안이나 글자 변환은 초안 작성에 도움을 줄 수 있지만 문맥 검수를 대체하지 않습니다. [OpenCC 공식 설명](https://github.com/BYVoid/OpenCC)도 간·번 대응, 이체자 및 대만/홍콩/중국 지역 어휘를 구분합니다. 이를 참고했을 뿐 설치·도입 대상으로 지정하지 않았습니다.

시간·금액·증가율은 산정하지 않았습니다. 번역 단위별 실제 작업 시간, 후보 문구의 확정 비율, 승인 폰트의 번체 추가 문자량, 실제 이미지 정책과 화면 검수 시간이 측정되지 않았기 때문입니다. L10N-01에서 단순 라벨/데이터 표시/문장 템플릿/이미지/폰트·레이아웃 유형별 실제 소요를 기록한 후 남은 물량과 곱하는 방식으로 추정할 수 있습니다. 현재 근거로 하루·10% 같은 수치를 제시하지 않습니다.

## 10. L10N-01 최소 구현 제안

### 10.1 목표와 범위

다섯 언어를 유지한 대표 화면 수직 구현으로 기반·글꼴·갱신·아트 비용의 미확인을 줄이는 것이 목표입니다. 전체 게임 대량 번역은 이 단계의 최소 범위에 넣지 않습니다.

1. 설정: 기존 Language 위치에 Inspector 편집 가능한 다섯 언어 명시적 목록을 연결하고 현재 선택·저장·재실행을 확인합니다. 기존 순환 API와 목록 API는 같은 SetLanguage를 사용합니다.
2. 상점: 실제 직원/가구 탭의 고정 문구와 대표 데이터 이름·설명을 적용합니다. 직원 상세에는 스킬/시간/레벨의 문장 단위 템플릿, 다른 직원 재표시·언어 전환을 포함합니다.
3. 공통 팝업: 확인/취소/오류·태그·보간과 긴 본문을 적용합니다. 자유 서버 원문과 로컬 상태 안내를 분리합니다.
4. 손님 대사 또는 튜토리얼: 안정된 이벤트 ID/단계 키를 사용한 대표 흐름을 적용하고 기존 저장 이벤트 정의를 보존합니다.
5. 이미지/글꼴 표본: 티켓교환소 간판과 팝업스토어 안내 캡처 중 대표 표본의 대응 방식을 확정합니다. 대만식 번체 초안·용어와 CJK 글꼴/fallback 후보를 승인 대상으로 제시합니다.

### 10.2 완료 기준

- 대표 범위에서 다섯 언어가 같은 기능·데이터·키를 공유하고, 변경 전후 내부 ID·저장값·재화·소유·성장·보상 조건이 바뀌지 않아야 합니다. 언어가 결제 통화·실가격·계정 지역에 영향을 주면 안 됩니다.
- 현재 열린 화면, 나중에 연 화면, 비활성 후 재진입 화면, 다른 직원을 재표시한 화면이 현재 locale을 반영해야 합니다. 언어 변경 갱신과 데이터 변경 갱신을 각각 확인해야 합니다.
- 기존 ko/en 저장값이 유지되고 선택 언어가 재실행 후 유지되어야 합니다. 모르는 저장값의 안전한 ko 복귀도 확인하되 누락/글리프 fallback은 완료로 집계하지 않아야 합니다.
- 대상 Unity/기기에서 ko/en/ja/zh-Hans/zh-Hant ID와 서식 culture의 호환, 숫자·시간·보간 변수·색상/아이콘 태그가 확인되어야 합니다. 완성된 대표 번역문 전체의 글리프가 있어야 합니다.
- 번체는 대만식 용어·문장 검수의 별도 승인을 받고 간체 자동 변환만으로 완료 처리하지 않아야 합니다.
- 대표 화면에 넘침·잘림·버튼 겹침·읽기 어려운 축소가 없어야 하며 조절값이 Prefab/Inspector에 있어야 합니다. 원문 이미지 위에 번역문을 겹쳐 원문이 남으면 완료가 아닙니다.
- QA 시뮬레이터 문구는 제외하되 게임 사용자 오류는 포함해야 합니다. 검증은 실제 게임 로직을 사용하고 실계정·운영 저장·광고·결제 요청을 임의 실행하지 않아야 합니다.
- 대표 범위의 실제 작업량과 남은 후보를 다시 집계해 다섯 언어 계속 진행 여부/전체 견적을 갱신해야 합니다.

### 10.3 예상 변경 파일 후보(이번에는 변경하지 않음)

| 목적 | 후보 |
|---|---|
| 공통 locale·갱신 계약 | Assets/Scripts/UI/PandaLocalizedLabel.cs, Assets/Resources/PandaLocale.json, 설정 선택용 컴포넌트/Prefab 후보 |
| 설정 | Assets/Scripts/UI/SettingUI/UISetting.cs, Stage1의 해당 설정 UI 직렬화 참조. 필요한 경우 사용자가 편집하는 Prefab 구조로 조절값 구성 |
| 직원/가구 표시 | UIStaffPreview.cs, UIFurniturePreview.cs, Utility.cs, 해당 Preview/Tab 라벨·Inspector 참조 |
| 공통 팝업 | Assets/Scripts/UI/PopupUI/UIPopup.cs, Assets/Resources/UI/UIPopup.prefab |
| 대사/가이드 결합 해소 | CustomerEncounterProgress.cs/CustomerEncounterPresentation.cs, Tutorial/QuestProgressGuidance.cs, 해당 튜토리얼 표시 컴포넌트 |
| CJK 자산 | TMP Settings와 실제 개별 TMP 폰트/fallback. 구체 파일은 승인된 폰트 정책 뒤 결정 |
| 이미지 표본 | TokenExchangeView/EntryButton Prefab, exchange-title 및 PhasePreview 안내 이미지 대응 후보 |

Scene은 현재 사용자의 미저장 상태를 확인하지 않았으므로 강제 저장/폐기하면 안 됩니다. 위 항목은 구현 후보이지 Scene 수정 지시나 자동 실행 승인이 아닙니다.

시작 경로의 정적 근거는 FirstLoadingScene.cs:198–199의 튜토리얼 상태별 Stage1/IntroScene 분기, IntroScene.cs:49/63의 Stage1 이동, LoadingSceneManager.cs:36/54의 중간/목표 씬 로드입니다. 이번에는 게임을 실행하지 않았으므로 실사용 시작 화면·버튼 실행 검증 안내를 작성하지 않았습니다. L10N-01에서 실제 확인한 시작 Scene·메뉴·버튼 순서로 검수 절차를 확정해야 합니다.

## 11. 산출물과 검증 기록

신규 파일은 Docs/Localization/L10N_00_Audit.md, Docs/Localization/L10N_00_TextInventory.csv 두 개입니다. 기존 보고서나 원본 코드·씬·Prefab·ScriptableObject·JSON·폰트·이미지·meta·프로젝트 설정을 수정/삭제하지 않았습니다.

| 검증 항목 | 방법 | 결과/구분 |
|---|---|---|
| 문서 구조 | 요구 9항목과 다음 계획·비용·한계·산출물 항목 대조 | 문서 검증 대상으로 확인 |
| CSV 유효성 | UTF-8 재읽기, CSV 인용/쉼표/개행 파싱, 17열·6,697데이터행 및 원문 필드 round-trip | 재파싱·전체 필드 왕복 일치, 열 오류/연결지점ID 중복 0 |
| 집계 일관성 | 대상/미확인/제외 행 합계, 고유ID, 동적ID 부분집합, 화면군 합계 대조 | 2,343+2,495+1,859=6,697; 고유2,035; 동적57 |
| 원본 변경 확인 | 읽기 시작 시 확보한 기존 텍스트 계열 파일 SHA-256을 재조회 | 7,959파일 해시 차이 0. 검사 범위는 아래 기록; Git 상태 검사가 아님 |
| Unity 기능·CultureInfo·글리프 렌더링·화면 넘침·재실행 저장 | 실행 금지에 따라 수행하지 않음 | 미실시. PASS로 표기하지 않음 |
| 빌드·플레이·서버·계정·광고·결제 | 실행 금지에 따라 수행하지 않음 | 미실시 |
| Git 상태·diff·명령 | 요청에 따라 수행하지 않음 | 명령 0, 미커밋 변경 유무 미확인 |




최종 정적 검증 기록(2026-12-30 00:27 KST): UTF-8 BOM·17열·6,697행 재읽기 및 전체 필드 왕복 일치를 확인했습니다. 열 수 오류 0, 연결지점ID 중복 0, 동일 대상ID의 상이한 원문 0입니다. 대상 2,343행/2,035ID, 동적 57ID의 대상 부분집합, 미확인 2,495행, 제외 1,859행 및 화면군 합계가 일치합니다. 독립 검토 후 같은 의미의 중복 ID를 병합한 최종 수치입니다.

읽기 시작 시 확보한 Assets의 기존 .cs/.prefab/.unity/.asset/.json/.csv/.meta 계열 7,959파일을 SHA-256으로 재비교했고 차이는 0이었습니다. 폰트·이미지 등 모든 바이너리와 프로젝트 전체 파일의 무변경을 해시로 전수 입증한 것은 아닙니다. 이 실행의 쓰기는 위 신규 산출물 두 파일에만 한정했습니다. Git 미커밋 상태는 여전히 미확인이고, Unity 기능 검증은 모두 미실시입니다.
