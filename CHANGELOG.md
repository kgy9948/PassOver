# 변경 기록 · Changelog


## 1.12.1

새 앱 아이콘을 적용했습니다. 기기별 표시와 설치 동작은 추가 확인이 필요합니다.

---

Updated app artwork. Installation and device-specific behavior need further verification.

## 1.12.0 (2027-01-01) — 짝지은 기기끼리 암호화 · 꺼진 기기에는 맡기기 · Encrypted, and left with a friend
- **짝지은 기기끼리 주고받는 것을 모두 암호화합니다.** 파일 · 이름 · 글 · 클립보드 · 폴더 짝까지, 같은 Wi-Fi 의 다른 사람이 볼 수 없습니다. 양쪽이 1.12.0 이상이면 저절로 됩니다 (Windows · Android · 리눅스 · 명령줄). 기기 목록에 '암호화' 라고 나옵니다.
- **짝지을 때 PIN 도 열쇠도 내보내지 않습니다.** 예전에는 짝짓는 순간을 엿본 사람이 열쇠를 가질 수 있었습니다. 전에 짝지은 기기는 한 번 끊고 다시 짝지으면 새 열쇠를 씁니다.
- **맡기기: 두 기기가 함께 켜져 있지 않아도 됩니다.** 꺼져 있는 기기를 고르면, 지금 켜져 있는 다른 내 PC 에 맡길 수 있습니다. 그 PC 가 들고 있다가 받을 기기가 켜지면 전해 주고 지웁니다. 맡긴 쪽은 꺼도 되고, 전해지면 알려 드립니다. 맡아 줄 PC 에서 '받기 · 기기 › 맡아 주기' 를 켜 두세요 (셋이 서로 짝지은 사이, 7일 · 20 GB 까지). 폰은 맡기기만 됩니다.
- **이미 있는 것은 빼고 보내기.** 켜 두면 상대에게 똑같은 파일이 있는지 내용까지 견줘 새 것만 보내고, 같은 이름의 폴더 안에 더합니다. 있던 파일은 덮어쓰지 않습니다.
- **짝지은 기기에만 보이기.** 카페 · 학교 Wi-Fi 에서 모르는 기기의 목록에 나오지 않고, 그쪽에서 오는 것은 묻지도 않고 거절합니다.
- **기록에서 찾기 · 더 보기.** 15개만 보이던 기록을 200개까지 보고, 이름 · 기기 · 글로 찾습니다.
- **Windows 업데이트가 받은 파일이 진짜인지 확인합니다.** 릴리스에 적힌 확인값(SHA-256)과 다르거나 확인할 수 없으면 설치하지 않습니다. 30초 동안 아무것도 오지 않으면 멈추고 알려 줍니다.
- 낯선 기기가 괴롭히지 못하게: 연결이나 긴 글을 쏟아부어 메모리를 채울 수 있던 것, 거절해도 받기 창을 계속 띄울 수 있던 것, 이름에 이상한 글자를 넣어 명령줄 화면을 어지럽힐 수 있던 것을 막았습니다. 짝지은 기기와 이름만 같은 기기는 받기 창에서 알려 줍니다.
- 작은 파일이 많을 때 받는 속도가 빨라졌습니다 (이 PC 안에서 3000개: 4.8초 → 3.4초). 큰 파일은 암호화하면서도 예전만큼 빠릅니다.
- Windows: 어두운 테마에서 화면 오른쪽의 흰 굴림 막대를 고쳤습니다.
- 명령줄: `send --new` · `send --leave-with` · `kept` · `config hidden | keep | new`.
- 옛 버전과도 예전처럼 주고받습니다. 다만 암호화하지 않고, 새 기능은 나오지 않습니다.

---
- **Everything between paired devices is encrypted.** Files, their names, text, clipboard and folder pairs can't be seen by others on the same Wi-Fi. It happens by itself when both sides have 1.12.0 or newer (Windows, Android, Linux, command line). The device list says 'Encrypted'.
- **Pairing no longer sends the PIN or the key.** Somebody listening at that moment could get the key before. Unpair and pair again once to give older pairings a fresh key.
- **Leave it with another device: the two don't have to be on together.** Pick a device that is off, and you can leave the files with another PC of yours that is on. It hands them over when the receiver comes on, then deletes them. You can switch yours off and are told once it arrived. On the PC that should help, switch on 'Receive · Devices › Keep things for others' (all three paired with each other, up to 7 days and 20 GB). Phones can leave things, but don't keep them.
- **Leave out what is already there.** When switched on, contents are compared and only new files go, added to the folder of the same name. Nothing is overwritten.
- **Visible to paired devices only.** On café or school Wi-Fi, unknown devices don't see yours, and what they send is refused without asking.
- **Find in the history, show more.** See up to 200 entries instead of 15, and search by name, device or text.
- **The Windows updater checks that the download is the real one.** If it doesn't match the release's SHA-256, or that can't be confirmed, nothing is installed. It also stops and says so if nothing arrives for 30 seconds.
- Strangers can no longer fill the memory with connections or long texts, keep opening the incoming window after you declined, or disturb the command line with odd characters in a name. The incoming window warns if an unpaired device has the same name as a paired one.
- Many small files arrive faster (3000 files inside one PC: 4.8 s → 3.4 s). Big files are as fast as before, now encrypted.
- Windows: fixed the white scroll bar at the right edge in the dark theme.
- Command line: `send --new`, `send --leave-with`, `kept`, `config hidden | keep | new`.
- Older versions work as before, but without encryption and without the new functions.

