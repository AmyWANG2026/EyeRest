using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace EyeRest
{
    // One borderless window per monitor avoids mixed-DPI gaps on extended desktops.
    internal sealed class BlackScreen : Form
    {
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
        readonly Label prompt = new Label();
        readonly Button finish = new Button();
        readonly Font promptFont = new Font("Microsoft YaHei UI", 18f);
        readonly Font buttonFont = new Font("Microsoft YaHei UI", 11f);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
        readonly Action end;
        public BlackScreen(Action end)
        {
            this.end = end;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.Black;
            TopMost = true;
            Cursor = Cursors.Default;
            prompt.Text = "请眺望远处，让眼睛休息一下";
            prompt.Font = promptFont;
            prompt.ForeColor = Color.FromArgb(179, 196, 207);
            prompt.TextAlign = ContentAlignment.MiddleCenter;
            finish.Name = "EndRest";
            finish.Text = "结束休息";
            finish.Font = buttonFont;
            finish.ForeColor = Color.FromArgb(132, 204, 241);
            finish.BackColor = Color.FromArgb(9, 22, 30);
            finish.FlatStyle = FlatStyle.Flat;
            finish.FlatAppearance.BorderColor = Color.FromArgb(45, 98, 124);
            finish.FlatAppearance.MouseOverBackColor = Color.FromArgb(19, 51, 67);
            finish.FlatAppearance.MouseDownBackColor = Color.FromArgb(29, 66, 86);
            finish.Cursor = Cursors.Hand;
            finish.Click += delegate { end(); };
            Controls.AddRange(new Control[]{prompt, finish});
        }
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (prompt == null || !IsHandleCreated) return;
            float scale = Math.Max(96u, GetDpiForWindow(Handle)) / 96f;
            int x = ClientSize.Width / 2, y = ClientSize.Height / 2;
            int width = (int)(152 * scale);
            prompt.SetBounds(0, y - (int)(70 * scale), ClientSize.Width, (int)(72 * scale));
            finish.SetBounds(x - width / 2, y + (int)(14 * scale), width, (int)(46 * scale));
        }
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) { promptFont.Dispose(); buttonFont.Dispose(); }
        }
        public void Cover(Rectangle rect)
        {
            Bounds = rect;
            Show();
            SetWindowPos(Handle, new IntPtr(-1), rect.Left, rect.Top, rect.Width, rect.Height, 0x0010);
            PerformLayout();
            Update();
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x10) { end(); return; }
            base.WndProc(ref m);
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { end(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    internal sealed class Curtain : IDisposable
    {
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
        readonly List<BlackScreen> windows = new List<BlackScreen>();
        readonly IntPtr previous = GetForegroundWindow();
        public static bool EscapePressed { get { return GetAsyncKeyState(27) < 0; } }
        public void Show(bool all, Action end)
        {
            var displays = all ? Screen.AllScreens : new Screen[]{Screen.PrimaryScreen};
            foreach (var display in displays)
            {
                var form = new BlackScreen(end);
                windows.Add(form);
                form.Cover(display.Bounds);
            }
            if (windows.Count != 0) SetForegroundWindow(windows[windows.Count - 1].Handle);
        }
        public void Dispose()
        {
            var current = GetForegroundWindow();
            bool restore = windows.Exists(w => w.IsHandleCreated && w.Handle == current);
            if (restore && previous != IntPtr.Zero) SetForegroundWindow(previous);
            foreach (var form in windows) form.Dispose();
            windows.Clear();
        }
    }

    internal sealed class Schedule
    {
        public long Due { get; private set; }
        public long PausedUntil { get; private set; }
        public void Reset(long now, int minutes) { Due = now + minutes * 60000L; PausedUntil = 0; }
        public long PauseDuration { get; private set; }
        public void Pause(long now, int minutes) { PauseDuration = minutes * 60000L; PausedUntil = now + PauseDuration; }
        public bool Ready(long now, int minutes)
        {
            if (PausedUntil != 0 && now >= PausedUntil) Reset(now, minutes);
            return PausedUntil == 0 && now >= Due;
        }
        public string Status(long now)
        {
            long left = Math.Max(0, ((PausedUntil != 0 ? PausedUntil : Due) - now + 999) / 1000);
            return (PausedUntil != 0 ? "暂停剩余  " : "下次休息  ") + (left/60).ToString("00") + ":" + (left%60).ToString("00");
        }
    }
}
