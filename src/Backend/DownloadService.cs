using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace EtherEditorNative.Backend
{
    public class GameFileConfig
    {
        public string EnSource { get; set; }
        public string ViSource { get; set; }
        public string EnDest { get; set; }
        public string ViDest { get; set; }
        public string MergedPrefix { get; set; }
    }

    public class GameRepoConfig
    {
        public string GameId { get; set; }
        public string RepoUrl { get; set; }
        public string Branch { get; set; }
        public string ApiUrl { get; set; }
        public Dictionary<string, GameFileConfig> Files { get; set; }

        public GameRepoConfig()
        {
            Files = new Dictionary<string, GameFileConfig>();
        }
    }

    public class DownloadService
    {
        private readonly string _projectRoot;
        private readonly string _gameDataDir;
        private readonly DatabaseService _databaseService;
        private static readonly HttpClient _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };

        public Dictionary<string, GameRepoConfig> GamesConfig { get; private set; }

        public DownloadService(string projectRoot, DatabaseService databaseService)
        {
            _projectRoot = projectRoot;
            _gameDataDir = Path.Combine(projectRoot, "gamedata");
            _databaseService = databaseService;
            Directory.CreateDirectory(_gameDataDir);

            InitializeGamesConfig();
        }

        private Dictionary<string, string> ReadVersionsDict()
        {
            try
            {
                string vFile = Path.Combine(_gameDataDir, "versions.json");
                if (File.Exists(vFile))
                {
                    var serializer = new JavaScriptSerializer();
                    return serializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(vFile)) ?? new Dictionary<string, string>();
                }
            }
            catch { }
            return new Dictionary<string, string>();
        }

        private void UpdateVersionsDict(Action<Dictionary<string, string>> mutate)
        {
            try
            {
                string vFile = Path.Combine(_gameDataDir, "versions.json");
                var dict = ReadVersionsDict();
                mutate(dict);
                File.WriteAllText(vFile, new JavaScriptSerializer().Serialize(dict));
            }
            catch { }
        }

        public string GetGameVersion(string gameId, string fallback = "")
        {
            var dict = ReadVersionsDict();
            string ver;
            if (dict.TryGetValue(gameId, out ver) && !string.IsNullOrEmpty(ver))
                return ver;

            if (!string.IsNullOrEmpty(fallback)) return fallback;
            if (gameId == "hsr") return "v3.0";
            if (gameId == "genshin") return "v5.4";
            if (gameId == "zzz") return "v1.5";
            return "v1.0";
        }

        public void SaveGameVersion(string gameId, string version)
        {
            UpdateVersionsDict(dict =>
            {
                dict[gameId] = version;
                // Khi tải thành công bản mới, tự động xóa cờ phát hiện cập nhật
                dict.Remove(gameId + "_detected");
            });
        }

        public string GetDetectedUpdate(string gameId)
        {
            var dict = ReadVersionsDict();
            string ver;
            return dict.TryGetValue(gameId + "_detected", out ver) && !string.IsNullOrEmpty(ver) ? ver : "";
        }

        public void SetDetectedUpdate(string gameId, string version)
        {
            UpdateVersionsDict(dict =>
            {
                dict[gameId + "_detected"] = version;
                dict[gameId + "_last_check"] = DateTime.Today.ToString("yyyy-MM-dd");
            });
        }

        public async Task<string> CheckGitLatestVersionAsync(string gameId)
        {
            if (string.IsNullOrEmpty(gameId) || !GamesConfig.ContainsKey(gameId)) return "";
            var config = GamesConfig[gameId];
            if (string.IsNullOrEmpty(config.ApiUrl)) return "";

            try
            {
                var req = new HttpRequestMessage(HttpMethod.Get, config.ApiUrl);
                req.Headers.Add("User-Agent", "Mozilla/5.0 EtherEditor/2.0");
                var resp = await _httpClient.SendAsync(req);
                if (resp.IsSuccessStatusCode)
                {
                    string json = await resp.Content.ReadAsStringAsync();
                    var serializer = new JavaScriptSerializer();
                    var list = serializer.Deserialize<System.Collections.ArrayList>(json);
                    if (list != null && list.Count > 0)
                    {
                        var first = list[0] as Dictionary<string, object>;
                        if (first != null)
                        {
                            string msg = "";
                            if (first.ContainsKey("title") && first["title"] != null)
                            {
                                msg = first["title"].ToString();
                            }
                            else if (first.ContainsKey("commit"))
                            {
                                var cDict = first["commit"] as Dictionary<string, object>;
                                if (cDict != null && cDict.ContainsKey("message") && cDict["message"] != null)
                                {
                                    msg = cDict["message"].ToString();
                                }
                            }

                            var m = Regex.Match(msg, @"(\d+\.\d+)");
                            if (m.Success)
                            {
                                return "v" + m.Groups[1].Value;
                            }
                        }
                    }
                }
            }
            catch { }
            return "";
        }

        private void InitializeGamesConfig()
        {
            GamesConfig = new Dictionary<string, GameRepoConfig>();

            // 1. GENSHIN IMPACT
            var genshin = new GameRepoConfig
            {
                GameId = "genshin",
                RepoUrl = "https://github.com/DimbreathBot/AnimeGameData.git",
                Branch = "master",
                ApiUrl = "https://api.github.com/repos/DimbreathBot/AnimeGameData/commits?per_page=1"
            };
            genshin.Files["base"] = new GameFileConfig
            {
                EnSource = "TextMap/TextMapEN.json",
                ViSource = "TextMap/TextMapVI.json",
                EnDest = Path.Combine(_gameDataDir, "genshin_en.json"),
                ViDest = Path.Combine(_gameDataDir, "genshin_vi.json"),
                MergedPrefix = "genshin_base"
            };
            genshin.Files["medium"] = new GameFileConfig
            {
                EnSource = "TextMap/TextMap_MediumEN.json",
                ViSource = "TextMap/TextMap_MediumVI.json",
                EnDest = Path.Combine(_gameDataDir, "genshin_medium_en.json"),
                ViDest = Path.Combine(_gameDataDir, "genshin_medium_vi.json"),
                MergedPrefix = "genshin_medium"
            };
            GamesConfig["genshin"] = genshin;

            // 2. HONKAI: STAR RAIL
            var hsr = new GameRepoConfig
            {
                GameId = "hsr",
                RepoUrl = "https://github.com/DimbreathBot/TurnBasedGameData.git",
                Branch = "main",
                ApiUrl = "https://api.github.com/repos/DimbreathBot/TurnBasedGameData/commits?per_page=1"
            };
            hsr.Files["base"] = new GameFileConfig
            {
                EnSource = "TextMap/TextMapEN.json",
                ViSource = "TextMap/TextMapVI.json",
                EnDest = Path.Combine(_gameDataDir, "hsr_en.json"),
                ViDest = Path.Combine(_gameDataDir, "hsr_vi.json"),
                MergedPrefix = "hsr_base"
            };
            hsr.Files["main"] = new GameFileConfig
            {
                EnSource = "TextMap/TextMapMainEN.json",
                ViSource = "TextMap/TextMapMainVI.json",
                EnDest = Path.Combine(_gameDataDir, "hsr_main_en.json"),
                ViDest = Path.Combine(_gameDataDir, "hsr_main_vi.json"),
                MergedPrefix = "hsr_main"
            };
            GamesConfig["hsr"] = hsr;

            // 3. ZENLESS ZONE ZERO
            var zzz = new GameRepoConfig
            {
                GameId = "zzz",
                RepoUrl = "https://git.mero.moe/dimbreath/ZenlessData.git",
                Branch = "master",
                ApiUrl = "https://git.mero.moe/api/v1/repos/dimbreath/ZenlessData/commits?limit=1"
            };
            zzz.Files["base"] = new GameFileConfig
            {
                EnSource = "TextMap/TextMap_ENTemplateTb.json",
                ViSource = "TextMap/TextMap_VITemplateTb.json",
                EnDest = Path.Combine(_gameDataDir, "zzz_en.json"),
                ViDest = Path.Combine(_gameDataDir, "zzz_vi.json"),
                MergedPrefix = "zzz_base"
            };
            zzz.Files["login"] = new GameFileConfig
            {
                EnSource = "TextMap/TextMap_Login_ENTemplateTb.json",
                ViSource = "TextMap/TextMap_Login_VITemplateTb.json",
                EnDest = Path.Combine(_gameDataDir, "zzz_login_en.json"),
                ViDest = Path.Combine(_gameDataDir, "zzz_login_vi.json"),
                MergedPrefix = "zzz_login"
            };
            zzz.Files["overwrite"] = new GameFileConfig
            {
                EnSource = "TextMap/TextMap_ENOverwriteTemplateTb.json",
                ViSource = "TextMap/TextMap_VIOverwriteTemplateTb.json",
                EnDest = Path.Combine(_gameDataDir, "zzz_overwrite_en.json"),
                ViDest = Path.Combine(_gameDataDir, "zzz_overwrite_vi.json"),
                MergedPrefix = "zzz_overwrite"
            };
            GamesConfig["zzz"] = zzz;
        }

        private string GetRawUrl(string repoUrl, string branch, string filePath)
        {
            repoUrl = repoUrl.TrimEnd('/');
            if (repoUrl.EndsWith(".git")) repoUrl = repoUrl.Substring(0, repoUrl.Length - 4);

            if (repoUrl.Contains("gitlab.com"))
                return string.Format("{0}/-/raw/{1}/{2}", repoUrl, branch, filePath);
            else if (repoUrl.Contains("git.mero.moe"))
                return string.Format("{0}/raw/branch/{1}/{2}", repoUrl, branch, filePath);
            else if (repoUrl.Contains("github.com"))
                return string.Format("{0}/{1}/{2}", repoUrl.Replace("https://github.com/", "https://raw.githubusercontent.com/"), branch, filePath);
            
            return string.Format("{0}/raw/{1}/{2}", repoUrl, branch, filePath);
        }

        // --- MAIN DOWNLOAD & IMPORT PIPELINE WITH CANCELLATION SUPPORT ---
        public async Task<bool> DownloadAndImportGameDataAsync(string gameId, Action<double, string, string> progressCallback, CancellationToken cancellationToken = default(CancellationToken))
        {
            if (string.IsNullOrEmpty(gameId) || !GamesConfig.ContainsKey(gameId)) return false;

            var config = GamesConfig[gameId];
            int totalParts = config.Files.Count;
            int totalFilesToDownload = totalParts * 2;
            int currentFileIndex = 0;

            // 1. STAGE 1: MULTI-FILE DOWNLOAD FROM GIT
            foreach (var partPair in config.Files)
            {
                if (cancellationToken.IsCancellationRequested) return false;

                string partKey = partPair.Key;
                var filesConfig = partPair.Value;

                // Download English file
                currentFileIndex++;
                bool dlEn = await DownloadSingleFileAsync(config, filesConfig.EnSource, filesConfig.EnDest, 
                    partKey, "EN", currentFileIndex, totalFilesToDownload, progressCallback, cancellationToken);
                if (!dlEn || cancellationToken.IsCancellationRequested) return false;

                // Download Vietnamese file
                currentFileIndex++;
                bool dlVi = await DownloadSingleFileAsync(config, filesConfig.ViSource, filesConfig.ViDest, 
                    partKey, "VI", currentFileIndex, totalFilesToDownload, progressCallback, cancellationToken);
                if (!dlVi || cancellationToken.IsCancellationRequested) return false;
            }

            if (cancellationToken.IsCancellationRequested) return false;

            // 2. STAGE 2: MERGE MULTI-FILE PARTS INTO MERGED GAME JSON
            if (progressCallback != null) progressCallback(75, "75%", "Đang gộp dữ liệu Anh – Việt...");
            await Task.Delay(150, cancellationToken).ConfigureAwait(false);

            string mergedJsonPath = Path.Combine(_gameDataDir, string.Format("{0}.json", gameId));
            bool mergeSuccess = MergeMultiFileParts(config, mergedJsonPath);
            if (!mergeSuccess || cancellationToken.IsCancellationRequested) return false;

            // 3. STAGE 3: INGEST MERGED DATA INTO SQLITE DATABASE
            if (progressCallback != null) progressCallback(88, "88%", "Đang nạp vào CSDL (bot_data.db)...");
            await Task.Delay(150, cancellationToken).ConfigureAwait(false);

            try
            {
                _databaseService.CreateTables();
                _databaseService.PopulateGamesTable();
                _databaseService.PopulateGameDataFromJson((msg, pct) =>
                {
                    if (progressCallback != null)
                    {
                        double overall = 88 + (pct * 0.11);
                        progressCallback(overall, string.Format("{0}%", (int)overall), msg);
                    }
                }, gameId);
                
                SaveGameVersion(gameId, GetGameVersion(gameId));
                if (File.Exists(mergedJsonPath))
                {
                    try { File.Delete(mergedJsonPath); } catch { }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("Database Ingestion Exception: " + ex.Message);
                return false;
            }

            // 4. STAGE 4: CLEANUP TEMP EN/VI MULTI-FILES TO SAVE DISK SPACE
            CleanUpTempFiles(config);

            if (progressCallback != null) progressCallback(100, "100%", "Hoàn tất và tối ưu CSDL!");
            return true;
        }

        private async Task<bool> DownloadSingleFileAsync(GameRepoConfig config, string sourcePath, string destPath, 
            string partKey, string langKey, int currentFileIndex, int totalFiles, Action<double, string, string> progressCallback, CancellationToken cancellationToken = default(CancellationToken))
        {
            string url = GetRawUrl(config.RepoUrl, config.Branch, sourcePath);
            string tempFile = destPath + ".tmp";

            for (int attempt = 1; attempt <= 2; attempt++)
            {
                bool shouldRetry = false;
                try
                {
                    using (var response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken))
                    {
                        if (!response.IsSuccessStatusCode)
                        {
                            if (attempt < 2 && !cancellationToken.IsCancellationRequested)
                            {
                                shouldRetry = true;
                            }
                            else
                            {
                                return false;
                            }
                        }
                        else
                        {
                            long totalBytes = response.Content.Headers.ContentLength ?? -1;
                            long downloadedBytes = 0;
                            var sw = System.Diagnostics.Stopwatch.StartNew();
                            long lastReportMs = -200;

                            using (var stream = await response.Content.ReadAsStreamAsync())
                            using (var fileStream = new FileStream(tempFile, FileMode.Create, FileAccess.Write, FileShare.None, 8192, true))
                            {
                                byte[] buffer = new byte[65536];
                                int bytesRead;
                                while ((bytesRead = await stream.ReadAsync(buffer, 0, buffer.Length, cancellationToken)) > 0)
                                {
                                    if (cancellationToken.IsCancellationRequested)
                                    {
                                        try { File.Delete(tempFile); } catch { }
                                        return false;
                                    }

                                    await fileStream.WriteAsync(buffer, 0, bytesRead, cancellationToken);
                                    downloadedBytes += bytesRead;

                                    if (progressCallback != null && sw.ElapsedMilliseconds - lastReportMs >= 120)
                                    {
                                        lastReportMs = sw.ElapsedMilliseconds;
                                        double filePct = totalBytes > 0
                                            ? (double)downloadedBytes / totalBytes
                                            : Math.Min(0.95, downloadedBytes / (40.0 * 1024 * 1024));
                                        double overallStagePct = ((currentFileIndex - 1) + filePct) / totalFiles * 72;
                                        double mbDownloaded = (double)downloadedBytes / (1024 * 1024);

                                        string statusMsg = totalBytes > 0
                                            ? string.Format("Đang tải {0} ({1}) [{2}/{3}] — {4:F1} / {5:F1} MB", partKey.ToUpper(), langKey.ToUpper(), currentFileIndex, totalFiles, mbDownloaded, (double)totalBytes / (1024 * 1024))
                                            : string.Format("Đang tải {0} ({1}) [{2}/{3}] — {4:F1} MB", partKey.ToUpper(), langKey.ToUpper(), currentFileIndex, totalFiles, mbDownloaded);
                                        progressCallback(overallStagePct, string.Format("{0}%", (int)overallStagePct), statusMsg);
                                    }
                                }
                            }

                            if (File.Exists(destPath)) File.Delete(destPath);
                            File.Move(tempFile, destPath);

                            CheckAndDecompressGzip(destPath);
                            return true;
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    if (File.Exists(tempFile)) try { File.Delete(tempFile); } catch { }
                    return false;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine("Download Exception: " + ex.Message);
                    if (File.Exists(tempFile)) try { File.Delete(tempFile); } catch { }
                    if (attempt >= 2) return false;
                    shouldRetry = true;
                }

                if (shouldRetry)
                {
                    try { await Task.Delay(800, cancellationToken).ConfigureAwait(false); }
                    catch { return false; }
                }
            }
            return false;
        }

        private void CheckAndDecompressGzip(string filePath)
        {
            try
            {
                if (!File.Exists(filePath)) return;
                byte[] header = new byte[2];
                using (var fs = File.OpenRead(filePath))
                {
                    if (fs.Read(header, 0, 2) < 2) return;
                }

                if (header[0] == 0x1f && header[1] == 0x8b)
                {
                    string decompressedFile = filePath + ".decomp";
                    using (var originalStream = File.OpenRead(filePath))
                    using (var gzipStream = new GZipStream(originalStream, CompressionMode.Decompress))
                    using (var decompressedStream = File.Create(decompressedFile))
                    {
                        gzipStream.CopyTo(decompressedStream);
                    }
                    File.Delete(filePath);
                    File.Move(decompressedFile, filePath);
                }
            }
            catch { }
        }

        private bool MergeMultiFileParts(GameRepoConfig config, string mergedDestPath)
        {
            try
            {
                var serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                var masterDict = new Dictionary<string, Dictionary<string, string>>();

                foreach (var partPair in config.Files)
                {
                    var filesConfig = partPair.Value;
                    if (!File.Exists(filesConfig.EnDest) || !File.Exists(filesConfig.ViDest)) continue;

                    string enContent = File.ReadAllText(filesConfig.EnDest);
                    string viContent = File.ReadAllText(filesConfig.ViDest);

                    var enDict = serializer.Deserialize<Dictionary<string, object>>(enContent);
                    var viDict = serializer.Deserialize<Dictionary<string, object>>(viContent);

                    if (enDict != null)
                    {
                        foreach (var kvp in enDict)
                        {
                            string itemId = kvp.Key;
                            string rawEn = ConvertItemToString(kvp.Value);
                            string rawVi = viDict != null && viDict.ContainsKey(itemId) ? ConvertItemToString(viDict[itemId]) : rawEn;

                            if (!masterDict.ContainsKey(itemId))
                            {
                                masterDict[itemId] = new Dictionary<string, string>
                                {
                                    { "name_en", rawEn },
                                    { "name_vi", rawVi }
                                };
                            }
                        }
                    }
                }

                string mergedJson = serializer.Serialize(masterDict);
                File.WriteAllText(mergedDestPath, mergedJson);
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("Merge Multi-File Exception: " + ex.Message);
                return false;
            }
        }

        private string ConvertItemToString(object obj)
        {
            if (obj == null) return "";
            string s = obj as string;
            if (s != null) return s;

            var dict = obj as Dictionary<string, object>;
            if (dict != null)
            {
                if (dict.ContainsKey("Text") && dict["Text"] != null) return dict["Text"].ToString();
                if (dict.ContainsKey("Name") && dict["Name"] != null) return dict["Name"].ToString();
            }
            return obj.ToString();
        }

        private void CleanUpTempFiles(GameRepoConfig config)
        {
            foreach (var partPair in config.Files)
            {
                try
                {
                    if (File.Exists(partPair.Value.EnDest)) File.Delete(partPair.Value.EnDest);
                    if (File.Exists(partPair.Value.ViDest)) File.Delete(partPair.Value.ViDest);
                }
                catch { }
            }
        }
    }
}
