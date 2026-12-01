namespace SmapiPatcher;

/// <summary>
/// 嵌入在 exe 里的引用程序集（Cecil 写回时要解析 MonoGame 等类型）。
/// 首次运行时解压到 %LOCALAPPDATA%\SmapiPatcher\refs，之后直接复用。
/// </summary>
public static class RefStore
{
    private const string Prefix = "Refs.";
    private static string? _directory;

    public static string Directory()
    {
        if (_directory != null) return _directory;

        var target = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SmapiPatcher",
            "refs-v1");

        var marker = Path.Combine(target, ".complete");
        if (!File.Exists(marker)) Extract(target, marker);

        _directory = target;
        return target;
    }

    private static void Extract(string target, string marker)
    {
        var assembly = typeof(RefStore).Assembly;
        System.IO.Directory.CreateDirectory(target);

        foreach (var name in assembly.GetManifestResourceNames())
        {
            if (!name.StartsWith(Prefix, StringComparison.Ordinal)) continue;
            var fileName = name.Substring(Prefix.Length);
            using var source = assembly.GetManifestResourceStream(name);
            if (source == null) continue;
            using var destination = File.Create(Path.Combine(target, fileName));
            source.CopyTo(destination);
        }

        File.WriteAllText(marker, "ok");
    }
}
