package com.namulabs.sharenow

import androidx.compose.runtime.getValue
import androidx.compose.runtime.setValue
import android.annotation.SuppressLint
import android.content.ContentValues
import android.content.Context
import android.net.Uri
import android.net.wifi.WifiManager
import android.os.Build
import android.os.Environment
import android.provider.MediaStore
import android.provider.OpenableColumns
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableStateOf
import kotlinx.coroutines.*
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.RequestBody
import okhttp3.RequestBody.Companion.toRequestBody
import okio.BufferedSink
import okio.source
import org.json.JSONArray
import org.json.JSONObject
import java.io.*
import java.net.*
import java.security.MessageDigest
import java.security.SecureRandom
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.TimeUnit

/** PC · CLI(core/Settings.cs) 와 같은 값 · 같은 프로토콜 (DESIGN.md) */
const val VERSION = "1.12.0"
const val DEFAULT_PORT = 47290
/** 한 번에 주고받을 수 있는 파일 수 · 1.11.2 까지의 받는 쪽이 받는 수 */
const val MAX_FILES = 50_000
const val OLD_FILES = 5000
const val UDP_PORT = 47291
const val MCAST = "239.255.72.91"
const val WEB_URL = "https://kgy9948.github.io/PassOver/app/"

/** proves: 열쇠로 자기를 증명한 적이 있음 (1.11.0~). 다음부터는 증명 없이는 보내지 않음 · locks: 잠긴 길로 주고받은 적 있음 (1.12.0~), 다음부터는 잠그지 않고는 보내지 않음 · fresh: 짝 열쇠가 망을 지나간 적 없음 */
data class Trusted(val id: String, val name: String, val key: String, val addr: String?, val proves: Boolean = false, val locks: Boolean = false, val fresh: Boolean = false)

object Store {
    private lateinit var p: android.content.SharedPreferences
    lateinit var id: String; var name = ""; var autoAccept = false; var theme = "auto"; var gistToken = ""
    /** 처음 설정을 마쳤거나 건너뜀 */
    var setupDone by androidx.compose.runtime.mutableStateOf(true)
    /** 받은 파일을 저장할 폴더 (SAF 트리 Uri, null = 다운로드/ShareNow) */
    var saveTree by androidx.compose.runtime.mutableStateOf<String?>(null)
    /** 보낸 기기가 아직 열지 않은 파일을 하루 안에 거둘 수 있게 · 받을 자리 규칙 */
    val allowRecall = mutableStateOf(true)
    /** 짝지은 기기에만 보이기 · 보낼 때 상대에게 이미 똑같이 있는 파일은 빼기 (1.12.0~) */
    val hidden = mutableStateOf(false); val skipSame = mutableStateOf(false)
    val rules = mutableStateListOf<SaveRule>()
    val trusted = mutableStateListOf<Trusted>()
    val manual = mutableStateListOf<String>()
    /** 1.11.2 보안 고침 뒤 짝지은 기기 목록을 한 번 살펴봄 */
    val pairsLooked = mutableStateOf(true)
    fun looked() { pairsLooked.value = true; p.edit().putBoolean("pairsLooked", true).apply() }
    /** 다운로드 안의 받은 파일 폴더 이름 */
    var folder = "PassOver"
    fun init(c: Context) {
        if (::p.isInitialized) return
        p = c.getSharedPreferences("sharenow", 0)
        if (!p.contains("dir")) p.edit().putString("dir", if (p.contains("id")) "ShareNow" else "PassOver").apply()   // 다운로드 안의 폴더 이름: 옛 이름 때부터 쓰던 폰은 그 폴더 그대로
        folder = p.getString("dir", "PassOver")!!
        id = p.getString("id", null) ?: rnd(8).also { p.edit().putString("id", it).apply() }
        name = p.getString("name", null) ?: (Build.MODEL ?: "Android")
        autoAccept = p.getBoolean("autoAccept", false); theme = p.getString("theme", "auto")!!; gistToken = p.getString("gist", "")!!
        setupDone = p.getBoolean("setupDone", false); saveTree = p.getString("saveTree", null)
        allowRecall.value = p.getBoolean("allowRecall", true); hidden.value = p.getBoolean("hidden", false); skipSame.value = p.getBoolean("skipSame", false)
        try { JSONArray(p.getString("rules", "[]")).let { a -> for (i in 0 until a.length()) rules += SaveRule.of(a.getJSONObject(i)) } } catch (_: Exception) {}
        JSONArray(p.getString("trusted", "[]")).let { a -> for (i in 0 until a.length()) a.getJSONObject(i).let { trusted += Trusted(it.getString("id"), it.getString("name"), it.getString("key"), it.optString("addr").ifEmpty { null }, it.optBoolean("proves"), it.optBoolean("locks"), it.optBoolean("fresh")) } }
        if (p.contains("pairsLooked")) pairsLooked.value = p.getBoolean("pairsLooked", true) else if (trusted.isEmpty()) looked() else pairsLooked.value = false
        JSONArray(p.getString("manual", "[]")).let { a -> for (i in 0 until a.length()) manual += a.getString(i) }
    }
    fun save() {
        p.edit().putString("name", name).putBoolean("autoAccept", autoAccept).putString("theme", theme).putString("gist", gistToken).putBoolean("setupDone", setupDone).putString("saveTree", saveTree).putBoolean("allowRecall", allowRecall.value).putBoolean("hidden", hidden.value).putBoolean("skipSame", skipSame.value).putString("rules", JSONArray(rules.map { it.json() }).toString())
            .putString("trusted", JSONArray(trusted.map { JSONObject().put("id", it.id).put("name", it.name).put("key", it.key).put("addr", it.addr ?: "").put("proves", it.proves).put("locks", it.locks).put("fresh", it.fresh) }).toString())
            .putString("manual", JSONArray(manual.toList()).toString()).apply()
    }
    /** 실험실 (Labs): SharedPreferences "lab.이름", 모두 기본 꺼짐 */
    fun lab(k: String) = ::p.isInitialized && p.getBoolean(k, false)
    fun setLab(k: String, on: Boolean) { p.edit().putBoolean(k, on).apply() }
    val prefs get() = p
    fun trust(t: Trusted) { trusted.removeAll { it.id == t.id }; trusted += t; save() }
    fun rnd(n: Int): String { val b = ByteArray(n); SecureRandom().nextBytes(b); return b.joinToString("") { "%02x".format(it) } }
    fun rndUrl(n: Int): String { val b = ByteArray(n); SecureRandom().nextBytes(b); return android.util.Base64.encodeToString(b, android.util.Base64.URL_SAFE or android.util.Base64.NO_PADDING or android.util.Base64.NO_WRAP) }
}

fun niceSize(b: Long) = when { b < 1024 -> "$b B"; b < 1 shl 20 -> "%.1f KB".format(b / 1024.0); b < 1 shl 30 -> "%.1f MB".format(b / 1048576.0); else -> "%.2f GB".format(b / 1073741824.0) }
/** 보내는 쪽이 준 "폴더/하위/파일" 의 폴더 부분 (칸마다 safeName, '..' 버림, 16단계까지). 없으면 "" */
fun safeRelDir(n: String?): String { val parts = (n ?: "").replace('\\', '/').split('/').filter { it.isNotBlank() }
    return parts.dropLast(1).map { it.trim() }.filter { it != "." && it != ".." && it.isNotEmpty() }.map { safeName(it) }.take(16).joinToString("/") }
fun niceEta(sec: Double): String = if (sec < 0 || sec.isNaN() || sec.isInfinite()) "" else { val s = sec.toLong()
    if (s < 60) L("${s}초", "${s}s") else if (s < 3600) L("${s / 60}분 ${s % 60}초", "${s / 60}m ${s % 60}s") else L("${s / 3600}시간 ${s % 3600 / 60}분", "${s / 3600}h ${s % 3600 / 60}m") }
fun safeName(n: String?) = (n ?: "file").substringAfterLast('/').substringAfterLast('\\').replace(Regex("[\\u0000-\\u001f<>:\"|?*]"), "_").trim().trimStart('.').ifEmpty { "file" }.let { shortName(it) }
/** 너무 긴 이름: 확장자는 남기고 줄임. 저장소는 글자가 아니라 바이트(255)로 재므로 한글은 80자쯤에서 막힘. 그림 글자를 반으로 자르지 않음 */
fun shortName(n: String): String {
    val e = n.substringAfterLast('.', "").let { if (it.isEmpty() || it.length > 40 || !n.contains('.')) "" else ".$it" }; val stem = n.removeSuffix(e); var cut = minOf(stem.length, 180 - e.length)
    while (cut > 1 && ((stem.substring(0, cut) + e).toByteArray().size > 230 || stem[cut - 1].isHighSurrogate())) cut--
    return if (cut < stem.length) stem.substring(0, cut).trimEnd('.', ' ') + e else n
}
/** "호스트" 나 "호스트:포트" → 기본 주소 */
fun baseOf(a: String) = if (a.startsWith("http")) a.trimEnd('/') else if (a.startsWith("[") && a.contains("]:") || a.count { it == ':' } == 1) "http://$a" else if (a.contains(':') && !a.startsWith("[")) "http://[$a]:$DEFAULT_PORT" else "http://$a:$DEFAULT_PORT"

/** 이 기기의 사설 IPv4 (Wi-Fi · 핫스팟 · Tailscale) — 받기 주소 */
fun localIps(): List<String> = try {
    NetworkInterface.getNetworkInterfaces().toList().filter { it.isUp && !it.isLoopback }.flatMap { ni ->
        ni.inetAddresses.toList().filterIsInstance<Inet4Address>().map { ni.name to it.hostAddress!! }
    }.sortedBy { (n, a) -> when { n.startsWith("wlan") && !a.startsWith("100.") -> 0; n.startsWith("ap") || n.startsWith("swlan") -> 1; a.startsWith("100.") -> 3; else -> 2 } }.map { it.second }
} catch (e: Exception) { emptyList() }

/** 다른 기기에 알려 줄 이 기기의 주소들 "IP:포트" (같은 망 · Tailscale) */
fun myAddrs(port: Int) = JSONArray(localIps().take(6).map { "$it:$port" })
/** 주소가 어떤 길인지: "" 같은 망 · "Tailscale" · "VPN" · "인터넷" (PC Net.Via 와 같음) */
fun viaOf(host: String): String {
    val h = host.trim('[', ']'); val p = h.split('.').mapNotNull { it.toIntOrNull() }
    if (p.size != 4) return if (h.endsWith(".ts.net")) "Tailscale" else "VPN"
    if (p[0] == 100 && p[1] in 64..127) return "Tailscale"
    return if (p[0] == 10 || (p[0] == 192 && p[1] == 168) || (p[0] == 172 && p[1] in 16..31)) "" else L("인터넷", "Internet")
}

// ───────────── 작은 HTTP/1.1 서버 (PC MiniHttp 와 같은 동작: Connection: close · CORS) ─────────────
class Req(val method: String, val path: String, val q: Map<String, String>, val h: Map<String, String>, val body: InputStream, val length: Long, val remote: String,
          /** 연결을 끊음 · 상대가 끊었는지 (받을지 묻는 동안 보낸 쪽이 취소함) */ val abort: () -> Unit = {}, val gone: () -> Boolean = { false }, /** 잠긴 길로 온 짝지은 기기 */ val peer: Trusted? = null) {
    fun text(max: Int = 8 shl 20): String { if (length > max) throw IOException(L("너무 깁니다 (한 번에 ${niceSize(max.toLong())} 까지)", "Too long (up to ${niceSize(max.toLong())} at once)")); return String(body.readNBytesCompat(length.toInt()), Charsets.UTF_8) }
    fun json(max: Int = 8 shl 20): JSONObject { val t = text(max); return try { JSONObject(t) } catch (e: Exception) { JSONObject() } }
}
private fun InputStream.readNBytesCompat(n: Int): ByteArray { val b = ByteArray(n); var o = 0; while (o < n) { val r = read(b, o, n - o); if (r < 0) break; o += r }; return if (o == n) b else b.copyOf(o) }

