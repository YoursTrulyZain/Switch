using System.Diagnostics;

namespace Switch;

static class Installer {
    static Process Launch(string folder,params string[] args) {
        var start=new ProcessStartInfo(Path.Combine(folder,Releases.App+".exe")) {
            WorkingDirectory=folder,UseShellExecute=false
        };
        foreach(var arg in args)start.ArgumentList.Add(arg);
        return Process.Start(start)??throw new IOException();
    }

    // The staged executable signals that it has opened the parent process
    // before we allow the current player to close.
    public static async Task HandOff(string stage) {
        var name=Guid.NewGuid().ToString("N");
        using var ready=new EventWaitHandle(false,EventResetMode.ManualReset,name);
        using var helper=Launch(Path.Combine(stage,Releases.App),"--apply-update",Environment.ProcessId.ToString(),name);
        if(!await Task.Run(()=>ready.WaitOne(15000)))throw new IOException("Installer did not start.");
    }

    public static void Run(string pid,string handshake) {
        try {
            if(!Guid.TryParseExact(handshake,"N",out _) || !int.TryParse(pid,out var id))return;
            using var parent=Process.GetProcessById(id);
            var target=parent.MainModule!.FileName;
            if(!Path.GetFileName(target).Equals(Releases.App+".exe",StringComparison.OrdinalIgnoreCase) ||
               target.Equals(Environment.ProcessPath,StringComparison.OrdinalIgnoreCase))return;
            var folder=Path.GetDirectoryName(target)!;
            using var ready=EventWaitHandle.OpenExisting(handshake);
            ready.Set();
            if(!parent.WaitForExit(30000))throw new IOException("Player is still running.");
            Replace(AppContext.BaseDirectory,folder,()=>{
                using var app=Launch(folder);
                if(app.WaitForExit(1800))throw new IOException("Startup failed.");
            });
        } catch(Exception e) {
            MessageBox.Show("Switch could not finish updating. Close other copies of the player and try again.\n\n"+e.Message,
                "Switch update",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
    }

    // Move only files supplied by the package. Never replace the containing
    // folder, the WebView profiles, or the user's unrelated files.
    internal static void Replace(string source,string target,Action restart) {
        var backup=Path.Combine(target,".switch-backup-"+Guid.NewGuid().ToString("N"));
        var changes=new Stack<Action>();
        try {
            // Feed requires exactly one streamlink-* directory. Retain the
            // previous version under a nonmatching name if the version changes.
            var deps=Path.Combine(target,"deps");
            if(Directory.Exists(deps) && Directory.Exists(Path.Combine(source,"deps"))) {
                CheckDirectory(deps);
                foreach(var old in Directory.GetDirectories(deps,"streamlink-*")) {
                    if(Directory.Exists(Path.Combine(source,"deps",Path.GetFileName(old))))continue;
                    CheckDirectory(old);
                    var previous=Path.Combine(deps,"previous-"+Path.GetFileName(old)+"-"+Guid.NewGuid().ToString("N"));
                    Directory.Move(old,previous);
                    changes.Push(()=>Directory.Move(previous,old));
                }
            }
            foreach(var file in Directory.EnumerateFiles(source,"*",SearchOption.AllDirectories)){
                var relative=Path.GetRelativePath(source,file);
                var path=Path.Combine(target,relative);
                var folder=target;
                foreach(var part in Path.GetDirectoryName(relative)!.Split(Path.DirectorySeparatorChar,StringSplitOptions.RemoveEmptyEntries)){
                    folder=Path.Combine(folder,part);
                    if(!Directory.Exists(folder)){
                        var created=Directory.CreateDirectory(folder);
                        changes.Push(()=>created.Delete());
                    }
                    CheckDirectory(folder);
                }
                if(File.Exists(path)){
                    var original=Path.Combine(backup,relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(original)!);
                    File.Move(path,original);
                    changes.Push(()=>File.Move(original,path,true));
                }else changes.Push(()=>File.Delete(path));
                File.Copy(file,path);
            }
            restart();
        } catch(Exception failure) {
            var failed=false;
            foreach(var undo in changes){
                try {undo();} catch {failed=true;}
            }
            if(failed)throw new IOException($"Restore the remaining original files from {backup}",failure);
            throw;
        }
        try {if(Directory.Exists(backup))Directory.Delete(backup,true);}
        catch(IOException){} catch(UnauthorizedAccessException){}
    }

    static void CheckDirectory(string folder) {
        if(File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint))throw new IOException("Unexpected folder link.");
    }
}
