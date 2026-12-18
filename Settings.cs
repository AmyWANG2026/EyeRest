using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Xml.Serialization;
using Microsoft.Win32;

namespace EyeRest
{
    public class Options
    {
        public int Minutes = 20;
        public int Seconds = 20;
        public bool PauseMedia = true;
        public bool ResumeMedia = true;
        public bool AllDisplays = true;
        public bool ShowClock = true;
        public bool ClockOnTop = true;
        public int ClockPercent = 100;
        public int? ClockX, ClockY;
        internal Options Copy() { return (Options)MemberwiseClone(); }

        internal static readonly string FileName = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EyeRest", "settings.xml");

        internal static Options Read(string file)
        {
            try
            {
                using (var stream = File.OpenRead(file))
                {
                    var data = (Options)new XmlSerializer(typeof(Options)).Deserialize(stream);
                    if (data.ClockPercent < 75 || data.ClockPercent > 150) data.ClockPercent = 100;
                    if (data.Minutes >= 1 && data.Minutes <= 240 && data.Seconds >= 5 && data.Seconds <= 600)
                        return data;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (InvalidOperationException) { }
            return new Options();
        }

        internal void Save(string file)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string tmp = file + ".tmp";
            using (var stream = File.Create(tmp)) new XmlSerializer(typeof(Options)).Serialize(stream, this);
            if (File.Exists(file)) File.Replace(tmp, file, null);
            else File.Move(tmp, file);
        }
    }

    internal static class Startup
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        static string Command { get { return "\"" + Application.ExecutablePath + "\" --startup"; } }
        public static bool Enabled
        {
            get { return String.Equals(Registry.GetValue(@"HKEY_CURRENT_USER\" + RunKey, "EyeRest", null) as string,
                                       Command, StringComparison.OrdinalIgnoreCase); }
            set
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) key.SetValue("EyeRest", Command);
                    else key.DeleteValue("EyeRest", false);
                }
            }
        }
    }

    internal sealed class SettingsForm : Form
    {
        internal Options Result;
        static readonly Color Ink = Color.FromArgb(25, 50, 54);
        static readonly Color Accent = Color.FromArgb(0, 110, 97);
        static readonly Color Muted = Color.FromArgb(75, 100, 103);

        public SettingsForm(Options current, Icon icon, bool startup)
        {
            Text = "EyeRest  ·  设置";
            Icon = icon;
            Font = new Font("Microsoft YaHei UI", 10f);
            BackColor = Color.White;
            ForeColor = Ink;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(416, 458);
            AddLabel("用眼休息", 26, 19, 255, 40, 17, Ink, true);
            AddLabel("静音休息，点击「结束休息」或按 Esc 返回。", 28, 62, 360, 26, 10, Muted, false);
            var minutes = Number("提醒间隔", "分钟", 108, 1, 240, current.Minutes);
            var seconds = Number("休息时长", "秒", 151, 5, 600, current.Seconds);
            var pause = Check("休息时暂停正在播放的媒体", 205, current.PauseMedia);
            var resume = Check("结束后自动继续播放", 240, current.ResumeMedia);
            resume.Enabled = pause.Checked;
            pause.CheckedChanged += delegate { resume.Enabled = pause.Checked; };
            var displays = Check("覆盖所有显示器", 275, current.AllDisplays);
            var boot = Check("登录 Windows 时启动", 310, startup);
            var hint = AddLabel("保存后从头计时。右键时钟或托盘可调整悬浮窗。", 28, 351, 375, 38, 9, Muted, false);
            var save = new Button {Text="保存", Bounds=new Rectangle(278,394,108,39), BackColor=Accent,
                                   ForeColor=Color.White, FlatStyle=FlatStyle.Flat};
            save.FlatAppearance.BorderSize = 0;
            var cancel = new Button {Text="取消", Bounds=new Rectangle(168,394,96,39), FlatStyle=FlatStyle.Flat,
                                     DialogResult=DialogResult.Cancel};
            cancel.FlatAppearance.BorderColor = Color.FromArgb(203,217,215);
            Controls.AddRange(new Control[]{save,cancel});
            AcceptButton = save;
            CancelButton = cancel;
            save.Click += delegate {
                var next = current.Copy();
                next.Minutes = (int)minutes.Value;
                next.Seconds = (int)seconds.Value;
                next.PauseMedia = pause.Checked;
                next.ResumeMedia = resume.Checked;
                next.AllDisplays = displays.Checked;
                try
                {
                    next.Save(Options.FileName);
                    if (boot.Checked != startup) Startup.Enabled = boot.Checked;
                    Result = next;
                    DialogResult = DialogResult.OK;
                    Close();
                }
                catch (Exception ex)
                {
                    hint.ForeColor = Color.Firebrick;
                    hint.Text = "设置未完全保存。" + ex.Message;
                }
            };
            AutoScaleDimensions = new SizeF(96,96);
            AutoScaleMode = AutoScaleMode.Dpi;
        }

        Label AddLabel(string text, int x, int y, int w, int h, float size, Color color, bool bold)
        {
            var label = new Label {Text=text, Bounds=new Rectangle(x,y,w,h), ForeColor=color,
                TextAlign=ContentAlignment.MiddleLeft, Font=new Font(Font.FontFamily,size,bold?FontStyle.Bold:FontStyle.Regular)};
            Controls.Add(label);
            return label;
        }
        NumericUpDown Number(string name, string unit, int y, int min, int max, int value)
        {
            AddLabel(name, 28,y,160,29,10,Ink,false);
            var n = new NumericUpDown {Minimum=min, Maximum=max, Value=value,
                TextAlign=HorizontalAlignment.Center, Bounds=new Rectangle(230,y,98,30)};
            Controls.Add(n);
            AddLabel(unit,342,y,60,29,10,Muted,false);
            return n;
        }
        CheckBox Check(string text, int y, bool value)
        {
            var c = new CheckBox {Text=text, Checked=value, Bounds=new Rectangle(31,y,360,29)};
            Controls.Add(c);
            return c;
        }
    }
}
