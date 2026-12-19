using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using League.ChatTranslate.Helpers;

namespace League.ChatTranslate.Services;

public class DeepSeekWebRecognizer : IChatRecognizer
{
    public string Name => "DeepSeek 网页版";

    private const string Base = "https://chat.deepseek.com";
    private readonly string _tokenRaw;
    private readonly string _cookie;
    private static readonly HttpClient Http = CreateClient();
    private static string? _cachedSessionId;
    private static string? _cachedSessionToken; // 换号要失效

    private readonly string? _ocrPromptOverride;
    private readonly string? _translatePromptOverride;

    public const string DefaultOcrPrompt =
        "这是《英雄联盟》游戏内【聊天记录】截图（半透明黑底区域）。" +
        "只抄写聊天消息行：带[队伍]/[全部]等频道前缀的，或「玩家名: 内容」形式的对话，以及聊天框内的系统提示句。" +
        "不要抄写：英雄头顶名字、血条、技能名、小地图、击杀横幅、与聊天气泡无关的浮动字。" +
        "若某行是场景里的单位名称而不是聊天记录，直接丢弃。" +
        "按从上到下顺序，一行一条，仅用换行分隔；不翻译、不解释、无序号、无 markdown。" +
        "顶部/底部被裁切的半行丢弃，不要补全。";

    public const string DefaultTranslatePrompt =
        "将下列《英雄联盟》聊天记录全部翻译为【{targetLang}】。" +
        "要求：每一行都保留；外文必须译出；已是目标语的句子保持原样；" +
        "玩家名、英雄名、[队伍]/[全部]等标记可保留；不要合并行、不要解释、不要 markdown。\n\n" +
        "{source}";

