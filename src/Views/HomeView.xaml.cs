using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using EtherEditorNative.Backend;

namespace EtherEditorNative.Views
{
    public partial class HomeView : UserControl
    {
        public event EventHandler RequestNavigateTranslate;
        public event EventHandler<string> RequestNavigateTranslateWithGame;
        public event EventHandler<string> RequestOpenProjectFile;

        public class RecentFileItem
        {
            public string Id { get; set; }
            public string Type { get; set; }
            public string FileName { get; set; }
            public string Path { get; set; }
            public string Project { get; set; }
            public string ModifiedTime { get; set; }
        }

        private readonly HistoryService _historyService;
        private readonly ProjectService _projectService;
        private readonly DatabaseService _databaseService;
        private readonly DownloadService _downloadService;
        private System.Threading.CancellationTokenSource _downloadCts;
        private string _selectedDownloadGameId = "zzz";
        private bool _isDownloading = false;
        private string _targetRenameFilePath = "";
        private string _deleteMode = "";
        private string _targetDeleteFilePath = "";
        private string _targetDeleteGameId = "";
        private readonly FandomCalendarService _calendarService;
        private DateTime _calStartMonday = DateTime.Today.AddDays(-(((int)DateTime.Today.DayOfWeek + 6) % 7));
        private List<CalendarEventItem> _allCalendarEvents = new List<CalendarEventItem>();
        private DateTime? _selectedCalDate = DateTime.Today;
        private readonly double[] _giPoints = new double[] { 33, 23, 46, 20, 33 };
        private readonly double[] _hsrPoints = new double[] { 0, 0, 0, 0, 0 };
        private readonly double[] _zzzPoints = new double[] { 4, 0, 0, 0, 0 };
        private string[] _chartDates = new string[] { "06/10", "07/10", "08/10", "09/10", "10/10" };
        private int _giMaxVal = 50;
        private int _hsrMaxVal = 10;
        private int _zzzMaxVal = 10;

