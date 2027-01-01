package com.namulabs.sharenow

import android.content.Context
import android.net.Uri
import android.provider.DocumentsContract
import android.system.Os
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableStateOf
import kotlinx.coroutines.*
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.io.FileInputStream
import java.io.IOException
import java.security.MessageDigest
import java.util.concurrent.ConcurrentHashMap
import javax.crypto.Mac
import javax.crypto.spec.SecretKeySpec

// 1.11.0 에서 더한 것 (PC core/Ledger · Rules · Waiting · Client.More 와 같은 규칙): 할 줄 아는 일 알리기(can) · 묶음 이름과 메모 · 거두기 · 이어 받기 · 받을 자리 규칙 · 켜지면 보내기

const val PART_MIN = 1L shl 20
const val RECALL_MS = 24 * 3600_000L

/** 다른 기기가 보낸 짧은 글: 제어 문자를 빼고 자름. 비면 null */
fun oneLine(t: String?, max: Int) = (t ?: "").map { if (it.isISOControl()) ' ' else it }.joinToString("").trim().take(max).trim().ifEmpty { null }
fun clipText(t: String?, max: Int) = (t ?: "").replace("\r", "").filter { it == '\n' || !it.isISOControl() }.trim().take(max).trim().ifEmpty { null }
private fun hex(b: ByteArray) = b.joinToString("") { "%02x".format(it) }
fun JSONObject.strOrNull(k: String): String? = if (isNull(k)) null else optString(k).ifEmpty { null }

/** 짝지은 열쇠를 정말 가졌는지: 임의의 글을 열쇠로 서명해 답함 (열쇠는 보내지 않음) */
object Proof {
    fun make(key: String, nonce: String, id: String): String = Mac.getInstance("HmacSHA256").run { init(SecretKeySpec(key.toByteArray(), "HmacSHA256")); hex(doFinal("passover-proof|$nonce|$id".toByteArray())) }
    fun same(a: String?, b: String?) = a != null && b != null && MessageDigest.isEqual(a.toByteArray(), b.toByteArray())
}

