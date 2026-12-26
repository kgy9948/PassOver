package com.namulabs.sharenow

import android.app.*
import android.content.BroadcastReceiver
import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.os.Build
import android.os.IBinder

/** 받기 서비스: 켜 둔 동안 같은 Wi-Fi 의 기기 · 브라우저가 이 폰으로 보낼 수 있음 */
class NodeService : Service() {
    override fun onBind(i: Intent?): IBinder? = null
    override fun onCreate() {
        super.onCreate()
        Store.init(this); channels(this)
        val open = PendingIntent.getActivity(this, 0, Intent(this, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE)
        val stop = PendingIntent.getService(this, 1, Intent(this, NodeService::class.java).setAction("stop"), PendingIntent.FLAG_IMMUTABLE)
        val n = Notification.Builder(this, "run").setSmallIcon(R.drawable.ic_stat).setContentTitle(L("받기 켜짐", "Receiving is on"))
            .setContentText(L("같은 Wi-Fi 의 기기가 이 폰으로 보낼 수 있습니다", "Devices on this Wi-Fi can send to this phone")).setContentIntent(open).setOngoing(true)
            .addAction(Notification.Action.Builder(null, L("끄기", "Turn off"), stop).build()).build()
        if (Build.VERSION.SDK_INT >= 34) startForeground(1, n, ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE) else startForeground(1, n)
        Node.start(this); hook(this)
    }
    override fun onStartCommand(i: Intent?, f: Int, id: Int): Int { if (i?.action == "stop") { stopSelf(); running = false }; return START_STICKY }
    override fun onDestroy() { Node.stop(); running = false; ReceiveTile.refresh(this); super.onDestroy() }

    companion object {
        var running = false
        fun start(c: Context) { running = true; c.startForegroundService(Intent(c, NodeService::class.java)); ReceiveTile.refresh(c) }
        fun stop(c: Context) { running = false; c.stopService(Intent(c, NodeService::class.java)); ReceiveTile.refresh(c) }
        fun channels(c: Context) {
            val nm = c.getSystemService(NotificationManager::class.java)
            nm.createNotificationChannel(NotificationChannel("run", L("받기 대기", "Receiving"), NotificationManager.IMPORTANCE_MIN))
            nm.createNotificationChannel(NotificationChannel("ask", L("받을지 묻기", "Incoming requests"), NotificationManager.IMPORTANCE_HIGH))
            nm.createNotificationChannel(NotificationChannel("got", L("받은 것", "Received"), NotificationManager.IMPORTANCE_DEFAULT))
            nm.createNotificationChannel(NotificationChannel("send", L("보내는 중", "Sending"), NotificationManager.IMPORTANCE_LOW))
        }
        /** 앱이 화면에 없을 때: 알림으로 묻고 · 알림으로 알림 */
        fun hook(c: Context) {
            val ac = c.applicationContext; val nm = ac.getSystemService(NotificationManager::class.java)
            Node.onAsk = { inc ->
                if (!MainActivity.visible) {
                    val code = inc.token.hashCode()
                    fun act(yes: Boolean) = PendingIntent.getBroadcast(ac, code * 2 + (if (yes) 1 else 0), Intent(ac, AskReceiver::class.java).putExtra("t", inc.token).putExtra("yes", yes).putExtra("n", code), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
                    nm.notify(code, Notification.Builder(ac, "ask").setSmallIcon(R.drawable.ic_stat)
                        .setContentTitle(L("${inc.fromName} 이(가) 보내려고 합니다", "${inc.fromName} wants to send"))
                        .setContentText(L("${inc.files.size}개 · ${niceSize(inc.total)}", "${inc.files.size} files · ${niceSize(inc.total)}") + " · " + (inc.bundle ?: inc.files.first().name) + (inc.note?.let { "\n" + it } ?: ""))
                        .setTimeoutAfter(88_000).setAutoCancel(true)
                        .setContentIntent(PendingIntent.getActivity(ac, code, Intent(ac, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE))
                        .addAction(Notification.Action.Builder(null, L("받기", "Accept"), act(true)).apply { if (Build.VERSION.SDK_INT >= 31) setAuthenticationRequired(true) /* 잠긴 폰을 든 다른 사람이 받지 않게 */ }.build())
                        .addAction(Notification.Action.Builder(null, L("거절", "Decline"), act(false)).build()).build())
                }
            }
            Node.onAsked = { inc -> nm.cancel(inc.token.hashCode()) }
            Node.onReceived = { inc ->
                if (!MainActivity.visible) nm.notify(inc.token.hashCode() + 7, Notification.Builder(ac, "got").setSmallIcon(R.drawable.ic_stat)
                    .setContentTitle(L("${inc.fromName} 에게서 받았습니다", "Received from ${inc.fromName}"))
                    .setContentText((inc.bundle?.let { "$it · " } ?: "") + L("${inc.files.size}개 · ", "${inc.files.size} files · ") + (if (SaveTo.lost) L("⚠ 고른 폴더를 못 써서 다운로드/PassOver", "⚠ chosen folder unavailable, saved to Download/PassOver") else SaveTo.label(ac))).setAutoCancel(true)
                    .setContentIntent(PendingIntent.getActivity(ac, 3, Intent(DownloadManager.ACTION_VIEW_DOWNLOADS), PendingIntent.FLAG_IMMUTABLE)).build())
            }
            Node.onText = { m, clip ->
                val link = m.text.trim()
                // 실험실 '짝지은 기기의 링크 바로 열기': 화면에 있으면 바로, 아니면 누르면 열리는 알림 (Android 는 뒤에서 창을 못 띄움)
                if (!clip && m.trusted && Store.lab("lab.autoOpenLinks") && isSingleUrl(link)) {
                    val view = Intent(Intent.ACTION_VIEW, android.net.Uri.parse(link)).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
                    if (MainActivity.visible) try { ac.startActivity(view) } catch (_: Exception) {}
                    else nm.notify(m.at.toInt() + 11, Notification.Builder(ac, "got").setSmallIcon(R.drawable.ic_stat)
                        .setContentTitle(L("링크 열기 · ${m.fromName}", "Open link · ${m.fromName}")).setContentText(link).setAutoCancel(true)
                        .setContentIntent(PendingIntent.getActivity(ac, 5, view, PendingIntent.FLAG_IMMUTABLE)).build())
                } else {
                if (clip) ac.getSystemService(ClipboardManager::class.java).setPrimaryClip(ClipData.newPlainText("PassOver", m.text).apply {
                    description.extras = android.os.PersistableBundle().apply { putBoolean("android.content.extra.IS_SENSITIVE", true) } })   // 자판의 '붙여넣기 제안' 에 내용(비밀번호일 수 있음)이 그대로 보이지 않게
                if (!MainActivity.visible) nm.notify(m.at.toInt(), Notification.Builder(ac, "got").setSmallIcon(R.drawable.ic_stat)
                    .setContentTitle(if (clip) L("클립보드에 넣었습니다 · ${m.fromName}", "Copied to clipboard · ${m.fromName}") else m.fromName)
                    // 클립보드 내용(비밀번호일 수 있음)은 알림 · 잠금 화면에 보이지 않음
                    .setContentText(if (clip) L("${m.text.length}자", "${m.text.length} characters") else m.text).apply { if (!clip) setStyle(Notification.BigTextStyle().bigText(m.text)) }.setAutoCancel(true)
                    .setContentIntent(PendingIntent.getActivity(ac, 4, Intent(ac, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE)).build())
                }
            }
        }
    }
}

class AskReceiver : BroadcastReceiver() {
    override fun onReceive(c: Context, i: Intent) {
        Node.incoming.firstOrNull { it.token == i.getStringExtra("t") }?.decision?.complete(i.getBooleanExtra("yes", false))
        c.getSystemService(NotificationManager::class.java).cancel(i.getIntExtra("n", 0))
    }
}

/** 글 전체가 http(s) 주소 하나인지 */
fun isSingleUrl(t: String) = t.length < 4000 && !t.contains(' ') && !t.contains('\n') && (t.startsWith("http://") || t.startsWith("https://")) && android.util.Patterns.WEB_URL.matcher(t).matches()

fun L(ko: String, en: String) = if (java.util.Locale.getDefault().language == "ko") ko else en
