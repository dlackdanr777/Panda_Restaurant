# L10N-ZH-01 간체·대만 번체 현지화 결과

간체·대만 번체의 번역·현재 언어 연결·지역별 글꼴·정보 이미지 적용을 완료했다. 원본 UI 독립 렌더와 실제 생산 표시 로직의 검수 결과는 아래에 기록한다. 정상 Play·운영 계정·Android·원어민 최종 승인은 미실시다.

## 시작 상태와 작업 범위

원본 프로젝트 `C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant`, Unity 6000.0.16f1에서 작업했다. 시작 메타데이터 HEAD는 `68ef2d809f1f068c8d539725dc94a0a25b30c422`, 브랜치는 `26/12/28_QA.03`, 실제 전체 Changes 0개·staged 0개였다. Git 명령은 읽기 전용 명령을 포함해 실행하지 않았다. HEAD/index/object를 읽는 기존 상태 확인 도구를 사용했다. 프로젝트 복사·백업 Scene/Prefab·worktree·강제 Scene 저장·운영 데이터 변경은 하지 않았다.

언어 코드는 `zh-Hans`/`zh-Hant`, 원어 표기는 `简体中文`/`繁體中文`이다. 기존 `zh-CN`/`zh-TW` 문화권, 한국어 기본 정책과 마지막 언어 선택값 저장 경로는 유지한다. 번체는 대만의 표현과 용어를 별도로 작성·검토했다.

## 번역과 연결 분모

| 구분 | 간체 | 대만 번체 |
|---|---:|---:|
| 등록 키 | 2,983 | 2,986 |
| 현재 연결 고유 키 | 2,789 | 2,792 |
| 현재 표시 사용처 | 8,795 | 8,795 |
| 등록만 된 키 | 194 | 194 |
| 정식 이름과 같아 등록을 생략한 짧은 이름 | 325 | 322 |

한국어 정본 3,308개 번역 단위를 각각 검토했다. 상품 1,371개, 직원·스킨·손님·할일·튜토리얼 953개, 공통 키 402개, 정적 source/ui 키 582개다. 같은 ID의 중국어 정식 이름으로 충분한 경우 불필요한 일본어 전용 cardName/shortName을 복제하지 않았다. 각 실제 소비 함수의 우선순위를 다시 평가해 위 언어별 분모를 계산했다. 사용처는 source→TMP target→현재 선택된 key로 중복 제거하며 해상도·재사용·반복 관측 수를 더하지 않는다.

172개 Scene/Prefab과 728개 생산 C# 파일, 476개 직렬화 Label, 24개 CSV와 현재 모델 ID를 읽어 연결 후보를 확인했다. 과거 일본어 분모는 위치·모델 후보로만 활용하고 과거의 통과·관측 수는 중국어 결과로 승계하지 않았다. 휴면 사용처 344개는 현재 표시 분모와 분리한다. 현재 연결 대조는 각 언어 8,438개 직접 관측과 357개 같은 소스·대상·키의 독립 identity 증거로 구성하며, 반복 관측이나 등록만 된 키를 완료 분모에 더하지 않는다.

용어표와 Coverage는 간체·번체를 구분한다. 공통 UI에서 간체 `抽奖/皮肤/员工/服务器`, 대만 번체 `轉蛋/造型/員工/伺服器` 등을 사용한다. 상품 속성의 `传统/傳統`은 특정 국가의 양식으로 좁히지 않았다. 튜토리얼의 지시 버튼명, 주방 배치 상태와 직원 파견 상태, 팝업스토어 입장권 명칭을 실제 표시 문맥과 맞췄다.

최종 Glossary는 정본 3,308개와 공통 코드 표기 5개를 포함한 3,313행, Coverage는 6,746행이다. CSV를 다시 파싱해 언어별 키·현재 연결·별칭·원문 불일치·이미지 상태를 대조했으며 오류는 0개다. Full4+GP4 최종 연결 증거의 번역 누락·미측정·품질 플래그·미분류 값·소스 최신성 차이는 모두 0이다. 원시 반복 관측은 언어별 112,747회(Full4 112,528+GP4 219)이며 분모나 완료율에 더하지 않는다.

