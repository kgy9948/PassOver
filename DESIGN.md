# PassOver 설계

어디서나, 어떤 기기에서나 보내고 받기. 받는 쪽에 설치가 없어도 됩니다 (브라우저).

## 구성
| 부분 | 기술 | 하는 일 |
|---|---|---|
| `core/` | .NET 10 라이브러리 | LAN 노드(작은 HTTP 서버 + UDP 찾기), 보내기, 공유 링크, 클립보드 · 텍스트, GitHub Gist 메모 |
| `cli/` | .NET 10 콘솔 → `passover` | Windows · Linux(x64/arm64) · macOS. `send` `recv`/`daemon`(Taildrop 처럼 상시 받기) `link` `list` `clip` `memo` |
| `pc/` | .NET 10 WinForms | Windows 앱: 드래그로 보내기, 주변 기기, QR · 링크, 클립보드 동기화, 메모, 블루투스(fsquirt) |
| `linux/` | .NET 10 + Avalonia (공용 킷 `linux/Kit`) | 리눅스 앱. `core/*.cs` 와 `cli/PassCli.cs` 를 함께 컴파일해 실행 파일 하나가 창이자 명령줄. 하는 일은 `Hub.cs`, 화면은 `MainWindow.cs` |
| `android/` | Kotlin | 같은 노드, 공유 시트, QR 스캔, Wi-Fi Direct 그룹(+ WIFI QR) |
| `docs/app/` | 정적 웹 (GitHub Pages) | 설치 없이 인터넷 너머로: WebRTC P2P, 신호는 공개 MQTT 중계(wss://broker.emqx.io:8084 → broker.hivemq.com:8884, 토픽 sharenow/room/<방>)로 종단 암호화(키는 링크 # 뒤에만, ntfy.sh 는 2026-12 브라우저 POST 를 막아 바꿈) · 웹 메모 링크 · Gist 메모 |

### 리눅스에서 다른 점
- 받은 이름: Windows 만 못 쓰는 이름(`회의 10:30?.txt` · `CON`)은 그대로 둠. 저장할 디스크가 못 받으면(vfat · exfat · NTFS) 다른 곳과 같은 안전한 이름 (`Node.KeepNames`). Windows 로 보낼 때는 받는 쪽이 바꿈
- `files[].x:true` = 실행 권한이 있던 파일. 짝지은 기기가 보낸 것만, 읽을 수 있는 사람에게만 실행 권한을 붙임. 다른 권한 · 소유자 · 시간은 옮기지 않음
- 폴더 바로가기 · 파이프 · 소켓은 보내지 않고, UTF-8 이 아닌 이름은 열 수 없어 '빠진 것' 으로 알림
- 데몬이 이미 받고 있으면(`/api/local/peers` 가 답하면) 앱은 보내기만 함. 앱이 받고 있으면 데몬은 켜지지 않음
- 방화벽은 바꾸지 않고 명령만 보여 줌. IPv6 를 끈 컴퓨터에서는 IPv4 로만 받음

## LAN 프로토콜 (포트 TCP 47290, UDP 47291 · 멀티캐스트 239.255.72.91)
- UDP `{"t":"hi"|"here","id","name","os","port","ver"}` — 켜질 때 · 30초마다 알리고, `hi` 에는 `here` 로 답
- `GET /` 브라우저용 페이지 (설치 없는 기기: 받기 · 보내기 · 텍스트)
- `GET /api/info`
- 짝지은 기기에 보내기 전 (1.11.2~, `Client.Meet` · Android `Auth.meet`): `/api/info?who&n` 으로 `proof` 를 확인하고, 답에 든 `chal` 을 서명해 `X-PassOver-Auth: 내 id;chal;HMAC-SHA256(짝 열쇠, "passover-auth|chal|내 id")` 로 보냄. `chal` 은 받는 쪽이 물은 주소에 묶어 만든 것으로 30~45분 통함. 맞지 않으면 401 `stale:true` → 한 번 더 확인. `chal` 이 없는 1.11.0~1 에는 확인된 뒤에만 `X-ShareNow-Key`, 증명할 줄 모르는 1.10 까지는 예전처럼 (한 번이라도 증명한 기기는 `proves` 로 적어 두고 옛 버전인 척해도 보내지 않음). 내용은 암호화하지 않으므로 사이에 끼어든 사람이 읽는 것까지 막지는 못함
- 1.11.3~ 의 `can`: `sum` `many` `dirs` `why`
  - `sum`: `/api/upload …&s=1` 이면 파일마다 바이트 뒤에 전체 내용의 SHA-256 (32바이트)이 붙음 (이어 보낼 때도 앞부분까지 넣은 값). 다르면 409 `bad:true` → 보내는 쪽이 `resume` 으로 다시 ask
  - `many`: 한 번에 50000개 · 목록 32 MB 까지. 없는 상대에게는 5000개 · 1 MB 를 넘으면 보내지 않고 알림
  - `dirs`: ask 에 빈 폴더 `["폴더/빈 폴더"]`
  - `why`: `GET /api/why?t=token` → 받는 쪽 탓으로 멈췄으면 `error` (큰 본문을 보내는 중에는 답을 못 읽으므로 끊긴 뒤에 물음)
  - 1 MB 넘는 파일은 받기 시작할 때 `parts.json` 에 적음 (`xid` 가 비면 이어 받지 않고 다음에 켤 때 지움). 같은 묶음의 ask 가 새로 오면 옛 연결을 끊고 이어받음. 90초 동안 조용한 연결은 끊고, 2분 동안 아무 연결도 없는 묶음은 실패로 끝냄
- 설정 · 기록 파일은 `JsonFile` 로: 디스크까지 쓴 뒤 바꿔 끼우고 `.bak` 하나를 남김, 깨지면 `.bak` 에서 읽음. 보내는 중인 묶음은 PC `sending.json`
- POST 는 `application/json` 만. 브라우저가 낯선 이름(Host)으로 부르면 거절 (`Guard.HomeName`)
- 브라우저가 보낸 요청(`Origin` · `Sec-Fetch-Site`)은 이 서버가 내준 페이지에서 온 것만 받음 (1.11.2~, `Guard.OwnPage`). `Access-Control-Allow-Origin` 은 보내지 않음. `/api/local/*` 은 이 PC 안 + 설정 폴더 `local.key` 의 값(`X-PassOver-Local`)이 맞을 때만
- `POST /api/ask` `{from:{id,name},files:[{name,size}],text?}` → 받는 쪽이 수락(최대 60초 대기) → `{ok,token}`
  - `files[].name` 에 `폴더/하위/파일` 처럼 상대 경로를 넣으면(1.1.0~) 받는 쪽이 같은 폴더 구조로 저장 (칸마다 이름 정리, `..` 버림, 16단계까지, 맨 위 폴더가 이미 있으면 `이름 (2)`). 옛 버전은 파일 이름만 씀
- `PUT /api/upload?t=token&i=n` 본문 = 파일. 1.7.0~: `/api/ask` 응답에 `stream:true` 가 있으면 `&n=개수` 로 files[i..i+n-1] 의 바이트를 순서대로 이어 붙여 한 요청에 보냄 (8 MB 미만 파일을 1000개 · 64 MB 까지, 응답 `done`)
- `POST /api/text` `{from,text}` (메시지 · 클립보드)
- `GET /s/{token}` 공유 링크 페이지, `GET /s/{token}/{i}` 파일
- 보내기 (1.3.0~): 기기마다 따로 동시에 (`/api/ask` · `/api/upload` 를 기기마다). Android 는 `SendService`(dataSync 포그라운드 서비스, 공유받은 URI 읽기 권한을 ClipData 로 넘김)가 앱 밖에서도 붙잡고, 다른 앱 공유 메뉴에는 `Known` 이 짝지은 · 최근 기기를 동적 공유 바로가기(`dev:<id>`, shortcuts.xml share-target)로 올림. PC 는 탐색기 '보내기' 에 짝지은 기기마다 `PassOver · 이름.lnk` (`--send-to <id>`)
- 주소 알리기 (1.4.0~): `/api/info` 와 UDP 알림에 `addrs` ("IP:포트" 목록: 같은 망 · Tailscale · UPnP 바깥 주소). 짝지은 기기의 주소는 저장(PC `peerAddrs`, Android `Known.addrs`)해 같은 Wi-Fi 에 안 보이면 같은 망 → Tailscale → VPN → 인터넷 순으로 `/api/info` 를 찔러 닿는 길을 씀 (`Peer.Via`)
- UPnP (PC · CLI, `upnp` 설정): SSDP 로 IGD 를 찾아 WANIPConnection/WANPPPConnection `AddPortMapping` (1시간, 30분마다 갱신), `upnpPort` 에 열어 둔 포트 저장 → 끄기 · 끝내기 · 제거(`--labs-restore`) 때 `DeletePortMapping`
- Wi-Fi 없이: Android `LocalOnlyHotspot`, Windows `NetworkOperatorTetheringManager`(모바일 핫스팟, 192.168.137.1). 인터넷 P2P 는 Android `P2PActivity` 가 웹 앱을 WebView 로 열고 blob 저장을 JS 다리로 받음
- 할 줄 아는 일 (1.11.0~): `/api/info` 와 `/api/ask` 답에 `can:["note","part","proof","pair","recall","delta"]`. 옛 버전은 보내지 않으므로 새 기능을 내놓지 않고 예전처럼 주고받음. Android 는 `pair` · `delta` 없음
  - `proof`: `/api/info?who=<내 id>&n=<임의의 글>` → `proof = HMAC-SHA256(짝 열쇠, "passover-proof|n|상대 id")`. 사람이 보고 있지 않을 때 보내는 것(켜지면 보내기 · 이어 보내기 · 폴더 짝)은 이걸로 확인된 기기에만
  - `note`: ask 에 `xid`(묶음 번호) `title` `note`, `files[].m`(원본이 바뀐 때, ms). 모르는 기기에는 메모를 `/api/text` 로
  - `recall`: `POST /api/recall {from,xid,t,take}` (t = ask 때 받은 token, 짝지은 기기였으면 열쇠도) → `taken opened changed gone` · `off` · `late`(하루 지남). 받는 쪽 장부 `got.json` 에 적힌, 크기 · 때가 그대로이고 PassOver 로 열지 않은 파일만 지움
  - `part`: 짝지은 기기의 1 MB 넘게 받은 조각은 남김(`parts.json`, 사흘). 다시 ask(`resume:true`, 같은 `xid`) 하면 `have:{"i":{"o":받은 바이트,"c":끝 1 MB 의 SHA-256}|{"d":true}}` → 내용이 같으면 `/api/upload …&o=` 로 뒤만. 취소하면 `POST /api/drop {from,xid}`
  - `pair`: `/api/pf/ask list get put del done`. 경로는 `SafePath` 로 검사해 이상하면 거절(고쳐 쓰지 않음), 바로가기 폴더는 따라가지 않음, `was` 확인값이 지금 파일과 다르면 409. 상태 `pairs.json`, 마지막으로 맞춘 내용 `pair-<id>.json`
  - `delta` (실험실): `GET /api/blocks?t&i` 옛 파일의 조각 확인값 → `PUT /api/patch?t&i&h=<전체 SHA-256>` 달라진 곳. 안 맞으면 버리고 보통 방법으로
- 1.12.0~ 의 `can`: `lock` `pake` `same` `into` `via` `keep`. 옛 버전에는 나가지 않고, 옛 버전과는 예전 그대로
  - `lock` (`core/Tunnel.cs` · `Tunnel.kt`): `GET /api/lock?who=<내 id>&e=<P-256 공개 열쇠 65바이트 b64url>` → `{e, m}`. 열쇠 = HMAC(짝 열쇠, ECDH x || SHA-256("passover-lock-1|보낸 id|받은 id|e|e")) 에서 `to server` · `to client` · `server`(= m, 받는 쪽의 증명). 그 뒤 같은 연결은 [길이 4][AES-256-GCM 암호문][표 16] 조각이고(번호 = nonce, 길이 = AAD, 조각은 128 KB 까지), 그 안에서 여느 HTTP 요청 하나가 오감. 보낸 쪽은 첫 조각이 풀리는 것으로 확인됨. 짝지은 기기와의 모든 요청(ask · upload · text · pf …)에 쓰고 `X-PassOver-Auth` 는 붙이지 않음. 한 번이라도 잠근 기기(`locks`)가 잠글 줄 모른다고 하면 보내지 않음. 조각이 풀리지 않으면 답 없이 끊고, 보내는 쪽이 이어 보냄. `/api/info` 확인만은 잠그지 않음
  - `pake`: `POST /api/pair2 {from,sid,y}` → `{y}` → `{sid,c}` → `{m,name}`. CPace (P-256, x 좌표만): 점 = SHA-256("passover-pake-1|PIN|sid|보낸 id|받은 id|i") 가운데 처음 곡선에 드는 x (늘 40번 셈함), `y` = x(비밀 · 점). 보낸 쪽이 먼저 확인표를 내고, 틀리면 받는 쪽이 셈 (다섯 번에 10분). 짝 열쇠는 나누는 것이 아니라 양쪽에서 나옴 → `fresh`. 옛 버전과는 `/api/pair` 그대로
  - `same` `into`: `POST /api/same {from,files:[[이름,크기]]}` → `{have:{"번호":[SHA-256…]},next}`. 저장할 자리의 같은 이름("이름 (2)" 포함) · 같은 크기 파일만 셈하고, 견주는 것은 보내는 쪽. 남은 것을 `ask` `into:true` 로 보내면 같은 이름의 맨 위 폴더 안에 더함 (덮어쓰지 않음)
  - `keep` `via` (`core/Keeper.cs`): `POST /api/keep/to {ids}` → 맡는 쪽과도 짝지은 것만. `ask` 에 `for:{id,name}` → 저장 폴더의 `.passover-kept/<묶음>/000000…` 에 번호 이름으로 두고 `kept.json` 에 적음 (7일 · 모두 20 GB · 빈 공간 2 GB 는 남김). 받을 기기가 열쇠로 확인되면 `via:{name}` 을 붙여 보내고 지움, 맡긴 쪽에 `/api/keep/news {xid,state,to}`. `/api/keep/back` 으로 물림. Android 는 맡기기만 하고 맡지는 않음
- 짝지은 기기에만 보이기 (`hidden`): UDP 는 짝지은 기기가 있던 같은 망의 주소에만(이름 대신 "PassOver", `hid`), `/api/info` 는 `who` 가 짝일 때만, 첫 화면 · ask · text 는 403. PIN 을 띄운 동안과 `/s/` 링크는 열림
- 낯선 기기 막이: 연결은 주소마다 64개 · 모두 400개 (폰 32 · 120), JSON 본문은 30초 + 크기만큼, 글은 1 MB · 10분에 30번, 세 번 거절하면 10분 동안 묻지 않음, 이름 · 번호의 제어 문자를 뺌
- 켜지면 보내기: PC `waiting.json`, Android `files/waiting.json`. 원본의 크기 · 때를 적어 두고 다르면 멈춤
- 시험: `tests/CoreTests` 에서 `dotnet run` (127.0.0.1 · 임시 폴더만), `android` 에서 `gradlew testReleaseUnitTest`
- 주고받은 기록: PC `%APPDATA%\PassOver\history.json`, Android `files/history.json` (최근 200개)
- 실험실(Labs) 설정: PC · CLI 는 settings.json 의 `"labs": {"lab.이름": true}`, Android 는 SharedPreferences `lab.이름`. 모두 기본 꺼짐
- Tailscale 등 다른 망: 주소(IP · MagicDNS 이름)를 직접 넣으면 같은 프로토콜로 동작
