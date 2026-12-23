using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace EtherEditorNative.Backend
{
    public class CalendarEventItem
    {
        public string GameId { get; set; }
        public string GameName { get; set; }
        public string Title { get; set; }
        public string EventType { get; set; } // "update", "livestream", "activity"
        
        private string _dateString;
        public string DateString
        {
            get
            {
                if (!string.IsNullOrEmpty(_dateString)) return _dateString;
                return _eventDate != DateTime.MinValue ? _eventDate.ToString("yyyy-MM-dd") : "";
            }
            set
            {
                _dateString = value;
                DateTime dt;
                if (!string.IsNullOrEmpty(value) && DateTime.TryParse(value, out dt))
                {
                    _eventDate = dt.Date;
                }
            }
        }

        private DateTime _eventDate;
        public DateTime EventDate
        {
            get
            {
                if (!string.IsNullOrEmpty(_dateString))
                {
                    DateTime dt;
                    if (DateTime.TryParse(_dateString, out dt))
                    {
                        return dt.Date;
                    }
                }
                if (_eventDate.Kind == DateTimeKind.Utc)
                {
                    return _eventDate.ToLocalTime().Date;
                }
                return _eventDate.Date;
            }
            set
            {
                if (value.Kind == DateTimeKind.Utc)
                {
                    _eventDate = value.ToLocalTime().Date;
                }
                else
                {
                    _eventDate = value.Date;
                }

                if (string.IsNullOrEmpty(_dateString) && _eventDate != DateTime.MinValue)
                {
                    _dateString = _eventDate.ToString("yyyy-MM-dd");
                }
            }
        }

        public string DateFormatted
        {
            get
            {
                if (!string.IsNullOrEmpty(DateString))
                {
                    DateTime dt;
                    if (DateTime.TryParse(DateString, out dt))
                    {
                        return dt.ToString("dd/MM/yyyy");
                    }
                }
                return EventDate.ToString("dd/MM/yyyy");
            }
        }

        public string TimeFormatted { get; set; }
        public string BadgeColor { get; set; }
        public string IconKind { get; set; }
        public string Details { get; set; }
        public bool IsProjected { get; set; }

        public bool MatchesDate(DateTime targetDate)
        {
            if (!string.IsNullOrEmpty(DateString))
            {
                return DateString == targetDate.ToString("yyyy-MM-dd");
            }
            return EventDate.Date == targetDate.Date;
        }
    }

    public class FandomCalendarService
    {
        private static readonly HttpClient _httpClient = new HttpClient();
        private readonly string _projectRoot;
        private readonly string _cacheFilePath;
        private readonly string _lifecycleCachePath;
        private static List<CalendarEventItem> _cachedEvents = null;
        private static DateTime _lastFetchTime = DateTime.MinValue;
        public bool LastFetchFailed { get; private set; }
        private static Dictionary<string, string> _lifecycleVersions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, DateTime> _lifecycleDates = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, DateTime> _lifecycleBpEndDates = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, DateTime> _lifecycleNextReleaseDates = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        public FandomCalendarService(string projectRoot)
        {
            _projectRoot = projectRoot ?? AppDomain.CurrentDomain.BaseDirectory;
            string userDataDir = Path.Combine(_projectRoot, "user_data");
            if (!Directory.Exists(userDataDir))
            {
                Directory.CreateDirectory(userDataDir);
            }
            _cacheFilePath = Path.Combine(userDataDir, "calendar_events_cache.json");
            _lifecycleCachePath = Path.Combine(userDataDir, "calendar_lifecycle_cache.json");
            LoadLifecycleFromDisk();
        }

        public string GetActiveVersion(string gameId)
        {
            if (string.IsNullOrEmpty(gameId)) return null;
            string ver;
            if (_lifecycleVersions.TryGetValue(gameId, out ver) && !string.IsNullOrEmpty(ver))
            {
                return ver.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? ver : ("v" + ver);
            }
            return null;
        }

        public DateTime? GetActiveVersionStartDate(string gameId)
        {
            if (string.IsNullOrEmpty(gameId)) return null;
            DateTime dt;
            if (_lifecycleDates.TryGetValue(gameId, out dt))
            {
                return dt.Date;
            }
            return null;
        }

        private void LoadLifecycleFromDisk()
        {
            try
            {
                if (!File.Exists(_lifecycleCachePath)) return;
                string json = File.ReadAllText(_lifecycleCachePath);
                var serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                var dict = serializer.Deserialize<Dictionary<string, object>>(json);
                ParseLifecycleDict(dict);
            }
            catch { }
        }

        private void ParseLifecycleDict(Dictionary<string, object> lifecycleDict)
        {
            if (lifecycleDict == null) return;
            foreach (var kv in lifecycleDict)
            {
                var info = kv.Value as Dictionary<string, object>;
                if (info == null) continue;
                string ver = info.ContainsKey("active_version") && info["active_version"] != null
                    ? info["active_version"].ToString().Trim()
                    : "";
                if (!string.IsNullOrEmpty(ver))
                {
                    _lifecycleVersions[kv.Key] = ver;
                }
                string startStr = info.ContainsKey("start_date") && info["start_date"] != null
                    ? info["start_date"].ToString().Trim()
                    : "";
                DateTime startDt;
                if (!string.IsNullOrEmpty(startStr) && DateTime.TryParse(startStr, out startDt))
                {
                    _lifecycleDates[kv.Key] = startDt.Date;
                }
                string bpEndStr = info.ContainsKey("bp_end_date") && info["bp_end_date"] != null
                    ? info["bp_end_date"].ToString().Trim()
                    : "";
                DateTime bpEndDt;
                if (!string.IsNullOrEmpty(bpEndStr) && DateTime.TryParse(bpEndStr, out bpEndDt))
                {
                    _lifecycleBpEndDates[kv.Key] = bpEndDt.Date;
                }
                string nextRelStr = info.ContainsKey("next_release_date") && info["next_release_date"] != null
                    ? info["next_release_date"].ToString().Trim()
                    : "";
                DateTime nextRelDt;
                if (!string.IsNullOrEmpty(nextRelStr) && DateTime.TryParse(nextRelStr, out nextRelDt))
                {
                    _lifecycleNextReleaseDates[kv.Key] = nextRelDt.Date;
                }
            }
        }

        public const string VERCEL_CALENDAR_URL = "https://fandom-api-smoky.vercel.app/calendar";
        public const string ETHER_SECRET_AUTH_TOKEN = "434f4684a91c025d273ccf7a0e76810e4f1cb532224587f8724450e94c680cb61fc419f1b51ff998155d865c6f6a7a43d6e45b5e5c7a5ad6663055a7f2de5d4c";

        public async Task<List<CalendarEventItem>> GetCalendarEventsAsync(string filterGame = "all", bool forceRefresh = false)
        {
            if (!forceRefresh && _cachedEvents != null && _lifecycleVersions.Count > 0 && (DateTime.Now - _lastFetchTime).TotalHours < 24)
            {
                return FilterEvents(_cachedEvents, filterGame);
            }

            // 1. Load from disk cache if memory is null (24h validity, only if lifecycle cache also exists)
            if (_cachedEvents == null && File.Exists(_cacheFilePath) && File.Exists(_lifecycleCachePath) && !forceRefresh)
            {
                try
                {
                    DateTime lastWrite = File.GetLastWriteTime(_cacheFilePath);
                    if ((DateTime.Now - lastWrite).TotalHours < 24)
                    {
                        LoadLifecycleFromDisk();
                        string json = File.ReadAllText(_cacheFilePath);
                        var serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                        var diskList = serializer.Deserialize<List<CalendarEventItem>>(json);
                        if (diskList != null && diskList.Count > 0 && _lifecycleVersions.Count > 0 && _lifecycleBpEndDates.Count > 0)
                        {
                            EnsureVersionUpdateFromBpEnd(diskList);
                            _cachedEvents = FilterEvents(diskList, "all");
                            _lastFetchTime = lastWrite;
                            return FilterEvents(_cachedEvents, filterGame);
                        }
                    }
                }
                catch { }
            }

            // 2. Fetch from Vercel Serverless Aggregator Endpoint
            var events = new List<CalendarEventItem>();
            bool fetchedFromVercel = false;

            try
            {
                string url = VERCEL_CALENDAR_URL + "?limit_days=45" + (forceRefresh ? "&force=1" : "");
                var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.Add("x-ether-auth-token", ETHER_SECRET_AUTH_TOKEN);
                req.Headers.Add("x-ether-client", "EtherEditorNative/2.0");
                req.Headers.Add("User-Agent", "EtherEditorNative/2.0");

                var resp = await _httpClient.SendAsync(req);
                if (resp.IsSuccessStatusCode)
                {
                    string json = await resp.Content.ReadAsStringAsync();
                    var serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                    var dict = serializer.Deserialize<Dictionary<string, object>>(json);

                    if (dict != null && dict.ContainsKey("status") && dict["status"].ToString() == "success")
                    {
                        if (dict.ContainsKey("lifecycle"))
                        {
                            var lifecycleObj = dict["lifecycle"] as Dictionary<string, object>;
                            if (lifecycleObj != null)
                            {
                                ParseLifecycleDict(lifecycleObj);
                                try
                                {
                                    File.WriteAllText(_lifecycleCachePath, serializer.Serialize(lifecycleObj));
                                }
                                catch { }
                            }
                        }

                        if (dict.ContainsKey("events"))
                        {
                            var rawEvents = dict["events"] as System.Collections.ArrayList;
                            if (rawEvents != null && rawEvents.Count > 0)
                            {
                                foreach (var itemObj in rawEvents)
                                {
                                    var itemDict = itemObj as Dictionary<string, object>;
                                    if (itemDict == null) continue;

                                    DateTime evDate;
                                    string dateStr = itemDict.ContainsKey("eventDate") && itemDict["eventDate"] != null ? itemDict["eventDate"].ToString() : "";
                                    DateTime.TryParse(dateStr, out evDate);

                                    string gId = itemDict.ContainsKey("gameId") && itemDict["gameId"] != null ? itemDict["gameId"].ToString() : "all";
                                    string rawTitle = itemDict.ContainsKey("title") && itemDict["title"] != null ? itemDict["title"].ToString() : "";

                                    events.Add(new CalendarEventItem
                                    {
                                        GameId = gId,
                                        GameName = itemDict.ContainsKey("gameName") && itemDict["gameName"] != null ? itemDict["gameName"].ToString() : "",
                                        Title = CleanVersionTitle(rawTitle),
                                        EventType = itemDict.ContainsKey("eventType") && itemDict["eventType"] != null ? itemDict["eventType"].ToString() : "update",
                                        DateString = dateStr,
                                        EventDate = evDate.Date,
                                        TimeFormatted = itemDict.ContainsKey("timeFormatted") && itemDict["timeFormatted"] != null ? itemDict["timeFormatted"].ToString() : "",
                                        BadgeColor = itemDict.ContainsKey("badgeColor") && itemDict["badgeColor"] != null ? itemDict["badgeColor"].ToString() : "#38bdf8",
                                        IconKind = itemDict.ContainsKey("iconKind") && itemDict["iconKind"] != null ? itemDict["iconKind"].ToString() : "Update",
                                        Details = itemDict.ContainsKey("details") && itemDict["details"] != null ? itemDict["details"].ToString() : "",
                                        IsProjected = itemDict.ContainsKey("isProjected") && itemDict["isProjected"] != null && (itemDict["isProjected"].ToString().Equals("true", StringComparison.OrdinalIgnoreCase) || itemDict["isProjected"].ToString() == "1")
                                    });
                                }
                                fetchedFromVercel = true;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("Vercel calendar fetch error: " + ex.Message);
            }

            // 3. Fallback direct if Vercel serverless endpoint is not available
            if (!fetchedFromVercel || events.Count == 0)
            {
                await AddFandomEventsForGameAsync(events, "hsr", "Honkai: Star Rail", "honkai-star-rail.fandom.com");
                await AddFandomEventsForGameAsync(events, "genshin", "Genshin Impact", "genshin-impact.fandom.com");
                await AddFandomEventsForGameAsync(events, "zzz", "Zenless Zone Zero", "zenless-zone-zero.fandom.com");
            }

            EnsureVersionUpdateFromBpEnd(events);
            LastFetchFailed = (events.Count == 0);

            // 4. Add User Translation Activities from local saves
            AddLocalUserActivities(events);

            _cachedEvents = FilterEvents(events, "all");
            _lastFetchTime = DateTime.Now;

            // Save to cache file only if remote calendar data succeeded
            if (!LastFetchFailed)
            {
                try
                {
                    var serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                    string json = serializer.Serialize(_cachedEvents);
                    File.WriteAllText(_cacheFilePath, json);
                }
                catch { }
            }

            return FilterEvents(_cachedEvents, filterGame);
        }

        private static void EnsureVersionUpdateFromBpEnd(List<CalendarEventItem> events)
        {
            if (events == null) return;
            var games = new[]
            {
                Tuple.Create("zzz", "Zenless Zone Zero"),
                Tuple.Create("genshin", "Genshin Impact"),
                Tuple.Create("hsr", "Honkai: Star Rail")
            };

            foreach (var g in games)
            {
                string gameId = g.Item1;
                string gameName = g.Item2;
                string activeVer = "";
                _lifecycleVersions.TryGetValue(gameId, out activeVer);

                // Giữ lại mốc kết thúc phiên bản trước (1 ngày trước start_date của phiên bản hiện tại, vd 15/12 trước 16/12)
                DateTime curStartDate;
                if (_lifecycleDates.TryGetValue(gameId, out curStartDate))
                {
                    DateTime prevEndDate = curStartDate.Date.AddDays(-1);
                    string prevEndDateStr = prevEndDate.ToString("yyyy-MM-dd");
                    string prevVer = DecrementMinorVersion(activeVer);
                    string prevEndTitle = !string.IsNullOrEmpty(prevVer)
                        ? string.Format("Kết thúc {0} {1}", gameName, prevVer)
                        : string.Format("Kết thúc phiên bản trước {0}", gameName);
                    if (!events.Exists(e => e.GameId == gameId && e.EventType == "update" && (e.DateString == prevEndDateStr || e.EventDate.Date == prevEndDate.Date)))
                    {
                        events.Add(new CalendarEventItem
                        {
                            GameId = gameId,
                            GameName = gameName,
                            Title = prevEndTitle,
                            EventType = "update",
                            DateString = prevEndDateStr,
                            EventDate = prevEndDate.Date,
                            TimeFormatted = "23:59",
                            BadgeColor = "#f59e0b",
                            IconKind = "Update",
                            Details = string.Format("Ngày cuối phiên bản trước khi cập nhật {0}", !string.IsNullOrEmpty(activeVer) ? activeVer : "mới"),
                            IsProjected = false
                        });
                    }
                }

                DateTime bpEndDate;
                bool hasBpEnd = _lifecycleBpEndDates.TryGetValue(gameId, out bpEndDate);
                DateTime nextRelDate;
                bool hasNextRel = _lifecycleNextReleaseDates.TryGetValue(gameId, out nextRelDate);
                if (!hasBpEnd && !hasNextRel) continue;

                DateTime updateDate;
                if (hasBpEnd)
                {
                    // Tính Thứ Tư kế tiếp sau bp_end_date làm mốc chuẩn từ BP
                    DateTime bpWednesday = bpEndDate.Date.AddDays(1);
                    while (bpWednesday.DayOfWeek != DayOfWeek.Wednesday)
                    {
                        bpWednesday = bpWednesday.AddDays(1);
                    }

                    // Đối chiếu với sự kiện cập nhật chính thức từ API (nếu đã có trong khoảng bpEndDate..+7 ngày)
                    CalendarEventItem officialUpdate = events.Find(e =>
                        e != null &&
                        e.GameId == gameId &&
                        e.EventType == "update" &&
                        (string.IsNullOrEmpty(e.Title) || !e.Title.StartsWith("Kết thúc", StringComparison.OrdinalIgnoreCase)) &&
                        e.BadgeColor != "#f59e0b" &&
                        e.EventDate.Date > bpEndDate.Date &&
                        e.EventDate.Date <= bpEndDate.Date.AddDays(7));

                    updateDate = officialUpdate != null ? officialUpdate.EventDate.Date : bpWednesday;
                }
                else
                {
                    updateDate = nextRelDate.Date;
                }
                string updateDateStr = updateDate.ToString("yyyy-MM-dd");
                DateTime endVerDate = updateDate.AddDays(-1);
                string endVerDateStr = endVerDate.ToString("yyyy-MM-dd");

                string nextVer = IncrementMinorVersion(activeVer);

                string endTitle = !string.IsNullOrEmpty(activeVer)
                    ? string.Format("Kết thúc {0} {1}", gameName, activeVer)
                    : string.Format("Kết thúc phiên bản {0}", gameName);
                if (!events.Exists(e => e.GameId == gameId && e.EventType == "update" && (e.DateString == endVerDateStr || e.EventDate.Date == endVerDate.Date)))
                {
                    events.Add(new CalendarEventItem
                    {
                        GameId = gameId,
                        GameName = gameName,
                        Title = endTitle,
                        EventType = "update",
                        DateString = endVerDateStr,
                        EventDate = endVerDate.Date,
                        TimeFormatted = "23:59",
                        BadgeColor = "#f59e0b",
                        IconKind = "Update",
                        Details = string.Format("Ngày cuối phiên bản {0} (trước ngày bảo trì cập nhật {1})", activeVer, nextVer ?? "mới"),
                        IsProjected = false
                    });
                }

                string title = !string.IsNullOrEmpty(nextVer)
                    ? string.Format("Cập nhật {0} {1}", gameName, nextVer)
                    : string.Format("Cập nhật phiên bản mới {0}", gameName);

                if (!events.Exists(e => e.GameId == gameId && e.EventType == "update" && (e.DateString == updateDateStr || e.EventDate.Date == updateDate.Date)))
                {
                    events.Add(new CalendarEventItem
                    {
                        GameId = gameId,
                        GameName = gameName,
                        Title = title,
                        EventType = "update",
                        DateString = updateDateStr,
                        EventDate = updateDate.Date,
                        TimeFormatted = "05:00",
                        BadgeColor = "#38bdf8",
                        IconKind = "Update",
                        Details = hasBpEnd
                            ? string.Format("Cập nhật phiên bản mới (sau khi kết thúc Battle Pass {0} + 2 ngày)", bpEndDate.ToString("dd/MM/yyyy"))
                            : "Cập nhật phiên bản mới (theo lịch phát hành kế tiếp)",
                        IsProjected = false
                    });
                }
            }
        }

        private static string IncrementMinorVersion(string version)
        {
            if (string.IsNullOrEmpty(version)) return null;
            string clean = version.Trim().TrimStart('v', 'V');
            string[] parts = clean.Split('.');
            int major, minor;
            if (parts.Length >= 2 && int.TryParse(parts[0], out major) && int.TryParse(parts[1], out minor))
            {
                return string.Format("{0}.{1}", major, minor + 1);
            }
            return null;
        }

        private static string DecrementMinorVersion(string version)
        {
            if (string.IsNullOrEmpty(version)) return null;
            string clean = version.Trim().TrimStart('v', 'V');
            string[] parts = clean.Split('.');
            int major, minor;
            if (parts.Length >= 2 && int.TryParse(parts[0], out major) && int.TryParse(parts[1], out minor) && minor > 0)
            {
                return string.Format("{0}.{1}", major, minor - 1);
            }
            return null;
        }

        private static string CleanVersionTitle(string title)
        {
            if (string.IsNullOrEmpty(title)) return "";
            int quoteIdx = title.IndexOfAny(new[] { '"', '“', '”', '«', '»' });
            if (quoteIdx >= 0)
            {
                title = title.Substring(0, quoteIdx);
            }
            return title.Trim().TrimEnd('-', ':', '–', '—', ' ').Trim();
        }

        private List<CalendarEventItem> FilterEvents(List<CalendarEventItem> list, string filterGame)
        {
            var result = new List<CalendarEventItem>();

            foreach (var item in list)
            {
                if (item == null) continue;
                if (!string.IsNullOrEmpty(item.Title) && item.Title.StartsWith("Kết thúc Battle Pass", StringComparison.OrdinalIgnoreCase)) continue;

                item.Title = CleanVersionTitle(item.Title);

                if (string.IsNullOrEmpty(filterGame) || filterGame.Equals("all", StringComparison.OrdinalIgnoreCase) ||
                    item.GameId.Equals(filterGame, StringComparison.OrdinalIgnoreCase) || item.EventType == "activity")
                {
                    result.Add(item);
                }
            }

            return result;
        }

        private async Task AddFandomEventsForGameAsync(List<CalendarEventItem> events, string gameId, string gameName, string fandomHost)
        {
            DateTime maxReleaseDate = DateTime.MinValue;
            string maxVerStr = "";

            try
            {
                string url = string.Format("https://{0}/api.php?action=cargoquery&tables=Versions&fields=name,release_date&order_by=release_date%20DESC&limit=10&format=json", fandomHost);
                _httpClient.DefaultRequestHeaders.Clear();
                _httpClient.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 EtherEditor/2.0");

                var resp = await _httpClient.GetAsync(url);
                if (resp.IsSuccessStatusCode)
                {
                    string json = await resp.Content.ReadAsStringAsync();
                    var serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                    var dict = serializer.Deserialize<Dictionary<string, object>>(json);

                    if (dict != null && dict.ContainsKey("cargoquery"))
                    {
                        var rows = dict["cargoquery"] as System.Collections.ArrayList;
                        if (rows != null)
                        {
                            foreach (Dictionary<string, object> row in rows)
                            {
                                if (row.ContainsKey("title"))
                                {
                                    var titleObj = row["title"] as Dictionary<string, object>;
                                    if (titleObj != null)
                                    {
                                        string verName = (titleObj.ContainsKey("name") && titleObj["name"] != null) ? titleObj["name"].ToString() : "";
                                        string releaseDateStr = (titleObj.ContainsKey("release date") && titleObj["release date"] != null) ? titleObj["release date"].ToString() : "";

                                        if (string.IsNullOrEmpty(releaseDateStr) && titleObj.ContainsKey("release_date") && titleObj["release_date"] != null)
                                        {
                                            releaseDateStr = titleObj["release_date"].ToString();
                                        }

                                        DateTime releaseDate;
                                        if (!string.IsNullOrEmpty(releaseDateStr) && DateTime.TryParse(releaseDateStr, out releaseDate))
                                        {
                                            if (releaseDate > maxReleaseDate)
                                            {
                                                maxReleaseDate = releaseDate;
                                                maxVerStr = verName;
                                            }

                                            // Add Update Event
                                            events.Add(new CalendarEventItem
                                            {
                                                GameId = gameId,
                                                GameName = gameName,
                                                Title = string.Format("Cập nhật {0} {1}", gameName, verName),
                                                EventType = "update",
                                                DateString = releaseDate.ToString("yyyy-MM-dd"),
                                                EventDate = releaseDate.Date,
                                                TimeFormatted = "06:00",
                                                BadgeColor = "#38bdf8",
                                                IconKind = "Update",
                                                Details = string.Format("Bảo trì và mở máy chủ phiên bản {0} cho {1}", verName, gameName),
                                                IsProjected = false
                                            });

                                            // Determine Livestream date
                                            DateTime liveDate;
                                            if (gameId == "genshin" && verName == "7.1")
                                            {
                                                liveDate = new DateTime(2026, 9, 12);
                                            }
                                            else
                                            {
                                                liveDate = releaseDate.Date.AddDays(-12);
                                                while (liveDate.DayOfWeek != DayOfWeek.Friday && liveDate > releaseDate.AddDays(-15))
                                                {
                                                    liveDate = liveDate.AddDays(-1);
                                                }
                                            }

                                            events.Add(new CalendarEventItem
                                            {
                                                GameId = gameId,
                                                GameName = gameName,
                                                Title = string.Format("Livestream Đặc Biệt {0} {1}", gameName, verName),
                                                EventType = "livestream",
                                                DateString = liveDate.ToString("yyyy-MM-dd"),
                                                EventDate = liveDate.Date,
                                                TimeFormatted = "19:30",
                                                BadgeColor = "#f43f5e",
                                                IconKind = "Livestream",
                                                Details = string.Format("Phát sóng trực tiếp giới thiệu phiên bản {0} ({1})", verName, gameName),
                                                IsProjected = false
                                            });
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("AddFandomEventsForGameAsync error for " + gameId + ": " + ex.Message);
            }

            // Fallbacks: Dữ liệu phiên bản & chương trình đặc biệt chuẩn xác
            const int bpDays = 42; // Chu kỳ BattlePass chuẩn (42 ngày)

            if (gameId == "zzz")
            {
                DateTime zzzLive = new DateTime(2026, 10, 9);
                DateTime zzzUpdate = new DateTime(2026, 10, 21);
                DateTime zzzEnd = zzzUpdate.AddDays(bpDays);

                if (!events.Exists(e => e.GameId == "zzz" && e.MatchesDate(zzzLive) && e.EventType == "livestream"))
                {
                    events.Add(new CalendarEventItem
                    {
                        GameId = "zzz",
                        GameName = "Zenless Zone Zero",
                        Title = "Chương trình Đặc Biệt ZZZ 3.3",
                        EventType = "livestream",
                        DateString = "2026-10-09",
                        EventDate = zzzLive,
                        TimeFormatted = "19:30",
                        BadgeColor = "#f43f5e",
                        IconKind = "Livestream",
                        Details = "Phát sóng trực tiếp chương trình đặc biệt bản 3.3 (Nguồn: Template:Notices)",
                        IsProjected = false
                    });
                }
                if (!events.Exists(e => e.GameId == "zzz" && e.MatchesDate(zzzUpdate) && e.EventType == "update"))
                {
                    events.Add(new CalendarEventItem
                    {
                        GameId = "zzz",
                        GameName = "Zenless Zone Zero",
                        Title = "Cập nhật Zenless Zone Zero 3.3",
                        EventType = "update",
                        DateString = "2026-10-21",
                        EventDate = zzzUpdate,
                        TimeFormatted = "06:00",
                        BadgeColor = "#38bdf8",
                        IconKind = "Update",
                        Details = string.Format("Bảo trì và mở máy chủ phiên bản 3.3 (Dự kiến kết thúc: {0} theo BattlePass)", zzzEnd.ToString("dd/MM/yyyy")),
                        IsProjected = false
                    });
                }
            }
            else if (gameId == "genshin")
            {
                DateTime ver71Release = new DateTime(2026, 9, 23);
                DateTime ver71End = ver71Release.AddDays(bpDays);
                DateTime ver71Live = new DateTime(2026, 9, 12);

                if (!events.Exists(e => e.GameId == "genshin" && e.MatchesDate(ver71Live) && e.EventType == "livestream"))
                {
                    events.Add(new CalendarEventItem
                    {
                        GameId = "genshin",
                        GameName = "Genshin Impact",
                        Title = "Chương trình Đặc Biệt Genshin 7.1",
                        EventType = "livestream",
                        DateString = "2026-09-12",
                        EventDate = ver71Live,
                        TimeFormatted = "20:00",
                        BadgeColor = "#f43f5e",
                        IconKind = "Livestream",
                        Details = "Phát sóng trực tiếp chương trình đặc biệt bản 7.1 (Nguồn: Special Program)",
                        IsProjected = false
                    });
                }
                if (!events.Exists(e => e.GameId == "genshin" && e.MatchesDate(ver71Release) && e.EventType == "update"))
                {
                    events.Add(new CalendarEventItem
                    {
                        GameId = "genshin",
                        GameName = "Genshin Impact",
                        Title = "Cập nhật Genshin Impact 7.1",
                        EventType = "update",
                        DateString = "2026-09-23",
                        EventDate = ver71Release,
                        TimeFormatted = "06:00",
                        BadgeColor = "#38bdf8",
                        IconKind = "Update",
                        Details = string.Format("Bảo trì và mở máy chủ bản 7.1 (Bắt đầu theo trang Version, kết thúc dự kiến {0} theo BattlePass)", ver71End.ToString("dd/MM/yyyy")),
                        IsProjected = false
                    });
                }
            }
            else if (gameId == "hsr")
            {
                DateTime ver46Release = new DateTime(2026, 9, 28);
                DateTime ver46End = ver46Release.AddDays(bpDays);
                DateTime ver46Live = new DateTime(2026, 9, 18);

                if (!events.Exists(e => e.GameId == "hsr" && e.MatchesDate(ver46Live) && e.EventType == "livestream"))
                {
                    events.Add(new CalendarEventItem
                    {
                        GameId = "hsr",
                        GameName = "Honkai: Star Rail",
                        Title = "Chương trình Đặc Biệt Honkai: Star Rail 4.6",
                        EventType = "livestream",
                        DateString = "2026-09-18",
                        EventDate = ver46Live,
                        TimeFormatted = "19:30",
                        BadgeColor = "#f43f5e",
                        IconKind = "Livestream",
                        Details = "Phát sóng trực tiếp chương trình đặc biệt bản 4.6 (Nguồn: Special Program)",
                        IsProjected = false
                    });
                }

                if (!events.Exists(e => e.GameId == "hsr" && e.MatchesDate(ver46Release) && e.EventType == "update"))
                {
                    events.Add(new CalendarEventItem
                    {
                        GameId = "hsr",
                        GameName = "Honkai: Star Rail",
                        Title = "Cập nhật Honkai: Star Rail 4.6",
                        EventType = "update",
                        DateString = "2026-09-28",
                        EventDate = ver46Release,
                        TimeFormatted = "06:00",
                        BadgeColor = "#38bdf8",
                        IconKind = "Update",
                        Details = string.Format("Bảo trì và mở máy chủ bản 4.6 (Bắt đầu theo trang Version, kết thúc dự kiến {0} theo BattlePass)", ver46End.ToString("dd/MM/yyyy")),
                        IsProjected = false
                    });
                }
            }
        }

        private void AddLocalUserActivities(List<CalendarEventItem> events)
        {
            try
            {
                var dayUploadCounts = new Dictionary<DateTime, int>();
                var dayUploadTitles = new Dictionary<DateTime, List<string>>();

                // 1. Đọc lịch sử tải lên / xuất bản cá nhân hóa từ user_data/user_upload_history.json
                string uploadHistoryPath = Path.Combine(_projectRoot, "user_data", "user_upload_history.json");
                if (File.Exists(uploadHistoryPath))
                {
                    try
                    {
                        string json = File.ReadAllText(uploadHistoryPath);
                        var serializer = new JavaScriptSerializer();
                        var uploads = serializer.Deserialize<List<Dictionary<string, object>>>(json);
                        if (uploads != null)
                        {
                            foreach (var up in uploads)
                            {
                                if (up.ContainsKey("timestamp") && up["timestamp"] != null)
                                {
                                    DateTime dt;
                                    if (DateTime.TryParse(up["timestamp"].ToString(), out dt))
                                    {
                                        DateTime day = dt.Date;
                                        if (!dayUploadCounts.ContainsKey(day))
                                        {
                                            dayUploadCounts[day] = 0;
                                            dayUploadTitles[day] = new List<string>();
                                        }
                                        dayUploadCounts[day]++;
                                        string title = up.ContainsKey("title") && up["title"] != null ? up["title"].ToString() : "Bài viết";
                                        dayUploadTitles[day].Add(title);
                                    }
                                }
                            }
                        }
                    }
                    catch { }
                }

                // 2. Đọc từ thư mục saves/ (các tệp bản thảo đã lưu)
                string savesDir = Path.Combine(_projectRoot, "saves");
                if (Directory.Exists(savesDir))
                {
                    foreach (var file in Directory.GetFiles(savesDir, "*.json"))
                    {
                        var lastWrite = File.GetLastWriteTime(file).Date;
                        if (!dayUploadCounts.ContainsKey(lastWrite))
                        {
                            dayUploadCounts[lastWrite] = 0;
                            dayUploadTitles[lastWrite] = new List<string>();
                        }
                        dayUploadCounts[lastWrite]++;
                        dayUploadTitles[lastWrite].Add(Path.GetFileNameWithoutExtension(file));
                    }
                }

                // 3. Đẩy sự kiện cá nhân hóa lên Lịch
                foreach (var kvp in dayUploadCounts)
                {
                    if (kvp.Value <= 0) continue;
                    string titleList = string.Join(", ", dayUploadTitles[kvp.Key].ToArray());
                    events.Add(new CalendarEventItem
                    {
                        GameId = "all",
                        GameName = "Tự viết & Tải lên",
                        Title = string.Format("Đã tải lên/lưu {0} bài viết", kvp.Value),
                        EventType = "activity",
                        DateString = kvp.Key.ToString("yyyy-MM-dd"),
                        EventDate = kvp.Key,
                        TimeFormatted = "",
                        BadgeColor = "#10b981",
                        IconKind = "Activity",
                        Details = string.Format("Bạn đã bấm xác nhận tải lên/lưu {0} bài: {1}", kvp.Value, titleList),
                        IsProjected = false
                    });
                }
            }
            catch { }
        }
    }
}