## 1.11.4-2 (리눅스 파일만 다시 · Linux files only, 2026-12-27)
- **켤 때 나오는 로고에 흰 줄이 뒤엉켜 보이던 것을 고쳤습니다**
- **KDE Plasma 의 작업 표시줄과 앱 메뉴에 아이콘이 비어 보이던 것을 고쳤습니다.** 한 번 켜면 이미 있던 메뉴 항목도 고쳐집니다
- 글자 칸에 커서가 있는 동안 CPU 를 2% 쯤 쓰던 것을 고쳤습니다. 한글 입력기(ibus · fcitx)를 데스크톱이 알려 주지 않아도 찾습니다
- 1.11.4 의 리눅스 파일을 바꿔 올린 것이라 먼저 받은 것은 스스로 알아채지 못합니다. 새 NowDock L 이 업데이트로 보여 주고, 아니면 한 번 직접 받아 주세요. rpm 은 `sudo dnf install ./파일.rpm`

---
- **The logo at start is no longer a tangle of white lines**
- **The icon no longer stays empty in the KDE Plasma task bar and app menu.** Opening the app once also repairs the existing menu entry
- A window with the cursor in a text box no longer uses about 2% CPU. The input method (ibus, fcitx) is found even if the desktop does not announce it
- The Linux files of 1.11.4 were replaced, which an earlier download cannot notice. The new NowDock L shows it as an update; otherwise please download it once. For the rpm: `sudo dnf install ./file.rpm`

## 1.11.4 (2026-12-27) — 클립보드 내용이 기록에 남던 것 · Clipboard text in the history
- **함께 쓰는 클립보드의 글이 기록에 남던 것을 고쳤습니다.** 보내는 쪽만 '클립보드 함께 쓰기' 를 켜 두었으면, 받은 쪽의 기록 · 알림 · 데몬 기록에 복사한 글이 내용째 남았습니다 (Windows · 명령줄 · 리눅스). 이제 글자 수만 남습니다.
- **옛 기록을 정리합니다.** 1.11.2 까지 클립보드 글로 적힌 기록은 업데이트한 뒤 처음 켤 때 내용을 지웁니다 (Windows · Android). 받는 쪽이 클립보드를 꺼 두어 보통 '받은 글' 로 적힌 것은 직접 보낸 글과 가려낼 수 없어 그대로 둡니다. 걱정되면 기록 아래의 **기록 지우기**를 누르세요. 리눅스 데몬의 옛 기록은 systemd 저널에 있습니다 (`journalctl --user -u passover`).
- **'기록 지우기' 가 예비 사본까지 지웁니다.** 지운 기록이 `history.json.bak` 에 한 번 더 남아 있었습니다 (Windows · 리눅스).
- '모든 기기에서 묻지 않고 받기' 를 켰는데도 짝짓지 않은 기기에서 여섯 묶음 넘게 한꺼번에 오면 거절하던 것을 고쳤습니다.
- 명령줄: Windows 에서 명령마다 몇 초씩 기다리던 것을 줄였습니다.
- 리눅스: 영어 화면의 알림에서 한글 파일 · 기기 이름의 낱말이 영어로 바뀌던 것을 고쳤습니다. 글 칸에 커서가 있는 동안 쉬지 않고 배터리를 쓰던 것도 고쳤습니다.

---
- **Text from a shared clipboard no longer ends up in the history.** If only the sending device had 'Share the clipboard' on, the receiver kept the copied text in its history, notifications and daemon log (Windows, command line, Linux). Now only the number of characters is kept.
- **Old entries are cleaned.** Entries that 1.11.2 and older marked as clipboard text lose their contents the first time you open the new version (Windows, Android). Text that arrived while sharing was off on the receiver was saved like any other received text and can't be told apart, so it stays. If that worries you, press **Clear history** below the list. Old output of the Linux daemon is in the systemd journal (`journalctl --user -u passover`).
- **'Clear history' also deletes the spare copy.** The cleared entries were still in `history.json.bak` (Windows, Linux).
- With 'Accept from everyone' on, more than five transfers at once from unpaired devices are no longer refused.
- Command line: commands on Windows no longer wait a few seconds each time.
- Linux: words inside Korean file and device names are no longer translated in notifications on the English screen. The app no longer keeps using battery while the cursor is in a text box.

