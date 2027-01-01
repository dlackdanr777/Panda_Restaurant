# L10N-01A — 다섯 언어 선택·글꼴·대표 문구 연결 결과

## 1. 최종 판정과 기준

**구현 및 가능한 검증 완료 / 실제 게임 검수 대기.**

기존 설정의 언어 버튼에 명시적인 다섯 언어 선택 Prefab을 연결했습니다. 실제 출석 슬롯의 일차·개근상 표시를 같은 번역/글꼴 경로에 연결했습니다. Unity 컴파일, 직접 실행하는 EditMode 검사, 독립 UI 렌더링과 시각 확인까지 수행했습니다. 정상 게임 Scene Play, 실제 앱 재실행, Android, 실계정·서버·광고·결제·보상 지급은 실행하지 않았습니다.

- 작업 원본: `C:/Users/MOONAIN/Downloads/CookingProject01/Panda_Restaurant`
- Unity: `6000.0.16f1`, 기존 버전 유지.
- `.git/HEAD`와 해당 loose ref를 파일로 읽어 확인한 브랜치: `26/12/28_QA.03`.
- 확인한 로컬 HEAD: `93dfb4f0157bea98b681a6ce6cd69ad8f7f4deae`.
- 인수인계의 이전 원격 확인값 `c82e5781beef99d725a2487f8a25136320e5f8f2`와 다릅니다. 현재 원격 상태·전체 사용자 변경 목록은 미확인입니다. Git 명령은 실행하지 않았습니다.
- L10N-00 원문 보고서·CSV를 먼저 읽고 선정 행과 실제 직렬화 참조를 대조했습니다. 두 기준 파일은 SHA-256으로 작업 전후 동일함을 확인했습니다.
- 전체 2,035개 번역 단위, 2,343개 공급 위치, 동적 57개 등의 조사 수치는 이번 구현 완료량이 아닙니다. 이미지의 남은 조사 범위도 그대로입니다.

최종 `verify-result.json` 실행 시각: `2026-12-29T16:18:32.1759370Z` (2026-12-30 01:18 KST). 핵심 검사 10개와 호스트 보존 검사 1개, UI 검사 21개가 통과했습니다. 명령 중 Unity Error/Assert/Exception은 0개였습니다.

## 2. 사용자에게 보이는 변화

기존 설정의 `언어` 항목 오른쪽 현재 언어 버튼을 누르면 `한국어 / English / 日本語 / 简体中文 / 繁體中文` 목록이 열립니다. 현재 항목에는 녹색 표시가 붙습니다. 원하는 이름을 누르면 즉시 적용되고 목록이 닫힙니다. 닫기 버튼과 어두운 바깥 영역으로도 닫을 수 있습니다. 다시 열면 현재 언어가 표시됩니다.

설정 제목·언어 항목·현재 언어·선택 목록 제목·닫기와 출석 카드 일차·개근상 문구가 대상입니다. 예를 들어 15일은 `Day 15`, `15日目`, `第15天`으로 표시됩니다. 출석 날짜와 보상 수치·종류·조건은 변경하지 않습니다.

선택 목록은 정상 Prefab이며 크기·색·간격·TMP 최소/최대 글자 크기·개별 언어 글꼴을 Inspector에서 편집할 수 있습니다. 한국어·영어는 기존 Dove를 유지하고 일본어·중국어 이름은 각 지역 글꼴을 사용합니다.

## 3. 실제 변경 파일과 보존 범위

경로는 프로젝트 루트 기준입니다. 신규 Assets 파일의 `.meta`와 신규 폴더의 `.meta`도 함께 보존해야 합니다.

