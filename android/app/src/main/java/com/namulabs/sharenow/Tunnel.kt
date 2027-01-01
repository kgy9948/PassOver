package com.namulabs.sharenow

import java.io.IOException
import java.io.InputStream
import java.io.OutputStream
import java.math.BigInteger
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.Socket
import java.net.SocketAddress
import java.nio.ByteBuffer
import java.security.AlgorithmParameters
import java.security.KeyFactory
import java.security.KeyPair
import java.security.KeyPairGenerator
import java.security.MessageDigest
import java.security.interfaces.ECPublicKey
import java.security.spec.ECGenParameterSpec
import java.security.spec.ECParameterSpec
import java.security.spec.ECPoint
import java.security.spec.ECPublicKeySpec
import java.util.Base64
import javax.crypto.Cipher
import javax.crypto.KeyAgreement
import javax.crypto.Mac
import javax.crypto.spec.GCMParameterSpec
import javax.crypto.spec.SecretKeySpec

// 잠긴 길 · PIN 을 내보내지 않는 짝짓기 (1.12.0~). PC core/Tunnel.cs 와 한 글자도 다르지 않은 셈 (TunnelTest 가 같은 값을 견줌)

object Tunnel {
    const val PATH = "/api/lock"
    fun b64(b: ByteArray): String = Base64.getUrlEncoder().withoutPadding().encodeToString(b)
    fun unB64(s: String?, len: Int): ByteArray? = try { Base64.getUrlDecoder().decode(s ?: "").takeIf { it.size == len } } catch (_: IllegalArgumentException) { null }
    fun mac(key: ByteArray, vararg parts: ByteArray): ByteArray = Mac.getInstance("HmacSHA256").run { init(SecretKeySpec(key, "HmacSHA256")); parts.forEach { update(it) }; doFinal() }
    fun sha(s: String): ByteArray = MessageDigest.getInstance("SHA-256").digest(s.toByteArray())
    private val spec: ECParameterSpec by lazy { AlgorithmParameters.getInstance("EC").run { init(ECGenParameterSpec("secp256r1")); getParameterSpec(ECParameterSpec::class.java) } }

    fun newKey(): KeyPair = KeyPairGenerator.getInstance("EC").run { initialize(ECGenParameterSpec("secp256r1")); generateKeyPair() }
    fun b32(v: BigInteger): ByteArray { val b = v.toByteArray(); val r = ByteArray(32); val n = minOf(32, b.size); System.arraycopy(b, b.size - n, r, 32 - n, n); return r }
    fun pub(k: KeyPair): ByteArray = (k.public as ECPublicKey).w.let { byteArrayOf(4) + b32(it.affineX) + b32(it.affineY) }
    private val P = BigInteger("FFFFFFFF00000001000000000000000000000000FFFFFFFFFFFFFFFFFFFFFFFF", 16)
    private val B = BigInteger("5AC635D8AA3A93E7B3EBBD55769886BC651D06B0CC53B0F63BCE3C3E27D2604B", 16)
    private val THREE = BigInteger.valueOf(3)
    private fun curve(x: BigInteger) = (x.pow(3) - THREE * x + B).mod(P)
    /** x 좌표에서 점 (y 는 짝수 쪽). 곡선 위에 없으면 null */
    fun lift(x32: ByteArray): ByteArray? {
        val x = BigInteger(1, x32); if (x >= P) return null; val a = curve(x); var y = a.modPow((P + BigInteger.ONE).shiftRight(2), P)
        if (y.multiply(y).mod(P) != a || y.signum() == 0) return null; if (y.testBit(0)) y = P - y; return byteArrayOf(4) + b32(x) + b32(y)
    }
    /** 나눈 비밀 (x 좌표). 곡선 위의 점이 아니면 예외 */
    fun agree(mine: KeyPair, theirs: ByteArray): ByteArray {
        if (theirs.size != 65 || theirs[0] != 4.toByte()) throw IOException("point"); val x = BigInteger(1, theirs.copyOfRange(1, 33)); val y = BigInteger(1, theirs.copyOfRange(33, 65))
        if (x >= P || y >= P || y.multiply(y).mod(P) != curve(x)) throw IOException("point")
        val k = KeyFactory.getInstance("EC").generatePublic(ECPublicKeySpec(ECPoint(x, y), spec)); return KeyAgreement.getInstance("ECDH").run { init(mine.private); doPhase(k, true); generateSecret() }
    }

