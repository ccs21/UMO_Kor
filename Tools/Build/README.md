# 릴리스 관리

## 고정 배포 식별자

- 패키지: `com.ccs21.umokor`
- 표시 이름: 우타마크로스
- 첫 베타: `1.1.16-ko-beta.1`, versionCode `10001`
- 마지막 베타: `1.1.17-ko-beta.16`, versionCode `10016`
- 정식판부터: `1.0.0`, versionCode `1000000`, Git 태그 `v1.0.0` (자동 업데이트가 처음 들어간 버전)
- 현재: `1.0.7`, versionCode `1000700`, Git 태그 `v1.0.7`
- 게임패드판: `com.ccs21.umokor.pad`, 표시 이름 `우타마크로스 (게임패드지원)`

## 버전 올리는 방법 (1.0.0부터)

- 버전 원본은 `Unity/Assets/Scripts/UMOKoreanVersion.cs`의 `Current` 하나입니다. Android 빌드(`ReleaseVersion`), 릴리스 검사 스크립트, 앱 안 자동 업데이트, PC 빌드 도우미가 모두 이 값을 읽습니다.
- `Unity/Assets/Editor/UMOKoreanAndroidBuild.cs`의 `ReleaseVersionCode`는 `major*1000000 + minor*10000 + patch*100`으로 올립니다 (예: 1.0.1 → `1000100`). 항상 이전보다 커야 합니다.
- Git 태그와 GitHub 릴리스 이름은 `v` + `Current` (예: `v1.0.1`)로 하고 **Latest**로 공개합니다. 자동 업데이트는 `releases/latest`의 `tag_name`과 비교합니다.
- 자동 업데이트가 파일을 찾을 수 있게 릴리스 첨부 파일 이름을 유지합니다: 일반판 `UMO_Kor-<버전>.apk`, 게임패드판 `UMO_Kor_Pad-<버전>.apk`, PC판 `UMO_Kor_Windows_Game-<버전>.zip`.
- PC판 배포 파일은 `UMO_Kor_Windows_Game-<버전>.zip` 하나입니다(1.0.4부터). 처음 설치용 완성 게임이자 런처가 받는 업데이트 파일입니다. 빌드 도우미 ZIP은 더 배포하지 않습니다.
  1. `.\Tools\Build\Build-Windows.ps1 -PlayerPackage`: Unity 릴리스 빌드에 런처(`UMO_Kor_Launcher.exe`, `Build-GameLauncher.ps1`)와 텍스처 변환기(`Setup/TextureConverter`, `Build-TextureConverter.ps1`, Python 3.12 필요, `BuildTools/texture-converter`에 전용 환경)를 함께 만듭니다.
  2. `.\Tools\Build\Package-WindowsGame.ps1`: `Unity/Build/Release/UMO_Kor_Windows_Game-<버전>.zip`을 만듭니다. 프로그램 파일(게임, 런처, `Setup`, `UMO_PC_Settings.exe`, `읽어주세요.txt`)과 `Data/Request*.json` 4개만 들어가며, 게임 데이터·`UserData`·`Archive`·`UMO_PC_Settings.ini`·`ImageTranslation`은 넣지 않습니다. Git에 커밋하지 않습니다.
  3. 압축을 푼 새 폴더에서 런처를 실행해 `Archive` 안내 화면이 뜨는지 확인합니다.
- 런처의 `ConverterFormat`과 `prepare_texture_cache.py`의 `CACHE_FORMAT`은 같아야 합니다(`Build-GameLauncher.ps1`이 검사). 이 값을 바꾸면 모든 사용자가 다음 실행 때 텍스처를 다시 변환합니다.
- 런처는 업데이트할 때 자기 복사본(`.umo-update\\UMO_Kor_Updater.exe`)으로 파일을 바꿉니다(PowerShell 없음). `Tools/Windows/apply-update.ps1`은 런처가 없는 빌드(빌드 도우미로 만든 게임)의 게임 안 업데이트용이며, `UMOAutoUpdater.cs`에 주석 줄을 뺀 같은 내용이 들어 있습니다. 둘 다 `Archive`, `Data`(요청 목록 4개 제외), `UserData`, 키 설정을 건드리지 않아야 합니다.
- `UMOKoreanVersion.GameVersion`(원본 게임 버전 `1.1.17`)은 DLC 호환성 검사와 서버 전송 버전 문자열에 쓰이므로 원본 게임 버전이 바뀔 때만 바꿉니다.
- 서명 alias: `umo-kor-release`

