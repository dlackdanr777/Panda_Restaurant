# L10N-JA-01 일본어 전역 현지화 결과

상태: 일본어 전역 연결·독립 UI 전수 검수 완료. 정상 게임 Play·앱 재실행·Android 실기기·원어민 최종 승인은 미실시이며, 아래 검수 범위와 구분한다.

## 범위와 시작 기준

원본 프로젝트 `C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant`에서 작업했다. 시작 메타데이터 HEAD는 `cf1966599585d0db6e138e6510239ca5a5e1f085`, 브랜치는 `26/12/28_QA.03`, 전체 Changes와 staged는 모두 0이었다. Unity 6000.0.16f1을 사용했다. Git 명령·스테이징·커밋·푸시·브랜치 변경·롤백·Discard, 프로젝트 복사·백업 Scene/Prefab, 사용자 Scene 강제 저장은 실행하지 않았다.

승인된 7종 속성 아이콘과 목록·상세 배지의 위치·크기·외곽선·Material·Shader, 상품 그림·카드 클릭 영역을 보존했다. 일본어 글꼴·크기·여백·줄바꿈은 기존 PandaLocalizedLabel의 별도 직렬화 설정으로 추가했다. 원본 한국어·영어 TMP/Rect/Image 설정을 일괄 변경하지 않았다. About/Bonus 재배치는 하지 않았다.

## 번역과 실제 연결

일본어 등록 3,308키 / 영어 3,195키. 원래 영어 3,186키의 값과 한국어·간체·번체 기존 항목은 동일하다. 추가 공통 키 9개와 일본어 전용 표시형 113개(상품 카드38·직원 카드21·좁은 직무 배지6·분류 배지2·아이템 카드40·소유 스킨 카드6)를 연결했다.

실제 연결 고유 번역 단위 3,111 / 표시 사용처 8,795(저장된 사용처8,783 + 생성 사용처12) / 등록만 된 키197이다. 동일 키의 여러 화면·카드 사용처는 중복 제거 후 각각 따로 집계했다. 현재 Source→TMP target→key와 실제 관측을 대조해 8,438곳은 정확한 식별자로, 나머지357곳은 원본 YAML 계층·생성 필드의 동일성 증명으로 연결했다. 미관측 사용처·미관측 키·미등록 키는 모두0이다. 검사 보고서의 반복 상태 사용 수16,600을 이 분모로 재사용하지 않는다.

초기 표본·휴면 원문·외부 값과 실제 표시를 분리했다. 현재 뽑기 머신 목록에는 아이템·직원2종만 연결된다. 미연결 스킨 머신의 공통 미리보기124곳·결과 슬롯124곳 및 퇴역한 직원 원문 설명92곳, 개발자 Test/UITest 전용 구 미니게임4곳 등 휴면 사용처 합계344곳은 현재 표시 분모에 넣지 않았다. 직원 기본 복장을 소유 스킨 슬롯에 넣는 실제 경로92곳은 현재 분모에 포함했다. 관측 역대조 차이15곳은 휴면 진동 설정3·초기 표본5·별도 구형 팝업스토어 프로필6·다른 모델 종류를 넣은 fixture1로 전부 분류했다.

한국어 원문과 현재 CSV/Scene/Prefab/생산 코드를 근거로 번역했다. 정본 이름을 상세에서 유지하면서 좁은 목록에는 38개 상품 카드 이름, 21개 직원 결과 카드 이름, 40개 아이템 카드 이름, 6개 소유 스킨 카드 이름을 사용한다. 카드 이름은 같은 종류 안의 구분 가능성을 검사하며 상세 정본 이름은 유지한다. 92명 직원의 표시형 충돌은 0이다. 직무 배지의 案内/集客/配膳/清掃/警備/調理는 해당 좁은 결과 칸에만 쓰는 기능 표시이며 정본 직무명을 대체하지 않는다.

3,308키의 빈 값·한글 잔존·형식 인수·TMP 태그 구조 오류는 0이었다. 64키의 VIP/OK/MAX/Lv./AI/BGM/ID 등 공통 표기는 키별 이유를 기록했으며 미번역 예외로 포괄 처리하지 않았다. QA 개발자용 영문 문구 2키는 별도 상태다.

## 기반 보완

PandaEnglishResolver는 현재 언어의 실제 번역 결과·원문 대체·글리프 상태를 기록하고 일본어 동적 문장에도 JP 글꼴을 적용한다. 다른 언어로 돌아가면 원래 글꼴·Material과 언어별 설정을 복원한다. 기존 영어용 Oswald 설정과 개별 짧은 이름 우선순위는 유지한다.

