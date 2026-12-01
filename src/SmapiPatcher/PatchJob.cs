namespace SmapiPatcher;

public enum LogLevel
{
    Info,
    Dim,
    Detail,
    Ok,
    Warn,
    Error,
    Header
}

/// <summary>
/// 一次完整的处理：源目录 → 输出目录（默认是应用目录下的 patch\）。
/// 输出目录里只放用户需要的两个成品文件，不放备份、不放日志。
/// </summary>
public sealed class PatchJob
{
    public string SourceDir { get; }
    public string OutputDir { get; }
    private readonly Action<string, LogLevel> _log;
    private readonly List<(string Name, string Status, LogLevel Level)> _results = new();

    public string? DllPath { get; private set; }
    public string? ExePath { get; private set; }
    public string? Version { get; private set; }

    public PatchJob(string sourceDir, string outputDir, Action<string, LogLevel> log)
    {
        SourceDir = sourceDir;
        OutputDir = outputDir;
        _log = log;
    }

    private static IEnumerable<string> SearchDirs(string sourceDir)
    {
        // 优先用用户选中目录里的真实程序集（若选的就是完整游戏目录），其余情况用内嵌副本
        yield return sourceDir;
        yield return AppContext.BaseDirectory;
        yield return Path.Combine(AppContext.BaseDirectory, "refs");
        yield return RefStore.Directory();
    }

    public bool Run()
    {
        try
        {
            if (!LocateFiles()) return false;

            Version = DllPath != null ? Patcher.ReadVersion(DllPath) : null;
            _log($"SMAPI {Version ?? "版本未知"}", LogLevel.Header);
            _log("", LogLevel.Info);

            Directory.CreateDirectory(OutputDir);

            if (DllPath != null && !PatchDll()) return false;
            if (ExePath != null && !PatchExe()) return false;

            foreach (var result in _results)
                _log($"{result.Name,-26} {result.Status}", result.Level);

            _log("", LogLevel.Info);
            _log($"完成。patch 里 {_results.Count} 个文件，覆盖回原目录即可。", LogLevel.Ok);
            return true;
        }
        catch (Exception ex)
        {
            _log("", LogLevel.Info);
            _log("处理失败：" + ex.Message, LogLevel.Error);
            return false;
        }
    }

    private bool LocateFiles()
    {
        var dll = Path.Combine(SourceDir, Patcher.DllName);
        var exe = Path.Combine(SourceDir, Patcher.ExeName);
        DllPath = File.Exists(dll) ? dll : null;
        ExePath = File.Exists(exe) ? exe : null;

        if (DllPath == null && ExePath == null)
        {
            _log($"这里没有 {Patcher.DllName} 或 {Patcher.ExeName}。", LogLevel.Error);
            _log(SourceDir, LogLevel.Dim);
            return false;
        }
        if (DllPath == null) _log($"没有 {Patcher.DllName}，只处理 exe。", LogLevel.Warn);
        if (ExePath == null) _log($"没有 {Patcher.ExeName}，只处理 dll。", LogLevel.Warn);
        return true;
    }

    private bool PatchDll()
    {
        if (Patcher.InspectDll(DllPath!, SearchDirs(SourceDir)).AllocConsoleInjected)
        {
            File.Copy(DllPath!, Path.Combine(OutputDir, Patcher.DllName), true);
            _results.Add((Patcher.DllName, "已打过补丁", LogLevel.Warn));
            return true;
        }

        var outPath = Path.Combine(OutputDir, Patcher.DllName);
        Patcher.PatchDll(DllPath!, outPath, SearchDirs(SourceDir));

        var verify = Patcher.InspectDll(outPath, SearchDirs(SourceDir));
        if (!verify.AllocConsoleInjected || verify.RemainingDangerousCalls != 0)
        {
            _log($"{Patcher.DllName} 处理失败：校验未通过。", LogLevel.Error);
            return false;
        }

        _results.Add((Patcher.DllName, "OK", LogLevel.Info));
        return true;
    }

    private bool PatchExe()
    {
        if (Patcher.ReadSubsystem(ExePath!) == 2)
        {
            File.Copy(ExePath!, Path.Combine(OutputDir, Patcher.ExeName), true);
            _results.Add((Patcher.ExeName, "已是 GUI 子系统", LogLevel.Warn));
            return true;
        }

        var outPath = Path.Combine(OutputDir, Patcher.ExeName);
        Patcher.PatchExe(ExePath!, outPath);

        if (Patcher.ReadSubsystem(outPath) != 2)
        {
            _log($"{Patcher.ExeName} 处理失败：子系统没有改成 2。", LogLevel.Error);
            return false;
        }

        _results.Add((Patcher.ExeName, "OK", LogLevel.Info));
        return true;
    }
}

