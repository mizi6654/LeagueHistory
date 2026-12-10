using System.Text.Json;

namespace League.ChatTranslate.Helpers
{
    public static class DeepSeekTokenHelper
    {
        /// <summary>从 localStorage 原样或 JSON 中取出真正的 Bearer token。</summary>
        public static string Normalize(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            raw = raw.Trim();
            if (raw.StartsWith('{'))
            {
                try
                {
                    using var doc = JsonDocument.Parse(raw);
                    if (doc.RootElement.TryGetProperty("value", out var v))
                        return v.GetString()?.Trim() ?? "";
                }
                catch { /* 当普通字符串 */ }
            }
            // 已是纯 token
            return raw;
        }
    }
}
