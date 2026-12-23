using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;
using System.Threading.Channels;

namespace Switch;

sealed class Feed : IDisposable
{
    readonly string pipe = "switch-" + Guid.NewGuid().ToString("N");
    readonly CancellationTokenSource stop = new();
    readonly List<(Process process,bool managed)> children = [];
    readonly PlayerJob job=new();
    readonly string tools;
    readonly string sl;
    readonly object gate = new();
    readonly Channel<object[]> commands=Channel.CreateBounded<object[]>(new BoundedChannelOptions(128){
        SingleReader=true, FullMode=BoundedChannelFullMode.DropOldest
    });
    int disposed;
    long advanced;
    double position = -1;
    public volatile bool Filtering, Ended, Buffering, Offline, Completed;
    public volatile bool Paused;
    public volatile int Volume=-1;
    volatile bool sourceEnded;
    public volatile string Error = "", Quality = "";
    public readonly string Platform;
    public readonly Panel Surface;
    public bool Fresh => Environment.TickCount64 - Interlocked.Read(ref advanced) < 2300 && position >= 0;
    public bool Ready => Fresh && !Filtering && !Buffering && !Ended;
    public Feed(string tools, Panel surface, string platform, string id, string quality, int slot, string? fixture=null,bool loop=true)
    {
        this.tools = tools;
        sl = Directory.GetDirectories(tools,"streamlink-*").Single();
        Surface = surface;
        Platform = platform;
        var handle = surface.Handle.ToInt64();
        var token = stop.Token;
        _ = Task.Run(async () => {
            try {
                var url = platform switch {
                    "Kick" => "https://kick.com/"+id,
                    "YouTube" => SourceFinder.YouTubeUrl(id),
                    _ => "https://www.twitch.tv/"+id
                };
                List<string> args = ["--no-config","--player-operation-mode=cplayer","--idle=no","--no-terminal","--no-osc","--input-default-bindings=no",
                    "--input-vo-keyboard=no","--wid="+handle,"--input-ipc-server="+pipe,
                    "--d3d11-flip=no","--hwdec=auto-safe","--volume=0","--cache=yes","--cache-pause-wait=1","--demuxer-readahead-secs=10",
                    "--keep-open=no","--force-window=immediate","--audio-display=no"];
                args.AddRange(PlaybackSettings.PlayerArgs);
                args.AddRange(["--demuxer-max-bytes=32MiB","--demuxer-max-back-bytes=2MiB"]);
                if(fixture!=null) args.AddRange([loop?"--loop-file=inf":"--loop-file=no",fixture]);
                else if(platform=="YouTube") {
                    if(slot>0)args.Add("--ytdl-raw-options=match-filter=is_live");
                    args.AddRange(["--ytdl=yes","--ytdl-format="+(slot>0?"best[height<=720]/best":"bestvideo+bestaudio/best"),url]);
                }
                else args.Add("-");
                var player = Start(Path.Combine(tools,"mpv.exe"),args,true);
                _ = Listen(token);
                if(platform!="YouTube" && fixture==null){
                    List<string> fetch = ["--no-config","--stdout","--stream-timeout","150","--hls-live-edge","4","--stream-segment-threads","3"];
                    if(slot>0 && platform=="Twitch")fetch.AddRange(["--twitch-access-token-param",slot==1?"playerType=popout":"playerType=picture-by-picture"]);
                    fetch.AddRange([url,quality]);
                    var source=Start(Path.Combine(sl,"bin","streamlink.exe"),fetch,false);
                    source.ErrorDataReceived += (_,e)=> {if(e.Data!=null) Observe(e.Data);};
                    source.BeginErrorReadLine();
                    _ = Pump(source,player,token);
                }
                await player.WaitForExitAsync(token);
                Completed=position>=0 && player.ExitCode==0 && Error=="" &&
                    (fixture!=null || platform=="YouTube" || sourceEnded);
            } catch(Exception) { if(!token.IsCancellationRequested) Error="Player could not start"; }
            finally { Ended=true; Dispose(); }
        });
    }
    async Task Pump(Process src, Process dst,CancellationToken token){
        try{await src.StandardOutput.BaseStream.CopyToAsync(dst.StandardInput.BaseStream,81920,token);}
        catch(Exception){}
        finally{try{dst.StandardInput.Close();}catch(Exception){}}
    }
    Process Start(string file,List<string> args,bool player){
        var info=new ProcessStartInfo(file){WorkingDirectory=tools,UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardInput=player,RedirectStandardOutput=!player,RedirectStandardError=!player};
        info.Environment["PATH"]=tools+";"+Path.Combine(sl,"ffmpeg")+";"+Environment.GetEnvironmentVariable("PATH");
        foreach(var arg in args)info.ArgumentList.Add(arg);
        lock(gate){
            stop.Token.ThrowIfCancellationRequested();
            var p=Process.Start(info)!;
            children.Add((p,job.Attach(p)));
            return p;
        }
    }
    public void Observe(string line){
        if(line.Contains("Filtering out segments") || line.Contains("Waiting for pre-roll ads")) Filtering=true;
        if(line.Contains("Resuming stream output")) Filtering=false;
        if(line.Contains("Opening stream: ")) Quality=line.Split("Opening stream: ")[1].Split(' ')[0];
        if(line.Contains("Stream ended"))sourceEnded=true;
        if(line.Contains("No playable streams")){Error="Offline or unavailable";Offline=true;}
        else if(line.Contains("error:",StringComparison.OrdinalIgnoreCase) && Error=="")Error="Could not load stream";
    }
    async Task Listen(CancellationToken token){
        try{
            using var client=new NamedPipeClientStream(".",pipe,PipeDirection.InOut,PipeOptions.Asynchronous);
            await client.ConnectAsync(15000,token);
            using var reader=new StreamReader(client);
            _=WriteCommands(client,token);
            while(await reader.ReadLineAsync(token) is string line){
                using var json=JsonDocument.Parse(line);
                var root=json.RootElement;
                if(!root.TryGetProperty("name",out var name)||!root.TryGetProperty("data",out var data))continue;
                if(name.GetString()=="paused-for-cache")Buffering=data.ValueKind==JsonValueKind.True;
                if(name.GetString()=="pause")Paused=data.ValueKind==JsonValueKind.True;
                if(name.GetString()=="volume" && data.ValueKind==JsonValueKind.Number)Volume=(int)Math.Round(data.GetDouble());
                if(name.GetString()=="time-pos" && data.ValueKind==JsonValueKind.Number && data.GetDouble()!=position){
                    position=data.GetDouble();
                    Interlocked.Exchange(ref advanced,Environment.TickCount64);
                }
            }
        }catch(Exception){if(!token.IsCancellationRequested)Error="Lost player connection";}
    }
    async Task WriteCommands(Stream client,CancellationToken token){
        try{
            using var writer=new StreamWriter(client,leaveOpen:true){AutoFlush=true};
            await writer.WriteLineAsync("""{"command":["observe_property",1,"time-pos"]}""");
            await writer.WriteLineAsync("""{"command":["observe_property",2,"paused-for-cache"]}""");
            await writer.WriteLineAsync("""{"command":["observe_property",3,"pause"]}""");
            await writer.WriteLineAsync("""{"command":["observe_property",4,"volume"]}""");
            await foreach(var command in commands.Reader.ReadAllAsync(token))
                await writer.WriteLineAsync(JsonSerializer.Serialize(new{command}).AsMemory(),token);
        }catch(Exception){if(!token.IsCancellationRequested)Error="Lost player connection";}
    }
    public void Send(params object[] command)=>commands.Writer.TryWrite(command);
    public void Dispose(){
        if(Interlocked.Exchange(ref disposed,1)!=0)return;
        commands.Writer.TryComplete();
        stop.Cancel();
        lock(gate){
            job.Dispose();
            foreach(var (child,managed) in children){
                try{if(!managed&&!child.HasExited)child.Kill(true);}catch(Exception){}
                child.Dispose();
            }
            children.Clear();
        }
    }
}
