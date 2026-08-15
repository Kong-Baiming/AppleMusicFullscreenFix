using System.Text;

namespace AppleMusicFullscreenFix;

internal static class Program
{
    private const string MutexName = "Local\\AppleMusicFullscreenFix.SingleInstance";

    [STAThread]
    private static void Main(string[] args)
    {
        Native.SetProcessDpiAwarenessContext(Native.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);

        var snapshotPath = GetOptionValue(args, "--snapshot");
        if (snapshotPath != null)
        {
            File.WriteAllText(snapshotPath, Diagnostic.Capture(), new UTF8Encoding(false));
            return;
        }

        if (args.Any(a => a.Equals("--diagnose", StringComparison.OrdinalIgnoreCase)))
        {
            Native.AttachConsole(Native.ATTACH_PARENT_PROCESS);
            Console.OutputEncoding = Encoding.UTF8;
            Console.WriteLine();
            Console.Write(Diagnostic.Capture());
            return;
        }

        using var mutex = new Mutex(true, MutexName, out var ownsMutex);
        if (!ownsMutex) return;

        ApplicationConfiguration.Initialize();
        using var context = new FixApplicationContext();
        Application.Run(context);
    }

    private static string? GetOptionValue(string[] args, string option)
    {
        for (var i = 0; i + 1 < args.Length; i++)
            if (args[i].Equals(option, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
        return null;
    }
}
