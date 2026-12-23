using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Text.Json;

namespace Switch;

internal record DropProgress(string State,string Detail,int? Percent=null);
internal record WatchReward(string Key,string Name,string[] Games,int Minutes,int Required);

internal sealed class RewardTracker
{
    readonly Dictionary<string,int> last=new();
    string? selected;

    internal DropProgress Compare(List<WatchReward>? inventory,string game){
        if(inventory==null)return new("unknown","Twitch inventory unavailable. Retrying automatically.");
        var matches=inventory.Where(r=>r.Games.Contains(game,StringComparer.OrdinalIgnoreCase)).ToList();
        if(matches.Count==0){
            last.Clear();
            selected=null;
            return new("none","No in-progress watch reward found for "+game+".");
        }
        var increased=matches.Where(r=>last.TryGetValue(r.Key,out var prior) && r.Minutes>prior);
        var reward=increased.FirstOrDefault(r=>r.Key==selected) ?? increased.FirstOrDefault()
            ?? matches.FirstOrDefault(r=>r.Key==selected) ?? matches.OrderBy(r=>r.Required-r.Minutes).First();
        var seen=last.TryGetValue(reward.Key,out var before);
        last.Clear();
        foreach(var r in matches)last[r.Key]=r.Minutes;
        selected=reward.Key;
        var percent=(int)(100L*reward.Minutes/reward.Required);
        var title=$"{game} · {reward.Name} · {reward.Minutes}/{reward.Required} min";
        if(reward.Minutes==reward.Required)return new("complete",title+" · Watch goal reached",100);
        if(seen && reward.Minutes>before)
            return new("gain",title+$" · +{reward.Minutes-before} min since the previous check",percent);
        return new("flat",title+(seen?" · No increase yet":" · Waiting for the next check"),percent);
    }

    // Read only the signed-in inventory page's own result. Never issue an API
    // request, inspect request headers, or persist any account data.
    static JsonElement Field(JsonElement obj,string key)=>
        obj.ValueKind==JsonValueKind.Object && obj.TryGetProperty(key,out var v)?v:default;
    static string Text(JsonElement obj,string key)=>Field(obj,key) is {ValueKind:JsonValueKind.String} v?v.GetString()!.Trim():"";
    static int Number(JsonElement obj,string key)=>Field(obj,key) is {ValueKind:JsonValueKind.Number} v && v.TryGetInt32(out var n)?n:-1;
    internal static List<WatchReward>? Parse(JsonElement root){
        if(root.ValueKind==JsonValueKind.Array){
            foreach(var part in root.EnumerateArray())if(Parse(part) is {} rewards)return rewards;
            return null;
        }
        var user=Field(Field(root,"data"),"currentUser");
        var campaigns=Field(Field(user,"inventory"),"dropCampaignsInProgress");
        if(campaigns.ValueKind!=JsonValueKind.Array)return null;
        var result=new List<WatchReward>();
        foreach(var c in campaigns.EnumerateArray()){
            var drops=Field(c,"timeBasedDrops");
            if(Text(c,"status") is "EXPIRED" or "UPCOMING" || drops.ValueKind!=JsonValueKind.Array)continue;
            var game=Field(c,"game");
            string[] names=[Text(game,"name"),Text(game,"displayName"),Text(game,"slug")];
            foreach(var d in drops.EnumerateArray()){
                var self=Field(d,"self");
                int minutes=Number(self,"currentMinutesWatched"),need=Number(d,"requiredMinutesWatched");
                if(minutes<0 || need<=0 || Text(d,"id")=="" || Field(self,"isClaimed").ValueKind==JsonValueKind.True)continue;
                string key=Text(user,"id")+"/"+Text(c,"id")+"/"+Text(d,"id")+"/"+need;
                var name=Text(d,"name");
                result.Add(new(key,name==""?Text(c,"name"):name,names,Math.Min(minutes,need),need));
            }
        }
        return result;
    }
}

internal sealed partial class TwitchWindow
{
    // One short-lived, silent inventory page in the same isolated Twitch profile.
    // Never navigate or reload the playing page, or the user's inventory window.
    async Task<List<WatchReward>?> ReadInventory(CancellationToken token){
        using var view=new WebView2{Visible=false,Size=new Size(1000,750)};
        Controls.Add(view);
        _=view.Handle;
        await view.EnsureCoreWebView2Async(site.CoreWebView2.Environment);
        token.ThrowIfCancellationRequested();
        var page=view.CoreWebView2;
        page.IsMuted=true;
        page.Settings.IsWebMessageEnabled=false;
        page.Settings.AreHostObjectsAllowed=false;
        page.Settings.IsPasswordAutosaveEnabled=false;
        page.Settings.IsGeneralAutofillEnabled=false;
        page.DownloadStarting+=(_,e)=>e.Cancel=true;
        page.PermissionRequested+=(_,e)=>e.State=CoreWebView2PermissionState.Deny;
        page.NewWindowRequested+=(_,e)=>e.Handled=true;
        var url=TwitchPages.Page("inventory","").AbsoluteUri;
        page.NavigationStarting+=(_,e)=>e.Cancel=e.Uri!=url;
        var result=new TaskCompletionSource<List<WatchReward>>(TaskCreationOptions.RunContinuationsAsynchronously);
        page.WebResourceResponseReceived+=async (_,e)=>{
            try{
                if(result.Task.IsCompleted || token.IsCancellationRequested || e.Request.Uri!="https://gql.twitch.tv/gql"
                    || e.Request.Method!="POST" || e.Response.StatusCode!=200)return;
                using var stream=await e.Response.GetContentAsync();
                if(stream==null || view.IsDisposed || token.IsCancellationRequested)return;
                // WebView2's COM stream must be read on its owning thread
                // with offset zero. Bound the buffer for unrelated page data.
                using var buffer=new MemoryStream();
                var chunk=new byte[32768];
                int count;
                while((count=stream.Read(chunk,0,chunk.Length))>0){
                    if(buffer.Length+count>4*1024*1024)return;
                    buffer.Write(chunk,0,count);
                }
                using var json=JsonDocument.Parse(buffer.GetBuffer().AsMemory(0,(int)buffer.Length));
                if(RewardTracker.Parse(json.RootElement) is {} items)result.TrySetResult(items);
            }catch(Exception){ /* Unrelated or unavailable response. The check has a deadline. */ }
        };
        page.Navigate(url);
        return await result.Task.WaitAsync(TimeSpan.FromSeconds(18),token);
    }
}
