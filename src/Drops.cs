using System.Text.Json;
namespace Switch;

sealed partial class Window
{
    TwitchWindow? account,companion;
    bool autoDrops,attempted;
    bool? signedIn;
    internal string DropsStatus {get;private set;}="";
    void ReportDrops(string text){
        DropsStatus=text;
        if(!lifetime.IsCancellationRequested)
            Post(new{type="companion",open=companion!=null,text,playing=companion?.Playing??false,progress=companion?.Progress});
    }
    void SessionChanged(bool signed){
        signedIn=signed;
        if(signed){
            if(companion==null){
                ReportDrops("Signed in on Twitch");
                TryBackground();
            }
        }else{
            if(companion?.Automatic==true)CloseCompanion();
            attempted=false;
            if(companion==null)ReportDrops("Sign in on Twitch to start automatically.");
        }
    }
    void TryBackground(){
        if(!autoDrops || primary!="Twitch" || paused || current<0 || attempted ||
           companion!=null || signedIn==false || lifetime.IsCancellationRequested ||
           !Directory.Exists(Path.Combine(home,"TwitchAccount")))return;
        attempted=true;
        try{ShowTwitch(ids["Twitch"],"watch",true);}
        catch(Exception){
            CloseCompanion();
            ReportDrops("Background player unavailable. Open Twitch manually.");
        }
    }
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
    void ShowTwitch(string channel,string action,bool background=false){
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
                existing.Reveal();
                return;
            }
            existing.Close();
        }
        var window=new TwitchWindow(home,channel,action,next=>ShowTwitch(channel,next));
        window.SessionChanged+=SessionChanged;
        if(!player){
            account=window;
            window.FormClosed+=(_,_)=>{
                account=null;
                if(signedIn!=true && !lifetime.IsCancellationRequested){
                    // Closing immediately after login can precede a new navigation bar.
                    signedIn=null;
                    attempted=false;
                    TryBackground();
                }
            };
            window.Show(this);
            return;
        }
        companion=window;
        window.PlaybackChanged+=ReportDrops;
        window.FormClosed+=(_,_)=>{
            companion=null;
            ReportDrops(window.CloseReason);
        };
        if(background){
            ReportDrops(signedIn==true?"Starting background player…":"Checking Twitch sign-in…");
            window.StartBehind(this,signedIn!=true);
            return;
        }
        ReportDrops("Twitch companion open");
        var mainScreen=Screen.FromControl(this);
        var area=(Screen.AllScreens.FirstOrDefault(s=>s.DeviceName!=mainScreen.DeviceName)??mainScreen).WorkingArea;
        window.StartPosition=FormStartPosition.Manual;
        window.Size=new Size(Math.Min(window.Width,area.Width),Math.Min(window.Height,area.Height));
        window.Location=new Point(area.Right-window.Width,area.Top);
        window.Show();
    }
}