UIRestaurantAdminSlot·UISkinGachaCard·UIGachaCardSlot·UIStaffSkinSlot·TokenExchangeView의 표시 이름은 현재 언어의 명시적 cardName/shortName/name을 다시 평가한다. 소유·가격·레벨·효과·보상 계산을 변경하지 않았다. 기존 순수 표시 로직이 계정 조회 함수 안에만 있던 조리 결과·조리 시작·미공개 손님 텍스트는 동일 필드 대입을 순수 표시 함수로 추출해 실제 검수에 사용했다. 직원·관리 직무와 손님 외형 목록의 이름 바인딩도 기존 계정 조회 위치를 유지하면서 같은 표시문을 순수 함수로 추출했다. 관리 장착634개 이름은 배지 옆의 기존 빈 여백을 활용하고, 표시형이 있는367개는 기존 일본어 카드 이름을 재사용한다. 다른 언어의 관리 이름과 상세의 정본 이름은 유지한다. 직무6종은 실제 원본 Grid120×125셀 안에서 이름 폭과 일본어 글자 크기를 조정했다. 배지·그림·행·셀 자체는 바꾸지 않았다. 추가된 3개 소비처 추출은 역변환 시 원본 바이트와 완전히 일치하는지 확인했다.

## 글꼴

기존 NotoSansJP-Regular.otf와 JP SDF만 확장했다. 동적 데이터가 Editor 종료 때 지워지던 JP clearDynamicDataOnBuild를 false로 명시해 저장된 글리프를 보존했다. 전체 일본어 문자와 동적 기호를 바탕으로 1,132문자/1,131글리프, 1024×1024 아틀라스4개를 검증했다. JP SDF 저장소 자산은 8,884,543바이트이며 원본 OTF는 4,533,028바이트 그대로다. 저장소 자산 바이트 수를 앱 설치 용량 증가량으로 표현하지 않는다. KO·EN·SC·TC 글꼴의 의미 있는 데이터 변경은 없다.

## 이미지

카탈로그 원본35종 = 현재 정보 이미지30종 + 현재 모델이 없는 예비 레시피5종. 새 JP PNG34개 = 이미지 편집 도구로 만든33개 + 실제 일본어 게임 UI 렌더로 만든 팝업스토어 튜토리얼1개. 토큰 교환소 제목은 기존 빈 영문 판과 일본어 TMP를 함께 사용해 새 PNG를 중복 생성하지 않았다.

원본 캔버스·Sprite 연결·투명도·PPU·Mesh·preserveAspect를 보존했다. 본체가 있는33개 편집 이미지는 승인된 텍스트 영역 밖 원본 RGBA를 유지하고 일본어 문구만 합성했다. 34개 PNG의 픽셀·크기·투명도 검수를 마쳤다. 일본어 전용 변형만 있는 경우도 SetSprite가 바인딩을 생성한다. 35종의 바인딩·이미지 위 오버레이 숨김·복원·빈 Sprite·재사용·언어 순환을 검사했고 누락0이다.

기존 영어·기호 이미지44개는 현재 정보22/예비5/미참조OPEN1/공통기호10/회사·Google브랜드4/장식HAMA·MILK2로 다시 분류했다. 별도 게임 브랜드 로고2개는 일본어 브랜드 정책이 없어 원본을 유지했다. 팝업스토어의 POPUP STORE 간판은 비트맵이 아니라 실제 TMP였으므로 기존 두 줄 칸에 ポップアップ/ストア를 연결했다.

## 검수 방식과 한계

실제 원본 Scene/Prefab의 수동 표시 하위 구조·실제 데이터·허용된 Init와 순수 생산 표시 함수를 사용했다. 유사 화면을 새로 그려 대신하지 않았다. 1920×1080 /1280×720 /1024×768을 검사했다. 전체 화면 캡처와 실제 글리프 잉크 영역·물리 크기를 함께 확인했으며 넘침0만으로 가독성을 판정하지 않았다.

언어 순환 ko→ja→en→ja→ko, 간체·번체 회귀, A→B→A·같은 데이터·빈 값·미소유·잠금·닫기·재열기·이미지 복원을 검수했다. 계정·뽑기·구매·광고·보상 콜백은 실행하지 않았다.

팝업스토어는 기존 독립 메모리 호스트에서 원래 Prefab과 실제 입장·포장·판매·점수·결과 엔진을 실행해 렌더한다. 실제 정상 Stage1 Play나 운영 계정 검수와는 구분한다. 요정 검수도 실제 템플릿과 순수 아이템 표시이며 UserInfo를 읽는 정상 터치 진입 자체를 실행한 검수가 아니다.

정상 게임 Play·앱 재실행·Android 실기기·원어민 최종 승인은 미실시다. 기존 로그인·SDK·실계정 제한을 우회하지 않았다. 서버 자유 우편·공지·오류 상세, 과거 저장 원문, 사용자명/ID/이메일, 원어 언어명, SDK·스토어 자체 화면, QA 개발자 화면·로그는 번역 완료 분모와 구분한다.

## 기존 데이터 불일치