## 1.11.3 (2026-12-26) — 온전히 도착했는지 확인 · Checked on arrival
- **받은 파일이 보낸 것과 똑같은지 확인합니다.** 양쪽이 1.11.3 이상이면 파일마다 내용을 맞춰 보고, 다르면 버리고 다시 보냅니다. 보내는 사이 원본이 바뀌면 멈추고 알려 줍니다 (Windows · Android · 명령줄).
- **큰 폴더가 잘리지 않습니다.** 파일이 5000개를 넘는 폴더는 앞의 5000개만 가고도 '보냄' 이라고 했습니다. 이제 5만 개까지 모두 가고, 열 수 없어 빠진 폴더가 있으면 알려 줍니다. 상대가 옛 버전이라 다 받지 못하면 보내기 전에 말해 줍니다. 빈 폴더도 갑니다.
- **받던 데부터 제대로 이어집니다.** 받는 쪽 앱이나 PC 가 꺼졌거나 Wi-Fi 가 말없이 끊기면 처음부터 다시 받고 조각 파일이 남던 문제를 고쳤습니다. 보내는 중에 PassOver 가 꺼졌으면 기록에 남고, 거기서 이어 보낼 수 있습니다 (Windows).
- **왜 안 됐는지 알려 줍니다.** 공간 부족이나 다른 프로그램이 쓰는 파일도 '연결이 끊겼다' 며 2분을 기다리게 했습니다. 이제 바로 까닭이 나옵니다. '받는 중' 이 영원히 남지도 않습니다.
- **설정이 사라지지 않습니다.** 설정 파일이 깨지면 바로 전에 저장한 것으로 이어 갑니다 (Windows · 명령줄).
- **쓰던 글이 남습니다.** 못 보낸 글, 저장하지 않은 메모는 창을 닫거나 테마가 바뀌거나 폰을 돌려도 그대로 있습니다. 메모 목록도 화면을 열면 바로 불러옵니다.
- **클립보드 내용을 남기지 않습니다.** 함께 쓰는 클립보드 글은 기록과 알림에 내용이 나오지 않습니다. 비밀번호 관리 프로그램이 감춰 달라고 표시한 글은 보내지 않습니다 (Windows).
- Windows: 배율이 다른 모니터에서 글자와 버튼이 겹치던 것, 주고받는 동안 '취소' 가 안 눌리던 때가 있던 것, 어두운 테마의 흰 칸과 흰 굴림 막대를 고쳤습니다. 받기 창이 치던 키보드를 뺏지 않습니다. 주고받는 중에 끝내려 하면 먼저 묻습니다.
- Android: 주고받는 동안에는 화면을 꺼도 폰이 잠들지 않게 했습니다. 키보드가 입력 칸과 버튼을 가리지 않고, 확인 키로도 저장됩니다. 여럿이 한꺼번에 보내면 차례로 묻습니다. 읽을 수 없는 파일은 조용히 빼지 않고 알려 줍니다.
- Android: 앱을 켜면 Google 의 'Android 개발자 확인' 안내가 나옵니다. 이번만 닫기, 다음 업데이트까지 닫기, 평생 보지 않기 가운데 고를 수 있고 설정에서 다시 볼 수 있습니다.
- 명령줄: 켜져 있는 앱이 `config name` · `add-peer` 를 되돌리던 것을 고쳤습니다. 데몬 기록에 클립보드 내용을 남기지 않습니다.
- **리눅스 앱이 나왔습니다 (첫 버전).** 창에서 끌어다 놓아 보내고 받습니다. AppImage · deb · rpm · pacman · tar.gz, x64 와 arm64. Windows · Android 와 그대로 주고받고, 명령줄 `passover` 도 같은 꾸러미에 들어 있습니다. 자세한 것은 [linux/README.md](linux/README.md).

---
- **Every file is checked on arrival.** With 1.11.3 or newer on both sides, the contents are compared; a file that differs is thrown away and sent again. If the original changes while it is being sent, PassOver stops and says so (Windows, Android, command line).
- **Big folders are no longer cut short.** From a folder with more than 5000 files only the first 5000 went, and it still said 'Sent'. Now up to 50,000 files go, and you are told if a folder could not be opened. If the other side has an older version that can't take them all, you hear it before anything is sent. Empty folders go too.
- **Transfers really continue where they stopped.** If the receiving app or PC was closed, or the Wi-Fi went silent, everything started over and pieces were left behind. If PassOver is closed while sending, the history shows it and you can continue from there (Windows).
- **You are told why.** A full disk or a file in use used to look like a lost connection for two minutes. Now the reason appears right away, and nothing stays at 'Receiving' forever.
- **Settings don't disappear.** If the settings file is damaged, PassOver goes on with the last saved copy (Windows, command line).
- **What you typed stays.** Text that could not be sent and memos you had not saved survive closing the window, a theme change and turning the phone. The memo list now loads when you open the page.
- **Clipboard contents are not kept.** Text from the shared clipboard no longer appears in the history or in notifications. Text that a password manager marks as private is not shared (Windows).
- Windows: fixed text overlapping buttons on a monitor with another scale, 'Cancel' sometimes not reacting during a transfer, and white boxes and scroll bars in the dark theme. The incoming window no longer takes the keyboard while you type. Quitting during a transfer asks first.
- Android: the phone stays awake during a transfer even with the screen off. The keyboard no longer covers fields and buttons, and its OK key saves. If several devices ask at once, you are asked one after the other. Files that can't be read are reported instead of silently left out.
- Android: opening the app shows a notice about Google's Android developer verification. Close it once, until the next update, or for good; Settings can show it again.
- Command line: a running app no longer puts `config name` and `add-peer` back. The daemon's log no longer contains clipboard text.
- **There is a Linux app now (first version).** Drag, drop, send and receive in a window. AppImage, deb, rpm, pacman and tar.gz, for x64 and arm64. It works with Windows and Android as they are, and the `passover` command line is in the same package. Details: [linux/README.md](linux/README.md).

