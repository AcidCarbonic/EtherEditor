using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace EtherEditorNative.Backend
{
    public static class Logger
    {
        private static readonly object _lock = new object();
        private static string _logDirectory;

        static Logger()
        {
            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                _logDirectory = Path.Combine(baseDir, "logs");
                if (!Directory.Exists(_logDirectory))
                {
                    Directory.CreateDirectory(_logDirectory);
                }
            }
            catch
            {
                _logDirectory = AppDomain.CurrentDomain.BaseDirectory;
            }
        }

        public static string GetTodayLogFilePath()
        {
            string fileName = string.Format("ether_log_{0:yyyyMMdd}.txt", DateTime.Now);
            return Path.Combine(_logDirectory, fileName);
        }

        public static void Info(string category, string message)
        {
            WriteLog("INFO", category, message, null);
        }

        public static void Warn(string category, string message)
        {
            WriteLog("WARN", category, message, null);
        }

        public static void Debug(string category, string message)
        {
#if DEBUG
            WriteLog("DEBUG", category, message, null);
#endif
        }

        public static void Error(string category, string message, Exception ex = null)
        {
            WriteLog("ERROR", category, message, ex);
        }

        public static void LogSearch(string source, string gameId, string query, int resultsCount, long elapsedMs = 0)
        {
            string msg = string.Format("[Game: {0}] Query: '{1}' -> Found: {2} item(s) (in {3}ms)", 
                gameId, query, resultsCount, elapsedMs);
            WriteLog("SEARCH", source, msg, null);
        }

        private static void WriteLog(string level, string category, string message, Exception ex)
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendFormat("[{0:yyyy-MM-dd HH:mm:ss.fff}] [{1,-6}] [{2}] {3}", 
                    DateTime.Now, level, category, message);
                sb.AppendLine();

                if (ex != null)
                {
                    sb.AppendLine("  Exception Type: " + ex.GetType().FullName);
                    sb.AppendLine("  Message: " + ex.Message);
                    sb.AppendLine("  StackTrace: " + ex.StackTrace);
                    if (ex.InnerException != null)
                    {
                        sb.AppendLine("  InnerException: " + ex.InnerException.Message);
                        sb.AppendLine("  Inner StackTrace: " + ex.InnerException.StackTrace);
                    }
                }

                string content = sb.ToString();

                lock (_lock)
                {
                    string filePath = GetTodayLogFilePath();
                    File.AppendAllText(filePath, content, Encoding.UTF8);
                }

                System.Diagnostics.Debug.Write(content);
            }
            catch
            {
                // Never crash because of logging failure
            }
        }

        public static void OpenTodayLogFile()
        {
            try
            {
                string path = GetTodayLogFilePath();
                if (File.Exists(path))
                {
                    Process.Start("notepad.exe", path);
                }
                else if (Directory.Exists(_logDirectory))
                {
                    Process.Start("explorer.exe", _logDirectory);
                }
            }
            catch { }
        }
    }
}
