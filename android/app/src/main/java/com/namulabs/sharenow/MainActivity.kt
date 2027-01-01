package com.namulabs.sharenow

import android.Manifest
import android.content.ClipData
import android.content.ClipboardManager
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.net.wifi.WifiManager
import android.os.Build
import android.os.Bundle
import android.widget.Toast
import androidx.activity.ComponentActivity
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.toArgb
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.content.ContextCompat
import com.google.mlkit.vision.barcode.common.Barcode
import com.google.mlkit.vision.codescanner.GmsBarcodeScannerOptions
import com.google.mlkit.vision.codescanner.GmsBarcodeScanning
import io.nayuki.qrcodegen.QrCode
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

/** Now 앱 공통 '심플 라이트 · 심플 다크' — 포인트 색만 ShareNow 파랑 */
internal class Pal(val dark: Boolean, val window: Color, val surface: Color, val surface2: Color, val border: Color, val text: Color, val sub: Color, val accent: Color, val selBg: Color, val danger: Color, val good: Color)
private fun c(rgb: Long) = Color(0xFF000000 or rgb)
private val Light = Pal(false, c(0xF5F6FA), c(0xFFFFFF), c(0xF0F1F6), c(0xE3E5EC), c(0x15171C), c(0x6A6F7E), c(0x3647C9), c(0xEBEDFA), c(0xDC3545), c(0x2EA043))
private val Dark = Pal(true, c(0x111215), c(0x1B1C21), c(0x24262D), c(0x2E3038), c(0xECECF1), c(0x9A9CAA), c(0x8691DF), c(0x232538), c(0xFF5D6C), c(0x46D17E))
internal val LP = staticCompositionLocalOf { Dark }
/** 'Android 개발자 확인' 안내 창의 색 */
internal fun warnLook(c: android.content.Context): FreeDroidWarn.Look { val p = when (Store.theme) { "dark" -> Dark; "light" -> Light; else -> if (NowBoot.systemDark(c)) Dark else Light }
    return FreeDroidWarn.Look(p.surface.toArgb(), p.text.toArgb(), p.sub.toArgb(), p.border.toArgb(), p.accent.toArgb(), 16f) }