/** 짝 열쇠를 보내지 않고 짝지은 기기임을 보이기 · 보내기 전에 정말 그 기기인지 확인 (PC core/Guard.cs · Client.Meet 과 같음) */
object Auth {
    const val HEADER = "x-passover-auth"
    open class NotThem(name: String, m: String? = null) : Client.PeerError(m ?: L("그 주소의 기기가 짝지은 '$name' 인지 확인되지 않아 보내지 않았습니다. 그쪽에서 짝을 끊었거나 다른 기기입니다. 맞는 기기라면 '받기' 에서 짝을 풀고 다시 짝지으세요.", "Not sent: the device at that address could not be confirmed as the paired '$name'. It unpaired this one, or it is another device. If it is the right one, forget it under 'Receive' and pair again."))
    /** 잠긴 길로 주고받던 기기가 갑자기 잠글 줄 모른다고 함: 사이에 끼어든 누가 잠금을 벗기려는 것일 수 있음 */
    class NotLocked(name: String) : NotThem(name, L("암호화해 주고받던 '$name' 이(가) 지금은 암호화할 수 없다고 해 보내지 않았습니다. 그 기기에 PassOver 1.12.0 이전 버전을 다시 설치했다면 짝을 풀고 다시 짝지으세요.", "Not sent: '$name' used to talk encrypted and now says it can't. If an older PassOver (before 1.12.0) was installed there again, forget it and pair again."))
    /** 붙일 머리글 (옛 방식) 이나 잠글 상대 */
    class Way(val head: Pair<String, String>?, val lock: Trusted?)
    private val secret = Store.rnd(32)
    private fun mac(key: String, t: String) = Mac.getInstance("HmacSHA256").run { init(SecretKeySpec(key.toByteArray(), "HmacSHA256")); hex(doFinal(t.toByteArray())) }
    private fun chalAt(slot: Long, from: String) = "$slot-" + mac(secret, "$slot|$from").take(32)
    private fun slot() = System.currentTimeMillis() / 900_000
    fun chal(from: String) = chalAt(slot(), from)
    fun sign(key: String, id: String, chal: String) = mac(key, "passover-auth|$chal|$id")
    fun who(r: Req): Trusted? {
        val p = r.h[HEADER]?.split(';') ?: return null; if (p.size != 3) return null
        val s = slot(); if ((0..2).none { Proof.same(p[1], chalAt(s - it, r.remote)) }) return null
        val t = Store.trusted.toList().firstOrNull { it.id == p[0] } ?: return null
        return if (Proof.same(p[2], sign(t.key, t.id, p[1]))) t else null
    }
    private class Met(val head: Way, val until: Long)
    private val met = ConcurrentHashMap<String, Met>()
    /** 짝지은 기기면 그 주소를 확인하고 붙일 머리글을 돌려줌 (1분 동안 기억). 짝이 아니면 null, 확인되지 않으면 NotThem */
    fun meet(base: String, id: String?, again: Boolean = false): Way? {
        val t = Store.trusted.toList().firstOrNull { it.id == id } ?: return null; val k = base + "|" + t.id + "|" + t.key
        if (!again) met[k]?.let { if (System.currentTimeMillis() < it.until) return it.head }
        met.remove(k); val nonce = Store.rndUrl(18); val o = Client.info(base, 8000, "?who=${Uri.encode(Store.id)}&n=$nonce")
        val ok = o.optString("id") == t.id && Proof.same(o.strOrNull("proof"), Proof.make(t.key, nonce, t.id))
        if (!ok && (t.proves || o.optString("id") != t.id || "proof" in Route.canOf(o))) throw NotThem(t.name)
        val tight = ok && "lock" in Route.canOf(o); if (t.locks && !tight) throw NotLocked(t.name)
        if (ok && (!t.proves || tight && !t.locks)) android.os.Handler(android.os.Looper.getMainLooper()).post { val i = Store.trusted.indexOfFirst { it.id == t.id && it.key == t.key }; if (i >= 0) { Store.trusted[i] = Store.trusted[i].let { x -> x.copy(proves = true, locks = x.locks || tight) }; Store.save() } }
        val c = o.strOrNull("chal"); val h = if (tight) Way(null, t) else Way(if (ok && c != null) HEADER to t.let { "${Store.id};$c;" + sign(it.key, Store.id, c) } else "X-ShareNow-Key" to t.key, null)
        met[k] = Met(h, System.currentTimeMillis() + 60_000); return h
    }
}

fun canList() = JSONArray(listOfNotNull("note", "part", "proof", "sum", "many", "dirs", "why", "lock", "pake", "same", "into", "via", if (Store.allowRecall.value) "recall" else null))

/** 파일의 실제 크기 · 바뀐 때 (밀리초). 열 수 없으면 null */
fun stampOf(c: Context, u: Uri): Pair<Long, Long>? = try { c.contentResolver.openFileDescriptor(u, "r")?.use { val s = Os.fstat(it.fileDescriptor); s.st_size to s.st_mtim.let { t -> t.tv_sec * 1000 + t.tv_nsec / 1_000_000 } } } catch (e: Exception) { null }
/** 앞 len 바이트의 끝 1 MB 확인값 */
fun tailHash(c: Context, u: Uri, len: Long): String? = try { c.contentResolver.openFileDescriptor(u, "r")?.use { fd -> FileInputStream(fd.fileDescriptor).use { ins ->
    val n = minOf(len, 1L shl 20).toInt(); ins.channel.position(len - n); val b = ByteArray(n); var o = 0; while (o < n) { val r = ins.read(b, o, n - o); if (r < 0) return null; o += r }
    hex(MessageDigest.getInstance("SHA-256").digest(b)) } } } catch (e: Exception) { null }

