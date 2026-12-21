using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Windows.Foundation;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace LinkGauge.RouterInfo
{
    internal static class VersionImport
    {
        // Called only after the user explicitly requests a clipboard import.
        // No browser access, screen capture, clipboard watcher, files or uploads.
        internal static Versions Paste()
        {
            if (Clipboard.ContainsText())
                return Versions.FromText(Clipboard.GetText());
            if (Clipboard.ContainsImage())
                using (var image = Clipboard.GetImage())
                    if (image != null) return FromCrop(image);
            return new Versions();
        }

        internal static Versions FromCrop(Image image)
        {
            if (image.Width > 4096 || image.Height > 2048 || image.Width * image.Height > 4000000)
                return new Versions();
            int scale = image.Width <= 1400 && image.Height <= 500 ? 2 : 1;
            int w = image.Width * scale, h = image.Height * scale;
            byte[] pixels = new byte[w*h*4];
            using (var bitmap = new Bitmap(w,h,PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bitmap))
                {
                    g.Clear(Color.White);
                    g.DrawImage(image, 0, 0, w, h);
                }
                var bits = bitmap.LockBits(new System.Drawing.Rectangle(0,0,w,h), ImageLockMode.ReadOnly, bitmap.PixelFormat);
                try { Marshal.Copy(bits.Scan0, pixels, 0, pixels.Length); }
                finally { bitmap.UnlockBits(bits); }
            }
            // Run Windows OCR on an MTA thread, separate from the STA clipboard.
            var task = Task.Run(() => Recognize(pixels, w, h));
            return task.Wait(12000) ? task.Result : new Versions();
        }

        static Versions Recognize(byte[] pixels, int width, int height)
        {
            var engine = OcrEngine.TryCreateFromLanguage(new Language("en-US")) ??
                         OcrEngine.TryCreateFromUserProfileLanguages();
            if (engine == null || width > OcrEngine.MaxImageDimension || height > OcrEngine.MaxImageDimension)
                return new Versions();
            using (var writer = new DataWriter())
            {
                writer.WriteBytes(pixels);
                using (var bitmap = SoftwareBitmap.CreateCopyFromBuffer(writer.DetachBuffer(),
                    BitmapPixelFormat.Bgra8, width, height, BitmapAlphaMode.Ignore))
                {
                    var op = engine.RecognizeAsync(bitmap);
                    try
                    {
                        var timer = System.Diagnostics.Stopwatch.StartNew();
                        while (op.Status == AsyncStatus.Started)
                        {
                            if (timer.ElapsedMilliseconds > 10000) { op.Cancel(); return new Versions(); }
                            Thread.Sleep(30);
                        }
                        if (op.Status != AsyncStatus.Completed) return new Versions();
                        var result = op.GetResults();
                        // Windows may return the left and right columns as separate
                        // lines. Join words by their baseline before parsing labels.
                        var words = result.Lines.SelectMany(line => line.Words)
                            .OrderBy(word => word.BoundingRect.Y + word.BoundingRect.Height / 2).ToList();
                        var text = new System.Text.StringBuilder();
                        while (words.Count > 0)
                        {
                            var box = words[0].BoundingRect;
                            double center = box.Y + box.Height / 2;
                            var row = words.TakeWhile(word => word.BoundingRect.Y + word.BoundingRect.Height / 2
                                <= center + Math.Max(4, box.Height * 0.65)).ToList();
                            words.RemoveRange(0, row.Count);
                            text.AppendLine(String.Join(" ", row.OrderBy(word => word.BoundingRect.X).Select(word => word.Text)));
                        }
                        return Versions.FromText(text.ToString());
                    }
                    finally { op.Close(); }
                }
            }
        }
    }
}
