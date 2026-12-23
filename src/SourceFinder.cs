using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Switch;

internal static class SourceFinder
{
    internal record Result(string Platform,string Id,string State,string Origin,string Name="");
    static readonly HttpClient http = new(new HttpClientHandler {
        AutomaticDecompression=DecompressionMethods.All, UseCookies=false, AllowAutoRedirect=false
    }) { Timeout=TimeSpan.FromSeconds(12), MaxResponseContentBufferSize=8_000_000 };
    static SourceFinder(){
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/135.0.0.0 Safari/537.36");
        http.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en-US");
    }
    internal const string YouTubePattern=@"^(@[\w.-]{1,60}|[a-zA-Z0-9_-]{11}|channel/UC[\w-]{22}|(user|c|legacy)/[\w.-]{1,80})$";
    internal static string YouTubeUrl(string id) => "https://www.youtube.com/"+(
        id.StartsWith("legacy/") ? id[7..]+"/live" :
        id.StartsWith('@') || id.Contains('/') ? id+"/live" : "watch?v="+id);

    // Keep profile parsing separate from network requests. Never fetch arbitrary profile URLs.
    internal static (string Platform,string Id)? ParseLink(string value){
        if(!Uri.TryCreate(value,UriKind.Absolute,out var url) || url.Scheme is not ("https" or "http"))return null;
        var path=Uri.UnescapeDataString(url.AbsolutePath.Trim('/'));
        var parts=path.Split('/');
        var first=parts[0];
        if(url.Host is "kick.com" or "www.kick.com"){
            if(Regex.IsMatch(first,@"^[a-zA-Z0-9_-]{1,50}$") && first is not ("categories" or "browse" or "video" or "clips"))
                return ("Kick",first.ToLowerInvariant());
        }
        if(url.Host is not ("youtube.com" or "www.youtube.com" or "m.youtube.com"))return null;
        var id=first switch {
            "watch" or "live" or "shorts" or "playlist" or "redirect" or "feed" => "",
            "channel" or "c" or "user" when parts.Length>1 => first+"/"+parts[1],
            _ when first.StartsWith('@') => first,
            _ => "legacy/"+first
        };
        return Regex.IsMatch(id,YouTubePattern) && !id.Contains("..") ? ("YouTube",id) : null;
    }
    internal record TwitchProfile(Dictionary<string,string> Links,string Avatar="");
    internal record SavedStatus(string State="unknown",string Avatar="");
    internal static SavedStatus ParseStatus(JsonElement root){
        if(root.ValueKind==JsonValueKind.Array && root.GetArrayLength()>0)root=root[0];
        if(root.ValueKind!=JsonValueKind.Object || root.TryGetProperty("errors",out _) ||
           !root.TryGetProperty("data",out var data) || data.ValueKind!=JsonValueKind.Object ||
           !data.TryGetProperty("user",out var user) || user.ValueKind!=JsonValueKind.Object)return new();
        string avatar=AvatarUrl(user);
        if(!user.TryGetProperty("stream",out var stream))return new("unknown",avatar);
        if(stream.ValueKind==JsonValueKind.Null)return new("offline",avatar);
        if(stream.ValueKind!=JsonValueKind.Object || !stream.TryGetProperty("type",out var type))return new("unknown",avatar);
        return new(type.GetString()=="live"?"live":"offline",avatar);
    }
    static string AvatarUrl(JsonElement user){
        var value=user.TryGetProperty("profileImageURL",out var image)?image.GetString():null;
        return Uri.TryCreate(value,UriKind.Absolute,out var uri) && uri.Scheme=="https" &&
            uri.Host=="static-cdn.jtvnw.net"?value:"";
    }
    internal static async Task<SavedStatus> CheckSaved(string platform,string id,CancellationToken token){
        if(platform!="Twitch"){
            var result=await Probe(platform,id,"saved",token);
            return new(result.State);
        }
        var query=new {
            operationName="StreamMetadata",
            variables=new {channelLogin=id,includeIsDJ=true},
            extensions=new {persistedQuery=new {version=1,sha256Hash="b57f9b910f8cd1a4659d894fe7550ccc81ec9052c01e438b290fd66a040b9b93"}}
        };
        for(int attempt=0;attempt<2;attempt++){
            using var json=await TwitchQuery(query,attempt==1,token);
            var status=ParseStatus(json.RootElement);
            if(status.State!="unknown" || attempt==1)return status;
        }
        return new();
    }
    static async Task<JsonDocument> TwitchQuery(object query,bool batch,CancellationToken token){
        using var req=new HttpRequestMessage(HttpMethod.Post,"https://gql.twitch.tv/gql");
        req.Headers.Add("Client-ID","kimne78kx3ncx6brgo4mv6wki5h1ko");
        var body=JsonSerializer.Serialize<object>(batch?new[]{query}:query,new JsonSerializerOptions{WriteIndented=true});
        req.Content=new StringContent(body,System.Text.Encoding.UTF8,"application/json");
        using var response=await http.SendAsync(req,token);
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
    }
    internal static async Task<TwitchProfile> Profile(string login,CancellationToken token,bool batch=false){
        var found=new Dictionary<string,string>();
        var query=new {
            operationName="ChannelRoot_AboutPanel",
            variables=new {channelLogin=login,skipSchedule=true,includeIsDJ=true},
            extensions=new {persistedQuery=new {version=1,sha256Hash="0df42c4d26990ec1216d0b815c92cc4a4a806e25b352b66ac1dd91d5a1d59b80"}}
        };
        using var json=await TwitchQuery(query,batch,token);
        var root=json.RootElement.ValueKind==JsonValueKind.Array?json.RootElement[0]:json.RootElement;
        if(!root.TryGetProperty("data",out var data) || !data.TryGetProperty("user",out var user)){
            if(!batch)return await Profile(login,token,true);
            return new(found);
        }
        if(user.ValueKind!=JsonValueKind.Object) return new(found);
        if(user.TryGetProperty("channel",out var channel) && channel.ValueKind==JsonValueKind.Object &&
           channel.TryGetProperty("socialMedias",out var socials) && socials.ValueKind==JsonValueKind.Array){
            foreach(var item in socials.EnumerateArray())
                if(item.TryGetProperty("url",out var url) && ParseLink(url.GetString()??"") is {} link)
                    found.TryAdd(link.Platform,link.Id);
        }
        return new(found,AvatarUrl(user));
    }
    internal static Result YouTubeStatus(string html,string id,string origin){
        var name=WebUtility.HtmlDecode(Regex.Match(html,@"<title>([^<]{1,250})</title>").Groups[1].Value).Replace(" - YouTube","");
        var canonical=Regex.Match(html,"<link rel=\"canonical\" href=\"https://www.youtube.com/([^\"]+)\"").Groups[1].Value;
        var state="unknown";
        if(canonical.StartsWith("channel/"))state="offline";
        const string prefix="ytInitialPlayerResponse = ";
        int start=html.IndexOf(prefix,StringComparison.Ordinal);
        if(start>=0){
            var reader=new Utf8JsonReader(System.Text.Encoding.UTF8.GetBytes(html[(start+prefix.Length)..]));
            using var doc=JsonDocument.ParseValue(ref reader);
            var root=doc.RootElement;
            if(root.TryGetProperty("videoDetails",out var video)){
                if(video.TryGetProperty("author",out var author))name=author.GetString()??name;
                if(root.GetProperty("playabilityStatus").GetProperty("status").GetString()=="OK")
                    state=video.TryGetProperty("isLive",out var live) && live.ValueKind==JsonValueKind.True?"live":"offline";
                else if(video.TryGetProperty("isUpcoming",out _))state="offline";
            }
        }
        return new("YouTube",id,state,origin,name);
    }
    internal static async Task<Result> Probe(string platform,string id,string origin,CancellationToken token){
        try{
            var url=platform=="Kick"?"https://kick.com/api/v2/channels/"+id:YouTubeUrl(id);
            using var response=await http.GetAsync(url,token);
            if(response.StatusCode==HttpStatusCode.NotFound)return new(platform,id,"missing",origin);
            response.EnsureSuccessStatusCode();
            var body=await response.Content.ReadAsStringAsync(token);
            if(platform=="YouTube")return YouTubeStatus(body,id,origin);
            using var data=JsonDocument.Parse(body);
            var channel=data.RootElement;
            var stream=channel.GetProperty("livestream");
            var state=stream.ValueKind==JsonValueKind.Null?"offline":
                stream.TryGetProperty("is_live",out var live) && live.ValueKind==JsonValueKind.True?"live":"unknown";
            return new(platform,id,state,origin,channel.GetProperty("slug").GetString()??id);
        }catch(Exception) when(!token.IsCancellationRequested){return new(platform,id,"unknown",origin);}
    }
    internal static async Task Watch(string login,Dictionary<string,string> saved,Action<Result> update,CancellationToken token){
        var profile=new Dictionary<string,string>();
        for(int pass=0;!token.IsCancellationRequested;pass++){
            if(pass%10==0 && (saved["YouTube"]=="" || saved["Kick"]=="")){
                try{profile=(await Profile(login,token)).Links;}
                catch(Exception) when(!token.IsCancellationRequested){/* Keep the last profile on transient lookup failure. */}
            }
            await Task.WhenAll(new[]{"YouTube","Kick"}.Select(async platform=>{
                string id=saved[platform], origin="saved";
                if(id==""){
                    if(profile.TryGetValue(platform,out var linked)){id=linked;origin="profile";}
                    else{id=platform=="Kick"?login:"@"+login;origin="candidate";}
                }
                var result=await Probe(platform,id,origin,token);
                if(!token.IsCancellationRequested)update(result);
            }));
            await Task.Delay(TimeSpan.FromSeconds(90),token);
        }
    }
}
