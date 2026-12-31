# UI-ATTR-01 승인 속성 아이콘 적용

원본 프로젝트에서 승인된 7종 PNG를 연결했다. 속성 ID·효과·데이터·저장·경제는 변경하지 않았다.

## 적용 범위

전체 106 Prefab·66 Scene와 관련 코드를 조사했다. 실제 UIFoodType 템플릿 7곳을 모두 적용했다. 공통 카드의 가구·주방·레시피 3개 문맥을 포함하면 표시 문맥은 9개다. Stage1의 비활성 도감 슬롯 인스턴스는 동일 Prefab을 상속한다.

| 위치 | 표시 |
|---|---|
| UIRestaurant FoodType Slot Prefab → 가구·주방·레시피 목록 | 아이콘만 |
| UIManagement/Set Count Group Prefab → 장착 목록 | 아이콘만 |
| UIPictorialBook/UIStatusSlot Prefab → 도감 목록 | 아이콘만 |
| Stage1 → UIFurniturePreview·UIKitchenPreview·UIRecipePreview | 아이콘과 기존 번역 이름 |
| Stage1 → UIStatusPreview | 아이콘과 기존 번역 이름 |

FoodType 없는 일반 가챠·3층 요정은 제외했다. 기존 Luxury 태그 그림을 레벨 장식으로 사용하는 Stage1 Image 404306588·874579429도 유지했다. 설명·세트 효과의 속성 이름과 번역은 유지했다.

## 자산과 공통 동작

- 자산: Assets/Sprites/UI/FoodType/Icons/Panda_AttributeIcons_Approved_20261230.png
- 원본 그대로 1,160,001 bytes / 1774×887 RGBA. SHA-256: 2a865d81f69f935ea44606545dee3a31f755cd1f2332a5bd03d432807cee9b1e.
- Unity 6000.0.16f1 Sprite Editor 데이터 공급자로 정확히 7개, 416×416, 중앙 Pivot을 등록했다. Multiple·Alpha·Clamp·Mip Maps 꺼짐·NPOT None·Max 2048·Bilinear·무압축·FullRect. 메타와 Sprite 식별자는 Unity가 생성했다.
- UIFoodType의 기존 7개 Sprite 필드와 Inspector 표시 옵션을 사용한다. 카드·목록은 PandaEnglish.Clear로 바인딩을 해제하고 TMP 컴포넌트만 숨긴다. 상세 이름은 category.food 번역을 유지한다.
- 유효 속성은 실제 활성화하며, 기존 잠김/물음표 정책을 따른다. None·Length·잘못된 값은 Sprite·이름을 비우고 숨긴다.
- 배지 Image는 preserveAspect=true, raycastTarget=false. 공통 카드의 배지 전체가 기존 버튼 영역에 포함되도록 루트 Image의 Inspector raycastPadding을 조정했다. 별도 버튼·리스너는 추가하지 않았다.
- 상세의 기존 Image/CanvasRenderer를 Attribute Icon 자식으로 옮겼다. 위치·크기는 Prefab/Scene Inspector에서 편집한다.

## 검수

완료한 정적/가져오기 검사: 승인 원본 해시·7개 투명 외곽·정확한 rect/pivot/해상도, 7템플릿 참조 56/56, YAML ID·계층·연결, 상품명·가격·영어 글꼴 설정 보존. Furniture 348 + Kitchen 286 + Recipe 43 = 677개 실제 데이터의 타입 누락/미지원 값은 0이다. 도감의 기존 UpgradeType 14개 매핑을 유지했다.

최종 독립 EditMode 검수: commandSucceeded=true, allPassed=true, failures=0, errorLogs=0. 1920×1080 / 1280×720 / 1024×768에서 아래를 통과했다.

| 검사 | 통과 수 |
|---|---:|
| 모델·카드/상세/관리 매핑 | 5,964 |
| 도감 UpgradeType 32개 × 목록/상세 × 3해상도 | 192 |
| 표시·비율·마스크·이웃/속성 이름·상품 그림 교차 | 7,143 |
| 7소유자 × 7타입 × 5언어 × 3해상도 | 735 |
| A→B→A·같은 타입·None/Length/잘못된 값·재열기·잠금 전환 | 207 |
| 구매 가능/재화 부족/다이아 부족/장착/보유 상태 | 45 |
| 배지 중심/네 모서리의 실제 Prefab GraphicRaycaster→Button→현재 모델 표시 콜백 | 315 |
| 실제 ScrollRect 전달·이동 | 9 |
| 기존 영어 카드명·글꼴·줄바꿈 | 2,031 |

