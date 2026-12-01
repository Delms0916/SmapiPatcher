using Mono.Cecil;
using Mono.Cecil.Cil;

namespace SmapiPatcher;

/// <summary>
/// SMAPI 补丁的核心逻辑（纯文件操作，不涉及任何设备）。
///
/// dll 三处改动：
///   1) 屏蔽会抛 IOException 的 Console 调用（无控制台时 SMAPI 会直接崩）
///   2) 在 Program.Main 开头注入 kernel32!AllocConsole()
///   3) 把 "--no-terminal" 字面量改掉，让该参数失效（否则控制台窗口空白）
/// exe 一处改动：
///   PE subsystem 3(Console) -> 2(GUI)，否则进程内 AllocConsole 拿不到窗口
/// </summary>
public static class Patcher
{
    public const string DllName = "StardewModdingAPI.dll";
    public const string ExeName = "StardewModdingAPI.exe";

    private static readonly HashSet<string> ConsoleTargets = new(StringComparer.Ordinal)
    {
        "set_Title",
        "set_CursorVisible",
        "set_ForegroundColor",
        "set_BackgroundColor",
        "Clear",
        "SetCursorPosition"
    };

    public sealed record DllState(bool AllocConsoleInjected, int RemainingDangerousCalls);

    /// <summary>解析不出引用时返回一个同名的空程序集，保证在只有两个文件的环境里也能写回。</summary>
    private sealed class FallbackResolver : IAssemblyResolver
    {
        private readonly DefaultAssemblyResolver _inner = new();

        public void AddSearchDirectory(string directory)
        {
            if (Directory.Exists(directory)) _inner.AddSearchDirectory(directory);
        }

        public AssemblyDefinition Resolve(AssemblyNameReference name) => Resolve(name, new ReaderParameters());

        public AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters parameters)
        {
            try
            {
                return _inner.Resolve(name, parameters);
            }
            catch (AssemblyResolutionException)
            {
                var stub = AssemblyDefinition.CreateAssembly(
                    new AssemblyNameDefinition(name.Name, name.Version), name.Name, ModuleKind.Dll);
                return stub;
            }
        }

