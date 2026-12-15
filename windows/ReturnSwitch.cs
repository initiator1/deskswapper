// Validate both peripherals before entering this sequence. A disconnected
// monitor may stop answering DDC immediately after changing input.
static class ReturnSwitch
{
    public static void Run(uint target, Action<uint> set, Func<uint?> read,
        Action keyboard, Action mouse, Action pause)
    {
        set(target);
        for (int attempt = 0; attempt < 8; attempt++)
        {
            pause();
            if (read() != target) continue;
            keyboard();
            mouse();
            return;
        }
        throw new IOException("Mac input unconfirmed. Controls stayed on Windows. Check the screen and select HDMI 2 to recover.");
    }
}