/** 받은 묶음 장부 (got.json, 이레) 와 끊긴 파일 조각 (parts.json, 사흘) */
object Ledger {
    class F(val uri: String, val size: Long, val m: Long, val wire: String, val srcM: Long, var opened: Boolean = false, var taken: Boolean = false)
    class Got(val xid: String, val from: String, val name: String, val trusted: Boolean, var token: String, var at: Long = System.currentTimeMillis(), val files: MutableList<F> = ArrayList())
    class Part(val from: String, val xid: String, val wire: String, val size: Long, val m: Long, val uri: String, val saf: Boolean, val pending: Boolean, val at: Long = System.currentTimeMillis())
    private var got: MutableList<Got>? = null; private var parts: MutableList<Part>? = null
    private fun gf(c: Context) = File(c.filesDir, "got.json"); private fun pf(c: Context) = File(c.filesDir, "parts.json")
    private fun arr(f: File) = try { JSONArray(f.readText()) } catch (_: Exception) { JSONArray() }
    fun write(f: File, s: String) { try { val t = File(f.path + ".tmp"); t.writeText(s); t.renameTo(f) } catch (_: Exception) {} }
    private fun load(c: Context) {
        if (got != null) return
        got = arr(gf(c)).let { a -> (0 until a.length()).map { a.getJSONObject(it) }.map { o -> Got(o.getString("xid"), o.optString("from"), o.optString("name"), o.optBoolean("trusted"), o.optString("t"), o.optLong("at"),
            o.optJSONArray("files")!!.let { f -> (0 until f.length()).map { f.getJSONObject(it) }.map { F(it.getString("u"), it.optLong("s"), it.optLong("m"), it.optString("n"), it.optLong("sm"), it.optBoolean("o"), it.optBoolean("x")) }.toMutableList() }) }.toMutableList() }
        parts = arr(pf(c)).let { a -> (0 until a.length()).map { a.getJSONObject(it) }.map { Part(it.getString("from"), it.getString("xid"), it.getString("n"), it.optLong("s"), it.optLong("m"), it.getString("u"), it.optBoolean("saf"), it.optBoolean("pend"), it.optLong("at")) }.toMutableList() }
    }
    fun save(c: Context) = synchronized(this) { load(c); write(gf(c), JSONArray(got!!.map { g -> JSONObject().put("xid", g.xid).put("from", g.from).put("name", g.name).put("trusted", g.trusted).put("t", g.token).put("at", g.at)
        .put("files", JSONArray(g.files.map { JSONObject().put("u", it.uri).put("s", it.size).put("m", it.m).put("n", it.wire).put("sm", it.srcM).put("o", it.opened).put("x", it.taken) })) }).toString()) }
    private fun saveParts(c: Context) = write(pf(c), JSONArray(parts!!.map { JSONObject().put("from", it.from).put("xid", it.xid).put("n", it.wire).put("s", it.size).put("m", it.m).put("u", it.uri).put("saf", it.saf).put("pend", it.pending).put("at", it.at) }).toString())
    fun delete(c: Context, uri: String): Boolean = try { val u = Uri.parse(uri); if (DocumentsContract.isDocumentUri(c, u)) DocumentsContract.deleteDocument(c.contentResolver, u) else c.contentResolver.delete(u, null, null) > 0 } catch (e: Exception) { false }

    fun clean(c: Context) = synchronized(this) {
        if (!gf(c).exists() && !pf(c).exists()) return@synchronized
        load(c); val now = System.currentTimeMillis()
        if (got!!.removeAll { now - it.at > 7 * 86400_000L }) save(c)
        val old = parts!!.filter { now - it.at > 3 * 86400_000L || it.xid.isEmpty() }; if (old.isNotEmpty()) { old.forEach { delete(c, it.uri) }; parts!!.removeAll(old); saveParts(c) }
    }
    fun find(c: Context, xid: String?, from: String?) = synchronized(this) { load(c); got!!.firstOrNull { it.xid == xid && it.from == from } }
    fun begin(c: Context, inc: Incoming): Got = synchronized(this) { load(c)
        val g = got!!.firstOrNull { it.xid == inc.xid && it.from == inc.fromId } ?: Got(inc.xid!!, inc.fromId ?: "", inc.fromName, inc.trusted, inc.token).also { got!!.add(0, it); while (got!!.size > 300) got!!.removeAt(got!!.size - 1) }
        g.token = inc.token; g.at = System.currentTimeMillis(); g }
    fun add(g: Got?, f: InFile, s: Pair<Long, Long>?) { if (g == null || f.uri == null) return; synchronized(this) { g.files += F(f.uri.toString(), f.size, s?.second ?: 0, f.wire, f.m) } }
    fun had(c: Context, g: Got?, f: InFile, used: MutableSet<String>) = synchronized(this) { g?.files?.firstOrNull { it.uri !in used && it.wire == f.wire && it.size == f.size && it.srcM == f.m && (it.taken || stampOf(c, Uri.parse(it.uri)) != null) } }
    fun opened(c: Context, uris: List<String>) = synchronized(this) { load(c); val s = uris.toSet(); var ch = false; got!!.forEach { g -> g.files.forEach { if (it.uri in s && !it.opened) { it.opened = true; ch = true } } }; if (ch) save(c) }