    private static readonly HashSet<string> StatusTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "FINISHED", "FINISH", "DONE", "READY", "SUCCESS", "PENDING", "FAILED",
        "CLOSE", "CLOSED", "ERROR", "STOP", "WIP"
    };

    //public DeepSeekWebRecognizer(string userTokenOrJson, string? cookie = null)
    //{
    //    _tokenRaw = userTokenOrJson ?? "";
    //    _cookie = cookie ?? "";
    //}
    public DeepSeekWebRecognizer(
    string userTokenOrJson,
    string? cookie = null,
    string? ocrPrompt = null,
    string? translatePromptTemplate = null)
    {
        _tokenRaw = userTokenOrJson ?? "";
        _cookie = cookie ?? "";
        _ocrPromptOverride = string.IsNullOrWhiteSpace(ocrPrompt) ? null : ocrPrompt.Trim();
        _translatePromptOverride = string.IsNullOrWhiteSpace(translatePromptTemplate)
            ? null
            : translatePromptTemplate.Trim();
    }

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(120) };
        c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
        c.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "*/*");
        c.DefaultRequestHeaders.TryAddWithoutValidation("Origin", Base);
        c.DefaultRequestHeaders.TryAddWithoutValidation("Referer", Base + "/");
        return c;
    }

    public async Task<string> RecognizeAsync(
        byte[] imagePng,
        IProgress<string>? progress = null,
        CancellationToken ct = default)
    {
        var token = DeepSeekTokenHelper.Normalize(_tokenRaw);
        Debug.WriteLine($"[DeepSeekWeb] tokenLen={token.Length} cookieLen={_cookie.Length} img={imagePng?.Length ?? 0}");

        if (string.IsNullOrEmpty(token) || token.Length < 16)
            return "错误：未配置有效 userToken";
        if (imagePng == null || imagePng.Length < 100)
            return "错误：截图为空";

        try
        {
            progress?.Report("识别中…（创建会话）");
            //var sessionId = await CreateSessionAsync(token, ct);
            var sessionId = await GetOrCreateSessionAsync(token, ct);   // 复用 sessionId
            Debug.WriteLine($"[DeepSeekWeb] sessionId={sessionId}");
            if (string.IsNullOrEmpty(sessionId))
                return "错误：创建会话失败，请重新登录";

            progress?.Report("识别中…（上传图片）");
            var fileId = await UploadImageAsync(token, imagePng, sessionId, ct);
            Debug.WriteLine($"[DeepSeekWeb] fileId={fileId}");
            if (string.IsNullOrEmpty(fileId))
                return "错误：图片上传失败（可能 PoW 或风控）";

            progress?.Report("识别中…（等待解析）");
            var ok = await WaitFileReadyAsync(token, fileId, ct);
            Debug.WriteLine($"[DeepSeekWeb] fileReady={ok}");
            if (!ok)
                return "错误：文件处理超时或失败";

            progress?.Report("识别中…（生成中）");
            var prompt = _ocrPromptOverride ?? DefaultOcrPrompt;
            var text = await CompleteAsync(token, sessionId, fileId, prompt, progress, ct);
            text = NormalizeChatLines(text);
            Debug.WriteLine("[DeepSeekWeb] preview=" + EscapePreview(text));
            Debug.WriteLine($"[DeepSeekWeb] resultLen={text.Length}");
            return string.IsNullOrWhiteSpace(text) ? "（模型未返回文字）" : text.Trim();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[DeepSeekWeb] {ex}");
            return "错误：" + ex.Message;
        }
    }

    private static string NormalizeChatLines(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        text = text.Replace("\r\n", "\n").Replace('\r', '\n').Replace("```", "");
        var lines = text.Split('\n')
            .Select(l => l.TrimEnd())
            .Where(l => !string.IsNullOrWhiteSpace(l));
        return string.Join("\r\n", lines);
    }

    private static string EscapePreview(string text)
    {
        var t = text.Length <= 160 ? text : text[..160];
        return t.Replace("\r", "\\r").Replace("\n", "\\n");
    }

    // ---------- Session ----------
    private async Task<string?> CreateSessionAsync(string token, CancellationToken ct)
    {
        using var req = NewJsonRequest(HttpMethod.Post, "/api/v0/chat_session/create", token, "{}");
        using var resp = await Http.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        Debug.WriteLine($"[DeepSeekWeb] create_session HTTP={(int)resp.StatusCode} body={Truncate(body, 300)}");
        if (!resp.IsSuccessStatusCode)
            throw new Exception($"create_session {(int)resp.StatusCode}: {Truncate(body, 180)}");

        using var doc = JsonDocument.Parse(body);
        var biz = doc.RootElement.GetProperty("data").GetProperty("biz_data");
        if (biz.TryGetProperty("chat_session", out var cs) && cs.TryGetProperty("id", out var id1))
            return id1.GetString();
        if (biz.TryGetProperty("id", out var id2))
            return id2.GetString();
        return null;
    }

    // ---------- Upload ----------
    private async Task<string?> UploadImageAsync(string token, byte[] png, string sessionId, CancellationToken ct)
    {
        var pow = await CreateAndSolvePowAsync(token, "/api/v0/file/upload_file", ct);
        Debug.WriteLine($"[DeepSeekWeb] upload pow ok={pow != null}");
        if (string.IsNullOrEmpty(pow))
            throw new Exception("PoW 求解失败（answer=-1）。");

        using var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(png);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(fileContent, "file", "chat.png");
        form.Add(new StringContent(sessionId), "chat_session_id");

        using var req = new HttpRequestMessage(HttpMethod.Post, Base + "/api/v0/file/upload_file");
        ApplyAuth(req, token);
        req.Headers.TryAddWithoutValidation("X-Ds-Pow-Response", pow);
        req.Content = form;

        using var resp = await Http.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        Debug.WriteLine($"[DeepSeekWeb] upload HTTP={(int)resp.StatusCode} body={Truncate(body, 400)}");

        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        if (root.TryGetProperty("code", out var codeEl) && codeEl.TryGetInt32(out var code) && code != 0)
        {
            var msg = root.TryGetProperty("msg", out var m) ? m.GetString() : "unknown";
            throw new Exception($"upload 业务错误 code={code} msg={msg}");
        }
        if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
            throw new Exception($"upload 无 data: {Truncate(body, 200)}");
        if (!data.TryGetProperty("biz_data", out var biz) || biz.ValueKind != JsonValueKind.Object)
            throw new Exception($"upload 无 biz_data: {Truncate(body, 200)}");
        return biz.TryGetProperty("id", out var id) ? id.GetString() : null;
    }

    private async Task<bool> WaitFileReadyAsync(string token, string fileId, CancellationToken ct)
    {
        for (int i = 0; i < 30; i++)
        {
            ct.ThrowIfCancellationRequested();
            using var req = NewJsonRequest(HttpMethod.Get,
                $"/api/v0/file/fetch_files?file_ids={Uri.EscapeDataString(fileId)}", token, null);
            using var resp = await Http.SendAsync(req, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            Debug.WriteLine($"[DeepSeekWeb] fetch_files #{i} HTTP={(int)resp.StatusCode} {Truncate(body, 200)}");
            if (resp.IsSuccessStatusCode)
            {
                if (body.Contains("SUCCESS", StringComparison.OrdinalIgnoreCase)) return true;
                if (body.Contains("FAILED", StringComparison.OrdinalIgnoreCase)) return false;
            }
            await Task.Delay(500, ct);
        }
        return false;
    }

    // ---------- Completion (SSE) ----------
    private async Task<string> CompleteAsync(
        string token, string sessionId, string fileId, string prompt,
        IProgress<string>? progress, CancellationToken ct)
    {
        var pow = await CreateAndSolvePowAsync(token, "/api/v0/chat/completion", ct);
        Debug.WriteLine($"[DeepSeekWeb] completion pow ok={pow != null}");
        if (string.IsNullOrEmpty(pow))
            throw new Exception("completion PoW 失败");

        var payload = JsonSerializer.Serialize(new
        {
            chat_session_id = sessionId,
            parent_message_id = (int?)null,
            model_type = "default",
            prompt,
            ref_file_ids = new[] { fileId },
            thinking_enabled = false,
            search_enabled = false,
            preempt = false
        });

        using var req = NewJsonRequest(HttpMethod.Post, "/api/v0/chat/completion", token, payload);
        req.Headers.TryAddWithoutValidation("X-Ds-Pow-Response", pow);
        req.Headers.TryAddWithoutValidation("Accept", "text/event-stream");

        using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        Debug.WriteLine($"[DeepSeekWeb] completion HTTP={(int)resp.StatusCode}");
        if (!resp.IsSuccessStatusCode)
        {
            var err = await resp.Content.ReadAsStringAsync(ct);
            throw new Exception($"completion {(int)resp.StatusCode}: {Truncate(err, 250)}");
        }

        var sb = new StringBuilder();
        var state = new SseTextState();
        var lastReport = DateTime.UtcNow;
        int dbg = 0;

        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream);
        string? line;
        while ((line = await reader.ReadLineAsync(ct)) != null)
        {
            if (!line.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                continue;
            var data = line["data:".Length..].Trim();
            if (data is "" or "[DONE]") continue;

            if (dbg < 10)
            {
                dbg++;
                Debug.WriteLine($"[DeepSeekWeb] sse#{dbg} {Truncate(data, 220)}");
            }

            try
            {
                using var doc = JsonDocument.Parse(data);
                ExtractTextDelta(doc.RootElement, sb, state);

                if (progress != null
                    && sb.Length > 0
                    && (DateTime.UtcNow - lastReport).TotalMilliseconds >= 80)
                {
                    lastReport = DateTime.UtcNow;
                    progress.Report(NormalizeChatLines(sb.ToString()));
                }
            }
            catch
            {
                // 非 JSON 忽略
            }
        }

        if (progress != null && sb.Length > 0)
            progress.Report(NormalizeChatLines(sb.ToString()));

        return sb.ToString();
    }

    /// <summary>
    /// DeepSeek SSE：
    /// 1) {"p":"response/fragments/-1/content","o":"APPEND","v":"队伍"}
    /// 2) 后续同一段正文常为裸 {"v":"]"} / {"v":"你"} …
    /// 用 InContent 粘性承接裸 v；过滤 FINISHED 等状态词。
    /// </summary>
    private static void ExtractTextDelta(JsonElement el, StringBuilder sb, SseTextState state)
    {
        if (el.ValueKind != JsonValueKind.Object)
            return;

        bool hasP = el.TryGetProperty("p", out var pEl);
        string path = hasP ? (pEl.GetString() ?? "") : "";
        bool hasO = el.TryGetProperty("o", out var oEl);
        string op = hasO ? (oEl.GetString() ?? "") : "";

        if (!el.TryGetProperty("v", out var v))
            return;

        if (v.ValueKind == JsonValueKind.String)
        {
            var s = v.GetString() ?? "";
            if (s.Length == 0) return;

            if (StatusTokens.Contains(s.Trim()))
            {
                state.InContent = false;
                return;
            }

            // 明确 content 路径
            if (path.Contains("content", StringComparison.OrdinalIgnoreCase)
                && !path.Contains("thinking", StringComparison.OrdinalIgnoreCase))
            {
                state.InContent = true;
                sb.Append(s);
                return;
            }

            // 路径切到别处
            if (hasP && path.Length > 0
                && !path.Contains("content", StringComparison.OrdinalIgnoreCase))
            {
                state.InContent = false;
                return;
            }

            // 进入 content 后的裸 {"v":"字"}
            if (!hasP && state.InContent)
            {
                sb.Append(s);
                return;
            }

            if (state.InContent && op is "APPEND" or "BATCH")
            {
                sb.Append(s);
                return;
            }

            return;
        }

        if (v.ValueKind == JsonValueKind.Object)
        {
            if (v.TryGetProperty("response", out var resp) && resp.ValueKind == JsonValueKind.Object
                && resp.TryGetProperty("fragments", out var frags) && frags.ValueKind == JsonValueKind.Array)
            {
                AppendFragments(frags, sb, state);
                return;
            }

            var type = v.TryGetProperty("type", out var tEl) ? (tEl.GetString() ?? "") : "";
            if (type.Equals("THINK", StringComparison.OrdinalIgnoreCase)) return;

            if (v.TryGetProperty("content", out var c) && c.ValueKind == JsonValueKind.String)
            {
                var s = c.GetString() ?? "";
                if (s.Length > 0 && !StatusTokens.Contains(s.Trim()))
                {
                    state.InContent = true;
                    sb.Append(s);
                }
            }
            return;
        }

        if (v.ValueKind == JsonValueKind.Array)
            AppendFragments(v, sb, state);
    }

    private static void AppendFragments(JsonElement frags, StringBuilder sb, SseTextState state)
    {
        foreach (var item in frags.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            var type = item.TryGetProperty("type", out var tEl) ? (tEl.GetString() ?? "RESPONSE") : "RESPONSE";
            if (type.Equals("THINK", StringComparison.OrdinalIgnoreCase)) continue;
            if (!item.TryGetProperty("content", out var c) || c.ValueKind != JsonValueKind.String) continue;
            var s = c.GetString() ?? "";
            if (s.Length == 0 || StatusTokens.Contains(s.Trim())) continue;
            state.InContent = true;
            sb.Append(s);
        }
    }

    private sealed class SseTextState
    {
        public bool InContent;
    }

    // ---------- PoW ----------
    private async Task<string?> CreateAndSolvePowAsync(string token, string targetPath, CancellationToken ct)
    {
        var body = JsonSerializer.Serialize(new { target_path = targetPath });
        using var req = NewJsonRequest(HttpMethod.Post, "/api/v0/chat/create_pow_challenge", token, body);
        using var resp = await Http.SendAsync(req, ct);
        var json = await resp.Content.ReadAsStringAsync(ct);
        Debug.WriteLine($"[DeepSeekWeb] pow_challenge HTTP={(int)resp.StatusCode} {Truncate(json, 280)}");
        if (!resp.IsSuccessStatusCode) return null;

        using var doc = JsonDocument.Parse(json);
        var ch = doc.RootElement.GetProperty("data").GetProperty("biz_data").GetProperty("challenge");

        string algorithm = ch.GetProperty("algorithm").GetString() ?? "DeepSeekHashV1";
        string challenge = ch.GetProperty("challenge").GetString() ?? "";
        string salt = ch.GetProperty("salt").GetString() ?? "";
        string signature = ch.GetProperty("signature").GetString() ?? "";
        long expireAt = ch.GetProperty("expire_at").GetInt64();
        int difficulty = ch.GetProperty("difficulty").GetInt32();
        string path = ch.TryGetProperty("target_path", out var tp) ? (tp.GetString() ?? targetPath) : targetPath;

        var answer = SolvePow(challenge, salt, expireAt, difficulty);
        Debug.WriteLine($"[DeepSeekWeb] pow answer={answer} diff={difficulty}");
        if (answer < 0) return null;

        var resultJson = JsonSerializer.Serialize(new
        {
            algorithm,
            challenge,
            salt,
            answer,
            signature,
            target_path = path
        });
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(resultJson));
    }

    private static long SolvePow(string challengeHex, string salt, long expireAt, int difficulty)
    {
        challengeHex = challengeHex.Trim().ToLowerInvariant();
        var prefix = $"{salt}_{expireAt}_";
        int max = Math.Max(difficulty, 1);
        for (long nonce = 0; nonce < max; nonce++)
        {
            var data = Encoding.UTF8.GetBytes(prefix + nonce.ToString());
            if (DeepSeekHashV1.HashToHex(data) == challengeHex)
                return nonce;
        }
        return -1;
    }

    // ---------- HTTP ----------
    private HttpRequestMessage NewJsonRequest(HttpMethod method, string path, string token, string? jsonBody)
    {
        var req = new HttpRequestMessage(method, Base + path);
        ApplyAuth(req, token);
        if (jsonBody != null)
            req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
        return req;
    }

    private void ApplyAuth(HttpRequestMessage req, string token)
    {
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (!string.IsNullOrWhiteSpace(_cookie))
            req.Headers.TryAddWithoutValidation("Cookie", _cookie);
    }

    private static string Truncate(string s, int n)
        => string.IsNullOrEmpty(s) ? "" : (s.Length <= n ? s : s[..n] + "...");

    private async Task<string?> GetOrCreateSessionAsync(string token, CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(_cachedSessionId)
            && string.Equals(_cachedSessionToken, token, StringComparison.Ordinal))
        {
            Debug.WriteLine($"[DeepSeekWeb] 复用 sessionId={_cachedSessionId}");
            return _cachedSessionId;
        }

        var id = await CreateSessionAsync(token, ct);
        if (!string.IsNullOrEmpty(id))
        {
            _cachedSessionId = id;
            _cachedSessionToken = token;
        }
        return id;
    }

    public static void ClearSessionCache()
    {
        _cachedSessionId = null;
        _cachedSessionToken = null;
    }

    #region 纯文本翻译
    public async Task<string> TranslateTextAsync(
    string sourceText,
    string targetLang = "中文",
    IProgress<string>? progress = null,
    CancellationToken ct = default)
    {
        var token = DeepSeekTokenHelper.Normalize(_tokenRaw);
        if (string.IsNullOrEmpty(token) || token.Length < 16)
            return "错误：未配置有效 userToken";
        if (string.IsNullOrWhiteSpace(sourceText))
            return "";

        progress?.Report("翻译中…");
        var sessionId = await GetOrCreateSessionAsync(token, ct);
        if (string.IsNullOrEmpty(sessionId))
            return "错误：创建会话失败";

        //    var prompt =
        //    $"将下列《英雄联盟》聊天记录全部翻译为【{targetLang}】。" +
        //    "要求：每一行都保留；外文必须译出；已是目标语的句子保持原样；" +
        //    "玩家名、英雄名、[队伍]/[全部]等标记可保留；不要合并行、不要解释、不要 markdown。\n\n" +
        //sourceText;

        var template = _translatePromptOverride ?? DefaultTranslatePrompt;
        var prompt = template
            .Replace("{targetLang}", targetLang ?? "中文", StringComparison.Ordinal)
            .Replace("{source}", sourceText ?? "", StringComparison.Ordinal);

        // 若用户模板里忘了写 {source}，自动拼上，避免空译
        if (_translatePromptOverride != null
            && !_translatePromptOverride.Contains("{source}", StringComparison.Ordinal))
        {
            prompt = prompt + "\n\n" + sourceText;
        }

        // 不带图：ref_file_ids 空数组
        var text = await CompleteTextAsync(token, sessionId, prompt, progress, ct);
        return NormalizeChatLines(text);
    }

    private async Task<string> CompleteTextAsync(
    string token,
    string sessionId,
    string prompt,
    IProgress<string>? progress,
    CancellationToken ct)
    {
        var pow = await CreateAndSolvePowAsync(token, "/api/v0/chat/completion", ct);
        Debug.WriteLine($"[DeepSeekWeb] text completion pow ok={pow != null}");
        if (string.IsNullOrEmpty(pow))
            throw new Exception("completion PoW 失败");

        var payload = JsonSerializer.Serialize(new
        {
            chat_session_id = sessionId,
            parent_message_id = (int?)null,
            model_type = "default",
            prompt,
            ref_file_ids = Array.Empty<string>(),  // 不带图
            thinking_enabled = false,
            search_enabled = false,
            preempt = false
        });

        using var req = NewJsonRequest(HttpMethod.Post, "/api/v0/chat/completion", token, payload);
        req.Headers.TryAddWithoutValidation("X-Ds-Pow-Response", pow);
        req.Headers.TryAddWithoutValidation("Accept", "text/event-stream");

        using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        Debug.WriteLine($"[DeepSeekWeb] completion HTTP={(int)resp.StatusCode}");
        if (!resp.IsSuccessStatusCode)
        {
            var err = await resp.Content.ReadAsStringAsync(ct);
            throw new Exception($"completion {(int)resp.StatusCode}: {Truncate(err, 250)}");
        }

        var sb = new StringBuilder();
        var state = new SseTextState();
        var lastReport = DateTime.UtcNow;
        int dbg = 0;

        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream);
        string? line;
        while ((line = await reader.ReadLineAsync(ct)) != null)
        {
            if (!line.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                continue;
            var data = line["data:".Length..].Trim();
            if (data is "" or "[DONE]") continue;

            if (dbg < 10)
            {
                dbg++;
                Debug.WriteLine($"[DeepSeekWeb] sse#{dbg} {Truncate(data, 220)}");
            }

            try
            {
                using var doc = JsonDocument.Parse(data);
                ExtractTextDelta(doc.RootElement, sb, state);

                if (progress != null
                    && sb.Length > 0
                    && (DateTime.UtcNow - lastReport).TotalMilliseconds >= 80)
                {
                    lastReport = DateTime.UtcNow;
                    progress.Report(NormalizeChatLines(sb.ToString()));
                }
            }
            catch
            {
                // 非 JSON 忽略
            }
        }

        if (progress != null && sb.Length > 0)
            progress.Report(NormalizeChatLines(sb.ToString()));

        return sb.ToString();
    }
    #endregion
}

