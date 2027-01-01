# L10N-EN-03 — 문맥에 맞는 영어와 실제 UI 표시 보정

프로젝트: C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant

기준 HEAD: c227dbc2872d21aa97518831f814f7c199b3d194. Git 명령은 실행하지 않았으며 HEAD·index·object를 읽는 기존 검사기로 현재 전체 변경을 판별했다. 작업 시작에는 이전부터 없던 GooglePlayGamesPlugin 패키지 .meta 삭제1개만 있었다. 사용자 FirstLoadingScene, 선택, Edit Mode와 글꼴 메모리/파일을 보존했다.

## 사용자 제보와 확인한 원인

3층 요정 팝업은 기존 EN02 검사 카드와 다른 실제 템플릿을 사용했다. 기존 원본 표본은 card322187146/TMP700580678이고 실제 Stage1 아이템 결과 카드는 UIGachaCard1346693520/TMP1866684191, PandaLocalizedLabel725000000000002199이다. Habitat가 별도 Fairy Item Inspection Canvas(Overlay, sorting30000, 1920×1080, match0.5)를 만들고 GachaResultCardPopup이 원본을 복제하여 Init→ShowItem→SetData→활성화→BringToFront의 .85 화면 맞춤 배율로 표시한다. 결과 상세의 원래 Gacha Canvas는 match0.2로 별도 검사했다.

실제 템플릿에는 영어 wrap이 빠져 NoWrap 상태였고, SetName은 기존 동일 ID의 shortName을 사용하지 않았다. 이름 TMP197.0037×48.7659와 눈에 보이는 주황 이름칸의 내부 영역도 같지 않았다. 단순히 TMP Rect에 들어가는지로는 테두리와 아래 획을 판별할 수 없었다. 복제 뒤 설정이 유실된 것이 주원인은 아니며, 생성·초기화 후에도 잘못된 실제 템플릿 설정이 그대로 적용됨을 재현했다. 원래 표시를 분리 환경에서 재현한 90종×3해상도270관측 중261개가 보수적 이름칸 기준에 실패했다. 이는261종이 아니라87종×3관측이다. 주황색면의 보수적 core를 넘친 경우와 추가 안전 여백만 침범한 경우를 구분한 중간 시도 증거도 Logs에 보존했다.

실제 원본 경로는 Assets/Scenes/Stage1.unity / Canvas Group/Main Canvas/Gacha UI/Anime UI/Scroll View/Viewport/Content/Item Gacha UI/UI Skin Gacha Card/NPC Name Text이다.

수정은 실제 아이템 이름과 같은 구조의 직원 결과 이름(TMP413071612, UIGachaCard1965755068, label725000000000002039) 두 곳의 Inspector 영어 설정에만 Normal wrap과 margin(3,0.25,3,2.75)을 적용했다. 결과 카드의 기본 Auto20–32, Rect·정렬·카드 외곽·아트·한국어 설정을 유지했다. 이름은 영어에서만 기존 같은 ID의 cardName→shortName→name을 선택하며, 짧은 키가 없으면 정본 영어를 사용한다. 도감은 정본 name을 유지한다. 본문·수치·보상·확률은 바꾸지 않았다.

상점 목적지 버튼은 현재 층이 아닌 이동 목적지를 표시하는 기존 동작을 보존했다. 미해금1F / 1층에서 VIP / VIP에서1F를 검사했고 원래 잠금 조건과 콜백을 유지했다. Utility의 영어 표시만1F/VIP/3F로 맞췄으며 다른 언어의 기존1f/vip/3f 경로는 유지했다. Kitchenrack의 철자를 유지하면서 실제 생성되는 UITabSlot의 표시를 Shelf로 변경했다. UIKitchenTabSlot의 주석 코드는 수정하지 않았다.

## 변경한 영어 전체

카탈로그는 기존3186키를 유지하며 영어 값21개만 변경했다. 새 short키0개, 한국어·일본어·간체·번체 데이터 변경0개이다. 주방 정본8개와 연결 챌린지7개를 함께 맞췄다. Leisure Kitchen Shelf는 가구 Leisure Shelf와 정본 이름 충돌을 피하기 위해 유지하고, 기존 주방 카드 short형은 그대로 재사용한다.

