namespace League.ChatTranslate.UI
{
    /// <summary>
    /// 全屏半透明框选；支持拖出矩形后改大小，回车确认 / Esc 取消
    /// </summary>
    public class RegionSelectForm : Form
    {
        private Point _start;
        private Rectangle _rect;
        private bool _creating;
        private bool _resizing;
        private int _resizeHandle = -1; // 0..7 边角，-1 无
        private const int HandleHit = 8;

        private readonly TaskCompletionSource<DialogResult> _tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Rectangle SelectedRegion { get; private set; }

        public RegionSelectForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            WindowState = FormWindowState.Maximized;
            TopMost = true;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            Cursor = Cursors.Cross;
            BackColor = Color.Black;
            Opacity = 0.35;
            KeyPreview = true;

            MouseDown += OnDown;
            MouseMove += OnMove;
            MouseUp += OnUp;
            KeyDown += OnKey;
            Paint += OnPaint;
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
                cp.ExStyle |= 0x00000008; // WS_EX_TOPMOST
                return cp;
            }
        }

        public Task<DialogResult> ShowNonActivatingAsync()
        {
            if (InvokeRequired)
                return (Task<DialogResult>)Invoke(ShowNonActivatingAsync);

            Show();
            return _tcs.Task;
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _tcs.TrySetResult(DialogResult == DialogResult.None
                ? DialogResult.Cancel
                : DialogResult);
            base.OnFormClosed(e);
        }

        private void OnKey(object? s, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                DialogResult = DialogResult.Cancel;
                Close();
            }
            else if (e.KeyCode == Keys.Enter && _rect.Width > 5 && _rect.Height > 5)
            {
                SelectedRegion = RectangleToScreen(_rect);
                DialogResult = DialogResult.OK;
                Close();
            }
        }

        private void OnDown(object? s, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                DialogResult = DialogResult.Cancel;
                Close();
                return;
            }
            if (e.Button != MouseButtons.Left) return;

            // 已有选区
            if (_rect.Width > 5 && _rect.Height > 5)
            {
                _resizeHandle = HitHandle(e.Location);
                if (_resizeHandle >= 0)
                {
                    _resizing = true;
                    return;
                }
                // 框内单击 = 确认（比双击稳）
                if (_rect.Contains(e.Location))
                {
                    SelectedRegion = RectangleToScreen(_rect);
                    DialogResult = DialogResult.OK;
                    Close();
                    return;
                }
                // 框外才重新画，避免误清
            }

            _creating = true;
            _start = e.Location;
            _rect = new Rectangle(_start, Size.Empty);
            Invalidate();
        }

        private void OnUp(object? s, MouseEventArgs e)
        {
            _creating = false;
            _resizing = false;
            _resizeHandle = -1;
            Invalidate();
        }

        private void OnMove(object? s, MouseEventArgs e)
        {
            if (_creating)
            {
                int x = Math.Min(_start.X, e.X);
                int y = Math.Min(_start.Y, e.Y);
                _rect = new Rectangle(x, y, Math.Abs(e.X - _start.X), Math.Abs(e.Y - _start.Y));
                Invalidate();
                return;
            }

            if (_resizing && _resizeHandle >= 0)
            {
                _rect = ResizeByHandle(_rect, _resizeHandle, e.Location);
                Invalidate();
                return;
            }

            // 悬停光标
            if (_rect.Width > 5)
            {
                int h = HitHandle(e.Location);
                Cursor = h switch
                {
                    0 or 7 => Cursors.SizeNWSE,
                    2 or 5 => Cursors.SizeNESW,
                    1 or 6 => Cursors.SizeNS,
                    3 or 4 => Cursors.SizeWE,
                    _ => _rect.Contains(e.Location) ? Cursors.SizeAll : Cursors.Cross
                };
            }
        }

        private void OnPaint(object? s, PaintEventArgs e)
        {
            if (_rect.Width <= 0 || _rect.Height <= 0) return;
            using var pen = new Pen(Color.Lime, 2);
            using var brush = new SolidBrush(Color.FromArgb(40, 0, 255, 0));
            e.Graphics.FillRectangle(brush, _rect);
            e.Graphics.DrawRectangle(pen, _rect);

            // 手柄
            foreach (var hr in GetHandleRects(_rect))
                e.Graphics.FillRectangle(Brushes.Lime, hr);

            var screen = RectangleToScreen(_rect);
            var tip = _rect.Width > 5
                ? $"屏幕({screen.X},{screen.Y}) {_rect.Width}x{_rect.Height}  |  框内单击确认 · 拖角缩放 · 右键取消"
                : "拖出聊天区域";
            e.Graphics.DrawString(tip, Font, Brushes.White,
                _rect.Width > 5 ? _rect.Left : 20,
                _rect.Width > 5 ? Math.Max(0, _rect.Top - 22) : 20);
        }

        private static Rectangle[] GetHandleRects(Rectangle r)
        {
            int s = HandleHit;
            int cx = r.Left + r.Width / 2, cy = r.Top + r.Height / 2;
            return new[]
            {
            new Rectangle(r.Left - s/2, r.Top - s/2, s, s),          // 0 NW
            new Rectangle(cx - s/2, r.Top - s/2, s, s),               // 1 N
            new Rectangle(r.Right - s/2, r.Top - s/2, s, s),          // 2 NE
            new Rectangle(r.Right - s/2, cy - s/2, s, s),             // 3 E
            new Rectangle(r.Right - s/2, r.Bottom - s/2, s, s),       // 4 SE
            new Rectangle(cx - s/2, r.Bottom - s/2, s, s),            // 5 S
            new Rectangle(r.Left - s/2, r.Bottom - s/2, s, s),        // 6 SW
            new Rectangle(r.Left - s/2, cy - s/2, s, s),              // 7 W
        };
        }

        private int HitHandle(Point p)
        {
            var handles = GetHandleRects(_rect);
            for (int i = 0; i < handles.Length; i++)
                if (handles[i].Contains(p)) return i;
            return -1;
        }

        private static Rectangle ResizeByHandle(Rectangle r, int handle, Point p)
        {
            int l = r.Left, t = r.Top, right = r.Right, b = r.Bottom;
            switch (handle)
            {
                case 0: l = p.X; t = p.Y; break;
                case 1: t = p.Y; break;
                case 2: right = p.X; t = p.Y; break;
                case 3: right = p.X; break;
                case 4: right = p.X; b = p.Y; break;
                case 5: b = p.Y; break;
                case 6: l = p.X; b = p.Y; break;
                case 7: l = p.X; break;
            }
            if (right < l) (l, right) = (right, l);
            if (b < t) (t, b) = (b, t);
            return Rectangle.FromLTRB(l, t, Math.Max(l + 5, right), Math.Max(t + 5, b));
        }
    }
}