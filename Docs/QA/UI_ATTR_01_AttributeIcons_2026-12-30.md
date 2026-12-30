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