| 실제 위치 / 키·ID | 이전 영어 | 이후 영어 | 근거 / 검증 |
|---|---|---|---|
| category.floor.Floor1 | Floor 1 | 1F | 층 목적지/짧은 층 표시; 내부 enum·ID 유지 |
| category.floor.Floor2 | VIP Room | VIP | 층 목적지/짧은 층 표시; 내부 enum·ID 유지 |
| category.floor.Floor3 | Floor 3 | 3F | 층 목적지/짧은 층 표시; 내부 enum·ID 유지 |
| category.kitchen.Kitchenrack | Kitchen Shelves | Shelf | 생성된 실제 UITabSlot의 Shelf 표시 통과 |
| clearCounter | Clear Counter | Clear | 동일 버튼·아이콘 영역, 21.75→31 UI font units |
| popupstore.tutorial.2.body | Tap Pack to deliver!<br>Tap Clear Counter to start over if needed. | Tap Pack to deliver!<br>Tap Clear to start over if needed. | 실제 page2 RenderPage 표시; Clear 버튼 명칭과 일치 |
| data.kitchen.COOKTOOL09.name | Hanging Kitchen Tools | Hanging Tools | 주방 문맥 중복 제거, 특징 유지; 실제 상세 이름 625418525 ×3해상도 통과 |
| data.kitchen.KITCHENRACK01.name | Basic Kitchen Shelf | Basic Shelf | 주방 문맥 중복 제거, 특징 유지; 실제 상세 이름 625418525 ×3해상도 통과 |
| data.kitchen.KITCHENRACK03.name | Cabin Kitchen Shelf | Cabin Shelf | 주방 문맥 중복 제거, 특징 유지; 실제 상세 이름 625418525 ×3해상도 통과 |
| data.kitchen.KITCHENRACK04.name | Red Kitchen Shelf | Red Shelf | 주방 문맥 중복 제거, 특징 유지; 실제 상세 이름 625418525 ×3해상도 통과 |
| data.kitchen.KITCHENRACK08.name | Single Kitchen Shelf | Single Shelf | 주방 문맥 중복 제거, 특징 유지; 실제 상세 이름 625418525 ×3해상도 통과 |
| data.kitchen.KITCHENRACK11.name | Chic Kitchen Basket | Chic Basket | 주방 문맥 중복 제거, 특징 유지; 실제 상세 이름 625418525 ×3해상도 통과 |
| data.kitchen.KITCHENRACK12.name | Home Kitchen Shelf | Home Shelf | 주방 문맥 중복 제거, 특징 유지; 실제 상세 이름 625418525 ×3해상도 통과 |
| data.kitchen.KITCHENRACK14.name | Safari Kitchen Shelf | Safari Shelf | 주방 문맥 중복 제거, 특징 유지; 실제 상세 이름 625418525 ×3해상도 통과 |
| data.challenge.MainReward271.description | Buy Hanging Kitchen Tools | Buy Hanging Tools | 동일 상품 ID와 명칭 일치; 실제 챌린지 두 사용처 ×3해상도 통과 |
| data.challenge.MainReward35.description | Buy Basic Kitchen Shelf | Buy Basic Shelf | 동일 상품 ID와 명칭 일치; 실제 챌린지 두 사용처 ×3해상도 통과 |
| data.challenge.MainReward95.description | Buy Cabin Kitchen Shelf | Buy Cabin Shelf | 동일 상품 ID와 명칭 일치; 실제 챌린지 두 사용처 ×3해상도 통과 |
| data.challenge.MainReward121.description | Buy Red Kitchen Shelf | Buy Red Shelf | 동일 상품 ID와 명칭 일치; 실제 챌린지 두 사용처 ×3해상도 통과 |
| data.challenge.MainReward224.description | Buy Single Kitchen Shelf | Buy Single Shelf | 동일 상품 ID와 명칭 일치; 실제 챌린지 두 사용처 ×3해상도 통과 |
| data.challenge.MainReward289.description | Buy Chic Kitchen Basket | Buy Chic Basket | 동일 상품 ID와 명칭 일치; 실제 챌린지 두 사용처 ×3해상도 통과 |
| data.challenge.MainReward310.description | Buy Home Kitchen Shelf | Buy Home Shelf | 동일 상품 ID와 명칭 일치; 실제 챌린지 두 사용처 ×3해상도 통과 |