    /** 저장한 그대로이고 열지 않은 파일만. take 가 false 면 세기만 → 거둠 · 엶 · 바뀜 · 없음 */
    fun recall(c: Context, g: Got, take: Boolean): IntArray = synchronized(this) {
        val n = IntArray(4)
        for (f in g.files) { if (f.taken) continue
            val s = stampOf(c, Uri.parse(f.uri))
            when { s == null -> n[3]++; f.opened -> n[1]++; s.first != f.size || s.second != f.m -> n[2]++
                !take -> n[0]++; delete(c, f.uri) -> { f.taken = true; n[0]++ }; else -> n[1]++ } }
        if (take) save(c); n }

    fun findPart(c: Context, from: String?, xid: String?, f: InFile, used: MutableSet<String>) = synchronized(this) { load(c); parts!!.firstOrNull { it.uri !in used && it.from == from && it.xid == xid && it.wire == f.wire && it.size == f.size && it.m == f.m } }
    fun keepPart(c: Context, p: Part) = synchronized(this) { load(c); parts!!.removeAll { it.uri == p.uri }; parts!!.add(p); saveParts(c) }
    fun forgetPart(c: Context, p: Part, del: Boolean) = synchronized(this) { load(c); parts!!.removeAll { it.uri == p.uri }; saveParts(c); if (del) delete(c, p.uri) }
    fun dropParts(c: Context, from: String, xid: String): Int = synchronized(this) { load(c); val l = parts!!.filter { it.from == from && it.xid == xid }; l.forEach { delete(c, it.uri) }; if (l.isNotEmpty()) { parts!!.removeAll(l); saveParts(c) }; l.size }
}

