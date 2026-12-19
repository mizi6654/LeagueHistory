using System.Diagnostics;
using System.Text.RegularExpressions;

namespace League.ChatTranslate.UI
{
    public class ChatOverlayForm : Form
    {
        private readonly Panel _titleBar;
        private readonly RichTextBox _rtbOriginal;
        private readonly RichTextBox _rtbTranslated;
        private readonly TableLayoutPanel _bodyLayout;
        private readonly CheckBox _chkShowTranslated;
        private readonly CheckBox _chkAutoTranslate;
        private readonly ComboBox _cboTargetLang;
        private readonly RadioButton _rbSendInput;
        private readonly RadioButton _rbSendTranslated;
        private readonly TextBox _txtInput;
        private readonly Button _btnTranslate;
        private readonly Button _btnSend;

        private bool _clickThrough;
        private Point _dragStart;
        private bool _dragging;
        private bool _suppressShowTranslatedEvent;

        private readonly int _widthSingle = 500;
        private readonly int _widthDual = 920;

        private const int WS_EX_LAYERED = 0x80000;
        private const int WS_EX_TRANSPARENT = 0x20;
        private const int WS_EX_TOOLWINDOW = 0x80;

        public event Action<bool>? AutoTranslateChanged;
        public event Action<int>? TargetLangChanged;
        public event Func<string, Task>? TranslateRequested;
        public event Func<string, Task>? SendRequested;

        public bool AutoTranslate
        {
            get => _chkAutoTranslate.Checked;
            set
            {
                if (_chkAutoTranslate.Checked == value) return;
                _chkAutoTranslate.Checked = value;
            }
        }

        public int TargetLangIndex
        {
            get => Math.Max(0, _cboTargetLang.SelectedIndex);
            set
            {
                if (_cboTargetLang.Items.Count == 0) return;
                int i = Math.Clamp(value, 0, _cboTargetLang.Items.Count - 1);
                if (_cboTargetLang.SelectedIndex != i)
                    _cboTargetLang.SelectedIndex = i;
            }
        }

        public string GetTargetLangName() => TargetLangIndex switch
        {
            1 => "English",
            2 => "日本語",
            3 => "한국어",
            _ => "中文"
        };

        public ChatOverlayForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(45, 48, 54);
            Opacity = 0.92;
            Size = new Size(_widthSingle, 520);
            DoubleBuffered = true;