아래22개는 번역 데이터 추가가 아니라 실제 UIGachaCard 이름의 기존 shortName 연결 변경이다. 그중12개는 3층90종에도 포함되고 나머지10개는 공유 아이템 결과 상세의 비요정 대상이다. 도감 정본 이름은 모두 유지한다.

| 실제 위치 / ID / 재사용 키 | 이전 표시 | 이후 표시 | 근거 / 검증 |
|---|---|---|---|
| TMP1866684191 / GOTCHA02 / data.item.GOTCHA02.shortName | Steamed Bun Couple | Steamed Bun Pair | 기존 동일 ID 짧은 표시형 재사용; Floor3 및 공유 결과 상세 통과, 도감 정본 유지 |
| TMP1866684191 / GOTCHA07 / data.item.GOTCHA07.shortName | Gentle Sweet Potato | Sweet Potato | 기존 동일 ID 짧은 표시형 재사용; Floor3 및 공유 결과 상세 통과, 도감 정본 유지 |
| TMP1866684191 / GOTCHA17 / data.item.GOTCHA17.shortName | Elephant Watering Can | Elephant Can | 기존 동일 ID 짧은 표시형 재사용; Floor3 및 공유 결과 상세 통과, 도감 정본 유지 |
| TMP1866684191 / GOTCHA18 / data.item.GOTCHA18.shortName | Work Glove Brothers | Glove Brothers | 기존 동일 ID 짧은 표시형 재사용; Floor3 및 공유 결과 상세 통과, 도감 정본 유지 |
| TMP1866684191 / GOTCHA37 / data.item.GOTCHA37.shortName | Shampoo & Conditioner | Shampoo & Rinse | 기존 동일 ID 짧은 표시형 재사용; Floor3 및 공유 결과 상세 통과, 도감 정본 유지 |
| TMP1866684191 / GOTCHA55 / data.item.GOTCHA55.shortName | Friendship Bowling Pins | Friendship Pins | 기존 동일 ID 짧은 표시형 재사용; Floor3 및 공유 결과 상세 통과, 도감 정본 유지 |
| TMP1866684191 / GOTCHA74 / data.item.GOTCHA74.shortName | Eleven Grape Siblings | 11 Grape Family | 기존 동일 ID 짧은 표시형 재사용; Floor3 및 공유 결과 상세 통과, 도감 정본 유지 |
| TMP1866684191 / GOTCHA79 / data.item.GOTCHA79.shortName | Strawberry Princess | Berry Princess | 기존 동일 ID 짧은 표시형 재사용; Floor3 및 공유 결과 상세 통과, 도감 정본 유지 |
| TMP1866684191 / GOTCHA82 / data.item.GOTCHA82.shortName | Bucktooth Bunny Slippers | Bunny Slippers | 기존 동일 ID 짧은 표시형 재사용; Floor3 및 공유 결과 상세 통과, 도감 정본 유지 |
| TMP1866684191 / GOTCHA87 / data.item.GOTCHA87.shortName | Grumpy Mood Lamp | Grumpy Lamp | 기존 동일 ID 짧은 표시형 재사용; Floor3 및 공유 결과 상세 통과, 도감 정본 유지 |
| TMP1866684191 / GOTCHA88 / data.item.GOTCHA88.shortName | Grandpa Alarm Clock | Old Alarm Clock | 기존 동일 ID 짧은 표시형 재사용; Floor3 및 공유 결과 상세 통과, 도감 정본 유지 |
| TMP1866684191 / GOTCHA90 / data.item.GOTCHA90.shortName | Blanket Hermit Crab | Blanket Crab | 기존 동일 ID 짧은 표시형 재사용; Floor3 및 공유 결과 상세 통과, 도감 정본 유지 |
| TMP1866684191 / GOTCHA92 / data.item.GOTCHA92.shortName | Salt-Grilled Fish Recipe | Salt-Grilled Fish | 기존 동일 ID 짧은 표시형 재사용; 공유 결과 상세 통과, 도감 정본 유지 |
| TMP1866684191 / GOTCHA94 / data.item.GOTCHA94.shortName | Kimchi Fried Rice Recipe | Kimchi Fried Rice | 기존 동일 ID 짧은 표시형 재사용; 공유 결과 상세 통과, 도감 정본 유지 |
| TMP1866684191 / GOTCHA95 / data.item.GOTCHA95.shortName | Tomato Pasta Recipe | Tomato Pasta | 기존 동일 ID 짧은 표시형 재사용; 공유 결과 상세 통과, 도감 정본 유지 |
| TMP1866684191 / GOTCHA96 / data.item.GOTCHA96.shortName | Squid Ink Pasta Recipe | Squid Ink Pasta | 기존 동일 ID 짧은 표시형 재사용; 공유 결과 상세 통과, 도감 정본 유지 |
| TMP1866684191 / GOTCHA97 / data.item.GOTCHA97.shortName | Mackerel Sushi Recipe | Mackerel Sushi | 기존 동일 ID 짧은 표시형 재사용; 공유 결과 상세 통과, 도감 정본 유지 |
| TMP1866684191 / GOTCHA98 / data.item.GOTCHA98.shortName | Mushroom Hot Pot Recipe | Mushroom Hot Pot | 기존 동일 ID 짧은 표시형 재사용; 공유 결과 상세 통과, 도감 정본 유지 |
| TMP1866684191 / GOTCHA100 / data.item.GOTCHA100.shortName | Mushroom & Squash Recipe | Mushroom Squash | 기존 동일 ID 짧은 표시형 재사용; 공유 결과 상세 통과, 도감 정본 유지 |
| TMP1866684191 / GOTCHA101 / data.item.GOTCHA101.shortName | Panda Crepe Recipe | Panda Crepe | 기존 동일 ID 짧은 표시형 재사용; 공유 결과 상세 통과, 도감 정본 유지 |
| TMP1866684191 / GOTCHA102 / data.item.GOTCHA102.shortName | Ham Sandwich Recipe | Ham Sandwich | 기존 동일 ID 짧은 표시형 재사용; 공유 결과 상세 통과, 도감 정본 유지 |
| TMP1866684191 / GOTCHA104 / data.item.GOTCHA104.shortName | Shrimp Pizza Recipe | Shrimp Pizza | 기존 동일 ID 짧은 표시형 재사용; 공유 결과 상세 통과, 도감 정본 유지 |