최종 캡처 19장을 시각 검토했다. 하단 카드 일부가 ScrollRect 경계에 걸리는 정상 스크롤은 유지되며 배지 자체는 잘리지 않는다. 상세는 36 아이콘+4 간격+113 이름 영역을 유지했고, 레시피의 기존 레벨 표지를 피해 배치했다. 도감 상세는 그림 왼쪽 여백에 배치했다. 도감의 속성 없는 기본 분기도 공통 None 정리로 연결했다.

검수는 실제 저장 Prefab 복제·실제 카드 Init와 표시/재사용 상태 메서드·실제 도감 매핑·Stage1 직렬화 UI로 수행했다. 카드 콜백은 현재 모델의 상세 표시까지 연결하며 계정 의존 전체 화면 이동은 실행하지 않았다. 도감 전체 SetData/Preview.Init도 계정/GameManager 접근 때문에 실행하지 않았다. 도감 목록 캡처의 왼쪽 패널은 미초기화 기본 표시이며, 실제 상세 표시는 별도 status-detail 캡처로 검수했다. 관리 캡처의 수입 등 비대상 영역은 초기화하지 않았다. 정상 게임 Play·물리 터치·Android 실기기·로그인·운영 저장·광고·결제는 미실시다. 5언어 검사는 같은 아이콘 유지와 기존 이름 함수/숨김 보존을 뜻하며, 새 일본어·중국어 번역을 추가한 작업은 아니다.

검수 후 사용자 Scene 편집 상태·기존 글꼴 5종 파일/메모리·EventSystem·메모리 언어 설정 보존을 확인했다. 종료 후에도 기존 글꼴 파일은 작업 시작 bytes와 같고 기존 삭제 메타도 그대로다.

대표 캡처(이 문서 기준 로컬 상대경로): [카드·가구 상세](../../Logs/UIAttributes/UI_ATTR_01/attributes-furniture-1024x768.png), [레시피 상세·레벨 표지](../../Logs/UIAttributes/UI_ATTR_01/attributes-recipe-1920x1080.png), [도감 상세](../../Logs/UIAttributes/UI_ATTR_01/attributes-status-detail-1024x768.png), [도감 목록](../../Logs/UIAttributes/UI_ATTR_01/attributes-status-list-1024x768.png), [도감 목록 하단](../../Logs/UIAttributes/UI_ATTR_01/attributes-status-list-bottom-1024x768.png).

원본에서 확인할 위치는 위 적용 범위의 3 Prefab과 Stage1의 4 Preview 컴포넌트다. UIFoodType Inspector의 7 Sprite·Display Mode와 해당 RectTransform을 확인할 수 있다. 정상 게임 메뉴/버튼 진입 순서는 이번 검사에서 확인하지 않았다.

검수 근거는 Logs/UIAttributes/UI_ATTR_01/에 모았다. Logs·캡처·Library·Temp는 Git에서 무시되므로 커밋 파일에 포함하지 않는다.

## 기존 변경 보존

시작 시 전체 Changes는 6개였다. 기존 글꼴 5개(Oswald·Dovemayo·영덕대게체·상점 타이틀·손님 소개)는 시작 bytes와 동일하게 보존했다. GooglePlayGamesPlugin-2.1.0.unitypackage.meta의 기존 삭제도 유지했다. 이 6개는 이번 아이콘 커밋에서 제외한다. Git 명령·스테이징·커밋·브랜치·롤백·Scene 강제 저장은 수행하지 않았다. 종료 직전 전체 Changes와 포함/제외 경로는 최종 채팅에서 보고한다.

## UI-ATTR-02 — 크기·위치 보정 (2026-12-31)

이 절이 위 UI-ATTR-01 당시의 작은 아이콘 배치 기록을 갱신한다. 사용자 첨부 정상 게임 화면의 빨간 네모와 1→2 화살표를 직접 확인하고 원본 프로젝트에서 보정했다. 시작 HEAD는 32d56641d317a8756f2e1da2ef3b03980991d367이었다.

### 최종 배치와 수정 범위

