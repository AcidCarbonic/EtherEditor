using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace EtherEditorNative.Backend
{
    public class ProjectItem
    {
        public string Name { get; set; }
        public string FilePath { get; set; }
        public string GameType { get; set; }
        public string ModifiedTime { get; set; }
    }

    public class SaveFileInfo
    {
        public string FileName { get; set; }
        public string FullPath { get; set; }
        public string Extension { get; set; }
        public string SizeFormatted { get; set; }
        public string ModifiedTime { get; set; }
        public string IconColor { get; set; }
    }

    public class ProjectFileResult
    {
        public string Status { get; set; }
        public string Type { get; set; }
        public string Source { get; set; }
        public string Target { get; set; }
        public string TitleEn { get; set; }
        public string TitleVi { get; set; }
        public string Game { get; set; }
        public string Path { get; set; }
        public string Message { get; set; }
        public Dictionary<string, object> AssistantState { get; set; }
    }

    public class ProjectService
    {
        private readonly string _savesDir;

        public ProjectService(string projectRoot)
        {
            _savesDir = System.IO.Path.Combine(projectRoot, "saves");
            if (!Directory.Exists(_savesDir))
            {
                Directory.CreateDirectory(_savesDir);
            }
        }

        public string GetSavesDirectory()
        {
            return _savesDir;
        }

        public string ResolvePath(string filePath)
        {
            if (string.IsNullOrEmpty(filePath)) return null;
            if (!System.IO.Path.IsPathRooted(filePath) && string.IsNullOrEmpty(System.IO.Path.GetDirectoryName(filePath)))
            {
                return System.IO.Path.Combine(_savesDir, filePath);
            }
            return System.IO.Path.GetFullPath(filePath);
        }

        public ProjectFileResult LoadFile(string filePath)
        {
            string resolvedPath = ResolvePath(filePath);
            if (!File.Exists(resolvedPath))
            {
                return new ProjectFileResult { Status = "error", Message = "File không tồn tại tại: " + resolvedPath };
            }

            try
            {
                string content = File.ReadAllText(resolvedPath);
                var serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = int.MaxValue;

                try
                {
                    var data = serializer.Deserialize<Dictionary<string, object>>(content);
                    if (data != null)
                    {
                        string src = data.ContainsKey("source") && data["source"] != null ? data["source"].ToString() 
                            : (data.ContainsKey("ether_source") && data["ether_source"] != null ? data["ether_source"].ToString() : "");
                        string tgt = data.ContainsKey("target") && data["target"] != null ? data["target"].ToString() 
                            : (data.ContainsKey("ether_target") && data["ether_target"] != null ? data["ether_target"].ToString() : "");
                        string titleEn = data.ContainsKey("title_en") && data["title_en"] != null ? data["title_en"].ToString() : "";
                        string titleVi = data.ContainsKey("title_vi") && data["title_vi"] != null ? data["title_vi"].ToString() : "";
                        string gameId = data.ContainsKey("game") && data["game"] != null ? data["game"].ToString() : "hsr";

                        Dictionary<string, object> assistantState = null;
                        if (data.ContainsKey("assistant_state") && data["assistant_state"] is Dictionary<string, object>)
                        {
                            assistantState = (Dictionary<string, object>)data["assistant_state"];
                        }

                        if (data.ContainsKey("source") || data.ContainsKey("ether_source") || data.ContainsKey("target") || data.ContainsKey("ether_target"))
                        {
                            return new ProjectFileResult
                            {
                                Status = "success",
                                Type = "project",
                                Source = src,
                                Target = tgt,
                                TitleEn = titleEn,
                                TitleVi = titleVi,
                                Game = gameId,
                                Path = resolvedPath,
                                AssistantState = assistantState
                            };
                        }
                    }
                }
                catch { }

                return new ProjectFileResult
                {
                    Status = "success",
                    Type = "text",
                    Source = content,
                    Target = "",
                    Path = resolvedPath
                };
            }
            catch (Exception ex)
            {
                return new ProjectFileResult { Status = "error", Message = ex.Message };
            }
        }

        public ProjectFileResult SaveWorkspace(string filePath, string sourceText, string targetText, string gameId = "hsr", string titleEn = "", string titleVi = "", object assistantState = null)
        {
            string resolvedPath = ResolvePath(filePath);
            if (string.IsNullOrEmpty(System.IO.Path.GetExtension(resolvedPath)))
            {
                resolvedPath += ".json";
            }

            var data = new Dictionary<string, object>
            {
                { "version", 1 },
                { "meta_info", "EtherEditor Project File" },
                { "timestamp", DateTime.Now.ToString("o") },
                { "game", gameId },
                { "title_en", titleEn ?? "" },
                { "title_vi", titleVi ?? "" },
                { "source", sourceText ?? "" },
                { "target", targetText ?? "" }
            };

            if (assistantState != null)
            {
                data["assistant_state"] = assistantState;
            }

            try
            {
                var serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = int.MaxValue;
                string json = serializer.Serialize(data);
                WriteTextAtomic(resolvedPath, json);
                return new ProjectFileResult { Status = "success", Path = resolvedPath };
            }
            catch (Exception ex)
            {
                return new ProjectFileResult { Status = "error", Message = ex.Message };
            }
        }

        internal static void WriteTextAtomic(string targetPath, string content)
        {
            string dir = System.IO.Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            string tempPath = targetPath + ".tmp";
            File.WriteAllText(tempPath, content, System.Text.Encoding.UTF8);
            if (File.Exists(targetPath))
            {
                File.Replace(tempPath, targetPath, null);
            }
            else
            {
                File.Move(tempPath, targetPath);
            }
        }

        public List<SaveFileInfo> ListAllSaveFiles()
        {
            var list = new List<SaveFileInfo>();
            try
            {
                if (Directory.Exists(_savesDir))
                {
                    var dirInfo = new DirectoryInfo(_savesDir);
                    FileInfo[] files = dirInfo.GetFiles("*.*", SearchOption.TopDirectoryOnly);
                    Array.Sort(files, (a, b) => b.LastWriteTime.CompareTo(a.LastWriteTime));
                    foreach (var f in files)
                    {
                        string ext = f.Extension.ToLower();
                        string iconColor = "#38bdf8";
                        if (ext == ".json") iconColor = "#f59e0b";
                        else if (ext == ".mediawiki" || ext == ".wiki") iconColor = "#38bdf8";
                        else if (ext == ".txt") iconColor = "#94a3b8";
                        else if (ext == ".md") iconColor = "#a855f7";

                        string sizeStr = f.Length > 1024 * 1024 
                            ? string.Format("{0:0.0} MB", f.Length / 1048576.0) 
                            : (f.Length > 1024 ? string.Format("{0:0.0} KB", f.Length / 1024.0) : string.Format("{0} B", f.Length));

                        list.Add(new SaveFileInfo
                        {
                            FileName = f.Name,
                            FullPath = f.FullName,
                            Extension = ext,
                            SizeFormatted = sizeStr,
                            ModifiedTime = f.LastWriteTime.ToString("dd/MM/yyyy HH:mm"),
                            IconColor = iconColor
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("ProjectService ListAllSaveFiles Error: " + ex.Message);
            }
            return list;
        }
    }
}