## 실제 사용 경로와 분모

| 검사 사용처 | 이번 실행 범위 | 판정 |
|---|---|---|
| 3층 실제 요정 팝업 | 현재 표시 가능한90종 ×3해상도=270개 현재 관측; 수정 전270 별도 | 현재 이름 초과/잘림/겹침/과소크기/이전이름/누락glyph0 |
| 공유 아이템 결과 상세 |104종 ×3=312 | 같은 팝업 clone·Init·ShowItem·활성화·fit 후 통과 |
| 공유 직원 결과 상세 |최장/짧은/최장 A→B→A ×3=9 | ShowStaff 표시 전용 receipt, 재사용·닫기·카드본문 입력 소비·한국어 복원 통과 |
| 실제 도감 두 사용처 |104종 ×2곳 ×3=624 | 원래 정본 이름과 레이아웃 회귀 통과, popup과 별도 |
| 상점 목적지/주방/이름/작은 층 상태 |현재 영어2172 + 한국어복원36 =2208 관측; 과거before33 별도 | 실제 원본/Prefab 생성·갱신 후 영어 기하/한줄/가독성·상태·복원 통과 |
| Clear 및 실제 튜토리얼page2 |2라벨 ×3=6 현재 관측, before6 별도 | 이름칸·버튼·아이콘·mask 확인, 현재0실패 |
| 공유 고정문구·챌린지 회귀 |5247라벨 관측, 변경 챌린지7개×실제2사용처×3 포함 | glyph/누락/가시초과/잘림0, 언어·비활성 재진입 통과 |
| 이전 직원 역할 보정 |두 원본 위치의 역할/상태 반복·언어 복원 | 전용 RunRoleClosure allPassed |
| 언어 기반 회귀 |core11 + 실제 선택기/출석 표시22체크 | 전부 성공, 실제 출석28데이터의3해상도 검사 포함 |

