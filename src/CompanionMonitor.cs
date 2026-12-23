using System.Text.Json;
namespace Switch;

internal sealed partial class TwitchWindow
{
    internal bool Playing { get; private set; }
    internal DropProgress? Progress { get; private set; }
    string category="",lastReport="";
    double lastTime=-1;
    long nextRead;
    int revision,startupWait;
    bool reading;
    RewardTracker tracker=new();

    // The WebView stays silent. Restore Twitch's own audio only for an
    // unattended player, leaving volume changes in a visible player alone.
    internal const string MediaScript="""
        (background => {
          if(location.origin!=='https://www.twitch.tv')return null
          const video=document.querySelector('[data-a-target="video-player"] video, .video-player video')||document.querySelector('video')
          if(!video)return null
          if(background && !video.paused && video.currentTime>0 && (video.muted||!video.volume)){
            const mute=document.querySelector('[data-a-target="player-mute-unmute-button"]')
            if(mute?.getAttribute('data-a-player-state')==='muted')mute.click()
            if(video.muted)video.muted=false
            if(!video.volume)video.volume=0.5
          }
          const game=document.querySelector('[data-a-target="stream-game-link"]')||document.querySelector('main a[href^="/directory/category/"]')
          return {Time:video.paused||video.ended?0:video.currentTime,Game:game?.textContent.trim()||'',Muted:video.muted||!video.volume,Path:location.pathname}
        })
        """;
    sealed record Media(double Time,string Game,bool Muted,string Path);
    async Task ObservePlayback(bool signed,int quality,CancellationToken token){
        var core=site.CoreWebView2;
        if(Behind)core.IsMuted=true;
        var raw=await core.ExecuteScriptAsync(MediaScript+(Behind?"(true)":"(false)"));
        token.ThrowIfCancellationRequested();
        var media=JsonSerializer.Deserialize<Media>(raw);
        var time=media?.Time??0;
        Playing=lastTime>0 && time>lastTime;
        // Try the Play button at most once on a paused startup. Never override a later pause.
        if(Behind && time==0 && startupWait<4 && ++startupWait==4){
            await core.ExecuteScriptAsync("document.querySelector('[data-a-target=player-play-pause-button][data-a-player-state=paused]')?.click()");
            token.ThrowIfCancellationRequested();
        }
        if(time>0)startupWait=4;
        lastTime=time;
        var game=signed && media!=null && media.Path.Trim('/').Equals(Channel,StringComparison.OrdinalIgnoreCase)
            ?media.Game:"";
        if(category!=game){
            category=game;
            revision++;
            tracker=new();
            Progress=null;
            nextRead=0;
        }
        var label=quality>0?$"{quality}p selected":"Quality unconfirmed";
        var text=Playing?(Behind?$"Playing in background · {label}":"Playing in Twitch"):"Waiting for video to advance";
        if(media?.Muted==true)text+=" · Twitch player muted";
        if(!Playing){if(Environment.TickCount64>=nextRead)Progress=null;}
        else if(!signed)Progress=new("unknown","Sign in on Twitch to check progress.");
        else if(game=="")Progress=new("unknown","Could not identify the current Twitch game.");
        else if(!reading && Environment.TickCount64>=nextRead){
            Progress??=new("checking","Checking Twitch inventory…");
            _=CheckProgress(game,revision,token);
        }
        if(text!=lastReport || Progress!=previousProgress){
            lastReport=text;
            previousProgress=Progress;
            PlaybackChanged?.Invoke(text);
        }
    }
    DropProgress? previousProgress;
    async Task CheckProgress(string game,int version,CancellationToken token){
        reading=true;
        List<WatchReward>? rewards=null;
        try{rewards=await ReadInventory(token);}
        catch(Exception){ /* Closed, timed out or offline. Never infer credit. */ }
        finally{reading=false;}
        if(token.IsCancellationRequested || version!=revision || !Playing)return;
        nextRead=Environment.TickCount64+90000;
        Progress=previousProgress=tracker.Compare(rewards,game);
        PlaybackChanged?.Invoke(lastReport);
    }
}