class Res(private val out: OutputStream) {
    var sent = false
    fun head(code: Int, type: String, len: Long, extra: Map<String, String> = emptyMap()) {
        sent = true
        val sb = StringBuilder("HTTP/1.1 $code ${if (code < 300) "OK" else "Error"}\r\nContent-Type: $type\r\nContent-Length: $len\r\nConnection: close\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\n")
        extra.forEach { (k, v) -> sb.append("$k: $v\r\n") }
        out.write(sb.append("\r\n").toString().toByteArray(Charsets.UTF_8))
    }
    fun bytes(code: Int, type: String, b: ByteArray) { head(code, type, b.size.toLong()); out.write(b); out.flush() }
    fun json(o: Any, code: Int = 200) = bytes(code, "application/json; charset=utf-8", o.toString().toByteArray())
    fun html(s: String) = bytes(200, "text/html; charset=utf-8", s.toByteArray())
    fun stream(input: InputStream, len: Long, type: String, name: String) {
        head(200, type, len, mapOf("Content-Disposition" to "attachment; filename=\"${name.filter { it.code in 32..126 && it != '"' }}\"; filename*=UTF-8''${URLEncoder.encode(name, "UTF-8").replace("+", "%20")}"))
        input.use { it.copyTo(out, 64 * 1024) }; out.flush()
    }
}

/** 브라우저가 보낸 요청이면 이 폰이 내준 페이지에서 온 것만. 다른 사이트의 링크로 여는 것(첫 화면 · 공유 링크)은 됨 */
fun ownPage(method: String, path: String, h: Map<String, String>): Boolean {
    if ((h["origin"] != null || h["user-agent"]?.contains("Mozilla", true) == true) && !homeName(h["host"])) return false   // 웹 사이트가 자기 이름을 이 폰의 주소로 바꿔치기한 것
    h["origin"]?.let { o -> return (o.startsWith("http://") || o.startsWith("https://")) && o.substringAfter("://").equals(h["host"]?.trim(), true) }
    val s = h["sec-fetch-site"]; return s == null || s == "same-origin" || s == "none" || method == "GET" && (path == "/" || path == "/index.html" || path.startsWith("/s/"))
}
/** 이 기기를 부르는 말로 볼 수 있는지: IP 주소 · localhost · 집 안에서만 통하는 이름 · Tailscale 이름 */
fun homeName(host: String?): Boolean {
    val t = host?.trim()?.lowercase() ?: return false; if (t.isEmpty() || t.any { it == '@' || it == '/' || it.isWhitespace() }) return false
    if (t.startsWith("[")) return t.contains(']') && t.substring(1, t.indexOf(']')).all { it in "0123456789abcdef:.%" }
    val h = t.substringBeforeLast(':', t).trimEnd('.')
    return Regex("\\d{1,3}(\\.\\d{1,3}){3}").matches(h) || !h.contains('.') || listOf(".local", ".lan", ".home", ".internal", ".home.arpa", ".localhost", ".ts.net").any { h.endsWith(it) }
}
class MiniHttp(private val handler: suspend (Req, Res) -> Unit) {
    private var ss: ServerSocket? = null
    private val scope = CoroutineScope(Dispatchers.IO + SupervisorJob())
    /** 한꺼번에 열어 둘 수 있는 연결 (주소 하나 · 모두): 같은 Wi-Fi 의 누가 연결만 잔뜩 열지 못하게 */
    private val open = HashMap<String, Int>(); private var all = 0
    private fun enter(a: String) = synchronized(open) { val n = open[a] ?: 0; if (n >= 32 || all >= 120) false else { open[a] = n + 1; all++; true } }
    private fun leave(a: String) = synchronized(open) { all--; val n = (open[a] ?: 1) - 1; if (n <= 0) open.remove(a) else open[a] = n }
    var port = 0; private set
    fun start(want: Int): Int {
        for (p in want until want + 20) {
            try { ss = ServerSocket().apply { reuseAddress = true; bind(InetSocketAddress(p)) }; port = p; break } catch (_: IOException) {}
        }
        val s = ss ?: throw IOException("no port")
        scope.launch { while (isActive) { val c = try { s.accept() } catch (e: Exception) { if (s.isClosed) break; delay(50); continue }; val a = c.inetAddress?.hostAddress ?: ""
            if (!enter(a)) { try { c.setSoLinger(true, 0); c.close() } catch (_: Exception) {}; continue }; launch { try { serve(c) } finally { leave(a) } } } }
        return port
    }
    fun stop() { try { ss?.close() } catch (_: Exception) {}; scope.cancel() }
    private suspend fun serve(c: Socket) = c.use {
        try {
            c.soTimeout = 20_000   // 연결만 해 놓고 말이 없는 상대
            var ins: InputStream = BufferedInputStream(c.getInputStream(), 64 * 1024); var out: OutputStream = BufferedOutputStream(c.getOutputStream(), 64 * 1024); var peer: Trusted? = null; val began = System.currentTimeMillis()
            fun line(): String? { val sb = StringBuilder(); while (true) { val b = ins.read(); if (b < 0) return if (sb.isEmpty()) null else sb.toString(); if (b == '\n'.code) return sb.toString().trimEnd('\r'); sb.append(b.toChar()); if (sb.length > 16384) return null } }
            var parts: List<String>; var h: HashMap<String, String>
            while (true) {
            val first = line() ?: return@use
            parts = first.split(' '); if (parts.size < 2) return@use
            h = HashMap()
            while (true) { val l = line() ?: break; if (l.isEmpty()) break; if (h.size > 100 || System.currentTimeMillis() - began > 30_000) return@use; val i = l.indexOf(':'); if (i > 0) h[l.substring(0, i).trim().lowercase()] = String(l.substring(i + 1).trim().toByteArray(Charsets.ISO_8859_1), Charsets.UTF_8) }
            if (peer != null || parts[0] != "GET" || parts[1].substringBefore('?') != Tunnel.PATH) break
            // 잠긴 길: 열쇠를 나누고, 같은 연결에서 잠근 채로 여느 요청을 읽음
            val lq = parts[1].substringAfter('?', "").split('&').associate { it.substringBefore('=') to URLDecoder.decode(it.substringAfter('='), "UTF-8") }; val t = Store.trusted.toList().firstOrNull { it.id == lq["who"] }; val e = Tunnel.unB64(lq["e"], 65)
            if (t == null || e == null || !ownPage("GET", Tunnel.PATH, h)) { Res(out).json(JSONObject().put("ok", false), 403); return@use }
            val k = Tunnel.newKey(); val es = Tunnel.b64(Tunnel.pub(k)); val ks = Tunnel.derive(t.key, try { Tunnel.agree(k, e) } catch (_: IOException) { Res(out).json(JSONObject().put("ok", false), 403); return@use }, t.id, Store.id, lq["e"]!!, es)
            Res(out).json(JSONObject().put("ok", true).put("e", es).put("m", Tunnel.b64(ks.seal))); ins = LockedIn(ins, ks.toServer); out = BufferedOutputStream(LockedOut(out, ks.toClient), 64 * 1024); peer = t
            }
            val target = parts[1]; val qi = target.indexOf('?')
            val path = URLDecoder.decode(if (qi < 0) target else target.substring(0, qi), "UTF-8")
            val q = if (qi < 0) emptyMap() else target.substring(qi + 1).split('&').filter { it.contains('=') }.associate { URLDecoder.decode(it.substringBefore('='), "UTF-8") to URLDecoder.decode(it.substringAfter('='), "UTF-8") }
            val len = h["content-length"]?.toLongOrNull() ?: 0L; c.soTimeout = 90_000
            if (h["expect"]?.equals("100-continue", true) == true) { out.write("HTTP/1.1 100 Continue\r\n\r\n".toByteArray()); out.flush() }
            val body = object : InputStream() {
                @Volatile var left = len
                override fun read(): Int { if (left <= 0) return -1; val b = ins.read(); if (b >= 0) left--; return b }
                override fun read(b: ByteArray, off: Int, n: Int): Int { if (left <= 0) return -1; val r = ins.read(b, off, minOf(n.toLong(), left).toInt()); if (r > 0) left -= r; return r }
            }
            val res = Res(out)
            // 다른 사이트의 웹 페이지가 브라우저를 시켜 보낸 요청은 받지 않음 (PC core/Guard.cs 와 같음)
            if (parts[0] == "OPTIONS" || !ownPage(parts[0], path, h)) { res.json(JSONObject().put("ok", false).put("error", L("다른 웹 사이트에서 온 요청은 받지 않습니다", "Requests from other web sites are refused")), 403); return@use }
            try { handler(Req(parts[0], path, q, h, body, len, (c.inetAddress as? InetAddress)?.hostAddress ?: "", { try { c.setSoLinger(true, 0); c.close() } catch (_: Exception) {} },
                { try { c.soTimeout = 200; ins.read() < 0 } catch (e: SocketTimeoutException) { false } catch (e: IOException) { true } finally { try { c.soTimeout = 90_000 } catch (_: Exception) {} } }, peer), res) }
            catch (e: Exception) { if ((ins as? LockedIn)?.broken == true) { c.setSoLinger(true, 0); return@use }; if (!res.sent) res.json(JSONObject().put("ok", false).put("error", e.message ?: "error"), 500) }
            if ((ins as? LockedIn)?.broken == true) { c.setSoLinger(true, 0); return@use }   // 오는 길에 바뀜: 답을 지어내지 않고 끊음
            out.flush()
            // 본문을 다 읽지 않고 답함(거절 · 공간 부족): 바로 끊으면 상대가 까닭을 못 읽음 → 조금 더 읽어 버림
            if (body.left > 0) { c.soTimeout = 3000; val sink = ByteArray(64 * 1024); var n = 0L; while (n < (64L shl 20)) { val k = body.read(sink, 0, sink.size); if (k <= 0) break; n += k } }
        } catch (_: Exception) {}
    }
}

// ───────────── 주고받기 상태 ─────────────
enum class XState { Asking, Receiving, Done, Rejected, Failed }
class InFile(val name: String, val size: Long, val dir: String = "", /** 보낸 쪽이 적은 이름 그대로 · 원본이 바뀐 때 */ val wire: String = name, val m: Long = 0) { var got = 0L; var done = false; var uri: Uri? = null; var part: Ledger.Part? = null }
class Incoming(val token: String, val fromId: String?, val fromName: String, val trusted: Boolean, val files: List<InFile>) {
    val state = mutableStateOf(XState.Asking); val progress = mutableStateOf(0f); var error: String? = null
    val total get() = files.sumOf { it.size }
    /** 1.11.0~: 묶음 번호 · 이름 · 메모 (없으면 null) */
    var xid: String? = null; var bundle: String? = null; var note: String? = null; var ledger: Ledger.Got? = null; @Volatile var dropped = false
    /** 사람에게 묻는 중 · 빈 폴더 · 받고 있는 연결 · 마지막으로 바이트가 온 때 · 실패가 이 폰 탓(공간 부족 등) */
    val asks = mutableStateOf(false); var dirs: List<String> = emptyList(); val live: MutableSet<Req> = ConcurrentHashMap.newKeySet(); val open = java.util.concurrent.atomic.AtomicInteger(); @Volatile var last = System.currentTimeMillis(); @Volatile var local = false
    val left = java.util.concurrent.atomic.AtomicInteger(files.size)
    /** 대신 전해 준 기기가 있으면 원래 보낸 기기 이름 · 짝지은 기기와 이름만 같은 낯선 기기 */
    var via: String? = null; var twin = false
    val title get() = bundle ?: if (files.size == 1) files[0].name else L("${files.size}개 파일", "${files.size} files")
    var recvStarted = 0L; var baseDir = ""
    /** 받는 속도 (바이트/초) · 남은 초 */
    val speed: Double get() { val t = (System.currentTimeMillis() - recvStarted) / 1000.0; return if (recvStarted > 0 && t > 0.5) files.sumOf { it.got } / t else 0.0 }
    val eta: Double get() = speed.let { if (it > 0) (total - files.sumOf { f -> f.got }) / it else -1.0 }
    val decision = CompletableDeferred<Boolean>()
}
class TextMsg(val fromName: String, val text: String, val at: Long = System.currentTimeMillis(), val trusted: Boolean = false)
class SharedItem(val uri: Uri, val name: String, val size: Long, val mime: String)
class Share(val token: String, val items: List<SharedItem>, val text: String?, val expires: Long)

data class Peer(val id: String, val name: String, val os: String, val addr: String, val port: Int, val manual: Boolean = false, val seen: Long = System.currentTimeMillis(), val via: String = "", val ver: String = "") {
    val base get() = "http://" + (if (addr.contains(':')) "[$addr]" else addr) + ":" + port
}

/** 이 기기에서 도는 ShareNow 노드: 받기 서버 + 주변 찾기 */
@SuppressLint("StaticFieldLeak")
object Node {
    lateinit var ctx: Context
    private var http: MiniHttp? = null
    val running = mutableStateOf(false)
    var port = 0
    val incoming = mutableStateListOf<Incoming>()
    val texts = mutableStateListOf<TextMsg>()
    val peers = mutableStateListOf<Peer>()
    val shares = ConcurrentHashMap<String, Share>()
    val pin = mutableStateOf<String?>(null); private var pinUntil = 0L; private var pinFails = 0; private var pinWindow = 0L
    var onAsk: ((Incoming) -> Unit)? = null
    /** 묻기가 끝남 (답함 · 시간이 지남 · 보낸 쪽이 취소함): 알림을 거둠 */
    var onAsked: ((Incoming) -> Unit)? = null
    var onReceived: ((Incoming) -> Unit)? = null
    var onText: ((TextMsg, Boolean) -> Unit)? = null
    private val byToken = ConcurrentHashMap<String, Incoming>()
    private var disc: Job? = null; private var udp: MulticastSocket? = null; private var mlock: WifiManager.MulticastLock? = null
    private val scope = CoroutineScope(Dispatchers.IO + SupervisorJob())

    fun start(c: Context) {
        if (running.value) return
        ctx = c.applicationContext; Store.init(ctx)
        http = MiniHttp(::handle).also { port = it.start(DEFAULT_PORT) }
        running.value = true
        scope.launch { Ledger.clean(ctx) }
        startDiscovery()
    }
    fun stop() { http?.stop(); http = null; disc?.cancel(); try { udp?.close() } catch (_: Exception) {}; try { mlock?.release() } catch (_: Exception) {}; running.value = false }
    fun mainUrl() = localIps().firstOrNull()?.let { "http://$it:$port/" }
    fun currentPin(renew: Boolean = false): String {
        if (renew || pin.value == null || System.currentTimeMillis() > pinUntil) { pin.value = (SecureRandom().nextInt(900000) + 100000).toString(); pinUntil = System.currentTimeMillis() + 10 * 60_000 }
        return pin.value!!
    }
    fun createShare(items: List<SharedItem>, text: String?, hours: Int = 24): Share {
        val s = Share(Store.rndUrl(9), items, text, System.currentTimeMillis() + hours * 3600_000L); shares[s.token] = s; return s
    }

    /** PIN 을 띄운 동안은 새로 짝지을 수 있게 모두에게 보임 */
    val hiding get() = Store.hidden.value && !(pin.value != null && System.currentTimeMillis() < pinUntil)
    fun goodId(s: String?) = s != null && s.length in 1..64 && s.all { it in 'a'..'z' || it in 'A'..'Z' || it in '0'..'9' || it == '-' || it == '_' }
    private val noStrangers get() = JSONObject().put("ok", false).put("error", L("그 기기는 짝지은 기기에서만 받습니다", "That device only receives from paired devices"))
    /** 10분 안에 그 주소에서 일어난 횟수 */
    private fun count(m: ConcurrentHashMap<String, MutableList<Long>>, a: String, add: Boolean): Int { val now = System.currentTimeMillis(); if (m.size > 500) m.entries.removeAll { e -> synchronized(e.value) { e.value.all { now - it > 600_000 } } }
        val l = m[a] ?: if (add && m.size < 2000) m.getOrPut(a) { ArrayList() } else return 0; synchronized(l) { l.removeAll { now - it > 600_000 }; if (add) l += now; return l.size } }
    private val declined = ConcurrentHashMap<String, MutableList<Long>>(); private val textsOf = ConcurrentHashMap<String, MutableList<Long>>()
    /** 짝지은 기기라는 표시가 아무것도 없는 요청 */
    private fun unknown(r: Req) = r.peer == null && r.h[Auth.HEADER] == null && r.h["x-sharenow-key"] == null
    /** 낯선 기기가 짝지은 기기의 번호를 베껴 적었으면 쓰지 않음 */
    private fun stranger(id: String?) = id?.takeIf { goodId(it) && Store.trusted.none { t -> t.id == it } }

    private fun trustedFrom(r: Req, id: String?): Trusted? {
        if (id.isNullOrEmpty()) return null
        r.peer?.let { p -> return if (p.id == id) Store.trusted.toList().firstOrNull { it.id == id && it.key == p.key } else null }
        if (r.h[Auth.HEADER] != null) return Auth.who(r)?.takeIf { it.id == id }
        val key = r.h["x-sharenow-key"] ?: return null
        val t = Store.trusted.firstOrNull { it.id == id } ?: return null
        return if (MessageDigest.isEqual(t.key.toByteArray(), key.toByteArray())) t else null
    }
    private fun asset(n: String) = ctx.assets.open(n).use { String(it.readBytes(), Charsets.UTF_8) }

    private suspend fun handle(r: Req, w: Res) {
        val p = r.path
        if (r.method == "POST" && p.startsWith("/api/") && r.h["content-type"]?.substringBefore(';')?.trim()?.equals("application/json", true) != true) return w.json(JSONObject().put("ok", false).put("error", "application/json"), 415)
        // 표가 있는데 맞지 않음 (받기를 다시 켬 · 짝이 끊김): 다시 확인하게 함
        if (r.h[Auth.HEADER] != null && Auth.who(r) == null) return w.json(JSONObject().put("ok", false).put("stale", true).put("error", L("짝지은 기기인지 다시 확인해야 합니다", "Pairing has to be checked again")), 401)
        if (r.method == "GET" && (p == "/" || p == "/index.html") && hiding) return w.bytes(403, "text/plain; charset=utf-8", "이 기기는 짝지은 기기에서만 받습니다 · This device only receives from paired devices.".toByteArray())
        if (r.method == "GET" && p == "/api/info" && hiding && Store.trusted.toList().none { it.id == r.q["who"] }) return w.json(JSONObject().put("app", "ShareNow").put("hid", true).put("error", L("짝지은 기기에만 보이는 기기입니다", "This device is visible to paired devices only")), 403)
        if (r.method == "GET" && (p == "/" || p == "/index.html")) return w.html(asset("node.html").replace("{{NAME}}", Store.name.replace("<", "&lt;")))
        if (r.method == "GET" && p == "/api/info") return w.json(JSONObject().put("app", "ShareNow").put("id", Store.id).put("name", if (hiding) "PassOver" else Store.name).put("os", "android").put("ver", VERSION).put("port", port).put("addrs", myAddrs(port)).put("can", canList()).apply {
            if (hiding) put("hid", true)
            val n = r.q["n"]; val who = Store.trusted.toList().firstOrNull { it.id == r.q["who"] }
            if (n != null && n.length in 16..64 && who != null) put("proof", Proof.make(who.key, n, Store.id)).put("chal", Auth.chal(r.remote)) })
        if (r.method == "GET" && p.startsWith("/s/")) {
            val seg = p.removePrefix("/s/").split('/'); val sh = shares[seg[0]]
            if (sh == null || System.currentTimeMillis() > sh.expires) return w.json(JSONObject().put("ok", false).put("error", "링크가 끝났습니다"), 404)
            if (seg.size == 1 || seg[1].isEmpty()) return w.html(asset("share.html").replace("{{NAME}}", Store.name.replace("<", "&lt;")))
            if (seg[1] == "info") return w.json(JSONObject().put("from", Store.name).put("text", sh.text ?: "").put("expires", java.time.Instant.ofEpochMilli(sh.expires).toString())
                .put("files", JSONArray(sh.items.mapIndexed { i, f -> JSONObject().put("i", i).put("name", f.name).put("size", f.size) })))
            val f = seg[1].toIntOrNull()?.let { sh.items.getOrNull(it) } ?: return w.json(JSONObject().put("ok", false), 404)
            val ins = ctx.contentResolver.openInputStream(f.uri) ?: return w.json(JSONObject().put("ok", false), 404)
            return w.stream(ins, f.size, f.mime, f.name)
        }
        if (r.method == "POST" && p == "/api/ask") return ask(r, w)
        if (r.method == "PUT" && p == "/api/upload") return upload(r, w)
        if (r.method == "POST" && p == "/api/text") {
            val tooMuch = { JSONObject().put("ok", false).put("error", L("짝짓지 않은 기기에서는 글을 1 MB 까지, 10분에 30번까지 보낼 수 있습니다", "Unpaired devices can send up to 1 MB of text, 30 times in 10 minutes")) }; val cold = unknown(r)
            if (cold) { if (hiding) return w.json(noStrangers, 403); if (r.length > (1 shl 20) || count(textsOf, r.remote, true) > 30) return w.json(tooMuch(), 429) }
            val o = r.json(); val fid0 = o.optJSONObject("from")?.optString("id"); val tp = trustedFrom(r, fid0); val fid = if (tp != null) fid0 else stranger(fid0)
            if (tp == null && hiding) return w.json(noStrangers, 403); if (tp == null && !cold && (r.length > (1 shl 20) || count(textsOf, r.remote, true) > 30)) return w.json(tooMuch(), 429)
            val t = o.optString("text"); if (t.isEmpty()) return w.json(JSONObject().put("ok", false), 400)
            val m = TextMsg(tp?.name ?: oneLine(o.optJSONObject("from")?.optString("name"), 60) ?: r.remote, t, trusted = tp != null)
            withContext(Dispatchers.Main) { texts.add(0, m); while (texts.size > 200 || texts.size > 1 && texts.sumOf { it.text.length.toLong() } > (8 shl 20)) texts.removeAt(texts.size - 1); onText?.invoke(m, o.optBoolean("clip") && tp != null) }
            // 함께 쓰는 클립보드에는 비밀번호가 지나갈 수 있음: 내용을 기록 파일에 남기지 않음
            History.add(ctx, if (o.optBoolean("clip") && tp != null) Hist(out = false, peer = m.fromName, peerId = fid, title = L("클립보드 글 ${m.text.length}자", "Clipboard text, ${m.text.length} characters"), ok = true, state = L("클립보드에 넣음", "Copied to the clipboard"))
                else Hist(out = false, peer = m.fromName, peerId = fid, title = "✉ " + shortText(m.text), ok = true, state = L("받은 글", "Text"), text = m.text.takeIf { it.length <= 200_000 }))
            return w.json(JSONObject().put("ok", true))
        }
        if (r.method == "POST" && p == "/api/pair") {
            val o = r.json(); val pinIn = o.optString("pin"); val from = o.optJSONObject("from"); val id = from?.optString("id") ?: ""
            val now = System.currentTimeMillis()
            val ok = synchronized(this) {
                if (now > pinWindow) { pinFails = 0; pinWindow = now + 10 * 60_000 }
                val good = pinFails < 5 && pin.value != null && now < pinUntil && pinIn == pin.value && goodId(id) && id != Store.id
                if (!good) pinFails++ else pin.value = null; good
            }
            if (!ok) return w.json(JSONObject().put("ok", false).put("error", "PIN 이 맞지 않습니다"), 403)
            val key = Store.rndUrl(24)
            withContext(Dispatchers.Main) { val pt = from?.optInt("port") ?: 0; Store.trust(Trusted(id, oneLine(from?.optString("name"), 60) ?: id, key, if (pt in 1..65535 && pt != DEFAULT_PORT && !r.remote.contains(':')) "${r.remote}:$pt" else r.remote)) }
            return w.json(JSONObject().put("ok", true).put("key", key).put("id", Store.id).put("name", Store.name))
        }
        if (r.method == "POST" && p == "/api/pair2") return pair2(r, w)
        if (r.method == "POST" && p == "/api/same") return same(r, w)
        // 이 폰이 맡긴 것의 소식 (폰은 맡아 주지는 않음)
        if (r.method == "POST" && p == "/api/keep/news") { val o = r.json(1 shl 16); val tp = trustedFrom(r, o.optJSONObject("from")?.optString("id")) ?: return w.json(JSONObject().put("ok", false), 403)
            val x = o.optString("xid"); if (goodId(x)) { val st = o.optString("state"); val t = keptNews(st, oneLine(o.optString("to"), 60) ?: "?", tp.name); History.update(ctx, x, true) { it.with(state = t, ok = st == "sent", keeper = null) }; Notes.news(ctx, x, st == "sent", t); withContext(Dispatchers.Main) { Sends.jobs.firstOrNull { it.info.xid == x && !it.active }?.msg = t } }
            return w.json(JSONObject().put("ok", true)) }
        if (r.method == "POST" && p == "/api/recall") {
            val o = r.json(); val fid = o.optJSONObject("from")?.optString("id"); val g = Ledger.find(ctx, o.optString("xid"), fid)
            // 그 묶음을 보낸 기기만: 받을 때 준 표를 알고, 짝지은 기기였다면 열쇠도 맞아야 함
            if (g == null || !Proof.same(g.token, o.optString("t")) || (g.trusted && trustedFrom(r, fid) == null)) return w.json(JSONObject().put("ok", false).put("error", L("그 묶음을 찾을 수 없습니다", "That transfer was not found")), 404)
            if (!Store.allowRecall.value) return w.json(JSONObject().put("ok", true).put("off", true))
            if (System.currentTimeMillis() - g.at > RECALL_MS) return w.json(JSONObject().put("ok", true).put("late", true))
            val take = o.optBoolean("take"); val n = Ledger.recall(ctx, g, take)
            if (take && n[0] > 0) { Notes.recalled(ctx, g, n[0]); val gone = g.files.filter { it.taken }.map { it.uri }.toSet()
                History.update(ctx, g.xid, false) { it.with(state = L("보낸 쪽이 ${n[0]}개를 거두어 감", "Sender took back ${n[0]}"), uris = it.uris.filter { u -> u !in gone }) } }
            return w.json(JSONObject().put("ok", true).put("taken", n[0]).put("opened", n[1]).put("changed", n[2]).put("gone", n[3]))
        }
        if (r.method == "POST" && p == "/api/drop") {
            val o = r.json(); val fid = o.optJSONObject("from")?.optString("id"); if (trustedFrom(r, fid) == null) return w.json(JSONObject().put("ok", false), 403)
            val x = o.optString("xid"); incoming.toList().filter { it.xid == x && it.fromId == fid }.forEach { it.dropped = true; it.live.forEach { q -> q.abort() }; if (it.state.value == XState.Receiving && it.open.get() == 0) { it.error = L("보내는 쪽에서 취소했습니다", "The sender cancelled"); it.state.value = XState.Failed } }
            return w.json(JSONObject().put("ok", true).put("dropped", Ledger.dropParts(ctx, fid!!, x)))
        }
        // 보내는 쪽이 끊긴 까닭을 물음 (큰 파일을 보내는 중에는 답을 읽지 못하므로)
        if (r.method == "GET" && p == "/api/why") return w.json(JSONObject().put("ok", true).apply { incoming.toList().firstOrNull { it.token == r.q["t"] }?.let { if (it.state.value == XState.Failed && it.local) put("error", it.error) } })
        w.json(JSONObject().put("ok", false).put("error", "not found"), 404)
    }

    // ── PIN 짝짓기 (Pake) : PC core/Node.Doors.cs 와 같은 순서 ──
    private class Half(val want: Pake.Result, val id: String, val name: String, val addr: String, val at: Long = System.currentTimeMillis())
    private val half = HashMap<String, Half>()
    private suspend fun pair2(r: Req, w: Res) {
        fun no(code: Int, e: String) = w.json(JSONObject().put("ok", false).put("error", e), code)
        val o = r.json(1 shl 14); val sid = o.optString("sid"); if (!goodId(sid)) return no(400, "sid"); val now = System.currentTimeMillis()
        if (!o.has("c")) {
            val from = o.optJSONObject("from"); val id = from?.optString("id") ?: ""; val yc = o.optString("y"); val theirs = Tunnel.unB64(yc, 32); if (!goodId(id) || id == Store.id || theirs == null) return no(400, "from")
            val p = synchronized(this) { if (now > pinWindow) { pinFails = 0; pinWindow = now + 10 * 60_000 }; half.entries.removeAll { now - it.value.at > 30_000 }; pin.value.takeIf { pinFails < 5 && now < pinUntil && half.size < 8 } }
                ?: return no(403, if (pinFails >= 5) L("PIN 을 여러 번 틀려 10분 동안 짝지을 수 없습니다", "Too many wrong PINs, so pairing is off for 10 minutes") else L("받는 쪽에서 PIN 을 띄워 두지 않았습니다", "The other device is not showing a PIN"))
            val k = Tunnel.newKey(); val ys = Tunnel.b64(Tunnel.agree(k, Pake.base(p, sid, id, Store.id))); val want = Pake.finish(k, theirs, sid, id, Store.id, yc, ys) ?: return no(400, "y"); val pt = from?.optInt("port") ?: 0
            synchronized(this) { half[sid] = Half(want, id, oneLine(from?.optString("name"), 60) ?: id, if (pt in 1..65535 && pt != DEFAULT_PORT && !r.remote.contains(':')) "${r.remote}:$pt" else r.remote) }
            return w.json(JSONObject().put("ok", true).put("y", ys))
        }
        // 한 번 셈한 것은 한 번만 견줌. 틀리면 세고, 맞으면 그 PIN 은 다시 못 씀
        val h = synchronized(this) { half.remove(sid)?.let { h -> if (pinFails < 5 && pin.value != null && Proof.same(o.optString("c"), h.want.fromClient)) { pin.value = null; half.clear(); h } else { pinFails++; null } } } ?: return no(403, L("PIN 이 맞지 않습니다", "The PIN doesn't match"))
        withContext(Dispatchers.Main) { Store.trust(Trusted(h.id, h.name, h.want.key, h.addr, true, true, true)) }
        w.json(JSONObject().put("ok", true).put("m", h.want.fromServer).put("name", Store.name))
    }

    /** 짝지은 기기가 보내려는 이름 · 크기와 같은 파일이 저장할 자리에 있으면 그 내용의 확인값을 알려 줌 (20초어치씩, next = 다음에 물을 번호) */
    private fun same(r: Req, w: Res) {
        val o = r.json(); val tp = trustedFrom(r, o.optJSONObject("from")?.optString("id")) ?: return w.json(JSONObject().put("ok", false).put("error", L("짝지은 기기만 쓸 수 있습니다", "Paired devices only")), 403)
        val a = o.optJSONArray("files") ?: JSONArray(); val have = JSONObject(); val t0 = System.currentTimeMillis(); var at = 0; val seen = HashMap<String, List<SaveTo.Kid>>()
        while (at < minOf(a.length(), 5000) && (at == 0 || System.currentTimeMillis() - t0 < 20_000)) {
            val f = a.getJSONArray(at); val wire = f.optString(0); val size = f.optLong(1); val fake = Incoming("", tp.id, tp.name, true, listOf(InFile(safeName(wire), size, safeRelDir(wire)))); fake.recvStarted = t0
            fake.baseDir = if (Store.lab("lab.senderFolders")) "/" + safeName(tp.name) else ""; val (dir, n) = placeOf(fake, fake.files[0]); val stem = n.substringBeforeLast('.', n); val ext = n.removePrefix(stem)
            val l = seen.getOrPut(dir) { SaveTo.list(ctx, dir) }.filter { it.size == size && (it.name == n || it.name.startsWith("$stem (") && it.name.endsWith(")$ext") && it.name.substring(stem.length + 2, it.name.length - ext.length - 1).toIntOrNull() != null) }.take(3)
            val h = l.mapNotNull { hashOf(ctx, it.uri) }; if (h.isNotEmpty()) have.put("$at", JSONArray(h)); at++
        }
        w.json(JSONObject().put("ok", true).put("have", have).put("next", at))
    }

    private suspend fun ask(r: Req, w: Res) {
        if (unknown(r)) { if (hiding) return w.json(noStrangers, 403); if (count(declined, r.remote, false) >= 3) return w.json(JSONObject().put("ok", false).put("error", L("받는 쪽에서 거듭 거절해 잠시 묻지 않습니다. 10분 뒤에 다시 해 보세요", "They declined several times, so they are not asked again for a while. Try again in 10 minutes")), 429) }
        val o = r.json(32 shl 20); val arr = o.optJSONArray("files")
        if (arr == null || arr.length() == 0) return w.json(JSONObject().put("ok", false).put("error", L("파일이 없습니다", "No files")), 400)
        if (arr.length() > MAX_FILES) return w.json(JSONObject().put("ok", false).put("error", L("파일이 너무 많습니다 (한 번에 ${MAX_FILES}개까지)", "Too many files (up to $MAX_FILES at once)")), 413)
        if (o.has("for")) return w.json(JSONObject().put("ok", false).put("error", L("폰은 다른 기기의 것을 맡아 주지 않습니다", "A phone does not keep files for other devices")), 409)
        val from = o.optJSONObject("from"); val fid0 = from?.optString("id"); val tp = trustedFrom(r, fid0); val fid = if (tp != null) fid0 else stranger(fid0); if (tp == null && hiding) return w.json(noStrangers, 403)
        val via = if (tp != null) oneLine(o.optJSONObject("via")?.optString("name"), 60) else null; val who = tp?.name ?: oneLine(from?.optString("name"), 60) ?: r.remote
        val inc = Incoming(Store.rndUrl(12), fid, if (via != null) L("$via ($who 이 전해 줌)", "$via (handed over by $who)") else who, tp != null,
            (0 until arr.length()).map { arr.getJSONObject(it).let { f -> InFile(safeName(f.optString("name")), maxOf(0L, f.optLong("size")), safeRelDir(f.optString("name")), f.optString("name"), f.optLong("m")) } })
        inc.xid = oneLine(o.strOrNull("xid"), 40); inc.bundle = oneLine(o.strOrNull("title"), 80); inc.note = clipText(o.strOrNull("note"), 1000)
        // 실험실 '보낸 기기별 폴더': 다운로드/ShareNow/기기 이름
        inc.via = via; inc.twin = tp == null && Store.trusted.any { it.name.trim().equals(who.trim(), true) }
        inc.baseDir = if (Store.lab("lab.senderFolders")) "/" + safeName(via ?: who) else ""
        inc.dirs = o.optJSONArray("dirs")?.let { a -> (0 until minOf(a.length(), MAX_FILES)).map { safeRelDir(a.optString(it) + "/x") }.filter { it.isNotEmpty() } } ?: emptyList()
        if (tp != null && inc.xid != null) stopOld(inc)   // 이쪽은 아직 끊긴 줄 모르고 옛 연결로 받는 중일 수 있음
        if (tp == null && !Store.autoAccept && incoming.toList().count { it.state.value == XState.Asking } >= 5) return w.json(JSONObject().put("ok", false).put("error", L("받는 쪽에 답을 기다리는 묶음이 너무 많습니다", "Too many requests are waiting for an answer over there")), 429)
        withContext(Dispatchers.Main) { incoming.add(0, inc); while (incoming.size > 60 && incoming.last().state.value > XState.Receiving) incoming.removeAt(incoming.size - 1) }
        val ok = if (tp != null || Store.autoAccept) true else {
            withContext(Dispatchers.Main) { inc.asks.value = true; onAsk?.invoke(inc) }
            val until = System.currentTimeMillis() + 90_000; var gone = false
            while (!inc.decision.isCompleted && System.currentTimeMillis() < until) { if (r.gone()) { gone = true; break }; delay(300) }
            withContext(Dispatchers.Main) { onAsked?.invoke(inc) }
            if (gone) { inc.error = L("보내는 쪽에서 취소했습니다", "The sender cancelled"); inc.state.value = XState.Failed; return }
            inc.decision.isCompleted && inc.decision.await()
        }
        if (!ok && tp == null) count(declined, r.remote, true)
        if (!ok) { inc.state.value = XState.Rejected; return w.json(JSONObject().put("ok", false).put("error", L("받는 쪽에서 거절했습니다", "Declined over there")), 403) }
        inc.state.value = XState.Receiving; inc.recvStarted = System.currentTimeMillis(); byToken[inc.token] = inc
        // 끊겼던 묶음이면: 이미 다 받은 파일(d)과 받은 데까지(o · 끝 1 MB 확인값 c)를 알려 줘서 그 뒤만 보내게 함
        val have = JSONObject()
        if (tp != null && inc.xid != null) {
            val old = if (o.optBoolean("resume")) Ledger.find(ctx, inc.xid, fid) else null; val used = HashSet<String>()
            inc.files.forEachIndexed { k, f ->
                val h = Ledger.had(ctx, old, f, used)
                if (h != null) { used += h.uri; f.done = true; inc.left.decrementAndGet(); f.got = f.size; f.uri = Uri.parse(h.uri); have.put("$k", JSONObject().put("d", true)) }
                else Ledger.findPart(ctx, fid, inc.xid, f, used)?.let { pt -> val len = stampOf(ctx, Uri.parse(pt.uri))?.first ?: 0L; val c = if (len in 1..pt.size) tailHash(ctx, Uri.parse(pt.uri), len) else null
                    if (c != null) { used += pt.uri; f.part = pt; have.put("$k", JSONObject().put("o", len).put("c", c)) } }
            }
        }
        val need = inc.files.sumOf { f -> if (f.done) 0L else f.size - (f.part?.let { stampOf(ctx, Uri.parse(it.uri))?.first } ?: 0L) }
        val free = if (Store.saveTree == null) try { android.os.StatFs(Environment.getExternalStorageDirectory().path).availableBytes } catch (_: Exception) { Long.MAX_VALUE } else Long.MAX_VALUE
        if (free < need + (64L shl 20)) { inc.error = L("받는 쪽 저장 공간이 부족합니다", "Not enough space over there"); inc.local = true; inc.state.value = XState.Failed; byToken.remove(inc.token); return w.json(JSONObject().put("ok", false).put("error", inc.error), 413) }
        for (d in inc.dirs) SaveTo.makeDir(ctx, (inc.baseDir.trim('/') + "/" + d).trim('/'))
        inc.last = System.currentTimeMillis()
        if (inc.xid != null) { inc.ledger = Ledger.begin(ctx, inc); Ledger.save(ctx) }
        if (inc.files.all { it.done }) { inc.state.value = XState.Done; inc.progress.value = 1f; byToken.remove(inc.token) }
        w.json(JSONObject().put("ok", true).put("token", inc.token).put("stream", true).put("can", canList()).apply { if (have.length() > 0) put("have", have) })   // stream: 여러 파일을 요청 하나에 이어 받을 수 있음
    }

    /** 같은 묶음을 옛 연결로 받고 있으면 끊고, 받은 데까지 적어 둘 때까지 기다림 */
    private suspend fun stopOld(inc: Incoming) {
        for (x in incoming.toList().filter { it.xid == inc.xid && it.fromId == inc.fromId && it.state.value == XState.Receiving }) {
            x.live.forEach { it.abort() }; var i = 0; while (x.open.get() > 0 && i++ < 100) delay(50)
            if (x.state.value == XState.Receiving) { x.error = L("다른 연결로 이어 받음", "Continued over another connection"); x.state.value = XState.Failed }
            withContext(Dispatchers.Main) { incoming.remove(x) }
        }
    }
    /** 보내는 쪽이 말없이 사라진 묶음은 끝냄 */
    private fun watch() = incoming.toList().filter { it.state.value == XState.Receiving && it.open.get() == 0 && System.currentTimeMillis() - it.last > 120_000 }.forEach { it.error = L("보내는 쪽이 사라졌습니다", "The sender went away"); it.state.value = XState.Failed; byToken.remove(it.token) }

    /** 오는 길에 끊김 · 내용이 보낸 것과 다름 (그 밖의 오류는 이 폰의 문제) */
    private class Cut(m: String) : IOException(m)
    private class Damaged(m: String) : IOException(m)

    /** 파일 받기. s=1 이면 파일마다 뒤에 전체 내용의 SHA-256 (32바이트)이 붙고, 맞을 때만 저장을 마침 (1.11.3~). i = 첫 파일, n = 이어 붙인 파일 수 (1.7.0~ 작은 파일 여러 개를 요청 하나에 차례로 → 훨씬 빠름) */
    private suspend fun upload(r: Req, w: Res) {
        val inc = byToken[r.q["t"] ?: ""]; val i = r.q["i"]?.toIntOrNull(); val n = r.q["n"]?.toIntOrNull() ?: 1
        if (inc == null || inc.state.value != XState.Receiving || i == null || n < 1 || i < 0 || i + n > inc.files.size || (i until i + n).any { inc.files[it].done })
            return w.json(JSONObject().put("ok", false).put("error", "잘못된 요청"), 400)
        // 이어 받기: 받아 둔 만큼(o)은 빼고 뒤만 옴
        val skip = r.q["o"]?.toLongOrNull() ?: 0L; val keep = if (n == 1) inc.files[i].part else null
        if (skip != 0L && (skip < 0 || keep == null || stampOf(ctx, Uri.parse(keep.uri))?.first != skip)) return w.json(JSONObject().put("ok", false).put("error", "잘못된 요청"), 400)
        if (skip == 0L && keep != null) { Ledger.forgetPart(ctx, keep, true); inc.files[i].part = null }
        val sum = r.q["s"] == "1"; val want = (i until i + n).sumOf { inc.files[it].size } - skip + if (sum) 32L * n else 0L
        if (r.length > want + 1 || ((n > 1 || sum) && r.length != want)) return w.json(JSONObject().put("ok", false).put("error", L("크기가 다릅니다", "The size differs")), 400)
        SysLabs.begin(ctx); inc.live += r; inc.open.incrementAndGet()
        try {
            for (k in i until i + n) {
                val err = saveOne(r.body, inc, inc.files[k], skip, sum)
                if (err != null) { if (!w.sent && err !is Cut) w.json(JSONObject().put("ok", false).put("error", err.message).put("done", k - i).put("bad", err is Damaged), if (err is Damaged) 409 else 500); return }
            }
            w.json(JSONObject().put("ok", true).put("done", n))
        } finally { SysLabs.end(); inc.live -= r; inc.last = System.currentTimeMillis(); inc.open.decrementAndGet() }
    }

    /** 파일 하나를 크기만큼만 읽어 저장 (이어 붙인 본문이면 뒤는 다음 파일). 실패하면 오류 글 */
    private suspend fun saveOne(body: java.io.InputStream, inc: Incoming, f: InFile, skip: Long, sum: Boolean): IOException? {
        // 저장 위치: 고른 폴더(SD · USB 포함) 또는 다운로드/ShareNow. 고른 폴더를 못 쓰면 기본 위치로 받고 SaveTo.lost
        val keep = f.part.takeIf { skip > 0 }; val x = inc.xid
        fun fail(e: IOException) { inc.local = e !is Cut && e !is Damaged; inc.error = e.message; inc.state.value = XState.Failed; byToken.remove(inc.token) }
        val o = (if (keep != null) SaveTo.append(ctx, keep) else { val (dir, name) = placeOf(inc, f); SaveTo.create(ctx, dir, name, null, f.size) }) ?: return IOException(L("저장할 수 없습니다", "Can't be saved")).also { fail(it) }
        // 받는 도중에 앱이 꺼져도: 짝지은 기기의 큰 파일은 이어 받고, 그 밖의 조각은 다음에 켤 때 치우게 미리 적어 둠
        val note = keep ?: if (f.size >= PART_MIN) Ledger.Part(inc.fromId ?: "", if (inc.trusted) x ?: "" else "", f.wire, f.size, f.m, o.uri.toString(), o.saf, o.pending).also { Ledger.keepPart(ctx, it) } else null
        if (keep != null) f.got = skip
        try {
            val out = o.out; val sha = if (sum) MessageDigest.getInstance("SHA-256") else null
            val buf = ByteArray(128 * 1024); var last = 0L; var left = f.size - f.got
            if (sha != null && skip > 0) ctx.contentResolver.openInputStream(o.uri)!!.use { h -> var k = skip; while (k > 0) { val c = h.read(buf, 0, minOf(buf.size.toLong(), k).toInt()); if (c <= 0) throw IOException("part"); sha.update(buf, 0, c); k -= c; inc.last = System.currentTimeMillis() } }
            fun get(off: Int, n: Int): Int { val c = try { body.read(buf, off, n) } catch (e: IOException) { -1 }; if (c <= 0) throw Cut(if (inc.dropped) L("보내는 쪽에서 취소했습니다", "The sender cancelled") else L("전송이 끊겼습니다", "The transfer was cut off")); inc.last = System.currentTimeMillis(); return c }
            while (left > 0) { val c = get(0, minOf(buf.size.toLong(), left).toInt()); out.write(buf, 0, c); sha?.update(buf, 0, c); f.got += c; left -= c
                if (System.currentTimeMillis() - last > 250) { last = System.currentTimeMillis(); inc.progress.value = inc.files.sumOf { it.got }.toFloat() / maxOf(1L, inc.total) } }
            if (sha != null) { var at = 0; while (at < 32) at += get(at, 32 - at); if (!sha.digest().contentEquals(buf.copyOf(32))) throw Damaged(L("받은 내용이 보낸 것과 달라 버렸습니다: ", "What arrived differs from what was sent, so it was discarded: ") + f.name) }
            o.done(ctx)
            val st = stampOf(ctx, o.uri); st?.let { if (it.first != f.size) throw IOException(L("파일을 끝까지 쓰지 못했습니다", "The file could not be written completely")) }
            f.uri = o.uri; f.done = true; if (note != null) Ledger.forgetPart(ctx, note, false); Ledger.add(inc.ledger, f, st)
            if (inc.left.decrementAndGet() == 0) { inc.state.value = XState.Done; inc.progress.value = 1f; byToken.remove(inc.token); if (inc.ledger != null) Ledger.save(ctx); withContext(Dispatchers.Main) { onReceived?.invoke(inc) }
                History.add(ctx, Hist(out = false, peer = inc.fromName, peerId = inc.fromId, title = inc.title, bundle = inc.bundle, note = inc.note, xid = inc.xid, ok = true, state = L("받음", "Received"), bytes = inc.total, uris = inc.files.mapNotNull { it.uri?.toString() })) }
            return null
        } catch (e: Exception) {
            // 짝지은 기기의 큰 파일은 끊겼을 때만 받은 데까지 남겨 두고 다음에 그 뒤부터 (사흘). 이 폰의 문제 · 내용이 다름 · 취소면 지움
            if (e is Cut && inc.trusted && !inc.dropped && x != null && note != null && f.got in PART_MIN until f.size) { o.close(); if (inc.dropped) Ledger.dropParts(ctx, inc.fromId ?: "", x) }
            else { o.fail(ctx); if (note != null) Ledger.forgetPart(ctx, note, false) }
            if (inc.ledger != null) Ledger.save(ctx); f.got = 0
            return (e as? IOException ?: IOException(e.message ?: e.javaClass.simpleName)).also { fail(it) }
        }
    }

    /** 저장할 (하위 폴더, 이름): 맞는 규칙이 있으면 저장 위치 안의 규칙 폴더 */
    private fun placeOf(inc: Incoming, f: InFile): Pair<String, String> {
        val folder = f.dir.isNotEmpty(); val tail = if (folder) "/" + f.dir else ""
        val r = Store.rules.toList().firstOrNull { it.matches(if (inc.trusted) inc.fromId else null, f.name, folder) } ?: return inc.baseDir.trim('/') + tail to f.name
        val (sub, name) = if (folder) "" to f.name else SaveRule.fill(r.name, f.name, inc.fromName, java.util.Date(inc.recvStarted))
        val base = if (r.dir.isNotBlank()) safeRelDir(r.dir + "/x") else inc.baseDir.trim('/')
        return listOf(base, sub).filter { it.isNotEmpty() }.joinToString("/") + tail to name
    }
    /** 켜지면 보내기를 지금 한 번 봄 */
    fun kick() { if (running.value) scope.launch { Waits.tick(ctx) } }

    // ───── 주변 찾기: UDP 47291 멀티캐스트 + 브로드캐스트 (PC Discovery.cs 와 같은 패킷) ─────
    private fun packet(t: String) = JSONObject().put("app", "ShareNow").put("t", t).put("id", Store.id).put("name", if (hiding) "PassOver" else Store.name).put("hid", hiding).put("os", "android").put("ver", VERSION).put("port", port).put("addrs", myAddrs(port)).toString().toByteArray()
    private fun announce(t: String = "hi") = scope.launch {
        val d = packet(t); val s = udp ?: return@launch
        if (hiding) {   // 온 망에 알리지 않고, 짝지은 기기가 마지막으로 있던 같은 망의 주소에만
            Store.trusted.toList().flatMap { Known.addrsOf(ctx, it.id) + listOfNotNull(it.addr) }.map { it.substringBeforeLast(':').trim('[', ']') }.filter { Regex("\\d{1,3}(\\.\\d{1,3}){3}").matches(it) && viaOf(it) == "" }.distinct().take(40).forEach { a -> try { s.send(DatagramPacket(d, d.size, InetAddress.getByName(a), UDP_PORT)) } catch (_: Exception) {} }
            return@launch
        }
        for (a in listOf(MCAST, "255.255.255.255") + localIps().filter { !it.startsWith("100.") }.map { it.substringBeforeLast('.') + ".255" })
            try { s.send(DatagramPacket(d, d.size, InetAddress.getByName(a), UDP_PORT)) } catch (_: Exception) {}
    }
    fun refresh() { announce(); scope.launch { probeManual() } }
    private fun upsert(pe: Peer) = scope.launch(Dispatchers.Main) {
        if (pe.id == Store.id) return@launch
        val i = peers.indexOfFirst { it.id == pe.id }
        // 같은 Wi-Fi 로 막 보인 기기는 다른 길(Tailscale · 인터넷)로 덮어쓰지 않음
        if (i >= 0 && pe.via != "" && peers[i].via == "" && !peers[i].manual && System.currentTimeMillis() - peers[i].seen < 60_000) return@launch
        if (i < 0 && peers.size >= 200 && Store.trusted.none { it.id == pe.id }) return@launch   // 지어낸 기기로 목록을 채우지 못하게
        if (i >= 0) peers[i] = pe else peers += pe
        Known.see(ctx, pe.id, pe.name, pe.os, pe.base)
        if (i < 0 && Waits.items.any { it.peer == pe.id }) kick()
    }
    private fun startDiscovery() {
        try {
            mlock = (ctx.getSystemService(Context.WIFI_SERVICE) as WifiManager).createMulticastLock("sharenow").apply { setReferenceCounted(false); acquire() }
            udp = MulticastSocket(null).apply { reuseAddress = true; broadcast = true; bind(InetSocketAddress(UDP_PORT)); try { joinGroup(InetAddress.getByName(MCAST)) } catch (_: Exception) {} }
        } catch (e: Exception) { udp = null }
        disc = scope.launch {
            launch { while (isActive) { announce(); probeManual()
                // 업데이트한 뒤 처음 만나는 짝: 열쇠로 확인할 줄 아는 기기인지 미리 알아 둠
                peers.toList().forEach { pe -> if (Store.trusted.any { it.id == pe.id && (!it.proves || !it.locks && canLock(pe.ver)) }) try { Auth.meet(pe.base, pe.id) } catch (_: Exception) {} }
                delay(30_000) } }
            launch { withContext(Dispatchers.Main) { Waits.load(ctx) }; while (isActive) { delay(20_000); Waits.tick(ctx) } }
            launch { while (isActive) { delay(10_000); watch(); withContext(Dispatchers.Main) { peers.removeAll { (!it.manual || Store.trusted.any { t -> t.id == it.id }) && System.currentTimeMillis() - it.seen > 95_000 } } } }
            val s = udp ?: return@launch; val buf = ByteArray(2048)
            while (isActive) {
                val pk = DatagramPacket(buf, buf.size)
                try { s.receive(pk) } catch (e: Exception) { break }
                try {
                    val o = JSONObject(String(pk.data, 0, pk.length)); if (o.optString("app") !in listOf("ShareNow", "PassOver") || o.optString("id") == Store.id) continue
                    val addr = pk.address.hostAddress ?: continue
                    val id = o.getString("id"); if (!goodId(id)) continue
                    upsert(Peer(id, nameOf(o), oneLine(o.optString("os"), 20) ?: "", addr, o.optInt("port", DEFAULT_PORT), ver = o.optString("ver")))
                    Known.addrs(ctx, o.getString("id"), o.optJSONArray("addrs"))
                    if (o.optString("t") == "hi" && (!hiding || Store.trusted.any { it.id == id })) { val d = packet("here"); s.send(DatagramPacket(d, d.size, pk.address, UDP_PORT)) }
                } catch (_: Exception) {}
            }
        }
    }
    private fun nameOf(o: JSONObject): String = (if (o.optBoolean("hid")) Store.trusted.toList().firstOrNull { it.id == o.optString("id") }?.name else null) ?: oneLine(o.optString("name"), 60) ?: "PassOver"
    private fun canLock(v: String) = v.split('.').mapNotNull { it.toIntOrNull() }.let { it.size >= 2 && (it[0] > 1 || it[0] == 1 && it[1] >= 12) }
    /** 직접 넣은 주소(다른 망 · Tailscale) 와 짝지은 기기의 마지막 주소를 HTTP 로 확인 */
    private suspend fun probeManual() {
        val addrs = Store.manual.toList() + Store.trusted.mapNotNull { it.addr }.map { baseOf(it) }
        for (a in addrs.distinct()) {
            val base = baseOf(a)
            try { val o = Client.info(base, 2500); if (!goodId(o.getString("id"))) continue; upsert(Peer(o.getString("id"), nameOf(o), oneLine(o.optString("os"), 20) ?: "", URI(base).host.trim('[', ']'), URI(base).port.takeIf { it > 0 } ?: DEFAULT_PORT, manual = a in Store.manual, via = viaOf(URI(base).host), ver = o.optString("ver")))
                Known.addrs(ctx, o.getString("id"), o.optJSONArray("addrs")) } catch (_: Exception) {}
        }
        // 짝지은 기기가 같은 Wi-Fi 에 안 보이면: 그 기기가 알려 준 다른 주소(Tailscale · VPN · UPnP 바깥 주소)를 같은 망 → Tailscale → VPN → 인터넷 순으로
        for (t in Store.trusted.toList()) {
            val cur = peers.firstOrNull { it.id == t.id }
            if (cur != null && cur.via == "" && System.currentTimeMillis() - cur.seen < 60_000) continue
            val list = Known.addrsOf(ctx, t.id).sortedBy { a -> when (viaOf(a.substringBeforeLast(':'))) { "" -> 0; "Tailscale" -> 1; "VPN" -> 2; else -> 3 } }
            for (a in list) {
                val base = "http://$a"
                try {
                    val o = Client.info(base, if (viaOf(URI(base).host) == "") 1500 else 3000)
                    if (o.optString("id") != t.id) continue
                    upsert(Peer(t.id, nameOf(o), oneLine(o.optString("os"), 20) ?: "", URI(base).host.trim('[', ']'), URI(base).port.takeIf { it > 0 } ?: DEFAULT_PORT, via = viaOf(URI(base).host).ifEmpty { "VPN" }, ver = o.optString("ver")))
                    Known.addrs(ctx, t.id, o.optJSONArray("addrs")); break
                } catch (_: Exception) {}
            }
        }
    }
}

/** 다른 ShareNow 로 보내기 (PC core/Client.cs 와 같은 순서: ask → upload × n) */
/** 보내기 하나의 취소 손잡이: 지금 걸린 요청을 끊고, 파일 읽기를 멈춤 (여러 기기로 동시에 보내도 따로) */
class Sender {
    @Volatile var cancelled = false; @Volatile var call: okhttp3.Call? = null
    fun cancel() { cancelled = true; try { call?.cancel() } catch (_: Exception) {} }
}

object Client {
    private fun exec(s: Sender, c: OkHttpClient, r: Request): okhttp3.Response { if (s.cancelled) throw IOException(L("취소했습니다", "Cancelled")); return c.newCall(r).also { s.call = it }.execute() }
    val http: OkHttpClient = OkHttpClient.Builder().connectTimeout(5, TimeUnit.SECONDS).readTimeout(120, TimeUnit.SECONDS).writeTimeout(120, TimeUnit.SECONDS).build()
    private val JSON = "application/json; charset=utf-8".toMediaType()
    /** who: 짝지은 기기에만 보이기를 켠 상대도 답하게, 누가 묻는지 알림 */
    fun info(base: String, timeoutMs: Long = 4000, query: String = "?who=" + Uri.encode(Store.id)): JSONObject {
        val c = http.newBuilder().callTimeout(timeoutMs, TimeUnit.MILLISECONDS).build()
        c.newCall(Request.Builder().url("$base/api/info$query").build()).execute().use { val src = it.body!!.source(); if (src.request(1L shl 20)) throw IOException("too long"); val o = JSONObject(src.readUtf8()); if (o.optString("app") !in listOf("ShareNow", "PassOver")) throw IOException("PassOver 가 아닙니다"); return o }
    }
    /** 잠긴 길이면 그 기기의 열쇠로 연결마다 새로 잠금 (연결을 다시 쓰지 않음) */
    private fun via(l: Trusted?, c: OkHttpClient) = if (l == null) c else c.newBuilder().socketFactory(LockedSockets(l, Store.id)).connectionPool(okhttp3.ConnectionPool(0, 1, TimeUnit.SECONDS)).build()
    private fun from() = JSONObject().put("id", Store.id).put("name", Store.name).put("os", "android")
    private fun post(base: String, path: String, o: JSONObject, peerId: String?, timeoutS: Long = 120, s: Sender = Sender()): JSONObject {
        for (again in listOf(false, true)) {
        val head = Auth.meet(base, peerId, again)
        val rb = Request.Builder().url(base + path).post(o.toString().toRequestBody(JSON)); head?.head?.let { rb.header(it.first, it.second) }
        val res = try { exec(s, via(head?.lock, http.newBuilder().readTimeout(timeoutS, TimeUnit.SECONDS).build()), rb.build()) } catch (e: Tunnel.Refused) { if (again) throw Auth.NotThem(head?.lock?.name ?: "?"); continue }
        res.use { val t = it.body!!.string(); val r = try { JSONObject(t) } catch (e: Exception) { JSONObject().put("ok", false).put("error", "HTTP ${it.code}") }
            if (it.code == 401 && r.optBoolean("stale") && !again) return@use   // 상대가 그사이 다시 켜짐: 한 번 더 확인하고
            if (r.optBoolean("bad")) throw Bad(r.optString("error"))
            if (!it.isSuccessful || !r.optBoolean("ok", true)) throw PeerError(r.optString("error").ifEmpty { "HTTP ${it.code}" }); return r }
        }
        throw PeerError("HTTP 401")
    }
    fun sendText(base: String, peerId: String?, text: String, clip: Boolean = false, s: Sender = Sender()) { post(base, "/api/text", JSONObject().put("from", from()).put("text", text).put("clip", clip), peerId, 15, s) }
    fun pair(base: String, pin: String): Trusted {
        val at = URI(base).let { if (it.port > 0 && it.port != DEFAULT_PORT) "${it.host}:${it.port}" else it.host }; val i = info(base, 8000); val there = i.optString("id"); if (there == Store.id) throw PeerError(L("이 기기 자신의 주소입니다", "That is this device's own address"))
        if ("pake" in Route.canOf(i) && Node.goodId(there)) {   // 1.12.0~: PIN 도 짝 열쇠도 망에 내보내지 않음
            val sid = Store.rnd(8); val k = Tunnel.newKey(); val yc = Tunnel.b64(Tunnel.agree(k, Pake.base(pin.trim(), sid, Store.id, there))); val me = from(); if (Node.port > 0 && Node.port != DEFAULT_PORT) me.put("port", Node.port)
            val ys = post(base, "/api/pair2", JSONObject().put("from", me).put("sid", sid).put("y", yc), null, 20).optString("y"); val x = Pake.finish(k, Tunnel.unB64(ys, 32), sid, Store.id, there, yc, ys) ?: throw PeerError("pair2")
            val o = post(base, "/api/pair2", JSONObject().put("sid", sid).put("c", x.fromClient), null, 20); if (!Proof.same(o.optString("m"), x.fromServer)) throw PeerError(L("상대 기기를 확인하지 못해 짝짓지 않았습니다", "Not paired: the other device could not be confirmed"))
            return Trusted(there, oneLine(o.optString("name"), 60) ?: there, x.key, at, true, true, true).also { Store.trust(it) }
        }
        val r = post(base, "/api/pair", JSONObject().put("from", from()).put("pin", pin.trim()), null, 15)
        return Trusted(r.getString("id"), oneLine(r.optString("name"), 60) ?: r.getString("id"), r.getString("key"), at).also { Store.trust(it) }
    }
    /** 거두기: take 가 false 면 몇 개나 되는지 묻기만 */
    fun recall(base: String, peerId: String?, xid: String, token: String, take: Boolean) = post(base, "/api/recall", JSONObject().put("from", from()).put("xid", xid).put("t", token).put("take", take), peerId, 15).let {
        RecallResult(it.optInt("taken"), it.optInt("opened"), it.optInt("changed"), it.optInt("gone"), it.optBoolean("off"), it.optBoolean("late")) }
    /** 받을 기기가 꺼져 있을 때 맡아 줄 수 있는, 지금 켜진 짝지은 기기들 */
    fun keepers(to: String): List<Target> = runBlocking(Dispatchers.IO) { Node.peers.toList().filter { p -> p.id != to && Store.trusted.any { it.id == p.id } }.take(12).map { p -> async { try {
        if ("keep" !in Route.canOf(info(p.base, 2500))) null else post(p.base, "/api/keep/to", JSONObject().put("from", from()).put("ids", JSONArray(listOf(to))), p.id, 5).optJSONArray("ids")?.let { a -> if ((0 until a.length()).any { a.optString(it) == to }) Target(p.id, p.name, p.base) else null } } catch (_: Exception) { null } } }.awaitAll().filterNotNull() }
    /** 맡긴 것을 도로 물림 → back · sent · none */
    fun takeKept(base: String, keeper: String, xid: String): String = post(base, "/api/keep/back", JSONObject().put("from", from()).put("xid", xid), keeper, 15).optString("state")
    /** 상대에게 똑같이(내용까지) 있는 파일을 뺀 나머지. 상대가 옛 버전이거나 짝이 아니면 null (모두 보냄) */
    fun missing(c: Context, base: String, id: String?, items: List<SharedItem>, s: Sender): List<SharedItem>? {
        if (id == null || Store.trusted.none { it.id == id } || "same" !in Route.canOf(info(base, 8000))) return null; val out = ArrayList<SharedItem>(); var at = 0
        while (at < items.size) {
            val part = items.subList(at, minOf(items.size, at + 1000)); val o = post(base, "/api/same", JSONObject().put("from", from()).put("files", JSONArray(part.map { JSONArray(listOf<Any>(it.name, it.size)) })), id, 3600, s); val next = o.optInt("next").coerceIn(0, part.size); if (next == 0) return null
            val have = o.optJSONObject("have") ?: JSONObject()
            for (i in 0 until next) { if (s.cancelled) throw IOException(L("취소했습니다", "Cancelled")); val h = have.optJSONArray("$i"); val mine = if (h == null || h.length() == 0) null else hashOf(c, part[i].uri); if (mine == null || (0 until h!!.length()).none { h.optString(it) == mine }) out += part[i] }
            at += next
        }
        return out
    }
    /** 취소함: 받는 쪽에 남은 조각을 치우게 함 */
    fun drop(base: String, peerId: String, xid: String) { try { post(base, "/api/drop", JSONObject().put("from", from()).put("xid", xid), peerId, 5) } catch (_: Exception) {} }
    /** 받는 쪽이 답한 오류 (거절 · 공간 부족 등) — 다시 보내도 소용없음 */
    open class PeerError(m: String) : IOException(m)
    /** 보내는 쪽 원본의 문제 (바뀜 · 없어짐 · 열 수 없음): 길을 다시 찾아도 소용없음 */
    class SourceError(m: String) : PeerError(m)
    /** 받은 내용이 보낸 것과 다르다고 받는 쪽이 답함 */
    class Bad(m: String) : PeerError(m)
    private fun changed(n: String) = SourceError(L("보내는 사이 원본이 바뀌어 멈췄습니다: ", "Stopped, because the original changed while it was being sent: ") + n.substringAfterLast('/'))
    private fun closed(n: String) = SourceError(L("원본을 열 수 없어 보내지 못했습니다: ", "Not sent, because the original can't be opened: ") + n.substringAfterLast('/'))

    /** items 의 name 에 "폴더/하위/파일" 이 있으면 받는 쪽이 같은 구조로 저장. cancel() 로 멈춤. 실험실 '속도 제한'이면 초당 5 MB
     *  실험실 '끊기면 다시 보내기': 연결 오류면 3번까지, 다 간 파일은 빼고 이어서. status(글) 로 다시 시도 중임을 알림 */
    fun sendFiles(c: Context, base: String, peerId: String?, items0: List<SharedItem>, s: Sender, status: ((String) -> Unit)? = null, info: SendInfo = SendInfo(), again: Boolean = false, progress: (Long, Long) -> Unit) {
        SysLabs.begin(c); var at = base; val paired = peerId != null && Store.trusted.any { it.id == peerId }
        try {
            // 크기 · 바뀐 때는 파일 자체에서 (다른 앱이 알려 준 크기가 틀린 때가 있음)
            val st = items0.map { if (it.size >= PART_MIN || items0.size <= 200) stampOf(c, it.uri) else null }; var broken = 0
            val items = items0.mapIndexed { k, it -> val z = st[k]?.first; if (z != null && z > 0 && z != it.size) SharedItem(it.uri, it.name, z, it.mime) else it }
            val total = items.sumOf { it.size }; var doneFiles = 0; var doneBytes = 0L; var tries = 0; var best = 0L; var since = System.currentTimeMillis(); val ms = items.mapIndexed { k, it -> if (it.size >= PART_MIN) st[k]?.second ?: 0L else 0L }
            while (true) {
                val start = doneFiles; val base0 = doneBytes
                try { sendBatch(c, at, peerId, items.drop(start), ms.drop(start), again || tries > 0, s, info, { k -> doneFiles = start + k + 1; doneBytes += items[start + k].size }) { d, _ -> if (base0 + d > best) { best = base0 + d; since = System.currentTimeMillis() }; progress(base0 + d, total) }; break }
                catch (e: Bad) { if (s.cancelled || !paired || "part" !in info.can || broken >= 2) throw e; broken++; tries++; status?.invoke(L("오는 길에 내용이 달라져 그 파일을 다시 보내는 중", "It was damaged on the way, sending that file again")) }
                catch (e: IOException) {
                    // 짝지은 1.11.0 이상 기기: 길을 다시 찾아(다른 망이어도) 받은 데부터 2분 동안 이어 보냄
                    if (!s.cancelled && e !is PeerError && e !is java.io.FileNotFoundException && paired && "part" in info.can) {
                        status?.invoke(L("끊겨서 길을 다시 찾는 중", "Connection lost, looking for a way")); tries++; Thread.sleep(minOf(2000L * tries, 6000L)); var way: Route.Way? = null
                        while (!s.cancelled && System.currentTimeMillis() - since < 120_000) { way = Route.find(c, peerId!!, listOf(at)); if (way != null) break; Thread.sleep(3000) }
                        if (s.cancelled) throw IOException(L("취소했습니다", "Cancelled"))
                        if (way == null || System.currentTimeMillis() - since >= 120_000) throw e
                        at = way.base; status?.invoke(L("이어서 보내는 중", "Continuing")); continue
                    }
                    if (s.cancelled || e is PeerError || !Store.lab("lab.autoRetry") || tries >= 3) throw e
                    tries++; status?.invoke(L("끊겨서 다시 보내는 중 ($tries/3)", "Connection lost, retrying ($tries/3)"))
                    Thread.sleep(2000L * tries); if (s.cancelled) throw IOException(L("취소했습니다", "Cancelled"))
                }
            }
            progress(total, total)
        } catch (e: SourceError) { if (paired && "part" in info.can) drop(at, peerId!!, info.xid); throw e }
        finally { SysLabs.end(); if (s.cancelled && paired && "part" in info.can) drop(at, peerId!!, info.xid) }
    }

    private fun sendBatch(c: Context, base: String, peerId: String?, items: List<SharedItem>, ms: List<Long>, resume: Boolean, s: Sender, info: SendInfo, onFileDone: (Int) -> Unit, progress: (Long, Long) -> Unit) {
        val total = items.sumOf { it.size }; val limit = if (Store.lab("lab.speedLimit")) 5L shl 20 else 0L; var t0 = 0L
        val ask = JSONObject().put("from", from()).put("files", JSONArray(items.mapIndexed { k, it -> JSONObject().put("name", it.name).put("size", it.size).put("m", ms[k]) }))
            .put("xid", info.xid).apply { info.title?.let { put("title", it) }; info.note?.let { put("note", it) }; if (info.dirs.isNotEmpty()) put("dirs", JSONArray(info.dirs)); if (info.into) put("into", true); info.keepFor?.let { put("for", JSONObject().put("id", it.id).put("name", it.name)) } }
        if (resume) ask.put("resume", true)   // 끊긴 뒤 이어 보내기: 받는 쪽(짝지은 PC)이 같은 폴더에 이어 담음
        if ((items.size > OLD_FILES || items.size > 1000 && ask.toString().toByteArray().size >= 1 shl 20) && "many" !in Route.canOf(info(base, 8000)))
            throw PeerError(L("상대 기기의 PassOver 가 옛 버전이라 파일 ${items.size}개를 한 번에 받지 못합니다. 상대도 업데이트하거나 나누어 보내세요.", "The other device has an older PassOver that can't take ${items.size} files at once. Update it, or send them in parts."))
        val r = post(base, "/api/ask", ask, peerId, 125, s); val sum = "sum" in Route.canOf(r)
        val token = r.getString("token"); var done = 0L
        info.token = token; info.can = Route.canOf(r); info.onAsked?.invoke(); val have = r.optJSONObject("have")
        // 옛 버전은 메모를 모름: 글로 따로 한 번
        if ("note" !in info.can && info.note != null && !info.noteSent) { info.noteSent = true; try { sendText(base, peerId, (info.title?.let { it + "\n" } ?: "") + info.note, s = s) } catch (e: IOException) { if (s.cancelled) throw e } }
        val lock = Auth.meet(base, peerId)?.lock; val net = via(lock, if ("part" in info.can) http.newBuilder().writeTimeout(30, TimeUnit.SECONDS).build() else http)
        val stream = r.optBoolean("stream")   // 받는 쪽이 1.7.0 이상: 작은 파일을 요청 하나에 이어 붙여 보냄
        var i = 0; var most = 200   // 한 번에 이어 붙일 개수: 받는 쪽의 빠르기에 맞춤 (PC core/Client.cs 와 같음)
        while (i < items.size) {
            // 이어 붙일 묶음: 8 MB 보다 작은 파일을 1000개 · 64 MB 까지
            val hv = have?.optJSONObject("$i"); if (hv?.optBoolean("d") == true) { done += items[i].size; progress(done, total); onFileDone(i); i++; continue }   // 이미 다 받은 파일
            val skip = hv?.optLong("o")?.takeIf { it in 1..items[i].size && tailHash(c, items[i].uri, it) == hv.optString("c") } ?: 0L
            var n = 1; var bytes = items[i].size - skip; done += skip
            if (stream && skip == 0L && items[i].size < (8 shl 20)) while (i + n < items.size && n < most && have?.has("${i + n}") != true && items[i + n].size < (8 shl 20) && bytes + items[i + n].size <= (64L shl 20)) bytes += items[i + n++].size
            val part = items.subList(i, i + n); val len = bytes + if (sum) 32L * n else 0L; val first = i
            val body = object : RequestBody() {
                override fun contentType() = "application/octet-stream".toMediaType()
                override fun contentLength() = len
                override fun isOneShot() = true
                override fun writeTo(sink: BufferedSink) {
                    val buf = ByteArray(128 * 1024); var last = 0L
                    if (t0 == 0L) t0 = System.currentTimeMillis()
                    part.forEachIndexed { at, it ->
                        val ins = try { c.contentResolver.openInputStream(it.uri) } catch (e: Exception) { null } ?: throw closed(it.name)
                        ins.use {  _ -> val sha = if (sum) MessageDigest.getInstance("SHA-256") else null
                            fun next(n: Int) = try { ins.read(buf, 0, n) } catch (e: IOException) { throw closed(it.name) }
                            // 이어 보낼 때: 이미 가 있는 앞부분도 확인값에 넣음
                            var sk = skip; while (sk > 0) { val k = next(minOf(buf.size.toLong(), sk).toInt()); if (k <= 0) throw changed(it.name); sha?.update(buf, 0, k); sk -= k }
                            // 보내겠다고 한 크기만큼만. 다 읽은 순간 원본이 바뀌었으면 마지막 조각을 보내지 않고 멈춤
                            var left = it.size - skip
                            fun same() { if (ins.read() >= 0) throw changed(it.name); if (it.size >= PART_MIN && ms[first + at] != 0L) stampOf(c, it.uri)?.let { z -> if (z.first != it.size || z.second != ms[first + at]) throw changed(it.name) } }
                            if (left == 0L) same()
                            while (left > 0) { if (s.cancelled) throw IOException(L("취소했습니다", "Cancelled")); val k = next(minOf(buf.size.toLong(), left).toInt()); if (k <= 0) throw changed(it.name); left -= k; if (left == 0L) same()
                                sha?.update(buf, 0, k); sink.write(buf, 0, k); done += k
                                if (limit > 0) { val ahead = done * 1000 / limit - (System.currentTimeMillis() - t0); if (ahead > 5) Thread.sleep(minOf(ahead, 2000)) }
                                if (System.currentTimeMillis() - last > 200) { last = System.currentTimeMillis(); progress(done, total) } }
                            if (sha != null) sink.write(sha.digest())
                        }
                    }
                }
            }
            val rb = Request.Builder().url("$base/api/upload?t=$token&i=$i" + (if (n > 1) "&n=$n" else "") + (if (skip > 0) "&o=$skip" else "") + if (sum) "&s=1" else "").put(body)
            val began = System.currentTimeMillis(); val line = if (skip > (200L shl 20)) net.newBuilder().writeTimeout(30 + skip / (20L shl 20), TimeUnit.SECONDS).build() else net   // 받는 쪽도 앞부분을 읽어 보는 동안 기다림
            try { exec(s, line, rb.build()).use { res -> if (!res.isSuccessful) { val e = try { JSONObject(res.body!!.string()) } catch (e: Exception) { JSONObject() }; val m = e.optString("error").ifEmpty { "HTTP ${res.code}" }; throw if (e.optBoolean("bad")) Bad(m) else PeerError(m) } } }
            catch (e: IOException) {
                // 받는 쪽이 스스로 멈춘 것(공간 부족 등)이면 '끊김' 이 아니라 그 까닭으로
                if (e !is PeerError && !s.cancelled && "why" in Route.canOf(r)) { val why = try { via(lock, http.newBuilder().callTimeout(4, TimeUnit.SECONDS).build()).newCall(Request.Builder().url("$base/api/why?t=$token").build()).execute().use { JSONObject(it.body!!.string()).strOrNull("error") } } catch (_: Exception) { null }; if (why != null) throw PeerError(why) }
                throw e
            }
            if (n == most) (System.currentTimeMillis() - began).let { took -> most = if (took < 2500) minOf(1000, most * 2) else if (took > 8000) maxOf(25, most / 2) else most }
            for (k in 0 until n) onFileDone(i + k)
            i += n
        }
        progress(total, total)
    }
}

/** 파일 전체의 SHA-256 (열 수 없으면 null) */
fun hashOf(c: Context, u: Uri): String? = try { c.contentResolver.openInputStream(u)?.use { i -> val d = MessageDigest.getInstance("SHA-256"); val b = ByteArray(256 * 1024); while (true) { val n = i.read(b); if (n < 0) break; d.update(b, 0, n) }; d.digest().joinToString("") { "%02x".format(it) } } } catch (_: Exception) { null }
/** content:// 를 이름 · 크기 · 형식과 함께 */
fun describe(c: Context, uri: Uri): SharedItem? = try {
    var name = uri.lastPathSegment ?: "file"; var size = -1L
    c.contentResolver.query(uri, arrayOf(OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE), null, null, null)?.use { if (it.moveToFirst()) { it.getString(0)?.let { n -> name = n }; if (!it.isNull(1)) size = it.getLong(1) } }
    if (size < 0) size = c.contentResolver.openAssetFileDescriptor(uri, "r")?.use { it.length } ?: -1
    if (size < 0) null else SharedItem(uri, safeName(name), size, c.contentResolver.getType(uri) ?: "application/octet-stream")
} catch (e: Exception) { null }

/** 크기를 알려 주지 않는 것(다른 앱이 그때그때 만들어 주는 파일)은 한 번 받아 두고 보냄. 그래도 안 되면 null */
fun describeOrCopy(c: Context, uri: Uri): SharedItem? = describe(c, uri) ?: try {
    var name = "file"; try { c.contentResolver.query(uri, arrayOf(OpenableColumns.DISPLAY_NAME), null, null, null)?.use { if (it.moveToFirst()) it.getString(0)?.let { n -> name = n } } } catch (_: Exception) {}
    val d = File(c.cacheDir, "shared/" + Store.rnd(4)).apply { mkdirs() }; val f = File(d, safeName(name)); c.contentResolver.openInputStream(uri)!!.use { i -> f.outputStream().use { i.copyTo(it) } }
    SharedItem(androidx.core.content.FileProvider.getUriForFile(c, "com.namulabs.sharenow.files", f), f.name, f.length(), c.contentResolver.getType(uri) ?: "application/octet-stream")
} catch (e: Exception) { null }

/** 폴더 안의 것: 파일 · 빈 폴더 · 열 수 없어 빠진 폴더 · 너무 많음 */
class TreeList(val items: List<SharedItem>, val dirs: List<String>, val missing: List<String>, val tooMany: Boolean)
/** 폴더 고르기(OpenDocumentTree) → 안의 파일 전부, 이름은 "폴더/하위/파일" (받는 쪽이 같은 구조로 저장) */
fun describeTree(c: Context, tree: Uri, max: Int = MAX_FILES): TreeList {
    val out = ArrayList<SharedItem>(); val dirs = ArrayList<String>(); val missing = ArrayList<String>(); var over = false; val cr = c.contentResolver
    val rootId = android.provider.DocumentsContract.getTreeDocumentId(tree)
    fun walk(docId: String, path: String) {
        var any = false; val kids = android.provider.DocumentsContract.buildChildDocumentsUriUsingTree(tree, docId)
        val q = try { cr.query(kids, arrayOf(android.provider.DocumentsContract.Document.COLUMN_DOCUMENT_ID, android.provider.DocumentsContract.Document.COLUMN_DISPLAY_NAME, android.provider.DocumentsContract.Document.COLUMN_MIME_TYPE, android.provider.DocumentsContract.Document.COLUMN_SIZE), null, null, null) } catch (_: Exception) { null }
        if (q == null) { missing += "$path/"; return }
        q.use { cur ->
            while (cur.moveToNext()) { any = true; if (out.size >= max) { over = true; return }
                val id = cur.getString(0); val name = safeName(cur.getString(1)); val mime = cur.getString(2) ?: "application/octet-stream"
                if (mime == android.provider.DocumentsContract.Document.MIME_TYPE_DIR) walk(id, "$path/$name")
                else out += SharedItem(android.provider.DocumentsContract.buildDocumentUriUsingTree(tree, id), "$path/$name", if (cur.isNull(3)) stampOf(c, android.provider.DocumentsContract.buildDocumentUriUsingTree(tree, id))?.first ?: 0L else cur.getLong(3), mime)
            }
        }
        if (!any) dirs += path
    }
    try {
        val top = cr.query(android.provider.DocumentsContract.buildDocumentUriUsingTree(tree, rootId), arrayOf(android.provider.DocumentsContract.Document.COLUMN_DISPLAY_NAME), null, null, null)?.use { if (it.moveToFirst()) it.getString(0) else null } ?: "folder"
        walk(rootId, safeName(top))
    } catch (_: Exception) { missing += "…" }
    return TreeList(out, dirs, missing, over)
}

/** 글을 파일로 (공유 메뉴의 긴 글 · 링크 공유용) */
fun textItem(c: Context, text: String): SharedItem {
    val f = File(c.cacheDir, "PassOver-" + System.currentTimeMillis() + ".txt"); f.writeText(text)
    return SharedItem(androidx.core.content.FileProvider.getUriForFile(c, "com.namulabs.sharenow.files", f), f.name, f.length(), "text/plain")
}

/** GitHub 비밀 Gist 'PassOver memos' (PC core/Gist.cs · 웹과 같은 메모) */
object Gist {
    data class Memo(val name: String, val text: String)
    private var gid: String? = null
    private fun req(path: String, method: String = "GET", body: JSONObject? = null): String {
        val rb = Request.Builder().url("https://api.github.com$path").header("Authorization", "Bearer " + Store.gistToken).header("Accept", "application/vnd.github+json")
        when (method) { "POST" -> rb.post(body!!.toString().toRequestBody("application/json".toMediaType())); "PATCH" -> rb.patch(body!!.toString().toRequestBody("application/json".toMediaType())) }
        Client.http.newCall(rb.build()).execute().use { if (!it.isSuccessful) throw IOException(if (it.code == 401) "토큰이 맞지 않습니다" else "GitHub ${it.code}"); return it.body!!.string() }
    }
    private fun id(): String {
        gid?.let { return it }
        for (p in 1..10) { val a = JSONArray(req("/gists?per_page=100&page=$p")); if (a.length() == 0) break
            for (i in 0 until a.length()) if (a.getJSONObject(i).optString("description") == "ShareNow memos") return a.getJSONObject(i).getString("id").also { gid = it } }
        val c = JSONObject(req("/gists", "POST", JSONObject().put("description", "ShareNow memos").put("public", false).put("files", JSONObject().put("README.md", JSONObject().put("content", "PassOver 클라우드 메모 · PassOver cloud memos")))))
        return c.getString("id").also { gid = it }
    }
    fun reset() { gid = null }
    fun list(): List<Memo> { val f = JSONObject(req("/gists/" + id())).getJSONObject("files"); return f.keys().asSequence().filter { it != "README.md" }.map { Memo(it, f.getJSONObject(it).optString("content")) }.sortedByDescending { it.name }.toList() }
    fun save(name: String?, text: String): String { val n = name ?: ("memo-" + java.text.SimpleDateFormat("yyyyMMdd-HHmmss", java.util.Locale.US).format(java.util.Date()) + ".md")
        req("/gists/" + id(), "PATCH", JSONObject().put("files", JSONObject().put(n, JSONObject().put("content", text)))); return n }
    fun delete(name: String) { req("/gists/" + id(), "PATCH", JSONObject().put("files", JSONObject().put(name, JSONObject.NULL))) }
}

/** 웹 메모 링크: deflate-raw + base64url 을 # 뒤에 (웹 앱 docs/app 과 같은 형식) */
fun webMemoUrl(text: String): String {
    val bo = ByteArrayOutputStream(); val d = java.util.zip.Deflater(9, true)
    java.util.zip.DeflaterOutputStream(bo, d).use { it.write(text.toByteArray()) }
    return WEB_URL + "#memo=" + android.util.Base64.encodeToString(bo.toByteArray(), android.util.Base64.URL_SAFE or android.util.Base64.NO_PADDING or android.util.Base64.NO_WRAP)
}