## 1.11.2 (2026-12-26) — 중요한 보안 고침 · Important security fix
- **꼭 업데이트하세요.** PassOver 를 켜 둔 PC 에서 나쁜 웹 페이지를 열면, 그 페이지가 허락 없이 이 PC 와 짝을 맺을 수 있던 문제를 고쳤습니다 (Windows · 명령줄). 이제 다른 웹 사이트에서 온 요청은 모두 거절합니다 (Android 도).
- **짝지은 기기를 한 번 확인해 주세요.** 업데이트한 뒤 짝지은 기기 목록을 한 번 보여 줍니다. 모르는 기기가 있으면 짝을 끊으세요. 지금 쓰는 짝은 그대로 이어집니다.
- **짝지은 기기인지 확인한 뒤에만 보냅니다.** 같은 망의 다른 기기가 짝지은 기기인 척하면 글 · 파일 · 함께 쓰는 클립보드가 그 기기로 갈 수 있었습니다. 이제 열쇠로 확인되지 않으면 보내지 않고 알려 줍니다. 1.11.2 끼리는 짝 열쇠 자체를 보내지 않습니다.
- 1.10 까지의 옛 버전은 이 확인을 할 줄 모릅니다. 지금처럼 주고받을 수는 있지만 안전하지 않으니, 짝지은 기기를 모두 업데이트하세요.
- 명령줄에서 짝을 끊거나 설정을 바꾸면 켜져 있는 PassOver 에 바로 알려집니다. 전에는 알리기 전에 끝날 수 있었습니다.
- Android: 다른 앱이 공유 메뉴를 통해 PassOver 자신의 파일을 보내게 할 수 없습니다.

---
- **Please update.** On a PC with PassOver running, a malicious web page opened in the browser could pair itself with that PC without permission (Windows, command line). Requests from other web sites are now refused, on Android too.
- **Please look through your paired devices once.** After the update PassOver shows the list once. Unpair any device you don't recognise. Your existing pairings keep working.
- **Paired devices are confirmed before anything is sent.** Another device on the same network could pose as a paired one and receive text, files and the shared clipboard. If a device can't be confirmed by its key, nothing is sent and you are told. Between devices with 1.11.2 the pairing key itself is never sent.
- Versions up to 1.10 can't be confirmed this way. They keep working as before, but not safely, so please update every paired device.
- Unpairing or changing a setting from the command line now reaches a running PassOver right away. Before, the command could end too early.
- Android: other apps can no longer make PassOver send its own files through the share menu.

## 1.11.1 (2026-12-25) — 업데이트 고침 · Update fix
- 앱 안에서 업데이트하면 지금 쓰는 PassOver 가 그 자리에서 바뀝니다. 모든 사용자용으로 폴더를 직접 골라 설치했을 때 사용자 폴더에 하나 더 깔리고 쓰던 것은 옛 버전으로 남던 문제를 고쳤습니다 (Windows).

---
- Updating from inside the app now replaces the PassOver you use. If it was installed for all users in a folder of your choice, a second copy went into your user folder and the one in use stayed old (Windows).

## 1.11.0 (2026-12-25) — 거두기 · 켜지면 보내기 · 폴더 짝 · Take back, send when it's on, folder pairs
- **보낸 것 거두기** (Windows · Android · 명령줄): 잘못 보냈다면 하루 안에 기록의 '거두기' 를 누르세요. 상대가 아직 열지 않은 파일만 지우고, 몇 개를 거둘 수 있는지 먼저 보여 줍니다. PassOver 로 열었는지만 알 수 있어서, 다른 프로그램에서 보았거나 복사해 둔 것은 거둘 수 없습니다. 받는 쪽은 거두어 갔다는 알림을 받고, 이 기능을 끌 수도 있습니다.
- **받을 자리 규칙** (Windows · Android · 명령줄): 사진은 사진 폴더에 달마다 나눠서, 회사 노트북에서 온 것은 따로 — 종류 · 보낸 기기 · 이름에 든 말에 따라 폴더와 이름을 정합니다. 정한 폴더를 쓸 수 없으면 원래 폴더에 받고 알려 줍니다.
- **묶음 이름과 메모**: 여러 파일에 이름과 한마디를 붙여 보냅니다. 받는 창과 기록에 함께 보이고, 그 이름의 폴더에 담을 수도 있습니다.
- **켜지면 보내기**: 꺼져 있는 짝지은 기기를 누르면 기다렸다가 켜질 때 보냅니다. 앱을 껐다 켜도 남습니다. 파일은 복사해 두지 않으므로, 그사이 원본이 바뀌거나 없어지면 보내지 않고 먼저 묻습니다.
- **끊겨도 이어 보내기**: 짝지은 기기와 끊기면 길을 다시 찾아 (Wi-Fi 에서 Tailscale 로 바뀌어도) 받은 데부터 이어집니다. 2분 안에 못 찾으면 기록에서 '켜지면 이어 보내기' 를 고를 수 있습니다.
- **폴더 짝** (Windows · 명령줄): 두 PC 의 폴더를 똑같이 맞춥니다. 무엇이 바뀌는지 먼저 보여 주고, 지우기는 따로 고른 것만 합니다. 지우거나 바꿔 낀 옛 파일은 그 폴더의 보관함(.passover-bin)에 남고, 둘 다 고친 파일은 둘 다 남깁니다.
- **실험실** (Windows, 기본 꺼짐): 달라진 곳만 보내기, 폴더 짝 알아서 맞추기.
- 새 기능은 양쪽이 1.11.0 이상일 때만 보입니다. 1.9.0 · 1.10.0 기기와는 지금처럼 주고받고, 메모는 글로 따로 전합니다.
- 창이 더 빨리 뜹니다 (Windows). 설정의 긴 설명이 잘리지 않고, 다른 기기가 보낸 파일 이름이 Windows 의 장치 이름(CON, NUL 등)이면 바꿔서 저장합니다.

