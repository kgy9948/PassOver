package com.namulabs.sharenow

import org.junit.Assert.*
import org.junit.Test
import java.io.*
import java.math.BigInteger
import java.security.*
import java.security.spec.*

/** PC 의 tests/CoreTests 가 찍는 값(VECTORS=1)과 같아야 함 */
class TunnelTest {
    private fun fixed(d: Int): KeyPair {
        val b = ByteArray(32); b[0] = 7; b[31] = d.toByte(); val s = AlgorithmParameters.getInstance("EC").run { init(ECGenParameterSpec("secp256r1")); getParameterSpec(ECParameterSpec::class.java) }
        val pr = KeyFactory.getInstance("EC").generatePrivate(ECPrivateKeySpec(BigInteger(1, b), s)); val g = s.generator; val gx = byteArrayOf(4) + Tunnel.b32(g.affineX) + Tunnel.b32(g.affineY)
        // 공개 열쇠 = d * G : x 는 ECDH 로, y 의 짝홀은 PC 의 값에서
        val x = Tunnel.agree(KeyPair(null, pr), gx); val p = Tunnel.lift(x)!!; val want = if (d == 1) Tunnel.unB64(E1, 65)!! else p; assertArrayEquals(x, want.copyOfRange(1, 33))
        return KeyPair(KeyFactory.getInstance("EC").generatePublic(ECPublicKeySpec(ECPoint(BigInteger(1, x), BigInteger(1, want.copyOfRange(33, 65))), s)), pr)
    }
    private val E1 = "BPGSSXlLRUfwOJqJ9sDhYEcZwa7B98siTM_qya_TTJmk_yon_qr_Xk6TUgQqnAIQwNvn2-bOrsHHnT1ykmTEmWU"
    @Test fun sameAsPc() {
        val k1 = fixed(1); val k2 = fixed(2); assertEquals(E1, Tunnel.b64(Tunnel.pub(k1))); val g = Pake.base("123456", "sid-1", "phone", "pc"); val y1 = Tunnel.agree(k1, g); val y2 = Tunnel.agree(k2, g)
        assertEquals("BCMmMQ0DX7u1pYxRApNw_AD1l1BHRkJzheLotBtzVfmHMhVovMku7f2X60kqCgNZa6gRXrrvBbtvMeYwEhNg6cA", Tunnel.b64(g)); assertEquals("UmIy53hLEqqvz684v2D84ZxXzafarB6NVhthYJt2qT8", Tunnel.b64(y1))
        val a = Pake.finish(k1, y2, "sid-1", "phone", "pc", Tunnel.b64(y1), Tunnel.b64(y2))!!; val b = Pake.finish(k2, y1, "sid-1", "phone", "pc", Tunnel.b64(y1), Tunnel.b64(y2))!!; assertEquals("IYztTAdQg_Vtv-Kjj-ehd0t_1kKX42yn", a.key); assertEquals(a.fromServer, b.fromServer); assertEquals(a.key, b.key)
        val sh = Tunnel.agree(k1, Tunnel.pub(k2)); assertArrayEquals(sh, Tunnel.agree(k2, Tunnel.pub(k1)))
        assertNull(Pake.finish(k1, ByteArray(32) { -1 }, "s", "a", "b", "x", "y")); assertNull(Pake.finish(k1, y1, "s", "a", "b", "x", "x"))
    }
    @Test fun frames() {
        val key = ByteArray(32) { it.toByte() }; val bo = ByteArrayOutputStream(); val o = LockedOut(bo, key); val d = ByteArray(700_001) { (it * 7).toByte() }; o.write(5); o.write(d, 0, d.size); val all = bo.toByteArray()
        val i = LockedIn(ByteArrayInputStream(all), key); assertEquals(5, i.read()); assertArrayEquals(d, i.readBytes())
        // 읽다가 시간이 지나 끊겼다 다시 읽어도 이어짐
        var n = 0; val slow = object : InputStream() { var p = 0; override fun read() = throw IOException(); override fun read(b: ByteArray, off: Int, len: Int): Int { if (++n % 3 == 0) throw java.net.SocketTimeoutException(); if (p == all.size) return -1; val m = minOf(len, 50_000, all.size - p); System.arraycopy(all, p, b, off, m); p += m; return m } }
        val j = LockedIn(slow, key); val got = ByteArrayOutputStream(); val b = ByteArray(9000); while (true) { val m = try { j.read(b, 0, b.size) } catch (_: java.net.SocketTimeoutException) { continue }; if (m < 0) break; got.write(b, 0, m) }; assertArrayEquals(byteArrayOf(5) + d, got.toByteArray())
        val cut = bo.toByteArray().copyOfRange(21, 400_000); all[200_000] = (all[200_000] + 1).toByte(); val x = LockedIn(ByteArrayInputStream(all), key); try { x.readBytes(); fail() } catch (_: IOException) { assertTrue(x.broken) }
        try { LockedIn(ByteArrayInputStream(cut), key).read(); fail() } catch (_: IOException) { }   // 첫 조각을 빼면 풀리지 않음
    }
}