- Stage1의 UIFurniturePreview·UIKitchenPreview·UIRecipePreview: 기존 위쪽 작은 아이콘을 메인 썸네일 우상단 안쪽으로 옮겼다. 같은 Image 참조를 유지해 중복 생성하지 않는다. 아이콘은 기존 UIFoodType 자식으로 남아 화면 닫기·None·잠금/미공개 숨김 정책을 함께 따른다.
- Cozy 등 이름은 썸네일 위에 남기고 실제 Select Slot Background 프레임의 가로 중심에 맞췄다. 레시피의 기존 오른쪽 오프셋도 제거했다. 상품명과 Table 2 제목 위치는 유지했다.
- 공통 UIRestaurant FoodType Slot Prefab: 모든 가구·주방·레시피 카드의 우상단 안쪽 배치를 사용한다. 배지 Rect는 64×64, 우상단 anchor/pivot (1,1), offset (0,0)이다. 배지가 버튼 안으로 들어와 기존 외부 확장 raycastPadding도 0으로 맞췄다. 장식 Image의 raycastTarget=false와 부모 Button 콜백을 유지한다.
- 상세 배지 Rect는 82×82, 썸네일 프레임 우상단에서 Rect 기준 6 안쪽이다. 부모 Main의 실제 0.9 배율, CanvasScaler와 416×416 Sprite 투명 여백을 반영했다. 승인 PNG·Sprite 메타·preserveAspect는 그대로다.
- 상품 그림의 크기·위치는 Inspector에서 편집하는 RectTransform만 조정한다. 카드 상품 영역은 96×99, 상세는 폭 144와 기존 높이 149.30145(가구·주방)/140.1858(레시피)를 사용한다. 상품명·가격·알림·레시피 레벨 표지·외곽/테마 프레임을 유지한다. 상품 pivot은 (0,0.5)로 두고 세로 중심은 원래 값(카드 18, 가구·주방 16.332176, 레시피 20.891)을 유지해 가로로 긴 상품도 아래로 처지지 않게 했다.
- 677개 모델/449종 고유 PNG의 알파를 조사해 큰 배지와 상품 실색이 겹치지 않는 폭을 정했다. 세로로 긴 상품의 기존 높이를 보존하며, 가로로 긴 상품은 등비로 줄어든다. 모델 가중 선형 크기 감소는 카드 평균 16.39%·최대 24.93%, 가구/주방 상세 평균 16.07%·최대 23.49%, 레시피 상세 평균 8.76%·최대 23.49%다. 전체 화면의 동일 상품 전후로 식별성을 확인한다.

런타임 크기/위치 덮어쓰기, LayoutGroup·ContentSizeFitter·Animator 제어가 대상 계층에 없음을 확인했다. 이를 우회하는 런타임 배치 코드는 추가하지 않았다. 변경은 Prefab 3개 직렬화 블록(배지·상품 Rect, 버튼 raycastPadding), Stage1 12개 RectTransform 블록뿐이다. 기존 파일 ID·직렬화 연결·상품명/가격/설명·Set Bonus·경제/게임 데이터는 유지한다. 관리·도감 배지는 이전 배치로 유지하며, 속성 없는 요정/일반 가챠에는 새 배지를 붙이지 않는다.

### 실제 보이는 배지 크기

실색은 원본 PNG alpha≥128의 외곽을 실제 Image preserveAspect·Pivot·부모 Transform·렌더 카메라에 투영한 값이다. alpha≥26도 별도 측정하고 상품과의 교차를 화면 픽셀 중심에서 검사했다. 아래는 동일 TABLE14_02(Plush Doll Table 2 / Cozy)의 전체 화면 측정이다. 투명 Rect 크기를 실제 배지 크기로 보고하지 않는다.

| 1920×1080 기준 | 수정 전 실색 | 수정 후 실색 | 0.61배 표시 환산 전 → 후 |
|---|---:|---:|---:|
| 상세 | 29.05×28.74px | 66.17×65.46px | 17.72×17.53 → 40.36×39.93px |
| 목록 | 24.21×23.95px | 51.65×51.09px | 14.77×14.61 → 31.50×31.17px |

1280×720에서는 상세 44.11×43.64px / 목록 34.43×34.06px, 1024×768에서는 상세 37.38×36.98px / 목록 29.18×28.86px이다. 해상도별 CanvasScaler 비율에 따라 작아지며 썸네일/카드 안 배치와 프레임 대비 비율을 유지한다. 상세 속성명 프레임 중심 오차는 세 해상도 모두 0px다.

### 전체 화면 전후 캡처

