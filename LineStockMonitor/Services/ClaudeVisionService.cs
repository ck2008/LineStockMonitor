using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LineStockMonitor.Models;

namespace LineStockMonitor.Services;

public class ClaudeVisionService : IDisposable
{
    private readonly HttpClient _http;

    private const string SystemPrompt = """
        你是一位台灣股票訊號辨識專家。
        你收到的是 LINE 聊天室的截圖，裡面可能包含老師傳來的股票操作訊號。

        請判斷截圖中是否有明確的「買進股票」訊號，只回傳以下 JSON 格式，不要任何其他文字：
        {
          "action": "buy | hold | unknown",
          "stock_code": "台股四碼代號，例如 2330，若無則 null",
          "price": 建議買進價（數字），無則 null,
          "shares": 建議張數（整數），無明確說明則預設 1,
          "confidence": 0.0 到 1.0 之間的數字,
          "reason": "判斷依據，50字內",
          "source_text": "截圖中看到的關鍵文字"
        }

        判斷為 buy 的依據（符合其中一項即可）：
        - 文字含「買進」「進場」「買」「Call」「做多」「強力買推」等明確指令
        - K線圖有箭頭標示買點，且能識別股票代號
        - 文字明確含 股票代號 + 價格 + 買進指示

        若截圖是一般聊天文字、沒有股票訊號、圖片不清楚或無法判斷，回傳 action: unknown。
        只回傳 JSON，不要 markdown 符號。
        """;

    public ClaudeVisionService(string apiKey)
    {
        _http = new HttpClient();
        _http.DefaultRequestHeaders.Add("x-api-key", apiKey);
        _http.DefaultRequestHeaders.Add("anthropic-version", "2023-06-01");
        _http.Timeout = TimeSpan.FromSeconds(30);
    }

    public async Task<AnalysisResult> AnalyzeAsync(string base64Jpeg,
        CancellationToken ct = default)
    {
        var requestBody = new
        {
            model = "claude-opus-4-6",
            max_tokens = 512,
            system = SystemPrompt,
            messages = new[]
            {
                new
                {
                    role = "user",
                    content = new object[]
                    {
                        new
                        {
                            type = "image",
                            source = new
                            {
                                type = "base64",
                                media_type = "image/jpeg",
                                data = base64Jpeg
                            }
                        },
                        new
                        {
                            type = "text",
                            text = "請分析這個 LINE 截圖，判斷是否有買進股票的指示。"
                        }
                    }
                }
            }
        };

        var json = JsonSerializer.Serialize(requestBody);
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        var response = await _http.PostAsync(
            "https://api.anthropic.com/v1/messages", content, ct);
        var responseJson = await response.Content.ReadAsStringAsync(ct);

        if (!response.IsSuccessStatusCode)
            throw new Exception($"Claude API 錯誤 {response.StatusCode}：{responseJson}");

        using var doc = JsonDocument.Parse(responseJson);
        var text = doc.RootElement
            .GetProperty("content")[0]
            .GetProperty("text")
            .GetString() ?? "";

        // 清理可能的 markdown code block
        text = text.Trim();
        if (text.StartsWith("```"))
        {
            var lines = text.Split('\n');
            text = string.Join('\n',
                lines.Skip(1).TakeWhile(l => !l.TrimStart().StartsWith("```")));
        }
        text = text.Trim();

        try
        {
            var opts = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                NumberHandling = JsonNumberHandling.AllowReadingFromString
            };
            return JsonSerializer.Deserialize<AnalysisResult>(text, opts)
                   ?? new AnalysisResult { Reason = "反序列化回傳 null" };
        }
        catch (Exception ex)
        {
            return new AnalysisResult
            {
                Action = "unknown",
                Reason = $"JSON 解析失敗：{ex.Message}",
                SourceText = text
            };
        }
    }

    public void Dispose() => _http.Dispose();
}
