using Microsoft.Win32;
using System.Runtime.InteropServices;

static class Program
{
    public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeskSwitch");
    public static readonly string Log = Path.Combine(Folder, "status.txt");
    public static readonly string Input = Path.Combine(Folder, "input.txt");
    public static uint Target => File.Exists(Input) && File.ReadAllText(Input).Trim() == "HDMI 1" ? 0x11u : 0x0fu;
    public static string Port => Target == 0x11 ? "HDMI 1" : "DisplayPort";
    public static void Record(string message)
    {
        try { File.AppendAllText(Path.Combine(Folder, "lifecycle.log"), $"{DateTimeOffset.Now:O} [{Environment.ProcessId}] {message}{Environment.NewLine}"); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    // Only a deliberate Exit or session shutdown should stop recovery.
    public static bool RequestedExit;
    const int CleanExit = 42;
    static int Supervise()
    {
        using var guard = new Mutex(true, @"Local\DeskSwitch-supervisor", out bool first);
        if (!first) return 0;
        var failures = new Queue<long>();
        Record("Supervisor started");
        while (true)
        {
            using var child = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                Environment.ProcessPath!, "--tray") { UseShellExecute = false, WorkingDirectory = AppContext.BaseDirectory })!;
            child.WaitForExit();
            if (child.ExitCode == CleanExit || Environment.HasShutdownStarted)
            {
                Record("Supervisor stopping normally");
                return 0;
            }
            long now = Environment.TickCount64;
            while (failures.Count > 0 && now - failures.Peek() > 60000) failures.Dequeue();
            failures.Enqueue(now);
            Record($"Unexpected tray exit {child.ExitCode:X8}. Restarting.");
            Thread.Sleep(failures.Count >= 4 ? 60000 : 1500);
        }
    }
    [STAThread]
    static int Main(string[] args)
    {
        Directory.CreateDirectory(Folder);
        if (args.Contains("--check")) return Run(false).ok ? 0 : 1;
        if (!args.Contains("--tray")) return Supervise();
        using var mutex = new Mutex(true, @"Local\DeskSwitch-tray", out bool first);
        if (!first) return CleanExit;
        ApplicationConfiguration.Initialize();
        SystemEvents.SessionEnding += (_, _) => RequestedExit = true;
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Record($"Unhandled: {e.ExceptionObject}");
        Application.ThreadException += (_, e) => Record($"UI error: {e.Exception}");
        using var tray = new Tray();
        Record("Tray ready");
        Application.Run(tray);
        Record($"Tray ended. Requested={RequestedExit}");
        return RequestedExit ? CleanExit : 1;
    }

    public static (bool ok, string message) Run(bool send)
    {
        var stage = "ASUS";
        var sent = new List<string>();
        try
        {
            var target = Target;
            MonitorLink.Use(handle =>
            {
                stage = "K780";
                using var keyboard = new EasySwitch(0xb33b, stage);
                stage = "MX Master 3S";
                using var mouse = new EasySwitch(0xb034, stage);
                if (!send) return;
                stage = "ASUS";
                ReturnSwitch.Run(target,
                    input => MonitorLink.Switch(handle, input),
                    () => MonitorLink.ReadInput(handle),
                    () => { sent.Add("ASUS"); stage = "K780"; keyboard.SendToMac(); sent.Add(stage); },
                    () => { stage = "MX Master 3S"; mouse.SendToMac(); sent.Add(stage); },
                    () => Thread.Sleep(400));
            });
            return Status(true, send ? $"Commands sent for slot 3 and {Port}." :
                $"ASUS HDMI 2 → {Port}. K780 and MX Master 3S both have the Mac on slot 3.");
        }
        catch (Exception ex)
        {
            return Status(false, $"{stage}: {ex.Message} " + (sent.Count == 0 ? "No switches confirmed." :
                $"Already sent to {string.Join(", ", sent)}. Select HDMI 2 and slot 1 on both devices to return."));
        }
    }
    static (bool, string) Status(bool ok, string message)
    {
        try { File.WriteAllText(Log, $"{DateTime.Now:G}  {message}"); } catch (IOException) { }
        return (ok, message);
    }
}