해상도는1920×1080 /1280×720 /1024×768이다. Popup 최종 전체1485관측 중 현재1215개와 역사적 before270개를 분리한다. 고유popup캡처30개이고 동일staff경로3번 포함 캡처 이벤트33개를33파일로 세지 않는다. 검사는 실제 코드를 호출하는 독립 EditMode PreviewScene·임시 메모리 폰트·원본 UI neighborhood에서 수행했다. 실제 Overlay 설정을 검증한 뒤 같은 CanvasScaler와 popup fit을 offscreen camera로 투영해 측정·캡처했으며 더 넓은 Rect나 유리한 배율로 바꾸지 않았다. 정상 게임 전체 Play·물리적 요정 touch·Android 실행을 완료했다고 주장하지 않는다.

상점은 실제 Stage1 UIFloorButtonGroup/3개 preview LeftText, 실제 UIKitchenTab.Init의 UITabSlot Prefab 복제→공유 RefreshSlots(정상 UpdateUIOptimized도 사용)→UITabSlot.UpdateUI→BindResolver를 검사한다. 상품 목록은 기존 cardName 우선과 정본 fallback을 사용하고 모델677개를 순회한다. 변경한 주방 정본8개와 Leisure 대조1개는 실제 UIKitchenPreview.SetLocalizedPresentation의 별도 name키를 검사한다. 실구매·해금 변경·게임 층 전환을 실행하지 않고 실제 클릭 콜백에 독립 카운터를 연결하여 목적지를 확인했다.

Clear는 실제 UIPopupStore.prefab#200088의 기존 버튼319×127·라벨180×37을 유지했다. 튜토리얼은 PopupStorePhasePreviewView의 실제 pages 데이터와 illustration 참조를 분리 복제한 뒤 RenderPage(2)를 호출했다. Play·티켓·ticketStatus가 숨겨지고 요청0인 실제3/5 안내 화면을 캡처했다. 첫 검수 시 마지막 페이지 컨트롤이 겹친 잘못된 fixture는 통과 근거에서 제외하고 attempt-01로 보존했다. 상점에서도 여러 탭/두 층 그룹이 동시에 보이던 중간 fixture 캡처를 최종 근거로 쓰지 않았다.

## 수정 전후 캡처와 실제 크기

UI font units와 투영된 nominal 화면px는 서로 다른 단위이다. 다음 팝업 값은1024×768이다. 자동 최소20을 낮추거나 세 줄을 허용하지 않았다.

| 이름/위치 | 이전 | 이후 |
|---|---|---|
| GOTCHA01 Sotteok Siblings |20.5 /1줄 /21.67px |20 /2줄 /21.14px |
| GOTCHA55 Friendship Bowling Pins→Friendship Pins |20 /1줄 /21.14px |21.05 /1줄 /22.25px |
| GOTCHA82 Bucktooth Bunny Slippers→Bunny Slippers |20 /1줄 /21.14px |21.5 /1줄 /22.73px |
| Clear Counter→Clear |21.75 /1줄 /10.58px |31 /1줄 /15.08px |
| tutorial2 body |36 /2줄 /20.34px |36 /2줄 /20.34px |

팝업 현재 최저 nominal글자19.82px(1280×720)이며 원본20–32 범위 안에 있다. GOTCHA01의 glyphbottom−13.111은 보수적안전영역−13보다0.111local 낮지만 실제 주황 아트 경계까지3.085local(1024에서3.26화면px) 여유를 직접 확인했다. TMP rect 초과를 숨기거나 mask로 자르지 않았으며 그림자·별pill·설명칸과 겹치지 않았다.

1024×768의 재현 실패/수정/정상 도감 대표:

![요정82 수정 전](C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Logs/Localization/L10N_EN_03/fairy-before-GOTCHA82-1024x768.png)
![요정82 수정 후](C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Logs/Localization/L10N_EN_03/fairy-after-GOTCHA82-1024x768.png)
![요정01 두 줄](C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Logs/Localization/L10N_EN_03/fairy-after-GOTCHA01-1024x768.png)
![도감 정본 유지](C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Logs/Localization/L10N_EN_03/pictorial-canonical-1921264920-1024x768.png)
![실제 주방 Shelf 탭](C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Logs/Localization/L10N_EN_03/shop-kitchen-after-1024x768.png)
![실제 튜토리얼3/5](C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Logs/Localization/L10N_EN_03/concise-after-1-1024x768.png)

