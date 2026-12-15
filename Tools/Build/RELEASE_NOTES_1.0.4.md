# 우타마크로스 한국어판 1.0.4

**PC판이 빌드 도우미 없이 바로 실행되는 완성 게임으로 바뀌었습니다.** Android판은 바뀐 내용이 없고 버전만 올라갑니다.

## 🖥️ PC판

### 처음 설치하는 분
1. `UMO_Kor_Windows_Game-1.0.4.zip`을 받아 원하는 폴더에 압축을 풉니다. 한글 폴더 이름도 됩니다. Program Files 안은 피하고 `D:\Games\UMO_Kor`처럼 짧은 경로에 두세요(게임 폴더 경로 160자 이하).
2. `UtaMacrossDataArchive.zip`과 `UtaMacrossDataArchivePCPatch.zip`을 받아 게임 폴더 안 **`Archive`** 폴더에 넣습니다. ([받는 곳](https://umo.xele.org/getting-started/installation/install-pc/))
3. **`UMO_Kor_Launcher.exe`**를 실행합니다. 처음 한 번은 게임 데이터 배치와 PC용 텍스처 변환을 자동으로 하며, PC에 따라 30분 정도 걸립니다. 끝나면 `Archive`의 ZIP 두 개는 지워도 됩니다.

그다음부터는 런처를 실행하면 바로 게임이 켜지고, 새 버전이 있으면 실행할 때 알려 줍니다. Unity, Python, Git은 필요 없습니다.

### 1.0.3 이하를 쓰던 분
- 게임 안 업데이트 안내에서 [지금 업데이트]를 누르면 이번 한 번은 예전처럼 빌드 도우미로 업데이트됩니다. 다음 버전부터는 게임만으로 업데이트됩니다.
- 또는 이번에 새로 설치해도 됩니다. 위 순서대로 설치한 뒤, 예전 게임 폴더의 `UserData`(세이브)와 `UMO_PC_Settings.ini`(키 설정)를 새 게임 폴더에 복사하세요. 예전 `Data` 폴더를 통째로 복사해 넣으면 데이터 배치를 건너뜁니다.

### 바뀐 점
- PC용 텍스처를 그래픽카드가 바로 읽는 압축 형식으로 바꿔 저장해, 변환 결과가 약 37GB에서 약 8GB로 줄었습니다. 예전 변환 결과는 처음 실행할 때 새 형식으로 다시 변환됩니다.
- 런처와 텍스처 변환기는 게임 폴더 안에만 파일을 만들고, 임시 파일은 끝나면 지웁니다.

## 📱 Android판 (터치) · 🎮 Android판 (게임패드지원)
- 1.0.2 이상을 쓰고 있다면 게임을 켤 때 뜨는 업데이트 안내에서 [지금 업데이트]를 누르세요.
- 처음 설치하는 분은 `UMO_Kor_For_Android_<날짜>_v1.0.4.zip` 또는 `UMO_Kor_Pad_For_Android_<날짜>_v1.0.4.zip`을 받아 안의 설명서를 따라 주세요. ([Android 설치 방법](https://github.com/ccs21/UMO_Kor#android-설치-방법) · [게임패드판 안내](https://github.com/ccs21/UMO_Kor/blob/main/Tools/Build/ANDROID_PAD.md))

## ⚠️ APK 파일만 따로 올라온 것은 받지 마세요 (처음 설치하는 분)
`UMO_Kor-1.0.4.apk`, `UMO_Kor_Pad-1.0.4.apk`는 **이미 설치한 분의 업데이트용**입니다.