/// <summary>DeepSeekHashV1 = SHA3-256，Keccak-f 跳过 round 0（只做 1..23）。</summary>
internal static class DeepSeekHashV1
{
    private const int Rate = 136;
    private const int OutputLen = 32;

    public static string HashToHex(byte[] message)
        => Convert.ToHexString(Hash(message)).ToLowerInvariant();

    public static byte[] Hash(byte[] message)
    {
        Span<ulong> state = stackalloc ulong[25];
        state.Clear();

        int offset = 0;
        while (offset + Rate <= message.Length)
        {
            XorIn(state, message.AsSpan(offset, Rate));
            KeccakF23(state);
            offset += Rate;
        }

        Span<byte> block = stackalloc byte[Rate];
        block.Clear();
        int rem = message.Length - offset;
        if (rem > 0) message.AsSpan(offset, rem).CopyTo(block);
        block[rem] ^= 0x06;
        block[Rate - 1] ^= 0x80;
        XorIn(state, block);
        KeccakF23(state);

        var output = new byte[OutputLen];
        for (int i = 0; i < OutputLen; i++)
            output[i] = (byte)(state[i / 8] >> (8 * (i % 8)));
        return output;
    }

    private static void XorIn(Span<ulong> state, ReadOnlySpan<byte> data)
    {
        for (int i = 0; i < data.Length; i++)
            state[i / 8] ^= ((ulong)data[i]) << (8 * (i % 8));
    }

