// 창에 1.12.0 에서 더한 칸: 맡기기 · 맡아 주기, 짝지은 기기의 암호화 표시
using System.Drawing;

namespace ShareNow.App;

public sealed partial class MainForm
{
    // ───────────── 맡기기 (보내는 쪽) ─────────────
    /// <summary>받을 기기가 꺼져 있을 때, 지금 켜져 있고 그 기기와도 짝지은 다른 내 기기가 있으면 맡길지 물음. 맡겼거나 그만뒀으면 true, '켜지면 보내기' 로 갈 것이면 false</summary>
    async Task<bool> LeaveWith(TrustedPeer to, List<string> files)
    {
        var l = await Client.Keepers(S, to.Id, _app.Node.Disc.Peers); if (l.Count == 0 || IsDisposed) return false;
        using var f = new KeepForm(to, l.Select(x => x.peer).ToList()); if (f.ShowDialog(this) != DialogResult.OK) return true; if (f.Pick < 0) return false;
        var (peer, url) = l[f.Pick]; var names = files.Select(x => _app.StagedName.TryGetValue(x, out var n) ? n : null).ToList(); var info = TakeInfo(files, names); info.For = to;
        _app.ClearStaged(); MarkDirty(); await _app.SendTo(url, peer.Id, peer.Name, files, names, info); return true;
    }
    async void TakeKept(HistItem h)
    {
        string t = L("맡긴 것 물리기", "Take back what you left");
        try { string st = await _app.TakeKept(h); Dlg.Say(this, t, st == "back" ? L("맡은 기기에서 지웠습니다. 전해지지 않습니다.", "Deleted on the keeping device. It will not be handed over.") : st == "sent" ? L("이미 전해 주어 물릴 수 없습니다.", "It was already handed over.") : L("맡아 둔 것이 없습니다. 이미 전해 주었거나 지웠습니다.", "Nothing is kept there. It was already handed over or deleted.")); }
        catch (Exception ex) { Dlg.Say(this, t, Client.Why(ex)); }
    }

    // ───────────── 맡아 주기 (이 PC) ─────────────
    FlowLayoutPanel _kept; string _keptSig;
    void BuildKept(FlowLayoutPanel page)
    {
        var c = Card(page, L("맡아 주기", "Keep things for others"), L("받을 기기가 꺼져 있을 때, 늘 켜 두는 이 PC 가 대신 받아 두었다가 그 기기가 켜지면 전해 줍니다. 보낸 기기는 그사이 꺼도 됩니다. 셋이 서로 짝지은 사이일 때만 됩니다.", "When the receiving device is off, this always-on PC can take the files and hand them over once it comes on. The sending device can be switched off meanwhile. All three have to be paired with each other."));
        var on = c.Add(new Switch(L("짝지은 기기끼리 보내는 것을 맡아 주기", "Keep files between my paired devices"), L($"저장 폴더의 숨은 폴더에 {Keeper.Days}일까지, 모두 {Net.NiceSize(Keeper.MaxBytes)}까지 그대로 두었다가 전해 주면 지웁니다", $"Kept as they are in a hidden folder inside the save folder, for up to {Keeper.Days} days and {Net.NiceSize(Keeper.MaxBytes)} in all, and deleted once handed over")));
        on.Checked = S.Keep; on.CheckedChanged += (_, _) => { S.Keep = on.Checked; S.Save(); _keptSig = null; MarkDirty(); };
        _kept = c.Add(List());
    }
    void RefreshKept()
    {
        var l = _app.Node.Keeper.Items; string sig = S.Keep + string.Join("|", l.Select(x => x.Xid + x.Hold)); if (sig == _keptSig) return; _keptSig = sig;
        _kept.SuspendLayout(); Clear(_kept);
        foreach (var x in l)
            _kept.Controls.Add(new Entry(new Label { AutoSize = true, MaximumSize = new Size(480, 0), Margin = new Padding(0, 6, 10, 4), ForeColor = x.Hold != null ? P.Danger : P.Text, UseMnemonic = false, Text = $"{x.Label} · {Net.NiceSize(x.Total)}\n{x.FromName} → {x.ToName} · " + (x.Hold ?? L("켜지기를 기다리는 중", "waiting for it to come on")) },
                new Control[] { Btn(L("버리기", "Throw away"), (_, _) => { if (Dlg.Ask(this, L("맡은 것 버리기", "Throw away what is kept"), $"{x.Label} · {x.FromName} → {x.ToName}", L("전해 주지 않고 이 PC 에서 지웁니다. 맡긴 기기에 알립니다.", "It is deleted from this PC without handing it over. The device it came from is told."), L("버리기", "Throw away")) == true) _app.Node.Keeper.Throw(x); MarkDirty(); }, glyph: Ui.GDelete) }));
        if (l.Count == 0 && S.Keep) _kept.Controls.Add(Ui.Sub(L("지금 맡아 둔 것이 없습니다", "Nothing is kept right now")));
        _kept.ResumeLayout();
    }

    // ───────────── 짝지은 기기: 암호화하는지 ─────────────
    static Label LockNote(TrustedPeer t) => Ui.Text(t.Fresh ? L("암호화", "Encrypted") : t.Locks ? L("암호화 · 다시 짝지으면 새 열쇠를 씁니다", "Encrypted · pair again for a fresh key") : L("암호화 안 함 (옛 버전)", "Not encrypted (older version)"), Pal.Small, t.Locks ? P.SubText : P.Danger, new Padding(0, 12, 12, 0));
}

/// <summary>받을 기기가 꺼져 있을 때: 누구에게 맡길지 · 이 PC 가 기다렸다 보낼지. Pick = 맡길 기기 번호 (-1 이면 이 PC 가 기다림)</summary>
sealed class KeepForm : Dlg
{
    public int Pick { get; private set; }
    public KeepForm(TrustedPeer to, List<TrustedPeer> keepers) : base(L("꺼져 있는 기기로 보내기", "Send to a device that is off"))
    {
        Line(L($"{to.Name} 이(가) 지금 보이지 않습니다", $"{to.Name} isn't visible right now"), Pal.CardTitle); var all = new List<Radio>();
        foreach (var k in keepers) all.Add(new Radio(L($"{k.Name} 에 맡기기", $"Leave it with {k.Name}"), L($"지금 바로 보내 두고, {to.Name} 이(가) 켜지면 전해 줍니다. 이 PC 는 꺼도 됩니다. {k.Name} 에는 파일이 그대로 놓입니다.", $"Sent there now and handed over when {to.Name} comes on. This PC can be switched off. The files lie on {k.Name} as they are.")));
        all.Add(new Radio(L("이 PC 가 기다렸다 보내기", "Wait here and send"), L("두 기기가 함께 켜져 있을 때 이 PC 에서 바로 보냅니다", "Sent straight from this PC once both are on"))); all[0].Checked = true;
        foreach (var r in all) { r.Width = S(470); r.Height = S(30) + TextRenderer.MeasureText(r.Desc, Pal.Small, new Size(S(470 - 26), 1000), TextFormatFlags.WordBreak).Height; r.Margin = new Padding(0, 8, 0, 0); Body.Controls.Add(r); }
        var (ok, _) = Buttons(L("보내기", "Send"), L("그만두기", "Cancel"), Ui.GSend); ok.Click += (_, _) => { int i = all.FindIndex(r => r.Checked); Pick = i == keepers.Count ? -1 : i; DialogResult = DialogResult.OK; Close(); };
    }
}
