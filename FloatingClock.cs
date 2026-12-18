using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace EyeRest
{
    internal static class ClockFace
    {
        internal static readonly Color Blue = Color.FromArgb(65, 191, 255);
        internal static float Fill(double fraction, int index)
        {
            return (float)Math.Max(0, Math.Min(1, fraction * 4 - index));
        }
        internal static string Remaining(long seconds, bool paused)
        {
            string amount = seconds < 60 ? seconds + " 秒" : (seconds + 59) / 60 + " 分钟";
            return amount + (paused ? "后恢复" : "后黑屏");
        }
        static void Text(Graphics g, string value, string family, float size, RectangleF area, bool right)
        {
            using (var format = StringFormat.GenericTypographic)
            using (var path = new GraphicsPath())
            using (var font = new FontFamily(family))
            using (var brush = new SolidBrush(Blue))
            using (var matrix = new Matrix())
            {
                path.AddString(value, font, 0, size, PointF.Empty, format);
                var ink = path.GetBounds();
                float scale = Math.Min(1, area.Width / ink.Width);
                float offset = (area.Width - ink.Width * scale) * (right ? 1f : .5f);
                matrix.Translate(area.X + offset - ink.X * scale, area.Y + (area.Height - ink.Height * scale) / 2 - ink.Y * scale);
                matrix.Scale(scale, scale);
                path.Transform(matrix);
                g.FillPath(brush, path);
            }
        }
        // Fixed-width 34 x 54 scoreboard glyphs. Inner contours cut out the counters.
        static readonly int[][][] Digits = {
            new[] { new[]{6,0,28,0,34,6,34,48,28,54,6,54,0,48,0,6},
                    new[]{10,9,24,9,24,45,10,45} },
            new[] { new[]{4,9,14,0,22,0,22,45,31,45,31,54,3,54,3,45,12,45,12,13,4,19} },
            new[] { new[]{0,6,6,0,28,0,34,6,34,25,28,31,10,31,10,45,34,45,34,54,0,54,0,28,6,22,24,22,24,9,10,9,10,15,0,15} },
            new[] { new[]{0,6,6,0,28,0,34,6,34,22,29,27,34,32,34,48,28,54,6,54,0,48,0,39,10,39,10,45,24,45,24,31,9,31,9,22,24,22,24,9,10,9,10,15,0,15} },
            new[] { new[]{0,0,10,0,10,24,22,24,22,0,32,0,32,24,35,24,35,33,32,33,32,54,22,54,22,33,0,33} },
            new[] { new[]{0,0,34,0,34,9,10,9,10,22,28,22,34,28,34,48,28,54,6,54,0,48,0,39,10,39,10,45,24,45,24,31,0,31} },
            new[] { new[]{0,6,6,0,28,0,34,6,34,15,24,15,24,9,10,9,10,22,28,22,34,28,34,48,28,54,6,54,0,48},
                    new[]{10,31,24,31,24,45,10,45} },
            new[] { new[]{0,0,34,0,34,9,18,54,7,54,24,9,10,9,10,16,0,16} },
            new[] { new[]{0,6,6,0,28,0,34,6,34,22,29,27,34,32,34,48,28,54,6,54,0,48,0,32,5,27,0,22},
                    new[]{10,9,24,9,24,22,10,22}, new[]{10,31,24,31,24,45,10,45} },
            new[] { new[]{0,6,6,0,28,0,34,6,34,48,28,54,6,54,0,48,0,39,10,39,10,45,24,45,24,31,6,31,0,25},
                    new[]{10,9,24,9,24,22,10,22} }
        };
        static void ScoreTime(Graphics g, DateTime time)
        {
            int[] values = {time.Hour / 10, time.Hour % 10, time.Minute / 10, time.Minute % 10};
            using (var path = new GraphicsPath(FillMode.Alternate))
            using (var ink = new SolidBrush(Blue))
            {
                for (int i = 0; i < values.Length; i++)
                {
                    int x = 13 + 40 * i + (i >= 2 ? 12 : 0);
                    foreach (var contour in Digits[values[i]])
                    {
                        var points = new Point[contour.Length / 2];
                        for (int p = 0; p < points.Length; p++)
                            points[p] = new Point(x + contour[2*p], 4 + contour[2*p+1]);
                        path.AddPolygon(points);
                    }
                }
                path.AddRectangle(new Rectangle(92, 17, 8, 8));
                path.AddRectangle(new Rectangle(92, 37, 8, 8));
                g.FillPath(ink, path);
            }
        }
        internal static Bitmap Render(DateTime time, string caption, double fraction, float scale)
        {
            var bmp = new Bitmap((int)Math.Ceiling(192 * scale), (int)Math.Ceiling(116 * scale), PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                // One alpha step keeps even the gaps between digits draggable and right-clickable.
                g.Clear(Color.FromArgb(1, 0, 0, 0));
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.ScaleTransform(scale, scale);
                ScoreTime(g, time);
                Text(g, time.ToString("yyyy年MM月dd日", CultureInfo.InvariantCulture), "Microsoft YaHei UI", 21, new RectangleF(3, 64, 186, 25), false);
                Text(g, caption, "Microsoft YaHei UI", 13, new RectangleF(99, 94, 89, 18), true);
                using (var pale = new Pen(Color.FromArgb(70, Blue), 5))
                using (var blue = new Pen(Blue, 5))
                {
                    pale.StartCap = pale.EndCap = blue.StartCap = blue.EndCap = LineCap.Round;
                    for (int i = 0; i < 4; i++)
                    {
                        float x = 7 + i * 24, fill = Fill(fraction, i);
                        g.DrawLine(pale, x, 103, x + 15, 103);
                        if (fill > 0) g.DrawLine(blue, x, 103, x + 15 * fill, 103);
                    }
                }
            }
            return bmp;
        }
    }

    internal sealed class FloatingClock : Form
    {
        [StructLayout(LayoutKind.Sequential, Pack=1)]
        struct Blend { public byte Operation, Flags, Alpha, Format; }
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dst, ref Point at, ref Size size,
            IntPtr dc, ref Point source, int color, ref Blend blend, int flags);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        readonly Action<Point> remember;
        Point grab;
        bool dragging, placed;
        long lastMinute = -1, lastSecond = -1;
        float lastScale;
        string lastCaption;
        double lastFraction;
        internal FloatingClock(ContextMenuStrip menu, Action<Point> remember)
        {
            this.remember = remember;
            ContextMenuStrip = menu;
            StartPosition = FormStartPosition.Manual;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            Cursor = Cursors.SizeAll;
            Size = new Size(192,116);
            Text = "EyeRest 悬浮时钟";
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= 0x80000 | 0x08000000 | 0x80; // layered, no activation, tool window
                return p;
            }
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            grab = e.Location;
            Capture = dragging = true;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging && Capture) Location = Point.Subtract(Cursor.Position, new Size(grab));
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (dragging && e.Button == MouseButtons.Left) FinishDrag();
        }
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (dragging && !Capture) FinishDrag();
        }
        void FinishDrag()
        {
            dragging = false;
            Capture = false;
            Fit();
            remember(Location);
        }
        internal void Fit()
        {
            var work = Screen.FromRectangle(Bounds).WorkingArea;
            Location = new Point(Math.Max(work.Left, Math.Min(Left, work.Right - Width)),
                                 Math.Max(work.Top, Math.Min(Top, work.Bottom - Height)));
        }
        internal void RefreshClock(Options options, long remainingMs, long intervalMs, bool paused)
        {
            if (!options.ShowClock) { if (Visible) Hide(); return; }
            if (!placed)
            {
                var area = Screen.PrimaryScreen.WorkingArea;
                Location = options.ClockX.HasValue && options.ClockY.HasValue ? new Point(options.ClockX.Value, options.ClockY.Value)
                    : new Point(area.Right - Width - 24, area.Top + 24);
                Fit();
                placed = true;
            }
            if (TopMost != options.ClockOnTop) TopMost = options.ClockOnTop;
            float scale = Math.Max(96u, GetDpiForWindow(Handle)) / 96f * options.ClockPercent / 100f;
            var time = DateTime.Now;
            long minute = time.Ticks / TimeSpan.TicksPerMinute;
            long seconds = Math.Max(0, (remainingMs + 999) / 1000);
            string caption = ClockFace.Remaining(seconds, paused);
            double fraction = (double)(seconds * 1000) / intervalMs;
            if (Visible && lastMinute == minute && lastSecond == seconds && scale == lastScale && caption == lastCaption && fraction == lastFraction) return;
            using (var bmp = ClockFace.Render(time, caption, fraction, scale))
            {
                if (Size != bmp.Size) { Size = bmp.Size; if (!dragging) Fit(); }
                if (!Present(bmp)) { Hide(); return; }
            }
            if (!Visible) Show();
            lastMinute = minute;
            lastSecond = seconds;
            lastCaption = caption;
            lastScale = scale;
            lastFraction = fraction;
        }
        bool Present(Bitmap bmp)
        {
            var dc = CreateCompatibleDC(IntPtr.Zero);
            var native = bmp.GetHbitmap(Color.FromArgb(0));
            var old = SelectObject(dc, native);
            try
            {
                var origin = Point.Empty;
                var location = Location;
                var size = bmp.Size;
                var blend = new Blend {Alpha=255, Format=1};
                return UpdateLayeredWindow(Handle, IntPtr.Zero, ref location, ref size, dc, ref origin, 0, ref blend, 2);
            }
            finally { SelectObject(dc, old); DeleteObject(native); DeleteDC(dc); }
        }
    }
}
