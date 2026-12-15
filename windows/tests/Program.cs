static void Check(uint target, uint?[] inputs, string expected, string fail = "")
{
    var calls = new List<string>();
    int index = 0;
    void Step(string name)
    {
        calls.Add(name);
        if (fail == name) throw new IOException(name);
    }
    try
    {
        ReturnSwitch.Run(target, n => Step($"set {n}"),
            () => inputs[Math.Min(index++, inputs.Length - 1)],
            () => Step("keyboard"), () => Step("mouse"), () => {});
        if (fail != "") throw new Exception("Expected failure");
    }
    catch (IOException e) when (fail == e.Message || (fail == "timeout" && e.Message.Contains("unconfirmed"))) { }
    if (string.Join(",", calls) != expected) throw new Exception(string.Join(",", calls));
}
Check(15, [18, null, 15], "set 15,keyboard,mouse");
Check(17, [17], "set 17,keyboard,mouse");
Check(15, [18], "set 15", "timeout");
Check(15, [null], "set 15", "timeout");
Check(15, [15], "set 15", "set 15");
Check(15, [15], "set 15,keyboard", "keyboard");
Check(15, [15], "set 15,keyboard,mouse", "mouse");
Console.WriteLine("7 simulated return checks passed.");
