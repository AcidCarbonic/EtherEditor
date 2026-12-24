using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using EtherEditorNative.Backend;

namespace EtherEditorNative.Views
{
    public partial class TranslateView : UserControl
    {
        // ==================== 5. TEMPLATE TAB ====================
        private class AssistantTemplateSubItem
        {
            public string RawItem { get; set; }
            public string ItemName { get; set; }
            public string ItemSuffix { get; set; }
            public TextBox ValueBox { get; set; }
        }

        private class AssistantTemplateVarItem
        {
            public string RawPart { get; set; }
            public bool IsNamed { get; set; }
            public string ParamKey { get; set; }
            public string ParamVal { get; set; }
            public string LookupTerm { get; set; }
            public TextBox ValueBox { get; set; }
            public List<AssistantTemplateSubItem> SubItems { get; set; }
        }

        private class AssistantTemplateRowData
        {
            public string FullTemplate { get; set; }
            public string TemplateName { get; set; }
            public List<AssistantTemplateVarItem> Variables { get; set; }
            public TextBox SingleNameBox { get; set; }
            public CheckBox ChkBox { get; set; }
            public Button ApplyBtn { get; set; }
            public Border CardBorder { get; set; }
            public TextBlock StatusBlock { get; set; }

            public bool HasAnyFilledValue()
            {
                if (Variables != null && Variables.Count > 0)
                {
                    foreach (var v in Variables)
                    {
                        if (v.SubItems != null && v.SubItems.Count > 0)
                        {
                            foreach (var sub in v.SubItems)
                            {
                                if (sub.ValueBox != null && !string.IsNullOrWhiteSpace(sub.ValueBox.Text))
                                {
                                    return true;
                                }
                            }
                        }
                        else
                        {
                            if (v.ValueBox != null && !string.IsNullOrWhiteSpace(v.ValueBox.Text))
                            {
                                return true;
                            }
                        }
                    }
                    return false;
                }
                if (SingleNameBox != null)
                {
                    string name = SingleNameBox.Text.Trim();
                    return !string.IsNullOrWhiteSpace(name) && !name.Equals(TemplateName, StringComparison.OrdinalIgnoreCase);
                }
                return false;
            }

            public string Reconstruct()
            {
                if (Variables == null || Variables.Count == 0)
                {
                    if (SingleNameBox != null)
                    {
                        string name = SingleNameBox.Text.Trim();
                        if (string.IsNullOrEmpty(name)) name = TemplateName;
                        if (name.StartsWith("{{") && name.EndsWith("}}")) return name;
                        return "{{" + name + "}}";
                    }
                    return FullTemplate;
                }

                var parts = new List<string>();
                parts.Add(TemplateName);
                foreach (var v in Variables)
                {
                    string val = "";
                    if (v.SubItems != null && v.SubItems.Count > 0)
                    {
                        var subStrings = new List<string>();
                        foreach (var sub in v.SubItems)
                        {
                            string sName = (sub.ValueBox != null && !string.IsNullOrWhiteSpace(sub.ValueBox.Text)) ? sub.ValueBox.Text.Trim() : sub.ItemName;
                            subStrings.Add(sName + (sub.ItemSuffix ?? ""));
                        }
                        val = string.Join("; ", subStrings);
                    }
                    else
                    {
                        val = (v.ValueBox != null && !string.IsNullOrEmpty(v.ValueBox.Text)) ? v.ValueBox.Text : v.ParamVal;
                    }
                    if (val == null) val = "";

                    if (v.IsNamed)
                    {
                        parts.Add(string.Format("{0}={1}", v.ParamKey, val));
                    }
                    else
                    {
                        parts.Add(val);
                    }
                }
                return "{{" + string.Join("|", parts) + "}}";
            }
        }

        private static List<Tuple<string, string>> ExtractTopLevelTemplates(string line)
        {
            var list = new List<Tuple<string, string>>();
            if (string.IsNullOrEmpty(line)) return list;

            int i = 0;
            int len = line.Length;
            while (i < len)
            {
                int start = line.IndexOf("{{", i, StringComparison.Ordinal);
                if (start < 0) break;

                int depth = 1;
                int cur = start + 2;
                int linkDepth = 0;

                while (cur < len && depth > 0)
                {
                    if (cur + 1 < len && line[cur] == '[' && line[cur + 1] == '[')
                    {
                        linkDepth++;
                        cur += 2;
                    }
                    else if (cur + 1 < len && line[cur] == ']' && line[cur + 1] == ']')
                    {
                        if (linkDepth > 0) linkDepth--;
                        cur += 2;
                    }
                    else if (cur + 1 < len && line[cur] == '{' && line[cur + 1] == '{')
                    {
                        depth++;
                        cur += 2;
                    }
                    else if (cur + 1 < len && line[cur] == '}' && line[cur + 1] == '}')
                    {
                        depth--;
                        cur += 2;
                    }
                    else
                    {
                        cur++;
                    }
                }

                if (depth == 0)
                {
                    string full = line.Substring(start, cur - start);
                    string inner = line.Substring(start + 2, cur - start - 4);
                    list.Add(Tuple.Create(full, inner));
                    i = cur;
                }
                else
                {
                    i = start + 2;
                }
            }
            return list;
        }

        private static List<string> SplitTemplateParts(string inner)
        {
            var parts = new List<string>();
            if (string.IsNullOrEmpty(inner)) return parts;

            int start = 0;
            int linkDepth = 0;
            int templateDepth = 0;
            int len = inner.Length;

            for (int i = 0; i < len; i++)
            {
                if (i + 1 < len && inner[i] == '[' && inner[i + 1] == '[')
                {
                    linkDepth++;
                    i++;
                }
                else if (i + 1 < len && inner[i] == ']' && inner[i + 1] == ']')
                {
                    if (linkDepth > 0) linkDepth--;
                    i++;
                }
                else if (i + 1 < len && inner[i] == '{' && inner[i + 1] == '{')
                {
                    templateDepth++;
                    i++;
                }
                else if (i + 1 < len && inner[i] == '}' && inner[i + 1] == '}')
                {
                    if (templateDepth > 0) templateDepth--;
                    i++;
                }
                else if (inner[i] == '|' && linkDepth == 0 && templateDepth == 0)
                {
                    parts.Add(inner.Substring(start, i - start));
                    start = i + 1;
                }
            }
            if (start <= len)
            {
                parts.Add(inner.Substring(start));
            }
            return parts;
        }

        private static bool TrySplitParamKeyValue(string rawPart, out string key, out string val)
        {
            key = "";
            val = rawPart;
            if (string.IsNullOrEmpty(rawPart)) return false;

            int linkDepth = 0;
            int templateDepth = 0;
            int len = rawPart.Length;

            for (int i = 0; i < len; i++)
            {
                if (i + 1 < len && rawPart[i] == '[' && rawPart[i + 1] == '[')
                {
                    linkDepth++;
                    i++;
                }
                else if (i + 1 < len && rawPart[i] == ']' && rawPart[i + 1] == ']')
                {
                    if (linkDepth > 0) linkDepth--;
                    i++;
                }
                else if (i + 1 < len && rawPart[i] == '{' && rawPart[i + 1] == '{')
                {
                    templateDepth++;
                    i++;
                }
                else if (i + 1 < len && rawPart[i] == '}' && rawPart[i + 1] == '}')
                {
                    if (templateDepth > 0) templateDepth--;
                    i++;
                }
                else if (rawPart[i] == '=' && linkDepth == 0 && templateDepth == 0)
                {
                    key = rawPart.Substring(0, i).Trim();
                    val = rawPart.Substring(i + 1).Trim();
                    return true;
                }
            }
            return false;
        }

        private static void ParseTemplateSubItem(string raw, out string name, out string suffix)
        {
            raw = (raw ?? "").Trim();
            name = raw;
            suffix = "";
            if (string.IsNullOrEmpty(raw)) return;

            var m = Regex.Match(raw, @"^(.+?)((?:\s*\*\s*\d+)?(?:\s*/\s*(?:Lv\.?|lv\.?|Level)?\s*\d+)?(?:\s*\*\s*\d+)?)$", RegexOptions.IgnoreCase);
            if (m.Success && !string.IsNullOrEmpty(m.Groups[2].Value))
            {
                name = m.Groups[1].Value.Trim();
                suffix = m.Groups[2].Value;
            }
            else
            {
                name = raw;
                suffix = "";
            }
        }

        private static readonly HashSet<string> _nonTranslatableTemplateKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "nobold", "bold", "italic", "color", "bgcolor", "align", "valign", "width", "height", "size", "class", "style", "type"
        };

