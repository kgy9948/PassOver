# ShareNow 설계

어디서나, 어떤 기기에서나 보내고 받기. 받는 쪽에 설치가 없어도 됩니다 (브라우저).

## 구성
| 부분 | 기술 | 하는 일 |
|---|---|---|
| `core/` | .NET 10 라이브러리 | LAN 노드(작은 HTTP 서버 + UDP 찾기), 보내기, 공유 링크, 클립보드 · 텍스트, GitHub Gist 메모 |
| `cli/` | .NET 10 콘솔 → `sharenow` | Windows · Linux(x64/arm64) · macOS. `send` `recv`/`daemon`(Taildrop 처럼 상시 받기) `link` `list` `clip` `memo` |
| `pc/` | .NET 10 WinForms | Windows 앱: 드래그로 보내기, 주변 기기, QR · 링크, 클립보드 동기화, 메모, 블루투스(fsquirt) |
| `android/` | Kotlin | 같은 노드, 공유 시트, QR 스캔, Wi-Fi Direct 그룹(+ WIFI QR) |
| `docs/app/` | 정적 웹 (GitHub Pages) | 설치 없이 인터넷 너머로: WebRTC P2P, 신호는 공개 MQTT 중계(wss://broker.emqx.io:8084 → broker.hivemq.com:8884, 토픽 sharenow/room/<방>)로 종단 암호화(키는 링크 # 뒤에만, ntfy.sh 는 2026-12 브라우저 POST 를 막아 바꿈) · 웹 메모 링크 · Gist 메모 |

## LAN 프로토콜 (포트 TCP 47290, UDP 47291 · 멀티캐스트 239.255.72.91)
- UDP `{"t":"hi"|"here","id","name","os","port","ver"}` — 켜질 때 · 30초마다 알리고, `hi` 에는 `here` 로 답
- `GET /` 브라우저용 페이지 (설치 없는 기기: 받기 · 보내기 · 텍스트)
- `GET /api/info`
- `POST /api/ask` `{from:{id,name},files:[{name,size}],text?}` → 받는 쪽이 수락(최대 60초 대기) → `{ok,token}`
  - `files[].name` 에 `폴더/하위/파일` 처럼 상대 경로를 넣으면(1.1.0~) 받는 쪽이 같은 폴더 구조로 저장 (칸마다 이름 정리, `..` 버림, 16단계까지, 맨 위 폴더가 이미 있으면 `이름 (2)`). 옛 버전은 파일 이름만 씀
- `PUT /api/upload?t=token&i=n` 본문 = 파일. 1.7.0~: `/api/ask` 응답에 `stream:true` 가 있으면 `&n=개수` 로 files[i..i+n-1] 의 바이트를 순서대로 이어 붙여 한 요청에 보냄 (8 MB 미만 파일을 1000개 · 64 MB 까지, 응답 `done`)
- `POST /api/text` `{from,text}` (메시지 · 클립보드)
- `GET /s/{token}` 공유 링크 페이지, `GET /s/{token}/{i}` 파일
- 보내기 (1.3.0~): 기기마다 따로 동시에 (`/api/ask` · `/api/upload` 를 기기마다). Android 는 `SendService`(dataSync 포그라운드 서비스, 공유받은 URI 읽기 권한을 ClipData 로 넘김)가 앱 밖에서도 붙잡고, 다른 앱 공유 메뉴에는 `Known` 이 짝지은 · 최근 기기를 동적 공유 바로가기(`dev:<id>`, shortcuts.xml share-target)로 올림. PC 는 탐색기 '보내기' 에 짝지은 기기마다 `ShareNow · 이름.lnk` (`--send-to <id>`)
- 주소 알리기 (1.4.0~): `/api/info` 와 UDP 알림에 `addrs` ("IP:포트" 목록: 같은 망 · Tailscale · UPnP 바깥 주소). 짝지은 기기의 주소는 저장(PC `peerAddrs`, Android `Known.addrs`)해 같은 Wi-Fi 에 안 보이면 같은 망 → Tailscale → VPN → 인터넷 순으로 `/api/info` 를 찔러 닿는 길을 씀 (`Peer.Via`)
- UPnP (PC · CLI, `upnp` 설정): SSDP 로 IGD 를 찾아 WANIPConnection/WANPPPConnection `AddPortMapping` (1시간, 30분마다 갱신), `upnpPort` 에 열어 둔 포트 저장 → 끄기 · 끝내기 · 제거(`--labs-restore`) 때 `DeletePortMapping`
- Wi-Fi 없이: Android `LocalOnlyHotspot`, Windows `NetworkOperatorTetheringManager`(모바일 핫스팟, 192.168.137.1). 인터넷 P2P 는 Android `P2PActivity` 가 웹 앱을 WebView 로 열고 blob 저장을 JS 다리로 받음
- 주고받은 기록: PC `%APPDATA%\ShareNow\history.json`, Android `files/history.json` (최근 200개)
- 실험실(Labs) 설정: PC · CLI 는 settings.json 의 `"labs": {"lab.이름": true}`, Android 는 SharedPreferences `lab.이름`. 모두 기본 꺼짐
- Tailscale 등 다른 망: 주소(IP · MagicDNS 이름)를 직접 넣으면 같은 프로토콜로 동작
