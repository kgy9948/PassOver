package com.namulabs.sharenow

import android.app.*
import android.content.ClipData
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Paint
import android.net.Uri
import android.os.Build
import android.os.IBinder
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.core.content.pm.ShortcutInfoCompat
import androidx.core.content.pm.ShortcutManagerCompat
import androidx.core.graphics.drawable.IconCompat
import kotlinx.coroutines.*
import org.json.JSONArray
import org.json.JSONObject
import java.io.File

fun shortText(t: String) = (if (t.length > 40) t.take(40) + "…" else t).replace("\r", "").replace('\n', ' ')

// ───────────── 주고받은 기록 (files/history.json, 최근 200개) ─────────────
class Hist(val at: Long = System.currentTimeMillis(), val out: Boolean, val peer: String, val peerId: String? = null, val base: String? = null, val title: String,
           val ok: Boolean, val state: String, val bytes: Long = 0, val uris: List<String> = emptyList(), val names: List<String> = emptyList(), val text: String? = null,
           /** 1.11.0~: 묶음 이름 · 메모 · 번호 · 표, 거둘 수 있음 · 이어 보낼 수 있음 */ val bundle: String? = null, val note: String? = null, val xid: String? = null, val token: String? = null, val canTake: Boolean = false, val canGoOn: Boolean = false, /** 맡긴 것: 들고 있는 기기 번호 (1.12.0~) */ val keeper: String? = null) {
    /** 찾는 말이 모두 제목 · 기기 · 메모 · 파일 이름 · 글 어디에든 들어 있는지 */
    fun has(q: String) = q.split(' ').filter { it.isNotBlank() }.all { w -> (listOf(title, peer, note, text, state) + names).any { it?.contains(w, true) == true } }
    fun with(state: String = this.state, uris: List<String> = this.uris, canTake: Boolean = this.canTake, canGoOn: Boolean = this.canGoOn, ok: Boolean = this.ok, keeper: String? = this.keeper) = Hist(at, out, peer, peerId, base, title, ok, state, bytes, uris, names, text, bundle, note, xid, token, canTake, canGoOn, keeper)
    fun json() = JSONObject().put("at", at).put("out", out).put("peer", peer).put("peerId", peerId ?: "").put("base", base ?: "").put("title", title).put("ok", ok).put("state", state)
        .put("bytes", bytes).put("uris", JSONArray(uris)).put("names", JSONArray(names)).apply { if (text != null) put("text", text); bundle?.let { put("bundle", it) }; note?.let { put("note", it) }; xid?.let { put("xid", it) }; token?.let { put("t", it) }; if (canTake) put("canTake", true); if (canGoOn) put("canGoOn", true); keeper?.let { put("keeper", it) } }
    companion object {
        fun of(o: JSONObject) = Hist(o.optLong("at"), o.optBoolean("out"), o.optString("peer"), o.optString("peerId").ifEmpty { null }, o.optString("base").ifEmpty { null }, o.optString("title"),
            o.optBoolean("ok"), o.optString("state"), o.optLong("bytes"), o.optJSONArray("uris").strings(), o.optJSONArray("names").strings(), if (o.has("text")) o.optString("text") else null,
            o.strOrNull("bundle"), o.strOrNull("note"), o.strOrNull("xid"), o.strOrNull("t"), o.optBoolean("canTake"), o.optBoolean("canGoOn"), o.strOrNull("keeper"))
        private fun JSONArray?.strings() = if (this == null) emptyList() else (0 until length()).map { getString(it) }
    }
}