        public void Dispose() => _inner.Dispose();
    }

    // ---------------------------------------------------------------- 读取状态
    public static string? ReadVersion(string dllPath)
    {
        try
        {
            var version = System.Reflection.AssemblyName.GetAssemblyName(dllPath).Version?.ToString();
            if (version == null) return null;
            while (version.EndsWith(".0", StringComparison.Ordinal)) version = version[..^2];
            return version;
        }
        catch { return null; }
    }

    public static ushort? ReadSubsystem(string exePath)
    {
        try
        {
            var bytes = File.ReadAllBytes(exePath);
            if (bytes.Length < 0x40) return null;
            int peOffset = BitConverter.ToInt32(bytes, 0x3C);
            if (peOffset <= 0 || peOffset + 24 + 70 > bytes.Length) return null;
            if (bytes[peOffset] != (byte)'P' || bytes[peOffset + 1] != (byte)'E') return null;
            int optionOffset = peOffset + 24;
            ushort magic = BitConverter.ToUInt16(bytes, optionOffset);
            if (magic != 0x10B && magic != 0x20B) return null;
            return BitConverter.ToUInt16(bytes, optionOffset + 0x44);
        }
        catch { return null; }
    }

    public static DllState InspectDll(string dllPath, IEnumerable<string> searchDirs)
    {
        using var resolver = new FallbackResolver();
        foreach (var dir in searchDirs) resolver.AddSearchDirectory(dir);

        using var assembly = AssemblyDefinition.ReadAssembly(dllPath, new ReaderParameters { AssemblyResolver = resolver });
        bool injected = false;
        int remaining = 0;

        foreach (var type in assembly.MainModule.GetTypes())
        {
            foreach (var method in type.Methods)
            {
                if (method.Name == "SmapiAllocConsole" && method.PInvokeInfo != null) injected = true;
                if (!method.HasBody) continue;
                foreach (var instruction in method.Body.Instructions)
                {
                    if (instruction.OpCode == OpCodes.Call
                        && instruction.Operand is MethodReference mr
                        && mr.DeclaringType.FullName == "System.Console"
                        && mr.Name == "set_Title")
                    {
                        remaining++;
                    }
                }
            }
        }
        return new DllState(injected, remaining);
    }

    // ---------------------------------------------------------------- 打补丁
    public static int PatchDll(string inputPath, string outputPath, IEnumerable<string> searchDirs)
    {
        using var resolver = new FallbackResolver();
        foreach (var dir in searchDirs) resolver.AddSearchDirectory(dir);
        resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(inputPath))!);

        using var assembly = AssemblyDefinition.ReadAssembly(inputPath, new ReaderParameters { AssemblyResolver = resolver });
        var module = assembly.MainModule;

        var program = module.Types.FirstOrDefault(t => t.FullName == "StardewModdingAPI.Program")
            ?? throw new InvalidOperationException(
                "这个 dll 里找不到 StardewModdingAPI.Program 类型，可能不是 SMAPI 的程序集。");

        // 1) 注入 AllocConsole
        var kernel32 = module.ModuleReferences
            .FirstOrDefault(r => (r.Name ?? string.Empty).Contains("kernel32", StringComparison.OrdinalIgnoreCase));
        if (kernel32 == null)
        {
            kernel32 = new ModuleReference("kernel32.dll");
            module.ModuleReferences.Add(kernel32);
        }

        var allocConsole = new MethodDefinition(
            "SmapiAllocConsole",
            MethodAttributes.Private | MethodAttributes.Static | MethodAttributes.HideBySig | MethodAttributes.PInvokeImpl,
            module.TypeSystem.Boolean)
        {
            ImplAttributes = MethodImplAttributes.PreserveSig,
            PInvokeInfo = new PInvokeInfo(PInvokeAttributes.CallConvWinapi, "AllocConsole", kernel32)
        };
        program.Methods.Add(allocConsole);

        var main = program.Methods.First(m => m.Name == "Main" && m.HasBody);
        var il = main.Body.GetILProcessor();
        var firstInstruction = main.Body.Instructions[0];
        il.InsertBefore(firstInstruction, Instruction.Create(OpCodes.Call, allocConsole));
        il.InsertBefore(firstInstruction, Instruction.Create(OpCodes.Pop));
        main.Body.MaxStackSize = (short)Math.Min(short.MaxValue, main.Body.MaxStackSize + 2);

        // 2) 屏蔽会抛异常的控制台调用
        int patchedCalls = 0;
        foreach (var type in module.GetTypes())
        {
            foreach (var method in type.Methods)
            {
                if (!method.HasBody) continue;
                var processor = method.Body.GetILProcessor();
                foreach (var instruction in method.Body.Instructions.ToList())
                {
                    if (instruction.OpCode != OpCodes.Call
                        && instruction.OpCode != OpCodes.Callvirt
                        && instruction.OpCode != OpCodes.Newobj) continue;
                    if (instruction.Operand is not MethodReference mr) continue;
                    if (mr.DeclaringType.FullName != "System.Console" || !ConsoleTargets.Contains(mr.Name)) continue;

                    int argumentCount = mr.Parameters.Count;
                    if (argumentCount == 0)
                    {
                        processor.Replace(instruction, Instruction.Create(OpCodes.Nop));
                    }
                    else
                    {
                        processor.Replace(instruction, Instruction.Create(OpCodes.Pop));
                        var next = instruction.Next;
                        for (int i = 1; i < argumentCount; i++)
                            processor.InsertBefore(next!, Instruction.Create(OpCodes.Pop));
                    }
                    patchedCalls++;
                }
            }
        }

        // 3) 让 --no-terminal 失效
        foreach (var type in module.GetTypes())
        {
            foreach (var method in type.Methods.Where(m => m.HasBody))
            {
                foreach (var instruction in method.Body.Instructions)
                {
                    if (instruction.OpCode == OpCodes.Ldstr && (instruction.Operand as string) == "--no-terminal")
                        instruction.Operand = "--no-terminal-disabled";
                }
            }
        }

        assembly.Write(outputPath);
        return patchedCalls;
    }

    /// <summary>把 PE 头的 Subsystem 从 3(Console) 改成 2(GUI)。返回原值。</summary>
    public static ushort PatchExe(string inputPath, string outputPath)
    {
        var bytes = File.ReadAllBytes(inputPath);
        if (bytes.Length < 0x40) throw new InvalidOperationException("文件太小，不是有效的 PE 文件。");

        int peOffset = BitConverter.ToInt32(bytes, 0x3C);
        if (peOffset <= 0 || peOffset + 24 + 70 > bytes.Length
            || bytes[peOffset] != (byte)'P' || bytes[peOffset + 1] != (byte)'E'
            || bytes[peOffset + 2] != 0 || bytes[peOffset + 3] != 0)
        {
            throw new InvalidOperationException("不是有效的 PE 文件（缺少 PE 头）。");
        }

        int optionOffset = peOffset + 24;
        ushort magic = BitConverter.ToUInt16(bytes, optionOffset);
        if (magic != 0x10B && magic != 0x20B)
            throw new InvalidOperationException($"无法识别的 PE 可选头（magic=0x{magic:X}）。");

        ushort original = BitConverter.ToUInt16(bytes, optionOffset + 0x44);
        bytes[optionOffset + 0x44] = 2;
        bytes[optionOffset + 0x45] = 0;
        File.WriteAllBytes(outputPath, bytes);
        return original;
    }
}

