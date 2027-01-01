package com.namulabs.sharenow

import android.content.ContentValues
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.os.Environment
import android.provider.DocumentsContract
import android.provider.DocumentsContract.Document
import android.provider.MediaStore
import java.io.OutputStream

/**
 * 받은 파일 저장 위치: 기본은 다운로드/ShareNow (MediaStore), 사용자가 고른 폴더가 있으면 그 폴더 (SAF 트리 · SD 카드 · USB 도 됨).
 * 고른 폴더의 권한이 없어졌으면(폴더를 지움 · USB 뺌 · 권한 해제) 다운로드/ShareNow 로 받고 lost 로 알림.
 */
object SaveTo {
    /** 고른 폴더를 쓸 수 없어 기본 위치로 받았음 (화면 · 알림에 한 번 알림) */
    @Volatile var lost = false

    fun tree(c: Context): Uri? = Store.saveTree?.let { Uri.parse(it) }
    fun usable(c: Context): Boolean {
        val t = tree(c) ?: return false
        return c.contentResolver.persistedUriPermissions.any { it.uri == t && it.isWritePermission } && runCatching { docId(c, t) != null }.getOrDefault(false)
    }
    private fun docId(c: Context, t: Uri): String? = DocumentsContract.getTreeDocumentId(t).takeIf {
        c.contentResolver.query(DocumentsContract.buildDocumentUriUsingTree(t, it), arrayOf(Document.COLUMN_DOCUMENT_ID), null, null, null)?.use { q -> q.moveToFirst() } == true }

    /** 화면에 보일 이름 */
    fun label(c: Context): String {
        val t = tree(c) ?: return L("다운로드/PassOver (기본)", "Download/PassOver (default)")
        val id = runCatching { DocumentsContract.getTreeDocumentId(t) }.getOrNull() ?: return t.toString()
        // "primary:Movies/Share" → 내장 저장소/Movies/Share, "1234-ABCD:Pics" → SD · USB (1234-ABCD)/Pics
        val vol = id.substringBefore(':'); val path = id.substringAfter(':', "")
        val v = if (vol == "primary") L("내장 저장소", "Internal storage") else L("SD · USB ($vol)", "SD · USB ($vol)")
        return if (path.isEmpty()) v else "$v/$path"
    }

    /** 폴더 고르기 결과를 저장 (읽기 · 쓰기 권한을 계속 유지) */
    fun choose(c: Context, t: Uri) {
        val flags = Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_GRANT_WRITE_URI_PERMISSION
        runCatching { c.contentResolver.takePersistableUriPermission(t, flags) }
        Store.saveTree?.let { old -> if (old != t.toString()) runCatching { c.contentResolver.releasePersistableUriPermission(Uri.parse(old), flags) } }
        Store.saveTree = t.toString(); Store.save(); lost = false
    }
    fun reset(c: Context) {
        Store.saveTree?.let { runCatching { c.contentResolver.releasePersistableUriPermission(Uri.parse(it), Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_GRANT_WRITE_URI_PERMISSION) } }
        Store.saveTree = null; Store.save(); lost = false
    }

    class Out(val uri: Uri, val out: OutputStream, val saf: Boolean, val pending: Boolean = true) {
        fun close() { runCatching { out.close() } }
        /** 다 받음: MediaStore 는 IS_PENDING 풀기 */
        fun done(c: Context) { out.close() /* 닫을 때 나는 오류(USB · 공간)도 '받음' 이 아님 */; if (!saf && pending) c.contentResolver.update(uri, ContentValues().apply { put(MediaStore.Downloads.IS_PENDING, 0) }, null, null) }
        fun fail(c: Context) { runCatching { out.close() }; runCatching { if (saf) DocumentsContract.deleteDocument(c.contentResolver, uri) else c.contentResolver.delete(uri, null, null) } }
    }

    /** 빈 폴더 만들기 (안 되어도 받기는 계속) */
    fun makeDir(c: Context, rel: String) { try {
        val t = tree(c); if (t != null && usable(c)) { var parent = DocumentsContract.getTreeDocumentId(t); for (seg in rel.split('/').filter { it.isNotBlank() }) parent = child(c, t, parent, seg) ?: DocumentsContract.getDocumentId(DocumentsContract.createDocument(c.contentResolver, DocumentsContract.buildDocumentUriUsingTree(t, parent), Document.MIME_TYPE_DIR, seg)!!) }
        else java.io.File(Environment.getExternalStoragePublicDirectory(Environment.DIRECTORY_DOWNLOADS), Store.folder + "/" + rel).mkdirs()
    } catch (_: Exception) {} }