        public HomeView()
        {
            InitializeComponent();
            string projectRoot = GetProjectRootDir();
            _historyService = new HistoryService(projectRoot);
            _projectService = new ProjectService(projectRoot);
            _databaseService = new DatabaseService(projectRoot);
            _downloadService = new DownloadService(projectRoot, _databaseService);
            _calendarService = new FandomCalendarService(projectRoot);

            _chartDates = new string[] { "06/10", "07/10", "08/10", "09/10", "10/10" };

            LoadImages();
            LoadRealRecentFiles();
            LoadRealStorageAndDashboardStats();
            LoadFandomWikiStatsAsync();
            LoadCalendarDataAsync();

            ThemeManager.ThemeChanged += OnThemeChanged;
            _isThemeSubscribed = true;

            Loaded += (s, e) =>
            {
                if (!_isThemeSubscribed)
                {
                    ThemeManager.ThemeChanged += OnThemeChanged;
                    _isThemeSubscribed = true;
                }
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    RenderAllCharts();
                    LoadFandomWikiStatsAsync();
                }), DispatcherPriority.Loaded);
            };

            Unloaded += (s, e) =>
            {
                if (_isThemeSubscribed)
                {
                    ThemeManager.ThemeChanged -= OnThemeChanged;
                    _isThemeSubscribed = false;
                }
            };
        }

        private bool _isThemeSubscribed = false;

        private void OnThemeChanged(AppTheme newTheme)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                RenderCalendarGrid();
                RenderAllCharts();
                UpdateActiveTabLineBrushes();
                LoadRealStorageAndDashboardStats();
            }));
        }

        private Brush ResolveBrush(string key, Brush fallback)
        {
            object res = TryFindResource(key);
            if (res is Brush) return (Brush)res;
            return fallback;
        }

        private Brush GetInactiveTabLineBrush()
        {
            return (ThemeManager.CurrentTheme == AppTheme.Light)
                ? CreateFrozenBrush("#e2e8f0")
                : CreateFrozenBrush("#1e293b");
        }

        private void UpdateActiveTabLineBrushes()
        {
            Brush inactive = GetInactiveTabLineBrush();
            if (PanelTabGenshin.Visibility == Visibility.Visible)
            {
                if (LineTabGenshin != null) LineTabGenshin.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#38bdf8"));
                if (LineTabHsr != null) LineTabHsr.Fill = inactive;
                if (LineTabZzz != null) LineTabZzz.Fill = inactive;
            }
            else if (PanelTabHsr.Visibility == Visibility.Visible)
            {
                if (LineTabHsr != null) LineTabHsr.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#a855f7"));
                if (LineTabGenshin != null) LineTabGenshin.Fill = inactive;
                if (LineTabZzz != null) LineTabZzz.Fill = inactive;
            }
            else if (PanelTabZzz.Visibility == Visibility.Visible)
            {
                if (LineTabZzz != null) LineTabZzz.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#f97316"));
                if (LineTabGenshin != null) LineTabGenshin.Fill = inactive;
                if (LineTabHsr != null) LineTabHsr.Fill = inactive;
            }
        }

        private static string FormatBytes(long bytes)
        {
            if (bytes >= 1024L * 1024L * 1024L)
            {
                return (bytes / (1024.0 * 1024.0 * 1024.0)).ToString("0.0") + " GB";
            }
            if (bytes >= 1024L * 1024L)
            {
                return (bytes / (1024.0 * 1024.0)).ToString("0.0") + " MB";
            }
            if (bytes >= 1024L)
            {
                return (bytes / 1024.0).ToString("0.0") + " KB";
            }
            return bytes.ToString() + " B";
        }

        private void LoadRealStorageAndDashboardStats()
        {
            try
            {
                string projectRoot = GetProjectRootDir();
                string gamedataDir = Path.Combine(projectRoot, "gamedata");

                // 1. Calculate Real Database Size (bot_data.db + wal + shm)
                long dbBytes = 0;
                string[] dbCandidates = new string[]
                {
                    Path.Combine(projectRoot, "db", "bot_data.db"),
                    Path.Combine(projectRoot, "bot_data.db"),
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "db", "bot_data.db"),
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "bot_data.db")
                };
                foreach (var cand in dbCandidates)
                {
                    if (File.Exists(cand))
                    {
                        var fi = new FileInfo(cand);
                        dbBytes += fi.Length;

                        string wal = cand + "-wal";
                        if (File.Exists(wal)) dbBytes += new FileInfo(wal).Length;
                        string shm = cand + "-shm";
                        if (File.Exists(shm)) dbBytes += new FileInfo(shm).Length;
                        break;
                    }
                }

                // 2. Calculate Real TextMap / Gamedata JSON Size
                long textMapBytes = 0;
                long hsrJsonBytes = 0;
                long giJsonBytes = 0;
                long zzzJsonBytes = 0;

                if (Directory.Exists(gamedataDir))
                {
                    string[] jsonFiles = Directory.GetFiles(gamedataDir, "*.json");
                    foreach (var jf in jsonFiles)
                    {
                        string fname = Path.GetFileName(jf).ToLower();
                        if (fname == "versions.json") continue;

                        long sz = new FileInfo(jf).Length;
                        textMapBytes += sz;

                        if (fname.StartsWith("hsr")) hsrJsonBytes += sz;
                        else if (fname.StartsWith("genshin")) giJsonBytes += sz;
                        else if (fname.StartsWith("zzz")) zzzJsonBytes += sz;
                    }
                }

                // 3. Calculate Cache & Saves Size
                long cacheBytes = 0;
                string savesDir = Path.Combine(projectRoot, "saves");
                if (Directory.Exists(savesDir))
                {
                    foreach (var f in Directory.GetFiles(savesDir)) cacheBytes += new FileInfo(f).Length;
                }
                string userDir = Path.Combine(projectRoot, "user_data");
                if (Directory.Exists(userDir))
                {
                    foreach (var f in Directory.GetFiles(userDir, "*.*", SearchOption.AllDirectories)) cacheBytes += new FileInfo(f).Length;
                }
                string logFile = Path.Combine(projectRoot, "server.log");
                if (File.Exists(logFile)) cacheBytes += new FileInfo(logFile).Length;

                // 4. Update Game Project Cards & Ready Status
                var installedGamesList = _databaseService.GetInstalledGames();
                var installedGameSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (installedGamesList != null)
                {
                    foreach (var ig in installedGamesList) installedGameSet.Add(ig.GameId);
                }

                bool isHsrReady = installedGameSet.Contains("hsr") || hsrJsonBytes > 0;
                bool isGiReady = installedGameSet.Contains("genshin") || giJsonBytes > 0;
                bool isZzzReady = installedGameSet.Contains("zzz") || zzzJsonBytes > 0;

                _isHsrReady = isHsrReady;
                _isGiReady = isGiReady;
                _isZzzReady = isZzzReady;
                UpdateGamePosterImages();

                int readyCount = (isHsrReady ? 1 : 0) + (isGiReady ? 1 : 0) + (isZzzReady ? 1 : 0);
                if (TxtDbReadyRatio != null) TxtDbReadyRatio.Text = string.Format("{0}/3", readyCount);

                string hsrVer = _downloadService.GetGameVersion("hsr");
                string giVer = _downloadService.GetGameVersion("genshin");
                string zzzVer = _downloadService.GetGameVersion("zzz");

                // Đọc bản cập nhật đã từng phát hiện lưu trong máy hoặc lấy từ Lịch / Git
                string detectedHsr = _downloadService.GetDetectedUpdate("hsr");
                string detectedGi = _downloadService.GetDetectedUpdate("genshin");
                string detectedZzz = _downloadService.GetDetectedUpdate("zzz");

                string calHsrVer = GetLatestGameVersion("hsr");
                string calGiVer = GetLatestGameVersion("genshin");
                string calZzzVer = GetLatestGameVersion("zzz");

                string latestHsrVer = (!string.IsNullOrEmpty(detectedHsr) && !IsNewUpdateAvailable(detectedHsr, calHsrVer)) ? detectedHsr : calHsrVer;
                string latestGiVer = (!string.IsNullOrEmpty(detectedGi) && !IsNewUpdateAvailable(detectedGi, calGiVer)) ? detectedGi : calGiVer;
                string latestZzzVer = (!string.IsNullOrEmpty(detectedZzz) && !IsNewUpdateAvailable(detectedZzz, calZzzVer)) ? detectedZzz : calZzzVer;

                bool hasHsrUpdate = isHsrReady && IsNewUpdateAvailable(hsrVer, latestHsrVer);
                bool hasGiUpdate = isGiReady && IsNewUpdateAvailable(giVer, latestGiVer);
                bool hasZzzUpdate = isZzzReady && IsNewUpdateAvailable(zzzVer, latestZzzVer);

                // Update HSR Card
                if (TxtHsrStatus != null)
                {
                    if (hasHsrUpdate)
                    {
                        TxtHsrStatus.Text = string.Format("{0} • Có bản mới {1}", FormatBytes(hsrJsonBytes > 0 ? hsrJsonBytes : dbBytes), latestHsrVer);
                        TxtHsrStatus.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#f59e0b"));
                    }
                    else
                    {
                        TxtHsrStatus.Text = isHsrReady ? string.Format("{0} • Sẵn sàng", FormatBytes(hsrJsonBytes > 0 ? hsrJsonBytes : dbBytes)) : "Chưa tải CSDL";
                        TxtHsrStatus.Foreground = isHsrReady ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#38bdf8")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#eab308"));
                    }
                }
                ApplyGameBadgeStyle(BadgeHsrVersion, TxtHsrVersion, latestHsrVer, isHsrReady, hasHsrUpdate);
                UpdateGameCardActionButton(BtnActionHsr, PathActionHsr, isHsrReady, hasHsrUpdate, "Honkai: Star Rail", latestHsrVer);

                // Update Genshin Card
                if (TxtGenshinStatus != null)
                {
                    if (hasGiUpdate)
                    {
                        TxtGenshinStatus.Text = string.Format("{0} • Có bản mới {1}", FormatBytes(giJsonBytes), latestGiVer);
                        TxtGenshinStatus.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#f59e0b"));
                    }
                    else
                    {
                        TxtGenshinStatus.Text = isGiReady ? string.Format("{0} • Sẵn sàng", FormatBytes(giJsonBytes)) : "Chưa tải CSDL";
                        TxtGenshinStatus.Foreground = isGiReady ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#38bdf8")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#eab308"));
                    }
                }
                ApplyGameBadgeStyle(BadgeGenshinVersion, TxtGenshinVersion, latestGiVer, isGiReady, hasGiUpdate);
                UpdateGameCardActionButton(BtnActionGenshin, PathActionGenshin, isGiReady, hasGiUpdate, "Genshin Impact", latestGiVer);

                // Update ZZZ Card
                if (TxtZzzStatus != null)
                {
                    if (hasZzzUpdate)
                    {
                        TxtZzzStatus.Text = string.Format("{0} • Có bản mới {1}", FormatBytes(zzzJsonBytes), latestZzzVer);
                        TxtZzzStatus.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#f59e0b"));
                    }
                    else
                    {
                        TxtZzzStatus.Text = isZzzReady ? string.Format("{0} • Sẵn sàng", FormatBytes(zzzJsonBytes)) : "Chưa tải CSDL";
                        TxtZzzStatus.Foreground = isZzzReady ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#38bdf8")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#eab308"));
                    }
                }
                ApplyGameBadgeStyle(BadgeZzzVersion, TxtZzzVersion, latestZzzVer, isZzzReady, hasZzzUpdate);
                UpdateGameCardActionButton(BtnActionZzz, PathActionZzz, isZzzReady, hasZzzUpdate, "Zenless Zone Zero", latestZzzVer);

                // 5. Total Storage & Legend Text
                long totalBytes = dbBytes + textMapBytes + cacheBytes;
                if (totalBytes <= 0) totalBytes = 1;
                if (TxtDbTotalSize != null) TxtDbTotalSize.Text = FormatBytes(totalBytes);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("LoadRealStorageAndDashboardStats Error: " + ex.Message);
            }
        }

        private void UpdateGameCardActionButton(
            Button btn,
            System.Windows.Shapes.Path pathIcon,
            bool isReady,
            bool hasNewUpdate,
            string gameName,
            string newVer)
        {
            if (btn == null || pathIcon == null) return;

            bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;
            if (!isReady)
            {
                // 1. Chưa tải CSDL -> Nút Tải về (Download)
                pathIcon.Data = Geometry.Parse("M11 2h2v10h3l-4 5-4-5h3V2zm-7 14h2v4h12v-4h2v6H4v-6z");
                pathIcon.Fill = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0284c7")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#38bdf8"));
                btn.ToolTip = string.Format("Tải CSDL {0}", gameName);
            }
            else if (hasNewUpdate)
            {
                // 2. Đã tải nhưng có bản cập nhật mới -> Nút Update
                pathIcon.Data = Geometry.Parse("M12 2l-6 6h4v8h4V8h4l-6-6zm-8 16v2h16v-2H4z");
                pathIcon.Fill = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0284c7")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#38bdf8"));
                btn.ToolTip = string.Format("Có bản cập nhật mới {0}! Bấm để cập nhật CSDL {1}", newVer, gameName);
            }
            else
            {
                // 3. Đã tải và không có bản mới (đang là bản mới nhất) -> Nút Tải lại (Reload / Re-sync)
                pathIcon.Data = Geometry.Parse("M12 4V1L8 5l4 4V6a6 6 0 1 1-6 6H4a8 8 0 1 0 8-8z");
                pathIcon.Fill = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#475569")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#94a3b8"));
                btn.ToolTip = string.Format("Tải lại / Đồng bộ lại CSDL {0}", gameName);
            }
        }

        private void ApplyGameBadgeStyle(Border badge, TextBlock txt, string versionText, bool isReady, bool hasUpdate)
        {
            if (badge == null || txt == null) return;
            bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;

            txt.Text = versionText;

            if (!isReady || hasUpdate)
            {
                // Viền vàng nếu chưa tải hoặc chưa update (cảnh báo)
                txt.Foreground = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#d97706")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#fbbf24"));
                badge.Background = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#fef3c7")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#c03a2e1a"));
                badge.BorderBrush = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#fde68a")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#fbbf24"));
            }
            else
            {
                // Viền xanh lá nếu đã tải & đang ở bản mới nhất (tải lại / đã update xong)
                txt.Foreground = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#15803d")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4ade80"));
                badge.Background = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#dcfce7")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#c01e3a29"));
                badge.BorderBrush = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#86efac")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4ade80"));
            }
        }

        private string GetLatestGameVersion(string gameId)
        {
            if (_calendarService != null)
            {
                string lifecycleVer = _calendarService.GetActiveVersion(gameId);
                if (!string.IsNullOrEmpty(lifecycleVer))
                {
                    return lifecycleVer;
                }
            }
            if (_allCalendarEvents != null)
            {
                Version bestVer = null;
                string bestVerStr = null;
                foreach (var ev in _allCalendarEvents)
                {
                    if (ev.GameId == gameId && ev.EventType == "update" && !string.IsNullOrEmpty(ev.Title))
                    {
                        var match = System.Text.RegularExpressions.Regex.Match(ev.Title, @"\b(\d+\.\d+)\b");
                        if (match.Success)
                        {
                            Version parsed;
                            if (Version.TryParse(match.Groups[1].Value, out parsed))
                            {
                                if (bestVer == null || parsed > bestVer)
                                {
                                    bestVer = parsed;
                                    bestVerStr = "v" + match.Groups[1].Value;
                                }
                            }
                        }
                    }
                }
                if (!string.IsNullOrEmpty(bestVerStr)) return bestVerStr;
            }
            if (gameId == "hsr") return "v4.6";
            if (gameId == "genshin") return "v7.1";
            if (gameId == "zzz") return "v3.3";
            return "v1.0";
        }

        private bool IsNewUpdateAvailable(string localVer, string latestVer)
        {
            if (string.IsNullOrEmpty(localVer) || localVer == "v---") return false;
            if (string.IsNullOrEmpty(latestVer) || latestVer == "v---") return false;

            string cleanLocal = localVer.TrimStart('v', 'V').Trim();
            string cleanLatest = latestVer.TrimStart('v', 'V').Trim();

            Version vLocal, vLatest;
            if (Version.TryParse(cleanLocal, out vLocal) && Version.TryParse(cleanLatest, out vLatest))
            {
                return vLatest > vLocal;
            }
            return !string.Equals(cleanLocal, cleanLatest, StringComparison.OrdinalIgnoreCase);
        }

        #region Game Version & Events Calendar Logic
        private async void LoadCalendarDataAsync(bool forceRefresh = false)
        {
            try
            {
                if (_calendarService != null)
                {
                    _allCalendarEvents = await _calendarService.GetCalendarEventsAsync("all", forceRefresh);
                    RenderCalendarGrid();
                    LoadRealStorageAndDashboardStats();
                    // Kích hoạt cơ chế Phương án 2 (Kiểm tra Git thông minh vào ngày cập nhật, ngừng gọi nếu đã phát hiện)
                    CheckGitUpdatesSmartlyAsync();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("LoadCalendarDataAsync Error: " + ex.Message);
            }
        }

        private async void CheckGitUpdatesSmartlyAsync()
        {
            try
            {
                string[] games = new string[] { "hsr", "genshin", "zzz" };
                bool stateChanged = false;

                foreach (var g in games)
                {
                    string localVer = _downloadService.GetGameVersion(g);
                    string detected = _downloadService.GetDetectedUpdate(g);

                    // QUY TẮC NGỪNG GỌI:
                    // Nếu lần trước đã phát hiện bản mới rồi -> BỎ QUA, HOÀN TOÀN KHÔNG GỌI GIT NỮA!
                    if (!string.IsNullOrEmpty(detected) && IsNewUpdateAvailable(localVer, detected))
                    {
                        continue;
                    }

                    // PHƯƠNG ÁN 2: CHỈ GỌI GIT VÀO NGÀY CẬP NHẬT HOẶC SAU ĐÓ
                    DateTime updateDate = GetGameUpdateReleaseDate(g);
                    if (DateTime.Today.Date >= updateDate.Date)
                    {
                        string gitVer = await _downloadService.CheckGitLatestVersionAsync(g);
                        if (string.IsNullOrEmpty(gitVer))
                        {
                            gitVer = GetLatestGameVersion(g);
                        }

                        if (IsNewUpdateAvailable(localVer, gitVer))
                        {
                            // LƯU LẠI LẦN ĐẦU PHÁT HIỆN:
                            // Từ các lần khởi động sau, ứng dụng sẽ không gọi Git nữa!
                            _downloadService.SetDetectedUpdate(g, gitVer);
                            stateChanged = true;
                        }
                    }
                }

                if (stateChanged)
                {
                    Dispatcher.Invoke((Action)(() => LoadRealStorageAndDashboardStats()));
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("CheckGitUpdatesSmartlyAsync Error: " + ex.Message);
            }
        }

        private DateTime GetGameUpdateReleaseDate(string gameId)
        {
            if (_calendarService != null)
            {
                DateTime? lifecycleDate = _calendarService.GetActiveVersionStartDate(gameId);
                if (lifecycleDate.HasValue)
                {
                    return lifecycleDate.Value;
                }
            }
            if (_allCalendarEvents != null)
            {
                DateTime latestDate = DateTime.MinValue;
                foreach (var ev in _allCalendarEvents)
                {
                    if (ev.GameId == gameId && ev.EventType == "update" && ev.EventDate.Date > latestDate)
                    {
                        latestDate = ev.EventDate.Date;
                    }
                }
                if (latestDate != DateTime.MinValue) return latestDate;
            }
            if (gameId == "hsr") return new DateTime(2026, 9, 28);
            if (gameId == "genshin") return new DateTime(2026, 9, 23);
            if (gameId == "zzz") return new DateTime(2026, 10, 21);
            return DateTime.Today;
        }


        private void BtnCalToday_Click(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            _calStartMonday = DateTime.Today.AddDays(-(((int)DateTime.Today.DayOfWeek + 6) % 7));
            _selectedCalDate = DateTime.Today;
            RenderCalendarGrid();
        }

        private void RenderCalendarGrid()
        {
            if (GridCalDays == null) return;
            GridCalDays.Children.Clear();

            DateTime midDate = _calStartMonday.AddDays(10);
            DateTime endDate = _calStartMonday.AddDays(20);

            if (TxtCalCurrentMonth != null)
            {
                if (_calStartMonday.Month == endDate.Month)
                {
                    TxtCalCurrentMonth.Text = string.Format("Tháng {0}/{1}", _calStartMonday.Month, _calStartMonday.Year);
                }
                else
                {
                    TxtCalCurrentMonth.Text = string.Format("T{0} - T{1}/{2}", _calStartMonday.Month, endDate.Month, endDate.Year);
                }
            }

            // 3 Rows of weeks (21 days total)
            GridCalDays.Rows = 3;
            GridCalDays.Columns = 7;

            for (int i = 0; i < 21; i++)
            {
                DateTime cellDate = _calStartMonday.AddDays(i);
                // Xác định tháng hiện tại chuẩn theo ngày thực tế hôm nay (DateTime.Today.Month)
                // Tháng hiện tại (Tháng 10) sẽ SÁNG, tháng tiếp theo (Tháng 11 - chưa tới) sẽ ĐEN / MỜ
                bool isCurrentMonth = (cellDate.Month == DateTime.Today.Month);
                GridCalDays.Children.Add(CreateCalendarDayCell(cellDate, isCurrentMonth));
            }

            UpdateSelectedDayStatus();

            bool isCalFailed = (_calendarService != null && _calendarService.LastFetchFailed);
            GridCalDays.Opacity = isCalFailed ? 0.38 : 1.0;
            if (isCalFailed && TxtCalStatus != null)
            {
                TxtCalStatus.Text = "Không thể tải dữ liệu lịch từ máy chủ";
            }
        }

        private static readonly Brush BrushSelectedBg = CreateFrozenBrush("#1d4ed8");
        private static readonly Brush BrushSelectedBorder = CreateFrozenBrush("#60a5fa");
        private static readonly Brush BrushTodayBg = CreateFrozenBrush("#1e293b");
        private static readonly Brush BrushTodayBorder = CreateFrozenBrush("#38bdf8");
        private static readonly Brush BrushCurrentMonthBg = CreateFrozenBrush("#141721");
        private static readonly Brush BrushOtherMonthBg = CreateFrozenBrush("#10131c");
        private static readonly Brush BrushCurrentMonthBorder = CreateFrozenBrush("#1e2433");
        private static readonly Brush BrushOtherMonthBorder = CreateFrozenBrush("#181c28");
        private static readonly Brush BrushHoverBg = CreateFrozenBrush("#252b3d");
        private static readonly Brush BrushTextToday = CreateFrozenBrush("#38bdf8");
        private static readonly Brush BrushTextCurrentMonth = CreateFrozenBrush("#f8fafc");
        private static readonly Brush BrushTextOtherMonth = CreateFrozenBrush("#94a3b8");

        private static SolidColorBrush CreateFrozenBrush(string hex)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }

        private Border CreateCalendarDayCell(DateTime date, bool isCurrentMonth)
        {
            bool isToday = (date.Date == DateTime.Today.Date);
            bool isSelected = (_selectedCalDate.HasValue && date.Date == _selectedCalDate.Value.Date);

            var dayEvents = _allCalendarEvents != null
                ? _allCalendarEvents.FindAll(ev => ev.MatchesDate(date))
                : new List<CalendarEventItem>();

            Brush bgCurrent = ResolveBrush("CalendarCellCurrentBgBrush", BrushCurrentMonthBg);
            Brush borderCurrent = ResolveBrush("CalendarCellCurrentBorderBrush", BrushCurrentMonthBorder);
            Brush fgCurrent = ResolveBrush("CalendarCellCurrentFgBrush", BrushTextCurrentMonth);

            Brush bgOther = ResolveBrush("CalendarCellOtherBgBrush", BrushOtherMonthBg);
            Brush borderOther = ResolveBrush("CalendarCellOtherBorderBrush", BrushOtherMonthBorder);
            Brush fgOther = ResolveBrush("CalendarCellOtherFgBrush", BrushTextOtherMonth);

            Brush bgToday = ResolveBrush("CalendarCellTodayBgBrush", BrushTodayBg);
            Brush borderToday = ResolveBrush("CalendarCellTodayBorderBrush", BrushTodayBorder);
            Brush fgToday = ResolveBrush("CalendarCellTodayFgBrush", BrushTextToday);

            Brush bgSelected = ResolveBrush("CalendarCellSelectedBgBrush", BrushSelectedBg);
            Brush borderSelected = ResolveBrush("CalendarCellSelectedBorderBrush", BrushSelectedBorder);

            Brush bgHover = ResolveBrush("CalendarCellHoverBgBrush", BrushHoverBg);

            Border cell = new Border
            {
                Margin = new Thickness(2),
                CornerRadius = new CornerRadius(5),
                Cursor = Cursors.Hand,
                ClipToBounds = true
            };

            if (isSelected)
            {
                cell.Background = bgSelected;
                cell.BorderBrush = borderSelected;
                cell.BorderThickness = new Thickness(1.5);
            }
            else if (isToday)
            {
                cell.Background = bgToday;
                cell.BorderBrush = borderToday;
                cell.BorderThickness = new Thickness(1.5);
            }
            else
            {
                cell.Background = isCurrentMonth ? bgCurrent : bgOther;
                cell.BorderThickness = new Thickness(1);
                cell.BorderBrush = isCurrentMonth ? borderCurrent : borderOther;
            }

            Grid grid = new Grid();

            // Day number text - Giữ vị trí cố định tuyệt đối ở tâm ô, không bao giờ bị lệch khi có chấm
            string dayText = (date.Day == 1) ? ("1/" + date.Month) : date.Day.ToString();
            TextBlock txtDay = new TextBlock
            {
                Text = dayText,
                FontSize = (date.Day == 1) ? 10.5 : 11.5,
                FontWeight = (isToday || isSelected || date.Day == 1) ? FontWeights.Bold : FontWeights.Normal,
                Foreground = isSelected
                    ? Brushes.White
                    : isToday
                        ? fgToday
                        : (isCurrentMonth ? fgCurrent : fgOther),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            grid.Children.Add(txtDay);

            // Event Badge: Đặt cố định sát đáy (VerticalAlignment.Bottom) dạng lớp phủ, không làm thay đổi vị trí số ngày
            if (dayEvents.Count > 0)
            {
                var priorityEvent = dayEvents.Find(ev => ev.EventType == "update")
                                 ?? dayEvents.Find(ev => ev.EventType == "livestream")
                                 ?? dayEvents[0];
                string firstColorHex = priorityEvent.BadgeColor ?? "#38bdf8";

                bool hasGameEvent = dayEvents.Exists(ev => ev.EventType == "update" || ev.EventType == "livestream");
                bool hasActivity = dayEvents.Exists(ev => ev.EventType == "activity");

                if (hasGameEvent && hasActivity)
                {
                    StackPanel dotsPanel = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Bottom,
                        Margin = new Thickness(0, 0, 0, 3)
                    };
                    dotsPanel.Children.Add(new Border
                    {
                        Width = 4,
                        Height = 4,
                        CornerRadius = new CornerRadius(2),
                        Background = CreateFrozenBrush(priorityEvent.BadgeColor ?? "#f43f5e"),
                        Margin = new Thickness(0, 0, 2, 0)
                    });
                    dotsPanel.Children.Add(new Border
                    {
                        Width = 4,
                        Height = 4,
                        CornerRadius = new CornerRadius(2),
                        Background = CreateFrozenBrush("#10b981")
                    });
                    grid.Children.Add(dotsPanel);
                }
                else
                {
                    Border dot = new Border
                    {
                        Width = 4.5,
                        Height = 4.5,
                        CornerRadius = new CornerRadius(2.25),
                        Background = CreateFrozenBrush(firstColorHex),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Bottom,
                        Margin = new Thickness(0, 0, 0, 3)
                    };
                    grid.Children.Add(dot);
                }

                // Tooltip with event descriptions (bỏ dấu chấm theo yêu cầu)
                List<string> tooltips = new List<string>();
                foreach (var ev in dayEvents)
                {
                    tooltips.Add(ev.Title);
                }

                string tipContent = (dayEvents.Count > 1)
                    ? string.Format("📅 {0} bài dịch & sự kiện:\n{1}", dayEvents.Count, string.Join("\n", tooltips))
                    : string.Join("\n", tooltips);

                cell.ToolTip = new ToolTip
                {
                    Content = tipContent,
                    Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint,
                    HorizontalOffset = 14,
                    VerticalOffset = 2
                };
            }

            cell.Child = grid;

            DateTime cellDate = date;
            cell.MouseEnter += (s, ev) =>
            {
                if (!isSelected) cell.Background = bgHover;
            };
            cell.MouseLeave += (s, ev) =>
            {
                if (!isSelected) cell.Background = isCurrentMonth ? bgCurrent : bgOther;
            };
            cell.MouseLeftButtonDown += (s, ev) =>
            {
                ev.Handled = true;
                _selectedCalDate = cellDate;
                RenderCalendarGrid();
            };

            return cell;
        }

        private void UpdateSelectedDayStatus()
        {
            if (TxtCalStatus == null) return;

            DateTime target = _selectedCalDate ?? DateTime.Today;
            var eventsOnDate = _allCalendarEvents != null
                ? _allCalendarEvents.FindAll(ev => ev.MatchesDate(target))
                : new List<CalendarEventItem>();

            if (eventsOnDate.Count > 0)
            {
                var titles = new List<string>();
                foreach (var ev in eventsOnDate)
                {
                    titles.Add(ev.Title);
                }
                TxtCalStatus.Text = string.Format("Ngày {0:dd/MM/yyyy}: {1}", target, string.Join("  •  ", titles));
                var primaryEv = eventsOnDate.Find(ev => ev.EventType == "update")
                             ?? eventsOnDate.Find(ev => ev.EventType == "livestream")
                             ?? eventsOnDate[0];
                string colorHex = !string.IsNullOrEmpty(primaryEv.BadgeColor)
                    ? primaryEv.BadgeColor
                    : (primaryEv.EventType == "livestream" ? "#f43f5e" : (primaryEv.EventType == "activity" ? "#10b981" : "#38bdf8"));
                TxtCalStatus.Foreground = CreateFrozenBrush(colorHex);
            }
            else
            {
                TxtCalStatus.Text = string.Format("Ngày {0:dd/MM/yyyy}: Không có sự kiện", target);
                TxtCalStatus.Foreground = CreateFrozenBrush("#94a3b8");
            }
        }
        #endregion

        private async void LoadFandomWikiStatsAsync(bool forceRefresh = false)
        {
            try
            {
                var allStats = await FandomConverterService.GetAllFandomStatsAsync(forceRefresh);

                int giVi = 0, giUsers = 0, giEdits = 0;
                int hsrVi = 0, hsrUsers = 0, hsrEdits = 0;
                int zzzVi = 0, zzzUsers = 0, zzzEdits = 0;

                if (allStats.ContainsKey("genshin") && allStats["genshin"].Vi != null)
                {
                    giVi = allStats["genshin"].Vi.Articles;
                    giUsers = allStats["genshin"].Vi.ActiveUsers > 0 ? allStats["genshin"].Vi.ActiveUsers : 45;
                    giEdits = allStats["genshin"].Vi.Edits > 0 ? allStats["genshin"].Vi.Edits : 8900;
                }
                if (allStats.ContainsKey("hsr") && allStats["hsr"].Vi != null)
                {
                    hsrVi = allStats["hsr"].Vi.Articles;
                    hsrUsers = allStats["hsr"].Vi.ActiveUsers > 0 ? allStats["hsr"].Vi.ActiveUsers : 32;
                    hsrEdits = allStats["hsr"].Vi.Edits > 0 ? allStats["hsr"].Vi.Edits : 5400;
                }
                if (allStats.ContainsKey("zzz") && allStats["zzz"].Vi != null)
                {
                    zzzVi = allStats["zzz"].Vi.Articles;
                    zzzUsers = allStats["zzz"].Vi.ActiveUsers > 0 ? allStats["zzz"].Vi.ActiveUsers : 24;
                    zzzEdits = allStats["zzz"].Vi.Edits > 0 ? allStats["zzz"].Vi.Edits : 3100;
                }

                Dispatcher.Invoke(new Action(() =>
                {
                    // 1. GENSHIN IMPACT STATS
                    if (giVi > 0)
                    {
                        TxtGiViArticles.Text = giVi.ToString("N0");
                        TxtGiExtra.Text = string.Format("{0} thành viên · {1} sửa", giUsers, giEdits >= 1000 ? (giEdits / 1000.0).ToString("0.0") + "K" : giEdits.ToString());

                        if (allStats.ContainsKey("genshin"))
                        {
                            var g = allStats["genshin"];
                            if (!string.IsNullOrEmpty(g.GrowthBadge))
                            {
                                TxtGiGrowth.Text = FormatGrowthBadge(g.GrowthBadge);
                            }
                            if (g.ChartPoints != null && g.ChartPoints.Count == 5)
                            {
                                for (int i = 0; i < 5; i++) _giPoints[i] = g.ChartPoints[i];
                            }
                            if (g.ChartMaxValue > 0) _giMaxVal = g.ChartMaxValue;
                        }
                    }

                    // 2. HONKAI: STAR RAIL STATS
                    if (hsrVi > 0)
                    {
                        TxtHsrViArticles.Text = hsrVi.ToString("N0");
                        TxtHsrExtra.Text = string.Format("{0} thành viên · {1} sửa", hsrUsers, hsrEdits >= 1000 ? (hsrEdits / 1000.0).ToString("0.0") + "K" : hsrEdits.ToString());

                        if (allStats.ContainsKey("hsr"))
                        {
                            var g = allStats["hsr"];
                            if (!string.IsNullOrEmpty(g.GrowthBadge))
                            {
                                TxtHsrGrowth.Text = FormatGrowthBadge(g.GrowthBadge);
                            }
                            if (g.ChartPoints != null && g.ChartPoints.Count == 5)
                            {
                                for (int i = 0; i < 5; i++) _hsrPoints[i] = g.ChartPoints[i];
                            }
                            if (g.ChartMaxValue > 0) _hsrMaxVal = g.ChartMaxValue;
                        }
                    }

                    // 3. ZENLESS ZONE ZERO STATS
                    if (zzzVi > 0)
                    {
                        TxtZzzViArticles.Text = zzzVi.ToString("N0");
                        TxtZzzExtra.Text = string.Format("{0} thành viên · {1} sửa", zzzUsers, zzzEdits >= 1000 ? (zzzEdits / 1000.0).ToString("0.0") + "K" : zzzEdits.ToString());

                        if (allStats.ContainsKey("zzz"))
                        {
                            var g = allStats["zzz"];
                            if (!string.IsNullOrEmpty(g.GrowthBadge))
                            {
                                TxtZzzGrowth.Text = FormatGrowthBadge(g.GrowthBadge);
                            }
                            if (g.ChartPoints != null && g.ChartPoints.Count == 5)
                            {
                                for (int i = 0; i < 5; i++) _zzzPoints[i] = g.ChartPoints[i];
                            }
                            if (g.ChartMaxValue > 0) _zzzMaxVal = g.ChartMaxValue;
                        }
                    }

                    // 4. DYNAMIC CALENDAR DATES FOR 5 CONSECUTIVE DAYS
                    if (allStats.ContainsKey("genshin") && allStats["genshin"].ChartDates != null && allStats["genshin"].ChartDates.Count == 5)
                    {
                        _chartDates = allStats["genshin"].ChartDates.ToArray();
                    }
                    else
                    {
                        DateTime baseDate = DateTime.Today.AddDays(-1);
                        _chartDates = new string[]
                        {
                            baseDate.AddDays(-4).ToString("dd/MM"),
                            baseDate.AddDays(-3).ToString("dd/MM"),
                            baseDate.AddDays(-2).ToString("dd/MM"),
                            baseDate.AddDays(-1).ToString("dd/MM"),
                            baseDate.ToString("dd/MM")
                        };
                    }

                    RenderAllCharts();
                    Dispatcher.BeginInvoke(new Action(RenderAllCharts), DispatcherPriority.Loaded);
                }));
            }
            catch { }
        }

        private void RenderAllCharts()
        {
            if (PanelTabGenshin.Visibility == Visibility.Visible)
                RenderGenshinChart();
            else if (PanelTabHsr.Visibility == Visibility.Visible)
                RenderHsrChart();
            else if (PanelTabZzz.Visibility == Visibility.Visible)
                RenderZzzChart();
        }

        private void RenderGenshinChart()
        {
            RenderLineChart(CanvasGiChart, CanvasGiYAxis, CanvasGiXAxis, _giPoints, _giMaxVal, (Color)ColorConverter.ConvertFromString("#38bdf8"), "Genshin Impact");
        }

        private void RenderHsrChart()
        {
            RenderLineChart(CanvasHsrChart, CanvasHsrYAxis, CanvasHsrXAxis, _hsrPoints, _hsrMaxVal, (Color)ColorConverter.ConvertFromString("#a855f7"), "Honkai: Star Rail");
        }

        private void RenderZzzChart()
        {
            RenderLineChart(CanvasZzzChart, CanvasZzzYAxis, CanvasZzzXAxis, _zzzPoints, _zzzMaxVal, (Color)ColorConverter.ConvertFromString("#f97316"), "Zenless Zone Zero");
        }

        private void CanvasGiChart_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (PanelTabGenshin.Visibility == Visibility.Visible)
                RenderGenshinChart();
        }

        private void CanvasHsrChart_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (PanelTabHsr.Visibility == Visibility.Visible)
                RenderHsrChart();
        }

        private void CanvasZzzChart_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (PanelTabZzz.Visibility == Visibility.Visible)
                RenderZzzChart();
        }

        private void RenderLineChart(
            Canvas chartCanvas,
            Canvas yAxisCanvas,
            Canvas xAxisCanvas,
            double[] points,
            int maxVal,
            Color themeColor,
            string gameName)
        {
            if (chartCanvas == null || yAxisCanvas == null || xAxisCanvas == null) return;
            double w = chartCanvas.ActualWidth;
            double h = chartCanvas.ActualHeight;
            if (w <= 20 || h <= 20) return;

            chartCanvas.Children.Clear();
            yAxisCanvas.Children.Clear();
            xAxisCanvas.Children.Clear();

            double padLeft = 8.0;
            double padRight = 8.0;
            double padTop = 8.0;
            double padBottom = 8.0;

            double usableW = w - padLeft - padRight;
            double usableH = h - padTop - padBottom;
            if (usableW <= 10 || usableH <= 10) return;

            // Tự động biến thiên trục Y: Tròn chục tiếp theo của số cao nhất trong các điểm
            if (points != null && points.Length > 0)
            {
                double maxP = 0;
                for (int i = 0; i < points.Length; i++)
                {
                    if (points[i] > maxP) maxP = points[i];
                }
                int ceilVal = (int)Math.Ceiling(maxP);
                if (ceilVal <= 0) ceilVal = 10;
                else
                {
                    int rem = ceilVal % 10;
                    ceilVal = (rem == 0) ? ceilVal + 10 : ceilVal + (10 - rem);
                }
                maxVal = Math.Max(maxVal, ceilVal);
            }
            if (maxVal <= 0) maxVal = 10;

            // 1. TỌA ĐỘ 5 MỐC X DỌC
            double[] xCoords = new double[5];
            for (int i = 0; i < 5; i++)
            {
                xCoords[i] = padLeft + i * (usableW / 4.0);
            }

            // 2. KẺ CÁC ĐƯỜNG KẺ NGANG & NHÃN TRỤC Y (0, 10, 20, 30, ...)
            int steps = maxVal / 10;
            if (steps < 1) steps = 1;

            bool isLight = (ThemeManager.CurrentTheme == AppTheme.Light);
            var gridLineBrush = isLight
                ? new SolidColorBrush(Color.FromArgb(120, 226, 232, 240))
                : new SolidColorBrush(Color.FromArgb(90, 30, 41, 59));
            var vertLineBrush = isLight
                ? new SolidColorBrush(Color.FromArgb(70, 226, 232, 240))
                : new SolidColorBrush(Color.FromArgb(50, 30, 41, 59));
            var textBrush = isLight
                ? new SolidColorBrush(Color.FromRgb(100, 116, 139))
                : new SolidColorBrush(Color.FromRgb(148, 163, 184));

            for (int s = 0; s <= steps; s++)
            {
                int val = s * 10;
                double y = padTop + (1.0 - (double)val / maxVal) * usableH;

                var hLine = new System.Windows.Shapes.Line
                {
                    X1 = padLeft,
                    Y1 = y,
                    X2 = w - padRight,
                    Y2 = y,
                    Stroke = gridLineBrush,
                    StrokeThickness = 1,
                    SnapsToDevicePixels = true
                };
                chartCanvas.Children.Add(hLine);

                var tbY = new TextBlock
                {
                    Text = val.ToString(),
                    FontSize = 9.0,
                    Foreground = textBrush,
                    TextAlignment = TextAlignment.Right,
                    Width = 22
                };
                Canvas.SetLeft(tbY, 0);
                Canvas.SetTop(tbY, y - 6.5);
                yAxisCanvas.Children.Add(tbY);
            }

            // 3. KẺ CÁC ĐƯỜNG KẺ DỌC & NHÃN TRỤC X (5 NGÀY)
            var themeBrush = new SolidColorBrush(themeColor);
            for (int i = 0; i < 5; i++)
            {
                double x = xCoords[i];

                var vLine = new System.Windows.Shapes.Line
                {
                    X1 = x,
                    Y1 = padTop,
                    X2 = x,
                    Y2 = padTop + usableH,
                    Stroke = vertLineBrush,
                    StrokeThickness = 1,
                    SnapsToDevicePixels = true
                };
                chartCanvas.Children.Add(vLine);

                string dateStr = (_chartDates != null && _chartDates.Length > i && !string.IsNullOrEmpty(_chartDates[i]))
                    ? _chartDates[i]
                    : "";

                var tbX = new TextBlock
                {
                    Text = dateStr,
                    FontSize = 9.5,
                    TextAlignment = TextAlignment.Center,
                    Width = 36
                };
                if (i == 4)
                {
                    tbX.Foreground = themeBrush;
                    tbX.FontWeight = FontWeights.Bold;
                }
                else
                {
                    tbX.Foreground = textBrush;
                }
                Canvas.SetLeft(tbX, x - 18);
                Canvas.SetTop(tbX, 2);
                xAxisCanvas.Children.Add(tbX);
            }

            // 4. TÍNH TỌA ĐỘ 5 ĐIỂM DỮ LIỆU
            Point[] pts = new Point[5];
            for (int i = 0; i < 5; i++)
            {
                double pVal = (points != null && points.Length > i) ? points[i] : 0;
                double y = padTop + (1.0 - Math.Min(pVal, maxVal) / maxVal) * usableH;
                pts[i] = new Point(xCoords[i], y);
            }

            // 5. VÙNG PHỦ MỜ BÊN DƯỚI ĐƯỜNG NỐI (SHADED AREA GRADIENT)
            var areaGeom = new StreamGeometry();
            using (var ctx = areaGeom.Open())
            {
                double bottomY = padTop + usableH;
                ctx.BeginFigure(new Point(pts[0].X, bottomY), true, true);
                ctx.LineTo(pts[0], false, false);
                for (int i = 1; i < 5; i++)
                {
                    ctx.LineTo(pts[i], false, false);
                }
                ctx.LineTo(new Point(pts[4].X, bottomY), false, false);
            }
            areaGeom.Freeze();

            var areaBrush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0, 1)
            };
            areaBrush.GradientStops.Add(new GradientStop(Color.FromArgb(45, themeColor.R, themeColor.G, themeColor.B), 0.0));
            areaBrush.GradientStops.Add(new GradientStop(Color.FromArgb(4, themeColor.R, themeColor.G, themeColor.B), 1.0));
            areaBrush.Freeze();

            var areaPath = new System.Windows.Shapes.Path
            {
                Data = areaGeom,
                Fill = areaBrush
            };
            chartCanvas.Children.Add(areaPath);

            // 6. ĐƯỜNG NỐI CÁC CHẤM THÀNH ĐƯỜNG (LINE)
            var lineGeom = new StreamGeometry();
            using (var ctx = lineGeom.Open())
            {
                ctx.BeginFigure(pts[0], false, false);
                for (int i = 1; i < 5; i++)
                {
                    ctx.LineTo(pts[i], true, false);
                }
            }
            lineGeom.Freeze();

            var linePath = new System.Windows.Shapes.Path
            {
                Data = lineGeom,
                Stroke = themeBrush,
                StrokeThickness = 2.4,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round
            };
            chartCanvas.Children.Add(linePath);

            // 7. VẼ 1 NGÀY 1 CHẤM TRÒN TẠI TỪNG MỐC NGÀY (5 CHẤM)
            for (int i = 0; i < 5; i++)
            {
                double pVal = (points != null && points.Length > i) ? points[i] : 0;
                string dateStr = (_chartDates != null && _chartDates.Length > i) ? _chartDates[i] : "";

                var dot = new System.Windows.Shapes.Ellipse
                {
                    Width = 8,
                    Height = 8,
                    Fill = isLight ? new SolidColorBrush(Color.FromRgb(15, 23, 42)) : themeBrush,
                    Stroke = isLight ? themeBrush : new SolidColorBrush(Color.FromRgb(248, 250, 252)),
                    StrokeThickness = 2.0,
                    Cursor = Cursors.Hand,
                    ToolTip = new ToolTip
                    {
                        Content = string.Format("{0} · {1}: +{2} bài viết", gameName, dateStr, pVal),
                        Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint,
                        HorizontalOffset = 14,
                        VerticalOffset = 2,
                        Background = isLight ? Brushes.White : new SolidColorBrush(Color.FromRgb(15, 23, 42)),
                        Foreground = isLight ? new SolidColorBrush(Color.FromRgb(15, 23, 42)) : new SolidColorBrush(Color.FromRgb(241, 245, 249)),
                        BorderBrush = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#cbd5e1")) : themeBrush,
                        BorderThickness = new Thickness(1),
                        Padding = new Thickness(6, 3, 6, 3)
                    }
                };
                Canvas.SetLeft(dot, pts[i].X - 4);
                Canvas.SetTop(dot, pts[i].Y - 4);
                chartCanvas.Children.Add(dot);
            }
        }

        private static string FormatGrowthBadge(string badge)
        {
            if (string.IsNullOrEmpty(badge)) return "▲ +0 bài";
            string formatted = badge.Trim();
            formatted = System.Text.RegularExpressions.Regex.Replace(formatted, @"0\s+bài(?:\s+viết)?\s+mới", "+0 bài", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            formatted = System.Text.RegularExpressions.Regex.Replace(formatted, @"(?<!\+)\b0\s+bài\b", "+0 bài", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            formatted = System.Text.RegularExpressions.Regex.Replace(formatted, @"\+0(?!\s*bài)", "+0 bài");
            if (!formatted.StartsWith("▲") && !formatted.StartsWith("▼"))
            {
                formatted = "▲ " + formatted.TrimStart();
            }
            return formatted;
        }

        private void AnimatePanelFadeIn(UIElement panel)
        {
            if (panel == null) return;
            try
            {
                var fadeAnim = new System.Windows.Media.Animation.DoubleAnimation
                {
                    From = 0.0,
                    To = 1.0,
                    Duration = TimeSpan.FromMilliseconds(220)
                };
                panel.BeginAnimation(UIElement.OpacityProperty, fadeAnim);
            }
            catch { }
        }

        private void BtnTabGenshin_Click(object sender, RoutedEventArgs e)
        {
            if (PanelTabGenshin.Visibility == Visibility.Visible) return;

            PanelTabGenshin.Visibility = Visibility.Visible;
            PanelTabHsr.Visibility = Visibility.Collapsed;
            PanelTabZzz.Visibility = Visibility.Collapsed;
            AnimatePanelFadeIn(PanelTabGenshin);

            BtnTabGenshin.Cursor = Cursors.Arrow;
            BtnTabHsr.Cursor = Cursors.Hand;
            BtnTabZzz.Cursor = Cursors.Hand;

            bool isLightTab = ThemeManager.CurrentTheme == AppTheme.Light;
            Brush inactiveBrush = isLightTab ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0f172a")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#64748b"));

            BtnTabGenshin.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#38bdf8"));
            BtnTabGenshin.FontWeight = FontWeights.Bold;

            BtnTabHsr.Foreground = inactiveBrush;
            BtnTabHsr.FontWeight = FontWeights.SemiBold;

            BtnTabZzz.Foreground = inactiveBrush;
            BtnTabZzz.FontWeight = FontWeights.SemiBold;

            if (LineTabGenshin != null) LineTabGenshin.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#38bdf8"));
            if (LineTabHsr != null) LineTabHsr.Fill = GetInactiveTabLineBrush();
            if (LineTabZzz != null) LineTabZzz.Fill = GetInactiveTabLineBrush();

            Dispatcher.BeginInvoke(new Action(RenderGenshinChart), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        private void BtnTabHsr_Click(object sender, RoutedEventArgs e)
        {
            if (PanelTabHsr.Visibility == Visibility.Visible) return;

            PanelTabGenshin.Visibility = Visibility.Collapsed;
            PanelTabHsr.Visibility = Visibility.Visible;
            PanelTabZzz.Visibility = Visibility.Collapsed;
            AnimatePanelFadeIn(PanelTabHsr);

            BtnTabHsr.Cursor = Cursors.Arrow;
            BtnTabGenshin.Cursor = Cursors.Hand;
            BtnTabZzz.Cursor = Cursors.Hand;

            bool isLightTab = ThemeManager.CurrentTheme == AppTheme.Light;
            Brush inactiveBrush = isLightTab ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0f172a")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#64748b"));

            BtnTabHsr.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#a855f7"));
            BtnTabHsr.FontWeight = FontWeights.Bold;

            BtnTabGenshin.Foreground = inactiveBrush;
            BtnTabGenshin.FontWeight = FontWeights.SemiBold;

            BtnTabZzz.Foreground = inactiveBrush;
            BtnTabZzz.FontWeight = FontWeights.SemiBold;

            if (LineTabHsr != null) LineTabHsr.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#a855f7"));
            if (LineTabGenshin != null) LineTabGenshin.Fill = GetInactiveTabLineBrush();
            if (LineTabZzz != null) LineTabZzz.Fill = GetInactiveTabLineBrush();

            Dispatcher.BeginInvoke(new Action(RenderHsrChart), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        private void BtnTabZzz_Click(object sender, RoutedEventArgs e)
        {
            if (PanelTabZzz.Visibility == Visibility.Visible) return;

            PanelTabGenshin.Visibility = Visibility.Collapsed;
            PanelTabHsr.Visibility = Visibility.Collapsed;
            PanelTabZzz.Visibility = Visibility.Visible;
            AnimatePanelFadeIn(PanelTabZzz);

            BtnTabZzz.Cursor = Cursors.Arrow;
            BtnTabGenshin.Cursor = Cursors.Hand;
            BtnTabHsr.Cursor = Cursors.Hand;

            bool isLightTab = ThemeManager.CurrentTheme == AppTheme.Light;
            Brush inactiveBrush = isLightTab ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0f172a")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#64748b"));

            BtnTabZzz.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#f97316"));
            BtnTabZzz.FontWeight = FontWeights.Bold;

            BtnTabGenshin.Foreground = inactiveBrush;
            BtnTabGenshin.FontWeight = FontWeights.SemiBold;

            BtnTabHsr.Foreground = inactiveBrush;
            BtnTabHsr.FontWeight = FontWeights.SemiBold;

            if (LineTabZzz != null) LineTabZzz.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#f97316"));
            if (LineTabGenshin != null) LineTabGenshin.Fill = GetInactiveTabLineBrush();
            if (LineTabHsr != null) LineTabHsr.Fill = GetInactiveTabLineBrush();

            Dispatcher.BeginInvoke(new Action(RenderZzzChart), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        private string FindAssetPath(params string[] candidateNames)
        {
            try
            {
                string[] searchDirs = new[]
                {
                    Path.Combine(GetProjectRootDir(), "src", "assets"),
                    Path.Combine(GetProjectRootDir(), "assets"),
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets"),
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "assets"),
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "assets"),
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "assets"),
                    Path.Combine(GetProjectRootDir(), "..", "assets"),
                    Path.Combine(GetProjectRootDir(), "..", "frontend", "assets")
                };

                foreach (string dir in searchDirs)
                {
                    if (!Directory.Exists(dir)) continue;
                    foreach (string name in candidateNames)
                    {
                        string p = Path.GetFullPath(Path.Combine(dir, name));
                        if (File.Exists(p)) return p;
                    }
                }
            }
            catch { }
            return null;
        }

        private void LoadImages()
        {
            try
            {
                // 1. Load Background Wallpaper
                string bgPath = FindAssetPath("home_bg.png");
                if (!string.IsNullOrEmpty(bgPath) && File.Exists(bgPath))
                {
                    BitmapImage bmpBg = new BitmapImage();
                    bmpBg.BeginInit();
                    bmpBg.UriSource = new Uri(bgPath, UriKind.Absolute);
                    bmpBg.CacheOption = BitmapCacheOption.OnLoad;
                    bmpBg.EndInit();
                    ImgBgWallpaper.Source = bmpBg;
                }

                // 2. Load 3 Game Poster Images (Grayscale if database not loaded)
                UpdateGamePosterImages();
            }
            catch { }
        }

        private bool _isHsrReady = false;
        private bool _isGiReady = false;
        private bool _isZzzReady = false;

        private void UpdateGamePosterImages()
        {
            try
            {
                string genshinImg = FindAssetPath("genshin.png");
                if (!string.IsNullOrEmpty(genshinImg) && File.Exists(genshinImg))
                {
                    LoadImageToBrush(ImgBrushGenshin, genshinImg, isGrayscale: !_isGiReady);
                }

                string hsrImg = FindAssetPath("hsr.png");
                if (!string.IsNullOrEmpty(hsrImg) && File.Exists(hsrImg))
                {
                    LoadImageToBrush(ImgBrushHsr, hsrImg, isGrayscale: !_isHsrReady);
                }

                string zzzImg = FindAssetPath("zzz.png");
                if (!string.IsNullOrEmpty(zzzImg) && File.Exists(zzzImg))
                {
                    LoadImageToBrush(ImgBrushZzz, zzzImg, isGrayscale: !_isZzzReady);
                }
            }
            catch { }
        }

        private void LoadImageToBrush(ImageBrush targetBrush, string path, bool isGrayscale = false)
        {
            if (targetBrush == null) return;
            try
            {
                BitmapImage bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(path, UriKind.Absolute);
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();

                if (isGrayscale)
                {
                    FormatConvertedBitmap grayBmp = new FormatConvertedBitmap();
                    grayBmp.BeginInit();
                    grayBmp.Source = bmp;
                    grayBmp.DestinationFormat = PixelFormats.Gray8;
                    grayBmp.EndInit();
                    targetBrush.ImageSource = grayBmp;
                    targetBrush.Opacity = 0.55;
                }
                else
                {
                    targetBrush.ImageSource = bmp;
                    targetBrush.Opacity = 1.0;
                }
            }
            catch { }
        }

        public void LoadRealRecentFiles()
        {
            var list = new List<RecentFileItem>();
            try
            {
                // 1. Scan physical files in <projectRoot>/saves folder
                string savesDir = Path.Combine(GetProjectRootDir(), "saves");
                if (!Directory.Exists(savesDir))
                {
                    Directory.CreateDirectory(savesDir);
                }

                string[] physicalFiles = Directory.GetFiles(savesDir);
                Array.Sort(physicalFiles, (a, b) => File.GetLastWriteTime(b).CompareTo(File.GetLastWriteTime(a)));
                foreach (string filePath in physicalFiles)
                {
                    if (filePath.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) continue;
                    FileInfo fi = new FileInfo(filePath);
                    string ext = fi.Extension.TrimStart('.').ToUpper();
                    if (string.IsNullOrEmpty(ext)) ext = "JSON";

                    list.Add(new RecentFileItem
                    {
                        Id = fi.Name,
                        Type = ext,
                        FileName = fi.Name,
                        Path = fi.FullName,
                        Project = "saves",
                        ModifiedTime = fi.LastWriteTime.ToString("dd/MM HH:mm")
                    });
                }

                // 2. Load history records from HistoryService
                var realRecords = _historyService.GetRecentFiles();
                if (realRecords != null && realRecords.Count > 0)
                {
                    foreach (var r in realRecords)
                    {
                        if (!string.IsNullOrEmpty(r.Path) && File.Exists(r.Path) && !list.Exists(x => x.Path.Equals(r.Path, StringComparison.OrdinalIgnoreCase)))
                        {
                            list.Add(new RecentFileItem
                            {
                                Id = r.Id,
                                Type = !string.IsNullOrEmpty(r.Type) ? r.Type.ToUpper() : "JSON",
                                FileName = !string.IsNullOrEmpty(r.File) ? r.File : r.FileName,
                                Path = r.Path,
                                Project = !string.IsNullOrEmpty(r.Project) && r.Project != "---" ? r.Project : "Honkai: Star Rail",
                                ModifiedTime = !string.IsNullOrEmpty(r.Date) ? r.Date : r.ModifiedTime
                            });
                        }
                    }
                }
            }
            catch { }

            if (list.Count == 0)
            {
                if (LvRecentFiles != null)
                {
                    LvRecentFiles.ItemsSource = null;
                    LvRecentFiles.Visibility = Visibility.Collapsed;
                }
                if (PanelEmptyRecent != null)
                {
                    PanelEmptyRecent.Visibility = Visibility.Visible;
                }
            }
            else
            {
                if (PanelEmptyRecent != null)
                {
                    PanelEmptyRecent.Visibility = Visibility.Collapsed;
                }
                if (LvRecentFiles != null)
                {
                    LvRecentFiles.Visibility = Visibility.Visible;
                    LvRecentFiles.ItemsSource = list;
                }
            }
        }

        private string GetProjectRootDir()
        {
            string dir = Path.GetDirectoryName(typeof(HomeView).Assembly.Location);
            if (string.IsNullOrEmpty(dir)) dir = AppDomain.CurrentDomain.BaseDirectory;

            while (!string.IsNullOrEmpty(dir))
            {
                if (File.Exists(Path.Combine(dir, "EtherEditorNative.sln")) || 
                    File.Exists(Path.Combine(dir, "db", "bot_data.db")) ||
                    Directory.Exists(Path.Combine(dir, "gamedata")))
                {
                    return dir;
                }
                DirectoryInfo parent = Directory.GetParent(dir);
                if (parent == null) break;
                dir = parent.FullName;
            }
            return AppDomain.CurrentDomain.BaseDirectory;
        }

        // --- 1. DIRECT GAME POSTER CARD CLICK HANDLER (FASTEST 1-CLICK PARITY) ---
        private void GameCard_Click(object sender, RoutedEventArgs e)
        {
            HandleGameCardSelect(sender);
        }

        private void GameCard_Click(object sender, MouseButtonEventArgs e)
        {
            HandleGameCardSelect(sender);
        }

        private ImageBrush GetCardImageBrush(Grid cardGrid)
        {
            if (cardGrid == null) return null;
            string tag = cardGrid.Tag != null ? cardGrid.Tag.ToString() : "";
            if (tag == "hsr") return ImgBrushHsr;
            if (tag == "genshin") return ImgBrushGenshin;
            if (tag == "zzz") return ImgBrushZzz;
            return null;
        }

        private void GameCard_MouseEnter(object sender, MouseEventArgs e)
        {
            var grid = sender as Grid;
            ImageBrush brush = GetCardImageBrush(grid);
            if (brush != null)
            {
                ScaleTransform scale = brush.RelativeTransform as ScaleTransform;
                if (scale != null)
                {
                    DoubleAnimation anim = new DoubleAnimation
                    {
                        To = 1.06,
                        Duration = TimeSpan.FromMilliseconds(220),
                        EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
                    };
                    scale.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
                    scale.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
                }
            }
        }

        private void GameCard_MouseLeave(object sender, MouseEventArgs e)
        {
            var grid = sender as Grid;
            ImageBrush brush = GetCardImageBrush(grid);
            if (brush != null)
            {
                ScaleTransform scale = brush.RelativeTransform as ScaleTransform;
                if (scale != null)
                {
                    DoubleAnimation anim = new DoubleAnimation
                    {
                        To = 1.0,
                        Duration = TimeSpan.FromMilliseconds(220),
                        EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
                    };
                    scale.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
                    scale.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
                }
            }
        }

        private void HandleGameCardSelect(object sender)
        {
            var element = sender as FrameworkElement;
            if (element == null || element.Tag == null) return;

            string gameId = element.Tag.ToString();
            string projectRoot = GetProjectRootDir();
            string gamedataDir = Path.Combine(projectRoot, "gamedata");

            bool isReady = _databaseService.HasGameData(gameId) ||
                (Directory.Exists(gamedataDir) && Directory.GetFiles(gamedataDir, gameId + "*.json").Length > 0);

            if (isReady)
            {
                if (RequestNavigateTranslateWithGame != null)
                {
                    RequestNavigateTranslateWithGame(this, gameId);
                }
                else if (RequestNavigateTranslate != null)
                {
                    RequestNavigateTranslate(this, EventArgs.Empty);
                }
            }
            else
            {
                OpenAddProjectModal(gameId);
            }
        }

        // --- 2. ASSET ROW ACTION BUTTONS ---
        private void BtnOpenAddProject_Click(object sender, RoutedEventArgs e)
        {
            var btn = sender as Button;
            string gameId = btn != null && btn.Tag != null ? btn.Tag.ToString() : "zzz";
            OpenAddProjectModal(gameId);
        }

        private void OpenAddProjectModal(string gameId)
        {
            _selectedDownloadGameId = gameId;

            string fullGameName = "Zenless Zone Zero";
            if (gameId == "genshin") fullGameName = "Genshin Impact";
            else if (gameId == "hsr") fullGameName = "Honkai: Star Rail";

            bool isReady = false;
            string localVer = _downloadService.GetGameVersion(gameId);
            string detectedVer = _downloadService.GetDetectedUpdate(gameId);
            string latestVer = !string.IsNullOrEmpty(detectedVer) ? detectedVer : GetLatestGameVersion(gameId);

            string projectRoot = GetProjectRootDir();
            isReady = _databaseService.HasGameData(gameId) ||
                File.Exists(Path.Combine(projectRoot, "gamedata", gameId + "_en.json"));

            bool hasUpdate = isReady && !string.IsNullOrEmpty(detectedVer) && IsNewUpdateAvailable(localVer, detectedVer);

            if (!isReady)
            {
                TxtModalGameTitle.Text = "Tải CSDL " + fullGameName;
                BtnConfirmDownload.Content = "Tải về";
            }
            else if (hasUpdate)
            {
                TxtModalGameTitle.Text = string.Format("Cập nhật {0} ({1} ➔ {2})", fullGameName, localVer, latestVer);
                BtnConfirmDownload.Content = "Cập nhật";
            }
            else
            {
                TxtModalGameTitle.Text = "Tải lại / Đồng bộ CSDL " + fullGameName;
                BtnConfirmDownload.Content = "Tải lại";
            }

            PbOverall.Value = 0;
            TxtProgressPercent.Text = "0%";
            TxtProgressStatus.Text = "Khởi động tải...";
            BtnConfirmDownload.IsEnabled = true;
            BtnConfirmDownload.Opacity = 1.0;

            ProgressArea.Visibility = Visibility.Collapsed;
            ShowModalWithAnimation(AddProjectModalOverlay);
        }

        private void BtnDeleteAsset_Click(object sender, RoutedEventArgs e)
        {
            var btn = sender as Button;
            string gameId = btn != null && btn.Tag != null ? btn.Tag.ToString() : "";
            if (string.IsNullOrEmpty(gameId)) return;

            _deleteMode = "asset";
            _targetDeleteGameId = gameId;

            string fullGameName = "Zenless Zone Zero";
            if (gameId == "genshin") fullGameName = "Genshin Impact";
            else if (gameId == "hsr") fullGameName = "Honkai: Star Rail";

            TxtDeleteModalTitle.Text = "Xóa dữ liệu game?";
            TxtDeleteModalMessage.Text = "Bạn có chắc chắn muốn xóa toàn bộ CSDL " + fullGameName + " không?";
            ShowModalWithAnimation(DeleteModalOverlay);
        }

        // --- 3. RECENT FILE ROW ACTIONS ---
        private void RecentRow_Click(object sender, MouseButtonEventArgs e)
        {
            var border = sender as Border;
            if (border == null) return;

            var item = border.DataContext as RecentFileItem;
            if (item != null && !string.IsNullOrEmpty(item.Path))
            {
                OpenRecentFile(item.Path);
            }
        }

        private void BtnEditRecent_Click(object sender, RoutedEventArgs e)
        {
            var btn = sender as Button;
            string filePath = btn != null && btn.Tag != null ? btn.Tag.ToString() : "";
            OpenRecentFile(filePath);
        }

        private void LvRecentFiles_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            var item = LvRecentFiles.SelectedItem as RecentFileItem;
            if (item != null)
            {
                OpenRecentFile(item.Path);
            }
        }

        private void OpenRecentFile(string filePath)
        {
            if (RequestOpenProjectFile != null)
            {
                RequestOpenProjectFile(this, filePath);
            }
            else if (RequestNavigateTranslate != null)
            {
                RequestNavigateTranslate(this, EventArgs.Empty);
            }
        }

        private void BtnRenameRecent_Click(object sender, RoutedEventArgs e)
        {
            var btn = sender as Button;
            string filePath = btn != null && btn.Tag != null ? btn.Tag.ToString() : "";
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return;

            _targetRenameFilePath = filePath;
            TxtRenameInput.Text = Path.GetFileName(filePath);
            ShowModalWithAnimation(RenameModalOverlay);
        }

        private void CloseRenameModal_Click(object sender, RoutedEventArgs e)
        {
            CloseModalWithAnimation(RenameModalOverlay);
        }

        private void ConfirmRenameModal_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_targetRenameFilePath) || !File.Exists(_targetRenameFilePath))
            {
                RenameModalOverlay.Visibility = Visibility.Collapsed;
                return;
            }

            string newName = TxtRenameInput.Text.Trim();
            if (string.IsNullOrEmpty(newName))
            {
                ShowAlert("Thông báo", "Vui lòng nhập tên tệp hợp lệ!");
                return;
            }

            try
            {
                string dirPath = Path.GetDirectoryName(_targetRenameFilePath);
                string newPath = Path.Combine(dirPath, newName);

                if (!newPath.Equals(_targetRenameFilePath, StringComparison.OrdinalIgnoreCase) && File.Exists(newPath))
                {
                    ShowAlert("Cảnh báo", "Tệp trùng tên đã tồn tại trong thư mục!");
                    return;
                }

                File.Move(_targetRenameFilePath, newPath);
                _historyService.RemoveEntry(_targetRenameFilePath);
                _historyService.AddEntry("saves", newPath, newName, Path.GetExtension(newName).TrimStart('.').ToUpper());

                CloseModalWithAnimation(RenameModalOverlay);
                LoadRealRecentFiles();
            }
            catch (Exception ex)
            {
                ShowAlert("Lỗi", "Lỗi khi đổi tên tệp: " + ex.Message);
            }
        }

        private void BtnDeleteRecent_Click(object sender, RoutedEventArgs e)
        {
            var btn = sender as Button;
            string filePath = btn != null && btn.Tag != null ? btn.Tag.ToString() : "";
            if (string.IsNullOrEmpty(filePath)) return;

            _deleteMode = "recent";
            _targetDeleteFilePath = filePath;

            string fileName = Path.GetFileName(filePath);
            TxtDeleteModalTitle.Text = "Xóa tệp bản thảo?";
            TxtDeleteModalMessage.Text = "Bạn có chắc chắn muốn xóa tệp '" + fileName + "' không?";
            ShowModalWithAnimation(DeleteModalOverlay);
        }

        private void CloseDeleteModal_Click(object sender, RoutedEventArgs e)
        {
            CloseModalWithAnimation(DeleteModalOverlay);
        }

        private void ConfirmDeleteModal_Click(object sender, RoutedEventArgs e)
        {
            CloseModalWithAnimation(DeleteModalOverlay);

            if (_deleteMode == "recent")
            {
                try
                {
                    if (!string.IsNullOrEmpty(_targetDeleteFilePath) && File.Exists(_targetDeleteFilePath))
                    {
                        File.Delete(_targetDeleteFilePath);
                    }
                    _historyService.RemoveEntry(_targetDeleteFilePath);
                    LoadRealRecentFiles();
                    ShowAlert("Xóa thành công", "Đã xóa tệp bản thảo thành công!");
                }
                catch (Exception ex)
                {
                    ShowAlert("Lỗi", "Không thể xóa tệp: " + ex.Message);
                }
            }
            else if (_deleteMode == "asset")
            {
                try
                {
                    string fullGameName = "Zenless Zone Zero";
                    if (_targetDeleteGameId == "genshin") fullGameName = "Genshin Impact";
                    else if (_targetDeleteGameId == "hsr") fullGameName = "Honkai: Star Rail";

                    // 1. Delete records from SQLite database
                    _databaseService.DeleteGameData(_targetDeleteGameId);

                    // 2. Delete JSON textmap files from gamedata directory
                    string gamedataDir = Path.Combine(GetProjectRootDir(), "gamedata");
                    if (Directory.Exists(gamedataDir))
                    {
                        string[] matchingFiles = Directory.GetFiles(gamedataDir, _targetDeleteGameId + "*.json");
                        foreach (var f in matchingFiles)
                        {
                            try { File.Delete(f); } catch { }
                        }
                    }

                    LoadRealStorageAndDashboardStats();
                    LoadImages();
                    ShowAlert("Xóa thành công", "Đã xóa toàn bộ dữ liệu CSDL và TextMap cho dự án " + fullGameName + " thành công!");
                }
                catch (Exception ex)
                {
                    ShowAlert("Lỗi", "Không thể xóa dữ liệu CSDL: " + ex.Message);
                }
            }
        }

        // --- 4. MODAL HANDLERS ---
        private void CloseAddProjectModal_Click(object sender, RoutedEventArgs e)
        {
            if (_isDownloading && _downloadCts != null)
            {
                try { _downloadCts.Cancel(); } catch { }
            }
            _isDownloading = false;
            CloseModalWithAnimation(AddProjectModalOverlay);
        }

        private async void StartDownloadFromModal_Click(object sender, RoutedEventArgs e)
        {
            if (_isDownloading) return;

            _isDownloading = true;
            _downloadCts = new System.Threading.CancellationTokenSource();
            var token = _downloadCts.Token;

            BtnConfirmDownload.Content = "Đang tải...";
            BtnConfirmDownload.IsEnabled = false;
            BtnConfirmDownload.Opacity = 0.4;
            ProgressArea.Visibility = Visibility.Visible;

            string gameIdToDownload = _selectedDownloadGameId;
            bool success = false;

            try
            {
                await Task.Run(async () =>
                {
                    success = await _downloadService.DownloadAndImportGameDataAsync(gameIdToDownload, (val, percentStr, statusText) =>
                    {
                        UpdateProgress(val, percentStr, statusText);
                    }, token);
                }, token);
            }
            catch (OperationCanceledException)
            {
                success = false;
            }
            catch (Exception)
            {
                success = false;
            }

            _isDownloading = false;
            BtnConfirmDownload.Content = "Tải về";
            BtnConfirmDownload.IsEnabled = true;
            BtnConfirmDownload.Opacity = 1.0;
            CloseModalWithAnimation(AddProjectModalOverlay);

            if (token.IsCancellationRequested)
            {
                ShowAlert("Đã hủy tải", "Tiến trình tải dữ liệu cho dự án " + gameIdToDownload.ToUpper() + " đã được hủy.");
            }
            else if (success)
            {
                string latestVer = GetLatestGameVersion(gameIdToDownload);
                _downloadService.SaveGameVersion(gameIdToDownload, latestVer);
                LoadRealStorageAndDashboardStats();
                LoadImages();
                ShowAlert("Tải về hoàn tất", "Đã hoàn tất nạp dữ liệu " + gameIdToDownload.ToUpper() + " (" + latestVer + ") vào CSDL thành công!");
            }
            else
            {
                ShowAlert("Thất bại", "Có lỗi xảy ra trong quá trình tải dữ liệu cho dự án " + gameIdToDownload.ToUpper() + ". Vui lòng kiểm tra lại kết nối mạng!");
            }
        }

        private void ShowAlert(string title, string message)
        {
            TxtAlertModalTitle.Text = title;
            TxtAlertModalMessage.Text = message;
            ShowModalWithAnimation(AlertModalOverlay);
        }

        private void CloseAlertModal_Click(object sender, RoutedEventArgs e)
        {
            CloseModalWithAnimation(AlertModalOverlay);
        }

        private void ShowModalWithAnimation(Border modalOverlay)
        {
            if (modalOverlay == null) return;

            modalOverlay.Opacity = 0;
            modalOverlay.Visibility = Visibility.Visible;

            DoubleAnimation fadeAnim = new DoubleAnimation
            {
                From = 0.0,
                To = 1.0,
                Duration = TimeSpan.FromMilliseconds(200),
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            modalOverlay.BeginAnimation(UIElement.OpacityProperty, fadeAnim);

            Border innerCard = modalOverlay.Child as Border;
            if (innerCard != null)
            {
                ScaleTransform scale = innerCard.RenderTransform as ScaleTransform;
                if (scale == null || scale.IsFrozen)
                {
                    scale = new ScaleTransform(0.92, 0.92);
                    innerCard.RenderTransformOrigin = new Point(0.5, 0.5);
                    innerCard.RenderTransform = scale;
                }

                DoubleAnimation scaleAnim = new DoubleAnimation
                {
                    From = 0.92,
                    To = 1.0,
                    Duration = TimeSpan.FromMilliseconds(220),
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
                };
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
            }
        }

        private void CloseModalWithAnimation(Border modalOverlay)
        {
            if (modalOverlay == null || modalOverlay.Visibility != Visibility.Visible) return;

            DoubleAnimation fadeAnim = new DoubleAnimation
            {
                From = 1.0,
                To = 0.0,
                Duration = TimeSpan.FromMilliseconds(150),
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
            };
            fadeAnim.Completed += (s, e) =>
            {
                modalOverlay.Visibility = Visibility.Collapsed;
            };
            modalOverlay.BeginAnimation(UIElement.OpacityProperty, fadeAnim);
        }

        private void UpdateProgress(double val, string percent, string statusText)
        {
            Dispatcher.Invoke(() =>
            {
                PbOverall.Value = val;
                TxtProgressPercent.Text = percent;
                TxtProgressStatus.Text = statusText;
            });
        }
    }
}
