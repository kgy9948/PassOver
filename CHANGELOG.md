# 변경 기록 · Changelog

## 1.1.0 — 2026-12-18
- 폴더째 보내기: 받는 쪽에 같은 폴더 구조로 저장 (Windows · Android · 명령줄. Windows · 명령줄은 같은 이름의 폴더가 있으면 '이름 (2)')
- 보내는 중 취소: Windows '주고받은 기록'과 Android 보내기 화면에 '취소' 버튼
- 속도 · 남은 시간: 보내기 · 받기 모두 MB/s 와 남은 시간을 보여 줌
- Windows: '보낼 것'에 글 · 링크 칸 — 기기를 누르면 파일과 함께 글도 보냄 (글만 보내도 됨, QR · 링크로도)
- Android: 빠른 설정 타일 'ShareNow 받기' 로 알림창에서 받기 켜기 · 끄기, '폴더' 버튼으로 폴더 고르기
- 실험실 (새 페이지 · 모두 기본 꺼짐): 🧪 여러 파일을 zip 하나로 보내기 (Windows) · 🧪 보내기 속도 제한 초당 5 MB · 🧪 보낸 기기별 폴더에 받기 · 🧪 짝지은 기기가 보낸 링크 바로 열기 (켤 때 한 번 더 확인)
- 고침: 받다가 끊긴 전송이 '받는 중'으로 남던 문제 → '실패'로 표시, 사이드 메뉴의 '&' 글자가 밑줄로 보이던 문제

---

## 1.1.0 — 2026-12-18
- Send whole folders: the other side saves them with the same folder structure (Windows, Android and the CLI; on Windows and the CLI an existing folder name becomes 'name (2)')
- Cancel while sending: a Cancel button in the Windows history and on the Android send screen
- Speed and time left for both sending and receiving
- Windows: a text/link box under 'What to send' — clicking a device sends the text along with any files (text alone works too, also as a QR link)
- Android: a 'ShareNow receive' Quick Settings tile to turn receiving on or off, and a Folder button to pick a whole folder
- Labs (new page, everything off by default): 🧪 send many files as one zip (Windows) · 🧪 limit send speed to 5 MB/s · 🧪 receive into a folder per device · 🧪 open links from paired devices right away (asks once more when turned on)
- Fixed: a transfer cut off midway stayed 'receiving' (now shows as failed); '&' in the side menu showed as an underline

## 1.0.1 — 2026-12-16
- Windows 앱 영어 화면 · '테마' 페이지에서 언어 고르기 (자동 · 한국어 · English), 트레이 메뉴도 함께 바뀜
- Windows app in English, with a language picker on the Theme page (auto, Korean, English); the tray menu follows
- 메모 페이지: 저장된 메모 목록과 쓰기 칸에 이름 / Memo page: the saved list and the editor are labelled
- Android: 꺼진 스위치가 잘 보이게, 메모 · 설정의 버튼 줄이 화면 밖으로 나가지 않고 줄바꿈 / off switches are visible, and button rows on Memos and Settings wrap instead of running off screen

## 1.0.0 — 2026-12-16
- 첫 공개. Windows 앱 · Android 앱 · ShareNow 웹 · sharenow 명령줄 (Windows · Linux · macOS)
- First release: Windows app, Android app, ShareNow Web and the sharenow CLI (Windows, Linux, macOS)
- 같은 Wi-Fi 자동 찾기 · 묻고 받기 · PIN 짝짓기 · QR / 링크 · 브라우저 업로드 · WebRTC (인터넷 너머) · Wi-Fi 다이렉트 · 블루투스 · 클립보드 · GitHub Gist 메모 · 웹 메모 링크
- Nearby discovery, ask-before-receive, PIN pairing, QR/link shares, browser upload, WebRTC across the internet, Wi-Fi Direct, Bluetooth, shared clipboard, Gist memos, web memo links
