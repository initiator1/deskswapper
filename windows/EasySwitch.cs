using HidSharp;
using System.Diagnostics;
using System.Text;

sealed class EasySwitch : IDisposable
{
    readonly HidStream stream;
    readonly byte change;
    public string Name { get; }
    public EasySwitch(int product, string name)
    {
        Name = name;
        var device = DeviceList.Local.GetHidDevices(0x046d, product)
            .SingleOrDefault(d => d.GetMaxOutputReportLength() == 20
                && d.GetMaxInputReportLength() == 20)
            ?? throw new IOException($"Wake {name} on slot 1 and try again.");
        stream = device.Open();
        try
        {
            stream.WriteTimeout = 1200;
            change = Feature(0x14);
            var state = Query(change, 0);
            if (state[4] < 3 || state[5] != 0) throw new IOException($"{name} is not on slot 1.");
            var hosts = Feature(0x15);
            if (!Host(hosts, 0).Equals(Expected("DESKSWITCH_WINDOWS_HOST"), StringComparison.OrdinalIgnoreCase)
                || !Host(hosts, 2).Equals(Expected("DESKSWITCH_MAC_HOST"), StringComparison.OrdinalIgnoreCase))
                throw new IOException($"{name} pairing changed. Check slots 1 and 3.");
        }
        catch { Dispose(); throw; }
    }

    static string Expected(string variable)
    {
        var value = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrWhiteSpace(value))
            throw new IOException($"Set {variable} to the stored Bluetooth host name before use.");
        return value;
    }

    byte Feature(byte id)
    {
        var index = Query(0, 0, 0x18, id)[4];
        return index != 0 ? index : throw new IOException($"{Name} lacks feature 18{id:X2}.");
    }

    string Host(byte feature, byte slot)
    {
        var info = Query(feature, 1, slot);
        if (info[4] != slot || info[5] == 0 || info[8] is 0 or > 14) return "";
        var data = Query(feature, 3, slot, 0);
        return data[4] == slot && data[5] == 0 ? Encoding.UTF8.GetString(data, 6, info[8]) : "";
    }

    static byte[] Report(byte feature, int function, params byte[] args)
    {
        var report = new byte[20];
        report[0] = 0x11;
        report[1] = 0xff;
        report[2] = feature;
        report[3] = (byte)((function << 4) | 0x0b);
        args.CopyTo(report, 4);
        return report;
    }

    byte[] Query(byte feature, int function, params byte[] args)
    {
        var request = Report(feature, function, args);
        var timer = Stopwatch.StartNew();
        stream.Write(request);
        while (timer.ElapsedMilliseconds < 1600)
        {
            stream.ReadTimeout = Math.Max(1, 1600 - (int)timer.ElapsedMilliseconds);
            var reply = stream.Read();
            if (reply.Length < 20 || reply[0] != 0x11 || reply[1] != 0xff) continue;
            if (reply[2] == feature && reply[3] == request[3]) return reply;
            if (reply[2] == 0xff && reply[3] == feature && reply[4] == request[3])
                throw new IOException($"{Name} rejected a host query ({reply[5]:X2}).");
        }
        throw new TimeoutException($"{Name} did not reply.");
    }

    // HID++ ChangeHost uses zero-based slots. Bluetooth disconnects before a reply.
    public void SendToMac() => stream.Write(Report(change, 1, 2));
    public void Dispose() => stream.Dispose();
}