    class Kid(val name: String, val size: Long, val uri: Uri)
    /** 저장 위치 안 그 폴더의 파일들 (기본 위치에서는 이 앱이 받은 것만 보임) */
    fun list(c: Context, rel: String): List<Kid> = try {
        val t = tree(c); val out = ArrayList<Kid>(); val segs = rel.split('/').filter { it.isNotBlank() }
        if (t != null && usable(c)) { var p: String? = DocumentsContract.getTreeDocumentId(t); for (s in segs) p = p?.let { child(c, t, it, s) }
            p?.let { d -> c.contentResolver.query(DocumentsContract.buildChildDocumentsUriUsingTree(t, d), arrayOf(Document.COLUMN_DOCUMENT_ID, Document.COLUMN_DISPLAY_NAME, Document.COLUMN_SIZE, Document.COLUMN_MIME_TYPE), null, null, null)?.use { q -> while (q.moveToNext()) if (q.getString(3) != Document.MIME_TYPE_DIR) out += Kid(q.getString(1) ?: "", q.getLong(2), DocumentsContract.buildDocumentUriUsingTree(t, q.getString(0))) } } }
        else c.contentResolver.query(MediaStore.Downloads.EXTERNAL_CONTENT_URI, arrayOf(MediaStore.Downloads._ID, MediaStore.Downloads.DISPLAY_NAME, MediaStore.Downloads.SIZE), MediaStore.Downloads.RELATIVE_PATH + "=?", arrayOf(Environment.DIRECTORY_DOWNLOADS + "/" + Store.folder + segs.joinToString("") { "/$it" } + "/"), null)?.use { q -> while (q.moveToNext()) out += Kid(q.getString(1) ?: "", q.getLong(2), android.content.ContentUris.withAppendedId(MediaStore.Downloads.EXTERNAL_CONTENT_URI, q.getLong(0))) }
        out
    } catch (_: Exception) { emptyList() }

    /** 끊겼던 파일의 뒤에 이어 씀 */
    fun append(c: Context, p: Ledger.Part): Out? = try { val u = Uri.parse(p.uri); Out(u, c.contentResolver.openOutputStream(u, "wa")!!, p.saf, p.pending) } catch (_: Exception) { null }

    /** relDir: "기기/폴더/하위" (비어 있으면 바로 아래), name: 파일 이름 */
    fun create(c: Context, relDir: String, name: String, mime: String?, size: Long = -1): Out? {
        val cr = c.contentResolver
        val dirs = relDir.split('/').filter { it.isNotBlank() }
        if (tree(c) != null) {
            if (usable(c)) try {
                val t = tree(c)!!
                var parent = DocumentsContract.getTreeDocumentId(t)
                for (seg in dirs) parent = child(c, t, parent, seg) ?: DocumentsContract.getDocumentId(DocumentsContract.createDocument(cr, DocumentsContract.buildDocumentUriUsingTree(t, parent), Document.MIME_TYPE_DIR, seg)!!)
                val u = DocumentsContract.createDocument(cr, DocumentsContract.buildDocumentUriUsingTree(t, parent), mime?.ifEmpty { null } ?: "application/octet-stream", name)!!
                return Out(u, cr.openOutputStream(u)!!, true)
            } catch (_: Exception) { }
            lost = true   // 고른 폴더를 쓸 수 없음 → 기본 위치로
        }
        // 작은 파일(1 MB 미만)은 '받는 중' 표시(IS_PENDING) 없이 바로 써서 파일마다 저장소 왕복을 하나 줄임 (작은 파일이 많을 때 빨라짐)
        val pending = size < 0 || size >= (1 shl 20)
        fun put(n: String) = cr.insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, ContentValues().apply {
            put(MediaStore.Downloads.DISPLAY_NAME, n); if (!mime.isNullOrEmpty()) put(MediaStore.Downloads.MIME_TYPE, mime)
            put(MediaStore.Downloads.RELATIVE_PATH, Environment.DIRECTORY_DOWNLOADS + "/" + Store.folder + dirs.joinToString("") { "/$it" }); if (pending) put(MediaStore.Downloads.IS_PENDING, 1)
        })
        // 같은 이름이 서른 개쯤 되면 저장소가 새 번호를 못 붙이고 거절함 → 시각을 붙임
        val u = runCatching { put(name) }.getOrNull() ?: runCatching { put(name.substringBeforeLast('.') + "-" + System.currentTimeMillis() + if (name.contains('.')) "." + name.substringAfterLast('.') else "") }.getOrNull() ?: return null
        return Out(u, cr.openOutputStream(u) ?: return null, false, pending)
    }

    private fun child(c: Context, t: Uri, parent: String, name: String): String? =
        c.contentResolver.query(DocumentsContract.buildChildDocumentsUriUsingTree(t, parent), arrayOf(Document.COLUMN_DOCUMENT_ID, Document.COLUMN_DISPLAY_NAME, Document.COLUMN_MIME_TYPE), null, null, null)?.use { q ->
            while (q.moveToNext()) if (q.getString(1) == name && q.getString(2) == Document.MIME_TYPE_DIR) return@use q.getString(0); null }
}
