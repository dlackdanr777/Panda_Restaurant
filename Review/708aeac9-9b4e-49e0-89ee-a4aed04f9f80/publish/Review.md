# Panda 타이포그래피·제인·가챠 목록 수정

- HEAD: `e0570d38839fc980a9c0e8cf2fa9883c23febe5d` (기준 `4f4bf769f9644c561f975259aa083996ab23f65a`).
- 검증 패치: `Panda_Type_Story.patch`, SHA-256 `dc91181a9ada16bf83b54b5fff9be9a968dfb49dd90d165d06820c2f54f64137`. 정방향 적용 검사와 적용 후 역방향 검사 모두 통과.
- 적용: 34경로 패치 전체. 제인은 완성 문자열을 한 번 설정하고 TMP `maxVisibleCharacters`로 타이핑하며 0.05초 간격, 첫 탭 완성, 완료 후 0.2초 대기, 수명 토큰 중단을 유지한다. 배경 후보는 적용하지 않았다.
- 정적 감사: UI_Audit 694/694 fileID, localized label 116/116 TMP 연결, 언어 버튼 1, 번역 키 84개·중복 0개, 튜토리얼 호출 64곳(1/2/3/4형 41/16/4/3), 누락 meta 0개.
- 가챠 원인: `ItemManager`가 `ScriptableObject`인 `GachaItemData`를 `new`로 생성해 104개 아이템이 Unity 가짜 null이 되었다. 제품·오프라인 QA 로더를 `CreateInstance` 팩터리로 통일하고 슬롯 고정 변경과 회귀 조건을 유지했다.
- 빌드: `Assembly-CSharp-Editor.csproj` 오류 0개(경고 98개), `Assembly-CSharp.csproj` 오류 0개(경고 0개). `git diff --check` 통과.
- PNG/Editor 회귀: 미완료. 열린 원본 Editor는 Play/실제 계정 상태였고 안전 증분 리로드가 거부되었다. 별도 Editor, 강제 저장, 강제 중지, Computer Use, 동일 프로젝트 사본을 사용하지 않았다. `Logs/PandaTypography` CSV 및 실제 GameView PNG는 0건이므로 `Panda_Jane_Review.zip`과 `Panda_UI_Review.zip`을 만들지 않았다.
- 배경: `Panda_Jane_AB.html`은 참고 시안만 사용했다. 실제 Unity candidate PNG가 없으므로 배경 채택 판정을 하지 않았다.
- 재개 조건: 안정적인 오프라인 Edit Mode에서 새 소스가 Editor에 로드된 뒤 `ui-book`/관련 UI 회귀, PandaTypeSnapshot Before/After CSV, 원본 해상도 Play 또는 `STATIC_PREVIEW` PNG, `pair_review.py`, 두 ZIP 검사를 실행한다.