object History {
    val items = mutableStateListOf<Hist>()
    private var loaded = false
    private fun file(c: Context) = File(c.filesDir, "history.json")
    fun load(c: Context) {
        val got = synchronized(this) {
            if (loaded) return
            loaded = true
            try { JSONArray(file(c).readText()).let { a -> (0 until a.length()).map { Hist.of(a.getJSONObject(it)) } }.let { l ->
                // 1.11.2 까지는 함께 쓰는 클립보드의 글을 내용째 남겼음 (그때만 쓰던 상태 글이라 확실히 가려짐): 내용만 지움
                val old = l.map { h -> if (!h.out && (h.state == "클립보드" || h.state == "Clipboard") && h.title.startsWith("✉ ")) Hist(at = h.at, out = false, peer = h.peer, peerId = h.peerId, title = h.text?.let { L("클립보드 글 ${it.length}자", "Clipboard text, ${it.length} characters") } ?: L("클립보드 글", "Clipboard text"), ok = true, state = L("클립보드에 넣음", "Copied to the clipboard")) else h }
                if (old.indices.any { old[it] !== l[it] }) Ledger.write(file(c), JSONArray(old.map { it.json() }).toString()); old
            } } catch (_: Exception) { emptyList() }
        }
        android.os.Handler(android.os.Looper.getMainLooper()).post { items.addAll(got) }
    }
    fun add(c: Context, h: Hist) {
        load(c)
        android.os.Handler(android.os.Looper.getMainLooper()).post {
            items.add(0, h); while (items.size > 200) items.removeAt(items.size - 1)
            val snap = JSONArray(items.map { it.json() }).toString()
            Thread { try { synchronized(this) { Ledger.write(file(c), snap) } } catch (_: Exception) {} }.start()
            if (h.out && h.peerId != null) Known.used(c, h.peerId)
        }
    }
    /** 묶음 번호가 같은 기록을 고침 */
    fun update(c: Context, xid: String, sent: Boolean, f: (Hist) -> Hist) { load(c); android.os.Handler(android.os.Looper.getMainLooper()).post { var ch = false
        for (i in items.indices) if (items[i].xid == xid && items[i].out == sent) { items[i] = f(items[i]); ch = true }
        if (ch) { val snap = JSONArray(items.map { it.json() }).toString(); Thread { try { synchronized(this) { Ledger.write(file(c), snap) } } catch (_: Exception) {} }.start() } } }
    fun clear(c: Context) { items.clear(); try { file(c).delete() } catch (_: Exception) {} }
}

// ───────────── 아는 기기 (공유 메뉴에 바로 뜨는 기기 · 화면이 꺼져도 보낼 주소) ─────────────
object Known {
    class Dev(val id: String, val name: String, val os: String, val base: String, var used: Long, var addrs: List<String> = emptyList())
    private val devs = LinkedHashMap<String, Dev>()
    private var loaded = false; private var published = ""
    private fun prefs(c: Context) = c.getSharedPreferences("sharenow", 0)
    private fun load(c: Context) {
        if (loaded) return; loaded = true
        try { JSONArray(prefs(c).getString("known", "[]")).let { a -> for (i in 0 until a.length()) a.getJSONObject(i).let { devs[it.getString("id")] = Dev(it.getString("id"), it.optString("name"), it.optString("os"), it.optString("base"), it.optLong("used"),
            it.optJSONArray("addrs")?.let { x -> (0 until x.length()).map { k -> x.getString(k) } } ?: emptyList()) } } } catch (_: Exception) {}
    }
    private fun save(c: Context) = prefs(c).edit().putString("known", JSONArray(devs.values.map { JSONObject().put("id", it.id).put("name", it.name).put("os", it.os).put("base", it.base).put("used", it.used).put("addrs", JSONArray(it.addrs)) }).toString()).apply()
    fun get(c: Context, id: String): Dev? = synchronized(this) { load(c); devs[id] }
    /** 같은 Wi-Fi 에서 찾음: 주소 · 이름을 새로 */
    fun see(c: Context, id: String, name: String, os: String, base: String) { synchronized(this) {
        load(c); val old = devs[id]
        if (old != null && old.name == name && old.base == base) return
        devs[id] = Dev(id, name, os, base, old?.used ?: 0L, old?.addrs ?: emptyList()); save(c); publish(c)
    } }
    /** 짝지은 기기가 알려 준 주소들 (같은 Wi-Fi 가 아니어도 이 주소로 찾음) */
    fun addrs(c: Context, id: String, a: JSONArray?) { if (a == null || Store.trusted.none { it.id == id }) return
        val list = (0 until a.length()).map { a.getString(it) }.filter { it.isNotBlank() }.take(8); if (list.isEmpty()) return
        synchronized(this) { load(c); val d = devs[id] ?: return; if (d.addrs == list) return; d.addrs = list; save(c) } }
    fun addrsOf(c: Context, id: String): List<String> = synchronized(this) { load(c); devs[id]?.addrs ?: emptyList() }
    /** 보낸 적 있음: 공유 메뉴 앞쪽으로 */
    fun used(c: Context, id: String) { synchronized(this) { load(c); devs[id]?.let { it.used = System.currentTimeMillis(); save(c); publish(c) } } }

