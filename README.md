# LINE 股票訊號監控

監控 LINE Desktop 聊天室，自動偵測買進股票訊號圖片並透過 Claude Vision 分析。

## 系統需求

- Windows 10 / 11
- .NET 8.0 SDK（https://dotnet.microsoft.com/download）
- LINE Desktop 已安裝並登入
- Anthropic API Key（https://console.anthropic.com）

## 快速開始

### 1. 設定 API Key

開啟 `LineStockMonitor/appsettings.json`，填入你的 Anthropic API Key：

```json
{
  "AnthropicApiKey": "sk-ant-你的金鑰"
}
```

### 2. 建置與執行

```bash
cd LineStockMonitor
dotnet run --project LineStockMonitor
```

或用 Visual Studio 2022 開啟 `LineStockMonitor.sln` 直接執行。

### 3. 使用步驟

1. 開啟 LINE Desktop，切換到老師的聊天室（讓該聊天室顯示在螢幕上）
2. 啟動程式，點「▶ 開始監控」
3. 程式每隔幾秒截取 LINE 聊天區域，畫面有變化才呼叫 Claude 分析
4. 偵測到買進訊號時，右側面板顯示結果，並記錄到下方列表

## 功能說明

| 功能 | 說明 |
|------|------|
| 開始監控 | 定時截圖並分析，間隔可設定 |
| 立即截圖 | 手動觸發一次截圖分析 |
| 儲存截圖 | 將最新截圖存成 JPEG 檔案 |
| 信心門檻 | 低於此值的買進訊號會被降級為「觀望」 |
| 儲存截圖 debug | 每次截圖都存到 `debug_shots/` 資料夾 |

## 截圖範圍說明

程式預設截取 LINE 視窗右側 70%（聊天內容區），若你的 LINE 視窗版面比例不同，
可調整 `Services/ScreenshotService.cs` 中的比例值：

```csharp
int chatX = rect.Left + (int)(winW * 0.30);  // 左側聯絡人列寬度比例
int chatH = winH - 130;                       // 底部輸入框高度
```

建議先勾選「儲存截圖 debug」看看截到的範圍是否正確。

## 注意事項

- LINE Desktop 視窗不能最小化（最小化後無法截圖）
- 截圖時 LINE 聊天室要保持在最前景顯示目標聊天室
- 建議先觀察幾天確認分析準確率，再考慮接入自動下單

## 後續擴充：接入券商下單

在 `MainWindow.xaml.cs` 的以下位置加入下單呼叫：

```csharp
if (result.Action == "buy")
{
    _history.Insert(0, result);
    // TODO: 在此呼叫券商 API 下單
    // await _broker.PlaceOrderAsync(result.StockCode, result.Shares, result.Price);
}
```
