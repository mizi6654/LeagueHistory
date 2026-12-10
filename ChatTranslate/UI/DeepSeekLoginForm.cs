using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace League.ChatTranslate.UI;

/// <summary>
/// 内嵌打开 chat.deepseek.com，登录后读取 localStorage.userToken 与 Cookie。
/// </summary>
public class DeepSeekLoginForm : Form
{
    public string CapturedToken { get; private set; } = "";
    public string CapturedCookie { get; private set; } = "";

    private readonly WebView2 _web;
    private readonly Button _btnRead;
    private readonly Label _lblStatus;
    private bool _ready;

    public DeepSeekLoginForm()
    {
        Text = "DeepSeek 网页登录（免费）";
        Width = 1100;
        Height = 750;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;

        _lblStatus = new Label
        {
            Dock = DockStyle.Top,
            Height = 36,
            Padding = new Padding(8, 8, 8, 0),
            Text = "正在初始化浏览器… 请在下方页面登录 DeepSeek 账号。"
        };

        _btnRead = new Button
        {
            Text = "我已登录，读取凭证",
            Dock = DockStyle.Bottom,
            Height = 42,
            Enabled = false
        };
        _btnRead.Click += async (_, _) => await ReadCredentialsAsync();

        _web = new WebView2
        {
            Dock = DockStyle.Fill
        };

        Controls.Add(_web);
        Controls.Add(_btnRead);
        Controls.Add(_lblStatus);

        Load += async (_, _) => await InitWebAsync();
        FormClosing += (_, e) =>
        {
            try { _web.Dispose(); } catch { /* ignore */ }
        };
    }

    private async Task InitWebAsync()
    {
        try
        {
            // 独立用户数据目录，避免和系统 Edge 抢配置
            var userData = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "LeagueHistory", "WebView2_DeepSeek");

            var env = await CoreWebView2Environment.CreateAsync(null, userData);
            await _web.EnsureCoreWebView2Async(env);

            _web.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
            _web.CoreWebView2.Settings.IsStatusBarEnabled = false;

            _web.CoreWebView2.NavigationCompleted += (_, args) =>
            {
                if (!args.IsSuccess) return;
                _ready = true;
                _btnRead.Enabled = true;
                BeginInvoke(() =>
                {
                    _lblStatus.Text = "页面已加载。登录成功后点下方「我已登录，读取凭证」。";
                });
            };

            _web.CoreWebView2.Navigate("https://chat.deepseek.com/");
            _lblStatus.Text = "已打开 chat.deepseek.com，请登录…";
        }
        catch (Exception ex)
        {
            _lblStatus.Text = "浏览器初始化失败：" + ex.Message;
            MessageBox.Show(this,
                "WebView2 初始化失败。\n\n请确认已安装「WebView2 Runtime」，或改用手动粘贴 Token。\n\n" + ex.Message,
                "错误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private async Task ReadCredentialsAsync()
    {
        if (!_ready || _web.CoreWebView2 == null)
        {
            MessageBox.Show(this, "浏览器尚未就绪，请稍后再试。", "提示");
            return;
        }

        _btnRead.Enabled = false;
        _lblStatus.Text = "正在读取 Token / Cookie…";

        try
        {
            // 1) localStorage 常见键
            const string jsToken = """
                (function(){
                  try {
                    var keys = ['userToken','token','__token','ds_token'];
                    for (var i=0;i<keys.length;i++){
                      var v = localStorage.getItem(keys[i]);
                      if (v && v.length > 8) return v;
                    }
                    // 有的版本把会话塞在 sessionStorage
                    for (var j=0;j<keys.length;j++){
                      var s = sessionStorage.getItem(keys[j]);
                      if (s && s.length > 8) return s;
                    }
                    return '';
                  } catch(e) { return ''; }
                })();
                """;

            var tokenRaw = await _web.CoreWebView2.ExecuteScriptAsync(jsToken);
            // ExecuteScriptAsync 返回 JSON 字符串，需要反引号解码
            var token = DecodeJsString(tokenRaw);

            // 2) document.cookie
            var cookieRaw = await _web.CoreWebView2.ExecuteScriptAsync("document.cookie || ''");
            var cookieFromDoc = DecodeJsString(cookieRaw);

            // 3) WebView2 Cookie 管理器（更完整，含 HttpOnly）
            var cookieList = await _web.CoreWebView2.CookieManager.GetCookiesAsync("https://chat.deepseek.com");
            var cookieFromMgr = string.Join("; ",
                cookieList
                    .Where(c => !string.IsNullOrEmpty(c.Name))
                    .Select(c => $"{c.Name}={c.Value}"));

            var cookie = string.IsNullOrWhiteSpace(cookieFromMgr) ? cookieFromDoc : cookieFromMgr;

            // 4) 兜底：从 Cookie 里找像 token 的项
            if (string.IsNullOrWhiteSpace(token) && !string.IsNullOrWhiteSpace(cookie))
            {
                foreach (var part in cookie.Split(';', StringSplitOptions.TrimEntries))
                {
                    var kv = part.Split('=', 2);
                    if (kv.Length != 2) continue;
                    var name = kv[0].Trim();
                    var val = kv[1].Trim();
                    if (name.Contains("token", StringComparison.OrdinalIgnoreCase) && val.Length > 8)
                    {
                        token = val;
                        break;
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(token))
            {
                _lblStatus.Text = "未读到 userToken。请确认已登录，或在主界面手动粘贴。";
                MessageBox.Show(this,
                    "没有读到 userToken。\n\n请确认页面已登录成功（能看到对话界面），再点一次。\n仍失败可改用浏览器插件复制 Cookie / Token 粘贴到主界面。",
                    "未获取到凭证", MessageBoxButtons.OK, MessageBoxIcon.Information);
                _btnRead.Enabled = true;
                return;
            }

            CapturedToken = token.Trim();
            CapturedCookie = cookie?.Trim() ?? "";
            _lblStatus.Text = "读取成功。";
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            _lblStatus.Text = "读取失败：" + ex.Message;
            MessageBox.Show(this, "读取凭证失败：\n" + ex.Message, "错误",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _btnRead.Enabled = true;
        }
    }

    /// <summary>
    /// ExecuteScriptAsync 的返回值是 JSON 编码的字符串，例如 "\"abc\"" → abc
    /// </summary>
    private static string DecodeJsString(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw == "null")
            return "";
        try
        {
            return JsonSerializer.Deserialize<string>(raw) ?? "";
        }
        catch
        {
            return raw.Trim().Trim('"');
        }
    }
}