기존 한국어 표시와 조건/ID가 다른 고유21행을 확인했다. 할일 이름/조건15행 + MainReward58 표시3,000/실제조건1,000 1행 + GOTCHA94~98의 레시피 설명5행이다. MainReward58이 이미 할일16행에 포함되므로 22로 중복 집계하지 않는다. 한국어 표시 문맥을 번역하고 원본 게임 조건·ID·가격·효과는 유지했다. 이 원문 불일치는 일본어 번역 오류0과 구분해 남긴다. 세부 ID·근거는 Coverage 및 `Logs/Localization/L10N_JA_01/challenges-existing-source-conflicts.json`, `characters-ja-audit.json`에 있다.

## 사용자 확인 경로

빌드 시작 Scene은 FirstLoadingScene이다. 정상 진입 시 기존 저장/튜토리얼 상태에 따라 Stage1 또는 IntroScene으로 이어진다. 정상 Stage1 진입 후 MainUI의 드롭다운 → 설정 버튼 → 설정 화면의 언어 버튼 → 日本語를 선택한다. 이 안내는 저장된 Scene·버튼 연결을 확인한 경로이며 정상 Play를 직접 눌렀다는 뜻은 아니다.

원본 프로젝트 Editor의 `Tools > Panda Restaurant > Localization > JA-01 Verify Independent UI`는 독립 UI 전수 검수 메뉴다. 정상 게임 실행·운영 데이터 변경 없이 검수 로그와 캡처를 생성한다.

## 최종 일본어 검사

최종16 실행의 `ja01-checks.json`은 additional-consumers 단계까지 완료했고 `allPassed=true`, 실패 목록0이다. 원본 상점677모델·직원92·스킨60·아이템104·손님15·손님 스킨33을 포함한다. 추가 관리 장착634모델, 직무6종, 손님 기본/스킨44모델, 토큰 교환 현재 상품155종을 실제6칸에서 측정했다. 가격·소유·보상 수치를 바꾸는 콜백은0이다.

| 구분 | 최종 결과 |
|---|---:|
| 일본어 등록 / 형식·태그·글리프 검사 | 3,308 / 오류0 |
| 현재 연결 고유 단위 / 표시 사용처 | 3,111 / 8,795 |
| 현재 사용처 미관측 / 미연결 / 미등록 | 0 / 0 / 0 |
| 주 검사 실제 표시 계측 | 112,497회 |
| 별도 원본 팝업스토어 엔진 계측 | 219회, 15프레임 |
| 번역 누락 / 의도하지 않은 원문 대체 | 0 / 0 |
| 글리프 / 일본어 글꼴 오류 | 0 / 0 |
| 넘침 / 필수 문구 잘림 / 읽기 어려운 축소 | 0 / 0 / 0 |
| 줄 충돌 / 화면 밖 표시 | 0 / 0 |
| Canvas 해상도 / 카드 프레임 / 숫자판 검사 | 453 / 5,118 / 1,290, 실패0 |

등록키와 연결 수는 문구별 고유 분모이고 계측 횟수는 해상도·상태·재사용을 반복한 관측 수다. 두 검사의 관측 합계112,716회를 고유 문구 수로 표현하지 않는다. 미추적 계측4,368회/고유436값은 숫자·단위·Lv.n·VIP·??? 등으로 모두 분류했으며 미분류 언어 문장0이다. 비활성/강제 모델 조합의 스트레스3,462회 중 넘침48회는 현재 실제 연결 판정에 섞지 않았다. 미연결 스킨 결과 이름42회와 현재 결과 슬롯에서 사용하지 않는 원본 직원 설명6회이며, 스트레스 글리프·잘림·축소는0이다.

일본어 배치 래퍼 `ja-result.json`에는 `completed=true`, `ja.allPassed=true`지만 `commandSucceeded=false`가 남는다. JA01StateChecks의 `LogAssert.Expect` 직후 검사용 disposable 세션에 FailClosed를 명시 호출해 `POPUP_STORE_PHASE_PREVIEW_BLOCKED JA01 disposable presentation safety check`라는 기대 오류1건을 발생시켰기 때문이다. 일반 래퍼가 기대 오류도 수집해 REVIEW로 표시한다. 실제 예외 필드는 없고 다른 오류0이다. 이후 실제 ‘진행 확인 필요’ HUD와 미지급·계정/재화/SDK/시간 배율 불변, Scene·글꼴 보존 검사가 통과했다. 검사용 세션 자체는 의도대로 중단 상태로 바뀌므로 세션 상태 불변을 주장하지 않는다. 원래 결과를 성공으로 덮어쓰지 않았다.

## 최종 회귀와 보존

2026-12-31 regression17은 shop/staff/dialogue/common/images/baseline 6개 모두 완료·commandSucceeded=true, 예기치 않은 오류0, Scene 및 글꼴 파일·메모리 보존true다.

