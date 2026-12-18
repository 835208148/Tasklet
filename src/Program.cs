using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

[assembly: AssemblyTitle("Tasklet")]
[assembly: AssemblyProduct("Tasklet")]
[assembly: AssemblyVersion("2.2.1.0")]
namespace QingDan
{
    static class Program
    {
        public static string Home;
        public static void Error(Exception e)
        {
            try { File.AppendAllText(Path.Combine(Home, "error.log"), DateTime.Now + " " + e + Environment.NewLine); } catch { }
            MessageBox.Show(e.GetBaseException().Message + "\n\n数据目录\n" + Home, "Tasklet · 操作未完成", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        [STAThread]
        static void Main()
        {
            try
            {
                string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                // Keep existing data and single-instance identity across the Tasklet rename.
                Home = Path.Combine(roaming, "QingDanDesk");
                bool first;
                using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\QingDanDesk.v2.Show", out first))
                {
                    if (!first) { signal.Set(); return; }
                    var application = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                    application.DispatcherUnhandledException += (s,e) => { e.Handled = true; Error(e.Exception); };
                    var store = new Storage(Home, Path.Combine(roaming, "To-do list"));
                    using (var screen = new Desk(store))
                    {
                        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
                        timer.Tick += (s,e) => { if (signal.WaitOne(0)) screen.Restore(); };
                        timer.Start();
                        application.Run(screen.Main);
                        timer.Stop();
                    }
                }
            }
            catch (Exception e) { Error(e); }
        }
    }

    public partial class Desk : IDisposable
    {
        public readonly Window Main;
        public readonly Storage Store;
        readonly Preferences prefs;
        readonly DispatcherTimer clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        Forms.NotifyIcon tray;
        Forms.ToolStripMenuItem trayPin;
        Window mini, modal;
        bool quitting;
        DateTime last = DateTime.Now;
        static readonly Brush Accent = Paint("#C94C26"), Pale = Paint("#FBE6DC"), Muted = Paint("#71786E"), Ink = Paint("#252820");
        static Brush Paint(string hex)
        {
            var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
            b.Freeze();
            return b;
        }
        public T Get<T>(string name) where T : FrameworkElement { return (T)Main.FindName(name); }
        Button Btn(string name) { return Get<Button>(name); }
        void Click(string name, Action action) { Btn(name).Click += (s,e) => action(); }
        void Show(string name, bool on) { Get<FrameworkElement>(name).Visibility = on ? Visibility.Visible : Visibility.Collapsed; }
        void Text(string name, string value) { Get<TextBlock>(name).Text = value; }
        static TextBlock Label(string value, double size, Brush brush)
        {
            return new TextBlock { Text=value, FontSize=size, Foreground=brush, TextWrapping=TextWrapping.Wrap };
        }
        static void Try(Action act)
        {
            try { act(); }
            catch (Exception ex) { Program.Error(ex); }
        }
        public Desk(Storage store)
        {
            Store = store;
            prefs = store.LoadPrefs();
            using (var stream = typeof(Desk).Assembly.GetManifestResourceStream("Main.xaml"))
                Main = (Window)XamlReader.Load(stream);
            Main.Language = XmlLanguage.GetLanguage("zh-CN");
            using (var icon = Drawing.Icon.ExtractAssociatedIcon(typeof(Desk).Assembly.Location))
                Main.Icon = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            // Only the WPF border draws the curve. A second, binary Win32 clip cuts off antialiased pixels.
            WindowChrome.SetWindowChrome(Main, new WindowChrome { CaptionHeight=0, GlassFrameThickness=new Thickness(0),
                CornerRadius=new CornerRadius(0), ResizeBorderThickness=new Thickness(5), UseAeroCaptionButtons=false });
            // The previous default can round to 426.4 × 610.4 on a 125% display.
            bool oldDefault = prefs.LayoutVersion == 0 && Math.Abs(prefs.Width - 426) < 1 && Math.Abs(prefs.Height - 610) < 1;
            if (oldDefault && prefs.Left.HasValue) prefs.Left += prefs.Width - Main.Width;
            if (!oldDefault && prefs.Width > 0 && prefs.Height > 0)
            {
                Main.Width = Math.Max(Main.MinWidth, Math.Min(SystemParameters.WorkArea.Width, prefs.Width));
                Main.Height = Math.Max(Main.MinHeight, Math.Min(SystemParameters.WorkArea.Height, prefs.Height));
            }
            Main.Left = prefs.Left ?? SystemParameters.WorkArea.Right - Main.Width - 32;
            Main.Top = prefs.Top ?? Math.Max(16, (SystemParameters.WorkArea.Height-Main.Height)/2);
            Main.SourceInitialized += (s,e) => Fit(Main);
            Get<Grid>("Bar").MouseLeftButtonDown += (s,e) => { if (e.LeftButton == MouseButtonState.Pressed) Main.DragMove(); };
            Main.Closing += (s,e) => { if (!quitting && tray != null) { e.Cancel = true; Hide(); } };
            Main.Closed += (s,e) => { clock.Stop(); SavePosition(); if (mini != null) mini.Close(); };
            Main.PreviewKeyDown += OnKey;
            Click("Quit", Exit);
            Click("Hide", Hide);
            Click("Mini", Collapse);
            Click("Pin", Pin);
            Click("Minimize", () => Main.WindowState=WindowState.Minimized);
            Click("Settings", Options);
            BindTasks();
            SetPin();
            Refresh(true);
            if (Store.Notice != null) Message(Store.Notice);
            Main.ContentRendered += (s,e) =>
            {
                if (tray == null) Try(SetupTray);
                if (!Store.Locked) Get<TextBox>("Entry").Focus();
            };
            clock.Tick += (s,e) =>
            {
                DateTime now = DateTime.Now;
                if (now.Date != last.Date || now.Minute != last.Minute || now.Hour != last.Hour)
                {
                    if (last.Date != now.Date) page = 0;
                    last = now;
                    if (dragging == null) Refresh(false);
                }
                if (now >= expires && expires != DateTime.MinValue) ClearMessage();
            };
            clock.Start();
        }
        static void Fit(Window w)
        {
            var handle = new WindowInteropHelper(w).Handle;
            var transform = HwndSource.FromHwnd(handle).CompositionTarget.TransformFromDevice;
            var area = Forms.Screen.FromHandle(handle).WorkingArea;
            var min = transform.Transform(new Point(area.Left, area.Top));
            var max = transform.Transform(new Point(area.Right, area.Bottom));
            w.Left = Math.Max(min.X, Math.Min(max.X-w.Width, w.Left));
            w.Top = Math.Max(min.Y, Math.Min(max.Y-w.Height, w.Top));
        }
        void SavePosition()
        {
            if (Main.WindowState == WindowState.Normal)
            {
                prefs.LayoutVersion = 1;
                prefs.Left = Main.Left; prefs.Top = Main.Top; prefs.Width = Main.Width; prefs.Height = Main.Height;
            }
            try { Store.SavePrefs(prefs); } catch (Exception ex) { Message("窗口位置未保存 · " + ex.Message); }
        }
        void SetPin()
        {
            Main.Topmost = prefs.Pinned;
            if (mini != null) mini.Topmost = prefs.Pinned;
            if (trayPin != null) trayPin.Checked = prefs.Pinned;
            Btn("Pin").Background = prefs.Pinned ? Pale : Brushes.Transparent;
            Btn("Pin").Foreground = prefs.Pinned ? Accent : Muted;
            Btn("Pin").ToolTip = prefs.Pinned ? "取消置顶" : "窗口置顶";
        }
        void Pin() { prefs.Pinned = !prefs.Pinned; SetPin(); SavePosition(); }
        void SetupTray()
        {
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("打开 Tasklet", null, (s,e) => Restore());
            trayPin = (Forms.ToolStripMenuItem)menu.Items.Add("窗口置顶", null, (s,e) => Pin());
            trayPin.Checked = prefs.Pinned;
            menu.Items.Add("设置", null, (s,e) => { Restore(); if (modal == null) Options(); });
            menu.Items.Add("退出", null, (s,e) => Exit());
            var icon = new Forms.NotifyIcon { Text = Main.Title, Icon = Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location), ContextMenuStrip = menu };
            icon.MouseClick += (s,e) => { if (e.Button == Forms.MouseButtons.Left) Restore(); };
            icon.Visible = true;
            tray = icon;
        }
        void Hide()
        {
            if (tray == null) { Main.WindowState = WindowState.Minimized; return; }
            SavePosition();
            Main.Hide();
        }
        public void Restore()
        {
            if (mini != null) { mini.Close(); mini = null; }
            Main.Show();
            Main.WindowState = WindowState.Normal;
            Fit(Main);
            Main.Activate();
            if (modal != null) modal.Activate();
        }
        public void Exit()
        {
            if (modal != null) { modal.Activate(); return; }
            quitting = true;
            Main.Close();
        }
        void Collapse()
        {
            SavePosition();
            const int side = 46;
            int remaining = Store.Data.Items.Count(t => !t.Done);
            var dot = new Grid { Background=Brushes.Transparent, Cursor=Cursors.Hand,
                ToolTip=remaining+" 项待办 · 单击展开，按住拖动" };
            using (var stream = typeof(Desk).Assembly.GetManifestResourceStream("zoro.png"))
                dot.Children.Add(new Image { Source=BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad) });
            if (remaining > 0)
            {
                var count = Label(remaining > 99 ? "99+" : remaining.ToString(), 10, Brushes.White);
                count.TextAlignment=TextAlignment.Center;
                dot.Children.Add(new Border { Child=count, Background=Accent, CornerRadius=new CornerRadius(8),
                    MinWidth=16, Padding=new Thickness(3,1,3,1), HorizontalAlignment=HorizontalAlignment.Right,
                    VerticalAlignment=VerticalAlignment.Top });
            }
            mini = new Window { WindowStyle=WindowStyle.None, AllowsTransparency=true, Background=Brushes.Transparent,
                ShowInTaskbar=false, Topmost=prefs.Pinned, Width=side, Height=side, Left=Main.Left+Main.Width-side,
                Top=Main.Top, Content=dot, ResizeMode=ResizeMode.NoResize };
            Point origin = new Point();
            bool moved = false;
            dot.MouseLeftButtonDown += (s,e) => { origin = e.GetPosition(dot); moved = false; dot.CaptureMouse(); };
            dot.MouseMove += (s,e) =>
            {
                if (!dot.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
                Vector delta = e.GetPosition(dot)-origin;
                if (delta.Length < 4 && !moved) return;
                moved = true;
                mini.Left += delta.X; mini.Top += delta.Y;
                Fit(mini);
            };
            dot.MouseLeftButtonUp += (s,e) =>
            {
                dot.ReleaseMouseCapture();
                if (!moved) Restore();
                else { Main.Left = mini.Left+side-Main.Width; Main.Top = mini.Top; Fit(Main); SavePosition(); }
            };
            mini.PreviewKeyDown += (s,e) => { if (e.Key == Key.Escape) Restore(); };
            mini.PreviewKeyDown += (s,e) =>
            {
                if (e.SystemKey == Key.F4) { e.Handled=true; Restore(); }
            };
            mini.Show(); Fit(mini); Main.Hide();
        }
        public void Dispose()
        {
            clock.Stop();
            if (tray != null) { tray.Visible=false; tray.ContextMenuStrip.Dispose(); tray.Icon.Dispose(); tray.Dispose(); }
        }
    }
}
