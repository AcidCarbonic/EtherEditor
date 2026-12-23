using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace EtherEditorNative.Backend
{
    public class FandomConverterService
    {
        public static string GetNickname(string lang, string gameId = "hsr")
        {
            string cleanGame = (gameId.Contains("_") ? gameId.Split('_')[0] : gameId).ToLowerInvariant();
            if (cleanGame == "genshin" || cleanGame == "gi")
            {
                return "{{Traveler}}";
            }

            if (lang == "en")
            {
                if (cleanGame == "hsr") return "(Trailblazer)";
                if (cleanGame == "zzz") return "(Proxy)";
                return "(Proxy)";
            }
            else if (lang == "vi")
            {
                if (cleanGame == "hsr") return "(Nhà Khai Phá)";
                if (cleanGame == "zzz") return "(Proxy)";
                return "(Proxy)";
            }
            return "(Player)";
        }

        public static string NormalizeText(string text, string lang, string gameId)
        {
            if (string.IsNullOrEmpty(text)) return "";

            if (text.IndexOf('\\') >= 0)
            {
                text = text.Replace(@"\""", "\"");
            }

            if (text.IndexOf('<') >= 0)
            {
                text = Regex.Replace(text, @"</?unbreak>", "", RegexOptions.IgnoreCase);
                text = Regex.Replace(text, @"<color=#dbc291ff>(.*?)</color>", @"{{Color|keyword|nobold=1|$1}}", RegexOptions.IgnoreCase);
                text = Regex.Replace(text, @"<color=#f29e38ff>(.*?)</color>", @"{{Color|highlight|nobold=1|$1}}", RegexOptions.IgnoreCase);
                text = Regex.Replace(text, @"<color=(.*?)>(.*?)</color>", @"{{Color|$1|$2}}", RegexOptions.IgnoreCase);
                text = Regex.Replace(text, @"<size=(.*?)>(.*?)</size>", @"{{Size|$1|$2}}", RegexOptions.IgnoreCase);
                text = Regex.Replace(text, @"</?i>", "", RegexOptions.IgnoreCase);
                text = Regex.Replace(text, @"</?b>", "", RegexOptions.IgnoreCase);
            }

            if (text.IndexOf('—') >= 0)
            {
                text = text.Replace("—", "&mdash;");
            }

            // Chuẩn hóa ngắt dòng Fandom: xử lý cả newline thực sự (\r\n, \n, \r) lẫn ký tự escape (\\n, \n)
            if (text.IndexOf('\\') >= 0 || text.IndexOf('\n') >= 0 || text.IndexOf('\r') >= 0)
            {
                text = text.Replace("\r\n", "<br />")
                           .Replace("\n", "<br />")
                           .Replace("\r", "<br />")
                           .Replace(@"\\n", "<br />")
                           .Replace(@"\n", "<br />");
            }

            if (text.IndexOf('{') >= 0)
            {
                string nickname = GetNickname(lang, gameId);
                text = text.Replace("{NICKNAME}", nickname);

                text = Regex.Replace(text, @"\{M#(.*?)\}\{F#(.*?)\}", @"{{MC|f=$2|m=$1}}", RegexOptions.IgnoreCase);
                text = Regex.Replace(text, @"\{F#(.*?)\}\{M#(.*?)\}", @"{{MC|f=$1|m=$2}}", RegexOptions.IgnoreCase);

                text = Regex.Replace(text, @"\{RUBY_B#(.*?)\}(.*?)\{RUBY_E#\}", @"{{Rubi|$2|$1}}", RegexOptions.IgnoreCase);
            }

            string cleanG = (gameId.Contains("_") ? gameId.Split('_')[0] : gameId).ToLowerInvariant();
            if (cleanG == "hsr" && text.IndexOf("<u>", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                text = Regex.Replace(text, @"<u>(?!_[^<>]+_</u>)([^<>]+?)</u>", @"{{Extra Effect|$1}}", RegexOptions.IgnoreCase);
            }
            if (cleanG == "genshin" || cleanG == "gi")
            {
                if (text.IndexOf("(Traveler)", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("(Nhà Lữ Hành)", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    text = text.Replace("(Traveler)", "{{Traveler}}")
                               .Replace("(Nhà Lữ Hành)", "{{Traveler}}");
                }
            }

            return text.Trim();
        }

        public bool ProcessAndMerge(string gameId, string enPath, string viPath, string outputPath)
        {
            try
            {
                if (!File.Exists(enPath) || !File.Exists(viPath)) return false;

                var serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = int.MaxValue;

                string enJson = File.ReadAllText(enPath);
                string viJson = File.ReadAllText(viPath);

                var dataEn = serializer.Deserialize<Dictionary<string, object>>(enJson);
                var dataVi = serializer.Deserialize<Dictionary<string, object>>(viJson);

                if (dataEn == null || dataVi == null) return false;

                var mergedData = new Dictionary<string, Dictionary<string, string>>();
                var allKeys = new HashSet<string>(dataEn.Keys);
                foreach (var k in dataVi.Keys) allKeys.Add(k);

                foreach (string key in allKeys)
                {
                    object enItem = dataEn.ContainsKey(key) ? dataEn[key] : null;
                    object viItem = dataVi.ContainsKey(key) ? dataVi[key] : null;

                    if (enItem == null) enItem = viItem;
                    if (viItem == null) viItem = enItem;

                    var outputItem = new Dictionary<string, string>();

                    string enStr = enItem as string;
                    if (enStr != null)
                    {
                        string normEn = NormalizeText(enStr, "en", gameId);
                        string viStr = viItem as string;
                        string normVi = NormalizeText(viStr != null ? viStr : normEn, "vi", gameId);
                        outputItem["name_en"] = normEn;
                        outputItem["name_vi"] = normVi;
                        outputItem["description_en"] = "";
                        outputItem["description_vi"] = "";
                    }
                    else
                    {
                        var enDict = enItem as Dictionary<string, object>;
                        if (enDict != null)
                        {
                            string enName = enDict.ContainsKey("name") && enDict["name"] != null ? enDict["name"].ToString() : "";
                            string enDesc = enDict.ContainsKey("description") && enDict["description"] != null ? enDict["description"].ToString() : "";

                            var viDict = viItem as Dictionary<string, object>;
                            if (viDict == null) viDict = enDict;

                            string viName = viDict.ContainsKey("name") && viDict["name"] != null ? viDict["name"].ToString() : enName;
                            string viDesc = viDict.ContainsKey("description") && viDict["description"] != null ? viDict["description"].ToString() : enDesc;

                            outputItem["name_en"] = NormalizeText(enName, "en", gameId);
                            outputItem["name_vi"] = NormalizeText(viName, "vi", gameId);
                            outputItem["description_en"] = NormalizeText(enDesc, "en", gameId);
                            outputItem["description_vi"] = NormalizeText(viDesc, "vi", gameId);
                        }
                    }

                    mergedData[key] = outputItem;
                }

                string outputJson = serializer.Serialize(mergedData);
                string dir = Path.GetDirectoryName(outputPath);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

                File.WriteAllText(outputPath, outputJson);
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine("FandomConverter ProcessAndMerge Error: " + ex.Message);
                return false;
            }
        }

        private static string GetProxyDomain()
        {
            try
            {
                string current = AppDomain.CurrentDomain.BaseDirectory;
                for (int i = 0; i < 4; i++)
                {
                    string envPath = Path.Combine(current, ".env");
                    if (File.Exists(envPath))
                    {
                        foreach (string line in File.ReadAllLines(envPath))
                        {
                            string trimmed = line.Trim();
                            if (trimmed.StartsWith("#") || !trimmed.Contains("=")) continue;
                            string[] parts = trimmed.Split(new[] { '=' }, 2);
                            if (parts.Length == 2 && parts[0].Trim() == "PROXY_SERVER_DOMAIN")
                            {
                                string val = parts[1].Trim().Trim('"', '\'');
                                if (!string.IsNullOrEmpty(val)) return val;
                            }
                        }
                        break;
                    }
                    DirectoryInfo parent = Directory.GetParent(current);
                    if (parent == null) break;
                    current = parent.FullName;
                }
            }
            catch { }
            return "fandom-proxy.vercel.app";
        }

        public class WikiItemStats
        {
            public int Articles { get; set; }
            public int Users { get; set; }
            public int ActiveUsers { get; set; }
            public int Edits { get; set; }
            public int Images { get; set; }
        }

        public class GameWikiStats
        {
            public string Name { get; set; }
            public WikiItemStats En { get; set; }
            public WikiItemStats Vi { get; set; }
            public double Coverage { get; set; }
            public int GrowthArticles { get; set; }
            public string GrowthBadge { get; set; }
            public List<string> ChartDates { get; set; }
            public List<double> ChartPoints { get; set; }
            public int ChartMaxValue { get; set; }

            public GameWikiStats()
            {
                En = new WikiItemStats();
                Vi = new WikiItemStats();
                ChartDates = new List<string>();
                ChartPoints = new List<double>();
            }
        }

        public static Dictionary<string, GameWikiStats> GetMockFandomStats()
        {
            DateTime baseDate = DateTime.Today.AddDays(-1);
            var dates = new List<string>
            {
                baseDate.AddDays(-4).ToString("dd/MM"),
                baseDate.AddDays(-3).ToString("dd/MM"),
                baseDate.AddDays(-2).ToString("dd/MM"),
                baseDate.AddDays(-1).ToString("dd/MM"),
                baseDate.ToString("dd/MM")
            };
            string yesterdayStr = baseDate.ToString("dd/MM");

            var stats = new Dictionary<string, GameWikiStats>();

            // 1. GENSHIN IMPACT (Số liệu thực tế 5 ngày gần nhất: 06/10 - 10/10)
            stats["genshin"] = new GameWikiStats
            {
                Name = "Genshin Impact",
                En = new WikiItemStats { Articles = 40600, Users = 310000, ActiveUsers = 120, Edits = 850000 },
                Vi = new WikiItemStats { Articles = 18128, Users = 44032144, ActiveUsers = 14, Edits = 139084 },
                Coverage = 44.6,
                GrowthArticles = 33,
                GrowthBadge = string.Format("▲ +33 bài ({0})", yesterdayStr),
                ChartPoints = new List<double> { 33, 23, 46, 20, 33 },
                ChartMaxValue = 50,
                ChartDates = dates
            };

            // 2. HONKAI: STAR RAIL (Số liệu thực tế 5 ngày gần nhất: 06/10 - 10/10)
            stats["hsr"] = new GameWikiStats
            {
                Name = "Honkai: Star Rail",
                En = new WikiItemStats { Articles = 16700, Users = 180000, ActiveUsers = 95, Edits = 420000 },
                Vi = new WikiItemStats { Articles = 7650, Users = 43806908, ActiveUsers = 5, Edits = 64226 },
                Coverage = 45.8,
                GrowthArticles = 0,
                GrowthBadge = string.Format("▲ +0 bài ({0})", yesterdayStr),
                ChartPoints = new List<double> { 0, 0, 0, 0, 0 },
                ChartMaxValue = 10,
                ChartDates = dates
            };

            // 3. ZENLESS ZONE ZERO (Số liệu thực tế 5 ngày gần nhất: 06/10 - 10/10)
            stats["zzz"] = new GameWikiStats
            {
                Name = "Zenless Zone Zero",
                En = new WikiItemStats { Articles = 12700, Users = 95000, ActiveUsers = 70, Edits = 210000 },
                Vi = new WikiItemStats { Articles = 5020, Users = 43968190, ActiveUsers = 4, Edits = 23608 },
                Coverage = 39.5,
                GrowthArticles = 0,
                GrowthBadge = string.Format("▲ +0 bài ({0})", yesterdayStr),
                ChartPoints = new List<double> { 4, 0, 0, 0, 0 },
                ChartMaxValue = 10,
                ChartDates = dates
            };

            return stats;
        }

        public static async Task<Dictionary<string, GameWikiStats>> GetAllFandomStatsAsync(bool forceRefresh = false)
        {
            string todayStr = DateTime.Now.ToString("yyyy-MM-dd");
            string cacheFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "gamedata", "fandom_full_stats_cache.json");

            try
            {
                string cacheDir = Path.GetDirectoryName(cacheFile);
                if (!Directory.Exists(cacheDir)) Directory.CreateDirectory(cacheDir);

                var serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

                // 1. Read from local cache
                if (!forceRefresh && File.Exists(cacheFile))
                {
                    try
                    {
                        string cacheJson = File.ReadAllText(cacheFile);
                        var cacheDict = serializer.Deserialize<Dictionary<string, object>>(cacheJson);
                        if (cacheDict != null && cacheDict.ContainsKey("last_updated") && cacheDict["last_updated"].ToString() == todayStr)
                        {
                            if (cacheDict.ContainsKey("stats"))
                            {
                                var statsObj = cacheDict["stats"] as Dictionary<string, object>;
                                if (statsObj != null)
                                {
                                    var parsed = ParseStatsDictionary(statsObj);
                                    if (parsed.Count > 0) return parsed;
                                }
                            }
                        }
                    }
                    catch { }
                }

                // 2. Query Vercel Aggregated Endpoint
                System.Net.ServicePointManager.SecurityProtocol = System.Net.SecurityProtocolType.Tls12 | System.Net.SecurityProtocolType.Tls11 | System.Net.SecurityProtocolType.Tls;
                using (var client = new System.Net.Http.HttpClient())
                {
                    client.Timeout = TimeSpan.FromSeconds(10);
                    string url = "https://fandom-api-smoky.vercel.app/stats" + (forceRefresh ? "?force=1" : "");
                    var req = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, url);
                    req.Headers.Add("x-ether-auth-token", "434f4684a91c025d273ccf7a0e76810e4f1cb532224587f8724450e94c680cb61fc419f1b51ff998155d865c6f6a7a43d6e45b5e5c7a5ad6663055a7f2de5d4c");
                    req.Headers.Add("x-ether-client", "EtherEditorNative/2.0");
                    req.Headers.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");

                    var resp = await client.SendAsync(req);
                    if (resp.IsSuccessStatusCode)
                    {
                        string json = await resp.Content.ReadAsStringAsync();
                        var root = serializer.Deserialize<Dictionary<string, object>>(json);
                        if (root != null && root.ContainsKey("status") && root["status"].ToString() == "success" && root.ContainsKey("stats"))
                        {
                            var statsObj = root["stats"] as Dictionary<string, object>;
                            if (statsObj != null)
                            {
                                var result = ParseStatsDictionary(statsObj);

                                // Save to cache
                                try
                                {
                                    var cacheData = new Dictionary<string, object>
                                    {
                                        { "last_updated", todayStr },
                                        { "stats", statsObj }
                                    };
                                    File.WriteAllText(cacheFile, serializer.Serialize(cacheData));
                                }
                                catch { }

                                return result;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("GetAllFandomStatsAsync error: " + ex.Message);
            }

            return GetMockFandomStats();
        }

        private static Dictionary<string, GameWikiStats> ParseStatsDictionary(Dictionary<string, object> statsObj)
        {
            var result = new Dictionary<string, GameWikiStats>();
            foreach (var kv in statsObj)
            {
                var gDict = kv.Value as Dictionary<string, object>;
                if (gDict == null) continue;

                var gStat = new GameWikiStats
                {
                    Name = gDict.ContainsKey("name") ? gDict["name"].ToString() : kv.Key
                };

                if (gDict.ContainsKey("en")) gStat.En = ParseWikiItemStats(gDict["en"] as Dictionary<string, object>);
                if (gDict.ContainsKey("vi")) gStat.Vi = ParseWikiItemStats(gDict["vi"] as Dictionary<string, object>);

                if (gDict.ContainsKey("coverage"))
                {
                    double cov = 0;
                    if (double.TryParse(gDict["coverage"].ToString(), out cov)) gStat.Coverage = cov;
                }

                if (gDict.ContainsKey("growth") && gDict["growth"] is Dictionary<string, object>)
                {
                    var growthDict = gDict["growth"] as Dictionary<string, object>;
                    if (growthDict.ContainsKey("articles")) gStat.GrowthArticles = Convert.ToInt32(growthDict["articles"]);
                    if (growthDict.ContainsKey("badge") && growthDict["badge"] != null)
                    {
                        string badge = growthDict["badge"].ToString().Trim();
                        badge = System.Text.RegularExpressions.Regex.Replace(badge, @"0\s+bài(?:\s+viết)?\s+mới", "+0 bài", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                        badge = System.Text.RegularExpressions.Regex.Replace(badge, @"(?<!\+)\b0\s+bài\b", "+0 bài", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                        badge = System.Text.RegularExpressions.Regex.Replace(badge, @"\+0(?!\s*bài)", "+0 bài");
                        if (!badge.StartsWith("▲") && !badge.StartsWith("▼"))
                        {
                            badge = "▲ " + badge.TrimStart();
                        }
                        gStat.GrowthBadge = badge;
                    }
                }

                if (gDict.ContainsKey("chart") && gDict["chart"] is Dictionary<string, object>)
                {
                    var chartDict = gDict["chart"] as Dictionary<string, object>;
                    if (chartDict.ContainsKey("max_value")) gStat.ChartMaxValue = Convert.ToInt32(chartDict["max_value"]);
                    if (chartDict.ContainsKey("dates") && chartDict["dates"] is System.Collections.ArrayList)
                    {
                        var datesList = chartDict["dates"] as System.Collections.ArrayList;
                        foreach (var d in datesList) gStat.ChartDates.Add(d.ToString());
                    }
                    if (chartDict.ContainsKey("points") && chartDict["points"] is System.Collections.ArrayList)
                    {
                        var ptsList = chartDict["points"] as System.Collections.ArrayList;
                        foreach (var p in ptsList) gStat.ChartPoints.Add(Convert.ToDouble(p));

                        // Đảm bảo points hiển thị số bài viết mới của từng ngày (không tích lũy)
                        if (gStat.ChartPoints.Count >= 2)
                        {
                            bool isCumulative = true;
                            for (int i = 1; i < gStat.ChartPoints.Count; i++)
                            {
                                if (gStat.ChartPoints[i] < gStat.ChartPoints[i - 1])
                                {
                                    isCumulative = false;
                                    break;
                                }
                            }

                            if (isCumulative && gStat.ChartPoints[gStat.ChartPoints.Count - 1] > 60 && gStat.GrowthArticles > 0 && gStat.GrowthArticles < gStat.ChartPoints[gStat.ChartPoints.Count - 1])
                            {
                                var dailyPoints = new List<double>();
                                dailyPoints.Add(gStat.ChartPoints[0]);
                                for (int i = 1; i < gStat.ChartPoints.Count; i++)
                                {
                                    double diff = Math.Max(0, gStat.ChartPoints[i] - gStat.ChartPoints[i - 1]);
                                    dailyPoints.Add(diff);
                                }
                                gStat.ChartPoints = dailyPoints;

                                double maxD = 0;
                                foreach (double dp in dailyPoints)
                                {
                                    if (dp > maxD) maxD = dp;
                                }
                                int ceilVal = (int)Math.Ceiling(maxD);
                                int rem = ceilVal % 10;
                                gStat.ChartMaxValue = (rem == 0) ? ceilVal + 10 : ceilVal + (10 - rem);
                            }
                        }
                    }
                }

                result[kv.Key] = gStat;
            }
            return result;
        }

        private static WikiItemStats ParseWikiItemStats(Dictionary<string, object> dict)
        {
            var item = new WikiItemStats();
            if (dict == null) return item;
            if (dict.ContainsKey("articles")) item.Articles = Convert.ToInt32(dict["articles"]);
            if (dict.ContainsKey("users")) item.Users = Convert.ToInt32(dict["users"]);
            if (dict.ContainsKey("activeusers")) item.ActiveUsers = Convert.ToInt32(dict["activeusers"]);
            if (dict.ContainsKey("edits")) item.Edits = Convert.ToInt32(dict["edits"]);
            if (dict.ContainsKey("images")) item.Images = Convert.ToInt32(dict["images"]);
            return item;
        }

        public static async Task<int> GetFandomEditsCountAsync(string domain, string wikiPath = "/")
        {
            try
            {
                using (var client = new System.Net.Http.HttpClient())
                {
                    client.Timeout = TimeSpan.FromSeconds(8);
                    string proxyDomain = GetProxyDomain();
                    string proxyUrl = "https://" + proxyDomain + wikiPath + "api.php?action=query&meta=siteinfo&siprop=statistics&format=json";

                    var request = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, proxyUrl);
                    request.Headers.Add("x-target-host", domain);

                    var response = await client.SendAsync(request);
                    if (response.IsSuccessStatusCode)
                    {
                        string json = await response.Content.ReadAsStringAsync();
                        var serializer = new JavaScriptSerializer();
                        var dict = serializer.Deserialize<Dictionary<string, object>>(json);
                        if (dict != null && dict.ContainsKey("query"))
                        {
                            var query = dict["query"] as Dictionary<string, object>;
                            if (query != null && query.ContainsKey("statistics"))
                            {
                                var stats = query["statistics"] as Dictionary<string, object>;
                                if (stats != null && stats.ContainsKey("edits"))
                                {
                                    return Convert.ToInt32(stats["edits"]);
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("GetFandomEditsCount Error: " + ex.Message);
            }
            return 0;
        }
    }
}