|구분|파일|목적|
|---|---|---|
|수정|`Assets/Scripts/UI/PandaLocalizedLabel.cs`|기존 직렬화 필드 유지, 다섯 언어·진단 상태·저장·미리보기 격리·명시적 데이터 바인딩·글꼴 복원|
|수정|`Assets/Resources/PandaLocale.json`|선정 7키의 다섯 언어 데이터, 언어별 TMP 리소스 연결|
|수정|`Assets/Scripts/UI/AttendanceUI/UIAttendanceSlot.cs`|SetData/SetDataToSpecial의 표시만 모델 바인딩으로 연결; 기존 CP949·CRLF 유지|
|수정|`Assets/Prefabs/UI/UIAttendance/UIAttendance Slot.prefab`|일차 라벨 컴포넌트·참조, 긴 일차/개근상·숫자의 TMP 표시 설정|
|수정|`Assets/Scenes/Stage1.unity`|기존 언어 버튼의 selector 연결, 기존 순환 cycle 참조 해제|
|신규|`Assets/Scripts/UI/SettingUI/PandaLanguageSelector.cs`|기존 버튼이 편집 가능한 목록 Prefab을 열도록 연결|
|신규|`Assets/Scripts/UI/SettingUI/PandaLanguagePicker.cs`|다섯 원어명·현재 선택·선택·닫기, 소유 콜백 관리|
|신규|`Assets/Resources/UI/Localization/PandaLanguagePicker.prefab`|실제 게임에서 사용하는 선택 목록|
|신규|`Assets/Editor/PandaRestaurant/Localization/PandaLocalizationCoreChecks.cs`|실제 locale/label을 사용하는 직접 EditMode 검사|
|신규|`Assets/Editor/PandaRestaurant/Localization/PandaLocalizationPreviewWindow.cs`|실제 picker·selector·출석 Prefab을 사용하는 독립 미리보기·캡처·검사|
|신규|`Assets/Editor/PandaRestaurant/Localization/PandaLocalizationFontBuilder.cs`|현재 TMP API로 세 언어 자산 제작·검증; 기존 생성 자산은 읽기 검증만 수행|
|신규|`Assets/Editor/PandaRestaurant/Localization/PandaLocalizationPickerBuilder.cs`|정상 Unity UI/Prefab API로 신규 목록 제작; 기존 Prefab 덮어쓰기 없음|
|신규|`Assets/Editor/PandaRestaurant/Localization/PandaLocalizationEditor.cs`|명시적 L10N 메뉴·요청만 처리, 오류 로그와 사용자 Scene 상태 기록|
|신규|`Assets/Fonts/Localization/NotoSansCJK/NotoSansJP-Regular.otf`|일본어 원본 글꼴|
|신규|`Assets/Fonts/Localization/NotoSansCJK/NotoSansSC-Regular.otf`|간체 원본 글꼴|
|신규|`Assets/Fonts/Localization/NotoSansCJK/NotoSansTC-Regular.otf`|대만 번체 원본 글꼴|
|신규|`Assets/Fonts/Localization/NotoSansCJK/LICENSE.txt`, `SOURCE.md`|공식 라이선스·고정 배포 커밋·버전·SHA-256 기록|
|신규|`Assets/Resources/Localization/Fonts/NotoSansJP-Regular SDF.asset`|일본어 TMP 자산·내장 아틀라스·머티리얼|
|신규|`Assets/Resources/Localization/Fonts/NotoSansSC-Regular SDF.asset`|간체 TMP 자산·내장 아틀라스·머티리얼|
|신규|`Assets/Resources/Localization/Fonts/NotoSansTC-Regular SDF.asset`|번체 TMP 자산·내장 아틀라스·머티리얼|
|신규|`Docs/Localization/L10N_01A_Result.md`|이 구현 결과|
|신규 검수 출력|`Logs/Localization/L10N_01A/`|build/verify/preview-cycle JSON, 두 해상도 PNG 12개, 정적 참조·보존 증거 JSON|

Scene은 기존 YAML 문서 2개만 수정하고 selector 문서 1개를 추가했습니다. 출석 Prefab은 기존 문서 5개만 수정하고 라벨 문서 1개를 추가했습니다. 문서 삭제·fileID 중복·전체 재직렬화가 없습니다. 최초 읽기 이후 다른 내용이 바뀌지 않았음을 확인한 뒤 대상 필드만 수정했습니다.

`ProjectSettings.asset`, `EditorBuildSettings.asset`, `Packages/manifest.json`, L10N-00 두 파일은 작업 전후 해시가 동일합니다. 기존 한국어 폰트·전역 TMP 설정은 편집하지 않았습니다. 관계없는 변경을 추가하지 않았으며, Git을 사용하지 않아 기존 사용자 변경 전체를 분류했다는 뜻은 아닙니다. 프로젝트 복사·worktree·Scene/Prefab 백업·강제 Scene 저장/폐기는 수행하지 않았습니다.

## 4. 선정 문구·연결·번역 상태

**고유 키 7개, 키를 사용하는 TMP 위치 6곳**입니다. 출석 일차 위치 1곳이 일반/개근상 두 키를 번갈아 사용합니다. 여기에 원어명 옵션 TMP 5곳을 더하면 직접 관련 TMP 위치는 **11곳**입니다. 기존 다른 화면의 같은 키 사용처는 이 위치 수에 추가 집계하지 않았습니다.