대표3이름 GOTCHA01/55/82의3해상도before/after는 Logs/Localization/L10N_EN_03에 저장했다. runtime popup 원시값은 popup-result.json / popup-english-checks.json, 최종실사수치는 popup-final-validation-summary.json, 상점은 concise-shop-result.json / compact-shop-checks.json, 작은버튼은 concise-common-result.json / concise-common-checks.json, 공통회귀 common-result.json, 역할 roles-result.json, 언어회귀 baseline-result.json에 있다. 이 Logs·Temp는 기존 ignore 대상으로 실행용 자산이나 커밋 파일이 아니다.

## 작은 상품 이름의 추가 가독성 보정

기존 영어 이름칸140×26.7046에서 원래14–20 자동범위를 유지하기만 하면1024 nominal7.12px까지 작아졌다. 677모델 중348개가9px 미만이었고 최저3개를 직접 읽기 어려운 사례로 확인했다. 기하검사 통과를 가독성 완료로 재사용하지 않고 추가 대조했다. 단어를 기계적으로 지우면 같은 category에서 구별이 없어질 위험이 있어 추가 canonical/short문구는 바꾸지 않았다.

대신 프로젝트에 이미 있는 Oswald Bold SDF(원본 TTF: Assets/TextMesh Pro/Examples & Extras/Fonts/Oswald-Bold.ttf)를 공용 FoodType Slot Prefab 이름 TMP6045249944111013996 / localized label725000000000002001의 영어 fontOverride에만 연결했다. 같은 label의 minimum14→20, maximum20 유지로 영어범위20–20을 Inspector에서 편집한다. 기존 Geometry정렬·NoWrap·Overflow·Rect·카드·아트·가격·한국어값은 그대로다. 새 글꼴 자산/다운로드/원본폰트수정0개이다. 이 한 이름 사용처의 가독성 근거가 있는 보정이며 전 화면 영어 글꼴/크기를 일괄 변경하지 않았다.

첫 Oswald 대조는 font face의 line box 때문에18에 정착했다. 최종20에서는 typographic line box29.64가26.70보다 크더라도 실제 glyph가 기존 가시영역에 온전히 들어가는지 직접 측정하고, thumbnail·알림·가격 Graphic(텍스트 포함)과 교차, 마스크, 줄 수를2031관측에서 확인했다. 실제 glyph높이는1024에서9.08–10.96px이고 모두 한 줄/영역초과0/인접교차0/잘림0이다. Overflow설정을 변경하거나 마스크로 숨기지 않았다.

| 최종 이름칸 |1920×1080 |1280×720 |1024×768 |
|---|---|---|---|
| 677종 모두 Oswald20 UI font units |nominal18.00px |nominal12.00px |nominal10.17px |
| 원래 최저3명14 UI units→최종20 |세 해상도모두2031관측 통과 |한 줄, 전체 명칭 유지 |RACK08/TABLE14_01/FRIDGE06 직접 실사 통과 |

주방 Shelf 탭은14→23(1024 nominal6.34→10.41px), Basic Shelf 상세는17.55→28(8.92→14.24px), VIP 목적지25는2줄→1줄이다. 작은 상세 층 배지 VIP는주방/가구23(11.69px),직원23.9(12.15px)로기존칸안에표시된다. 목록의짧은 VIP 상태3글자는15.95(8.11px)이며관찰값으로기록한다. 영어 전체 UI가본문크기라는주장은하지않는다.

최종1024 small-name before와after:

![기존 글꼴 최소 이름](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Logs/Localization/L10N_EN_03/shop-small-font-before-RACK08-1024x768.png>)
![최종 Oswald20 이름](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Logs/Localization/L10N_EN_03/shop-small-worst-RACK08-1024x768.png>)

최종 raw는08:23:51Z 시작 concise-shop-result.json / compact-shop-checks.json이다. originalOswaldPreserved/cardFontLocaleRestore/카탈로그fallback/재사용/다른탭/비활성재진입/목적지callback/typo복원 모두true이다. Oswald의파일sha·glyph0/char0/atlas1·dirtyfalse는전후및cleanup후동일했다. 처음의348작은이름관측은이최종검사로해소된이력이며현재활성잔여348로남기지않는다.

## 보존과 검수의 한계

