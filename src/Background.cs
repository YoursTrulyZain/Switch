using Microsoft.Web.WebView2.Core;
using System.Text.Json;
namespace Switch;

internal sealed partial class TwitchWindow
{
    internal bool Automatic { get; private set; }
    internal bool Behind => Automatic && !Enabled;
    internal string CloseReason { get; private set; }="";
    internal event Action<bool>? SessionChanged;
    internal event Action<string>? PlaybackChanged;
    readonly CancellationTokenSource closed=new();

    internal void StartBehind(Form host,bool checkLogin){
        Automatic=true;
        if(checkLogin)current="campaigns";
        TopLevel=false;
        FormBorderStyle=FormBorderStyle.None;
        Dock=DockStyle.Fill;
        Enabled=false;
        host.Controls.Add(this);
        SendToBack();
        Show();
    }
    internal void Reveal(){
        if(Automatic){
            Enabled=true;
            BringToFront();
            site.Focus();
        }else{
            if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
            Activate();
        }
    }
    void ReturnToBackground(){
        if(ready)site.CoreWebView2.IsMuted=true;
        sound.Text="Unmute Twitch";
        Enabled=false;
        SendToBack();
    }

    // Only test for signed-in navigation controls. Never read credentials or cookies.
    internal const string SessionScript="""
        (() => {
          if(location.origin!=='https://www.twitch.tv')return null
          if(document.querySelector('[data-a-target="login-button"],[data-a-target="signup-button"]'))return false
          return document.querySelector('[data-a-target="user-menu-toggle"] img,[data-a-target="user-menu-toggle"] .tw-avatar,[data-a-target="whispers-button"],[data-a-target="notifications-button"],[data-a-target="bits-button"]')?true:null
        })()
        """;
    // Advance one step per call while Twitch renders each submenu. Ignore Auto,
    // audio-only and disabled tiers. Use the site's actual radio controls.
    internal const string QualityScript="""
        (() => {
          if(location.origin!=='https://www.twitch.tv')return 0
          const find=name=>document.querySelector('[data-a-target="player-settings-'+name+'"]')
          const tiers=Array.from(document.querySelectorAll('[data-a-target="player-settings-submenu-quality-option"]'),el=>{
            const [,h,f]=el.textContent.match(/(\d{2,4})p(\d{2,3})?/i)||[]
            const radio=el.querySelector('input[type="radio"]:enabled')
            return {radio,h:Number(h),fps:Number(f||30)}
          }).filter(o=>o.radio&&o.h).sort((a,b)=>a.h-b.h||a.fps-b.fps)
          if(tiers.length){
            const best=tiers[0]
            if(!best.radio.checked){best.radio.click();return 0}
            find('button')?.click()
            return best.h
          }
          const quality=find('menu-item-quality')
          if(quality)quality.click()
          else if(!find('menu'))find('button')?.click()
          return 0
        })()
        """;
    async Task Observe(CoreWebView2 core){
        var token=closed.Token;
        bool? previous=null;
        int checks=0,attempts=0,quality=0,loggedOut=0;
        const int fastAttempts=24, maxAttempts=40;
        double last=-1;
        string reported="";
        try{
            while(!token.IsCancellationRequested){
                // Allow extra time when the menu is unavailable during a preroll.
                bool quick=Behind && quality==0 && attempts<fastAttempts;
                await Task.Delay(!Companion?2000:quick?650:8000,token);
                var result=await core.ExecuteScriptAsync(SessionScript);
                token.ThrowIfCancellationRequested();
                bool? signed=result switch{"true"=>true,"false"=>false,_=>null};
                loggedOut=signed==false?loggedOut+1:0;
                if(signed==false && loggedOut<2)continue;
                if(signed.HasValue && signed!=previous){
                    previous=signed;
                    SessionChanged?.Invoke(signed.Value);
                    token.ThrowIfCancellationRequested();
                }
                if(!Automatic){
                    if(current=="login" && signed==true){Close();return;}
                    continue;
                }
                if(current=="campaigns"){
                    if(signed==true)Navigate("watch");
                    else if(++checks>=25){CloseReason="Could not verify sign-in. Try Sign in on Twitch.";Close();return;}
                    continue;
                }
                if(!Behind)continue;
                if(quality==0 && attempts<maxAttempts){
                    attempts++;
                    var selected=await core.ExecuteScriptAsync(QualityScript);
                    token.ThrowIfCancellationRequested();
                    int.TryParse(selected,out quality);
                    if(quality==0 && attempts<fastAttempts)continue;
                }
                var state=await core.ExecuteScriptAsync("Array.from(document.querySelectorAll('video')).find(v=>!v.paused && !v.ended)?.currentTime || 0");
                token.ThrowIfCancellationRequested();
                var time=JsonSerializer.Deserialize<double>(state);
                var label=quality>0?$"{quality}p selected":"Quality unconfirmed";
                var text=time>0 && time>last ? $"Playing in background · {label}" : "Playback unconfirmed. Show the companion to check Twitch.";
                last=time;
                if(text!=reported){reported=text;PlaybackChanged?.Invoke(text);}
            }
        }catch(OperationCanceledException) when(token.IsCancellationRequested){}
        catch(Exception){
            if(!token.IsCancellationRequested && Automatic)PlaybackChanged?.Invoke("Could not check playback. Show the companion to inspect Twitch.");
        }
    }
}
