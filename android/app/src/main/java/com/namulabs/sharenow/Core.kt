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
const val VERSION = "1.2.0"
const val DEFAULT_PORT = 47290
const val UDP_PORT = 47291
const val MCAST = "239.255.72.91"
const val WEB_URL = "https://kgy9948.github.io/PassOver/app/"

data class Trusted(val id: String, val name: String, val key: String, val addr: String?)

object Store {
    private lateinit var p: android.content.SharedPreferences
    lateinit var id: String; var name = ""; var autoAccept = false; var theme = "auto"; var gistToken = ""
    /** 처음 설정을 마쳤거나 건너뜀 */
    var setupDone by androidx.compose.runtime.mutableStateOf(true)
    /** 받은 파일을 저장할 폴더 (SAF 트리 Uri, null = 다운로드/ShareNow) */
    var saveTree by androidx.compose.runtime.mutableStateOf<String?>(null)
    val trusted = mutableStateListOf<Trusted>()
    val manual = mutableStateListOf<String>()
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
        JSONArray(p.getString("trusted", "[]")).let { a -> for (i in 0 until a.length()) a.getJSONObject(i).let { trusted += Trusted(it.getString("id"), it.getString("name"), it.getString("key"), it.optString("addr").ifEmpty { null }) } }
        JSONArray(p.getString("manual", "[]")).let { a -> for (i in 0 until a.length()) manual += a.getString(i) }
    }
    fun save() {
        p.edit().putString("name", name).putBoolean("autoAccept", autoAccept).putString("theme", theme).putString("gist", gistToken).putBoolean("setupDone", setupDone).putString("saveTree", saveTree)
            .putString("trusted", JSONArray(trusted.map { JSONObject().put("id", it.id).put("name", it.name).put("key", it.key).put("addr", it.addr ?: "") }).toString())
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
fun safeName(n: String?) = (n ?: "file").substringAfterLast('/').substringAfterLast('\\').replace(Regex("[\\u0000-\\u001f<>:\"|?*]"), "_").trim().trimStart('.').ifEmpty { "file" }.take(180)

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
class Req(val method: String, val path: String, val q: Map<String, String>, val h: Map<String, String>, val body: InputStream, val length: Long, val remote: String) {
    fun text(max: Int = 1 shl 20): String { if (length > max) throw IOException("too big"); return String(body.readNBytesCompat(length.toInt()), Charsets.UTF_8) }
    fun json() = try { JSONObject(text()) } catch (e: Exception) { JSONObject() }
}
private fun InputStream.readNBytesCompat(n: Int): ByteArray { val b = ByteArray(n); var o = 0; while (o < n) { val r = read(b, o, n - o); if (r < 0) break; o += r }; return if (o == n) b else b.copyOf(o) }

class Res(private val out: OutputStream) {
    var sent = false
    fun head(code: Int, type: String, len: Long, extra: Map<String, String> = emptyMap()) {
        sent = true
        val sb = StringBuilder("HTTP/1.1 $code ${if (code < 300) "OK" else "Error"}\r\nContent-Type: $type\r\nContent-Length: $len\r\nConnection: close\r\nAccess-Control-Allow-Origin: *\r\nAccess-Control-Allow-Headers: *\r\nAccess-Control-Allow-Methods: GET, POST, PUT, OPTIONS\r\nCache-Control: no-store\r\n")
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

class MiniHttp(private val handler: suspend (Req, Res) -> Unit) {
    private var ss: ServerSocket? = null
    private val scope = CoroutineScope(Dispatchers.IO + SupervisorJob())
    var port = 0; private set
    fun start(want: Int): Int {
        for (p in want until want + 20) {
            try { ss = ServerSocket().apply { reuseAddress = true; bind(InetSocketAddress(p)) }; port = p; break } catch (_: IOException) {}
        }
        val s = ss ?: throw IOException("no port")
        scope.launch { while (isActive) { val c = try { s.accept() } catch (e: Exception) { break }; launch { serve(c) } } }
        return port
    }
    fun stop() { try { ss?.close() } catch (_: Exception) {}; scope.cancel() }
    private suspend fun serve(c: Socket) = c.use {
        try {
            c.soTimeout = 120_000
            val ins = BufferedInputStream(c.getInputStream(), 64 * 1024); val out = BufferedOutputStream(c.getOutputStream(), 64 * 1024)
            fun line(): String? { val sb = StringBuilder(); while (true) { val b = ins.read(); if (b < 0) return if (sb.isEmpty()) null else sb.toString(); if (b == '\n'.code) return sb.toString().trimEnd('\r'); sb.append(b.toChar()); if (sb.length > 16384) return null } }
            val first = line() ?: return@use
            val parts = first.split(' '); if (parts.size < 2) return@use
            val h = HashMap<String, String>()
            while (true) { val l = line() ?: break; if (l.isEmpty()) break; val i = l.indexOf(':'); if (i > 0) h[l.substring(0, i).trim().lowercase()] = String(l.substring(i + 1).trim().toByteArray(Charsets.ISO_8859_1), Charsets.UTF_8) }
            val target = parts[1]; val qi = target.indexOf('?')
            val path = URLDecoder.decode(if (qi < 0) target else target.substring(0, qi), "UTF-8")
            val q = if (qi < 0) emptyMap() else target.substring(qi + 1).split('&').filter { it.contains('=') }.associate { URLDecoder.decode(it.substringBefore('='), "UTF-8") to URLDecoder.decode(it.substringAfter('='), "UTF-8") }
            val len = h["content-length"]?.toLongOrNull() ?: 0L
            if (h["expect"]?.equals("100-continue", true) == true) { out.write("HTTP/1.1 100 Continue\r\n\r\n".toByteArray()); out.flush() }
            val body = object : InputStream() {
                var left = len
                override fun read(): Int { if (left <= 0) return -1; val b = ins.read(); if (b >= 0) left--; return b }
                override fun read(b: ByteArray, off: Int, n: Int): Int { if (left <= 0) return -1; val r = ins.read(b, off, minOf(n.toLong(), left).toInt()); if (r > 0) left -= r; return r }
            }
            val res = Res(out)
            if (parts[0] == "OPTIONS") { res.bytes(204, "text/plain", ByteArray(0)); return@use }
            try { handler(Req(parts[0], path, q, h, body, len, (c.inetAddress as? InetAddress)?.hostAddress ?: ""), res) }
            catch (e: Exception) { if (!res.sent) res.json(JSONObject().put("ok", false).put("error", e.message ?: "error"), 500) }
            out.flush()
        } catch (_: Exception) {}
    }
}

// ───────────── 주고받기 상태 ─────────────
enum class XState { Asking, Receiving, Done, Rejected, Failed }
class InFile(val name: String, val size: Long, val dir: String = "") { var got = 0L; var done = false; var uri: Uri? = null }
class Incoming(val token: String, val fromId: String?, val fromName: String, val trusted: Boolean, val files: List<InFile>) {
    val state = mutableStateOf(XState.Asking); val progress = mutableStateOf(0f); var error: String? = null
    val total get() = files.sumOf { it.size }
    var recvStarted = 0L; var baseDir = ""
    /** 받는 속도 (바이트/초) · 남은 초 */
    val speed: Double get() { val t = (System.currentTimeMillis() - recvStarted) / 1000.0; return if (recvStarted > 0 && t > 0.5) files.sumOf { it.got } / t else 0.0 }
    val eta: Double get() = speed.let { if (it > 0) (total - files.sumOf { f -> f.got }) / it else -1.0 }
    val decision = CompletableDeferred<Boolean>()
}
class TextMsg(val fromName: String, val text: String, val at: Long = System.currentTimeMillis(), val trusted: Boolean = false)
class SharedItem(val uri: Uri, val name: String, val size: Long, val mime: String)
class Share(val token: String, val items: List<SharedItem>, val text: String?, val expires: Long)

data class Peer(val id: String, val name: String, val os: String, val addr: String, val port: Int, val manual: Boolean = false, val seen: Long = System.currentTimeMillis(), val via: String = "") {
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

    private fun trustedFrom(r: Req, id: String?): Trusted? {
        val key = r.h["x-sharenow-key"] ?: return null; if (id.isNullOrEmpty()) return null
        val t = Store.trusted.firstOrNull { it.id == id } ?: return null
        return if (MessageDigest.isEqual(t.key.toByteArray(), key.toByteArray())) t else null
    }
    private fun asset(n: String) = ctx.assets.open(n).use { String(it.readBytes(), Charsets.UTF_8) }

    private suspend fun handle(r: Req, w: Res) {
        val p = r.path
        if (r.method == "GET" && (p == "/" || p == "/index.html")) return w.html(asset("node.html").replace("{{NAME}}", Store.name.replace("<", "&lt;")))
        if (r.method == "GET" && p == "/api/info") return w.json(JSONObject().put("app", "ShareNow").put("id", Store.id).put("name", Store.name).put("os", "android").put("ver", VERSION).put("port", port).put("addrs", myAddrs(port)))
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
            val o = r.json(); val fid = o.optJSONObject("from")?.optString("id"); val tp = trustedFrom(r, fid)
            val t = o.optString("text"); if (t.isEmpty()) return w.json(JSONObject().put("ok", false), 400)
            val m = TextMsg(tp?.name ?: o.optJSONObject("from")?.optString("name")?.ifEmpty { null } ?: r.remote, t, trusted = tp != null)
            withContext(Dispatchers.Main) { texts.add(0, m); onText?.invoke(m, o.optBoolean("clip") && tp != null) }
            History.add(ctx, Hist(out = false, peer = m.fromName, peerId = fid, title = "✉ " + shortText(m.text), ok = true, state = if (o.optBoolean("clip") && tp != null) L("클립보드", "Clipboard") else L("받은 글", "Text"), text = m.text.takeIf { it.length <= 20000 }))
            return w.json(JSONObject().put("ok", true))
        }
        if (r.method == "POST" && p == "/api/pair") {
            val o = r.json(); val pinIn = o.optString("pin"); val from = o.optJSONObject("from"); val id = from?.optString("id") ?: ""
            val now = System.currentTimeMillis()
            val ok = synchronized(this) {
                if (now > pinWindow) { pinFails = 0; pinWindow = now + 10 * 60_000 }
                val good = pinFails < 5 && pin.value != null && now < pinUntil && pinIn == pin.value && id.isNotEmpty()
                if (!good) pinFails++ else pin.value = null; good
            }
            if (!ok) return w.json(JSONObject().put("ok", false).put("error", "PIN 이 맞지 않습니다"), 403)
            val key = Store.rndUrl(24)
            withContext(Dispatchers.Main) { Store.trust(Trusted(id, from?.optString("name")?.ifEmpty { null } ?: id, key, r.remote)) }
            return w.json(JSONObject().put("ok", true).put("key", key).put("id", Store.id).put("name", Store.name))
        }
        w.json(JSONObject().put("ok", false).put("error", "not found"), 404)
    }

    private suspend fun ask(r: Req, w: Res) {
        val o = r.json(); val arr = o.optJSONArray("files")
        if (arr == null || arr.length() == 0 || arr.length() > 5000) return w.json(JSONObject().put("ok", false).put("error", "파일이 없습니다"), 400)
        val from = o.optJSONObject("from"); val fid = from?.optString("id"); val tp = trustedFrom(r, fid)
        val inc = Incoming(Store.rndUrl(12), fid, tp?.name ?: from?.optString("name")?.ifEmpty { null } ?: r.remote, tp != null,
            (0 until arr.length()).map { arr.getJSONObject(it).let { f -> InFile(safeName(f.optString("name")), maxOf(0L, f.optLong("size")), safeRelDir(f.optString("name"))) } })
        // 실험실 '보낸 기기별 폴더': 다운로드/ShareNow/기기 이름
        inc.baseDir = if (Store.lab("lab.senderFolders")) "/" + safeName(inc.fromName) else ""
        withContext(Dispatchers.Main) { incoming.add(0, inc) }
        val ok = if (tp != null || Store.autoAccept) true else {
            withContext(Dispatchers.Main) { onAsk?.invoke(inc) }
            withTimeoutOrNull(90_000) { inc.decision.await() } ?: false
        }
        if (!ok) { inc.state.value = XState.Rejected; return w.json(JSONObject().put("ok", false).put("error", "받는 쪽에서 거절했습니다"), 403) }
        inc.state.value = XState.Receiving; inc.recvStarted = System.currentTimeMillis(); byToken[inc.token] = inc
        w.json(JSONObject().put("ok", true).put("token", inc.token).put("stream", true))   // stream: 여러 파일을 요청 하나에 이어 받을 수 있음
    }

    /** 파일 받기. i = 첫 파일, n = 이어 붙인 파일 수 (1.7.0~ 작은 파일 여러 개를 요청 하나에 차례로 → 훨씬 빠름) */
    private suspend fun upload(r: Req, w: Res) {
        val inc = byToken[r.q["t"] ?: ""]; val i = r.q["i"]?.toIntOrNull(); val n = r.q["n"]?.toIntOrNull() ?: 1
        if (inc == null || inc.state.value != XState.Receiving || i == null || n < 1 || i < 0 || i + n > inc.files.size || (i until i + n).any { inc.files[it].done })
            return w.json(JSONObject().put("ok", false).put("error", "잘못된 요청"), 400)
        val want = (i until i + n).sumOf { inc.files[it].size }
        if (r.length > want + 1 || (n > 1 && r.length != want)) return w.json(JSONObject().put("ok", false).put("error", "크기가 다릅니다"), 400)
        SysLabs.begin(ctx)
        try {
            for (k in i until i + n) {
                val err = saveOne(r.body, inc, inc.files[k])
                if (err != null) { if (!w.sent) w.json(JSONObject().put("ok", false).put("error", err).put("done", k - i), 500); return }
            }
            w.json(JSONObject().put("ok", true).put("done", n))
        } finally { SysLabs.end() }
    }

    /** 파일 하나를 크기만큼만 읽어 저장 (이어 붙인 본문이면 뒤는 다음 파일). 실패하면 오류 글 */
    private suspend fun saveOne(body: java.io.InputStream, inc: Incoming, f: InFile): String? {
        // 저장 위치: 고른 폴더(SD · USB 포함) 또는 다운로드/ShareNow. 고른 폴더를 못 쓰면 기본 위치로 받고 SaveTo.lost
        val o = SaveTo.create(ctx, inc.baseDir.trim('/') + (if (f.dir.isNotEmpty()) "/" + f.dir else ""), f.name, null, f.size) ?: return "저장할 수 없습니다"
        try {
            val out = o.out
            val buf = ByteArray(128 * 1024); var last = 0L; var left = f.size
            while (left > 0) { val c = body.read(buf, 0, minOf(buf.size.toLong(), left).toInt()); if (c < 0) break; out.write(buf, 0, c); f.got += c; left -= c
                if (System.currentTimeMillis() - last > 250) { last = System.currentTimeMillis(); inc.progress.value = inc.files.sumOf { it.got }.toFloat() / maxOf(1L, inc.total) } }
            if (f.got != f.size) throw IOException("끊겼습니다")
            o.done(ctx)
            f.uri = o.uri; f.done = true
            if (inc.files.all { it.done }) { inc.state.value = XState.Done; inc.progress.value = 1f; byToken.remove(inc.token); withContext(Dispatchers.Main) { onReceived?.invoke(inc) }
                History.add(ctx, Hist(out = false, peer = inc.fromName, peerId = inc.fromId, title = if (inc.files.size == 1) inc.files[0].name else L("${inc.files.size}개 파일", "${inc.files.size} files"), ok = true, state = L("받음", "Received"), bytes = inc.total, uris = inc.files.mapNotNull { it.uri?.toString() })) }
            return null
        } catch (e: Exception) {
            o.fail(ctx)
            inc.state.value = XState.Failed; inc.error = e.message; byToken.remove(inc.token)
            return e.message ?: "error"
        }
    }

    // ───── 주변 찾기: UDP 47291 멀티캐스트 + 브로드캐스트 (PC Discovery.cs 와 같은 패킷) ─────
    private fun packet(t: String) = JSONObject().put("app", "ShareNow").put("t", t).put("id", Store.id).put("name", Store.name).put("os", "android").put("ver", VERSION).put("port", port).put("addrs", myAddrs(port)).toString().toByteArray()
    private fun announce(t: String = "hi") = scope.launch {
        val d = packet(t); val s = udp ?: return@launch
        for (a in listOf(MCAST, "255.255.255.255") + localIps().filter { !it.startsWith("100.") }.map { it.substringBeforeLast('.') + ".255" })
            try { s.send(DatagramPacket(d, d.size, InetAddress.getByName(a), UDP_PORT)) } catch (_: Exception) {}
    }
    fun refresh() { announce(); scope.launch { probeManual() } }
    private fun upsert(pe: Peer) = scope.launch(Dispatchers.Main) {
        if (pe.id == Store.id) return@launch
        val i = peers.indexOfFirst { it.id == pe.id }
        // 같은 Wi-Fi 로 막 보인 기기는 다른 길(Tailscale · 인터넷)로 덮어쓰지 않음
        if (i >= 0 && pe.via != "" && peers[i].via == "" && !peers[i].manual && System.currentTimeMillis() - peers[i].seen < 60_000) return@launch
        if (i >= 0) peers[i] = pe else peers += pe
        Known.see(ctx, pe.id, pe.name, pe.os, pe.base)
    }
    private fun startDiscovery() {
        try {
            mlock = (ctx.getSystemService(Context.WIFI_SERVICE) as WifiManager).createMulticastLock("sharenow").apply { setReferenceCounted(false); acquire() }
            udp = MulticastSocket(null).apply { reuseAddress = true; broadcast = true; bind(InetSocketAddress(UDP_PORT)); try { joinGroup(InetAddress.getByName(MCAST)) } catch (_: Exception) {} }
        } catch (e: Exception) { udp = null }
        disc = scope.launch {
            launch { while (isActive) { announce(); probeManual(); delay(30_000) } }
            launch { while (isActive) { delay(10_000); withContext(Dispatchers.Main) { peers.removeAll { !it.manual && System.currentTimeMillis() - it.seen > 95_000 } } } }
            val s = udp ?: return@launch; val buf = ByteArray(2048)
            while (isActive) {
                val pk = DatagramPacket(buf, buf.size)
                try { s.receive(pk) } catch (e: Exception) { break }
                try {
                    val o = JSONObject(String(pk.data, 0, pk.length)); if (o.optString("app") !in listOf("ShareNow", "PassOver") || o.optString("id") == Store.id) continue
                    val addr = pk.address.hostAddress ?: continue
                    upsert(Peer(o.getString("id"), o.optString("name"), o.optString("os"), addr, o.optInt("port", DEFAULT_PORT)))
                    Known.addrs(ctx, o.getString("id"), o.optJSONArray("addrs"))
                    if (o.optString("t") == "hi") { val d = packet("here"); s.send(DatagramPacket(d, d.size, pk.address, UDP_PORT)) }
                } catch (_: Exception) {}
            }
        }
    }
    /** 직접 넣은 주소(다른 망 · Tailscale) 와 짝지은 기기의 마지막 주소를 HTTP 로 확인 */
    private suspend fun probeManual() {
        val addrs = Store.manual.toList() + Store.trusted.mapNotNull { it.addr }.map { "$it:$DEFAULT_PORT" }
        for (a in addrs.distinct()) {
            val base = if (a.startsWith("http")) a.trimEnd('/') else "http://$a"
            try { val o = Client.info(base, 2500); upsert(Peer(o.getString("id"), o.optString("name"), o.optString("os"), URI(base).host.trim('[', ']'), URI(base).port.takeIf { it > 0 } ?: DEFAULT_PORT, manual = a in Store.manual, via = viaOf(URI(base).host)))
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
                    upsert(Peer(t.id, o.optString("name"), o.optString("os"), URI(base).host.trim('[', ']'), URI(base).port.takeIf { it > 0 } ?: DEFAULT_PORT, via = viaOf(URI(base).host).ifEmpty { "VPN" }))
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
    fun info(base: String, timeoutMs: Long = 4000): JSONObject {
        val c = http.newBuilder().callTimeout(timeoutMs, TimeUnit.MILLISECONDS).build()
        c.newCall(Request.Builder().url("$base/api/info").build()).execute().use { val o = JSONObject(it.body!!.string()); if (o.optString("app") !in listOf("ShareNow", "PassOver")) throw IOException("PassOver 가 아닙니다"); return o }
    }
    private fun keyFor(id: String?) = Store.trusted.firstOrNull { it.id == id }?.key
    private fun from() = JSONObject().put("id", Store.id).put("name", Store.name).put("os", "android")
    private fun post(base: String, path: String, o: JSONObject, peerId: String?, timeoutS: Long = 120, s: Sender = Sender()): JSONObject {
        val rb = Request.Builder().url(base + path).post(o.toString().toRequestBody(JSON)); keyFor(peerId)?.let { rb.header("X-ShareNow-Key", it) }
        exec(s, http.newBuilder().readTimeout(timeoutS, TimeUnit.SECONDS).build(), rb.build()).use { val t = it.body!!.string(); val r = try { JSONObject(t) } catch (e: Exception) { JSONObject().put("ok", false).put("error", "HTTP ${it.code}") }
            if (!it.isSuccessful || !r.optBoolean("ok", true)) throw PeerError(r.optString("error").ifEmpty { "HTTP ${it.code}" }); return r }
    }
    fun sendText(base: String, peerId: String?, text: String, clip: Boolean = false, s: Sender = Sender()) { post(base, "/api/text", JSONObject().put("from", from()).put("text", text).put("clip", clip), peerId, 15, s) }
    fun pair(base: String, pin: String): Trusted {
        val r = post(base, "/api/pair", JSONObject().put("from", from()).put("pin", pin.trim()), null, 15)
        return Trusted(r.getString("id"), r.optString("name"), r.getString("key"), URI(base).host).also { Store.trust(it) }
    }
    /** 받는 쪽이 답한 오류 (거절 · 공간 부족 등) — 다시 보내도 소용없음 */
    class PeerError(m: String) : IOException(m)

    /** items 의 name 에 "폴더/하위/파일" 이 있으면 받는 쪽이 같은 구조로 저장. cancel() 로 멈춤. 실험실 '속도 제한'이면 초당 5 MB
     *  실험실 '끊기면 다시 보내기': 연결 오류면 3번까지, 다 간 파일은 빼고 이어서. status(글) 로 다시 시도 중임을 알림 */
    fun sendFiles(c: Context, base: String, peerId: String?, items: List<SharedItem>, s: Sender, status: ((String) -> Unit)? = null, progress: (Long, Long) -> Unit) {
        SysLabs.begin(c)
        try {
            val total = items.sumOf { it.size }; var doneFiles = 0; var doneBytes = 0L; var tries = 0
            while (true) {
                val start = doneFiles; val base0 = doneBytes
                try { sendBatch(c, base, peerId, items.drop(start), tries > 0, s, { k -> doneFiles = start + k + 1; doneBytes += items[start + k].size }) { d, _ -> progress(base0 + d, total) }; break }
                catch (e: IOException) {
                    if (s.cancelled || e is PeerError || !Store.lab("lab.autoRetry") || tries >= 3) throw e
                    tries++; status?.invoke(L("끊겨서 다시 보내는 중 ($tries/3)", "Connection lost, retrying ($tries/3)"))
                    Thread.sleep(2000L * tries); if (s.cancelled) throw IOException(L("취소했습니다", "Cancelled"))
                }
            }
            progress(total, total)
        } finally { SysLabs.end() }
    }

    private fun sendBatch(c: Context, base: String, peerId: String?, items: List<SharedItem>, resume: Boolean, s: Sender, onFileDone: (Int) -> Unit, progress: (Long, Long) -> Unit) {
        val total = items.sumOf { it.size }; val limit = if (Store.lab("lab.speedLimit")) 5L shl 20 else 0L; var t0 = 0L
        val ask = JSONObject().put("from", from()).put("files", JSONArray(items.map { JSONObject().put("name", it.name).put("size", it.size) }))
        if (resume) ask.put("resume", true)   // 끊긴 뒤 이어 보내기: 받는 쪽(짝지은 PC)이 같은 폴더에 이어 담음
        val r = post(base, "/api/ask", ask, peerId, 100, s)
        val token = r.getString("token"); var done = 0L
        val stream = r.optBoolean("stream")   // 받는 쪽이 1.7.0 이상: 작은 파일을 요청 하나에 이어 붙여 보냄
        var i = 0
        while (i < items.size) {
            // 이어 붙일 묶음: 8 MB 보다 작은 파일을 1000개 · 64 MB 까지
            var n = 1; var bytes = items[i].size
            if (stream && items[i].size < (8 shl 20)) while (i + n < items.size && n < 1000 && items[i + n].size < (8 shl 20) && bytes + items[i + n].size <= (64L shl 20)) bytes += items[i + n++].size
            val part = items.subList(i, i + n); val len = bytes
            val body = object : RequestBody() {
                override fun contentType() = "application/octet-stream".toMediaType()
                override fun contentLength() = len
                override fun writeTo(sink: BufferedSink) {
                    val buf = ByteArray(128 * 1024); var last = 0L
                    if (t0 == 0L) t0 = System.currentTimeMillis()
                    for (it in part) c.contentResolver.openInputStream(it.uri)!!.use { ins ->
                        while (true) { if (s.cancelled) throw IOException(L("취소했습니다", "Cancelled")); val k = ins.read(buf); if (k < 0) break; sink.write(buf, 0, k); done += k
                            if (limit > 0) { val ahead = done * 1000 / limit - (System.currentTimeMillis() - t0); if (ahead > 5) Thread.sleep(minOf(ahead, 2000)) }
                            if (System.currentTimeMillis() - last > 200) { last = System.currentTimeMillis(); progress(done, total) } } }
                }
            }
            val rb = Request.Builder().url("$base/api/upload?t=$token&i=$i" + (if (n > 1) "&n=$n" else "")).put(body); keyFor(peerId)?.let { k -> rb.header("X-ShareNow-Key", k) }
            exec(s, http, rb.build()).use { res -> if (!res.isSuccessful) throw PeerError(try { JSONObject(res.body!!.string()).optString("error") } catch (e: Exception) { "HTTP ${res.code}" }) }
            for (k in 0 until n) onFileDone(i + k)
            i += n
        }
        progress(total, total)
    }
}

/** content:// 를 이름 · 크기 · 형식과 함께 */
fun describe(c: Context, uri: Uri): SharedItem? = try {
    var name = uri.lastPathSegment ?: "file"; var size = -1L
    c.contentResolver.query(uri, arrayOf(OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE), null, null, null)?.use { if (it.moveToFirst()) { it.getString(0)?.let { n -> name = n }; if (!it.isNull(1)) size = it.getLong(1) } }
    if (size < 0) size = c.contentResolver.openAssetFileDescriptor(uri, "r")?.use { it.length } ?: -1
    if (size < 0) null else SharedItem(uri, safeName(name), size, c.contentResolver.getType(uri) ?: "application/octet-stream")
} catch (e: Exception) { null }

/** 폴더 고르기(OpenDocumentTree) → 안의 파일 전부, 이름은 "폴더/하위/파일" (받는 쪽이 같은 구조로 저장) */
fun describeTree(c: Context, tree: Uri, max: Int = 5000): List<SharedItem> {
    val out = ArrayList<SharedItem>(); val cr = c.contentResolver
    val rootId = android.provider.DocumentsContract.getTreeDocumentId(tree)
    fun walk(docId: String, path: String) {
        val kids = android.provider.DocumentsContract.buildChildDocumentsUriUsingTree(tree, docId)
        cr.query(kids, arrayOf(android.provider.DocumentsContract.Document.COLUMN_DOCUMENT_ID, android.provider.DocumentsContract.Document.COLUMN_DISPLAY_NAME, android.provider.DocumentsContract.Document.COLUMN_MIME_TYPE, android.provider.DocumentsContract.Document.COLUMN_SIZE), null, null, null)?.use { cur ->
            while (cur.moveToNext() && out.size < max) {
                val id = cur.getString(0); val name = safeName(cur.getString(1)); val mime = cur.getString(2) ?: "application/octet-stream"
                if (mime == android.provider.DocumentsContract.Document.MIME_TYPE_DIR) walk(id, "$path/$name")
                else out += SharedItem(android.provider.DocumentsContract.buildDocumentUriUsingTree(tree, id), "$path/$name", if (cur.isNull(3)) 0L else cur.getLong(3), mime)
            }
        }
    }
    try {
        val top = cr.query(android.provider.DocumentsContract.buildDocumentUriUsingTree(tree, rootId), arrayOf(android.provider.DocumentsContract.Document.COLUMN_DISPLAY_NAME), null, null, null)?.use { if (it.moveToFirst()) it.getString(0) else null } ?: "folder"
        walk(rootId, safeName(top))
    } catch (_: Exception) {}
    return out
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