| 회귀 | 결과 |
|---|---|
| 영어 상점 | 23,817계측, 누락·대체·글리프·잉크 넘침·잘림·축소0, 재사용·복원true |
| 영어 직원/스킨/아이템 | 28,383계측, 누락·대체·넘침·잘림·축소0 |
| 대사/손님/튜토리얼 | 2,761계측, 실제 연결498, 오류0 |
| 공통/할일 | 5,274계측, 현재 조건334행·생성 상태400, 오류0 |
| 이미지 | 기존 EN8종·JP35종 보존, 전환·빈 값·재사용·원본 복원true |
| 언어 기반 / 실제 선택기 | 11/11 및22/22 통과, KO·EN·JA·간체·번체 선택·글꼴·메모리 설정 복원 |

TMP의 타이포그래피 플래그와 실제 잉크 넘침은 별도로 기록했다. 타이포그래피 단독 플래그를 숨기지 않았으며 실제 잉크·글리프·물리 가독성·화면 캡처와 함께 판정했다.

HEAD 객체와15개 변경 Scene/Prefab을 비교해 원래 RectTransform/TMP/Image/RawImage 5,077블록의 의미 있는 변경0, 기존 PandaLocalizedLabel425개에서 일본어 override필드만 제외하면 비일본어 설정 변경0임을 확인했다. 새 라벨26개·이미지 바인딩13개 및 해당 GameObject의 컴포넌트 참조만 추가됐다. 승인된 아이콘 PNG/Sprite·Material·Shader 원본 해시와 한국어·영어·간체·번체 글꼴 원본을 보존했다. Unity가 재직렬화한 Oswald는 내용 동일성을 확인한 뒤 줄바꿈만 원래 CRLF로 맞췄으며 시작 raw SHA-256까지 일치한다. 원래 EN3,186값·KO/SC/TC 항목/언어 메타데이터·게임 CSV는 그대로다.

## 캡처와 증거의 범위

`Logs/Localization/L10N_JA_01/`의 아래 캡처는 원본 UI 구조를 사용한 독립 검수 결과다. 일반 Play에서 운영 계정으로 찍었다는 뜻은 아니다. UI 캡처는1920×1080,1280×720,1024×768 형제로 보관했고, 별도 팝업스토어 엔진의15프레임은 `gameplay-ja/{해상도}-{상태}.png`에 있다.

- `shop-furniture-1920x1080.png`, `shop-kitchen-1920x1080.png`, `shop-recipe-1920x1080.png`: 원본 프레임·실제 목록/상세 표시. 계정 가격/소유 목록 동작은 실행하지 않아 빈 숫자판/알림은 정상 계정 상태의 증거가 아니다.
- `staff-owned-1920x1080.png`, `shared-staff-inspection-1920x1080.png`: 실제 직원/스킨 표시. 소유 직원 전체 목록을 계정에서 불러오지 않아 오른쪽 소유 목록은 비어 있다.
- `management-equipment-names-1920x1080.png`, `management-staff-role-1920x1080.png`: 실제 관리 프레임·원본 슬롯·Grid 안에서 이름/직무를 검사했다. 계정 배치나 통계의 증거가 아니다.
- `token-exchange-mixed-long-six-1920x1080.png`, `language-picker-1920x1080.png`, `inquiry-1920x1080.png`: 실제 원본6칸·언어 선택기·문의 상태의 글꼴/문구/영역을 확인했다.
- `popupstore-gameplay-ja-1920x1080.png`: 기존 독립 메모리 호스트의 실제 원본 엔진 렌더다. 이 전체 화면은 구형 로컬90초 검수 프로필이며 현재 운영 계정 단계 화면과 구분한다. 현재 단계 HUD/종료/보상 고정 문구는 최종16의 별도 실제 presenter 검사에 포함했다.

`staff-header-role-*`는 순수 직무 setter만 순환해 한 직원의 그림·이름·직무가 완전히 일치하는 데이터 조합이 아니다. equipped-role18관측/font18/FHD16.199px의 글꼴·영역 근거로만 사용하고 정상 직원 대표 캡처에서는 제외한다. `status-preview-item-original-list-*`도 원래 placeholder·빈 아이콘이 남은 부분 필드/Grid 근거이며 완성 전체 화면 대표로 사용하지 않는다.

세부 증거는 기존 Logs의 `connections-current.json/.csv`, `runtime/full16-summary.json`, `runtime/full16-untracked-classification.json`, `Regression/final-summary.json`, `serialized-preservation-proof.json`, `non-japanese-label-preservation-proof.json`, `final-source-validation.json`, `final-image-pixel-review.json`과 Coverage에 기록했다.

## 2027-01-01 일본어 제목 글꼴 보정

사용자가 일본어 제목·가구명·직원명이 기존 영덕대게체보다 가늘다고 확인한 후 보정을 요청했다. 이 절은 앞선2026-12-31 번역 검수 이후의 추가 작업이다.

