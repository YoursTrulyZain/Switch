using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace Switch;

// Adapted from FRAME. Only WebView2 traffic passes through this extension.
internal static class Shield
{
    // Edge package from uBlockOrigin/uBOL-home. The archive includes its license.
    const string Version = "2026.1214.1444";
    const string Digest = "F7A048E07853A3E6604454F90AC7A2C9D81F6141A17795C46B9DF02581A0BD02";
    const int ProfileConflict = unchecked((int)0x8007139F);

    public static async Task EnsureWebView(WebView2 view, string folder)
    {
        // An older running Switch may already own the WebView2 browser process.
        // Keep that profile and its favorites until all windows close.
        try
        {
            var options = new CoreWebView2EnvironmentOptions { AreBrowserExtensionsEnabled = true };
            var env = await CoreWebView2Environment.CreateAsync(null, folder, options);
            await view.EnsureCoreWebView2Async(env);
        }
        catch (Exception ex) when (ex.HResult == ProfileConflict || ex.GetBaseException().HResult == ProfileConflict)
        {
            var env = await CoreWebView2Environment.CreateAsync(null, folder);
            await view.EnsureCoreWebView2Async(env);
        }
    }

    static void InstallFiles(string folder)
    {
        if (File.Exists(Path.Combine(folder,"manifest.json"))) return;
        using var archive = File.OpenRead(Path.Combine(AppContext.BaseDirectory,"uBOL.zip"));
        if (Convert.ToHexString(SHA256.HashData(archive)) != Digest)
            throw new InvalidDataException("uBlock Origin Lite package checksum failed.");
        archive.Position = 0;
        var temp = folder + "-" + Guid.NewGuid().ToString("N");
        ZipFile.ExtractToDirectory(archive,temp);
        try { Directory.Move(temp,folder); }
        catch (IOException) when (File.Exists(Path.Combine(folder,"manifest.json")))
        {
            // Another Switch window finished first.
            Directory.Delete(temp,true);
        }
    }

    public static async Task Attach(CoreWebView2 core, string profilePath, string document)
    {
        CoreWebView2BrowserExtension? blocker = null;
        var folder = Path.Combine(profilePath,"uBOL-"+Version);
        var marker = folder + ".id";
        try
        {
            var profile = core.Profile;
            var installed = await profile.GetBrowserExtensionsAsync();
            if (File.Exists(marker))
            {
                var id = await File.ReadAllTextAsync(marker);
                blocker = installed.FirstOrDefault(item => item.Id == id);
            }
            if (blocker == null)
            {
                await Task.Run(() => InstallFiles(folder));
                blocker = await profile.AddBrowserExtensionAsync(folder);
                await File.WriteAllTextAsync(marker,blocker.Id);
            }
        }
        catch (Exception error)
        {
            // A missing archive or unavailable extension must not block playback.
            System.Diagnostics.Trace.WriteLine(error);
        }

        var gate = new SemaphoreSlim(1,1);
        core.WebMessageReceived += async (_,args) =>
        {
            if (args.Source != document) return;
            using var json = JsonDocument.Parse(args.WebMessageAsJson);
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String || !type.ValueEquals("shield") ||
                !root.TryGetProperty("action", out var request) || request.ValueKind != JsonValueKind.String) return;
            var action = request.GetString();
            if (action is not ("get" or "on" or "off")) return;
            await gate.WaitAsync();
            try
            {
                if (blocker != null && action != "get")
                    await blocker.EnableAsync(action == "on");
                Reply(blocker != null,blocker?.IsEnabled ?? false);
            }
            catch (Exception error)
            {
                System.Diagnostics.Trace.WriteLine(error);
                Reply(false,false);
            }
            finally { gate.Release(); }
        };

        void Reply(bool available, bool enabled)
        {
            try { core.PostWebMessageAsJson(JsonSerializer.Serialize(new {type="shield",available,enabled})); }
            catch (InvalidOperationException) { /* The window closed during a settings change. */ }
        }
    }
}