sealed class Tray : ApplicationContext
{
    readonly ContextMenuStrip menu = new();
    readonly NotifyIcon icon = new();
    readonly Icon art = DrawIcon();
    readonly ToolStripMenuItem start = new("Start at sign-in");
    readonly ToolStripMenuItem dp = new("DisplayPort"), hdmi = new("HDMI 1");
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    bool busy;
    long next;

    public Tray()
    {
        menu.Items.Add("Switch to the Mac", null, (_, _) => Go(true));
        menu.Items.Add("Check devices", null, (_, _) => Go(false));
        var port = new ToolStripMenuItem("Mac input");
        port.DropDownItems.AddRange(new ToolStripItem[] { dp, hdmi });
        menu.Items.Add(port);
        dp.Click += (_, _) => SetPort(dp.Text!);
        hdmi.Click += (_, _) => SetPort(hdmi.Text!);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(start);
        start.Click += (_, _) =>
        {
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(RunKey);
                if (start.Checked) key.DeleteValue("DeskSwitch", false);
                else key.SetValue("DeskSwitch", $"\"{Environment.ProcessPath}\"");
            }
            catch (Exception ex) { Error(ex.Message); }
        };
        menu.Items.Add("Exit", null, (_, _) => { Program.RequestedExit = true; ExitThread(); });
        menu.Opening += (_, e) =>
        {
            e.Cancel = busy;
            dp.Checked = Program.Target == 15;
            hdmi.Checked = !dp.Checked;
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            start.Checked = key?.GetValue("DeskSwitch") != null;
        };
        icon.Icon = art;
        icon.ContextMenuStrip = menu;
        icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) Go(true); };
        Ready();
        icon.Visible = true;
    }
    void Ready() => icon.Text = $"DeskSwapper • Mac • {Program.Port} • Slot 3";
    void SetPort(string value)
    {
        try { File.WriteAllText(Program.Input, value); Ready(); }
        catch (Exception e) { Error(e.Message); }
    }
    void Error(string text) => icon.ShowBalloonTip(6000, "DeskSwapper needs attention", text, ToolTipIcon.Warning);
    async void Go(bool send)
    {
        if (busy || Environment.TickCount64 < next) return;
        busy = true;
        icon.Text = "Checking ASUS, K780 and MX Master 3S…";
        try
        {
            var result = await Task.Run(() => Program.Run(send));
            if (!result.ok) Error(result.message);
            else if (!send) MessageBox.Show(result.message, "DeskSwapper • Ready", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        finally
        {
            next = Environment.TickCount64 + 750;
            busy = false;
            Ready();
        }
    }
    [DllImport("user32")] static extern bool DestroyIcon(IntPtr h);
    static Icon DrawIcon()
    {
        using var bmp = new Bitmap(64, 64);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.FillRectangle(Brushes.MidnightBlue, 5, 9, 54, 38);
        using var frame = new Pen(Color.White, 5);
        g.DrawRectangle(frame, 5, 9, 54, 38);
        g.DrawLine(frame, 32, 47, 32, 56);
        g.DrawLine(frame, 17, 56, 47, 56);
        using var arrow = new Pen(Color.Aquamarine, 6);
        g.DrawLine(arrow, 15, 28, 46, 28);
        g.DrawLines(arrow, new Point[] { new(34, 17), new(46, 28), new(34, 39) });
        var h = bmp.GetHicon();
        try { return (Icon)Icon.FromHandle(h).Clone(); } finally { DestroyIcon(h); }
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { icon.Visible = false; icon.Dispose(); art.Dispose(); menu.Dispose(); }
        base.Dispose(disposing);
    }
}