@Composable
internal fun NowCard(title: String? = null, sub: String? = null, content: @Composable ColumnScope.() -> Unit) {
    val p = LP.current
    Surface(Modifier.fillMaxWidth(), shape = RoundedCornerShape(16.dp), color = p.surface, border = if (p.dark) null else BorderStroke(1.dp, p.border)) {
        Column(Modifier.padding(horizontal = 18.dp, vertical = 16.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            title?.let { Text(it, fontWeight = FontWeight.Bold, fontSize = 17.sp, color = p.text) }
            sub?.let { Text(it, fontSize = 13.sp, color = p.sub) }
            content()
        }
    }
}
@Composable internal fun Sub(t: String) = Text(t, fontSize = 13.sp, color = LP.current.sub)
@Composable
internal fun Btn(t: String, icon: ImageVector? = null, primary: Boolean = false, modifier: Modifier = Modifier, enabled: Boolean = true, onClick: () -> Unit) {
    val content: @Composable RowScope.() -> Unit = { icon?.let { Icon(it, null, Modifier.size(18.dp)); Spacer(Modifier.width(6.dp)) }; Text(t, maxLines = 1, overflow = TextOverflow.Ellipsis) }
    if (primary) Button(onClick, modifier, enabled, shape = RoundedCornerShape(11.dp), content = content)
    else OutlinedButton(onClick, modifier, enabled, shape = RoundedCornerShape(11.dp), border = BorderStroke(1.dp, LP.current.border), content = content)
}
@Composable
private fun QrImage(text: String, size: Int = 220) {
    val qr = remember(text) { QrCode.encodeText(text, QrCode.Ecc.LOW) }
    Box(Modifier.size(size.dp).clip(RoundedCornerShape(12.dp)).background(Color.White).padding(10.dp)) {
        Canvas(Modifier.fillMaxSize()) { val cell = this.size.width / qr.size
            for (y in 0 until qr.size) for (x in 0 until qr.size) if (qr.getModule(x, y)) drawRect(Color.Black, androidx.compose.ui.geometry.Offset(x * cell, y * cell), androidx.compose.ui.geometry.Size(cell + 0.5f, cell + 0.5f)) }
    }
}
@Composable
internal fun Toggle(title: String, sub: String?, checked: Boolean, onChange: (Boolean) -> Unit) {
    Row(Modifier.fillMaxWidth().clickable { onChange(!checked) }.padding(vertical = 4.dp), verticalAlignment = Alignment.CenterVertically) {
        Column(Modifier.weight(1f)) { Text(title, color = LP.current.text); sub?.let { Sub(it) } }
        val p = LP.current
        Switch(checked, onChange, colors = SwitchDefaults.colors(uncheckedThumbColor = p.sub, uncheckedTrackColor = p.surface2, uncheckedBorderColor = p.sub))
    }
}

class MainActivity : ComponentActivity() {
    companion object { var visible = false; val staged = mutableStateListOf<SharedItem>(); val stagedDirs = mutableStateListOf<String>(); val stagedMissing = mutableStateListOf<String>()
        fun clearStaged() { staged.clear(); stagedDirs.clear(); stagedMissing.clear() }; val stagedText = mutableStateOf("")
        /** 실험실 › 모두 되돌리기 뒤 스위치를 다시 그리기 */
        val labsVer = mutableIntStateOf(0) }
    private val perm = registerForActivityResult(ActivityResultContracts.RequestMultiplePermissions()) {}

    override fun onCreate(b: Bundle?) {
        super.onCreate(b)
        enableEdgeToEdge(); Store.init(this); NodeService.channels(this); History.load(this); Waits.load(this); Known.publish(this)
        // 공유 메뉴에서 기기를 바로 고름: 창을 띄우지 않고 뒤에서 보냄
        if (directShare(intent)) { finish(); return }
        if (Build.VERSION.SDK_INT >= 33 && ContextCompat.checkSelfPermission(this, Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED)
            perm.launch(arrayOf(Manifest.permission.POST_NOTIFICATIONS))
        // 앱을 열면 받기도 켬 (같은 Wi-Fi 기기 찾기 · 받기). 알림의 '끄기'로 끔
        NodeService.start(this)
        if (b == null) handleShare(intent)   // 화면을 돌려 다시 만들어질 때 또 올리지 않음
        setContent {
            val sys = isSystemInDarkTheme(); var theme by remember { mutableStateOf(Store.theme) }
            val p = when (theme) { "dark" -> Dark; "light" -> Light; else -> if (sys) Dark else Light }
            val scheme = if (p.dark) darkColorScheme(primary = p.accent, onPrimary = c(0x101114), background = p.window, surface = p.window, onSurface = p.text, onBackground = p.text, surfaceVariant = p.surface2, outline = p.border, secondaryContainer = p.selBg, surfaceContainerHigh = p.surface, surfaceContainerLow = p.surface, surfaceTint = p.surface)
                else lightColorScheme(primary = p.accent, onPrimary = Color.White, background = p.window, surface = p.window, onSurface = p.text, onBackground = p.text, surfaceVariant = p.surface2, outline = p.border, secondaryContainer = p.selBg, surfaceContainerHigh = p.surface, surfaceContainerLow = p.surface, surfaceTint = p.surface)
            CompositionLocalProvider(LP provides p) { MaterialTheme(scheme) { App { theme = it; Store.theme = it; Store.save() } } }
        }
        NowBoot.play(this, b, when (Store.theme) { "dark" -> true; "light" -> false; else -> NowBoot.systemDark(this) })
        // 아이콘으로 켰을 때만. 처음 설정 · 짝 확인 카드 · 묻는 창 · 주고받는 중이면 끝난 뒤에
        FreeDroidWarn.attach(this, b, { warnLook(this) }, ready = { Store.setupDone && (Store.pairsLooked.value || Store.trusted.isEmpty()) && !NowBoot.showing && !Sends.active && Node.incoming.none { it.state.value <= XState.Receiving } })
    }
    override fun onNewIntent(i: Intent) { FreeDroidWarn.newIntent(this, i); super.onNewIntent(i); if (directShare(i)) moveTaskToBack(true) else handleShare(i) }

    /** 다른 앱이 공유로 준 것. 이 앱 자신의 파일(설정 · 짝 열쇠)을 가리키는 주소는 받지 않음: 다른 앱이 그것을 밖으로 보내게 할 수 있었음 */
    private fun shareUris(i: Intent): List<Uri> = rawUris(i).filter { it.scheme == "content" && it.authority?.substringAfterLast('@') != "$packageName.files" && it.authority?.substringAfterLast('@') != "com.namulabs.sharenow.files" }
    private fun rawUris(i: Intent): List<Uri> = when (i.action) {
        Intent.ACTION_SEND -> listOfNotNull(if (Build.VERSION.SDK_INT >= 33) i.getParcelableExtra(Intent.EXTRA_STREAM, Uri::class.java) else @Suppress("DEPRECATION") i.getParcelableExtra(Intent.EXTRA_STREAM))
        Intent.ACTION_SEND_MULTIPLE -> (if (Build.VERSION.SDK_INT >= 33) i.getParcelableArrayListExtra(Intent.EXTRA_STREAM, Uri::class.java) else @Suppress("DEPRECATION") i.getParcelableArrayListExtra(Intent.EXTRA_STREAM)) ?: emptyList()
        else -> emptyList()
    }

    /** 공유 메뉴의 'PassOver · 기기' 를 누름 → 그 기기로 바로 (알림에 진행률). 기기를 못 찾으면 평소처럼 보내기 화면 */
    private fun directShare(i: Intent?): Boolean {
        i ?: return false
        if (i.action != Intent.ACTION_SEND && i.action != Intent.ACTION_SEND_MULTIPLE) return false
        val sc = i.getStringExtra(Intent.EXTRA_SHORTCUT_ID)?.takeIf { it.startsWith("dev:") } ?: return false
        val t = Sends.targetFor(this, sc.removePrefix("dev:")) ?: return false
        val uris = shareUris(i); val items = uris.mapNotNull { describe(this, it) }
        if (items.size != uris.size) return false   // 바로 읽을 수 없는 것이 섞임: 빼고 보내지 않고 화면에서
        val text = if (uris.isEmpty()) i.getStringExtra(Intent.EXTRA_TEXT) else null
        if (items.isEmpty() && text.isNullOrBlank()) return false
        if (Build.VERSION.SDK_INT >= 33 && ContextCompat.checkSelfPermission(this, Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED) return false   // 진행 알림을 못 보이면 화면에서
        Sends.start(this, listOf(t), items, text)
        Toast.makeText(this, L("${t.name} 에게 보내는 중 · 알림에서 볼 수 있습니다", "Sending to ${t.name} · see the notification"), Toast.LENGTH_SHORT).show()
        return true
    }
    override fun onResume() { super.onResume(); visible = true; NodeService.hook(this) }
    override fun onPause() { visible = false; super.onPause() }

    /** 다른 앱의 '공유 → PassOver' */
    private fun handleShare(i: Intent?) {
        i ?: return
        if (i.action != Intent.ACTION_SEND && i.action != Intent.ACTION_SEND_MULTIPLE) return
        val uris = shareUris(i)
        clearStaged()
        if (uris.isNotEmpty()) Thread {
            val l = uris.map { describeOrCopy(this, it) }; val bad = l.count { it == null }
            runOnUiThread { staged.addAll(l.filterNotNull()); if (bad > 0) Toast.makeText(this, L("${bad}개는 읽을 수 없어 넣지 못했습니다", "$bad could not be read and were left out"), Toast.LENGTH_LONG).show() }
        }.start()
        i.getStringExtra(Intent.EXTRA_TEXT)?.let { if (uris.isEmpty()) stagedText.value = it }
        tab.intValue = 0
    }
}
private val tab = mutableIntStateOf(0)

@Composable
private fun App(setTheme: (String) -> Unit) {
    val p = LP.current
    Scaffold(containerColor = p.window, bottomBar = {
        NavigationBar(containerColor = p.surface) {
            listOf(Triple(L("보내기", "Send"), Icons.Outlined.Send, 0), Triple(L("받기", "Receive"), Icons.Outlined.Download, 1), Triple(L("메모", "Memos"), Icons.Outlined.StickyNote2, 2), Triple(L("설정", "Settings"), Icons.Outlined.Settings, 3))
                .forEach { (t, ic, i) -> NavigationBarItem(tab.intValue == i, { tab.intValue = i }, { Icon(ic, null) }, label = { Text(t) }) }
        }
    }) { pad ->
        Column(Modifier.padding(pad).consumeWindowInsets(pad).imePadding().fillMaxSize().verticalScroll(rememberScrollState()).padding(horizontal = 16.dp, vertical = 12.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
            Text(listOf(L("보내기", "Send"), L("받기 · 기기", "Receive & devices"), L("클라우드 메모", "Cloud memos"), L("설정", "Settings"))[tab.intValue], fontSize = 26.sp, fontWeight = FontWeight.Bold, color = p.text, modifier = Modifier.padding(top = 8.dp))
            when (tab.intValue) { 0 -> SendPage(); 1 -> ReceivePage(); 2 -> MemoPage(); else -> SettingsPage(setTheme) }
            Spacer(Modifier.height(20.dp))
        }
    }
    AskDialog()
    if (!Store.setupDone) SetupDialog(setTheme)
}

/** 처음 설정: 이름 · 테마 → 받기 → 보내기 · 연결 → 끝. 건너뛰어도 다시 묻지 않고, 설정 › '처음 설정 다시 하기' 로 다시 엶.
 *  (예전엔 3버튼 내비게이션에서 '건너뛰기 · 다음' 이 바 밑에 깔려 눌리지 않았음) */
@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun SetupDialog(setTheme: (String) -> Unit) {
    val p = LP.current; val ctx = LocalContext.current
    var step by rememberSaveable { mutableIntStateOf(0) }
    var name by rememberSaveable { mutableStateOf(Store.name) }; var theme by rememberSaveable { mutableStateOf(Store.theme) }; var auto by rememberSaveable { mutableStateOf(Store.autoAccept) }
    fun finish(apply: Boolean) {
        if (apply) { if (name.isNotBlank()) Store.name = name.trim(); Store.autoAccept = auto; Store.theme = theme; setTheme(theme); Node.refresh() }
        Store.setupDone = true; Store.save()
    }
    // 별도 창(Dialog) 대신 앱 화면 위에 바로 겹쳐 그림: Dialog 창 안에서는 내비게이션 바 높이가 0 으로 와서 버튼이 바 밑에 깔렸음
    androidx.activity.compose.BackHandler {}   // 뒤로 가기로 닫히지 않게 (예전과 같음)
    run {
        Surface(Modifier.fillMaxSize(), color = p.window) {
            Column(Modifier.fillMaxSize().systemBarsPadding().padding(start = 20.dp, top = 20.dp, end = 20.dp, bottom = 40.dp)) {
                Column(Modifier.weight(1f).verticalScroll(rememberScrollState()), verticalArrangement = Arrangement.spacedBy(12.dp)) {
                    Text("${step + 1} / 4", color = p.sub, fontSize = 13.sp)
                    when (step) {
                        0 -> {
                            Text(L("PassOver 에 오신 걸 환영합니다", "Welcome to PassOver"), fontSize = 24.sp, fontWeight = FontWeight.Bold, color = p.text)
                            Sub(L("어떤 기기로든 보내고 받습니다. 받는 쪽에 앱이 없어도, Wi-Fi 가 없어도 됩니다. 몇 가지만 정하면 바로 씁니다 (나중에 언제든 바꿈).", "Send to and receive from any device, even without the app or Wi-Fi on the other side. Pick a few things and you're ready (change them anytime)."))
                            OutlinedTextField(name, { name = it }, Modifier.fillMaxWidth(), label = { Text(L("이 기기 이름 (다른 기기에 보이는 이름)", "This device's name (what others see)")) }, singleLine = true, shape = RoundedCornerShape(11.dp))
                            Text(L("테마", "Theme"), fontWeight = FontWeight.SemiBold, color = p.text)
                            FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                                listOf("auto" to L("자동", "Auto"), "light" to L("심플 라이트", "Simple light"), "dark" to L("심플 다크", "Simple dark")).forEach { (k, n) ->
                                    FilterChip(theme == k, { theme = k; setTheme(k) }, { Text(n) }) }
                            }
                        }
                        1 -> {
                            Text(L("받기", "Receiving"), fontSize = 24.sp, fontWeight = FontWeight.Bold, color = p.text)
                            Sub(L("앱을 열면 받기가 켜지고, 알림 한 줄로 계속 받을 수 있습니다 (알림의 '끄기' 나 빠른 설정 타일로 끔). 받은 파일은 다운로드/PassOver 에 저장됩니다.", "Opening the app turns receiving on, and one notification keeps it going (turn it off from the notification or the Quick Settings tile). Files are saved to Download/PassOver."))
                            Toggle(L("모든 기기에서 묻지 않고 받기", "Accept from everyone without asking"), L("끄면 짝지은 기기만 바로 받고 나머지는 묻습니다 (권장)", "Off: only paired devices skip the question (recommended)"), auto) { auto = it }
                            SaveCard()
                            Sub(L("짝짓기: 받기 · 기기 › 짝짓기에서 상대 기기의 PIN 을 넣으면 서로 묻지 않고 주고받습니다.", "Pairing: enter the other device's PIN under Receive › Pairing and you send without asking."))
                        }
                        2 -> {
                            Text(L("보내기 · 연결", "Sending · connections"), fontSize = 24.sp, fontWeight = FontWeight.Bold, color = p.text)
                            listOf(
                                L("📤 여러 기기에 한 번에: 주변 기기 왼쪽 칸을 여러 개 골라 보냅니다.", "📤 Several at once: tick several nearby devices and send."),
                                L("🔔 뒤에서 끝까지: 앱을 나가거나 화면을 꺼도 계속 보내고, 알림에서 진행 · 취소.", "🔔 Keeps going: leave the app or turn the screen off; progress and cancel in the notification."),
                                L("↗ 공유 메뉴에 기기가 바로: 갤러리 등의 '공유' 에 최근 · 짝지은 기기가 'PassOver · 이름' 으로 뜹니다.", "↗ Devices in the Share menu: recent and paired devices appear as 'PassOver · name' in any app's Share."),
                                L("📡 Wi-Fi 없이 (핫스팟): 이 폰이 인터넷 없는 Wi-Fi 를 열고, 상대는 QR 두 개만 찍습니다.", "📡 No Wi-Fi (hotspot): this phone opens an offline Wi-Fi; the other side scans two QR codes."),
                                L("🌐 인터넷 너머로 (P2P): 다른 망이어도 링크 하나로, 파일은 서버를 거치지 않습니다.", "🌐 Over the internet (P2P): one link, even on another network; files never touch a server."),
                                L("🛰️ 짝지은 기기는 같은 Wi-Fi → Tailscale · VPN → 인터넷 순으로 알아서 길을 찾습니다.", "🛰️ Paired devices find the way: same Wi-Fi → Tailscale · VPN → internet.")
                            ).forEach { Text(it, color = p.text, fontSize = 15.sp) }
                        }
                        else -> {
                            Text(L("다 됐습니다", "All set"), fontSize = 24.sp, fontWeight = FontWeight.Bold, color = p.text)
                            Sub(L("PC 에도 PassOver 를 깔면 같은 Wi-Fi 에서 바로 보입니다. 이 설정은 설정 › '처음 설정 다시 하기' 에서 다시 열 수 있습니다.", "Install PassOver on your PC and it shows up right away on the same Wi-Fi. Reopen this anytime from Settings › 'Run setup again'."))
                            Sub(L("이름: ", "Name: ") + name)
                        }
                    }
                }
                Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
                    if (step < 3) TextButton({ finish(false) }) { Text(L("건너뛰기", "Skip"), color = p.sub) }
                    Spacer(Modifier.weight(1f))
                    if (step > 0) Btn(L("이전", "Back")) { step-- }
                    Btn(if (step == 3) L("시작하기", "Get started") else L("다음", "Next"), primary = true) { if (step == 3) finish(true) else step++ }
                }
            }
        }
    }
}

@Composable
private fun AskDialog() {
    // 여럿이 한꺼번에 물으면 먼저 온 것부터 하나씩
    val inc = Node.incoming.toList().lastOrNull { it.asks.value && it.state.value == XState.Asking } ?: return
    fun done(y: Boolean) { inc.decision.complete(y); inc.asks.value = false }
    AlertDialog(onDismissRequest = {}, title = { Text(L("${inc.fromName} 이(가) 보내려고 합니다", "${inc.fromName} wants to send")) },
        text = { Column { if (!inc.trusted) { if (inc.twin) Text(L("짝지은 기기와 이름이 같지만 다른 기기입니다. 아는 사람이 보낸 것인지 확인하세요.", "Same name as a paired device, but it is a different one. Check who is sending."), color = LP.current.danger, fontWeight = FontWeight.SemiBold) else Sub(L("짝짓지 않은 기기", "Not a paired device")); Spacer(Modifier.height(4.dp)) }; inc.bundle?.let { Text(it, fontWeight = FontWeight.SemiBold) }; inc.note?.let { Text("“$it”"); Spacer(Modifier.height(4.dp)) }; inc.files.take(6).forEach { Text("• ${it.name}  ${niceSize(it.size)}", maxLines = 1, overflow = TextOverflow.Ellipsis) }; if (inc.files.size > 6) Text("… +${inc.files.size - 6}"); Spacer(Modifier.height(6.dp)); Sub(L("모두 ${niceSize(inc.total)} · 저장: ", "${niceSize(inc.total)} in all · saved to ") + SaveTo.label(LocalContext.current)) } },
        confirmButton = { Button({ done(true) }) { Text(L("받기", "Accept")) } }, dismissButton = { TextButton({ done(false) }) { Text(L("거절", "Decline")) } })
}

// ───────────── 보내기 ─────────────
@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun SendPage() {
    val ctx = LocalContext.current; val p = LP.current; val scope = rememberCoroutineScope()
    var status by remember { mutableStateOf("") }
    val sel = remember { mutableStateListOf<String>() }
    var linkUrl by remember { mutableStateOf<String?>(null) }; var hotspot by remember { mutableStateOf<Pair<String, String>?>(null) }
    var hotPath by remember { mutableStateOf("/") }
    val pick = rememberLauncherForActivityResult(ActivityResultContracts.OpenMultipleDocuments()) { l ->
        // 기록의 '다시 보내기' 를 위해 읽기 권한을 남겨 둠 (안 되는 곳은 그냥 넘어감)
        l.forEach { runCatching { ctx.contentResolver.takePersistableUriPermission(it, Intent.FLAG_GRANT_READ_URI_PERMISSION) } }
        scope.launch { val got = withContext(Dispatchers.IO) { l.map { describeOrCopy(ctx, it) } }; MainActivity.staged.addAll(got.filterNotNull()); val bad = got.count { it == null }
            if (bad > 0) status = L("${bad}개는 읽을 수 없어 넣지 못했습니다", "$bad could not be read and were left out") } }
    // 폴더째: 받는 쪽이 같은 폴더 구조로 저장
    val pickDir = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocumentTree()) { u -> u ?: return@rememberLauncherForActivityResult
        runCatching { ctx.contentResolver.takePersistableUriPermission(u, Intent.FLAG_GRANT_READ_URI_PERMISSION) }   // 켜지면 보내기 · 다시 보내기가 나중에도 읽을 수 있게
        scope.launch { val l = withContext(Dispatchers.IO) { describeTree(ctx, u) }; 
            if (l.tooMany) status = L("한 번에 ${MAX_FILES}개까지 보낼 수 있습니다. 나누어 보내세요.", "Up to $MAX_FILES files can go at once. Send them in parts.")
            else if (l.items.isEmpty()) status = L("폴더가 비어 있거나 읽을 수 없습니다", "The folder is empty or unreadable")
            else { MainActivity.staged.addAll(l.items); MainActivity.stagedDirs.addAll(l.dirs); MainActivity.stagedMissing.addAll(l.missing) } } }
    fun items(): List<SharedItem> = MainActivity.staged.toList().ifEmpty { MainActivity.stagedText.value.takeIf { it.isNotBlank() }?.let { emptyList() } ?: emptyList() }
    /** 기기마다 따로 · 동시에 보냄 (SendService 가 앱 밖에서도 끝까지). 진행은 아래 '보내는 중' 과 알림에 */
    fun sendTo(targets: List<Target>) {
        val its = items(); val txt = MainActivity.stagedText.value
        if (its.isEmpty() && txt.isBlank()) { pick.launch(arrayOf("*/*")); return }
        val pre = Bundle1.prefix(); val (named, title, note) = Bundle1.take(its)
        Sends.start(ctx, targets, named, txt, title, note, MainActivity.stagedDirs.map { pre + it }, MainActivity.stagedMissing.toList()); status = ""
        MainActivity.clearStaged(); MainActivity.stagedText.value = ""; sel.clear()
    }
    var asking by remember { mutableStateOf(false) }; var keepAsk by remember { mutableStateOf<Pair<Trusted, List<Target>>?>(null) }
    /** 지금 꺼져 있는 짝지은 기기: 켜지면 보내기 목록에 */
    fun later(t: Trusted) {
        val its = items(); val txt = MainActivity.stagedText.value
        if (its.isEmpty() && txt.isBlank()) { pick.launch(arrayOf("*/*")); return }
        val why = Waits.blocked(ctx, its); if (why != null) { status = why; return }
        val (named, title, note) = Bundle1.take(its); Waits.add(ctx, t.id, t.name, named, txt, title, note)
        status = ""; MainActivity.clearStaged(); MainActivity.stagedText.value = ""; sel.clear()
    }
    /** 지금 켜져 있고 그 기기와도 짝지은 다른 내 기기가 있으면 맡길지 묻고, 없으면 켜지면 보내기로 */
    fun off(t: Trusted) {
        if (asking) return; if (items().isEmpty() || MainActivity.stagedText.value.isNotBlank()) return later(t)
        asking = true; scope.launch { val l = withContext(Dispatchers.IO) { Client.keepers(t.id) }; asking = false; if (l.isEmpty()) later(t) else keepAsk = t to l }
    }
    fun leave(to: Trusted, k: Target) {
        val its = items(); val pre = Bundle1.prefix(); val (named, title, note) = Bundle1.take(its); Sends.start(ctx, listOf(k), named, null, title, note, MainActivity.stagedDirs.map { pre + it }, MainActivity.stagedMissing.toList(), to)
        status = ""; MainActivity.clearStaged(); sel.clear()
    }
    keepAsk?.let { (t, l) -> KeepDialog(t, l, { keepAsk = null }, { k -> keepAsk = null; if (k == null) later(t) else leave(t, k) }) }
    fun sendTo(base: String, id: String?, name: String) = sendTo(listOf(Target(id, name, base)))
    fun scan() = GmsBarcodeScanning.getClient(ctx, GmsBarcodeScannerOptions.Builder().setBarcodeFormats(Barcode.FORMAT_QR_CODE).build()).startScan()
        .addOnSuccessListener { bc -> val v = bc.rawValue ?: return@addOnSuccessListener
            when {
                v.startsWith(WEB_URL) || v.startsWith("https://kgy9948.github.io/ShareNow/app/") -> ctx.startActivity(Intent(ctx, P2PActivity::class.java).setData(Uri.parse(v)))   // 인터넷 P2P 링크: 앱 안에서 받기
                v.startsWith("https://kgy9948.github.io/PassOver") || v.startsWith("https://kgy9948.github.io/ShareNow") -> ctx.startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(v)))
                v.startsWith("http://") && !v.contains("/s/") -> scope.launch {
                    val base = Uri.parse(v).let { "http://${it.host}:${if (it.port > 0) it.port else DEFAULT_PORT}" }
                    try { val o = withContext(Dispatchers.IO) { Client.info(base) }; sendTo(base, o.getString("id"), o.optString("name")) } catch (e: Exception) { status = L("그 기기에 닿지 못했습니다: ", "Cannot reach it: ") + e.message }
                }
                v.startsWith("http://") || v.startsWith("https://") -> try { ctx.startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(v))) } catch (_: Exception) { status = v }
                else -> status = L("PassOver 의 QR 이 아닙니다: ", "Not a PassOver QR: ") + v.take(200)   // 전화 걸기 · 다른 앱 열기 같은 주소를 바로 실행하지 않음
            } }
        .addOnFailureListener { status = L("QR 스캐너를 열 수 없습니다 (Google Play 서비스 필요)", "Cannot open the QR scanner (needs Google Play services)") }

    LookCard()
    NowCard(L("보낼 것", "What to send")) {
        if (MainActivity.staged.isEmpty()) Sub(L("다른 앱의 '공유 → PassOver' 로 오거나, 아래에서 고르세요.", "Come here from another app's Share → PassOver, or pick below."))
        if (MainActivity.staged.size > 1) Sub(L("${MainActivity.staged.size}개 · ${niceSize(MainActivity.staged.sumOf { it.size })}", "${MainActivity.staged.size} files · ${niceSize(MainActivity.staged.sumOf { it.size })}"))
        if (MainActivity.staged.size > 20) Btn(L("모두 비우기", "Clear all"), Icons.Outlined.Close) { MainActivity.clearStaged() }
        if (MainActivity.stagedMissing.isNotEmpty()) Text(L("⚠ 열 수 없어 빠지는 폴더: ", "⚠ Folders that can't be opened and will be missing: ") + MainActivity.stagedMissing.take(3).joinToString(", "), color = p.danger, fontSize = 13.sp)
        MainActivity.staged.take(20).forEach { f -> Row(verticalAlignment = Alignment.CenterVertically) { Icon(Icons.Outlined.Description, null, tint = p.sub, modifier = Modifier.size(18.dp)); Spacer(Modifier.width(8.dp)); Text(f.name, Modifier.weight(1f), maxLines = 1, overflow = TextOverflow.Ellipsis, color = p.text); Sub(niceSize(f.size)); IconButton({ MainActivity.staged.remove(f) }) { Icon(Icons.Outlined.Close, null, tint = p.sub) } } }
        if (MainActivity.staged.size > 20) Sub("… +${MainActivity.staged.size - 20}")
        OutlinedTextField(MainActivity.stagedText.value, { MainActivity.stagedText.value = it }, Modifier.fillMaxWidth(), placeholder = { Text(L("보낼 글 · 링크 (선택)", "Text or link (optional)")) }, maxLines = 5, shape = RoundedCornerShape(11.dp))
        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            Btn(L("파일 고르기", "Choose files"), Icons.Outlined.Add) { pick.launch(arrayOf("*/*")) }
            Btn(L("폴더", "Folder"), Icons.Outlined.Folder) { try { pickDir.launch(null) } catch (_: Exception) {} }
            Btn(L("클립보드", "Clipboard"), Icons.Outlined.ContentPaste) { ctx.getSystemService(ClipboardManager::class.java).primaryClip?.getItemAt(0)?.coerceToText(ctx)?.let { MainActivity.stagedText.value = it.toString() } }
        }
        BundleFields()
        Toggle(L("상대에게 이미 있는 파일은 빼기", "Leave out files they already have"), L("짝지은 기기에 똑같은 파일이 있으면 보내지 않습니다", "Identical files on the paired device are not sent again"), Store.skipSame.value) { Store.skipSame.value = it; Store.save() }
    }
    if (status.isNotEmpty()) NowCard { Text(status, color = p.text) }
    if (Sends.jobs.isNotEmpty()) NowCard(L("보내는 중 · 보낸 것", "Sending")) {
        Sends.jobs.take(6).forEach { JobRow(it) }
        if (Sends.active) { Sub(L("앱을 나가거나 화면을 꺼도 끝까지 보냅니다. 알림에서도 취소할 수 있습니다.", "Keeps sending if you leave the app or turn the screen off. You can cancel from the notification too."))
            if (Sends.jobs.count { it.active } > 1) Btn(L("모두 취소", "Cancel all"), Icons.Outlined.Close) { Sends.cancelAll() } }
        else Btn(L("목록 비우기", "Clear list"), Icons.Outlined.Close) { Sends.jobs.clear() }
    }

    WaitCard()

    NowCard(L("주변 기기", "Nearby devices"), L("같은 Wi-Fi 의 PassOver (PC · 폰 · Linux). 누르면 보냅니다.", "PassOver on this Wi-Fi (PC, phone, Linux). Tap to send.")) {
        if (Node.peers.isEmpty()) Sub(L("아직 없습니다. 상대 기기에서 PassOver 를 켜거나, 그 기기의 QR 을 찍으세요.", "None yet. Open PassOver on the other device, or scan its QR."))
        Node.peers.forEach { pe -> Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(12.dp)).clickable { sendTo(pe.base, pe.id, pe.name) }.background(p.surface2).padding(start = 2.dp, top = 6.dp, end = 12.dp, bottom = 6.dp), verticalAlignment = Alignment.CenterVertically) {
            Checkbox(pe.id in sel, { on -> if (on) sel += pe.id else sel -= pe.id })
            Icon(when (pe.os) { "android", "ios" -> Icons.Outlined.PhoneAndroid; "linux", "macos" -> Icons.Outlined.Terminal; else -> Icons.Outlined.Computer }, null, tint = p.accent)
            Spacer(Modifier.width(10.dp)); Column(Modifier.weight(1f)) { Text(pe.name, color = p.text, fontWeight = FontWeight.SemiBold); Sub(pe.os + " · " + pe.addr + (if (pe.via.isNotEmpty()) " · " + pe.via else "") + if (Store.trusted.any { it.id == pe.id }) L(" · 짝지음", " · paired") else "") }
            Icon(Icons.Outlined.Send, null, tint = p.sub) } }
        Store.trusted.filter { t -> Node.peers.none { it.id == t.id } }.forEach { t -> Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(12.dp)).clickable { off(t) }.background(p.surface2.copy(alpha = 0.55f)).padding(start = 16.dp, top = 10.dp, end = 12.dp, bottom = 10.dp), verticalAlignment = Alignment.CenterVertically) {
            Icon(Icons.Outlined.Schedule, null, tint = p.sub); Spacer(Modifier.width(12.dp)); Column(Modifier.weight(1f)) { Text(t.name, color = p.sub, fontWeight = FontWeight.SemiBold); Sub(L("지금 안 보임 · 누르면 켜지면 보냅니다", "Not visible now · tap to send when it's on")) } } }
        val chosen = Node.peers.filter { it.id in sel }
        if (chosen.isNotEmpty()) Btn(L("고른 ${chosen.size}대에 한 번에 보내기", "Send to ${chosen.size} at once"), Icons.Outlined.Send, primary = true) { sendTo(chosen.map { Target(it.id, it.name, it.base) }) }
        else if (Node.peers.size >= 2) Sub(L("왼쪽 칸을 여러 개 고르면 한 번에 보냅니다.", "Tick several to send to all of them at once."))
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) { Btn(L("QR 찍기", "Scan QR"), Icons.Outlined.QrCodeScanner, primary = chosen.isEmpty()) { scan() }; Btn(L("다시 찾기", "Refresh"), Icons.Outlined.Refresh) { Node.refresh() } }
        Sub(L("다른 앱의 '공유' 메뉴에도 최근에 보낸 기기 · 짝지은 기기가 바로 뜹니다.", "Recent and paired devices also show up directly in other apps' Share menu."))
    }

    NowCard(L("앱이 없는 기기로", "To devices without the app")) {
        Grid2(
            Triple(L("QR · 링크", "QR & link"), Icons.Outlined.QrCode2) { val its = items(); if (its.isEmpty() && MainActivity.stagedText.value.isBlank()) pick.launch(arrayOf("*/*")) else { val s = Node.createShare(its, MainActivity.stagedText.value.ifBlank { null }); linkUrl = (Node.mainUrl() ?: "http://?/").removeSuffix("/") + "/s/" + s.token } },
            Triple(L("인터넷 너머로 (P2P)", "Over the internet (P2P)"), Icons.Outlined.Public) {
                P2PActivity.staged = items(); ctx.startActivity(Intent(ctx, P2PActivity::class.java)); if (P2PActivity.staged.isNotEmpty()) MainActivity.staged.clear() },
            Triple(L("Wi-Fi 없이 (핫스팟)", "No Wi-Fi (hotspot)"), Icons.Outlined.WifiTethering) { startHotspot(ctx as MainActivity) { h -> hotspot = h
                if (h == null) status = L("핫스팟을 켜지 못했습니다. 권한 · 위치 · 모바일 핫스팟 상태를 확인하세요.", "Could not start the hotspot. Check permissions, location and mobile hotspot.")
                else { val its = items(); val txt = MainActivity.stagedText.value.ifBlank { null }
                    // 골라 둔 것이 있으면 그 파일 받기 링크, 없으면 이 폰으로 보내기 · 받기 페이지
                    hotPath = if (its.isNotEmpty() || txt != null) "/s/" + Node.createShare(its, txt, 1).token.also { MainActivity.staged.clear(); MainActivity.stagedText.value = "" } else "/" } } },
            Triple(L("블루투스 · 다른 앱", "Bluetooth & other apps"), Icons.Outlined.Bluetooth) {
                val its = items(); val all = if (its.isEmpty() && MainActivity.stagedText.value.isNotBlank()) null else its
                val i = if (all == null) Intent(Intent.ACTION_SEND).setType("text/plain").putExtra(Intent.EXTRA_TEXT, MainActivity.stagedText.value)
                    else if (all.size == 1) Intent(Intent.ACTION_SEND).setType(all[0].mime).putExtra(Intent.EXTRA_STREAM, all[0].uri)
                    else Intent(Intent.ACTION_SEND_MULTIPLE).setType("*/*").putParcelableArrayListExtra(Intent.EXTRA_STREAM, ArrayList(all.map { it.uri }))
                if (all != null && all.isEmpty()) pick.launch(arrayOf("*/*")) else ctx.startActivity(Intent.createChooser(i.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION), null))
            })
        hotspot?.let { (ssid, pass) ->
            Sub(L("받는 기기에 Wi-Fi 가 없거나 다른 망이어도 됩니다. 이 폰이 인터넷 없는 Wi-Fi 를 열고, 그 Wi-Fi 로 바로 주고받습니다 (모바일 데이터를 쓰지 않음).", "The other device can have no Wi-Fi or be on another network. This phone opens an offline Wi-Fi and files go straight over it (no mobile data used)."))
            Text(L("1. 상대 기기 카메라로 이 Wi-Fi QR 을 찍어 연결", "1. Scan this Wi-Fi QR with the other device's camera to join"), fontWeight = FontWeight.SemiBold, color = p.text)
            QrImage("WIFI:T:WPA;S:${ssid.replace(";", "\\;")};P:${pass.replace(";", "\\;")};;", 200); Sub("$ssid · $pass")
            val ip = hotspotIp(); if (ip != null) { val u = "http://$ip:${Node.port}$hotPath"
                Text(if (hotPath == "/") L("2. 연결되면 이 QR 로 열어 보내기 · 받기 (앱 없어도 됨)", "2. Then open this QR to send or receive (no app needed)") else L("2. 연결되면 이 QR 로 열어 받기 (1시간)", "2. Then open this QR to download (1 hour)"), fontWeight = FontWeight.SemiBold, color = p.text)
                QrImage(u, 200); Sub(u) }
            Btn(L("핫스팟 끄기", "Turn hotspot off"), Icons.Outlined.Close) { try { hotspotRes?.close() } catch (_: Exception) {}; hotspotRes = null; hotspot = null }
        }
        linkUrl?.let { u ->
            Text(L("같은 Wi-Fi 에서 이 QR 을 찍거나 링크를 열면 받습니다 (24시간 · 이 폰의 받기가 켜져 있는 동안)", "On the same Wi-Fi, scan or open to download (24 h, while receiving is on)"), color = p.text)
            QrImage(u); Text(u, fontFamily = FontFamily.Monospace, fontSize = 12.sp, color = p.sub)
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) { Btn(L("링크 복사", "Copy link"), Icons.Outlined.ContentCopy) { copy(ctx, u) }; Btn(L("링크 공유…", "Share link…"), Icons.Outlined.Share) { ctx.startActivity(Intent.createChooser(Intent(Intent.ACTION_SEND).setType("text/plain").putExtra(Intent.EXTRA_TEXT, u), null)) } }
        }
    }
    HistoryCard()
}

