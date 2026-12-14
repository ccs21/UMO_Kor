# 우타마크로스 (게임패드지원) — Android 게임패드판

일반 한국어 Android판과 **별도로 설치되는 앱**입니다. 게임패드로 레인을 누르며,
레인 배치·롱노트 처리·판정 보조가 Windows판과 같습니다. 터치 입력도 그대로 쓸 수 있습니다.

| 구분 | 일반 Android판 | 패드판 |
| --- | --- | --- |
| 패키지 | `com.ccs21.umokor` | `com.ccs21.umokor.pad` |
| 앱 이름 | 우타마크로스 | 우타마크로스 (게임패드지원) |
| 판정 | 원본 Android | Windows판과 동일 (판정 보조 기본 15ms) |
| 이동/플릭 롱노트 끝 | 실제로 쓸어야 함 | 시작 레인 버튼을 끝 타이밍에 놓으면 됨 |

두 앱은 데이터와 세이브를 공유하지 않습니다. 패드판을 처음 실행하면 일반판과 같은 방법으로
PC 서버 도우미에서 추가 데이터를 다시 받아야 하고, 세이브는 새로 시작합니다.

## 기본 조작

화면 왼쪽부터 순서대로입니다. PC판의 게임패드 기본값과 같습니다.

| 구분 | 게임패드 |
| --- | --- |
| 4레인 | 십자키 왼쪽·위쪽, Y, B |
| 6레인 | 십자키 왼쪽·위쪽·오른쪽, X, Y, B |
| 스킬 | LB / RB / LT / RT 중 하나 |

버튼 이름은 Xbox 배치 기준입니다 (Android의 `BUTTON_A/B/X/Y`). 닌텐도 배치 패드는
Android가 보고하는 이름을 따르므로 글자와 위치가 다를 수 있습니다. 십자키는 키 입력과
HAT 축 두 방식을 모두 받고, 트리거도 L2/R2 키와 축 두 방식을 모두 받습니다.
블루투스·USB 패드를 여러 개 연결하면 입력을 합쳐서 처리합니다.

게임 중 패드 버튼은 앱이 직접 처리하므로 B 버튼이 뒤로 가기로 동작하지 않습니다.
메뉴는 지금처럼 터치로 조작합니다. 휴대폰의 뒤로 가기 키는 그대로 동작합니다.

## 설정 변경 (선택)

PC 설정 도구로 만든 `UMO_PC_Settings.ini`를 휴대폰의
`Android/data/com.ccs21.umokor.pad/files/`에 넣으면 버튼 배치(`Pad4`, `Pad6`, `SkillPad`)와
판정 보조(`AssistMs` = 0/15/30)가 적용됩니다. 해상도·프레임·키보드 항목은 Android에서 무시합니다.
파일이 없거나 잘못되었으면 기본값을 사용합니다. 앱을 다시 시작해야 적용됩니다.

## 빌드

일반 릴리스와 같은 서명 폴더를 사용하고 `-Pad`만 추가합니다.

```powershell
.\Tools\Build\Build-AndroidRelease.ps1 `
  -Sdk 'D:\Android\Sdk' `
  -Ndk 'D:\Android\android-ndk-r16b' `
  -Jdk 'C:\Program Files\Unity\Hub\Editor\2018.4.36f1\Editor\Data\PlaybackEngines\AndroidPlayer\OpenJDK' `
  -SigningDirectory 'D:\PrivateSigning\UMO_Kor' `
  -Pad

.\Tools\Build\Verify-AndroidRelease.ps1 -Pad `
  -Apk '.\Unity\Build\Android\UMO_Kor_Pad-1.1.17-ko-beta.16.apk' `
  -BuildTools 'D:\Android\Sdk\build-tools\28.0.3' `
  -Jdk 'C:\Program Files\Unity\Hub\Editor\2018.4.36f1\Editor\Data\PlaybackEngines\AndroidPlayer\OpenJDK'
```

빌드 로그는 `Logs/android-pad-release.log`입니다. 개발용은 Unity에서
`UMOKoreanAndroidBuild.BuildPadDebug`를 실행합니다 (`Unity/Build/Android/UMO_Kor_Pad-debug.apk`).
빌드 중에만 Android 스크립트 정의에 `UMO_ANDROID_PAD`를 추가하고 끝나면 원래대로 돌려놓습니다.

## 구조

- `UMO_ANDROID_PAD` 정의가 있으면 Windows판의 입력·판정 분기(`UNITY_STANDALONE_WIN`)가 그대로 켜집니다.
  `UMOPcRuntime`의 레인 매핑, 키보드+패드 합산, 판정 보조를 같은 코드로 사용합니다.
- 패드 입력은 `OverrideUnityPlayerNativeActivity`가 Android `KeyEvent`/`MotionEvent`를 받아
  XInput과 같은 비트 배치로 저장하고, C#이 프레임마다 한 번 읽습니다. 일반판은 이 기능을 켜지 않습니다.
- 창 포커스를 잃거나 앱이 일시정지되면 눌린 상태를 모두 해제합니다.

## 검사

- `python Tools/Windows/test_android_pad_rules.py`: 패드판의 입력·롱노트·판정 코드가 Windows판과 같고,
  일반 Android판과 Windows판은 변경 전과 같은지 전처리 결과로 검사합니다.
- `python Tools/Windows/test_pc_hold_effects.py`: 패드판도 두 레인 롱노트 이펙트 순서를 검사합니다 (Windows 필요).

자동 검사는 실제 패드 지연·기기별 버튼 보고 방식을 대신하지 않습니다.
실기 재시험: 4/6레인 입력, 두 롱노트 동시 유지 및 따로 떼기, 이동 롱노트 끝,
스킬 버튼, 패드 분리/재연결, 홈 화면 전환 후 입력 해제, 일반판과 동시 설치.
