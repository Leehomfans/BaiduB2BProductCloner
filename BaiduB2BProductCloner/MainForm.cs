using BaiduB2BProductCloner.Models;
using BaiduB2BProductCloner.Services;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace BaiduB2BProductCloner;

public sealed class MainForm : Form
{
    private readonly AppOptions _options = ConfigLoader.Load();
    private readonly BaiduAcgSyncService _syncService = new();

    private readonly WebView2 _browser = new();
    private readonly TextBox _accountNameTextBox = new();
    private readonly TextBox _shopNameTextBox = new();
    private readonly TextBox _memberIdTextBox = new();
    private readonly TextBox _tokenTextBox = new();
    private readonly TextBox _logTextBox = new();
    private readonly Button _userInfoButton = new();
    private readonly Button _syncButton = new();
    private readonly Button _homeButton = new();
    private readonly Label _statusLabel = new();

    private CancellationTokenSource? _syncCancellation;

    public MainForm()
    {
        Text = "百度爱采购后台产品同步入库";
        Width = 1360;
        Height = 880;
        MinimumSize = new Size(1160, 780);
        StartPosition = FormStartPosition.CenterScreen;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? Icon;

        BuildLayout();
        Load += MainForm_Load;
        FormClosing += MainForm_FormClosing;
    }

