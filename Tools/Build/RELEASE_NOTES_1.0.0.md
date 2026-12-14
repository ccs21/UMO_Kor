# 우타마크로스 한국어판 1.0.0 (정식판)

## 무엇을 받아야 하나요?

| 쓰려는 버전 | 받을 파일 | 설치 방법 |
| --- | --- | --- |
| **PC (Windows)** | `UMO_Kor_For_windows_20261214_v1.0.0.zip` | 새 폴더에 압축을 풀고 `UMO_PC_Build_Assistant.exe`를 실행해 화면의 1~5단계를 순서대로 진행합니다. 동봉된 PDF 사용방법을 함께 보세요. → [PC 빌드 도우미 사용방법](https://github.com/ccs21/UMO_Kor/blob/main/Tools/Windows/PC_BUILD_ASSISTANT.md) |
| **Android (터치)** | `UMO_Kor_For_Android_20261214_v1.0.0.zip` | 압축을 풀고 ① 안의 `UMO_Kor-1.0.0.apk`를 휴대폰에 설치, ② PC에서 `UMO_PC_Server.exe`를 실행해 게임 데이터 ZIP 두 개를 넣고 서버를 켠 뒤, ③ 휴대폰에서 게임을 켜 데이터를 받습니다. → [Android 설치 방법](https://github.com/ccs21/UMO_Kor#android-설치-방법) · [PC 서버 도우미 사용방법](https://github.com/ccs21/UMO_Kor/blob/main/Tools/Windows/PC_SERVER.md) |
| **Android (게임패드 지원)** | `UMO_Kor_Pad_For_Android_20261214_v1.0.0.zip` | 위 Android와 같은 순서이며 ZIP 안의 `UMO_Kor_Pad-1.0.0.apk`를 설치합니다. 일반판과 **별도 앱**이라 데이터를 한 번 더 받아야 합니다. → [게임패드판 안내](https://github.com/ccs21/UMO_Kor/blob/main/Tools/Build/ANDROID_PAD.md) |

> ⚠️ **ZIP 없이 올라간 `UMO_Kor-1.0.0.apk`, `UMO_Kor_Pad-1.0.0.apk`는 업데이트(자동 업데이트)용입니다. 처음 설치하는 분은 받지 말고 위 ZIP을 받으세요.**
>
> 게임 데이터 ZIP(`UtaMacrossDataArchive.zip`, `UtaMacrossDataArchivePCPatch.zip`)은 이 릴리스에 포함되지 않습니다. [원본 UMO 설치 안내](https://umo.xele.org/getting-started/installation/install-android/)의 Game datas 링크에서 받으세요.

## 이미 베타를 쓰고 있다면

- 1.0.0 이전 베타에는 자동 업데이트가 없어서 **이번 한 번만 직접 설치**해야 합니다.
- Android: `UMO_Kor-1.0.0.apk`(게임패드판은 `UMO_Kor_Pad-1.0.0.apk`)를 **앱 삭제 없이 덮어 설치**하세요. 세이브와 데이터가 유지됩니다.
- PC: 새 PC용 ZIP의 빌드 도우미로 소스 업데이트·빌드를 진행하세요. 기존 UserData는 지우지 마세요.
- 이후 버전부터는 게임을 켤 때 뜨는 안내 창에서 **[지금 업데이트]**만 누르면 됩니다.

## 바뀐 점

- **자동 업데이트**: 게임을 켤 때 새 버전을 확인합니다. Android는 맞는 APK를 받아 설치 화면을 열고(처음 한 번 '알 수 없는 앱 설치' 허용 필요), PC는 빌드 도우미가 새 소스를 받아 다시 빌드합니다.
- **SNS 연동 안내 창 제거**: '알리지 않음'을 골라도 30일마다 다시 뜨던 창이 더 이상 뜨지 않습니다.
- **게임패드판 이름 변경**: `우타마크로스 패드` → `우타마크로스 (게임패드지원)`.
- **버전 체계 변경**: `1.1.17-ko-beta.N` 대신 `1.0.0`부터 시작합니다(versionCode `1000000`). 원본 게임 기준 버전 1.1.17은 DLC 호환성 검사에 그대로 씁니다.
- 홈 이벤트 배너 이미지 번역 재수정 5개를 반영했습니다. 누적 이미지 번역 작업은 995개이며, 아직 일본어 이미지가 남아 있습니다.

## 확인 범위

재수정 이미지 작업본 5개는 원본 대조·편집 범위 밖 픽셀·크기·마스크 오프라인 검사를 통과했습니다. PC 배포 빌드는 오류 0건으로 완료됐고, 내장 이미지 리소스 2,276개의 해시가 대응표와 일치함을 확인했습니다. 이번 버전은 실제 게임 실행이나 전체 메뉴·전곡·전 의상 플레이 검증을 하지 않았습니다.

Android 일반판·게임패드판 모두 배포 빌드 오류 0건이며, 서명 인증서(공개 지문 일치)·패키지·versionName `1.0.0`/versionCode `1000000`·ARMv7/ARM64·디버그 비활성·`REQUEST_INSTALL_PACKAGES` 권한과 내장 한국어 리소스·이미지 2,276개를 검사했습니다. 게임패드판 표시 이름이 `우타마크로스 (게임패드지원)`임을 확인했습니다. 이번 버전의 휴대폰 덮어 설치, 자동 업데이트 동작, 실제 플레이는 확인하지 않았습니다.

배포 파일은 APK 2개(자동 업데이트용), Android용 ZIP, 게임패드판 Android용 ZIP, PC용 ZIP 다섯 개입니다. 배포 빌드에는 작업용 F8/F9 덤프·오버라이드 기능을 포함하지 않습니다.
