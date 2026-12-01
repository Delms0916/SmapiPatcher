using System.Runtime.InteropServices;
using System.Text;

namespace SmapiPatcher;

internal static class Program
{
    private const string AppTitle = "SMAPI 补丁工具";

    [STAThread]
    private static int Main(string[] args)
    {
        var folder = args.FirstOrDefault(Directory.Exists);
        if (folder != null) return RunCommandLine(folder);

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MainForm());
        return 0;
    }

    /// <summary>命令行模式：SmapiPatcher.exe "&lt;文件夹&gt;"，日志另存到 %LOCALAPPDATA%\SmapiPatcher\last-run.log。</summary>
    private static int RunCommandLine(string folder)
    {
        TryAttachConsole();

        var transcript = new StringBuilder();
        void Write(string text, LogLevel level)
        {
            var prefix = level switch
            {
                LogLevel.Ok => "[OK] ",
                LogLevel.Warn => "[!] ",
                LogLevel.Error => "[X] ",
                _ => ""
            };
            var line = prefix + text;
            transcript.AppendLine(line);
            Console.WriteLine(line);
        }

        Write(AppTitle, LogLevel.Header);
        Write(folder, LogLevel.Dim);
        WriteDivider(transcript);

        var job = new PatchJob(folder, MainForm.PatchDirectory, Write);
        bool success = job.Run();

        WriteDivider(transcript);
        Write(success ? "RESULT: OK" : "RESULT: FAILED", success ? LogLevel.Ok : LogLevel.Error);

        try
        {
            var logDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SmapiPatcher");
            Directory.CreateDirectory(logDir);
            File.WriteAllText(Path.Combine(logDir, "last-run.log"), transcript.ToString(), new UTF8Encoding(false));
        }
        catch
        {
            // 日志只是辅助，写不进去不影响结果
        }

        return success ? 0 : 1;
    }

    private static void WriteDivider(StringBuilder transcript)
    {
        var line = new string('-', 64);
        transcript.AppendLine(line);
        Console.WriteLine(line);
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(int processId);

    private static void TryAttachConsole()
    {
        const int AttachParentProcess = -1;
        try
        {
            if (!AttachConsole(AttachParentProcess)) return;
            Console.OutputEncoding = Encoding.UTF8;
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
        }
        catch
        {
            // 没有父控制台（例如从资源管理器启动）时忽略
        }
    }
}
