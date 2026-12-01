namespace SmapiPatcher;

public sealed class MainForm : Form
{
    private readonly TextBox _folderBox = new();
    private readonly Button _browseButton = new();
    private readonly Button _runButton = new();
    private readonly Button _openButton = new();
    private readonly RichTextBox _output = new();

    public static string PatchDirectory => Path.Combine(AppContext.BaseDirectory, "patch");

    private static readonly Color ColorNormal = Color.FromArgb(222, 222, 228);
    private static readonly Color ColorDim = Color.FromArgb(152, 152, 162);
    private static readonly Color ColorHeader = Color.FromArgb(126, 190, 255);
    private static readonly Color ColorOk = Color.FromArgb(126, 217, 87);
    private static readonly Color ColorWarn = Color.FromArgb(255, 199, 89);
    private static readonly Color ColorError = Color.FromArgb(255, 118, 118);

    public MainForm()
    {
        SuspendLayout();

        Text = "SMAPI 补丁工具";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(560, 460);
        MinimumSize = new Size(545, 400);
        Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        AllowDrop = true;

        var hintLabel = new Label
        {
            Text = "选择包含 StardewModdingAPI.dll 和 StardewModdingAPI.exe 的路径",
            Location = new Point(16, 14),
            AutoSize = true
        };

        _folderBox.Location = new Point(16, 40);
        _folderBox.Size = new Size(400, 26);
        _folderBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        _folderBox.PlaceholderText = "也可以直接把文件夹拖进窗口";
        _folderBox.TextChanged += (_, _) => UpdateRunEnabled();

        _browseButton.Text = "选择文件夹…";
        _browseButton.Location = new Point(424, 39);
        _browseButton.Size = new Size(120, 28);
        _browseButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _browseButton.Click += OnBrowseClicked;

        _runButton.Text = "开始处理";
        _runButton.Location = new Point(276, 414);
        _runButton.Size = new Size(130, 32);
        _runButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        _runButton.Enabled = false;
        _runButton.Click += OnRunClicked;

        _openButton.Text = "打开补丁";
        _openButton.Location = new Point(414, 414);
        _openButton.Size = new Size(130, 32);
        _openButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        _openButton.Enabled = Directory.Exists(PatchDirectory);
        _openButton.Click += (_, _) => OpenPatchFolder();

        var logPanel = new Panel
        {
            Location = new Point(16, 76),
            Size = new Size(528, 326),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom,
            BackColor = Color.FromArgb(26, 26, 30),
            Padding = new Padding(10, 8, 6, 8)
        };

        _output.Dock = DockStyle.Fill;
        _output.BackColor = Color.FromArgb(26, 26, 30);
        _output.ForeColor = ColorNormal;
        _output.Font = new Font("Consolas", 9.5F, FontStyle.Regular, GraphicsUnit.Point);
        _output.BorderStyle = BorderStyle.None;
        _output.ReadOnly = true;
        _output.WordWrap = true;
        _output.ScrollBars = RichTextBoxScrollBars.Vertical;
        _output.DetectUrls = false;
        logPanel.Controls.Add(_output);

        // 添加顺序决定 Tab 顺序：提示 → 文件夹 → 详情窗口 → 两个按钮
        Controls.AddRange(new Control[] { hintLabel, _folderBox, _browseButton, logPanel, _runButton, _openButton });

        DragEnter += OnDragEnter;
        DragDrop += OnDragDrop;
        Load += (_, _) => SuggestDefaultFolder();

        ResumeLayout(false);
    }

    private void SuggestDefaultFolder()
    {
        ClearOutput();
        WriteLine("SMAPI 补丁工具", LogLevel.Header);
        WriteLine("选文件夹 → 开始处理 → 把 patch 里的文件覆盖回去", LogLevel.Dim);

        var baseDir = AppContext.BaseDirectory;
        if (File.Exists(Path.Combine(baseDir, Patcher.DllName)))
        {
            _folderBox.Text = baseDir.TrimEnd(Path.DirectorySeparatorChar);
            _folderBox.SelectionStart = 0;
            _folderBox.SelectionLength = 0;
            WriteLine("已自动填入当前文件夹", LogLevel.Ok);
        }
    }