최신 번역 6,616개는 카탈로그 또는 같은 ID의 정식명 별칭과 일치한다. 형식 인수 294쌍·TMP 태그 160쌍과 한글 및 가나 잔존 검사 오류는 0건이다. 숫자 표기 차이 222개는 같은 상품의 01~05 번호, 三層=3단, 每張=1장당, 雙倍=2배 등 의미가 같은 표기로 각각 검토했다. 효과의 적용 대상·증가/감소·시간·조건과 게임 데이터는 변경하지 않았다. 원어민 최종 승인과 구분한다.

TC GOTCHA95/96은 실제 작은 결과 카드에서 전체 이름이 24.6pt×0.5=12.3px까지 축소되는 것을 확인했다. 해당 ID의 shortName만 `番茄義麵食譜`/`墨魚義麵食譜`로 작성하고 상세의 정식 `義大利麵` 이름은 유지했다. 같은 목록 대상·같은 데이터 종류에서 다른 상품/직원이 구분되지 않는 이름 충돌은 0건이다. FOOD32의 레시피 선택 슬롯은 중국어 shortName이 실제 등록된 경우만 선택하고 그 외에는 name을 사용하며, 기존 한국어·영어·일본어의 선택 정책은 보존한다.

## 기반과 기존 UI 보존

PandaLocalizedLabel에 간체·번체별 글꼴·크기·여백·줄바꿈·행간·정렬·위치·영역 설정을 추가했다. 기존 영어·일본어 직렬화 이름과 값, 한국어·영어·일본어 표시 복원 경로를 유지한다. 표시된 일본어 글꼴을 원본으로 다시 저장하지 않고 원본 TMP/source-font 역할을 기준으로 지역별 글꼴을 선택한다.

PandaLocalizedFontCatalog는 기존 sourceFont→japaneseFont 3개 매핑에 중국어 매핑을 추가한다. PandaLocalizedSpriteCatalog/PandaLocalizedImage는 기존 원본·영어·일본어 참조를 유지하면서 두 중국어 변형을 선택한다. Image와 SpriteRenderer, 중국어 변형만 있는 경우, 오버레이 숨김·원상 복귀·빈 값·재사용을 검수한다. 영문 클래스 이름을 일괄 변경하지 않았다.

현재 승인된 직원 목록의 이미지·이름·배치 버튼 위치, 카드·Grid·스크롤·클릭 영역과 속성 아이콘 7종·배지 크기·갈색 테두리를 보존했다. About/Bonus나 하단 설명 패널은 재설계하지 않았다. 9개 Scene/Prefab과 런타임 Theme의 36개 대상만 중국어 Inspector 프로필로 보정했다. 추가한 중국어 필드를 제외하면 해당 10개 파일의 기존 내용은 시작 시점과 바이트 단위로 같다.

레시피 FOOD32, 뽑기 결과·스킨·관리 세트 수의 이름 선택을 현재 언어로 다시 평가하도록 연결했다. 실제 레시피 선택 슬롯은 5개 언어 왕복, FOOD32→다른 레시피→FOOD32, 같은 값·숨김 재진입을 검수했다. 효과 설명의 숫자·초 단위와 기본 속도를 보존하며 자연스러운 두 줄 표시를 사용했다. 뽑기 효과/획득 카드의 실제 Full HD 글자 높이 기준은 22pt×0.5=11px에서 32pt×0.5=16px로 개선했고, 기존 영역 안에서 중국어 행간을 각각 -28/-9로 보정했다. 팝업스토어 보장 안내는 1024×768 실제 글자 크기 7.91px에서 12.43px로 개선했으며, 게이지 진행/안내의 언어별 설정은 기존 Theme Inspector에서 편집할 수 있다.

