using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace EtherEditorNative.Backend
{
    public class TranslationResult
    {
        public string TranslatedText { get; set; }
        public int TermsReplacedCount { get; set; }
        public Dictionary<string, string> ReplacementsUsed { get; set; }

        public TranslationResult()
        {
            ReplacementsUsed = new Dictionary<string, string>();
        }
    }

    public class LogicService
    {
        private readonly string _projectRoot;
        private readonly DatabaseService _dbService;
        private readonly GlossaryService _glossaryService;
        private static readonly HttpClient _httpClient = new HttpClient();
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _speakerCache =
            new System.Collections.Concurrent.ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _dialogueCache =
            new System.Collections.Concurrent.ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public LogicService(string projectRoot)
        {
            _projectRoot = projectRoot;
            _dbService = new DatabaseService(projectRoot);
            _glossaryService = new GlossaryService(projectRoot);
        }

        // --- 1. GetBasePath (phỏng lại get_base_path) ---
        public string GetBasePath()
        {
            return _projectRoot;
        }

        // --- 2. LoadPriorityGlossary (phỏng lại load_priority_glossary) ---
        public Dictionary<string, string> LoadPriorityGlossary()
        {
            return _glossaryService.LoadGlossary();
        }

        // --- 3. StandardizeText (phỏng lại standardize_text) ---
        public string StandardizeText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string t = text.Replace("\r\n", "\n").Replace("\r", "\n");
            return Regex.Replace(t, @"[ \t]+", " ").Trim();
        }

        // --- 4. LookupInPriorityGlossary (phỏng lại _lookup_in_priority_glossary) ---
        public string LookupInPriorityGlossary(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string search = StripWikilinksForSearch(text.Trim());
            return _glossaryService.ApplyGlossaryReplacement(search);
        }

        // --- Lọc Wikilink trước khi tìm kiếm: [[Target|Label]] -> Label, [[Target]] -> Target ---
        public static string StripWikilinksForSearch(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            return Regex.Replace(text, @"\[\[(?:[^|\]\r\n]+\|)?([^\]\r\n]+)\]\]", "$1");
        }

        // --- Lọc toàn bộ Wikitext/Template phức tạp (Color, tt layout, mdash) để tra cứu ---
        public static string StripComplexWikitextForSearch(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            string s = StripWikilinksForSearch(text);

            // Chuẩn hóa {{Traveler}} -> {NICKNAME} để khớp với TextMap DB
            s = Regex.Replace(s, @"\{\{Traveler(?:\|[^}]+)?\}\}", "{NICKNAME}", RegexOptions.IgnoreCase);

            // Bỏ {{Color|...|...|text}} -> text
            s = Regex.Replace(s, @"\{\{Color\|[^|]+\|(?:nobold=[01]\|)?([^{}|]+)\}\}", "$1", RegexOptions.IgnoreCase);

            // Chuyển layout templates ({{tt|tap|on mobile}}...) -> {LAYOUT_MOBILE#tap}...
            s = Regex.Replace(s, @"\(\{\{tt\|([^|]+)\|on mobile\}\}/\{\{tt\|([^|]+)\|on controller\}\}/\{\{tt\|([^|]+)\|on keyboard\}\}\)", "{LAYOUT_MOBILE#$1}{LAYOUT_CONTROLLER#$2}{LAYOUT_KEYBOARD#$3}", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\{\{tt\|([^|]+)\|[^}]+\}\}", "$1", RegexOptions.IgnoreCase);

            // Bỏ &mdash; -> —
            s = s.Replace("&mdash;", "—").Replace("&hellip;", "...").Replace("&nbsp;", " ");

            // Bỏ quotes wikitext ''" -> "
            s = Regex.Replace(s, @"'{2,5}[""“”]|[""“”]'{2,5}", "\"");
            s = Regex.Replace(s, @"'{2,}", "");

            return s.Trim();
        }

        // --- Trích xuất cụm từ cốt lõi (Core Search Phrase) để tìm kiếm khi chuỗi thoại chứa nhiều markup ---
        public static string ExtractCoreSearchPhrase(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string clean = StripComplexWikitextForSearch(text);

            // Bỏ placeholder {Trailblazer}, {Player}, v.v.
            clean = Regex.Replace(clean, @"\{[^}]+\}", " ").Trim();
            clean = Regex.Replace(clean, @"[ \t]+", " ");

            // Tách các câu hoặc vế câu
            var parts = clean.Split(new[] { '?', '!', '.', ';', '—', '-' }, StringSplitOptions.RemoveEmptyEntries);
            string best = "";
            foreach (var p in parts)
            {
                string tr = p.Trim();
                if (tr.Length > best.Length && tr.Length >= 10 && tr.Length <= 80)
                {
                    best = tr;
                }
            }

            if (string.IsNullOrEmpty(best) && clean.Length >= 6)
            {
                best = clean.Length > 60 ? clean.Substring(0, 60).Trim() : clean;
            }

            return best;
        }

        private static string NormalizeTravelerResult(string res, string cleanGame)
        {
            if (string.IsNullOrEmpty(res)) return res;
            if (cleanGame == "genshin" || cleanGame == "gi")
            {
                return res.Replace("(Traveler)", "{{Traveler}}")
                          .Replace("(Nhà Lữ Hành)", "{{Traveler}}")
                          .Replace("{NICKNAME}", "{{Traveler}}");
            }
            return res;
        }

        // --- 5. LookupWithFts (phỏng lại _lookup_with_fts) ---
        public string LookupWithFts(string text, string gameId = "hsr", string direction = "en_to_vi", bool allowFuzzy = false)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;

            string cleanGame = (gameId ?? "").Contains("_") ? gameId.Split('_')[0].ToLowerInvariant() : (gameId ?? "").ToLowerInvariant();
            string search = StripWikilinksForSearch(text.Trim());
            var match = _dbService.GetExactMatchGameData(gameId, search, false);
            if (match != null)
            {
                if (direction == "en_to_vi")
                {
                    string res = !string.IsNullOrEmpty(match.NameVi) ? match.NameVi : match.DescriptionVi;
                    if (!string.IsNullOrEmpty(res)) return NormalizeTravelerResult(res, cleanGame);
                }
                else
                {
                    string res = !string.IsNullOrEmpty(match.NameEn) ? match.NameEn : match.DescriptionEn;
                    if (!string.IsNullOrEmpty(res)) return NormalizeTravelerResult(res, cleanGame);
                }
            }

            // Thử thêm bản raw nếu khác search
            if (search != text.Trim())
            {
                var matchRaw = _dbService.GetExactMatchGameData(gameId, text.Trim(), false);
                if (matchRaw != null)
                {
                    if (direction == "en_to_vi")
                    {
                        string res = !string.IsNullOrEmpty(matchRaw.NameVi) ? matchRaw.NameVi : matchRaw.DescriptionVi;
                        if (!string.IsNullOrEmpty(res)) return NormalizeTravelerResult(res, cleanGame);
                    }
                    else
                    {
                        string res = !string.IsNullOrEmpty(matchRaw.NameEn) ? matchRaw.NameEn : matchRaw.DescriptionEn;
                        if (!string.IsNullOrEmpty(res)) return NormalizeTravelerResult(res, cleanGame);
                    }
                }
            }

            // Thử bản stripped wikitext markup (Color, Layout templates, etc.)
            string complexStripped = StripComplexWikitextForSearch(text);
            if (!string.IsNullOrEmpty(complexStripped) && complexStripped != search && complexStripped != text.Trim())
            {
                var matchComplex = _dbService.GetExactMatchGameData(gameId, complexStripped, false);
                if (matchComplex != null)
                {
                    if (direction == "en_to_vi")
                    {
                        string res = !string.IsNullOrEmpty(matchComplex.NameVi) ? matchComplex.NameVi : matchComplex.DescriptionVi;
                        if (!string.IsNullOrEmpty(res)) return NormalizeTravelerResult(res, cleanGame);
                    }
                    else
                    {
                        string res = !string.IsNullOrEmpty(matchComplex.NameEn) ? matchComplex.NameEn : matchComplex.DescriptionEn;
                        if (!string.IsNullOrEmpty(res)) return NormalizeTravelerResult(res, cleanGame);
                    }
                }
            }

            // Thử biến thể {{Traveler}} <-> (Traveler) <-> {NICKNAME} cho Genshin Impact
            if (cleanGame == "genshin" || cleanGame == "gi")
            {
                if (search.IndexOf("{{Traveler}}", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    search.IndexOf("(Traveler)", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    search.IndexOf("{NICKNAME}", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    string vTraveler = search.Replace("{{Traveler}}", "(Traveler)").Replace("{NICKNAME}", "(Traveler)");
                    string vNickname = search.Replace("{{Traveler}}", "{NICKNAME}").Replace("(Traveler)", "{NICKNAME}");
                    string vTemplate = search.Replace("(Traveler)", "{{Traveler}}").Replace("{NICKNAME}", "{{Traveler}}");

                    foreach (var variant in new[] { vNickname, vTraveler, vTemplate })
                    {
                        if (!string.Equals(variant, search, StringComparison.OrdinalIgnoreCase))
                        {
                            var matchV = _dbService.GetExactMatchGameData(gameId, variant, false);
                            if (matchV != null)
                            {
                                string resV = direction == "en_to_vi"
                                    ? (!string.IsNullOrEmpty(matchV.NameVi) ? matchV.NameVi : matchV.DescriptionVi)
                                    : (!string.IsNullOrEmpty(matchV.NameEn) ? matchV.NameEn : matchV.DescriptionEn);
                                if (!string.IsNullOrEmpty(resV)) return NormalizeTravelerResult(resV, cleanGame);
                            }
                        }
                    }
                }
            }

            // Không tìm thấy qua chỉ mục chính xác: nếu không cho phép fuzzy, trả về null ngay để tránh quét toàn bộ bảng LIKE
            if (!allowFuzzy)
            {
                return null;
            }

            // Fallback: Chỉ tìm qua SearchGameDataPaginated nếu câu thoại dài (>= 30 ký tự) và đảm bảo độ dài tương đồng
            try
            {
                string queryForSearch = !string.IsNullOrEmpty(complexStripped) ? complexStripped : search;
                if (!string.IsNullOrEmpty(queryForSearch) && queryForSearch.Length >= 30)
                {
                    var searchRes = _dbService.SearchGameDataPaginated(gameId, queryForSearch, direction == "en_to_vi" ? "En" : "Vi", false, 1, 5);
                    if (searchRes != null && searchRes.Items != null && searchRes.Items.Count > 0)
                    {
                        var first = searchRes.Items[0];
                        string srcField = direction == "en_to_vi" 
                            ? (!string.IsNullOrEmpty(first.DescriptionEn) ? first.DescriptionEn : first.NameEn)
                            : (!string.IsNullOrEmpty(first.DescriptionVi) ? first.DescriptionVi : first.NameVi);

                        // Đảm bảo kết quả tìm kiếm có độ dài tương đồng và không chênh lệch quá 50%
                        if (!string.IsNullOrEmpty(srcField) && Math.Abs(srcField.Length - queryForSearch.Length) <= queryForSearch.Length * 0.5 + 30)
                        {
                            if (direction == "en_to_vi")
                            {
                                string res = !string.IsNullOrEmpty(first.DescriptionVi) ? first.DescriptionVi : first.NameVi;
                                if (!string.IsNullOrEmpty(res)) return NormalizeTravelerResult(res, cleanGame);
                            }
                            else
                            {
                                string res = !string.IsNullOrEmpty(first.DescriptionEn) ? first.DescriptionEn : first.NameEn;
                                if (!string.IsNullOrEmpty(res)) return NormalizeTravelerResult(res, cleanGame);
                            }
                        }
                    }

                    // Nếu vẫn chưa thấy và câu dài, thử trích xuất cụm từ cốt lõi (Core Search Phrase)
                    string corePhrase = ExtractCoreSearchPhrase(text);
                    if (!string.IsNullOrEmpty(corePhrase) && corePhrase.Length >= 15 && corePhrase != queryForSearch)
                    {
                        var coreSearchRes = _dbService.SearchGameDataPaginated(gameId, corePhrase, direction == "en_to_vi" ? "En" : "Vi", false, 1, 10);
                        if (coreSearchRes != null && coreSearchRes.Items != null && coreSearchRes.Items.Count > 0)
                        {
                            foreach (var item in coreSearchRes.Items)
                            {
                                string itemEn = !string.IsNullOrEmpty(item.DescriptionEn) ? item.DescriptionEn : item.NameEn;
                                if (string.IsNullOrEmpty(itemEn)) continue;

                                if (itemEn.IndexOf(corePhrase, StringComparison.OrdinalIgnoreCase) >= 0 && Math.Abs(itemEn.Length - text.Length) <= text.Length * 0.5 + 30)
                                {
                                    if (direction == "en_to_vi")
                                    {
                                        string res = !string.IsNullOrEmpty(item.DescriptionVi) ? item.DescriptionVi : item.NameVi;
                                        if (!string.IsNullOrEmpty(res)) return NormalizeTravelerResult(res, cleanGame);
                                    }
                                    else
                                    {
                                        string res = !string.IsNullOrEmpty(item.DescriptionEn) ? item.DescriptionEn : item.NameEn;
                                        if (!string.IsNullOrEmpty(res)) return NormalizeTravelerResult(res, cleanGame);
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

        // --- 6. BuildReplacementRegexPattern (phỏng lại _build_replacement_regex_pattern) ---
        public string BuildReplacementRegexPattern(List<string> terms)
        {
            if (terms == null || terms.Count == 0) return null;
            var escaped = new List<string>();
            foreach (var t in terms)
            {
                if (!string.IsNullOrEmpty(t)) escaped.Add(Regex.Escape(t));
            }
            if (escaped.Count == 0) return null;
            return @"(?<!\w)(" + string.Join("|", escaped.ToArray()) + @")(?!\w)";
        }

        // --- 7. TranslateWikilinksInString (phỏng lại _translate_wikilinks_in_string) ---
        public string TranslateWikilinksInString(string text, string gameId = "hsr", string direction = "en_to_vi")
        {
            if (string.IsNullOrEmpty(text)) return text;

            string result = text;
            var terms = ExtractTermsFromMarkup(result);
            var dbMap = _dbService.GetBulkTranslations(gameId, terms, direction);

            foreach (var kvp in dbMap)
            {
                if (string.IsNullOrEmpty(kvp.Key) || string.IsNullOrEmpty(kvp.Value)) continue;
                string pattern = @"(?<!\w)" + Regex.Escape(kvp.Key) + @"(?!\w)";
                result = Regex.Replace(result, pattern, kvp.Value, RegexOptions.IgnoreCase);
            }
            return result;
        }

        // --- 8. ProcessComplexSuffix (phỏng lại _process_complex_suffix) ---
        public string ProcessComplexSuffix(string suffix, string gameId = "hsr", string direction = "en_to_vi")
        {
            if (string.IsNullOrEmpty(suffix)) return suffix;
            return TranslateWikilinksInString(suffix, gameId, direction);
        }

        // --- 9. ProcessInfoboxValue (phỏng lại _process_infobox_value) ---
        public string ProcessInfoboxValue(string value, string gameId = "hsr", string direction = "en_to_vi")
        {
            if (string.IsNullOrEmpty(value)) return value;
            return TranslateWikilinksInString(value, gameId, direction);
        }

        // --- 10. ProcessInfoboxBlock (phỏng lại _process_infobox_block) ---
        public string ProcessInfoboxBlock(List<string> blockLines, string gameId = "hsr", string direction = "en_to_vi")
        {
            if (blockLines == null || blockLines.Count == 0) return "";
            var processed = new List<string>();
            foreach (var line in blockLines)
            {
                processed.Add(ProcessInfoboxValue(line, gameId, direction));
            }
            return string.Join("\n", processed.ToArray());
        }

        // --- 11. ProcessTemplateWithContent (phỏng lại _process_template_with_content) ---
        public string ProcessTemplateWithContent(string line, string gameId = "hsr", string direction = "en_to_vi")
        {
            if (string.IsNullOrEmpty(line)) return line;
            return TranslateWikilinksInString(line, gameId, direction);
        }

        // --- 12. TranslatePrefixSpeaker (Tra từ điển ưu tiên cho Nhãn/Speaker tiền tố) ---
        public string TranslatePrefixSpeaker(string speaker, string gameId = "hsr", string direction = "en_to_vi")
        {
            if (string.IsNullOrWhiteSpace(speaker)) return speaker;
            string clean = StripWikilinksForSearch(speaker.Trim().TrimEnd(':'));

            string cacheKey = string.Format("{0}|{1}|{2}", gameId ?? "", direction ?? "", clean);
            string cached;
            if (_speakerCache.TryGetValue(cacheKey, out cached))
            {
                return cached;
            }

            string result = TranslatePrefixSpeakerInternal(clean, speaker, gameId, direction);
            _speakerCache[cacheKey] = result;
            return result;
        }

        private string TranslatePrefixSpeakerInternal(string clean, string speaker, string gameId, string direction)
        {
            string cleanGame = (gameId ?? "").Contains("_") ? gameId.Split('_')[0].ToLowerInvariant() : (gameId ?? "").ToLowerInvariant();
            if (cleanGame == "genshin" || cleanGame == "gi")
            {
                if (clean.Equals("Traveler", StringComparison.OrdinalIgnoreCase) ||
                    clean.Equals("(Traveler)", StringComparison.OrdinalIgnoreCase) ||
                    clean.Equals("{{Traveler}}", StringComparison.OrdinalIgnoreCase) ||
                    clean.Equals("Nhà Lữ Hành", StringComparison.OrdinalIgnoreCase) ||
                    clean.Equals("(Nhà Lữ Hành)", StringComparison.OrdinalIgnoreCase))
                {
                    return "{{Traveler}}";
                }
            }

            // 1. Tra cứu Từ điển ưu tiên (Priority Glossary)
            string glossReplaced = _glossaryService.ApplyGlossaryReplacement(clean);
            if (!string.Equals(glossReplaced, clean, StringComparison.OrdinalIgnoreCase))
            {
                return glossReplaced;
            }

            var glossary = _glossaryService.LoadGlossary();
            if (glossary != null)
            {
                if (glossary.ContainsKey(clean)) return glossary[clean];

                // Biến thể tách số (ví dụ Battle1 -> Battle 1)
                string spaced = Regex.Replace(clean, @"([a-zA-Z]+)(\d+)", "$1 $2");
                if (glossary.ContainsKey(spaced)) return glossary[spaced];

                foreach (var kvp in glossary)
                {
                    if (string.Equals(kvp.Key, clean, StringComparison.OrdinalIgnoreCase)) return kvp.Value;
                    if (string.Equals(kvp.Key, spaced, StringComparison.OrdinalIgnoreCase)) return kvp.Value;
                }
            }

            // 2. Tra cứu Cơ sở dữ liệu Game TextMap (Exact Match only, avoiding long descriptions)
            var dbRec = _dbService.GetExactMatchGameData(gameId, clean);
            if (dbRec != null)
            {
                string res = direction == "en_to_vi"
                    ? (!string.IsNullOrEmpty(dbRec.NameVi) ? dbRec.NameVi : dbRec.DescriptionVi)
                    : (!string.IsNullOrEmpty(dbRec.NameEn) ? dbRec.NameEn : dbRec.DescriptionEn);
                if (!string.IsNullOrEmpty(res) && res.Length < 100) return res;
            }

            string spacedClean = Regex.Replace(clean, @"([a-zA-Z]+)(\d+)", "$1 $2");
            if (spacedClean != clean)
            {
                var dbRecSpaced = _dbService.GetExactMatchGameData(gameId, spacedClean);
                if (dbRecSpaced != null)
                {
                    string res = direction == "en_to_vi"
                        ? (!string.IsNullOrEmpty(dbRecSpaced.NameVi) ? dbRecSpaced.NameVi : dbRecSpaced.DescriptionVi)
                        : (!string.IsNullOrEmpty(dbRecSpaced.NameEn) ? dbRecSpaced.NameEn : dbRecSpaced.DescriptionEn);
                    if (!string.IsNullOrEmpty(res) && res.Length < 100) return res;
                }
            }

            // 3. Quy tắc chuẩn hóa tự động cho các nhãn chiến đấu / đợt (Battle 1, Wave 2, Phase 1...)
            var numMatch = Regex.Match(clean, @"^(Battle|Wave|Round|Phase|Stage|Turn|Level|Challenge)\s*(\d+)$", RegexOptions.IgnoreCase);
            if (numMatch.Success)
            {
                string word = numMatch.Groups[1].Value.ToLower();
                string num = numMatch.Groups[2].Value;
                string viWord = word;
                if (word == "battle") viWord = "Trận chiến";
                else if (word == "wave") viWord = "Đợt";
                else if (word == "round") viWord = "Hiệp";
                else if (word == "phase") viWord = "Giai đoạn";
                else if (word == "stage") viWord = "Tầng";
                else if (word == "turn") viWord = "Lượt";
                else if (word == "level") viWord = "Cấp";
                else if (word == "challenge") viWord = "Thử thách";

                if (glossary != null)
                {
                    foreach (var kvp in glossary)
                    {
                        if (string.Equals(kvp.Key, word, StringComparison.OrdinalIgnoreCase))
                        {
                            viWord = kvp.Value;
                            break;
                        }
                    }
                }
                return string.Format("{0} {1}", viWord, num);
            }

            return speaker;
        }

        // --- Nhận diện danh sách vật phẩm / phần thưởng có chứa *số lượng ---
        private static readonly Regex _rxItemQuantityCheck = new Regex(@"\*\s*\d[\d,.]*", RegexOptions.Compiled);
        private static readonly Regex _rxItemSplit = new Regex(@"(;|\r?\n|,(?!\d))", RegexOptions.Compiled);
        private static readonly Regex _rxItemPattern = new Regex(@"^(?<lead>\s*)(?<name>.+?)(?<qty>\s*\*\s*[\d,.\s]+)?(?<trail>\s*)$", RegexOptions.Compiled);

        public static bool ContainsItemQuantity(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            return _rxItemQuantityCheck.IsMatch(text);
        }

        public string TranslateSingleItemName(string name, string gameId = "hsr", string direction = "en_to_vi")
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            string clean = name.Trim();

            // 1. Xử lý nếu bọc trong [[...]]
            if (clean.StartsWith("[[") && clean.EndsWith("]]") && clean.Length > 4)
            {
                string inner = clean.Substring(2, clean.Length - 4).Trim();
                int pipeIdx = inner.IndexOf('|');
                if (pipeIdx >= 0)
                {
                    string target = inner.Substring(0, pipeIdx).Trim();
                    string label = inner.Substring(pipeIdx + 1).Trim();
                    string transTarget = TranslateSingleItemName(target, gameId, direction) ?? target;
                    string transLabel = TranslateSingleItemName(label, gameId, direction) ?? label;
                    return string.Format("[[{0}|{1}]]", transTarget, transLabel);
                }
                else
                {
                    string transInner = TranslateSingleItemName(inner, gameId, direction) ?? inner;
                    return string.Format("[[{0}]]", transInner);
                }
            }

            // 2. Xử lý nếu bọc trong bản mẫu {{Item|...}} hoặc tương tự
            if (clean.StartsWith("{{") && clean.EndsWith("}}") && clean.Length > 4)
            {
                string inner = clean.Substring(2, clean.Length - 4).Trim();
                string[] tParts = inner.Split('|');
                if (tParts.Length >= 2)
                {
                    string transItem = TranslateSingleItemName(tParts[1].Trim(), gameId, direction);
                    if (!string.IsNullOrEmpty(transItem))
                    {
                        tParts[1] = transItem;
                        return "{{" + string.Join("|", tParts) + "}}";
                    }
                }
            }

            // 3. Tra cứu từ điển ưu tiên (Priority Glossary)
            string gloss = _glossaryService.ApplyGlossaryReplacement(clean);
            if (!string.Equals(gloss, clean, StringComparison.OrdinalIgnoreCase))
            {
                return gloss;
            }

            var glossary = _glossaryService.LoadGlossary();
            if (glossary != null)
            {
                if (glossary.ContainsKey(clean)) return glossary[clean];
                foreach (var kvp in glossary)
                {
                    if (string.Equals(kvp.Key, clean, StringComparison.OrdinalIgnoreCase)) return kvp.Value;
                }
            }

            // 4. Tra cứu CSDL Game TextMap Exact Match
            var match = _dbService.GetExactMatchGameData(gameId, clean);
            if (match != null)
            {
                string res = direction == "en_to_vi"
                    ? (!string.IsNullOrEmpty(match.NameVi) ? match.NameVi : match.DescriptionVi)
                    : (!string.IsNullOrEmpty(match.NameEn) ? match.NameEn : match.DescriptionEn);
                if (!string.IsNullOrEmpty(res) && res.Length < 100) return res;
            }

            // 5. Thử tra cứu FTS ngắn gọn
            string ftsMatch = LookupWithFts(clean, gameId, direction);
            if (!string.IsNullOrEmpty(ftsMatch) && ftsMatch.Length < 100)
            {
                return ftsMatch;
            }

            return null;
        }

        public string TranslateItemQuantityList(string text, string gameId = "hsr", string direction = "en_to_vi")
        {
            if (string.IsNullOrWhiteSpace(text)) return text;
            if (!ContainsItemQuantity(text)) return text;

            string[] parts = _rxItemSplit.Split(text);
            var sb = new StringBuilder(text.Length + 16);
            bool anyTranslated = false;

            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i];
                if (i % 2 == 1)
                {
                    sb.Append(part);
                    continue;
                }

                var m = _rxItemPattern.Match(part);
                if (!m.Success)
                {
                    sb.Append(part);
                    continue;
                }

                string lead = m.Groups["lead"].Value;
                string name = m.Groups["name"].Value;
                string qty = m.Groups["qty"].Success ? m.Groups["qty"].Value : "";
                string trail = m.Groups["trail"].Value;

                string transName = TranslateSingleItemName(name, gameId, direction);
                if (!string.IsNullOrEmpty(transName))
                {
                    anyTranslated = true;
                    sb.Append(lead).Append(transName).Append(qty).Append(trail);
                }
                else
                {
                    sb.Append(part);
                }
            }

            return anyTranslated ? sb.ToString() : text;
        }

        // --- 13. ProcessDialogueLineOptimized (phỏng lại _process_dialogue_line_optimized) ---
        public string ProcessDialogueLineOptimized(string line, string gameId = "hsr", string direction = "en_to_vi", bool allowFuzzy = false)
        {
            if (string.IsNullOrEmpty(line)) return line;

            // 0. Nhận diện danh sách phần thưởng / vật phẩm kèm số lượng: ví dụ: Trailblaze EXP*600; Adventure Log*3; Condensed Aether*1; Credit*6,000
            if (ContainsItemQuantity(line))
            {
                string transRewards = TranslateItemQuantityList(line, gameId, direction);
                if (!string.IsNullOrEmpty(transRewards) && !transRewards.Equals(line, StringComparison.OrdinalIgnoreCase))
                {
                    return transRewards;
                }
            }

            // 0. Nhận diện câu thoại với Speaker là template {{Traveler}}: ví dụ :{{Traveler}}: Hello hoặc * {{Traveler}}: Hello
            var matchTravelerSpeaker = Regex.Match(line, @"^(?<structure>[:;*#\s]*(?:(?:\{\{\s*(?:A|VO|Vo|DIcon|dicon|Sound|PlayMusic|Dialogue|Audio)\b[^\}]*\}\}\s*|<!--.*?-->\s*)*))\{\{Traveler\}\}:(?<suffix>\s*)(?<content>.*)$", RegexOptions.IgnoreCase);
            if (matchTravelerSpeaker.Success)
            {
                string structure = matchTravelerSpeaker.Groups["structure"].Value;
                string suffix = matchTravelerSpeaker.Groups["suffix"].Value;
                string content = matchTravelerSpeaker.Groups["content"].Value;
                string translatedContent = !string.IsNullOrEmpty(content) ? TranslateDialogueContent(content, gameId, direction, allowFuzzy) : "";
                return structure + "{{Traveler}}:" + suffix + translatedContent;
            }

            // 1. Nhận diện cấu trúc Speaker / Nhãn thoại: ví dụ: :'''March 7th:''', :::{{A|VO...}} '''Asat Pramad:''', :'"Fuli:"', :''"Fuli:"'', #* '''Battle 3:''', #* '''Battle3:''', :"Fuli:"
            var matchSpeaker = Regex.Match(line, @"^(?<structure>[:;*#\s]*(?:(?:\{\{\s*(?:A|VO|Vo|DIcon|dicon|Sound|PlayMusic|Dialogue|Audio)\b[^\}]*\}\}\s*|<!--.*?-->\s*)*))(?<openQuote>'''|''""|'""|'''""|""'|''|""|'|“)(?<speaker>(?:\[\[.+?\]\]|[^':\n\r""“”]+?))(?<colon>:?)(?<closeQuote>'''|""''|""'''|""'|'""|''|""|'|”)(?<outerColon>:?)(?:(?<suffix>\s+)(?<content>.*))?$");
            if (matchSpeaker.Success)
            {
                string structure = matchSpeaker.Groups["structure"].Value;
                string openQuote = matchSpeaker.Groups["openQuote"].Value;
                string rawSpeaker = matchSpeaker.Groups["speaker"].Value;
                string colon = matchSpeaker.Groups["colon"].Value;
                string closeQuote = matchSpeaker.Groups["closeQuote"].Value;
                string outerColon = matchSpeaker.Groups["outerColon"].Value;
                string suffix = matchSpeaker.Groups["suffix"].Success ? matchSpeaker.Groups["suffix"].Value : "";
                string content = matchSpeaker.Groups["content"].Success ? matchSpeaker.Groups["content"].Value : "";

                bool hasColon = colon == ":" || outerColon == ":";
                bool isSpeakerWrapper = openQuote == "'''" || openQuote == "''\"" || openQuote == "'\"" || openQuote == "'''\"" || openQuote == "''" || openQuote == "\"'" || openQuote == "\"";

                if (hasColon || isSpeakerWrapper)
                {
                    // Tách riêng Speaker để tra từ điển ưu tiên & TextMap DB
                    string translatedSpeaker = TranslatePrefixSpeaker(rawSpeaker, gameId, direction);

                    // Nếu có nội dung thoại sau Speaker: tra cứu câu thoại DB và Wikilinks (giữ nguyên template danh sách quái / cấu trúc)
                    if (!string.IsNullOrEmpty(content))
                    {
                        string translatedContent;
                        if (Regex.IsMatch(content, @"^\{\{\s*(?:[Ee]nemy\s+[Ll]ist|[Ee]nemies|[Dd]rop|[Ii]tem\s+[Ll]ist|[Cc]ombat|[Bb]attle|[Cc]ard|[Nn]avbox|[Ii]nfobox|[Cc]haracter\s+[Aa]scension)\b", RegexOptions.IgnoreCase))
                        {
                            translatedContent = content; // Giữ nguyên các template kỹ thuật/danh sách quái
                        }
                        else
                        {
                            translatedContent = TranslateDialogueContent(content, gameId, direction, allowFuzzy);
                        }
                        return structure + openQuote + translatedSpeaker + colon + closeQuote + outerColon + suffix + translatedContent;
                    }
                    else
                    {
                        // Chỉ có Speaker/Nhãn trên dòng (như #* '''Battle 3:''')
                        return structure + openQuote + translatedSpeaker + colon + closeQuote + outerColon + suffix;
                    }
                }
            }

            // 2. Nhận diện câu thoại bắt đầu bằng dấu ngoặc kép: ví dụ : "Hello..." hoặc :* “Hello...”
            var matchQuotes = Regex.Match(line, @"^(?<prefix>[:;*#\s]*)(?<quote>[""“])(?<inner>[^""”\n\r]+)(?<endquote>[""”])(?<suffix>.*)$");
            if (matchQuotes.Success)
            {
                string prefix = matchQuotes.Groups["prefix"].Value;
                string quote = matchQuotes.Groups["quote"].Value;
                string inner = matchQuotes.Groups["inner"].Value;
                string endquote = matchQuotes.Groups["endquote"].Value;
                string suffix = matchQuotes.Groups["suffix"].Value;

                string translatedInner = TranslateDialogueContent(inner, gameId, direction, allowFuzzy);
                return prefix + quote + translatedInner + endquote + suffix;
            }

            // 2b. Nhận diện dòng ghi chú / phân nhánh trong ngoặc đơn: ví dụ ::;(If the roll is a Miss) hoặc :(Action)
            var matchParen = Regex.Match(line, @"^(?<prefix>[:;*#\s]*)\((?<inner>[^)]{2,})\)(?<suffix>\s*)$");
            if (matchParen.Success)
            {
                string prefix = matchParen.Groups["prefix"].Value;
                string inner = matchParen.Groups["inner"].Value;
                string suffix = matchParen.Groups["suffix"].Value;

                string translatedInner = TranslateDialogueContent(inner, gameId, direction, allowFuzzy);
                return prefix + "(" + translatedInner + ")" + suffix;
            }

            // 3. Fallback prefix tổng quát (templates đầu câu hoặc bold labels)
            var match = Regex.Match(line, @"^(?<prefix>[:;*#\s]*(?:'''[^:]+?:'''\s*|'""[^:]+?:""'\s*|\{\{.*?\}\}\s*|<!--.*?-->\s*)*)(?<content>.*)$");
            if (match.Success && !string.IsNullOrEmpty(match.Groups["prefix"].Value))
            {
                string prefix = match.Groups["prefix"].Value;
                string content = match.Groups["content"].Value;
                if (!string.IsNullOrEmpty(content))
                {
                    string translatedContent = TranslateDialogueContent(content, gameId, direction, allowFuzzy);
                    return prefix + translatedContent;
                }
            }

            return TranslateDialogueContent(line, gameId, direction, allowFuzzy);
        }

        // --- Khôi phục & thích ứng định dạng Wikitext (Color alias, Layout tt, &mdash;) từ câu nguồn ---
        public static string AdaptDialogueMarkup(string sourceText, string transText)
        {
            if (string.IsNullOrEmpty(sourceText) || string.IsNullOrEmpty(transText)) return transText;

            string res = transText;

            // 1. Đồng bộ Color template alias: nếu source dùng {{Color|h|...}} thì trans đổi highlight -> h
            if (sourceText.IndexOf("{{Color|h|", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                res = Regex.Replace(res, @"\{\{Color\|highlight\|", "{{Color|h|", RegexOptions.IgnoreCase);
            }
            if (sourceText.IndexOf("{{Color|k|", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                res = Regex.Replace(res, @"\{\{Color\|keyword\|", "{{Color|k|", RegexOptions.IgnoreCase);
            }

            // 1b. Khôi phục Color template nếu câu nguồn dùng {{Color|tag|...}} nhưng DB trả về thẻ <color=#...>:
            var colorSrcMatch = Regex.Match(sourceText, @"\{\{Color\|(?<tag>[^|]+)\|(?:(?<nobold>nobold=[01])\|)?", RegexOptions.IgnoreCase);
            if (colorSrcMatch.Success && res.Contains("<color="))
            {
                string tag = colorSrcMatch.Groups["tag"].Value;
                string nobold = colorSrcMatch.Groups["nobold"].Success ? colorSrcMatch.Groups["nobold"].Value + "|" : "";
                res = Regex.Replace(res, @"<color=#[^>]+>(.*?)</color>", string.Format("{{{{Color|{0}|{1}$1}}}}", tag, nobold), RegexOptions.IgnoreCase | RegexOptions.Singleline);
            }
            else if (colorSrcMatch.Success && !res.Contains("{{Color|") && !res.Contains("<color="))
            {
                if (sourceText.Trim().StartsWith("{{Color|", StringComparison.OrdinalIgnoreCase) && sourceText.Trim().EndsWith("}}"))
                {
                    string tag = colorSrcMatch.Groups["tag"].Value;
                    string nobold = colorSrcMatch.Groups["nobold"].Success ? colorSrcMatch.Groups["nobold"].Value + "|" : "";
                    res = string.Format("{{{{Color|{0}|{1}{2}}}}}", tag, nobold, res);
                }
            }

            // Nếu source có {{Color|h|nobold=1|{Trailblazer}}} nhưng trans chỉ có {Nhà Khai Phá} (hoặc {Player}) chưa bọc Color
            if (Regex.IsMatch(sourceText, @"\{\{Color\|(?<tag>h|highlight)\|nobold=1\|\{Trailblazer\}\}\}", RegexOptions.IgnoreCase))
            {
                if (!res.Contains("{{Color|") && res.Contains("{Nhà Khai Phá}"))
                {
                    string tag = sourceText.IndexOf("{{Color|h|", StringComparison.OrdinalIgnoreCase) >= 0 ? "h" : "highlight";
                    res = res.Replace("{Nhà Khai Phá}", string.Format("{{{{Color|{0}|nobold=1|{{Nhà Khai Phá}}}}}}", tag));
                }
            }

            // 2. Chuyển đổi thẻ Layout của TextMap DB nếu có sang dạng Wikitext template: {{tt|...|...}}
            if (res.Contains("{LAYOUT_MOBILE#"))
            {
                string wikiLayoutPattern = @"\{LAYOUT_MOBILE#([^}]+)\}\{LAYOUT_CONTROLLER#([^}]+)\}\{LAYOUT_KEYBOARD#([^}]+)\}";
                if (sourceText.IndexOf("on mobile", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    res = Regex.Replace(res, wikiLayoutPattern, "({{tt|$1|on mobile}}/{{tt|$2|on controller}}/{{tt|$3|on keyboard}})", RegexOptions.IgnoreCase);
                }
                else
                {
                    res = Regex.Replace(res, wikiLayoutPattern, "({{tt|$1|trên thiết bị di động}}/{{tt|$2|trên tay cầm}}/{{tt|$3|trên bàn phím}})", RegexOptions.IgnoreCase);
                }
            }

            // 3. Giữ dấu gạch ngang &mdash; hoặc dấu 3 chấm nếu câu nguồn kết thúc bằng &mdash;
            if (sourceText.TrimEnd().EndsWith("&mdash;"))
            {
                if (res.EndsWith("...") || res.EndsWith("…") || res.EndsWith("—"))
                {
                    res = Regex.Replace(res, @"(?:\s*\.{3}|\s*…|\s*—|\s*&mdash;)\s*$", "") + " &mdash;";
                }
                else if (!res.EndsWith("&mdash;"))
                {
                    res = res.TrimEnd() + " &mdash;";
                }
            }

            // 3b. Chuẩn hóa {{Traveler}} cho Genshin Impact
            if (sourceText.IndexOf("{{Traveler}}", StringComparison.OrdinalIgnoreCase) >= 0 ||
                sourceText.IndexOf("(Traveler)", StringComparison.OrdinalIgnoreCase) >= 0 ||
                res.IndexOf("(Traveler)", StringComparison.OrdinalIgnoreCase) >= 0 ||
                res.IndexOf("(Nhà Lữ Hành)", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                res = res.Replace("(Traveler)", "{{Traveler}}")
                         .Replace("(Nhà Lữ Hành)", "{{Traveler}}")
                         .Replace("{NICKNAME}", "{{Traveler}}");
            }

            // 4. Áp dụng phong cách dấu ngoặc kép wikitext ''"..."''
            res = DatabaseService.AdaptTranslationStyle(sourceText, res);

            return res;
        }

        public string TranslateDialogueContent(string content, string gameId = "hsr", string direction = "en_to_vi", bool allowFuzzy = false)
        {
            if (string.IsNullOrWhiteSpace(content)) return content;
            string clean = content.Trim();

            string cacheKey = string.Format("{0}|{1}|{2}|{3}", gameId ?? "", direction ?? "", allowFuzzy, clean);
            string cached;
            if (_dialogueCache.TryGetValue(cacheKey, out cached))
            {
                return cached;
            }

            string result = TranslateDialogueContentInternal(clean, content, gameId, direction, allowFuzzy);
            _dialogueCache[cacheKey] = result;
            return result;
        }

        private string TranslateDialogueContentInternal(string clean, string content, string gameId, string direction, bool allowFuzzy)
        {
            // Kiểm tra nếu là danh sách phần thưởng / vật phẩm kèm số lượng
            if (ContainsItemQuantity(clean))
            {
                string transRewards = TranslateItemQuantityList(clean, gameId, direction);
                if (!string.IsNullOrEmpty(transRewards) && !transRewards.Equals(clean, StringComparison.OrdinalIgnoreCase))
                {
                    return transRewards;
                }
            }

            string searchClean = StripWikilinksForSearch(clean);

            // 1. Thử tra nguyên câu thoại trong CSDL TextMap Game DB (Exact match với câu đã lọc wikilink & complex markup)
            string dbMatch = LookupWithFts(searchClean, gameId, direction, allowFuzzy);
            if (!string.IsNullOrEmpty(dbMatch))
            {
                var mAnno = _rxParentheticalAnnotation.Match(content);
                if (mAnno.Success)
                {
                    string localizedAnno = LocalizeStatAnnotation(mAnno.Value.Trim());
                    dbMatch = InsertAnnotationIntoTranslation(content, mAnno.Index, localizedAnno, dbMatch);
                }
                return AdaptDialogueMarkup(content, dbMatch);
            }

            // 1b. Thử bóc tách chú thích số liệu/datamine ngoài lề (ví dụ: ('''300% ATK'''), ('''2'''), ('''50%'''))
            var mAnnotation = _rxParentheticalAnnotation.Match(content);
            if (mAnnotation.Success)
            {
                string rawAnno = mAnnotation.Value;
                string stripped = content.Remove(mAnnotation.Index, mAnnotation.Length);
                stripped = Regex.Replace(stripped, @"[ \t]+", " ").Trim();
                stripped = Regex.Replace(stripped, @"\s+\.", ".");

                string strippedSearch = StripWikilinksForSearch(stripped);
                string strippedDbMatch = LookupWithFts(strippedSearch, gameId, direction, allowFuzzy);

                if (!string.IsNullOrEmpty(strippedDbMatch))
                {
                    string localizedAnno = LocalizeStatAnnotation(rawAnno.Trim());
                    string merged = InsertAnnotationIntoTranslation(content, mAnnotation.Index, localizedAnno, strippedDbMatch);
                    return AdaptDialogueMarkup(content, merged);
                }
            }

            // 2. Thử tra từ điển ưu tiên
            string glossaryReplaced = _glossaryService.ApplyGlossaryReplacement(searchClean);
            if (!string.Equals(glossaryReplaced, searchClean, StringComparison.OrdinalIgnoreCase))
            {
                return AdaptDialogueMarkup(content, glossaryReplaced);
            }

            // 3. Tra cứu các Wikilink và Thuật ngữ trong câu
            return TranslateWikilinksInString(content, gameId, direction);
        }

        private static readonly Regex _rxParentheticalAnnotation = new Regex(
            @"\s*\(\s*(?:'{2,5})?\s*(?:\d+[%]?(?:\s+[A-Za-z]+)?|\d+)(?:'{2,5})?(?:\s*,\s*(?:'{2,5})?[^()]*(?:'{2,5})?)*\s*\)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase
        );

        public static string LocalizeStatAnnotation(string annotation)
        {
            if (string.IsNullOrEmpty(annotation)) return annotation;
            string res = annotation;
            res = Regex.Replace(res, @"\bMax\s+HP\b", "HP Tối Đa", RegexOptions.IgnoreCase);
            res = Regex.Replace(res, @"\bATK\b", "Tấn Công", RegexOptions.IgnoreCase);
            res = Regex.Replace(res, @"\bDEF\b", "Phòng Thủ", RegexOptions.IgnoreCase);
            res = Regex.Replace(res, @"\bSPD\b", "Tốc Độ", RegexOptions.IgnoreCase);
            res = Regex.Replace(res, @"\bCRIT\s+Rate\b", "Tỷ Lệ Bạo Kích", RegexOptions.IgnoreCase);
            res = Regex.Replace(res, @"\bCRIT\s+DMG\b", "Sát Thương Bạo Kích", RegexOptions.IgnoreCase);
            res = Regex.Replace(res, @"\bBreak\s+Effect\b", "Tấn Công Kích Phá", RegexOptions.IgnoreCase);
            res = Regex.Replace(res, @"\bEffect\s+Hit\s+Rate\b", "Chính Xác Hiệu Ứng", RegexOptions.IgnoreCase);
            res = Regex.Replace(res, @"\bEffect\s+RES\b", "Kháng Hiệu Ứng", RegexOptions.IgnoreCase);
            res = Regex.Replace(res, @"\bEnergy\s+Regeneration\s+Rate\b", "Hiệu Suất Hồi Năng Lượng", RegexOptions.IgnoreCase);
            res = Regex.Replace(res, @"\bTurns?\b", "Hiệp", RegexOptions.IgnoreCase);
            res = Regex.Replace(res, @"\bStacks?\b", "Tầng", RegexOptions.IgnoreCase);
            return res;
        }

        public static string InsertAnnotationIntoTranslation(string originalEn, int annoIndex, string localizedAnno, string viBase)
        {
            if (string.IsNullOrEmpty(viBase)) return viBase;
            if (string.IsNullOrEmpty(localizedAnno)) return viBase;

            string prefixEn = originalEn.Substring(0, annoIndex).Trim();

            // 1. Nếu trong tiếng Anh đặt sau cụm sát thương (DMG / Damage):
            if (prefixEn.EndsWith("DMG", StringComparison.OrdinalIgnoreCase) || prefixEn.EndsWith("Damage", StringComparison.OrdinalIgnoreCase))
            {
                var mDmg = Regex.Match(viBase, @"^(?<dmg>Gây\s+(?:Sát\s+Thương|ST)\s+[^\s,.]+)", RegexOptions.IgnoreCase);
                if (mDmg.Success)
                {
                    string dmgPart = mDmg.Groups["dmg"].Value;
                    string rest = viBase.Substring(dmgPart.Length);
                    return dmgPart + " " + localizedAnno + rest;
                }
            }

            // 2. Nếu trong tiếng Anh đặt trước dấu chấm cuối câu:
            string suffixEn = originalEn.Substring(annoIndex).Trim();
            if (suffixEn.EndsWith(".") && suffixEn.IndexOfAny(new[] { 'a', 'b', 'c', 'd', 'e', 'f', 'g', 'h', 'i', 'j', 'k', 'l', 'm', 'n', 'o', 'p', 'q', 'r', 's', 't', 'u', 'v', 'w', 'x', 'y', 'z' }) < 0)
            {
                if (viBase.EndsWith("."))
                {
                    return viBase.Substring(0, viBase.Length - 1).Trim() + " " + localizedAnno + ".";
                }
                return viBase + " " + localizedAnno;
            }

            // 3. Nếu sau cụm tăng/giảm chỉ số:
            var mStat = Regex.Match(viBase, @"(tăng|giảm)\s+(Tấn\s+Công|Phòng\s+Thủ|HP|Tốc\s+Độ)", RegexOptions.IgnoreCase);
            if (mStat.Success)
            {
                int insertPos = mStat.Index + mStat.Length;
                return viBase.Substring(0, insertPos) + " " + localizedAnno + viBase.Substring(insertPos);
            }

            // 4. Fallback mặc định: đặt trước dấu chấm cuối câu hoặc ở cuối câu
            if (viBase.EndsWith("."))
            {
                return viBase.Substring(0, viBase.Length - 1).Trim() + " " + localizedAnno + ".";
            }
            return viBase + " " + localizedAnno;
        }

        // --- 13. ProcessHeaderLine (phỏng lại _process_header_line) ---
        public string ProcessHeaderLine(string line, string gameId = "hsr", string direction = "en_to_vi")
        {
            if (string.IsNullOrEmpty(line)) return line;
            var match = Regex.Match(line, @"^(={2,}\s*)(.*?)(\s*={2,})$");
            if (match.Success)
            {
                string eqLeft = match.Groups[1].Value;
                string headerText = match.Groups[2].Value;
                string eqRight = match.Groups[3].Value;

                string cleanHeader = headerText.Trim();
                string searchHeader = StripWikilinksForSearch(cleanHeader);

                string translatedHeader = "";

                // 1. Tra cứu Từ điển ưu tiên trước
                string explicitGloss = null;
                var glossDict = _glossaryService.GetGlossary();
                if (glossDict != null) glossDict.TryGetValue(searchHeader, out explicitGloss);
                if (!string.IsNullOrWhiteSpace(explicitGloss))
                {
                    translatedHeader = explicitGloss.Trim();
                }
                else
                {
                    string glossMatch = _glossaryService.ApplyGlossaryReplacement(searchHeader);
                    if (!string.Equals(glossMatch, searchHeader, StringComparison.OrdinalIgnoreCase))
                    {
                        translatedHeader = glossMatch;
                    }
                }
                if (string.IsNullOrEmpty(translatedHeader))
                {
                    // 2. Tra exact match trong DB (chỉ lấy Name hoặc Description ngắn < 100 ký tự)
                    var dbRec = _dbService.GetExactMatchGameData(gameId, searchHeader);
                    if (dbRec != null)
                    {
                        if (direction == "en_to_vi")
                        {
                            if (!string.IsNullOrEmpty(dbRec.NameVi))
                                translatedHeader = dbRec.NameVi;
                            else if (!string.IsNullOrEmpty(dbRec.DescriptionVi) && dbRec.DescriptionVi.Length < 100)
                                translatedHeader = dbRec.DescriptionVi;
                        }
                        else
                        {
                            if (!string.IsNullOrEmpty(dbRec.NameEn))
                                translatedHeader = dbRec.NameEn;
                            else if (!string.IsNullOrEmpty(dbRec.DescriptionEn) && dbRec.DescriptionEn.Length < 100)
                                translatedHeader = dbRec.DescriptionEn;
                        }
                    }

                    // 3. Nếu chưa có, dịch các Wikilink trong Header (nếu có)
                    if (string.IsNullOrEmpty(translatedHeader))
                    {
                        translatedHeader = TranslateWikilinksInString(headerText, gameId, direction);
                    }
                }

                if (string.IsNullOrEmpty(translatedHeader)) translatedHeader = cleanHeader;

                return string.Format("{0}{1}{2}", eqLeft, translatedHeader, eqRight);
            }
            return line;
        }

        // --- 14. SmartReplaceHandler (phỏng lại smart_replace_handler) ---
        public TranslationResult SmartReplaceHandler(string text, string gameId = "hsr", string direction = "en_to_vi", bool transferMarkup = true)
        {
            var result = new TranslationResult();
            if (string.IsNullOrEmpty(text))
            {
                result.TranslatedText = "";
                return result;
            }

            string textAfterGlossary = _glossaryService.ApplyGlossaryReplacement(text);
            var extractedTerms = ExtractTermsFromMarkup(textAfterGlossary);
            var dbTranslations = _dbService.GetBulkTranslations(gameId, extractedTerms, direction);

            string finalResult = textAfterGlossary;
            int replaceCount = 0;

            foreach (var kvp in dbTranslations)
            {
                if (string.IsNullOrEmpty(kvp.Key) || string.IsNullOrEmpty(kvp.Value)) continue;

                string pattern = @"(?<!\w)" + Regex.Escape(kvp.Key) + @"(?!\w)";
                if (Regex.IsMatch(finalResult, pattern, RegexOptions.IgnoreCase))
                {
                    finalResult = Regex.Replace(finalResult, pattern, kvp.Value, RegexOptions.IgnoreCase);
                    result.ReplacementsUsed[kvp.Key] = kvp.Value;
                    replaceCount++;
                }
            }

            result.TranslatedText = finalResult;
            result.TermsReplacedCount = replaceCount;
            return result;
        }

        // --- 15. TranslateExtractMode (phỏng lại translate_extract_mode) ---
        public Dictionary<string, string> TranslateExtractMode(string text, string gameId = "hsr", string direction = "en_to_vi")
        {
            var map = new Dictionary<string, string>();
            if (string.IsNullOrEmpty(text)) return map;

            var terms = ExtractTermsFromMarkup(text);
            var dbMap = _dbService.GetBulkTranslations(gameId, terms, direction);

            foreach (var t in terms)
            {
                if (dbMap.ContainsKey(t))
                {
                    map[t] = dbMap[t];
                }
                else
                {
                    map[t] = "";
                }
            }
            return map;
        }

        // --- 16. GenerateInterwikiLinks (phỏng lại generate_interwiki_links) ---
        public string GenerateInterwikiLinks(string text, List<string> selectedLangs = null)
        {
            if (string.IsNullOrEmpty(text)) return text;
            var sb = new StringBuilder(text);
            sb.AppendLine();
            sb.AppendLine("[[en:" + text.Trim() + "]]");
            sb.AppendLine("[[vi:" + text.Trim() + "]]");
            return sb.ToString();
        }

        // --- 17. ProcessRefTags (phỏng lại process_ref_tags) ---
        public string ProcessRefTags(string text, string gameId = "hsr", string direction = "en_to_vi")
        {
            if (string.IsNullOrEmpty(text)) return text;
            return Regex.Replace(text, @"<ref\b[^>]*>(.*?)</ref>", m =>
            {
                string inner = m.Groups[1].Value;
                string translatedInner = TranslateWikilinksInString(inner, gameId, direction);
                return string.Format("<ref>{0}</ref>", translatedInner);
            }, RegexOptions.IgnoreCase);
        }

        // --- 18. CallLlmTranslator (phỏng lại _call_llm_translator) ---
        public async Task<string> CallLlmTranslator(string prompt, string apiKey = "")
        {
            try
            {
                if (string.IsNullOrEmpty(apiKey)) return prompt;
                var requestBody = new
                {
                    model = "groq/llama-3.1-8b-instant",
                    messages = new[] { new { role = "user", content = prompt } }
                };

                var serializer = new JavaScriptSerializer();
                string json = serializer.Serialize(requestBody);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                _httpClient.DefaultRequestHeaders.Clear();
                _httpClient.DefaultRequestHeaders.Add("Authorization", "Bearer " + apiKey);

                var response = await _httpClient.PostAsync("https://api.groq.com/openai/v1/chat/completions", content);
                if (response.IsSuccessStatusCode)
                {
                    string respJson = await response.Content.ReadAsStringAsync();
                    return respJson;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("LLM Error: " + ex.Message);
            }
            return prompt;
        }

        // --- 19. DownloadSingleGame (phỏng lại download_single_game) ---
        public string DownloadSingleGame(string gameId)
        {
            return _dbService.ImportSingleGame(gameId);
        }

        // --- 20. ImportGameToDb (phỏng lại import_game_to_db) ---
        public string ImportGameToDb(string gameId)
        {
            return _dbService.ImportSingleGame(gameId);
        }

        // --- 21. ReloadAllData (phỏng lại reload_all_data) ---
        public string ReloadAllData()
        {
            return _dbService.ReloadDbData();
        }

        // --- 22. ExtractTermsFromMarkup (Regex Prescan) ---
        public List<string> ExtractTermsFromMarkup(string text)
        {
            var terms = new List<string>();
            if (string.IsNullOrEmpty(text)) return terms;

            var wikiMatches = Regex.Matches(text, @"\[\[(?:[^|\]]+\|)?([^\]]+)\]\]");
            foreach (Match m in wikiMatches)
            {
                if (m.Groups.Count > 1 && !string.IsNullOrEmpty(m.Groups[1].Value))
                {
                    string term = m.Groups[1].Value.Trim();
                    if (!terms.Contains(term)) terms.Add(term);
                }
            }

            var boldMatches = Regex.Matches(text, @"'''([^']+)'''");
            foreach (Match m in boldMatches)
            {
                if (m.Groups.Count > 1 && !string.IsNullOrEmpty(m.Groups[1].Value))
                {
                    string term = m.Groups[1].Value.Trim();
                    if (!terms.Contains(term)) terms.Add(term);
                }
            }

            return terms;
        }
    }
}