- 일본어 굵은 표시용으로 M PLUS Rounded 1c ExtraBold(800)를 추가했다. 둥근 획과 두꺼운 제목 대비를 사용하며, 기존 영덕대게체3종의 원본 참조와 같은 sourceFontFile을 기준으로 선택한다. 이름 문자열로 글꼴을 추측하지 않는다.
- 현재 연결된 원본 영덕 TMP 대상337곳(전체 저장 표본557곳과 구분)에 적용한다. 큰 제목·가구/주방/레시피·직원/스킨·손님 이름과 원래 영덕체였던 라벨/버튼이 포함된다. 원래 다른 글꼴이던 본문·관리 장착명·교환소 이름은 Regular를 유지한다.
- Inspector의 Assets/Resources/PandaLocalizedFonts.asset에서 원본3종과 일본어 대체를 편집할 수 있다. 개별 라벨의 japaneseFontOverride가 우선한다. 정적 라벨은 initialFont, resolver는 보존된 sourceFont를 기준으로 선택하여 이미 표시 중인 일본어 글꼴을 원본으로 오인하지 않는다.
- 일본어 번역이 없는 한국어 fallback과 KO·EN·간체·번체에는 이 대체를 적용하지 않는다. 원래 글꼴·Material·영어 Oswald override를 복원한다.
- 새 TTF는3,628,252바이트이며 원본 SHA-256은990f04475a93ef0c7a3fadbaa3307d449172c75ca7c0f9bd754c614b93190e15다. 새 TMP SDF는1,132문자/1,132글리프·1024×1024아틀라스4개·8,888,716바이트, source missing0이며 clearDynamicDataOnBuild=false다. 이 값은 저장소 자산 크기이며 앱 설치 증가량이 아니다. 공식 배포 고정 버전·OFL·출처는 새 글꼴 폴더의 SOURCE.md에 기록했다.
- 첫 검사에서 굵은 획 때문에 리본 라벨·무료 가챠 제목·직원 이름3개에 발생한24회 잉크 넘침을 수정했다. 일본어 설정만 리본24~26, 무료 가챠38~40 자동 크기와 직원명 행간-10으로 보정했다. 정본 이름과 원본 RectTransform·상품·배지·클릭 영역은 유지했다. 별도 실제 엔진에서 시간 표시12회가 가로 경계를 넘는 것을 확인해, 일본어 시간 TMP 폭만145→165(높이43, 중심 위치 동일)로 기존 시계판 안에서 확보했다. 재검수219회는 넘침0이며 시간 글꼴30.8을 유지했다.
- 이번 시작 시 전체 Changes141개였다. 이전 일본어 후보135개와 패키지 meta삭제1개 외에 기존 KO/EN 글꼴5개가 수정된 상태였다. 이5개는 이번 글꼴 교체에서 편집하거나 이전 상태로 복원하지 않고 시작 상태 그대로 보존하며 제외·보류한다.

최종 재검수: 기본 전체112,497회·3,111키를 검사한 뒤, 독립 authored-fontGUID 대조에서 발견한 복제 팝업4대상을 보정했다. 현지화된 TMP를 Instantiate할 때 비직렬화 원본 글꼴 캐시가 사라지는 경로를 수정해, 비활성 clone의 첫 Bind 전에 원래 글꼴·Material·문구·타이포그래피를 유지한다. 같은 실제 복제 소비처4,596회는 Clones/ 최종 결과로 대체하고 별도 실제 엔진 Gameplay/219회를 추가했다. 이4,596회를 기본 전체와 중복 합산하지 않는다. 원본 source#target과 검증된 Stage1 scope별칭을 정규화한 최종337대상·61,806글꼴 역할 관측에서 누락·잘못된 글꼴0, 실제 계측의 원문대체/글리프/넘침/잘림/과도한축소/줄충돌/화면이탈도0이다. ko→ja→en→ja→ko 및 간체/번체·재사용·비활성 복원과 원본 글꼴/Scene 보존을 통과했다. 기존 기대 안전 차단 로그1건으로 기본 래퍼만 REVIEW를 유지하며, Clones/Gameplay 래퍼는 오류0·성공true다.

전후 실제 원본 UI 캡처는 기존 Logs/Localization/L10N_JA_01/ 아래 파일과 FontWeight/ 아래 동일 이름 파일로 비교한다. shop-furniture, staff-owned, staff-skin-description-no-account-list의1920×1080/1024×768전체frame12장을 비교해 제목·이름 굵기 향상, 작은 한자 내부 공간, 잘림·겹침과 기존 그림/배지 배치를 확인했다. 소유 목록은 계정 조회를 하지 않아 빈 fixture이며 해당 빈 목록은 이름 검수 근거로 사용하지 않는다. 정상 Play·앱 재시작·Android 실기기·원어민 최종 승인은 이번에도 미실시다.

보존 근거: FontWeight/start-preservation.json, non-japanese-start-blocks.json, japanese-profile-corrections.json, independent-font-role-proof.json. Stage1/PopupStore의13,331직렬화 블록은 이번 일본어 override필드를 제외하면 시작 상태와 같다.

## 2027-01-01 직원 목록 내부 간격 보정

