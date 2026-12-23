using System;
using System.IO;
using System.Windows;

namespace EtherEditorNative.Backend
{
    public enum AppTheme
    {
        Dark,
        Light
    }

    public static class ThemeManager
    {
        private static AppTheme _currentTheme = AppTheme.Dark;
        public static AppTheme CurrentTheme
        {
            get { return _currentTheme; }
            private set { _currentTheme = value; }
        }

        public static event Action<AppTheme> ThemeChanged;

        private static readonly string ThemeConfigPath;

        static ThemeManager()
        {
            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string dataDir = Path.Combine(baseDir, "data");
                if (!Directory.Exists(dataDir))
                {
                    Directory.CreateDirectory(dataDir);
                }
                ThemeConfigPath = Path.Combine(dataDir, "theme.txt");

                if (File.Exists(ThemeConfigPath))
                {
                    string saved = File.ReadAllText(ThemeConfigPath).Trim().ToLowerInvariant();
                    if (saved == "light")
                    {
                        CurrentTheme = AppTheme.Light;
                    }
                }
            }
            catch
            {
                CurrentTheme = AppTheme.Dark;
            }
        }

        public static void InitializeTheme()
        {
            ApplyTheme(CurrentTheme);
        }

        private static ResourceDictionary _lightThemeDict;
        private static ResourceDictionary _darkThemeDict;

        public static void SetTheme(AppTheme theme)
        {
            var targetDict = GetThemeDictionary(theme);
            if (CurrentTheme == theme && Application.Current != null && Application.Current.Resources.MergedDictionaries.Contains(targetDict))
            {
                return;
            }

            CurrentTheme = theme;
            ApplyTheme(theme);

            try
            {
                File.WriteAllText(ThemeConfigPath, theme == AppTheme.Light ? "light" : "dark");
            }
            catch { }

            var handler = ThemeChanged;
            if (handler != null)
            {
                handler(theme);
            }
        }

        public static void ToggleTheme()
        {
            SetTheme(CurrentTheme == AppTheme.Dark ? AppTheme.Light : AppTheme.Dark);
        }

        private static ResourceDictionary GetThemeDictionary(AppTheme theme)
        {
            if (theme == AppTheme.Light)
            {
                return _lightThemeDict ?? (_lightThemeDict = new ResourceDictionary { Source = new Uri("Themes/LightTheme.xaml", UriKind.Relative) });
            }
            return _darkThemeDict ?? (_darkThemeDict = new ResourceDictionary { Source = new Uri("Themes/DarkTheme.xaml", UriKind.Relative) });
        }

        private static void ApplyTheme(AppTheme theme)
        {
            try
            {
                var newDict = GetThemeDictionary(theme);

                var merged = Application.Current.Resources.MergedDictionaries;
                ResourceDictionary existingThemeDict = null;

                foreach (var dict in merged)
                {
                    if (dict.Source != null && dict.Source.OriginalString.IndexOf("Theme.xaml", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        existingThemeDict = dict;
                        break;
                    }
                }

                if (existingThemeDict != null)
                {
                    int idx = merged.IndexOf(existingThemeDict);
                    merged[idx] = newDict;
                }
                else
                {
                    merged.Insert(0, newDict);
                }
            }
            catch (Exception ex)
            {
                Logger.Error("THEME", "ThemeManager.ApplyTheme error", ex);
            }
        }
    }
}