---
- **Take back what you sent** (Windows, Android, command line): sent the wrong thing? Press 'Take back' in the history within a day. Only files the other side has not opened yet are deleted, and you see first how many that is. PassOver only knows about files opened through PassOver; anything viewed in another program or copied elsewhere stays. The receiver is told, and can switch this off.
- **Where things go** (Windows, Android, command line): pictures into the photo folder by month, everything from the work laptop somewhere else. Pick the folder and the name by kind, sender or words in the name. If that folder can't be used, files go to the usual one and you are told.
- **A name and a note for a bundle**: they show in the incoming window and the history, and the files can go into a folder of that name.
- **Send when it's on**: click a paired device that is off and PassOver sends when it comes on. The list survives a restart. Files are not copied, so if an original changes or disappears meanwhile, PassOver asks instead of sending.
- **Continues after a drop**: with a paired device, PassOver looks for another way (even from Wi-Fi to Tailscale) and goes on from what already arrived. If none is found within 2 minutes, choose 'Continue when it's back' in the history.
- **Folder pairs** (Windows, command line): keep a folder the same on two PCs. You see what would change first, and deletions happen only if you tick them. Removed and replaced files stay in that folder's bin (.passover-bin); files edited on both sides are both kept.
- **Labs** (Windows, off by default): send only what changed, match folder pairs by itself.
- New features appear only when both sides have 1.11.0 or newer. Devices with 1.9.0 or 1.10.0 keep sending and receiving as before; notes reach them as a separate text.
- The window opens faster (Windows). Long descriptions in settings are no longer cut off, and incoming files named like Windows devices (CON, NUL and so on) are saved under a safe name.

## 1.10.0 (2026-12-25) — 새 이름 PassOver · New name: PassOver
- **이름이 PassOver 로 바뀌었습니다** (옛 이름 ShareNow). 설정과 기록은 그대로 이어집니다. 짝지은 기기, 받는 폴더, 메모장도 그대로이고, 아직 옛 이름을 쓰는 기기와도 계속 주고받습니다.
- **새 아이콘 · 시작 화면 · 색**: 아이콘과 시작 애니메이션을 새로 그리고, 버튼과 강조 색을 맞췄습니다 (Windows · Android · 웹 화면).
- **업데이트한 뒤 다시 켜기** (Windows): 업데이트가 끝나면 PassOver 를 다시 열지 고를 수 있습니다.
- **명령줄** (Windows): `PassOver.exe status`, `receive on|off`, `port 번호`. `--json` 을 붙이면 다른 프로그램이 읽기 좋은 한 줄로 답합니다. 따로 쓰는 명령은 `passover` 이고, Windows 설치본에서는 옛 `sharenow-cli` 도 됩니다.
- 지금 쓰는 포트를 이 PC 의 다른 NAMU.LABS 앱에게 알려 줍니다. 파일 받기를 끄면 왼쪽 아래에 표시됩니다.
- Windows 방화벽이 새 이름의 앱을 처음 보고 허용할지 한 번 물을 수 있습니다.

---
- **ShareNow is now called PassOver.** Settings and history carry over, with your paired devices, receive folder and memos. It keeps working with devices that still have the old name.
- **New icon, start animation and colours** on Windows, Android and the web pages.
- **Reopen after updating** (Windows): choose whether PassOver opens again when an update is finished.
- **Command line** (Windows): `PassOver.exe status`, `receive on|off`, `port <number>`; add `--json` for a one-line answer that other programs can read. The separate command is now `passover`; the Windows installer still includes the old `sharenow-cli`.
- It tells other NAMU.LABS apps on this PC which port it uses, and shows at the bottom left when receiving is off.
- Windows Firewall may ask once whether to allow the app under its new name.

## 1.9.0 (2026-12-22) — 부팅 애니메이션 · Startup animation
- **앱을 켤 때 짧은 부팅 애니메이션**: 보내기 · 받기 화살표가 엇갈려 지나갑니다. 이어서 로고 자리에서 원이 열리며 바로 앱 화면이 나옵니다 (약 1.5초)
- **끄기**: 테마 › 시작 화면 의 부팅 애니메이션 항목. 클릭하거나 키를 누르면 그때만 건너뜁니다. Windows 의 애니메이션 효과를 꺼 두었으면 나오지 않습니다
- **Android 앱**에도 같은 애니메이션과 끄기 스위치 (설정). 화면을 누르면 건너뜁니다

---
- **A short startup animation**: the send and receive arrows cross each other, then a circle opens from the logo onto the app (about 1.5 s)
- **Turn it off** with the startup animation switch in Theme › Startup. Click or press a key to skip it once. It does not play when animation effects are off in Windows
- **The Android app** has the same animation and switch (in Settings). Tap the screen to skip it

## 1.8.0 (2026-12-22) — 앱 안에서 업데이트 · 깜빡임 고침 · In-app updates, flicker fixes
- **업데이트를 ShareNow 안에서 끝냅니다**: 새 업데이트 창에서 달라진 점을 보고 '지금 업데이트' 를 누르면 받기 · 설치 · 다시 열기까지 합니다. 브라우저를 열지 않습니다. 파일을 주고받는 중에는 업데이트를 시작하지 않습니다
- **페이지를 바꿀 때 깜빡이던 것 고침**: 예전에는 덜 그려진 화면이 최대 0.1초 동안 조각조각 보였습니다. 이제 다 그린 뒤 한 번에 바뀝니다
- **알림 영역 아이콘이 없어졌다 생기지 않음**: 탐색기가 다시 시작되거나 화면 배율이 바뀌어도 아이콘을 다시 넣고 (관리자 권한으로 켠 경우 포함), 끝낼 때 남는 유령 아이콘을 지웁니다

