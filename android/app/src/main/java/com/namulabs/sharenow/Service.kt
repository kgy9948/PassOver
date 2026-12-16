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
    override fun onDestroy() { Node.stop(); running = false; super.onDestroy() }

    companion object {
        var running = false
        fun start(c: Context) { running = true; c.startForegroundService(Intent(c, NodeService::class.java)) }
        fun stop(c: Context) { running = false; c.stopService(Intent(c, NodeService::class.java)) }
        fun channels(c: Context) {
            val nm = c.getSystemService(NotificationManager::class.java)
            nm.createNotificationChannel(NotificationChannel("run", L("받기 대기", "Receiving"), NotificationManager.IMPORTANCE_MIN))
            nm.createNotificationChannel(NotificationChannel("ask", L("받을지 묻기", "Incoming requests"), NotificationManager.IMPORTANCE_HIGH))
            nm.createNotificationChannel(NotificationChannel("got", L("받은 것", "Received"), NotificationManager.IMPORTANCE_DEFAULT))
        }
        /** 앱이 화면에 없을 때: 알림으로 묻고 · 알림으로 알림 */
        fun hook(c: Context) {
            val ac = c.applicationContext; val nm = ac.getSystemService(NotificationManager::class.java)
            Node.onAsk = { inc ->
                if (MainActivity.visible) MainActivity.asking.value = inc
                else {
                    val code = inc.token.hashCode()
                    fun act(yes: Boolean) = PendingIntent.getBroadcast(ac, code * 2 + (if (yes) 1 else 0), Intent(ac, AskReceiver::class.java).putExtra("t", inc.token).putExtra("yes", yes).putExtra("n", code), PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
                    nm.notify(code, Notification.Builder(ac, "ask").setSmallIcon(R.drawable.ic_stat)
                        .setContentTitle(L("${inc.fromName} 이(가) 보내려고 합니다", "${inc.fromName} wants to send"))
                        .setContentText(L("${inc.files.size}개 · ${niceSize(inc.total)}", "${inc.files.size} files · ${niceSize(inc.total)}") + " · " + inc.files.first().name)
                        .setTimeoutAfter(88_000).setAutoCancel(true)
                        .setContentIntent(PendingIntent.getActivity(ac, code, Intent(ac, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE))
                        .addAction(Notification.Action.Builder(null, L("받기", "Accept"), act(true)).build())
                        .addAction(Notification.Action.Builder(null, L("거절", "Decline"), act(false)).build()).build())
                    MainActivity.asking.value = inc
                }
            }
            Node.onReceived = { inc ->
                if (!MainActivity.visible) nm.notify(inc.token.hashCode() + 7, Notification.Builder(ac, "got").setSmallIcon(R.drawable.ic_stat)
                    .setContentTitle(L("${inc.fromName} 에게서 받았습니다", "Received from ${inc.fromName}"))
                    .setContentText(L("${inc.files.size}개 · 다운로드/ShareNow", "${inc.files.size} files · Download/ShareNow")).setAutoCancel(true)
                    .setContentIntent(PendingIntent.getActivity(ac, 3, Intent(DownloadManager.ACTION_VIEW_DOWNLOADS), PendingIntent.FLAG_IMMUTABLE)).build())
            }
            Node.onText = { m, clip ->
                if (clip) ac.getSystemService(ClipboardManager::class.java).setPrimaryClip(ClipData.newPlainText("ShareNow", m.text))
                if (!MainActivity.visible) nm.notify(m.at.toInt(), Notification.Builder(ac, "got").setSmallIcon(R.drawable.ic_stat)
                    .setContentTitle(if (clip) L("클립보드에 넣었습니다 · ${m.fromName}", "Copied to clipboard · ${m.fromName}") else m.fromName)
                    .setContentText(m.text).setStyle(Notification.BigTextStyle().bigText(m.text)).setAutoCancel(true)
                    .setContentIntent(PendingIntent.getActivity(ac, 4, Intent(ac, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE)).build())
            }
        }
    }
}

class AskReceiver : BroadcastReceiver() {
    override fun onReceive(c: Context, i: Intent) {
        Node.incoming.firstOrNull { it.token == i.getStringExtra("t") }?.decision?.complete(i.getBooleanExtra("yes", false))
        c.getSystemService(NotificationManager::class.java).cancel(i.getIntExtra("n", 0))
        if (MainActivity.asking.value?.token == i.getStringExtra("t")) MainActivity.asking.value = null
    }
}

fun L(ko: String, en: String) = if (java.util.Locale.getDefault().language == "ko") ko else en
