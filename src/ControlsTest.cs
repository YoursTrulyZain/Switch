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