---
- **Updates finish inside ShareNow**: the new update window shows what changed, then downloads, installs and reopens the app. No browser; it will not start while a transfer is running
- **No more flicker when switching pages**: half-drawn pages used to show for up to 0.1 s; the new page now appears all at once
- **The notification area icon stays**: it is put back when Explorer restarts or the scale changes (also when running as administrator), and no ghost icon is left after exit

## 1.7.0 — 2026-12-19
- **작은 파일이 많을 때 훨씬 빠르게**: 작은 파일(8 MB 미만)을 파일마다 따로 보내지 않고, 최대 1000개 · 64 MB 씩 요청 하나에 이어 붙여 보냅니다. 같은 PC 안에서 4 KB 파일 2000개가 13.9초 → 2.2초, PC → 폰(에뮬레이터)은 52초 → 22초
  - 폰은 1 MB 미만 파일을 저장할 때 '받는 중' 표시 단계를 건너뛰어 파일마다 저장소 왕복을 하나 줄임
  - 받는 쪽이 1.7.0 이상일 때만 이어 보내고, 옛 버전에는 예전처럼 파일마다 보냄 (서로 섞여도 됨)
- 큰 파일은 지금처럼 하나씩 (속도는 Wi-Fi 에 달림)

---

## 1.7.0 — 2026-12-19
- **Much faster with many small files**: small files (under 8 MB) are no longer sent one request each; up to 1000 files / 64 MB go back to back in a single request. 2000 files of 4 KB on one PC: 13.9 s → 2.2 s; PC → phone (emulator): 52 s → 22 s
  - The phone skips the 'still receiving' step when saving files under 1 MB, saving one storage round trip per file
  - Only used when the receiver is 1.7.0 or newer; older versions still get one file per request (mixing versions works)
- Big files go one at a time as before (speed depends on the Wi-Fi)


## 1.6.0 — 2026-12-19
- **받은 파일 저장 위치 고르기**
  - 폰: 받기 › '받은 파일 저장 위치' 에서 폴더 고르기 (SD 카드 · USB 저장소의 폴더도 됨, 권한을 계속 유지). 폴더째 보낸 것은 그 안에 같은 구조로. 고른 폴더를 못 쓰게 되면(지워짐 · USB/SD 뺌 · 권한 풀림) 다운로드/ShareNow 에 받고 화면 · 알림에 알려 줌. '기본으로' 버튼. 인터넷 P2P 로 받은 파일도 같은 곳에
  - PC: 받기 · 기기에 '받을 때마다 저장 위치 묻기' (짝지은 기기에서 와도 받기 창에서 이번 폴더를 고름), 받기 창에 '저장 위치 바꾸기…'
  - '보낸 기기별 폴더에 나눠 받기' 가 실험실에서 정식 설정으로 (PC · 폰, 켜 두었던 값은 그대로)
  - 처음 실행 설정에도 저장 위치 · 기기별 폴더 · 매번 묻기를 넣음
- 명령줄은 지금처럼 `--dir 폴더` 로 정함

---

## 1.6.0 — 2026-12-19
- **Choose where received files go**
  - Phone: Receive › 'Where received files go' lets you pick a folder (SD card and USB drive folders work too; access is kept). Whole folders arrive with the same structure inside it. If the folder can't be used anymore (deleted, USB/SD removed, access revoked), files go to Download/ShareNow and the screen and notification say so. 'Default' button. Files received over internet P2P go there too
  - PC: Receive · Devices › 'Ask where to save every time' (even paired devices show the incoming window so you can pick the folder for that transfer), plus 'Change folder…' in the incoming window
  - 'A folder per sending device' moves from Labs to a regular setting (PC and phone; your previous choice is kept)
  - First-run setup now covers the save location, per-device folders and asking every time
- The CLI keeps using `--dir folder`


## 1.5.2 — 2026-12-18
- 고침 (Android): 3버튼 내비게이션을 쓰는 폰에서 처음 설정의 '건너뛰기 · 다음' 버튼이 내비게이션 바 밑에 깔려 눌리지 않던 문제. 처음 설정 화면이 이제 바 위에서 끝납니다

---

## 1.5.2 — 2026-12-18
- Fixed (Android): on phones with 3-button navigation, the first-run setup's Skip and Next buttons sat under the navigation bar and couldn't be tapped. The setup screen now ends above the bar

---

## 1.5.1 — 2026-12-18
- 인터넷 너머로 (웹 P2P): 연결 신호를 ntfy.sh 대신 공개 MQTT 중계(EMQX, 안 되면 HiveMQ)로 보냅니다. ntfy.sh 가 브라우저에서 오는 신호 보내기를 막아 연결이 안 되던 문제를 고쳤습니다. 신호는 여전히 링크 안의 열쇠로 암호화되고, 끊기면 다시 붙습니다

---

## 1.5.1 — 2026-12-18
- Over the internet (web P2P): the connection signal now goes through a public MQTT relay (EMQX, falling back to HiveMQ) instead of ntfy.sh, which started blocking signals sent from browsers. Signals are still encrypted with the key inside the link, and it reconnects if dropped


