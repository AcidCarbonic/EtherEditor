using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using EtherEditorNative.Backend;

namespace EtherEditorNative
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            try
            {
                System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
            }
            catch { }

            ThemeManager.InitializeTheme();
            WordSnapSelectionHelper.InitializeGlobalHandlers();
            GlobalInputFocusFadeHelper.InitializeGlobalHandlers();
            EnableMultiCoreJit();
            SetBrowserEmulationMode();
            EnsureRightHandedMenuDropAlignment();

            Logger.Info("APP", "=== Ether Editor Native Started ===");

            // 1. UI Thread unhandled exceptions
            DispatcherUnhandledException += App_DispatcherUnhandledException;

            // 2. Background thread / Task unhandled exceptions
            AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;

            // 3. Unobserved Task exceptions
            TaskScheduler.UnobservedTaskException += TaskScheduler_UnobservedTaskException;
        }

        private static void SetBrowserEmulationMode()
        {
            try
            {
                string procName = Process.GetCurrentProcess().ProcessName + ".exe";
                using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Internet Explorer\Main\FeatureControl\FEATURE_BROWSER_EMULATION"))
                {
                    if (key != null)
                    {
                        key.SetValue(procName, 11001, Microsoft.Win32.RegistryValueKind.DWord);
                        key.SetValue("EtherEditorNative.exe", 11001, Microsoft.Win32.RegistryValueKind.DWord);
                    }
                }
            }
            catch { }
        }

        private static void EnableMultiCoreJit()
        {
            try
            {
                string profileDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Cache", "Profiles");
                if (!Directory.Exists(profileDir))
                {
                    Directory.CreateDirectory(profileDir);
                }
                System.Runtime.ProfileOptimization.SetProfileRoot(profileDir);
                System.Runtime.ProfileOptimization.StartProfile("AppStartup.profile");
            }
            catch { }
        }

        private static Microsoft.Win32.UserPreferenceChangedEventHandler _userPreferenceChangedHandler;

        static App()
        {
            EnsureRightHandedMenuDropAlignment();
        }

        public static void EnsureRightHandedMenuDropAlignment()
        {
            try
            {
                var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
                var menuDropAlignmentField = typeof(SystemParameters).GetField("_menuDropAlignment", flags);
                var isMenuDropRightAlignedField = typeof(SystemParameters).GetField("_isMenuDropRightAligned", flags);

                Action setFalse = () =>
                {
                    try
                    {
                        // 1. Phải gọi getter SystemParameters trước để ép WPF nạp lazy-cache từ Win32 API
                        bool a = SystemParameters.MenuDropAlignment;
                        bool b = SystemParameters.IsMenuDropRightAligned;

                        // 2. Ghi đè bắt buộc về false để menu và tooltip luôn hiển thị sang bên phải con trỏ
                        if (menuDropAlignmentField != null)
                        {
                            menuDropAlignmentField.SetValue(null, false);
                        }
                        if (isMenuDropRightAlignedField != null)
                        {
                            isMenuDropRightAlignedField.SetValue(null, false);
                        }
                    }
                    catch { }
                };

                setFalse();

                if (_userPreferenceChangedHandler == null)
                {
                    _userPreferenceChangedHandler = (s, e) => setFalse();
                    Microsoft.Win32.SystemEvents.UserPreferenceChanged += _userPreferenceChangedHandler;
                }
            }
            catch { }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            Logger.Info("APP", "=== Ether Editor Native Exited normally ===");
            base.OnExit(e);
        }

        private void App_DispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            Logger.Error("UI_DISPATCHER", "Unhandled exception in UI thread: " + e.Exception.Message, e.Exception);
            e.Handled = true; // Prevent app crash
            if (EtherEditorNative.Views.TranslateView.Instance != null)
            {
                EtherEditorNative.Views.TranslateView.Instance.ShowNotification(
                    e.Exception.Message,
                    "Cảnh Báo Lỗi",
                    EtherEditorNative.Views.TranslateView.NotificationType.Error
                );
            }
        }

        private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            var ex = e.ExceptionObject as Exception;
            if (ex != null)
            {
                Logger.Error("APPDOMAIN_UNHANDLED", "Unhandled exception in AppDomain: " + ex.Message, ex);
            }
            else
            {
                Logger.Error("APPDOMAIN_UNHANDLED", "Unhandled non-exception object: " + (e.ExceptionObject != null ? e.ExceptionObject.ToString() : "null"));
            }
        }

        private void TaskScheduler_UnobservedTaskException(object sender, UnobservedTaskExceptionEventArgs e)
        {
            Logger.Error("TASK_UNOBSERVED", "Unobserved task exception: " + e.Exception.Message, e.Exception);
            e.SetObserved(); // Prevent app crash
        }
    }

    /// <summary>
    /// Cơ chế bôi đen văn bản thông minh toàn ứng dụng:
    /// - Khi kéo chuột: tự động bao trọn từng cụm từ (snap to words: tao / đi / ngủ) thay vì từng ký tự đơn lẻ.
    /// - Khi chạm vào cú pháp đặc biệt: [[...]] (Wikilink) hoặc {{...}} (Bản mẫu), tự động bao trọn vẹn cả cụm cú pháp.
    /// - Nhấp đúp vào [[...]] hoặc {{...}}: tự động chọn trọn vẹn cả cụm cú pháp.
    /// </summary>
    public static class WordSnapSelectionHelper
    {
        private class TextBoxDragState
        {
            public bool IsMouseDown;
            public bool IsDragging;
            public Point StartPoint;
            public int AnchorIndex;
        }

        private static readonly ConditionalWeakTable<TextBox, TextBoxDragState> _states = new ConditionalWeakTable<TextBox, TextBoxDragState>();
        private static bool _initialized = false;

        public static void InitializeGlobalHandlers()
        {
            if (_initialized) return;
            _initialized = true;

            EventManager.RegisterClassHandler(
                typeof(TextBox),
                UIElement.PreviewMouseLeftButtonDownEvent,
                new MouseButtonEventHandler(OnTextBoxPreviewMouseDown));

            EventManager.RegisterClassHandler(
                typeof(TextBox),
                UIElement.PreviewMouseMoveEvent,
                new MouseEventHandler(OnTextBoxPreviewMouseMove));

            EventManager.RegisterClassHandler(
                typeof(TextBox),
                UIElement.PreviewMouseLeftButtonUpEvent,
                new MouseButtonEventHandler(OnTextBoxPreviewMouseUp));

            EventManager.RegisterClassHandler(
                typeof(TextBox),
                UIElement.LostMouseCaptureEvent,
                new MouseEventHandler(OnTextBoxLostMouseCapture));
        }

        private static void OnTextBoxPreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            var tb = sender as TextBox;
            if (tb == null) return;

            if (e.ClickCount >= 2)
            {
                int clickIdx = tb.GetCharacterIndexFromPoint(e.GetPosition(tb), true);
                string text = tb.Text ?? "";
                int start, end;
                if (TryGetSyntaxTokenRange(text, clickIdx, out start, out end) && (clickIdx < start + 2 || clickIdx >= end - 2))
                {
                    tb.Select(start, end - start);
                    e.Handled = true;
                    return;
                }
            }

            var state = _states.GetOrCreateValue(tb);
            state.IsMouseDown = true;
            state.IsDragging = false;
            state.StartPoint = e.GetPosition(tb);
            state.AnchorIndex = tb.GetCharacterIndexFromPoint(state.StartPoint, true);
        }

        private static void OnTextBoxPreviewMouseMove(object sender, MouseEventArgs e)
        {
            var tb = sender as TextBox;
            if (tb == null) return;

            TextBoxDragState state;
            if (!_states.TryGetValue(tb, out state) || !state.IsMouseDown || e.LeftButton != MouseButtonState.Pressed)
                return;

            Point curPt = e.GetPosition(tb);
            if (!state.IsDragging)
            {
                if (Math.Abs(curPt.X - state.StartPoint.X) > SystemParameters.MinimumHorizontalDragDistance ||
                    Math.Abs(curPt.Y - state.StartPoint.Y) > SystemParameters.MinimumVerticalDragDistance)
                {
                    state.IsDragging = true;
                    if (!tb.IsKeyboardFocused) tb.Focus();
                    tb.CaptureMouse();
                }
            }

            if (state.IsDragging)
            {
                string txt = tb.Text ?? "";
                if (txt.Length > 0)
                {
                    int curIdx = tb.GetCharacterIndexFromPoint(curPt, true);
                    if (curIdx < 0) curIdx = 0;
                    if (curIdx >= txt.Length) curIdx = txt.Length - 1;

                    int aStart, aEnd;
                    GetTokenSpan(txt, state.AnchorIndex, out aStart, out aEnd);

                    int cStart, cEnd;
                    GetTokenSpan(txt, curIdx, out cStart, out cEnd);

                    int selStart = Math.Min(aStart, cStart);
                    int selEnd = Math.Max(aEnd, cEnd);
                    int selLen = Math.Max(0, selEnd - selStart);

                    if (tb.SelectionStart != selStart || tb.SelectionLength != selLen)
                    {
                        tb.Select(selStart, selLen);
                    }
                }
                e.Handled = true;
            }
        }

        private static void OnTextBoxPreviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            var tb = sender as TextBox;
            if (tb == null) return;

            TextBoxDragState state;
            if (_states.TryGetValue(tb, out state))
            {
                if (state.IsDragging)
                {
                    tb.ReleaseMouseCapture();
                    state.IsDragging = false;
                    state.IsMouseDown = false;
                    e.Handled = true;
                }
                else
                {
                    state.IsMouseDown = false;
                }
            }
        }

        private static void OnTextBoxLostMouseCapture(object sender, MouseEventArgs e)
        {
            var tb = sender as TextBox;
            if (tb == null) return;

            TextBoxDragState state;
            if (_states.TryGetValue(tb, out state))
            {
                state.IsDragging = false;
                state.IsMouseDown = false;
            }
        }

        public static bool TryGetSyntaxTokenRange(string text, int index, out int start, out int end)
        {
            start = 0;
            end = 0;
            if (string.IsNullOrEmpty(text) || index < 0 || index >= text.Length) return false;

            var wlMatches = Regex.Matches(text, @"\[\[[\s\S]*?\]\]");
            foreach (Match m in wlMatches)
            {
                if (index >= m.Index && index < m.Index + m.Length)
                {
                    start = m.Index;
                    end = m.Index + m.Length;
                    return true;
                }
            }

            var tmMatches = Regex.Matches(text, @"\{\{[\s\S]*?\}\}");
            foreach (Match m in tmMatches)
            {
                if (index >= m.Index && index < m.Index + m.Length)
                {
                    start = m.Index;
                    end = m.Index + m.Length;
                    return true;
                }
            }

            return false;
        }

        public static void GetTokenSpan(string text, int index, out int tokenStart, out int tokenEnd)
        {
            tokenStart = index;
            tokenEnd = index;
            if (string.IsNullOrEmpty(text)) return;
            if (index < 0) index = 0;
            if (index >= text.Length) index = text.Length - 1;

            if (char.IsWhiteSpace(text[index]))
            {
                int s = index;
                while (s > 0 && char.IsWhiteSpace(text[s - 1])) s--;
                int e = index;
                while (e < text.Length && char.IsWhiteSpace(text[e])) e++;
                tokenStart = s;
                tokenEnd = e;
                return;
            }

            if (!char.IsLetterOrDigit(text[index]))
            {
                int s = index;
                while (s > 0 && !char.IsLetterOrDigit(text[s - 1]) && !char.IsWhiteSpace(text[s - 1]) && text[s - 1] != '[' && text[s - 1] != '{') s--;
                int e = index;
                while (e < text.Length && !char.IsLetterOrDigit(text[e]) && !char.IsWhiteSpace(text[e]) && text[e] != ']' && text[e] != '}') e++;
                tokenStart = s;
                tokenEnd = e;
                return;
            }

            {
                int s = index;
                while (s > 0 && char.IsLetterOrDigit(text[s - 1])) s--;
                int e = index;
                while (e < text.Length && char.IsLetterOrDigit(text[e])) e++;
                tokenStart = s;
                tokenEnd = e;
            }
        }
    }

    public static class GlobalInputFocusFadeHelper
    {
        private static bool _initialized = false;

        public static readonly DependencyProperty HasCustomFocusFadeProperty =
            DependencyProperty.RegisterAttached("HasCustomFocusFade", typeof(bool), typeof(GlobalInputFocusFadeHelper), new PropertyMetadata(false));

        private static readonly DependencyProperty IsFocusFadedProperty =
            DependencyProperty.RegisterAttached("IsFocusFaded", typeof(bool), typeof(GlobalInputFocusFadeHelper), new PropertyMetadata(false));

        private static readonly DependencyProperty SavedOrigColorProperty =
            DependencyProperty.RegisterAttached("SavedOrigColor", typeof(Color?), typeof(GlobalInputFocusFadeHelper), new PropertyMetadata(null));

        private static readonly DependencyProperty SavedLocalBrushProperty =
            DependencyProperty.RegisterAttached("SavedLocalBrush", typeof(Brush), typeof(GlobalInputFocusFadeHelper), new PropertyMetadata(null));

        private static readonly DependencyProperty HookedComboEventsProperty =
            DependencyProperty.RegisterAttached("HookedComboEvents", typeof(bool), typeof(GlobalInputFocusFadeHelper), new PropertyMetadata(false));

        private static readonly DependencyProperty FocusAdornerProperty =
            DependencyProperty.RegisterAttached("FocusAdorner", typeof(RoundedFocusAdorner), typeof(GlobalInputFocusFadeHelper), new PropertyMetadata(null));

        public static void SetHasCustomFocusFade(DependencyObject obj, bool value) { if (obj != null) obj.SetValue(HasCustomFocusFadeProperty, value); }
        public static bool GetHasCustomFocusFade(DependencyObject obj) { return obj != null && (bool)obj.GetValue(HasCustomFocusFadeProperty); }

        public static void InitializeGlobalHandlers()
        {
            if (_initialized) return;
            _initialized = true;

            EventManager.RegisterClassHandler(typeof(TextBox), UIElement.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(OnInputGotFocus), true);
            EventManager.RegisterClassHandler(typeof(TextBox), UIElement.LostKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(OnInputLostFocus), true);

            EventManager.RegisterClassHandler(typeof(PasswordBox), UIElement.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(OnInputGotFocus), true);
            EventManager.RegisterClassHandler(typeof(PasswordBox), UIElement.LostKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(OnInputLostFocus), true);

            EventManager.RegisterClassHandler(typeof(ComboBox), UIElement.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(OnComboBoxStateChanged), true);
            EventManager.RegisterClassHandler(typeof(ComboBox), UIElement.LostKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(OnComboBoxStateChanged), true);
            EventManager.RegisterClassHandler(typeof(ComboBox), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnComboBoxLoaded), true);

            EventManager.RegisterClassHandler(typeof(Window), UIElement.PreviewMouseDownEvent, new MouseButtonEventHandler(OnWindowPreviewMouseDown), true);
        }

        private static void OnWindowPreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            var focused = Keyboard.FocusedElement as DependencyObject;
            if (focused == null) return;

            var focusedTb = FindAncestorOrSelf<TextBox>(focused);
            var focusedPw = focusedTb == null ? FindAncestorOrSelf<PasswordBox>(focused) : null;
            var focusedCombo = (focusedTb == null && focusedPw == null) ? FindAncestorOrSelf<ComboBox>(focused) : null;
            DependencyObject focusedInput = (DependencyObject)focusedTb ?? focusedPw;
            if (focusedInput == null && focusedCombo == null) return;

            var clicked = e.OriginalSource as DependencyObject;
            if (clicked == null) return;

            // Giữ focus nếu bấm vào popup/menu ngữ cảnh hoặc dropdown
            if (FindAncestorOrSelf<ContextMenu>(clicked) != null ||
                FindAncestorOrSelf<MenuItem>(clicked) != null ||
                FindAncestorOrSelf<ComboBoxItem>(clicked) != null)
            {
                return;
            }

            // Nếu bấm vào chính ô đang focus (hoặc khung đệm của ô trợ lý) thì giữ nguyên
            if (focusedInput != null)
            {
                if (IsSameOrDescendant(clicked, focusedInput)) return;
                var clickedBorder = clicked as Border;
                if (clickedBorder != null && GetHasCustomFocusFade(clickedBorder) && IsSameOrDescendant(focusedInput, clickedBorder)) return;
                if (FindAncestorOrSelf<TextBox>(clicked) != null || FindAncestorOrSelf<PasswordBox>(clicked) != null || FindAncestorOrSelf<ComboBox>(clicked) != null) return;
            }
            else if (focusedCombo != null)
            {
                if (IsSameOrDescendant(clicked, focusedCombo)) return;
                if (FindAncestorOrSelf<TextBox>(clicked) != null || FindAncestorOrSelf<PasswordBox>(clicked) != null || FindAncestorOrSelf<ComboBox>(clicked) != null) return;
            }

            Keyboard.ClearFocus();
        }

        private static DependencyObject GetSafeParent(DependencyObject obj)
        {
            if (obj == null) return null;
            if (obj is Visual || obj is System.Windows.Media.Media3D.Visual3D)
            {
                var vp = VisualTreeHelper.GetParent(obj);
                if (vp != null) return vp;
            }
            return LogicalTreeHelper.GetParent(obj);
        }

        private static T FindAncestorOrSelf<T>(DependencyObject obj) where T : DependencyObject
        {
            var cur = obj;
            while (cur != null)
            {
                var match = cur as T;
                if (match != null) return match;
                cur = GetSafeParent(cur);
            }
            return null;
        }

        private static bool IsSameOrDescendant(DependencyObject candidate, DependencyObject ancestor)
        {
            var cur = candidate;
            while (cur != null)
            {
                if (ReferenceEquals(cur, ancestor)) return true;
                cur = GetSafeParent(cur);
            }
            return false;
        }

        private static void OnComboBoxLoaded(object sender, RoutedEventArgs e)
        {
            var combo = sender as ComboBox;
            if (combo == null || (bool)combo.GetValue(HookedComboEventsProperty)) return;
            combo.SetValue(HookedComboEventsProperty, true);
            combo.DropDownOpened += OnComboBoxDropDownChanged;
            combo.DropDownClosed += OnComboBoxDropDownChanged;
        }

        private static void OnInputGotFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            var tb = sender as TextBox;
            if (tb != null && tb.IsReadOnly) return;
            var input = sender as Control;
            if (input == null || GetHasCustomFocusFade(input)) return;
            DependencyObject target;
            DependencyProperty prop;
            if (TryResolveInputBorderTarget(input, out target, out prop))
            {
                FadeFocusState(target, prop, true);
            }
        }

        private static void OnInputLostFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            var tb = sender as TextBox;
            if (tb != null && tb.IsReadOnly) return;
            var input = sender as Control;
            if (input == null || GetHasCustomFocusFade(input)) return;
            DependencyObject target;
            DependencyProperty prop;
            if (TryResolveInputBorderTarget(input, out target, out prop))
            {
                FadeFocusState(target, prop, false);
            }
        }

        private static void OnComboBoxStateChanged(object sender, KeyboardFocusChangedEventArgs e)
        {
            UpdateComboFocus(sender as ComboBox);
        }

        private static void OnComboBoxDropDownChanged(object sender, EventArgs e)
        {
            var combo = sender as ComboBox;
            if (combo == null) return;
            UpdateComboFocus(combo);
            if (!combo.IsDropDownOpen)
            {
                if (combo.IsKeyboardFocusWithin) Keyboard.ClearFocus();
                combo.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (!combo.IsDropDownOpen && combo.IsKeyboardFocusWithin)
                    {
                        Keyboard.ClearFocus();
                    }
                    UpdateComboFocus(combo);
                }), DispatcherPriority.Background);
            }
        }

        private static void UpdateComboFocus(ComboBox combo)
        {
            if (combo == null || GetHasCustomFocusFade(combo)) return;
            bool isFocused = combo.IsDropDownOpen;
            DependencyObject target;
            DependencyProperty prop;
            if (TryResolveComboBorderTarget(combo, out target, out prop))
            {
                FadeFocusState(target, prop, isFocused);
            }
        }

        private static bool TryResolveInputBorderTarget(Control input, out DependencyObject target, out DependencyProperty prop)
        {
            DependencyObject cur = System.Windows.Media.VisualTreeHelper.GetParent(input);
            for (int depth = 0; depth < 3 && cur != null; depth++)
            {
                if (cur is ComboBox) break;
                var border = cur as Border;
                if (border != null)
                {
                    if (GetHasCustomFocusFade(border))
                    {
                        target = null; prop = null;
                        return false;
                    }
                    if (border.BorderThickness != new Thickness(0))
                    {
                        target = border;
                        prop = Border.BorderBrushProperty;
                        return true;
                    }
                }
                cur = System.Windows.Media.VisualTreeHelper.GetParent(cur);
            }

            if (input.BorderThickness != new Thickness(0))
            {
                target = input;
                prop = Control.BorderBrushProperty;
                return true;
            }

            target = null;
            prop = null;
            return false;
        }

        private static bool TryResolveComboBorderTarget(ComboBox combo, out DependencyObject target, out DependencyProperty prop)
        {
            Border found = FindBorderDescendant(combo, "templateRoot") ?? FindBorderDescendant(combo, null);
            if (found != null)
            {
                target = found;
                prop = Border.BorderBrushProperty;
                return true;
            }
            target = combo;
            prop = Control.BorderBrushProperty;
            return true;
        }

        private static Border FindBorderDescendant(DependencyObject root, string preferredName)
        {
            if (root == null) return null;
            int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
                var b = child as Border;
                if (b != null)
                {
                    if (preferredName != null)
                    {
                        if (b.Name == preferredName) return b;
                    }
                    else if (b.BorderThickness != new Thickness(0))
                    {
                        return b;
                    }
                }
                var nested = FindBorderDescendant(child, preferredName);
                if (nested != null) return nested;
            }
            return null;
        }

        private sealed class RoundedFocusAdorner : System.Windows.Documents.Adorner
        {
            private readonly Pen _pen;
            private readonly double _radius;

            public RoundedFocusAdorner(UIElement adornedElement, Color color, double thickness, double cornerRadius)
                : base(adornedElement)
            {
                IsHitTestVisible = false;
                SnapsToDevicePixels = false;
                UseLayoutRounding = false;
                var brush = new SolidColorBrush(color);
                brush.Freeze();
                _pen = new Pen(brush, thickness);
                _pen.Freeze();
                _radius = Math.Max(0, cornerRadius - thickness * 0.5);
            }

            protected override void OnRender(DrawingContext drawingContext)
            {
                var size = AdornedElement.RenderSize;
                if (size.Width <= 2 || size.Height <= 2) return;
                double half = _pen.Thickness * 0.5;
                var rect = new Rect(half, half, Math.Max(0, size.Width - _pen.Thickness), Math.Max(0, size.Height - _pen.Thickness));
                drawingContext.DrawRoundedRectangle(null, _pen, rect, _radius, _radius);
            }
        }

        private static void FadeFocusState(DependencyObject target, DependencyProperty prop, bool focus)
        {
            if (target == null) return;
            bool wasFaded = (bool)target.GetValue(IsFocusFadedProperty);
            if (focus == wasFaded) return;

            bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;
            Color focusColor = (Color)ColorConverter.ConvertFromString(isLight ? "#0284c7" : "#38bdf8");

            var uiTarget = target as UIElement;
            var layer = uiTarget != null ? System.Windows.Documents.AdornerLayer.GetAdornerLayer(uiTarget) : null;
            if (uiTarget != null && layer != null)
            {
                target.SetValue(IsFocusFadedProperty, focus);
                var existing = uiTarget.GetValue(FocusAdornerProperty) as RoundedFocusAdorner;
                if (focus)
                {
                    if (existing == null)
                    {
                        double cornerRadius = 5.0;
                        var b = uiTarget as Border;
                        if (b != null) cornerRadius = b.CornerRadius.TopLeft;
                        existing = new RoundedFocusAdorner(uiTarget, focusColor, 1.5, cornerRadius);
                        existing.Opacity = 0.0;
                        uiTarget.SetValue(FocusAdornerProperty, existing);
                        layer.Add(existing);
                    }
                    var animIn = new System.Windows.Media.Animation.DoubleAnimation
                    {
                        To = 1.0,
                        Duration = TimeSpan.FromMilliseconds(200),
                        EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
                    };
                    existing.BeginAnimation(UIElement.OpacityProperty, animIn);
                }
                else if (existing != null)
                {
                    var animOut = new System.Windows.Media.Animation.DoubleAnimation
                    {
                        To = 0.0,
                        Duration = TimeSpan.FromMilliseconds(280),
                        EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
                    };
                    animOut.Completed += (s, e) =>
                    {
                        if (!(bool)uiTarget.GetValue(IsFocusFadedProperty))
                        {
                            var curLayer = System.Windows.Documents.AdornerLayer.GetAdornerLayer(uiTarget);
                            if (curLayer != null) curLayer.Remove(existing);
                            uiTarget.ClearValue(FocusAdornerProperty);
                        }
                    };
                    existing.BeginAnimation(UIElement.OpacityProperty, animOut);
                }
                return;
            }

            var themeInputBrush = Application.Current != null ? Application.Current.TryFindResource("InputBorderBrush") as SolidColorBrush : null;
            Color fallbackOrig = themeInputBrush != null
                ? themeInputBrush.Color
                : (Color)ColorConverter.ConvertFromString(isLight ? "#cbd5e1" : "#2d2d32");

            var curBrush = target.GetValue(prop) as SolidColorBrush;
            Color curColor = curBrush != null ? curBrush.Color : fallbackOrig;

            if (focus)
            {
                if (!wasFaded)
                {
                    var src = DependencyPropertyHelper.GetValueSource(target, prop).BaseValueSource;
                    if (src == BaseValueSource.Local && curBrush != null)
                    {
                        target.SetValue(SavedLocalBrushProperty, curBrush);
                        target.SetValue(SavedOrigColorProperty, curBrush.Color);
                    }
                    else
                    {
                        target.SetValue(SavedLocalBrushProperty, null);
                        target.SetValue(SavedOrigColorProperty, fallbackOrig);
                    }
                }
                target.SetValue(IsFocusFadedProperty, true);
                RunBorderFade(target, prop, curColor, focusColor, 200, null);
            }
            else
            {
                target.SetValue(IsFocusFadedProperty, false);
                var savedOrig = (Color?)target.GetValue(SavedOrigColorProperty) ?? fallbackOrig;
                var savedLocal = target.GetValue(SavedLocalBrushProperty) as Brush;
                RunBorderFade(target, prop, curColor, savedOrig, 280, () =>
                {
                    if (!(bool)target.GetValue(IsFocusFadedProperty))
                    {
                        if (savedLocal != null)
                            target.SetValue(prop, savedLocal);
                        else
                            target.ClearValue(prop);
                    }
                });
            }
        }

        private static void RunBorderFade(DependencyObject target, DependencyProperty prop, Color fromColor, Color toColor, int durationMs, Action onCompleted)
        {
            var animBrush = new SolidColorBrush(fromColor);
            target.SetValue(prop, animBrush);
            var anim = new System.Windows.Media.Animation.ColorAnimation
            {
                From = fromColor,
                To = toColor,
                Duration = TimeSpan.FromMilliseconds(durationMs),
                EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
            };
            if (onCompleted != null)
            {
                anim.Completed += (s, e) => onCompleted();
            }
            animBrush.BeginAnimation(SolidColorBrush.ColorProperty, anim);
        }
    }
}