실제 저장된 Prefab·Stage1 상세 하위 계층을 읽어 실제 카드 Init와 표시 메서드로 초기화한 독립 UI 전체 렌더다. 정상 게임 Play 캡처가 아니며, 배경·재화 HUD 같은 비대상 게임 요소는 실행하지 않았다. 확대 크롭은 판정에 사용하지 않았다. 동일 Table 2 선택과 3×3 목록을 사용한다.

| 전체 렌더 | 수정 전 | 수정 후 |
|---|---|---|
| 첨부와 비교할 약 0.61배 (1171×659) | [Before](../../Logs/UIAttributes/UI_ATTR_02/before/attributes-furniture-table2-reference-1171x659.png) | [After](../../Logs/UIAttributes/UI_ATTR_02/after/attributes-furniture-table2-reference-1171x659.png) |
| 1920×1080 | [Before](../../Logs/UIAttributes/UI_ATTR_02/before/attributes-furniture-table2-reference-1920x1080.png) | [After](../../Logs/UIAttributes/UI_ATTR_02/after/attributes-furniture-table2-reference-1920x1080.png) |
| 1280×720 | [Before](../../Logs/UIAttributes/UI_ATTR_02/before/attributes-furniture-table2-reference-1280x720.png) | [After](../../Logs/UIAttributes/UI_ATTR_02/after/attributes-furniture-table2-reference-1280x720.png) |
| 1024×768 | [Before](../../Logs/UIAttributes/UI_ATTR_02/before/attributes-furniture-table2-reference-1024x768.png) | [After](../../Logs/UIAttributes/UI_ATTR_02/after/attributes-furniture-table2-reference-1024x768.png) |

주방·레시피·7종 대표·관리/도감 회귀 캡처를 포함해 각 단계 23장이다. 최종 관측 JSON과 실행/보호 결과는 Logs/UIAttributes/UI_ATTR_02/after/attribute-checks.json 및 attribute-check-result.json에 있다.

### 최종 검수와 제한

기존 UIAttributeChecks에 이번 크기·프레임 내부 배치·실제 상품 실색 교차·중복/잔류·썸네일 기준 이름 중앙 정렬을 추가했다. Before는 원래 상태를 기록하고 After는 실색 상세 66px/목록 52px(각 축 ±3px, CanvasScaler 환산)을 실제 완료 조건으로 요구한다. 단순 ‘넘침 0’만으로 통과하지 않는다. 상세의 정확한 자기 프레임 배경 Image만 의도한 아래 배경으로 처리하며, 이 경우에도 프레임 내부·상품 알파 26/128 교차 0을 모두 요구한다. 이웃 상품·가격·레벨·알림·글자 예외를 늘리지 않았다.

최종 centered 실행 결과: commandSucceeded=true, allPassed=true, failures=0, errorLogs=0. 1920×1080·1280×720·1024×768에서 새 크기 대상 유효 관측 4,647건 모두 크기 목표·프레임 내부·상세 이름 중앙 정렬·단일 아이콘·상품 알파 교차 0을 통과했다. 상품명은 실제 연결된 TMP 글자 외곽과 상품 alpha≥26 bbox의 양의 면적 교차를 검사해 0건이었다. 7종 배지를 같은 크기/배치 원칙으로 확인했다.

| 검사 | 통과 수 |
|---|---:|
| 실제 모델 677개 매핑 | 5,964 |
| 도감 기존 UpgradeType 매핑 회귀 | 192 |
| 실제 배지 크기·위치·실색/글자·표시 관측 | 7,173 |
| 7소유자 × 7타입 × 5언어 × 3해상도 | 735 |
| A→B→A·같은 타입·None/Length/잘못된 값·잠금 전환·닫기/재열기 | 207 |
| 구매 가능/재화 부족/다이아 부족/장착/보유 표시 | 45 |
| 실제 부모 Button으로 배지 중심/모서리 입력 전달 및 현재 모델 표시 콜백 | 315 |
| 실제 ScrollRect 전달·이동 | 9 |
| 기존 카드명·폰트·줄바꿈 회귀 | 2,031 |