## 1.5.0 — 2026-12-18
- **처음 실행 설정** (PC · 폰): 처음 열 때 4단계로 정합니다. 언제든 건너뛸 수 있고, PC 는 정보 › '처음 설정 다시 하기', 폰은 설정 › '처음 설정 다시 하기' 로 다시 엶. 이미 쓰던 사람도 업데이트 후 한 번 보여 줌
  - PC: 이 PC 이름 · 테마 · 언어 → 저장 폴더 · 받는 방식(짝지은 기기만 바로 / 모두) · Windows 시작할 때 켜기 · 탐색기 보내기 메뉴(기기별 항목 포함) → 클립보드 함께 쓰기 · UPnP(경고 후) · 새 보내기 기능과 핫스팟 사용 가능 여부 안내 → 끝
  - 폰: 이 기기 이름 · 테마 → 받는 방식 · 받기 안내 → 여러 기기 · 뒤에서 보내기 · 공유 메뉴 기기 · Wi-Fi 없이 · 인터넷 P2P · 길 자동 찾기 안내 → 끝

---

## 1.5.0 — 2026-12-18
- **First-run setup** (PC and phone): four short steps the first time you open it. Skip anytime; reopen from About › 'Run setup again' on the PC or Settings › 'Run setup again' on the phone. Existing users see it once after updating
  - PC: this PC's name, theme, language → save folder, who can send without asking, start with Windows, Explorer Send to (with per-device entries) → shared clipboard, UPnP (after a warning), the new send features and whether the hotspot works here → done
  - Phone: device name, theme → who can send without asking, how receiving works → several devices, background sending, devices in the Share menu, no-Wi-Fi hotspot, internet P2P, automatic paths → done


## 1.4.0 — 2026-12-18
- 받는 쪽에 Wi-Fi 가 없어도 보내기:
  - **폰 · Wi-Fi 없이 (핫스팟)**: 버튼 하나로 폰이 인터넷 없는 Wi-Fi 를 열고, 상대는 카메라로 Wi-Fi QR → 주소 QR. 골라 둔 파일이 있으면 바로 그 파일 받기 링크(1시간), 없으면 보내기 · 받기 페이지. 모바일 데이터를 쓰지 않음. '핫스팟 끄기' 버튼
  - **PC · Wi-Fi 없이 (핫스팟)**: Windows 모바일 핫스팟을 켜고 같은 두 QR (192.168.137.1). ShareNow 가 켠 핫스팟만 창을 닫을 때 끔. Wi-Fi 어댑터가 없는 PC 는 이유를 알려 줌
  - **인터넷 너머로 (P2P)**: 폰 앱 안에서 웹 앱(WebRTC P2P, 신호는 종단 암호화)을 열어, 골라 둔 파일이 '파일 고르기'에 바로 들어가고 받은 파일은 다운로드/ShareNow 에 저장. P2P 링크 QR 을 찍으면 앱 안에서 받음
- **길을 알아서 찾기**: 기기마다 자기 주소들(같은 망 · Tailscale · VPN · UPnP 바깥 주소)을 알려 주고, 짝지은 기기는 같은 Wi-Fi 에 안 보이면 같은 망 → Tailscale → VPN → 인터넷 순으로 알아서 닿습니다. 주변 기기에 어떤 길인지 표시
- **UPnP 로 포트 자동 열기 (PC · 명령줄, 기본 꺼짐)**: 받기 · 기기 › '인터넷에서도 받기 (UPnP)' 를 켜면 공유기에 받기 포트를 열고 바깥 주소를 보여 줌 (1시간 임대, 30분마다 갱신). 켤 때 경고 (인터넷 구간 암호화 안 됨 · 모르는 기기는 여전히 묻고 받음 · CGNAT 이면 안 닿음). 끄기 · 끝내기 · 제거할 때 닫음. 명령줄 `sharenow daemon --upnp` · `sharenow config upnp off`
- 블루투스는 작은 파일용으로 그대로 ('블루투스 · 다른 앱')

---

## 1.4.0 — 2026-12-18
- Send even when the other side has no Wi-Fi:
  - **Phone · No Wi-Fi (hotspot)**: one tap opens an offline Wi-Fi on the phone; the other device scans the Wi-Fi QR with its camera, then the address QR. Picked files become a download link (1 hour), otherwise it's the send/receive page. No mobile data used. 'Turn hotspot off' button
  - **PC · No Wi-Fi (hotspot)**: turns on Windows Mobile Hotspot and shows the same two QR codes (192.168.137.1). Only a hotspot ShareNow started is turned off when you close the window. PCs without Wi-Fi say why
  - **Over the internet (P2P)**: the web app (WebRTC P2P, end-to-end encrypted signaling) opens inside the phone app; picked files go straight into 'Choose files' and received files are saved to Download/ShareNow. Scanning a P2P link QR receives in the app
- **Finds the way itself**: each device shares its addresses (same network, Tailscale, VPN, UPnP outside address); a paired device that isn't on the same Wi-Fi is reached same network → Tailscale → VPN → internet. Nearby devices show which way
- **Open the port with UPnP (PC and CLI, off by default)**: Receive · Devices › 'Receive from the internet (UPnP)' opens the receive port on the router and shows the outside address (1-hour lease, renewed every 30 min). Warns when turned on (internet leg unencrypted, unknown devices still asked, unreachable behind CGNAT). Closed when turned off, on quit and on uninstall. CLI `sharenow daemon --upnp` · `sharenow config upnp off`
- Bluetooth stays for small files ('Bluetooth & other apps')