/** 받을 자리 규칙: 종류 · 보낸 기기 · 이름에 든 말이 맞으면 저장 위치 안의 정한 폴더 · 이름으로. 위에서부터 처음 맞는 것 하나 */
data class SaveRule(val kind: String = "image", val from: String = "", val fromName: String = "", val has: String = "", val dir: String = "", val name: String = "", val on: Boolean = true) {
    fun json(): JSONObject = JSONObject().put("kind", kind).put("from", from).put("fromName", fromName).put("has", has).put("dir", dir).put("name", name).put("on", on)
    fun matches(fromId: String?, file: String, folder: Boolean): Boolean = when {
        !on || (from.isNotEmpty() && from != fromId) -> false
        folder -> kind == "any" && has.isEmpty()   // 폴더 묶음은 흩어지지 않게
        kind != "any" && kindOf(file) != kind -> false
        else -> has.isEmpty() || file.contains(has, true)
    }
    companion object {
        val kinds = listOf("any", "image", "video", "audio", "doc", "zip", "app")
        private val ext = mapOf("image" to "jpg jpeg png gif webp heic heif bmp tif tiff svg avif dng raw cr2 nef arw", "video" to "mp4 mov mkv webm avi m4v wmv 3gp ts flv mpg mpeg", "audio" to "mp3 m4a aac flac wav ogg opus wma aif aiff mid",
            "doc" to "pdf txt md doc docx xls xlsx ppt pptx hwp hwpx odt ods odp rtf csv epub", "zip" to "zip 7z rar gz tar tgz xz zst bz2 iso", "app" to "exe msi msix apk apks appimage deb rpm dmg pkg").mapValues { it.value.split(' ').toSet() }
        fun kindOf(n: String) = n.substringAfterLast('.', "").lowercase().let { e -> if (e.isEmpty()) "" else ext.entries.firstOrNull { e in it.value }?.key ?: "" }
        fun kindName(k: String) = when (k) { "image" -> L("사진", "Pictures"); "video" -> L("영상", "Videos"); "audio" -> L("소리", "Audio"); "doc" -> L("문서", "Documents"); "zip" -> L("압축 파일", "Archives"); "app" -> L("설치 파일", "Installers"); else -> L("모든 파일", "Any file") }
        fun of(o: JSONObject) = SaveRule(o.optString("kind").takeIf { it in kinds } ?: "any", o.optString("from"), o.optString("fromName"), o.optString("has"), o.optString("dir"), o.optString("name"), o.optBoolean("on", true))
        /** 이름 틀 → (하위 폴더, 이름). 칸마다 안전한 이름으로, 확장자는 그대로 */
        fun fill(pattern: String, name: String, from: String, at: java.util.Date = java.util.Date()): Pair<String, String> {
            if (pattern.isBlank()) return "" to name
            var ext = name.substringAfterLast('.', "").let { if (it.isEmpty() || !name.contains('.')) "" else ".$it" }; var stem = name.removeSuffix(ext); if (stem.isEmpty()) { stem = name; ext = "" }
            fun d(f: String) = java.text.SimpleDateFormat(f, java.util.Locale.US).format(at)
            var p = pattern
            listOf(listOf("이름", "name") to stem, listOf("날짜", "date") to d("yyyy-MM-dd"), listOf("시간", "time") to d("HHmmss"), listOf("기기", "from") to safeName(from), listOf("년", "year") to d("yyyy"), listOf("월", "month") to d("MM"), listOf("일", "day") to d("dd"))
                .forEach { (ks, v) -> ks.forEach { k -> p = p.replace("{$k}", v.replace('{', '\u0001'), true) } }
            p = p.replace('\u0001', '{').replace('\\', '/'); if (p.trimEnd().endsWith('/')) p += stem
            if (ext.isNotEmpty() && !p.endsWith(ext, true)) p += ext
            return safeRelDir(p) to safeName(p)
        }
    }
}

/** 묶음 하나를 보낼 때 함께 가는 것 · 받는 쪽이 답한 것 */
class SendInfo(val xid: String = Store.rndUrl(12), val title: String? = null, val note: String? = null, val dirs: List<String> = emptyList(), /** 열 수 없어 빠진 폴더 */ val missing: List<String> = emptyList()) {
    /** 이미 있는 것은 뺐음: 같은 폴더 안에 더하게 · 맡기는 것이면 받을 기기 */ var into = false; var keepFor: Trusted? = null
    @Volatile var token: String? = null; @Volatile var can: Set<String> = emptySet(); var noteSent = false; var onAsked: (() -> Unit)? = null
}
class RecallResult(val taken: Int, val opened: Int, val changed: Int, val gone: Int, val off: Boolean, val late: Boolean)

/** 짝지은 기기에 닿는 길: 보이는 주소 · 알려 준 주소를 한꺼번에 두드려, 열쇠로 확인된 것 가운데 가장 가까운 길 (옛 버전은 확인할 줄 모름 → proven=false) */
object Route {
    class Way(val base: String, val can: Set<String>, val proven: Boolean)
    fun canOf(o: JSONObject) = o.optJSONArray("can")?.let { a -> (0 until a.length()).map { a.optString(it) }.toSet() } ?: emptySet()
    fun find(c: Context, id: String, first: List<String?> = emptyList(), timeoutMs: Long = 3000): Way? = runBlocking(Dispatchers.IO) {
        val t = Store.trusted.firstOrNull { it.id == id }
        val urls = (first.filterNotNull() + listOfNotNull(Node.peers.toList().firstOrNull { it.id == id }?.base, Known.get(c, id)?.base?.ifEmpty { null }) + Known.addrsOf(c, id).map { "http://$it" } + listOfNotNull(t?.addr?.let { baseOf(it) })).distinct().take(12)
        urls.map { u -> async { try {
            val nonce = Store.rndUrl(18); val o = Client.info(u, timeoutMs, "?who=${Uri.encode(Store.id)}&n=$nonce"); val can = canOf(o)
            if (o.optString("id") != id) null else { val ok = t != null && Proof.same(o.strOrNull("proof"), Proof.make(t.key, nonce, id)); if (!ok && "proof" in can) null else Way(u, can, ok) }
        } catch (e: Exception) { null } } }.awaitAll().filterNotNull().sortedWith(compareBy({ !it.proven }, { when (viaOf(Uri.parse(it.base).host ?: "")) { "" -> 0; "Tailscale" -> 1; "VPN" -> 2; else -> 3 } })).firstOrNull()
    }
}