영어 측정 범위에서 확인한 가시 넘침·잘림·겹침·누락·이전 이름 잔존은0이다. 기존 한국어 작은 층 배지2곳의 vip 획이원래Rect를1.78local초과하는6관측은한국어보존 baseline으로분리했으며영어실패/신규회귀로세지않았다. 작은카드의기존규격은유지되어1024에서이름은여전히작은목록용캡션이라는한계가있다. 실기기/정상Play/재실행의최종가독성은미실시이다.

현재 실행에서 사용자 FirstLoadingScene handle/active/root22개/dirtyfalse/selection0/Playfalse와 protected font3종의 파일sha·dirty·glyph·character·atlas 메모리 상태가 각 검사 전후 동일했다. Scene을 로드·저장·폐기하거나 사용자 계정/PlayerPrefs·가격·보유/능력/해금/보상·광고/결제·서버 데이터를 변경하지 않았다. Stage1 디스크 수정은 실제 결과 카드 두 이름 localized label의 영어wrap/margin과 세 작은 층 배지의 영어 전용 localized label 추가이다. 층 배지 TMP1512272302/1576815770/2135924392는 원래고정35여서 VIP폭68.14가57.65/60칸을 넘쳤다. 같은 Rect 안에서 영어 Auto23–35·좌우margin6·NoWrap을 Inspector에 두며 한국어는 원래고정35와margin으로복원한다. 기존 직원 역할/상태 배치 보정과 도감 원본파일, GachaResultCardPopup 입력·닫기 구현은 보존했다.

기존 Coverage의6871(원본6859+factory12)연결을 이번 실제popup 통과나 전체게임 완료 분모로 쓰지 않는다. 같은 key라도402개 itemusage(Floor3 90+shared104+도감2×104)는 독립 사용처로 기록하고 staff대표는 별도 회귀 summary이다. 미실시 정상Play·실기기·재시작·브랜드이미지·서버 자유문구·SDK자체 화면은 과거 보류 범위를 유지한다.

사용자 검수 시작은 실제 저장된 FirstLoadingScene이다. 정상 승인 환경에서 FirstLoadingScene→LoadingScene→튜토리얼 완료 계정 Stage1(미완료는 기존 IntroScene 완료/건너뛰기)→메인 펼침 메뉴→설정→언어→English. Shop→Kitchen→Shelf 및 상품 상세A→B, VIP목적지 버튼은 기존해금 상태에 맞춰 확인한다. 이미 해금된3층에서 요정을 눌러 긴이름/다른이름/닫고재열기/열린상태KO↔EN을 확인한다. 이번에 실제 수행한 독립 표시 검증과 이 정상 게임 검수 안내는 구분한다.

Coverage 최종은10,866data행/12열이다. 원래3186 translation_unit /6859 authored /12 factory를 유지하고 runtime_usage219(아이템194+상점25), usage_regression208(도감), readability_regression348(과거발견 후최종재검증), focused_regression_summary5를별도기록했다. 신규고유사용처427을원래6871완료율로합산하지않는다. BOM+CRLF·CSV인용·완전중복0·usage identity중복0을확인했다.

## 전체 Changes와 커밋 제안

전체 Changes 21개 / 커밋 포함 20개 / 제외·보류 1개. 전체 수정19·신규1·삭제1·이름변경0이며 .meta1은작업전부터있던삭제이다. 스테이징0이고 Git명령/스테이징/커밋은 실행하지 않았다. taskstart 전체1개와현재21개를 직접 비교했으며과거10/193개는 재사용하지 않았다. 실행/표시자산과 runtime코드12개, Editor검수소스5개, 결과/coverage문서3개가 포함된다.