## 1.3.0 — 2026-12-18
- 폰도 PC 처럼 보내기 (Android · Windows 모두):
  - **뒤에서 끝까지 보내기**: 앱을 나가거나 화면을 꺼도 계속 보냅니다. 폰은 알림에 진행률 · 속도 · '모두 취소', 끝나면 결과 알림. PC 는 창을 닫아도 트레이에서 보내고 끝나면 알림
  - **여러 기기에 한 번에**: 폰은 주변 기기 왼쪽 칸을 여러 개 골라 '고른 n대에 한 번에 보내기', PC 는 '여러 기기로…' 타일. 기기마다 따로 보내서 하나가 실패해도 나머지는 계속
  - **공유 메뉴에서 바로 기기 고르기**: 폰은 다른 앱의 '공유' 메뉴에 최근에 보낸 기기 · 짝지은 기기가 'ShareNow · 기기 이름' 으로 바로 뜨고, 누르면 앱을 열지 않고 보냄. PC 는 탐색기 '보내기' 메뉴에 짝지은 기기마다 'ShareNow · 이름' 항목 (설정의 '보내기 메뉴' 를 켰을 때)
  - **주고받은 기록**: 보낸 것 · 받은 것을 앱을 껐다 켜도 남기고 (최근 200개), 다시 보내기 · 열기 · 복사 · 기록 지우기
- 보내는 중 화면은 기기마다 진행 · 속도 · 남은 시간 · 취소

---

## 1.3.0 — 2026-12-18
- Send from your phone like from the PC (Android and Windows):
  - **Keeps sending in the background**: leave the app or turn the screen off and it keeps going. On the phone a notification shows progress, speed and Cancel all, then the result; on the PC it keeps sending from the tray after you close the window and tells you when it's done
  - **Several devices at once**: tick several nearby devices on the phone and tap 'Send to n at once'; on the PC use the 'Several devices…' tile. Each device gets its own transfer, so one failure doesn't stop the rest
  - **Pick a device right in the Share menu**: on the phone, recent and paired devices show up in other apps' Share menu as 'ShareNow · device name' and send without opening the app. On the PC, Explorer's 'Send to' menu gets a 'ShareNow · name' entry for each paired device (when the Send to menu option is on)
  - **History**: what you sent and received is kept across restarts (last 200), with Send again, Open, Copy and Clear history
- The sending view shows progress, speed, time left and Cancel for each device


## 1.2.1 — 2026-12-18
- 업데이트 확인이 사이트의 releases.json 을 먼저 읽어 GitHub 요청 한도(403)에 덜 걸립니다.

---

## 1.2.1 — 2026-12-18
- Update checks read the site's releases.json first, so they hit GitHub's rate limit (403) less often.

## 1.2.0 — 2026-12-18
- 실험실 2차 (모두 기본 꺼짐):
  - 🧪 끊기면 다시 보내기 (Windows · Android): Wi-Fi 가 끊기면 3번까지, 다 못 간 파일부터 이어서 보냄
  - 🧪 주고받는 동안 PC 잠들지 않게 (Windows · 시스템): 전송 중에만 전원 요청, 설정 값은 안 바꿈
  - 🧪 주고받는 동안 Wi-Fi 절전 끄기 (Windows · 시스템): 지금 전원 계획의 '무선 어댑터 절전 모드' 를 전송 중에만 최대 성능으로, 끝나면 원래 값
  - 🧪 주고받는 동안 Wi-Fi 고성능 · CPU 깨어 있기 (Android · 시스템): 전송 중에만 Wi-Fi · CPU 잠금
  - 🧪 배터리 최적화에서 빼기 (Android · 시스템): 받기를 켜 둔 동안 Android 가 앱을 재우지 않게 (시스템 창에서 허락)
- 시스템을 건드리는 실험 기능은 켤 때 무엇을 바꾸는지 · 생길 수 있는 문제 · 되돌리는 법을 보여 주고 '이해했고 켭니다' 를 눌러야 켜짐. 바꾸기 전 값을 저장해 두고 끄면 정확히 원래대로
- 실험실 › 모두 되돌리기 버튼 (Windows · Android). Windows 는 앱을 끌 때 · 다음에 켤 때 · 제거할 때도 자동으로 되돌림

---

## 1.2.0 — 2026-12-18
- Labs, round 2 (all off by default):
  - 🧪 Retry when the connection drops (Windows, Android): up to 3 times, picking up from the files that didn't arrive
  - 🧪 Keep the PC awake while transferring (Windows, system): a power request only during transfers; no settings are changed
  - 🧪 Turn off Wi-Fi power saving while transferring (Windows, system): the current power plan's 'Wireless adapter power saving mode' goes to maximum performance only during transfers, then back
  - 🧪 Wi-Fi high performance and CPU awake while transferring (Android, system): Wi-Fi and CPU locks only during transfers
  - 🧪 Exclude from battery optimization (Android, system): Android won't put the app to sleep while receiving is on (you approve it in the system dialog)
- Lab features that touch the system show what they change, what can go wrong and how to undo it, and only turn on after 'I understand, turn on'. The previous values are saved and restored exactly when turned off
- Labs › Undo everything button (Windows, Android). On Windows the changes are also undone when ShareNow quits, the next time it starts, and on uninstall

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
