// 창 언어: 설정(auto · ko · en) — auto 는 Windows 표시 언어가 한국어면 한국어, 아니면 영어
global using static ShareNow.App.I18n;
using System.Globalization;

namespace ShareNow.App;

public static class I18n
{
    public static bool En { get; private set; } = Pick("auto");
    public static void Set(string lang) => Net.En = En = Pick(lang);
    static bool Pick(string lang) => lang switch { "en" => true, "ko" => false, _ => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "ko" };
    public static string L(string ko, string en) => En ? en : ko;
}