| 상태 | 커밋 포함 전체 경로 |
|---|---|
| 수정 | [Assets/Editor/PandaRestaurant/Localization/EN02DialogueChecks.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02DialogueChecks.cs>) |
| 수정 | [Assets/Editor/PandaRestaurant/Localization/EN02ShopChecks.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02ShopChecks.cs>) |
| 수정 | [Assets/Editor/PandaRestaurant/Localization/EN02StaffChecks.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/EN02StaffChecks.cs>) |
| 수정 | [Assets/Editor/PandaRestaurant/Localization/PandaEnglishVerification.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/Localization/PandaEnglishVerification.cs>) |
| 수정 | [Assets/Editor/PandaRestaurant/StaffDataValidation/GachaResultCardPopupTests.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Editor/PandaRestaurant/StaffDataValidation/GachaResultCardPopupTests.cs>) |
| 수정 | [Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurant FoodType Slot.prefab](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Prefabs/UI/UIRestaurantAdmin/UIRestaurant FoodType Slot.prefab>) |
| 수정 | [Assets/Resources/PandaLocale.json](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Resources/PandaLocale.json>) |
| 수정 | [Assets/Scenes/Stage1.unity](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scenes/Stage1.unity>) |
| 수정 | [Assets/Scripts/Floor3/EnhancementFairyHabitat.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/Floor3/EnhancementFairyHabitat.cs>) |
| 수정 | [Assets/Scripts/UI/FurnitureUI/UIFurniturePreview.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/FurnitureUI/UIFurniturePreview.cs>) |
| 수정 | [Assets/Scripts/UI/GachaUI/UISkinGachaCard.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/GachaUI/UISkinGachaCard.cs>) |
| 수정 | [Assets/Scripts/UI/Kitchen/UIKitchenPreview.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/Kitchen/UIKitchenPreview.cs>) |
| 수정 | [Assets/Scripts/UI/RestaurantAdminUI/UIFloorButtonGroup.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/RestaurantAdminUI/UIFloorButtonGroup.cs>) |
| 수정 | [Assets/Scripts/UI/RestaurantAdminUI/UIKitchenTab.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/RestaurantAdminUI/UIKitchenTab.cs>) |
| 수정 | [Assets/Scripts/UI/RestaurantAdminUI/UIRestaurantAdminSlot.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/RestaurantAdminUI/UIRestaurantAdminSlot.cs>) |
| 수정 | [Assets/Scripts/UI/StaffUI/UIStaffPreview.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/UI/StaffUI/UIStaffPreview.cs>) |
| 수정 | [Assets/Scripts/Utility/Utility.cs](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Scripts/Utility/Utility.cs>) |
| 수정 | [Docs/Localization/L10N_EN_02_Coverage.csv](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Docs/Localization/L10N_EN_02_Coverage.csv>) |
| 수정 | [Docs/Localization/L10N_EN_02_Result.md](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Docs/Localization/L10N_EN_02_Result.md>) |
| 신규 | [Docs/Localization/L10N_EN_03_Result.md](<C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Docs/Localization/L10N_EN_03_Result.md>) |

제외·보류1개: C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant/Assets/Package/GooglePlayGamesPlugin-2.1.0.unitypackage.meta — 작업 시작 전부터 없었던 GooglePlayGamesPlugin unitypackage의 기존 고아 .meta 삭제. 현지화와 무관하며 이 작업에서 복원/삭제/스테이징하지 않았다. Logs/Localization/L10N_EN_03의 캡처/JSON과 Temp 요청 파일은 기존 ignore 대상으로 Changes 합계에 들어가지 않는다. 신규 문서는 Assets 밖에 있어 새 .meta가 필요 없고 기존 자산 .meta 변경0이다.

Commit Summary:

영어 요정 팝업과 상점 문구·작은 이름 표시 보정

Commit Description:

- 실제 3층/공유 결과 템플릿에 영어 줄바꿈·여백을 적용하고 기존 동일ID 짧은 이름22개를 재사용
- VIP/1F/3F, Shelf, 주방 정본8개와 챌린지7개, Clear 명칭을 문맥에 맞게 정리
- 실제 층 목적지와 작은 층 배지 영어 표시를 보정하고 해금·클릭·한국어 복원을 유지
- 작은 상품 이름 한 곳에 기존 Oswald 영어 참조와20크기를 적용하여677종을 원래 영역에 표시
- 실제 Clone/Init/ShowItem·ShowStaff, 생성 탭·상태 갱신과 도감 회귀를 분리 검증하고 Coverage/결과 기록
- 정상 게임 Play·실기기 검수는 미실시이며 기존 무관한 패키지 .meta 삭제는 제외

확인 기준: 2026-12-30 17:33:36 KST. 마지막 Editor 컴파일:17:33:17 KST. 실제 검증 시작시각은각JSON의utc로확인한다. 마지막검수코드유지보수는기존EN02ShopChecks.Run에도이미검증한inactive font-clone helper를재사용하도록한단일호출교체이며source범위/인코딩/컴파일을확인했다. 이뒤기존전체상점검사는재실행하지않았고이번최종표시근거는08:23:51Z의2172영어관측이다.

