using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;

namespace Switch;

sealed partial class Window
{
    [DllImport("user32.dll")]
    static extern int GetSystemMetricsForDpi(int index,uint dpi);

    // Keep the resizable overlapped window and its Windows system menu.
    // WebView2 owns the header. Leave a narrow strip outside its child HWND
    // for the system sizing cursors and drag handles.
    protected override void WndProc(ref Message m){
        const int WM_NCCALCSIZE=0x83,WM_NCHITTEST=0x84;
        if(m.Msg==WM_NCCALCSIZE && m.WParam!=0){
            m.Result=0;
            return;
        }
        if(m.Msg==WM_NCHITTEST && !full && WindowState==FormWindowState.Normal){
            var p=PointToClient(new Point(unchecked((int)m.LParam)));
            if(ClientRectangle.Contains(p) && (p.X<Padding.Left || p.Y<Padding.Top || p.X>=ClientSize.Width-Padding.Right || p.Y>=ClientSize.Height-Padding.Bottom)){
                m.Result=ResizeHit(p);
                return;
            }
        }
        base.WndProc(ref m);
    }

    int ResizeHit(Point p){
        const int left=10,right=11,top=12,topLeft=13,topRight=14,bottom=15,bottomLeft=16,bottomRight=17;
        var edge=Padding.Left;
        var corner=edge*3;
        if(p.Y<edge)return p.X<corner?topLeft:p.X>=ClientSize.Width-corner?topRight:top;
        if(p.Y>=ClientSize.Height-edge)return p.X<corner?bottomLeft:p.X>=ClientSize.Width-corner?bottomRight:bottom;
        if(p.X<edge)return p.Y<corner?topLeft:p.Y>=ClientSize.Height-corner?bottomLeft:left;
        return p.Y<corner?topRight:p.Y>=ClientSize.Height-corner?bottomRight:right;
    }

    bool frameReady;
    void ConfigureFrame(CoreWebView2 core){
        core.Settings.IsNonClientRegionSupportEnabled=true;
        Resize+=(_,_)=>SyncFrame();
        DpiChanged+=(_,_)=>SyncFrame();
        SyncFrame();
    }

    void SyncFrame(){
        if(WindowState==FormWindowState.Minimized || lifetime.IsCancellationRequested)return;
        var maximized=WindowState==FormWindowState.Maximized;
        // A maximized WS_THICKFRAME extends past the work area on all sides.
        const int sizeFrame=32,paddedBorder=92;
        var dpi=(uint)DeviceDpi;
        var inset=full?0:maximized
            ?GetSystemMetricsForDpi(sizeFrame,dpi)+GetSystemMetricsForDpi(paddedBorder,dpi)
            :LogicalToDeviceUnits(5);
        if(Padding.Left!=inset)Padding=new Padding(inset);
        if(frameReady && lastMaximized!=maximized){
            lastMaximized=maximized;
            Post(new{type="windowState",maximized});
        }
    }
    bool? lastMaximized;

    void WindowCommand(string action){
        if(full)return;
        switch(action){
            case "minimize":WindowState=FormWindowState.Minimized;break;
            case "maximize":
                WindowState=WindowState==FormWindowState.Maximized?FormWindowState.Normal:FormWindowState.Maximized;
                break;
            case "close":BeginInvoke((Action)Close);break;
        }
    }

    void ToggleFullscreen(){
        full=!full;
        if(full){
            var monitor=Screen.FromControl(this).Bounds;
            oldState=WindowState;
            oldBounds=oldState==FormWindowState.Normal?Bounds:RestoreBounds;
            WindowState=FormWindowState.Normal;
            FormBorderStyle=FormBorderStyle.None;
            Bounds=monitor;
        }else{
            FormBorderStyle=FormBorderStyle.Sizable;
            Bounds=oldBounds;
            WindowState=oldState;
        }
        SyncFrame();
        ui.Focus();
    }
}