## 글꼴

본문은 기존 NotoSansSC-Regular/NotoSansTC-Regular, 원래 영덕대게체를 사용하는 제목·이름 역할은 각각 NotoSansSC-Bold/NotoSansTC-Bold를 사용한다. 일본어 M PLUS Rounded 1c ExtraBold를 중국어 공통 글꼴로 적용하지 않는다. 원본 제목 글꼴 3개 매핑을 그대로 유지했다.

공식 Noto CJK Sans 2.004, 고정 소스 커밋 `f8d157532fbfaeda587e826d4cd5b21a49186f7c`, SIL OFL 1.1 배포본을 사용했다. 출처·SHA256·버전은 `Assets/Fonts/Localization/NotoSansCJK/SOURCE.md`에 기록했으며 라이선스를 빌드 포함 Resources에도 넣었다.

| 글꼴 | 문자 | 글리프 | 실제 아틀라스 |
|---|---:|---:|---:|
| SC Regular / Bold 각각 | 1,615 | 1,613 | 1024×1024 6개 |
| TC Regular / Bold 각각 | 1,646 | 1,644 | 1024×1024 6개 |

번역 전체와 동적 숫자·문장부호·ASCII 문자, 실제 재화 축약 A~J를 포함했다. 소스 cmap 및 SDF 누락은 모두 0이다. TMP 아틀라스 배열의 여유 용량과 실제 atlasTextureCount를 구분해 검사한다. SC·TC 4개 SDF에만 명시적 확장을 허용하고 동적 데이터 보존을 설정했다. 한국어·영어·일본어 글꼴 파일·메모리 및 사용자 Scene 상태 보존 검사는 통과했다.

4개 SDF의 실제 저장 파일 합계는 53,147,785바이트, 신규 Bold OTF 2개의 합계는 14,383,140바이트다. 기존 Regular 자산을 포함한 파일 크기이므로 저장소 순증가나 앱 설치 용량 증가량이 아니다. 실제 원본 제목 역할 339개와 언어별 61,846개 역할 관측에서 잘못된 글꼴 선택·미연결 CJK 0건을 확인했다. 일본어가 적용된 템플릿을 복제한 경우에도 원본 역할과 Material 복원이 유지된다.

## 이미지

카탈로그 원본 35종은 현재 정보 이미지 30종과 현재 CSV 모델이 없는 예비 레시피 5종으로 구분했다. 현재 두 중국어는 각 30개 대응을 사용한다. 牛奶·商店·成功·빈 교환소 제목 판은 두 언어가 같은 그림을 공유한다. 예비 5종은 미노출 보류이며 기존 원본·영어·일본어 참조는 보존한다.

새 정보 PNG 54개는 이미지 편집 도구로 만든 52개와 실제 중국어 팝업스토어 UI 엔진 캡처 2개다. 동일한 기존 PNG 2개는 재사용한다. 원본 캔버스·PPU·Sprite 설정을 보존하고, 그림이 있는 52개 이미지의 승인된 글자 영역 밖 RGBA와 원래 투명도를 독립 재디코딩 검사했다. 원본에 글자만 있는 배너는 승인된 글자 실루엣 내부의 알파 변경을 허용하고 그림 영역은 보존했다. 최종 코드의 팝업스토어 실제 엔진 검수 GP4에서 30개 전체 화면이 독립 검토한 GP3와 바이트 단위로 같고, 2개 튜토리얼 PNG도 해당 엔진 캡처와 정확히 일치했다.

게임 로고 2개는 중국어 브랜드 정책 미정으로 원본을 유지했다. 회사·Google 브랜드 4개, 공통 기호 10개, 장식 2개, 미참조 OPEN 1개를 별도 분류했다. 문자 없는 그림과 승인된 속성 아이콘은 변경하지 않았다.