정상 게임 Play·계정에 의존하는 전체 상점/상세 내비게이션·실제 터치·Android 실기기는 미실시다. 테스트는 원본 프로젝트의 저장 Prefab을 메모리에서 생성하고 실제 카드 Init·SetFoodType·상태 표시·재사용 메서드를 사용했다. Stage1은 실제 직렬화 연결로 상세 계층을 메모리에서 구성했으며 Scene을 게임처럼 로드하지 않았다. 부모 Button은 실제 리스너로 호출하고, 계정 접근을 피하는 현재 모델 표시 콜백까지 검사했다. 도감은 기존 UpdateFoodType 매핑만 검사하며 전체 SetData/Init는 실행하지 않았다. 5언어는 아이콘·이름 연결과 표시/숨김·배치 유지 검사이며 새 번역 추가를 뜻하지 않는다. 로그인·운영 저장·광고·결제·실계정 데이터 변경이나 기존 실행 제한 우회는 하지 않았다.

보호 확인: 사용자 Scene 상태·선택·EventSystem·메모리 언어 설정·기존 5종 글꼴 파일과 메모리 모두 보존했다. 승인 PNG와 .meta도 작업 시작 bytes와 같다. 기존 글꼴 5개 수정 및 GooglePlayGamesPlugin-2.1.0.unitypackage.meta 삭제는 이번 작업에서 변경하지 않았다. Git 명령·스테이징·커밋·푸시·브랜치·롤백·Discard·사용자 Scene 강제 저장/폐기는 수행하지 않았다. 프로젝트 사본·백업 Scene/Prefab·ZIP·worktree는 만들지 않았다.

검수 캡처·JSON·로그·계산 근거는 무시되는 Logs/UIAttributes/UI_ATTR_02/ 안에 있으며 Library·Temp와 함께 실제 Changes에서 구분한다. 이번 결과 문서는 이 파일만 갱신했다.

## UI-ATTR-02 추가 보정 — 15% 축소·갈색 외곽선·상품 원위치 (2026-12-31)

사용자 재지시에 따라 이 절의 값을 위 UI-ATTR-02 기록보다 우선 적용한다. 위에서 상품 그림을 좌측으로 옮기고 줄였던 처리를 취소하고, 목록·가구/주방/레시피 상세 상품 Image 4곳을 이전 원래 RectTransform 블록과 정확히 동일하게 복원했다. 원래 anchor·pivot·position·sizeDelta·scale·rotation 및 preserveAspect를 검사 필수 조건으로 추가했다. 상품명·가격·알림·테마 프레임은 유지한다. 배지가 일부 상품을 덮는 것은 사용자가 허용했으므로 상품과 배지의 실색 교차는 기록만 남기며, 이를 피하려고 상품을 다시 이동하거나 줄이지 않는다.

배지는 직전 최종 전체 화면의 실색 외곽보다 약 15% 줄였다. 갈색 테두리가 추가되는 폭까지 포함해 조정한 값이며 단순 Rect 0.85배가 아니다. 공통 카드 Image Rect는 50.1×50.1, 상세는 64.2×64.2다. 우상단 안쪽 배치와 썸네일 위 속성명 중앙 정렬은 유지한다. 상세 Rect는 썸네일 우측/상단 inset 6을 유지한다.

승인 PNG와 Sprite 메타는 변경하지 않았다. 전용 UI Material/Shader에서 기존 카드 프레임과 같은 갈색 #4F2D0B를 알파 외곽에 두껍게 더한다. 원본 픽셀의 색은 유지하며 16 source texel·8방향 알파 확장을 사용한다. Sprite별 416 영역 내부에서만 샘플링하고 기존 투명 여백 안에 표시한다. 이 Material은 공통 카드와 세 상세 배지 Image에만 연결했으며, 상품 Image·관리·도감 등에는 적용하지 않았다. 크기/위치는 RectTransform, 외곽선 색/폭은 Material Inspector에서 편집한다. 별도 런타임 위치 보정 코드는 추가하지 않았다.

| 1920×1080, Cozy 실색 외곽 | 직전 완료본 | 이번 보정 후(갈색 외곽 포함) | 크기 비율 |
|---|---:|---:|---:|
| 상세 | 66.17×65.46px | 56.25×55.70px | 약 85.0% |
| 목록 | 51.65×51.09px | 43.90×43.46px | 약 85.0% |

0.61배 전체 화면에서는 상세 약34.31×33.97px, 목록 약26.78×26.51px에 대응한다. checker는 원본 알파만의 bbox와 Material 외곽을 포함한 bbox를 구분해 보고한다.