    private void UpdateRunEnabled()
    {
        var dir = _folderBox.Text.Trim();
        _runButton.Enabled = dir.Length > 0 && Directory.Exists(dir);
    }

    private void OnBrowseClicked(object? sender, EventArgs e)
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "选择包含 StardewModdingAPI.dll / .exe 的文件夹",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = false
        };
        var current = _folderBox.Text.Trim();
        if (Directory.Exists(current)) dialog.SelectedPath = current;
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _folderBox.Text = dialog.SelectedPath;
            UpdateRunEnabled();
        }
    }

    private void OnDragEnter(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true)
            e.Effect = DragDropEffects.Copy;
    }

    private void OnDragDrop(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetData(DataFormats.FileDrop) is not string[] items || items.Length == 0) return;

        var folder = items.FirstOrDefault(Directory.Exists);
        if (folder == null)
        {
            var file = items.FirstOrDefault(File.Exists);
            if (file != null) folder = Path.GetDirectoryName(file);
        }
        if (folder == null) return;

        _folderBox.Text = folder;
        UpdateRunEnabled();
    }

    private void OnRunClicked(object? sender, EventArgs e)
    {
        var folder = _folderBox.Text.Trim();
        if (!Directory.Exists(folder))
        {
            MessageBox.Show(this, "这个文件夹不存在。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        ClearOutput();
        _runButton.Enabled = false;
        _runButton.Text = "处理中…";
        Cursor = Cursors.WaitCursor;
        Application.DoEvents();

        try
        {
            var job = new PatchJob(folder, PatchDirectory, WriteLine);
            bool success = job.Run();
            if (success) _openButton.Enabled = true;
        }
        catch (Exception ex)
        {
            WriteLine("", LogLevel.Info);
            WriteLine("未预期的错误：" + ex.Message, LogLevel.Error);
        }
        finally
        {
            Cursor = Cursors.Default;
            _runButton.Text = "开始处理";
            ScrollToTop();
            UpdateRunEnabled();
        }
    }

    private void OpenPatchFolder()
    {
        if (!Directory.Exists(PatchDirectory)) return;
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = PatchDirectory,
            UseShellExecute = true
        });
    }

    private void ClearOutput()
    {
        _output.Clear();
        _output.SelectionColor = ColorNormal;
    }

    /// <summary>内容通常只有几行、一屏放得下，回到顶部比停在末尾更好看。</summary>
    private void ScrollToTop()
    {
        _output.SelectionStart = 0;
        _output.SelectionLength = 0;
        // ScrollToCaret 会留下几像素偏移，直接用消息滚到最顶
        SendMessage(_output.Handle, WmVScroll, (IntPtr)SbTop, IntPtr.Zero);
    }

    private const int WmVScroll = 0x0115;
    private const int SbTop = 6;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    private void WriteLine(string text, LogLevel level)
    {
        var color = level switch
        {
            LogLevel.Header => ColorHeader,
            LogLevel.Ok => ColorOk,
            LogLevel.Warn => ColorWarn,
            LogLevel.Error => ColorError,
            LogLevel.Dim => ColorDim,
            LogLevel.Detail => ColorDim,
            _ => ColorNormal
        };

        var prefix = level switch
        {
            LogLevel.Ok => "[OK] ",
            LogLevel.Warn => "[!] ",
            LogLevel.Error => "[X] ",
            _ => ""
        };

        _output.SelectionStart = _output.TextLength;
        _output.SelectionLength = 0;
        _output.SelectionColor = color;
        _output.AppendText(prefix + text + Environment.NewLine);
        _output.SelectionColor = ColorNormal;
        _output.ScrollToCaret();
    }
}

