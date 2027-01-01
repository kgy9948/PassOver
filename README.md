# PassOver

(옛 이름: ShareNow · formerly ShareNow)

**어떤 기기든, 앱이 없어도 바로.** 파일 · 글 · 클립보드를 PC · 폰 · 태블릿 · Linux 로 주고받습니다.
**Any device, no app needed.** Send files, text and your clipboard between PCs, phones, tablets and Linux.

🌐 사이트 · Site: https://kgy9948.github.io/PassOver/ · 웹 앱 · Web app: https://kgy9948.github.io/PassOver/app/

| 상황 · Situation | 방법 · How |
|---|---|
| 같은 Wi-Fi · Same Wi-Fi | 앱 · CLI 끼리 바로 (가장 빠름) · app to app, fastest |
| 상대에게 앱이 없음 · No app on the other side | QR · 링크 → 브라우저로 받기 / 올리기 · QR or link, download or upload in a browser |
| 다른 망 · Different networks | PassOver 웹: 브라우저끼리 직접 (WebRTC, 신호는 링크 속 열쇠로 암호화) · browser to browser, signal encrypted with the key in the link · Tailscale 주소 · address |
| 공유기 없음 · No router | Android Wi-Fi 다이렉트 (로컬 핫스팟 + Wi-Fi QR) · 블루투스 · Bluetooth |

- 클립보드 주고받기 (짝지은 기기) · Shared clipboard between paired devices
- 클라우드 메모: 내 GitHub 비밀 Gist · 웹 메모 링크 (서버 없이 링크 안에) · Cloud memos in your private Gist, or a web memo link with no server
- 파일마다 내용이 똑같이 도착했는지 확인하고, 다르면 다시 보냄 (양쪽 1.11.3 이상) · Every file is checked on arrival and sent again if it differs (1.11.3 or newer on both sides)
- 폴더째 보내면 받는 쪽에 같은 폴더 구조로 · 보내는 중 취소 · 속도 · 남은 시간 · Send whole folders (same structure on the other side), cancel, speed and time left
- 폰도 PC 처럼: 뒤에서 끝까지 보내기 (알림에 진행률) · 여러 기기에 한 번에 · 공유 메뉴에서 기기 바로 고르기 · 주고받은 기록 · Phone sends like the PC: keeps going in the background, several devices at once, pick a device right in the Share menu, saved history
- 받는 쪽에 Wi-Fi 가 없어도: 폰 · PC 핫스팟 한 번에, 인터넷 너머 P2P (앱 안), 짝지은 기기는 같은 망 → Tailscale → VPN → 인터넷 순으로 알아서, UPnP 포트 자동 열기 (선택) · No Wi-Fi on the other side? Phone or PC hotspot in one tap, P2P over the internet inside the app, paired devices find the way (LAN → Tailscale → VPN → internet), optional UPnP port opening
- 보낸 것 거두기 (상대가 아직 열지 않은 파일만, 하루 안에) · 묶음 이름과 메모 · 꺼져 있는 기기에는 켜지면 보내기 · 끊기면 다른 길로 받은 데부터 이어서 · Take back files the other side has not opened yet (within a day), a name and note for a bundle, send when a device comes on, continue over another way after a drop
- **맡기기**: 받을 기기가 꺼져 있으면, 늘 켜 두는 다른 내 기기(PC · 리눅스 · 명령줄)에 맡기고 이쪽은 꺼도 됩니다. 그 기기가 켜지면 전해 주고 지웁니다 (셋이 서로 짝지은 사이) · **Leave it with another device**: if the receiver is off, an always-on device of yours (PC, Linux, command line) takes the files and hands them over when it comes on, so you can switch yours off (all three paired with each other)
- 이미 있는 것은 빼고 보내기: 내용까지 견줘 새 것만 · Send only what is missing: contents are compared, identical files are left out
- 받을 자리 규칙: 종류 · 보낸 기기에 따라 폴더와 이름을 정함 · Save rules: folder and name by kind of file or sender
- 폴더 짝 (PC · 명령줄): 두 PC 의 폴더를 똑같이, 미리 보고 맞춤 · 지운 것은 보관함에 · Folder pairs (PC, command line): keep a folder the same on two PCs, preview first, removed files stay in a bin
- Android 빠른 설정 타일로 받기 켜기 · 끄기 · Android Quick Settings tile to turn receiving on or off
- 실험실 (Labs): 시험 중인 기능, 기본 꺼짐 · experimental features, off by default
- 모르는 기기는 먼저 묻고, PIN 으로 짝지은 기기만 바로 받기 · 짝지은 기기는 열쇠로 확인한 뒤에만 보냄 · Unknown devices must be accepted; only PIN-paired devices skip the question, and they are confirmed by their key before anything is sent
- 짝지은 기기끼리는 모두 암호화 (양쪽 1.12.0 이상): 전송마다 새 열쇠(ECDH P-256 + AES-256-GCM), 짝지을 때 PIN 도 열쇠도 망에 내보내지 않음 · Everything between paired devices is encrypted (1.12.0 or newer on both sides): a fresh key for each connection (ECDH P-256 + AES-256-GCM), and neither the PIN nor the key travels while pairing
- 짝짓지 않은 기기 · 브라우저 · 옛 버전과는 암호화하지 않습니다. 믿을 수 없는 Wi-Fi 에서는 '짝지은 기기에만 보이기' 를 켜세요 · Not encrypted with unpaired devices, browsers or older versions; on a network you don't trust, switch on 'Visible to paired devices only'

