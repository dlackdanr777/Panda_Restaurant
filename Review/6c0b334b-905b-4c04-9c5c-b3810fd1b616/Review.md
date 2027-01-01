# Panda R20.4 · 고정 QA 오프라인 결선

- 작업: `6c0b334b-905b-4c04-9c5c-b3810fd1b616`
- 기준: `72104db10e7eabe54504029af70b4e4c74759b7f`; 실행 시작 HEAD `52d56cdd7e68fee0b6b56aa7a786d393bfa6969a`
- QA: `D:\UnityQA\Panda_Restaurant\Project`, 등록 키 `33135642382e4e068c8e285613bddb03`, 최종 PID `32020`
- 패키지: `R204.zip` SHA-256 `27070428b8d0350c7978c8cc2f74ab76fe869e39164611f195e67450cf42d215`

## 결과

QA 결선·저장·재열기와 2000×1000 ko pair 2장, core 10종, views 4종이 통과했다. 7개 해상도와 2160×1620 일본어·중국어 간체·중국어 번체까지 11개 조합 154장의 실제 Play 최종 화면이 모두 `COMPLETE`다. 외부 서비스는 `sdk=false`, `login=false`, `ads=false`, `iap=false`, `offline=true`였고 Play·GameView 복원도 모두 true다.

7개 타입의 Stage1 참조는 `3/3/1/1/3/3/1`, 도감 슬롯의 BookFoil 재질 연결은 5/5, 테이블 부품은 5개다. 3성 소다 좌상단 장식별 제거와 하단 별 3개는 유지됐다.

## 검증

- 호스트 모의 시험: 45/45 통과.
- 최초 QA batch bind: `R20 SAVED_BINDINGS_OK`, `QA204_REOPEN_OK`, 종료 0.
- pair: `30ac52b07ff94a4daddbb28e306210d0`
- 기준 core/views: `06efb211cc9d430ea2f96316f9441d7f` / `c7adedcfce054f6dbbdf9b55231a7914`
- 일본어 최초 views 실패: `1415d578acad4375932b203f93e8ccb5`. 한국어 접미사를 기대한 QA 계측 오류가 원인이다. QA-only 로케일 형식 수정 후 새 run `a1e051ed225e408f8e795bbd07493f60`으로 통과했다.
- 기준 2000×1000과 한국어 7개 해상도는 overflow·truncation 0이다. 일본어 10건, 중국어 간체 9건, 번체 9건은 overflow 표식이 있으나 truncation은 0이며 대표 상세 실제 PNG에서 잘림·가림은 없었다.

전체 실행 ID, 해상도·언어 매핑, 후보 해시는 `local/evidence.json`에 저장됐다.

## 원본 반영

승인된 12개 제품 파일은 QA 후보·원본 기준·최종 파일의 3자 해시 조건으로 원자 반영했으며 `ORIGINAL_DISK_MATCH`를 확인했다. Stage1 diff는 76개 신규 Unity 문서(25 MonoBehaviour, 17 GameObject, 17 RectTransform, 17 CanvasRenderer)와 Unity 저장기의 기존 문서 재직렬화가 포함된다. 목적 외 오브젝트가 새로 생긴 근거는 없고, 7개 타입 참조 수와 QA 재열기·Play가 통과했다. Unity 생성 YAML의 빈 필드 뒤 공백은 `git diff --check`에서 1,548건 표시되므로 포맷만 강제 정리하지 않고 QA 해시 일치를 유지했다.

원본 Editor는 열린 상태의 FirstLoadingScene을 보호했고, 원본 계정·로그인·SDK 상태와 기존 요청을 건드리지 않았다. 이번 대상 파일의 원본 자동 임포트 로그는 새로 확정되지 않았으므로 원본 Editor 로드는 `NOT_RUN`이다. 원본 Play도 실행하지 않았다. 따라서 `QA 성공 / 원본 디스크 반영 완료 / 원본 실행 미검증`이다.

## 미검증과 다음 단계

원본 Unity가 유휴 Edit Mode이고 대상 Stage1·Prefab이 닫힌 뒤 원본에서 해당 자산을 다시 임포트한 다음, 실제 UI를 비실계정 경로에서 확인해야 한다. 이번 작업은 실계정 Play, 광고, 결제, 운영 저장과 서버 통신을 실행하지 않았다.

대표 실제 화면:

- `publish/P_Shop_Furniture_2000x1000__ko.png`
- `publish/P_UIFurniture_2000x1000__ko.png`

QA 원본 자료:

- `D:\UnityQA\Panda_Restaurant\Evidence204\30ac52b07ff94a4daddbb28e306210d0`
- `D:\UnityQA\Panda_Restaurant\Evidence204\06efb211cc9d430ea2f96316f9441d7f`
- `D:\UnityQA\Panda_Restaurant\Evidence204\c7adedcfce054f6dbbdf9b55231a7914`

## 제외

QA 프로젝트, 빈 `OfflineQA204` 씬, QA 계측 수정, R204 도구, ZIP, 로그, 154장 원자료와 초안 후보는 원본 제품 후보에서 제외했다. 원본에는 QA용 `EditorPulse`, `PandaFinish20`, `PerformanceVerification`, QA 식별자, QA 회사·제품명 설정을 반영하지 않았다.
