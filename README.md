# SMAPI 补丁工具（SmapiPatcher）

给《星露谷物语》的 SMAPI 打补丁，让它在**小鸡盖世 GameHub（PC 引擎 / Wine）**里
既能被游戏图标直接拉起，又能弹出控制台窗口显示 mod 加载过程。

选一个文件夹，点一下，`patch\` 文件夹里就多出改好的两个文件 —— 拷回去即可。

---

## 为什么需要它

`StardewModdingAPI.exe` 原本是「控制台子系统」程序。GameHub 的直达启动模式不给它分配控制台，
于是 SMAPI 一启动就崩：

```
Unhandled exception. System.IO.IOException: 无效的句柄
   at System.ConsolePal.set_Title(String value)
   at StardewModdingAPI.Program.Main(String[] args)
```

这个工具就干两件事：

| 文件 | 改动 |
|---|---|
| `StardewModdingAPI.dll` | ① 把 9 处会抛 `IOException` 的 `Console` 调用换成空操作<br>② 在 `Program.Main` 开头注入 `kernel32!AllocConsole()`<br>③ 把 `"--no-terminal"` 字面量改掉，让该参数失效 |
| `StardewModdingAPI.exe` | PE 头 `Subsystem` 字段 `3`(Console) → `2`(GUI)，**只改 1 个字节** |

原理细节见 [docs/技术档案.md](docs/技术档案.md)。

---

## 怎么用

1. 运行 `dist\SmapiPatcher.exe`
2. **把游戏文件夹拖进窗口**，或点「选择文件夹…」
   （文件夹里要有 `StardewModdingAPI.dll` 和 `StardewModdingAPI.exe`）
3. 点「开始处理」
4. 打开 `patch\` 文件夹，把里面两个同名文件**覆盖回**刚才那个文件夹

> `patch\` 固定在 **exe 所在目录**下，不管你在哪台机器、哪个路径运行都一样。

### 输出长这样

```
patch\
├─ StardewModdingAPI.dll   改好的，直接覆盖
└─ StardewModdingAPI.exe   改好的，直接覆盖
```

**只有这两个文件**，没有备份、没有日志、没有校验文件 —— 直接用真实文件名输出，
复制过去同名覆盖就行。想留个原始版本的话，覆盖前自己把原文件另存一份。

### 也可以用命令行

```powershell
SmapiPatcher.exe "D:\Steam\steamapps\common\Stardew Valley"
```

退出码 `0` 成功 / `1` 失败。完整日志另存到 `%LOCALAPPDATA%\SmapiPatcher\last-run.log`
（不写进 `patch\`，保持输出目录干净）。

---

## 放回游戏目录

把 `patch\` 里的 **`StardewModdingAPI.dll`** 和 **`StardewModdingAPI.exe`** 同名覆盖回原文件夹。

如果游戏在掌机上（GameHub 的 PC 引擎里），路径是：

```
/sdcard/Documents/Steam/steamapps/common/Stardew Valley/
```

覆盖后**务必确认**：GameHub → 游戏详情 → 更多 → PC引擎设置 → 通用 → **启动参数为空**
（不能有 `--no-terminal`，否则窗口能开但是一片空白）。

---

## 它自己会拦掉的情况

| 情况 | 表现 |
|---|---|
| 文件夹里没有那两个文件 | 直接报错，什么都不做 |
| 只找到 dll | 提示「只改 dll 不会有窗口」，仍继续 |
| 只找到 exe | 提示「只改 exe 仍会崩」，仍继续 |
| dll 已经打过补丁 | 提示后**不再重复注入**，直接复制 |
| exe 已经是 GUI 子系统 | 同上，不重复改 |
| 改完后自检没通过 | 报错，不产出可疑文件 |

---

## 常见问题

**Q：为什么 exe 有 67 MB？**
A：它是自包含单文件，把 .NET 运行时和补丁所需的引用程序集都打包进去了，**目标机器不需要装 .NET**。第一次运行会在 `%LOCALAPPDATA%\SmapiPatcher\` 解压出引用程序集，之后直接复用。

**Q：SMAPI 升级后怎么办？**
A：重新跑一次就行。升级会覆盖那两个文件，补丁丢失 —— 把新文件所在的文件夹再拖进来处理一遍。

**Q：游戏本体升级了要重打吗？**
A：一般不用，游戏本体升级不动 SMAPI 文件。

**Q：会不会动我的存档 / mod？**
A：不会。只读写那两个文件，输出到独立的 `patch\` 文件夹。

**Q：`--no-terminal` 参数还要不要手动删？**
A：补丁已经把它改哑了（SMAPI 不认这个参数），但建议还是在 GameHub 里清空，避免升级后忘掉。

---

## 目录结构

```
GameHub/
├─ README.md                      ← 本文件
├─ SmapiPatcher.slnx              VS 解决方案
├─ dist/
│  └─ SmapiPatcher.exe            ★成品（单文件、自包含、67 MB，双击即用）
├─ src/SmapiPatcher/              源码
│  ├─ Program.cs                    入口（GUI / 命令行双模式）
│  ├─ MainForm.cs                   窗口界面
│  ├─ PatchJob.cs                   处理流程编排
│  ├─ Patcher.cs                    Mono.Cecil 补丁逻辑 + PE 头修改
│  ├─ RefStore.cs                   内嵌引用程序集的解压
│  ├─ SmapiPatcher.csproj
│  └─ refs/                         引用程序集（11 MB，编译时嵌入 exe）
└─ docs/
   └─ 技术档案.md                 根因分析、补丁原理、验证数据
```

整个项目约 **79 MB**，其中 67 MB 是 `dist\SmapiPatcher.exe`，11 MB 是 `src\...\refs\`。
`bin\`、`obj\` 是构建产物，可以随时删（下次编译会重新生成）。

---

## 重新编译

```powershell
cd src\SmapiPatcher
dotnet build -c Release            # 只编译，用于调试

# 生成 dist\SmapiPatcher.exe（单文件、自包含）
dotnet publish -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o ..\..\dist
```

需要 .NET SDK 8 或更高版本。编译完想保持目录干净，删掉 `src\SmapiPatcher\bin` 和 `obj` 即可。


