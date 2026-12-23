using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Switch;

internal static class TwitchPages
{
    internal static Uri Page(string action,string login){
        string route=action switch {
            "login"=>"login",
            "inventory"=>"drops/inventory",
            "campaigns"=>"drops/campaigns",
            "watch" or "chat" when Regex.IsMatch(login,@"\A[A-Za-z0-9_]{1,25}\z")=>
                action=="chat" ? $"popout/{login}/chat" : login,
            _=>throw new ArgumentException("Choose a Twitch channel first.")
        };
        return new Uri("https://www.twitch.tv/"+route);
    }
    internal static bool Allowed(string url)=>Uri.TryCreate(url,UriKind.Absolute,out var uri)
        && uri.Scheme=="https" && uri.IsDefaultPort && uri.UserInfo==""
        && uri.Host is "twitch.tv" or "www.twitch.tv" or "id.twitch.tv" or "passport.twitch.tv";
    internal static void Browser(string action,string login){
        // Only send a fresh public URL. Never copy a WebView login redirect.
        Process.Start(new ProcessStartInfo(Page(action,login).AbsoluteUri){UseShellExecute=true});
    }
}

// The Twitch profile has no native message bridge, extensions or access to mpv.
internal sealed partial class TwitchWindow:Form
{
    readonly WebView2 site=new(){Dock=DockStyle.Fill,DefaultBackgroundColor=Color.FromArgb(14,14,16)};
    readonly Label status=new(){Dock=DockStyle.Bottom,Height=36,TextAlign=ContentAlignment.MiddleLeft,Padding=new Padding(12,0,0,0)};
    readonly string profile;
    readonly Action<string> open;
    internal readonly string Channel;
    internal bool Companion { get; }
    string current;
    bool ready;
    readonly Button sound=new(){Text="Unmute Twitch",Enabled=false};
    internal TwitchWindow(string home,string channel,string action,Action<string> navigate){
        profile=Path.Combine(home,"TwitchAccount");
        Channel=channel;current=action;open=navigate;
        Companion=action=="watch";
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        StartPosition=FormStartPosition.CenterScreen;
        Size=Companion?new Size(940,640):action=="chat"?new Size(475,740):new Size(1080,800);
        MinimumSize=new Size(420,430);
        Font=new Font("Segoe UI",10);
        BackColor=Color.FromArgb(24,24,31);ForeColor=Color.White;
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new Padding(6),WrapContents=true};
        Controls.Add(site);Controls.Add(status);Controls.Add(bar);
        void Add(string title,Action run,Button? button=null){
            var b=button??new Button();
            b.Text=title;b.AutoSize=true;b.FlatStyle=FlatStyle.Flat;
            b.BackColor=Color.FromArgb(48,44,66);b.Padding=new Padding(4,2,4,2);b.ForeColor=Color.White;
            b.FlatAppearance.BorderSize=0;
            b.Click+=(_,_)=>run();
            bar.Controls.Add(b);
        }
        if(Companion){
            var hide=new Button();
            Add("Back to Switch",ReturnToBackground,hide);
            hide.Visible=false;
            Load+=(_,_)=>hide.Visible=Automatic;
            Add("Reload channel",()=>Navigate("watch"));
            Add("Unmute Twitch",()=>{
                var core=site.CoreWebView2;
                core.IsMuted=!core.IsMuted;
                sound.Text=core.IsMuted?"Unmute Twitch":"Mute Twitch";
            },sound);
            Add("Inventory",()=>open("inventory"));
            Add("Chat + points",()=>open("chat"));
        }else{
            Add("Sign in",()=>Navigate("login"));
            if(channel!="")Add("Chat + points",()=>Navigate("chat"));
            Add("Inventory",()=>Navigate("inventory"));
            Add("Campaigns",()=>Navigate("campaigns"));
            if(channel!="")Add("Watch alongside",()=>open("watch"));
        }
        Add("Open in browser",()=>{
            try{TwitchPages.Browser(current,Channel);Close();}
            catch(Exception){status.Text="Could not launch your default browser.";}
        });
        Add("Close",Close);
        Text="Switch Drops Lab  •  Twitch"+(channel.Length==0?"":"  /  "+channel);
        status.Text="Opening Twitch…";
        FormClosed+=(_,_)=>closed.Cancel();
        Shown+=async (_,_)=>await Initialize();
    }
    internal void Navigate(string action){
        current=action;
        if(!ready)return;
        status.Text="Opening www.twitch.tv…";
        site.CoreWebView2.Navigate(TwitchPages.Page(action,Channel).AbsoluteUri);
    }
    async Task Initialize(){
        try{
            var env=await CoreWebView2Environment.CreateAsync(null,profile);
            if(IsDisposed)return;
            await site.EnsureCoreWebView2Async(env);
            if(IsDisposed)return;
            var core=site.CoreWebView2;
            core.Settings.IsWebMessageEnabled=false;
            core.Settings.AreHostObjectsAllowed=false;
            core.Settings.AreDevToolsEnabled=false;
            core.Settings.IsPasswordAutosaveEnabled=false;
            core.Settings.IsGeneralAutofillEnabled=false;
            core.DownloadStarting+=(_,e)=>e.Cancel=true;
            core.PermissionRequested+=(_,e)=>{
                e.SavesInProfile=false;
                e.State=Companion && e.PermissionKind==CoreWebView2PermissionKind.Autoplay && TwitchPages.Allowed(e.Uri)
                    ?CoreWebView2PermissionState.Allow:CoreWebView2PermissionState.Deny;
            };
            core.NewWindowRequested+=(_,e)=>{
                e.Handled=true;
                if(TwitchPages.Allowed(e.Uri))core.Navigate(e.Uri);
                else status.Text="External link blocked. Use Open in browser for account linking.";
            };
            core.NavigationStarting+=(_,e)=>{
                if(!TwitchPages.Allowed(e.Uri)){
                    e.Cancel=true;
                    status.Text="Only Twitch pages open here. Use Open in browser to follow external links.";
                }
            };
            core.NavigationCompleted+=(_,e)=>{
                if(!e.IsSuccess){
                    status.Text="Twitch did not load. Use Open in browser to continue.";
                    return;
                }
                status.Text="Twitch.tv   •   Check playback and sign-in. Use Inventory to verify progress.";
            };
            core.IsMuted=true;
            sound.Enabled=true;
            ready=true;
            Navigate(current);
            _=Observe(core);
        }catch(Exception){
            if(IsDisposed)return;
            status.Text="Twitch view unavailable. Use Open in browser.";
            PlaybackChanged?.Invoke(status.Text);
        }
    }
}
