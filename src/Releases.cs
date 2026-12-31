using System.IO.Compression;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace Switch;

record Release(Version Version,long AssetId,long Bytes,string Hash,string[] Changes);

static class Releases {
    const string Api="https://api.github.com/repos/YoursTrulyZain/Switch/releases";
    public static readonly string App=typeof(Releases).Assembly.GetName().Name!;
    public static readonly Version Current=Version.Parse(typeof(Releases).Assembly.GetName().Version!.ToString(3));
    static string Asset=>App+"-Windows-x64.zip";

    static HttpRequestMessage Request(string suffix,bool binary=false) {
        var request=new HttpRequestMessage(HttpMethod.Get,Api+suffix);
        request.Headers.UserAgent.ParseAdd($"{App}/{Current}");
        request.Headers.Accept.ParseAdd(binary?"application/octet-stream":"application/vnd.github+json");
        return request;
    }

    static string[] Notes(string? body) {
        if(string.IsNullOrWhiteSpace(body))return [];
        var lines=body.Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
        var heading=Array.FindIndex(lines,l=>l.TrimStart('#',' ').Replace('’','\'')
            .Equals("What's new",StringComparison.OrdinalIgnoreCase));
        return lines.Skip(heading+1)
            .TakeWhile(l=>!l.StartsWith("## Installation") && !(heading>=0 && l.StartsWith("## "))
                         && !l.StartsWith("Built from ") && !l.StartsWith("SHA-256"))
            .Select(l=>l.TrimStart('#','-','*',' ').Replace("**","").Replace("`",""))
            .Take(50).ToArray();
    }

    internal static Release? Select(JsonElement releases,string app) {
        bool lab=app=="Switch.DropsLab";
        var prefix=lab?"lab-v":"v";
        Release? best=null;
        foreach(var item in releases.EnumerateArray()) {
            var tag=item.GetProperty("tag_name").GetString();
            if(item.GetProperty("draft").GetBoolean() || (!lab && item.GetProperty("prerelease").GetBoolean()) ||
                tag==null || !tag.StartsWith(prefix,StringComparison.Ordinal) ||
                !Version.TryParse(tag[prefix.Length..],out var version) ||
                version.Build<0 || version.Revision>=0 || tag!=prefix+version || version<=best?.Version)continue;
            foreach(var file in item.GetProperty("assets").EnumerateArray()) {
                if(file.GetProperty("name").GetString()!=app+"-Windows-x64.zip" ||
                   file.GetProperty("state").GetString()!="uploaded")continue;
                var digest=file.GetProperty("digest").GetString();
                var bytes=file.GetProperty("size").GetInt64();
                long id=file.GetProperty("id").GetInt64();
                if(id<=0 || bytes is <=0 or >536870912 || digest?.Length!=71 ||
                   !digest.StartsWith("sha256:",StringComparison.Ordinal) || !digest[7..].All(Uri.IsHexDigit))
                    throw new InvalidDataException("Invalid release metadata.");
                var notes=item.TryGetProperty("body",out var body)?Notes(body.GetString()):[];
                best=new(version,id,bytes,digest[7..],notes);
                break;
            }
        }
        return best;
    }

    public static async Task<Release?> Latest(HttpClient client,CancellationToken ct) {
        using var request=Request("?per_page=100");
        using var response=await client.SendAsync(request,ct);
        response.EnsureSuccessStatusCode();
        using var releases=await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct),cancellationToken:ct);
        return Select(releases.RootElement,App);
    }

    public static async Task Prepare(HttpClient client,Release release,string stage,IProgress<int> progress,CancellationToken ct) {
        Directory.CreateDirectory(stage);
        var path=Path.Combine(stage,Asset);
        using(var request=Request("/assets/"+release.AssetId,true))
        using(var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct)) {
            response.EnsureSuccessStatusCode();
            await using var stream=await response.Content.ReadAsStreamAsync(ct);
            await using var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,81920,true);
            using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer=new byte[81920];
            long total=0;
            int n,last=-1;
            while((n=await stream.ReadAsync(buffer,ct))>0) {
                total+=n;
                if(total>release.Bytes)throw new InvalidDataException();
                hash.AppendData(buffer,0,n);
                await file.WriteAsync(buffer.AsMemory(0,n),ct);
                int percent=(int)(total*100/release.Bytes);
                if(last!=percent)progress.Report(last=percent);
            }
            if(total!=release.Bytes || !Convert.ToHexString(hash.GetHashAndReset()).Equals(release.Hash,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Package checksum mismatch.");
        }
        await Task.Run(()=>Extract(path,stage,release.Version,ct),ct);
        File.Delete(path);
    }

    static void Extract(string path,string stage,Version expected,CancellationToken ct) {
        using var zip=ZipFile.OpenRead(path);
        if(zip.Entries.Count>10000 || zip.Entries.Sum(e=>e.Length)>1073741824)throw new InvalidDataException();
        foreach(var item in zip.Entries) {
            var name=item.FullName;
            if(!name.StartsWith(App+"/",StringComparison.Ordinal) || name.Contains('\\') || name.Contains(':') ||
                name.TrimEnd('/').Split('/').Any(part=>part.Length==0 || part.EndsWith('.') || part.EndsWith(' ')))
                throw new InvalidDataException("Unexpected package path.");
        }
        zip.ExtractToDirectory(stage);
        ct.ThrowIfCancellationRequested();
        var dir=Path.Combine(stage,App);
        foreach(var file in new[]{App+".exe",App+".dll",App+".runtimeconfig.json",App+".deps.json",
                                  "ui/index.html","ui/app.js","deps/mpv.exe","deps/yt-dlp.exe"})
            if(!File.Exists(Path.Combine(dir,file)))throw new InvalidDataException("Incomplete package.");
        var sources=Directory.GetDirectories(Path.Combine(dir,"deps"),"streamlink-*");
        if(sources.Length!=1 || !File.Exists(Path.Combine(sources[0],"bin","streamlink.exe")))
            throw new InvalidDataException("Missing playback helper.");
        var assembly=AssemblyName.GetAssemblyName(Path.Combine(dir,App+".dll"));
        if(assembly.Name!=App || assembly.Version?.ToString(3)!=expected.ToString())
            throw new InvalidDataException("Wrong build or release version.");
    }
}