/** 켜지면 보내기 (files/waiting.json): 파일은 복사하지 않고 있던 자리에 둠. 앱을 껐다 켜도 남음. 받기가 켜져 있는 동안 20초마다 봄 */
object Waits {
    class F(val uri: String, val name: String, val size: Long, val m: Long, val mime: String)
    class Item(val id: String, val peer: String, val peerName: String, val title: String?, val note: String?, var text: String?, val files: List<F>, val xid: String = Store.rndUrl(12), val hold: String = "", val holdText: String? = null, val started: Boolean = false, val at: Long = System.currentTimeMillis()) {
        fun with(files: List<F> = this.files, hold: String = this.hold, holdText: String? = this.holdText, started: Boolean = this.started, xid: String = this.xid, text: String? = this.text) = Item(id, peer, peerName, title, note, text, files, xid, hold, holdText, started, at)
        val label get() = title ?: when { files.size == 1 -> files[0].name.substringAfterLast('/'); files.size > 1 -> L("${files.size}개 파일", "${files.size} files"); else -> shortText(text ?: "") }
        val total get() = files.sumOf { it.size }
    }
    val items = mutableStateListOf<Item>(); val sending = mutableStateListOf<String>()
    private var loaded = false; private val next = ConcurrentHashMap<String, Long>(); private val gate = kotlinx.coroutines.sync.Mutex()
    private fun file(c: Context) = File(c.filesDir, "waiting.json")
    fun load(c: Context) { if (loaded) return; loaded = true
        val a = try { JSONArray(file(c).readText()) } catch (_: Exception) { return }
        items.addAll((0 until a.length()).map { a.getJSONObject(it) }.map { o -> Item(o.getString("id"), o.getString("peer"), o.optString("peerName"), o.strOrNull("title"), o.strOrNull("note"), o.strOrNull("text"),
            o.getJSONArray("files").let { f -> (0 until f.length()).map { f.getJSONObject(it) }.map { F(it.getString("u"), it.getString("n"), it.getLong("s"), it.optLong("m"), it.optString("mime")) } }, o.getString("xid"), o.optString("hold"), o.strOrNull("holdText"), o.optBoolean("started"), o.optLong("at")) }) }
    private fun save(c: Context) { val s = JSONArray(items.map { w -> JSONObject().put("id", w.id).put("xid", w.xid).put("peer", w.peer).put("peerName", w.peerName).put("title", w.title).put("note", w.note).put("text", w.text).put("hold", w.hold).put("holdText", w.holdText).put("started", w.started).put("at", w.at)
        .put("files", JSONArray(w.files.map { JSONObject().put("u", it.uri).put("n", it.name).put("s", it.size).put("m", it.m).put("mime", it.mime) })) }).toString()
        try { val t = File(c.filesDir, "waiting.json.tmp"); t.writeText(s); t.renameTo(file(c)) } catch (_: Exception) {} }
    private suspend fun set(c: Context, w: Item) = withContext(Dispatchers.Main) { val i = items.indexOfFirst { it.id == w.id }; if (i >= 0) { items[i] = w; save(c) } }