    class Keys(val toServer: ByteArray, val toClient: ByteArray, val seal: ByteArray)
    fun derive(pairKey: String, shared: ByteArray, client: String, server: String, ec: String, es: String): Keys {
        val prk = mac(pairKey.toByteArray(), shared, sha("passover-lock-1|$client|$server|$ec|$es")); return Keys(mac(prk, "to server".toByteArray()), mac(prk, "to client".toByteArray()), mac(prk, "server".toByteArray()))
    }
    /** 그 주소의 기기가 짝 열쇠를 가지고 있지 않음 */
    class Refused : IOException("refused")
}

/** PIN 에서 만든 점으로 ECDH (CPace, x 좌표만): PIN 도 짝 열쇠도 망에 나가지 않고, 끼어든 사람도 한 번에 PIN 하나만 찍어 볼 수 있음 */
object Pake {
    fun base(pin: String, sid: String, client: String, server: String): ByteArray {
        var got: ByteArray? = null; for (i in 0 until 40) { val p = Tunnel.lift(Tunnel.sha("passover-pake-1|$pin|$sid|$client|$server|$i")); if (got == null) got = p }   // 늘 같은 횟수: 걸린 시간으로 새지 않게
        return got!!
    }
    class Result(val key: String, val fromClient: String, val fromServer: String)
    fun finish(mine: KeyPair, theirs: ByteArray?, sid: String, client: String, server: String, yc: String, ys: String): Result? {
        if (theirs == null || theirs.size != 32 || yc == ys) return null; val pt = Tunnel.lift(theirs) ?: return null
        val prk = Tunnel.mac("passover-pake-1".toByteArray(), Tunnel.agree(mine, pt), Tunnel.sha("$sid|$client|$server|$yc|$ys")); fun t(s: String) = Tunnel.b64(Tunnel.mac(prk, s.toByteArray()))
        return Result(t("key").take(32), t("client"), t("server"))
    }
}

private const val MAX = 1 shl 17
private fun nonce(i: Long) = ByteBuffer.allocate(12).putInt(0).putLong(i).array()

/** AES-256-GCM 조각을 풀어 읽음: [길이 4][암호문][확인표 16]. 시간이 지나 끊겼다 다시 읽어도(SocketTimeout) 모은 데부터 이어 감 */
class LockedIn(private val s: InputStream, key: ByteArray) : InputStream() {
    private val k = SecretKeySpec(key, "AES"); private val c = Cipher.getInstance("AES/GCM/NoPadding"); private var n = 0L
    private val buf = ByteArray(4 + MAX + 16); private var have = 0; private val plain = ByteArray(MAX); private var at = 0; private var end = 0
    @Volatile var broken = false; private set
    private fun bad(): IOException { broken = true; return IOException("locked stream damaged") }
    private fun fill(): Boolean {
        while (true) {
            val need = if (have < 4) 4 else { val len = ByteBuffer.wrap(buf, 0, 4).int; if (len <= 0 || len > MAX) throw bad(); 4 + len + 16 }
            if (have >= 4 && have == need) {
                end = try { c.init(Cipher.DECRYPT_MODE, k, GCMParameterSpec(128, nonce(n++))); c.updateAAD(buf, 0, 4); c.doFinal(buf, 4, need - 4, plain, 0) } catch (e: java.security.GeneralSecurityException) { throw bad() }
                at = 0; have = 0; return true
            }
            val r = s.read(buf, have, need - have); if (r < 0) { if (have == 0) return false; throw IOException("locked stream cut") }; have += r
        }
    }
    override fun read(): Int { if (at == end && !fill()) return -1; return plain[at++].toInt() and 255 }
    override fun read(b: ByteArray, off: Int, len: Int): Int { if (len == 0) return 0; if (at == end && !fill()) return -1; val m = minOf(len, end - at); System.arraycopy(plain, at, b, off, m); at += m; return m }
    override fun available() = end - at
    override fun close() = s.close()
}
class LockedOut(private val s: OutputStream, key: ByteArray) : OutputStream() {
    private val k = SecretKeySpec(key, "AES"); private val c = Cipher.getInstance("AES/GCM/NoPadding"); private var n = 0L; private val out = ByteArray(4 + MAX + 16)
    override fun write(b: Int) = write(byteArrayOf(b.toByte()), 0, 1)
    @Synchronized override fun write(b: ByteArray, off: Int, len: Int) {
        var o = off; var left = len
        while (left > 0) { val m = minOf(left, MAX); ByteBuffer.wrap(out).putInt(m); c.init(Cipher.ENCRYPT_MODE, k, GCMParameterSpec(128, nonce(n++))); c.updateAAD(out, 0, 4); val t = c.doFinal(b, o, m, out, 4); s.write(out, 0, 4 + t); o += m; left -= m }
    }
    override fun flush() = s.flush()
    override fun close() = s.close()
}

