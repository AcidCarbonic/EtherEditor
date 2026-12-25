using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using EtherEditorNative.Backend;

namespace EtherEditorNative.Views
{
    public partial class TranslateView : UserControl
    {
        // ==================== PRIORITY GLOSSARY & DB LOOKUP HELPERS ====================
        public static string StripWikilinksForSearch(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            return Regex.Replace(text, @"\[\[(?:[^|\]\r\n]+\|)?([^\]\r\n]+)\]\]", "$1");
        }

        public static string CleanSentenceForTextMap(string text, string fallbackTerm)
        {
            if (string.IsNullOrWhiteSpace(text)) return fallbackTerm ?? "";
            // Xóa bản mẫu {{...}}
            string cleaned = Regex.Replace(text, @"\{\{[^}]*\}\}", " ");
            // Xóa thẻ HTML <...>
            cleaned = Regex.Replace(cleaned, @"<[^>]*>", " ");
            // Xóa định dạng wikilink [[target|label]] -> label, [[target]] -> target
            cleaned = Regex.Replace(cleaned, @"\[\[(?:[^|\]\r\n]+\|)?([^\]\r\n]+)\]\]", "$1");
            // Xóa tiền tố người nói thoại như ::'''Speaker:'''
            cleaned = Regex.Replace(cleaned, @"^[:*\s]*'''[^']+''':?\s*", "");
            // Xóa dấu nháy đậm/nghiêng
            cleaned = cleaned.Replace("'''", "").Replace("''", "");
            // Chuyển mã HTML sang ký tự thường
            cleaned = cleaned.Replace("&mdash;", "—").Replace("&ndash;", "–").Replace("&quot;", "\"").Replace("&nbsp;", " ");
            cleaned = Regex.Replace(cleaned, @"\s+", " ").Trim();

            if (cleaned.Length < 3) return fallbackTerm ?? "";
            return cleaned;
        }

        private string LookupTermWithPriority(string term)
        {
            if (string.IsNullOrWhiteSpace(term)) return "";
            string cleanTerm = StripWikilinksForSearch(term.Trim());

            // 1. Xử lý thẻ neo mục con (Section Anchor) ví dụ: "Trailblaze Level#Rewards"
            if (cleanTerm.Contains("#"))
            {
                var hashParts = cleanTerm.Split(new[] { '#' }, 2);
                string basePart = hashParts[0].Trim();
                string anchorPart = hashParts.Length > 1 ? hashParts[1].Trim() : "";

                string viBase = LookupSingleTerm(basePart);
                string viAnchor = !string.IsNullOrEmpty(anchorPart) ? LookupSingleTerm(anchorPart) : "";

                if (!string.IsNullOrEmpty(viBase))
                {
                    return !string.IsNullOrEmpty(viAnchor) ? string.Format("{0}#{1}", viBase, viAnchor) : string.Format("{0}#{1}", viBase, anchorPart);
                }
                else if (!string.IsNullOrEmpty(viAnchor))
                {
                    return string.Format("{0}#{1}", basePart, viAnchor);
                }
            }

            return LookupSingleTerm(cleanTerm);
        }

        private List<string> LookupTermDistinctCandidates(string term)
        {
            var results = new List<string>();
            if (string.IsNullOrWhiteSpace(term)) return results;
            string cleanTerm = StripWikilinksForSearch(term.Trim());
            if (cleanTerm.Contains("#"))
            {
                cleanTerm = cleanTerm.Split(new[] { '#' }, 2)[0].Trim();
            }

            var candidateTerms = Backend.DatabaseService.GetTermSearchVariants(cleanTerm);

            // 1. Kiểm tra từ điển ưu tiên (Priority Glossary)
            var glossary = GlossaryService.Instance.GetGlossary();
            if (glossary != null)
            {
                foreach (var cand in candidateTerms)
                {
                    if (glossary.ContainsKey(cand) && !string.IsNullOrEmpty(glossary[cand]))
                    {
                        string vi = Backend.DatabaseService.AdaptTranslationStyle(cleanTerm, glossary[cand]);
                        if (!string.IsNullOrEmpty(vi) && !results.Contains(vi, StringComparer.OrdinalIgnoreCase))
                        {
                            results.Add(vi);
                        }
                    }
                }
            }

            // 2. Tra cứu CSDL Game
            if (_dbService != null)
            {
                string curGame = GetSelectedGameId();
                var gamesToTry = new List<string> { curGame };
                foreach (var g in new[] { "hsr", "gi", "zzz", "hi3" })
                {
                    if (!gamesToTry.Contains(g)) gamesToTry.Add(g);
                }

                foreach (var g in gamesToTry)
                {
                    var distinctDb = _dbService.GetDistinctTranslations(g, cleanTerm, 5);
                    if (distinctDb != null)
                    {
                        foreach (var vi in distinctDb)
                        {
                            string adapted = Backend.DatabaseService.AdaptTranslationStyle(cleanTerm, vi);
                            if (!string.IsNullOrEmpty(adapted) && !results.Contains(adapted, StringComparer.OrdinalIgnoreCase))
                            {
                                results.Add(adapted);
                            }
                        }
                    }
                }
            }

            return results;
        }

        private string LookupSingleTerm(string term)
        {
            if (string.IsNullOrWhiteSpace(term)) return "";
            string cleanTerm = term.Trim();

            var candidateTerms = Backend.DatabaseService.GetTermSearchVariants(cleanTerm);

            // 1. Ưu tiên 1: Tra cứu từ điển ưu tiên (Priority Glossary)
            var glossary = GlossaryService.Instance.GetGlossary();
            if (glossary != null)
            {
                foreach (var cand in candidateTerms)
                {
                    if (glossary.ContainsKey(cand) && !string.IsNullOrEmpty(glossary[cand]))
                        return Backend.DatabaseService.AdaptTranslationStyle(cleanTerm, glossary[cand]);
                }
            }

            // 2. Ưu tiên 2: Tra cứu CSDL Game bằng B-Tree Index siêu tốc (< 1ms)
            if (_dbService != null)
            {
                string curGame = GetSelectedGameId();
                string normGame = (curGame == "gi" || curGame == "genshin") ? "genshin" : "hsr";
                string fallbackGame = (normGame == "genshin") ? "hsr" : "genshin";

                // Chỉ quét đúng các game có thực tế trong bot_data.db (ưu tiên game hiện tại)
                var gamesToTry = new[] { normGame, fallbackGame };

                foreach (var g in gamesToTry)
                {
                    var bulkRes = _dbService.GetBulkTranslations(g, candidateTerms, "en_to_vi");
                    if (bulkRes != null && bulkRes.Count > 0)
                    {
                        foreach (var cand in candidateTerms)
                        {
                            if (bulkRes.ContainsKey(cand) && !string.IsNullOrEmpty(bulkRes[cand]))
                            {
                                return Backend.DatabaseService.AdaptTranslationStyle(cleanTerm, bulkRes[cand]);
                            }
                        }
                    }
                }
            }

            return "";
        }

        private Dictionary<string, string> GetBulkTranslationsWithPriority(List<string> terms)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (terms == null || terms.Count == 0) return result;

            var glossary = GlossaryService.Instance.GetGlossary();
            var remainingTerms = new List<string>();

            foreach (var t in terms)
            {
                if (string.IsNullOrEmpty(t)) continue;
                if (glossary != null && glossary.ContainsKey(t) && !string.IsNullOrEmpty(glossary[t]))
                {
                    result[t] = glossary[t];
                }
                else
                {
                    remainingTerms.Add(t);
                }
            }

            if (remainingTerms.Count > 0 && _dbService != null)
            {
                string curGame = GetSelectedGameId();
                var gamesToTry = new List<string> { curGame };
                foreach (var g in new[] { "genshin", "hsr", "zzz" })
                {
                    if (!gamesToTry.Contains(g, StringComparer.OrdinalIgnoreCase)) gamesToTry.Add(g);
                }

                foreach (var g in gamesToTry)
                {
                    var unfound = remainingTerms.Where(t => !result.ContainsKey(t)).ToList();
                    if (unfound.Count == 0) break;

                    var dbMap = _dbService.GetBulkTranslations(g, unfound, "en_to_vi");
                    if (dbMap != null)
                    {
                        foreach (var kvp in dbMap)
                        {
                            if (!result.ContainsKey(kvp.Key) && !string.IsNullOrEmpty(kvp.Value))
                            {
                                result[kvp.Key] = kvp.Value;
                            }
                        }
                    }
                }
            }

            return result;
        }

        private string FormatOccurrenceTooltip(List<int> lineNums)
        {
            if (lineNums == null || lineNums.Count == 0) return "";
            int count = lineNums.Count;
            if (count == 1)
            {
                return string.Format("Dòng {0}", lineNums[0]);
            }

            var lineGroups = lineNums.GroupBy(x => x).ToList();
            if (lineGroups.Count == 1)
            {
                return string.Format("Xuất hiện {0} lần tại dòng {1}", count, lineGroups[0].Key);
            }

            var parts = lineGroups.Select(g => g.Count() > 1 ? string.Format("{0} ({1} lần)", g.Key, g.Count()) : g.Key.ToString());
            return string.Format("Xuất hiện {0} lần tại các dòng: {1}", count, string.Join(", ", parts));
        }

        private IEnumerable<Border> GetAllWikilinkRowBorders()
        {
            if (StackWikilinkNeedInput != null)
            {
                foreach (UIElement child in StackWikilinkNeedInput.Children)
                {
                    var b = child as Border;
                    if (b != null) yield return b;
                }
            }
            if (StackWikilinkMatched != null)
            {
                foreach (UIElement child in StackWikilinkMatched.Children)
                {
                    var b = child as Border;
                    if (b != null) yield return b;
                }
            }
            if (StackWikilinkRows != null)
            {
                foreach (UIElement child in StackWikilinkRows.Children)
                {
                    var b = child as Border;
                    if (b != null) yield return b;
                }
            }
        }

        public void UpdateWikilinkProgressState()
        {
            if (Dispatcher != null && !Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(UpdateWikilinkProgressState));
                return;
            }
            ScheduleAssistantDraftsAutoSave();

            int total = 0;
            int matched = 0;
            int needInput = 0;

            foreach (var border in GetAllWikilinkRowBorders())
            {
                total++;
                var grid = border.Child as Grid;
                int tbCount = 0;
                int filledCount = 0;
                if (grid != null)
                {
                    foreach (UIElement elem in grid.Children)
                    {
                        var sp = elem as StackPanel;
                        if (Grid.GetColumn(elem) == 3 && sp != null)
                        {
                            foreach (UIElement sub in sp.Children)
                            {
                                var borderInput = sub as Border;
                                if (borderInput != null && borderInput.Child is Grid)
                                {
                                    var gInput = (Grid)borderInput.Child;
                                    foreach (UIElement gElem in gInput.Children)
                                    {
                                        var tb = gElem as TextBox;
                                        if (tb != null)
                                        {
                                            tbCount++;
                                            if (!string.IsNullOrWhiteSpace(tb.Text)) filledCount++;
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                bool isFullyMatched = (tbCount > 0 && filledCount == tbCount);
                if (isFullyMatched) matched++;
                else needInput++;
            }

            double percent = total > 0 ? (matched * 100.0 / total) : 0;
            if (PbWikilinkProgress != null) PbWikilinkProgress.Value = percent;
            if (TxtWikilinkProgressPercent != null) TxtWikilinkProgressPercent.Text = string.Format("{0:0.#}%", percent);
            if (TxtWikilinkProgressSummary != null)
            {
                TxtWikilinkProgressSummary.Text = string.Format("(Đã khớp CSDL: {0}/{1} mục • Còn lại: {2} mục)", matched, total, needInput);
            }
            if (TxtWikilinkNeedInputBadge != null) TxtWikilinkNeedInputBadge.Text = string.Format("{0} mục", needInput);
            if (TxtWikilinkMatchedBadge != null) TxtWikilinkMatchedBadge.Text = string.Format("{0} mục", matched);

            if (GroupWikilinkNeedInput != null) GroupWikilinkNeedInput.Visibility = needInput > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (GroupWikilinkMatched != null) GroupWikilinkMatched.Visibility = matched > 0 ? Visibility.Visible : Visibility.Collapsed;
            UpdateAutoProgressState();
        }

        private void BtnToggleWikilinkNeedInput_Click(object sender, MouseButtonEventArgs e)
        {
            if (ContainerWikilinkNeedInput == null) return;
            bool isVisible = ContainerWikilinkNeedInput.Visibility == Visibility.Visible;
            ContainerWikilinkNeedInput.Visibility = isVisible ? Visibility.Collapsed : Visibility.Visible;
            if (BtnToggleWikilinkNeedInput != null)
            {
                BtnToggleWikilinkNeedInput.Text = isVisible ? "[Hiện]" : "[Ẩn]";
            }
        }

        private void BtnToggleWikilinkMatched_Click(object sender, MouseButtonEventArgs e)
        {
            if (ContainerWikilinkMatched == null) return;
            bool isVisible = ContainerWikilinkMatched.Visibility == Visibility.Visible;
            ContainerWikilinkMatched.Visibility = isVisible ? Visibility.Collapsed : Visibility.Visible;
            if (BtnToggleWikilinkMatched != null)
            {
                BtnToggleWikilinkMatched.Text = isVisible ? "[Hiện]" : "[Ẩn]";
            }
        }

        // ==================== 1. WIKILINK TAB ====================
        private void LoadAssistantWikilinks()
        {
            var t = LoadAssistantWikilinksAsync();
        }

        private async Task LoadAssistantWikilinksAsync()
        {
            try
            {
                if (StackWikilinkNeedInput != null) StackWikilinkNeedInput.Children.Clear();
                if (StackWikilinkMatched != null) StackWikilinkMatched.Children.Clear();
                if (StackWikilinkRows != null) StackWikilinkRows.Children.Clear();

                if (GroupWikilinkNeedInput != null) GroupWikilinkNeedInput.Visibility = Visibility.Visible;
                if (GroupWikilinkMatched != null) GroupWikilinkMatched.Visibility = Visibility.Visible;
                if (ContainerWikilinkNeedInput != null) ContainerWikilinkNeedInput.Visibility = Visibility.Collapsed;
                if (BtnToggleWikilinkNeedInput != null) BtnToggleWikilinkNeedInput.Text = "[Hiện]";
                if (ContainerWikilinkMatched != null) ContainerWikilinkMatched.Visibility = Visibility.Collapsed;
                if (BtnToggleWikilinkMatched != null) BtnToggleWikilinkMatched.Text = "[Hiện]";
                if (StackWikilinkRows != null) StackWikilinkRows.Visibility = Visibility.Collapsed;

                string text = GetAssistantWorkingText();
                string[] lines = text.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);

                var groupDict = new Dictionary<string, Tuple<string, string, string, List<int>>>(StringComparer.OrdinalIgnoreCase);
                int totalOccurrences = 0;

                for (int i = 0; i < lines.Length; i++)
                {
                    var lineMatches = Regex.Matches(lines[i], @"\[\[([\s\S]*?)\]\]");
                    foreach (Match m in lineMatches)
                    {
                        string full = m.Value;
                        string inner = m.Groups[1].Value.Trim();
                        if (string.IsNullOrEmpty(inner)) continue;

                        string cleanInner = inner.TrimStart(':');
                        if (cleanInner.StartsWith("File:", StringComparison.OrdinalIgnoreCase) ||
                            cleanInner.StartsWith("Image:", StringComparison.OrdinalIgnoreCase) ||
                            cleanInner.StartsWith("Tệp:", StringComparison.OrdinalIgnoreCase) ||
                            cleanInner.StartsWith("Hình:", StringComparison.OrdinalIgnoreCase) ||
                            cleanInner.StartsWith("Media:", StringComparison.OrdinalIgnoreCase) ||
                            cleanInner.StartsWith("Category:", StringComparison.OrdinalIgnoreCase) ||
                            cleanInner.StartsWith("Thể loại:", StringComparison.OrdinalIgnoreCase) ||
                            IsInterwikiLink(cleanInner))
                        {
                            continue;
                        }

                        string target = inner;
                        string label = inner;
                        if (inner.Contains("|"))
                        {
                            var parts = inner.Split(new[] { '|' }, 2);
                            target = parts[0].Trim();
                            label = parts[1].Trim();
                        }

                        if (string.IsNullOrEmpty(target)) continue;

                        string groupKey = target;
                        totalOccurrences++;

                        if (!groupDict.ContainsKey(groupKey))
                        {
                            groupDict[groupKey] = Tuple.Create(full, target, target, new List<int> { i + 1 });
                        }
                        else
                        {
                            groupDict[groupKey].Item4.Add(i + 1);
                        }
                    }
                }

                if (TxtWikilinkStatus != null)
                {
                    TxtWikilinkStatus.Text = string.Format("Tìm thấy {0} Wikilink ({1} vị trí trong bài viết)", groupDict.Count, totalOccurrences);
                }

                if (groupDict.Count == 0)
                {
                    StackWikilinkRows.Children.Add(CreateAssistantEmptyNotice("Chưa tìm thấy Wikilink nào trong bài viết."));
                    return;
                }

                _wikilinkLoadGeneration++;
                int currentGen = _wikilinkLoadGeneration;

                var items = new List<AssistantWikilinkRowData>();

                // Tra cứu CSDL hàng loạt ngay từ đầu để tự động khớp (chỉ khi mở tab đã tra xong, bỏ qua khi preload hoặc đang tra tự động)
                if (!_isAutoLookupRunning && _hasRunAssistantAutoLookup)
                {
                    var uniqueTargetSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var v in groupDict.Values)
                    {
                        if (string.IsNullOrEmpty(v.Item2)) continue;
                        string rawT = v.Item2;
                        uniqueTargetSet.Add(rawT);
                        int hIdx = rawT.IndexOf('#');
                        if (hIdx >= 0)
                        {
                            string p1 = rawT.Substring(0, hIdx).Trim();
                            string p2 = rawT.Substring(hIdx + 1).Trim();
                            if (!string.IsNullOrEmpty(p1)) uniqueTargetSet.Add(p1);
                            if (!string.IsNullOrEmpty(p2)) uniqueTargetSet.Add(p2);
                        }
                    }
                    var bulkDbMap = GetBulkTranslationsWithPriority(uniqueTargetSet.ToList());
                    if (bulkDbMap != null)
                    {
                        foreach (var kv in bulkDbMap)
                        {
                            if (!string.IsNullOrEmpty(kv.Key) && !string.IsNullOrEmpty(kv.Value))
                            {
                                if (!_assistantWikilinkMap.ContainsKey(kv.Key))
                                {
                                    _assistantWikilinkMap[kv.Key] = kv.Value;
                                }
                            }
                        }
                        foreach (var v in groupDict.Values)
                        {
                            string rawT = v.Item2;
                            if (string.IsNullOrEmpty(rawT) || !rawT.Contains("#") || _assistantWikilinkMap.ContainsKey(rawT)) continue;
                            int hIdx = rawT.IndexOf('#');
                            string p1 = rawT.Substring(0, hIdx).Trim();
                            string p2 = rawT.Substring(hIdx + 1).Trim();
                            string vi1 = "", vi2 = "";
                            bool has1 = string.IsNullOrEmpty(p1) || (_assistantWikilinkMap.TryGetValue(p1, out vi1) && !string.IsNullOrEmpty(vi1));
                            bool has2 = string.IsNullOrEmpty(p2) || (_assistantWikilinkMap.TryGetValue(p2, out vi2) && !string.IsNullOrEmpty(vi2));
                            if (has1 && has2)
                            {
                                _assistantWikilinkMap[rawT] = (string.IsNullOrEmpty(p1) ? "" : vi1) + "#" + (string.IsNullOrEmpty(p2) ? "" : vi2);
                            }
                        }
                    }
                }

                foreach (var kvp in groupDict)
                {
                    string fullMatch = kvp.Value.Item1;
                    string target = kvp.Value.Item2;
                    string label = kvp.Value.Item3;
                    List<int> lineNums = kvp.Value.Item4;
                    int count = lineNums.Count;

                    int firstLineNum = (lineNums != null && lineNums.Count > 0) ? lineNums[0] : -1;
                    string contextSentence = (firstLineNum > 0 && firstLineNum - 1 < lines.Length) ? lines[firstLineNum - 1].Trim() : "";
                    string contextDraftVi = (firstLineNum > 0 && _assistantAutoDrafts != null && _assistantAutoDrafts.ContainsKey(firstLineNum)) ? _assistantAutoDrafts[firstLineNum] : "";

                    string viTarget = "";
                    string viLabel = "";

                    // Kiểm tra ánh xạ ngược (Reverse Map): Nếu target/fullMatch hiện tại trong editor là từ đã được thay thế
                    string displayTarget = target;
                    string displayLabel = label;
                    string displayFullMatch = fullMatch;
                    bool isReplacedFromReverseMap = false;

                    if (_assistantWikilinkReverseMap != null)
                    {
                        string origT;
                        if (_assistantWikilinkReverseMap.TryGetValue(target, out origT) && !string.IsNullOrEmpty(origT))
                        {
                            displayTarget = origT;
                            if (target == label) displayLabel = origT;
                            viTarget = target;
                            isReplacedFromReverseMap = true;
                        }
                        string origFull;
                        if (_assistantWikilinkReverseMap.TryGetValue(fullMatch, out origFull) && !string.IsNullOrEmpty(origFull))
                        {
                            displayFullMatch = origFull;
                            isReplacedFromReverseMap = true;
                        }
                    }

                    if (isReplacedFromReverseMap)
                    {
                        if (!string.IsNullOrEmpty(fullMatch)) _assistantReplacedWikilinks.Add(fullMatch);
                        if (!string.IsNullOrEmpty(displayFullMatch)) _assistantReplacedWikilinks.Add(displayFullMatch);
                    }

                    if (string.IsNullOrEmpty(viTarget) && !string.IsNullOrEmpty(displayTarget) && _assistantWikilinkMap.ContainsKey(displayTarget) && !string.IsNullOrEmpty(_assistantWikilinkMap[displayTarget]))
                    {
                        viTarget = _assistantWikilinkMap[displayTarget];
                    }

                    if (!string.IsNullOrEmpty(viTarget))
                    {
                        viLabel = viTarget;
                    }
                    else if (isReplacedFromReverseMap && string.IsNullOrEmpty(viLabel))
                    {
                        viLabel = label;
                    }

                    string badgeText = count > 1 ? string.Format("#{0}\n+{1}", lineNums[0], count - 1) : string.Format("#{0}", lineNums[0]);
                    string badgeTooltip = FormatOccurrenceTooltip(lineNums);

                    items.Add(new AssistantWikilinkRowData
                    {
                        BadgeText = badgeText,
                        BadgeTooltip = badgeTooltip,
                        FullMatch = displayFullMatch,
                        Target = displayTarget,
                        Label = displayLabel,
                        ViTarget = viTarget,
                        ViLabel = viLabel,
                        ContextSentence = contextSentence,
                        ContextDraftVi = contextDraftVi,
                        FirstLineNum = firstLineNum,
                        Count = count,
                        IsAlreadyReplaced = isReplacedFromReverseMap
                    });
                }

                int initialCount = 25;
                int batchSize = 25;
                if (_isAutoLookupRunning || _isPreloadingAutoCards)
                {
                    int yieldBatch = _isAutoLookupRunning ? 100 : (_isPreloadingAutoCards ? 5 : 15);
                    for (int i = 0; i < items.Count; i++)
                    {
                        if (!_isAutoLookupRunning && !_isPreloadingAutoCards) break;
                        RenderAssistantWikilinkRowItem(items[i]);
                        if ((i + 1) % yieldBatch == 0)
                        {
                            await Task.Delay(1);
                        }
                    }
                    if (!_isAutoLookupRunning && _hasRunAssistantAutoLookup)
                    {
                        UpdateWikilinkProgressState();
                    }
                }
                else if (items.Count <= initialCount)
                {
                    for (int i = 0; i < items.Count; i++)
                    {
                        RenderAssistantWikilinkRowItem(items[i]);
                    }
                }
                else
                {
                    int renderNow = Math.Min(initialCount, items.Count);
                    for (int i = 0; i < renderNow; i++)
                    {
                        RenderAssistantWikilinkRowItem(items[i]);
                    }
                    RenderRemainingWikilinkRowsChunked(items, initialCount, batchSize, currentGen);
                }
            }
            catch (Exception ex)
            {
                Logger.Error("Assistant", "Error in LoadAssistantWikilinks", ex);
                if (StackWikilinkRows != null)
                {
                    StackWikilinkRows.Children.Clear();
                    StackWikilinkRows.Children.Add(CreateAssistantEmptyNotice("Lỗi khi tải danh sách Wikilink: " + ex.Message));
                }
            }
        }

        private int _wikilinkLoadGeneration = 0;

        private class AssistantWikilinkRowData
        {
            public string BadgeText;
            public string BadgeTooltip;
            public string FullMatch;
            public string Target;
            public string Label;
            public string ViTarget;
            public string ViLabel;
            public string ContextSentence;
            public string ContextDraftVi;
            public int FirstLineNum;
            public int Count;
            public bool IsAlreadyReplaced;
        }

        private void RenderRemainingWikilinkRowsChunked(List<AssistantWikilinkRowData> items, int startIndex, int batchSize, int gen)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                if (gen != _wikilinkLoadGeneration || StackWikilinkRows == null) return;
                int endIndex = Math.Min(startIndex + batchSize, items.Count);
                for (int i = startIndex; i < endIndex; i++)
                {
                    RenderAssistantWikilinkRowItem(items[i]);
                }
                if (endIndex < items.Count)
                {
                    RenderRemainingWikilinkRowsChunked(items, endIndex, batchSize, gen);
                }
            }));
        }