사용자 확인 화면에서 오른쪽 직원 그림과 이름이 프레임 위쪽에 붙어 보이는 문제를 보정했다. 실제 UIStaff가 모든 직군·행·재사용 카드에 생성하는 UI Restaurant Staff Slot 공통 Prefab의 보유 직원 그림을6 UI단위, 이름을4 UI단위 아래로 내렸다. 이미지의 실제 런타임 Y는15.357→9.357, 이름 Y는-44.9→-48.9다. 그림과 글자 크기는 유지했다. 코드가 보유 상태 갱신마다 원래 위치로 덮어쓰던4개 벡터를 Inspector 직렬화 필드로 전환하고 해당 Prefab에 명시했다. 미보유 실루엣의 위치·크기와 이름 숨김은 유지했다.

영어의 두 줄 이름과 하단 버튼이 닿지 않도록 사용중/배치 버튼2개도4 UI단위 내렸다. 이름과 버튼 사이의 원래 간격을 보존했고 다음 행의 실제 프레임과도 색상 픽셀 겹침이 없었다. 카드 외곽·크기·테마 PNG·머티리얼·Grid·스크롤·왼쪽 상세와 언어별 글꼴·글자 크기·문구는 수정하지 않았다. Prefab의4개 Rect Y와4개 Inspector 필드만 역변환하면 시작 원본의 SHA256과 완전히 같아 다른 필드 보존을 확인했다. Stage1.unity는 이번 간격 작업에서 바꾸지 않았다.

기존 JA01 검수에 focused StaffListSpacing 진입점을 추가했다. 원본 Stage1 직원 패널·ScrollRect·Grid 아래 원본 카드9개를 생성하고 현재92종 모델을 한국어·영어·일본어,1920×1080/1280×720/1024×768에서828회 확인했다. 카드의 실제 SetOwnedVisual/SetUse/SetOperate/BindName/SetFrame/Init 경로를 사용했다. A→B→A·같은 데이터·숨김/재진입·미보유→보유·중국어 간체/번체 포함 언어 복원·9개 콜백·실제 ScrollRect 이동이 통과했다. 원본 배열 참조와 실제 정렬 함수를 검수용 생성에도 연결하고, 선택 카드의 별과 시간은 실제 순수 표시 함수의 정지 상태/레벨1·영구 보너스0으로 렌더했다.

최종 checks-05: staffSpacingPassed=true,8032 assertions,failures0,828/828 이미지와 이름 관측, glyph/글꼴/overflow/clipping/canvas 오류0. 모든828회 글꼴 identity·글자 크기가 시작 배치와 동일하다. 그림/이름 간격의 최소는1920에서0.701px,1280에서0.467px,1024에서0.396px이며 실제 그림과 글자에 겹침이 없다. 위쪽 실제 프레임과 그림 사이의 최소 간격은 다음과 같다.

| 렌더 해상도 | 수정 전 원래 위치 재현 | 수정 후 |
|---|---:|---:|
|1920×1080|14.902px|20.302px|
|1280×720|9.935px|13.535px|
|1024×768|8.419px|11.469px|

1920 기준 그림은5.4 렌더px, 이름/버튼은3.6 렌더px 내렸다. Game View0.61배에서는 각각 약3.29/2.20화면px에 해당한다. 하단 이름/버튼 최소 간격은 수정 전후 동일하다(1920:0.636px,1280:0.424px,1024:0.359px). 다음 행558관측은 실제 두 PNG의 alpha26 이상 픽셀 교차0이다. 특수 프레임의 모서리 별 때문에36회 경계상자 Y값이 음수지만 두 색상은 서로 다른 X에 있어 겹치지 않는다. 투명 Rect나 경계상자만으로 최종 통과시키지 않았다.

전체 원시 JA01 report의 allPassed=false는 기존 영어20개 이름의 작은 글자60관측(20종×3해상도)을 그대로 유지한 결과다. 이번 간격 검수의 신규 실패와 구분하며 영어 글자 크기/문구/줄바꿈을 바꾸지 않았다. 기존 문제를0으로 덮거나 전역 가독성 통과로 보고하지 않는다. 한국어·일본어의 작은 글자 관측은0이다.

검수 근거: Logs/Localization/L10N_JA_01/StaffListSpacing/ja01-checks.json, staff-list-spacing-result.json, final-summary.json, prefab-preservation.json, start-preservation.json, end-preservation.json, checks-05.log. runner 성공, 사용자 Scene·글꼴 파일·글꼴 메모리 보존 모두true다. 계정/운영 저장/광고/결제/정상 Play/실기기/실제 포인터 raycast는 실행하지 않았다. 콜백·스크롤은 격리된 실제 표시 컴포넌트에서 확인했다.