최종 이미지 소비 검사 101개는 실패·오류 0이다. 원본 Image/SpriteRenderer 대응 30개, 실제 하위 이미지 수명주기 40개, 레시피 카드 28개, 튜토리얼 RawImage 2개, 중국어 변형만 있는 바인딩 1개를 구분해 확인했다. 원본 유지 로고 경로는 `Assets/Sprites/Intro/UI_인트로_4번씬_모두의 레스토랑.png`, `Assets/Sprites/Loading/로딩_타이틀.png`다.

## 실제 UI 검수

기존 검수 프레임워크에서 실제 원본 Scene/Prefab과 생산 표시 함수·현재 모델을 사용했다. 별도 유사 화면이나 Editor용 프로젝트를 만들지 않았다. 계정·SDK·저장·광고·결제·보상 콜백을 실행하지 않았다. 1920×1080 /1280×720 /1024×768을 검사했다.

| 최종 Full4 현재 표시 검사 | 간체 | 대만 번체 |
|---|---:|---:|
| 실제 측정 Label 관측 | 112,528 | 112,528 |
| 검증 조건 수 | 31,390 | 31,390 |
| 번역 누락 / 원문 대체 / 글리프 / 잘못된 글꼴 | 모두 0 | 모두 0 |
| 넘침 / 필수 문구 잘림 / 과소 글자 / 행 겹침 | 모두 0 | 모두 0 |
| 미추적 중국어 / 문장부호·숫자 단위 진단 | 모두 0 | 모두 0 |
| Canvas 해상도 / 카드 프레임 픽셀 검사 실패 | 모두 0 | 모두 0 |

각 16,600개 raw 표시 조합은 owner ID를 포함한 반복 사용 기록이며 현재 연결 분모 8,795개와 구분한다. 숫자·기호 2,124개, 실제 재화 축약 A~J 687개, Lv./층 780개, 레시피 ASCII 초 단위 s 777개로 이루어진 직접 조합 문자열 4,368개(16개 대상)는 각 생산 소스를 별도 확인했다. 중국어 번역 성공으로 더하지 않았다. 휴면 스트레스 관측 3,462개 중 넘침 144개는 현재 연결되지 않은 직원 뽑기 정본 전체 이야기/스킨 문자열 등이며 현재 UI 통과나 번역 연결 건수에 섞지 않았다.

원본 안전 차단 검사는 각 언어에서 의도된 `POPUP_STORE_PHASE_PREVIEW_BLOCKED JA01 disposable presentation safety check` 로그 1개를 발생시킨다. 원시 실행 결과의 commandSucceeded=false와 errorLogs를 그대로 보존했다. 예상 1개/실제 1개, 차단 전후 상태·미지급·SessionFaulted·입장/정산 차단을 확인해 expectedSafetyLogClassificationPassed=true이며 예기치 않은 오류는 0개다. 실제 UI 품질 allPassed=true와 원시 로그 성공 여부를 구분한다. 로그를 숨기거나 실행 차단을 해제하지 않았다.

현재 코드 GP4의 독립 메모리 팝업스토어 실제 엔진은 언어별 15개 전체 프레임·219개 Label 관측에서 오류·누락·글꼴·넘침·잘림 0건으로 통과했다. SC/TC의 결과 카드·상세·보장·결제 안내 24개 전체 화면도 세 해상도에서 확인했다. 작은 번체 효과의 획, 숫자와 초, 보장 조건을 전체 화면 크기로 확인했으며 확대 크롭만으로 가독성을 판정하지 않았다.

최종 Finishing2의 7단계(두 언어 이미지 소비, 간체/번체 뽑기 레이아웃, 간체/번체 직원 목록, 5언어 튜토리얼 프레임 비교, 4개 중국어 글꼴 저장·재로드)는 모두 completed/commandSucceeded/executionCompletedWithOnlyExpectedSafetyLogs=true, errorLogs=0, 기존 글꼴 파일·메모리·사용자 Scene 보존=true다. 중간의 이미지 결과 보고서 Rect 직렬화 오류는 표시 검사와 분리해 수정하고 전체 마감 검사를 다시 실행했다. 실패 로그도 Logs에 보존했다.

