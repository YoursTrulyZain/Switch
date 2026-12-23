using Switch;
using System.Text.Json;
static string State(string json){
 using var doc=JsonDocument.Parse(json);
 return SourceFinder.ParseStatus(doc.RootElement).State;
}
Check(State("""{"data":{"user":{"stream":{"type":"live"}}}}""")=="live");
Check(State("""[{"data":{"user":{"stream":null}}}]""")=="offline");
Check(State("""{"data":{}}""")=="unknown");
Check(State("""{"errors":[{}],"data":{"user":{"stream":null}}}""")=="unknown");
if(args.Contains("--saved")){
 await Task.WhenAll(new[]{"lofigirl","shroud","eslcs","ninja"}.Select(async login=>{
  Console.WriteLine(login+" "+await SourceFinder.CheckSaved("Twitch",login,default));
 }));
}
static void Check(bool ok){if(!ok)throw new Exception("Check failed");}
var recovery=new Recovery();
Check(!recovery.TimedOut(0,false,false,false));
Check(!recovery.TimedOut(29000,true,false,false));
Check(!recovery.TimedOut(31000,false,false,false)); // stall time, not total session age
Check(recovery.TimedOut(61000,false,false,false));
recovery.Failed(61000);
Check(!recovery.CanLaunch(65999)&&recovery.CanLaunch(66000));
recovery.Failed(66000);
Check(!recovery.CanLaunch(80999)&&recovery.CanLaunch(81000));
recovery.Failed(81000);
Check(!recovery.CanLaunch(10000000));
recovery.Reset();
Check(!recovery.TimedOut(0,false,true,false));
Check(!recovery.TimedOut(60000,false,true,false));
Check(recovery.TimedOut(240000,false,true,false));
Check(!recovery.TimedOut(500000,false,false,true));
Console.WriteLine("Recovery tests passed");
Check(SourceFinder.ParseLink("https://kick.com/Other_Name")==("Kick","other_name"));
Check(SourceFinder.ParseLink("https://www.youtube.com/@Other/videos")==("YouTube","@Other"));
Check(SourceFinder.ParseLink("https://www.youtube.com/Other")==("YouTube","legacy/Other"));
Check(SourceFinder.ParseLink("https://kick.com.example.org/fake")==null);
Check(SourceFinder.ParseLink("https://youtube.com/watch?v=abcdef")==null);
Check(SourceFinder.YouTubeStatus("ytInitialPlayerResponse = {\"videoDetails\":{\"isLive\":true},\"playabilityStatus\":{\"status\":\"OK\"}};","@x","profile").State=="live");
Check(SourceFinder.YouTubeStatus("ytInitialPlayerResponse = {\"videoDetails\":{\"isLiveContent\":true},\"playabilityStatus\":{\"status\":\"OK\"}};","@x","profile").State=="offline");
Check(SourceFinder.YouTubeStatus("blocked","@x","saved").State=="unknown");
Console.WriteLine("Discovery tests passed");
if(args.Contains("--portraits")){
 using var limit=new CancellationTokenSource(30000);
 await Task.WhenAll(new[]{"shroud","eslcs","lofigirl"}.Select(async login=>{
  var p=await SourceFinder.Profile(login,limit.Token);
  Console.WriteLine(login+" "+p.Avatar);
 }));
}
if(args.Contains("--network")){
 await Task.WhenAll(new[]{"lacy","shroud","xqc","eslcs","lofigirl"}.Select(async login=>{
  var cancel=new CancellationTokenSource(28000);
  int count=0;
  try{await SourceFinder.Watch(login,new(){{"YouTube",""},{"Kick",""}},result=>{
   Console.WriteLine(login+" "+result);
   if(Interlocked.Increment(ref count)==2)cancel.Cancel();
  },cancel.Token);}catch(OperationCanceledException){}
 }));
}