수정 후 실제 원본 UI 전체 화면18장(3언어×2직군×3해상도)은 같은 StaffListSpacing 폴더의 staff-list-{ko,en,ja}-{waiter,marketer}-{해상도}.png다. 소유·배치는 실제 계정 주장이 아닌 지역 표시 fixture이며 배경은 격리 렌더 색상이다. 최종1920/1024 전체 프레임을 육안으로 검수했다. 새 Scene/Prefab/이미지 자산이나 별도 검사 체계는 만들지 않았다.

## 커밋 문안

Summary: `[UI/L10N] 일본어 전역 적용·굵은 제목 글꼴 및 직원 목록 간격 보정`

Description:

- 일본어3,308키와 화면별 짧은 표시형을 적용하고 동적 문장·관리·교환·뽑기·손님·3층 표시를 연결한다.
- JP 글꼴을 확장하고 영덕대게체3종의 일본어 대체로 M PLUS Rounded 1c ExtraBold를 연결한다. 일본어 전용 Inspector 설정·이미지34종·35종 이미지 카탈로그를 추가하고 기존 속성 배지와 KO/EN/CN 언어별 글꼴 설정·게임 데이터는 보존한다.
- 현지화된 결과 카드 복제 시 원본 글꼴·프레젠테이션을 보존한다. 원본 UI 3개 해상도·언어 순환·재사용·복원 검사와 Coverage/용어표/결과 문서를 추가한다. 실제 계정·광고·결제·Android 검수는 포함하지 않는다.

- 공통 직원 목록의 그림·이름·배치 버튼을 미세 하향하고 위치 설정을 Inspector에 노출한다. 원본 카드92종·3언어·3해상도에서 간격·픽셀 겹침·재사용·언어 복원·콜백·스크롤을 검수한다.

커밋 문안만 제공하며 실제 스테이징·커밋·푸시는 수행하지 않았다.

## 최종 Changes

전체 Changes156개 / 커밋 포함150개 / 제외·보류6개. 수정65·신규90·삭제1·이름 변경0, .meta45개 포함. 포함은 수정60+신규90(.meta44), 제외는 기존 글꼴 수정5+패키지 meta삭제1이다. 이번 직원 간격 작업 시작155개에는 앞선 일본어·글꼴 후보149개와 보류6개가 이미 있었다. 기존 원본 코드 UIRestaurantAdminStaffSlot.cs 1개가 새로 변경 상태에 추가됐고, 그 외 공통 카드·기존 검수3개·결과 문서를 추가 편집했다. 이번 편집6파일을 전체 Changes로 표시하지 않는다.

최종 Changes 확인: 2027-01-01 04:53:19 KST. Git 명령 없이 HEAD/index/object와 전체 비무시 파일을 읽기 전용 집계했다. HEAD cf1966599585d0db6e138e6510239ca5a5e1f085 유지, 실제 staged0. 선택/스테이징/커밋/푸시/Discard는 수행하지 않았다. Logs·검수 캡처·Library·Temp는 무시되어 실제 Changes0개이며 기능 후보 합계에 넣지 않았다. 시작 시 이미 변경돼 있던 KO/EN 글꼴5개는 바이트 동일하게 보존했다.

포함150개 전체 경로(필요 .meta44개 포함, 수정/신규 종류는 final-change-classification.json 참조):