번역 원본 목록은 실제 런타임 데이터 `PandaLocale.json` 한 곳입니다. 전체 번역문을 별도 표에 중복 저장하지 않습니다.

|키|한국어 원문 / CSV 번역단위ID|실제 연결|
|---|---|---|
|`settings.title`|설정 / `U-e6d4bc5f540b`|Stage1 Settings/Main/Title Text, TMP `996784054`|
|`settings.language`|언어 / `U-39996f0bf300`|Stage1 설정 언어 항목, TMP `446078951`, 기존 PandaLocalizedLabel|
|`language.current`|한국어 / `U-2f388d2398d5`|Stage1 TMP `118692178`, label `725000000000000244`|
|`languagePicker.title`|언어 선택 / 신규|신규 picker Prefab Title|
|`close`|닫기 / `U-8553876ee29f`와 의미 동일한 기존 키 재사용|신규 picker Prefab Close/Text|
|`attendance.day`|기존 코드 조각 `일` / `U-c027c5cbde2a` → 완전한 형식 `{0}일`|UIAttendanceSlot.SetData → SetDayPresentation → `_dayLocalizedLabel`, TMP `4764690665418934114`|
|`attendance.perfect`|개근상 / `U-1743593fc7bc`|UIAttendanceSlot.SetDataToSpecial → SetSpecialDayPresentation, 같은 TMP 재사용|

|언어|선정 등록|선정 누락|번역·검수 상태|
|---|---:|---:|---|
|ko|7/7|0|원문 유지, 독립 미리보기 확인|
|en|7/7|0|초안·의미/용어 검토·독립 미리보기 확인|
|ja|7/7|0|초안·의미/용어 검토·독립 미리보기 확인; 원어민 최종 검수 대기|
|zh-Hans|7/7|0|초안·의미/용어 검토·독립 미리보기 확인; 원어민 최종 검수 대기|
|zh-Hant|7/7|0|대만식 設定/選擇/關閉/全勤獎 등으로 별도 작성·의미 검토, 독립 미리보기 확인; 대만 원어민 최종 검수 대기|

선정 범위는 35개 언어별 항목입니다. 기존 영어 85키는 유지하고 필요한 새 키 3개만 더해 영어 전체는 88개입니다. 기존 영어 `language.current`의 `EN (Beta)`는 원어명 `English`로 수정했습니다. 다른 네 언어는 각 7항목으로 현재 catalog 전체 116항목입니다. 한국어 대체 표시는 번역 성공으로 세지 않습니다.

저장 키 `Panda.UI.Locale.v1`은 유지했습니다. `ko/en/ja/zh-Hans/zh-Hant`를 지원하고 문화권은 각각 `ko-KR/en-US/ja-JP/zh-CN/zh-TW`로 명시합니다. 해당 Editor에서 다섯 문화권 조회·형식 처리가 fallback 없이 통과했습니다. 조회 실패를 주입한 검사에서는 정상 번역 틀을 유지하고 InvariantCulture로 숫자만 처리했습니다. 번역 누락·문화권 실패·번역 형식 오류·한국어 형식 오류는 별도 상태입니다.

저장값 없음/미지원 저장값은 한국어, 기존 ko/en 저장값은 같은 의미로 복원됩니다. 같은 언어 선택은 변경 이벤트·저장을 중복 실행하지 않습니다. 모든 저장 검사는 MemoryPreferenceStore와 BeginPreview를 사용해 실제 PlayerPrefs에 쓰지 않았습니다. `PlayerPrefs.DeleteAll`은 사용하지 않습니다.

동적 모델은 식별자(`attendance.day:15` 등), 키, 한국어 원문, 인수를 함께 교체합니다. 번역된 화면 문자열을 원문으로 다시 채집하지 않습니다. 명시적 모델 바인딩 외의 외부 문구 변경 보호는 유지했습니다. 데이터 ID·보상·재화·진행·계정 저장 구조와 표시 외 판별값은 변경하지 않았습니다.

다음 카드에서는 Inspector의 라벨 참조를 지정하고 표시 갱신 메서드에서 `SetContent(dataId, key, korean, args)`를 호출하면 됩니다. 전체 화면 Init/Show나 지급·구매 처리를 다시 실행할 필요가 없습니다.