    /** 공유 메뉴의 '바로 보내기' 대상: 짝지은 기기 · 최근에 보낸 기기 순으로 4개 */
    fun publish(c: Context) {
        val trusted = Store.trusted.map { it.id }.toSet()
        val top = devs.values.filter { it.used > 0 || it.id in trusted }.sortedWith(compareByDescending<Dev> { it.used }.thenByDescending { it.id in trusted }).take(4)
        val sig = top.joinToString("|") { it.id + ":" + it.name }
        if (sig == published) return
        published = sig
        try {
            val list = top.mapIndexed { i, d ->
                ShortcutInfoCompat.Builder(c, "dev:" + d.id).setShortLabel(d.name).setLongLabel(L("${d.name} 에게 보내기", "Send to ${d.name}"))
                    .setIcon(IconCompat.createWithAdaptiveBitmap(avatar(d.name, d.os))).setLongLived(true).setRank(i)
                    .setCategories(setOf(SHARE_CATEGORY))
                    .setIntent(Intent(c, MainActivity::class.java).setAction(Intent.ACTION_VIEW)).build()
            }
            ShortcutManagerCompat.removeAllDynamicShortcuts(c)
            if (list.isNotEmpty()) ShortcutManagerCompat.addDynamicShortcuts(c, list)
        } catch (_: Exception) { published = "" }
    }

    /** 공유 메뉴용 동그란 그림: 파란 바탕에 기기 이름 첫 글자 (적응형 아이콘 안전 영역 안) */
    private fun avatar(name: String, os: String): Bitmap {
        val s = 216; val b = Bitmap.createBitmap(s, s, Bitmap.Config.ARGB_8888); val cv = Canvas(b)
        cv.drawColor(if (os == "android" || os == "ios") 0xFF2EA043.toInt() else 0xFF3647C9.toInt())
        val p = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = 0xFFFFFFFF.toInt(); textSize = 84f; textAlign = Paint.Align.CENTER; isFakeBoldText = true }
        val ch = name.trim().take(1).uppercase().ifEmpty { "?" }
        cv.drawText(ch, s / 2f, s / 2f - (p.descent() + p.ascent()) / 2, p)
        return b
    }
    const val SHARE_CATEGORY = "com.namulabs.sharenow.category.DEVICE"
}

// ───────────── 보내기 작업: 기기마다 하나, 동시에, 앱을 나가도 계속 (SendService) ─────────────
enum class SState { Asking, Sending, Done, Failed, Cancelled }
class Target(val id: String?, val name: String, val base: String)

class SendJob(val target: Target, items: List<SharedItem>, val text: String?, val info: SendInfo = SendInfo(), val again: Boolean = false) {
    /** 연결이 끊겨 실패함 */
    @Volatile var netLost = false; var sent0 = 0L
    val key = next++
    /** 보낼 것 (이미 있는 것을 빼면 줄어듦) */
    var items = items; private set
    var total by mutableLongStateOf(items.sumOf { it.size }); private set
    var left = 0; private set
    fun keep(l: List<SharedItem>) { left = items.size - l.size; items = l; total = l.sumOf { it.size }; if (left > 0) info.into = true }
    val sender = Sender()
    var state by mutableStateOf(SState.Asking)
    var msg by mutableStateOf(L("받는 쪽이 수락하기를 기다리는 중", "Waiting for them to accept"))
    var sent by mutableLongStateOf(0L)
    var t0 = 0L
    val title = info.title ?: when { items.size == 1 -> items[0].name; items.isNotEmpty() -> L("${items.size}개 파일", "${items.size} files"); else -> "✉ " + shortText(text ?: "") }
    val active get() = state == SState.Asking || state == SState.Sending
    val speed get() = if (t0 > 0) { val s = (System.currentTimeMillis() - t0) / 1000.0; if (s > 0.5) (sent - sent0) / s else 0.0 } else 0.0
    fun cancel() { if (active) { msg = L("취소하는 중", "Cancelling"); Thread { sender.cancel() }.start() } }
    companion object { private var next = 1 }
}

object Sends {
    val jobs = mutableStateListOf<SendJob>()
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    val active get() = jobs.any { it.active }

    /** targets 마다 따로 보냄. 받는 쪽 수락 · 전송은 SendService 가 앱 밖에서도 붙잡고 있음 */
    fun start(c: Context, targets: List<Target>, items: List<SharedItem>, text: String?, title: String? = null, note: String? = null, dirs: List<String> = emptyList(), missing: List<String> = emptyList(), keepFor: Trusted? = null) {
        val ac = c.applicationContext
        val list = targets.map { SendJob(it, items, text?.takeIf { t -> t.isNotBlank() }, SendInfo(title = title, note = note, dirs = dirs, missing = missing).also { i -> i.keepFor = keepFor }) }
        jobs.removeAll { !it.active && jobs.size > 6 }
        list.forEach { jobs.add(0, it) }
        SendService.start(c, items.map { it.uri })
        list.forEach { j -> scope.launch { run(ac, j) } }
    }