```text
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02CommonMailChecks.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02DialogueChecks.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02ImageChecks.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02SerializedLayout.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02ShopChecks.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02VerificationInputs.json
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/JA01Checks.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/JA01Checks.cs.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/JA01ConsumerChecks.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/JA01ConsumerChecks.cs.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/JA01StateChecks.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/JA01StateChecks.cs.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/PandaEnglishVerification.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/PandaLocalizationFontBuilder.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/StaffDataValidation/PopupStoreApprovedUiEvidence.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Fonts/Localization/MPlusRounded.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Fonts/Localization/MPlusRounded/MPLUSRounded1c-ExtraBold.ttf
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Fonts/Localization/MPlusRounded/MPLUSRounded1c-ExtraBold.ttf.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Fonts/Localization/MPlusRounded/SOURCE.md
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Fonts/Localization/MPlusRounded/SOURCE.md.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Prefabs/UI/UIGacha/GachaCard Slot.prefab
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Prefabs/UI/UIMailbox/MailBox Slot.prefab
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Prefabs/UI/UIManagement/Set Count Group.prefab
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Prefabs/UI/UIManagement/UI Management Layout Staff Slot.prefab
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurant FoodType Slot.prefab
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurantStaffSlot.prefab
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Prefabs/UI/UIStaffSkin/UIStaffSkinSlot.prefab
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Prefabs/UI/UserReport UI .prefab
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/Localization/Fonts/MPLUSRounded1c-ExtraBold SDF.asset
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/Localization/Fonts/MPLUSRounded1c-ExtraBold SDF.asset.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/Localization/Fonts/MPLUSRounded1c-OFL.txt
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/Localization/Fonts/MPLUSRounded1c-OFL.txt.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/Localization/Fonts/NotoSansJP-Regular SDF.asset
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/Food19-thumbnail.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/Food19-thumbnail.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/Food19.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/Food19.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaAvailableItems.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaAvailableItems.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA100.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA100.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA101.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA101.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA102.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA102.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA103.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA103.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA104.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA104.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA105.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA105.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA106.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA106.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA107.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA107.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA108.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA108.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA109.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA109.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA91.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA91.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA92.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA92.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA93.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA93.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA94.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA94.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA95.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA95.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA96.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA96.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA97.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA97.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA98.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA98.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA99.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GachaRecipe_GOTCHA99.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MailClaimed.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MailClaimed.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MailRead.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MailRead.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MainGachaButton.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MainGachaButton.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MainShopButton.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MainShopButton.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/Milk.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/Milk.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MiniGameFever.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MiniGameFever.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MiniGameGameOver.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MiniGameGameOver.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MiniGameGameStart.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MiniGameGameStart.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MiniGameSuccess.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MiniGameSuccess.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MiniGameTimeOver.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/MiniGameTimeOver.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/PopupStoreTutorialGameplay.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/PopupStoreTutorialGameplay.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/QueueFull.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/QueueFull.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/PandaLocale.json
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/PandaLocalizedFonts.asset
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/PandaLocalizedFonts.asset.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/PandaLocalizedSprites.asset
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/UI/GachaCollection/TokenExchangeView.prefab
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/UI/PopupStore/Account/PopupStorePhasePreviewView.prefab
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/UI/PopupStore/UIPopupStore.prefab
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/UI/UIPopup.prefab
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scenes/IntroScene.unity
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scenes/LoadingScene.unity
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scenes/Stage1.unity
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/Floor3UI/PopupStoreCurrentGradeHud.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/Floor3UI/PopupStorePhasePreview.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/Floor3UI/PopupStorePhasePreviewView.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/Floor3UI/PopupStorePhaseRewardPresentation.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/Floor3UI/PopupStoreResultPanel.PhasePreview.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/GachaUI/GachaCapsule.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/GachaUI/GachaResultCardPopup.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/GachaUI/TokenExchangeView.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/GachaUI/UIGachaCardSlot.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/GachaUI/UIGachaItemSlot.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/GachaUI/UIItemGacha.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/GachaUI/UISkinGachaCard.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/MailUI/UIMailDetailPopup.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/ManagementUI/UIManagementLayout.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/ManagementUI/UIManagementLayoutStaffSlot.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/ManagementUI/UIManagementSetCount.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/MiniGameUI/UIMiniGame.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PandaEnglishResolver.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PandaLocalizedFontCatalog.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PandaLocalizedFontCatalog.cs.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PandaLocalizedImage.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PandaLocalizedLabel.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PandaLocalizedSpriteCatalog.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PictorialBookUI/Status/UIStatusItemPreview.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PictorialBookUI/UICustomerView.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PictorialBookUI/UIPictorialBookCustomerSkinSlot.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PictorialBookUI/UIPictorialBookGachaItemSlot.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PictorialBookUI/UIPictorialBookGachaItemView.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/RecipeUI/UIRecipePreview.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/RestaurantAdminUI/UIRestaurantAdminSlot.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/StaffUI/UIRestaurantAdminStaffSlot.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/StaffUI/UIStaff.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/StaffUI/UIStaffSkin.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/StaffUI/UIStaffSkinSlot.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/UpgradeUI/UIRecipeUpgrade.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Docs/Localization/L10N_JA_01_Coverage.csv
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Docs/Localization/L10N_JA_01_Glossary.csv
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Docs/Localization/L10N_JA_01_Result.md
```

제외·보류6개 전체 경로와 이유:

`C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Package/GooglePlayGamesPlugin-2.1.0.unitypackage.meta` — 원본 패키지가 없는 orphan meta의 기존 삭제. 일본어 글꼴 범위와 무관하여 보류.

`C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/TextMesh Pro/Examples & Extras/Resources/Fonts & Materials/Oswald Bold SDF.asset` — 이번 시작 시 이미 있던 기존 EN 글꼴 변경. 시작 상태를 그대로 보존하고 제외.

`C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/TextMesh Pro/Fonts/Dovemayo_gothic SDF.asset` — 이번 시작 시 이미 있던 기존 KO 글꼴 변경. 시작 상태를 그대로 보존하고 제외.

`C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/TextMesh Pro/Fonts/영덕대게체.asset` — 이번 시작 시 이미 있던 기존 KO 글꼴 변경. 시작 상태를 그대로 보존하고 제외.

`C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/TextMesh Pro/Fonts/영덕대게체(상점 타이틀).asset` — 이번 시작 시 이미 있던 기존 KO 글꼴 변경. 시작 상태를 그대로 보존하고 제외.

`C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/TextMesh Pro/Fonts/영덕대게체(손님 소개).asset` — 이번 시작 시 이미 있던 기존 KO 글꼴 변경. 시작 상태를 그대로 보존하고 제외.
