using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly:AssemblyTitle("EyeRest")]
[assembly:AssemblyVersion("1.1.1.0")]
[assembly:AssemblyDescription("静音护眼休息计时器")]
namespace EyeRest
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            bool owner;
            using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\EyeRest.Settings.v1", out owner))
            {
                bool manual = Array.IndexOf(args, "--startup") < 0;
                if (!owner) { if (manual) signal.Set(); return; }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (var app = new TrayApp(signal))
                {
                    if (manual) signal.Set();
                    Application.Run(app);
                }
            }
        }
    }

    // A hidden top-level window receives lock, suspend and display change notifications.
    sealed class Events : NativeWindow, IDisposable
    {
        [DllImport("wtsapi32.dll")] static extern bool WTSRegisterSessionNotification(IntPtr window, int flags);
        [DllImport("wtsapi32.dll")] static extern bool WTSUnRegisterSessionNotification(IntPtr window);
        readonly Action<bool> session;
        readonly Action display;
        public Events(Action<bool> session, Action display)
        {
            this.session = session;
            this.display = display;
            CreateHandle(new CreateParams());
            WTSRegisterSessionNotification(Handle, 0);
        }
        protected override void WndProc(ref Message m)
        {
            int code = unchecked((int)m.WParam.ToInt64());
            if (m.Msg == 0x02B1 && (code == 7 || code == 8 || code == 2 || code == 4 || code == 1 || code == 3))
                session(code == 7 || code == 2 || code == 4);
            if (m.Msg == 0x218 && (code == 4 || code == 7 || code == 18)) session(code == 4);
            if (m.Msg == 0x007e) display();
            base.WndProc(ref m);
        }
        public void Dispose() { WTSUnRegisterSessionNotification(Handle); DestroyHandle(); }
    }

    sealed class TrayApp : ApplicationContext
    {
        readonly EventWaitHandle signal;
        readonly NotifyIcon tray = new NotifyIcon();
        readonly Icon icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        readonly ContextMenuStrip menu = new ContextMenuStrip();
        readonly ToolStripMenuItem status = new ToolStripMenuItem { Enabled=false };
        readonly ToolStripMenuItem pause = new ToolStripMenuItem("暂停提醒");
        readonly ToolStripMenuItem last = new ToolStripMenuItem { Enabled=false, Visible=false };
        readonly Events events;
        readonly FloatingClock widget;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer {Interval=500};
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly Schedule schedule = new Schedule();
        Options options;
        SettingsForm settings;
        Curtain curtain;
        MediaBreak media;
        long deadline, trialAt, lastTick;
        bool locked, pendingEnd, quitting, trial;
        long Now { get { return clock.ElapsedMilliseconds; } }

        public TrayApp(EventWaitHandle signal) : this(signal, Options.Read(Options.FileName)) { }
        internal TrayApp(EventWaitHandle signal, Options initial)
        {
            options = initial;
            this.signal = signal;
            menu.ShowImageMargin = false;
            menu.Font = new Font("Microsoft YaHei UI", 10f);
            menu.Items.Add(status);
            menu.Items.Add(last);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("立即休息", null, delegate { StartBreak(false); });
            menu.Items.Add("5 秒后试用黑屏（持续 5 秒）", null, delegate { trialAt = Now + 5000; UpdateStatus(); });
            foreach (int duration in new[]{15,30,60,120})
            {
                int mins = duration;
                pause.DropDownItems.Add(mins + " 分钟", null, delegate {
                    trialAt = 0;
                    schedule.Pause(Now, mins);
                    UpdateStatus();
                });
            }
            menu.Items.Add(pause);
            var reset = menu.Items.Add("重新计时", null, delegate { Reset(); });
            menu.Items.Add(new ToolStripSeparator());
            AddClockMenu();
            menu.Items.Add("设置…", null, delegate { signal.Set(); });
            menu.Items.Add("退出 EyeRest", null, delegate { quitting = true; ExitThread(); });
            menu.Opening += delegate {
                last.Visible = last.Text.Length != 0;
                reset.Text = trialAt != 0 ? "取消试用并重新计时" : schedule.PausedUntil != 0 ? "恢复提醒" : "重新计时";
            };
            tray.Icon = icon;
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += delegate { signal.Set(); };
            widget = new FloatingClock(menu, p => {
                options.ClockX = p.X;
                options.ClockY = p.Y;
                SaveClock();
            });
            events = new Events(SessionChanged, delegate {
                if (curtain != null) pendingEnd = true;
                if (widget.Visible) widget.Fit();
            });
            Reset();
            tray.Visible = true;
            timer.Tick += Tick;
            timer.Start();
        }

        void AddClockMenu()
        {
            var group = new ToolStripMenuItem("悬浮时钟");
            menu.Items.Add(group);
            var visible = new ToolStripMenuItem("显示时钟");
            var onTop = new ToolStripMenuItem("始终置顶");
            visible.Click += delegate { options.ShowClock = !options.ShowClock; SaveClock(); };
            onTop.Click += delegate { options.ClockOnTop = !options.ClockOnTop; SaveClock(); };
            group.DropDownItems.Add(visible);
            group.DropDownItems.Add(onTop);
            group.DropDownItems.Add(new ToolStripSeparator());
            foreach (int percent in new[]{75,100,125,150})
            {
                int size = percent;
                var item = new ToolStripMenuItem(size + "%");
                group.DropDownItems.Add(item);
                item.Click += delegate { options.ClockPercent = size; SaveClock(); };
                group.DropDownOpening += delegate { item.Checked = options.ClockPercent == size; };
            }
            group.DropDownOpening += delegate {
                visible.Checked = options.ShowClock;
                onTop.Checked = options.ClockOnTop;
            };
        }
        void SaveClock()
        {
            try { options.Save(Options.FileName); }
            catch (Exception) { last.Text = "悬浮时钟设置未保存"; }
            UpdateStatus();
        }
        void UpdateStatus()
        {
            long now = Now;
            bool paused = trialAt == 0 && schedule.PausedUntil != 0;
            long due = trialAt != 0 ? trialAt : paused ? schedule.PausedUntil : schedule.Due;
            long total = trialAt != 0 ? 5000 : paused ? schedule.PauseDuration : options.Minutes * 60000L;
            if (locked || curtain != null || quitting) widget.Hide();
            else widget.RefreshClock(options, due - now, total, paused);
            string text = trialAt != 0 ? "即将试用黑屏" : schedule.Status(now);
            status.Text = text;
            if (tray.Text != "EyeRest  ·  " + text) tray.Text = "EyeRest  ·  " + text;
        }
        void Reset()
        {
            trialAt = 0;
            schedule.Reset(Now, options.Minutes);
            UpdateStatus();
        }
        void SessionChanged(bool away)
        {
            locked = away;
            if (away) widget.Hide();
            if (curtain != null) EndBreak(false);
            if (schedule.PausedUntil == 0) Reset();
            trialAt = 0;
        }
        void Tick(object sender, EventArgs e)
        {
            long now = Now;
            bool gap = now - lastTick > 30000;
            lastTick = now;
            if (curtain != null)
            {
                if (gap || pendingEnd || now >= deadline || Curtain.EscapePressed) EndBreak(!gap);
                return;
            }
            if (locked || quitting) return;
            if (gap && schedule.PausedUntil == 0) Reset();
            if (signal.WaitOne(0))
            {
                if (settings != null) { settings.Activate(); return; }
                trialAt = 0;
                settings = new SettingsForm(options, icon, Startup.Enabled);
                settings.FormClosed += delegate {
                    if (!quitting && settings.Result != null) { options = settings.Result; Reset(); }
                    settings = null;
                };
                settings.Show();
                settings.Activate();
                return;
            }
            if (trialAt != 0 ? now >= trialAt : schedule.Ready(now, options.Minutes)) StartBreak(trialAt != 0);
            else UpdateStatus();
        }
        internal void StartBreak(bool isTrial)
        {
            if (locked || curtain != null || quitting) return;
            trialAt = 0;
            trial = isTrial;
            pendingEnd = false;
            menu.Close();
            widget.Hide();
            tray.ContextMenuStrip = null;
            curtain = new Curtain();
            try
            {
                if (options.PauseMedia) { media = new MediaBreak(); media.Begin(); }
                curtain.Show(options.AllDisplays, delegate { pendingEnd = true; });
                deadline = Now + (trial ? 5 : options.Seconds) * 1000L;
                timer.Interval = 40;
            }
            catch (Exception)
            {
                EndBreak(true);
                last.Text = "黑屏未能启动，请检查显示设置";
            }
        }
        async void EndBreak(bool allowResume)
        {
            var finished = curtain;
            var audio = media;
            bool showReport = trial;
            curtain = null;
            media = null;
            finished.Dispose();
            timer.Interval = 500;
            tray.ContextMenuStrip = menu;
            Reset();
            if (audio != null)
            {
                string result = await audio.EndAsync(allowResume && options.ResumeMedia);
                if (!quitting && showReport) last.Text = "上次试用 · " + result;
            }
            else if (showReport) last.Text = "上次试用 · 媒体暂停已关闭";
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                quitting = true;
                timer.Dispose();
                if (settings != null) settings.Dispose();
                if (curtain != null) curtain.Dispose();
                events.Dispose();
                widget.Dispose();
                tray.Visible = false;
                tray.Dispose();
                menu.Dispose();
                icon.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
