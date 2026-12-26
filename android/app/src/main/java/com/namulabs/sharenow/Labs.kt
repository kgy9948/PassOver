package com.namulabs.sharenow

import android.annotation.SuppressLint
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.net.wifi.WifiManager
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.os.PowerManager
import android.provider.Settings

/**
 * 실험실 2차: 시스템을 건드리는 실험 기능
 *  lab.wifiLock      : 주고받는 동안 Wi-Fi 고성능 잠금(HIGH_PERF · LOW_LATENCY) + CPU 깨어 있기(PARTIAL_WAKE_LOCK). 끝나고 10초 뒤 · 끄면 · 앱이 죽으면 풀림
 *  lab.batteryExempt : 배터리 최적화 예외 (시스템 창에서 사용자가 허락). 원래 상태를 prefs "labbak.batteryExempt.was" 에 두고, 끌 때 원래 '최적화' 였으면 설정 화면을 열어 되돌리게 함
 * 앱을 지우면 Android 가 잠금 · 예외를 모두 없앰
 */
@SuppressLint("StaticFieldLeak")
object SysLabs {
    private var ctx: Context? = null
    private var wake: PowerManager.WakeLock? = null
    private var wifiHp: WifiManager.WifiLock? = null
    private var wifiLl: WifiManager.WifiLock? = null
    private var busy = 0
    private val h = Handler(Looper.getMainLooper())
    private val release = Runnable { releaseLocks() }

    /** 보내기 · 받기 시작 (짝: end) */
    fun begin(c: Context): Unit = synchronized(this) {
        ctx = c.applicationContext; busy++; h.removeCallbacks(release)
        acquire(Store.lab("lab.wifiLock"))
    }
    fun end(): Unit = synchronized(this) { busy = maxOf(0, busy - 1); if (busy == 0) h.postDelayed(release, 10_000) }

    @Suppress("DEPRECATION")
    private fun acquire(wifi: Boolean) {
        val c = ctx ?: return
        try {
            if (wake?.isHeld != true) wake = (c.getSystemService(Context.POWER_SERVICE) as PowerManager).newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "PassOver:transfer").apply { setReferenceCounted(false); acquire(2 * 60 * 60_000L) }
            if (!wifi) return   // CPU 는 주고받는 동안 늘 깨워 둠 (화면을 꺼도 끝까지 보낸다고 했으므로). Wi-Fi 고성능은 실험실을 켰을 때만
            val wm = c.getSystemService(Context.WIFI_SERVICE) as WifiManager
            // HIGH_PERF: Android 13 까지 화면이 꺼져도 Wi-Fi 절전 끔 · LOW_LATENCY: 앱이 화면에 있을 때 지연 최소 (14+ 는 이것만 효과)
            if (wifiHp?.isHeld != true) wifiHp = wm.createWifiLock(WifiManager.WIFI_MODE_FULL_HIGH_PERF, "PassOver:hp").apply { setReferenceCounted(false); acquire() }
            if (wifiLl?.isHeld != true) wifiLl = wm.createWifiLock(WifiManager.WIFI_MODE_FULL_LOW_LATENCY, "PassOver:ll").apply { setReferenceCounted(false); acquire() }
        } catch (_: Exception) {}
    }
    fun releaseLocks(): Unit = synchronized(this) {
        h.removeCallbacks(release)
        try { if (wake?.isHeld == true) wake?.release() } catch (_: Exception) {}
        try { if (wifiHp?.isHeld == true) wifiHp?.release() } catch (_: Exception) {}
        try { if (wifiLl?.isHeld == true) wifiLl?.release() } catch (_: Exception) {}
        wake = null; wifiHp = null; wifiLl = null
    }
    val locksHeld get() = wake?.isHeld == true || wifiHp?.isHeld == true

    // ── 배터리 최적화 예외 ──
    private const val BAK = "labbak.batteryExempt.was"
    fun isExempt(c: Context) = (c.getSystemService(Context.POWER_SERVICE) as PowerManager).isIgnoringBatteryOptimizations(c.packageName)
    /** 켜기 전: 원래 상태 백업 (이미 백업이 있으면 그게 진짜 원래 값이라 덮어쓰지 않음) */
    fun backupExempt(c: Context) { val p = Store.prefs; if (!p.contains(BAK)) p.edit().putBoolean(BAK, isExempt(c)).apply() }
    @SuppressLint("BatteryLife")
    fun requestExemptIntent(c: Context) = Intent(Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS, Uri.parse("package:" + c.packageName))
    fun settingsIntent() = Intent(Settings.ACTION_IGNORE_BATTERY_OPTIMIZATION_SETTINGS)
    /** 되돌릴 것이 남았나: 원래 '최적화' 였는데 지금 예외 상태 */
    fun exemptPending(c: Context) = Store.prefs.contains(BAK) && !Store.prefs.getBoolean(BAK, true) && isExempt(c)
    /** 원래 상태와 같아졌으면 백업을 지움 → true */
    fun settleExempt(c: Context): Boolean {
        val p = Store.prefs; if (!p.contains(BAK)) return true
        if (p.getBoolean(BAK, true) || !isExempt(c)) { p.edit().remove(BAK).apply(); return true }
        return false
    }

    /** 실험실 › 모두 되돌리기: 실험 기능을 모두 끄고 잠금을 풂. 배터리 예외가 남았으면 사용자가 되돌릴 설정 화면 Intent */
    fun revertAll(c: Context): Intent? {
        val p = Store.prefs; val e = p.edit(); p.all.keys.filter { it.startsWith("lab.") }.forEach { e.remove(it) }; e.apply()
        releaseLocks()
        return if (settleExempt(c)) null else settingsIntent()
    }
}