최종 commandSucceeded=true / allPassed=true / failures=0 / errorLogs=0. 총 7,173건 관측, 새 대상 유효4,647건에서 상품 원위치 조건·새 크기·올바른 외곽선 설정·상품명 표시/교차·단일 아이콘 모두 통과했다. 상품 실색 교차가 있는 관측 1835건은 최신 사용자 허용 조건대로 기록한다. 5언어735·재사용207·상태표시45·부모 버튼 전달315·스크롤9·기존 이름2,031 검사를 유지했다. 1920×1080 / 1280×720 / 1024×768에서 실제 생성/초기화했고 전체 화면을 확인했다. 사용자 Scene·기존 5종 글꼴 파일/메모리·EventSystem·메모리 언어 설정 보존도 통과했다. 정상 게임 Play·계정 의존 전체 상점 내비게이션·실제 터치·Android·운영 저장·광고·결제는 이번에도 실행하지 않았다.

전체 화면 수정 후: [첨부 비교 배율](../../Logs/UIAttributes/UI_ATTR_02/refine/after/attributes-furniture-table2-reference-1171x659.png), [1920×1080](../../Logs/UIAttributes/UI_ATTR_02/refine/after/attributes-furniture-table2-reference-1920x1080.png), [1280×720](../../Logs/UIAttributes/UI_ATTR_02/refine/after/attributes-furniture-table2-reference-1280x720.png), [1024×768](../../Logs/UIAttributes/UI_ATTR_02/refine/after/attributes-furniture-table2-reference-1024x768.png). 직전 완료본의 전체 화면은 [refine/before](../../Logs/UIAttributes/UI_ATTR_02/refine/before/attributes-furniture-table2-reference-1171x659.png)에 보존했다. 이들은 실제 저장 자산과 표시 로직을 사용한 독립 UI 전체 렌더이며 정상 게임 Play 캡처나 보정한 목업이 아니다. 결과 JSON/로그는 같은 refine/ 폴더에 있다.

## UI-ATTR-02 목록만 추가 6% 축소 (2026-12-31)

사용자가 왼쪽 메인 속성 태그 크기를 승인하고 오른쪽 목록 태그만 5~7% 줄이라고 지시해, 중간값인 6%를 적용했다. 공통 UIRestaurant FoodType Slot Prefab의 Attribute Icon RectTransform 한 곳에서 sizeDelta만 50.1×50.1 → 47.094×47.094로 바꿨다. 우상단 anchor/pivot/offset은 그대로다. 공통 템플릿을 사용하는 가구·주방·레시피 전체 행/열과 재사용 카드에 적용된다.

Stage1 파일 전체는 이번 추가 보정 시작 bytes와 동일하며, 왼쪽 상세 64.2 크기·위치·중앙 정렬과 상품 그림 원래 배치를 유지했다. 전용 갈색 외곽선 Shader/Material과 각 .meta도 시작 bytes와 같다. 다른 상품·글자·가격·알림·프레임은 변경하지 않았다. checker는 목록 실색 목표를41.55px로 맞추고, 실제 Rect가 상세64.2/목록47.094인지 양축을 확인하도록 최소 수정했다.

최종 commandSucceeded=true / allPassed=true / failures=0 / errorLogs=0. 1920×1080 기준 같은 Cozy 목록 배지의 외곽(alpha128 포함)은 43.90×43.46 → 41.26×40.86px로 양축 모두 약 6% 감소했다. 왼쪽 상세는 56.25×55.70px로 이전과 완전히 동일하다. 1920×1080·1280×720·1024×768의 7,173건 관측, 부모 버튼 입력 315회·스크롤 9회·언어 735건·재사용 207건 등 기존 검사를 통과했다. 사용자 Scene·글꼴 파일/메모리·EventSystem·메모리 언어 설정 보존값도 모두 true다. 정상 게임 Play·계정에 의존하는 전체 상점 내비게이션·실제 터치·Android 검수는 미실시이며 기존 실행 제한을 유지했다.

전체 화면 수정 후: [첨부 비교 배율](../../Logs/UIAttributes/UI_ATTR_02/refine-list/after/attributes-furniture-table2-reference-1171x659.png), [1920×1080](../../Logs/UIAttributes/UI_ATTR_02/refine-list/after/attributes-furniture-table2-reference-1920x1080.png), [1280×720](../../Logs/UIAttributes/UI_ATTR_02/refine-list/after/attributes-furniture-table2-reference-1280x720.png), [1024×768](../../Logs/UIAttributes/UI_ATTR_02/refine-list/after/attributes-furniture-table2-reference-1024x768.png). 직전 목록 크기와의 비교 기준은 위 refine/after 캡처다. 실제 저장 자산과 표시 로직을 사용한 독립 UI 전체 렌더다. 결과 JSON/로그는 refine-list/ 폴더에 기록했다.

