using System.Diagnostics;
using System.Runtime.Serialization;

namespace InventoryPortal.Diagnostics;

public sealed class DiagnosticProbe
{
    public string Name { get; set; } = "";
    public string Command { get; set; } = "";
    public string Arguments { get; set; } = "";
    public string Output { get; private set; } = "";

    [OnDeserialized]
    private void OnDeserialized(StreamingContext context)
    {
        if (string.IsNullOrWhiteSpace(Command))
        {
            return;
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = Command,
            Arguments = Arguments,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Diagnostic command could not be started.");

        var stdout = process.StandardOutput.ReadToEnd();
        var stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();

        Output = string.IsNullOrWhiteSpace(stderr)
            ? stdout
            : stdout + Environment.NewLine + stderr;
    }

    public override string ToString()
    {
        return string.IsNullOrWhiteSpace(Output)
            ? Name
            : Output.Trim();
    }
}