        private void RenderAssistantWikilinkRowItem(AssistantWikilinkRowData item)
        {
            if (StackWikilinkRows == null || item == null) return;
            bool isMatched = !string.IsNullOrEmpty(item.ViTarget) || !string.IsNullOrEmpty(item.ViLabel);
            var row = CreateAssistantWikilinkRow(item.BadgeText, item.BadgeTooltip, item.FullMatch, item.Target, item.Label, item.ViTarget, item.ViLabel, false, item.ContextSentence, item.ContextDraftVi, item.FirstLineNum, item.IsAlreadyReplaced, (newVal) =>
            {
                if (TxtEditorContent != null && !string.IsNullOrEmpty(item.Target))
                {
                    if (string.IsNullOrWhiteSpace(TxtEditorContent.Text) && _activeTab != null && !string.IsNullOrWhiteSpace(_activeTab.SourceContent))
                    {
                        TxtEditorContent.Text = _activeTab.SourceContent;
                    }

                    string cur = TxtEditorContent.Text;
                    if (!string.IsNullOrEmpty(item.FullMatch) && cur.Contains(item.FullMatch))
                    {
                        cur = cur.Replace(item.FullMatch, newVal);
                    }
                    else
                    {
                        string simpleLink = string.Format("[[{0}]]", item.Target);
                        if (cur.Contains(simpleLink))
                        {
                            cur = cur.Replace(simpleLink, newVal);
                        }
                    }

                    TxtEditorContent.Text = cur;
                    if (TxtStatus != null) TxtStatus.Text = string.Format("Đã cập nhật đồng loạt {0} vị trí Wikilink: {1}", item.Count, newVal);
                }
            }, () =>
            {
                string tRes = LookupTermWithPriority(item.Target);
                string lRes = LookupTermWithPriority(item.Label);
                return Tuple.Create(tRes, lRes);
            },
            isCompact: true);

            bool isFullyMatched = (item.Target == item.Label)
                ? !string.IsNullOrEmpty(item.ViTarget)
                : (!string.IsNullOrEmpty(item.ViTarget) && !string.IsNullOrEmpty(item.ViLabel));

            if (isFullyMatched)
            {
                if (StackWikilinkMatched != null) StackWikilinkMatched.Children.Add(row);
                else if (StackWikilinkRows != null) StackWikilinkRows.Children.Add(row);
            }
            else
            {
                if (StackWikilinkNeedInput != null) StackWikilinkNeedInput.Children.Add(row);
                else if (StackWikilinkRows != null) StackWikilinkRows.Children.Add(row);
            }
            if (!_isAutoLookupRunning)
            {
                UpdateWikilinkProgressState();
            }
        }

        public void ApplyWikilinkFilter(bool onlyUntranslated)
        {
            foreach (var border in GetAllWikilinkRowBorders())
            {
                if (border == null) continue;

                var grid = border.Child as Grid;
                if (grid == null) continue;

                bool hasTrans = false;
                CheckBox chk = null;

                Action<UIElement> inspectElement = null;
                inspectElement = (elem) =>
                {
                    if (elem is CheckBox) chk = (CheckBox)elem;
                    else if (elem is TextBox)
                    {
                        var tb = (TextBox)elem;
                        if (!string.IsNullOrWhiteSpace(tb.Text)) hasTrans = true;
                    }
                    else if (elem is Panel)
                    {
                        foreach (UIElement sub in ((Panel)elem).Children) inspectElement(sub);
                    }
                    else if (elem is Border && ((Border)elem).Child != null)
                    {
                        inspectElement(((Border)elem).Child);
                    }
                };

                foreach (UIElement elem in grid.Children)
                {
                    inspectElement(elem);
                }

                if (onlyUntranslated)
                {
                    // Liệt kê các liên kết chưa có bản dịch
                    border.Visibility = !hasTrans ? Visibility.Visible : Visibility.Collapsed;
                }
                else
                {
                    border.Visibility = Visibility.Visible;
                }
            }
        }

        private void ToggleWikilinkContainerSelection(StackPanel container, bool isChecked)
        {
            if (container == null) return;
            foreach (UIElement child in container.Children)
            {
                var border = child as Border;
                if (border == null) continue;
                var grid = border.Child as Grid;
                if (grid == null) continue;
                foreach (UIElement elem in grid.Children)
                {
                    var chk = elem as CheckBox;
                    if (chk != null)
                    {
                        chk.IsChecked = isChecked;
                        break;
                    }
                }
            }
        }

        private void ChkWikilinkNeedInputSelectAll_Click(object sender, RoutedEventArgs e)
        {
            bool isChecked = ChkWikilinkNeedInputSelectAll != null && ChkWikilinkNeedInputSelectAll.IsChecked == true;
            ToggleWikilinkContainerSelection(StackWikilinkNeedInput, isChecked);
        }

        private void ChkWikilinkMatchedSelectAll_Click(object sender, RoutedEventArgs e)
        {
            bool isChecked = ChkWikilinkMatchedSelectAll != null && ChkWikilinkMatchedSelectAll.IsChecked == true;
            ToggleWikilinkContainerSelection(StackWikilinkMatched, isChecked);
        }

        private void ChkWikilinkSelectAll_Click(object sender, RoutedEventArgs e)
        {
            bool isChecked = ChkWikilinkSelectAll != null && ChkWikilinkSelectAll.IsChecked == true;
            foreach (var border in GetAllWikilinkRowBorders())
            {
                if (border == null) continue;
                var grid = border.Child as Grid;
                if (grid == null) continue;
                foreach (UIElement elem in grid.Children)
                {
                    var chk = elem as CheckBox;
                    if (chk != null)
                    {
                        chk.IsChecked = isChecked;
                        break;
                    }
                }
            }
        }

        private void BtnApplyAllWikilinks_Click(object sender, RoutedEventArgs e)
        {
            if (TxtEditorContent == null) return;
            if (string.IsNullOrWhiteSpace(TxtEditorContent.Text) && _activeTab != null && !string.IsNullOrWhiteSpace(_activeTab.SourceContent))
            {
                TxtEditorContent.Text = _activeTab.SourceContent;
            }
            string curText = TxtEditorContent.Text;
            _textBeforeWikilinkApply = curText;
            int count = 0;
            bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;

            foreach (var border in GetAllWikilinkRowBorders())
            {
                if (border == null) continue;
                var tagInfo = border.Tag as Tuple<string, string, string>;
                var grid = border.Child as Grid;
                if (grid == null) continue;

                CheckBox chk = null;
                StackPanel spVi = null;
                foreach (UIElement elem in grid.Children)
                {
                    if (elem is CheckBox) chk = (CheckBox)elem;
                    else if (Grid.GetColumn(elem) == 3 && elem is StackPanel) spVi = (StackPanel)elem;
                }
                if (chk != null && chk.IsChecked != true) continue;
                if (spVi == null) continue;

                string fullMatch = tagInfo != null ? tagInfo.Item1 : null;
                string target = tagInfo != null ? tagInfo.Item2 : null;
                string label = tagInfo != null ? tagInfo.Item3 : null;

                TextBox txtTarget = null;
                TextBox txtLabel = null;

                foreach (var spChild in spVi.Children)
                {
                    var b = spChild as Border;
                    if (b != null)
                    {
                        var g = b.Child as Grid;
                        if (g != null)
                        {
                            foreach (UIElement gc in g.Children)
                            {
                                var tb = gc as TextBox;
                                if (tb != null)
                                {
                                    string tagStr = tb.Tag as string;
                                    if (tagStr == "wikilink_target") txtTarget = tb;
                                    else if (tagStr == "wikilink_label") txtLabel = tb;
                                    else if (txtTarget == null) txtTarget = tb;
                                }
                            }
                        }
                    }
                }

                if (txtTarget != null && !string.IsNullOrEmpty(target))
                {
                    string rTarget = txtTarget.Text.Trim();
                    string rLabel = (txtLabel != null) ? txtLabel.Text.Trim() : "";

                    // Chỉ áp dụng khi đã điền hoặc điền một phần! Nếu cả hai ô đều trống -> Bỏ qua, giữ nguyên không làm mờ/đen
                    bool hasTarget = !string.IsNullOrWhiteSpace(rTarget);
                    bool hasLabel = !string.IsNullOrWhiteSpace(rLabel);
                    if (!hasTarget && !hasLabel)
                    {
                        border.Opacity = 1.0;
                        continue;
                    }

                    if (!hasTarget) rTarget = target;
                    if (!hasLabel) rLabel = label;

                    string finalWikilink;
                    if (txtLabel != null && target != label)
                    {
                        finalWikilink = (rTarget == rLabel) ? string.Format("[[{0}]]", rTarget) : string.Format("[[{0}|{1}]]", rTarget, rLabel);
                    }
                    else
                    {
                        finalWikilink = string.Format("[[{0}]]", rTarget);
                    }

                    if (!string.IsNullOrEmpty(fullMatch)) _assistantReplacedWikilinks.Add(fullMatch);
                    string activeGroupKey = string.Format("{0}|||{1}", target, label);
                    _assistantReplacedWikilinks.Add(activeGroupKey);

                    if (!string.IsNullOrEmpty(rTarget) && !string.Equals(rTarget, target, StringComparison.OrdinalIgnoreCase))
                    {
                        _assistantWikilinkReverseMap[rTarget] = target;
                    }
                    if (!string.IsNullOrEmpty(finalWikilink) && !string.IsNullOrEmpty(fullMatch) && !string.Equals(finalWikilink, fullMatch, StringComparison.OrdinalIgnoreCase))
                    {
                        _assistantWikilinkReverseMap[finalWikilink] = fullMatch;
                    }

                    border.Opacity = 0.55;
                    if (chk != null) chk.IsChecked = false;

                    var spActions = grid.Children.Count > 3 ? grid.Children[3] as Panel : null;
                    if (spActions != null)
                    {
                        foreach (UIElement aElem in spActions.Children)
                        {
                            var aBtn = aElem as Button;
                            if (aBtn != null && (aBtn.Content != null && aBtn.Content.ToString().Contains("Thay")))
                            {
                                aBtn.Content = "✓ Đã thay";
                                aBtn.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#14532d"));
                                aBtn.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#22c55e"));
                                aBtn.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#86efac"));
                                aBtn.IsEnabled = false;
                                aBtn.Opacity = 0.45;
                            }
                            var subPanel = aElem as Panel;
                            if (subPanel != null)
                            {
                                foreach (UIElement sElem in subPanel.Children)
                                {
                                    var sBtn = sElem as Button;
                                    if (sBtn != null && (sBtn.Content != null && sBtn.Content.ToString().Contains("Thay")))
                                    {
                                        sBtn.Content = "✓ Đã thay";
                                        sBtn.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#14532d"));
                                        sBtn.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#22c55e"));
                                        sBtn.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#86efac"));
                                        sBtn.IsEnabled = false;
                                        sBtn.Opacity = 0.45;
                                    }
                                }
                            }
                        }
                    }

                    string pattern = @"\[\[\s*" + Regex.Escape(target) + @"(?:\s*\|[^\]\r\n]*)?\s*\]\]";
                    if (Regex.IsMatch(curText, pattern, RegexOptions.IgnoreCase))
                    {
                        curText = Regex.Replace(curText, pattern, finalWikilink, RegexOptions.IgnoreCase);
                        count++;
                    }
                }
            }

            TxtEditorContent.Text = curText;
            UpdateAllAssistantRevertButtons();
            if (TxtStatus != null) TxtStatus.Text = string.Format("✓ Đã áp dụng đồng bộ {0} Wikilink vào bài viết!", count);
        }

