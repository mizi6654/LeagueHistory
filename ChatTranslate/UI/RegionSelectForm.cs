namespace League.ChatTranslate.UI
{
    /// <summary>
    /// 全屏半透明，拖拽框选后回车确认、Esc 取消
    /// </summary>
    public class RegionSelectForm : Form
    {
        private Point _start;
        private Rectangle _rect;
        private bool _dragging;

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

        private void OnDown(object? s, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            _dragging = true;
            _start = e.Location;
            _rect = new Rectangle(_start, Size.Empty);
        }

        private void OnMove(object? s, MouseEventArgs e)
        {
            if (!_dragging) return;
            int x = Math.Min(_start.X, e.X);
            int y = Math.Min(_start.Y, e.Y);
            int w = Math.Abs(e.X - _start.X);
            int h = Math.Abs(e.Y - _start.Y);
            _rect = new Rectangle(x, y, w, h);
            Invalidate();
        }

        private void OnUp(object? s, MouseEventArgs e)
        {
            _dragging = false;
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
                // 转成屏幕坐标（本窗体全屏，Client ≈ Screen）
                SelectedRegion = RectangleToScreen(_rect);
                DialogResult = DialogResult.OK;
                Close();
            }
        }

        private void OnPaint(object? s, PaintEventArgs e)
        {
            if (_rect.Width <= 0 || _rect.Height <= 0) return;
            using var pen = new Pen(Color.Lime, 2);
            using var brush = new SolidBrush(Color.FromArgb(40, 0, 255, 0));
            e.Graphics.FillRectangle(brush, _rect);
            e.Graphics.DrawRectangle(pen, _rect);
            var tip = $"{_rect.Width} x {_rect.Height}  回车确认 / Esc取消";
            e.Graphics.DrawString(tip, Font, Brushes.White, _rect.Left, Math.Max(0, _rect.Top - 20));
        }
    }
}