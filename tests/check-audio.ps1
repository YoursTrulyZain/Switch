# Compile the production settings against a recording stand-in for the mpv pipe.
# Render only to local WAV files, never to a sound device.
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)
$dir = New-Item -ItemType Directory -Force cache/audio-check
@'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0-windows</TargetFramework>
    <UseWindowsForms>true</UseWindowsForms>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
  <ItemGroup><Compile Include="../../src/PlaybackSettings.cs" /></ItemGroup>
</Project>
'@ | Set-Content "$dir/Check.csproj"
@'
using Switch;
using System.Diagnostics;

var dir=Path.GetFullPath("cache/audio-check");
var mpv=Path.GetFullPath("Switch/deps/mpv.exe");
var source=Path.Combine(dir,"source.wav");
static void Check(bool condition, string test) {
    if (!condition) throw new Exception("FAIL "+test);
    Console.WriteLine("PASS "+test);
}
using (var file=new BinaryWriter(File.Create(source))){
    const int count=48000*2;
    file.Write("RIFF"u8); file.Write(36+count*4); file.Write("WAVEfmt "u8);
    file.Write(16); file.Write((short)1); file.Write((short)2); file.Write(48000);
    file.Write(48000*4); file.Write((short)4); file.Write((short)16);
    file.Write("data"u8); file.Write(count*4);
    for(int i=0;i<count;i++){
        file.Write((short)(1200*Math.Sin(440*2*Math.PI*i/48000)));
        file.Write((short)(800*Math.Sin(660*2*Math.PI*i/48000)));
    }
}
(double rms, int peak, int difference) Render(int db,bool mono=false,bool normalize=false) {
    var output=Path.Combine(dir,$"output-{db}-{mono}-{normalize}.wav");
    var info=new ProcessStartInfo(mpv){UseShellExecute=false,CreateNoWindow=true};
    foreach(var arg in PlaybackSettings.PlayerArgs)info.ArgumentList.Add(arg);
    foreach(var arg in new[]{"--player-operation-mode=cplayer","--idle=no","--no-config","--no-terminal","--keep-open=no","--no-video","--force-window=no","--ao=pcm","--ao-pcm-file="+output,"--audio-format=s16","--af="+PlaybackSettings.Filters(db,mono,normalize),source})
        info.ArgumentList.Add(arg);
    using var player=Process.Start(info)!;
    if(!player.WaitForExit(10000)){player.Kill(true);throw new Exception("Audio rendering timeout");}
    if(player.ExitCode!=0)throw new Exception("mpv rejected the audio settings");
    var bytes=File.ReadAllBytes(output).AsSpan();
    var start=bytes.IndexOf("data"u8)+8;
    if(start<8 || bytes.Length<320000)throw new Exception("Incomplete PCM output");
    double energy=0;
    int peak=0,difference=0;
    for(int pos=start;pos+3<bytes.Length;pos+=4){
        int left=BitConverter.ToInt16(bytes[pos..]),right=BitConverter.ToInt16(bytes[(pos+2)..]);
        energy+=(double)left*left+right*right;
        peak=Math.Max(peak,Math.Max(Math.Abs(left),Math.Abs(right)));
        difference=Math.Max(difference,Math.Abs(left-right));
    }
    return (Math.Sqrt(energy*2/(bytes.Length-start)),peak,difference);
}
var original=Render(0);
Check(Math.Abs(20*Math.Log10(Render(6).rms/original.rms)-6)<.2,"+6 dB gain");
Check(Math.Abs(20*Math.Log10(Render(-32).rms/original.rms)+32)<.3,"-32 dB attenuation");
Check(Render(32).peak is >28000 and <29600,"+32 dB limiter near -1 dBFS");
Check(Render(0,true).difference<=2 && original.difference>1000,"mono downmix");
Check(Render(0,false,true).rms>original.rms*1.5,"normalization boosts quiet audio");
Check(Render(32,true,true).peak is >28000 and <29600,"combined settings limiter");
var settings=new PlaybackSettings();
var primary=new Feed();
var backup=new Feed();
settings.Apply(primary);
settings.Audio(100,true,true,[primary,null,backup]);
settings.Apply(backup);
Check(primary.Commands.Any(c=>c[0].Equals("af") && c[2].Equals(PlaybackSettings.Filters(32,true,true))) &&
      backup.Commands.Any(c=>c[0].Equals("af") && c[2].Equals(PlaybackSettings.Filters(32,true,true))),"gain clamp and backup handoff");
settings.Audio(0,false,false,[primary,backup]);
Check(backup.Commands.Last()[2].Equals(""),"reset removes all filters");
settings.Subtitle(null!,"delay",0.25,[primary,backup]);
settings.Subtitle(null!,"hide",0.25,[primary,backup]);
Check(primary.Commands[^1][2].Equals(0.25) && backup.Commands[^2][2].Equals(false),"subtitle delay and visibility");
settings.ClearSubtitles();
settings.Apply(primary);
Check(primary.Commands[^1][2].Equals(0d) && primary.Commands[^2][2].Equals(true),"subtitle reset");
namespace Switch {
    sealed class Feed {
        public List<object[]> Commands {get;}=[];
        public void Send(params object[] command)=>Commands.Add(command);
    }
}
'@ | Set-Content "$dir/Program.cs"
dotnet run --project "$dir/Check.csproj"
if ($LASTEXITCODE) { throw 'Audio checks failed' }
