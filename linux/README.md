# PassOver — 리눅스

파일 · 글 · 폴더를 Windows · Android · 다른 리눅스 기기와 주고받는 창입니다. 주고받는 방식은 다른 판과 같은 코드(`../core`)이고, 명령줄(`passover send …`)도 같은 실행 파일에 들어 있습니다. 관리자 권한은 쓰지 않습니다.

| 받는 파일 | 누구에게 |
|---|---|
| `PassOver-<버전>-linux-x64.AppImage` · `arm64` | 대부분. 실행 권한을 주고 더블 클릭 |
| `.deb` · `.rpm` · `.pkg.tar.zst` | 시스템 꾸러미로 쓰고 싶을 때 |
| `.tar.gz` | 풀어서 바로 (`./passover`) 또는 `./install-user.sh` |

glibc 2.27 이상 (musl 은 안 됨), X11 또는 XWayland.

- **다른 기기가 안 보이면** 방화벽을 보세요. ufw · firewalld 가 켜져 있으면 '받기 · 기기' 에 포트(TCP 47290 · UDP 47291)를 여는 명령이 나옵니다. PassOver 는 보여 주기만 하고 실행하지 않습니다.
- **늘 받기**: 알림 영역이 있는 데스크톱에서는 창을 닫아도 계속 받습니다. 없으면 창을 최소화해 두거나 `passover service install` (systemd 사용자 서비스)을 쓰세요. 서비스가 받고 있으면 창에서는 보내기만 합니다.
- **파일 관리자 메뉴** 'PassOver 로 보내기' 는 켰을 때만 넣고, 끄면 지웁니다 (Nautilus · Nemo · Caja · Dolphin · Thunar · PCManFM).
- **이름**: `회의 10:30?.txt` 처럼 Windows 만 못 쓰는 이름은 그대로 받습니다. USB 처럼 그런 이름을 못 쓰는 디스크에서는 바꿔서 저장합니다. 같은 이름이 있으면 덮어쓰지 않고 (2) 를 붙입니다.
- **실행 권한**은 짝지은 리눅스 · macOS 기기끼리만 함께 갑니다. 다른 권한 · 소유자는 옮기지 않습니다. 폴더 바로가기는 따라가지 않고, 파일 바로가기는 가리키는 파일을 보냅니다.
- **클립보드 함께 쓰기**: 받은 글은 언제나 들어갑니다. Wayland 에서는 데스크톱에 따라 이 창이 앞에 있을 때만 복사한 것을 알 수 있습니다.
- **암호화**: 짝지은 기기끼리는(양쪽 1.12.0 이상) 모두 암호화합니다. 짝짓지 않은 기기 · 브라우저 · 옛 버전과는 암호화하지 않습니다.
- **아직 없는 것**: 핫스팟 · 블루투스 (데스크톱 설정에서), 받을 자리 규칙 · 클라우드 메모의 창 (`passover rule` · `passover memo` 로는 됩니다).

설정: `~/.config/passover` (짝 · 기록, 나만 읽을 수 있음) · `~/.config/PassOver` (화면) · 기록 `~/.local/state/PassOver`.

만들기: `bash NowKit/Linux/build.sh ShareNow` 또는 `dotnet publish linux -c Release -r linux-x64`.

---
**English.** Send files, text and folders to and from Windows, Android and other Linux machines. Same transfer code as the other versions; the `passover` command line is in the same program. No root needed. Needs glibc 2.27+, X11 or XWayland. If other devices don't show up, look at the firewall: the app shows the ufw / firewalld command for TCP 47290 and UDP 47291 but never runs it. Traffic between paired devices is encrypted (1.12.0 or newer on both sides); with unpaired devices, browsers and older versions it is not. Not in this version: hotspot, Bluetooth, and windows for save rules and cloud memos (use `passover rule` and `passover memo`).
