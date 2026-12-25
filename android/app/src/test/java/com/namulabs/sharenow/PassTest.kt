package com.namulabs.sharenow

import org.junit.Assert.*
import org.junit.Test
import java.util.Date
import java.util.GregorianCalendar

/** PC 의 tests/CoreTests 와 같은 값이 나와야 하는 것들 */
class PassTest {
    private val t: Date = GregorianCalendar(2026, 2, 9, 14, 5, 7).time
    @Test fun patterns() {
        assertEquals("2026/03" to "2026-03-09 IMG_1.jpg", SaveRule.fill("{년}/{월}/{날짜} {이름}", "IMG_1.jpg", "Phone", t))
        assertEquals("" to "a.txt", SaveRule.fill("../../{name}", "a.txt", "x", t))
        assertEquals("" to "{date}.txt", SaveRule.fill("{name}", "{date}.txt", "x", t))
        assertEquals("in" to "a.txt", SaveRule.fill("in/", "a.txt", "x", t))
        assertEquals("" to "a.txt", SaveRule.fill("", "a.txt", "x", t))
        assertEquals("" to "140507_README", SaveRule.fill("{time}_{name}", "README", "x", t))
    }
    @Test fun matching() {
        assertTrue(SaveRule("image").matches(null, "x.HEIC", false)); assertFalse(SaveRule("image").matches(null, "x.txt", false)); assertFalse(SaveRule("image").matches(null, "x.jpg", true)); assertTrue(SaveRule("any").matches(null, "x.jpg", true))
        assertTrue(SaveRule("any", "p", has = "청구").matches("p", "3월 청구서.pdf", false)); assertFalse(SaveRule("any", "p").matches(null, "a", false)); assertFalse(SaveRule("any", on = false).matches("p", "a", false))
    }
    @Test fun proof() {
        assertEquals("e4a7cc9683fc9bec4bbf696cc0e44ed12281196d1c537fa196b4caf078d7b683", Proof.make("test-key", "nonce-0123456789", "abc")); assertFalse(Proof.same(null, "x"))
    }
    @Test fun words() { assertEquals("a b", oneLine(" a\nb ", 10)); assertNull(oneLine("  ", 5)); assertEquals("a\nb", clipText("a\r\nb\u0007", 10)); assertEquals("사진/여름", safeRelDir("../사진/./여름/a.jpg")) }
}