    private async void MainForm_Load(object? sender, EventArgs e)
    {
        await InitializeBrowserAsync();
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 132));

        var toolbar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(10, 8, 10, 6),
            ColumnCount = 6,
            RowCount = 1
        };
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 240));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 105));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 128));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220));
        toolbar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        AddLabel(toolbar, "搜了网账号", 0, 0);
        _accountNameTextBox.Dock = DockStyle.Fill;
        _accountNameTextBox.PlaceholderText = "deruikangfu";
        toolbar.Controls.Add(_accountNameTextBox, 1, 0);

        _shopNameTextBox.Visible = false;
        _memberIdTextBox.Visible = false;
        _tokenTextBox.Visible = false;

        _homeButton.Text = "打开后台";
        _homeButton.Dock = DockStyle.Fill;
        _homeButton.Click += HomeButton_Click;
        toolbar.Controls.Add(_homeButton, 2, 0);

        _userInfoButton.Text = "读取登录信息";
        _userInfoButton.Dock = DockStyle.Fill;
        _userInfoButton.Click += UserInfoButton_Click;
        toolbar.Controls.Add(_userInfoButton, 3, 0);

        _syncButton.Text = "同步入库";
        _syncButton.Dock = DockStyle.Fill;
        _syncButton.Click += SyncButton_Click;
        toolbar.Controls.Add(_syncButton, 4, 0);

        _statusLabel.Text = "等待登录";
        _statusLabel.Dock = DockStyle.Fill;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        toolbar.Controls.Add(_statusLabel, 5, 0);

        _browser.Dock = DockStyle.Fill;

        _logTextBox.Dock = DockStyle.Fill;
        _logTextBox.Multiline = true;
        _logTextBox.ReadOnly = true;
        _logTextBox.ScrollBars = ScrollBars.Vertical;
        _logTextBox.Font = new Font("Consolas", 9F);

        root.Controls.Add(toolbar, 0, 0);
        root.Controls.Add(_browser, 0, 1);
        root.Controls.Add(_logTextBox, 0, 2);
        Controls.Add(root);
    }

    private static void AddLabel(TableLayoutPanel parent, string text, int column, int row)
    {
        parent.Controls.Add(new Label
        {
            Text = text,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        }, column, row);
    }

    private async Task InitializeBrowserAsync()
    {
        try
        {
            Log("正在初始化内嵌浏览器...");
            var userDataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "BaiduB2BProductCloner",
                "WebView2");

            Directory.CreateDirectory(userDataFolder);
            var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: userDataFolder);
            await _browser.EnsureCoreWebView2Async(environment);

            _browser.CoreWebView2.Settings.AreDevToolsEnabled = true;
            _browser.CoreWebView2.NavigationCompleted += Browser_NavigationCompleted;
            _browser.Source = new Uri(_options.StartUrl);

            Log($"已打开：{_options.StartUrl}");
            Log("请先登录 b2bwork.baidu.com，登录后只需输入搜了网账号，再点击“同步入库”。数据库连接从环境变量 DEPLOYDB_CONN 读取。");
        }
        catch (Exception ex)
        {
            Log($"浏览器初始化失败：{ex.Message}");
            MessageBox.Show(this, ex.Message, "初始化失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void Browser_NavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        _statusLabel.Text = e.IsSuccess ? $"已加载：{_browser.Source?.Host}" : "页面加载失败";
    }

    private void HomeButton_Click(object? sender, EventArgs e)
    {
        _browser.CoreWebView2?.Navigate(_options.StartUrl);
    }

    private async void UserInfoButton_Click(object? sender, EventArgs e)
    {
        await LoadUserInfoToFormAsync(CancellationToken.None);
    }

    private async Task LoadUserInfoToFormAsync(CancellationToken cancellationToken)
    {
        if (_browser.CoreWebView2 is null)
        {
            MessageBox.Show(this, "浏览器还没有初始化完成。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        try
        {
            SetBusy(true);
            Log("正在调用 getUserInfo 读取企业信息...");
            var userInfo = await _syncService.GetUserInfoAsync(_browser, cancellationToken);
            _shopNameTextBox.Text = userInfo.EnterpriseName;
            _memberIdTextBox.Text = userInfo.MemberId > 0 ? userInfo.MemberId.ToString() : "";
            _tokenTextBox.Text = userInfo.Token;
            Log($"已读取：{userInfo.EnterpriseName}，MemberId={userInfo.MemberId}");
        }
        catch (Exception ex)
        {
            Log($"读取登录信息失败：{ex.Message}");
            MessageBox.Show(this, ex.Message, "读取失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void SyncButton_Click(object? sender, EventArgs e)
    {
        if (_browser.CoreWebView2 is null)
        {
            MessageBox.Show(this, "浏览器还没有初始化完成。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var accountName = _accountNameTextBox.Text.Trim();
        var connectionString = _options.ConnectionString.Trim();

        if (string.IsNullOrWhiteSpace(accountName))
        {
            MessageBox.Show(this, "请填写搜了网账号名。", "缺少账号", MessageBoxButtons.OK, MessageBoxIcon.Information);
            _accountNameTextBox.Focus();
            return;
        }

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            MessageBox.Show(this, "请先配置环境变量 DEPLOYDB_CONN。", "缺少数据库连接", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        _syncCancellation?.Cancel();
        _syncCancellation = new CancellationTokenSource();

        try
        {
            SetBusy(true);
            Log("开始读取 Cookie、企业信息并同步百度爱采购在线产品...");

            int.TryParse(_memberIdTextBox.Text.Trim(), out var memberId);
            var result = await _syncService.SyncAsync(
                _browser,
                accountName,
                _shopNameTextBox.Text.Trim(),
                memberId,
                _tokenTextBox.Text.Trim(),
                connectionString,
                Log,
                _syncCancellation.Token);

            Log($"完成：百度总数 {result.TotalFromBaidu}，详情 {result.DetailCount}，新增 {result.InsertedCount}，跳过 {result.SkippedCount}。");
            MessageBox.Show(this, $"同步完成，新增 {result.InsertedCount} 条。", "完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (OperationCanceledException)
        {
            Log("操作已取消。");
        }
        catch (Exception ex)
        {
            Log($"同步失败：{ex.Message}");
            MessageBox.Show(this, ex.Message, "同步失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void MainForm_FormClosing(object? sender, FormClosingEventArgs e)
    {
        _syncCancellation?.Cancel();
        _syncCancellation?.Dispose();
    }

    private void SetBusy(bool busy)
    {
        _syncButton.Enabled = !busy;
        _homeButton.Enabled = !busy;
        _userInfoButton.Enabled = !busy;
        _accountNameTextBox.Enabled = !busy;
        _shopNameTextBox.Enabled = !busy;
        _memberIdTextBox.Enabled = !busy;
        _tokenTextBox.Enabled = !busy;
        _statusLabel.Text = busy ? "正在处理..." : "就绪";
        Cursor = busy ? Cursors.WaitCursor : Cursors.Default;
    }

    private void Log(string message)
    {
        if (InvokeRequired)
        {
            BeginInvoke(() => Log(message));
            return;
        }

        _logTextBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
    }
}