- 뽑기 레이아웃: 언어별 실제 7,080개 Label·4,686개 조건·195개 왕복 레이아웃을 확인했다. 원본 TMP YAML과 같은 대상의 언어별 Inspector 프로필에서 행간 기대값을 독립적으로 읽어 1,485개 행간 관측을 대조했다. KO/EN/JA 원래 0, SC/TC 보정 -28 등의 값이 왕복·숨김·재진입마다 일치하며 넘침·행 충돌·문장부호 오류는 0이다.
- 직원 목록: 언어별 92종×3해상도=276개 모델/해상도 사례, 2,692개 조건, 그림 누락 0·품질 오류 0이다. 원본 ScrollRect/Grid와 실제 카드 9개, 생산 이름 바인딩·등급·소유/배치 표시·독립 Init 콜백·스크롤 이동·5언어 복원을 사용했다. 실계정 UIStaff.Init/Show/RefreshStaff와 실제 포인터 이벤트는 실행하지 않았다. 대표 12개 전체 화면(SC/TC×웨이터/홍보×3해상도)에서 오른쪽 그림/이름/버튼 여백과 왼쪽 두 줄 능력 설명을 별도 확인했다. 셋째 행 하단의 Viewport 마스킹은 기존 스크롤 표시다.
- 튜토리얼 프레임: 5언어×3해상도=15개 실제 패널/닫기 버튼 관측이 모두 한국어 원본과 동일하다. 아래의 기존 4:3 잔여 문제를 중국어 표시 오류 0과 구분한다.
- 글꼴 재로드: SC Regular/Bold 1,615자·TC Regular/Bold 1,646자와 실제 6개 아틀라스가 다시 유지됐다. 추가 글리프 0, 예상 밖 확장 0, 소스 cmap/SDF 누락 0이다.

시작 보존 표본 709개 중 변경 없는 678개, 이번 의도된 변경 31개, 미분류 변경 0개다. 별도로 보호한 속성 아이콘/공통 배지 코드/검사/관련 Prefab 등 30개 경로는 모두 같았다. 한국어 7개·영어 3,195개·일본어 3,308개, 합계 6,510개 기존 카탈로그 값은 정확히 같다. 글꼴 카탈로그의 기존 3개 원본/일본어 매핑과 Sprite 카탈로그의 기존 35개 원본/영어/일본어 참조도 중국어 필드를 제외하면 원래 파일과 일치한다.

필수 회귀는 일본어로 표시된 템플릿의 실제 복제 후 중국어 바인딩, 현재 열린 화면의 간체↔번체, 한국어→간체→번체→일본어→영어→한국어, A→B→A·같은 데이터·빈 값·잠금·미소유·숨김·재진입·원본 Sprite/글꼴/Material 복원이다. 번역 성공은 실제 선택된 언어·키·결과를 기준으로 하며 한자 표시만으로 통과하지 않는다. 직접 조합된 미추적 중국어는 별도 실패로 수집한다. 문장부호 행두·여는 괄호 행말·숫자와 단위 분리는 실제 행별 진단 후 문맥과 전체 화면으로 판정한다.

정상 게임 Play·앱 재실행·Android 실기기·원어민 검수는 미실시다. 원래 실행 제한을 우회하지 않았다. 독립 메모리 팝업스토어의 실제 Prefab/런타임 엔진 검수와 정상 계정 진입은 구분한다.

