using System.Text.Json.Serialization;

namespace LineStockMonitor.Models;

public class AnalysisResult
{
    [JsonPropertyName("action")]
    public string Action { get; set; } = "unknown";      // buy / hold / unknown

    [JsonPropertyName("stock_code")]
    public string? StockCode { get; set; }

    [JsonPropertyName("price")]
    public decimal? Price { get; set; }

    [JsonPropertyName("shares")]
    public int Shares { get; set; } = 1;

    [JsonPropertyName("confidence")]
    public double Confidence { get; set; }

    [JsonPropertyName("reason")]
    public string Reason { get; set; } = "";

    [JsonPropertyName("source_text")]
    public string SourceText { get; set; } = "";

    public DateTime DetectedAt { get; set; } = DateTime.Now;
}