@Composable
private fun JobRow(j: SendJob) {
    val p = LP.current
    Column(Modifier.fillMaxWidth().clip(RoundedCornerShape(12.dp)).background(p.surface2).padding(12.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text("${j.title} → ${j.target.name}", Modifier.weight(1f), color = p.text, fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis)
            if (j.active) TextButton({ j.cancel() }) { Text(L("취소", "Cancel"), color = p.danger) }
        }
        if (j.state == SState.Sending && j.total > 0) {
            LinearProgressIndicator({ j.sent.toFloat() / j.total }, Modifier.fillMaxWidth())
            val spd = j.speed
            Sub("${j.sent * 100 / j.total}% · ${niceSize(j.sent)} / ${niceSize(j.total)}" + if (spd > 0) " · ${niceSize(spd.toLong())}/s · " + L("남은 시간 ", "") + niceEta((j.total - j.sent) / spd) + L("", " left") else "")
        } else Text(j.msg, fontSize = 13.sp, color = when (j.state) { SState.Failed -> p.danger; SState.Done -> p.good; else -> p.sub })
    }
}

/** 받은 파일 저장 위치: 폴더 고르기(SD · USB 도) · 기본으로 · 보낸 기기별 폴더 */
@Composable
private fun SaveCard() {
    val ctx = LocalContext.current; val p = LP.current
    var tick by remember { mutableIntStateOf(0) }
    val pick = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocumentTree()) { u -> if (u != null) { SaveTo.choose(ctx, u); tick++ } }
    NowCard(L("받은 파일 저장 위치", "Where received files go"), L("SD 카드 · USB 저장소의 폴더도 고를 수 있습니다", "Folders on an SD card or USB drive work too")) {
        key(tick, Store.saveTree) {
            Text(SaveTo.label(ctx), color = p.text, fontWeight = FontWeight.SemiBold)
            if (Store.saveTree != null && (SaveTo.lost || !SaveTo.usable(ctx)))
                Text(L("⚠ 고른 폴더를 쓸 수 없어 다운로드/PassOver 에 받고 있습니다 (폴더가 지워졌거나 USB · SD 를 뺐거나 권한이 풀림). 다시 고르세요.", "⚠ The chosen folder can't be used, so files go to Download/PassOver (folder deleted, USB/SD removed or permission lost). Choose it again."), color = p.danger, fontSize = 13.sp)
        }
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            Btn(L("폴더 고르기", "Choose folder"), Icons.Outlined.Folder, primary = true) { try { pick.launch(Store.saveTree?.let { Uri.parse(it) }) } catch (_: Exception) {} }
            if (Store.saveTree != null) Btn(L("기본으로", "Default"), Icons.Outlined.Close) { SaveTo.reset(ctx); tick++ }
        }
        var per by remember { mutableStateOf(Store.lab("lab.senderFolders")) }
        Toggle(L("보낸 기기별 폴더에 나눠 받기", "A folder per sending device"), L("저장 위치 안에 '보낸 기기 이름' 폴더를 만들어 담습니다", "Files go into a folder named after the sending device"), per) { per = it; Store.setLab("lab.senderFolders", it) }
    }
}