    private static void KeccakF23(Span<ulong> A)
    {
        for (int round = 1; round < 24; round++)
        {
            Span<ulong> C = stackalloc ulong[5];
            Span<ulong> D = stackalloc ulong[5];
            for (int x = 0; x < 5; x++)
                C[x] = A[x] ^ A[x + 5] ^ A[x + 10] ^ A[x + 15] ^ A[x + 20];
            for (int x = 0; x < 5; x++)
            {
                D[x] = C[(x + 4) % 5] ^ Rot(C[(x + 1) % 5], 1);
                for (int y = 0; y < 5; y++)
                    A[x + 5 * y] ^= D[x];
            }

            ulong t = A[1];
            for (int i = 0; i < 24; i++)
            {
                int j = Piln[i];
                ulong tmp = A[j];
                A[j] = Rot(t, Rotc[i]);
                t = tmp;
            }

            for (int y = 0; y < 5; y++)
            {
                Span<ulong> tmp = stackalloc ulong[5];
                for (int x = 0; x < 5; x++)
                    tmp[x] = A[x + 5 * y];
                for (int x = 0; x < 5; x++)
                    A[x + 5 * y] = tmp[x] ^ ((~tmp[(x + 1) % 5]) & tmp[(x + 2) % 5]);
            }

            A[0] ^= Rounds[round];
        }
    }

