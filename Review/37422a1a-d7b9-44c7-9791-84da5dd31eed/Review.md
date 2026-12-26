# Review: AP 효과 풀 CS0120 수정

- 목표: `TryReturnApEffect`와 `TryDetachApEffectQueues`의 정적 메서드에서 인스턴스 전용 풀 필드를 참조하면서 발생한 컴파일 오류를 제거한다.
- 변경: `_instance`가 유효한지 확인한 뒤 UI 효과 큐, smoke 부모, smoke 큐를 해당 인스턴스로 접근한다. 인스턴스가 없으면 반환/정리를 실패 처리한다.
- 검증: `ObjectPoolManager.ApEffects.cs` 진단 오류 0건. `dotnet build Assembly-CSharp.csproj --no-restore -c Debug`는 오류 0건, 기존 경고 94개로 통과했다.
- 범위: 소스 변경은 `Assets/Scripts/Manager/ObjectPoolManager.ApEffects.cs` 한 파일뿐이다. 커밋과 Push는 수행하지 않았다.
- 상세 기록: `20261226T152136274Z-37422a1a-d7b9-44c7-9791-84da5dd31eed.json`
