using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using EtherEditorNative.Views;
using EtherEditorNative.Backend;

namespace EtherEditorNative
{
    public partial class MainWindow : Window
    {
        public static MainWindow Instance { get; private set; }

        private HomeView _homeView;
        private TranslateView _translateView;
        private string _activeTabName = "home";

        public MainWindow()
        {
            Instance = this;
            InitializeComponent();
            LoadAppIcon();
            StateChanged += MainWindow_StateChanged;

            // Tự co kích thước cửa sổ vừa với màn hình laptop (tránh mất thanh dưới khi DPI 125%/150% hoặc 1366x768)
            var workArea = SystemParameters.WorkArea;
            if (Width > workArea.Width - 16) Width = Math.Max(MinWidth, workArea.Width - 16);
            if (Height > workArea.Height - 16) Height = Math.Max(MinHeight, workArea.Height - 16);

            _homeView = new HomeView();
            _homeView.RequestNavigateTranslate += (s, e) => NavigateToTranslate();
            _homeView.RequestNavigateTranslateWithGame += (s, gameId) =>
            {
                if (_translateView != null && !string.IsNullOrEmpty(gameId))
                {
                    _translateView.SetActiveGame(gameId);
                }
                NavigateToTranslate();
            };
            _homeView.RequestOpenProjectFile += (s, filePath) =>
            {
                if (_translateView != null && !string.IsNullOrEmpty(filePath))
                {
                    _translateView.LoadProjectFromFile(filePath);
                }
                NavigateToTranslate();
            };

            _translateView = new TranslateView();

            // Host đồng thời cả 2 view trong visual tree để triệt tiêu việc rebuild UI gây giật/khựng
            HomeHost.Content = _homeView;
            TranslateHost.Content = _translateView;

            // Khởi động Discord Rich Presence
            EtherEditorNative.Backend.DiscordRpcService.Instance.Initialize();
            EtherEditorNative.Backend.DiscordRpcService.Instance.SetHomePresence();

            // Khởi động Timer kiểm tra trạng thái Nghỉ (Idle / AFK 5 phút)
            InitIdleDetection();

            Closing += (s, e) =>
            {
                try
                {
                    ThemeManager.ThemeChanged -= OnThemeChanged;
                    if (_idleTimer != null) _idleTimer.Stop();
                    EtherEditorNative.Backend.DiscordRpcService.Instance.Shutdown();
                    if (_translateView != null)
                    {
                        _translateView.SaveLastSessionOnClose();
                    }
                }
                catch { }
            };

            // Pre-warm layout cho TranslateView ngay khi window vừa hiển thị (ở mức ưu tiên nền)
            Loaded += MainWindow_Loaded;

            BtnTabHome.Tag = "Active";
            BtnTabTranslate.Tag = null;

            ThemeManager.ThemeChanged += OnThemeChanged;
            UpdateThemeToggleUI(ThemeManager.CurrentTheme);
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    // Cho WPF thực hiện Measure/Arrange trước trên visual tree của TranslateView
                    TranslateHost.UpdateLayout();
                }
                catch { }
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        private void LoadAppIcon()
        {
            try
            {
                string[] searchDirs = new[]
                {
                    System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets"),
                    System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "assets"),
                    System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "assets"),
                    System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "assets")
                };

                string iconPath = null;
                foreach (string dir in searchDirs)
                {
                    if (!System.IO.Directory.Exists(dir)) continue;
                    string p = System.IO.Path.Combine(dir, "app.ico");
                    if (!System.IO.File.Exists(p)) p = System.IO.Path.Combine(dir, "image.ico");
                    if (System.IO.File.Exists(p))
                    {
                        iconPath = p;
                        break;
                    }
                }