        private string _textBeforeWikilinkApply = null;
        private void BtnWikilinkRevert_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_textBeforeWikilinkApply) || TxtEditorContent == null)
            {
                ShowNotification("Chưa có thay đổi Wikilink nào để khôi phục!", "Khôi Phục Wikilink", NotificationType.Warning);
                return;
            }
            TxtEditorContent.Text = _textBeforeWikilinkApply;
            _textBeforeWikilinkApply = null;
            _assistantWikilinkReverseMap.Clear();
            _assistantReplacedWikilinks.Clear();
            InvalidateAssistantTabCache("wikilink");
            LoadAssistantWikilinks();
            ShowNotification("Đã hoàn tác nội dung bài viết về trước lúc áp dụng Wikilink!", "Khôi Phục Wikilink", NotificationType.Success);
            if (TxtStatus != null) TxtStatus.Text = "Đã hoàn tác nội dung bài viết về trước lúc áp dụng Wikilink!";
        }

        // ==================== 2. REF TAB ====================
        private class AssistantRefCardData
        {
            public int LineNum { get; set; }
            public string FullTag { get; set; }
            public string RefName { get; set; }
            public string RefGroup { get; set; }
            public string InnerEn { get; set; }
            public TextBox ViBox { get; set; }
            public CheckBox ChkBox { get; set; }
            public Border CardBorder { get; set; }

            public string BuildFullViTag(string viInner)
            {
                if (string.IsNullOrEmpty(InnerEn)) return FullTag;
                return FullTag.Replace(InnerEn, viInner);
            }
        }

        private Border CreateAssistantRefCard(
            int lineNum,
            int count,
            List<int> lineNums,
            string fullTag,
            string refName,
            string refGroup,
            string innerEn,
            string viDefaultVal,
            Action<string> onApply,
            int refIndex = 0,
            bool showTopDivider = false)
        {
            bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;

            var border = new Border
            {
                Background = isLight ? Brushes.White : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#181920")),
                BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#e2e8f0")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2b2d35")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(8, 4, 8, 4)
            };

            var refTopHeader = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(9, 0, 0, 4)
            };
            string refLabelPrefix = refIndex > 0 ? ("Ref " + refIndex) : "Ref";
            bool hasRefName = !string.IsNullOrEmpty(refName);
            refTopHeader.Children.Add(new TextBlock
            {
                Text = hasRefName ? (refLabelPrefix + ":") : refLabelPrefix,
                FontSize = 11.5,
                FontWeight = FontWeights.Bold,
                Foreground = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0369a1")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#38bdf8")),
                Margin = new Thickness(0, 0, hasRefName ? 6 : 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            });

            if (hasRefName)
            {
                string currentRefName = refName;
                var refInputBorder = new Border
                {
                    Background = Brushes.Transparent,
                    BorderBrush = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#cbd5e1")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155")),
                    BorderThickness = new Thickness(0, 0, 0, 1),
                    CornerRadius = new CornerRadius(2),
                    Padding = new Thickness(4, 1, 4, 1),
                    MinWidth = 110,
                    VerticalAlignment = VerticalAlignment.Center
                };

                var txtRefName = new TextBox
                {
                    Text = currentRefName,
                    FontSize = 11.5,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(0),
                    Foreground = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0f172a")) : Brushes.White,
                    CaretBrush = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0284c7")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#38bdf8")),
                    FontWeight = FontWeights.Medium,
                    VerticalAlignment = VerticalAlignment.Center,
                    ToolTip = "Chỉnh trực tiếp tên ref (Enter để đổi hàng loạt, Esc để hủy)"
                };
                AttachAssistantInputFocusAnimation(txtRefName, refInputBorder, null, isLight);

                Action commitRefRename = () =>
                {
                    string newName = (txtRefName.Text ?? "").Trim();
                    if (string.IsNullOrEmpty(newName))
                    {
                        txtRefName.Text = currentRefName;
                        return;
                    }
                    if (newName != currentRefName)
                    {
                        int replaced = BatchRenameRefTag(currentRefName, newName);
                        if (replaced > 0)
                        {
                            string oldName = currentRefName;
                            currentRefName = newName;
                            ShowNotification(string.Format("Đã đổi tên ref \"{0}\" → \"{1}\" ({2} vị trí)!", oldName, newName, replaced), "Đổi tên Ref", NotificationType.Success);
                        }
                        else
                        {
                            txtRefName.Text = currentRefName;
                        }
                    }
                };
                txtRefName.KeyDown += (s, ev) =>
                {
                    if (ev.Key == Key.Enter)
                    {
                        ev.Handled = true;
                        commitRefRename();
                        Keyboard.ClearFocus();
                    }
                    else if (ev.Key == Key.Escape)
                    {
                        ev.Handled = true;
                        txtRefName.Text = currentRefName;
                        Keyboard.ClearFocus();
                    }
                };
                txtRefName.LostFocus += (s, ev) => commitRefRename();
                refInputBorder.Child = txtRefName;
                refTopHeader.Children.Add(refInputBorder);
            }

            var cardStack = new StackPanel();

            // 1. HEADER: CheckBox + Badge #lineNum + ref: [ô nhập] | Nút Áp dụng
            var headerGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var leftHeader = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            var chkCard = new CheckBox
            {
                IsChecked = true,
                Visibility = Visibility.Collapsed,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0),
                Cursor = Cursors.Hand,
                Style = TryFindResource("ModernCardCheckBox") as Style
            };
            leftHeader.Children.Add(chkCard);

            string badgeText = count > 1 ? string.Format("#{0} (+{1})", lineNum, count - 1) : string.Format("#{0}", lineNum);
            string badgeTooltip = FormatOccurrenceTooltip(lineNums);
            var badgeBorder = new Border
            {
                Background = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#eff6ff")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1e293b")),
                BorderBrush = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#bfdbfe")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(6, 2, 6, 2),
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = CreateAssistantToolTip(badgeTooltip, count > 1),
                Child = new TextBlock
                {
                    Text = badgeText,
                    Foreground = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0284c7")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#60a5fa")),
                    FontSize = 11,
                    FontWeight = FontWeights.Bold
                }
            };
            MakeLineBadgeClickable(badgeBorder, lineNum, () => fullTag);
            leftHeader.Children.Add(badgeBorder);

            Grid.SetColumn(leftHeader, 0);
            headerGrid.Children.Add(leftHeader);
            cardStack.Children.Add(headerGrid);

            // 2. TIẾNG ANH
            string displayEn = !string.IsNullOrEmpty(innerEn) ? innerEn : fullTag;
            cardStack.Children.Add(new TextBlock
            {
                Text = "Tiếng Anh",
                Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#475569")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#94a3b8")),
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 4)
            });

            var enContainer = new Border
            {
                Background = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#f8fafc")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#13141a")),
                BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#e2e8f0")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#262936")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                MinHeight = 32,
                Padding = new Thickness(10, 8, 10, 8),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                ToolTip = CreateAssistantToolTip(fullTag, false)
            };
            var tbEnVal = new TextBox
            {
                Text = displayEn,
                Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0f172a")) : Brushes.White,
                FontSize = GetSelectedAssistantFontSize(),
                FontFamily = GetSelectedAssistantFontFamily(),
                FontWeight = FontWeights.Medium,
                TextWrapping = TextWrapping.Wrap,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                IsReadOnly = true,
                IsReadOnlyCaretVisible = false,
                IsInactiveSelectionHighlightEnabled = false,
                Cursor = Cursors.IBeam
            };
            System.Windows.Documents.Typography.SetStandardLigatures(tbEnVal, false);
            System.Windows.Documents.Typography.SetContextualAlternates(tbEnVal, false);
            enContainer.Child = tbEnVal;
            AttachEnglishAreaContextMenu(enContainer, () => displayEn);
            cardStack.Children.Add(enContainer);

            // 3. TIẾNG VIỆT
            cardStack.Children.Add(new TextBlock
            {
                Text = "Tiếng Việt",
                Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#475569")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#94a3b8")),
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 8, 0, 4)
            });

            var viBoxBorder = new Border
            {
                Background = isLight ? Brushes.White : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#121318")),
                BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#cbd5e1")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2d3142")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(10, 8, 10, 8)
            };
            var txtVi = new TextBox
            {
                Text = viDefaultVal ?? "",
                Background = Brushes.Transparent,
                Foreground = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0f172a")) : Brushes.White,
                CaretBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#007acc")),
                BorderThickness = new Thickness(0),
                FontSize = GetSelectedAssistantFontSize(),
                FontFamily = GetSelectedAssistantFontFamily(),
                FontWeight = FontWeights.Medium,
                TextWrapping = TextWrapping.Wrap,
                AcceptsReturn = true,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            System.Windows.Documents.Typography.SetStandardLigatures(txtVi, false);
            System.Windows.Documents.Typography.SetContextualAlternates(txtVi, false);
            string draftKey = fullTag.Trim();
            txtVi.TextChanged += (s, ev) =>
            {
                string viInner = txtVi.Text;
                string newFullTag = !string.IsNullOrEmpty(innerEn) ? fullTag.Replace(innerEn, viInner) : viInner;
                _assistantRefDrafts[draftKey] = newFullTag;
            };
            AttachAssistantInputFocusAnimation(
                txtVi,
                viBoxBorder,
                border,
                isLight,
                normalBorderThickness: new Thickness(1),
                focusBorderThickness: new Thickness(1),
                normalBorderColor: (Color)ColorConverter.ConvertFromString(isLight ? "#cbd5e1" : "#2d3142"),
                normalBgColor: isLight ? Colors.White : (Color)ColorConverter.ConvertFromString("#121318"),
                normalRowBgColor: isLight ? Colors.White : (Color)ColorConverter.ConvertFromString("#181920"),
                focusRowBgColor: (Color)ColorConverter.ConvertFromString(isLight ? "#f8fafc" : "#1e222d"));

            viBoxBorder.Child = CreatePlaceholderTextBoxHost(txtVi, "Nhập văn bản tiếng Việt...");
            AttachAssistantViContextMenu(txtVi, () => displayEn, lineNum, rowElement: border);
            cardStack.Children.Add(viBoxBorder);

            border.Child = cardStack;

            var outerWrap = new StackPanel();
            if (showTopDivider)
            {
                outerWrap.Children.Add(new Border
                {
                    Height = 1,
                    Background = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#cbd5e1")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155")),
                    Margin = new Thickness(0, 4, 0, 10)
                });
            }
            outerWrap.Children.Add(refTopHeader);
            outerWrap.Children.Add(border);

            var outerBorder = new Border
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                Margin = new Thickness(0, 0, 0, 8),
                Child = outerWrap
            };

            var cardData = new AssistantRefCardData
            {
                LineNum = lineNum,
                FullTag = fullTag,
                RefName = refName,
                RefGroup = refGroup,
                InnerEn = innerEn,
                ViBox = txtVi,
                ChkBox = chkCard,
                CardBorder = outerBorder
            };
            outerBorder.Tag = cardData;

            return outerBorder;
        }

        private static string StripBalancedTemplatesForRefCheck(string input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            var sb = new System.Text.StringBuilder(input.Length);
            int depth = 0;
            for (int idx = 0; idx < input.Length; idx++)
            {
                if (idx + 1 < input.Length && input[idx] == '{' && input[idx + 1] == '{')
                {
                    depth++;
                    idx++;
                }
                else if (idx + 1 < input.Length && input[idx] == '}' && input[idx + 1] == '}')
                {
                    if (depth > 0) depth--;
                    idx++;
                }
                else if (depth == 0)
                {
                    sb.Append(input[idx]);
                }
            }
            return sb.ToString();
        }

        private void LoadAssistantRefs()
        {
            if (StackRefRows != null) StackRefRows.Children.Clear();
            if (StackRefNeedInput != null) StackRefNeedInput.Children.Clear();
            if (StackRefMatched != null) StackRefMatched.Children.Clear();

            string text = GetAssistantWorkingText();
            string[] lines = text.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);

            var groupDict = new Dictionary<string, Tuple<string, string, string, string, List<int>>>(StringComparer.OrdinalIgnoreCase);
            int totalOccurrences = 0;

            var tracker = new Backend.TemplateTracker();
            int skipTplDepth = 0;
            var autoLineIndices = new HashSet<int>();

            for (int i = 0; i < lines.Length; i++)
            {
                string rawLine = lines[i];
                string trLine = rawLine.Trim();

                int openBraces = Regex.Matches(rawLine, @"\{\{").Count;
                int closeBraces = Regex.Matches(rawLine, @"\}\}").Count;
                bool inAutoBlock = false;
                if (skipTplDepth > 0)
                {
                    skipTplDepth += openBraces - closeBraces;
                    if (skipTplDepth < 0) skipTplDepth = 0;
                    inAutoBlock = true;
                }
                else if (Regex.IsMatch(trLine, @"^\{\{\s*(?:(?:Other\s+Languages|Change\s+History|Navigation|Navbox|Card\s+Table|Enemy\s+Attacks)\b|VO\s*/|[^|{}]*\bNavbox\b)", RegexOptions.IgnoreCase))
                {
                    if (openBraces > closeBraces) skipTplDepth = openBraces - closeBraces;
                    inAutoBlock = true;
                }
                else if (Regex.IsMatch(trLine, @"^[:;*#\s]*\{\{.*\}\}\s*$"))
                {
                    inAutoBlock = true;
                }
                else
                {
                    string dummyExtracted;
                    Backend.AssistantRule dummyRule;
                    if (Backend.AssistantRuleService.Instance.MatchLine(rawLine, out dummyExtracted, out dummyRule, tracker.CurrentTemplate))
                    {
                        inAutoBlock = true;
                    }
                }
                tracker.TrackLine(rawLine);
                if (inAutoBlock) autoLineIndices.Add(i);
            }

            // Quét toàn bộ văn bản (hỗ trợ cả <ref> nhiều dòng khi text dài)
            var lineOffsets = new List<int> { 0 };
            for (int idx = 0; idx < text.Length; idx++)
            {
                if (text[idx] == '\n') lineOffsets.Add(idx + 1);
            }

            var refMatches = Regex.Matches(text, @"<ref(?:\s+([^>]*))?>(.*?)<\/ref>|<ref(?:\s+([^>]*))?\/>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            foreach (Match m in refMatches)
            {
                int foundIdx = lineOffsets.BinarySearch(m.Index);
                int lineIdx = foundIdx >= 0 ? foundIdx : (~foundIdx - 1);
                if (lineIdx < 0) lineIdx = 0;

                // Tự động lọc bỏ ref nếu dòng đó đang thuộc Tab Tự động
                if (autoLineIndices.Contains(lineIdx)) continue;

                string full = m.Value;
                string attrs = m.Groups[1].Success ? m.Groups[1].Value : (m.Groups[3].Success ? m.Groups[3].Value : "");
                string inner = m.Groups[2].Success ? m.Groups[2].Value : "";

                // Không liệt kê các thẻ <ref> rỗng / không có nội dung (ví dụ <ref name="A" />)
                if (string.IsNullOrWhiteSpace(inner)) continue;

                // Ref chỉ chứa bản mẫu {{...}} (kèm dấu ngăn cách như / , ; khoảng trắng) thuộc tab Tự động (Bản mẫu)
                string outsideTemplates = StripBalancedTemplatesForRefCheck(inner);
                if (inner.Contains("{{") && !Regex.IsMatch(outsideTemplates, @"[A-Za-z0-9À-ỹ\[]")) continue;

                string refName = "";
                var nmMatch = Regex.Match(attrs, @"name\s*=\s*(?:""([^""]+)""|'([^']+)'|([^\s/>]+))", RegexOptions.IgnoreCase);
                if (nmMatch.Success)
                {
                    refName = nmMatch.Groups[1].Value != "" ? nmMatch.Groups[1].Value : (nmMatch.Groups[2].Value != "" ? nmMatch.Groups[2].Value : nmMatch.Groups[3].Value);
                }

                string refGroup = "";
                var grpMatch = Regex.Match(attrs, @"group\s*=\s*(?:""([^""]+)""|'([^']+)'|([^\s/>]+))", RegexOptions.IgnoreCase);
                if (grpMatch.Success)
                {
                    refGroup = grpMatch.Groups[1].Value != "" ? grpMatch.Groups[1].Value : (grpMatch.Groups[2].Value != "" ? grpMatch.Groups[2].Value : grpMatch.Groups[3].Value);
                }

                string groupKey = full.Trim();
                totalOccurrences++;

                if (!groupDict.ContainsKey(groupKey))
                {
                    groupDict[groupKey] = Tuple.Create(full, refName, refGroup, inner, new List<int> { lineIdx + 1 });
                }
                else
                {
                    groupDict[groupKey].Item5.Add(lineIdx + 1);
                }
            }

            if (TxtRefStatus != null)
            {
                TxtRefStatus.Text = string.Format("Tìm thấy {0} thẻ Ref ({1} vị trí trong bài viết)", groupDict.Count, totalOccurrences);
            }

            if (groupDict.Count == 0)
            {
                if (ExpanderSectionRef != null) ExpanderSectionRef.Visibility = Visibility.Collapsed;
                return;
            }

            int refIndex = 0;
            foreach (var kvp in groupDict)
            {
                refIndex++;
                string fullTag = kvp.Value.Item1;
                string refName = kvp.Value.Item2;
                string refGrp = kvp.Value.Item3;
                string inner = kvp.Value.Item4;
                List<int> lineNums = kvp.Value.Item5;
                int count = lineNums.Count;

                string refKey = fullTag.Trim();
                if (!_assistantRefOriginals.ContainsKey(refKey))
                {
                    _assistantRefOriginals[refKey] = fullTag;
                }
                string origTag = _assistantRefOriginals[refKey];

                string viDefaultVal = "";
                if (_assistantRefDrafts.ContainsKey(refKey))
                {
                    string fullDraft = _assistantRefDrafts[refKey];
                    if (!string.IsNullOrEmpty(inner) && fullDraft.Contains(inner))
                    {
                        viDefaultVal = "";
                    }
                    else
                    {
                        var mInner = Regex.Match(fullDraft, @"<ref(?:\s+[^>]*)?>(.*?)<\/ref>", RegexOptions.IgnoreCase);
                        viDefaultVal = mInner.Success ? mInner.Groups[1].Value : fullDraft;
                    }
                }

                StackPanel targetRefStack = null;
                if (StackRefNeedInput != null && StackRefMatched != null)
                {
                    targetRefStack = (!string.IsNullOrEmpty(viDefaultVal) && viDefaultVal != inner) ? StackRefMatched : StackRefNeedInput;
                }
                else if (StackRefRows != null)
                {
                    targetRefStack = StackRefRows;
                }
                bool showTopDivider = (targetRefStack != null && targetRefStack.Children.Count > 0)
                    || (targetRefStack == StackRefMatched && StackRefNeedInput != null && StackRefNeedInput.Children.Count > 0);

                var card = CreateAssistantRefCard(lineNums[0], count, lineNums, fullTag, refName, refGrp, inner, viDefaultVal, (newTag) =>
                {
                    _assistantRefDrafts[refKey] = newTag;
                    _assistantAppliedRefs.Add(refKey);
                    if (TxtEditorContent != null && !string.IsNullOrEmpty(fullTag))
                    {
                        TxtEditorContent.Text = TxtEditorContent.Text.Replace(fullTag, newTag);
                        if (TxtStatus != null) TxtStatus.Text = string.Format("Đã cập nhật đồng loạt {0} vị trí thẻ Ref thành công!", count);
                    }
                }, refIndex, showTopDivider);

                if (targetRefStack != null)
                {
                    targetRefStack.Children.Add(card);
                }
            }

            int totalRefs = UpdateRefGroupVisibility();

            if (totalRefs > 0)
            {
                var ignored = RunAutoLookupRefAllAsync();
            }
        }

        private int UpdateRefGroupVisibility()
        {
            int needCount = StackRefNeedInput != null ? StackRefNeedInput.Children.Count : 0;
            int matchedCount = StackRefMatched != null ? StackRefMatched.Children.Count : 0;
            int totalRefs = needCount + matchedCount;

            if (TxtRefNeedInputBadge != null) TxtRefNeedInputBadge.Text = string.Format("{0} mục", needCount);
            if (TxtRefMatchedBadge != null) TxtRefMatchedBadge.Text = string.Format("{0} mục", matchedCount);
            if (TxtSectionRefBadge != null) TxtSectionRefBadge.Text = string.Format("{0} mục", totalRefs);

            if (GroupRefNeedInput != null) GroupRefNeedInput.Visibility = needCount > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (GroupRefMatched != null) GroupRefMatched.Visibility = matchedCount > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (ExpanderSectionRef != null) ExpanderSectionRef.Visibility = totalRefs > 0 ? Visibility.Visible : Visibility.Collapsed;
            return totalRefs;
        }

        public async Task<int> RunAutoLookupRefAllAsync()
        {
            var sourcePanel = StackRefNeedInput != null ? StackRefNeedInput : StackRefRows;
            if (sourcePanel == null || sourcePanel.Children.Count == 0) return 0;

            var itemsToLookup = new List<AssistantRefCardData>();
            foreach (UIElement child in sourcePanel.Children)
            {
                var border = child as Border;
                if (border == null) continue;
                var cardData = border.Tag as AssistantRefCardData;
                if (cardData != null && cardData.ViBox != null && !string.IsNullOrWhiteSpace(cardData.InnerEn))
                {
                    itemsToLookup.Add(cardData);
                }
            }

            if (itemsToLookup.Count == 0) return 0;

            var distinctRaws = itemsToLookup.Select(i => i.InnerEn.Trim()).Where(s => !string.IsNullOrEmpty(s)).Distinct().ToList();

            // Chạy toàn bộ tra cứu thông minh và CSDL trong 1 Background Task duy nhất để tránh lag UI
            var lookupResults = await Task.Run(() =>
            {
                var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var raw in distinctRaws)
                {
                    try
                    {
                        string res = LookupRefContentSmart(raw);
                        if (!string.IsNullOrEmpty(res) && !res.Equals(raw, StringComparison.OrdinalIgnoreCase))
                        {
                            map[raw] = res;
                        }
                    }
                    catch { }
                }
                return map;
            });

            int matched = 0;
            var toMove = new List<AssistantRefCardData>();

            foreach (var itm in itemsToLookup)
            {
                string raw = itm.InnerEn.Trim();
                string res;
                if (lookupResults.TryGetValue(raw, out res) && !string.IsNullOrEmpty(res))
                {
                    itm.ViBox.Text = res;
                    string fullVi = itm.BuildFullViTag(res);
                    _assistantRefDrafts[itm.FullTag.Trim()] = fullVi;
                    matched++;
                    toMove.Add(itm);
                }
            }

            if (StackRefNeedInput != null && StackRefMatched != null)
            {
                foreach (var itm in toMove)
                {
                    if (itm.CardBorder != null && StackRefNeedInput.Children.Contains(itm.CardBorder))
                    {
                        StackRefNeedInput.Children.Remove(itm.CardBorder);
                        StackRefMatched.Children.Add(itm.CardBorder);
                    }
                }
                UpdateRefGroupVisibility();
            }

            return matched;
        }

        private string LookupRefContentSmart(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";

            // 1. Thẻ Wikilink [[...]]
            var mLinks = Regex.Matches(raw, @"\[\[([\s\S]*?)\]\]");
            if (mLinks.Count > 0)
            {
                string transStr = raw;
                foreach (Match m in mLinks)
                {
                    string inner = m.Groups[1].Value.Trim();
                    string target = inner;
                    string label = inner;
                    if (inner.Contains("|"))
                    {
                        var parts = inner.Split(new[] { '|' }, 2);
                        target = parts[0].Trim();
                        label = parts[1].Trim();
                    }
                    string viTarget = LookupTermWithPriority(target) ?? target;
                    string viLabel = LookupTermWithPriority(label) ?? label;
                    string newLink = (viTarget == viLabel) ? string.Format("[[{0}]]", viTarget) : string.Format("[[{0}|{1}]]", viTarget, viLabel);
                    transStr = transStr.Replace(m.Value, newLink);
                }
                if (transStr != raw) return transStr;
            }

            // 2. Tra cứu toàn bộ
            string clean = StripWikilinksForSearch(raw.Trim());
            string singleMatch = LookupTermWithPriority(clean);
            if (!string.IsNullOrEmpty(singleMatch)) return singleMatch;

            // 3. Tra cứu phân tách qua delimiters
            var delimiters = new[] { ';', ',', '\n', '\r', '|', '/', '•' };
            if (clean.IndexOfAny(delimiters) >= 0)
            {
                var parts = clean.Split(delimiters, StringSplitOptions.RemoveEmptyEntries);
                var subTerms = new List<string>();
                foreach (var p in parts)
                {
                    string cp = p.Trim();
                    if (!string.IsNullOrEmpty(cp) && !subTerms.Contains(cp)) subTerms.Add(cp);
                }
                if (subTerms.Count > 0)
                {
                    var dbMap = GetBulkTranslationsWithPriority(subTerms);
                    if (dbMap != null && dbMap.Count > 0)
                    {
                        string replaced = clean;
                        foreach (var kv in dbMap)
                        {
                            if (!string.IsNullOrEmpty(kv.Key) && !string.IsNullOrEmpty(kv.Value))
                            {
                                replaced = Regex.Replace(replaced, @"(?<!\w)" + Regex.Escape(kv.Key) + @"(?!\w)", kv.Value, RegexOptions.IgnoreCase);
                            }
                        }
                        if (replaced != clean) return replaced;
                    }
                }
            }

            return "";
        }


        private void BtnToggleRefNeedInput_Click(object sender, MouseButtonEventArgs e)
        {
            if (ContainerRefNeedInput == null) return;
            bool isVisible = ContainerRefNeedInput.Visibility == Visibility.Visible;
            ContainerRefNeedInput.Visibility = isVisible ? Visibility.Collapsed : Visibility.Visible;
            if (BtnToggleRefNeedInput != null) BtnToggleRefNeedInput.Text = isVisible ? "[Hiện]" : "[Ẩn]";
        }

        private void BtnToggleRefMatched_Click(object sender, MouseButtonEventArgs e)
        {
            if (ContainerRefMatched == null) return;
            bool isVisible = ContainerRefMatched.Visibility == Visibility.Visible;
            ContainerRefMatched.Visibility = isVisible ? Visibility.Collapsed : Visibility.Visible;
            if (BtnToggleRefMatched != null) BtnToggleRefMatched.Text = isVisible ? "[Hiện]" : "[Ẩn]";
        }

        private void ChkRefSelectAll_Click(object sender, RoutedEventArgs e)
        {
            if (StackRefRows == null) return;
            bool isChecked = ChkRefSelectAll != null && ChkRefSelectAll.IsChecked == true;
            Action<DependencyObject> setChecks = null;
            setChecks = (node) =>
            {
                var border = node as Border;
                if (border != null)
                {
                    var grid = border.Child as Grid;
                    if (grid != null)
                    {
                        foreach (UIElement elem in grid.Children)
                        {
                            var chk = elem as CheckBox;
                            if (chk != null) { chk.IsChecked = isChecked; break; }
                        }
                    }
                }
                var exp = node as Expander;
                if (exp != null)
                {
                    var p = exp.Content as Panel;
                    if (p != null)
                    {
                        foreach (UIElement child in p.Children) setChecks(child);
                    }
                }
            };
            foreach (UIElement child in StackRefRows.Children)
            {
                setChecks(child);
            }
        }

        private void BtnApplyAllRefs_Click(object sender, RoutedEventArgs e)
        {
            if (TxtEditorContent == null || StackRefRows == null) return;
            string curText = TxtEditorContent.Text;
            int count = 0;

            Action<DependencyObject> processNode = null;
            processNode = (node) =>
            {
                var border = node as Border;
                if (border != null)
                {
                    var grid = border.Child as Grid;
                    if (grid != null)
                    {
                        CheckBox chk = null;
                        TextBlock origTb = null;
                        Border viBoxBorder = null;
                        foreach (UIElement elem in grid.Children)
                        {
                            if (elem is CheckBox) chk = (CheckBox)elem;
                            else if (Grid.GetColumn(elem) == 2 && elem is TextBlock) origTb = (TextBlock)elem;
                            else if (Grid.GetColumn(elem) == 3 && elem is Border) viBoxBorder = (Border)elem;
                        }

                        if (chk != null && chk.IsChecked != true) return;

                        var viBox = viBoxBorder != null ? GetTextBoxFromElement(viBoxBorder) : null;

                        if (origTb != null && viBox != null)
                        {
                            string orig = origTb.Text;
                            string repl = viBox.Text;
                            if (string.IsNullOrWhiteSpace(repl))
                            {
                                // Chưa điền -> Bỏ qua, giữ nguyên không làm mờ/đen
                                border.Opacity = 1.0;
                                return;
                            }
                            if (!string.IsNullOrEmpty(orig))
                            {
                                _assistantAppliedRefs.Add(orig.Trim());
                                _assistantRefDrafts[orig.Trim()] = repl;
                            }
                            border.Opacity = 0.45;
                            if (chk != null) chk.IsChecked = false;

                            var spActions = grid.Children.Count > 3 ? grid.Children[3] as StackPanel : null;
                            if (spActions != null)
                            {
                                foreach (UIElement aElem in spActions.Children)
                                {
                                    var aBtn = aElem as Button;
                                    if (aBtn != null && aBtn.Content != null && aBtn.Content.ToString().Contains("Áp dụng"))
                                    {
                                        aBtn.Content = "✓ Đã áp dụng";
                                        aBtn.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#14532d"));
                                        aBtn.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#22c55e"));
                                        aBtn.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#86efac"));
                                    }
                                }
                            }

                            if (!string.IsNullOrEmpty(orig) && curText.Contains(orig))
                            {
                                curText = curText.Replace(orig, repl);
                                count++;
                            }
                        }
                    }
                }
                var exp = node as Expander;
                if (exp != null)
                {
                    var p = exp.Content as Panel;
                    if (p != null)
                    {
                        foreach (UIElement child in p.Children) processNode(child);
                    }
                }
            };

            foreach (UIElement child in StackRefRows.Children)
            {
                processNode(child);
            }

            _textBeforeRefApply = TxtEditorContent.Text;

            TxtEditorContent.Text = curText;
            if (TxtStatus != null) TxtStatus.Text = string.Format("✓ Đã áp dụng đồng bộ {0} thẻ Ref vào bài viết!", count);
        }

        private string _textBeforeRefApply = null;
        private void BtnRefRevert_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_textBeforeRefApply) || TxtEditorContent == null)
            {
                ShowNotification("Chưa có thay đổi thẻ Ref nào để khôi phục!", "Khôi Phục Ref", NotificationType.Warning);
                return;
            }
            TxtEditorContent.Text = _textBeforeRefApply;
            _textBeforeRefApply = null;
            _assistantAppliedRefs.Clear();
            InvalidateAssistantTabCache("ref");
            LoadAssistantRefs();
            ShowNotification("Đã hoàn tác nội dung bài viết về trước lúc áp dụng Ref!", "Khôi Phục Ref", NotificationType.Success);
            if (TxtStatus != null) TxtStatus.Text = "Đã hoàn tác nội dung bài viết về trước lúc áp dụng Ref!";
        }

        // ==================== 3. INTERWIKI TAB ====================
        private static readonly Dictionary<string, string> _interwikiDisplayNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "de", "Tiếng Đức" }, { "en", "Tiếng Anh" }, { "es", "Tây Ban Nha" },
            { "fr", "Tiếng Pháp" }, { "id", "Indonesia" }, { "it", "Tiếng Ý" },
            { "ja", "Tiếng Nhật" }, { "ko", "Tiếng Hàn" }, { "pl", "Tiếng Ba Lan" },
            { "pt", "Bồ Đào Nha" }, { "ru", "Tiếng Nga" }, { "th", "Tiếng Thái" },
            { "tr", "Thổ Nhĩ Kỳ" }, { "zhs", "Tiếng Trung Giản thể" },
            { "zht", "Tiếng Trung Phồn thể" }, { "vi", "Tiếng Việt" },
            { "uk", "Tiếng Ukraina" }, { "ms", "Tiếng Mã Lai" }
        };

        private static readonly Dictionary<string, string> _otherLangAliasToCode = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "zh-cn", "zhs" }, { "zh_cn", "zhs" }, { "zh", "zhs" }, { "chinese", "zhs" },
            { "zh-tw", "zht" }, { "zh_tw", "zht" },
            { "japanese", "ja" }, { "korean", "ko" }, { "russian", "ru" },
            { "german", "de" }, { "french", "fr" }, { "spanish", "es" },
            { "thai", "th" }, { "vietnamese", "vi" }, { "indonesian", "id" },
            { "portuguese", "pt" }, { "italian", "it" }, { "turkish", "tr" },
            { "polish", "pl" }, { "english", "en" }, { "ukrainian", "uk" }, { "malay", "ms" }
        };

        private List<Tuple<string, string, string>> ExtractOtherLanguageEntries(string text)
        {
            var result = new List<Tuple<string, string, string>>();
            if (string.IsNullOrEmpty(text)) return result;

            var mBlock = Regex.Match(text, @"\{\{\s*(?:Other\s+Languages|Otherlang)\b([\s\S]*?)\}\}", RegexOptions.IgnoreCase);
            if (!mBlock.Success) return result;

            var seenCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var paramMatches = Regex.Matches(mBlock.Groups[1].Value, @"\|\s*([a-zA-Z0-9_-]+)\s*=\s*([^\r\n\|\}]*)");
            foreach (Match m in paramMatches)
            {
                string rawKey = m.Groups[1].Value.Trim().ToLowerInvariant();
                if (string.IsNullOrEmpty(rawKey) || rawKey.EndsWith("_rm") || rawKey.EndsWith("_tl") || rawKey.EndsWith("_lit"))
                    continue;

                string rawVal = Regex.Replace(m.Groups[2].Value, @"<!--.*?-->", "").Trim();
                string cleanVal = CleanWikiMarkupTitle(rawVal);
                if (string.IsNullOrEmpty(cleanVal)) continue;

                string code = _otherLangAliasToCode.ContainsKey(rawKey) ? _otherLangAliasToCode[rawKey] : rawKey;
                if (!_interwikiDisplayNames.ContainsKey(code)) continue;
                if (seenCodes.Contains(code)) continue;

                seenCodes.Add(code);
                result.Add(Tuple.Create(code, _interwikiDisplayNames[code], cleanVal));
            }
            return result;
        }

        private void LoadAssistantInterwiki()
        {
            if (StackInterwikiRows == null) return;
            StackInterwikiRows.Children.Clear();

            string text = GetAssistantWorkingText();
            var otherLangEntries = ExtractOtherLanguageEntries(text);

            // Chỉ hiện trong danh sách chọn ngôn ngữ những ngôn ngữ có biến hợp lệ trong Other Languages
            if (CmbInterwikiLang != null)
            {
                CmbInterwikiLang.Items.Clear();
                foreach (var entry in otherLangEntries)
                {
                    CmbInterwikiLang.Items.Add(new ComboBoxItem
                    {
                        Content = entry.Item2,
                        Tag = entry.Item1
                    });
                }

                if (CmbInterwikiLang.Items.Count > 0)
                {
                    CmbInterwikiLang.SelectedIndex = 0;
                    CmbInterwikiLang.IsEnabled = true;
                    if (BtnAddInterwikiLang != null) BtnAddInterwikiLang.IsEnabled = true;
                }
                else
                {
                    CmbInterwikiLang.Items.Add(new ComboBoxItem
                    {
                        Content = "(trống)",
                        Tag = ""
                    });
                    CmbInterwikiLang.SelectedIndex = 0;
                    CmbInterwikiLang.IsEnabled = false;
                    if (BtnAddInterwikiLang != null) BtnAddInterwikiLang.IsEnabled = false;
                }
            }

            var matches = Regex.Matches(text, @"\[\[([a-z]{2,3}(?:-[a-z]+)?):([^\]]+)\]\]", RegexOptions.IgnoreCase);

            _interwikiLanguagesList.Clear();

            foreach (Match m in matches)
            {
                string code = m.Groups[1].Value.ToLower();
                string link = m.Value;
                _interwikiLanguagesList.Add(link);
                string name = _interwikiDisplayNames.ContainsKey(code) ? _interwikiDisplayNames[code] : code.ToUpper();

                var row = CreateAssistantInterwikiRow(name, link);
                StackInterwikiRows.Children.Add(row);
            }

            if (TxtInterwikiStatus != null)
            {
                TxtInterwikiStatus.Text = string.Format("Tìm thấy {0} liên kết Interwiki trong bài viết", matches.Count);
            }

            if (matches.Count == 0)
            {
                StackInterwikiRows.Children.Add(CreateAssistantEmptyNotice("Chưa có liên kết Interwiki nào trong bài viết. Hãy chọn ngôn ngữ và bấm 'Thêm'."));
            }
        }

        private string GetTitleFromOtherLanguages(string langCode)
        {
            if (TxtEditorContent == null || string.IsNullOrEmpty(TxtEditorContent.Text) || string.IsNullOrEmpty(langCode)) return null;
            string text = TxtEditorContent.Text;

            string searchContent = text;

            var aliases = new List<string> { langCode };
            if (langCode.Equals("zhs", StringComparison.OrdinalIgnoreCase))
                aliases.AddRange(new[] { "zh-cn", "zh_cn", "zh", "chinese", "zhs_rm" });
            else if (langCode.Equals("zht", StringComparison.OrdinalIgnoreCase))
                aliases.AddRange(new[] { "zh-tw", "zh_tw", "zht_rm" });
            else if (langCode.Equals("ja", StringComparison.OrdinalIgnoreCase))
                aliases.AddRange(new[] { "japanese", "ja_rm" });
            else if (langCode.Equals("ko", StringComparison.OrdinalIgnoreCase))
                aliases.AddRange(new[] { "korean", "ko_rm" });
            else if (langCode.Equals("ru", StringComparison.OrdinalIgnoreCase))
                aliases.AddRange(new[] { "russian", "ru_rm" });
            else if (langCode.Equals("de", StringComparison.OrdinalIgnoreCase))
                aliases.AddRange(new[] { "german" });
            else if (langCode.Equals("fr", StringComparison.OrdinalIgnoreCase))
                aliases.AddRange(new[] { "french" });
            else if (langCode.Equals("es", StringComparison.OrdinalIgnoreCase))
                aliases.AddRange(new[] { "spanish" });
            else if (langCode.Equals("th", StringComparison.OrdinalIgnoreCase))
                aliases.AddRange(new[] { "thai", "th_rm" });
            else if (langCode.Equals("vi", StringComparison.OrdinalIgnoreCase))
                aliases.AddRange(new[] { "vietnamese" });
            else if (langCode.Equals("id", StringComparison.OrdinalIgnoreCase))
                aliases.AddRange(new[] { "indonesian" });
            else if (langCode.Equals("pt", StringComparison.OrdinalIgnoreCase))
                aliases.AddRange(new[] { "portuguese" });
            else if (langCode.Equals("it", StringComparison.OrdinalIgnoreCase))
                aliases.AddRange(new[] { "italian" });
            else if (langCode.Equals("tr", StringComparison.OrdinalIgnoreCase))
                aliases.AddRange(new[] { "turkish" });
            else if (langCode.Equals("pl", StringComparison.OrdinalIgnoreCase))
                aliases.AddRange(new[] { "polish" });

            foreach (var alias in aliases)
            {
                var mParam = Regex.Match(searchContent, @"\|\s*" + Regex.Escape(alias) + @"\s*=\s*([^\r\n]+)", RegexOptions.IgnoreCase);
                if (mParam.Success)
                {
                    string val = CleanWikiMarkupTitle(mParam.Groups[1].Value);
                    if (!string.IsNullOrEmpty(val)) return val;
                }
            }

            return null;
        }

        private void BtnAddInterwikiLang_Click(object sender, RoutedEventArgs e)
        {
            if (CmbInterwikiLang == null || StackInterwikiRows == null) return;
            var item = CmbInterwikiLang.SelectedItem as ComboBoxItem;
            if (item == null) return;

            string tag = item.Tag != null ? item.Tag.ToString() : "";
            if (string.IsNullOrEmpty(tag)) return;
            string langName = item.Content != null ? item.Content.ToString() : tag;
            
            string otherLangTitle = GetTitleFromOtherLanguages(tag);
            string articleTitle = !string.IsNullOrEmpty(otherLangTitle) 
                ? otherLangTitle 
                : (TxtTitleEn != null && !string.IsNullOrEmpty(TxtTitleEn.Text) && TxtTitleEn.Text != "Hãy nhập tên bài viết..." && TxtTitleEn.Text != "Hãy nhập tên một bài viết hoặc link..." && TxtTitleEn.Text != "Tên bài Anh..." 
                    ? ExtractTitleFromUrlOrInput(TxtTitleEn.Text) 
                    : "Tên_Bài_Viết");

            string newLink = string.Format("[[{0}:{1}]]", tag, articleTitle);
            _interwikiLanguagesList.Add(newLink);

            var row = CreateAssistantInterwikiRow(langName, newLink);
            StackInterwikiRows.Children.Add(row);

            if (TxtInterwikiStatus != null)
            {
                TxtInterwikiStatus.Text = string.Format("Đang hiển thị {0} liên kết Interwiki trong bài viết", _interwikiLanguagesList.Count);
            }
            if (TxtStatus != null)
            {
                TxtStatus.Text = !string.IsNullOrEmpty(otherLangTitle)
                    ? string.Format("Đã thêm Interwiki [{0}] từ Other Languages: {1}", tag, otherLangTitle)
                    : string.Format("Đã thêm Interwiki [{0}]: {1}", tag, articleTitle);
            }
        }

        private void BtnAddAllFromOtherLang_Click(object sender, RoutedEventArgs e)
        {
            if (StackInterwikiRows == null) return;
            string text = TxtEditorContent != null ? TxtEditorContent.Text : "";
            var mBlock = Regex.Match(text, @"\{\{\s*Other\s+Languages\b([\s\S]*?)\}\}", RegexOptions.IgnoreCase);
            if (!mBlock.Success)
            {
                ShowNotification("Không tìm thấy bản mẫu {{Other Languages}} trong bài viết!", "Interwiki", NotificationType.Warning);
                return;
            }

            var dictNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "de", "Tiếng Đức" }, { "en", "Tiếng Anh" }, { "es", "Tây Ban Nha" },
                { "fr", "Tiếng Pháp" }, { "id", "Indonesia" }, { "it", "Tiếng Ý" },
                { "ja", "Tiếng Nhật" }, { "ko", "Tiếng Hàn" }, { "pl", "Tiếng Ba Lan" },
                { "pt", "Bồ Đào Nha" }, { "ru", "Tiếng Nga" }, { "th", "Tiếng Thái" },
                { "tr", "Thổ Nhĩ Kỳ" }, { "zhs", "Tiếng Trung (Giản thể)" },
                { "zht", "Tiếng Trung (Phồn thể)" }, { "vi", "Tiếng Việt" }
            };

            int addedCount = 0;
            var matches = Regex.Matches(mBlock.Groups[1].Value, @"\|\s*([a-zA-Z0-9_-]+)\s*=\s*([^\r\n\|\}]+)");
            foreach (Match m in matches)
            {
                string key = m.Groups[1].Value.Trim().ToLower();
                string val = m.Groups[2].Value.Trim();
                val = Regex.Replace(val, @"<!--.*?-->", "").Trim();
                if (string.IsNullOrEmpty(val) || key.EndsWith("_rm") || key.EndsWith("_tl")) continue;

                string tag = key;
                if (dictNames.ContainsKey(key))
                {
                    string newLink = string.Format("[[{0}:{1}]]", tag, val);
                    bool alreadyExists = false;
                    foreach (var link in _interwikiLanguagesList)
                    {
                        if (link.StartsWith("[[" + tag + ":", StringComparison.OrdinalIgnoreCase)) { alreadyExists = true; break; }
                    }

                    if (!alreadyExists)
                    {
                        _interwikiLanguagesList.Add(newLink);
                        var row = CreateAssistantInterwikiRow(dictNames[key], newLink);
                        StackInterwikiRows.Children.Add(row);
                        addedCount++;
                    }
                }
            }

            if (TxtInterwikiStatus != null)
            {
                TxtInterwikiStatus.Text = string.Format("Đang hiển thị {0} liên kết Interwiki trong bài viết", _interwikiLanguagesList.Count);
            }
            if (TxtStatus != null)
            {
                TxtStatus.Text = string.Format("Đã tự động thêm {0} liên kết từ Other Languages thành công!", addedCount);
            }
        }

        private void ChkInterwikiSelectAll_Click(object sender, RoutedEventArgs e)
        {
            if (StackInterwikiRows == null) return;
            bool isChecked = ChkInterwikiSelectAll != null && ChkInterwikiSelectAll.IsChecked == true;
            foreach (var child in StackInterwikiRows.Children)
            {
                var border = child as Border;
                if (border == null) continue;
                var grid = border.Child as Grid;
                if (grid == null) continue;
                foreach (UIElement elem in grid.Children)
                {
                    var chk = elem as CheckBox;
                    if (chk != null)
                    {
                        chk.IsChecked = isChecked;
                        break;
                    }
                }
            }
        }

        private void BtnApplyAllInterwiki_Click(object sender, RoutedEventArgs e)
        {
            if (TxtEditorContent == null) return;
            string text = TxtEditorContent.Text;

            text = Regex.Replace(text, @"\[\[[a-z]{2,3}(?:-[a-z]+)?:[^\]]+\]\]\r?\n?", "");
            text = text.TrimEnd();

            var linksToAppend = new List<string>();
            foreach (var child in StackInterwikiRows.Children)
            {
                var border = child as Border;
                if (border == null) continue;
                var grid = border.Child as Grid;
                if (grid == null) continue;

                CheckBox chk = null;
                TextBox linkBox = null;
                TextBlock linkTb = null;
                foreach (UIElement elem in grid.Children)
                {
                    if (elem is CheckBox) chk = (CheckBox)elem;
                    else if (Grid.GetColumn(elem) == 2)
                    {
                        linkBox = elem as TextBox;
                        linkTb = elem as TextBlock;
                    }
                }
                if (chk != null && chk.IsChecked != true) continue;
                string linkVal = linkBox != null ? linkBox.Text : (linkTb != null ? linkTb.Text : null);
                if (!string.IsNullOrEmpty(linkVal))
                {
                    linksToAppend.Add(linkVal.Trim());
                }
            }

            if (linksToAppend.Count > 0)
            {
                text += "\n\n" + string.Join("\n", linksToAppend.ToArray());
            }

            _textBeforeInterwikiApply = TxtEditorContent.Text;

            TxtEditorContent.Text = text;
            UpdateAllAssistantRevertButtons();
            if (TxtStatus != null) TxtStatus.Text = string.Format("✓ Đã cập nhật {0} liên kết Interwiki vào cuối bài viết!", linksToAppend.Count);
        }

        private string _textBeforeInterwikiApply = null;
        private void BtnInterwikiRevert_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_textBeforeInterwikiApply) || TxtEditorContent == null)
            {
                ShowNotification("Chưa có thay đổi Interwiki nào để khôi phục!", "Khôi Phục Interwiki", NotificationType.Warning);
                return;
            }
            TxtEditorContent.Text = _textBeforeInterwikiApply;
            _textBeforeInterwikiApply = null;
            _assistantAppliedInterwiki.Clear();
            UpdateAllAssistantRevertButtons();
            InvalidateAssistantTabCache("interwiki");
            LoadAssistantInterwiki();
            ShowNotification("Đã hoàn tác liên kết Interwiki về trước khi áp dụng!", "Khôi Phục Interwiki", NotificationType.Success);
            if (TxtStatus != null) TxtStatus.Text = "Đã hoàn tác liên kết Interwiki về trước khi áp dụng!";
        }

        // ==================== 4. INFOBOX TAB ====================
        private static readonly HashSet<string> _infoboxOtherLangKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "en", "zhs", "zht", "ja", "ko", "es", "fr", "ru", "th", "vi", "de", "id", "pt", "tr", "it", "uk", "pl", "ms",
            "other_languages", "other_lang", "other languages"
        };

        private static bool ShouldSkipInfoboxParam(string key, string val)
        {
            if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(val)) return true;
            if (!Regex.IsMatch(key.Trim(), @"^[A-Za-z0-9_\-\s]+$")) return true;
            if (_infoboxOtherLangKeys.Contains(key)) return true;
            if (val.IndexOf(".png", StringComparison.OrdinalIgnoreCase) >= 0 ||
                key.IndexOf("png", StringComparison.OrdinalIgnoreCase) >= 0 ||
                Regex.IsMatch(val, @"\.(?:png|jpg|jpeg|webp|gif|svg)\b", RegexOptions.IgnoreCase))
            {
                return true;
            }
            string trimmed = val.Trim();
            if (Regex.IsMatch(trimmed, @"^[\d\s.,:%+\-*/]+$")) return true;
            if (Regex.IsMatch(trimmed, @"^#[0-9a-fA-F]{3,8}$")) return true;

            // Bỏ qua tham số Infobox nếu toàn bộ nội dung chỉ gồm [[Wikilink]] và/hoặc {{Bản mẫu}} đã xử lý ở các tab trên
            if (trimmed.Contains("[[") || trimmed.Contains("{{"))
            {
                string remainder = trimmed;
                var topTemplates = ExtractTopLevelTemplates(remainder);
                foreach (var tMatch in topTemplates)
                {
                    string full = tMatch.Item1;
                    string inner = tMatch.Item2;
                    string tName = inner.Split('|')[0].Trim();
                    if (!AssistantRuleService.Instance.IsTemplateExcluded(tName, inner) &&
                        !ShouldSkipInlineTemplateInLine(trimmed, full, tName))
                    {
                        remainder = remainder.Replace(full, " ");
                    }
                }
                remainder = Regex.Replace(remainder, @"\[\[[\s\S]*?\]\]", " ");
                remainder = Regex.Replace(remainder, @"<ref\b[^>]*>[\s\S]*?</ref>|<ref\b[^/>]*/>|<br\s*/?>", " ", RegexOptions.IgnoreCase);
                if (!Regex.IsMatch(remainder, @"[A-Za-zÀ-ỹ]"))
                {
                    return true;
                }
            }
            return false;
        }

        private void LoadAssistantInfobox()
        {
            var ignored = LoadAssistantInfoboxAsync();
        }

        private async Task LoadAssistantInfoboxAsync()
        {
            if (StackInfoboxRows != null) StackInfoboxRows.Children.Clear();
            if (StackInfoboxNeedInput != null) StackInfoboxNeedInput.Children.Clear();
            if (StackInfoboxMatched != null) StackInfoboxMatched.Children.Clear();

            string text = GetAssistantWorkingText();
            string[] lines = text.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);

            var matches = new List<Tuple<int, string, string, string>>();
            var termsToLookup = new List<string>();

            int skipInfoboxTplDepth = 0;
            bool inTable = false;

            for (int i = 0; i < lines.Length; i++)
            {
                string rawLine = lines[i];
                string tr = rawLine.Trim();

                if (tr.StartsWith("{|")) { inTable = true; continue; }
                if (inTable)
                {
                    if (tr.StartsWith("|}") || tr.Contains("|}")) inTable = false;
                    continue;
                }

                if (skipInfoboxTplDepth == 0 && Regex.IsMatch(tr, @"^\{\{\s*(?:(?:Other\s+Languages|Change\s+History|Navigation|Navbox|Card\s+Table|Enemy\s+Attacks)\b|VO\s*/|[^|{}]*\bNavbox\b)", RegexOptions.IgnoreCase))
                {
                    int openB = Regex.Matches(rawLine, @"\{\{").Count;
                    int closeB = Regex.Matches(rawLine, @"\}\}").Count;
                    skipInfoboxTplDepth = Math.Max(0, openB - closeB);
                    continue;
                }

                if (skipInfoboxTplDepth > 0)
                {
                    int openB = Regex.Matches(rawLine, @"\{\{").Count;
                    int closeB = Regex.Matches(rawLine, @"\}\}").Count;
                    skipInfoboxTplDepth += openB - closeB;
                    if (skipInfoboxTplDepth < 0) skipInfoboxTplDepth = 0;
                    continue;
                }

                var match = Regex.Match(rawLine, @"^\s*\|\s*([^=\r\n]+)=(.*)$");
                if (match.Success)
                {
                    string key = match.Groups[1].Value.Trim();
                    string val = match.Groups[2].Value.Trim();

                    if (ShouldSkipInfoboxParam(key, val)) continue;

                    matches.Add(Tuple.Create(i + 1, rawLine, key, val));
                }
            }

            if (TxtInfoboxStatus != null)
            {
                TxtInfoboxStatus.Text = string.Format("Tìm thấy {0} tham số Infobox trong bài viết", matches.Count);
            }

            if (matches.Count == 0)
            {
                if (TxtInfoboxNeedInputBadge != null) TxtInfoboxNeedInputBadge.Text = "0 mục";
                if (TxtInfoboxMatchedBadge != null) TxtInfoboxMatchedBadge.Text = "0 mục";
                if (TxtSectionInfoboxBadge != null) TxtSectionInfoboxBadge.Text = "0 mục";
                if (GroupInfoboxNeedInput != null) GroupInfoboxNeedInput.Visibility = Visibility.Collapsed;
                if (GroupInfoboxMatched != null) GroupInfoboxMatched.Visibility = Visibility.Collapsed;
                return;
            }

            int infIdx = 0;
            foreach (var item in matches)
            {
                infIdx++;
                int lineNum = item.Item1;
                string fullLine = item.Item2;
                string key = item.Item3;
                string val = item.Item4;

                string draftKey = string.Format("#{0}_{1}", lineNum, key);
                if (!_assistantInfoboxOriginals.ContainsKey(draftKey))
                {
                    _assistantInfoboxOriginals[draftKey] = val;
                }

                string originalEnVal = _assistantInfoboxOriginals[draftKey];
                string viVal = "";
                if (_assistantInfoboxDrafts.ContainsKey(draftKey))
                {
                    viVal = _assistantInfoboxDrafts[draftKey];
                }
                else if (val != originalEnVal && !string.IsNullOrEmpty(val))
                {
                    viVal = val;
                    _assistantInfoboxDrafts[draftKey] = val;
                }

                string curFullLine = fullLine;
                var card = CreateAssistantInfoboxCard(lineNum, curFullLine, key, originalEnVal, viVal, (newVal) =>
                {
                    _assistantInfoboxDrafts[draftKey] = newVal;
                    _assistantAppliedInfobox.Add(draftKey);
                    if (TxtEditorContent != null)
                    {
                        string fullText = TxtEditorContent.Text ?? "";
                        string[] allLines = fullText.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
                        int lineIdx = lineNum - 1;
                        string appliedVal = Backend.DatabaseService.ReattachTrailingRefTags(originalEnVal, newVal);
                        appliedVal = ApplyTranslatedTemplatesToString(ApplyTranslatedWikilinksToString(appliedVal));
                        string newLine = ReplaceInfoboxLineValue(curFullLine, key, appliedVal);

                        if (lineIdx >= 0 && lineIdx < allLines.Length)
                        {
                            allLines[lineIdx] = newLine;
                            TxtEditorContent.Text = string.Join("\n", allLines);
            UpdateAllAssistantRevertButtons();
                            curFullLine = newLine;
                        }
                        else if (!string.IsNullOrEmpty(curFullLine) && fullText.Contains(curFullLine))
                        {
                            TxtEditorContent.Text = fullText.Replace(curFullLine, newLine);
                            curFullLine = newLine;
                        }

                        if (TxtStatus != null)
                            TxtStatus.Text = string.Format("✓ Đã cập nhật tham số Infobox dòng {0} (| {1}) thành công!", lineNum, key);
                    }
                }, traDbTerms: originalEnVal);

                if (!string.IsNullOrEmpty(viVal) && viVal != originalEnVal)
                {
                    if (StackInfoboxMatched != null) StackInfoboxMatched.Children.Add(card);
                }
                else
                {
                    if (StackInfoboxNeedInput != null) StackInfoboxNeedInput.Children.Add(card);
                }

                if (infIdx % 5 == 0)
                {
                    await Task.Delay(1);
                }
            }

            if (TxtInfoboxNeedInputBadge != null && StackInfoboxNeedInput != null)
                TxtInfoboxNeedInputBadge.Text = string.Format("{0} mục", StackInfoboxNeedInput.Children.Count);
            if (TxtInfoboxMatchedBadge != null && StackInfoboxMatched != null)
                TxtInfoboxMatchedBadge.Text = string.Format("{0} mục", StackInfoboxMatched.Children.Count);
        }

        private void BtnToggleInfoboxNeedInput_Click(object sender, MouseButtonEventArgs e)
        {
            if (ContainerInfoboxNeedInput == null) return;
            bool isVisible = ContainerInfoboxNeedInput.Visibility == Visibility.Visible;
            ContainerInfoboxNeedInput.Visibility = isVisible ? Visibility.Collapsed : Visibility.Visible;
            if (BtnToggleInfoboxNeedInput != null) BtnToggleInfoboxNeedInput.Text = isVisible ? "[Hiện]" : "[Ẩn]";
        }

        private void BtnToggleInfoboxMatched_Click(object sender, MouseButtonEventArgs e)
        {
            if (ContainerInfoboxMatched == null) return;
            bool isVisible = ContainerInfoboxMatched.Visibility == Visibility.Visible;
            ContainerInfoboxMatched.Visibility = isVisible ? Visibility.Collapsed : Visibility.Visible;
            if (BtnToggleInfoboxMatched != null) BtnToggleInfoboxMatched.Text = isVisible ? "[Hiện]" : "[Ẩn]";
        }

        private void ChkInfoboxNeedInputSelectAll_Click(object sender, RoutedEventArgs e)
        {
            if (StackInfoboxNeedInput == null) return;
            bool isChecked = ChkInfoboxNeedInputSelectAll != null && ChkInfoboxNeedInputSelectAll.IsChecked == true;
            foreach (UIElement child in StackInfoboxNeedInput.Children)
            {
                var border = child as Border;
                if (border == null) continue;
                var cardData = border.Tag as AssistantInfoboxCardData;
                if (cardData != null && cardData.ChkBox != null)
                {
                    cardData.ChkBox.IsChecked = isChecked;
                }
            }
        }

        private void ChkInfoboxMatchedSelectAll_Click(object sender, RoutedEventArgs e)
        {
            if (StackInfoboxMatched == null) return;
            bool isChecked = ChkInfoboxMatchedSelectAll != null && ChkInfoboxMatchedSelectAll.IsChecked == true;
            foreach (UIElement child in StackInfoboxMatched.Children)
            {
                var border = child as Border;
                if (border == null) continue;
                var cardData = border.Tag as AssistantInfoboxCardData;
                if (cardData != null && cardData.ChkBox != null)
                {
                    cardData.ChkBox.IsChecked = isChecked;
                }
            }
        }

        public async Task<int> RunAutoLookupWikilinksAllAsync()
        {
            var candidates = new List<Border>();
            if (StackWikilinkNeedInput != null && StackWikilinkNeedInput.Children.Count > 0)
            {
                foreach (UIElement elem in StackWikilinkNeedInput.Children)
                {
                    var card = elem as Border;
                    if (card != null) candidates.Add(card);
                }
            }
            if (StackWikilinkRows != null && StackWikilinkRows.Children.Count > 0)
            {
                foreach (UIElement elem in StackWikilinkRows.Children)
                {
                    var card = elem as Border;
                    if (card != null && !candidates.Contains(card)) candidates.Add(card);
                }
            }

            int matched = 0;
            var toMove = new List<Border>();

            for (int i = 0; i < candidates.Count; i++)
            {
                var border = candidates[i];
                var tuple = border.Tag as Tuple<string, string, string>;
                if (tuple == null) continue;

                string fullMatch = tuple.Item1;
                string target = tuple.Item2;
                string label = tuple.Item3;

                // VỪA SEARCH CSDL TRỰC TIẾP
                string tFound = await Task.Run(() => LookupSingleTerm(target));
                if (!string.IsNullOrEmpty(tFound))
                {
                    _assistantWikilinkMap[target] = tFound;
                }

                // CẬP NHẬT GIAO DIỆN NGAY LẬP TỨC
                var grid = border.Child as Grid;
                if (grid != null)
                {
                    foreach (UIElement elem in grid.Children)
                    {
                        if (Grid.GetColumn(elem) == 3 && elem is StackPanel)
                        {
                            var sp = (StackPanel)elem;
                            foreach (UIElement sub in sp.Children)
                            {
                                var bIn = sub as Border;
                                if (bIn != null && bIn.Child is Grid)
                                {
                                    var gIn = (Grid)bIn.Child;
                                    foreach (UIElement ge in gIn.Children)
                                    {
                                        var tb = ge as TextBox;
                                        if (tb != null)
                                        {
                                            if (tb.Tag as string == "wikilink_target" && !string.IsNullOrEmpty(tFound))
                                                tb.Text = tFound;
                                        }
                                    }
                                }
                            }
                        }
                    }
                }

                bool isFullyMatched = !string.IsNullOrEmpty(tFound);

                if (isFullyMatched)
                {
                    matched++;
                    toMove.Add(border);
                }

                // CẬP NHẬT TIẾN ĐỘ LIVE-TIME THEO KẾT QUẢ SEARCH
                if (_isAutoLookupRunning)
                {
                    int cur = _lookupBaseStep + i + 1;
                    UpdateLookupRunningProgress(cur, _lookupTotalSteps, "Wikilink", _lookupTotalMatched + matched);
                    await Task.Delay(1);
                }
            }

            if (StackWikilinkNeedInput != null && StackWikilinkMatched != null)
            {
                foreach (var b in toMove)
                {
                    if (StackWikilinkNeedInput.Children.Contains(b))
                    {
                        StackWikilinkNeedInput.Children.Remove(b);
                        StackWikilinkMatched.Children.Add(b);
                    }
                }
            }

            if (!_isAutoLookupRunning)
            {
                UpdateWikilinkProgressState();
            }
            return matched;
        }

        public async Task<int> RunAutoLookupInfoboxAllAsync()
        {
            var sourcePanel = StackInfoboxNeedInput != null ? StackInfoboxNeedInput : StackInfoboxRows;
            if (sourcePanel == null || sourcePanel.Children.Count == 0) return 0;
            var itemsToLookup = new List<AssistantInfoboxCardData>();
            foreach (UIElement child in sourcePanel.Children)
            {
                var border = child as Border;
                if (border == null) continue;
                var cardData = border.Tag as AssistantInfoboxCardData;
                if (cardData != null && cardData.ViBox != null && !string.IsNullOrWhiteSpace(cardData.EnVal))
                {
                    itemsToLookup.Add(cardData);
                }
            }

            if (itemsToLookup.Count == 0) return 0;

            int matched = 0;
            var toMove = new List<AssistantInfoboxCardData>();

            for (int i = 0; i < itemsToLookup.Count; i++)
            {
                var itm = itemsToLookup[i];
                string raw = itm.EnVal.Trim();

                // VỪA SEARCH CSDL TRỰC TIẾP
                string res = await Task.Run(() =>
                {
                    string r = null;
                    var bulk = GetBulkTranslationsWithPriority(new List<string> { raw });
                    if (bulk != null && bulk.ContainsKey(raw) && !string.IsNullOrEmpty(bulk[raw]))
                    {
                        r = bulk[raw];
                    }
                    else
                    {
                        try { r = LookupInfoboxContentSmart(raw); } catch { }
                    }
                    return r;
                });

                // CẬP NHẬT GIAO DIỆN VÀ TIẾN ĐỘ NGAY LẬP TỨC
                if (!string.IsNullOrEmpty(res))
                {
                    string cleanRes, dummyRefs;
                    Backend.DatabaseService.SplitTrailingRefTags(res, out cleanRes, out dummyRefs);
                    res = !string.IsNullOrEmpty(cleanRes) ? cleanRes : res;
                    res = AutoWrapKnownWikilinksInProse(itm.EnVal, res);
                    itm.ViBox.Text = res;
                    string draftKey = string.Format("#{0}_{1}", itm.LineNum, itm.Key);
                    _assistantInfoboxDrafts[draftKey] = res;
                    matched++;
                    toMove.Add(itm);
                }

                if (_isAutoLookupRunning)
                {
                    int cur = _lookupBaseStep + i + 1;
                    UpdateLookupRunningProgress(cur, _lookupTotalSteps, "Infobox", _lookupTotalMatched + matched);
                    await Task.Delay(1);
                }
            }

            if (StackInfoboxNeedInput != null && StackInfoboxMatched != null)
            {
                foreach (var itm in toMove)
                {
                    if (itm.CardBorder != null && StackInfoboxNeedInput.Children.Contains(itm.CardBorder))
                    {
                        StackInfoboxNeedInput.Children.Remove(itm.CardBorder);
                        StackInfoboxMatched.Children.Add(itm.CardBorder);
                    }
                }
                if (TxtInfoboxNeedInputBadge != null) TxtInfoboxNeedInputBadge.Text = string.Format("{0} mục", StackInfoboxNeedInput.Children.Count);
                if (TxtInfoboxMatchedBadge != null) TxtInfoboxMatchedBadge.Text = string.Format("{0} mục", StackInfoboxMatched.Children.Count);
            }

            return matched;
        }

                private string LookupInfoboxContentSmart(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";

            var mLinks = Regex.Matches(raw, @"\[\[([\s\S]*?)\]\]");
            if (mLinks.Count > 0)
            {
                string transStr = raw;
                foreach (Match m in mLinks)
                {
                    string inner = m.Groups[1].Value.Trim();
                    string target = inner;
                    string label = inner;
                    if (inner.Contains("|"))
                    {
                        var parts = inner.Split(new[] { '|' }, 2);
                        target = parts[0].Trim();
                        label = parts[1].Trim();
                    }
                    string viTarget = LookupTermWithPriority(target) ?? target;
                    string viLabel = LookupTermWithPriority(label) ?? label;
                    string newLink = (viTarget == viLabel) ? string.Format("[[{0}]]", viTarget) : string.Format("[[{0}|{1}]]", viTarget, viLabel);
                    transStr = transStr.Replace(m.Value, newLink);
                }
                if (transStr != raw) return transStr;
            }

            string clean = StripWikilinksForSearch(raw.Trim());
            string singleMatch = LookupTermWithPriority(clean);
            if (!string.IsNullOrEmpty(singleMatch)) return singleMatch;

            var delimiters = new[] { ';', ',', '\n', '\r', '|', '/', '•' };
            if (clean.IndexOfAny(delimiters) >= 0)
            {
                var parts = clean.Split(delimiters, StringSplitOptions.RemoveEmptyEntries);
                var subTerms = new List<string>();
                foreach (var p in parts)
                {
                    string cp = p.Trim();
                    if (!string.IsNullOrEmpty(cp) && !subTerms.Contains(cp)) subTerms.Add(cp);
                }
                if (subTerms.Count > 0)
                {
                    var dbMap = GetBulkTranslationsWithPriority(subTerms);
                    if (dbMap != null && dbMap.Count > 0)
                    {
                        string replaced = clean;
                        foreach (var kv in dbMap)
                        {
                            if (!string.IsNullOrEmpty(kv.Key) && !string.IsNullOrEmpty(kv.Value))
                            {
                                replaced = Regex.Replace(replaced, @"(?<!\w)" + Regex.Escape(kv.Key) + @"(?!\w)", kv.Value, RegexOptions.IgnoreCase);
                            }
                        }
                        if (replaced != clean) return replaced;
                    }
                }
            }

            return "";
        }

