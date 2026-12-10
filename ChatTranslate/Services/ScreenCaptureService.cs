using System.Drawing.Imaging;

namespace League.ChatTranslate.Services
{
    public static class ScreenCaptureService
    {
        public static byte[] CaptureRegion(int x, int y, int width, int height)
        {
            if (width <= 0 || height <= 0)
                throw new ArgumentException("截图区域无效，请先校准聊天区域");

            using var bmp = new Bitmap(width, height);
            using (var g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(x, y, 0, 0, new Size(width, height));
            }

            using var ms = new MemoryStream();
            bmp.Save(ms, ImageFormat.Png);
            return ms.ToArray();
        }
    }
}