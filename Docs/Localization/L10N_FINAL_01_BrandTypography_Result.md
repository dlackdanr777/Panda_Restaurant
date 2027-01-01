# L10N-FINAL-01 게임 제목·CJK 제목 글꼴 마감

## 작업 기준

원본 프로젝트 `C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant`에서 작업했다. 시작 HEAD는 `4b82f47cce12a807c9e28aea541d71955ec50dc0`, 브랜치는 `26/12/28_QA.03`, 전체 Changes와 staged는 0개였다. 시작 시 실행 중인 Unity Editor는 없었다. Git 명령은 읽기 전용을 포함해 실행하지 않았으며 index/object와 작업 파일을 읽는 기존 상태 확인 도구를 사용했다.

프로젝트 사본·worktree·백업 Scene/Prefab·강제 Scene 저장을 만들거나 실행하지 않았다. 운영 계정·사용자 저장 언어·재화·진행도·SDK·광고·결제를 변경하지 않는다. 기존 직원 위치·속성 배지·본문 역할·한국어/영어 문구와 글꼴은 보존 대상이다.

## 제목 기준과 실제 대상

| 언어 | `brand.title` |
|---|---|
| ko | 모두의 레스토랑 |
| en | Everyone's Restaurant |
| ja | みんなのレストラン |
| zh-Hans | 大家的餐厅 |
| zh-Hant | 大家的餐廳 |

기존 카탈로그에 언어별 `brand.title` 1개씩만 추가했다. 나머지 모든 기존 번역 값과 언어 메타데이터는 시작 시점과 일치한다. 중국어 첫 튜토리얼의 게임 이름과 일관된다.

실제 대상은 LoadingScene의 Title Image 806527775(938×500, preserveAspect=true)와 IntroScene의 Canvas/Intro/First/Second/Logo Image 123219921(800×400, 초기 비활성, preserveAspect=true)다. 회사 스플래시와 FirstLoadingScene은 변경하지 않는다.

원본 로딩 로고는 2003×1182, 인트로는 641×378이다. 같은 아트의 해상도 차이이며 정규화 alpha IoU 0.99752, 불투명 RGB 평균 차 5.13/255를 확인했다. 언어별 고해상도 로고 4개를 두 위치에서 공유하는 방식을 사용한다. 원본 한국어 PNG와 Sprite는 보존한다.

## 글꼴 비교와 범위

원본 영덕대게체·상점 타이틀·손님 소개와 같은 sourceFontFile 역할을 현재 172개 Scene/Prefab에서 다시 읽었다. raw 557개 필드(기본523/상점30/손님4)는 활성·비활성·현재 미연결을 포함하므로 실제 적용 분모로 사용하지 않는다. 전체 476개 직렬화 라벨의 일본어/간체/번체 non-null FontOverride는 모두 0이었다. 원본 필드와 최종 실제 표시를 독립 대조한 현재 적용 대상은 339개(기본310/상점25/손님4)로, 각 언어에서 339개 모두 선정 글꼴이 적용됐다. 이는 이전 작업의 339를 복사한 수치가 아니다.

비교 후보는 일본어 M PLUS Rounded 1c Black 900, Resource Han Rounded CN/TW의 Bold 700·Heavy 900이다. 기존 일본어 ExtraBold 800과 Noto SC/TC Bold를 동일한 원본 UI·영역·해상도로 비교한다. 후보는 빌드 제외 Editor 영역에만 생성하고 최종 채택 얼굴만 Resources에 추가한다.

Resource Han Rounded는 공식 v0.990, commit `e2aa86c72809c2c42a54ac810b82aeb3236ba267`, SIL OFL 1.1 정적 TTF다. CN/TW 부분집합에 현재 게임의 모든 필요 문자가 있어 전체 SC/TC 묶음은 추가하지 않았다. CN/TW의 지역별 자형은 실제 윤곽 차이로 확인했다. M PLUS Black은 기존 ExtraBold와 같은 Google Fonts commit `bc0a790ea62a542b47a4ba2478249c0625057ae4`, Version 1.060, SIL OFL 1.1 정적 TTF다.

