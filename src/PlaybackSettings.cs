using System.Runtime.CompilerServices;

namespace Switch;

// Shared across the player's feeds. mpv's ordinary volume remains independent,
// so adjusting boost never unmutes a standby or changes the Windows mixer.
sealed class PlaybackSettings
{
    public static readonly string[] PlayerArgs = ["--sub-auto=no", "--sub-codepage=utf-8"];
    sealed class Applied
    {
        public string Filters = "";
        public string? Subtitle;
    }

    readonly ConditionalWeakTable<Feed, Applied> applied = new();
    string filters = "";
    string? subtitle;
    bool visible = true;
    double delaySeconds;

    internal static string Filters(int gain, bool mono, bool normalize)
    {
        gain = Math.Clamp(gain, -32, 32);
        List<string> chain = [];
        if (mono)
        {
            chain.Add("aformat=channel_layouts=stereo");
            chain.Add("pan=stereo|c0=0.5*c0+0.5*c1|c1=0.5*c0+0.5*c1");
        }
        // Short windows keep latency low. Target about -16 dB RMS with at
        // most 4x automatic gain, then limit peaks to about -1 dB.
        if (normalize) chain.Add("dynaudnorm=f=40:g=5:m=4:r=0.1585:p=0.89:b=1");
        if (gain != 0) chain.Add(FormattableString.Invariant($"volume={gain}dB"));
        if (normalize || gain > 0) chain.Add("alimiter=limit=0.891:attack=5:release=120:level=0:latency=1");
        return chain.Count == 0 ? "" : $"@switch:lavfi=[{string.Join(',', chain)}]";
    }

    void SetAudio(Feed feed, Applied previous)
    {
        if (previous.Filters == filters) return;
        feed.Send("af", "set", filters);
        previous.Filters = filters;
    }

    public void Apply(Feed feed)
    {
        var previous = applied.GetOrCreateValue(feed);
        SetAudio(feed, previous);
        SetSubtitle(feed, previous);
    }

    public void Audio(int gain, bool mono, bool normalize, IEnumerable<Feed?> feeds)
    {
        filters = Filters(gain, mono, normalize);
        // New feeds have no IPC connection until ready. Apply() handles those.
        foreach (var feed in feeds)
            if (feed is not null && applied.TryGetValue(feed, out var state))
                SetAudio(feed, state);
    }

    void SetSubtitle(Feed feed, Applied previous)
    {
        if (previous.Subtitle != subtitle)
        {
            if (previous.Subtitle != null) feed.Send("sub-remove");
            if (subtitle != null) feed.Send("sub-add", subtitle, "select");
            previous.Subtitle = subtitle;
        }
        feed.Send("set_property", "sub-visibility", visible);
        feed.Send("set_property", "sub-delay", delaySeconds);
    }

    public string Subtitle(IWin32Window owner, string action, double delay, IEnumerable<Feed?> feeds)
    {
        switch (action)
        {
            case "open":
                using (var picker = new OpenFileDialog {
                    Title = "Open local subtitles", Filter = "Subtitles (*.srt, *.vtt)|*.srt;*.vtt",
                    CheckFileExists = true, RestoreDirectory = true
                })
                {
                    if (picker.ShowDialog(owner) != DialogResult.OK) return "Selection cancelled";
                    if (Path.GetExtension(picker.FileName).ToLowerInvariant() is not (".srt" or ".vtt"))
                        return "Choose an SRT or VTT file";
                    subtitle = picker.FileName;
                    visible = true;
                    delaySeconds = 0;
                }
                break;
            case "hide": visible = false; break;
            case "show": visible = true; break;
            case "delay" when double.IsFinite(delay): delaySeconds = delay; break;
            default: return "Unknown subtitle setting";
        }
        foreach (var feed in feeds)
            if (feed is not null && applied.TryGetValue(feed, out var state))
                SetSubtitle(feed, state);
        if (!visible) return "Subtitles hidden";
        return subtitle == null ? "Stream subtitles if available" : Path.GetFileName(subtitle);
    }

    public void ClearSubtitles()
    {
        subtitle = null;
        visible = true;
        delaySeconds = 0;
    }
}