    /** 기다리던 묶음 하나를 보내고 끝날 때까지 기다림 */
    suspend fun runOne(c: Context, t: Target, items: List<SharedItem>, text: String?, info: SendInfo, again: Boolean, textDone: () -> Unit): SendJob {
        val j = SendJob(t, items, text, info, again); withContext(Dispatchers.Main) { jobs.removeAll { !it.active && jobs.size > 6 }; jobs.add(0, j); SendService.start(c, emptyList()) }
        run(c, j, textDone); return j
    }

    private suspend fun run(c: Context, j: SendJob, textDone: (() -> Unit)? = null) {
        try {
            j.text?.let { Client.sendText(j.target.base, j.target.id, it, s = j.sender); textDone?.invoke() }
            if (Store.skipSame.value && !j.again && j.info.keepFor == null && j.items.isNotEmpty() && Store.trusted.any { it.id == j.target.id }) { j.msg = L("상대에게 이미 있는 것을 살펴보는 중", "Looking for what is already there")
                try { Client.missing(c, j.target.base, j.target.id, j.items, j.sender) } catch (e: java.io.IOException) { if (j.sender.cancelled) throw e; null }?.let { j.keep(it) } }
            if (j.items.isNotEmpty()) Client.sendFiles(c, j.target.base, j.target.id, j.items, j.sender, { s -> j.msg = s }, j.info, j.again) { d, _ ->
                if (j.t0 == 0L) { j.t0 = System.currentTimeMillis(); j.sent0 = d }
                j.state = SState.Sending; j.sent = d; j.msg = L("보내는 중", "Sending")
            }
            j.sent = j.total; j.state = SState.Done; j.msg = if (j.info.keepFor != null) L("${j.info.keepFor!!.name} 에 줄 것을 맡김 · 켜지면 전해 줌", "Left for ${j.info.keepFor!!.name} · handed over when it comes on") else if (j.left > 0) (if (j.items.isEmpty()) L("${j.left}개가 이미 똑같이 있어 보낼 것이 없음", "Nothing to send, all ${j.left} are already there") else L("보냈습니다 · 이미 있는 ${j.left}개는 뺌", "Sent · ${j.left} already there, left out")) else if (j.info.missing.isEmpty()) L("보냈습니다", "Sent") else L("보냈습니다 · 열 수 없는 폴더 ${j.info.missing.size}개는 빠짐", "Sent · ${j.info.missing.size} folder(s) that can't be opened are missing")
        } catch (e: Exception) {
            if (j.sender.cancelled) { j.state = SState.Cancelled; j.msg = L("취소했습니다", "Cancelled") }
            else { j.netLost = e is java.io.IOException && e !is Client.PeerError && e !is java.io.FileNotFoundException; j.state = SState.Failed; j.msg = L("보내지 못했습니다: ", "Could not send: ") + (e.message ?: e.javaClass.simpleName) }
        }
        History.add(c, Hist(out = true, peer = j.target.name, peerId = j.target.id, base = j.target.base, title = j.title, ok = j.state == SState.Done, state = j.msg, bytes = j.total,
            uris = j.items.map { it.uri.toString() }, names = j.items.map { it.name }, text = j.text?.takeIf { it.length <= 200_000 },
            bundle = j.info.title, note = j.info.note, xid = j.info.xid, token = j.info.token, keeper = if (j.state == SState.Done && j.info.keepFor != null) j.target.id else null, canTake = j.info.keepFor == null && j.info.token != null && "recall" in j.info.can,
            canGoOn = j.netLost && j.info.keepFor == null && !j.again && "part" in j.info.can && Store.trusted.any { it.id == j.target.id } && j.items.all { Waits.lasting(c, it.uri) }))
        withContext(Dispatchers.Main) { SendService.tick(c) }
    }

    fun cancelAll() = jobs.filter { it.active }.forEach { it.cancel() }

    /** 기기 아이디 → 보낼 주소: 지금 보이는 기기 › 예전에 본 주소 › 짝지을 때 주소 */
    fun targetFor(c: Context, id: String): Target? {
        Node.peers.firstOrNull { it.id == id }?.let { return Target(it.id, it.name, it.base) }
        Known.get(c, id)?.let { if (it.base.isNotEmpty()) return Target(it.id, it.name, it.base) }
        Store.trusted.firstOrNull { it.id == id && !it.addr.isNullOrEmpty() }?.let { return Target(it.id, it.name, baseOf(it.addr!!)) }
        return null
    }
}