기존 4:3 팝업스토어 튜토리얼의 CanvasScaler(matchHeight=1)와 1600×878.35 패널은 1024×768에서 패널 x=-56.89..1080.89, 닫기 x=987.38..1047.82로 화면 밖까지 확장된다. 중국어 본문 자체의 잘림 0과 기존 전체 프레임의 화면 밖 배치를 구분한다. 기존 한국어·영어·일본어까지 동일한 패널을 임의로 축소하지 않았으며 별도 UI 범위로 남긴다. 과거 일본어 독립 렌더에도 있던 뽑기 상세 캡처의 화면 배치 한계 역시 정상 Play 통과로 표현하지 않는다.

## 남은 원문·브랜드·외부 범위

기존 원문 불일치 고유 21행을 승계했다. 할일 이름/조건 15행과 MainReward58의 표시 3,000/실제 조건 1,000 1행, GOTCHA94~98 설명 5행이다. MainReward58은 이미 할일 16행에 포함되므로 중복 계산하지 않는다. 한국어 표시 문맥을 번역하고 원본 조건·ID·재화·효과를 유지했다. 번역 오류 0과 원문 데이터 불일치를 섞지 않는다.

사용자명·ID·이메일·원어 언어명, 임의 서버 우편/공지/오류 상세와 과거 저장 원문, SDK·스토어 자체 화면, QA 개발자 화면·로그는 번역 완료 분모에서 분리했다. 개발자 표본 라벨 2키와 공통 VIP/OK/MAX/Lv./AI/ID/층 표기는 키별 이유를 용어표·Coverage에 기록한다. 한국어 fallback은 실행용 대체로 유지하지만 중국어 완료로 집계하지 않는다.

## 사용자 확인 경로

현재 빌드 시작 Scene은 FirstLoadingScene이다. 정상 저장·튜토리얼 상태에 따라 Stage1 또는 IntroScene으로 이어진다. 정상 Stage1에서 MainUI 드롭다운 → 설정 → 언어 버튼 → 简体中文 또는 繁體中文을 선택한다. 이는 저장된 Scene·버튼 연결을 확인한 경로이며 이번 작업에서 정상 Play를 직접 실행했다는 뜻은 아니다.

## 최종 상태와 커밋 초안

간체·대만 번체 모두 현재 표시 연결과 가능한 독립 UI 검수를 통과했다. 정상 Play·기기·원어민 확인 및 위 잔여 범위는 미실시/보류로 남긴다. Git 명령·스테이징·커밋·푸시는 수행하지 않았다. 최종 전체 Changes 분류와 전체 파일 목록은 본문 아래 및 최종 채팅에 기록한다.

Commit Summary: `[L10N] 간체·대만 번체 전역 적용 및 중국어 UI 가독성 마감`

Commit Description:

```text
한국어 정본 3,308개 단위의 간체·대만 번체를 적용하고 현재 언어의 목록용 이름과 동적 문장을 연결한다.
지역별 Bold/Regular 글꼴과 54개 새 PNG(실제 엔진 캡처 2개 포함), 두 중국어 이미지 선택·복원 경로를 적용한다.
중국어 Inspector 프로필로 뽑기 카드·능력 설명·보장 안내의 가독성을 보정하며 기존 3언어와 승인된 직원·속성 배지 UI를 보존한다.
원본 UI·생산 표시 로직의 세 해상도·언어 왕복·직원 92종·독립 메모리 게임 검수와 미실시 범위를 기록한다.
기존 원문 불일치 21건, 원본 유지 로고 2개 및 기존 4:3 튜토리얼 프레임 문제는 별도로 남긴다.
```

<!-- FINAL_CHANGE_LEDGER -->

## 최종 전체 Changes 분류

전체 Changes 155개 / 커밋 포함 154개 / 제외·보류 1개