/** 주고받은 기록: 다시 보내기 · 열기 · 복사 */
@Composable
private fun HistoryCard() {
    val ctx = LocalContext.current; val p = LP.current
    val fmt = remember { java.text.SimpleDateFormat("M/d HH:mm", java.util.Locale.getDefault()) }
    val scope = rememberCoroutineScope(); var take by remember { mutableStateOf<Hist?>(null) }; take?.let { RecallDialog(it) { take = null } }
    NowCard(L("주고받은 기록", "History")) {
        var find by rememberSaveable { mutableStateOf("") }; var all by rememberSaveable { mutableStateOf(false) }
        if (History.items.size > 3) OutlinedTextField(find, { find = it; all = false }, Modifier.fillMaxWidth(), placeholder = { Text(L("기록에서 찾기", "Find in the history")) }, singleLine = true, shape = RoundedCornerShape(11.dp), keyboardOptions = Ok)
        val found = History.items.filter { it.has(find) }; if (found.isEmpty() && find.isNotBlank()) Sub(L("찾는 기록이 없습니다", "Nothing found in the history"))
        if (History.items.isEmpty()) Sub(L("아직 주고받은 것이 없습니다", "Nothing sent or received yet"))
        found.take(if (all) 200 else 15).forEach { h -> Row(verticalAlignment = Alignment.CenterVertically) {
            Column(Modifier.weight(1f)) {
                Text(if (h.out) "↑ ${h.title} → ${h.peer}" else "↓ ${h.title} ← ${h.peer}", color = if (h.ok) p.text else p.danger, maxLines = 1, overflow = TextOverflow.Ellipsis)
                Sub(fmt.format(java.util.Date(h.at)) + " · " + h.state + if (h.ok && h.bytes > 0) " · " + niceSize(h.bytes) else "")
                h.note?.let { Text("“${shortText(it)}”", fontSize = 13.sp, color = p.text) }
                val day = System.currentTimeMillis() - h.at < RECALL_MS
                if (h.out && h.keeper != null) TextButton({ scope.launch { val m = withContext(Dispatchers.IO) { try { val b = Route.find(ctx, h.keeper, listOf(h.base))?.base ?: throw java.io.IOException(L("맡은 기기에 닿지 않습니다. 켜져 있어야 물릴 수 있습니다.", "The keeping device can't be reached. It has to be on."))
                    val st = Client.takeKept(b, h.keeper, h.xid!!); History.update(ctx, h.xid, true) { if (st == "back") it.with(state = L("맡긴 것을 도로 물림", "Taken back from the keeper"), ok = false, keeper = null) else it.with(keeper = null) }
                    if (st == "back") L("맡은 기기에서 지웠습니다. 전해지지 않습니다.", "Deleted on the keeping device. It will not be handed over.") else L("이미 전해 주었거나 지워, 물릴 것이 없습니다.", "Nothing to take back: already handed over or deleted.") } catch (e: Exception) { e.message ?: "" } }; Toast.makeText(ctx, m, Toast.LENGTH_LONG).show() } }, contentPadding = PaddingValues(end = 12.dp)) { Text(L("도로 물리기", "Take back")) }
                if (h.out && ((h.canTake && day) || h.canGoOn)) Row {
                    if (h.canTake && day) TextButton({ take = h }, contentPadding = PaddingValues(end = 12.dp)) { Text(L("거두기…", "Take back…")) }
                    if (h.canGoOn) TextButton({
                        val its = h.uris.mapIndexedNotNull { k, u -> describe(ctx, Uri.parse(u))?.let { s -> SharedItem(s.uri, h.names.getOrNull(k) ?: s.name, s.size, s.mime) } }
                        val why = if (its.size != h.uris.size) L("원본 파일을 더 이상 열 수 없습니다", "The original files can't be opened anymore") else Waits.add(ctx, h.peerId!!, h.peer, its, null, h.bundle, h.note, h.xid)
                        if (why == null) History.update(ctx, h.xid!!, true) { it.with(canGoOn = false) } else Toast.makeText(ctx, why, Toast.LENGTH_LONG).show()
                    }, contentPadding = PaddingValues(end = 12.dp)) { Text(L("켜지면 이어 보내기", "Continue when it's back")) }
                }
            }
            when {
                h.out && h.uris.isNotEmpty() -> TextButton({
                    val its = h.uris.mapIndexedNotNull { k, u -> describe(ctx, Uri.parse(u))?.let { s -> SharedItem(s.uri, h.names.getOrNull(k) ?: s.name, s.size, s.mime) } }
                    if (its.size == h.uris.size) { MainActivity.staged.addAll(its); Toast.makeText(ctx, L("보낼 것에 다시 넣었습니다", "Added back to What to send"), Toast.LENGTH_SHORT).show() }
                    else Toast.makeText(ctx, L("원본 파일을 더 이상 열 수 없습니다", "The original files can't be opened anymore"), Toast.LENGTH_SHORT).show()
                }) { Text(L("다시", "Again")) }
                h.out && h.text != null -> TextButton({ MainActivity.stagedText.value = h.text }) { Text(L("다시", "Again")) }
                !h.out && h.ok && h.uris.isNotEmpty() -> TextButton({
                    Ledger.opened(ctx, h.uris)
                    val v = if (h.uris.size == 1) Intent(Intent.ACTION_VIEW, Uri.parse(h.uris[0])).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION) else Intent(android.app.DownloadManager.ACTION_VIEW_DOWNLOADS)
                    try { ctx.startActivity(v) } catch (_: Exception) { try { ctx.startActivity(Intent(android.app.DownloadManager.ACTION_VIEW_DOWNLOADS)) } catch (_: Exception) {} }
                }) { Text(L("열기", "Open")) }
                !h.out && h.text != null -> TextButton({ copy(ctx, h.text) }) { Text(L("복사", "Copy")) }
            }
        } }
        if (!all && found.size > 15) TextButton({ all = true }) { Text(L("더 보기", "Show more")) }
        if (History.items.isNotEmpty()) TextButton({ History.clear(ctx) }) { Text(L("기록 지우기", "Clear history"), color = p.danger) }
    }
}

