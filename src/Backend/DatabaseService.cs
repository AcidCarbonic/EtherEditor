using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace EtherEditorNative.Backend
{
    public class GameRecord
    {
        public string GameId { get; set; }
        public string FullName { get; set; }
        public string ViDataPath { get; set; }
        public string EnDataPath { get; set; }
        public string MergedDataPath { get; set; }
    }

    public class GameDataRecord
    {
        public string GameId { get; set; }
        public string ItemId { get; set; }
        public string NameEn { get; set; }
        public string NameVi { get; set; }
        public string DescriptionEn { get; set; }
        public string DescriptionVi { get; set; }
    }

    public class PaginatedSearchResult
    {
        public int TotalCount { get; set; }
        public List<GameDataRecord> Items { get; set; }

        public PaginatedSearchResult()
        {
            Items = new List<GameDataRecord>();
        }
    }

    /// <summary>
    /// Pure Native C# SQLite Database Service using Windows built-in winsqlite3.dll
    /// 100% Native, 0% Python dependency, 0 external ODBC drivers required.
    /// </summary>
    public class DatabaseService : IDisposable
    {
        #region Native SQLite P/Invoke (winsqlite3.dll built into Windows 10/11)
        private const string SQLITE_DLL = "winsqlite3.dll";

        private const int SQLITE_OK = 0;
        private const int SQLITE_ROW = 100;
        private const int SQLITE_DONE = 101;
        private const int SQLITE_OPEN_READONLY = 0x00000001;
        private const int SQLITE_OPEN_READWRITE = 0x00000002;
        private const int SQLITE_OPEN_CREATE = 0x00000004;
        private const int SQLITE_UTF8 = 1;

        [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_open_v2", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_open_v2(byte[] filename, out IntPtr db, int flags, IntPtr zVfs);

        [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_prepare_v2", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_prepare_v2(IntPtr db, byte[] zSql, int nByte, out IntPtr ppStmt, IntPtr pzTail);

        [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_step", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_step(IntPtr stmt);

        [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_column_int", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_column_int(IntPtr stmt, int iCol);

        [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_column_text", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr sqlite3_column_text(IntPtr stmt, int iCol);

        [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_column_bytes", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_column_bytes(IntPtr stmt, int iCol);

        [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_bind_text", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_bind_text(IntPtr stmt, int iCol, byte[] zData, int nData, IntPtr xDel);

        [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_bind_int", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_bind_int(IntPtr stmt, int iCol, int iValue);

        [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_finalize", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_finalize(IntPtr stmt);

        [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_reset", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_reset(IntPtr stmt);

        [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_close", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_close(IntPtr db);

        [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_exec", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_exec(IntPtr db, byte[] sql, IntPtr callback, IntPtr arg, out IntPtr errmsg);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void SQLiteCallback(IntPtr context, int argc, IntPtr argv);

        [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_create_function", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_create_function(
            IntPtr db,
            byte[] zFunctionName,
            int nArg,
            int eTextRep,
            IntPtr pApp,
            SQLiteCallback xFunc,
            IntPtr xStep,
            IntPtr xFinal
        );

        [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_value_text", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr sqlite3_value_text(IntPtr val);

        [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_result_int", CallingConvention = CallingConvention.Cdecl)]
        private static extern void sqlite3_result_int(IntPtr ctx, int val);

        [DllImport(SQLITE_DLL, EntryPoint = "sqlite3_result_text", CallingConvention = CallingConvention.Cdecl)]
        private static extern void sqlite3_result_text(IntPtr ctx, byte[] val, int nVal, IntPtr xDel);

        private static readonly IntPtr SQLITE_TRANSIENT = new IntPtr(-1);

        private static int BindText(IntPtr stmt, int index, string text)
        {
            if (text == null) text = "";
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            return sqlite3_bind_text(stmt, index, bytes, bytes.Length, SQLITE_TRANSIENT);
        }

        private static string PtrToStringUtf8(IntPtr ptr)
        {
            if (ptr == IntPtr.Zero) return "";
            int len = 0;
            while (Marshal.ReadByte(ptr, len) != 0) len++;
            byte[] buffer = new byte[len];
            Marshal.Copy(ptr, buffer, 0, len);
            return Encoding.UTF8.GetString(buffer);
        }

        private static string ReadColumnUtf8(IntPtr stmt, int iCol)
        {
            IntPtr ptr = sqlite3_column_text(stmt, iCol);
            if (ptr == IntPtr.Zero) return "";
            int len = sqlite3_column_bytes(stmt, iCol);
            if (len <= 0) return "";
            byte[] buffer = new byte[len];
            Marshal.Copy(ptr, buffer, 0, len);
            return Encoding.UTF8.GetString(buffer);
        }

        private static byte[] Utf8NullTerminated(string s)
        {
            if (s == null) s = "";
            return Encoding.UTF8.GetBytes(s + "\0");
        }

        private static readonly SQLiteCallback HasWordDelegate = HasWordCallback;
        private static readonly SQLiteCallback CleanExactDelegate = CleanExactCallback;

        private static void HasWordCallback(IntPtr context, int argc, IntPtr argv)
        {
            if (argc < 2) { sqlite3_result_int(context, 0); return; }
            IntPtr val0 = Marshal.ReadIntPtr(argv, 0);
            IntPtr val1 = Marshal.ReadIntPtr(argv, IntPtr.Size);
            string text = PtrToStringUtf8(sqlite3_value_text(val0));
            string query = PtrToStringUtf8(sqlite3_value_text(val1));

            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(query))
            {
                sqlite3_result_int(context, 0);
                return;
            }

            try
            {
                // Word boundary matching across Unicode (Vietnamese accents, Japanese, CJK, etc.)
                string pattern = @"(?<![\w\p{L}\p{N}])" + Regex.Escape(query.ToLower()) + @"(?![\w\p{L}\p{N}])";
                bool match = Regex.IsMatch(text.ToLower(), pattern);
                sqlite3_result_int(context, match ? 1 : 0);
            }
            catch
            {
                sqlite3_result_int(context, text.ToLower().Contains(query.ToLower()) ? 1 : 0);
            }
        }

        private static void CleanExactCallback(IntPtr context, int argc, IntPtr argv)
        {
            if (argc < 1) { sqlite3_result_text(context, Utf8NullTerminated(""), 0, SQLITE_TRANSIENT); return; }
            IntPtr val0 = Marshal.ReadIntPtr(argv, 0);
            string text = PtrToStringUtf8(sqlite3_value_text(val0));
            string cleaned = CleanStringForExactMatch(text);
            byte[] bytes = Encoding.UTF8.GetBytes(cleaned);
            sqlite3_result_text(context, bytes, bytes.Length, SQLITE_TRANSIENT);
        }
        #endregion

        private readonly string _projectRoot;
        private readonly string _dbPath;
        private readonly object _dbLock = new object();

        private static string GetAppBaseDirectory()
        {
            try
            {
                string loc = typeof(DatabaseService).Assembly.Location;
                if (!string.IsNullOrEmpty(loc))
                {
                    string dir = Path.GetDirectoryName(loc);
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) return dir;
                }
            }
            catch { }
            return AppDomain.CurrentDomain.BaseDirectory;
        }

        private static string ResolveProjectRoot(string projectRoot)
        {
            string dir = !string.IsNullOrEmpty(projectRoot) ? projectRoot : GetAppBaseDirectory();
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
            return GetAppBaseDirectory();
        }

        public DatabaseService(string projectRoot)
        {
            _projectRoot = ResolveProjectRoot(projectRoot);
            
            // Confine database search strictly within experimental_csharp
            string appDir = GetAppBaseDirectory();
            var candidates = new string[]
            {
                Path.Combine(_projectRoot, "db", "bot_data.db"),
                Path.Combine(_projectRoot, "bot_data.db"),
                Path.Combine(appDir, "db", "bot_data.db"),
                Path.Combine(appDir, "bot_data.db")
            };

            string bestPath = null;
            long maxLen = -1;
            foreach (var c in candidates)
            {
                if (File.Exists(c))
                {
                    try
                    {
                        var fi = new FileInfo(c);
                        if (fi.Length > maxLen)
                        {
                            maxLen = fi.Length;
                            bestPath = fi.FullName;
                        }
                    }
                    catch { }
                }
            }

            _dbPath = bestPath ?? Path.Combine(_projectRoot, "db", "bot_data.db");
        }

        public bool IsDatabaseAvailable()
        {
            return File.Exists(_dbPath);
        }

        public bool HasGameData(string gameId)
        {
            if (string.IsNullOrWhiteSpace(gameId) || !IsDatabaseAvailable()) return false;
            try
            {
                IntPtr db = GetOrCreateReadConnection();
                if (db == IntPtr.Zero) return false;
                IntPtr stmt;
                if (sqlite3_prepare_v2(db, Utf8NullTerminated("SELECT 1 FROM game_data WHERE game_id = ? LIMIT 1"), -1, out stmt, IntPtr.Zero) == SQLITE_OK)
                {
                    BindText(stmt, 1, gameId.Trim().ToLowerInvariant());
                    bool found = sqlite3_step(stmt) == SQLITE_ROW;
                    sqlite3_finalize(stmt);
                    return found;
                }
            }
            catch { }
            return false;
        }

        public static string CleanStringForExactMatch(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace('\xa0', ' ');
            s = Regex.Replace(s, @"[\u200b-\u200f\ufeff]", "");
            return s.Trim().ToLower();
        }

        public List<string> GetSubGameIds(string gameId)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(gameId)) return list;
            string cleanId = (gameId.Contains("_") ? gameId.Split('_')[0] : gameId).ToLowerInvariant().Trim();
            if (cleanId == "gi" || cleanId == "genshin")
            {
                list.Add("genshin");
                list.Add("gi");
            }
            else if (cleanId == "hsr" || cleanId == "starrail")
            {
                list.Add("hsr");
                list.Add("starrail");
            }
            else if (cleanId == "zzz" || cleanId == "zenless")
            {
                list.Add("zzz");
                list.Add("zenless");
            }
            else
            {
                list.Add(cleanId);
            }
            return list;
        }

        private IntPtr _readDb = IntPtr.Zero;

        private static void CheckpointWalAndClose(IntPtr db)
        {
            if (db == IntPtr.Zero) return;
            try
            {
                IntPtr err;
                sqlite3_exec(db, Utf8NullTerminated("PRAGMA wal_checkpoint(TRUNCATE);"), IntPtr.Zero, IntPtr.Zero, out err);
            }
            catch { }
            sqlite3_close(db);
        }

        private IntPtr GetOrCreateReadConnection()
        {
            if (_readDb != IntPtr.Zero) return _readDb;
            _readDb = OpenDbConnection(true);
            return _readDb;
        }

        private void CloseReadConnection()
        {
            if (_readDb != IntPtr.Zero)
            {
                CheckpointWalAndClose(_readDb);
                _readDb = IntPtr.Zero;
            }
        }

        public void Dispose()
        {
            lock (_dbLock)
            {
                CloseReadConnection();
            }
        }

        private IntPtr OpenDbConnection(bool readOnly = true)
        {
            if (!File.Exists(_dbPath) && readOnly)
            {
                Logger.Warn("Database", "Database file not found at: " + _dbPath);
                return IntPtr.Zero;
            }

            if (!readOnly)
            {
                string dir = Path.GetDirectoryName(_dbPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
            }

            IntPtr db;
            int flags = readOnly ? SQLITE_OPEN_READONLY : (SQLITE_OPEN_READWRITE | SQLITE_OPEN_CREATE);
            int rc = sqlite3_open_v2(Utf8NullTerminated(_dbPath), out db, flags, IntPtr.Zero);
            if (rc != SQLITE_OK)
            {
                Logger.Error("Database", string.Format("sqlite3_open_v2 failed with code {0} for path: {1}", rc, _dbPath));
                if (db != IntPtr.Zero) sqlite3_close(db);
                return IntPtr.Zero;
            }

            // Apply high-performance SQLite PRAGMAs (RAM cache, Memory mapped I/O)
            IntPtr err;
            sqlite3_exec(db, Utf8NullTerminated("PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; PRAGMA mmap_size=300000000; PRAGMA cache_size=-64000; PRAGMA temp_store=MEMORY;"), IntPtr.Zero, IntPtr.Zero, out err);

            // Register custom C# functions: has_word
            sqlite3_create_function(db, Utf8NullTerminated("has_word"), 2, SQLITE_UTF8, IntPtr.Zero, HasWordDelegate, IntPtr.Zero, IntPtr.Zero);

            Logger.Info("Database", string.Format("Successfully opened SQLite database: {0} (readOnly={1})", _dbPath, readOnly));
            return db;
        }

        // --- Term Search Variants Generator (Quotes, Wikitext '', ''", Space, <br>) ---
        public static List<string> GetTermSearchVariants(string rawTerm)
        {
            var variants = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            Action<string> addVar = (s) =>
            {
                if (string.IsNullOrWhiteSpace(s)) return;
                string clean = s.Trim();
                if (!seen.Contains(clean))
                {
                    seen.Add(clean);
                    variants.Add(clean);
                }
            };

            if (string.IsNullOrWhiteSpace(rawTerm)) return variants;

            string t = rawTerm.Trim();
            addVar(t);

            // 0a. Quy đổi giá trị số trong {{Color|h|10%|nobold=1}} -> #1[i]% / #1[f1]% để khớp placeholder DB
            if (t.IndexOf("{{Color|", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                List<string> colorTokens, colorPlaceholders;
                ExtractNumericColorTokens(t, out colorTokens, out colorPlaceholders);
                foreach (var cp in colorPlaceholders) addVar(cp);

                // Nếu câu bắt đầu bằng thẻ {{Color|h|(Unremovable)}} (không chứa số), tạo thêm biến thể đã bóc thẻ đầu
                var leadColorMatch = Regex.Match(t, @"^(\{\{Color\|[^}]+\}\})\s+(.+)$", RegexOptions.IgnoreCase | RegexOptions.Singleline);
                if (leadColorMatch.Success && !Regex.IsMatch(leadColorMatch.Groups[1].Value, @"\d"))
                {
                    string rest = leadColorMatch.Groups[2].Value.Trim();
                    addVar(rest);
                    List<string> restTokens, restPlaceholders;
                    ExtractNumericColorTokens(rest, out restTokens, out restPlaceholders);
                    foreach (var rp in restPlaceholders) addVar(rp);
                }
            }

            // 0b. Strip <ref>...</ref> and parenthetical bold/italic notes ('''70%'''), ('''1500% ATK'''), ('''60% Base Chance'''{{verify}})
            if (t.IndexOf("<ref", StringComparison.OrdinalIgnoreCase) >= 0 ||
                t.IndexOf("(''", StringComparison.Ordinal) >= 0)
            {
                string strippedNotes = t;
                if (strippedNotes.IndexOf("<ref", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    strippedNotes = Regex.Replace(strippedNotes, @"<ref\b[^>]*>[\s\S]*?</ref>|<ref\b[^>]*/>", "", RegexOptions.IgnoreCase);
                }
                if (strippedNotes.IndexOf("(''", StringComparison.Ordinal) >= 0)
                {
                    strippedNotes = Regex.Replace(strippedNotes, @"\s*\(\s*'{2,3}[^()]+?'{2,3}[^()]*\)", "");
                }
                strippedNotes = Regex.Replace(strippedNotes, @"\s+([.,;:!?])", "$1");
                strippedNotes = Regex.Replace(strippedNotes, @"\s{2,}", " ").Trim();
                addVar(strippedNotes);
            }

            // 1. Strip wikitext formatting: '' (italic), ''' (bold), ''''' (bold italic), [[links]]
            if (t.Contains("[["))
            {
                // With [[Target|Label]] -> Label (lấy tên hiển thị) & [[Target]] -> Target (bỏ ngoặc)
                string strippedDisplay = Regex.Replace(t, @"\[\[(?:[^|\]\r\n]+\|)?([^\]\r\n]+)\]\]", "$1");
                addVar(strippedDisplay);

                // Also try Target if piped
                string strippedTarget = Regex.Replace(t, @"\[\[([^|\]\r\n]+)(?:\|[^\]\r\n]+)?\]\]", "$1");
                addVar(strippedTarget);
            }

            if (t.StartsWith("[[") && t.EndsWith("]]") && t.Length > 4)
            {
                string inner = t.Substring(2, t.Length - 4).Trim();
                if (inner.Contains("|"))
                {
                    var p = inner.Split(new[] { '|' }, 2);
                    addVar(p[0].Trim());
                    addVar(p[1].Trim());
                }
                else
                {
                    addVar(inner);
                }
            }

            // Handle quotes combined with wikitext marks: ''" -> ", "'' -> ", '''" -> ", "''' -> ", ''“ -> “, etc.
            // Áp dụng bóc tách '' và ''' trên TOÀN BỘ các biến thể hiện có (kể cả sau khi đã gỡ bỏ [[wikilinks]])
            var linkVariants = new List<string>(variants);
            foreach (var item in linkVariants)
            {
                string noWikiQuotes = Regex.Replace(item, @"'{2,5}[""“”]|[""“”]'{2,5}", "\"");
                addVar(noWikiQuotes);

                string noWikiMarks = Regex.Replace(item, @"'{2,}", "");
                addVar(noWikiMarks);

                string noQuotesAndMarks = Regex.Replace(noWikiQuotes, @"'{2,}", "");
                addVar(noQuotesAndMarks);

                // Replace double double quotes "" -> "
                addVar(item.Replace("\"\"", "\""));
                addVar(noWikiQuotes.Replace("\"\"", "\""));
                addVar(noQuotesAndMarks.Replace("\"\"", "\""));

                // Strip section anchor or namespace prefix like "en:"
                if (Regex.IsMatch(item, @"^[a-zA-Z]{2,3}:"))
                {
                    string stripped = Regex.Replace(item, @"^[a-zA-Z]{2,3}:", "").Trim();
                    addVar(stripped);
                    addVar(Regex.Replace(stripped, @"'{2,}", ""));
                }
            }

            // 2. Quote transformations (straight <-> curly)
            var curList = new List<string>(variants);
            foreach (var item in curList)
            {
                // Straight double quotes
                string straightDouble = item.Replace("“", "\"").Replace("”", "\"").Replace("„", "\"").Replace("«", "\"").Replace("»", "\"");
                addVar(straightDouble);

                // Curly double quotes (pair conversion)
                if (item.Contains("\""))
                {
                    var sbCurly = new StringBuilder();
                    bool openQ = true;
                    for (int i = 0; i < item.Length; i++)
                    {
                        if (item[i] == '"')
                        {
                            sbCurly.Append(openQ ? '“' : '”');
                            openQ = !openQ;
                        }
                        else
                        {
                            sbCurly.Append(item[i]);
                        }
                    }
                    addVar(sbCurly.ToString());
                    addVar(item.Replace("\"", "“"));
                    addVar(item.Replace("\"", "”"));
                }

                // Straight & Curly single quotes
                string straightSingle = item.Replace("’", "'").Replace("‘", "'").Replace("ʼ", "'");
                addVar(straightSingle);
                addVar(item.Replace("'", "’"));
                addVar(item.Replace("'", "‘"));

                // Straight both (double + single)
                string straightBoth = straightDouble.Replace("’", "'").Replace("‘", "'").Replace("ʼ", "'");
                addVar(straightBoth);

                // Curly both
                string curlyBoth = item.Replace("\"", "“").Replace("'", "’");
                addVar(curlyBoth);
            }

            // 3. Chuẩn hóa {{Extra Effect|Term|ID}} -> {{Extra Effect|Term}} khi tra cứu
            var eeList = new List<string>(variants);
            foreach (var item in eeList)
            {
                if (item.IndexOf("{{Extra", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    string cur = Regex.Replace(item, @"(\{\{Extra\s+Effect\|[^|{}]+)\|[^{}]+\}\}", "$1}}", RegexOptions.IgnoreCase);
                    addVar(cur);
                }
            }

            // 3. Underscore, space, and HTML tag variations (<br /> vs <br> vs \n)
            var curList2 = new List<string>(variants);
            foreach (var item in curList2)
            {
                if (item.Contains("_")) addVar(item.Replace("_", " "));
                if (item.IndexOf("<br", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    addVar(Regex.Replace(item, @"<br\s*/?>", "<br />", RegexOptions.IgnoreCase));
                    addVar(Regex.Replace(item, @"<br\s*/?>", "<br/>", RegexOptions.IgnoreCase));
                    addVar(Regex.Replace(item, @"<br\s*/?>", "<br>", RegexOptions.IgnoreCase));
                    addVar(Regex.Replace(item, @"<br\s*/?>\s*<br\s*/?>", "<br /><br />", RegexOptions.IgnoreCase));
                    addVar(Regex.Replace(item, @"<br\s*/?>\s*<br\s*/?>", "<br /> <br />", RegexOptions.IgnoreCase));
                    addVar(Regex.Replace(item, @"<br\s*/?>\s*<br\s*/?>", "<br />\n<br />", RegexOptions.IgnoreCase));
                    addVar(Regex.Replace(item, @"<br\s*/?>\s*<br\s*/?>", "<br />\r\n<br />", RegexOptions.IgnoreCase));
                }

                // Layout templates: ({{tt|tap|on mobile}}/{{tt|press|on controller}}/{{tt|click|on keyboard}})
                if (item.IndexOf("{{tt|", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    string layoutPattern = @"\(\{\{tt\|([^|]+)\|on mobile\}\}/\{\{tt\|([^|]+)\|on controller\}\}/\{\{tt\|([^|]+)\|on keyboard\}\}\)";
                    addVar(Regex.Replace(item, layoutPattern, "{LAYOUT_MOBILE#$1}{LAYOUT_CONTROLLER#$2}{LAYOUT_KEYBOARD#$3}", RegexOptions.IgnoreCase));
                    addVar(Regex.Replace(item, layoutPattern, "$1", RegexOptions.IgnoreCase));
                    addVar(Regex.Replace(item, layoutPattern, "$2", RegexOptions.IgnoreCase));
                    addVar(Regex.Replace(item, layoutPattern, "$3", RegexOptions.IgnoreCase));
                    addVar(Regex.Replace(item, @"\{\{tt\|([^|]+)\|[^}]+\}\}", "$1", RegexOptions.IgnoreCase));
                }

                // TextMap layout tokens -> Wikitext templates
                if (item.Contains("{LAYOUT_MOBILE#"))
                {
                    addVar(Regex.Replace(item, @"\{LAYOUT_MOBILE#([^}]+)\}\{LAYOUT_CONTROLLER#([^}]+)\}\{LAYOUT_KEYBOARD#([^}]+)\}", "({{tt|$1|on mobile}}/{{tt|$2|on controller}}/{{tt|$3|on keyboard}})", RegexOptions.IgnoreCase));
                    addVar(Regex.Replace(item, @"\{LAYOUT_MOBILE#([^}]+)\}\{LAYOUT_CONTROLLER#[^}]+\}\{LAYOUT_KEYBOARD#[^}]+\}", "$1", RegexOptions.IgnoreCase));
                }

                // Color template aliases and unwrap
                if (item.IndexOf("{{Color|", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    addVar(Regex.Replace(item, @"\{\{Color\|h\|", "{{Color|highlight|", RegexOptions.IgnoreCase));
                    addVar(Regex.Replace(item, @"\{\{Color\|highlight\|", "{{Color|h|", RegexOptions.IgnoreCase));
                    addVar(Regex.Replace(item, @"\{\{Color\|(?:h|highlight)\|(?:nobold=[01]\|)?([^{}|]+?)(?:\|nobold=[01])?\}\}", "{{Color|highlight|nobold=1|$1}}", RegexOptions.IgnoreCase));
                    addVar(Regex.Replace(item, @"\{\{Color\|(?:h|highlight)\|(?:nobold=[01]\|)?([^{}|]+?)(?:\|nobold=[01])?\}\}", "{{Color|h|$1}}", RegexOptions.IgnoreCase));
                    addVar(Regex.Replace(item, @"\{\{Color\|k\|", "{{Color|keyword|", RegexOptions.IgnoreCase));
                    addVar(Regex.Replace(item, @"\{\{Color\|keyword\|", "{{Color|k|", RegexOptions.IgnoreCase));
                    addVar(Regex.Replace(item, @"\{\{Color\|[^|]+\|(?:nobold=[01]\|)?([^{}|]+)\}\}", "$1", RegexOptions.IgnoreCase));
                }

                // HTML entities / dashes / ellipsis
                if (item.Contains("&mdash;") || item.Contains("—") || item.Contains("&hellip;") || item.Contains("…"))
                {
                    addVar(item.Replace("&mdash;", "—"));
                    addVar(item.Replace("—", "&mdash;"));
                    addVar(item.Replace("&hellip;", "..."));
                    addVar(item.Replace("…", "..."));
                    addVar(item.Replace("...", "&hellip;"));
                    addVar(item.Replace("...", "…"));
                }

                // Interrobang / exclamation / question mark variants (?! <-> !?)
                if (item.Contains("?!") || item.Contains("!?"))
                {
                    addVar(item.Replace("?!", "!?"));
                    addVar(item.Replace("!?", "?!"));
                }

                // Bóc tách chú thích số liệu ngoài lề trong ngoặc đơn: ('''300% ATK'''), ('''2'''), v.v.
                if (item.IndexOf("(") >= 0 && item.IndexOf(")") >= 0)
                {
                    string strippedAnno = Regex.Replace(item, @"\s*\(\s*(?:'{2,5})?\s*(?:\d+[%]?(?:\s+[A-Za-z]+)?|\d+)(?:'{2,5})?(?:\s*,\s*(?:'{2,5})?[^()]*(?:'{2,5})?)*\s*\)", "");
                    strippedAnno = Regex.Replace(strippedAnno, @"[ \t]+", " ").Trim();
                    strippedAnno = Regex.Replace(strippedAnno, @"\s+\.", ".");
                    if (!string.IsNullOrEmpty(strippedAnno) && strippedAnno != item)
                    {
                        addVar(strippedAnno);
                    }
                }
            }

            return variants;
        }

        // --- Adapt Translation Style (Preserves wikitext ''"..."'' quotes or wikitext bold/italic) ---
        public static string AdaptTranslationStyle(string sourceText, string transText)
        {
            if (string.IsNullOrEmpty(sourceText) || string.IsNullOrEmpty(transText)) return transText;

            // Check if source text uses wikitext quotes (e.g. ''"..."'' or '''"..."''' or ''“...”'')
            bool sourceHasQuotesWithMarks = Regex.IsMatch(sourceText, @"'{2,5}[""“”]");
            if (sourceHasQuotesWithMarks)
            {
                string quoteMark = (sourceText.Contains("'''\"") || sourceText.Contains("'''“")) ? "'''" : "''";
                // If transText has quotes, format them with wikitext style ''"..."'' (hoặc '''"..."''')
                if (!transText.Contains("''") && !transText.Contains("'''"))
                {
                    // Case 1: Curly quotes “...”
                    if (transText.Contains("“") || transText.Contains("”"))
                    {
                        transText = transText.Replace("“", quoteMark + "\"").Replace("”", "\"" + quoteMark);
                    }
                    // Case 2: Straight quotes "..."
                    else if (transText.Contains("\""))
                    {
                        var sb = new StringBuilder();
                        bool openQ = true;
                        for (int i = 0; i < transText.Length; i++)
                        {
                            if (transText[i] == '"')
                            {
                                sb.Append(openQ ? (quoteMark + "\"") : ("\"" + quoteMark));
                                openQ = !openQ;
                            }
                            else
                            {
                                sb.Append(transText[i]);
                            }
                        }
                        transText = sb.ToString();
                    }
                }
            }
            else if (sourceText.StartsWith("'''") && sourceText.EndsWith("'''") && !transText.StartsWith("'''"))
            {
                transText = "'''" + transText.Trim() + "'''";
            }
            else if (sourceText.StartsWith("''") && sourceText.EndsWith("''") && !transText.StartsWith("''"))
            {
                transText = "''" + transText.Trim() + "''";
            }

            return transText;
        }

        // --- 1. GetExactMatchGameData ---
        public GameDataRecord GetExactMatchGameData(string gameId, string term, bool allowFallback = true)
        {
            if (!IsDatabaseAvailable() || string.IsNullOrEmpty(term)) return null;

            lock (_dbLock)
            {
                IntPtr db = GetOrCreateReadConnection();
                if (db == IntPtr.Zero) return null;

                try
                {
                    var subIds = GetSubGameIds(gameId);
                    var candidates = GetTermSearchVariants(term);
                    if (candidates.Count == 0) return null;

                    var ph = new List<string>();
                    for (int i = 0; i < candidates.Count; i++) ph.Add("?");
                    string candPh = string.Join(",", ph.ToArray());

                    // Ultra-fast MULTI-INDEX OR search on name_en, name_vi, desc_en, desc_vi
                    string sql;
                    if (subIds.Count > 0)
                    {
                        var gPh = new List<string>();
                        for (int i = 0; i < subIds.Count; i++) gPh.Add("?");
                        string gPhList = string.Join(",", gPh.ToArray());
                        sql = string.Format(@"
                            SELECT item_id, name_en, name_vi, description_en, description_vi, game_id 
                            FROM game_data 
                            WHERE (game_id IN ({0}) AND name_en IN ({1}))
                               OR (game_id IN ({0}) AND name_vi IN ({1}))
                               OR (game_id IN ({0}) AND description_en IN ({1}))
                               OR (game_id IN ({0}) AND description_vi IN ({1}))
                            LIMIT 1", gPhList, candPh);
                    }
                    else
                    {
                        sql = string.Format(@"
                            SELECT item_id, name_en, name_vi, description_en, description_vi, game_id 
                            FROM game_data 
                            WHERE name_en IN ({0}) OR name_vi IN ({0}) OR description_en IN ({0}) OR description_vi IN ({0})
                            LIMIT 1", candPh);
                    }

                    IntPtr stmt;
                    if (sqlite3_prepare_v2(db, Utf8NullTerminated(sql), -1, out stmt, IntPtr.Zero) == SQLITE_OK)
                    {
                        int bindIdx = 1;
                        if (subIds.Count > 0)
                        {
                            for (int branch = 0; branch < 4; branch++)
                            {
                                for (int i = 0; i < subIds.Count; i++) BindText(stmt, bindIdx++, subIds[i]);
                                for (int i = 0; i < candidates.Count; i++) BindText(stmt, bindIdx++, candidates[i]);
                            }
                        }
                        else
                        {
                            for (int branch = 0; branch < 4; branch++)
                            {
                                for (int i = 0; i < candidates.Count; i++) BindText(stmt, bindIdx++, candidates[i]);
                            }
                        }

                        if (sqlite3_step(stmt) == SQLITE_ROW)
                        {
                            var rec = new GameDataRecord
                            {
                                ItemId = ReadColumnUtf8(stmt, 0),
                                NameEn = ReadColumnUtf8(stmt, 1),
                                NameVi = ReadColumnUtf8(stmt, 2),
                                DescriptionEn = ReadColumnUtf8(stmt, 3),
                                DescriptionVi = ReadColumnUtf8(stmt, 4),
                                GameId = ReadColumnUtf8(stmt, 5)
                            };
                            sqlite3_finalize(stmt);
                            return rec;
                        }
                        sqlite3_finalize(stmt);
                    }

                    // Fallback: Nếu không tìm thấy trong game đã chọn (ví dụ text Genshin nhưng UI đang chọn HSR),
                    // thử tra cứu trên toàn bộ cơ sở dữ liệu các game khác (chỉ khi cho phép allowFallback)
                    if (allowFallback && subIds.Count > 0)
                    {
                        var anyGameMatch = GetExactMatchGameData(null, term, false);
                        if (anyGameMatch != null) return anyGameMatch;
                    }
                }
                catch (Exception ex)
                {
                    Logger.Error("Database", "GetExactMatchGameData error for term: " + term, ex);
                }
            }
            return null;
        }

        // --- 1.1 GetTranslationBySourceText ---
        public string GetTranslationBySourceText(string gameId, string sourceText, string direction = "en_to_vi")
        {
            var match = GetExactMatchGameData(gameId, sourceText);
            if (match != null)
            {
                if (direction == "en_to_vi")
                {
                    if (!string.IsNullOrEmpty(match.NameVi)) return match.NameVi;
                    if (!string.IsNullOrEmpty(match.DescriptionVi)) return match.DescriptionVi;
                }
                else
                {
                    if (!string.IsNullOrEmpty(match.NameEn)) return match.NameEn;
                    if (!string.IsNullOrEmpty(match.DescriptionEn)) return match.DescriptionEn;
                }
            }
            return null;
        }

        // --- 1.1b GetDistinctTranslations ---
        public List<string> GetDistinctTranslations(string gameId, string term, int limit = 5)
        {
            var results = new List<string>();
            if (!IsDatabaseAvailable() || string.IsNullOrEmpty(term)) return results;

            lock (_dbLock)
            {
                IntPtr db = GetOrCreateReadConnection();
                if (db == IntPtr.Zero) return results;

                try
                {
                    var subIds = GetSubGameIds(gameId);
                    var rawCandidates = GetTermSearchVariants(term);
                    var candidates = new List<string>();
                    foreach (var c in rawCandidates)
                    {
                        if (!string.IsNullOrWhiteSpace(c))
                        {
                            string lc = c.Trim().ToLowerInvariant();
                            if (!candidates.Contains(lc)) candidates.Add(lc);
                        }
                    }
                    if (candidates.Count == 0) return results;

                    var ph = new List<string>();
                    for (int i = 0; i < candidates.Count; i++) ph.Add("?");
                    string candPh = string.Join(",", ph.ToArray());

                    string sql;
                    if (subIds.Count > 0)
                    {
                        var gPh = new List<string>();
                        for (int i = 0; i < subIds.Count; i++) gPh.Add("?");
                        string gPhList = string.Join(",", gPh.ToArray());
                        sql = string.Format(@"
                            SELECT DISTINCT name_vi 
                            FROM game_data 
                            WHERE game_id IN ({0}) AND LOWER(name_en) IN ({1}) AND name_vi != '' AND name_vi IS NOT NULL
                            LIMIT {2}", gPhList, candPh, limit);
                    }
                    else
                    {
                        sql = string.Format(@"
                            SELECT DISTINCT name_vi 
                            FROM game_data 
                            WHERE LOWER(name_en) IN ({0}) AND name_vi != '' AND name_vi IS NOT NULL
                            LIMIT {1}", candPh, limit);
                    }

                    IntPtr stmt;
                    if (sqlite3_prepare_v2(db, Utf8NullTerminated(sql), -1, out stmt, IntPtr.Zero) == SQLITE_OK)
                    {
                        int bindIdx = 1;
                        if (subIds.Count > 0)
                        {
                            for (int i = 0; i < subIds.Count; i++) BindText(stmt, bindIdx++, subIds[i]);
                            for (int i = 0; i < candidates.Count; i++) BindText(stmt, bindIdx++, candidates[i]);
                        }
                        else
                        {
                            for (int i = 0; i < candidates.Count; i++) BindText(stmt, bindIdx++, candidates[i]);
                        }

                        while (sqlite3_step(stmt) == SQLITE_ROW)
                        {
                            string vi = ReadColumnUtf8(stmt, 0);
                            if (!string.IsNullOrEmpty(vi) && !results.Contains(vi, StringComparer.OrdinalIgnoreCase))
                            {
                                results.Add(vi);
                            }
                        }
                        sqlite3_finalize(stmt);
                    }
                }
                catch (Exception ex)
                {
                    Logger.Error("Database", "GetDistinctTranslations error for term: " + term, ex);
                }
            }

            return results;
        }

        // --- 1.2 GetBulkTranslations ---
        private static string ReattachExtraEffectSuffixes(string sourceText, string translatedText)
        {
            if (string.IsNullOrEmpty(sourceText) || string.IsNullOrEmpty(translatedText)) return translatedText;
            if (sourceText.IndexOf("{{Extra", StringComparison.OrdinalIgnoreCase) < 0 ||
                translatedText.IndexOf("{{Extra", StringComparison.OrdinalIgnoreCase) < 0)
                return translatedText;

            var srcMatches = Regex.Matches(sourceText, @"\{\{Extra\s+Effect\|[^|{}]+(\|[^{}]+)?\}\}", RegexOptions.IgnoreCase);
            if (srcMatches.Count == 0) return translatedText;

            bool anySuffix = false;
            var suffixes = new List<string>(srcMatches.Count);
            foreach (Match m in srcMatches)
            {
                string sfx = m.Groups[1].Success ? m.Groups[1].Value : "";
                if (!string.IsNullOrEmpty(sfx)) anySuffix = true;
                suffixes.Add(sfx);
            }
            if (!anySuffix) return translatedText;

            int idx = 0;
            return Regex.Replace(translatedText, @"\{\{(Extra\s+Effect\|[^|{}]+)(\|[^{}]+)?\}\}", m =>
            {
                string sfx = idx < suffixes.Count ? suffixes[idx] : "";
                idx++;
                if (m.Groups[2].Success || string.IsNullOrEmpty(sfx)) return m.Value;
                return "{{" + m.Groups[1].Value + sfx + "}}";
            }, RegexOptions.IgnoreCase);
        }

        public static void ExtractNumericColorTokens(string text, out List<string> tokens, out List<string> placeholderVariants)
        {
            tokens = new List<string>();
            placeholderVariants = new List<string>();
            if (string.IsNullOrEmpty(text) || text.IndexOf("{{Color|", StringComparison.OrdinalIgnoreCase) < 0)
                return;

            var matches = Regex.Matches(text, @"\{\{Color\|([^}]+)\}\}", RegexOptions.IgnoreCase);
            var numericMatches = new List<Tuple<Match, bool>>();
            foreach (Match m in matches)
            {
                string inner = m.Groups[1].Value;
                var parts = inner.Split('|');
                bool hasNum = false;
                bool hasPct = false;
                for (int i = 1; i < parts.Length; i++)
                {
                    string p = parts[i].Trim();
                    if (p.StartsWith("nobold=", StringComparison.OrdinalIgnoreCase)) continue;
                    if (Regex.IsMatch(p, @"\d"))
                    {
                        hasNum = true;
                        if (p.Contains("%")) hasPct = true;
                        break;
                    }
                }
                if (hasNum)
                {
                    tokens.Add(m.Value);
                    numericMatches.Add(Tuple.Create(m, hasPct));
                }
            }

            if (numericMatches.Count == 0) return;

            foreach (var fmt in new[] { "i", "f1", "f2" })
            {
                var sb = new StringBuilder(text.Length + 32);
                int lastIdx = 0;
                for (int idx = 0; idx < numericMatches.Count; idx++)
                {
                    var m = numericMatches[idx].Item1;
                    bool hasPct = numericMatches[idx].Item2;
                    sb.Append(text, lastIdx, m.Index - lastIdx);
                    sb.Append("{{Color|highlight|nobold=1|#");
                    sb.Append(idx + 1);
                    sb.Append('[');
                    sb.Append(fmt);
                    sb.Append(']');
                    if (hasPct) sb.Append('%');
                    sb.Append("}}");
                    lastIdx = m.Index + m.Length;
                }
                sb.Append(text, lastIdx, text.Length - lastIdx);
                placeholderVariants.Add(sb.ToString());
            }
        }

        public static void SplitTrailingRefTags(string text, out string withoutTrailing, out string trailingRefs)
        {
            withoutTrailing = text ?? "";
            trailingRefs = "";
            if (string.IsNullOrEmpty(text) || text.IndexOf("<ref", StringComparison.OrdinalIgnoreCase) < 0)
                return;

            var matches = Regex.Matches(text, @"<ref\b[^>]*>[\s\S]*?</ref>|<ref\b[^>]*/>", RegexOptions.IgnoreCase);
            if (matches.Count == 0) return;

            int endPos = text.Length;
            while (endPos > 0 && char.IsWhiteSpace(text[endPos - 1])) endPos--;

            int trailingStart = -1;
            for (int i = matches.Count - 1; i >= 0; i--)
            {
                Match m = matches[i];
                int mEnd = m.Index + m.Length;
                if (mEnd > endPos) break;
                string gap = text.Substring(mEnd, endPos - mEnd);
                if (!string.IsNullOrWhiteSpace(gap)) break;

                trailingStart = m.Index;
                endPos = m.Index;
            }

            if (trailingStart >= 0)
            {
                withoutTrailing = text.Substring(0, trailingStart).TrimEnd();
                trailingRefs = text.Substring(trailingStart).Trim();
            }
        }

        public static string ReattachTrailingRefTags(string sourceText, string translatedText)
        {
            if (string.IsNullOrEmpty(sourceText) || string.IsNullOrEmpty(translatedText)) return translatedText;
            string _, trailingRefs;
            SplitTrailingRefTags(sourceText, out _, out trailingRefs);
            if (string.IsNullOrEmpty(trailingRefs) || translatedText.Contains(trailingRefs)) return translatedText;

            return translatedText.TrimEnd() + trailingRefs;
        }

        public static string RestoreColorPlaceholders(string text, IList<string> tokens)
        {
            if (string.IsNullOrEmpty(text) || tokens == null || tokens.Count == 0) return text;
            string res = text;
            for (int idx = 1; idx <= tokens.Count; idx++)
            {
                string tokenVal = tokens[idx - 1];
                if (string.IsNullOrEmpty(tokenVal)) continue;
                string pattern = @"\{\{Color\|(?:h|highlight)\|(?:nobold=[01]\|)?#" + idx + @"(?:\[[^\]]+\])?%?(?:\|nobold=[01])?\}\}|#" + idx + @"(?:\[[^\]]+\])?%?";
                res = Regex.Replace(res, pattern, tokenVal, RegexOptions.IgnoreCase);
            }
            return res;
        }

        private string TranslateStatName(string gameId, string statEn)
        {
            if (string.IsNullOrWhiteSpace(statEn)) return "";
            string key = statEn.Trim();
            string statVi = null;
            try
            {
                var glossary = GlossaryService.Instance.GetGlossary();
                if (glossary != null && glossary.TryGetValue(key, out statVi) && !string.IsNullOrWhiteSpace(statVi))
                {
                    return statVi.Trim();
                }

                // Với số lượng đếm (2 Turns, Max 5 Stacks), DB có "Turn" ("Hiệp{SPACE}") và "Stacks" ("Số Tầng")
                if (key.Equals("Stack", StringComparison.OrdinalIgnoreCase) || key.Equals("Stacks", StringComparison.OrdinalIgnoreCase))
                {
                    return "Tầng";
                }

                statVi = GetTranslationBySourceText(gameId, key, "en_to_vi");
                if (string.IsNullOrWhiteSpace(statVi) && key.EndsWith("s", StringComparison.OrdinalIgnoreCase) && key.Length > 2)
                {
                    statVi = GetTranslationBySourceText(gameId, key.Substring(0, key.Length - 1), "en_to_vi");
                }
            }
            catch { }

            if (!string.IsNullOrWhiteSpace(statVi))
            {
                statVi = statVi.Replace("{SPACE}", "").Trim();
                if (!string.IsNullOrWhiteSpace(statVi)) return statVi;
            }
            return key;
        }

        private string TranslateParentheticalSegment(string gameId, string seg)
        {
            if (string.IsNullOrWhiteSpace(seg)) return "";
            string trimmed = seg.Trim();
            if (Regex.IsMatch(trimmed, @"^\d+(?:[.,]\d+)?%?$")) return trimmed;

            // Dạng "Max 5 Stacks"
            var maxMatch = Regex.Match(trimmed, @"^(Max)\s+(\d+(?:[.,]\d+)?%?)\s+([A-Za-z]+(?:\s+[A-Za-z]+)*)$", RegexOptions.IgnoreCase);
            if (maxMatch.Success)
            {
                string maxVi = TranslateStatName(gameId, maxMatch.Groups[1].Value);
                string numPart = maxMatch.Groups[2].Value.Trim();
                string termVi = TranslateStatName(gameId, maxMatch.Groups[3].Value);
                return string.Format("{0} {1} {2}", maxVi, numPart, termVi);
            }

            // Dạng "ATK +40%", "SPD -20%"
            var statPrefixMatch = Regex.Match(trimmed, @"^([A-Za-z]+(?:\s+[A-Za-z]+)*)\s*([+-]\s*\d+(?:[.,]\d+)?%?)$");
            if (statPrefixMatch.Success)
            {
                string termVi = TranslateStatName(gameId, statPrefixMatch.Groups[1].Value);
                string numPart = Regex.Replace(statPrefixMatch.Groups[2].Value, @"\s+", "");
                return string.Format("{0} {1}", termVi, numPart);
            }

            // Dạng "1500% ATK", "4% Max HP", "2 Turns"
            var statMatch = Regex.Match(trimmed, @"^(\d+(?:[.,]\d+)?%?)\s+([A-Za-z]+(?:\s+[A-Za-z]+)*)$");
            if (statMatch.Success)
            {
                string numPart = statMatch.Groups[1].Value.Trim();
                string termVi = TranslateStatName(gameId, statMatch.Groups[2].Value);
                return string.Format("{0} {1}", numPart, termVi);
            }

            string phraseVi = TranslateStatName(gameId, trimmed);
            return !string.IsNullOrWhiteSpace(phraseVi) ? phraseVi : trimmed;
        }

        public List<Tuple<string, string>> ExtractTranslatedParentheticalNotes(string gameId, string sourceText)
        {
            var notes = new List<Tuple<string, string>>();
            if (string.IsNullOrEmpty(sourceText) || sourceText.IndexOf("(''", StringComparison.Ordinal) < 0)
                return notes;

            string mainText = sourceText.IndexOf("<ref", StringComparison.OrdinalIgnoreCase) >= 0
                ? Regex.Replace(sourceText, @"<ref\b[^>]*>[\s\S]*?</ref>|<ref\b[^>]*/>", "", RegexOptions.IgnoreCase)
                : sourceText;

            var matches = Regex.Matches(mainText, @"\(\s*'{2,3}[^()]+\)");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (Match m in matches)
            {
                string rawParen = m.Value;
                string translatedParen = Regex.Replace(rawParen, @"('{2,3})([^'()]+?)(\1)", innerMatch =>
                {
                    string quote = innerMatch.Groups[1].Value;
                    string inner = innerMatch.Groups[2].Value.Trim();
                    if (string.IsNullOrEmpty(inner)) return innerMatch.Value;

                    string viInner;
                    if (inner.Contains(","))
                    {
                        var segs = inner.Split(',');
                        var viSegs = new List<string>(segs.Length);
                        foreach (var seg in segs)
                        {
                            string tSeg = TranslateParentheticalSegment(gameId, seg);
                            if (!string.IsNullOrEmpty(tSeg)) viSegs.Add(tSeg);
                        }
                        viInner = string.Join(", ", viSegs);
                    }
                    else
                    {
                        viInner = TranslateParentheticalSegment(gameId, inner);
                    }
                    return quote + viInner + quote;
                });

                if (seen.Add(translatedParen))
                {
                    notes.Add(Tuple.Create(translatedParen, translatedParen));
                }
            }
            return notes;
        }

        private string TryMatchPlaceholderTemplate(IntPtr db, string gameId, string rawTerm)
        {
            if (db == IntPtr.Zero || string.IsNullOrWhiteSpace(rawTerm) || rawTerm.Length < 15) return null;
            if (!Regex.IsMatch(rawTerm, @"\d")) return null;

            string norm = rawTerm.Trim();
            norm = Regex.Replace(norm, @"\{\{sic\}\}", "", RegexOptions.IgnoreCase);
            norm = Regex.Replace(norm, @"(\{\{Extra\s+Effect\|[^|{}]+)\|[^{}]+\}\}", "$1}}", RegexOptions.IgnoreCase);
            norm = Regex.Replace(norm, @"<br\s*/?>", "<br />", RegexOptions.IgnoreCase);

            // Tạo mẫu SQL LIKE bằng cách thay các số / {{Color|...}} chứa số bằng %
            string likePattern = Regex.Replace(norm, @"\{\{Color\|[^}]*\d[^}]*\}\}|\d+(?:[.,]\d+)?%?", "%", RegexOptions.IgnoreCase);
            likePattern = Regex.Replace(likePattern, @"%{2,}", "%");

            // Chỉ chạy LIKE nếu có ít nhất 12 ký tự cố định ở đầu để tận dụng tốc độ B-Tree index
            int firstPct = likePattern.IndexOf('%');
            if (firstPct < 12) return null;

            string sql = @"
                SELECT name_en, name_vi, description_en, description_vi
                FROM game_data
                WHERE game_id = ? AND (
                    (name_en LIKE ? AND name_vi != '') OR
                    (description_en LIKE ? AND description_vi != '')
                )
                LIMIT 5;";

            IntPtr stmt;
            if (sqlite3_prepare_v2(db, Utf8NullTerminated(sql), -1, out stmt, IntPtr.Zero) != SQLITE_OK)
                return null;

            try
            {
                BindText(stmt, 1, gameId);
                BindText(stmt, 2, likePattern);
                BindText(stmt, 3, likePattern);

                while (sqlite3_step(stmt) == SQLITE_ROW)
                {
                    string nEn = ReadColumnUtf8(stmt, 0);
                    string nVi = ReadColumnUtf8(stmt, 1);
                    string dEn = ReadColumnUtf8(stmt, 2);
                    string dVi = ReadColumnUtf8(stmt, 3);

                    string mapped = TrySubstitutePlaceholdersFromCandidate(norm, nEn, nVi)
                                 ?? TrySubstitutePlaceholdersFromCandidate(norm, dEn, dVi);
                    if (!string.IsNullOrEmpty(mapped))
                    {
                        return ReattachExtraEffectSuffixes(rawTerm, mapped);
                    }
                }
            }
            finally
            {
                sqlite3_finalize(stmt);
            }

            return null;
        }

        private static string TrySubstitutePlaceholdersFromCandidate(string normInput, string dbEn, string dbVi)
        {
            if (string.IsNullOrEmpty(dbEn) || string.IsNullOrEmpty(dbVi) || !dbEn.Contains("#"))
                return null;

            var phRegex = new Regex(@"\{\{Color\|(?:h|highlight)\|(?:nobold=[01]\|)?(#\d+(?:\[[^\]]+\])?%?)(?:\|nobold=[01])?\}\}|(#\d+(?:\[[^\]]+\])?%?)", RegexOptions.IgnoreCase);
            var phMatches = phRegex.Matches(dbEn);
            if (phMatches.Count == 0) return null;

            var sb = new StringBuilder("^");
            var phKeys = new List<string>(phMatches.Count);
            int last = 0;
            foreach (Match m in phMatches)
            {
                sb.Append(Regex.Escape(dbEn.Substring(last, m.Index - last)));
                bool isColorWrapped = m.Groups[1].Success;
                string key = isColorWrapped ? m.Groups[1].Value : m.Groups[2].Value;
                phKeys.Add(key);
                sb.Append(isColorWrapped ? @"(\{\{Color\|[^}]+\}\}|\d+(?:[.,]\d+)?%?)" : @"(\d+(?:[.,]\d+)?%?)");
                last = m.Index + m.Length;
            }
            sb.Append(Regex.Escape(dbEn.Substring(last)));
            sb.Append("$");

            var inputMatch = Regex.Match(normInput, sb.ToString(), RegexOptions.IgnoreCase);
            if (!inputMatch.Success) return null;

            string res = dbVi;
            for (int i = 0; i < phKeys.Count; i++)
            {
                string key = phKeys[i];
                string val = inputMatch.Groups[i + 1].Value;
                if (val.StartsWith("{{Color|", StringComparison.OrdinalIgnoreCase))
                {
                    string colorPattern = @"\{\{Color\|(?:h|highlight)\|(?:nobold=[01]\|)?" + Regex.Escape(key) + @"(?:\|nobold=[01])?\}\}|" + Regex.Escape(key);
                    res = Regex.Replace(res, colorPattern, val, RegexOptions.IgnoreCase);
                }
                else
                {
                    res = res.Replace(key, val);
                }
            }
            return res;
        }

        public Dictionary<string, string> GetBulkTranslations(string gameId, List<string> terms, string direction = "en_to_vi")
        {
            var resultMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!IsDatabaseAvailable() || terms == null || terms.Count == 0) return resultMap;

            var matchMap = BatchGetExactMatches(gameId, terms);
            foreach (var kvp in matchMap)
            {
                if (kvp.Value != null)
                {
                    if (direction == "en_to_vi")
                    {
                        bool matchedDesc = !string.IsNullOrEmpty(kvp.Value.DescriptionEn)
                            && (string.Equals(kvp.Value.DescriptionEn, kvp.Key, StringComparison.OrdinalIgnoreCase)
                                || (!string.IsNullOrEmpty(kvp.Value.NameEn) && !string.Equals(kvp.Value.NameEn, kvp.Key, StringComparison.OrdinalIgnoreCase)));
                        string vi = matchedDesc && !string.IsNullOrEmpty(kvp.Value.DescriptionVi)
                            ? kvp.Value.DescriptionVi
                            : (!string.IsNullOrEmpty(kvp.Value.NameVi) ? kvp.Value.NameVi : kvp.Value.DescriptionVi);
                        if (!string.IsNullOrEmpty(vi))
                        {
                            vi = ReattachExtraEffectSuffixes(kvp.Key, vi);
                            List<string> colorTokens, _;
                            ExtractNumericColorTokens(kvp.Key, out colorTokens, out _);
                            if (colorTokens.Count > 0)
                            {
                                vi = RestoreColorPlaceholders(vi, colorTokens);
                            }
                            var leadColorMatch = Regex.Match(kvp.Key, @"^(\{\{Color\|[^}]+\}\})\s+", RegexOptions.IgnoreCase);
                            if (leadColorMatch.Success && !Regex.IsMatch(leadColorMatch.Groups[1].Value, @"\d"))
                            {
                                string leadTag = leadColorMatch.Groups[1].Value.Trim();
                                if (!vi.TrimStart().StartsWith(leadTag, StringComparison.OrdinalIgnoreCase))
                                {
                                    vi = leadTag + " " + vi.TrimStart();
                                }
                            }
                            vi = ReattachTrailingRefTags(kvp.Key, vi);
                            resultMap[kvp.Key] = vi;
                        }
                    }
                    else
                    {
                        bool matchedDesc = !string.IsNullOrEmpty(kvp.Value.DescriptionVi)
                            && (string.Equals(kvp.Value.DescriptionVi, kvp.Key, StringComparison.OrdinalIgnoreCase)
                                || (!string.IsNullOrEmpty(kvp.Value.NameVi) && !string.Equals(kvp.Value.NameVi, kvp.Key, StringComparison.OrdinalIgnoreCase)));
                        string en = matchedDesc && !string.IsNullOrEmpty(kvp.Value.DescriptionEn)
                            ? kvp.Value.DescriptionEn
                            : (!string.IsNullOrEmpty(kvp.Value.NameEn) ? kvp.Value.NameEn : kvp.Value.DescriptionEn);
                        if (!string.IsNullOrEmpty(en)) resultMap[kvp.Key] = en;
                    }
                }
            }

            if (direction == "en_to_vi")
            {
                lock (_dbLock)
                {
                    IntPtr db = GetOrCreateReadConnection();
                    if (db != IntPtr.Zero)
                    {
                        string cleanGame = gameId == "gi" ? "genshin" : gameId;
                        foreach (var term in terms)
                        {
                            if (string.IsNullOrWhiteSpace(term) || resultMap.ContainsKey(term)) continue;
                            string mapped = TryMatchPlaceholderTemplate(db, cleanGame, term);
                            if (!string.IsNullOrEmpty(mapped))
                            {
                                resultMap[term] = mapped;
                            }
                        }
                    }
                }
            }

            return resultMap;
        }

        // --- 2. BatchGetExactMatches ---
        public Dictionary<string, GameDataRecord> BatchGetExactMatches(string gameId, List<string> terms)
        {
            var map = new Dictionary<string, GameDataRecord>(StringComparer.OrdinalIgnoreCase);
            if (!IsDatabaseAvailable() || terms == null || terms.Count == 0) return map;

            lock (_dbLock)
            {
                IntPtr db = GetOrCreateReadConnection();
                if (db == IntPtr.Zero) return map;

                try
                {
                    // Map candidate variant -> List of original requested terms
                    var candToOrigMap = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                    foreach (var orig in terms)
                    {
                        if (string.IsNullOrWhiteSpace(orig)) continue;
                        var variants = GetTermSearchVariants(orig);
                        foreach (var v in variants)
                        {
                            if (!candToOrigMap.ContainsKey(v)) candToOrigMap[v] = new List<string>();
                            if (!candToOrigMap[v].Contains(orig)) candToOrigMap[v].Add(orig);
                        }
                    }

                    if (candToOrigMap.Count == 0) return map;

                    var subIds = GetSubGameIds(gameId);
                    var allCandKeys = new List<string>(candToOrigMap.Keys);

                    // Batch in chunks of 100 to keep query fast and within SQLite parameter limit (100 * 4 = 400 bindings)
                    int chunkSize = 100;
                    for (int chunkStart = 0; chunkStart < allCandKeys.Count; chunkStart += chunkSize)
                    {
                        var chunk = allCandKeys.GetRange(chunkStart, Math.Min(chunkSize, allCandKeys.Count - chunkStart));
                        var placeholders = new List<string>();
                        for (int i = 0; i < chunk.Count; i++) placeholders.Add("?");
                        string phStr = string.Join(",", placeholders.ToArray());

                        string sql;
                        if (subIds.Count > 0)
                        {
                            var gamePh = new List<string>();
                            for (int i = 0; i < subIds.Count; i++) gamePh.Add("?");
                            string gPhList = string.Join(",", gamePh.ToArray());
                            sql = string.Format(@"
                                SELECT item_id, name_en, name_vi, description_en, description_vi, game_id 
                                FROM game_data 
                                WHERE (game_id IN ({0}) AND name_en IN ({1}))
                                   OR (game_id IN ({0}) AND name_vi IN ({1}))
                                   OR (game_id IN ({0}) AND description_en IN ({1}))
                                   OR (game_id IN ({0}) AND description_vi IN ({1}))",
                                gPhList, phStr);
                        }
                        else
                        {
                            sql = string.Format(@"
                                SELECT item_id, name_en, name_vi, description_en, description_vi, game_id 
                                FROM game_data 
                                WHERE name_en IN ({0}) OR name_vi IN ({0}) OR description_en IN ({0}) OR description_vi IN ({0})", phStr);
                        }

                        IntPtr stmt;
                        if (sqlite3_prepare_v2(db, Utf8NullTerminated(sql), -1, out stmt, IntPtr.Zero) == SQLITE_OK)
                        {
                            int bindIdx = 1;
                            if (subIds.Count > 0)
                            {
                                for (int branch = 0; branch < 4; branch++)
                                {
                                    for (int i = 0; i < subIds.Count; i++) BindText(stmt, bindIdx++, subIds[i]);
                                    for (int i = 0; i < chunk.Count; i++) BindText(stmt, bindIdx++, chunk[i]);
                                }
                            }
                            else
                            {
                                for (int branch = 0; branch < 4; branch++)
                                {
                                    for (int i = 0; i < chunk.Count; i++) BindText(stmt, bindIdx++, chunk[i]);
                                }
                            }

                            while (sqlite3_step(stmt) == SQLITE_ROW)
                            {
                                var rec = new GameDataRecord
                                {
                                    ItemId = ReadColumnUtf8(stmt, 0),
                                    NameEn = ReadColumnUtf8(stmt, 1),
                                    NameVi = ReadColumnUtf8(stmt, 2),
                                    DescriptionEn = ReadColumnUtf8(stmt, 3),
                                    DescriptionVi = ReadColumnUtf8(stmt, 4),
                                    GameId = ReadColumnUtf8(stmt, 5)
                                };

                                Action<string> mapRec = (keyVal) =>
                                {
                                    if (!string.IsNullOrEmpty(keyVal) && candToOrigMap.ContainsKey(keyVal))
                                    {
                                        foreach (var orig in candToOrigMap[keyVal])
                                        {
                                            if (!map.ContainsKey(orig)) map[orig] = rec;
                                        }
                                    }
                                };

                                mapRec(rec.NameEn);
                                mapRec(rec.NameVi);
                                mapRec(rec.DescriptionEn);
                                mapRec(rec.DescriptionVi);
                            }
                            sqlite3_finalize(stmt);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Logger.Error("Database", "BatchGetExactMatches error", ex);
                }
            }

            return map;
        }

        // --- 3. GetGlossaryByGame ---
        public Dictionary<string, string> GetGlossaryByGame(string gameId)
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!IsDatabaseAvailable()) return dict;

            lock (_dbLock)
            {
                IntPtr db = GetOrCreateReadConnection();
                if (db == IntPtr.Zero) return dict;

                try
                {
                    var subIds = GetSubGameIds(gameId);
                    string sql;
                    if (subIds.Count > 0)
                    {
                        var ph = new List<string>();
                        for (int i = 0; i < subIds.Count; i++) ph.Add("?");
                        sql = string.Format(@"
                            SELECT name_en, name_vi 
                            FROM game_data 
                            WHERE game_id IN ({0}) AND name_en != '' AND name_vi != '' AND name_en IS NOT NULL AND name_vi IS NOT NULL",
                            string.Join(",", ph.ToArray()));
                    }
                    else
                    {
                        sql = @"
                            SELECT name_en, name_vi 
                            FROM game_data 
                            WHERE name_en != '' AND name_vi != '' AND name_en IS NOT NULL AND name_vi IS NOT NULL";
                    }

                    IntPtr stmt;
                    if (sqlite3_prepare_v2(db, Utf8NullTerminated(sql), -1, out stmt, IntPtr.Zero) == SQLITE_OK)
                    {
                        int bindIdx = 1;
                        if (subIds.Count > 0)
                        {
                            for (int i = 0; i < subIds.Count; i++)
                            {
                                BindText(stmt, bindIdx++, subIds[i]);
                            }
                        }

                        while (sqlite3_step(stmt) == SQLITE_ROW)
                        {
                            string en = ReadColumnUtf8(stmt, 0).Trim();
                            string vi = ReadColumnUtf8(stmt, 1).Trim();
                            if (!string.IsNullOrEmpty(en) && !string.IsNullOrEmpty(vi) && !dict.ContainsKey(en))
                            {
                                dict[en] = vi;
                            }
                        }
                        sqlite3_finalize(stmt);
                    }
                }
                catch (Exception ex)
                {
                    Logger.Error("Database", "GetGlossaryByGame error", ex);
                }
            }

            return dict;
        }

        // --- 4. SearchTerms (Autocomplete/Live search) ---
        public List<GameDataRecord> SearchTerms(string gameId, string query, int limit = 50)
        {
            var list = new List<GameDataRecord>();
            if (!IsDatabaseAvailable() || string.IsNullOrEmpty(query)) return list;

            lock (_dbLock)
            {
                IntPtr db = GetOrCreateReadConnection();
                if (db == IntPtr.Zero) return list;

                try
                {
                    string q = query.Trim();
                    string likePattern = "%" + q.ToLower() + "%";
                    var subIds = GetSubGameIds(gameId);

                    string sql;
                    if (subIds.Count > 0)
                    {
                        var ph = new List<string>();
                        for (int i = 0; i < subIds.Count; i++) ph.Add("?");
                        sql = string.Format(@"
                            SELECT item_id, name_en, name_vi, description_en, description_vi, game_id 
                            FROM game_data 
                            WHERE game_id IN ({0}) AND (name_en LIKE ? OR name_vi LIKE ?)
                            LIMIT ?", string.Join(",", ph.ToArray()));
                    }
                    else
                    {
                        sql = @"
                            SELECT item_id, name_en, name_vi, description_en, description_vi, game_id 
                            FROM game_data 
                            WHERE name_en LIKE ? OR name_vi LIKE ?
                            LIMIT ?";
                    }

                    IntPtr stmt;
                    if (sqlite3_prepare_v2(db, Utf8NullTerminated(sql), -1, out stmt, IntPtr.Zero) == SQLITE_OK)
                    {
                        int bindIdx = 1;
                        if (subIds.Count > 0)
                        {
                            for (int i = 0; i < subIds.Count; i++)
                            {
                                BindText(stmt, bindIdx++, subIds[i]);
                            }
                        }
                        BindText(stmt, bindIdx++, likePattern);
                        BindText(stmt, bindIdx++, likePattern);
                        sqlite3_bind_int(stmt, bindIdx++, limit);

                        while (sqlite3_step(stmt) == SQLITE_ROW)
                        {
                            list.Add(new GameDataRecord
                            {
                                ItemId = ReadColumnUtf8(stmt, 0),
                                NameEn = ReadColumnUtf8(stmt, 1),
                                NameVi = ReadColumnUtf8(stmt, 2),
                                DescriptionEn = ReadColumnUtf8(stmt, 3),
                                DescriptionVi = ReadColumnUtf8(stmt, 4),
                                GameId = ReadColumnUtf8(stmt, 5)
                            });
                        }
                        sqlite3_finalize(stmt);
                    }
                }
                catch (Exception ex)
                {
                    Logger.Error("Database", "SearchTerms error for query: " + query, ex);
                }
            }
            return list;
        }

        public static string StripWikilinksForSearch(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            return Regex.Replace(text, @"\[\[(?:[^|\]\r\n]+\|)?([^\]\r\n]+)\]\]", "$1");
        }

        // --- 5. SearchGameDataPaginated (Fast native LIKE search + exact match ranking) ---
        public PaginatedSearchResult SearchGameDataPaginated(string gameId, string query, string searchIn = "All", bool caseSensitive = false, int page = 1, int pageSize = 20)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var result = new PaginatedSearchResult();
            if (!IsDatabaseAvailable())
            {
                Logger.Warn("DatabaseService", "Search skipped: Database file not found at " + _dbPath);
                return result;
            }

            lock (_dbLock)
            {
                IntPtr db = GetOrCreateReadConnection();
                if (db == IntPtr.Zero)
                {
                    Logger.Warn("DatabaseService", "Search skipped: Unable to open database read connection.");
                    return result;
                }

                try
                {
                    int offset = Math.Max(0, (page - 1) * pageSize);
                    string q = (query != null ? query.Trim() : "");
                    q = StripWikilinksForSearch(q);
                    if (Regex.IsMatch(q, @"^[a-zA-Z]{2,3}:"))
                    {
                        q = Regex.Replace(q, @"^[a-zA-Z]{2,3}:", "").Trim();
                    }
                    // Strip wikitext quotes & markers
                    q = Regex.Replace(q, @"'{2,5}[""“”]|[""“”]'{2,5}", "\"");
                    q = Regex.Replace(q, @"'{2,}", "");
                    q = q.Replace("“", "\"").Replace("”", "\"");

                    // ponytail: Chuan hoa truy van Wiki chua template {{Color|...}} hoac dai so ti le %-X% thanh wildcard % de khop placeholder #1[i]%
                    if (q.Contains("{{") || Regex.IsMatch(q, @"\d+(?:\.\d+)?%\s*[-–—~]\s*\d+(?:\.\d+)?%"))
                    {
                        string wildcarded = Regex.Replace(q, @"\{\{[^}]*\}\}", "%");
                        wildcarded = Regex.Replace(wildcarded, @"\d+(?:\.\d+)?%\s*[-–—~]\s*\d+(?:\.\d+)?%", "%");
                        wildcarded = Regex.Replace(wildcarded, @"%+", "%");
                        if (wildcarded.Trim('%', ' ').Length > 3)
                        {
                            q = wildcarded;
                        }
                    }

                    string searchPattern = caseSensitive ? q : q.ToLower();
                    string likePattern = "%" + searchPattern + "%";
                    string altPattern = null;
                    if (searchPattern.Contains("?!")) altPattern = "%" + searchPattern.Replace("?!", "!?") + "%";
                    else if (searchPattern.Contains("!?")) altPattern = "%" + searchPattern.Replace("!?", "?!") + "%";

                    bool isAllGames = string.IsNullOrEmpty(gameId) || gameId.Equals("all", StringComparison.OrdinalIgnoreCase) || gameId.StartsWith("Tất cả", StringComparison.OrdinalIgnoreCase);

                    var subIds = isAllGames ? new List<string>() : GetSubGameIds(gameId);

                    var whereClauses = new List<string>();
                    var boundStrings = new List<string>();

                    if (!isAllGames && subIds.Count > 0)
                    {
                        var ph = new List<string>();
                        for (int i = 0; i < subIds.Count; i++) ph.Add("?");
                        whereClauses.Add(string.Format("game_id IN ({0})", string.Join(",", ph.ToArray())));
                        boundStrings.AddRange(subIds);
                    }

                    if (!string.IsNullOrEmpty(q))
                    {
                        if (searchIn.Equals("ID", StringComparison.OrdinalIgnoreCase) || searchIn.IndexOf("ID", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            whereClauses.Add("item_id LIKE ?");
                            boundStrings.Add(likePattern);
                        }
                        else if (searchIn.IndexOf("Anh", StringComparison.OrdinalIgnoreCase) >= 0 || searchIn.Equals("En", StringComparison.OrdinalIgnoreCase))
                        {
                            if (altPattern != null)
                            {
                                whereClauses.Add("(name_en LIKE ? OR description_en LIKE ? OR name_en LIKE ? OR description_en LIKE ?)");
                                boundStrings.Add(likePattern);
                                boundStrings.Add(likePattern);
                                boundStrings.Add(altPattern);
                                boundStrings.Add(altPattern);
                            }
                            else
                            {
                                whereClauses.Add("(name_en LIKE ? OR description_en LIKE ?)");
                                boundStrings.Add(likePattern);
                                boundStrings.Add(likePattern);
                            }
                        }
                        else if (searchIn.IndexOf("Việt", StringComparison.OrdinalIgnoreCase) >= 0 || searchIn.Equals("Vi", StringComparison.OrdinalIgnoreCase))
                        {
                            if (altPattern != null)
                            {
                                whereClauses.Add("(name_vi LIKE ? OR description_vi LIKE ? OR name_vi LIKE ? OR description_vi LIKE ?)");
                                boundStrings.Add(likePattern);
                                boundStrings.Add(likePattern);
                                boundStrings.Add(altPattern);
                                boundStrings.Add(altPattern);
                            }
                            else
                            {
                                whereClauses.Add("(name_vi LIKE ? OR description_vi LIKE ?)");
                                boundStrings.Add(likePattern);
                                boundStrings.Add(likePattern);
                            }
                        }
                        else // Tất cả (Tên / ID / Mô tả)
                        {
                            if (altPattern != null)
                            {
                                whereClauses.Add("(item_id LIKE ? OR name_en LIKE ? OR name_vi LIKE ? OR description_en LIKE ? OR description_vi LIKE ? OR name_en LIKE ? OR name_vi LIKE ? OR description_en LIKE ? OR description_vi LIKE ?)");
                                boundStrings.Add(likePattern);
                                boundStrings.Add(likePattern);
                                boundStrings.Add(likePattern);
                                boundStrings.Add(likePattern);
                                boundStrings.Add(likePattern);
                                boundStrings.Add(altPattern);
                                boundStrings.Add(altPattern);
                                boundStrings.Add(altPattern);
                                boundStrings.Add(altPattern);
                            }
                            else
                            {
                                whereClauses.Add("(item_id LIKE ? OR name_en LIKE ? OR name_vi LIKE ? OR description_en LIKE ? OR description_vi LIKE ?)");
                                boundStrings.Add(likePattern);
                                boundStrings.Add(likePattern);
                                boundStrings.Add(likePattern);
                                boundStrings.Add(likePattern);
                                boundStrings.Add(likePattern);
                            }
                        }
                    }

                    string whereSql = whereClauses.Count > 0 ? string.Join(" AND ", whereClauses.ToArray()) : "1=1";

                    // 1. SELECT PAGINATED (uu tien khop chinh xac / bat dau bang / ten truoc mo ta, sau do moi den do dai ngan -> dai)
                    var orderBoundStrings = new List<string>();
                    string orderSql;
                    if (!string.IsNullOrEmpty(q) && !q.Contains("%"))
                    {
                        string prefixPat = searchPattern + "%";
                        orderSql = @"ORDER BY CASE
                            WHEN LOWER(name_en) = ? OR LOWER(name_vi) = ? THEN 0
                            WHEN LOWER(name_en) LIKE ? OR LOWER(name_vi) LIKE ? THEN 1
                            WHEN name_en LIKE ? OR name_vi LIKE ? THEN 2
                            ELSE 3
                        END ASC, LENGTH(COALESCE(NULLIF(name_en, ''), description_en, '')) ASC";
                        orderBoundStrings.Add(searchPattern);
                        orderBoundStrings.Add(searchPattern);
                        orderBoundStrings.Add(prefixPat);
                        orderBoundStrings.Add(prefixPat);
                        orderBoundStrings.Add(likePattern);
                        orderBoundStrings.Add(likePattern);
                    }
                    else
                    {
                        orderSql = q.Length >= 3
                            ? "ORDER BY LENGTH(COALESCE(NULLIF(name_en, ''), description_en, '')) ASC"
                            : "";
                    }
                    string selectSql = string.Format(@"
                        SELECT item_id, name_en, name_vi, description_en, description_vi, game_id 
                        FROM game_data 
                        WHERE {0} 
                        {1}
                        LIMIT ? OFFSET ?", whereSql, orderSql);

                    IntPtr selectStmt;
                    if (sqlite3_prepare_v2(db, Utf8NullTerminated(selectSql), -1, out selectStmt, IntPtr.Zero) == SQLITE_OK)
                    {
                        int bindIndex = 1;
                        for (int i = 0; i < boundStrings.Count; i++)
                        {
                            BindText(selectStmt, bindIndex++, boundStrings[i]);
                        }
                        for (int i = 0; i < orderBoundStrings.Count; i++)
                        {
                            BindText(selectStmt, bindIndex++, orderBoundStrings[i]);
                        }

                        // LIMIT & OFFSET
                        sqlite3_bind_int(selectStmt, bindIndex++, pageSize);
                        sqlite3_bind_int(selectStmt, bindIndex++, offset);

                        while (sqlite3_step(selectStmt) == SQLITE_ROW)
                        {
                            result.Items.Add(new GameDataRecord
                            {
                                ItemId = ReadColumnUtf8(selectStmt, 0),
                                NameEn = ReadColumnUtf8(selectStmt, 1),
                                NameVi = ReadColumnUtf8(selectStmt, 2),
                                DescriptionEn = ReadColumnUtf8(selectStmt, 3),
                                DescriptionVi = ReadColumnUtf8(selectStmt, 4),
                                GameId = ReadColumnUtf8(selectStmt, 5)
                            });
                        }
                        sqlite3_finalize(selectStmt);
                    }

                    // 2. COUNT (If page 1 and items < pageSize, count is simply items.Count - avoids heavy 2nd scan)
                    if (page == 1 && result.Items.Count < pageSize)
                    {
                        result.TotalCount = result.Items.Count;
                    }
                    else
                    {
                        string countSql = "SELECT COUNT(*) FROM game_data WHERE " + whereSql;
                        IntPtr countStmt;
                        if (sqlite3_prepare_v2(db, Utf8NullTerminated(countSql), -1, out countStmt, IntPtr.Zero) == SQLITE_OK)
                        {
                            for (int i = 0; i < boundStrings.Count; i++)
                            {
                                BindText(countStmt, i + 1, boundStrings[i]);
                            }

                            if (sqlite3_step(countStmt) == SQLITE_ROW)
                            {
                                result.TotalCount = sqlite3_column_int(countStmt, 0);
                            }
                            sqlite3_finalize(countStmt);
                        }
                        else
                        {
                            result.TotalCount = result.Items.Count;
                        }
                    }

                    sw.Stop();
                    Logger.LogSearch("DatabaseService", gameId, query, result.TotalCount, sw.ElapsedMilliseconds);
                }
                catch (Exception ex)
                {
                    sw.Stop();
                    Logger.Error("DatabaseService", "SQL Paginated Search Error for query: " + query, ex);
                }
            }

            return result;
        }

        // --- 6. Table Maintenance & Game Queries ---
        public List<GameRecord> GetInstalledGames()
        {
            var list = new List<GameRecord>();
            if (!IsDatabaseAvailable()) return list;

            lock (_dbLock)
            {
                IntPtr db = GetOrCreateReadConnection();
                if (db == IntPtr.Zero) return list;

                try
                {
                    // Query distinct games that actually have records in game_data
                    string sql = @"
                        SELECT g.game_id, g.full_name 
                        FROM games g 
                        WHERE EXISTS (SELECT 1 FROM game_data d WHERE d.game_id = g.game_id LIMIT 1)";

                    IntPtr stmt;
                    if (sqlite3_prepare_v2(db, Utf8NullTerminated(sql), -1, out stmt, IntPtr.Zero) == SQLITE_OK)
                    {
                        while (sqlite3_step(stmt) == SQLITE_ROW)
                        {
                            list.Add(new GameRecord
                            {
                                GameId = ReadColumnUtf8(stmt, 0),
                                FullName = ReadColumnUtf8(stmt, 1)
                            });
                        }
                        sqlite3_finalize(stmt);
                    }

                    // Fallback if games table mapping is empty: check candidate games directly from game_data
                    if (list.Count == 0)
                    {
                        var candidates = new[] { "genshin", "hsr", "zzz" };
                        foreach (var gid in candidates)
                        {
                            string checkSql = "SELECT 1 FROM game_data WHERE game_id = ? LIMIT 1";
                            if (sqlite3_prepare_v2(db, Utf8NullTerminated(checkSql), -1, out stmt, IntPtr.Zero) == SQLITE_OK)
                            {
                                sqlite3_bind_text(stmt, 1, Utf8NullTerminated(gid), -1, IntPtr.Zero);
                                if (sqlite3_step(stmt) == SQLITE_ROW)
                                {
                                    string fname = gid.ToUpper();
                                    if (gid.Equals("hsr", StringComparison.OrdinalIgnoreCase)) fname = "Honkai: Star Rail";
                                    else if (gid.Equals("genshin", StringComparison.OrdinalIgnoreCase)) fname = "Genshin Impact";
                                    else if (gid.Equals("zzz", StringComparison.OrdinalIgnoreCase)) fname = "Zenless Zone Zero";

                                    list.Add(new GameRecord { GameId = gid, FullName = fname });
                                }
                                sqlite3_finalize(stmt);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine("Error in GetInstalledGames: " + ex.Message);
                }
            }
            list.Sort((a, b) => GetGameSortOrder(a.GameId).CompareTo(GetGameSortOrder(b.GameId)));
            return list;
        }

        private static int GetGameSortOrder(string id)
        {
            if (string.Equals(id, "genshin", StringComparison.OrdinalIgnoreCase) || string.Equals(id, "gi", StringComparison.OrdinalIgnoreCase)) return 0;
            if (string.Equals(id, "hsr", StringComparison.OrdinalIgnoreCase) || string.Equals(id, "starrail", StringComparison.OrdinalIgnoreCase)) return 1;
            if (string.Equals(id, "zzz", StringComparison.OrdinalIgnoreCase) || string.Equals(id, "zenless", StringComparison.OrdinalIgnoreCase)) return 2;
            return 99;
        }

        public void CreateTables()
        {
            lock (_dbLock)
            {
                IntPtr db = OpenDbConnection(false);
                if (db == IntPtr.Zero) return;
                try
                {
                    string sql = @"
                        CREATE TABLE IF NOT EXISTS games (
                            game_id TEXT PRIMARY KEY, full_name TEXT NOT NULL UNIQUE, 
                            vi_data_path TEXT, en_data_path TEXT, merged_data_path TEXT);
                        CREATE TABLE IF NOT EXISTS game_data (
                            game_id TEXT NOT NULL, item_id TEXT NOT NULL, 
                            name_en TEXT, name_vi TEXT, description_en TEXT, description_vi TEXT, 
                            PRIMARY KEY (game_id, item_id));
                        CREATE INDEX IF NOT EXISTS idx_game_data_name_en ON game_data(game_id, name_en);
                        CREATE INDEX IF NOT EXISTS idx_game_data_desc_en ON game_data(game_id, description_en);
                        CREATE INDEX IF NOT EXISTS idx_game_data_name_vi ON game_data(game_id, name_vi);
                        CREATE INDEX IF NOT EXISTS idx_game_data_desc_vi ON game_data(game_id, description_vi);";
                    IntPtr err;
                    sqlite3_exec(db, Utf8NullTerminated(sql), IntPtr.Zero, IntPtr.Zero, out err);
                }
                finally
                {
                    sqlite3_close(db);
                }
            }
        }

        public int PopulateGamesTable()
        {
            string gamedataPath = Path.Combine(_projectRoot, "gamedata");
            var games = new List<GameRecord>
            {
                new GameRecord { GameId = "genshin", FullName = "Genshin Impact", MergedDataPath = Path.Combine(gamedataPath, "genshin.json") },
                new GameRecord { GameId = "hsr", FullName = "Honkai: Star Rail", MergedDataPath = Path.Combine(gamedataPath, "hsr.json") },
                new GameRecord { GameId = "zzz", FullName = "Zenless Zone Zero", MergedDataPath = Path.Combine(gamedataPath, "zzz.json") }
            };

            lock (_dbLock)
            {
                IntPtr db = OpenDbConnection(false);
                if (db == IntPtr.Zero) return 0;
                try
                {
                    IntPtr err;
                    sqlite3_exec(db, Utf8NullTerminated("DELETE FROM games;"), IntPtr.Zero, IntPtr.Zero, out err);

                    foreach (var g in games)
                    {
                        IntPtr stmt;
                        if (sqlite3_prepare_v2(db, Utf8NullTerminated("INSERT INTO games VALUES (?, ?, ?, ?, ?)"), -1, out stmt, IntPtr.Zero) == SQLITE_OK)
                        {
                            BindText(stmt, 1, g.GameId);
                            BindText(stmt, 2, g.FullName);
                            BindText(stmt, 3, "");
                            BindText(stmt, 4, "");
                            BindText(stmt, 5, g.MergedDataPath ?? "");

                            sqlite3_step(stmt);
                            sqlite3_finalize(stmt);
                        }
                    }
                }
                finally
                {
                    sqlite3_close(db);
                }
            }
            return games.Count;
        }

        public bool DeleteGameData(string gameId)
        {
            if (string.IsNullOrEmpty(gameId)) return false;
            lock (_dbLock)
            {
                IntPtr db = OpenDbConnection(false);
                if (db == IntPtr.Zero) return false;
                try
                {
                    IntPtr stmt;
                    if (sqlite3_prepare_v2(db, Utf8NullTerminated("DELETE FROM game_data WHERE game_id = ?"), -1, out stmt, IntPtr.Zero) == SQLITE_OK)
                    {
                        BindText(stmt, 1, gameId);
                        sqlite3_step(stmt);
                        sqlite3_finalize(stmt);
                    }
                    if (sqlite3_prepare_v2(db, Utf8NullTerminated("DELETE FROM games WHERE game_id = ?"), -1, out stmt, IntPtr.Zero) == SQLITE_OK)
                    {
                        BindText(stmt, 1, gameId);
                        sqlite3_step(stmt);
                        sqlite3_finalize(stmt);
                    }
                    return true;
                }
                catch { return false; }
                finally
                {
                    CheckpointWalAndClose(db);
                }
            }
        }

        public int PopulateGameDataFromJson(Action<string, int> statusCallback = null, string targetGameId = null)
        {
            int count = 0;
            var games = new List<KeyValuePair<string, string>>();

            lock (_dbLock)
            {
                IntPtr db = OpenDbConnection(false);
                if (db == IntPtr.Zero) return 0;
                try
                {
                    string q = !string.IsNullOrEmpty(targetGameId)
                        ? "SELECT game_id, merged_data_path FROM games WHERE game_id = ?"
                        : "SELECT game_id, merged_data_path FROM games";

                    IntPtr qStmt;
                    if (sqlite3_prepare_v2(db, Utf8NullTerminated(q), -1, out qStmt, IntPtr.Zero) == SQLITE_OK)
                    {
                        if (!string.IsNullOrEmpty(targetGameId))
                        {
                            BindText(qStmt, 1, targetGameId);
                        }

                        while (sqlite3_step(qStmt) == SQLITE_ROW)
                        {
                            string gid = ReadColumnUtf8(qStmt, 0);
                            string path = ReadColumnUtf8(qStmt, 1);
                            games.Add(new KeyValuePair<string, string>(gid, path));
                        }
                        sqlite3_finalize(qStmt);
                    }

                    var serializer = new JavaScriptSerializer();
                    serializer.MaxJsonLength = int.MaxValue;

                    foreach (var g in games)
                    {
                        string gameId = g.Key;
                        string path = g.Value;

                        if (string.IsNullOrEmpty(path) || !File.Exists(path)) continue;
                        if (statusCallback != null) statusCallback(string.Format("Loading {0}...", gameId), 10);

                        IntPtr delStmt;
                        if (sqlite3_prepare_v2(db, Utf8NullTerminated("DELETE FROM game_data WHERE game_id = ?"), -1, out delStmt, IntPtr.Zero) == SQLITE_OK)
                        {
                            BindText(delStmt, 1, gameId);
                            sqlite3_step(delStmt);
                            sqlite3_finalize(delStmt);
                        }

                        string jsonContent = File.ReadAllText(path, Encoding.UTF8);
                        var dict = serializer.Deserialize<Dictionary<string, Dictionary<string, object>>>(jsonContent);
                        if (dict == null) continue;

                        IntPtr err;
                        sqlite3_exec(db, Utf8NullTerminated("BEGIN TRANSACTION;"), IntPtr.Zero, IntPtr.Zero, out err);

                        IntPtr insStmt;
                        if (sqlite3_prepare_v2(db, Utf8NullTerminated("INSERT OR REPLACE INTO game_data VALUES (?, ?, ?, ?, ?, ?)"), -1, out insStmt, IntPtr.Zero) == SQLITE_OK)
                        {
                            foreach (var kvp in dict)
                            {
                                string itemId = kvp.Key;
                                var val = kvp.Value;
                                string nameEn = val.ContainsKey("name_en") && val["name_en"] != null ? val["name_en"].ToString() : "";
                                string nameVi = val.ContainsKey("name_vi") && val["name_vi"] != null ? val["name_vi"].ToString() : "";
                                string descEn = val.ContainsKey("description_en") && val["description_en"] != null ? val["description_en"].ToString() : "";
                                string descVi = val.ContainsKey("description_vi") && val["description_vi"] != null ? val["description_vi"].ToString() : "";

                                nameEn = FandomConverterService.NormalizeText(nameEn, "en", gameId);
                                nameVi = FandomConverterService.NormalizeText(nameVi, "vi", gameId);
                                descEn = FandomConverterService.NormalizeText(descEn, "en", gameId);
                                descVi = FandomConverterService.NormalizeText(descVi, "vi", gameId);

                                BindText(insStmt, 1, gameId);
                                BindText(insStmt, 2, itemId);
                                BindText(insStmt, 3, nameEn);
                                BindText(insStmt, 4, nameVi);
                                BindText(insStmt, 5, descEn);
                                BindText(insStmt, 6, descVi);

                                sqlite3_step(insStmt);
                                sqlite3_reset(insStmt);
                                count++;
                            }
                            sqlite3_finalize(insStmt);
                        }

                        sqlite3_exec(db, Utf8NullTerminated("COMMIT;"), IntPtr.Zero, IntPtr.Zero, out err);
                    }
                }
                finally
                {
                    CheckpointWalAndClose(db);
                }
            }
            return count;
        }

        public string ImportSingleGame(string gameId, Action<string, int> statusCallback = null)
        {
            try
            {
                CreateTables();
                PopulateGamesTable();
                int c = PopulateGameDataFromJson(statusCallback, gameId);
                return string.Format("Imported {0} items for {1}.", c, gameId);
            }
            catch (Exception ex)
            {
                return "Error: " + ex.Message;
            }
        }

        public int NormalizeDatabaseInPlace()
        {
            if (!IsDatabaseAvailable()) return 0;
            int updatedCount = 0;

            lock (_dbLock)
            {
                IntPtr db = OpenDbConnection(false);
                if (db == IntPtr.Zero) return 0;

                try
                {
                    var updates = new List<Tuple<string, string, string, string, string, string>>();
                    string[] colNames = { "name_en", "name_vi", "description_en", "description_vi" };
                    string[] rawPatterns = { "%<unbreak>%", "%<color=%", "%<size=%", "%<i>%", "%<b>%", "%</i>%", "%</b>%", "%<u>%", "%—%", "%\\n%", "%\\\"%", "%{NICKNAME}%", "%{M#%", "%{F#%", "%{RUBY_B#%", "%(Traveler)%", "%(Nhà Lữ Hành)%" };
                    var whereParts = new List<string>();
                    foreach (var col in colNames)
                    {
                        foreach (var pat in rawPatterns)
                        {
                            whereParts.Add(col + " LIKE '" + pat + "'");
                        }
                        whereParts.Add(col + " LIKE '%' || char(10) || '%'");
                    }
                    string selectSql = @"
                        SELECT item_id, game_id, name_en, name_vi, description_en, description_vi
                        FROM game_data
                        WHERE " + string.Join(" OR ", whereParts);

                    IntPtr stmtSelect;
                    if (sqlite3_prepare_v2(db, Utf8NullTerminated(selectSql), -1, out stmtSelect, IntPtr.Zero) == SQLITE_OK)
                    {
                        while (sqlite3_step(stmtSelect) == SQLITE_ROW)
                        {
                            string id = ReadColumnUtf8(stmtSelect, 0);
                            string gid = ReadColumnUtf8(stmtSelect, 1);
                            string nEn = ReadColumnUtf8(stmtSelect, 2);
                            string nVi = ReadColumnUtf8(stmtSelect, 3);
                            string dEn = ReadColumnUtf8(stmtSelect, 4);
                            string dVi = ReadColumnUtf8(stmtSelect, 5);

                            string newNEn = FandomConverterService.NormalizeText(nEn, "en", gid);
                            string newNVi = FandomConverterService.NormalizeText(nVi, "vi", gid);
                            string newDEn = FandomConverterService.NormalizeText(dEn, "en", gid);
                            string newDVi = FandomConverterService.NormalizeText(dVi, "vi", gid);

                            if (newNEn != nEn || newNVi != nVi || newDEn != dEn || newDVi != dVi)
                            {
                                updates.Add(Tuple.Create(id, gid, newNEn, newNVi, newDEn, newDVi));
                            }
                        }
                        sqlite3_finalize(stmtSelect);
                    }

                    if (updates.Count > 0)
                    {
                        IntPtr err;
                        sqlite3_exec(db, Utf8NullTerminated("BEGIN TRANSACTION;"), IntPtr.Zero, IntPtr.Zero, out err);
                        string updSql = "UPDATE game_data SET name_en = ?, name_vi = ?, description_en = ?, description_vi = ? WHERE item_id = ? AND game_id = ?";
                        IntPtr stmtUpd;
                        if (sqlite3_prepare_v2(db, Utf8NullTerminated(updSql), -1, out stmtUpd, IntPtr.Zero) == SQLITE_OK)
                        {
                            foreach (var u in updates)
                            {
                                sqlite3_reset(stmtUpd);
                                BindText(stmtUpd, 1, u.Item3);
                                BindText(stmtUpd, 2, u.Item4);
                                BindText(stmtUpd, 3, u.Item5);
                                BindText(stmtUpd, 4, u.Item6);
                                BindText(stmtUpd, 5, u.Item1);
                                BindText(stmtUpd, 6, u.Item2);
                                if (sqlite3_step(stmtUpd) == SQLITE_DONE) updatedCount++;
                            }
                            sqlite3_finalize(stmtUpd);
                        }
                        sqlite3_exec(db, Utf8NullTerminated("COMMIT;"), IntPtr.Zero, IntPtr.Zero, out err);
                    }
                }
                catch (Exception ex)
                {
                    Logger.Error("Database", "NormalizeDatabaseInPlace error", ex);
                }
                finally
                {
                    CheckpointWalAndClose(db);
                }
            }
            return updatedCount;
        }

        public string ReloadDbData()
        {
            try
            {
                CreateTables();
                lock (_dbLock)
                {
                    IntPtr db = OpenDbConnection(false);
                    if (db != IntPtr.Zero)
                    {
                        IntPtr err;
                        sqlite3_exec(db, Utf8NullTerminated("DELETE FROM game_data; DELETE FROM games;"), IntPtr.Zero, IntPtr.Zero, out err);
                        CheckpointWalAndClose(db);
                    }
                }
                int g = PopulateGamesTable();
                int d = PopulateGameDataFromJson();
                return string.Format("Reloaded {0} games, {1} items.", g, d);
            }
            catch (Exception ex)
            {
                return "Error: " + ex.Message;
            }
        }
    }
}