    private static ulong Rot(ulong x, int n) => (x << n) | (x >> (64 - n));

    private static readonly int[] Rotc =
    {
        1, 3, 6, 10, 15, 21, 28, 36, 45, 55, 2, 14,
        27, 41, 56, 8, 25, 43, 62, 18, 39, 61, 20, 44
    };

    private static readonly int[] Piln =
    {
        10, 7, 11, 17, 18, 3, 5, 16, 8, 21, 24, 4,
        15, 23, 19, 13, 12, 2, 20, 14, 22, 9, 6, 1
    };

    private static readonly ulong[] Rounds =
    {
        0x0000000000000001UL, 0x0000000000008082UL, 0x800000000000808aUL,
        0x8000000080008000UL, 0x000000000000808bUL, 0x0000000080000001UL,
        0x8000000080008081UL, 0x8000000000008009UL, 0x000000000000008aUL,
        0x0000000000000088UL, 0x0000000080008009UL, 0x000000008000000aUL,
        0x000000008000808bUL, 0x800000000000008bUL, 0x8000000000008089UL,
        0x8000000000008003UL, 0x8000000000008002UL, 0x8000000000000080UL,
        0x000000000000800aUL, 0x800000008000000aUL, 0x8000000080008081UL,
        0x8000000000008080UL, 0x0000000080000001UL, 0x8000000080008008UL
    };
}