/** 보내는 동안만 켜지는 서비스: 알림에 진행률 · 모두 취소, 끝나면 결과 알림. 앱을 나가거나 화면이 꺼져도 계속 보냄 */
class SendService : Service() {
    override fun onBind(i: Intent?): IBinder? = null
    private var ticker: Job? = null
    override fun onStartCommand(i: Intent?, f: Int, id: Int): Int {
        if (i?.action == "cancel") { Sends.cancelAll(); return START_NOT_STICKY }
        Store.init(this); NodeService.channels(this)
        val n = build(this)
        if (Build.VERSION.SDK_INT >= 34) startForeground(NOTE, n, ServiceInfo.FOREGROUND_SERVICE_TYPE_DATA_SYNC) else startForeground(NOTE, n)
        if (ticker == null) ticker = CoroutineScope(Dispatchers.Main).launch { while (true) { delay(700); tick(this@SendService) } }
        return START_NOT_STICKY
    }
    /** Android 15+: 이 종류의 서비스는 하루 6시간까지. 제때 내려놓지 않으면 앱이 강제로 꺼짐 (보내기는 받기 서비스가 붙잡고 있는 동안 계속됨) */
    override fun onTimeout(startId: Int, fgsType: Int) { running = false; stopSelf() }
    override fun onDestroy() { ticker?.cancel(); ticker = null; super.onDestroy() }

    companion object {
        const val NOTE = 2
        private var running = false
        /** uris: 공유 메뉴에서 받은 읽기 권한을 서비스로 넘겨, 앱 화면을 닫아도 계속 읽을 수 있게 */
        fun start(c: Context, uris: List<Uri>) {
            val i = Intent(c, SendService::class.java)
            if (uris.isNotEmpty()) {
                val clip = ClipData.newRawUri("PassOver", uris[0]); uris.drop(1).forEach { clip.addItem(ClipData.Item(it)) }
                i.clipData = clip; i.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
            }
            running = true
            try { c.startForegroundService(i) } catch (_: Exception) { }
        }
        fun tick(c: Context) {
            val nm = c.getSystemService(NotificationManager::class.java)
            if (Sends.active) { if (running) nm.notify(NOTE, build(c)); return }
            if (!running) return
            running = false
            c.stopService(Intent(c, SendService::class.java))
            nm.cancel(NOTE)
            // 끝난 결과 (앱이 화면에 있으면 화면에 보이므로 알림 안 함)
            val done = Sends.jobs.filter { !it.active }
            if (done.isEmpty() || MainActivity.visible) return
            val ok = done.filter { it.state == SState.Done }; val bad = done.filter { it.state == SState.Failed }
            if (ok.isEmpty() && bad.isEmpty()) return
            val title = if (bad.isEmpty()) L("보냈습니다 → ", "Sent → ") + ok.joinToString(", ") { it.target.name } else L("보내지 못한 곳이 있습니다", "Some sends failed")
            val text = if (bad.isEmpty()) ok.first().title else bad.joinToString("\n") { it.target.name + " · " + it.msg }
            nm.notify(NOTE + 1, Notification.Builder(c, "got").setSmallIcon(R.drawable.ic_stat).setContentTitle(title).setContentText(text)
                .setStyle(Notification.BigTextStyle().bigText(text)).setAutoCancel(true)
                .setContentIntent(PendingIntent.getActivity(c, 6, Intent(c, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE)).build())
        }
        private fun build(c: Context): Notification {
            val act = Sends.jobs.filter { it.active }
            val sent = act.sumOf { it.sent }; val total = act.sumOf { it.total }.coerceAtLeast(1)
            val spd = act.sumOf { it.speed }
            val names = act.joinToString(", ") { it.target.name }.ifEmpty { "…" }
            val sub = if (act.all { it.state == SState.Asking }) L("받는 쪽이 수락하기를 기다리는 중", "Waiting for them to accept")
                else "${(sent * 100 / total)}% · ${niceSize(sent)} / ${niceSize(total)}" + (if (spd > 0) " · ${niceSize(spd.toLong())}/s" else "")
            val cancel = PendingIntent.getService(c, 7, Intent(c, SendService::class.java).setAction("cancel"), PendingIntent.FLAG_IMMUTABLE)
            return Notification.Builder(c, "send").setSmallIcon(R.drawable.ic_stat).setOngoing(true).setOnlyAlertOnce(true)
                .setContentTitle(L("보내는 중 → $names", "Sending → $names")).setContentText(sub)
                .setProgress(1000, (sent * 1000 / total).toInt(), act.all { it.state == SState.Asking })
                .setContentIntent(PendingIntent.getActivity(c, 8, Intent(c, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE))
                .addAction(Notification.Action.Builder(null, L("모두 취소", "Cancel all"), cancel).build()).build()
        }
    }
}