본문 집계 근거 시각: 2027-01-01 07:02:47 KST. 시작 Changes 0개, 현재 staged 0개. HEAD 68ef2d809f1f068c8d539725dc94a0a25b30c422. 원본 index/object와 작업 파일을 읽기 전용으로 대조했으며 명령 기반 Git 조회·변경은 하지 않았다.
전체: 수정 33 / 신규 121 / 삭제 1 / 이름 변경 0. .meta 60개 포함.
커밋 후보: 수정 33 / 신규 121 / 삭제 0 / 이름 변경 0. .meta 59개 포함.
제외·보류: 삭제 1개(.meta 1개). 후보는 분류 제안이며 체크·스테이징·커밋을 수행하지 않았다.

Logs의 검사 JSON·캡처·작성 도구, Library·Temp는 실제 Changes에 포함되지 않는다. Assets에 연결한 중국어 튜토리얼 실제 엔진 PNG 2개와 그 .meta는 기능 자산으로 포함한다. 불필요한 Scene/Prefab 사본·별도 프로젝트·작업 지침·중복 결과 문서는 만들지 않았다.

### 커밋 포함 전체 경로

```text
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02DialogueChecks.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02ImageChecks.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/JA01Checks.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/JA01ConsumerChecks.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/JA01StateChecks.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/PandaEnglishVerification.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/PandaLocalizationFontBuilder.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Fonts/Localization/NotoSansCJK/NotoSansSC-Bold.otf
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Fonts/Localization/NotoSansCJK/NotoSansSC-Bold.otf.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Fonts/Localization/NotoSansCJK/NotoSansTC-Bold.otf
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Fonts/Localization/NotoSansCJK/NotoSansTC-Bold.otf.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Fonts/Localization/NotoSansCJK/SOURCE.md
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Prefabs/UI/UIGacha/GachaCard Slot.prefab
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Prefabs/UI/UIMailbox/MailBox Slot.prefab
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Prefabs/UI/UIManagement/UI Management Layout Staff Slot.prefab
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurantStaffSlot.prefab
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Prefabs/UI/UserReport UI .prefab
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/GachaCollectionUiTheme.asset
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/Localization/Fonts/NotoSansCJK-OFL.txt
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/Localization/Fonts/NotoSansCJK-OFL.txt.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/Localization/Fonts/NotoSansSC-Bold SDF.asset
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/Localization/Fonts/NotoSansSC-Bold SDF.asset.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/Localization/Fonts/NotoSansSC-Regular SDF.asset
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/Localization/Fonts/NotoSansTC-Bold SDF.asset
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/Localization/Fonts/NotoSansTC-Bold SDF.asset.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/Localization/Fonts/NotoSansTC-Regular SDF.asset
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/Food19-thumbnail.zh-Hans.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/Food19-thumbnail.zh-Hans.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/Food19-thumbnail.zh-Hant.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/Food19-thumbnail.zh-Hant.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/Food19.zh-Hans.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/Food19.zh-Hans.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/Food19.zh-Hant.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/Food19.zh-Hant.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaAvailableItems.zh-Hans.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaAvailableItems.zh-Hans.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaAvailableItems.zh-Hant.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaAvailableItems.zh-Hant.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA100.zh-Hans.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA100.zh-Hans.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA100.zh-Hant.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA100.zh-Hant.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA101.zh-Hans.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA101.zh-Hans.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA101.zh-Hant.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA101.zh-Hant.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA102.zh-Hans.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA102.zh-Hans.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA102.zh-Hant.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA102.zh-Hant.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA103.zh-Hans.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA103.zh-Hans.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA103.zh-Hant.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA103.zh-Hant.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA104.zh-Hans.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA104.zh-Hans.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA104.zh-Hant.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA104.zh-Hant.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA91.zh-Hans.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA91.zh-Hans.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA91.zh-Hant.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA91.zh-Hant.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA92.zh-Hans.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA92.zh-Hans.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA92.zh-Hant.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA92.zh-Hant.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA93.zh-Hans.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA93.zh-Hans.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA93.zh-Hant.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA93.zh-Hant.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA94.zh-Hans.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA94.zh-Hans.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA94.zh-Hant.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA94.zh-Hant.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA95.zh-Hans.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA95.zh-Hans.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA95.zh-Hant.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA95.zh-Hant.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA96.zh-Hans.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA96.zh-Hans.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA96.zh-Hant.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA96.zh-Hant.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA97.zh-Hans.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA97.zh-Hans.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA97.zh-Hant.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA97.zh-Hant.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA98.zh-Hans.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA98.zh-Hans.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA98.zh-Hant.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA98.zh-Hant.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA99.zh-Hans.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA99.zh-Hans.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA99.zh-Hant.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA99.zh-Hant.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MailClaimed.zh-Hans.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MailClaimed.zh-Hans.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MailClaimed.zh-Hant.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MailClaimed.zh-Hant.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MailRead.zh-Hans.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MailRead.zh-Hans.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MailRead.zh-Hant.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MailRead.zh-Hant.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MainGachaButton.zh-Hans.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MainGachaButton.zh-Hans.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MainGachaButton.zh-Hant.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MainGachaButton.zh-Hant.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MainShopButton.zh-shared.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MainShopButton.zh-shared.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/Milk.zh-shared.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/Milk.zh-shared.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MiniGameFever.zh-Hans.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MiniGameFever.zh-Hans.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MiniGameFever.zh-Hant.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MiniGameFever.zh-Hant.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MiniGameGameOver.zh-Hans.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MiniGameGameOver.zh-Hans.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MiniGameGameOver.zh-Hant.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MiniGameGameOver.zh-Hant.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MiniGameGameStart.zh-Hans.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MiniGameGameStart.zh-Hans.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MiniGameGameStart.zh-Hant.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MiniGameGameStart.zh-Hant.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MiniGameTimeOver.zh-Hans.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MiniGameTimeOver.zh-Hans.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MiniGameTimeOver.zh-Hant.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MiniGameTimeOver.zh-Hant.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/PopupStoreTutorialGameplay.zh-Hans.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/PopupStoreTutorialGameplay.zh-Hans.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/PopupStoreTutorialGameplay.zh-Hant.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/PopupStoreTutorialGameplay.zh-Hant.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/QueueFull.zh-Hans.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/QueueFull.zh-Hans.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/QueueFull.zh-Hant.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/QueueFull.zh-Hant.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/PandaLocale.json
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/PandaLocalizedFonts.asset
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/PandaLocalizedSprites.asset
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/UI/PopupStore/Account/PopupStorePhasePreviewView.prefab
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/UI/PopupStore/UIPopupStore.prefab
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scenes/LoadingScene.unity
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scenes/Stage1.unity
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/GachaUI/GachaCollectionMachineHud.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/GachaUI/GachaCollectionUiTheme.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/GachaUI/UIGachaCardSlot.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/ManagementUI/UIManagementSetCount.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PandaLocalizedFontCatalog.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PandaLocalizedImage.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PandaLocalizedLabel.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PandaLocalizedSpriteCatalog.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/RecipeUI/UIRecipeSelectSlot.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/StaffUI/UIStaffSkinSlot.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Docs/Localization/L10N_ZH_01_Coverage.csv
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Docs/Localization/L10N_ZH_01_Glossary.csv
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Docs/Localization/L10N_ZH_01_Result.md
```

### 제외·보류 전체 경로 및 이유

```text
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Package/GooglePlayGamesPlugin-2.1.0.unitypackage.meta
```

첫 Unity 가져오기에서 원본 .unitypackage 파일이 없다는 로그와 함께 삭제된 관련 meta. 중국어 기능과 무관해 원본 패키지를 확인하기 전 커밋 제외·보류. Git 복구·Discard를 수행하지 않음.

목록 작성 뒤 최종 채팅 직전에도 전체 상태를 다시 읽어 수와 분류가 동일한지 확인한다. 최종 채팅의 KST 시각은 마지막 확인 시각이다.
