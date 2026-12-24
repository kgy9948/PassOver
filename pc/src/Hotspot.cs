// Wi-Fi 없이 보내기: Windows '모바일 핫스팟'을 켜고, 받는 쪽은 Wi-Fi QR 로 붙은 뒤 주소 QR 로 받기 · 보내기
using Windows.Networking.Connectivity;
using Windows.Networking.NetworkOperators;

namespace ShareNow.App;

public static class Hotspot
{
    /// <summary>모바일 핫스팟 IP (Windows 가 늘 이 주소를 씀)</summary>
    public const string Ip = "192.168.137.1";
    static bool _weStarted;

    static NetworkOperatorTetheringManager Manager(out string why)
    {
        why = null;
        var prof = NetworkInformation.GetInternetConnectionProfile();
        if (prof == null) { why = L("Windows 모바일 핫스팟은 이 PC 가 인터넷(유선 · Wi-Fi)에 연결돼 있어야 켤 수 있습니다.", "Windows Mobile Hotspot needs this PC to be on the internet (Ethernet or Wi-Fi)."); return null; }
        var cap = NetworkOperatorTetheringManager.GetTetheringCapabilityFromConnectionProfile(prof);
        if (cap != TetheringCapability.Enabled)
        {
            why = cap switch
            {
                TetheringCapability.DisabledByGroupPolicy => L("회사 정책으로 모바일 핫스팟이 막혀 있습니다.", "Mobile Hotspot is blocked by group policy."),
                TetheringCapability.DisabledByHardwareLimitation => L("이 PC 의 Wi-Fi 어댑터가 핫스팟을 지원하지 않거나 Wi-Fi 가 없습니다.", "This PC's Wi-Fi adapter can't host a hotspot, or there is no Wi-Fi."),
                TetheringCapability.DisabledBySystemCapability => L("Windows 가 지금 핫스팟을 허용하지 않습니다 (설정 › 네트워크 › 모바일 핫스팟 확인).", "Windows doesn't allow a hotspot right now (check Settings › Network › Mobile hotspot)."),
                _ => L("모바일 핫스팟을 켤 수 없습니다: ", "Mobile Hotspot can't be turned on: ") + cap
            };
            return null;
        }
        return NetworkOperatorTetheringManager.CreateFromConnectionProfile(prof);
    }

    /// <summary>켤 수 있는지 (안 되면 이유)</summary>
    public static string WhyNot() { try { Manager(out var why); return why; } catch (Exception ex) { return Friendly(ex); } }
    static string Friendly(Exception ex) => ex.HResult == unchecked((int)0x80070490)
        ? L("이 PC 에 Wi-Fi 어댑터가 없어 핫스팟을 켤 수 없습니다. Wi-Fi 가 있는 PC 나 폰(PassOver 앱의 'Wi-Fi 없이')을 쓰세요.", "This PC has no Wi-Fi adapter, so it can't host a hotspot. Use a PC with Wi-Fi, or a phone (PassOver app › 'No Wi-Fi').")
        : L("모바일 핫스팟을 켤 수 없습니다: ", "Mobile Hotspot can't be turned on: ") + (string.IsNullOrEmpty(ex.Message) ? "0x" + ex.HResult.ToString("X8") : ex.Message);

    /// <summary>켜기 → (이름, 암호). 이미 켜져 있었으면 그대로 쓰고, 끌 때도 그대로 둠</summary>
    public static async Task<(string ssid, string pass)> Start()
    {
        NetworkOperatorTetheringManager m; string why;
        try { m = Manager(out why); } catch (Exception ex) { throw new InvalidOperationException(Friendly(ex)); }
        if (m == null) throw new InvalidOperationException(why);
        if (m.TetheringOperationalState != TetheringOperationalState.On)
        {
            var r = await m.StartTetheringAsync();
            if (r.Status != TetheringOperationStatus.Success) throw new InvalidOperationException(L("모바일 핫스팟을 켜지 못했습니다: ", "Could not turn on Mobile Hotspot: ") + r.Status + (string.IsNullOrEmpty(r.AdditionalErrorMessage) ? "" : " · " + r.AdditionalErrorMessage));
            _weStarted = true;
        }
        var c = m.GetCurrentAccessPointConfiguration();
        return (c.Ssid, c.Passphrase);
    }

    /// <summary>ShareNow 가 켠 핫스팟만 끔 (원래 켜져 있던 것은 둠)</summary>
    public static async Task Stop()
    {
        if (!_weStarted) return;
        _weStarted = false;
        try { var m = Manager(out _); if (m != null) await m.StopTetheringAsync(); } catch { }
    }
    public static bool Ours => _weStarted;
}