@Composable
private fun Grid2(vararg t: Triple<String, ImageVector, () -> Unit>) {
    val p = LP.current
    t.toList().chunked(2).forEach { row -> Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) { row.forEach { (n, ic, f) ->
        Column(Modifier.weight(1f).clip(RoundedCornerShape(12.dp)).background(p.surface2).clickable(onClick = f).padding(14.dp)) {
            Box(Modifier.size(36.dp).clip(CircleShape).background(p.selBg), contentAlignment = Alignment.Center) { Icon(ic, null, tint = p.accent, modifier = Modifier.size(20.dp)) }
            Spacer(Modifier.height(8.dp)); Text(n, color = p.text, fontWeight = FontWeight.SemiBold, fontSize = 14.sp) } }
        if (row.size == 1) Spacer(Modifier.weight(1f)) } }
}

private fun copy(c: android.content.Context, t: String) { c.getSystemService(ClipboardManager::class.java).setPrimaryClip(ClipData.newPlainText("PassOver", t)); if (Build.VERSION.SDK_INT < 33) Toast.makeText(c, L("복사했습니다", "Copied"), Toast.LENGTH_SHORT).show() }

private var hotspotRes: WifiManager.LocalOnlyHotspotReservation? = null
private fun hotspotIp(): String? = try { java.net.NetworkInterface.getNetworkInterfaces().toList().filter { it.isUp && (it.name.startsWith("ap") || it.name.startsWith("swlan") || it.name == "wlan1") }
    .flatMap { it.inetAddresses.toList() }.filterIsInstance<java.net.Inet4Address>().firstOrNull()?.hostAddress } catch (e: Exception) { null }

/** Wi-Fi 다이렉트: 폰이 로컬 전용 핫스팟(인터넷 없음)을 열고 Wi-Fi QR 을 보여 줌 → 상대가 붙으면 이 폰의 받기 주소로 주고받기 */
@Suppress("DEPRECATION")
private fun startHotspot(a: MainActivity, done: (Pair<String, String>?) -> Unit) {
    val need = if (Build.VERSION.SDK_INT >= 33) Manifest.permission.NEARBY_WIFI_DEVICES else Manifest.permission.ACCESS_FINE_LOCATION
    if (ContextCompat.checkSelfPermission(a, need) != PackageManager.PERMISSION_GRANTED) { a.requestPermissions(arrayOf(need), 9); return }
    hotspotRes?.let { r -> done(ssidOf(r)); return }
    try {
        (a.applicationContext.getSystemService(android.content.Context.WIFI_SERVICE) as WifiManager).startLocalOnlyHotspot(object : WifiManager.LocalOnlyHotspotCallback() {
            override fun onStarted(r: WifiManager.LocalOnlyHotspotReservation) { hotspotRes = r; done(ssidOf(r)) }
            override fun onFailed(reason: Int) { done(null) }
        }, null)
    } catch (e: Exception) { done(null) }
}
@Suppress("DEPRECATION")
private fun ssidOf(r: WifiManager.LocalOnlyHotspotReservation): Pair<String, String> =
    if (Build.VERSION.SDK_INT >= 30) r.softApConfiguration.let { (it.wifiSsid?.toString()?.trim('"') ?: it.ssid ?: "") to (it.passphrase ?: "") }
    else r.wifiConfiguration!!.let { (it.SSID ?: "") to (it.preSharedKey ?: "") }

