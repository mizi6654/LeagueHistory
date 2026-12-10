using System.Diagnostics;

namespace League.ChatTranslate.UI
{
    public class ChatOverlayForm : Form
    {
        private readonly TextBox _txtContent;
        private readonly Panel _titleBar;
        private bool _clickThrough;
        private Point _dragStart;
        private bool _dragging;

        private const int WS_EX_LAYERED = 0x80000;
        private const int WS_EX_TRANSPARENT = 0x20;
        private const int WS_EX_TOOLWINDOW = 0x80;
        private const int WS_EX_NOACTIVATE = 0x08000000;

        public ChatOverlayForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(45, 48, 54);
            Opacity = 0.92;
            Size = new Size(520, 360);
            Location = new Point(40, 120);
            DoubleBuffered = true;

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                Padding = Padding.Empty,
                Margin = Padding.Empty
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 28f)); // 标题
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f)); // 正文

            _titleBar = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(60, 64, 72),
                Cursor = Cursors.SizeAll,
                Margin = Padding.Empty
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

            _txtContent = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                AcceptsReturn = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                BorderStyle = BorderStyle.None,
                BackColor = Color.FromArgb(45, 48, 54),
                ForeColor = Color.FromArgb(240, 240, 240),
                Font = new Font("Microsoft YaHei UI", 10f),
                // 先关 WordWrap，更接近游戏一行一条；太长再横向滚或再打开
                WordWrap = false,
                Text = "聊天翻译\r\n\r\n启用后按识别热键显示结果。"
            };

            root.Controls.Add(_titleBar, 0, 0);
            root.Controls.Add(_txtContent, 0, 1);
            Controls.Add(root);

            void BindDrag(Control c)
            {
                c.MouseDown += OnDragMouseDown;
                c.MouseMove += OnDragMouseMove;
                c.MouseUp += (_, _) => _dragging = false;
            }
            BindDrag(_titleBar);
            BindDrag(title);
            // 正文区一般不拖，避免选字冲突；需要可再 BindDrag(_txtContent)
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                if (_clickThrough)
                    cp.ExStyle |= WS_EX_TRANSPARENT;
                return cp;
            }
        }

        /// <summary>勾选穿透后立即生效（不必再按热键）</summary>
        public void SetClickThrough(bool enabled)
        {
            if (_clickThrough == enabled) return;
            _clickThrough = enabled;

            bool wasVisible = Visible;
            if (wasVisible) Hide();

            if (IsHandleCreated)
                RecreateHandle();

            if (wasVisible) Show();
            Debug.WriteLine($"[ChatOverlay] ClickThrough={enabled}");
        }

        //public void SetContent(string text)
        //{
        //    if (IsDisposed) return;
        //    if (InvokeRequired)
        //    {
        //        BeginInvoke(() => SetContent(text));
        //        return;
        //    }
        //    _txtContent.Text = text ?? "";
        //    _txtContent.SelectionStart = 0;
        //    _txtContent.ScrollToCaret();
        //}

        public void SetContent(string text, bool scrollToEnd = false)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                BeginInvoke(() => SetContent(text, scrollToEnd));
                return;
            }
            _txtContent.Text = text ?? "";
            if (scrollToEnd)
            {
                _txtContent.SelectionStart = _txtContent.TextLength;
                _txtContent.ScrollToCaret();
            }
            else
            {
                _txtContent.SelectionStart = 0;
                _txtContent.ScrollToCaret();
            }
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

        public void ToggleOverlay()
        {
            if (Visible) HideOverlay();
            else ShowOverlay();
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