## UI-ATTR-02 목록 태그를 느낌표 기준으로 조정 (2026-12-31)

사용자가 목록 속성 태그를 카드 왼쪽 빨간 느낌표 배지 크기로 맞추도록 지시했다. 공통 카드의 느낌표 Image는 40×40 Rect, 원본837×837 PNG이며 실제 카드 초기화 후 렌더의 실색 외곽은 1920×1080에서 35.15×35.36px로 측정됐다. 실행 중 커지는 알림 효과의 최대값이 아닌 기본 크기를 기준으로 삼았다.

목록 속성 태그 Rect만 47.094×47.094 → 40.4×40.4로 조정했다. 기존 갈색 외곽을 포함한7종의 실색 최대 한 변이 느낌표와 비슷해지는 값이다. 우상단 안쪽 배치·갈색 Material/Shader·상품 원래 위치/크기를 유지했다. Stage1 파일 전체와 Shader/Material/.meta는 이번 보정 시작 bytes와 동일하다. 왼쪽 상세64.2 크기는 유지한다.

기존 검사에 실제 카드의 _alarmImage Sprite 실색 폭/높이 관측을 추가했다. 목록 태그의 최대 한 변과 느낌표의 최대 한 변 차이가 CanvasScaler 환산 기준1px 이내인지 검사한다. 알림 비표시 상태에서도 기본 Sprite 크기를 측정하므로 카드 공개 상태에 따라 기준이 바뀌지 않는다. 상품명·가격·알림 기능·입력·재사용·숨김 검사는 유지한다.

최종 commandSucceeded=true / allPassed=true / failures=0 / errorLogs=0. 같은 Table2 Cozy 카드에서 태그의 갈색 외곽 포함 alpha128 크기는 35.40×35.05px, 실제 느낌표는 35.15×35.36px다. 최대 한 변의 차이는 약0.04px다. 유효 목록 관측2,244건 모두 느낌표와의 크기 비교를 통과했다. 왼쪽 상세는 56.25×55.70px로 이전과 동일하다. 총7,173건 관측, 부모 버튼 입력315회·스크롤9회·5언어735건·재사용207건 등 기존 검사를 1920×1080 / 1280×720 / 1024×768에서 유지했다. 사용자 Scene·글꼴 파일/메모리·EventSystem·메모리 언어 설정 보존값은 모두 true다. 정상 게임 Play·계정에 의존하는 전체 상점 내비게이션·실제 터치·Android 검수는 미실시이며 기존 실행 제한을 유지했다.

수정 후 전체 화면: [첨부 비교 배율](../../Logs/UIAttributes/UI_ATTR_02/alarm-size/after/attributes-furniture-table2-reference-1171x659.png), [1920×1080](../../Logs/UIAttributes/UI_ATTR_02/alarm-size/after/attributes-furniture-table2-reference-1920x1080.png), [1280×720](../../Logs/UIAttributes/UI_ATTR_02/alarm-size/after/attributes-furniture-table2-reference-1280x720.png), [1024×768](../../Logs/UIAttributes/UI_ATTR_02/alarm-size/after/attributes-furniture-table2-reference-1024x768.png). 실제 저장 자산과 표시 로직을 사용한 독립 UI 전체 렌더다. 결과 JSON/로그는 alarm-size/ 폴더에 기록했다.

## UI-ATTR-02 목록 테두리를 느낌표 두께로 보정 (2026-12-31)

사용자가 오른쪽 속성 네모의 짙은 갈색 선을 왼쪽 빨간 느낌표의 테두리 정도로 두껍게 하도록 지시했다. 목록 태그의 확정 크기40.4·우상단 위치·상품 그림·왼쪽 메인64.2는 유지했다. Prefab은 배지 Image의 Material 참조 한 블록만 바꿨으며 RectTransform은 변경하지 않았다. Stage1 파일과 기존 메인 Material/.meta는 이번 보정 시작 bytes와 같다.

목록 전용 PandaAttributeListBadgeOutline Material을 추가하고 공유 Shader에 내부 선 폭 속성을 추가했다. 기존 외곽16 source texel은 유지하며, 목록만 안쪽28 source texel 영역을 같은 갈색#4F2D0B로 채운다. 원본 알파와 바깥 표시 크기는 그대로다. 메인은 내부 선 폭 기본값0으로 기존 RGB 계산 경로를 유지한다. 승인 PNG와 Sprite 메타는 변경하지 않았다. 테두리 색/내부 두께는 Material Inspector에서 편집한다.

