using System.Runtime.InteropServices;
using System.Text;
class MonitorLink
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct Physical { public IntPtr Handle; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description; }
    delegate bool Callback(IntPtr h, IntPtr dc, IntPtr rect, IntPtr data);
    [DllImport("user32")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr rect, Callback callback, IntPtr data);
    [DllImport("dxva2")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr h, out uint count);
    [DllImport("dxva2")] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr h, uint count, [Out] Physical[] monitors);
    [DllImport("dxva2")] static extern bool DestroyPhysicalMonitor(IntPtr h);
    [DllImport("dxva2")] static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr h, byte code, IntPtr type, out uint current, out uint max);
    [DllImport("dxva2")] static extern bool SetVCPFeature(IntPtr h, byte code, uint value);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MonitorInfo
    {
        public int Size;
        public Rectangle Screen, Work;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DisplayDevice
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr h, ref MonitorInfo info);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string name, uint i, ref DisplayDevice dev, uint flags);
    public static void Use(Action<IntPtr> action)
    {
        var matches = new List<IntPtr>();
        EnumDisplayMonitors(0, 0, (h, dc, r, d) =>
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            var dev = new DisplayDevice { Size = Marshal.SizeOf<DisplayDevice>() };
            if (GetMonitorInfo(h, ref info) && EnumDisplayDevices(info.Device, 0, ref dev, 0)
                && dev.Id.StartsWith(@"MONITOR\AUS4390\", StringComparison.OrdinalIgnoreCase)) matches.Add(h);
            return true;
        }, 0);
        var list = new Physical[1];
        if (matches.Count != 1 || !GetNumberOfPhysicalMonitorsFromHMONITOR(matches[0], out var n) || n != 1
            || !GetPhysicalMonitorsFromHMONITOR(matches[0], 1, list))
            throw new IOException("Cannot uniquely identify the ASUS XG43V.");
        var handle = list[0].Handle;
        try
        {
            if (ReadInput(handle) is not uint current)
                throw new IOException("ASUS input unavailable. Check DDC/CI.");
            if (current != 0x12) throw new IOException($"Expected HDMI 2. ASUS reported input 0x{current:X2}.");
            action(handle);
        }
        finally { DestroyPhysicalMonitor(handle); }
    }
    public static uint? ReadInput(IntPtr handle) =>
        GetVCPFeatureAndVCPFeatureReply(handle, 0x60, 0, out var current, out _) ? current : null;

    public static void Switch(IntPtr handle, uint target)
    {
        if (target is not (0x11 or 0x0f)) throw new ArgumentException("Choose the Mac input first.");
        if (!SetVCPFeature(handle, 0x60, target)) throw new IOException("ASUS input change failed. Use its input selector.");
    }
}
