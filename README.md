# SMAPI 补丁工具

给《星露谷物语》的 模组加载器SMAPI 打补丁，使其在盖世模拟器里，能被游戏图标直接拉起，并弹出控制台窗口显示 mod 加载过程。



## 项目介绍

`StardewModdingAPI.exe` 原本是「控制台子系统」程序。盖世模拟器的直达启动模式不给它分配控制台，于是 SMAPI 一启动就崩：

```
Unhandled exception. System.IO.IOException: 无效的句柄
   at System.ConsolePal.set_Title(String value)
   at StardewModdingAPI.Program.Main(String[] args)
```

原理详见 [docs/技术档案.md](docs/技术档案.md)，实现方式：

| 文件 | 修改 |
|---|---|
| `StardewModdingAPI.dll` | ① 把 9 处会抛 `IOException` 的 `Console` 调用换成空操作<br>② 在 `Program.Main` 开头注入 `kernel32!AllocConsole()`<br>③ 把 `"--no-terminal"` 字面量改掉，让该参数失效 |
| `StardewModdingAPI.exe` | PE 头 `Subsystem` 字段 `3`(Console) → `2`(GUI)，只改 1 个字节 |



## 使用方法



### GUI使用

1. 双击运行 `dist\SmapiPatcher.exe`。
2. 把游戏文件夹拖进窗口，或点击”选择文件夹“，注意路径内必须包含 `StardewModdingAPI.dll` 和 `StardewModdingAPI.exe`文件。
3. 点击”开始处理“。
4. 点击”打开补丁“，复制里面文件并覆盖原始文件。



### 命令行使用

```powershell
SmapiPatcher.exe "D:\Steam\steamapps\common\Stardew Valley"
```

退出码 `0` 成功 / `1` 失败，完整日志另存到 `%LOCALAPPDATA%\SmapiPatcher\last-run.log`。



### 注意事项

1. 把 `patch\` 里的同名文件覆盖回原文件夹。
2. 覆盖后**务必确认**：盖世游戏 → 游戏详情 → 更多 → PC引擎设置 → 通用 → **启动参数为空**（不能有 `--no-terminal`，否则窗口能开但是一片空白）。



## 特殊情况

| 情况 | 表现 |
|---|---|
| 文件夹里没有那两个文件 | 直接报错，什么都不做 |
| 只找到 dll | 提示「只改 dll 不会有窗口」，仍继续 |
| 只找到 exe | 提示「只改 exe 仍会崩」，仍继续 |
| dll 已经打过补丁 | 提示后**不再重复注入**，直接复制 |
| exe 已经是 GUI 子系统 | 同上，不重复改 |
| 改完后自检没通过 | 报错，不产出文件 |



## 常见问题

**Q：为什么 exe 有 67 MB？**<br>
A：它是自包含单文件，把 .NET 运行时和补丁所需的引用程序集都打包进去了，目标机器不需要装 .NET（第一次运行会在 `%LOCALAPPDATA%\SmapiPatcher\` 解压出引用程序集，之后直接复用）。


**Q：SMAPI 升级后怎么办？**<br>
A：升级会覆盖那两个文件，补丁丢失 —— 把新文件所在的文件夹再拖进来处理一遍。


**Q：游戏本体升级了要重打吗？**<br>
A：一般不用，游戏本体升级不动 SMAPI 文件。


**Q：会不会动我的存档 / mod？**<br>
A：只读那两个文件，并输出到独立的 `patch\` 文件夹。



## 编译

> 版权原因，仓库不包含任何游戏或 SMAPI 的 DLL。编译前需从你自己已安装的游戏目录把引用程序集取过来，否则编出来的 exe 无法解析类型。

```powershell
# 1、从本地游戏目录收集 refs（只需做一次；游戏或 SMAPI 升级后重跑一次）
.\tools\get-refs.ps1 -GameDir "D:\Steam\steamapps\common\Stardew Valley"

# 2、编译
cd src\SmapiPatcher
dotnet build -c Release     # 只编译，用于调试

# 3、生成 dist\SmapiPatcher.exe（单文件、自包含）
dotnet publish -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o ..\..\dist
```

需要 .NET SDK 8 或更高版本，编译完想保持目录干净，删掉 `src\SmapiPatcher\bin` 和 `obj` 即可。



## 许可证

本项目源码采用 [MIT License](LICENSE)



## 免责声明

- 本项目是非官方工具，与 ConcernedApe（《星露谷物语》作者）、SMAPI 作者 Pathoschild、小鸡盖世 GameHub 均无关联。
- 工具只在本机修改你自己合法持有的文件，不包含、不传播任何游戏资源。
- 修改后的 SMAPI 文件仍受其原始许可证约束，请遵守对应条款。
- 使用风险自负，修改前请自行备份原始文件。
