using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using FoG2MedievalJP.Core.Patch;
using FoG2MedievalJP.Core.Steam;

namespace FoG2MedievalJP;

internal sealed class MainForm : Form
{
    private readonly GameInstall _game;
    private readonly Patcher _patcher;
    private readonly string _logFile;
    private readonly object _logFileLock = new();

    private readonly Label _statusLabel = new() { AutoSize = true, Font = new Font("Yu Gothic UI", 12f, FontStyle.Bold), Margin = new Padding(0, 8, 0, 2) };
    private readonly Label _detailLabel = new() { AutoSize = true, MaximumSize = new Size(600, 0), Margin = new Padding(0, 0, 0, 8) };
    private readonly Button _mainButton = new() { AutoSize = false, Size = new Size(260, 52), Font = new Font("Yu Gothic UI", 13f, FontStyle.Bold) };
    private readonly Button _subButton = new() { AutoSize = false, Size = new Size(140, 52), Visible = false };
    private readonly ProgressBar _progress = new() { Dock = DockStyle.Fill, Height = 18, Margin = new Padding(0, 8, 0, 4) };
    private readonly Label _progressLabel = new() { AutoSize = true, ForeColor = SystemColors.GrayText };
    private readonly TextBox _log = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, BackColor = SystemColors.Window };

    private PatchStatus? _status;
    private bool _busy;

    public MainForm(GameInstall game, IPatchAssets assets)
    {
        _game = game;
        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "?";
        var logDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FoG2MedievalJP", "logs");
        Directory.CreateDirectory(logDir);
        _logFile = Path.Combine(logDir, $"{DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}.log");
        _patcher = new Patcher(game, assets, Log, toolVersion: version);

        SuspendLayout();
        // All sizes in this file are for 96 DPI (100%); WinForms scales them to the display when the layout resumes.
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = $"{Program.Title} v{version}";
        Font = new Font("Yu Gothic UI", 9.75f);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        ClientSize = new Size(660, 560);
        try { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!); } catch (Exception) { }

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18, 14, 18, 12), ColumnCount = 1 };
        // The column is the window's width. Without a style it is AutoSize: it takes the widest preferred size of its
        // children, which outgrows the window at 150 % and pushes the log box and progress bar past the right edge.
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // title
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // game info
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // status
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // detail
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // buttons
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // progress
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // progress text
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); // log
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // footer

        root.Controls.Add(new Label
        {
            Text = "Field of Glory II: Medieval 日本語化パッチ",
            AutoSize = true,
            Font = new Font("Yu Gothic UI", 15f, FontStyle.Bold),
        });
        root.Controls.Add(new Label
        {
            Text = $"ゲームフォルダ: {game.Directory}" + (game.BuildId != null ? $"\r\nSteam ビルドID: {game.BuildId}" : ""),
            AutoSize = true,
            MaximumSize = new Size(620, 0),
            ForeColor = SystemColors.GrayText,
            Margin = new Padding(0, 6, 0, 0),
        });
        root.Controls.Add(_statusLabel);
        root.Controls.Add(_detailLabel);

        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, Margin = new Padding(0, 2, 0, 0) };
        _subButton.Margin = new Padding(12, 3, 3, 3);
        buttons.Controls.Add(_mainButton);
        buttons.Controls.Add(_subButton);
        root.Controls.Add(buttons);
        root.Controls.Add(_progress);
        root.Controls.Add(_progressLabel);
        root.Controls.Add(_log);

        var footer = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 6, 0, 0) };
        var readme = new LinkLabel { Text = "説明書（README）", AutoSize = true };
        readme.LinkClicked += (_, _) => OpenReadme();
        var logs = new LinkLabel { Text = "ログフォルダを開く", AutoSize = true, Margin = new Padding(16, 3, 3, 3) };
        logs.LinkClicked += (_, _) => Shell(logDir);
        footer.Controls.Add(readme);
        footer.Controls.Add(logs);
        footer.Controls.Add(new Label
        {
            Text = "本ツールは非公式のファン翻訳です。Slitherine / Byzantine Games とは関係ありません。",
            AutoSize = true,
            ForeColor = SystemColors.GrayText,
            Margin = new Padding(0, 6, 0, 0),
        });
        footer.SetFlowBreak(logs, true);
        root.Controls.Add(footer);
        Controls.Add(root);
        ResumeLayout(false);
        PerformLayout();

        _mainButton.Click += async (_, _) => await OnMainClick();
        _subButton.Click += async (_, _) => await OnSubClick();
        Shown += (_, _) => RefreshStatus();
        FormClosing += (_, e) =>
        {
            if (_busy)
            {
                MessageBox.Show(this, "処理中です。完了するまでお待ちください。", Program.Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                e.Cancel = true;
            }
        };
        Log($"{Text}");
        Log($"ゲームフォルダ: {game.Directory}");
    }

    protected override void OnShown(EventArgs e)
    {
        FitToScreen();
        base.OnShown(e);
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        FitToScreen();
    }

    /// <summary>
    /// The window cannot be resized, and at 175–200 % on a 1080p display it is taller than the screen: the footer
    /// would be out of reach. Shorten it to the screen; the log box, the only stretching row, takes the cut.
    /// </summary>
    private void FitToScreen()
    {
        var area = Screen.FromControl(this).WorkingArea;
        if (Height <= area.Height) return;
        Height = area.Height;
        Top = area.Top;
    }

    private void RefreshStatus()
    {
        try { _status = _patcher.GetStatus(); }
        catch (Exception e)
        {
            Log($"状態の確認に失敗しました: {e.Message}");
            _status = new PatchStatus(PatchState.Interrupted, [e.Message], null, false);
        }

        _subButton.Visible = false;
        switch (_status.State)
        {
            case PatchState.NotApplied:
                _statusLabel.Text = "状態: 日本語化されていません";
                _statusLabel.ForeColor = SystemColors.ControlText;
                _detailLabel.Text = _status.ForeignJapaneseFiles
                    ? "注意: 他の日本語化ファイルが見つかりました。日本語化すると上書きされます（「元に戻す」で現在の状態に戻せます）。"
                    : "「日本語化する」を押すと、ゲームに日本語を追加します。ゲームを終了した状態で実行してください。";
                _mainButton.Text = "日本語化する";
                break;
            case PatchState.Applied:
                var m = _status.Manifest!;
                _statusLabel.Text = "状態: 日本語化済み";
                _statusLabel.ForeColor = Color.SeaGreen;
                _detailLabel.Text = $"適用日時: {m.AppliedAt.LocalDateTime.ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture)}　翻訳済み {m.Stats.Translated:N0} 項目\r\n" +
                                    "ゲームを起動すると日本語で表示されます（言語はゲーム左上の旗ボタンでも切り替えられます）。";
                _mainButton.Text = "元に戻す";
                break;
            case PatchState.NeedsReapply:
                _statusLabel.Text = "状態: 再適用が必要です";
                _statusLabel.ForeColor = Color.DarkOrange;
                _detailLabel.Text = string.Join("\r\n", _status.Reasons) + "\r\n「再適用する」で日本語化をやり直します（元に戻してから適用し直します）。";
                _mainButton.Text = "再適用する";
                _subButton.Text = "元に戻す";
                _subButton.Visible = true;
                break;
            case PatchState.Interrupted:
                _statusLabel.Text = "状態: 前回の処理が完了していません";
                _statusLabel.ForeColor = Color.Firebrick;
                _detailLabel.Text = string.Join("\r\n", _status.Reasons) + "\r\n「元に戻す」で日本語化前の状態に戻してください。";
                _mainButton.Text = "元に戻す";
                break;
        }
        _mainButton.Enabled = !_busy;
        _subButton.Enabled = !_busy;
    }

    private Task OnMainClick() => _status?.State switch
    {
        PatchState.NotApplied or PatchState.NeedsReapply => Run(apply: true),
        _ => Run(apply: false),
    };

    private Task OnSubClick() => Run(apply: false);

    private async Task Run(bool apply)
    {
        if (_busy) return;
        if (Patcher.IsGameRunning())
        {
            MessageBox.Show(this, "Field of Glory II: Medieval が起動中です。ゲームを終了してから、もう一度お試しください。", Program.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        _busy = true;
        _mainButton.Enabled = _subButton.Enabled = false;
        _progress.Value = 0;
        var progress = new Progress<PatchProgress>(p =>
        {
            _progress.Value = Math.Clamp(p.Percent, 0, 100);
            _progressLabel.Text = p.Message;
        });
        string? error = null;
        PatchManifest? applied = null;
        int warnings = 0;
        try
        {
            await Task.Run(() =>
            {
                if (apply) applied = _patcher.Apply(progress);
                else warnings = _patcher.Restore(progress);
            });
        }
        catch (UnauthorizedAccessException e)
        {
            error = "ゲームフォルダへの書き込みが許可されていません。\nツールを右クリックして「管理者として実行」をお試しください。\n\n" + e.Message;
        }
        catch (Exception e)
        {
            error = e.Message;
        }
        finally
        {
            _busy = false;
        }

        if (error != null)
        {
            Log($"エラー: {error}");
            _progressLabel.Text = "エラーが発生しました";
            MessageBox.Show(this, error, Program.Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        else
        {
            _progress.Value = 100;
            var message = !apply
                ? warnings == 0 ? "日本語化を元に戻しました。"
                  : $"日本語化を元に戻しましたが、元に戻せなかったファイルが {warnings} 件あります。\n詳しくはウィンドウ内のログをご覧ください。"
                : applied?.Options != null ? "日本語化が完了しました。\nゲームを起動すると日本語で表示されます。"
                : "日本語化が完了しました。\nゲームを起動したら、ゲーム左上の旗ボタンで言語を「日本語」に切り替えてください。";
            MessageBox.Show(this, message, Program.Title, MessageBoxButtons.OK, warnings == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }
        RefreshStatus();
    }

    private void Log(string message)
    {
        var line = $"[{DateTime.Now:HH:mm:ss}] {message}";
        lock (_logFileLock) // called from the UI thread and from the worker thread
        {
            try { File.AppendAllText(_logFile, line + Environment.NewLine); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        if (IsHandleCreated && InvokeRequired) BeginInvoke(() => AppendLog(line));
        else AppendLog(line);
    }

    private void AppendLog(string line) => _log.AppendText(line + Environment.NewLine);

    private void OpenReadme()
    {
        var local = Path.Combine(AppContext.BaseDirectory, "README.txt");
        if (File.Exists(local)) Shell(local);
        else MessageBox.Show(this, "README.txt が見つかりません。配布 Zip に同梱の README.txt をご覧ください。", Program.Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private static void Shell(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception) { }
    }
}
