# WC Image Viewer

Windows용 가볍고 빠른 이미지 뷰어입니다. 폴더와 압축파일(ZIP/CBZ, 7Z/CB7, RAR/CBR)을 열면 첫 이미지가 바로 표시되며, 설치 없이 실행할 수 있습니다.

최신 버전은 **v1.4.4**입니다. 썸네일 생성 중 폴더 이동과 여러 파일 삭제가 빨라졌고(네트워크 드라이브 삭제 포함), 삭제 시 드물게 뜨던 "사용 중" 실패를 고쳤습니다. 느린 네트워크 공유에서 리스트뷰가 멈추지 않도록 썸네일을 백그라운드에서 만들어 디스크 캐시에 저장하고, 폴더 열기 속도를 개선했습니다. "다른 이름으로 저장" 대화창이 추가되어 저장 형식·품질·애니메이션 옵션을 선택할 수 있습니다. 현재 이미지를 인쇄하는 인쇄 대화창(Ctrl+P)이 추가되었습니다. updater는 앱 exe에 내장되어 배포 폴더에는 `WcImageViewer.exe` 하나만 남습니다. 리스트뷰 창에 최소화·최대화 버튼과 인쇄 아이콘이 추가되었고, 인쇄 대화창에서 A0~A6·B4~B6 등 더 많은 용지를 선택할 수 있습니다. 리스트뷰에서도 편집 앱으로 열기와 여러 이미지 인쇄(이미지당 1페이지, 미리보기 페이지 이동)를 쓸 수 있고, 편집 앱으로 Windows 그림판을 바로 선택할 수 있습니다. 변경 내역은 [릴리즈 페이지](https://github.com/whycallme/WcImageViewer/releases)와 [docs/changelog.md](docs/changelog.md)에서 볼 수 있습니다.

## 다운로드

[릴리즈 페이지](https://github.com/whycallme/WcImageViewer/releases/latest)에서 두 가지 방식으로 받을 수 있습니다.

| 파일 | 크기 | 요구사항 |
|---|---|---|
| `WcImageViewer-portable-win-x64.zip` | 62,232,701 B (약 62MB) | 없음 (self-contained) |
| `WcImageViewer-lite-win-x64.zip` | 3,136,646 B (약 3MB) | .NET 10 Desktop Runtime |

압축을 풀고 `WcImageViewer.exe`를 실행하세요. 이미지 파일, 폴더, 압축파일을 인자로 넘기거나 창에 끌어다 놓아도 됩니다.

ZIP에는 파일 3개가 들어 있습니다: `WcImageViewer.exe`(updater 내장), `LICENSE`, `THIRD-PARTY-NOTICES.md`. 별도의 updater 파일은 없으며, 업데이트는 앱에 내장된 updater가 임시 폴더에 풀려 실행됩니다. 배포 폴더에도 updater가 남지 않습니다.

> **v0.4.1 이상에서 올라오면 자동으로 업데이트됩니다.** v0.4.0 이하는 자동 업데이트 구조가 달라 v0.4.2 이상을 한 번 수동으로 설치해야 하며, v0.3.0 이하는 어느 버전이든 한 번은 수동 설치가 필요합니다.

```powershell
WcImageViewer.exe "C:\images"
WcImageViewer.exe "C:\images\photos.zip"
```

## 주요 기능

- 이미지 파일/폴더 열기, 드래그 앤 드롭
- JPEG, PNG, BMP, GIF(애니메이션), TIFF, ICO, WebP(애니메이션), AVIF, HEIC/HEIF
- 100MP 초과 이미지 타일 디코딩 (원본 해상도 확대, 메모리 사용 제한)
- ZIP/CBZ, 7Z/CB7, RAR/CBR 읽기 (압축파일 내부 이미지 탐색, 고체 압축 진행률 표시)
- 이전/다음, 플로팅 썸네일 도크(74px, 기본 숨김, 하단 호버·T로 표시), 슬라이드쇼
- 슬라이드쇼 반복 재생·랜덤 재생 설정 (랜덤은 한 바퀴 무작위 순서)
- 마지막/첫 파일에서 이동 방식을 `첫 파일로 가기` 또는 `아무것도 안 하기`로 선택
- 경계에서 “첫 파일입니다.” / “마지막 파일입니다.” 중앙 알림 표시 (선택)
- 맞춤/100%, 표시 배율 직접 입력, 커서 기준 Ctrl+휠 줌, 드래그 팬, 전체화면
- 이미지를 열 때 표시 크기에 맞춰 창 조정 (기본 켜짐, 작은 이미지는 확대하지 않음 기본 켜짐)
- Tab 이미지 정보 오버레이, F2 이름 바꾸기, Del 삭제(확인/휴지통 설정)
- Enter 리스트뷰 창 (4분할: 폴더 트리 / 큰 미리보기 / 썸네일 목록 / 파일 정보), 다중 선택 삭제·복사·이동
- Ctrl+E 편집 앱으로 열기, Ctrl+C 이미지 복사, F12 다른 이름으로 저장, Ctrl+P 인쇄 대화창
- F6 책갈피 관리, 최근 항목 메뉴
- 이미지 영역 드래그로 창 이동
- 새 폴더 만들기 (툴바 버튼, 우클릭 메뉴, 기본 단축키 Ctrl+Shift+N)
- 우클릭 컨텍스트 메뉴 추가, 메뉴 항목 오른쪽에 단축키 표시 (다크 테마 MenuItem 템플릿)
- 설정에서 편집 앱 선택, 확장자별 기본 앱 연결, 단축키 변경
- 여러 창으로 열기 / 하나의 창으로 열기 선택 (다음 실행부터 적용)
- EXIF orientation, 라이트/다크 테마, High-DPI 대응
- 자동 업데이트 확인(설정 아이콘 점), 종료 시 업데이트 창, 건너뛰기/다시 알림
- 앱 exe에 내장된 updater로 ZIP 다운로드·SHA-256 검증·파일 교체 (배포 폴더는 exe 하나)
- 28px 얇은 커스텀 창 크롬, 파일명·이미지 개수 표시, 우측 컴팩트 툴바, Windows 11 작은 라운드 모서리
- 확장자별 파일 아이콘과 앱 아이콘

> WebP/AVIF/HEIC는 Windows에 설치된 WIC 이미지 확장을 사용합니다. HEIC/HEIF는 Microsoft Store의 **HEIF 이미지 확장**과 **HEVC 비디오 확장**이 필요합니다. 100MP 초과 이미지는 보기용으로 타일 디코딩되며, 다른 이름으로 저장·클립보드 복사는 화면용 미리보기(최대 4096px)로 동작합니다.

## 단축키

| 키 | 동작 |
|---|---|
| ← / →, PageUp / PageDown | 이전 / 다음 |
| 휠 | 이전 / 다음 이미지 |
| Ctrl + 휠 | 커서 기준 확대 / 축소 |
| Home / End | 처음 / 마지막 |
| 0 / 1 | 창에 맞춤 / 100% |
| W | 이미지 크기에 창 맞춤 |
| F3 | 파일 열기 |
| F4 | 현재 이미지 닫기 |
| F5 | 새로 고침 (뷰어: 보기 크기·창 크기·이미지 다시 맞춤, 리스트뷰: 전체 새로고침) |
| F6 | 책갈피 관리 |
| F11 | 전체화면 |
| F12 | 다른 이름으로 저장 |
| Ctrl+P | 선택한 이미지 인쇄(여러 장은 이미지당 1페이지, 인쇄 대화창) |
| S | 슬라이드쇼 시작·중지 |
| T | 썸네일 스트립 고정 표시·숨김 |
| Tab | 이미지 정보 오버레이 표시·숨김 |
| F2 | 파일 이름 바꾸기 |
| Enter | 리스트뷰 열기 |
| Delete | 파일 삭제 (설정에 따름) |
| Ctrl+E | 설정한 편집 앱으로 열기 (리스트뷰에서는 선택한 첫 이미지) |
| Ctrl+C | 현재 이미지를 클립보드로 복사 |
| Ctrl+, | 설정 |
| Ctrl+Shift+N | 새 폴더 만들기 |
| Esc | 창 닫기 |

모든 키보드 단축키는 설정의 **단축키**에서 변경할 수 있습니다.

## 설정

- 설정은 `%LOCALAPPDATA%\WcImageViewer\settings.json`에 저장됩니다. 기존 exe 옆 또는 `%APPDATA%` 설정은 처음 실행 시 자동으로 이전됩니다.
- 최근 항목, 라이트/다크 테마, 썸네일 고정 표시, 슬라이드쇼 간격·반복·랜덤 재생, 기본 표시 배율, 이미지를 열 때 창 맞춤, 작은 이미지 확대 여부, 파일 끝에서 이동 방식과 경계 알림, 삭제 전 확인·휴지통 사용, 편집 앱, 확장자별 파일 연결, 단축키, 여러 창/한 창 열기 방식을 기억합니다.
- 설정 > 업데이트에서 현재 버전, 자동으로 업데이트 확인, 지금 확인, 마지막 확인 시각, 건너뛴 버전(다시 알림)을 관리합니다. 자동 확인은 시작 3초 후 24시간에 한 번 실행됩니다.
- 앱은 이전 창 위치에서 최소 크기(800×600)로 시작합니다.
- 파일 연결은 사용자 계정(HKCU)에 등록하며, Windows 기본 앱 정책에 따라 확인이 필요할 수 있습니다.

## 개발

요구사항: Windows 10/11 x64, .NET 10 SDK 10.0.402

```powershell
dotnet build WcImageViewer.slnx
dotnet test WcImageViewer.slnx
dotnet run --project src/WcImageViewer
```

프로젝트 구조:

```text
src/WcImageViewer/     WPF 앱 (Models, Services, Controls, 창)
tests/                 xUnit 테스트
scripts/publish.ps1    portable/lite 게시 및 zip 생성
scripts/release.ps1    릴리즈 등록 도우미 (제목은 버전만)
docs/PLAN.md           개발 계획과 진행 상태
docs/changelog.md      버전별 변경 내역
docs/build-rules.md    빌드·릴리즈 규칙
```

배포:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/publish.ps1
```

- `build/portable/WcImageViewer.exe`: self-contained 단일 exe (updater 내장)
- `build/lite/WcImageViewer.exe`: .NET 10 Desktop Runtime 필요 (updater 내장)
- updater는 `src/WcImageViewer.Updater/obj/publish`에 .NET Framework 4.8 csc로 컴파일해 앱에 임베드합니다. 배포 폴더에는 파일이 남지 않습니다.
- `build/*.zip`: 릴리즈용 압축 파일 (exe, LICENSE, THIRD-PARTY-NOTICES.md 3개). `build/`와 `*.zip`은 git에 포함되지 않고 릴리즈 자산으로만 배포합니다.

## 라이선스

[MIT License](LICENSE)

서드파티 구성 요소 고지는 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)를 참고하세요.