공식 출처: [Resource Han Rounded v0.990 배포](https://github.com/CyanoHao/Resource-Han-Rounded/releases/tag/v0.990), [지역·굵기·라이선스 안내](https://github.com/CyanoHao/Resource-Han-Rounded/blob/v0.990/README.md), [고정 버전 M PLUS Rounded 1c](https://github.com/google/fonts/tree/bc0a790ea62a542b47a4ba2478249c0625057ae4/ofl/mplusrounded1c). 각 소스의 SHA·바이트·라이선스는 해당 Assets/Fonts/Localization 폴더의 SOURCE.md와 LICENSE에 기록하고 배포용 OFL을 Resources에 포함했다.

선정: 일본어 M PLUS Rounded 1c Black 900, 간체 Resource Han Rounded CN Heavy 900, 대만 번체 TW Heavy 900. 원본 UI 전체 프레임 39장(원본9/후보30)을 같은 배율로 비교했다. 700은 깨끗하지만 기존 Noto Bold와 감성 차이가 작았고 900은 둥근 획 끝과 통통한 이름이 분명했다. 작은 번체 이름에서도 획 안 공간과 주변 간격을 유지했다. 후보별 45,198회 실제 표시 관측과 동일 source/target/model/text/resolution 쌍을 대조했다. 최대 추가 자동 축소는 일본어 0.532%, 간체·번체 0.628%이며 3% 이상 추가 축소는 0이다. 대표 비교 범위를 최종 전체 역할 분모로 쓰지 않는다.

선정한 TTF/SDF는 이미 Unity/TMP에서 생성한 후보 파일과 .meta를 원본 프로젝트의 최종 경로로 이동해 GUID를 유지했다. 미채택 Bold 후보는 Editor의 빌드 제외 영역에만 남고 새 Resources 비교 자산은 없다. 기존 Noto Bold/일본어 ExtraBold 자산은 기존 참조·보존 범위를 유지하여 변경하지 않았다. 기본 글꼴 생성 명령도 이미 선택된 Inspector 매핑을 기본값으로 덮어쓰지 않도록 했다.

| 선정 얼굴 | 문자 / 글리프 | 실제 1024² 아틀라스 | TTF 바이트 | SDF 바이트 |
|---|---:|---:|---:|---:|
| JP Black | 1,156 / 1,156 | 4 | 3,635,260 | 8,899,708 |
| CN Heavy | 1,615 / 1,613 | 6 | 13,688,972 | 13,283,453 |
| TW Heavy | 1,646 / 1,644 | 6 | 9,126,632 | 13,296,320 |

일본어는 기존 번역 문자 외 명시적 ASCII 동적 문자까지 포함한다. 최종 경로 재로드 시 소스 cmap/SDF 누락 0, 추가 확장 0, 아틀라스·Material·GUID 유지로 통과했다. 새 Material의 Face Dilate는 모두 0이며 가로 비율을 왜곡하지 않았다. 새 TTF 합계 26,450,864바이트, SDF 합계 35,479,481바이트, PNG 4개 합계 9,843,520바이트는 저장소 자산 크기다. 실제 앱 빌드·설치 용량 증가량은 측정하지 않았다.

원래 이름 글꼴을 상속하던 뽑기 배지가 이미 현지화된 TMP.font를 원본으로 캐시하여 목록에서는 Regular, 공유 결과에서는 Bold가 되던 차이를 실제 기존 관측에서 확인했다. 두 실제 카드 소비처가 보존된 OriginalFont와 개별 언어 fontOverride만 상속하도록 보정했다. 소유 라벨의 기존 영어 글꼴 선택을 유지하고 크기·위치·이벤트·그림·테두리는 상속하거나 바꾸지 않았다. 런타임 HUD/결제 창의 FontFrom도 실제 Stage1 부모의 영덕 원본 글꼴을 읽는다. 해당 부모의 영어 override는 없고 기존 영어 실제 얼굴은 원본 영덕이므로 영어 역할 변화가 없다.

## 검사와 보존

실제 원본 Scene/Prefab·현재 모델·기존 생산 표시 함수 및 기존 독립 UI 검수 구조를 사용한다. 1920×1080, 1280×720, 1024×768에서 전체 화면·글자 잉크·자동 축소·줄 간격·인접 그림/버튼을 함께 확인한다. 확대 크롭만으로 가독성을 판정하지 않는다.

정상 Play·앱 재실행·Android 실기기·실계정 인트로 스킵은 미실시 범위로 구분한다. 저장 언어 초기화는 기존 MemoryPreferenceStore와 실제 Ensure/OnEnable 경로를 사용하며 사용자 PlayerPrefs를 바꾸지 않는다.

### 로고 첫 표시와 연출

기존 두 Image에 PandaLocalizedImage 컴포넌트만 각각 하나 추가하고, 이미지 카탈로그에는 원본 Sprite 행 두 개와 공유 변형 네 개를 연결했다. 원본 Image·Rect·계층·이름·활성 상태와 애니메이션은 바꾸지 않았다. 연결 추가를 제거하면 원래 Scene 바이트와 일치하는 검사를 통과했고, 마지막 실행 후에도 연결 직후의 Scene·카탈로그 해시가 유지됐다.

최종 로고 검사는 42개 시작 조건(저장된 5언어/저장 없음/잘못된 저장 × 두 위치 × 세 해상도), 958개 확인, 105개 실제 애니메이션 포즈에서 통과했다. 로딩은 첫 카메라 렌더 전에 선택 Sprite가 적용됐다. 인트로는 기존 0초 비활성 상태를 유지하며, 24.9초 활성화 및 25~26초 알파 페이드에서 선택 Sprite를 유지했다. 비활성 동안의 언어 변경·재진입·같은 소스 재설정·5언어 왕복도 통과했다. 메모리 저장 대역에서 write/save는 모두 0이며 사용자 저장을 바꾸지 않았다.

최초 검사에서 비활성 인트로까지 활성 전 Sprite 선택을 요구한 24개 판정은 과도한 조건이었다. 해당 실패 원본 결과는 Logs에 보존하고, 미표시 상태와 최초 활성 표시를 구분하여 재실행했다. 비활성 외국어 12조건의 `selectedBeforeFirstRender=false` 기록을 그대로 남겼으며, 실제 첫 활성의 선택 조건은 완화하지 않았다.

전체 화면 30장(5언어 × 로딩/인트로 × 세 해상도)을 각각 직접 검토했다. 정확한 제목, 간판·새·가지·잎·식기 장식, 비율, 가독성에 문제가 없고 잘림·겹침·이전 한국어 잔흔이 없다. 원본 한국어 인트로의 낮은 해상도와 16:9 양옆 여백은 기존 상태를 유지한다. 실제 스킵 콜백은 정상 Scene 로딩으로 이어져 호출하지 않았고, 스킵 코드·클립·시간 제어의 원본 해시 보존으로 구분했다.

### 글꼴 상속과 생성 카드

실제 Stage1 뽑기 부모의 첫 TMP 2088002674와 원본 영덕 sourceFontFile을 독립 확인한 후 기존 FontFrom·HUD·결제 선택 창 생성 함수를 호출했다. 언어마다 원본 역할/실제 얼굴 25행(5라벨 × 5언어), 한국어/영어 최초 얼굴 보존, 세 해상도 실제 창 표시를 통과했다. 카드 슬롯과 공유 결과의 신규 배지도 원본 이름 역할을 유지했다. 뽑기·교환·결제 콜백은 0회다.

별도 마감 검사는 일본어/간체/번체 각각 실제 표시 7,095회, 확인 9,631개, 캡처 18장에서 실제 사용 범위의 글꼴·글리프·넘침·잘림·작은 글씨·실패가 모두 0이었다. 기존 미사용 소비처에 가상 긴 문구를 넣는 stress-only 넘침은 일본어48/간체144/번체144로 따로 남아 있으며, 실제 사용 UI의 통과 분모에 넣지 않는다.

### 기존 UI 보존

시작 시 확보한 716개 파일 해시 중 701개는 동일하고 15개는 이번 연결·글꼴 카탈로그·표시 상속·기존 검수 코드의 의도한 수정이었다. 원본 Scene/Prefab, Stage1, 승인된 직원 그림·이름·버튼 위치, 카드/Grid/스크롤/클릭 영역, 속성 아이콘·갈색 테두리, 한국어/영어 및 기존 본문 글꼴·원본 로고·회사 스플래시·연출 코드는 보존됐다. 변경된 폰트 카탈로그의 새 GUID 9개를 기존 값으로 역치환하면 시작 파일과 정확히 일치한다. 번역 카탈로그도 `brand.title` 추가만 제외하면 기존 다섯 언어 객체와 정확히 같다.

### 최종 전체 화면 검사

| 실제 요청 언어 | 전체 실제 표시 관측 | 글꼴·글리프·넘침·잘림·작은 글씨·실패 | 직원 현재 언어 관측 | 직원 배치 검사 |
|---|---:|---:|---:|---|
| ja | 112,543 | 모두 0 | 276 | PASS |
| zh-Hans | 112,543 | 모두 0 | 276 | PASS |
| zh-Hant | 112,543 | 모두 0 | 276 | PASS |

3해상도·현재 모델·언어 왕복·재사용·숨김/재진입·원본 Font/Material 복원과 기존 생성 함수를 검사했다. 각 전체 보고서 `allPassed=true`다. 원래 차단된 운영 저장 프리뷰가 각 실행에서 `POPUP_STORE_PHASE_PREVIEW_BLOCKED` 안전 로그 1개를 남겨 raw wrapper의 `commandSucceeded=false`는 그대로 유지했다. 예상치 못한 오류는 0이며 `executionCompletedWithOnlyExpectedSafetyLogs=true`, Font/FontMemory/Scene 보존도 true다. 안전 차단을 없애거나 우회해 통과시키지 않았다.

일본어 직원 전용 helper는 KO/EN/JA 총 828관측을 포함한다. raw `allPassed=false`와 English `smallText=60`은 Before에도 동일한 기존 결과다. 일본어 자체 276관측은 품질 오류 0, `staffSpacingPassed=true`다. 간체·번체 직원 전용 보고서는 각각 276관측, 품질 오류 0, raw `allPassed=true`다. 범위 밖 영어 글씨를 변경하거나 raw값을 숨기지 않았다.

기존 EditMode 직무 검사에서 같은 passive 그룹의 형제 EquipText가 수동 OnEnable 호출 전에 Canvas 전체 갱신에 참여하여 원본 영덕 글꼴로 직전 CJK 문구를 그리려는 경고가 있었다. 별도 실사용 정적 검사의 해당 형제 9관측과 실제 직무 54관측은 모두 선택 글꼴·glyph=true/fallback=false였다. 정상 Play의 자동 OnEnable 실행이나 화면 프레임 오류로 혼동하지 않으며 이 독립 검수 단계의 한계로 기록한다.

최종 선택 경로에서 전체 프레임 42장(직원 9카드 목록18장 + 가구/레시피/주방/손님/가챠/공유/요정/관리24장)을 직접 다시 검토했다. 후보 이미지가 최종 이미지와 완전히 같다고 가정하지 않았다. 3언어 모두 작은 획 안 공간과 긴 이름의 구분이 유지되고, 프레임에 새로 닿는 그림·이름·버튼이 없다.

Before 대표 영덕70역할 26,811관측을 각 언어의 최종 After에서 동일 source/target/domain/model/key/text/locale/resolution 및 중복 횟수까지 대조했다. 누락·표시 영역 변경·선택 TTF 불일치·3% 이상 추가 자동축소는 모두 0이다. 최종 추가 자동축소 최대는 일본어0.531915%, 간체·번체0.627957%다. 이는 전체 역할 분모와 별개인 같은 모델·문구의 정밀 비교 통계다.

## 최종 결과

### 같은 배율 전체 화면 비교

원본 Scene/Prefab의 동일 영역·같은 해상도 전체 프레임이다. 확대 크롭이나 후보 이미지를 최종 적용 캡처로 대체하지 않았다.

| 대표 화면 | 이전 | 최종 적용 |
|---|---|---|
| 일본어 직원 목록, 1920×1080 | [이전](C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Logs/Localization/L10N_FINAL_01/Before/ja/StaffSpacing/staff-list-ja-marketer-1920x1080.png) | [이후](C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Logs/Localization/L10N_FINAL_01/After/ja/StaffSpacing/staff-list-ja-marketer-1920x1080.png) |
| 간체 가구, 1920×1080 | [이전](C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Logs/Localization/L10N_FINAL_01/Before/zh-Hans/shop-furniture-1920x1080.png) | [이후](C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Logs/Localization/L10N_FINAL_01/After/zh-Hans/shop-furniture-1920x1080.png) |
| 번체 레시피, 1024×768 | [이전](C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Logs/Localization/L10N_FINAL_01/Before/zh-Hant/shop-recipe-1024x768.png) | [이후](C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Logs/Localization/L10N_FINAL_01/After/zh-Hant/shop-recipe-1024x768.png) |

| 언어 | 최종 로딩 1920×1080 | 최종 인트로 1920×1080 |
|---|---|---|
| ko | [로딩](C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Logs/Localization/L10N_FINAL_01/Logos/brand-loading-ko-1920x1080.png) | [인트로](C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Logs/Localization/L10N_FINAL_01/Logos/brand-intro-ko-1920x1080.png) |
| en | [로딩](C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Logs/Localization/L10N_FINAL_01/Logos/brand-loading-en-1920x1080.png) | [인트로](C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Logs/Localization/L10N_FINAL_01/Logos/brand-intro-en-1920x1080.png) |
| ja | [로딩](C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Logs/Localization/L10N_FINAL_01/Logos/brand-loading-ja-1920x1080.png) | [인트로](C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Logs/Localization/L10N_FINAL_01/Logos/brand-intro-ja-1920x1080.png) |
| zh-Hans | [로딩](C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Logs/Localization/L10N_FINAL_01/Logos/brand-loading-zh-Hans-1920x1080.png) | [인트로](C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Logs/Localization/L10N_FINAL_01/Logos/brand-intro-zh-Hans-1920x1080.png) |
| zh-Hant | [로딩](C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Logs/Localization/L10N_FINAL_01/Logos/brand-loading-zh-Hant-1920x1080.png) | [인트로](C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Logs/Localization/L10N_FINAL_01/Logos/brand-intro-zh-Hant-1920x1080.png) |

### 최종 실제 역할과 독립 게임 표시

현재 원본 역할 339개는 전체 UI336개와 실제 기존 PopupStore 게임 엔진에서만 나타나는 3개(`2200143`, `2200043`, `2200083`)의 합집합이다. 모델·해상도·언어 전환 횟수로 역할 수를 부풀리지 않았다. 언어마다 원본 역할61,846관측과 생성7역할567관측, 합계62,413관측에서 실제 source TTF와 Material 아틀라스가 모두 선정 결과와 일치했다. 개별 CJK override 우선순위를 우회하여 통과시키지 않았고 유지한 CJK 굵기 예외는 0개다.

생성7역할은 목록/공유 결과의 신규 배지2개와 실제 Gacha 부모의 HUD2개·결제 선택3개다. 원본339개와 분리해 집계했다. 기존 본문 Noto Regular는 일본어45,969관측, 간체·번체각45,972관측에서 잘못 변경된 source가 0이었다. 카탈로그의 세 원본 역할×세 언어 매핑9개와 source/SDF 해시도 별도로 확인했다.

raw557 중 339 이외의 218개는 Editor검증17, 숫자·공용기호·외부값12, 회사 스플래시3, GetHash 유틸리티3, dormant/stress2, 이번 현재 표시로 관측하지 않은 원본 필드181로 경로별 분류했다. 비활성이라는 이유만으로 미사용으로 판정하지 않았고, 미관측181개를 적용 통과에 넣지 않았다. fresh source와 현재 키로 재확인한 기존 연결 후보337개는 모두 이번 실제 관측에 포함됐다.

최종 기존 독립 게임 표시 엔진 검사는 3언어×3해상도에서 언어별15개 전체 프레임·219개 실제 라벨을 생성했고 `commandSucceeded=true`, 예상치 못한 오류0이었다. 219개 모두 실제 `_MainTex == font.atlasTexture` 및 자동축소 비율 기록을 확인했다. 자연스러운 authored-max 대비 자동축소 비율과 Before 대비 추가축소율은 서로 다른 값으로 구분한다. 이 실행은 메모리 검수용 이용 기록이며 실제 계정·운영 저장·광고·결제에 적용되지 않았다.

합의한 다섯 언어팩의 이번 구현 범위는 마감했다. 정상 Play, 앱 종료/재실행, Android 실기기, 실제 포인터 스크롤·클릭·인트로 스킵, 원어민 최종 교정은 미실시다. 기존 데이터 불일치나 다른 UI 개편으로 범위를 확장하지 않았다.

## 커밋 변경 목록

전체 Changes 45개 / 커밋 포함 44개 / 제외·보류 1개

문서 작성 집계: 2027-01-01 21:11:25.934 KST. 수정16/신규28/삭제1/이름변경0, .meta15개 포함. 포함 후보는 수정16/신규28, .meta14개다. 제외는 삭제1개(.meta1)다. 포함은 권장 목록이며 실제 스테이징·커밋·선택 상태를 조작하지 않았다. 종료 직전 전체 재확인 시각은 최종 채팅에 기록한다.

수정 포함 전체 경로:

```text
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02DialogueChecks.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02ImageChecks.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/JA01Checks.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/PandaEnglishVerification.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/PandaLocalizationFontBuilder.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Fonts/Localization/MPlusRounded/SOURCE.md
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/PandaLocale.json
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/PandaLocalizedFonts.asset
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/PandaLocalizedSprites.asset
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scenes/IntroScene.unity
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scenes/LoadingScene.unity
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/GachaUI/GachaAcquisitionBadge.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/GachaUI/GachaCollectionUiElements.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/GachaUI/UIGachaCardSlot.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/GachaUI/UISkinGachaCard.cs
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/PandaLocalizedLabel.cs
```

신규 포함 전체 경로:

```text
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Fonts/Localization/MPlusRounded/MPLUSRounded1c-Black.ttf
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Fonts/Localization/MPlusRounded/MPLUSRounded1c-Black.ttf.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Fonts/Localization/ResourceHanRounded.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Fonts/Localization/ResourceHanRounded/LICENSE.txt
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Fonts/Localization/ResourceHanRounded/LICENSE.txt.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Fonts/Localization/ResourceHanRounded/ResourceHanRoundedCN-Heavy.ttf
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Fonts/Localization/ResourceHanRounded/ResourceHanRoundedCN-Heavy.ttf.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Fonts/Localization/ResourceHanRounded/ResourceHanRoundedTW-Heavy.ttf
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Fonts/Localization/ResourceHanRounded/ResourceHanRoundedTW-Heavy.ttf.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Fonts/Localization/ResourceHanRounded/SOURCE.md
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Fonts/Localization/ResourceHanRounded/SOURCE.md.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/Localization/Fonts/MPLUSRounded1c-Black SDF.asset
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/Localization/Fonts/MPLUSRounded1c-Black SDF.asset.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/Localization/Fonts/ResourceHanRounded-OFL.txt
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/Localization/Fonts/ResourceHanRounded-OFL.txt.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/Localization/Fonts/ResourceHanRoundedCN-Heavy SDF.asset
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/Localization/Fonts/ResourceHanRoundedCN-Heavy SDF.asset.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/Localization/Fonts/ResourceHanRoundedTW-Heavy SDF.asset
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/Localization/Fonts/ResourceHanRoundedTW-Heavy SDF.asset.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GameTitle.en.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GameTitle.en.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GameTitle.ja.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GameTitle.ja.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GameTitle.zh-Hans.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GameTitle.zh-Hans.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GameTitle.zh-Hant.png
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/LocalizationImages/GameTitle.zh-Hant.png.meta
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Docs/Localization/L10N_FINAL_01_BrandTypography_Result.md
```

제외·보류 전체 경로:

```text
C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Package/GooglePlayGamesPlugin-2.1.0.unitypackage.meta
```

원본 unitypackage가 없다는 Unity 가져오기 로그가 있는 고아 .meta 삭제다. 이번 로고·글꼴 기능과 관계없어 보류했다. 임의 복원·롤백·Discard를 하지 않았다. 시작 전체 Changes는 0개였고, 종료 목록의 기능 후보와 이 범위 밖 삭제를 구분했다.

Logs 및 검수 캡처, Library, Temp, Editor/QABuildExclusions의 비교 후보는 현재 ignore 규칙으로 실제 Changes에 포함되지 않는다. 새 미채택 Bold 비교 글꼴은 Editor 영역에만 있으며 Resources에 없다. 기존 본문/Noto Bold/JP ExtraBold 자산은 보존했다. AGENTS.md와 기존 JA/ZH 결과 문서는 변경하지 않았다.

## 한국어 커밋안

Summary: [L10N] 다국어 게임 로고와 CJK 제목 글꼴 마감

Description:

- 로딩·인트로의 기존 Image에 5언어 제목 로고를 연결하고 저장 언어의 최초 표시와 페이드를 보존한다.
- 원본 영덕 역할에 일본어 Black900, 간체 CN Heavy900, 번체 TW Heavy900을 적용하고 글꼴 출처·OFL을 포함한다.
- 생성 배지·HUD의 원본 글꼴 상속을 보정하며 기존 한국어·영어·본문과 승인 UI 위치를 유지한다.
- 원본339역할·생성7역할과 3해상도의 실제 표시·Material·언어 왕복을 검수하고 결과를 기록한다.

운영 계정/저장 실행과 정상 Play·Android 검수는 이 커밋안의 수행 범위에 포함하지 않는다.