/** 연결하자마자 짝 열쇠로 잠그는 소켓: OkHttp 는 그 위에서 여느 HTTP 를 그대로 함 */
class LockedSocket(private val t: Trusted, private val me: String) : Socket() {
    private var ins: InputStream? = null; private var outs: OutputStream? = null
    override fun connect(a: SocketAddress, timeout: Int) { super.connect(a, timeout); tcpNoDelay = true; val was = soTimeout; soTimeout = 15_000; lock(a as InetSocketAddress); soTimeout = was }
    override fun connect(a: SocketAddress) = connect(a, 0)
    private fun lock(a: InetSocketAddress) {
        val i = super.getInputStream(); val o = super.getOutputStream(); val k = Tunnel.newKey(); val e = Tunnel.b64(Tunnel.pub(k)); val h = a.hostString.let { if (it.contains(':')) "[$it]" else it }
        o.write("GET ${Tunnel.PATH}?who=$me&e=$e HTTP/1.1\r\nHost: $h:${a.port}\r\nConnection: close\r\n\r\n".toByteArray()); o.flush()
        val sb = StringBuilder(); while (!sb.endsWith("\r\n\r\n")) { val b = i.read(); if (b < 0 || sb.length > 8192) throw IOException("closed"); sb.append(b.toChar()) }
        val len = Regex("(?i)\r\ncontent-length:\\s*(\\d{1,5})\r\n").find(sb)?.groupValues?.get(1)?.toInt() ?: 0
        if (sb.split(' ').getOrNull(1) != "200" || len !in 1..4096) throw Tunnel.Refused()
        val b = ByteArray(len); var n = 0; while (n < len) { val r = i.read(b, n, len - n); if (r < 0) throw IOException("closed"); n += r }
        val (es, m) = Regex("\"e\":\"([\\w-]+)\"").find(String(b))?.groupValues?.get(1) to Regex("\"m\":\"([\\w-]+)\"").find(String(b))?.groupValues?.get(1)
        val pt = Tunnel.unB64(es, 65) ?: throw Tunnel.Refused(); val ks = Tunnel.derive(t.key, try { Tunnel.agree(k, pt) } catch (_: IOException) { throw Tunnel.Refused() }, me, t.id, e, es!!)
        val seal = Tunnel.unB64(m, 32); if (seal == null || !MessageDigest.isEqual(seal, ks.seal)) throw Tunnel.Refused()
        ins = LockedIn(i, ks.toClient); outs = LockedOut(o, ks.toServer)
    }
    override fun getInputStream(): InputStream = ins ?: super.getInputStream()
    override fun getOutputStream(): OutputStream = outs ?: super.getOutputStream()
}
class LockedSockets(private val t: Trusted, private val me: String) : javax.net.SocketFactory() {
    override fun createSocket(): Socket = LockedSocket(t, me)
    private fun no(): Nothing = throw UnsupportedOperationException()
    override fun createSocket(h: String?, p: Int): Socket = no(); override fun createSocket(h: String?, p: Int, l: InetAddress?, lp: Int): Socket = no()
    override fun createSocket(h: InetAddress?, p: Int): Socket = no(); override fun createSocket(h: InetAddress?, p: Int, l: InetAddress?, lp: Int): Socket = no()
}
