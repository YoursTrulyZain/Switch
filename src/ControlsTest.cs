namespace Switch;

sealed partial class Window {
    // Invoked only by --controls-test with generated, audio-free video.
    async Task CheckControls(){
        try{
            var core=ui.CoreWebView2;
            async Task Run(string js){
                await core.ExecuteScriptAsync(js);
                await Task.Delay(500);
            }
            if(!core.Settings.IsNonClientRegionSupportEnabled || Padding.Left<1 || ui.Left!=Padding.Left)
                throw new Exception("Window resize inset or drag region missing");
            var normal=Bounds;
            await Run("$('maximize').click()");
            if(WindowState!=FormWindowState.Maximized || await core.ExecuteScriptAsync("$('maximize').title==='Restore down'")!="true")
                throw new Exception("Maximize or restore label failed");
            var work=Screen.FromControl(this).WorkingArea;
            var client=ui.RectangleToScreen(ui.ClientRectangle);
            Log($"Work area {work}, maximized UI {client}");
            if(Math.Abs(client.Left-work.Left)>2 || Math.Abs(client.Bottom-work.Bottom)>2 ||
               Math.Abs(client.Top-work.Top)>2 || Math.Abs(client.Right-work.Right)>2)
                throw new Exception("Maximized insets incorrect");
            await Run("$('windowFull').click()");
            if(!full || Padding.Left!=0 || Bounds!=Screen.FromControl(this).Bounds)throw new Exception("Header fullscreen failed");
            await Run("$('full').click()");
            if(full || WindowState!=FormWindowState.Maximized)throw new Exception("Maximized state lost on exit");
            await Run("$('maximize').click()");
            if(WindowState!=FormWindowState.Normal || Bounds!=normal)
                throw new Exception($"Restore bounds changed from {normal} to {Bounds}");
            await Run("$('minimize').click()");
            if(WindowState!=FormWindowState.Minimized)throw new Exception("Minimize failed");
            WindowState=FormWindowState.Normal;
            await Run("$('updateButton').click()");
            if(video.Visible)throw new Exception("Native video covers update panel");
            await Run("$('dismissUpdate').click()");
            if(!video.Visible)throw new Exception("Native player did not return");
            Log("Verified title bar, update panel and restore state");
            await Run("$('full').click()");
            var top=await core.ExecuteScriptAsync("Math.floor(document.querySelector('footer').getBoundingClientRect().top*devicePixelRatio)");
            var footer=int.Parse(top);
            if(!full || video.Bottom>footer+1 || ClientSize.Height-footer<25)
                throw new InvalidOperationException($"Video {video.Bounds}, footer {footer}, client {ClientSize}");
            await Run("$('pause').click();$('volume').value=31;$('volume').oninput()");
            var f=feeds[current]!;
            if(!paused || !f.Paused || volume!=31 || f.Volume!=31)
                throw new InvalidOperationException($"Pause {paused}/{f.Paused} volume {volume}/{f.Volume}");
            await Run("$('mute').click();$('pause').click();$('audio').click()");
            if(paused || f.Paused || f.Volume!=0 || !f.Ready || video.Right>=ClientSize.Width)
                throw new InvalidOperationException("Could not resume, mute or open audio");
            await Run("$('closePrefs').click();$('full').click()");
            if(full)throw new InvalidOperationException("Did not exit fullscreen");
            Log("PASS fullscreen, pause, volume, mute, resume, audio and exit");
        }catch(Exception ex){Log("FAIL "+ex.Message);}
        finally{Close();}
    }
}
