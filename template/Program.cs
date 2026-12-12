// doorbell-kit template: the smallest doorbell. Copy this folder into your app repo as doorbell/<App>Doorbell,
// rename, and replace the TODOs. The full example is DuckShot's doorbell/DuckShotDoorbell.
using System;
using System.IO;
using System.Windows.Forms;
using Doorbell.Core;

namespace AppDoorbell
{
    static class Program
    {
        const string AppId = "myapp";                       // TODO: also the Electron side's appId
        const string AppExeName = "MyApp.exe";              // TODO: the Electron app's exe
        static readonly string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyApp");

        [STAThread]
        static int Main(string[] args)
        {
            if (Array.IndexOf(args, "--ping") >= 0) return SingleInstance.Ping(AppId);
            Log.Path = Path.Combine(DataDir, "doorbell.log");
            if (!SingleInstance.TryAcquire(AppId)) return 0;
            SelfRestart.Install(AppId);

            // The doorbell ships in <app>\resources\doorbell\ ; the app exe is two folders up.
            var appExe = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", AppExeName));
            var waker = new Waker(appExe);

            var hotkeys = new HotkeyWindow();
            // TODO: the instant part goes here. Do it yourself; only wake the app for slow work.
            if (Hotkey.TryParse("Ctrl+Shift+Space", out var hk))
                hotkeys.Register(hk, () => waker.Send("show"));

            using (var tray = new NotifyIcon { Icon = System.Drawing.SystemIcons.Application, Text = AppId, Visible = true })
            {
                var menu = new ContextMenuStrip();
                menu.Items.Add("Open", null, (s, e) => waker.Send("show"));
                menu.Items.Add("Quit", null, (s, e) => Application.Exit());
                tray.ContextMenuStrip = menu;
                Application.Run();
            }
            return 0;
        }
    }
}
