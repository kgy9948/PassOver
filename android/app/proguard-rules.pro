-dontwarn okhttp3.**
-dontwarn okio.**
-keep class io.nayuki.qrcodegen.** { *; }
# 인터넷 P2P 화면의 웹 → 앱 다리 (받은 파일 저장)
-keepclassmembers class com.namulabs.sharenow.P2PActivity$Bridge { @android.webkit.JavascriptInterface <methods>; }
-keepattributes JavascriptInterface