                if (!string.IsNullOrEmpty(iconPath) && System.IO.File.Exists(iconPath))
                {
                    var bmp = new System.Windows.Media.Imaging.BitmapImage();
                    bmp.BeginInit();
                    bmp.UriSource = new Uri(iconPath, UriKind.Absolute);
                    bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                    bmp.EndInit();

                    Icon = bmp;
                    if (ImgAppLogo != null) ImgAppLogo.Source = bmp;
                }
            }
            catch { }
        }

        private DispatcherTimer _idleTimer;
        private bool _isIdle = false;

        [StructLayout(LayoutKind.Sequential)]
        private struct LASTINPUTINFO
        {
            public static readonly int SizeOf = Marshal.SizeOf(typeof(LASTINPUTINFO));
            [MarshalAs(UnmanagedType.U4)]
            public UInt32 cbSize;
            [MarshalAs(UnmanagedType.U4)]
            public UInt32 dwTime;
        }

        [DllImport("user32.dll")]
        private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        private static uint GetIdleTimeMs()
        {
            LASTINPUTINFO lastInput = new LASTINPUTINFO();
            lastInput.cbSize = (uint)Marshal.SizeOf(lastInput);
            if (GetLastInputInfo(ref lastInput))
            {
                return unchecked((uint)Environment.TickCount - lastInput.dwTime);
            }
            return 0;
        }

        private void InitIdleDetection()
        {
            _idleTimer = new DispatcherTimer();
            _idleTimer.Interval = TimeSpan.FromSeconds(5);
            _idleTimer.Tick += (s, e) =>
            {
                if (WindowState == WindowState.Minimized)
                {
                    SetIdle(true);
                    return;
                }

                uint idleMs = GetIdleTimeMs();
                // 5 phút không có thao tác (300.000 ms) -> Đang nghỉ
                if (idleMs >= 300000)
                {
                    SetIdle(true);
                }
                else
                {
                    SetIdle(false);
                }
            };
            _idleTimer.Start();
        }

        private void SetIdle(bool idle)
        {
            if (_isIdle == idle) return;
            _isIdle = idle;
            RefreshDiscordRpc();
        }

        public void RefreshDiscordRpc()
        {
            if (_activeTabName == "home")
            {
                EtherEditorNative.Backend.DiscordRpcService.Instance.SetHomePresence(_isIdle);
            }
            else if (_translateView != null)
            {
                _translateView.UpdateDiscordRpcStatus(null, _isIdle);
            }
        }

        private void MainWindow_StateChanged(object sender, EventArgs e)
        {
            if (WindowState == WindowState.Minimized)
            {
                SetIdle(true);
            }
            else
            {
                SetIdle(false);
            }

            if (WindowState == WindowState.Maximized)
            {
                MainGrid.Margin = new Thickness(6, 6, 6, 6);
                if (BtnMaximize != null) BtnMaximize.Content = "\uE923";
            }
            else
            {
                MainGrid.Margin = new Thickness(0);
                if (BtnMaximize != null) BtnMaximize.Content = "\uE922";
            }
        }

        private void NavigateToHome()
        {
            if (_activeTabName == "home") return;
            _activeTabName = "home";

            if (_homeView != null)
            {
                _homeView.LoadRealRecentFiles();
            }

            BtnTabHome.Tag = "Active";
            BtnTabTranslate.Tag = null;

            // Dừng animation cũ nếu có
            HomeHost.BeginAnimation(UIElement.OpacityProperty, null);
            TranslateHost.BeginAnimation(UIElement.OpacityProperty, null);

            HomeHost.Visibility = Visibility.Visible;
            HomeHost.IsHitTestVisible = true;

            DoubleAnimation fadeAnim = new DoubleAnimation
            {
                From = 0.0,
                To = 1.0,
                Duration = TimeSpan.FromMilliseconds(220),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };

            TranslateTransform trans = new TranslateTransform(0, 8);
            HomeHost.RenderTransform = trans;
            DoubleAnimation slideAnim = new DoubleAnimation
            {
                From = 8.0,
                To = 0.0,
                Duration = TimeSpan.FromMilliseconds(220),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            slideAnim.Completed += (s, e) => { HomeHost.RenderTransform = null; };

            DoubleAnimation fadeOut = new DoubleAnimation
            {
                From = 1.0,
                To = 0.0,
                Duration = TimeSpan.FromMilliseconds(150),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            };
            fadeOut.Completed += (s, e) =>
            {
                TranslateHost.Visibility = Visibility.Hidden;
                TranslateHost.IsHitTestVisible = false;
            };

            TranslateHost.BeginAnimation(UIElement.OpacityProperty, fadeOut);
            HomeHost.BeginAnimation(UIElement.OpacityProperty, fadeAnim);
            trans.BeginAnimation(TranslateTransform.YProperty, slideAnim);

            EtherEditorNative.Backend.DiscordRpcService.Instance.SetHomePresence(_isIdle);
        }

        private void NavigateToTranslate()
        {
            if (_activeTabName == "translate") return;
            _activeTabName = "translate";

            BtnTabHome.Tag = null;
            BtnTabTranslate.Tag = "Active";

            HomeHost.BeginAnimation(UIElement.OpacityProperty, null);
            TranslateHost.BeginAnimation(UIElement.OpacityProperty, null);

            TranslateHost.Visibility = Visibility.Visible;
            TranslateHost.IsHitTestVisible = true;

            DoubleAnimation fadeAnim = new DoubleAnimation
            {
                From = 0.0,
                To = 1.0,
                Duration = TimeSpan.FromMilliseconds(220),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };

            TranslateTransform trans = new TranslateTransform(0, 8);
            TranslateHost.RenderTransform = trans;
            DoubleAnimation slideAnim = new DoubleAnimation
            {
                From = 8.0,
                To = 0.0,
                Duration = TimeSpan.FromMilliseconds(220),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            slideAnim.Completed += (s, e) => { TranslateHost.RenderTransform = null; };

            DoubleAnimation fadeOut = new DoubleAnimation
            {
                From = 1.0,
                To = 0.0,
                Duration = TimeSpan.FromMilliseconds(150),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            };
            fadeOut.Completed += (s, e) =>
            {
                HomeHost.Visibility = Visibility.Hidden;
                HomeHost.IsHitTestVisible = false;
            };

            HomeHost.BeginAnimation(UIElement.OpacityProperty, fadeOut);
            TranslateHost.BeginAnimation(UIElement.OpacityProperty, fadeAnim);
            trans.BeginAnimation(TranslateTransform.YProperty, slideAnim);

            if (_translateView != null)
            {
                _translateView.UpdateDiscordRpcStatus(null, _isIdle);
            }
        }

        private void BtnTabHome_Click(object sender, RoutedEventArgs e)
        {
            NavigateToHome();
        }

        private void BtnTabTranslate_Click(object sender, RoutedEventArgs e)
        {
            NavigateToTranslate();
        }

        private void BtnMinimize_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
        }

        private void BtnMaximize_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void BtnToggleTheme_Click(object sender, RoutedEventArgs e)
        {
            ThemeManager.ToggleTheme();
        }

        private void OnThemeChanged(AppTheme theme)
        {
            UpdateThemeToggleUI(theme);
        }

        private void UpdateThemeToggleUI(AppTheme theme)
        {
            if (IconThemeToggle != null)
            {
                if (theme == AppTheme.Light)
                {
                    IconThemeToggle.Data = Geometry.Parse("M12 3c-4.97 0-9 4.03-9 9s4.03 9 9 9 9-4.03 9-9c0-.46-.04-.92-.1-1.36-.98 1.37-2.58 2.26-4.4 2.26-3.03 0-5.5-2.47-5.5-5.5 0-1.82.89-3.42 2.26-4.4-.44-.06-.9-.1-1.36-.1z");
                    BtnToggleTheme.ToolTip = "Chuyển sang Giao diện Tối (Dark Mode)";
                }
                else
                {
                    IconThemeToggle.Data = Geometry.Parse("M12 7c-2.76 0-5 2.24-5 5s2.24 5 5 5 5-2.24 5-5-2.24-5-5-5zM2 13h2c.55 0 1-.45 1-1s-.45-1-1-1H2c-.55 0-1 .45-1 1s.45 1 1 1zm18 0h2c.55 0 1-.45 1-1s-.45-1-1-1h-2c-.55 0-1 .45-1 1s.45 1 1 1zM11 2v2c0 .55.45 1 1 1s1-.45 1-1V2c0-.55-.45-1-1-1s-1 .45-1 1zm0 18v2c0 .55.45 1 1 1s1-.45 1-1v-2c0-.55-.45-1-1-1s-1 .45-1 1zM5.99 4.58c-.39-.39-1.03-.39-1.41 0s-.39 1.03 0 1.41l1.06 1.06c.39.39 1.03.39 1.41 0s.39-1.03 0-1.41L5.99 4.58zm12.37 12.37c-.39-.39-1.03-.39-1.41 0s-.39 1.03 0 1.41l1.06 1.06c.39.39 1.03.39 1.41 0s.39-1.03 0-1.41l-1.06-1.06zm1.06-10.96c.39-.39.39-1.03 0-1.41s-1.03-.39-1.41 0l-1.06 1.06c-.39.39-.39 1.03 0 1.41s1.03.39 1.41 0l1.06-1.06zM7.05 18.36c.39-.39.39-1.03 0-1.41s-1.03-.39-1.41 0l-1.06 1.06c-.39.39-.39 1.03 0 1.41s1.03.39 1.41 0l1.06-1.06z");
                    BtnToggleTheme.ToolTip = "Chuyển sang Giao diện Sáng (Light Mode)";
                }
            }
        }
    }
}