    /** 앱을 다시 켠 뒤에도 읽을 수 있는 파일인지 (다른 앱이 공유로 넘겨준 것은 그때뿐) */
    fun lasting(c: Context, u: Uri): Boolean { val s = u.toString(); return c.contentResolver.persistedUriPermissions.any { it.isReadPermission && (it.uri == u || (DocumentsContract.isTreeUri(it.uri) && s.startsWith(it.uri.toString() + "/document/"))) } }
    /** 기다릴 수 없는 파일이면 까닭 */
    fun blocked(c: Context, its: List<SharedItem>): String? = if (its.all { lasting(c, it.uri) }) null else L("다른 앱이 넘겨준 파일은 나중에 다시 열 수 없어 기다릴 수 없습니다. '파일 고르기' 나 '폴더' 로 골라 주세요.", "Files handed over by another app can't be reopened later, so they can't wait. Pick them with 'Choose files' or 'Folder'.")
    /** 넣지 못하면 까닭을 돌려줌 */
    fun add(c: Context, peer: String, peerName: String, its: List<SharedItem>, text: String?, title: String?, note: String?, xid: String? = null): String? {
        blocked(c, its)?.let { return it }
        load(c); items += Item(Store.rndUrl(8), peer, peerName, title, note, text?.ifBlank { null }, its.map { F(it.uri.toString(), it.name, it.size, stampOf(c, it.uri)?.second ?: 0, it.mime) }, xid ?: Store.rndUrl(12), started = xid != null)
        save(c); Node.kick(); return null
    }
    fun remove(c: Context, w: Item) { items.removeAll { it.id == w.id }; save(c)
        if (w.started) Thread { Route.find(c, w.peer)?.let { Client.drop(it.base, w.peer, w.xid) } }.start() }
    /** 바뀐 것은 새 내용으로, 없어진 것은 빼고 다시 기다림 */
    fun takeAsIs(c: Context, w: Item) { val f = w.files.mapNotNull { x -> stampOf(c, Uri.parse(x.uri))?.let { F(x.uri, x.name, it.first, it.second, x.mime) } }
        if (f.isEmpty() && w.text == null) return remove(c, w)
        val same = f.size == w.files.size && f.zip(w.files).all { (a, b) -> a.size == b.size && a.m == b.m }
        val i = items.indexOfFirst { it.id == w.id }; if (i >= 0) items[i] = w.with(files = f, hold = "", holdText = null, xid = if (same) w.xid else Store.rndUrl(12), started = same && w.started); save(c); next.remove(w.id); Node.kick() }

    fun text(w: Item) = when (w.hold) {
        "changed" -> L("올려 둔 뒤 원본이 바뀌었습니다: ", "The original changed since you queued it: ") + w.holdText
        "gone" -> L("원본을 열 수 없습니다 (지웠거나 옮김): ", "The original can't be opened (deleted or moved): ") + w.holdText
        "old" -> L("상대 기기의 PassOver 가 1.11.0 보다 옛 버전이라 혼자 보내지 않습니다", "The other device has a version before 1.11.0, so it is not sent on its own")
        "no" -> w.holdText ?: ""
        else -> if (w.started) L("끊긴 데부터 이어 보내려고 기다리는 중", "Waiting to continue where it stopped") else L("켜지기를 기다리는 중 · 파일은 있던 자리에 그대로 두세요", "Waiting for it to come on · leave the files where they are")
    }