private class AssistantInfoboxCardData
        {
            public int LineNum { get; set; }
            public string FullLine { get; set; }
            public string Key { get; set; }
            public string EnVal { get; set; }
            public TextBox ViBox { get; set; }
            public CheckBox ChkBox { get; set; }
            public Button ApplyBtn { get; set; }
            public Border CardBorder { get; set; }
        }

        private Border CreateAssistantInfoboxCard(
            int lineNum,
            string fullLine,
            string key,
            string enVal,
            string viDefaultVal,
            Action<string> onApply,
            string traDbTerms = null)
        {
            bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;

            var border = new Border
            {
                Background = Brushes.Transparent,
                BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#e2e8f0")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2d2d2d")),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(12, 7, 12, 7)
            };

            var grid = CreateAssistantColumnGrid(hasThirdCol: true, thirdColWidth: 140);

            // Cột 0: CheckBox
            var chkCard = new CheckBox
            {
                IsChecked = true,
                Visibility = Visibility.Collapsed,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Style = TryFindResource("ModernCardCheckBox") as Style
            };
            Grid.SetColumn(chkCard, 0);
            grid.Children.Add(chkCard);

            // Cột 1: Badge Dòng
            var badgeBorder = new Border
            {
                Background = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#eff6ff")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1e293b")),
                BorderBrush = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#bfdbfe")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(5, 1, 5, 1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = string.Format("#{0}", lineNum),
                    Foreground = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0284c7")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#60a5fa")),
                    FontSize = 10.5,
                    FontWeight = FontWeights.Bold
                }
            };
            MakeLineBadgeClickable(badgeBorder, lineNum, () => enVal);
            Grid.SetColumn(badgeBorder, 1);
            grid.Children.Add(badgeBorder);

            // Cột 2: Cột Tham số (| key =)
            var tbKey = new TextBlock
            {
                Text = "| " + key + " =",
                Foreground = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#d97706")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#fbbf24")),
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                FontFamily = new FontFamily("Consolas, Segoe UI"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 6, 0)
            };
            Grid.SetColumn(tbKey, 2);
            grid.Children.Add(tbKey);

            // Cột 3: Cột Tiếng Anh (enVal) - ẩn thẻ <ref> khi hiển thị vì <ref> đã được tách sang Văn bản thường
            string displayEnVal = (!string.IsNullOrEmpty(enVal) && enVal.IndexOf("<ref", StringComparison.OrdinalIgnoreCase) >= 0)
                ? Regex.Replace(Regex.Replace(enVal, @"<ref\b[^>]*>[\s\S]*?</ref>|<ref\b[^>]*/>", "", RegexOptions.IgnoreCase), @"\s{2,}", " ").Trim()
                : enVal;
            var tbEnVal = CreateAssistantFlatEnTextBox(displayEnVal, isItalicEmpty: true);
            tbEnVal.Margin = new Thickness(6, 0, 6, 0);
            tbEnVal.ToolTip = CreateAssistantToolTip(string.Format("| {0} = {1}", key, enVal), false);
            Grid.SetColumn(tbEnVal, 3);
            grid.Children.Add(tbEnVal);

            // Cột 4: Cột Dịch (Tiếng Việt)
            string cleanViDefault = viDefaultVal ?? "";
            if (cleanViDefault.IndexOf("<ref", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                string strippedVi, dummyRefs;
                Backend.DatabaseService.SplitTrailingRefTags(cleanViDefault, out strippedVi, out dummyRefs);
                if (!string.IsNullOrEmpty(strippedVi)) cleanViDefault = strippedVi;
            }
            TextBox txtVi;
            var viBoxBorder = CreateAssistantFlatViInput(cleanViDefault, "Nhập văn bản tiếng Việt...", border, out txtVi);
            AttachSmartDropTarget(txtVi);
            string draftKey = string.Format("#{0}_{1}", lineNum, key);
            txtVi.TextChanged += (s, ev) =>
            {
                _assistantInfoboxDrafts[draftKey] = txtVi.Text;
                if (!_isAutoLookupRunning) UpdateAutoProgressState();
            };
            Grid.SetColumn(viBoxBorder, 4);
            grid.Children.Add(viBoxBorder);

            AttachAssistantViContextMenu(
                txtVi,
                () => enVal,
                lineNum,
                () =>
                {
                    if (onApply != null) onApply(txtVi.Text);
                    border.Opacity = 0.5;
                },
                null,
                border);

            var noteTray = BuildParentheticalNoteTray(txtVi, enVal, isLight);
            if (noteTray != null)
            {
                noteTray.Margin = new Thickness(6, 4, 6, 0);
                var trayGrid = CreateAssistantColumnGrid(hasThirdCol: true, thirdColWidth: 140);
                Grid.SetColumn(noteTray, 4);
                trayGrid.Children.Add(noteTray);
                var rowStack = new StackPanel { Orientation = Orientation.Vertical };
                rowStack.Children.Add(grid);
                rowStack.Children.Add(trayGrid);
                border.Child = rowStack;
            }
            else
            {
                border.Child = grid;
            }

            if (_assistantAppliedInfobox.Contains(draftKey))
            {
                border.Opacity = 0.5;
            }

            border.Tag = new AssistantInfoboxCardData
            {
                LineNum = lineNum,
                FullLine = fullLine,
                Key = key,
                EnVal = enVal,
                ViBox = txtVi,
                ChkBox = chkCard,
                CardBorder = border
            };

            return border;
        }

        private static string ReplaceInfoboxLineValue(string origLine, string key, string newVal)
        {
            if (!string.IsNullOrEmpty(origLine))
            {
                var m = Regex.Match(origLine, @"^(\s*\|\s*[^=\r\n]+=\s*)(.*)$");
                if (m.Success)
                {
                    return m.Groups[1].Value + newVal;
                }
            }
            return string.Format("| {0} = {1}", key, newVal);
        }

        private bool _isSyncingInfoboxBoxes = false;

        private IEnumerable<Border> GetAllInfoboxRowBorders()
        {
            var panels = new[] { StackInfoboxNeedInput, StackInfoboxMatched, StackInfoboxRows };
            foreach (var panel in panels)
            {
                if (panel == null) continue;
                foreach (var child in panel.Children)
                {
                    var border = child as Border;
                    if (border != null) yield return border;
                }
            }
        }

        private void SyncWikilinksAndTemplatesToInfoboxBoxes()
        {
            if (_isSyncingInfoboxBoxes) return;
            _isSyncingInfoboxBoxes = true;
            try
            {
                foreach (var border in GetAllInfoboxRowBorders())
                {
                    var data = border.Tag as AssistantInfoboxCardData;
                    if (data == null || data.ViBox == null) continue;
                    string curText = data.ViBox.Text;
                    if (string.IsNullOrWhiteSpace(curText)) continue;

                    string synced = ApplyTranslatedTemplatesToString(ApplyTranslatedWikilinksToString(curText));
                    if (synced != curText)
                    {
                        data.ViBox.Text = synced;
                        string draftKey = string.Format("#{0}_{1}", data.LineNum, data.Key);
                        _assistantInfoboxDrafts[draftKey] = synced;
                    }
                }
            }
            finally
            {
                _isSyncingInfoboxBoxes = false;
            }
        }

        private void ChkInfoboxSelectAll_Click(object sender, RoutedEventArgs e)
        {
            bool isChecked = ChkInfoboxSelectAll != null && ChkInfoboxSelectAll.IsChecked == true;
            foreach (var border in GetAllInfoboxRowBorders())
            {
                var data = border.Tag as AssistantInfoboxCardData;
                if (data != null && data.ChkBox != null)
                {
                    data.ChkBox.IsChecked = isChecked;
                }
            }
        }

        private async void BtnApplyAllInfobox_Click(object sender, RoutedEventArgs e)
        {
            if (TxtEditorContent == null) return;
            string fullText = TxtEditorContent.Text ?? "";
            string[] allLines = fullText.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
            int count = 0;

            foreach (var border in GetAllInfoboxRowBorders())
            {
                var data = border.Tag as AssistantInfoboxCardData;
                if (data != null && data.ViBox != null)
                {
                    if (data.ChkBox != null && data.ChkBox.IsChecked != true) continue;
                    string newVal = data.ViBox.Text;
                    if (string.IsNullOrWhiteSpace(newVal))
                    {
                        // Chưa điền -> Bỏ qua, giữ nguyên không làm mờ/đen
                        if (data.CardBorder != null) data.CardBorder.Opacity = 1.0;
                        continue;
                    }
                    int lineIdx = data.LineNum - 1;
                    string appliedVal = Backend.DatabaseService.ReattachTrailingRefTags(data.EnVal, newVal);
                    appliedVal = ApplyTranslatedTemplatesToString(ApplyTranslatedWikilinksToString(appliedVal));
                    string existingLine = (lineIdx >= 0 && lineIdx < allLines.Length) ? allLines[lineIdx] : data.FullLine;
                    string newLine = ReplaceInfoboxLineValue(existingLine, data.Key, appliedVal);

                    string draftKey = string.Format("#{0}_{1}", data.LineNum, data.Key);
                    _assistantAppliedInfobox.Add(draftKey);
                    _assistantInfoboxDrafts[draftKey] = newVal;

                    if (lineIdx >= 0 && lineIdx < allLines.Length)
                    {
                        allLines[lineIdx] = newLine;
                        data.FullLine = newLine;
                        count++;
                    }

                    if (data.ChkBox != null) data.ChkBox.IsChecked = false;
                    if (data.CardBorder != null) data.CardBorder.Opacity = 0.45;

                    if (data.ApplyBtn != null)
                    {
                        data.ApplyBtn.Content = "✓ Đã áp dụng";
                        data.ApplyBtn.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#14532d"));
                        data.ApplyBtn.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#22c55e"));
                        data.ApplyBtn.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#86efac"));
                    }
                    if (data.CardBorder != null)
                    {
                        data.CardBorder.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#15803d"));
                    }
                }
            }

            _textBeforeInfoboxApply = fullText;

            TxtEditorContent.Text = string.Join("\n", allLines);
            UpdateAllAssistantRevertButtons();

            if (TxtStatus != null) 
                TxtStatus.Text = string.Format("✓ Đã áp dụng {0} tham số Infobox vào bài viết!", count);
            if (TxtInfoboxStatus != null)
                TxtInfoboxStatus.Text = string.Format("Đã áp dụng thành công {0} tham số Infobox vào bài viết", count);

            if (BtnApplyAllInfobox != null)
            {
                object originalContent = BtnApplyAllInfobox.Content;
                var origBg = BtnApplyAllInfobox.Background;
                var origBorder = BtnApplyAllInfobox.BorderBrush;

                BtnApplyAllInfobox.Content = "✓ Đã áp dụng";
                BtnApplyAllInfobox.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#15803d"));
                BtnApplyAllInfobox.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#22c55e"));

                await Task.Delay(2000);

                BtnApplyAllInfobox.Content = originalContent;
                BtnApplyAllInfobox.Background = origBg;
                BtnApplyAllInfobox.BorderBrush = origBorder;
            }
        }

        private string _textBeforeInfoboxApply = null;
        private void BtnInfoboxRevert_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_textBeforeInfoboxApply) || TxtEditorContent == null)
            {
                ShowNotification("Chưa có thay đổi Infobox nào để khôi phục!", "Khôi Phục Infobox", NotificationType.Warning);
                return;
            }
            TxtEditorContent.Text = _textBeforeInfoboxApply;
            _textBeforeInfoboxApply = null;
            _assistantAppliedInfobox.Clear();
            UpdateAllAssistantRevertButtons();
            InvalidateAssistantTabCache("infobox");
            LoadAssistantInfobox();
            ShowNotification("Đã hoàn tác tham số Infobox về trước khi áp dụng!", "Khôi Phục Infobox", NotificationType.Success);
            if (TxtStatus != null) TxtStatus.Text = "Đã hoàn tác tham số Infobox về trước khi áp dụng!";
        }

        // ==================== ASSISTANT UI BUILDER HELPERS ====================
        private Border CreateAssistantWikilinkRow(
            string badgeText, 
            string badgeTooltip, 
            string fullMatch, 
            string target, 
            string label, 
            string initialViVal, 
            string initialViLabel, 
            bool hasDbMatch, 
            string contextSentence, 
            string contextDraftVi, 
            int lineNum, 
            bool isAlreadyReplaced,
            Action<string> onReplace, 
            Func<Tuple<string, string>> onTraDb,
            bool isCompact = false)
        {
            bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;

            var border = new Border
            {
                Background = Brushes.Transparent,
                BorderBrush = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#e2e8f0")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2d2d2d")),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = isCompact ? new Thickness(12, 7, 12, 7) : new Thickness(12, 8, 12, 8)
            };

            var grid = CreateAssistantColumnGrid(hasThirdCol: false);

            var chkRow = new CheckBox
            {
                IsChecked = true,
                Visibility = Visibility.Collapsed,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Style = TryFindResource("ModernCardCheckBox") as Style
            };
            Grid.SetColumn(chkRow, 0);
            grid.Children.Add(chkRow);

            string linePart = badgeText ?? "";
            string countPart = null;
            if (linePart.Contains("\n"))
            {
                var parts = linePart.Split('\n');
                linePart = parts[0];
                if (parts.Length > 1) countPart = parts[1];
            }
            else if (linePart.Contains(" (+"))
            {
                int idx = linePart.IndexOf(" (+");
                countPart = linePart.Substring(idx + 1).Trim(' ', '(', ')');
                if (!countPart.StartsWith("+")) countPart = "+" + countPart;
                linePart = linePart.Substring(0, idx);
            }

            FrameworkElement badgeElement;
            var badgeBorder = new Border
            {
                Background = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#eff6ff")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#202225")),
                BorderBrush = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#bfdbfe")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2d3142")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = isCompact ? new Thickness(5, 1, 5, 1) : new Thickness(6, 2, 6, 2),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = linePart,
                    TextAlignment = TextAlignment.Center,
                    Foreground = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0284c7")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#60a5fa")),
                    FontSize = isCompact ? 10.5 : 11,
                    FontWeight = FontWeights.Bold
                }
            };
            MakeLineBadgeClickable(badgeBorder, lineNum, () => fullMatch);

            if (!string.IsNullOrEmpty(countPart))
            {
                var spBadge = new StackPanel
                {
                    Orientation = Orientation.Vertical,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, isCompact ? 1 : 4, 0, 0)
                };
                spBadge.Children.Add(badgeBorder);
                spBadge.Children.Add(new TextBlock
                {
                    Text = countPart,
                    Foreground = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#7c3aed")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#c084fc")),
                    FontSize = 10,
                    FontWeight = FontWeights.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 1, 0, 0)
                });
                if (!string.IsNullOrEmpty(badgeTooltip))
                {
                    spBadge.ToolTip = CreateAssistantToolTip(badgeTooltip, true);
                }
                badgeElement = spBadge;
            }
            else
            {
                badgeBorder.Margin = new Thickness(0, isCompact ? 1 : 4, 0, 0);
                if (!string.IsNullOrEmpty(badgeTooltip))
                {
                    badgeBorder.ToolTip = CreateAssistantToolTip(badgeTooltip, false);
                }
                badgeElement = badgeBorder;
            }
            Grid.SetColumn(badgeElement, 1);

            var spOrig = new StackPanel { Background = Brushes.Transparent, Margin = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            bool isPiped = target != label;

            string cleanTarget = !string.IsNullOrEmpty(target) ? target.TrimStart('[').TrimEnd(']').Trim() : "";
            string cleanLabel = !string.IsNullOrEmpty(label) ? label.TrimStart('[').TrimEnd(']').Trim() : "";

            var enUnderlineBrush = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#cbd5e1")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155"));
            if (isPiped)
            {
                var boxTarget = CreateAssistantSelectableText(cleanTarget, isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0f172a")) : Brushes.White, GetSelectedAssistantFontSize(), FontWeights.Medium, GetSelectedAssistantFontFamily(), true, new Thickness(4, 2, 4, 2));
                boxTarget.BorderBrush = enUnderlineBrush;
                boxTarget.BorderThickness = new Thickness(0, 0, 0, 1);
                var boxLabel = CreateAssistantSelectableText(cleanLabel, isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0f172a")) : Brushes.White, GetSelectedAssistantFontSize(), FontWeights.Medium, GetSelectedAssistantFontFamily(), true, new Thickness(4, 2, 4, 2));
                boxLabel.BorderBrush = enUnderlineBrush;
                boxLabel.BorderThickness = new Thickness(0, 0, 0, 1);
                spOrig.Children.Add(boxTarget);
                spOrig.Children.Add(boxLabel);
            }
            else
            {
                var boxTarget = CreateAssistantSelectableText(cleanTarget, isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0f172a")) : Brushes.White, GetSelectedAssistantFontSize(), FontWeights.Medium, GetSelectedAssistantFontFamily(), true, new Thickness(4, 2, 4, 2));
                boxTarget.BorderBrush = enUnderlineBrush;
                boxTarget.BorderThickness = new Thickness(0, 0, 0, 1);
                spOrig.Children.Add(boxTarget);
            }
            AttachEnglishAreaContextMenu(spOrig, () => isPiped ? (cleanTarget + " " + cleanLabel) : cleanTarget);

            string cleanSearchSentence = StripWikilinksForSearch(contextSentence ?? "");

            UIElement origElement = spOrig;
            Grid.SetColumn(origElement, 2);

            var spVi = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 6, 0) };

            Action updateThayTheState = null;

            var inputTargetBorder = new Border
            {
                Background = Brushes.Transparent,
                BorderBrush = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#cbd5e1")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155")),
                BorderThickness = new Thickness(0, 0, 0, 1),
                CornerRadius = new CornerRadius(2),
                Padding = new Thickness(4, 2, 4, 2)
            };

            var txtViTarget = new TextBox
            {
                Text = initialViVal,
                Background = Brushes.Transparent,
                Foreground = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0f172a")) : Brushes.White,
                CaretBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#007acc")),
                BorderThickness = new Thickness(0),
                FontSize = GetSelectedAssistantFontSize(),
                FontFamily = GetSelectedAssistantFontFamily(),
                FontWeight = FontWeights.Medium,
                TextWrapping = TextWrapping.Wrap,
                AcceptsReturn = false,
                VerticalAlignment = VerticalAlignment.Center,
                Tag = "wikilink_target"
            };
            txtViTarget.TextChanged += (s, ev) =>
            {
                if (!string.IsNullOrEmpty(target))
                {
                    _assistantWikilinkMap[target] = txtViTarget.Text.Trim();
                }
                if (updateThayTheState != null) updateThayTheState();
                if (!_isAutoLookupRunning)
                {
                    SyncWikilinksToTemplateBoxes();
                    UpdateWikilinkProgressState();
                    UpdateAutoProgressState();
                }
            };
            AttachAssistantInputFocusAnimation(txtViTarget, inputTargetBorder, border, isLight);

            inputTargetBorder.Child = CreatePlaceholderTextBoxHost(txtViTarget, "Nhập văn bản tiếng Việt...");
            spVi.Children.Add(inputTargetBorder);

            var spStatus = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 4, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            var pathInfo = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M12 2C6.48 2 2 6.48 2 12s4.48 10 10 10 10-4.48 10-10S17.52 2 12 2zm1 15h-2v-6h2v6zm0-8h-2V7h2v2z"),
                Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#858585")),
                Width = 11,
                Height = 11,
                Stretch = Stretch.Uniform,
                Margin = new Thickness(0, 0, 5, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            var tbStatus = new TextBlock
            {
                Text = "",
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#858585")),
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center
            };
            spStatus.Children.Add(pathInfo);
            spStatus.Children.Add(tbStatus);
            spVi.Children.Add(spStatus);

            border.MouseEnter += (s, ev) =>
            {
                if (!txtViTarget.IsFocused)
                    border.Background = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#f1f5f9")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1c1c22"));
            };
            border.MouseLeave += (s, ev) =>
            {
                if (!txtViTarget.IsFocused)
                    border.Background = Brushes.Transparent;
            };

            Grid.SetColumn(spVi, 3);

            string activeGroupKey = string.Format("{0}|||{1}", target, label);
            bool isReplaced = isAlreadyReplaced || (!string.IsNullOrEmpty(fullMatch) && _assistantReplacedWikilinks.Contains(fullMatch)) ||
                              _assistantReplacedWikilinks.Contains(activeGroupKey);

            updateThayTheState = () => { };

            AttachAssistantViContextMenu(txtViTarget, () => cleanTarget, lineNum, rowElement: border);

            if (isReplaced)
            {
                border.Opacity = 0.55;
            }

            grid.Children.Add(badgeElement);
            grid.Children.Add(origElement);
            grid.Children.Add(spVi);

            border.Tag = Tuple.Create(fullMatch, target, label);
            border.Child = grid;
            return border;
        }

        private ToolTip CreateAssistantToolTip(string text, bool isCountBadge = false)
        {
            return null;
        }

        private Border CreateAssistantTableRow(int lineNum, string originalText, string viDefaultValue, Action<string> onApply, string traDbTerms = null)
        {
            return CreateAssistantTableRow(string.Format("#{0}", lineNum), originalText, viDefaultValue, onApply, traDbTerms, string.Format("Dòng {0}", lineNum), null);
        }

        private Border CreateAssistantTableRow(string badgeText, string originalText, string viDefaultValue, Action<string> onApply, string traDbTerms = null, string badgeTooltip = null)
        {
            return CreateAssistantTableRow(badgeText, originalText, viDefaultValue, onApply, traDbTerms, badgeTooltip, null);
        }

        private Border CreateAssistantTableRow(string badgeText, string originalText, string viDefaultValue, Action<string> onApply, string traDbTerms, string badgeTooltip, Action<TextBox> onCustomTraDb)
        {
            bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;
            var border = new Border
            {
                Background = Brushes.Transparent,
                BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#e2e8f0")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2d2d2d")),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(12, 7, 12, 7)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });

            var chkRow = new CheckBox
            {
                IsChecked = true,
                Visibility = Visibility.Collapsed,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Style = TryFindResource("ModernCardCheckBox") as Style
            };
            Grid.SetColumn(chkRow, 0);
            grid.Children.Add(chkRow);

            string linePart = badgeText ?? "";
            string countPart = null;
            if (linePart.Contains("\n"))
            {
                var parts = linePart.Split('\n');
                linePart = parts[0];
                if (parts.Length > 1) countPart = parts[1];
            }
            else if (linePart.Contains(" (+"))
            {
                int idx = linePart.IndexOf(" (+");
                countPart = linePart.Substring(idx + 1).Trim(' ', '(', ')');
                if (!countPart.StartsWith("+")) countPart = "+" + countPart;
                linePart = linePart.Substring(0, idx);
            }

            FrameworkElement badgeElement;
            var badgeBorder = new Border
            {
                Background = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#eff6ff")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#202225")),
                BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#bfdbfe")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2d3142")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(6, 2, 6, 2),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = linePart,
                    Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0284c7")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#60a5fa")),
                    FontSize = 11,
                    FontWeight = FontWeights.Bold
                }
            };
            MakeLineBadgeClickable(badgeBorder, ParseLineBadgeNumber(linePart), () => originalText);

            if (!string.IsNullOrEmpty(countPart))
            {
                var spBadge = new StackPanel
                {
                    Orientation = Orientation.Vertical,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                spBadge.Children.Add(badgeBorder);
                spBadge.Children.Add(new TextBlock
                {
                    Text = countPart,
                    Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#7c3aed")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#c084fc")),
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 2, 0, 0)
                });
                if (!string.IsNullOrEmpty(badgeTooltip)) spBadge.ToolTip = CreateAssistantToolTip(badgeTooltip, true);
                badgeElement = spBadge;
            }
            else
            {
                if (!string.IsNullOrEmpty(badgeTooltip)) badgeBorder.ToolTip = CreateAssistantToolTip(badgeTooltip, false);
                badgeElement = badgeBorder;
            }
            Grid.SetColumn(badgeElement, 1);
            grid.Children.Add(badgeElement);

            var origBoxBorder = new Border
            {
                Background = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#f8fafc")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#181920")),
                BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#cbd5e1")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2d3142")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                MinHeight = 24,
                Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(6, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            var tbOrig = CreateAssistantSelectableText(originalText ?? "", isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0f172a")) : Brushes.White, GetSelectedAssistantFontSize(), FontWeights.Normal, GetSelectedAssistantFontFamily(), true, new Thickness(0));
            origBoxBorder.Child = tbOrig;
            AttachEnglishAreaContextMenu(origBoxBorder, () => originalText ?? "");
            Grid.SetColumn(origBoxBorder, 2);
            grid.Children.Add(origBoxBorder);

            var viBoxBorder = new Border
            {
                Background = isLight ? Brushes.White : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#202225")),
                BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#cbd5e1")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2d3142")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                MinHeight = 24,
                Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(6, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            };

            var txtVi = new TextBox
            {
                Text = viDefaultValue ?? "",
                Background = Brushes.Transparent,
                Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0f172a")) : Brushes.White,
                CaretBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0284c7")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#007acc")),
                BorderThickness = new Thickness(0),
                FontSize = GetSelectedAssistantFontSize(),
                FontFamily = GetSelectedAssistantFontFamily(),
                TextWrapping = TextWrapping.Wrap,
                AcceptsReturn = true,
                VerticalAlignment = VerticalAlignment.Center
            };

            AttachAssistantInputFocusAnimation(
                txtVi,
                viBoxBorder,
                border,
                isLight,
                normalBorderThickness: new Thickness(1),
                focusBorderThickness: new Thickness(1),
                normalBorderColor: (Color)ColorConverter.ConvertFromString(isLight ? "#cbd5e1" : "#2d3142"),
                normalBgColor: isLight ? Colors.White : (Color)ColorConverter.ConvertFromString("#202225"));

            viBoxBorder.Child = CreatePlaceholderTextBoxHost(txtVi, "Nhập văn bản tiếng Việt...");
            AttachAssistantViContextMenu(txtVi, () => originalText, -1, rowElement: border);
            Grid.SetColumn(viBoxBorder, 3);
            grid.Children.Add(viBoxBorder);

            var spActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0)
            };

            bool hasTraDb = !string.IsNullOrWhiteSpace(traDbTerms) || onCustomTraDb != null;
            if (hasTraDb)
            {
                var btnTraDb = new Button
                {
                    Content = "Tra cứu",
                    Width = 84,
                    Padding = new Thickness(4, 0, 4, 0),
                    Height = 26,
                    Background = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#eff6ff")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#132a57")),
                    BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#bfdbfe")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1d4ed8")),
                    BorderThickness = new Thickness(1),
                    Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0369a1")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#60a5fa")),
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    Cursor = Cursors.Hand,
                    Margin = new Thickness(0)
                };
                ApplyModernButtonCorner(btnTraDb, 5);
                btnTraDb.MouseEnter += (s, ev) =>
                {
                    if (btnTraDb.IsEnabled)
                    {
                        btnTraDb.Background = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#dbeafe")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1d4ed8"));
                        btnTraDb.BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#93c5fd")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3b82f6"));
                        btnTraDb.Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0284c7")) : Brushes.White;
                    }
                };
                btnTraDb.MouseLeave += (s, ev) =>
                {
                    if (btnTraDb.IsEnabled)
                    {
                        btnTraDb.Background = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#eff6ff")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#132a57"));
                        btnTraDb.BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#bfdbfe")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1d4ed8"));
                        btnTraDb.Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0369a1")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#60a5fa"));
                    }
                };
                btnTraDb.Click += (s, ev) =>
                {
                    if (onCustomTraDb != null)
                    {
                        onCustomTraDb(txtVi);
                    }
                    else
                    {
                        PerformInfoboxTraDb(traDbTerms, txtVi, btnTraDb);
                    }
                };
                spActions.Children.Add(btnTraDb);
            }

            if (!string.IsNullOrEmpty(originalText) && _assistantAppliedRefs.Contains(originalText.Trim()))
            {
                border.BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#86efac")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#15803d"));
                border.Opacity = 0.45;
            }

            Grid.SetColumn(spActions, 4);
            grid.Children.Add(spActions);

            border.Child = grid;

            border.MouseEnter += (s, ev) =>
            {
                border.Background = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#f1f5f9")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#222228"));
            };
            border.MouseLeave += (s, ev) =>
            {
                if (!txtVi.IsFocused) border.Background = Brushes.Transparent;
            };

            return border;
        }

        private async void PerformInfoboxTraDb(string rawTerms, TextBox txtVi, Button btnTraDb = null)
        {
            if (_dbService == null || string.IsNullOrWhiteSpace(rawTerms) || txtVi == null) return;

            if (btnTraDb != null)
            {
                btnTraDb.IsEnabled = false;
                btnTraDb.Content = "⏳ Đang tra...";
            }
            if (TxtStatus != null) TxtStatus.Text = "⏳ Đang tra cứu CSDL & Từ điển...";

            try
            {
                string result = "";
                int foundCount = 0;
                int totalCount = 0;

                await Task.Run(() =>
                {
                    var linkMatches = Regex.Matches(rawTerms, @"\[\[([\s\S]*?)\]\]");
                    if (linkMatches.Count > 0)
                    {
                        var termsToQuery = new List<string>();
                        var termMap = new List<Tuple<string, string, string>>();

                        foreach (Match m in linkMatches)
                        {
                            string raw = m.Value;
                            string inner = m.Groups[1].Value.Trim();
                            string target = inner;
                            string label = inner;
                            if (inner.Contains("|"))
                            {
                                var pSplit = inner.Split(new[] { '|' }, 2);
                                target = pSplit[0].Trim();
                                label = pSplit[1].Trim();
                            }

                            termMap.Add(Tuple.Create(raw, target, label));
                            if (!string.IsNullOrEmpty(target) && !termsToQuery.Contains(target)) termsToQuery.Add(target);
                            if (!string.IsNullOrEmpty(label) && !termsToQuery.Contains(label)) termsToQuery.Add(label);
                        }

                        totalCount = termsToQuery.Count;
                        var dbMap = GetBulkTranslationsWithPriority(termsToQuery);

                        string translated = rawTerms;
                        foreach (var tm in termMap)
                        {
                            string raw = tm.Item1;
                            string target = tm.Item2;
                            string label = tm.Item3;
                            bool isPiped = target != label;

                            string viTarget = (dbMap != null && dbMap.ContainsKey(target) && !string.IsNullOrEmpty(dbMap[target])) ? dbMap[target] : target;
                            string viLabel = (dbMap != null && dbMap.ContainsKey(label) && !string.IsNullOrEmpty(dbMap[label])) ? dbMap[label] : label;

                            if (viTarget != target || viLabel != label) foundCount++;

                            string newLink;
                            if (isPiped)
                            {
                                newLink = (viTarget == viLabel) ? string.Format("[[{0}]]", viTarget) : string.Format("[[{0}|{1}]]", viTarget, viLabel);
                            }
                            else
                            {
                                newLink = string.Format("[[{0}]]", viTarget);
                            }

                            translated = translated.Replace(raw, newLink);
                        }

                        result = translated;
                        return;
                    }

                    string cleanFull = rawTerms.Trim();
                    string fullMatch = LookupTermWithPriority(cleanFull);
                    if (!string.IsNullOrEmpty(fullMatch))
                    {
                        result = fullMatch;
                        foundCount = 1;
                        totalCount = 1;
                        return;
                    }

                    var delimiters = new[] { ';', ',', '\n', '\r', '|', '/', '•', '+' };
                    var rawParts = rawTerms.Split(delimiters, StringSplitOptions.RemoveEmptyEntries);
                    var lookupTerms = new List<string>();
                    foreach (var p in rawParts)
                    {
                        string clean = p.Trim();
                        if (!string.IsNullOrEmpty(clean) && !lookupTerms.Contains(clean))
                            lookupTerms.Add(clean);
                    }

                    if (lookupTerms.Count == 0) return;

                    totalCount = lookupTerms.Count;
                    var dbBulkMap = GetBulkTranslationsWithPriority(lookupTerms);
                    if (dbBulkMap != null && dbBulkMap.Count > 0)
                    {
                        string translatedStr = rawTerms;
                        foreach (var kv in dbBulkMap)
                        {
                            if (!string.IsNullOrEmpty(kv.Key) && !string.IsNullOrEmpty(kv.Value) && !kv.Key.Equals(kv.Value, StringComparison.OrdinalIgnoreCase))
                            {
                                translatedStr = Regex.Replace(translatedStr, @"(?<!\w)" + Regex.Escape(kv.Key) + @"(?!\w)", kv.Value, RegexOptions.IgnoreCase);
                                foundCount++;
                            }
                        }
                        result = translatedStr;
                    }
                });

                if (!string.IsNullOrEmpty(result))
                {
                    txtVi.Text = result;
                    if (TxtStatus != null)
                        TxtStatus.Text = string.Format("✓ Tra cứu thành công! Tìm thấy {0}/{1} thuật ngữ.", foundCount, Math.Max(1, totalCount));
                }
                else
                {
                    if (TxtStatus != null) TxtStatus.Text = "Tra cứu: Không tìm thấy kết quả phù hợp trong CSDL/Từ điển.";
                }
            }
            catch (Exception ex)
            {
                if (TxtStatus != null) TxtStatus.Text = "Lỗi tra cứu: " + ex.Message;
            }
            finally
            {
                if (btnTraDb != null)
                {
                    btnTraDb.IsEnabled = true;
                    btnTraDb.Content = "Tra cứu";
                }
            }
        }

        private async void PerformRefTraDb(string fullTag, string inner, TextBox txtVi)
        {
            if (string.IsNullOrWhiteSpace(inner) || txtVi == null) return;
            if (TxtStatus != null) TxtStatus.Text = "⏳ Đang tra cứu thẻ Ref...";

            try
            {
                string result = "";
                int count = 0;

                await Task.Run(() =>
                {
                    var terms = _logicService != null ? _logicService.ExtractTermsFromMarkup(inner) : new List<string>();
                    if (terms.Count == 0)
                    {
                        string clean = Regex.Replace(inner.Trim(), @"\[\[(?:[^\|\]]*\|)?([^\]]*?)\]\]", "$1");
                        clean = Regex.Replace(clean, @"\{\{[^\}]*\}\}", "").Trim();
                        if (!string.IsNullOrEmpty(clean)) terms.Add(clean);
                    }

                    if (terms.Count == 0) return;

                    var dbMap = GetBulkTranslationsWithPriority(terms);
                    if (dbMap == null || dbMap.Count == 0) return;

                    string viInner = inner;
                    foreach (var kv in dbMap)
                    {
                        if (!string.IsNullOrEmpty(kv.Key) && !string.IsNullOrEmpty(kv.Value))
                        {
                            viInner = Regex.Replace(viInner, @"(?<!\w)" + Regex.Escape(kv.Key) + @"(?!\w)", kv.Value, RegexOptions.IgnoreCase);
                            count++;
                        }
                    }

                    if (viInner != inner)
                    {
                        result = fullTag.Replace(inner, viInner);
                    }
                });

                if (!string.IsNullOrEmpty(result))
                {
                    txtVi.Text = result;
                    if (TxtStatus != null) TxtStatus.Text = string.Format("Tra cứu Ref: Đã tìm thấy và dịch {0} thuật ngữ!", count);
                }
                else
                {
                    if (TxtStatus != null) TxtStatus.Text = "Tra cứu Ref: Không tìm thấy thuật ngữ phù hợp.";
                }
            }
            catch (Exception ex)
            {
                if (TxtStatus != null) TxtStatus.Text = "Lỗi tra cứu Ref: " + ex.Message;
            }
        }

        private Border CreateAssistantInterwikiRow(string langName, string linkText)
        {
            bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;
            var border = new Border
            {
                Background = Brushes.Transparent,
                BorderBrush = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#e2e8f0")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2d2d2d")),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(12, 8, 12, 8)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });

            var chkRow = new CheckBox
            {
                IsChecked = true,
                Visibility = Visibility.Collapsed,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Style = TryFindResource("ModernCardCheckBox") as Style
            };
            Grid.SetColumn(chkRow, 0);
            grid.Children.Add(chkRow);

            var tbLang = CreateAssistantSelectableText(langName, isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2563eb")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#60a5fa")), 12.5, FontWeights.SemiBold, null, true);
            Grid.SetColumn(tbLang, 1);

            var tbLink = CreateAssistantSelectableText(linkText, isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0f172a")) : Brushes.White, GetSelectedAssistantFontSize(), FontWeights.Normal, GetSelectedAssistantFontFamily(), true);
            Grid.SetColumn(tbLink, 2);

            var btnDel = new Button
            {
                Content = "Xóa",
                Width = 60,
                Height = 26,
                Padding = new Thickness(12, 0, 12, 0),
                Margin = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Style = TryFindResource("VsLightSecondaryBtn") as Style
            };
            btnDel.Click += (s, ev) =>
            {
                _interwikiLanguagesList.Remove(linkText);
                if (StackInterwikiRows != null) StackInterwikiRows.Children.Remove(border);
                if (TxtInterwikiStatus != null)
                {
                    TxtInterwikiStatus.Text = string.Format("Đang hiển thị {0} liên kết Interwiki trong bài viết", StackInterwikiRows.Children.Count);
                }
            };
            Grid.SetColumn(btnDel, 3);

            grid.Children.Add(tbLang);
            grid.Children.Add(tbLink);
            grid.Children.Add(btnDel);

            border.Child = grid;
            return border;
        }

        private TextBox CreateAssistantSelectableText(string text, Brush foreground, double fontSize, FontWeight? fontWeight = null, FontFamily fontFamily = null, bool wrap = true, Thickness? margin = null)
        {
            bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;
            var tb = new TextBox
            {
                Text = text,
                Foreground = foreground,
                FontSize = fontSize,
                FontWeight = fontWeight ?? FontWeights.Normal,
                FontFamily = fontFamily ?? GetSelectedAssistantFontFamily(),
                TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
                IsReadOnly = true,
                IsReadOnlyCaretVisible = true,
                IsInactiveSelectionHighlightEnabled = false,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                Margin = margin ?? new Thickness(6, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.IBeam
            };
            System.Windows.Documents.Typography.SetStandardLigatures(tb, false);
            System.Windows.Documents.Typography.SetContextualAlternates(tb, false);
            AttachEnglishAreaContextMenu(tb, () => text);
            return tb;
        }

        private Border CreateAssistantEmptyNotice(string message)
        {
            bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;
            return new Border
            {
                Padding = new Thickness(20, 40, 20, 40),
                Child = new TextBlock
                {
                    Text = message,
                    Foreground = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#94a3b8")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#858585")),
                    FontSize = 12.5,
                    HorizontalAlignment = HorizontalAlignment.Center
                }
            };
        }
    }
}