후속 릴리스에서 앱 ID와 서명 키를 바꾸지 말고 versionCode를 증가시키세요. 이미지 번역 업데이트에 세이브 삭제나 데이터 경로 변경을 섞지 않습니다. 원본 일본어판 및 `com.ccs21.UMOKorTest` 개발판과는 별도 앱입니다. 기존 설치본을 제거하도록 안내하지 마세요.

Android의 업데이트 조건은 [앱 ID 문서](https://developer.android.com/build/configure-app-module)와 [앱 서명 문서](https://developer.android.com/studio/publish/app-signing)를 참고하세요. 동일 서명/ID는 필요조건이며 세이브 호환성을 코드 수준에서 유지하고 기기에서 업데이트 검사도 해야 합니다.

## 빌드 도구

이 프로젝트에서 사용하는 버전을 기준으로 준비합니다.

- Unity 2018.4.36f1 + Android Build Support + OpenJDK 8.
- Android SDK: API 28 플랫폼, Build Tools 28.0.3, Platform Tools.
- Android NDK r16b. 최신 NDK를 대신 사용하지 않습니다.
- SDK는 [Android 개발 도구](https://developer.android.com/studio#command-tools), NDK는 [이전 NDK 다운로드](https://developer.android.com/ndk/downloads/older_releases)에서 구할 수 있습니다.

Unity Hub에서 프로젝트 `Unity`를 한 번 열어 임포트를 마치고 닫습니다. 빌드 중에는 같은 프로젝트를 열지 않습니다. Android는 IL2CPP/ARMv7+ARM64 프로젝트 설정을 사용합니다.

```powershell
# 예시 경로를 실제 설치 위치로 변경하세요.
# 최초 서명 키 생성은 한국어 배포 관리자만 한 번 실행합니다.
.\Tools\Build\Build-AndroidRelease.ps1 `
  -Sdk 'D:\Android\Sdk' `
  -Ndk 'D:\Android\android-ndk-r16b' `
  -Jdk 'C:\Program Files\Unity\Hub\Editor\2018.4.36f1\Editor\Data\PlaybackEngines\AndroidPlayer\OpenJDK' `
  -SigningDirectory 'D:\PrivateSigning\UMO_Kor' `
  -InitializeSigning
```

이후에는 **`-InitializeSigning`을 빼고 같은 서명 폴더**로 실행합니다. 이미 키가 있는 경우 초기화는 실패하게 되어 있습니다. 새 PC에서 임의로 새 키를 만들면 기존 사용자는 덮어 업데이트할 수 없습니다.

출력: `Unity/Build/Android/UMO_Kor-1.0.0.apk`. 준비 로그는 `Logs/android-prepare.log`, 빌드 로그는 `Logs/android-release.log`입니다. 공개 빌드는 `BuildOptions.None`이며 서명 정보가 없으면 중단됩니다. 개발용 `BuildAndroid`/`BuildParallelTest` 결과를 릴리스에 올리지 마세요.

게임패드 전용 별도 앱(`com.ccs21.umokor.pad`)은 같은 명령에 `-Pad`를 붙여 빌드합니다. [Android 게임패드판 안내](ANDROID_PAD.md)를 참고하세요.

## 서명 키 보관 및 복구

서명 폴더는 저장소 밖에 두고 현재 Windows 계정과 SYSTEM만 접근하도록 설정됩니다. `umo-kor-release.jks`는 개인 키, `release.password.dpapi`는 암호화된 키 암호입니다. 둘 다 Git/Release/채팅/로그에 공개하면 안 됩니다.

**DPAPI 파일은 현재 Windows 사용자/PC에 묶여 있습니다. 파일 두 개를 USB에 복사하는 것만으로 다른 PC에서 복구할 수 있다고 보장하지 않습니다.** PC 포맷 전에 키 암호를 본인 암호 관리자로 안전하게 옮기고, JKS도 별도 암호화 백업을 보관하세요. 암호를 화면이나 명령 기록에 출력하지 마세요. 키를 잃으면 기존 설치본과 호환되는 APK를 더 이상 만들 수 없습니다.

복구 PC에서는 안전하게 보관한 원래 JKS를 복사하고, `Read-Host -AsSecureString`으로 원래 암호를 입력받아 `ConvertFrom-SecureString`으로 새 PC의 `release.password.dpapi`를 만듭니다. **키 자체를 재생성하지 않습니다.** 복구 후 서명 인증서 SHA-256이 공개된 이전 APK와 같은지 검사합니다.

## 배포 전 검사

SDK Build Tools의 `apksigner.bat verify --verbose --print-certs <APK>`로 서명을 검사합니다. `aapt.exe dump badging <APK>`로 다음을 확인하세요.

아래 도우미는 위 검사와 함께 저장소의 공개 인증서 지문(`release-certificate.sha256`) 일치 여부를 검사합니다. 공개 지문은 개인 키나 암호가 아니며, 새 키를 정당화하려고 임의로 바꾸면 안 됩니다.

```powershell
.\Tools\Build\Verify-AndroidRelease.ps1 `
  -Apk '.\Unity\Build\Android\UMO_Kor-1.0.0.apk' `
  -BuildTools 'D:\Android\Sdk\build-tools\28.0.3' `
  -Jdk 'C:\Program Files\Unity\Hub\Editor\2018.4.36f1\Editor\Data\PlaybackEngines\AndroidPlayer\OpenJDK'
```

- package `com.ccs21.umokor`, 올바른 versionName/versionCode.
- 앱 표시 이름, ARMv7/ARM64 네이티브 코드.
- `application-debuggable`이 없어야 함.
- 인증서가 이전 한국어 릴리스와 일치해야 함.

실기에서는 원본 앱을 건드리지 말고 배포판 신규 설치, 서버 데이터 설치, 한국어 표시를 점검합니다. 후속판에서는 이전 배포판의 테스트 프로필을 백업한 뒤 **삭제 없이 업데이트**하여 세이브와 다운로드 데이터를 확인합니다. 빌드/서명 검사만으로 실기 테스트를 통과했다고 표시하지 마세요.

커밋 대상은 소스·번역·문서뿐입니다. `git diff --cached --name-only`를 검토하고 아카이브, PC 패치, 생성된 캐시, 개인 세이브, 키/암호가 없는지 확인합니다. APK는 Git 커밋 대신 GitHub 릴리스 자산으로 올립니다. 릴리스 노트에는 알려진 오류, 이미지 미번역, 실기 검사 여부를 기록합니다.

## 다음 업데이트 방침 (2026-09-28 사용자 확인)

- 사용자가 beta.13을 Android 기기에 업데이트하여 검증 완료했다고 확인했습니다. 구체적인 전곡·전 의상 검증까지 완료한 것으로 확대 해석하지 않습니다.
- 현재 코드·작업용 빌드·공개 beta.13 릴리스를 유지합니다. 사용자가 이미지 수정 분량이 모였다고 알리면 다음 업데이트를 진행합니다. 그 전에는 추가 빌드·푸시·릴리스 변경을 하지 않습니다.
- 다음 릴리스부터 버전명과 태그의 `beta` 표기는 유지하되 GitHub에서는 **일반 Release**로 공개합니다 (`prerelease=false`, 공개 시 `draft=false`). 기존 beta.13의 Pre-release 상태는 변경하지 않습니다.
- 다음 업데이트에서도 Android/PC에 같은 최신 검수 이미지를 반영하고, develop/main 반영 및 APK·Android용 ZIP·PC용 ZIP의 세 배포 파일을 유지합니다.