느낌표 원본837px의 중앙선 테두리는89~90px로 측정돼 40UI·부모0.9 기준 약3.83~3.87px다. 목록 태그는 외곽16+내부28=44 source px, 416px Sprite·40.4UI·부모0.9 기준 약3.85px로 맞췄다. 이전 태그의 검은 기본 선11~13px와 외곽16px 합계 약2.36~2.53px보다 두껍다.

실제 원본 프로젝트의 저장된 공통 카드 Prefab과 Stage1 상세 하위 트리를 생성해 production Init/SetFoodType/상태 매핑으로 검수했다. Unity 실행 commandSucceeded/allPassed=true, 실패0·오류 로그0·Shader 오류0이다. 1920×1080·1280×720·1024×768, 677개 모델·7종 Sprite에서 7,173건의 크기/위치 검사를 통과했다. 목록 유효 배지2,244건은 inner28, 상세2,403건은 inner0이다. 직전 alarm-size 검사에 있던 56개 관측 필드 ×7,173건은 전부 같다.

클릭 콜백315·raycast315·스크롤9·언어735·재사용207·잠금/미공개45·기존 이름2031 검사를 통과했다. 가구·주방·레시피의 공통 카드에 목록 전용 Material이 적용되고, 메인·관리·도감 회귀 검사는 기존 기준을 유지한다. Scene·보호 글꼴 파일/메모리·EventSystem·환경설정 보존 검사도 통과했다. 상품 그림과 배지 일부 겹침은 사용자가 허용한 상태로 기록하며, 원래 상품 Rect와 상품명 분리는 유지했다.

최종 Table 2의 색 있는 배지 외곽(alpha128)은 1920 기준 목록35.3986×35.0489px, 상세56.2522×55.6966px로 직전과 같다. 느낌표 외곽은35.1501×35.3607px다. PNG 중앙선 실측에서 느낌표 갈색은4px, 목록 갈색은3~4px(안티앨리어싱 경계 포함)다. 1171×659에서는 느낌표2~3px·목록2px다. 1920 왼쪽 x<980의1,058,400픽셀과 1171 왼쪽 x<597의393,423픽셀 모두 직전 캡처와 RGBA 차이0이다. 왼쪽 메인과 상품 그림 위치는 픽셀까지 동일하다.

수정 전 전체 화면: [1171×659](../../Logs/UIAttributes/UI_ATTR_02/alarm-size/after/attributes-furniture-table2-reference-1171x659.png), [1920×1080](../../Logs/UIAttributes/UI_ATTR_02/alarm-size/after/attributes-furniture-table2-reference-1920x1080.png).
수정 후 전체 화면: [1171×659](../../Logs/UIAttributes/UI_ATTR_02/border-match/after/attributes-furniture-table2-reference-1171x659.png), [1920×1080](../../Logs/UIAttributes/UI_ATTR_02/border-match/after/attributes-furniture-table2-reference-1920x1080.png), [1280×720](../../Logs/UIAttributes/UI_ATTR_02/border-match/after/attributes-furniture-table2-reference-1280x720.png), [1024×768](../../Logs/UIAttributes/UI_ATTR_02/border-match/after/attributes-furniture-table2-reference-1024x768.png).
검수 원본: `Logs/UIAttributes/UI_ATTR_02/border-match/after/attribute-check-result.json`, `attribute-checks.json`, `border-match/border-metrics.json`, `border-match/unity-border-match.log`.

미실시: 정상 게임 Play 전체 진입, 계정 의존 상점 전체 초기화, 실제 터치/Android. 실계정·운영 저장·광고·결제는 실행하지 않았다. 별도 Scene/Prefab 사본·Git 명령·스테이징·커밋·사용자 Scene 강제 저장/폐기를 하지 않았다.

커밋 요약: 속성 배지 크기·위치 보정 및 목록 갈색 테두리 강화
커밋 설명: 상세 속성 배지를 썸네일 안으로 배치하고 속성명을 중앙 정렬한다. 목록 배지를 느낌표 크기로 맞추고 원래 상품 그림 위치를 유지한다. 목록 전용 Material로 갈색 테두리를 느낌표 수준으로 두껍게 하며, 7종 속성과 재사용·언어·입력 회귀 검수 및 실제 화면 기록을 갱신한다.