// ───────────── 받기 · 기기 ─────────────
@Composable
private fun ReceivePage() {
    val ctx = LocalContext.current; val p = LP.current; val scope = rememberCoroutineScope()
    SaveCard()
    RulesCard()
    val on = Node.running.value
    var auto by remember { mutableStateOf(Store.autoAccept) }
    NowCard(L("이 폰으로 받기", "Receive on this phone"), L("같은 Wi-Fi 의 PC · 폰 · 브라우저가 이 QR 을 찍으면 앱 없이도 이 폰으로 보낼 수 있습니다.", "Devices and browsers on this Wi-Fi can scan this QR to send here, no app needed.")) {
        Toggle(L("받기 켜기", "Receiving"), L("켜 둔 동안 알림이 하나 떠 있습니다", "Shows one notification while on"), on) { if (it) NodeService.start(ctx) else NodeService.stop(ctx) }
        val url = Node.mainUrl()
        if (on && url != null) { QrImage(url); Text(url, fontFamily = FontFamily.Monospace, color = p.text); Btn(L("주소 복사", "Copy address"), Icons.Outlined.ContentCopy) { copy(ctx, url) } }
        else if (on) Sub(L("Wi-Fi 에 연결되어 있지 않습니다", "Not connected to Wi-Fi"))
        Toggle(L("짝지은 기기에만 보이기", "Visible to paired devices only"), L("모르는 기기의 목록에 나오지 않고, 그쪽에서 오는 것은 묻지도 않고 거절합니다. PIN 을 띄운 10분과 직접 만든 링크는 열립니다 (공공 Wi-Fi 에서 권장)", "Unknown devices don't see this phone and are refused without asking. It stays open for 10 minutes after showing a PIN and for links you make (recommended on public Wi-Fi)"), Store.hidden.value) { Store.hidden.value = it; Store.save(); Node.refresh() }
        Toggle(L("모든 기기에서 묻지 않고 받기", "Accept from everyone without asking"), L("끄면 짝지은 기기만 바로 받고, 나머지는 받을지 묻습니다 (권장)", "Off: only paired devices skip the question (recommended)"), auto) { auto = it; Store.autoAccept = it; Store.save() }
        Toggle(L("보낸 기기가 거둘 수 있게 하기", "Let the sender take files back"), L("받은 지 하루 안에, 아직 열지 않은 파일만 · 거두면 알려 드립니다", "Within a day, only files you haven't opened · you are told"), Store.allowRecall.value) { Store.allowRecall.value = it; Store.save() }
        var name by rememberSaveable { mutableStateOf(Store.name) }; val focus = androidx.compose.ui.platform.LocalFocusManager.current
        fun saveName() { Store.name = name.trim().ifEmpty { Build.MODEL }; name = Store.name; Store.save(); Node.refresh(); focus.clearFocus() }
        OutlinedTextField(name, { name = it }, Modifier.fillMaxWidth(), label = { Text(L("이 기기 이름", "Device name")) }, singleLine = true, shape = RoundedCornerShape(11.dp), keyboardOptions = Ok, keyboardActions = KeyboardActions(onDone = { saveName() }),
            trailingIcon = { TextButton({ saveName() }) { Text(L("바꾸기", "Save")) } })
    }
    NowCard(L("짝짓기", "Pairing"), L("짝지은 기기끼리는 묻지 않고 바로 받고, 클립보드도 주고받습니다.", "Paired devices send without asking and can share the clipboard.")) {
        var showPin by rememberSaveable { mutableStateOf<String?>(null) }
        Btn(L("이 폰의 PIN 보기 (10분)", "Show this phone's PIN (10 min)"), Icons.Outlined.Lock) { showPin = Node.currentPin(true) }
        showPin?.let { Text(it.chunked(3).joinToString(" "), fontSize = 34.sp, fontWeight = FontWeight.Bold, color = p.accent, letterSpacing = 4.sp); Sub(L("상대 기기의 '짝짓기'에 이 PIN 을 넣으세요", "Enter this PIN on the other device")) }
        var addr by rememberSaveable { mutableStateOf("") }; var pin by rememberSaveable { mutableStateOf("") }; var msg by rememberSaveable { mutableStateOf("") }
        Sub(L("다른 기기와 짝짓기: 그 기기를 고르거나 주소를 넣고, 그 기기에 뜬 PIN 을 넣으세요.", "Pair with another device: pick it or enter its address, then its PIN."))
        if (Node.peers.isNotEmpty()) Row(Modifier.horizontalScroll(rememberScrollState()), horizontalArrangement = Arrangement.spacedBy(6.dp)) { Node.peers.forEach { pe -> FilterChip(addr == pe.base, { addr = pe.base }, { Text(pe.name) }) } }
        OutlinedTextField(addr, { addr = it }, Modifier.fillMaxWidth(), label = { Text(L("주소 (예: 192.168.0.5:47290)", "Address (e.g. 192.168.0.5:47290)")) }, singleLine = true, shape = RoundedCornerShape(11.dp))
        fun go() { if (addr.isBlank() || pin.length < 6) { msg = L("기기 주소와 PIN 6자리를 넣으세요", "Enter the device's address and its 6-digit PIN"); return }; msg = L("짝짓는 중…", "Pairing…"); val b = normBase(addr); scope.launch { msg = try { val t = withContext(Dispatchers.IO) { Client.pair(b, pin) }; pin = ""; L("✓ ${t.name} 와 짝지었습니다", "✓ Paired with ${t.name}") + if (t.fresh) L(" · 주고받는 것을 모두 암호화합니다", " · everything between you is encrypted") else L(" · 상대가 옛 버전이라 암호화하지 않습니다. 업데이트한 뒤 다시 짝지으세요.", " · not encrypted, because the other side has an older version. Update it and pair again.") } catch (e: Exception) { L("실패: ", "Failed: ") + e.message } } }
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            OutlinedTextField(pin, { pin = it.filter(Char::isDigit).take(6) }, Modifier.weight(1f), label = { Text("PIN") }, singleLine = true, shape = RoundedCornerShape(11.dp), keyboardOptions = Ok.copy(keyboardType = androidx.compose.ui.text.input.KeyboardType.Number), keyboardActions = KeyboardActions(onDone = { go() }))
            Btn(L("짝짓기", "Pair"), Icons.Outlined.Link, primary = true) { go() }
        }
        if (msg.isNotEmpty()) Text(msg, color = p.text)
        Store.trusted.forEach { t -> Row(verticalAlignment = Alignment.CenterVertically) { Icon(Icons.Outlined.VerifiedUser, null, tint = p.good, modifier = Modifier.size(18.dp)); Spacer(Modifier.width(8.dp)); Column(Modifier.weight(1f)) { Text(t.name, color = p.text); Text(if (t.fresh) L("암호화", "Encrypted") else if (t.locks) L("암호화 · 다시 짝지으면 새 열쇠를 씁니다", "Encrypted · pair again for a fresh key") else L("암호화 안 함 (옛 버전)", "Not encrypted (older version)"), fontSize = 12.sp, color = if (t.locks) p.sub else p.danger) }; TextButton({ Store.trusted.remove(t); Store.save() }) { Text(L("풀기", "Forget"), color = p.danger) } } }
    }
    NowCard(L("다른 망의 기기 (Tailscale 등)", "Devices on other networks (Tailscale etc.)"), L("주소를 넣어 두면 '주변 기기'에 늘 보입니다.", "Saved addresses always show under Nearby devices.")) {
        var a by rememberSaveable { mutableStateOf("") }; fun add() { if (a.isNotBlank()) { if (a.trim() !in Store.manual) Store.manual += a.trim(); Store.save(); a = ""; Node.refresh() } }
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) { OutlinedTextField(a, { a = it }, Modifier.weight(1f), placeholder = { Text("100.64.1.2:47290") }, singleLine = true, shape = RoundedCornerShape(11.dp), keyboardOptions = Ok, keyboardActions = KeyboardActions(onDone = { add() }))
            Btn(L("추가", "Add"), Icons.Outlined.Add) { add() } }
        Store.manual.forEach { m -> Row(verticalAlignment = Alignment.CenterVertically) { Text(m, Modifier.weight(1f), color = p.text, fontFamily = FontFamily.Monospace); TextButton({ Store.manual.remove(m); Store.save(); Node.peers.removeAll { it.manual }; Node.refresh() }) { Text(L("빼기", "Remove"), color = p.danger) } } }
    }
    NowCard(L("받은 것", "Received")) {
        if (Node.incoming.isEmpty() && Node.texts.isEmpty()) Sub(L("아직 없습니다. 받은 파일은 다운로드/PassOver 에 저장됩니다.", "Nothing yet. Files go to Download/PassOver."))
        Node.texts.take(20).forEach { m -> Row(verticalAlignment = Alignment.CenterVertically) { Icon(Icons.Outlined.Message, null, tint = p.accent, modifier = Modifier.size(18.dp)); Spacer(Modifier.width(8.dp)); Column(Modifier.weight(1f)) { Text(m.text, color = p.text, maxLines = 3, overflow = TextOverflow.Ellipsis); Sub(m.fromName) }; IconButton({ copy(ctx, m.text) }) { Icon(Icons.Outlined.ContentCopy, null, tint = p.sub) } } }
        Node.incoming.take(30).forEach { inc -> Column { Row(verticalAlignment = Alignment.CenterVertically) {
            Icon(Icons.Outlined.Download, null, tint = p.accent, modifier = Modifier.size(18.dp)); Spacer(Modifier.width(8.dp))
            Column(Modifier.weight(1f)) { Text(inc.files.first().name + if (inc.files.size > 1) L(" 외 ${inc.files.size - 1}개", " +${inc.files.size - 1}") else "", color = p.text, maxLines = 1, overflow = TextOverflow.Ellipsis)
                Sub(inc.fromName + " · " + niceSize(inc.total) + " · " + when (inc.state.value) { XState.Asking -> L("묻는 중", "asking"); XState.Receiving -> L("받는 중", "receiving") + inc.speed.let { sp -> if (sp > 0) " · ${niceSize(sp.toLong())}/s · " + niceEta(inc.eta) else "" }; XState.Done -> L("받음 ✓", "done ✓"); XState.Rejected -> L("거절함", "declined"); XState.Failed -> L("실패 ", "failed ") + (inc.error ?: "") }) }
            if (inc.state.value == XState.Done && inc.files.size == 1) IconButton({ inc.files[0].uri?.let { u -> Ledger.opened(ctx, listOf(u.toString())); try { ctx.startActivity(Intent(Intent.ACTION_VIEW).setDataAndType(u, ctx.contentResolver.getType(u)).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)) } catch (_: Exception) {} } }) { Icon(Icons.Outlined.OpenInNew, null, tint = p.sub) } }
            if (inc.state.value == XState.Receiving) LinearProgressIndicator({ inc.progress.value }, Modifier.fillMaxWidth()) } }
        Btn(L("받은 폴더 열기", "Open downloads"), Icons.Outlined.Folder) { try { ctx.startActivity(Intent(android.app.DownloadManager.ACTION_VIEW_DOWNLOADS)) } catch (_: Exception) {} }
    }
}
private fun normBase(a: String): String { val s = a.trim().removeSuffix("/"); val b = if (s.startsWith("http")) s else "http://$s"; return if (Regex(":\\d+$").containsMatchIn(b.substringAfter("://"))) b else "$b:$DEFAULT_PORT" }

