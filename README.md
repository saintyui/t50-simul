# T-50 비행 시뮬레이터 (Godot C#) — 2단계 (조종석)

## 준비 (Windows)
1. Godot Engine **.NET 버전** 4.7 이상 (godotengine.org → Download → ".NET")
2. .NET SDK 8 이상 (x64)

## 실행
1. Godot 실행 → Import → `T50Sim/project.godot` 선택
2. 처음 열면 모델을 불러오는 데 잠시 걸립니다. 편집기 버전이 다르다는 안내가 나오면 변환을 허용하세요.
3. F5 (C# 빌드 후 실행). 첫 빌드는 NuGet에서 Godot 패키지를 받을 수 있습니다.

## 조작
W/S 추력 · ↑↓ 기수 · ←→ 또는 A/D 선회 · Q/E 러더 · G 기어 · B/Space 브레이크
C 시점(추격 → 조종석 → 측면) · 조종석에서 마우스 드래그로 둘러보기, 휠 확대, V 정면 · R 활주로에서 · T 공중에서 · P 일시정지

이륙: W로 추력 100% → 약 160kt에서 ↓ → 뜨면 G

## 구성
- `T50Sim/scripts/FlightModel.cs` 비행 물리(Godot에 의존하지 않음)
- `Main.cs` 입력·카메라, `Aircraft.cs` 기체, `WorldBuilder.cs` 지형·하늘, `Hud.cs` 계기
- `test/` 비행 물리 자동 시험 (`cd test && dotnet run`)

## 아직 없는 것 (다음 단계)
링 코스, 미사일·표적기, 레이더, 비행운, 효과음