## 5. 글꼴 결과

기존 대상은 `Dovemayo_gothic SDF.asset` → 개별 fallback 없음 → 전역 fallback 목록 없음입니다. TMP default는 `영덕대게체.asset`이고 그 개별 fallback도 없습니다. 원본 폰트 cmap을 실제로 읽은 결과 두 한국어 폰트 모두 이번 요청 문자 중 일본어 집합에서 13개, 간체·번체 집합에서 각각 17개 매핑이 없었습니다. 파일명만으로 판정하지 않았습니다.

신규 원본은 [Noto 공식 배포 안내](https://github.com/notofonts/noto-cjk/blob/main/Sans/README.md)의 지역별 SubsetOTF Regular 3개만 사용했습니다. 고정 커밋 `f8d157532fbfaeda587e826d4cd5b21a49186f7c`, 폰트 내부 버전 `2.004;hotconv1.0.118;makeotfexe2.5.65603`, SIL OFL 1.1입니다. [공식 라이선스](https://github.com/notofonts/noto-cjk/blob/f8d157532fbfaeda587e826d4cd5b21a49186f7c/Sans/LICENSE)를 파일로 함께 보존했습니다. 출처·원본 해시는 `SOURCE.md`에 있습니다. OS 설치는 하지 않았습니다.

|언어|원본|원본 바이트|생성 TMP 바이트|선정 미리 채운 문자/누락|
|---|---|---:|---:|---|
|ja|NotoSansJP-Regular.otf|4,533,028|2,134,421|59 / 0|
|zh-Hans|NotoSansSC-Regular.otf|8,331,336|2,134,901|60 / 0|
|zh-Hant|NotoSansTC-Regular.otf|5,683,368|2,134,961|60 / 0|

공통 생성 설정: Dynamic, SDFAA, sampling 48, padding 6, 1024×1024 아틀라스 각 1장, multi-atlas 허용, Include Font Data 활성. 정상 `TMP_FontAsset.CreateFontAsset/TryAddCharacters`와 AssetDatabase 저장 API로 생성했습니다. 글리프·머티리얼·텍스처 YAML을 임의 제작하지 않았습니다. 선택 문구·각 원어명·ASCII 숫자·문장부호만 미리 채웠고, 해당 범위는 각 선택 폰트에서 직접 충족되어 추가 fallback이 필요하지 않았습니다.

원본+생성 자산 합계는 24,952,015바이트(약 23.80 MiB, meta 제외)입니다. 이는 저장소 파일 크기이며 앱 설치 용량 증가량이 아닙니다. 전체 CJK 문자 지원 완료를 뜻하지 않습니다.

한국어 복귀 시 원래 font/material의 객체 동일성까지 검사했습니다. 미리보기·검사에서는 원본 소스에서 만든 메모리 TMP·텍스처·머티리얼을 사용해 기존 자산 아틀라스의 동적 추가를 피했습니다. 전역 fallback은 변경하지 않았습니다.

출석 일차는 NoWrap, 자동 크기 14–35입니다. 영어 `Perfect attendance`는 작은 카드에서 약 15.9로 축소되어 한 줄에 들어갑니다. 작은 글자의 읽기 편함은 실제 기기에서 확인해야 합니다. 숫자 라벨은 자동 22–35, Rect 150×70으로 조정했고 값·숫자 축약 규칙은 유지했습니다. 모든 조절값은 Prefab Inspector에 있습니다.

## 6. 검증 표와 근거

직접 동기 실행한 EditMode 검사이며 NUnit Test Runner 실행 또는 게임 런타임 검증으로 표현하지 않습니다.

|항목|실제 방법|결과 / 근거|
|---|---|---|
|컴파일|열려 있던 원본 Unity Editor에서 Refresh·domain reload 후 신규 검사 코드 실행|통과. 최종 verify에 Unity Error/Assert/Exception 0건|
|기본/지원/미지원·ko/en 호환|실제 PandaLocale + 분리 저장 대역|통과; core JSON|
|다섯 문화권|각 언어 FormatResult, CultureUnavailable/Invariant/FormatError 검사|통과; 실패 주입 시 번역 유지도 통과|
|다섯 언어 순서·즉시 갱신|실제 option Button → SetLanguage → Changed → 명시적 라벨|ko→en→ja→Hans→Hant→ko 통과|
|비활성·재진입|실제 label 수명주기 메서드를 EditMode에서 직접 호출|통과. 전체 게임 초기화 호출 없음|
|카드 A→B·특수→일반|실제 출석 Prefab SetData(1), SetData(15), SetDataToSpecial 후 전환|B의 식별자·인수·AttendanceData 참조 유지 통과|
|동적 수치·태그|FormatResult로 12,345·문장부호·줄바꿈·color/sprite 태그 보존, 보이는 문자만 glyph 검사|통과. 아이콘 이미지 렌더링 자체는 이 태그 검사에 포함하지 않음|
|원어명 5종|각 언어 전용 폰트·HasCharacters·실제 캡처|모든 목록에서 5종 정상 표시|
|한국어 글꼴 복원|원래 font/material 참조와 비교|통과|
|다중 구독·기존 순환·다른 리스너|반복 enable/open/close/Refresh·독립 리스너 유지|통과. RemoveAllListeners 사용 없음|
|누락·형식 실패|없는 키·잘못된 인수·culture 예외를 주입|상태 구분 및 한국어 대체 통과; 번역 성공에 미포함|
|저장·복원·기존 설정 보존|MemoryPreferenceStore·중첩 preview 종료 시 상태/리스너 복원|통과. 실제 설정 키 쓰기·계정 저장 없음|
|독립 UI 렌더링|1920×1080와 1280×720, 5언어×2 + 영어 개근상/극단값|PNG 12개·라벨 관측 130개. 최종 overflow·missing glyph·glyph fallback 0개|
|시각 확인|12개 렌더 이미지 확인; 실제 Editor 메뉴에서 목록을 클릭해 번체 선택|문자 깨짐·선택 표시·잘림/겹침 확인. 영어 긴 개근상 문구의 작은 크기 제한은 위에 기록|
|창 열기·닫기|preview-cycle 및 실제 Editor 창 조작|통과. errorLogs 0, Scene 보존 true|
|사용자 Scene 보존|정상 Scene handle/path/dirty/root IDs/active scene/selection/start scene 전후 비교|build/verify/preview-cycle 모두 동일. 기존 Untitled Scene 유지|
|직렬화 연결|원문 YAML 문서 비교·실제 GUID/local fileID 대조|Scene 2문서+1추가, 출석 5문서+1추가, 참조·ID 정상|
|실제 게임·앱 재실행·Android|이번 권한 범위에 따라 실행하지 않음|모두 대기|

정상 미리보기 값은 `AttendanceREWARD.csv`의 실제 1일·15일 코인 3,000 및 특수 7행 다이아 50을 읽어 표시만 했습니다. `123456789`일·`int.MaxValue`는 별도 `large-values` 캡처의 합성 스트레스 값이며 실제 계정 데이터가 아닙니다. 실제 숫자 변환 결과 `21474.8A`도 그대로 유지했습니다.

초기 검수에서 발견한 영어 줄바꿈·숫자 영역 문제를 Prefab 표시 설정으로 수정했습니다. EditMode SendMessage가 발생시킨 ShouldRunBehaviour assertion은 실제 private 수명주기 메서드 직접 호출로 수정했습니다. 이후 오류 로그를 통과 조건에 포함해 다시 실행했습니다. 과거 오류가 있던 Console 전체를 임의로 지우지는 않았습니다.

지원 태그 검사는 `color`, `sprite`, `noparse` 및 literal/unknown 태그에 한정됩니다. 현재 VisibleCharacters의 `<#RGB>/<#RGBA>`와 일부 TMP 확장 태그 처리는 일반화하지 않았습니다. 이번 등록 문구에는 해당 태그가 없으며, 다음 태그 사용 문구 적용 전에 보완·검증해야 합니다.

검수 근거 위치: `Logs/Localization/L10N_01A/build-result.json`, `verify-result.json`, `preview-cycle-result.json`, `static-evidence.json`, `01A-*.png`. TMP 측정 통과와 시각 확인, 실제 게임 검수는 서로 다른 항목입니다.

## 7. 사용자 Editor 확인 경로

직접 확인한 메뉴와 미리보기 조작 경로입니다. Play를 누르지 않아도 됩니다.

1. Unity에서 `Tools > Panda Restaurant > Localization > 01A Preview`를 선택합니다.
2. 왼쪽 현재 언어 버튼(처음에는 한국어)을 눌러 목록을 엽니다. 다섯 원어명이 모두 보여야 합니다.
3. 원하는 언어를 누릅니다. 목록이 닫히고 설정 제목·언어·현재 이름·오른쪽 출석 카드 일차가 바뀌어야 합니다.
4. 상단 `Day 1`, `Day 15`, `Perfect`로 같은 실제 슬롯의 표시를 바꾸고 다시 언어를 선택합니다. 이전 일차가 남으면 안 됩니다.
5. `1920 x 1080`, `1280 x 720`을 전환합니다. 목록을 다시 열면 현재 선택 표시가 유지되어야 합니다.
6. 창 X 또는 창에 포커스가 있을 때 Escape로 종료합니다. 이 미리보기는 실제 저장 언어를 바꾸지 않습니다.

검사를 다시 실행하려면 미리보기 창을 닫은 상태에서 같은 메뉴의 `01A Verify`를 사용합니다. 이미 생성된 글꼴/Prefab을 평소 검수 때 다시 제작할 필요는 없습니다.

나중에 사용자가 정상 게임 검수를 할 때는 활성 Build Settings의 첫 시작 Scene `Assets/Scenes/FirstLoadingScene.unity`에서 기존 로딩·로그인 절차를 거쳐 Stage1의 `설정 버튼` → 언어의 현재 이름 → 원하는 원어명을 확인합니다. 이 입구는 소스·Scene 연결로 확인했으며 게임 실행 조작은 미실시입니다. 설정 재진입·앱 종료 후 재시작에서 선택 유지, 실제 출석 표시, Android 글자/터치/작은 영어 문구를 확인해야 합니다. 실제 출석 화면 진입 버튼의 조작 경로는 이번에 확정하지 않았습니다.

## 8. 다음 적용 순서와 비용 판단

먼저 실제 게임의 설정·출석·앱 재실행·Android를 확인한 뒤, 동일 바인딩이 쉬운 고정 팝업, 현재 모델을 명확히 넘길 수 있는 재사용 카드, 동적 형식이 복잡한 화면 순으로 넓히는 편이 적절합니다. 직원·상점 전체를 이번에 수정하지 않았습니다. ID와 표시가 겹치는 이름/재화 값은 다음 대상별로 표시 부분만 분리해야 합니다.

선택·저장·알림·모델 바인딩·누락 진단·언어별 글꼴·격리 검수는 공통 기반으로 재사용할 수 있습니다. 다음 화면에도 문구별 연결·번역·배치 검수는 필요합니다. 공통 작업을 번체 비용에 다시 모두 더할 근거는 없습니다.

번체의 별도 작업은 대만식 번역·용어/고유명사 검수, TC 글리프/아틀라스·이미지 글자·기기 표시와 향후 동기화입니다. 이번 대표 7키를 전체 번체 비용의 비율로 확대할 근거는 없습니다. 아직 보지 않은 이미지·미확인 행·실제 화면 위험이 남아 시간·금액이나 설치 용량 증가율을 확정하지 않습니다.

## 9. 커밋 후보와 한국어 초안

위 표의 수정 5개, 신규 런타임/Editor 소스, picker Prefab, OTF 3개·라이선스·SOURCE, 생성 TMP 3개, 이 보고서 및 해당 Assets `.meta`가 기능 커밋 후보입니다. `Logs/Localization/L10N_01A/`의 최종 JSON·PNG는 검수 증거 보관 정책에 따라 함께 선택할 수 있습니다. `Temp/PandaLocalization01A/` 요청 파일과 Library는 후보가 아닙니다. L10N-00 기준 파일·기존 한국어 글꼴·ProjectSettings·Packages는 후보에 추가하지 않습니다. 실제 Git 조작은 수행하지 않았습니다.

Summary 초안:

`설정의 다섯 언어 선택과 출석 대표 문구·TMP 글꼴 연결`

Description 초안:

```text
기존 설정 언어 버튼을 다섯 원어명 선택 목록 Prefab에 연결합니다.
기존 저장 키를 유지하고, 문화권 실패·번역 누락·형식 오류를 구분합니다.
출석 슬롯의 일차·개근상을 현재 데이터 기반 표시 바인딩으로 갱신합니다.
일본어·간체·대만 번체 Regular 원본과 정상 생성 TMP 자산·라이선스를 추가합니다.

Unity 컴파일, 직접 EditMode 핵심/호스트 11개·UI 21개, 두 해상도 캡처 12개를 확인했습니다.
실제 게임 Play·앱 재실행·Android·원어민 최종 번역 검수는 대기 상태입니다.
```
