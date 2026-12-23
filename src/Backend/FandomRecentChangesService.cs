using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace EtherEditorNative.Backend
{
    public class WikiRecentChangeItem
    {
        public string title { get; set; }
        public string user { get; set; }
        public string timestamp { get; set; }
        public string comment { get; set; }
        public long pageid { get; set; }
        public long revid { get; set; }
        public long old_revid { get; set; }

        public string FormattedTime
        {
            get
            {
                if (string.IsNullOrEmpty(timestamp)) return "";
                try
                {
                    DateTime dt;
                    if (DateTime.TryParse(timestamp, out dt))
                    {
                        return dt.ToLocalTime().ToString("dd/MM HH:mm");
                    }
                }
                catch { }
                return timestamp;
            }
        }

        public string SafeComment
        {
            get
            {
                return string.IsNullOrEmpty(comment) ? "Không có tóm tắt chỉnh sửa" : comment;
            }
        }
    }

    public class WikiRecentChangesResult
    {
        public string status { get; set; }
        public string message { get; set; }
        public List<WikiRecentChangeItem> changes { get; set; }

        public WikiRecentChangesResult()
        {
            changes = new List<WikiRecentChangeItem>();
        }
    }

    public class WikiPublishResult
    {
        public bool Success { get; set; }
        public string Message { get; set; }
        public long PageId { get; set; }
        public long NewRevId { get; set; }
        public string Title { get; set; }
    }

    public class FandomRecentChangesService
    {
        private static readonly HttpClient _httpClient;
        public const string VERCEL_RECENTCHANGES_URL = "https://fandom-api-smoky.vercel.app";
        public const string VERCEL_PROXY_URL = "https://fandom-api-smoky.vercel.app/proxy";
        public const string VERCEL_STANDALONE_PROXY_URL = "https://fandom-api-smoky.vercel.app/proxy";
        public const string ETHER_SECRET_AUTH_TOKEN = "434f4684a91c025d273ccf7a0e76810e4f1cb532224587f8724450e94c680cb61fc419f1b51ff998155d865c6f6a7a43d6e45b5e5c7a5ad6663055a7f2de5d4c";

        static FandomRecentChangesService()
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
            var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
                UseCookies = false // Quản lý Cookie thủ công cho các luồng xác thực Bot
            };
            _httpClient = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(15)
            };
            _httpClient.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36 EtherEditor/1.0");
            _httpClient.DefaultRequestHeaders.Add("x-ether-auth-token", ETHER_SECRET_AUTH_TOKEN);
            _httpClient.DefaultRequestHeaders.Add("x-ether-client", "EtherEditorNative/2.0");
        }

        public string GetSubdomain(string game)
        {
            if (string.IsNullOrEmpty(game)) return "honkai-star-rail";
            string key = game.ToLower().Trim();
            if (key == "hsr" || key == "hsr_en" || key.Contains("star rail")) return "honkai-star-rail";
            if (key == "genshin" || key == "genshin_en" || key.Contains("genshin")) return "genshin-impact";
            if (key == "zzz" || key == "zzz_en" || key.Contains("zenless")) return "zenless-zone-zero";
            return key;
        }

        public async Task<WikiRecentChangesResult> FetchRecentChangesAsync(string game, string since = null)
        {
            string cleanGame = (game ?? "hsr").ToLower().Trim();
            if (cleanGame.EndsWith("_en")) cleanGame = cleanGame.Replace("_en", "");

            // 1. First attempt: Query dedicated Vercel RecentChanges API (fandom-recentchanges-api)
            try
            {
                string vercelUrl = string.Format("{0}/?game={1}&limit=10", VERCEL_RECENTCHANGES_URL, Uri.EscapeDataString(cleanGame));
                if (!string.IsNullOrEmpty(since))
                {
                    vercelUrl += "&since=" + Uri.EscapeDataString(since);
                }

                HttpResponseMessage response = await _httpClient.GetAsync(vercelUrl);
                if (response.IsSuccessStatusCode)
                {
                    string json = await response.Content.ReadAsStringAsync();
                    var serializer = new JavaScriptSerializer();
                    var res = serializer.Deserialize<WikiRecentChangesResult>(json);
                    if (res != null && res.status == "success" && res.changes != null && res.changes.Count > 0)
                    {
                        return res;
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("Vercel RecentChanges API attempt failed: " + ex.Message);
            }

            // 2. Fallback attempt 1: Query through Fandom Reverse Proxy (fandom-proxy)
            try
            {
                string subdomain = GetSubdomain(cleanGame);
                string proxyUrl;
                if (!string.IsNullOrEmpty(since))
                {
                    proxyUrl = string.Format(
                        "{0}/vi/api.php?action=query&list=recentchanges&rcstart={1}&rcdir=newer&rclimit=10&rcprop=user|timestamp|title|comment&rcshow=!bot&format=json",
                        VERCEL_PROXY_URL, Uri.EscapeDataString(since));
                }
                else
                {
                    proxyUrl = string.Format(
                        "{0}/vi/api.php?action=query&list=recentchanges&rclimit=10&rcprop=user|timestamp|title|comment&rcshow=!bot&format=json",
                        VERCEL_PROXY_URL);
                }

                var req = new HttpRequestMessage(HttpMethod.Get, proxyUrl);
                req.Headers.Add("x-target-host", subdomain + ".fandom.com");

                HttpResponseMessage response = await _httpClient.SendAsync(req);
                if (response.IsSuccessStatusCode)
                {
                    string json = await response.Content.ReadAsStringAsync();
                    var res = ParseMediaWikiRecentChangesJson(json, since);
                    if (res != null && res.changes != null && res.changes.Count > 0)
                    {
                        return res;
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("Fandom Proxy fallback attempt failed: " + ex.Message);
            }

            // 3. Fallback attempt 2: Directly query Fandom MediaWiki API
            try
            {
                string subdomain = GetSubdomain(cleanGame);
                string fandomUrl;

                if (!string.IsNullOrEmpty(since))
                {
                    fandomUrl = string.Format(
                        "https://{0}.fandom.com/vi/api.php?action=query&list=recentchanges&rcstart={1}&rcdir=newer&rclimit=10&rcprop=user|timestamp|title|comment&rcshow=!bot&format=json",
                        subdomain, Uri.EscapeDataString(since));
                }
                else
                {
                    fandomUrl = string.Format(
                        "https://{0}.fandom.com/vi/api.php?action=query&list=recentchanges&rclimit=10&rcprop=user|timestamp|title|comment&rcshow=!bot&format=json",
                        subdomain);
                }

                HttpResponseMessage response = await _httpClient.GetAsync(fandomUrl);
                if (response.IsSuccessStatusCode)
                {
                    string json = await response.Content.ReadAsStringAsync();
                    return ParseMediaWikiRecentChangesJson(json, since);
                }
            }
            catch (Exception ex)
            {
                return new WikiRecentChangesResult
                {
                    status = "error",
                    message = "Lỗi kết nối Fandom API: " + ex.Message
                };
            }

            return new WikiRecentChangesResult
            {
                status = "error",
                message = "Không lấy được hoạt động gần đây từ máy chủ."
            };
        }

        private WikiRecentChangesResult ParseMediaWikiRecentChangesJson(string json, string since)
        {
            var serializer = new JavaScriptSerializer();
            var dict = serializer.Deserialize<Dictionary<string, object>>(json);

            var result = new WikiRecentChangesResult { status = "success" };
            if (dict != null && dict.ContainsKey("query"))
            {
                var queryDict = dict["query"] as Dictionary<string, object>;
                if (queryDict != null && queryDict.ContainsKey("recentchanges"))
                {
                    var rcList = queryDict["recentchanges"] as System.Collections.ArrayList;
                    if (rcList != null)
                    {
                        foreach (var rcObj in rcList)
                        {
                            var itemDict = rcObj as Dictionary<string, object>;
                            if (itemDict == null) continue;

                            var item = new WikiRecentChangeItem
                            {
                                title = itemDict.ContainsKey("title") ? Convert.ToString(itemDict["title"]) : "",
                                user = itemDict.ContainsKey("user") ? Convert.ToString(itemDict["user"]) : "",
                                timestamp = itemDict.ContainsKey("timestamp") ? Convert.ToString(itemDict["timestamp"]) : "",
                                comment = itemDict.ContainsKey("comment") ? Convert.ToString(itemDict["comment"]) : ""
                            };

                            if (!string.IsNullOrEmpty(since) && item.timestamp == since)
                            {
                                continue;
                            }

                            result.changes.Add(item);
                        }
                    }
                }
            }

            if (!string.IsNullOrEmpty(since))
            {
                result.changes.Reverse();
            }

            return result;
        }

        public async Task<string> FetchWikiEnContentAsync(string game, string title)
        {
            if (string.IsNullOrEmpty(title)) return null;

            string subdomain = GetSubdomain(game);

            // 1. Direct raw wikitext
            try
            {
                string rawUrl = string.Format("https://{0}.fandom.com/index.php?title={1}&action=raw",
                    subdomain, Uri.EscapeDataString(title));

                HttpResponseMessage response = await _httpClient.GetAsync(rawUrl);
                if (response.IsSuccessStatusCode)
                {
                    string content = await response.Content.ReadAsStringAsync();
                    if (!string.IsNullOrEmpty(content) && !content.Contains("<!DOCTYPE html>"))
                    {
                        return content;
                    }
                }
            }
            catch { }

            // 2. Proxy raw wikitext
            try
            {
                string proxyUrl = string.Format("{0}/index.php?title={1}&action=raw",
                    VERCEL_PROXY_URL, Uri.EscapeDataString(title));

                var req = new HttpRequestMessage(HttpMethod.Get, proxyUrl);
                req.Headers.Add("x-target-host", subdomain + ".fandom.com");

                HttpResponseMessage response = await _httpClient.SendAsync(req);
                if (response.IsSuccessStatusCode)
                {
                    string content = await response.Content.ReadAsStringAsync();
                    if (!string.IsNullOrEmpty(content) && !content.Contains("<!DOCTYPE html>"))
                    {
                        return content;
                    }
                }
            }
            catch { }

            // 3. Direct MediaWiki API
            try
            {
                string apiUrl = string.Format("https://{0}.fandom.com/api.php?action=query&prop=revisions&titles={1}&rvslots=*&rvprop=content&format=json",
                    subdomain, Uri.EscapeDataString(title));

                HttpResponseMessage response = await _httpClient.GetAsync(apiUrl);
                if (response.IsSuccessStatusCode)
                {
                    string json = await response.Content.ReadAsStringAsync();
                    string content = ExtractWikitextFromMediaWikiJson(json);
                    if (!string.IsNullOrEmpty(content)) return content;
                }
            }
            catch { }

            // 4. Proxy MediaWiki API fallback
            try
            {
                string proxyApiUrl = string.Format("{0}/api.php?action=query&prop=revisions&titles={1}&rvslots=*&rvprop=content&format=json",
                    VERCEL_PROXY_URL, Uri.EscapeDataString(title));

                var req = new HttpRequestMessage(HttpMethod.Get, proxyApiUrl);
                req.Headers.Add("x-target-host", subdomain + ".fandom.com");

                HttpResponseMessage response = await _httpClient.SendAsync(req);
                if (response.IsSuccessStatusCode)
                {
                    string json = await response.Content.ReadAsStringAsync();
                    string content = ExtractWikitextFromMediaWikiJson(json);
                    if (!string.IsNullOrEmpty(content)) return content;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("FetchWikiEnContent proxy api error: " + ex.Message);
            }

            return null;
        }

        private string ExtractWikitextFromMediaWikiJson(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            try
            {
                var serializer = new JavaScriptSerializer();
                var dict = serializer.Deserialize<Dictionary<string, object>>(json);
                if (dict != null && dict.ContainsKey("query"))
                {
                    var query = dict["query"] as Dictionary<string, object>;
                    if (query != null && query.ContainsKey("pages"))
                    {
                        var pages = query["pages"] as Dictionary<string, object>;
                        if (pages != null)
                        {
                            foreach (var pVal in pages.Values)
                            {
                                var pageObj = pVal as Dictionary<string, object>;
                                if (pageObj == null || pageObj.ContainsKey("missing")) continue;

                                if (pageObj.ContainsKey("revisions"))
                                {
                                    var revList = pageObj["revisions"] as System.Collections.ArrayList;
                                    if (revList != null && revList.Count > 0)
                                    {
                                        var rev = revList[0] as Dictionary<string, object>;
                                        if (rev != null)
                                        {
                                            if (rev.ContainsKey("slots"))
                                            {
                                                var slots = rev["slots"] as Dictionary<string, object>;
                                                if (slots != null && slots.ContainsKey("main"))
                                                {
                                                    var main = slots["main"] as Dictionary<string, object>;
                                                    if (main != null && main.ContainsKey("*"))
                                                    {
                                                        return Convert.ToString(main["*"]);
                                                    }
                                                }
                                            }
                                            if (rev.ContainsKey("*"))
                                            {
                                                return Convert.ToString(rev["*"]);
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        #region BotPassword Publishing & Verification (Based on fandom-proxy)

        public class WikiPageCheckResult
        {
            public bool Exists { get; set; }
            public string BaseTimestamp { get; set; }
            public string StartTimestamp { get; set; }
            public string NormalizedTitle { get; set; }
            public bool CheckFailed { get; set; }
        }

        public async Task<WikiPageCheckResult> CheckWikiViPageExistsAsync(string game, string title)
        {
            var result = new WikiPageCheckResult();
            if (string.IsNullOrWhiteSpace(title)) return result;

            string subdomain = GetSubdomain(game);
            string host = subdomain + ".fandom.com";
            string url = string.Format("{0}/vi/api.php?action=query&prop=revisions&rvprop=timestamp&curtimestamp=1&titles={1}&format=json",
                VERCEL_PROXY_URL, Uri.EscapeDataString(title.Trim()));

            try
            {
                var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.Add("x-target-host", host);
                var res = await _httpClient.SendAsync(req);
                string json = await res.Content.ReadAsStringAsync();
                var serializer = new JavaScriptSerializer();
                var dict = serializer.Deserialize<Dictionary<string, object>>(json);
                if (dict == null)
                {
                    result.CheckFailed = true;
                    return result;
                }

                if (dict.ContainsKey("curtimestamp") && dict["curtimestamp"] != null)
                {
                    result.StartTimestamp = Convert.ToString(dict["curtimestamp"]);
                }

                if (dict.ContainsKey("query"))
                {
                    var q = dict["query"] as Dictionary<string, object>;
                    if (q != null && q.ContainsKey("pages"))
                    {
                        var pages = q["pages"] as Dictionary<string, object>;
                        if (pages != null)
                        {
                            foreach (var kv in pages)
                            {
                                var pageObj = kv.Value as Dictionary<string, object>;
                                if (pageObj == null) continue;
                                if (pageObj.ContainsKey("title") && pageObj["title"] != null)
                                {
                                    result.NormalizedTitle = Convert.ToString(pageObj["title"]);
                                }
                                if (!pageObj.ContainsKey("missing"))
                                {
                                    result.Exists = true;
                                    if (pageObj.ContainsKey("revisions"))
                                    {
                                        var revs = pageObj["revisions"] as System.Collections.ArrayList;
                                        if (revs != null && revs.Count > 0)
                                        {
                                            var rev0 = revs[0] as Dictionary<string, object>;
                                            if (rev0 != null && rev0.ContainsKey("timestamp") && rev0["timestamp"] != null)
                                            {
                                                result.BaseTimestamp = Convert.ToString(rev0["timestamp"]);
                                            }
                                        }
                                    }
                                }
                                break;
                            }
                        }
                    }
                }
            }
            catch
            {
                result.CheckFailed = true;
            }
            return result;
        }

        public async Task<WikiPublishResult> VerifyBotPasswordAsync(string game, string botUser, string botPassword)
        {
            return await PublishWikiViInternalAsync(game, botUser, botPassword, null, null, null, isVerifyOnly: true);
        }

        public async Task<WikiPublishResult> PublishWikiViAsync(string game, string botUser, string botPassword, string title, string content, string summary, string baseTimestamp = null, string startTimestamp = null)
        {
            return await PublishWikiViInternalAsync(game, botUser, botPassword, title, content, summary, isVerifyOnly: false, baseTimestamp: baseTimestamp, startTimestamp: startTimestamp);
        }

        private async Task<WikiPublishResult> PublishWikiViInternalAsync(
            string game, string botUser, string botPassword, string title, string content, string summary, bool isVerifyOnly, string baseTimestamp = null, string startTimestamp = null)
        {
            if (string.IsNullOrEmpty(botUser) || string.IsNullOrEmpty(botPassword))
            {
                return new WikiPublishResult { Success = false, Message = "Chưa nhập tên tài khoản hoặc mật khẩu Bot." };
            }

            if (!isVerifyOnly && string.IsNullOrEmpty(title))
            {
                return new WikiPublishResult { Success = false, Message = "Chưa nhập tiêu đề bài viết cần xuất bản." };
            }

            string subdomain = GetSubdomain(game);
            string host = subdomain + ".fandom.com";
            string baseApiUrl = string.Format("{0}/vi/api.php", VERCEL_PROXY_URL);
            string cookieHeader = "";

            try
            {
                // BƯỚC 1: LẤY LOGIN TOKEN
                string tokenUrl = baseApiUrl + "?action=query&meta=tokens&type=login&format=json";
                var tokenReq = new HttpRequestMessage(HttpMethod.Get, tokenUrl);
                tokenReq.Headers.Add("x-target-host", host);

                var tokenRes = await _httpClient.SendAsync(tokenReq);
                cookieHeader = ExtractAndMergeCookies(cookieHeader, tokenRes);

                string tokenJson = await tokenRes.Content.ReadAsStringAsync();
                var serializer = new JavaScriptSerializer();
                var tokenDict = serializer.Deserialize<Dictionary<string, object>>(tokenJson);

                string loginToken = null;
                if (tokenDict != null && tokenDict.ContainsKey("query"))
                {
                    var q = tokenDict["query"] as Dictionary<string, object>;
                    if (q != null && q.ContainsKey("tokens"))
                    {
                        var t = q["tokens"] as Dictionary<string, object>;
                        if (t != null && t.ContainsKey("logintoken"))
                        {
                            loginToken = Convert.ToString(t["logintoken"]);
                        }
                    }
                }

                if (string.IsNullOrEmpty(loginToken))
                {
                    return new WikiPublishResult { Success = false, Message = "Không thể lấy login token từ máy chủ Fandom." };
                }

                // BƯỚC 2: ĐĂNG NHẬP VỚI BOTPASSWORD
                var loginContent = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    { "action", "login" },
                    { "lgname", botUser.Trim() },
                    { "lgpassword", botPassword.Trim() },
                    { "lgtoken", loginToken },
                    { "format", "json" }
                });

                var loginReq = new HttpRequestMessage(HttpMethod.Post, baseApiUrl) { Content = loginContent };
                loginReq.Headers.Add("x-target-host", host);
                if (!string.IsNullOrEmpty(cookieHeader)) loginReq.Headers.Add("Cookie", cookieHeader);

                var loginRes = await _httpClient.SendAsync(loginReq);
                cookieHeader = ExtractAndMergeCookies(cookieHeader, loginRes);

                string loginJson = await loginRes.Content.ReadAsStringAsync();
                var loginDict = serializer.Deserialize<Dictionary<string, object>>(loginJson);

                string loginResult = null;
                string loginReason = null;
                if (loginDict != null && loginDict.ContainsKey("login"))
                {
                    var l = loginDict["login"] as Dictionary<string, object>;
                    if (l != null)
                    {
                        if (l.ContainsKey("result")) loginResult = Convert.ToString(l["result"]);
                        if (l.ContainsKey("reason")) loginReason = Convert.ToString(l["reason"]);
                    }
                }

                if (!string.Equals(loginResult, "Success", StringComparison.OrdinalIgnoreCase))
                {
                    return new WikiPublishResult
                    {
                        Success = false,
                        Message = string.Format("Đăng nhập Bot thất bại: {0}", loginReason ?? loginResult ?? "Mật khẩu Bot không chính xác")
                    };
                }

                if (isVerifyOnly)
                {
                    return new WikiPublishResult { Success = true, Message = "Xác thực tài khoản BotPassword thành công!" };
                }

                // BƯỚC 3: LẤY CSRF TOKEN ĐỂ ĐĂNG BÀI
                string csrfUrl = baseApiUrl + "?action=query&meta=tokens&type=csrf&format=json";
                var csrfReq = new HttpRequestMessage(HttpMethod.Get, csrfUrl);
                csrfReq.Headers.Add("x-target-host", host);
                if (!string.IsNullOrEmpty(cookieHeader)) csrfReq.Headers.Add("Cookie", cookieHeader);

                var csrfRes = await _httpClient.SendAsync(csrfReq);
                cookieHeader = ExtractAndMergeCookies(cookieHeader, csrfRes);

                string csrfJson = await csrfRes.Content.ReadAsStringAsync();
                var csrfDict = serializer.Deserialize<Dictionary<string, object>>(csrfJson);

                string csrfToken = null;
                if (csrfDict != null && csrfDict.ContainsKey("query"))
                {
                    var q = csrfDict["query"] as Dictionary<string, object>;
                    if (q != null && q.ContainsKey("tokens"))
                    {
                        var t = q["tokens"] as Dictionary<string, object>;
                        if (t != null && t.ContainsKey("csrftoken"))
                        {
                            csrfToken = Convert.ToString(t["csrftoken"]);
                        }
                    }
                }

                if (string.IsNullOrEmpty(csrfToken))
                {
                    return new WikiPublishResult { Success = false, Message = "Không thể lấy CSRF token sau khi đăng nhập." };
                }

                // BƯỚC 4: ĐĂNG BÀI VIẾT (EDIT ACTION)
                var editParams = new Dictionary<string, string>
                {
                    { "action", "edit" },
                    { "title", title.Trim() },
                    { "text", content ?? "" },
                    { "summary", string.IsNullOrEmpty(summary) ? "Xuất bản bởi Ether Editor" : summary },
                    { "token", csrfToken },
                    { "bot", "1" },
                    { "format", "json" }
                };
                if (!string.IsNullOrEmpty(baseTimestamp)) editParams["basetimestamp"] = baseTimestamp;
                if (!string.IsNullOrEmpty(startTimestamp)) editParams["starttimestamp"] = startTimestamp;

                var editContent = new FormUrlEncodedContent(editParams);

                var editReq = new HttpRequestMessage(HttpMethod.Post, baseApiUrl) { Content = editContent };
                editReq.Headers.Add("x-target-host", host);
                if (!string.IsNullOrEmpty(cookieHeader)) editReq.Headers.Add("Cookie", cookieHeader);

                var editRes = await _httpClient.SendAsync(editReq);
                string editJson = await editRes.Content.ReadAsStringAsync();
                var editDict = serializer.Deserialize<Dictionary<string, object>>(editJson);

                if (editDict != null)
                {
                    if (editDict.ContainsKey("error"))
                    {
                        var err = editDict["error"] as Dictionary<string, object>;
                        string code = err != null && err.ContainsKey("code") ? Convert.ToString(err["code"]) : "";
                        string info = err != null && err.ContainsKey("info") ? Convert.ToString(err["info"]) : "Lỗi MediaWiki";
                        if (string.Equals(code, "editconflict", StringComparison.OrdinalIgnoreCase))
                        {
                            return new WikiPublishResult { Success = false, Message = "Xung đột chỉnh sửa: Có người khác vừa cập nhật trang này trên Wiki VI trong lúc bạn thao tác!" };
                        }
                        return new WikiPublishResult { Success = false, Message = "Lỗi xuất bản: " + info };
                    }

                    if (editDict.ContainsKey("edit"))
                    {
                        var ed = editDict["edit"] as Dictionary<string, object>;
                        if (ed != null && ed.ContainsKey("result") && string.Equals(Convert.ToString(ed["result"]), "Success", StringComparison.OrdinalIgnoreCase))
                        {
                            long pid = ed.ContainsKey("pageid") ? Convert.ToInt64(ed["pageid"]) : 0;
                            long nrev = ed.ContainsKey("newrevid") ? Convert.ToInt64(ed["newrevid"]) : 0;
                            string resTitle = ed.ContainsKey("title") ? Convert.ToString(ed["title"]) : title;

                            RecordUserUploadSuccess(game, resTitle, pid, nrev);

                            return new WikiPublishResult
                            {
                                Success = true,
                                Message = "Xuất bản bài viết lên Fandom Wiki thành công!",
                                PageId = pid,
                                NewRevId = nrev,
                                Title = resTitle
                            };
                        }
                    }
                }

                return new WikiPublishResult { Success = false, Message = "Không nhận được phản hồi xác nhận từ máy chủ." };
            }
            catch (Exception ex)
            {
                return new WikiPublishResult { Success = false, Message = "Lỗi kết nối xuất bản: " + ex.Message };
            }
        }

        private string ExtractAndMergeCookies(string currentCookieHeader, HttpResponseMessage response)
        {
            var cookieList = new List<string>();
            if (!string.IsNullOrEmpty(currentCookieHeader))
            {
                cookieList.AddRange(currentCookieHeader.Split(new[] { "; " }, StringSplitOptions.RemoveEmptyEntries));
            }

            IEnumerable<string> setCookies;
            if (response.Headers.TryGetValues("Set-Cookie", out setCookies))
            {
                foreach (var sc in setCookies)
                {
                    string pair = sc.Split(';')[0].Trim();
                    if (!string.IsNullOrEmpty(pair))
                    {
                        string cookieName = pair.Split('=')[0].Trim();
                        cookieList.RemoveAll(c => c.StartsWith(cookieName + "="));
                        cookieList.Add(pair);
                    }
                }
            }

            return string.Join("; ", cookieList);
        }

        private static void RecordUserUploadSuccess(string game, string title, long pageId, long revId)
        {
            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string dir = Path.Combine(baseDir, "user_data");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

                string file = Path.Combine(dir, "user_upload_history.json");
                var serializer = new JavaScriptSerializer();
                var list = new List<Dictionary<string, object>>();

                if (File.Exists(file))
                {
                    try
                    {
                        var existing = serializer.Deserialize<List<Dictionary<string, object>>>(File.ReadAllText(file));
                        if (existing != null) list = existing;
                    }
                    catch { }
                }

                var item = new Dictionary<string, object>();
                item["timestamp"] = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss");
                item["game"] = game ?? "all";
                item["title"] = title ?? "";
                item["pageid"] = pageId;
                item["revid"] = revId;
                list.Add(item);

                File.WriteAllText(file, serializer.Serialize(list));
            }
            catch { }
        }

        #endregion
    }
}