/** 확인 키가 '완료' 인 한 줄 칸 */
private val Ok = androidx.compose.foundation.text.KeyboardOptions(imeAction = androidx.compose.ui.text.input.ImeAction.Done)

// ───────────── 클라우드 메모 ─────────────
/** 쓰던 메모 (prefs memoDraft) */
object MemoDraft {
    val name = mutableStateOf<String?>(null); val text = mutableStateOf(""); var was = ""
    init { Store.prefs.getString("memoDraft", null)?.let { try { val o = org.json.JSONObject(it); name.value = o.strOrNull("name"); text.value = o.optString("text"); was = o.optString("was") } catch (_: Exception) {} } }
    val dirty get() = text.value != was && text.value.isNotBlank()
    fun keep() = Store.prefs.edit().apply { if (dirty) putString("memoDraft", org.json.JSONObject().put("name", name.value).put("text", text.value).put("was", was).toString()) else remove("memoDraft") }.apply()
}
@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun MemoPage() {
    val ctx = LocalContext.current; val p = LP.current; val scope = rememberCoroutineScope()
    var token by remember { mutableStateOf(Store.gistToken) }; var memos by remember { mutableStateOf<List<Gist.Memo>>(emptyList()) }
    // 쓰던 메모는 다른 화면에 다녀오거나 폰을 돌리거나 앱이 꺼져도 남음
    var cur by MemoDraft.name; var text by MemoDraft.text; var msg by remember { mutableStateOf("") }; var leave by remember { mutableStateOf<(() -> Unit)?>(null) }
    LaunchedEffect(text) { kotlinx.coroutines.delay(400); MemoDraft.keep() }
    DisposableEffect(Unit) { onDispose { MemoDraft.keep() } }
    fun safely(f: () -> Unit) { if (MemoDraft.dirty) leave = f else f() }
    leave?.let { f -> AlertDialog(onDismissRequest = { leave = null }, title = { Text(L("쓰던 메모를 저장하지 않았습니다", "This memo is not saved")) }, text = { Text(L("계속하면 쓰던 글이 사라집니다.", "What you wrote is lost if you go on.")) },
        confirmButton = { Button({ leave = null; f() }) { Text(L("버리고 계속", "Discard it")) } }, dismissButton = { TextButton({ leave = null }) { Text(L("계속 쓰기", "Keep writing")) } }) }
    fun load() = scope.launch { if (Store.gistToken.isEmpty()) { msg = L("GitHub 토큰을 넣으면 메모를 불러옵니다", "Enter a GitHub token to load memos"); return@launch }
        msg = L("불러오는 중…", "Loading…"); msg = try { memos = withContext(Dispatchers.IO) { Gist.list() }; L("${memos.size}개 · 내 GitHub 비밀 Gist", "${memos.size} memos · your private Gist") } catch (e: Exception) { e.message ?: "" } }
    LaunchedEffect(Unit) { load() }
    NowCard(L("메모", "Memo"), L("PC · 웹과 같은 메모입니다. 토큰 없이도 '웹 메모 링크'는 됩니다 (서버에 올리지 않음).", "Same memos as the PC and web. 'Web memo link' works without a token (nothing is uploaded).")) {
        OutlinedTextField(text, { text = it }, Modifier.fillMaxWidth().heightIn(min = 160.dp), placeholder = { Text(L("메모", "Memo")) }, shape = RoundedCornerShape(11.dp))
        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            Btn(L("Gist 에 저장", "Save to Gist"), Icons.Outlined.CloudUpload, primary = true) { scope.launch { msg = try { val wrote = text; cur = withContext(Dispatchers.IO) { Gist.save(cur, wrote) }; MemoDraft.was = wrote; MemoDraft.keep(); load(); L("저장했습니다 ✓", "Saved ✓") } catch (e: Exception) { e.message ?: "" } } }
            Btn(L("웹 메모 링크", "Web memo link"), Icons.Outlined.Link) { if (text.isNotBlank()) { val u = webMemoUrl(text); copy(ctx, u); ctx.startActivity(Intent.createChooser(Intent(Intent.ACTION_SEND).setType("text/plain").putExtra(Intent.EXTRA_TEXT, u), null)) } }
            Btn(L("새 메모", "New"), Icons.Outlined.Add) { safely { MemoDraft.was = ""; cur = null; text = "" } }
            Btn(L("지우기", "Delete")) { val n = cur ?: return@Btn; scope.launch { msg = try { withContext(Dispatchers.IO) { Gist.delete(n) }; MemoDraft.was = ""; cur = null; text = ""; load(); L("지웠습니다", "Deleted") } catch (e: Exception) { e.message ?: "" } } }
        }
        if (msg.isNotEmpty()) Sub(msg)
        memos.forEach { m -> Text(m.text.replace(Regex("\\s+"), " ").take(90).ifEmpty { m.name }, Modifier.fillMaxWidth().clip(RoundedCornerShape(10.dp)).background(if (cur == m.name) p.selBg else p.surface2).clickable { if (cur != m.name) safely { MemoDraft.was = m.text; cur = m.name; text = m.text } }.padding(12.dp), color = p.text, maxLines = 2, overflow = TextOverflow.Ellipsis) }
    }
    NowCard(L("GitHub 연결", "GitHub"), L("'gist' 권한만 있는 토큰을 넣으세요. 이 폰에만 저장합니다.", "Enter a token with only the 'gist' scope. It stays on this phone.")) {
        OutlinedTextField(token, { token = it }, Modifier.fillMaxWidth(), visualTransformation = PasswordVisualTransformation(), singleLine = true, placeholder = { Text("ghp_…") }, shape = RoundedCornerShape(11.dp))
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) { Btn(L("저장", "Save"), primary = true) { Store.gistToken = token.trim(); Store.save(); Gist.reset(); load() }
            Btn(L("토큰 만들기", "Create token"), Icons.Outlined.OpenInNew) { ctx.startActivity(Intent(Intent.ACTION_VIEW, Uri.parse("https://github.com/settings/tokens/new?scopes=gist&description=ShareNow"))) } }
    }
}

// ───────────── 설정 ─────────────
/** 실험실 스위치: 기본 꺼짐, 위험한 것은 켤 때 한 번 더 묻기.
 *  warn(바꾸는 것, 문제, 되돌리기): 시스템을 건드리는 것 — 경고 창에서 '이해했고 켭니다' 를 눌러야 켜짐. onOn/onOff: 켜고 끌 때 할 일 */
@Composable
private fun LabToggle(key: String, title: String, sub: String, confirm: String? = null, warn: Triple<String, String, String>? = null, onOn: () -> Unit = {}, onOff: () -> Unit = {}) {
    var on by remember { mutableStateOf(Store.lab(key)) }; var ask by remember { mutableStateOf(false) }
    Toggle(title, sub, on) { v -> if (v && (confirm != null || warn != null)) ask = true else { on = v; Store.setLab(key, v); if (v) onOn() else onOff() } }
    if (ask && warn != null) AlertDialog(onDismissRequest = { ask = false }, title = { Text(L("⚠ 시스템 설정을 바꾸는 실험 기능", "⚠ A lab feature that changes system settings")) },
        text = { Column(Modifier.verticalScroll(rememberScrollState()), verticalArrangement = Arrangement.spacedBy(6.dp)) {
            Text(title, fontWeight = FontWeight.Bold)
            Text(L("바꾸는 것", "What changes"), fontWeight = FontWeight.SemiBold); Text(warn.first, fontSize = 13.sp)
            Text(L("생길 수 있는 문제", "Possible problems"), fontWeight = FontWeight.SemiBold); Text(warn.second, fontSize = 13.sp)
            Text(L("되돌리는 법", "How to undo"), fontWeight = FontWeight.SemiBold); Text(warn.third, fontSize = 13.sp) } },
        confirmButton = { Button({ on = true; Store.setLab(key, true); ask = false; onOn() }) { Text(L("이해했고 켭니다", "I understand, turn on")) } },
        dismissButton = { TextButton({ ask = false }) { Text(L("취소", "Cancel")) } })
    else if (ask) AlertDialog(onDismissRequest = { ask = false }, title = { Text(L("실험실", "Labs")) }, text = { Text(confirm ?: "") },
        confirmButton = { Button({ on = true; Store.setLab(key, true); ask = false; onOn() }) { Text(L("켜기", "Turn on")) } },
        dismissButton = { TextButton({ ask = false }) { Text(L("취소", "Cancel")) } })
}

