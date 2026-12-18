package com.namulabs.sharenow

import android.annotation.SuppressLint
import android.content.ContentValues
import android.net.Uri
import android.os.Bundle
import android.os.Environment
import android.provider.MediaStore
import android.webkit.*
import android.widget.Toast
import androidx.activity.ComponentActivity
import androidx.activity.OnBackPressedCallback
import androidx.activity.result.contract.ActivityResultContracts
import java.io.OutputStream

/**
 * 인터넷 너머로 (P2P): 받는 쪽이 같은 Wi-Fi 가 아니어도 됨. 사이트의 웹 앱(WebRTC P2P, 신호는 공개 MQTT 중계로 종단 암호화)을 앱 안에서 엶.
 *  · 보낼 것: 앱에서 골라 둔 파일을 웹 앱의 '파일 고르기'에 바로 넣음 (없으면 파일 고르기 창)
 *  · 받은 것: 웹 앱이 만든 파일(blob)을 1 MB 씩 받아 다운로드/ShareNow 에 저장
 */
class P2PActivity : ComponentActivity() {
    companion object { var staged: List<SharedItem> = emptyList() }
    private lateinit var web: WebView
    private var chooser: ValueCallback<Array<Uri>>? = null
    private val pick = registerForActivityResult(ActivityResultContracts.OpenMultipleDocuments()) { l -> chooser?.onReceiveValue(l.toTypedArray()); chooser = null }
    private val outs = HashMap<Int, Pair<Uri, OutputStream>>(); private var nextId = 1

    @SuppressLint("SetJavaScriptEnabled", "JavascriptInterface")
    override fun onCreate(b: Bundle?) {
        super.onCreate(b)
        Store.init(this); History.load(this)
        web = WebView(this)
        setContentView(web)
        web.settings.javaScriptEnabled = true; web.settings.domStorageEnabled = true
        web.settings.mediaPlaybackRequiresUserGesture = false
        web.addJavascriptInterface(Bridge(), "ShareNowApp")
        web.webViewClient = object : WebViewClient() {
            override fun onPageFinished(v: WebView, url: String) { v.evaluateJavascript(SAVE_JS, null) }
            // 사이트 밖 링크는 브라우저로
            override fun shouldOverrideUrlLoading(v: WebView, r: WebResourceRequest): Boolean {
                val u = r.url.toString(); if (u.startsWith(WEB_URL.substringBefore("/app/"))) return false
                try { startActivity(android.content.Intent(android.content.Intent.ACTION_VIEW, r.url)) } catch (_: Exception) {}; return true
            }
        }
        web.webChromeClient = object : WebChromeClient() {
            override fun onShowFileChooser(v: WebView, cb: ValueCallback<Array<Uri>>, p: FileChooserParams): Boolean {
                chooser?.onReceiveValue(null); chooser = cb
                val its = staged
                if (its.isNotEmpty()) { staged = emptyList(); cb.onReceiveValue(its.map { it.uri }.toTypedArray()); chooser = null }
                else try { pick.launch(arrayOf("*/*")) } catch (_: Exception) { cb.onReceiveValue(null); chooser = null }
                return true
            }
        }
        onBackPressedDispatcher.addCallback(this, object : OnBackPressedCallback(true) {
            override fun handleOnBackPressed() { if (web.canGoBack()) web.goBack() else finish() }
        })
        val link = intent.dataString?.takeIf { it.startsWith(WEB_URL) }
        if (b != null) web.restoreState(b) else web.loadUrl(link ?: WEB_URL)
        if (staged.isNotEmpty()) Toast.makeText(this, L("웹 화면의 '파일 고르기'를 누르면 골라 둔 ${staged.size}개가 바로 들어갑니다", "Tap 'Choose files' on the page and your ${staged.size} picked file(s) go straight in"), Toast.LENGTH_LONG).show()
    }
    override fun onSaveInstanceState(o: Bundle) { super.onSaveInstanceState(o); web.saveState(o) }
    override fun onDestroy() { outs.values.forEach { runCatching { it.second.close() } }; web.destroy(); super.onDestroy() }

    /** 웹 앱이 받은 파일을 다운로드/ShareNow 에 쓰는 다리 (begin → chunk × n → end) */
    inner class Bridge {
        @JavascriptInterface fun begin(name: String, mime: String): Int {
            val uri = contentResolver.insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, ContentValues().apply {
                put(MediaStore.Downloads.DISPLAY_NAME, safeName(name)); put(MediaStore.Downloads.MIME_TYPE, mime.ifEmpty { "application/octet-stream" })
                put(MediaStore.Downloads.RELATIVE_PATH, Environment.DIRECTORY_DOWNLOADS + "/ShareNow"); put(MediaStore.Downloads.IS_PENDING, 1)
            }) ?: return 0
            val o = contentResolver.openOutputStream(uri) ?: return 0
            val id = nextId++; outs[id] = uri to o; return id
        }
        @JavascriptInterface fun chunk(id: Int, b64: String) { outs[id]?.second?.write(android.util.Base64.decode(b64, android.util.Base64.DEFAULT)) }
        @JavascriptInterface fun end(id: Int, name: String, size: Long) {
            val (uri, o) = outs.remove(id) ?: return
            runCatching { o.close() }
            contentResolver.update(uri, ContentValues().apply { put(MediaStore.Downloads.IS_PENDING, 0) }, null, null)
            History.add(this@P2PActivity, Hist(out = false, peer = L("인터넷 (P2P)", "Internet (P2P)"), title = name, ok = true, state = L("받음", "Received"), bytes = size, uris = listOf(uri.toString())))
            runOnUiThread { Toast.makeText(this@P2PActivity, L("저장했습니다: 다운로드/ShareNow/$name", "Saved: Download/ShareNow/$name"), Toast.LENGTH_SHORT).show() }
        }
    }
}

/** 웹 앱의 저장 링크(blob:)를 가로채 앱으로 넘김 (클릭 · 자동 저장 둘 다) */
private const val SAVE_JS = """(function(){if(window.__snApp)return;window.__snApp=1;
async function save(u,n){const b=await (await fetch(u)).blob();const id=ShareNowApp.begin(n,b.type||'');if(!id)return;const CH=1<<20;
for(let o=0;o<b.size;o+=CH){const a=new Uint8Array(await b.slice(o,o+CH).arrayBuffer());let s='';for(let i=0;i<a.length;i+=0x8000)s+=String.fromCharCode.apply(null,a.subarray(i,i+0x8000));ShareNowApp.chunk(id,btoa(s));}
ShareNowApp.end(id,n,b.size);}
document.addEventListener('click',function(e){const a=e.target.closest&&e.target.closest('a[download]');if(a&&a.href.startsWith('blob:')){e.preventDefault();e.stopPropagation();save(a.href,a.getAttribute('download')||'file');}},true);})();"""