        private static readonly HashSet<string> _alwaysExcludedInlineTemplates = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Rubi", "Ruby", "MC", "tt", "DIcon", "Traveler", "sic", "tx", "Extra Effect"
        };

        private static bool ShouldSkipInlineTemplateInLine(string line, string fullTemplate, string templateName)
        {
            return !string.IsNullOrEmpty(templateName) && _alwaysExcludedInlineTemplates.Contains(templateName.Trim());
        }

        private static bool IsTemplateParamNonTranslatable(string templateName, bool isNamed, string key, string actualVal)
        {
            if (string.IsNullOrWhiteSpace(actualVal)) return true;
            if (isNamed && !string.IsNullOrEmpty(key) && _nonTranslatableTemplateKeys.Contains(key.Trim()))
                return true;
            if (actualVal.IndexOf(".png", StringComparison.OrdinalIgnoreCase) >= 0 ||
                (isNamed && key.IndexOf("png", StringComparison.OrdinalIgnoreCase) >= 0) ||
                Regex.IsMatch(actualVal, @"\.(?:png|jpg|jpeg|webp|gif|svg)\b", RegexOptions.IgnoreCase))
            {
                return true;
            }
            string trimmed = actualVal.Trim();
            if (Regex.IsMatch(trimmed, @"^[\d\s.,:%+\-*/]+$")) return true;
            if (Regex.IsMatch(trimmed, @"^#[0-9a-fA-F]{3,8}$")) return true;
            if (!string.IsNullOrEmpty(templateName) &&
                templateName.Equals("Color", StringComparison.OrdinalIgnoreCase) &&
                !isNamed &&
                (trimmed.Equals("highlight", StringComparison.OrdinalIgnoreCase) ||
                 (trimmed.Length <= 2 && !trimmed.Contains(" "))))
            {
                return true;
            }
            return false;
        }

        private static List<AssistantTemplateSubItem> ParseTemplateSubItems(string val)
        {
            if (string.IsNullOrWhiteSpace(val)) return null;

            // HTML entities like &mdash;, &ndash;, &quot;, &nbsp;, &#1234; contain ';'
            // We must mask them so their ';' is not mistaken for a sub-item delimiter
            string entityMasked = Regex.Replace(val, @"&[a-zA-Z0-9#]+;", m => new string('X', m.Length));

            bool hasSemicolon = entityMasked.Contains(";");
            bool hasMultiplierOrLevel = Regex.IsMatch(val, @"(?:\*\s*\d+|\/\s*(?:Lv\.?|lv\.?|Level)?\s*\d+)", RegexOptions.IgnoreCase);

            if (!hasSemicolon && !hasMultiplierOrLevel)
            {
                return null;
            }

            // Paragraphs or descriptions containing <br> or linebreaks should never be treated as item lists
            // unless they explicitly have item multipliers / levels (e.g. *10, / Lv.5)
            if ((val.IndexOf("<br", StringComparison.OrdinalIgnoreCase) >= 0 || val.Contains("\n") || val.Contains("\r")) && !hasMultiplierOrLevel)
            {
                return null;
            }

            // Split by ';' only when not part of an HTML entity
            var parts = Regex.Split(val, @"(?<!&[a-zA-Z0-9#]+);", RegexOptions.None);
            var list = new List<AssistantTemplateSubItem>();

            foreach (var p in parts)
            {
                string rawP = p.Trim();
                if (string.IsNullOrEmpty(rawP)) continue;

                string name, suffix;
                ParseTemplateSubItem(rawP, out name, out suffix);

                list.Add(new AssistantTemplateSubItem
                {
                    RawItem = rawP,
                    ItemName = name,
                    ItemSuffix = suffix
                });
            }

            if (list.Count == 1 && string.IsNullOrEmpty(list[0].ItemSuffix))
            {
                return null;
            }

            // If none of the split parts have suffixes/multipliers, and any part is unusually long or looks like a sentence, don't split
            bool anySuffix = list.Any(item => !string.IsNullOrEmpty(item.ItemSuffix));
            if (!anySuffix)
            {
                if (list.Any(item => item.ItemName.Length > 60 || item.ItemName.Contains(".") || item.ItemName.Contains("!")))
                {
                    return null;
                }
            }

            return list.Count > 0 ? list : null;
        }

        private bool IsTemplateCardTranslated(AssistantTemplateRowData rowData)
        {
            if (rowData == null) return false;
            if (rowData.Variables != null && rowData.Variables.Count > 0)
            {
                for (int vIdx = 0; vIdx < rowData.Variables.Count; vIdx++)
                {
                    var v = rowData.Variables[vIdx];
                    if (v.SubItems != null && v.SubItems.Count > 0)
                    {
                        for (int sIdx = 0; sIdx < v.SubItems.Count; sIdx++)
                        {
                            var sub = v.SubItems[sIdx];
                            string draftKey = string.Format("{0}:::{1}:::{2}:::{3}", rowData.FullTemplate, vIdx, sIdx, sub.ItemName);
                            if (!_assistantTemplateDrafts.ContainsKey(draftKey) || string.IsNullOrWhiteSpace(_assistantTemplateDrafts[draftKey]))
                                return false;
                        }
                    }
                    else
                    {
                        string draftKey = string.Format("{0}:::{1}:::{2}", rowData.FullTemplate, vIdx, v.ParamKey);
                        if (!_assistantTemplateDrafts.ContainsKey(draftKey) || string.IsNullOrWhiteSpace(_assistantTemplateDrafts[draftKey]))
                            return false;
                    }
                }
                return true;
            }
            else
            {
                string draftKey = string.Format("{0}:::single", rowData.FullTemplate);
                return _assistantTemplateDrafts.ContainsKey(draftKey) && !string.IsNullOrWhiteSpace(_assistantTemplateDrafts[draftKey]);
            }
        }

        private void UpdateTemplateGroupBadges()
        {
            if (Dispatcher != null && !Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(UpdateTemplateGroupBadges));
                return;
            }

            int needCount = StackTemplateNeedInput != null ? StackTemplateNeedInput.Children.Count : 0;
            int matchedCount = StackTemplateMatched != null ? StackTemplateMatched.Children.Count : 0;
            int total = needCount + matchedCount;

            if (TxtTemplateNeedInputBadge != null) TxtTemplateNeedInputBadge.Text = string.Format("{0} mục", needCount);
            if (TxtTemplateMatchedBadge != null) TxtTemplateMatchedBadge.Text = string.Format("{0} mục", matchedCount);
            if (TxtSectionTemplateBadge != null) TxtSectionTemplateBadge.Text = string.Format("{0} mục", total);
        }

        private void LoadAssistantTemplate()
        {
            var t = LoadAssistantTemplateAsync();
        }

        private async Task LoadAssistantTemplateAsync()
        {
            if (StackTemplateNeedInput != null) StackTemplateNeedInput.Children.Clear();
            if (StackTemplateMatched != null) StackTemplateMatched.Children.Clear();
            if (StackTemplateRows != null) StackTemplateRows.Children.Clear();

            string text = GetAssistantWorkingText();
            string[] lines = text.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);

            // Grouping structure: key = full template string {{...}}, value = (full, inner, List<int> lineNumbers)
            var groupDict = new Dictionary<string, Tuple<string, string, List<int>>>(StringComparer.OrdinalIgnoreCase);
            int totalOccurrences = 0;

            for (int i = 0; i < lines.Length; i++)
            {
                var tMatches = ExtractTopLevelTemplates(lines[i]);
                foreach (var tMatch in tMatches)
                {
                    string full = tMatch.Item1;
                    string inner = tMatch.Item2;

                    // Bỏ qua template nằm trong danh sách Loại Trừ cài đặt hoặc là bản mẫu inline trong câu (Rubi, Traveler, Color giữa câu...)
                    string tName = inner.Split('|')[0].Trim();
                    if (AssistantRuleService.Instance.IsTemplateExcluded(tName, inner) ||
                        ShouldSkipInlineTemplateInLine(lines[i], full, tName))
                    {
                        continue;
                    }

                    string groupKey = full.Trim();
                    totalOccurrences++;

                    if (!groupDict.ContainsKey(groupKey))
                    {
                        groupDict[groupKey] = Tuple.Create(full, inner, new List<int> { i + 1 });
                    }
                    else
                    {
                        groupDict[groupKey].Item3.Add(i + 1);
                    }
                }
            }

            if (TxtTemplateStatus != null)
            {
                TxtTemplateStatus.Text = string.Format("Tìm thấy {0} bản mẫu ({1} vị trí trong bài viết)", groupDict.Count, totalOccurrences);
            }

            if (groupDict.Count == 0)
            {
                StackTemplateRows.Children.Add(CreateAssistantEmptyNotice("Chưa tìm thấy bản mẫu {{...}} nào trong bài viết."));
                return;
            }

            _templateLoadGeneration++;
            int currentGen = _templateLoadGeneration;

            var cardItems = new List<AssistantTemplateCardItemData>();

            foreach (var kvp in groupDict)
            {
                string full = kvp.Value.Item1;
                string inner = kvp.Value.Item2;
                List<int> lineNums = kvp.Value.Item3;
                int count = lineNums.Count;

                var parts = SplitTemplateParts(inner);
                if (parts.Count == 0) continue;
                string templateName = parts[0].Trim();
                
                // Bỏ qua template hoặc tệp nằm trong danh sách Loại Trừ cài đặt
                if (AssistantRuleService.Instance.IsTemplateExcluded(templateName, inner))
                {
                    continue;
                }
                var varList = new List<AssistantTemplateVarItem>();

                for (int pIdx = 1; pIdx < parts.Count; pIdx++)
                {
                    string rawPart = parts[pIdx].Trim();
                    if (string.IsNullOrEmpty(rawPart)) continue;

                    // Bỏ qua bất kỳ tham số nào chứa file hoặc mẫu loại trừ (ví dụ .ogg)
                    if (AssistantRuleService.Instance.IsTemplateExcluded(rawPart))
                    {
                        continue;
                    }

                    string key, val;
                    bool isNamed = TrySplitParamKeyValue(rawPart, out key, out val);
                    string actualVal = isNamed ? val : rawPart;

                    if (AssistantRuleService.Instance.IsTemplateExcluded(actualVal))
                    {
                        continue;
                    }

                    // Bỏ qua các tham số không cần dịch (ảnh, số thuần túy, mã màu/cờ kỹ thuật)
                    if (IsTemplateParamNonTranslatable(templateName, isNamed, key, actualVal))
                    {
                        continue;
                    }

                    var varItem = new AssistantTemplateVarItem
                    {
                        RawPart = rawPart,
                        IsNamed = isNamed,
                        ParamKey = isNamed ? key : "",
                        ParamVal = actualVal,
                        LookupTerm = actualVal
                    };

                    bool isProseTemplate = templateName.Equals("Mission Description", StringComparison.OrdinalIgnoreCase)
                        || templateName.Equals("Sequence Recap", StringComparison.OrdinalIgnoreCase)
                        || templateName.Equals("Dialogue", StringComparison.OrdinalIgnoreCase)
                        || templateName.Equals("Quote", StringComparison.OrdinalIgnoreCase)
                        || templateName.Equals("Description", StringComparison.OrdinalIgnoreCase)
                        || templateName.Equals("Story", StringComparison.OrdinalIgnoreCase)
                        || templateName.Equals("Lore", StringComparison.OrdinalIgnoreCase);

                    var subItems = isProseTemplate ? null : ParseTemplateSubItems(actualVal);
                    if (subItems != null && subItems.Count > 0)
                    {
                        varItem.SubItems = subItems;
                    }

                    varList.Add(varItem);
                }

                // Bỏ qua bản mẫu không có tham số nào (vd {{WIP}}, {{Reflist}}) hoặc toàn bộ biến đã bị loại trừ
                if (varList.Count == 0)
                {
                    continue;
                }

                var rowData = new AssistantTemplateRowData
                {
                    FullTemplate = full,
                    TemplateName = templateName,
                    Variables = varList
                };

                string badgeText = count > 1 ? string.Format("#{0}\n+{1}", lineNums[0], count - 1) : string.Format("#{0}", lineNums[0]);
                string badgeTooltip = FormatOccurrenceTooltip(lineNums);

                cardItems.Add(new AssistantTemplateCardItemData
                {
                    BadgeText = badgeText,
                    BadgeTooltip = badgeTooltip,
                    RowData = rowData,
                    Full = full,
                    Count = count
                });
            }

            if (cardItems.Count == 0)
            {
                if (TxtTemplateStatus != null)
                {
                    TxtTemplateStatus.Text = "Chưa tìm thấy bản mẫu chứa biến nào trong bài viết.";
                }
                StackTemplateRows.Children.Add(CreateAssistantEmptyNotice("Chưa tìm thấy bản mẫu chứa biến nào trong bài viết."));
                return;
            }

            if (TxtTemplateStatus != null)
            {
                int totalVarOccurrences = cardItems.Sum(c => c.Count);
                TxtTemplateStatus.Text = string.Format("Tìm thấy {0} bản mẫu chứa biến ({1} vị trí trong bài viết)", cardItems.Count, totalVarOccurrences);
            }

            int initialCount = 1000;
            int batchSize = 100;
            if (_isAutoLookupRunning || _isPreloadingAutoCards)
            {
                int yieldBatch = _isAutoLookupRunning ? 100 : (_isPreloadingAutoCards ? 5 : 15);
                for (int i = 0; i < cardItems.Count; i++)
                {
                    if (!_isAutoLookupRunning && !_isPreloadingAutoCards) break;
                    RenderAssistantTemplateCardItem(cardItems[i]);
                    if ((i + 1) % yieldBatch == 0)
                    {
                        await Task.Delay(1);
                    }
                }
                if (!_isAutoLookupRunning && _hasRunAssistantAutoLookup)
                {
                    UpdateTemplateGroupBadges();
                }
            }
            else if (cardItems.Count <= initialCount)
            {
                for (int i = 0; i < cardItems.Count; i++)
                {
                    RenderAssistantTemplateCardItem(cardItems[i]);
                }
            }
            else
            {
                int renderNow = Math.Min(initialCount, cardItems.Count);
                for (int i = 0; i < renderNow; i++)
                {
                    RenderAssistantTemplateCardItem(cardItems[i]);
                }
                RenderRemainingTemplateRowsChunked(cardItems, initialCount, batchSize, currentGen);
            }
        }

        public async Task<int> RunAutoLookupTemplateAllAsync()
        {
            var candidates = new List<Border>();
            if (StackTemplateNeedInput != null && StackTemplateNeedInput.Children.Count > 0)
            {
                foreach (UIElement elem in StackTemplateNeedInput.Children)
                {
                    var card = elem as Border;
                    if (card != null) candidates.Add(card);
                }
            }
            else if (StackTemplateRows != null && StackTemplateRows.Children.Count > 0)
            {
                foreach (UIElement elem in StackTemplateRows.Children)
                {
                    var card = elem as Border;
                    if (card != null) candidates.Add(card);
                }
            }

            if (candidates.Count == 0) return 0;

            var allItems = new List<Tuple<AssistantTemplateSubItem, AssistantTemplateVarItem, TextBox, string, Border>>();

            foreach (var card in candidates)
            {
                var rowData = card.Tag as AssistantTemplateRowData;
                if (rowData == null) continue;

                if (rowData.Variables != null && rowData.Variables.Count > 0)
                {
                    for (int vIdx = 0; vIdx < rowData.Variables.Count; vIdx++)
                    {
                        var v = rowData.Variables[vIdx];
                        if (v.SubItems != null && v.SubItems.Count > 0)
                        {
                            for (int sIdx = 0; sIdx < v.SubItems.Count; sIdx++)
                            {
                                var sub = v.SubItems[sIdx];
                                if (sub != null && sub.ValueBox != null && !string.IsNullOrWhiteSpace(sub.ItemName))
                                {
                                    allItems.Add(Tuple.Create(sub, v, sub.ValueBox, sub.ItemName.Trim(), card));
                                }
                            }
                        }
                        else if (v != null && v.ValueBox != null)
                        {
                            string term = v.LookupTerm;
                            if (!string.IsNullOrWhiteSpace(term))
                            {
                                allItems.Add(Tuple.Create((AssistantTemplateSubItem)null, v, v.ValueBox, term.Trim(), card));
                            }
                        }
                    }
                }
                else if (rowData.SingleNameBox != null)
                {
                    string tName = rowData.TemplateName ?? "";
                    if (!string.IsNullOrWhiteSpace(tName))
                    {
                        allItems.Add(Tuple.Create((AssistantTemplateSubItem)null, (AssistantTemplateVarItem)null, rowData.SingleNameBox, tName.Trim(), card));
                    }
                }
            }

            if (allItems.Count == 0) return 0;

            int matched = 0;
            var cardsToMove = new HashSet<Border>();

            for (int i = 0; i < allItems.Count; i++)
            {
                var itm = allItems[i];
                var box = itm.Item3;
                string term = itm.Item4;

                // VỪA SEARCH CSDL TRỰC TIẾP
                string trans = await Task.Run(() =>
                {
                    string t = null;
                    var bulk = GetBulkTranslationsWithPriority(new List<string> { term });
                    if (bulk != null && bulk.ContainsKey(term) && !string.IsNullOrEmpty(bulk[term]))
                    {
                        t = bulk[term];
                    }
                    else
                    {
                        try { t = LookupTemplateContentSmart(term); } catch { }
                    }
                    return t;
                });

                // CẬP NHẬT GIAO DIỆN VÀ TIẾN ĐỘ NGAY LẬP TỨC
                if (!string.IsNullOrEmpty(trans))
                {
                    string rawEn = itm.Item1 != null ? itm.Item1.ItemName : (itm.Item2 != null ? itm.Item2.ParamVal : term);
                    trans = AutoWrapKnownWikilinksInProse(rawEn, trans);
                    box.Text = trans;
                    matched++;

                    var card = itm.Item5;
                    cardsToMove.Add(card);

                    var sub = itm.Item1;
                    var v = itm.Item2;
                    var rowData = card.Tag as AssistantTemplateRowData;
                    if (rowData != null)
                    {
                        if (sub != null && v != null)
                        {
                            int vIdx = rowData.Variables != null ? rowData.Variables.IndexOf(v) : -1;
                            int sIdx = v.SubItems != null ? v.SubItems.IndexOf(sub) : -1;
                            string draftKey = string.Format("{0}:::{1}:::{2}:::{3}", rowData.FullTemplate, vIdx, sIdx, sub.ItemName);
                            _assistantTemplateDrafts[draftKey] = trans;
                        }
                        else if (v != null)
                        {
                            int vIdx = rowData.Variables != null ? rowData.Variables.IndexOf(v) : -1;
                            string draftKey = string.Format("{0}:::{1}:::{2}", rowData.FullTemplate, vIdx, v.ParamKey);
                            _assistantTemplateDrafts[draftKey] = trans;
                        }
                        else
                        {
                            string draftKey = string.Format("{0}:::single", rowData.FullTemplate);
                            _assistantTemplateDrafts[draftKey] = trans;
                        }
                    }
                }

                if (_isAutoLookupRunning)
                {
                    int cur = _lookupBaseStep + i + 1;
                    UpdateLookupRunningProgress(cur, _lookupTotalSteps, "Bản mẫu", _lookupTotalMatched + matched);
                    await Task.Delay(1);
                }
            }

            if (StackTemplateNeedInput != null && StackTemplateMatched != null)
            {
                foreach (var card in cardsToMove)
                {
                    var rowData = card.Tag as AssistantTemplateRowData;
                    if ((rowData == null || IsTemplateCardTranslated(rowData)) && StackTemplateNeedInput.Children.Contains(card))
                    {
                        StackTemplateNeedInput.Children.Remove(card);
                        StackTemplateMatched.Children.Add(card);
                    }
                }
            }

            if (!_isAutoLookupRunning)
            {
                UpdateTemplateGroupBadges();
            }
            return matched;
        }

        private void BtnToggleTemplateNeedInput_Click(object sender, MouseButtonEventArgs e)
        {
            if (ContainerTemplateNeedInput == null) return;
            bool isVisible = ContainerTemplateNeedInput.Visibility == Visibility.Visible;
            ContainerTemplateNeedInput.Visibility = isVisible ? Visibility.Collapsed : Visibility.Visible;
            if (BtnToggleTemplateNeedInput != null) BtnToggleTemplateNeedInput.Text = isVisible ? "[Hiện]" : "[Ẩn]";
        }

        private void BtnToggleTemplateMatched_Click(object sender, MouseButtonEventArgs e)
        {
            if (ContainerTemplateMatched == null) return;
            bool isVisible = ContainerTemplateMatched.Visibility == Visibility.Visible;
            ContainerTemplateMatched.Visibility = isVisible ? Visibility.Collapsed : Visibility.Visible;
            if (BtnToggleTemplateMatched != null) BtnToggleTemplateMatched.Text = isVisible ? "[Hiện]" : "[Ẩn]";
        }

        private void ChkTemplateNeedInputSelectAll_Click(object sender, RoutedEventArgs e)
        {
            if (StackTemplateNeedInput == null) return;
            bool isChecked = ChkTemplateNeedInputSelectAll != null && ChkTemplateNeedInputSelectAll.IsChecked == true;
            foreach (UIElement child in StackTemplateNeedInput.Children)
            {
                var b = child as Border;
                if (b != null)
                {
                    var rowData = b.Tag as AssistantTemplateRowData;
                    if (rowData != null && rowData.ChkBox != null)
                    {
                        rowData.ChkBox.IsChecked = isChecked;
                    }
                }
            }
        }

        private void ChkTemplateMatchedSelectAll_Click(object sender, RoutedEventArgs e)
        {
            if (StackTemplateMatched == null) return;
            bool isChecked = ChkTemplateMatchedSelectAll != null && ChkTemplateMatchedSelectAll.IsChecked == true;
            foreach (UIElement child in StackTemplateMatched.Children)
            {
                var b = child as Border;
                if (b != null)
                {
                    var rowData = b.Tag as AssistantTemplateRowData;
                    if (rowData != null && rowData.ChkBox != null)
                    {
                        rowData.ChkBox.IsChecked = isChecked;
                    }
                }
            }
        }

        private int _templateLoadGeneration = 0;

        private class AssistantTemplateCardItemData
        {
            public string BadgeText;
            public string BadgeTooltip;
            public AssistantTemplateRowData RowData;
            public string Full;
            public int Count;
        }

        private void RenderRemainingTemplateRowsChunked(List<AssistantTemplateCardItemData> items, int startIndex, int batchSize, int gen)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                if (gen != _templateLoadGeneration) return;
                int endIndex = Math.Min(startIndex + batchSize, items.Count);
                for (int i = startIndex; i < endIndex; i++)
                {
                    RenderAssistantTemplateCardItem(items[i]);
                }
                if (endIndex < items.Count)
                {
                    RenderRemainingTemplateRowsChunked(items, endIndex, batchSize, gen);
                }
            }));
        }

        private void RenderAssistantTemplateCardItem(AssistantTemplateCardItemData item)
        {
            if (item == null) return;
            string full = item.Full;
            int count = item.Count;
            var card = CreateAssistantTemplateCard(item.BadgeText, item.BadgeTooltip, item.RowData, (newVal) =>
            {
                _assistantAppliedTemplates.Add(full.Trim());
                if (TxtEditorContent != null && !string.IsNullOrEmpty(full))
                {
                    string curText = TxtEditorContent.Text ?? "";
                    string repl = ApplyTranslatedWikilinksToString(newVal);
                    string searchTarget = curText.Contains(full)
                        ? full
                        : ApplyTranslatedWikilinksToString(full);
                    if (curText.Contains(searchTarget))
                    {
                        TxtEditorContent.Text = curText.Replace(searchTarget, repl);
                    }
                    SyncWikilinksAndTemplatesToInfoboxBoxes();
                    if (TxtStatus != null) TxtStatus.Text = string.Format("✓ Đã cập nhật đồng loạt {0} vị trí Bản mẫu: {1}!", count, full);
                }
            });

            bool isTranslated = IsTemplateCardTranslated(item.RowData);
            if (isTranslated)
            {
                if (StackTemplateMatched != null) StackTemplateMatched.Children.Add(card);
                else if (StackTemplateRows != null) StackTemplateRows.Children.Add(card);
            }
            else
            {
                if (StackTemplateNeedInput != null) StackTemplateNeedInput.Children.Add(card);
                else if (StackTemplateRows != null) StackTemplateRows.Children.Add(card);
            }

            if (!_isAutoLookupRunning)
            {
                UpdateTemplateGroupBadges();
            }
        }

                private string LookupTemplateContentSmart(string raw)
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
                string outsideText = Regex.Replace(raw, @"\[\[[\s\S]*?\]\]", "").Trim();
                if (!Regex.IsMatch(outsideText, @"[A-Za-z]") && transStr != raw) return transStr;
            }

            string clean = StripWikilinksForSearch(raw.Trim());
            string singleMatch = LookupTermWithPriority(clean);
            if (!string.IsNullOrEmpty(singleMatch)) return singleMatch;

            string brMatchClean = Regex.Replace(clean, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
            if (brMatchClean != clean)
            {
                string brSingle = LookupTermWithPriority(brMatchClean);
                if (!string.IsNullOrEmpty(brSingle)) return brSingle.Replace("\r\n", "<br />").Replace("\n", "<br />");
            }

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

        private Border CreateAssistantSingleTemplateCard(
            string badgeText,
            string badgeTooltip,
            AssistantTemplateRowData rowData,
            Action<string> onApply)
        {
            bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;
            var cardBorder = new Border
            {
                Background = Brushes.Transparent,
                BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#e2e8f0")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2b2d35")),
                BorderThickness = new Thickness(0, 0, 0, 1),
                CornerRadius = new CornerRadius(0),
                Padding = new Thickness(12, 7, 12, 7),
                Margin = new Thickness(0)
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
            rowData.ChkBox = chkCard;
            Grid.SetColumn(chkCard, 0);
            grid.Children.Add(chkCard);

            // Cột 1: Badge Dòng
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

            var badgeBorder = new Border
            {
                Background = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#eff6ff")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1e293b")),
                BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#bfdbfe")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(6, 2, 6, 2),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Child = new TextBlock
                {
                    Text = linePart,
                    Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0284c7")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#60a5fa")),
                    FontSize = 11,
                    FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center
                }
            };
            if (!string.IsNullOrEmpty(badgeTooltip)) badgeBorder.ToolTip = CreateAssistantToolTip(badgeTooltip, !string.IsNullOrEmpty(countPart));
            MakeLineBadgeClickable(badgeBorder, ParseLineBadgeNumber(linePart), () => rowData.FullTemplate);
            Grid.SetColumn(badgeBorder, 1);
            grid.Children.Add(badgeBorder);

            // Cột 2: Nhãn Bản mẫu
            var tbTagSingle = new TextBlock
            {
                Text = "Bản mẫu",
                Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#d97706")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#fbbf24")),
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                FontFamily = new FontFamily("Consolas, Segoe UI"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 6, 0)
            };
            Grid.SetColumn(tbTagSingle, 2);
            grid.Children.Add(tbTagSingle);

            // Cột 3: Bản mẫu gốc EN: {{ TemplateName }}
            string enTemplateStr = "{{" + rowData.TemplateName + "}}";
            var tbEnSingle = CreateAssistantFlatEnTextBox(enTemplateStr, isItalicEmpty: false, fontWeight: FontWeights.Medium);
            tbEnSingle.Margin = new Thickness(10, 0, 10, 0);
            Grid.SetColumn(tbEnSingle, 3);
            grid.Children.Add(tbEnSingle);

            // Cột 4: Bản mẫu dịch VI
            string draftKey = string.Format("{0}:::single", rowData.FullTemplate);
            string initVal = _assistantTemplateDrafts.ContainsKey(draftKey) ? _assistantTemplateDrafts[draftKey] : "";
            TextBox txtBox;
            var viBoxBorder = CreateAssistantFlatViInput(initVal, "Nhập văn bản tiếng Việt...", cardBorder, out txtBox);
            txtBox.TextChanged += (s, ev) =>
            {
                _assistantTemplateDrafts[draftKey] = txtBox.Text;
            };
            AttachAssistantViContextMenu(txtBox, () => enTemplateStr, -1, () =>
            {
                string repl = rowData.Reconstruct();
                if (!string.IsNullOrEmpty(repl))
                {
                    if (onApply != null) onApply(repl);
                    cardBorder.Opacity = 0.5;
                }
            }, null, cardBorder);
            rowData.SingleNameBox = txtBox;
            Grid.SetColumn(viBoxBorder, 4);
            grid.Children.Add(viBoxBorder);

            cardBorder.Child = grid;
            cardBorder.Tag = rowData;
            rowData.CardBorder = cardBorder;
            return cardBorder;
        }

        private Border CreateAssistantTemplateCard(
            string badgeText,
            string badgeTooltip,
            AssistantTemplateRowData rowData,
            Action<string> onApply)
        {
            if (rowData.Variables == null || rowData.Variables.Count == 0)
            {
                return CreateAssistantSingleTemplateCard(badgeText, badgeTooltip, rowData, onApply);
            }

            bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;
            var cardBorder = new Border
            {
                Background = Brushes.Transparent,
                BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#e2e8f0")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2b2d35")),
                BorderThickness = new Thickness(0, 0, 0, 1),
                CornerRadius = new CornerRadius(0),
                Padding = new Thickness(12, 7, 12, 7),
                Margin = new Thickness(0)
            };

            var mainStack = new StackPanel { Orientation = Orientation.Vertical };

            // ========== TẦNG 1: HEADER (Tên bản mẫu ở trên + Line badge + Nút Thao tác) ==========
            var headerGrid = new Grid { Margin = new Thickness(0, 0, 0, 3) };
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Trái: CheckBox (32) + Badge Dòng (60) + Tên Bản Mẫu
            var leftHeaderGrid = new Grid { VerticalAlignment = VerticalAlignment.Center };
            leftHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0) });
            leftHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
            leftHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            leftHeaderGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            leftHeaderGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var chkCard = new CheckBox
            {
                IsChecked = true,
                Visibility = Visibility.Collapsed,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Style = TryFindResource("ModernCardCheckBox") as Style
            };
            rowData.ChkBox = chkCard;
            Grid.SetRow(chkCard, 0);
            Grid.SetColumn(chkCard, 0);
            leftHeaderGrid.Children.Add(chkCard);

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

            var badgeBorder = new Border
            {
                Background = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#eff6ff")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1e293b")),
                BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#bfdbfe")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155")),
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
                    FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center
                }
            };
            if (!string.IsNullOrEmpty(badgeTooltip)) badgeBorder.ToolTip = CreateAssistantToolTip(badgeTooltip, !string.IsNullOrEmpty(countPart));
            MakeLineBadgeClickable(badgeBorder, ParseLineBadgeNumber(linePart), () => rowData.FullTemplate);
            Grid.SetRow(badgeBorder, 0);
            Grid.SetColumn(badgeBorder, 1);
            leftHeaderGrid.Children.Add(badgeBorder);

            if (!string.IsNullOrEmpty(countPart))
            {
                var tbCount = new TextBlock
                {
                    Text = countPart,
                    Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#7c3aed")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#c084fc")),
                    FontSize = 10,
                    FontWeight = FontWeights.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 2, 0, 0)
                };
                if (!string.IsNullOrEmpty(badgeTooltip)) tbCount.ToolTip = CreateAssistantToolTip(badgeTooltip, true);
                Grid.SetRow(tbCount, 1);
                Grid.SetColumn(tbCount, 1);
                leftHeaderGrid.Children.Add(tbCount);
            }

            // Tên Bản Mẫu {{ TemplateName }}
            var spNameText = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
            spNameText.Children.Add(new TextBlock
            {
                Text = "{{",
                Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#64748b")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#94a3b8")),
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                FontFamily = new FontFamily("Consolas, Segoe UI")
            });
            var tbName = new TextBox
            {
                Text = rowData.TemplateName,
                Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#b45309")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#fbbf24")),
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                FontFamily = new FontFamily("Consolas, Segoe UI"),
                IsReadOnly = true,
                IsReadOnlyCaretVisible = false,
                IsInactiveSelectionHighlightEnabled = false,
                Cursor = Cursors.IBeam,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center
            };
            spNameText.Children.Add(tbName);
            spNameText.Children.Add(new TextBlock
            {
                Text = "}}",
                Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#64748b")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#94a3b8")),
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                FontFamily = new FontFamily("Consolas, Segoe UI")
            });
            AttachEnglishAreaContextMenu(spNameText, () => rowData.TemplateName);
            bool isSingleCompact = (rowData.Variables != null && rowData.Variables.Count == 1
                && (rowData.Variables[0].SubItems == null || rowData.Variables[0].SubItems.Count <= 1));

            if (!isSingleCompact)
            {
                Grid.SetRow(spNameText, 0);
                Grid.SetColumn(spNameText, 2);
                leftHeaderGrid.Children.Add(spNameText);

                Grid.SetColumn(leftHeaderGrid, 0);
                headerGrid.Children.Add(leftHeaderGrid);
            }

            var tbStatus = new TextBlock
            {
                Text = "",
                Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#64748b")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#858585")),
                FontSize = 11,
                Margin = new Thickness(0, 4, 0, 0),
                Visibility = Visibility.Collapsed
            };
            rowData.StatusBlock = tbStatus;
            rowData.CardBorder = cardBorder;

            if (_assistantAppliedTemplates.Contains(rowData.FullTemplate.Trim()))
            {
                cardBorder.BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#86efac")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#15803d"));
                cardBorder.Opacity = 0.45;
            }

            if (!isSingleCompact)
            {
                mainStack.Children.Add(headerGrid);
            }

            // ========== TẦNG 3: DANH SÁCH THAM SỐ DẠNG BẢNG 5 CỘT (32 | 60 | 140 Biến | * Tiếng Anh | * Tiếng Việt) ==========
            if (rowData.Variables != null && rowData.Variables.Count > 0)
            {
                Func<string, Grid> createParamRowGrid = (paramLabel) =>
                {
                    var g = CreateAssistantColumnGrid(hasThirdCol: true, thirdColWidth: 140);
                    g.Margin = new Thickness(0, isSingleCompact ? 0 : 3, 0, isSingleCompact ? 0 : 3);

                    if (isSingleCompact)
                    {
                        leftHeaderGrid.Children.Remove(chkCard);
                        Grid.SetColumn(chkCard, 0);
                        g.Children.Add(chkCard);

                        leftHeaderGrid.Children.Remove(badgeBorder);
                        Grid.SetColumn(badgeBorder, 1);
                        g.Children.Add(badgeBorder);

                        spNameText.Margin = new Thickness(6, 0, 6, 0);
                        Grid.SetColumn(spNameText, 2);
                        g.Children.Add(spNameText);
                    }
                    else if (!string.IsNullOrEmpty(paramLabel))
                    {
                        var tbLbl = new TextBlock
                        {
                            Text = paramLabel,
                            Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#d97706")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#fbbf24")),
                            FontSize = 12,
                            FontWeight = FontWeights.Bold,
                            FontFamily = new FontFamily("Consolas, Segoe UI"),
                            TextTrimming = TextTrimming.CharacterEllipsis,
                            VerticalAlignment = VerticalAlignment.Center,
                            Margin = new Thickness(6, 0, 6, 0)
                        };
                        Grid.SetColumn(tbLbl, 2);
                        g.Children.Add(tbLbl);
                    }
                    return g;
                };

                for (int vIdx = 0; vIdx < rowData.Variables.Count; vIdx++)
                {
                    var v = rowData.Variables[vIdx];
                    string label = v.IsNamed ? ("| " + v.ParamKey + " =") : string.Format("| {0} =", vIdx + 1);

                    if (v.SubItems != null && v.SubItems.Count > 0)
                    {
                        for (int sIdx = 0; sIdx < v.SubItems.Count; sIdx++)
                        {
                            var sub = v.SubItems[sIdx];
                            var subGrid = createParamRowGrid(sIdx == 0 ? label : "");

                            // Cột 3: EN Name + Suffix Badge
                            var enContainer = new Border
                            {
                                Background = Brushes.Transparent,
                                BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#cbd5e1")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155")),
                                BorderThickness = new Thickness(0, 0, 0, 1),
                                CornerRadius = new CornerRadius(2),
                                Padding = new Thickness(4, 2, 4, 2),
                                VerticalAlignment = VerticalAlignment.Stretch,
                                Margin = new Thickness(6, 0, 6, 0)
                            };

                            var enPanel = new DockPanel { LastChildFill = true, VerticalAlignment = VerticalAlignment.Center };
                            if (!string.IsNullOrEmpty(sub.ItemSuffix))
                            {
                                var suffixBadge = new Border
                                {
                                    Background = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#e0f2fe")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1e293b")),
                                    BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#bae6fd")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155")),
                                    BorderThickness = new Thickness(1),
                                    CornerRadius = new CornerRadius(3),
                                    Padding = new Thickness(6, 1, 6, 1),
                                    Margin = new Thickness(8, 0, 0, 0),
                                    VerticalAlignment = VerticalAlignment.Center,
                                    Child = new TextBlock
                                    {
                                        Text = sub.ItemSuffix.Trim(),
                                        Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0284c7")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#38bdf8")),
                                        FontSize = 10.5,
                                        FontWeight = FontWeights.Bold,
                                        FontFamily = new FontFamily("Consolas, Segoe UI")
                                    }
                                };
                                DockPanel.SetDock(suffixBadge, Dock.Right);
                                enPanel.Children.Add(suffixBadge);
                            }

                            var tbEnName = new TextBox
                            {
                                Text = sub.ItemName,
                                Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0f172a")) : Brushes.White,
                                FontSize = GetSelectedAssistantFontSize(),
                                FontFamily = GetSelectedAssistantFontFamily(),
                                FontWeight = FontWeights.Medium,
                                VerticalAlignment = VerticalAlignment.Center,
                                TextWrapping = TextWrapping.Wrap,
                                IsReadOnly = true,
                                IsReadOnlyCaretVisible = false,
                                IsInactiveSelectionHighlightEnabled = false,
                                Cursor = Cursors.IBeam,
                                Background = Brushes.Transparent,
                                BorderThickness = new Thickness(0),
                                Padding = new Thickness(0)
                            };
                            System.Windows.Documents.Typography.SetStandardLigatures(tbEnName, false);
                            System.Windows.Documents.Typography.SetContextualAlternates(tbEnName, false);
                            enPanel.Children.Add(tbEnName);
                            enContainer.Child = enPanel;
                            AttachEnglishAreaContextMenu(enContainer, () => sub.ItemName);
                            Grid.SetColumn(enContainer, 3);
                            subGrid.Children.Add(enContainer);

                            // Cột 4: VI Input + Fixed Suffix Badge
                            var viBoxBorder = new Border
                            {
                                Background = Brushes.Transparent,
                                BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#cbd5e1")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155")),
                                BorderThickness = new Thickness(0, 0, 0, 1),
                                CornerRadius = new CornerRadius(2),
                                Padding = new Thickness(4, 2, 4, 2),
                                VerticalAlignment = VerticalAlignment.Stretch,
                                Margin = new Thickness(6, 0, 6, 0)
                            };

                            var viGrid = new Grid();
                            viGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                            viGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                            string draftKey = string.Format("{0}:::{1}:::{2}:::{3}", rowData.FullTemplate, vIdx, sIdx, sub.ItemName);
                            string initVal = _assistantTemplateDrafts.ContainsKey(draftKey) ? _assistantTemplateDrafts[draftKey] : "";
                            bool initFromWikilink = false;
                            if (string.IsNullOrEmpty(initVal) && IsPureWikilinkTranslated(sub.ItemName))
                            {
                                initVal = ApplyTranslatedWikilinksToString(sub.ItemName);
                                initFromWikilink = true;
                            }

                            var txtVi = new TextBox
                            {
                                Text = initVal,
                                Tag = initFromWikilink ? "wikilink_synced" : null,
                                Background = Brushes.Transparent,
                                Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0f172a")) : Brushes.White,
                                CaretBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0284c7")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#007acc")),
                                BorderThickness = new Thickness(0),
                                FontSize = GetSelectedAssistantFontSize(),
                                FontFamily = GetSelectedAssistantFontFamily(),
                                FontWeight = FontWeights.Medium,
                                TextWrapping = TextWrapping.Wrap,
                                AcceptsReturn = false,
                                VerticalAlignment = VerticalAlignment.Center
                            };
                            AttachAssistantViContextMenu(txtVi, () => sub.ItemName, -1, rowElement: viBoxBorder);

                            txtVi.TextChanged += (s, ev) =>
                            {
                                if (txtVi.IsKeyboardFocused) txtVi.Tag = null;
                                _assistantTemplateDrafts[draftKey] = txtVi.Text;
                                RefreshTemplateWikilinkChips(cardBorder);
                                if (!_isAutoLookupRunning) UpdateAutoProgressState();
                            };
                            AttachAssistantInputFocusAnimation(txtVi, viBoxBorder, cardBorder, isLight);

                            var gridInput = CreatePlaceholderTextBoxHost(txtVi, "Nhập văn bản tiếng Việt...");
                            Grid.SetColumn(gridInput, 0);
                            viGrid.Children.Add(gridInput);

                            if (!string.IsNullOrEmpty(sub.ItemSuffix))
                            {
                                var viSuffixBadge = new Border
                                {
                                    Background = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#e0f2fe")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1e293b")),
                                    BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#bae6fd")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155")),
                                    BorderThickness = new Thickness(1),
                                    CornerRadius = new CornerRadius(3),
                                    Padding = new Thickness(6, 1, 6, 1),
                                    Margin = new Thickness(6, 0, 0, 0),
                                    VerticalAlignment = VerticalAlignment.Center,
                                    ToolTip = "Định dạng số lượng / cấp độ này sẽ tự động gắn vào sau tên dịch",
                                    Child = new TextBlock
                                    {
                                        Text = sub.ItemSuffix.Trim(),
                                        Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0284c7")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#38bdf8")),
                                        FontSize = 10.5,
                                        FontWeight = FontWeights.Bold,
                                        FontFamily = new FontFamily("Consolas, Segoe UI")
                                    }
                                };
                                Grid.SetColumn(viSuffixBadge, 1);
                                viGrid.Children.Add(viSuffixBadge);
                            }

                            viBoxBorder.Child = viGrid;
                            sub.ValueBox = txtVi;
                            AttachSmartDropTarget(txtVi);
                            Grid.SetColumn(viBoxBorder, 4);
                            subGrid.Children.Add(viBoxBorder);

                            mainStack.Children.Add(subGrid);
                            var subChipRow = BuildTemplateWikilinkChipRow(sub.ItemName, txtVi, isLight);
                            if (subChipRow != null) mainStack.Children.Add(subChipRow);
                        }
                    }
                    else
                    {
                        var varGrid = createParamRowGrid(label);

                        // Cột 3: EN
                        var tbEn = CreateAssistantFlatEnTextBox(v.ParamVal, isItalicEmpty: true);
                        tbEn.Margin = new Thickness(10, 2, 10, 2);
                        Grid.SetColumn(tbEn, 3);
                        varGrid.Children.Add(tbEn);

                        // Cột 4: VI
                        string draftKey = string.Format("{0}:::{1}:::{2}", rowData.FullTemplate, vIdx, v.ParamKey);
                        string initVal = _assistantTemplateDrafts.ContainsKey(draftKey) ? _assistantTemplateDrafts[draftKey] : "";
                        bool initFromWikilink = false;
                        if (string.IsNullOrEmpty(initVal) && IsPureWikilinkTranslated(v.ParamVal))
                        {
                            initVal = ApplyTranslatedWikilinksToString(v.ParamVal);
                            initFromWikilink = true;
                        }
                        else if (!string.IsNullOrEmpty(initVal) && !string.IsNullOrEmpty(v.ParamVal) && v.ParamVal.Contains("[["))
                        {
                            initVal = AutoWrapKnownWikilinksInProse(v.ParamVal, initVal);
                        }
                        TextBox txtVi;
                        var viBoxBorder = CreateAssistantFlatViInput(initVal, "Nhập văn bản tiếng Việt...", cardBorder, out txtVi, acceptsReturn: true);
                        if (initFromWikilink) txtVi.Tag = "wikilink_synced";
                        AttachAssistantViContextMenu(txtVi, () => v.ParamVal, -1, rowElement: viBoxBorder);
                        txtVi.TextChanged += (s, ev) =>
                        {
                            if (txtVi.IsKeyboardFocused) txtVi.Tag = null;
                            _assistantTemplateDrafts[draftKey] = txtVi.Text;
                            RefreshTemplateWikilinkChips(cardBorder);
                            if (!_isAutoLookupRunning) UpdateAutoProgressState();
                        };

                        v.ValueBox = txtVi;
                        AttachSmartDropTarget(txtVi);
                        Grid.SetColumn(viBoxBorder, 4);
                        varGrid.Children.Add(viBoxBorder);

                        mainStack.Children.Add(varGrid);
                        var varChipRow = BuildTemplateWikilinkChipRow(v.ParamVal, txtVi, isLight);
                        if (varChipRow != null) mainStack.Children.Add(varChipRow);
                    }
                }
            }

            mainStack.Children.Add(tbStatus);
            cardBorder.Child = mainStack;
            cardBorder.Tag = rowData;

            return cardBorder;
        }

        public void ApplyTemplateFilter(bool onlyUntranslated)
        {
            if (StackTemplateRows == null) return;
            foreach (var child in StackTemplateRows.Children)
            {
                var border = child as Border;
                if (border == null) continue;
                var rowData = border.Tag as AssistantTemplateRowData;
                if (rowData != null)
                {
                    bool hasTrans = rowData.HasAnyFilledValue();
                    if (onlyUntranslated)
                    {
                        // Liệt kê các bản mẫu chưa có bản dịch
                        border.Visibility = !hasTrans ? Visibility.Visible : Visibility.Collapsed;
                    }
                    else
                    {
                        border.Visibility = Visibility.Visible;
                    }
                }
            }
        }

        private void ChkTemplateSelectAll_Click(object sender, RoutedEventArgs e)
        {
            if (StackTemplateRows == null) return;
            bool isChecked = ChkTemplateSelectAll != null && ChkTemplateSelectAll.IsChecked == true;
            foreach (var child in StackTemplateRows.Children)
            {
                var border = child as Border;
                if (border == null) continue;
                var rowData = border.Tag as AssistantTemplateRowData;
                if (rowData != null && rowData.ChkBox != null)
                {
                    rowData.ChkBox.IsChecked = isChecked;
                }
            }
        }

        private IEnumerable<Border> GetAllTemplateRowBorders()
        {
            Panel[] panels = { StackTemplateNeedInput, StackTemplateMatched, StackTemplateRows };
            foreach (var p in panels)
            {
                if (p == null) continue;
                foreach (UIElement child in p.Children)
                {
                    var b = child as Border;
                    if (b != null) yield return b;
                }
            }
        }

        private bool IsPureWikilinkTranslated(string input)
        {
            if (!HasAllWikilinksTranslated(input)) return false;
            string outside = Regex.Replace(input, @"\[\[[\s\S]*?\]\]", "").Trim();
            return !Regex.IsMatch(outside, @"[A-Za-z]");
        }

        private Grid BuildTemplateWikilinkChipRow(string rawEn, TextBox txtVi, bool isLight)
        {
            if (string.IsNullOrEmpty(rawEn) || !rawEn.Contains("[[") || txtVi == null) return null;
            var matches = Regex.Matches(rawEn, @"\[\[([\s\S]*?)\]\]");
            if (matches.Count == 0) return null;

            var chipPanel = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 2, 6, 0) };
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (Match m in matches)
            {
                string inner = m.Groups[1].Value;
                string target = inner;
                string label = inner;
                bool isPiped = inner.Contains("|");
                if (isPiped)
                {
                    var parts = inner.Split(new[] { '|' }, 2);
                    target = parts[0];
                    label = parts[1];
                }
                string cleanTarget = target.Trim();
                string cleanLabel = label.Trim();
                if (string.IsNullOrEmpty(cleanTarget)) continue;

                string viTarget = "";
                if (_assistantWikilinkMap != null) _assistantWikilinkMap.TryGetValue(cleanTarget, out viTarget);

                bool hasVi = !string.IsNullOrWhiteSpace(viTarget);
                string finalTarget = hasVi ? viTarget.Trim() : cleanTarget;
                string chipText = string.Format("[[{0}]]", finalTarget);

                if (!seen.Add(cleanTarget)) continue;

                bool isDone = IsTemplateChipAlreadyInText(txtVi.Text, chipText);
                bool showChip = hasVi && (isPiped || !isDone);

                var chipBtn = new Button
                {
                    Content = chipText,
                    Visibility = showChip ? Visibility.Visible : Visibility.Collapsed,
                    Height = 22,
                    Padding = new Thickness(8, 0, 8, 0),
                    Margin = new Thickness(0, 0, 5, 2),
                    Background = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#e0f2fe")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#172554")),
                    BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#7dd3fc")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#38bdf8")),
                    BorderThickness = new Thickness(1),
                    Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0369a1")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#7dd3fc")),
                    FontSize = 10.5,
                    FontWeight = FontWeights.Bold,
                    Cursor = Cursors.Hand,
                    Tag = Tuple.Create(cleanTarget, isPiped ? cleanLabel : null, txtVi),
                    ToolTip = string.Format("Kéo-thả hoặc bấm để chèn '{0}'", chipText)
                };
                ApplyModernButtonCorner(chipBtn, 4);
                ApplyTemplateChipVisualState(chipBtn, chipText, txtVi.Text, isLight);

                Point startDragPoint = new Point(0, 0);
                bool isMouseDown = false;
                chipBtn.PreviewMouseLeftButtonDown += (s, ev) =>
                {
                    if (!chipBtn.IsEnabled) return;
                    startDragPoint = ev.GetPosition(null);
                    isMouseDown = true;
                };
                chipBtn.PreviewMouseMove += (s, ev) =>
                {
                    if (!chipBtn.IsEnabled) return;
                    if (isMouseDown && ev.LeftButton == MouseButtonState.Pressed)
                    {
                        Point mousePos = ev.GetPosition(null);
                        Vector diff = startDragPoint - mousePos;
                        if (Math.Abs(diff.X) > SystemParameters.MinimumHorizontalDragDistance ||
                            Math.Abs(diff.Y) > SystemParameters.MinimumVerticalDragDistance)
                        {
                            isMouseDown = false;
                            string dragText = GetChipPlainToken(chipBtn);
                            try
                            {
                                _isDraggingWikilink = true;
                                var dragSpec = chipBtn.Tag as Tuple<string, string, TextBox>;
                                _isDraggingPipedWikilink = dragSpec != null && dragSpec.Item2 != null;
                                _draggedWikilinkText = dragText;
                                _activeDragTargetTextBox = txtVi;
                                _dragSourceTargetTextBox = txtVi;
                                _dragReplaceWordCount = 1;
                                StartDragMouseHook();
                                DragDrop.DoDragDrop(chipBtn, dragText, DragDropEffects.Copy);
                            }
                            finally
                            {
                                StopDragMouseHook();
                                _isDraggingWikilink = false;
                                _isDraggingPipedWikilink = false;
                                _draggedWikilinkText = null;
                                _activeDragTargetTextBox = null;
                                _dragSourceTargetTextBox = null;
                                _refreshDragSelection = null;
                            }
                        }
                    }
                };
                chipBtn.PreviewMouseLeftButtonUp += (s, ev) => { isMouseDown = false; };

                chipBtn.Click += (s, ev) =>
                {
                    string insertVal = GetChipPlainToken(chipBtn);
                    string cur = txtVi.Text ?? "";
                    int selStart = txtVi.SelectionStart;
                    int selLen = txtVi.SelectionLength;
                    if (selLen == 0)
                    {
                        int landStart, landLen;
                        if (TryFindUnwrappedWikilinkLandingSpot(cur, insertVal, out landStart, out landLen))
                        {
                            txtVi.Text = CleanDuplicateWikilinkBrackets(cur.Remove(landStart, landLen).Insert(landStart, insertVal));
                            txtVi.Focus();
                            txtVi.SelectionStart = Math.Min(landStart + insertVal.Length, txtVi.Text.Length);
                            txtVi.SelectionLength = 0;
                            return;
                        }
                    }
                    if (selLen > 0)
                    {
                        string wrappedInsert = BuildPipedWikilinkFromText(insertVal, cur.Substring(selStart, selLen), preserveOuterWhitespace: false);
                        int nextCaret;
                        txtVi.Text = CleanDuplicateWikilinkBrackets(InsertTokenWithSmartSpacing(cur, selStart, selLen, wrappedInsert, out nextCaret));
                        txtVi.Focus();
                        txtVi.SelectionStart = Math.Min(nextCaret, txtVi.Text.Length);
                        txtVi.SelectionLength = 0;
                    }
                    else
                    {
                        int pos = (selStart >= 0 && selStart <= cur.Length) ? selStart : cur.Length;
                        int nextCaret;
                        txtVi.Text = CleanDuplicateWikilinkBrackets(InsertTokenWithSmartSpacing(cur, pos, 0, insertVal, out nextCaret));
                        txtVi.Focus();
                        txtVi.SelectionStart = Math.Min(nextCaret, txtVi.Text.Length);
                        txtVi.SelectionLength = 0;
                    }
                };

                chipPanel.Children.Add(chipBtn);
            }

            if (chipPanel.Children.Count == 0) return null;
            bool anyVisible = false;
            foreach (UIElement ch in chipPanel.Children)
            {
                if (ch.Visibility == Visibility.Visible) { anyVisible = true; break; }
            }
            var chipRow = CreateAssistantColumnGrid(hasThirdCol: true, thirdColWidth: 140);
            chipRow.Tag = "template_wikilink_chip_row";
            chipRow.Margin = new Thickness(0, 2, 0, 4);
            chipRow.Visibility = anyVisible ? Visibility.Visible : Visibility.Collapsed;
            Grid.SetColumn(chipPanel, 4);
            chipRow.Children.Add(chipPanel);
            return chipRow;
        }

        private bool HasAllWikilinksTranslated(string input)
        {
            if (string.IsNullOrEmpty(input) || !input.Contains("[[") || _assistantWikilinkMap == null) return false;
            var matches = Regex.Matches(input, @"\[\[([\s\S]*?)\]\]");
            if (matches.Count == 0) return false;
            foreach (Match m in matches)
            {
                string inner = m.Groups[1].Value;
                string target = inner.Contains("|") ? inner.Split(new[] { '|' }, 2)[0] : inner;
                string cleanTarget = target.Trim();
                string viTarget;
                if (!_assistantWikilinkMap.TryGetValue(cleanTarget, out viTarget) || string.IsNullOrWhiteSpace(viTarget))
                {
                    return false;
                }
            }
            return true;
        }

        private static string GetChipPlainToken(Button chipBtn)
        {
            string s = (chipBtn != null ? chipBtn.Content as string : null) ?? "";
            return s.StartsWith("✓ ") ? s.Substring(2) : s;
        }

        private static bool IsTemplateChipAlreadyInText(string viText, string chipToken)
        {
            if (string.IsNullOrEmpty(viText) || string.IsNullOrEmpty(chipToken)) return false;
            if (viText.IndexOf(chipToken, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            string inner = chipToken.Trim();
            if (inner.StartsWith("[[") && inner.EndsWith("]]") && inner.Length >= 4)
            {
                inner = inner.Substring(2, inner.Length - 4);
            }
            string targetPart = inner.Contains("|") ? inner.Split(new[] { '|' }, 2)[0].Trim() : inner.Trim();
            if (string.IsNullOrEmpty(targetPart)) return false;
            return viText.IndexOf("[[" + targetPart + "]]", StringComparison.OrdinalIgnoreCase) >= 0
                || viText.IndexOf("[[" + targetPart + "|", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void ApplyTemplateChipVisualState(Button btn, string chipText, string viText, bool isLight)
        {
            if (btn == null) return;
            bool isDone = IsTemplateChipAlreadyInText(viText, chipText);
            btn.IsEnabled = !isDone;
            btn.Cursor = isDone ? Cursors.Arrow : Cursors.Hand;
            btn.Content = isDone ? ("✓ " + chipText) : chipText;
            btn.Opacity = isDone ? 0.5 : 1.0;
            if (isDone)
            {
                btn.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#f1f5f9" : "#18181b"));
                btn.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#e2e8f0" : "#3f3f46"));
                btn.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#94a3b8" : "#71717a"));
                btn.ToolTip = string.Format("✓ Đã hoàn thành (đã có '{0}' trong ô Tiếng Việt)", chipText);
            }
            else
            {
                btn.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#e0f2fe" : "#172554"));
                btn.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#7dd3fc" : "#38bdf8"));
                btn.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#0369a1" : "#7dd3fc"));
                btn.ToolTip = string.Format("Kéo-thả hoặc bấm để chèn '{0}'", chipText);
            }
        }

        private void RefreshTemplateWikilinkChips(Border cardBorder)
        {
            if (cardBorder == null) return;
            var mainStack = cardBorder.Child as StackPanel;
            if (mainStack == null) return;
            bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;
            foreach (UIElement child in mainStack.Children)
            {
                var chipRow = child as Grid;
                if (chipRow == null || (chipRow.Tag as string) != "template_wikilink_chip_row") continue;
                bool anyVisible = false;
                foreach (UIElement rc in chipRow.Children)
                {
                    var wp = rc as WrapPanel;
                    if (wp == null) continue;
                    foreach (UIElement wpc in wp.Children)
                    {
                        var btn = wpc as Button;
                        if (btn == null) continue;
                        var spec = btn.Tag as Tuple<string, string, TextBox>;
                        if (spec == null) continue;
                        string cleanTarget = spec.Item1;
                        string cleanLabel = spec.Item2;
                        TextBox txtVi = spec.Item3;
                        bool isPiped = cleanLabel != null;

                        string viTarget = "";
                        if (_assistantWikilinkMap != null) _assistantWikilinkMap.TryGetValue(cleanTarget, out viTarget);
                        if (string.IsNullOrWhiteSpace(viTarget))
                        {
                            btn.Visibility = Visibility.Collapsed;
                            continue;
                        }
                        string finalTarget = viTarget.Trim();
                        string chipText = string.Format("[[{0}]]", finalTarget);
                        bool isDone = IsTemplateChipAlreadyInText(txtVi != null ? txtVi.Text : "", chipText);
                        if (!isPiped && isDone)
                        {
                            btn.Visibility = Visibility.Collapsed;
                        }
                        else
                        {
                            btn.Visibility = Visibility.Visible;
                            anyVisible = true;
                            ApplyTemplateChipVisualState(btn, chipText, txtVi != null ? txtVi.Text : "", isLight);
                        }
                    }
                }
                chipRow.Visibility = anyVisible ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void SyncWikilinksToTemplateBoxes()
        {
            foreach (var border in GetAllTemplateRowBorders())
            {
                RefreshTemplateWikilinkChips(border);
                var rowData = border.Tag as AssistantTemplateRowData;
                if (rowData == null || rowData.Variables == null) continue;
                for (int vIdx = 0; vIdx < rowData.Variables.Count; vIdx++)
                {
                    var v = rowData.Variables[vIdx];
                    if (v.SubItems != null && v.SubItems.Count > 0)
                    {
                        for (int sIdx = 0; sIdx < v.SubItems.Count; sIdx++)
                        {
                            var sub = v.SubItems[sIdx];
                            if (sub == null || sub.ValueBox == null || string.IsNullOrEmpty(sub.ItemName)) continue;
                            if (!IsPureWikilinkTranslated(sub.ItemName)) continue;
                            if (string.IsNullOrWhiteSpace(sub.ValueBox.Text) || (sub.ValueBox.Tag as string) == "wikilink_synced")
                            {
                                string synced = ApplyTranslatedWikilinksToString(sub.ItemName);
                                sub.ValueBox.Tag = "wikilink_synced";
                                sub.ValueBox.Text = synced;
                                string draftKey = string.Format("{0}:::{1}:::{2}:::{3}", rowData.FullTemplate, vIdx, sIdx, sub.ItemName);
                                _assistantTemplateDrafts[draftKey] = synced;
                            }
                            else if (!string.IsNullOrWhiteSpace(sub.ValueBox.Text) && sub.ItemName.Contains("[["))
                            {
                                string wrapped = AutoWrapKnownWikilinksInProse(sub.ItemName, sub.ValueBox.Text);
                                if (wrapped != sub.ValueBox.Text)
                                {
                                    sub.ValueBox.Text = wrapped;
                                    string draftKey = string.Format("{0}:::{1}:::{2}:::{3}", rowData.FullTemplate, vIdx, sIdx, sub.ItemName);
                                    _assistantTemplateDrafts[draftKey] = wrapped;
                                }
                            }
                        }
                    }
                    else if (v != null && v.ValueBox != null && !string.IsNullOrEmpty(v.ParamVal))
                    {
                        if (IsPureWikilinkTranslated(v.ParamVal))
                        {
                            if (string.IsNullOrWhiteSpace(v.ValueBox.Text) || (v.ValueBox.Tag as string) == "wikilink_synced")
                            {
                                string synced = ApplyTranslatedWikilinksToString(v.ParamVal);
                                v.ValueBox.Tag = "wikilink_synced";
                                v.ValueBox.Text = synced;
                                string draftKey = string.Format("{0}:::{1}:::{2}", rowData.FullTemplate, vIdx, v.ParamKey);
                                _assistantTemplateDrafts[draftKey] = synced;
                            }
                        }
                        else if (!string.IsNullOrWhiteSpace(v.ValueBox.Text) && v.ParamVal.Contains("[["))
                        {
                            string wrapped = AutoWrapKnownWikilinksInProse(v.ParamVal, v.ValueBox.Text);
                            if (wrapped != v.ValueBox.Text)
                            {
                                v.ValueBox.Text = wrapped;
                                string draftKey = string.Format("{0}:::{1}:::{2}", rowData.FullTemplate, vIdx, v.ParamKey);
                                _assistantTemplateDrafts[draftKey] = wrapped;
                            }
                        }
                    }
                }
            }
            SyncWikilinksAndTemplatesToInfoboxBoxes();
        }

        private string ApplyTranslatedTemplatesToString(string input)
        {
            if (string.IsNullOrEmpty(input) || !input.Contains("{{")) return input;
            string result = input;
            foreach (var border in GetAllTemplateRowBorders())
            {
                if (border == null) continue;
                var rowData = border.Tag as AssistantTemplateRowData;
                if (rowData == null || string.IsNullOrEmpty(rowData.FullTemplate)) continue;
                if (!rowData.HasAnyFilledValue()) continue;

                string repl = ApplyTranslatedWikilinksToString(rowData.Reconstruct());
                string searchTarget = result.Contains(rowData.FullTemplate)
                    ? rowData.FullTemplate
                    : ApplyTranslatedWikilinksToString(rowData.FullTemplate);

                if (!string.IsNullOrEmpty(searchTarget) && result.Contains(searchTarget))
                {
                    result = result.Replace(searchTarget, repl);
                }
            }
            return result;
        }

        private string ApplyTranslatedWikilinksToString(string input)
        {
            if (string.IsNullOrEmpty(input) || !input.Contains("[[")) return input;
            return Regex.Replace(input, @"\[\[([\s\S]*?)\]\]", m =>
            {
                string inner = m.Groups[1].Value;
                string target = inner;
                string label = inner;
                bool isPiped = inner.Contains("|");
                if (isPiped)
                {
                    var parts = inner.Split(new[] { '|' }, 2);
                    target = parts[0];
                    label = parts[1];
                }
                string cleanTarget = target.Trim();
                string cleanLabel = label.Trim();
                string viTarget = "";
                if (_assistantWikilinkMap != null)
                {
                    _assistantWikilinkMap.TryGetValue(cleanTarget, out viTarget);
                }
                if (string.IsNullOrWhiteSpace(viTarget))
                {
                    return m.Value;
                }
                return string.Format("[[{0}]]", viTarget.Trim());
            });
        }

        private async void BtnApplyAllTemplate_Click(object sender, RoutedEventArgs e)
        {
            if (TxtEditorContent == null) return;
            string curText = TxtEditorContent.Text ?? "";
            int count = 0;

            foreach (var border in GetAllTemplateRowBorders())
            {
                if (border == null) continue;
                var rowData = border.Tag as AssistantTemplateRowData;
                if (rowData != null && !string.IsNullOrEmpty(rowData.FullTemplate))
                {
                    if (rowData.ChkBox != null && rowData.ChkBox.IsChecked != true) continue;
                    if (!rowData.HasAnyFilledValue())
                    {
                        // Chưa điền gì cả -> Giữ nguyên bình thường, không làm mờ/đen
                        if (rowData.CardBorder != null) rowData.CardBorder.Opacity = 1.0;
                        continue;
                    }

                    string repl = ApplyTranslatedWikilinksToString(rowData.Reconstruct());
                    string searchTarget = curText.Contains(rowData.FullTemplate)
                        ? rowData.FullTemplate
                        : ApplyTranslatedWikilinksToString(rowData.FullTemplate);

                    if (curText.Contains(searchTarget))
                    {
                        curText = curText.Replace(searchTarget, repl);
                        count++;
                    }

                    _assistantAppliedTemplates.Add(rowData.FullTemplate.Trim());

                    if (rowData.ApplyBtn != null)
                    {
                        bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;
                        rowData.ApplyBtn.Content = "✓ Đã áp dụng";
                        rowData.ApplyBtn.Background = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#dcfce7")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#14532d"));
                        rowData.ApplyBtn.BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#86efac")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#22c55e"));
                        rowData.ApplyBtn.Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#15803d")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#86efac"));
                    }
                    if (rowData.CardBorder != null)
                    {
                        bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;
                        rowData.CardBorder.BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#86efac")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#15803d"));
                        rowData.CardBorder.Opacity = 0.45;
                    }
                }
            }

            _textBeforeTemplateApply = TxtEditorContent.Text;

            TxtEditorContent.Text = curText;
            SyncWikilinksAndTemplatesToInfoboxBoxes();
            UpdateAllAssistantRevertButtons();
            if (TxtStatus != null) TxtStatus.Text = string.Format("✓ Đã áp dụng đồng loạt {0} Bản mẫu vào bài viết thành công!", count);

            var btn = BtnApplyAllTemplate;
            if (btn != null)
            {
                object oldContent = btn.Content;
                btn.Content = "✓ Đã áp dụng";
                btn.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#14532d"));
                btn.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#22c55e"));
                btn.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#86efac"));

                await Task.Delay(2000);

                btn.Content = oldContent;
                btn.ClearValue(Button.BackgroundProperty);
                btn.ClearValue(Button.BorderBrushProperty);
                btn.ClearValue(Button.ForegroundProperty);
            }
        }

        private string _textBeforeTemplateApply = null;
        private void BtnTemplateRevert_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_textBeforeTemplateApply) || TxtEditorContent == null)
            {
                ShowNotification("Chưa có thay đổi Bản mẫu nào để khôi phục!", "Khôi Phục Bản Mẫu", NotificationType.Warning);
                return;
            }
            TxtEditorContent.Text = _textBeforeTemplateApply;
            _textBeforeTemplateApply = null;
            _assistantAppliedTemplates.Clear();
            UpdateAllAssistantRevertButtons();
            InvalidateAssistantTabCache("template");
            LoadAssistantTemplate();
            ShowNotification("Đã hoàn tác Bản mẫu về trước khi áp dụng!", "Khôi Phục Bản Mẫu", NotificationType.Success);
            if (TxtStatus != null) TxtStatus.Text = "Đã hoàn tác Bản mẫu về trước khi áp dụng!";
        }
    }
}