## 받기 · Download
[Releases](https://github.com/kgy9948/PassOver/releases/latest)

- Windows 10 · 11: `PassOver-<ver>-Setup.exe` · `PassOver-<ver>-Portable.zip`
- Android 10+: `PassOver-<ver>.apk`
- 명령줄 · CLI: Windows 설치 폴더의 `passover-cli.exe` 또는 / or `passover-<ver>-win-x64.exe`
- Linux 앱 · app: `PassOver-<ver>-linux-<x64|arm64>.AppImage` · `.deb` · `.rpm` · `.pkg.tar.zst` · `.tar.gz` ([linux/README.md](linux/README.md))
- 명령줄만 · command line only: `passover-<ver>-linux-x64` · `linux-arm64` · `osx-arm64`
- iPhone · 그 밖 / others: 설치 없이 웹 · QR · 링크 / nothing to install

## CLI
```
passover send 사진.jpg --to 내PC        # 주변 기기 · 주소 · 짝지은 기기
passover text "안녕" --to 폰
passover link 문서.pdf                   # QR · 링크 (앱 없는 기기)
passover send 사진.jpg --to 폰 --title "여름 여행" --note "바다만 골랐어요"   # 묶음 이름 · 메모
passover send 큰파일.zip --to 노트북 --wait   # 켜질 때까지 기다렸다 보내기
passover send ~/사진 --to 노트북 --new    # 이미 있는 것은 빼고
passover send 영상.mp4 --to 폰 --leave-with 거실PC   # 꺼진 폰 대신 거실PC 에 맡기기 (거실PC: passover config keep on)
passover recall                          # 마지막에 보낸 것 거두기
passover rule add --kind image --dir ~/Pictures --name "{년}/{이름}"   # 받을 자리 규칙
passover folder add ~/work --to 노트북   # 폴더 짝 (folder look | sync)
passover recv | daemon                   # 받기 (한 번 / 계속)
passover pin | pair <주소>               # 짝짓기
passover service install                 # Linux: systemd 사용자 서비스로 늘 받기
passover memo list | add | rm            # GitHub Gist 메모 (passover memo token <토큰>)
```

## 구성 · Layout
`core/` 공용 (.NET 10) · `cli/` passover · `pc/` Windows 앱 · `linux/` 리눅스 앱 · `android/` Android 앱 · `docs/` 사이트와 웹 앱 — 자세한 프로토콜은 [DESIGN.md](DESIGN.md).

## 라이선스 · License
MIT · NAMU.LABS · AI(Claude Code)로 만들었습니다 · Made with AI (Claude Code).
Android 안내 문장 · notice text: [FreeDroidWarn](https://github.com/woheller69/FreeDroidWarn) — woheller69, Apache License 2.0 (text and links) · QR: [QRCoder](https://github.com/codebude/QRCoder) (MIT) · [qrcode-generator](https://github.com/kazuhikoarase/qrcode-generator) (MIT) · [QR Code generator library](https://github.com/nayuki/QR-Code-generator) (MIT).
