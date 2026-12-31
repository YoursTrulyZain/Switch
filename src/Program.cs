using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Switch;

static class Program {
    [STAThread]
    static void Main(string[] args){
        ApplicationConfiguration.Initialize();
        if(args is ["--apply-update",var pid,var handshake]){
            Installer.Run(pid,handshake);
            return;
        }
        Application.Run(new Window(args));
    }
}

sealed partial class Window : Form {
    readonly WebView2 ui=new(){Dock=DockStyle.Fill,DefaultBackgroundColor=Color.FromArgb(16,16,21)};
    readonly Panel video=new(){BackColor=Color.Black,Visible=false};
    readonly Panel[] surfaces=[new(),new(),new()];
    readonly Feed?[] feeds=new Feed?[3];
    readonly Recovery[] recovery=[new(),new(),new()];
    readonly PlaybackSettings settings=new();
    readonly System.Windows.Forms.Timer timer=new(){Interval=200};
    readonly string tools=Path.Combine(AppContext.BaseDirectory,"deps");
    readonly string home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SwitchDropsLab");
    readonly string[] args;
    readonly Dictionary<string,string> ids=new();
    readonly string[] platforms=["Twitch","YouTube","Kick"];
    string primary="",quality="best",previous="";
    int current=-1,volume=65,attempt;
    long begin,stable;
    bool warm=true,paused,full,linked,sawBackup;
    string availability="";
    CancellationTokenSource? discovery;
    readonly CancellationTokenSource lifetime=new();
    readonly SemaphoreSlim statusSlots=new(4);
    int session;
    FormWindowState oldState;
    Rectangle oldBounds;
    static long Now=>Environment.TickCount64;
    bool Fixture=>args.Length>0 && args[0] is "--fixture-test" or "--end-test" or "--controls-test";
    bool Test=>Fixture || args.Length>=1 && args[0] is "--live-test" or "--handoff-test" or "--sources-test" or "--offline-test";
    readonly HashSet<string> checkedSources=new();
    public Window(string[] args){
        this.args=args;
        if(Test)home=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","cache","SwitchDropsTestProfile"));
        
        Text="Switch • Drops Lab";
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        MinimumSize=new Size(850,540);
        Size=new Size(1370,825);
        StartPosition=FormStartPosition.CenterScreen;
        BackColor=Color.FromArgb(24,24,31);
        Controls.Add(ui);Controls.Add(video);video.BringToFront();
        foreach(var panel in surfaces){panel.BackColor=Color.Black;panel.Dock=DockStyle.Fill;video.Controls.Add(panel);}
        FormClosing+=(_,_)=>{timer.Stop();lifetime.Cancel();Stop();};
        timer.Tick+=(_,_)=>Tick();
        Shown+=async (_,_)=>{
            try{
                Directory.CreateDirectory(home);
                await Shield.EnsureWebView(ui,Path.Combine(home,"WebView"));
                var core=ui.CoreWebView2;
                ConfigureFrame(core);
                if(!Test)new Updates(this,core,home,"https://switch.invalid/index.html").Attach();
                core.Settings.AreDefaultContextMenusEnabled=false;
                core.Settings.IsZoomControlEnabled=false;
                core.Settings.AreDevToolsEnabled=false;
                core.NewWindowRequested+=(_,e)=>e.Handled=true;
                core.DownloadStarting+=(_,e)=>e.Cancel=true;
                core.NavigationStarting+=(_,e)=>e.Cancel=e.Uri!="https://switch.invalid/index.html";
                core.SetVirtualHostNameToFolderMapping("switch.invalid",Path.Combine(AppContext.BaseDirectory,"ui"),CoreWebView2HostResourceAccessKind.Deny);
                core.WebMessageReceived+=(_,e)=>{
                    if(e.Source!="https://switch.invalid/index.html")return;
                    try{using var doc=JsonDocument.Parse(e.WebMessageAsJson);Receive(doc.RootElement);}
                    catch(Exception ex){Log(ex.Message);Post(new{type="error",text="Check channel and playback files"});}
                };
                await Shield.Attach(core,home,"https://switch.invalid/index.html");
                if(IsDisposed)return;
                core.Navigate("https://switch.invalid/index.html");
                timer.Start();
            }catch(Exception ex){MessageBox.Show("Switch could not initialize. Check WebView2 and the ui folder.\n"+ex.Message);Close();}
        };
    }
    void Post(object data){if(!IsDisposed)ui.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(data));}
    void Log(string text){if(Test)File.AppendAllText(Path.Combine(AppContext.BaseDirectory,"test.log"),DateTime.Now.ToString("T")+" "+text+Environment.NewLine);}
    async Task CheckSaved(string name,string platform,string id){
        var token=lifetime.Token;
        SourceFinder.SavedStatus result=new();
        try{
            await statusSlots.WaitAsync(token);
            try{result=await SourceFinder.CheckSaved(platform,id,token);}
            finally{statusSlots.Release();}
        }catch(OperationCanceledException) when(token.IsCancellationRequested){return;}
        catch(Exception ex){Log("Status check "+ex.GetType().Name);}
        if(!token.IsCancellationRequested)Post(new{type="savedStatus",name,state=result.State,url=result.Avatar});
    }
    void Receive(JsonElement m){
        string S(string key)=>m.GetProperty(key).GetString()!;
        switch(S("type")){
            case "savedStatus":
                var platform=S("platform");
                var channelId=S("id");
                if(platforms.Contains(platform) && Regex.IsMatch(channelId,platform switch{
                    "YouTube"=>SourceFinder.YouTubePattern,
                    "Kick"=>@"^[a-zA-Z0-9_-]{1,50}$",_=>@"^[a-zA-Z0-9_]{1,25}$"}))
                    _=CheckSaved(S("name"),platform,channelId);
                break;
            case "ready":
                frameReady=true;
                lastMaximized=null;
                SyncFrame();
                Log("UI ready");
                if(Test)Post(new{type="test",offline=Fixture,channel=args.Length>1?args[1]:"hasanabi"});
                break;
            case "bounds":
                int N(string key)=>(int)Math.Round(m.GetProperty(key).GetDouble());
                video.Bounds=new Rectangle(ui.Left+N("x"),ui.Top+N("y"),N("w"),N("h"));
                video.Visible=current>=0 && N("w")>0;break;
            case "play":
                var selected=S("source");
                if(!platforms.Contains(selected))return;
                var links=new Dictionary<string,string>();
                foreach(var p in platforms){
                    string id=S(p);
                    if(id.Length>0 && !Regex.IsMatch(id,p switch{
                        "YouTube"=>SourceFinder.YouTubePattern,
                        "Kick"=>@"^[a-zA-Z0-9_-]{1,50}$",_=>@"^[a-zA-Z0-9_]{1,25}$"}))return;
                    links[p]=id;
                }
                if(links[selected]=="")return;
                Stop(keepChannel:selected=="Twitch"?links["Twitch"]:"");
                session=m.GetProperty("session").GetInt32();
                foreach(var pair in links)ids[pair.Key]=pair.Value;
                primary=selected;
                warm=m.GetProperty("warm").GetBoolean();
                quality=S("quality") switch{
                    "720"=>"720p60,720p30,720p,480p30,480p,best",
                    "480"=>"480p30,480p,360p30,360p,worst",
                    "360"=>"360p30,360p,worst",_=>"best"};
                begin=Now;attempt=0;sawBackup=false;availability="";
                linked=ids["YouTube"]!="" || ids["Kick"]!="";
                Launch(0);
                if(primary=="Twitch" && warm)Launch(1);
                if(ids["Twitch"]!="" && !Fixture){
                    discovery=new();
                    _=Discover(links,discovery.Token);
                }
                break;
            case "dropsMode":
                autoDrops=m.GetProperty("enabled").GetBoolean();
                attempted=false;
                if(autoDrops)TryBackground();
                else if(companion?.Automatic==true)CloseCompanion();
                break;
            case "twitch":OpenTwitch(m);break;
            case "stop":Stop();break;
            case "audio":
                settings.Audio(Math.Clamp(m.GetProperty("gain").GetInt32(),-32,32),m.GetProperty("mono").GetBoolean(),m.GetProperty("normalize").GetBoolean(),feeds);
                break;
            case "subtitle":
                var note=settings.Subtitle(this,S("action"),m.TryGetProperty("delay",out var d)?d.GetDouble():0,feeds);
                var action=S("action");
                Post(new{type="subtitle",action,text=note,opened=action=="open" && note is not ("Choose an SRT or VTT file" or "Selection cancelled")});break;
            case "pause":
                paused=!paused;
                if(paused && companion?.Behind==true){CloseCompanion();attempted=false;}
                else if(!paused)TryBackground();
                foreach(var f in feeds)f?.Send("set_property","pause",paused);
                break;
            case "volume":volume=Math.Clamp(m.GetProperty("value").GetInt32(),0,100);
                if(current>=0)feeds[current]?.Send("set_property","volume",volume);break;
            case "window":WindowCommand(S("action"));break;
            case "frameColor":BackColor=m.GetProperty("black").GetBoolean()?Color.Black:Color.FromArgb(24,24,31);break;
            case "full":ToggleFullscreen();break;
            case "pin": TopMost=m.GetProperty("value").GetBoolean();break;
            case "log":
                Log(S("text"));
                if(Test && args[0]=="--sources-test"){
                    foreach(var p in new[]{"YouTube","Kick"})if(S("text").StartsWith(p+" indicator "))checkedSources.Add(p);
                }
                break;
        }
    }
    async Task Discover(Dictionary<string,string> saved,CancellationToken token){
        try{
            await SourceFinder.Watch(saved["Twitch"],saved,result=>{
                if(token.IsCancellationRequested)return;
                Log("Source "+result);
                Post(new{type="source",session,platform=result.Platform,id=result.Id,state=result.State,origin=result.Origin,name=result.Name});
                if(primary!="Twitch" || saved[result.Platform]!="" || result.State=="unknown")return;
                ids[result.Platform]=result.State=="live" && result.Origin=="profile"?result.Id:"";
                linked=ids["Kick"]!="" || ids["YouTube"]!="";
            },token);
        }catch(OperationCanceledException) when(token.IsCancellationRequested){}
        catch(Exception ex){Log("Discovery failed "+ex.GetType().Name);}
    }
    void Launch(int i){
        if(feeds[i]!=null || !recovery[i].CanLaunch(Now))return;
        string p=primary;
        if(i==2){
            var options=new[]{"Kick","YouTube"}.Where(k=>ids[k]!="").ToArray();
            if(options.Length>0)p=options[attempt++%options.Length];
        }
        var fixture=Fixture?Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","cache",i==0?"pattern.ts":"backup.ts")):null;
        feeds[i]=new Feed(tools,surfaces[i],p,ids[p],i==0?quality:"480p30,480p,360p30,360p,worst",i,fixture,!Fixture||args[0]!="--end-test"||i!=0);
        Log("Starting "+p+" "+i);
    }
    void Drop(int i){
        if(i==current){video.Visible=false;current=-1;}
        feeds[i]?.Dispose();feeds[i]=null;
    }
    void Stop(string keepChannel=""){
        if(keepChannel=="" || companion?.Channel!=keepChannel)CloseCompanion();
        attempted=false;
        discovery?.Cancel();
        discovery?.Dispose();
        discovery=null;
        for(int i=0;i<3;i++)Drop(i);
        foreach(var budget in recovery)budget.Reset();
        settings.ClearSubtitles();
        primary=previous="";stable=0;paused=false;
    }
    void Finish(string message){
        Stop();
        Log(message);
        Post(new{type="ended",session,text=message});
        if(Test){
            if(args[0] is "--end-test" or "--offline-test")_=VerifyIdle();
            else {Log("FAIL unexpected end");Close();}
        }
    }
    async Task VerifyIdle(){
        await Task.Delay(7000);
        if(IsDisposed)return;
        var canRetry=await ui.CoreWebView2.ExecuteScriptAsync("!$('retry').hidden && !active && !paused");
        Log(primary=="" && feeds.All(f=>f==null) && discovery==null && canRetry=="true"?"PASS idle":"FAIL still active");
        Close();
    }
    void MaintainFeeds(long now){
        for(int i=0;i<feeds.Length;i++){
            var f=feeds[i];
            if(f==null)continue;
            if(i==0 && (f.Offline || f.Completed)){
                Finish(f.Offline?"Offline or unavailable":"Stream ended");
                return;
            }
            if(!f.Ended && !recovery[i].TimedOut(now,f.Ready,f.Filtering,paused))continue;
            if(i==0 && f.Filtering){Finish("Stream stopped responding");return;}
            Drop(i);
            recovery[i].Failed(now);
            Log($"Feed {i} failed ({recovery[i].Failures})");
            if(i==0 && recovery[0].Failures>2){Finish("Connection lost");return;}
        }
        if(paused)return;
        if(feeds[0]==null)Launch(0);
        var main=feeds[0];
        if(primary!="Twitch" || !warm || main==null)return;
        if(main.Ready || main.Filtering)Launch(1);
        if((linked && (main.Ready || main.Filtering)) || (main.Filtering && feeds[1]?.Ready!=true))Launch(2);
    }
    void Tick(){
        if(primary=="")return;
        if(video.ContainsFocus && !ui.ContainsFocus)ui.Focus();
        MaintainFeeds(Now);
        if(primary=="")return;
        var main=feeds[0];
        if(Test && begin>0){
            if(Now-begin>55000){Log("Timeout");Close();return;}
            if(args[0]=="--sources-test" && checkedSources.Count==2 && Now-begin>8500){Log("Source check complete");Close();return;}
            if((args[0] is "--fixture-test" or "--handoff-test") && main!=null){
                if(Now-begin is >6000 and <11000)main.Observe("Filtering out segments and pausing stream output");
                if(Now-begin>=11000)main.Observe("Resuming stream output");
            }
        }
        if(paused)return;
        bool ready=main?.Ready==true;
        if(!ready)stable=0;else if(stable==0)stable=Now;
        var available=string.Join(",",feeds.Where(f=>f?.Ready==true).Select(f=>f!.Platform).Distinct());
        if(availability!=available){
            Post(new{type="available",session,sources=available.Split(',')});
            availability=available;
        }
        int next=Array.FindIndex(feeds,f=>f?.Ready==true);
        if(next==0 && current>0 && feeds[current]?.Ready==true && Now-stable<1300)next=current;
        if(next>=0 && next!=current){
            if(current>=0)feeds[current]?.Send("set_property","volume",0);
            current=next;
            if(current>0)sawBackup=true;
            surfaces[next].Visible=true;
            surfaces[next].BringToFront();
            for(int i=0;i<surfaces.Length;i++)if(i!=next)surfaces[i].Visible=false;
            video.BringToFront();video.Visible=video.Width>0;
            if(companion is {Automatic:true,Behind:false})companion.BringToFront();
            TryBackground();
            settings.Apply(feeds[next]!);
            feeds[next]?.Send("set_property","volume",volume);
            Log("Playing "+next+" "+video.Bounds);
            if(Test && args[0]=="--fixture-test") _=CheckSurface(next);
            if(Test && args[0]=="--controls-test" && next==0)_=CheckControls();

        }
        if(!linked && ready && current==0 && feeds[2]!=null && Now-stable>4000)Drop(2);
        var active=current>=0?feeds[current]:null;
        string status=active?.Ready==true ? (current==0?"Live":active.Platform=="Twitch"?"Backup":"Simulcast")+" · "+active.Platform+" "+active.Quality :
            feeds.Any(f=>f?.Filtering==true)?"Ad break · waiting for a clean feed":
            main==null?$"Reconnecting in {Math.Max(1,(recovery[0].RetryAt-Now+999)/1000)}s":
            current>=0?"Reconnecting…":"Connecting to "+primary+"…";
        if(previous!=status){
            previous=status;
            Post(new{type="status",session,text=status,live=active?.Ready==true});
            Log(status);
        }
        if(Test && current==0 && ready && Now-stable>3000 && (args[0]=="--live-test" || ((args[0] is "--fixture-test" or "--handoff-test") && sawBackup && Now-begin>14500))){
            Log("PASS");Close();return;
        }
    }
    async Task CheckSurface(int slot){
        try{
            await Task.Delay(450);
            if(current!=slot || !video.Visible)return;
            var path=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","cache",Guid.NewGuid()+".png"));
            feeds[slot]?.Send("screenshot-to-file",path,"window");
            for(int i=0;i<15 && !File.Exists(path);i++)await Task.Delay(75);
            await Task.Delay(180);
            using var pixels=new Bitmap(path);
            int saturated=0;
            for(int x=0;x<50;x++)for(int y=0;y<30;y++)
                if(pixels.GetPixel(x*pixels.Width/50,y*pixels.Height/30).GetSaturation()>0.65)saturated++;
            Log($"Rendered {slot} {pixels.Width}x{pixels.Height} colored samples {saturated}/1500");
            if(saturated>500 && pixels.Width==video.Width)Log("Verified pattern "+slot);
        }catch(Exception ex){Log(ex.Message);}
    }
}
