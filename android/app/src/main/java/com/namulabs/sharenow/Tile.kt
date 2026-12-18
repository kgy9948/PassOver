package com.namulabs.sharenow

import android.app.PendingIntent
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.graphics.drawable.Icon
import android.os.Build
import android.service.quicksettings.Tile
import android.service.quicksettings.TileService

/** 빠른 설정 타일: 알림창에서 '받기' 켜기 · 끄기 */
class ReceiveTile : TileService() {
    override fun onStartListening() { super.onStartListening(); update() }
    override fun onClick() {
        super.onClick()
        Store.init(this)
        if (Node.running.value || NodeService.running) { NodeService.stop(this); update(false); return }
        // 뒤에서 포그라운드 서비스를 못 켜는 기기는 앱을 열어 켬 (앱이 열리면 받기가 켜짐)
        try { NodeService.start(this); update(true) }
        catch (e: Exception) {
            NodeService.running = false
            val i = Intent(this, MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
            if (Build.VERSION.SDK_INT >= 34) startActivityAndCollapse(PendingIntent.getActivity(this, 0, i, PendingIntent.FLAG_IMMUTABLE))
            else @Suppress("DEPRECATION") startActivityAndCollapse(i)
        }
    }
    private fun update(on: Boolean = Node.running.value || NodeService.running) {
        val t = qsTile ?: return
        t.state = if (on) Tile.STATE_ACTIVE else Tile.STATE_INACTIVE
        t.label = L("ShareNow 받기", "ShareNow receive")
        if (Build.VERSION.SDK_INT >= 29) t.subtitle = if (on) L("켜짐", "On") else L("꺼짐", "Off")
        t.icon = Icon.createWithResource(this, R.drawable.ic_stat)
        t.updateTile()
    }
    companion object {
        fun refresh(c: Context) { try { requestListeningState(c, ComponentName(c, ReceiveTile::class.java)) } catch (_: Exception) {} }
    }
}
