using System.Collections.ObjectModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using LineStockMonitor.Models;
using LineStockMonitor.Services;
using Microsoft.Extensions.Configuration;

namespace LineStockMonitor;

public partial class MainWindow : Window
{
    private readonly LineWindowMonitor _lineMonitor = new();
    private readonly ScreenshotService _screenshot = new();
    private ClaudeVisionService? _claude;
    private DispatcherTimer? _timer;
    private string _lastHash = "";
    private Bitmap? _lastBitmap;
    private readonly ObservableCollection<AnalysisResult> _history = new();
    private CancellationTokenSource _cts = new();

    public MainWindow()
    {
        InitializeComponent();
        LvHistory.ItemsSource = _history;
        LoadConfig();
        CheckLineWindow();
    }

    private void LoadConfig()
    {
        try
        {
            var config = new ConfigurationBuilder()
                .SetBasePath(AppDomain.CurrentDomain.BaseDirectory)
                .AddJsonFile("appsettings.json", optional: false)
                .Build();
            var apiKey = config["AnthropicApiKey"] ?? "";

            if (string.IsNullOrWhiteSpace(apiKey) || apiKey.StartsWith("sk-ant-請填入"))
            {
                MessageBox.Show(
                    "請先開啟 appsettings.json，填入你的 AnthropicApiKey。\n\n" +
                    "格式：{ \"AnthropicApiKey\": \"sk-ant-xxxx...\" }",
                    "尚未設定 API Key", MessageBoxButton.OK, MessageBoxImage.Warning);
                BtnStart.IsEnabled = false;
                BtnCapture.IsEnabled = false;
                return;
            }
            _claude = new ClaudeVisionService(apiKey);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"讀取 appsettings.json 失敗：{ex.Message}", "設定錯誤");
            BtnStart.IsEnabled = false;
        }
    }

    private void CheckLineWindow()
    {
        var hwnd = _lineMonitor.FindLineWindow();
        if (hwnd != IntPtr.Zero)
        {
            var title = _lineMonitor.GetWindowTitle(hwnd);
            TxtWindowInfo.Text = $"✓ 已找到 {title}";
        }
        else
        {
            TxtWindowInfo.Text = "⚠ 未偵測到 LINE Desktop";
        }
    }

    // ── 開始監控 ──────────────────────────────────────
    private void BtnStart_Click(object sender, RoutedEventArgs e)
    {
        if (_claude == null) return;

        var hwnd = _lineMonitor.FindLineWindow();
        if (hwnd == IntPtr.Zero)
        {
            MessageBox.Show("找不到 LINE 視窗，請先開啟 LINE Desktop 並切換到目標聊天室。",
                "找不到 LINE", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        int interval = int.TryParse(TxtInterval.Text, out var iv) ? Math.Max(1, iv) : 3;
        _cts = new CancellationTokenSource();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(interval) };
        _timer.Tick += async (_, _) => await DoMonitorCycle();
        _timer.Start();

        BtnStart.IsEnabled = false;
        BtnStop.IsEnabled = true;
        SetStatus("監控中", "#388E3C", "#E8F5E9");
    }

    // ── 停止監控 ──────────────────────────────────────
    private void BtnStop_Click(object sender, RoutedEventArgs e)
    {
        _timer?.Stop();
        _cts.Cancel();
        BtnStart.IsEnabled = true;
        BtnStop.IsEnabled = false;
        SetStatus("已停止", "#757575", "#F5F5F5");
    }

    // ── 立即截圖 ──────────────────────────────────────
    private async void BtnCapture_Click(object sender, RoutedEventArgs e)
    {
        BtnCapture.IsEnabled = false;
        await DoMonitorCycle(forceAnalyze: true);
        BtnCapture.IsEnabled = true;
    }

    // ── 儲存截圖 ──────────────────────────────────────
    private void BtnSaveShot_Click(object sender, RoutedEventArgs e)
    {
        if (_lastBitmap == null)
        {
            MessageBox.Show("尚無截圖，請先執行截圖。");
            return;
        }
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            FileName = $"shot_{DateTime.Now:yyyyMMdd_HHmmss}",
            DefaultExt = ".jpg",
            Filter = "JPEG Image|*.jpg"
        };
        if (dlg.ShowDialog() == true)
        {
            _lastBitmap.Save(dlg.FileName, ImageFormat.Jpeg);
            MessageBox.Show($"已儲存到：{dlg.FileName}");
        }
    }

    // ── 清除記錄 ──────────────────────────────────────
    private void BtnClear_Click(object sender, RoutedEventArgs e)
    {
        _history.Clear();
    }

    // ── 核心：截圖 + 分析 ──────────────────────────────
    private async Task DoMonitorCycle(bool forceAnalyze = false)
    {
        if (_claude == null) return;

        var hwnd = _lineMonitor.FindLineWindow();
        if (hwnd == IntPtr.Zero)
        {
            SetStatus("找不到 LINE", "#E53935", "#FFEBEE");
            return;
        }

        Bitmap? bmp = null;
        try
        {
            bmp = _screenshot.CaptureLineChat(hwnd);
            if (bmp == null) return;

            // 暫存給「儲存截圖」使用
            _lastBitmap?.Dispose();
            _lastBitmap = (Bitmap)bmp.Clone();

            // 更新預覽
            UpdatePreview(bmp);
            TxtNoPreview.Visibility = Visibility.Collapsed;

            // 比對 hash，沒變化就不送 API
            var hash = _screenshot.ComputeHash(bmp);
            if (!forceAnalyze && hash == _lastHash) return;
            _lastHash = hash;

            // 儲存 debug 截圖
            if (ChkSaveDebug.IsChecked == true)
                _screenshot.SaveDebugShot(bmp);

            SetStatus("分析中…", "#F57C00", "#FFF3E0");

            var b64 = _screenshot.ToBase64Jpeg(bmp);
            var result = await _claude.AnalyzeAsync(b64, _cts.Token);
            result.DetectedAt = DateTime.Now;

            // 信心門檻過濾
            double threshold = double.TryParse(TxtConfidence.Text, out var t) ? t : 0.75;
            if (result.Action == "buy" && result.Confidence < threshold)
            {
                result.Reason = $"[信心 {result.Confidence:P0} 低於門檻 {threshold:P0}] " + result.Reason;
                result.Action = "hold";
            }

            UpdateResultPanel(result);

            if (result.Action == "buy")
                _history.Insert(0, result);

            SetStatus(_timer?.IsEnabled == true ? "監控中" : "已停止",
                      _timer?.IsEnabled == true ? "#388E3C" : "#757575",
                      _timer?.IsEnabled == true ? "#E8F5E9" : "#F5F5F5");
        }
        catch (OperationCanceledException)
        {
            // 正常停止
        }
        catch (Exception ex)
        {
            var msg = ex.Message.Length > 60 ? ex.Message[..60] + "…" : ex.Message;
            SetStatus($"錯誤：{msg}", "#E53935", "#FFEBEE");
        }
        finally
        {
            bmp?.Dispose();
        }
    }

    // ── UI 輔助 ──────────────────────────────────────
    private void SetStatus(string text, string fg, string bg)
    {
        StatusBadge.Text = $"● {text}";
        StatusBadge.Foreground = new System.Windows.Media.SolidColorBrush(
            (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(fg));
        StatusBorder.Background = new System.Windows.Media.SolidColorBrush(
            (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(bg));
    }

    private void UpdatePreview(Bitmap bmp)
    {
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        ms.Seek(0, SeekOrigin.Begin);
        var bi = new BitmapImage();
        bi.BeginInit();
        bi.StreamSource = ms;
        bi.CacheOption = BitmapCacheOption.OnLoad;
        bi.EndInit();
        bi.Freeze();
        ImgPreview.Source = bi;
    }

    private void UpdateResultPanel(AnalysisResult r)
    {
        switch (r.Action)
        {
            case "buy":
                TxtAction.Text = "🟢 買進";
                TxtAction.Foreground = System.Windows.Media.Brushes.White;
                ActionBadge.Background = new System.Windows.Media.SolidColorBrush(
                    System.Windows.Media.Color.FromRgb(56, 142, 60));
                break;
            case "hold":
                TxtAction.Text = "🟡 觀望";
                TxtAction.Foreground = System.Windows.Media.Brushes.White;
                ActionBadge.Background = new System.Windows.Media.SolidColorBrush(
                    System.Windows.Media.Color.FromRgb(245, 124, 0));
                break;
            default:
                TxtAction.Text = "⚪ 無訊號";
                TxtAction.Foreground = new System.Windows.Media.SolidColorBrush(
                    System.Windows.Media.Color.FromRgb(85, 85, 85));
                ActionBadge.Background = new System.Windows.Media.SolidColorBrush(
                    System.Windows.Media.Color.FromRgb(245, 245, 245));
                break;
        }

        TxtStockCode.Text = r.StockCode ?? "—";
        TxtPrice.Text = r.Price.HasValue ? $"{r.Price:N2} 元" : "市價";
        PbConfidence.Value = r.Confidence;
        TxtConfidenceVal.Text = $"{r.Confidence:P0}";
        TxtReason.Text = string.IsNullOrEmpty(r.Reason) ? "—" : r.Reason;
        TxtSourceText.Text = string.IsNullOrEmpty(r.SourceText) ? "—" : r.SourceText;
    }

    protected override void OnClosed(EventArgs e)
    {
        _timer?.Stop();
        _cts.Cancel();
        _claude?.Dispose();
        _lastBitmap?.Dispose();
        base.OnClosed(e);
    }
}
