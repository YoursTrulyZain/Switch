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

// A separate, visible Twitch session. No Switch scripts, IPC bridge, extensions,
// credential inspection or access to the native player's stream requests.
internal sealed class TwitchWindow:Form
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
            core.PermissionRequested+=(_,e)=>e.State=CoreWebView2PermissionState.Deny;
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
        }catch(Exception){
            if(!IsDisposed)status.Text="Twitch view unavailable. Use Open in browser.";
        }
    }
}


sealed partial class Window
{
    TwitchWindow? account,companion;
    void CloseCompanion(){
        if(companion is {IsDisposed:false})companion.Close();
    }
    void OpenTwitch(JsonElement message){
        var channel=message.GetProperty("channel").GetString()??"";
        var action=message.GetProperty("action").GetString()??"";
        try{
            if(message.GetProperty("browser").GetBoolean()){
                TwitchPages.Browser(action,channel);
                if(action=="watch")CloseCompanion();
                return;
            }
            ShowTwitch(channel,action);
        }catch(Exception){
            Post(new{type="error",text="Could not open Twitch. Check the channel and default browser."});
        }
    }
    void ShowTwitch(string channel,string action){
        if(action=="close"){CloseCompanion();return;}
        _=TwitchPages.Page(action,channel);
        bool player=action=="watch";
        if(player && (primary=="" || !ids.TryGetValue("Twitch",out var login) || channel!=login)){
            Post(new{type="error",text="Open this Twitch channel in Switch first."});return;
        }
        var existing=player?companion:account;
        if(existing is {IsDisposed:false}){
            if(existing.Channel==channel){
                if(!player)existing.Navigate(action);
                if(existing.WindowState==FormWindowState.Minimized)existing.WindowState=FormWindowState.Normal;
                existing.Activate();
                return;
            }
            existing.Close();
        }
        var window=new TwitchWindow(home,channel,action,next=>ShowTwitch(channel,next));
        if(player){
            companion=window;
            window.FormClosed+=(_,_)=>{
                companion=null;
                if(!lifetime.IsCancellationRequested)Post(new{type="companion",open=false});
            };
            Post(new{type="companion",open=true});
        }else account=window;
        if(player){
            // Keep the native window independently focusable, even on one monitor.
            var mainScreen=Screen.FromControl(this);
            var area=(Screen.AllScreens.FirstOrDefault(s=>s.DeviceName!=mainScreen.DeviceName)??mainScreen).WorkingArea;
            window.StartPosition=FormStartPosition.Manual;
            window.Size=new Size(Math.Min(window.Width,area.Width),Math.Min(window.Height,area.Height));
            window.Location=new Point(area.Right-window.Width,area.Top);
            window.Show();
        }else window.Show(this);
    }
}