@OptIn(ExperimentalLayoutApi::class)
@Composable
private fun SettingsPage(setTheme: (String) -> Unit) {
    val ctx = LocalContext.current; val p = LP.current
    NowCard(L("테마", "Theme")) {
        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) { listOf("auto" to L("자동", "Auto"), "light" to L("심플 라이트", "Simple light"), "dark" to L("심플 다크", "Simple dark")).forEach { (k, n) -> FilterChip(Store.theme == k, { setTheme(k) }, { Text(n) }) } }
        var boot by androidx.compose.runtime.remember { androidx.compose.runtime.mutableStateOf(NowBoot.wanted(ctx)) }
        Toggle(L("앱을 켤 때 부팅 애니메이션 보기", "Play the startup animation when the app opens"), null, boot) { boot = it; NowBoot.setWanted(ctx, it) }
        Btn(L("처음 설정 다시 하기", "Run setup again"), Icons.Outlined.Refresh) { Store.setupDone = false }
    }
    NowCard(L("실험실", "Labs"), L("시험 중인 기능 · 모두 기본은 꺼져 있습니다", "Features being tried out · all off by default")) {
        Text(L("⚠ 실험 기능은 불안정하거나 예고 없이 바뀌거나 빠질 수 있습니다. 문제가 생기면 끄세요.", "⚠ Lab features may be unstable and may change or disappear without notice. If something goes wrong, turn them off."),
            color = if (p.dark) Color(0xFFFFC14D) else Color(0xFFB06F00), fontSize = 13.sp, fontWeight = FontWeight.SemiBold)
        key(MainActivity.labsVer.intValue) {
        LabToggle("lab.speedLimit", L("🧪 보내기 속도 제한 (초당 5 MB)", "🧪 Limit send speed (5 MB/s)"), L("큰 파일을 보내는 동안에도 같은 Wi-Fi 가 느려지지 않게", "Keeps the Wi-Fi usable while big files are sent"))
        LabToggle("lab.autoOpenLinks", L("🧪 짝지은 기기가 보낸 링크 바로 열기", "🧪 Open links from paired devices right away"), L("링크(주소 하나)만 오면 브라우저로 엽니다. 앱이 뒤에 있으면 누르면 열리는 알림", "A link on its own opens in the browser; in the background you get a tap-to-open notification"),
            L("짝지은 기기가 보낸 링크를 묻지 않고 바로 엽니다. 그 기기를 다른 사람이 쓰면 원하지 않는 페이지가 열릴 수 있습니다. 켤까요?", "Links from paired devices will open without asking. If someone else uses that device, unwanted pages may open. Turn this on?"))
        LabToggle("lab.autoRetry", L("🧪 끊기면 다시 보내기 (3번까지)", "🧪 Retry when the connection drops (up to 3 times)"), L("Wi-Fi 가 끊기면 못 간 파일부터 다시 보냅니다. 짝짓지 않은 기기는 다시 수락해야 합니다", "Resends the files that didn't arrive when Wi-Fi drops. Unpaired devices must accept again"))
        }
    }
    SysLabsCard()
    NowCard("PassOver $VERSION", L("어디서나 · 어떤 기기에서나 보내고 받기. PC · 폰 · 웹 · Linux 명령줄. MIT 라이선스.", "Send and receive anywhere, on any device. PC, phone, web, Linux CLI. MIT license.")) {
        FlowRow(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            fun open(u: String) = ctx.startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(u)))
            Btn(L("웹사이트", "Website"), Icons.Outlined.Public) { open("https://kgy9948.github.io/PassOver/") }
            Btn("GitHub", Icons.Outlined.Code) { open("https://github.com/kgy9948/PassOver") }
            Btn(L("업데이트", "Updates"), Icons.Outlined.SystemUpdate) { open("https://github.com/kgy9948/PassOver/releases/latest") }
            Btn("X") { open("https://x.com/daenamu_Labs") }
        }
        TextButton({ FreeDroidWarn.again(ctx) { warnLook(ctx) } }, contentPadding = PaddingValues(0.dp)) { Text(FreeDroidWarn.againText()) }
        Sub(FreeDroidWarn.creditText())
        Sub(L("문의 kgy9948@naver.com · AI(Claude Code)로 만들었습니다", "Contact kgy9948@naver.com · Made with AI (Claude Code)"))
    }
}

/** 실험실 › 시스템 튜닝 (Android 설정 · 전원을 건드림) + 모두 되돌리기 */
@Composable
private fun SysLabsCard() {
    val ctx = LocalContext.current; val p = LP.current
    var ver by remember { mutableIntStateOf(0) }; var pending by remember { mutableStateOf(SysLabs.exemptPending(ctx)) }; var askAll by remember { mutableStateOf(false) }
    // 배터리 예외 창 · 설정 화면에서 돌아오면 상태를 다시 봄 (허락 안 했으면 스위치도 끔)
    val battery = rememberLauncherForActivityResult(ActivityResultContracts.StartActivityForResult()) {
        if (Store.lab("lab.batteryExempt") && !SysLabs.isExempt(ctx)) { Store.setLab("lab.batteryExempt", false); SysLabs.settleExempt(ctx); ver++ }
        if (!Store.lab("lab.batteryExempt")) SysLabs.settleExempt(ctx)
        pending = SysLabs.exemptPending(ctx) && !Store.lab("lab.batteryExempt")
    }
    NowCard(L("🧪 시스템 튜닝", "🧪 System tuning"), L("Android 의 전원 · 배터리 설정을 건드립니다. 켤 때 무엇을 바꾸는지 보여 주고, 끄면 원래대로 돌립니다.", "These touch Android power and battery settings. You'll see what changes before turning one on, and turning it off puts things back.")) {
        key(ver) {
            LabToggle("lab.wifiLock", L("🧪 주고받는 동안 Wi-Fi 고성능 · CPU 깨어 있기", "🧪 Wi-Fi high performance and CPU awake while transferring"),
                L("화면이 꺼져도 전송이 느려지거나 끊기지 않게 합니다", "Keeps transfers fast and alive with the screen off"),
                warn = Triple(
                    L("• 주고받는 동안 Wi-Fi 잠금(WIFI_MODE_FULL_HIGH_PERF · FULL_LOW_LATENCY)과 CPU 잠금(PARTIAL_WAKE_LOCK)을 겁니다.\n• 끝나고 10초 뒤 풉니다 (안전을 위해 길어도 2시간). Android 설정 값은 바꾸지 않습니다.\n• Android 14 이상은 Wi-Fi 고성능이 앱이 화면에 있을 때만 효과가 있습니다.",
                      "• While transferring, holds a Wi-Fi lock (WIFI_MODE_FULL_HIGH_PERF · FULL_LOW_LATENCY) and a CPU lock (PARTIAL_WAKE_LOCK).\n• Released 10 s after (2 hours at most). No Android setting values change.\n• On Android 14+, Wi-Fi high performance only works while the app is on screen."),
                    L("• 전송 중에는 배터리가 더 빨리 닳습니다.\n• 전송이 멈춘 채 남으면 최대 2시간 동안 잠금이 남을 수 있습니다.", "• Battery drains faster during transfers.\n• If a transfer hangs, the locks can stay for up to 2 hours."),
                    L("이 스위치를 끄거나 '모두 되돌리기' 를 누르면 바로 풉니다. 앱을 강제 종료 · 삭제해도 Android 가 자동으로 풉니다.", "Turn this switch off or press 'Undo everything' to release them now. Force-stopping or uninstalling the app also releases them.")),
                onOff = { SysLabs.releaseLocks() })
            LabToggle("lab.batteryExempt", L("🧪 배터리 최적화에서 빼기", "🧪 Exclude from battery optimization"),
                L("받기를 켜 둔 동안 Android 가 PassOver 를 재우거나 끄지 않게 합니다 (지금: ", "Stops Android from putting PassOver to sleep while receiving is on (now: ") + (if (SysLabs.isExempt(ctx)) L("예외", "excluded") else L("최적화", "optimized")) + ")",
                warn = Triple(
                    L("• 이 앱의 '배터리 최적화' 를 '최적화 안 함' 으로 (Android 시스템 창에서 직접 허락합니다).\n• 원래 상태를 앱 안에 저장해 둡니다.", "• Sets this app's 'Battery optimization' to 'Not optimized' (you approve it in Android's own dialog).\n• The original state is saved inside the app."),
                    L("• 받기를 켜 두면 배터리가 조금 더 닳을 수 있습니다.\n• 일부 제조사 폰은 따로 '절전 예외' 설정이 있습니다.", "• Leaving receiving on may use a bit more battery.\n• Some phone makers have their own separate battery saver settings."),
                    L("이 스위치를 끄면 원래 '최적화' 였을 때 배터리 최적화 화면을 엽니다 — 'PassOver → 최적화' 로 바꾸면 끝입니다. 앱을 지우면 Android 가 자동으로 없앱니다.", "Turning this off opens the battery optimization screen if it was 'Optimized' before — set PassOver back to 'Optimize'. Uninstalling the app removes it automatically.")),
                onOn = { SysLabs.backupExempt(ctx); if (!SysLabs.isExempt(ctx)) try { battery.launch(SysLabs.requestExemptIntent(ctx)) } catch (_: Exception) { battery.launch(SysLabs.settingsIntent()) } },
                onOff = { if (!SysLabs.settleExempt(ctx)) { Toast.makeText(ctx, L("PassOver 를 '최적화' 로 바꾸면 원래대로 돌아갑니다", "Set PassOver back to 'Optimize' to restore it"), Toast.LENGTH_LONG).show(); battery.launch(SysLabs.settingsIntent()) } })
        }
        if (pending) {
            Text(L("⚠ 배터리 최적화 예외가 아직 남아 있습니다 (원래는 '최적화').", "⚠ The battery optimization exception is still on (it was 'Optimized' before)."), color = p.danger, fontSize = 13.sp)
            Btn(L("배터리 최적화 화면 열기", "Open battery optimization"), Icons.Outlined.BatteryStd) { battery.launch(SysLabs.settingsIntent()) }
        }
    }
    NowCard(L("모두 되돌리기", "Undo everything"), L("실험 기능을 모두 끄고, 실험실이 바꾼 것을 원래대로 돌립니다.", "Turns every lab feature off and puts back what the Labs changed.")) {
        Btn(L("실험실 › 모두 되돌리기", "Labs › Undo everything"), Icons.Outlined.Restore) { askAll = true }
    }
    if (askAll) AlertDialog(onDismissRequest = { askAll = false }, title = { Text(L("모두 되돌리기", "Undo everything")) },
        text = { Text(L("실험 기능을 모두 끄고 잠금을 풉니다. 배터리 최적화 예외가 남았으면 그 설정 화면을 엽니다.", "Every lab feature is turned off and the locks are released. If the battery exception is still on, its settings screen opens.")) },
        confirmButton = { Button({ askAll = false; val i = SysLabs.revertAll(ctx); MainActivity.labsVer.intValue++; ver++
            if (i != null) { pending = true; Toast.makeText(ctx, L("PassOver 를 '최적화' 로 바꾸세요", "Set PassOver back to 'Optimize'"), Toast.LENGTH_LONG).show(); battery.launch(i) }
            else Toast.makeText(ctx, L("모두 되돌렸습니다 ✓", "Everything is back to normal ✓"), Toast.LENGTH_SHORT).show() }) { Text(L("되돌리기", "Undo")) } },
        dismissButton = { TextButton({ askAll = false }) { Text(L("취소", "Cancel")) } })
}