    suspend fun tick(c: Context) {
        if (items.isEmpty() || !gate.tryLock()) return
        try {
            for (w in withContext(Dispatchers.Main) { items.toList() }) {
                if (w.hold == "changed" || w.hold == "gone" || w.hold == "no" || System.currentTimeMillis() < (next[w.id] ?: 0L)) continue
                if (Store.trusted.none { it.id == w.peer }) { set(c, w.with(hold = "no", holdText = L("짝이 끊긴 기기입니다. 다시 짝지은 뒤 '다시 해 보기' 를 누르세요", "This device is no longer paired. Pair again, then press 'Try again'"))); continue }
                val st = w.files.map { it to stampOf(c, Uri.parse(it.uri)) }
                val gone = st.filter { it.second == null }.map { it.first.name.substringAfterLast('/') }; val ch = st.filter { (f, s) -> s != null && (s.first != f.size || s.second != f.m) }.map { it.first.name.substringAfterLast('/') }
                if (gone.isNotEmpty() || ch.isNotEmpty()) { val l = gone.ifEmpty { ch }; val x = w.with(hold = if (gone.isNotEmpty()) "gone" else "changed", holdText = l.take(3).joinToString(", ") + if (l.size > 3) " …" else ""); set(c, x); Notes.waitStopped(c, x); continue }
                val way = Route.find(c, w.peer, timeoutMs = 2500)
                if (way == null) { next[w.id] = System.currentTimeMillis() + 15_000; continue }
                if (!way.proven) { if (w.hold != "old") set(c, w.with(hold = "old")); next[w.id] = System.currentTimeMillis() + 30_000; continue }
                send(c, w, way.base)
            }
        } finally { gate.unlock() }
    }
    suspend fun send(c: Context, w0: Item, base: String) {
        var w = w0; withContext(Dispatchers.Main) { sending += w.id }
        try {
            val info = SendInfo(w.xid, w.title, w.note); val resume = w.started
            info.onAsked = { if (!w.started) { w = w.with(started = true); runBlocking { set(c, w) } } }
            val j = Sends.runOne(c, Target(w.peer, w.peerName, base), w.files.map { SharedItem(Uri.parse(it.uri), it.name, it.size, it.mime) }, w.text, info, resume) { w = w.with(text = null); runBlocking { set(c, w) } }
            when { j.state == SState.Done || j.state == SState.Cancelled -> withContext(Dispatchers.Main) { items.removeAll { it.id == w.id }; save(c) }
                j.netLost -> next[w.id] = System.currentTimeMillis() + 30_000
                else -> set(c, w.with(hold = "no", holdText = j.msg)) }
        } finally { withContext(NonCancellable + Dispatchers.Main) { sending -= w0.id } }
    }
}

/** 맡긴 것의 소식을 한 줄로 (PC core/Keeper.cs 와 같음) */
fun keptNews(state: String, to: String, keeper: String) = when (state) { "sent" -> L("$keeper 이(가) $to 에 전해 줌", "Handed over to $to by $keeper"); "old" -> L("$to 이(가) 7일 동안 켜지지 않아 $keeper 이(가) 지움", "$to did not come on for 7 days, so $keeper deleted it"); else -> L("$keeper 에서 버림 · $to 에 가지 않음", "Thrown away on $keeper · did not reach $to") }
/** 새 알림들 */
object Notes {
    private fun show(c: Context, code: Int, title: String, text: String) { if (MainActivity.visible) return
        try { c.getSystemService(android.app.NotificationManager::class.java).notify(code, android.app.Notification.Builder(c, "got").setSmallIcon(R.drawable.ic_stat).setContentTitle(title).setContentText(text).setStyle(android.app.Notification.BigTextStyle().bigText(text)).setAutoCancel(true)
            .setContentIntent(android.app.PendingIntent.getActivity(c, 9, android.content.Intent(c, MainActivity::class.java), android.app.PendingIntent.FLAG_IMMUTABLE)).build()) } catch (_: Exception) {} }
    fun waitStopped(c: Context, w: Waits.Item) = show(c, w.id.hashCode(), L("기다리던 묶음을 멈췄습니다 · ${w.label}", "Waiting bundle paused · ${w.label}"), Waits.text(w))
    fun news(c: Context, x: String, ok: Boolean, t: String) = show(c, x.hashCode(), if (ok) L("맡긴 것을 전해 주었습니다", "What you left was handed over") else L("맡긴 것이 전해지지 않았습니다", "What you left did not get there"), t)
    fun recalled(c: Context, g: Ledger.Got, n: Int) = show(c, g.xid.hashCode(), L("${g.name} 이(가) 보낸 것을 거두어 갔습니다", "${g.name} took files back"), L("아직 열지 않은 파일 ${n}개가 빠졌습니다", "$n unopened file(s) were removed"))
}
val recalledTick = mutableStateOf(0)
