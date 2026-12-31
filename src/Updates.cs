using System.Net;
using System.Net.Http;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace Switch;

sealed class Updates(Form owner,CoreWebView2 core,string data,string document) {
    readonly string cache=Path.Combine(data,"UpdateCache");
    readonly HttpClient client=new(new HttpClientHandler{UseCookies=false}){Timeout=Timeout.InfiniteTimeSpan};
    readonly System.Windows.Forms.Timer timer=new(){Interval=(int)TimeSpan.FromHours(6).TotalMilliseconds};
    readonly CancellationTokenSource lifetime=new();
    bool busy;
    Release? latest;
    string? stage;
    string state="checking",message="";
    int percent;

    void Publish() {
        if(lifetime.IsCancellationRequested || owner.IsDisposed)return;
        core.PostWebMessageAsJson(JsonSerializer.Serialize(new {
            type="update",state,message,percent,current=Releases.Current.ToString(),
            latest=latest?.Version.ToString(),changes=latest?.Changes??[],busy
        }));
    }

    internal void Attach() {
        core.WebMessageReceived+=async (_,args)=>{
            if(args.Source!=document || lifetime.IsCancellationRequested)return;
            using var json=JsonDocument.Parse(args.WebMessageAsJson);
            var m=json.RootElement;
            if(m.ValueKind!=JsonValueKind.Object || !m.TryGetProperty("type",out var type) ||
                type.ValueKind!=JsonValueKind.String || !type.ValueEquals("update") ||
                !m.TryGetProperty("action",out var cmd) || cmd.ValueKind!=JsonValueKind.String)return;
            var action=cmd.GetString();
            if(action=="init"){
                Publish();
                if(!timer.Enabled){
                    timer.Start();
                    await Act("check");
                }
            }else if(action is "check" or "download" or "install"){
                // Leave the WebView2 callback before opening a modal restart prompt.
                await Task.Yield();
                await Act(action);
            }
        };
        timer.Tick+=async (_,_)=>{if(stage==null)await Act("check");};
        owner.FormClosed+=(_,_)=>{
            timer.Dispose();
            lifetime.Cancel();
            client.Dispose();
        };
        _=Task.Run(()=>{
            try {
                if(!Directory.Exists(cache))return;
                foreach(var dir in new DirectoryInfo(cache).EnumerateDirectories())
                    if(Guid.TryParseExact(dir.Name,"N",out _) && !dir.Attributes.HasFlag(FileAttributes.ReparsePoint)
                       && dir.LastWriteTimeUtc<DateTime.UtcNow.AddHours(-12))dir.Delete(true);
            } catch(IOException){} catch(UnauthorizedAccessException){}
        });
    }

    async Task Act(string action) {
        if(busy || lifetime.IsCancellationRequested)return;
        busy=true;
        try {
            message="";
            if(action=="install" && stage!=null && latest!=null){
                if(MessageBox.Show(owner,$"Close Switch, install v{latest.Version} and reopen?","Switch update",
                    MessageBoxButtons.OKCancel,MessageBoxIcon.Question)!=DialogResult.OK)return;
                state="installing";Publish();
                using(var probe=new FileStream(Path.Combine(AppContext.BaseDirectory,Path.GetRandomFileName()),
                    FileMode.CreateNew,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose)){}
                await Installer.HandOff(stage);
                owner.Close();
                return;
            }
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            if(action=="download" && latest!=null && latest.Version>Releases.Current && stage==null) {
                state="downloading";percent=0;Publish();
                timeout.CancelAfter(TimeSpan.FromMinutes(10));
                var dir=Path.Combine(cache,Guid.NewGuid().ToString("N"));
                var progress=new Progress<int>(n=>{if(state=="downloading"){percent=n;Publish();}});
                await Releases.Prepare(client,latest,dir,progress,timeout.Token);
                stage=dir;state="ready";
            }else if(action=="check" && stage==null) {
                latest=null;state="checking";Publish();
                timeout.CancelAfter(TimeSpan.FromSeconds(25));
                latest=await Releases.Latest(client,timeout.Token);
                state=latest?.Version>Releases.Current?"available":"current";
                if(latest==null)message="No release has been published for this build yet.";
            }
        }catch(Exception error){
            state="error";
            message=error switch {
                HttpRequestException {StatusCode:HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests}
                    =>"GitHub limited update requests. Try again later.",
                HttpRequestException {StatusCode:HttpStatusCode.Unauthorized or HttpStatusCode.NotFound}
                    =>"Release unavailable. Check again later.",
                HttpRequestException or OperationCanceledException=>"Couldn’t reach GitHub. Check your connection and try again.",
                UnauthorizedAccessException=>"Move Switch to a writable folder and try again.",
                IOException when action=="install"=>"Couldn’t start installation. Check folder permissions and try again.",
                InvalidDataException or JsonException or BadImageFormatException=>"The release failed verification. Nothing was installed.",
                _=>"Couldn’t complete the update. Try again later."
            };
            stage=null;latest=null;
        }finally{busy=false;Publish();}
    }
}