            var wa = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
            Location = new Point(Math.Max(0, wa.Right - Width - 24), wa.Top + 50);

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                Padding = Padding.Empty,
                Margin = Padding.Empty
            };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 30f));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 112f));
            root.RowStyles[2] = new RowStyle(SizeType.Absolute, 120f);

            // —— 标题（仅拖动）——
            _titleBar = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(60, 64, 72),
                Cursor = Cursors.SizeAll
            };
            var title = new Label
            {
                Dock = DockStyle.Fill,
                Text = "  聊天翻译（拖这里移动）",
                ForeColor = Color.Gainsboro,
                TextAlign = ContentAlignment.MiddleLeft,
                Cursor = Cursors.SizeAll
            };
            _titleBar.Controls.Add(title);

            // —— 左右正文 ——
            _bodyLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Margin = Padding.Empty
            };
            _bodyLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            _bodyLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 0f));

            _rtbOriginal = CreateRtb();
            _rtbOriginal.Text = "识别原文。\r\n游戏内先按住 Z 再按识别热键。\r\n翻译后会自动勾选「显示译文」并加宽窗口。";
            _rtbTranslated = CreateRtb();
            _rtbTranslated.Visible = false;

            _bodyLayout.Controls.Add(_rtbOriginal, 0, 0);
            _bodyLayout.Controls.Add(_rtbTranslated, 1, 0);

            // —— 底栏 ——
            var bottom = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 3,
                Margin = new Padding(6, 4, 6, 4)
            };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76f));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76f));
            bottom.RowStyles.Add(new RowStyle(SizeType.Absolute, 30f));
            bottom.RowStyles.Add(new RowStyle(SizeType.Absolute, 28f));
            bottom.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            bottom.RowStyles[0] = new RowStyle(SizeType.Absolute, 34f);

            _chkShowTranslated = new CheckBox
            {
                AutoSize = true,
                Text = "显示译文",
                ForeColor = Color.Gainsboro,
                BackColor = Color.Transparent,
                Checked = false,
                Margin = new Padding(0, 4, 14, 0)
            };
            _chkShowTranslated.CheckedChanged += (_, _) =>
            {
                if (_suppressShowTranslatedEvent) return;
                ApplyTranslatePaneVisible(_chkShowTranslated.Checked);
            };

            _chkAutoTranslate = new CheckBox
            {
                AutoSize = true,
                Text = "识别后自动翻译",
                ForeColor = Color.Gainsboro,
                BackColor = Color.Transparent,
                Margin = new Padding(0, 4, 12, 0)
            };
            _chkAutoTranslate.CheckedChanged += (_, _) =>
                AutoTranslateChanged?.Invoke(_chkAutoTranslate.Checked);

            var lblLang = new Label
            {
                Text = "译成",
                ForeColor = Color.Silver,
                AutoSize = true,
                Margin = new Padding(4, 6, 4, 0)
            };
            _cboTargetLang = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 88,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(40, 44, 52),
                ForeColor = Color.White,
                Margin = new Padding(0, 4, 0, 4),
                IntegralHeight = false
            };
            _cboTargetLang.Items.AddRange(new object[] { "中文", "英语", "日语", "韩语" });
            _cboTargetLang.SelectedIndex = 0;
            _cboTargetLang.SelectedIndexChanged += (_, _) =>
                TargetLangChanged?.Invoke(TargetLangIndex);

            var langPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Color.Transparent
            };
            langPanel.Controls.Add(_chkShowTranslated);
            langPanel.Controls.Add(_chkAutoTranslate);
            langPanel.Controls.Add(lblLang);
            langPanel.Controls.Add(_cboTargetLang);

            var sendPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Color.Transparent
            };
            _rbSendInput = new RadioButton
            {
                Text = "发送：输入",
                ForeColor = Color.Gainsboro,
                AutoSize = true,
                Checked = true
            };
            _rbSendTranslated = new RadioButton
            {
                Text = "发送：译文",
                ForeColor = Color.Gainsboro,
                AutoSize = true,
                Margin = new Padding(12, 3, 0, 0)
            };
            sendPanel.Controls.Add(_rbSendInput);
            sendPanel.Controls.Add(_rbSendTranslated);

            _txtInput = new TextBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = Color.FromArgb(35, 38, 44),
                ForeColor = Color.White,
                Font = new Font("Microsoft YaHei UI", 9.5f)
            };
            _txtInput.KeyDown += async (_, e) =>
            {
                if (e.KeyCode == Keys.Enter && !e.Shift)
                {
                    e.SuppressKeyPress = true;
                    await RaiseSendAsync();
                }
            };
            _txtInput.Enter += (_, _) =>
            {
                if (_clickThrough) return;
                Activate();
                _txtInput.Focus();
            };

            _btnTranslate = MakeBtn("翻译", Color.FromArgb(70, 90, 120));
            _btnTranslate.Click += async (_, _) => await RaiseTranslateAsync();
            _btnSend = MakeBtn("发送", Color.FromArgb(60, 110, 80));
            _btnSend.Click += async (_, _) => await RaiseSendAsync();

            bottom.Controls.Add(langPanel, 0, 0);
            bottom.SetColumnSpan(langPanel, 3);
            bottom.Controls.Add(sendPanel, 0, 1);
            bottom.SetColumnSpan(sendPanel, 3);
            bottom.Controls.Add(_txtInput, 0, 2);
            bottom.Controls.Add(_btnTranslate, 1, 2);
            bottom.Controls.Add(_btnSend, 2, 2);

            root.Controls.Add(_titleBar, 0, 0);
            root.Controls.Add(_bodyLayout, 0, 1);
            root.Controls.Add(bottom, 0, 2);
            Controls.Add(root);

            void BindDrag(Control c)
            {
                c.MouseDown += OnDragMouseDown;
                c.MouseMove += OnDragMouseMove;
                c.MouseUp += (_, _) => _dragging = false;
            }
            BindDrag(_titleBar);
            BindDrag(title);

            ApplyTranslatePaneVisible(false);
        }

        private void ApplyTranslatePaneVisible(bool show)
        {
            if (show)
            {
                _bodyLayout.ColumnStyles[0] = new ColumnStyle(SizeType.Percent, 50f);
                _bodyLayout.ColumnStyles[1] = new ColumnStyle(SizeType.Percent, 50f);
                _rtbTranslated.Visible = true;
                Width = _widthDual;
            }
            else
            {
                _bodyLayout.ColumnStyles[0] = new ColumnStyle(SizeType.Percent, 100f);
                _bodyLayout.ColumnStyles[1] = new ColumnStyle(SizeType.Percent, 0f);
                _rtbTranslated.Visible = false;
                Width = _widthSingle;
            }
        }

        private static RichTextBox CreateRtb() => new()
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            BackColor = Color.FromArgb(45, 48, 54),
            ForeColor = Color.FromArgb(240, 240, 240),
            Font = new Font("Microsoft YaHei UI", 10f),
            ScrollBars = RichTextBoxScrollBars.Vertical,
            DetectUrls = false,
            WordWrap = true,
            HideSelection = false
        };

        private static Button MakeBtn(string text, Color bg) => new()
        {
            Dock = DockStyle.Fill,
            Text = text,
            FlatStyle = FlatStyle.Flat,
            BackColor = bg,
            ForeColor = Color.White,
            Margin = new Padding(2, 0, 2, 0)
        };

        public void SetOriginal(string text, bool scrollToEnd = false)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                BeginInvoke(() => SetOriginal(text, scrollToEnd));
                return;
            }
            ApplyColoredText(_rtbOriginal, text ?? "");
            if (scrollToEnd)
            {
                _rtbOriginal.SelectionStart = _rtbOriginal.TextLength;
                _rtbOriginal.ScrollToCaret();
            }
        }

        public void SetTranslated(string text, bool scrollToEnd = false)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                BeginInvoke(() => SetTranslated(text, scrollToEnd));
                return;
            }

            if (!_chkShowTranslated.Checked)
            {
                _suppressShowTranslatedEvent = true;
                try { _chkShowTranslated.Checked = true; }
                finally { _suppressShowTranslatedEvent = false; }
            }
            ApplyTranslatePaneVisible(true);

            ApplyColoredText(_rtbTranslated, text ?? "");
            if (scrollToEnd)
            {
                _rtbTranslated.SelectionStart = _rtbTranslated.TextLength;
                _rtbTranslated.ScrollToCaret();
            }
        }

        public void SetContent(string text, bool scrollToEnd = false)
            => SetOriginal(text, scrollToEnd);

        public string GetOriginal() => _rtbOriginal.Text ?? "";
        public string GetTranslated() => _rtbTranslated.Text ?? "";
        public string GetContent() => GetOriginal();

        private static void ApplyColoredText(RichTextBox rtb, string text)
        {
            rtb.SuspendLayout();
            rtb.Clear();
            rtb.SelectionStart = 0;
            rtb.SelectionLength = 0;
            rtb.SelectionColor = Color.FromArgb(235, 235, 235);

            if (!string.IsNullOrEmpty(text))
            {
                text = text.Replace("\r\n", "\n").Replace('\r', '\n');
                var lines = text.Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    ColorizeLine(rtb, lines[i]);
                    if (i < lines.Length - 1)
                        AppendSeg(rtb, "\n", Color.FromArgb(235, 235, 235));
                }
            }
            rtb.SelectionLength = 0;
            rtb.ResumeLayout();
        }

        private static void ColorizeLine(RichTextBox rtb, string line)
        {
            if (string.IsNullOrEmpty(line)) return;

            // 击杀 / 终结 / 悬赏
            if (Regex.IsMatch(line, @"击杀|双杀|三杀|四杀|五杀|终结|额外悬赏|已摧毁|正在大杀特杀"))
            {
                var m = Regex.Match(line,
                    @"^(.*?)(击杀了|终结了)(.*?)(完成了一次(?:双杀|三杀|四杀|五杀))?(.*)$");
                if (m.Success)
                {
                    AppendSeg(rtb, m.Groups[1].Value, Color.FromArgb(170, 210, 255));
                    AppendSeg(rtb, m.Groups[2].Value, Color.FromArgb(255, 196, 60));
                    AppendSeg(rtb, m.Groups[3].Value, Color.FromArgb(210, 170, 255));
                    if (m.Groups[4].Success)
                        AppendSeg(rtb, m.Groups[4].Value, Color.FromArgb(255, 210, 90));
                    if (m.Groups[5].Success)
                        AppendSeg(rtb, m.Groups[5].Value, Color.FromArgb(255, 200, 80));
                    return;
                }
                AppendSeg(rtb, line, Color.FromArgb(255, 200, 80));
                return;
            }

            // 信号
            if (Regex.IsMatch(line, @"正在路上|请求协助|请求视野|撤退|示意|已不见踪影|想要向前推进|发出信号"))
            {
                AppendSeg(rtb, line, Color.FromArgb(110, 190, 255));
                return;
            }

            if (line.Contains("[队伍]"))
            {
                int idx = line.IndexOf(']');
                if (idx >= 0)
                {
                    AppendSeg(rtb, line[..(idx + 1)], Color.FromArgb(100, 220, 130));
                    AppendSeg(rtb, line[(idx + 1)..], Color.FromArgb(240, 240, 240));
                    return;
                }
            }

            if (line.Contains("[全部]") || line.Contains("[所有人]"))
            {
                int idx = line.IndexOf(']');
                if (idx >= 0)
                {
                    AppendSeg(rtb, line[..(idx + 1)], Color.FromArgb(230, 170, 120));
                    AppendSeg(rtb, line[(idx + 1)..], Color.FromArgb(240, 240, 240));
                    return;
                }
            }

            AppendSeg(rtb, line, Color.FromArgb(235, 235, 235));
        }

        private static void AppendSeg(RichTextBox rtb, string s, Color c)
        {
            if (string.IsNullOrEmpty(s)) return;
            rtb.SelectionStart = rtb.TextLength;
            rtb.SelectionLength = 0;
            rtb.SelectionColor = c;
            rtb.AppendText(s);
        }

        private async Task RaiseTranslateAsync()
        {
            var src = _txtInput.Text.Trim();
            if (string.IsNullOrEmpty(src))
                src = GetOriginal();
            if (string.IsNullOrWhiteSpace(src) || TranslateRequested == null) return;
            try
            {
                _btnTranslate.Enabled = false;
                await TranslateRequested(src);
            }
            finally
            {
                _btnTranslate.Enabled = true;
            }
        }

        private async Task RaiseSendAsync()
        {
            string msg;
            if (_rbSendTranslated.Checked)
            {
                msg = GetTranslated().Trim();
                if (string.IsNullOrEmpty(msg))
                    msg = _txtInput.Text?.Trim() ?? "";
            }
            else
                msg = _txtInput.Text?.Trim() ?? "";

            if (string.IsNullOrEmpty(msg) || SendRequested == null) return;
            try
            {
                _btnSend.Enabled = false;
                await SendRequested(msg);
                if (_rbSendInput.Checked)
                    _txtInput.Clear();
            }
            finally
            {
                _btnSend.Enabled = true;
            }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW;
                if (_clickThrough)
                    cp.ExStyle |= WS_EX_TRANSPARENT;
                return cp;
            }
        }

        public void SetClickThrough(bool enabled)
        {
            if (_clickThrough == enabled) return;
            _clickThrough = enabled;
            bool wasVisible = Visible;
            if (wasVisible) Hide();
            if (IsHandleCreated) RecreateHandle();
            if (wasVisible) Show();
            Debug.WriteLine($"[ChatOverlay] ClickThrough={enabled}");
        }

        public void ShowOverlay()
        {
            if (IsDisposed) return;
            if (InvokeRequired) { BeginInvoke(ShowOverlay); return; }
            if (!Visible) Show();
            TopMost = true;
        }

        public void HideOverlay()
        {
            if (IsDisposed) return;
            if (InvokeRequired) { BeginInvoke(HideOverlay); return; }
            Hide();
        }

        private void OnDragMouseDown(object? sender, MouseEventArgs e)
        {
            if (_clickThrough || e.Button != MouseButtons.Left) return;
            _dragging = true;
            _dragStart = PointToClient(Cursor.Position);
        }

        private void OnDragMouseMove(object? sender, MouseEventArgs e)
        {
            if (!_dragging || _clickThrough) return;
            var cur = PointToClient(Cursor.Position);
            Location = new Point(
                Location.X + cur.X - _dragStart.X,
                Location.Y + cur.Y - _dragStart.Y);
            _dragStart = PointToClient(Cursor.Position);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            base.OnFormClosing(e);
        }
    }
}