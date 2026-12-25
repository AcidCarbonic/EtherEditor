using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using EtherEditorNative.Backend;

namespace EtherEditorNative.Views
{
    public partial class TranslateView : UserControl
    {
        // ==================== 6. PROSE TAB ====================
        private void LoadAssistantProse()
        {
            try
            {
                if (StackProseRows == null) return;
                StackProseRows.Children.Clear();
                _activeProseCards.Clear();
                _assistantProseSectionNames.Clear();
                _activeProseSectionContainers.Clear();
                UpdateProseFilterButtonStyles();

                string text = GetAssistantWorkingText();
                string[] lines = text.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);

                var matches = new List<Tuple<int, string>>();
                int templateDepth = 0;
                int enemyAttacksDepth = 0;
                int enemyAttacksIndex = 0;
                bool inTable = false;
                bool inComment = false;
                string activeTechBlockTag = null;
                bool inTrivia = false;
                var activeSections = new List<string>();
                int sectionEpoch = 0;

                for (int i = 0; i < lines.Length; i++)
                {
                    string raw = lines[i];
                    string tr = raw.Trim();
                    if (string.IsNullOrEmpty(tr)) continue;

                    var secBegins = Regex.Matches(raw, @"<section\s+begin\s*=\s*[""']([^""']*)[""']\s*/>", RegexOptions.IgnoreCase);
                    var secEnds = Regex.Matches(raw, @"<section\s+end\s*=\s*[""']([^""']*)[""']\s*/>", RegexOptions.IgnoreCase);
                    foreach (Match mb in secBegins)
                    {
                        string bn = mb.Groups[1].Value.Trim();
                        if (string.IsNullOrEmpty(bn)) bn = "(không tên)";
                        if (!activeSections.Contains(bn))
                        {
                            if (activeSections.Count == 0) sectionEpoch++;
                            activeSections.Add(bn);
                        }
                    }

                    try
                    {
                    // 1. Handle multi-line HTML comments <!-- ... -->
                    if (inComment)
                    {
                        if (tr.Contains("-->")) inComment = false;
                        continue;
                    }
                    if (tr.StartsWith("<!--") && !tr.Contains("-->"))
                    {
                        inComment = true;
                        continue;
                    }
                    if (tr.StartsWith("<!--") && tr.EndsWith("-->")) continue;

                    // 1b. Handle multi-line technical/gallery blocks (<nowiki>, <pre>, <syntaxhighlight>, <source>, <gallery>)
                    if (activeTechBlockTag != null)
                    {
                        if (Regex.IsMatch(tr, @"</" + Regex.Escape(activeTechBlockTag) + @"\s*>", RegexOptions.IgnoreCase))
                        {
                            activeTechBlockTag = null;
                        }
                        continue;
                    }
                    var mTechOpen = Regex.Match(tr, @"^[:;*#\s]*<(nowiki|pre|syntaxhighlight|source|gallery)\b(?![^>]*/>\s*$)(?:[^>]*)>", RegexOptions.IgnoreCase);
                    if (mTechOpen.Success)
                    {
                        string tagName = mTechOpen.Groups[1].Value;
                        if (!Regex.IsMatch(tr, @"</" + Regex.Escape(tagName) + @"\s*>", RegexOptions.IgnoreCase))
                        {
                            activeTechBlockTag = tagName;
                            continue;
                        }
                        if (Regex.IsMatch(tr, @"</" + Regex.Escape(tagName) + @"\s*>\s*$", RegexOptions.IgnoreCase))
                        {
                            continue;
                        }
                    }

                    // 2. Handle tables {| ... |}
                    if (tr.StartsWith("{|"))
                    {
                        inTable = true;
                        continue;
                    }
                    if (inTable)
                    {
                        if (tr.StartsWith("|}") || tr.Contains("|}")) inTable = false;
                        continue;
                    }

                    // 2b. Track section headers to detect Trivia / Thông tin bên lề section
                    if (tr.StartsWith("=="))
                    {
                        var mHeader = Regex.Match(tr, @"^={2,}\s*(.*?)\s*={2,}$");
                        if (mHeader.Success)
                        {
                            string headerTitle = mHeader.Groups[1].Value.Trim().ToLowerInvariant();
                            bool isLevel2 = tr.StartsWith("==") && !tr.StartsWith("===");
                            if (isLevel2)
                            {
                                inTrivia = headerTitle.Contains("trivia") || headerTitle.Contains("thông tin bên lề");
                            }
                            else if (headerTitle.Contains("trivia") || headerTitle.Contains("thông tin bên lề"))
                            {
                                inTrivia = true;
                            }
                            continue; // Skip the header line itself
                        }
                    }

                    // 3. Handle template blocks {{ ... }}
                    int openBraces = Regex.Matches(raw, @"\{\{").Count;
                    int closeBraces = Regex.Matches(raw, @"\}\}").Count;

                    if (enemyAttacksDepth > 0)
                    {
                        enemyAttacksDepth += openBraces - closeBraces;
                        if (enemyAttacksDepth <= 0)
                        {
                            enemyAttacksDepth = 0;
                            continue;
                        }
                        var mEa = Regex.Match(raw, @"^\s*\|\s*([^=\r\n]+?)\s*=\s*(.*)$");
                        if (mEa.Success)
                        {
                            string eaKey = mEa.Groups[1].Value.Trim();
                            string eaVal = mEa.Groups[2].Value.Trim();
                            if (!Regex.IsMatch(eaKey, @"^file(?:_|$)", RegexOptions.IgnoreCase) &&
                                !string.IsNullOrWhiteSpace(eaVal) &&
                                eaVal.Length >= 2 &&
                                !Regex.IsMatch(eaVal, @"\.(?:png|jpg|jpeg|webp|gif|svg)\b", RegexOptions.IgnoreCase))
                            {
                                int eaLine = i + 1;
                                _assistantProseSectionNames[eaLine] = "Enemy Attacks " + enemyAttacksIndex + "||EA_" + enemyAttacksIndex;
                                matches.Add(Tuple.Create(eaLine, raw));
                            }
                        }
                        continue;
                    }

                    if (templateDepth == 0 && Regex.IsMatch(tr, @"^\{\{\s*Enemy\s+Attacks\b", RegexOptions.IgnoreCase))
                    {
                        int delta = openBraces - closeBraces;
                        if (delta > 0)
                        {
                            enemyAttacksDepth = delta;
                            enemyAttacksIndex++;
                        }
                        continue;
                    }

                    if (templateDepth > 0)
                    {
                        templateDepth += openBraces - closeBraces;
                        if (templateDepth < 0) templateDepth = 0;
                        continue; // Inside multi-line template block (Infobox, Dialogue, Navbox, etc.)
                    }
                    if (openBraces > closeBraces)
                    {
                        templateDepth += openBraces - closeBraces;
                        continue; // Starts a multi-line template block
                    }
                    // Bỏ qua nếu toàn bộ dòng là bản mẫu đơn lẻ (kể cả có tiền tố wikitext :, ;, *, # như :{{Sequence Recap|...}})
                    if (Regex.IsMatch(tr, @"^[:;*#\s]*\{\{.*\}\}\s*$"))
                    {
                        continue;
                    }

                    // 4. Skip horizontal dividers (----, ---, etc.)
                    if (Regex.IsMatch(tr, @"^-{3,}$") || tr.StartsWith("----")) continue;

                    // 5. Skip MediaWiki structural syntax symbols:
                    // Tables/pipes (|), curly templates ({), or header symbols (=)
                    // Các dòng bắt đầu bằng '<' được kiểm tra theo quy tắc chung: bỏ qua thẻ standalone (<ref>, <references>, thẻ đóng/mở rỗng), giữ lại nếu có văn bản thường.
                    if (Regex.IsMatch(tr, @"^[{}!|=_]")) continue;
                    if (tr.StartsWith("<") && (Regex.IsMatch(tr, @"^<references\b", RegexOptions.IgnoreCase) || Regex.IsMatch(tr, @"^<ref\b[^>]*>(?:[\s\S]*?</ref>)?\s*$", RegexOptions.IgnoreCase) || Regex.IsMatch(tr, @"^<ref\b[^>]*/>\s*$", RegexOptions.IgnoreCase)))
                    {
                        continue;
                    }

                    // Skip dialogue syntax (handled by Dialogue / RuleService tab):
                    // e.g. :'''March 7th:''', :::'''Dan Heng:''', :{{A|...}}, ::{{DIcon|...}}
                    if (IsDialogueLine(tr) || Regex.IsMatch(tr, @"^(?::+|;+|#+[*#]*|\s)*(?:'''[^':\n\r""]+'''[:\s]|:\{\{A\||:\{\{DIcon|\{\{Dialogue|\{\{Traveler\b)"))
                    {
                        continue;
                    }

                    // Bỏ qua các dòng mục tiêu nhiệm vụ / bước làm bắt đầu bằng # hoặc #* (đã được xử lý ở tab Tự Động)
                    if (Regex.IsMatch(tr, @"^[:\s]*#+"))
                    {
                        continue;
                    }

                    // Skip empty bullet/numbered list markers or standalone wrapper tags with no actual text
                    string textOnly = StripSectionTags(tr).TrimStart('*', '#', ':', ';', ' ', '\t').Trim();
                    string plainTextCheck = Regex.Replace(textOnly, @"<[^>]+>", "").Trim();
                    if (string.IsNullOrEmpty(plainTextCheck) || plainTextCheck.Length < 2) continue;

                    // 6. Skip standalone category / file / media links
                    if (Regex.IsMatch(tr, @"^[*#:\s]*\[\[(?:Category|Thể loại|File|Image|Tệp|Hình|Media):", RegexOptions.IgnoreCase)) continue;

                    // 7. Skip lines that contain only Interwiki links (e.g. [[de:...]], [[fr:...]])
                    string withoutInterwikis = Regex.Replace(tr, @"\[\[[a-z]{2,3}(?:-[a-z]+)?:[^\]]+\]\]", "", RegexOptions.IgnoreCase).Trim();
                    if (string.IsNullOrEmpty(withoutInterwikis)) continue;

                    int lineNumAdded = i + 1;
                    string secLabel = activeSections.Count > 0 ? string.Join(" / ", activeSections) : null;
                    if (string.IsNullOrEmpty(secLabel) && secEnds.Count > 0)
                    {
                        string enFallback = secEnds[0].Groups[1].Value.Trim();
                        secLabel = string.IsNullOrEmpty(enFallback) ? "(không tên)" : enFallback;
                        sectionEpoch++;
                    }
                    if (!string.IsNullOrEmpty(secLabel))
                    {
                        _assistantProseSectionNames[lineNumAdded] = secLabel + "||" + sectionEpoch;
                    }
                    matches.Add(Tuple.Create(lineNumAdded, lines[i]));
                    }
                    finally
                    {
                        foreach (Match me in secEnds)
                        {
                            string en = me.Groups[1].Value.Trim();
                            if (string.IsNullOrEmpty(en)) en = "(không tên)";
                            activeSections.RemoveAll(s => string.Equals(s, en, StringComparison.Ordinal));
                        }
                    }
                }

                if (TxtProseStatus != null)
                {
                    TxtProseStatus.Text = string.Format("Tìm thấy {0} đoạn văn bản trong bài viết", matches.Count);
                }

                UpdateProseRevertState();

                if (matches.Count == 0)
                {
                    StackProseRows.Children.Add(CreateAssistantEmptyNotice("Chưa tìm thấy đoạn văn bản nào trong bài viết."));
                    UpdateProseBatchBarState();
                    return;
                }

                _proseLoadGeneration++;
                int currentGen = _proseLoadGeneration;

                var items = new List<AssistantProseItemData>();
                foreach (var item in matches)
                {
                    int lineNum = item.Item1;
                    string currentLineInEditor = item.Item2;

                    if (!_assistantProseOriginals.ContainsKey(lineNum))
                    {
                        _assistantProseOriginals[lineNum] = currentLineInEditor;
                    }
                    string originalEnLine = _assistantProseOriginals[lineNum];

                    items.Add(new AssistantProseItemData
                    {
                        LineNum = lineNum,
                        CurrentLineInEditor = currentLineInEditor,
                        OriginalEnLine = originalEnLine
                    });
                }

                int initialCount = 5;
                int batchSize = 5;
                int renderNow = Math.Min(initialCount, items.Count);
                for (int i = 0; i < renderNow; i++)
                {
                    RenderAssistantProseRowItem(items[i]);
                }

                UpdateProseBatchBarState();

                if (items.Count > initialCount)
                {
                    RenderRemainingProseRowsChunked(items, initialCount, batchSize, currentGen);
                }
            }
            catch (Exception ex)
            {
                if (TxtProseStatus != null) TxtProseStatus.Text = "Lỗi tải văn bản: " + ex.Message;
                if (StackProseRows != null)
                {
                    StackProseRows.Children.Clear();
                    StackProseRows.Children.Add(CreateAssistantEmptyNotice("Có lỗi xảy ra khi phân tích văn bản thường: " + ex.Message));
                }
            }
        }

        private void UpdateProseBatchBarState()
        {
            int selectedCount = _activeProseCards.Count(c => c.CheckBox != null && c.CheckBox.IsChecked == true);
            int totalCount = _activeProseCards.Count;

            if (ChkSelectAllProse != null)
            {
                if (selectedCount == 0) ChkSelectAllProse.IsChecked = false;
                else if (selectedCount == totalCount && totalCount > 0) ChkSelectAllProse.IsChecked = true;
                else ChkSelectAllProse.IsChecked = null;
            }

            // Cập nhật trực tiếp bảng Dịch Gom nếu bảng phụ đang mở
            if (PaneRightProseBulk != null && PaneRightProseBulk.Visibility == Visibility.Visible)
            {
                PopulateProseBatchPrompt();
            }
        }

        private int _proseLoadGeneration = 0;

        private readonly Dictionary<int, string> _assistantProseSectionNames = new Dictionary<int, string>();
        private readonly Dictionary<string, StackPanel> _activeProseSectionContainers = new Dictionary<string, StackPanel>();

        private IEnumerable<Border> GetAllProseRowCards()
        {
            if (StackProseRows == null) yield break;
            foreach (var child in StackProseRows.Children)
            {
                var b = child as Border;
                if (b == null) continue;
                if (b.Tag is string && (string)b.Tag == "SectionGroup")
                {
                    var groupStack = b.Child as StackPanel;
                    if (groupStack != null && groupStack.Children.Count > 1)
                    {
                        var itemsStack = groupStack.Children[1] as StackPanel;
                        if (itemsStack != null)
                        {
                            foreach (var sub in itemsStack.Children)
                            {
                                var subCard = sub as Border;
                                if (subCard != null && subCard.Tag is int) yield return subCard;
                            }
                        }
                    }
                }
                else if (b.Tag is int)
                {
                    yield return b;
                }
            }
        }

        private StackPanel GetOrCreateProseSectionStack(string secKey)
        {
            StackPanel existing;
            if (_activeProseSectionContainers.TryGetValue(secKey, out existing)) return existing;

            int sepIdx = secKey.IndexOf("||", StringComparison.Ordinal);
            string secName = sepIdx >= 0 ? secKey.Substring(0, sepIdx) : secKey;
            string editableSecName = secName.Contains(" / ") ? secName.Split(new[] { " / " }, StringSplitOptions.RemoveEmptyEntries).Last().Trim() : secName;

            bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;
            var groupBorder = new Border
            {
                Tag = "SectionGroup",
                Background = Brushes.Transparent,
                BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#d8b4fe")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#6b21a8")),
                BorderThickness = new Thickness(0, 1.5, 0, 1.5),
                CornerRadius = new CornerRadius(0),
                Padding = new Thickness(0, 10, 0, 6),
                Margin = new Thickness(0, 10, 0, 16)
            };

            var outerStack = new StackPanel();
            var headerGrid = new Grid { Margin = new Thickness(9, 0, 4, 4) };
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            bool isEnemyAttacks = secKey.Contains("||EA_");
            int sectionIndex = _activeProseSectionContainers.Count + 1;
            string currentSecName = editableSecName == "(không tên)" ? "" : editableSecName;
            bool hasSecName = !isEnemyAttacks && !string.IsNullOrEmpty(currentSecName);

            var secNamePanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            secNamePanel.Children.Add(new TextBlock
            {
                Text = isEnemyAttacks ? secName : (hasSecName ? ("Section " + sectionIndex + ":") : ("Section " + sectionIndex)),
                Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#7e22ce")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#c084fc")),
                FontSize = 11.5,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 0, hasSecName ? 6 : 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            });

            if (hasSecName)
            {
                var secInputBorder = new Border
            {
                Background = Brushes.Transparent,
                BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#cbd5e1")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155")),
                BorderThickness = new Thickness(0, 0, 0, 1),
                CornerRadius = new CornerRadius(2),
                Padding = new Thickness(4, 1, 4, 1),
                MinWidth = 110,
                VerticalAlignment = VerticalAlignment.Center
            };

            var txtSecName = new TextBox
            {
                Text = currentSecName,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0f172a")) : Brushes.White,
                CaretBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0284c7")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#38bdf8")),
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Chỉnh trực tiếp tên khối <section> (Enter để đổi hàng loạt, Esc để hủy)"
            };
            AttachAssistantInputFocusAnimation(txtSecName, secInputBorder, null, isLight);

            Action commitSecRename = () =>
            {
                string newName = (txtSecName.Text ?? "").Trim();
                if (string.IsNullOrEmpty(newName))
                {
                    txtSecName.Text = currentSecName;
                    return;
                }
                if (newName != currentSecName)
                {
                    int replaced = BatchRenameSectionTag(currentSecName, newName);
                    if (replaced > 0)
                    {
                        string oldName = currentSecName;
                        currentSecName = newName;
                        ShowNotification(string.Format("Đã đổi tên section \"{0}\" → \"{1}\" ({2} thẻ)!", oldName, newName, replaced), "Đổi tên Section", NotificationType.Success);
                    }
                    else
                    {
                        txtSecName.Text = currentSecName;
                    }
                }
            };
            txtSecName.KeyDown += (s, ev) =>
            {
                if (ev.Key == Key.Enter)
                {
                    ev.Handled = true;
                    commitSecRename();
                    Keyboard.ClearFocus();
                }
                else if (ev.Key == Key.Escape)
                {
                    ev.Handled = true;
                    txtSecName.Text = currentSecName;
                    Keyboard.ClearFocus();
                }
            };
            txtSecName.LostFocus += (s, ev) => commitSecRename();
            secInputBorder.Child = CreatePlaceholderTextBoxHost(txtSecName, "Đặt tên section...");
            secNamePanel.Children.Add(secInputBorder);
            }

            Grid.SetColumn(secNamePanel, 0);
            headerGrid.Children.Add(secNamePanel);

            var itemsStack = new StackPanel();
            outerStack.Children.Add(headerGrid);
            outerStack.Children.Add(itemsStack);
            groupBorder.Child = outerStack;

            if (StackProseRows != null) StackProseRows.Children.Add(groupBorder);
            _activeProseSectionContainers[secKey] = itemsStack;
            return itemsStack;
        }

        private const string ProseWrapperTagGroup = @"(?:section|onlyinclude|includeonly|noinclude|poem|blockquote|center|div|p)";

        private static string StripSectionTags(string text)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";
            string res = Regex.Replace(text, @"^\s*(?:</?" + ProseWrapperTagGroup + @"\b[^>]*>\s*)+", "", RegexOptions.IgnoreCase);
            res = Regex.Replace(res, @"(?:\s*</?" + ProseWrapperTagGroup + @"\b[^>]*>)+\s*$", "", RegexOptions.IgnoreCase);
            res = Regex.Replace(res, @"^\s*\|\s*(?:name|desc|caption)(?:_[^\s=]+)?\s*=\s*", "", RegexOptions.IgnoreCase);
            return res;
        }

        private static string PreserveProseLinePrefixes(string oldProseLine, string newVal)
        {
            string repl = newVal ?? "";
            var eaPrefixMatch = Regex.Match(oldProseLine, @"^(\s*\|\s*(?:name|desc|caption)(?:_[^\s=]+)?\s*=\s*)", RegexOptions.IgnoreCase);
            if (eaPrefixMatch.Success)
            {
                string cleanEa = Regex.Replace(repl, @"^\s*\|\s*(?:name|desc|caption)(?:_[^\s=]+)?\s*=\s*", "", RegexOptions.IgnoreCase);
                return eaPrefixMatch.Groups[1].Value + cleanEa;
            }
            var pfxMatch = Regex.Match(oldProseLine, @"^([:;*#\s]+)");
            if (pfxMatch.Success && !repl.StartsWith(pfxMatch.Groups[1].Value.Trim()))
            {
                repl = pfxMatch.Groups[1].Value + Regex.Replace(repl, @"^[:;*#\s]+", "");
            }
            var secLeadMatch = Regex.Match(oldProseLine, @"^(\s*(?:</?" + ProseWrapperTagGroup + @"\b[^>]*>\s*)+)", RegexOptions.IgnoreCase);
            if (secLeadMatch.Success && !Regex.IsMatch(repl, @"^\s*</?" + ProseWrapperTagGroup + @"\b", RegexOptions.IgnoreCase))
            {
                repl = secLeadMatch.Groups[1].Value + repl.TrimStart();
            }
            var secTrailMatch = Regex.Match(oldProseLine, @"(\s*(?:</?" + ProseWrapperTagGroup + @"\b[^>]*>\s*)+)$", RegexOptions.IgnoreCase);
            if (secTrailMatch.Success && !Regex.IsMatch(repl, @"</?" + ProseWrapperTagGroup + @"\b[^>]*>\s*$", RegexOptions.IgnoreCase))
            {
                repl = repl.TrimEnd() + secTrailMatch.Groups[1].Value;
            }
            return repl;
        }

        private class AssistantProseItemData
        {
            public int LineNum;
            public string CurrentLineInEditor;
            public string OriginalEnLine;
        }

        private void RenderRemainingProseRowsChunked(List<AssistantProseItemData> items, int startIndex, int batchSize, int gen)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                if (gen != _proseLoadGeneration || StackProseRows == null) return;
                int endIndex = Math.Min(startIndex + batchSize, items.Count);
                for (int i = startIndex; i < endIndex; i++)
                {
                    RenderAssistantProseRowItem(items[i]);
                }
                UpdateProseBatchBarState();
                if (endIndex < items.Count)
                {
                    RenderRemainingProseRowsChunked(items, endIndex, batchSize, gen);
                }
            }));
        }

        private void RenderAssistantProseRowItem(AssistantProseItemData item)
        {
            if (StackProseRows == null || item == null) return;
            int lineNum = item.LineNum;
            string currentLineInEditor = item.CurrentLineInEditor;
            string originalEnLine = item.OriginalEnLine;

            try
            {
                CheckBox chkCard = null;
                TextBox viBox = null;
                List<Tuple<string, string, string>> wikilinks = null;
                Border trayRow = null;

                var row = CreateAssistantProseRow(lineNum, originalEnLine, (newVal) =>
                {
                    _assistantProseDrafts[lineNum] = newVal;
                    _assistantAppliedProseLines.Add(lineNum);
                    if (TxtEditorContent != null)
                    {
                        string fullText = TxtEditorContent.Text ?? "";
                        string[] allLines = fullText.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
                        int lineIdx = lineNum - 1;
                        if (lineIdx >= 0 && lineIdx < allLines.Length)
                        {
                            allLines[lineIdx] = PreserveProseLinePrefixes(allLines[lineIdx], newVal);
                            TxtEditorContent.Text = string.Join("\n", allLines);
                        }
                        else if (!string.IsNullOrEmpty(currentLineInEditor) && fullText.Contains(currentLineInEditor))
                        {
                            TxtEditorContent.Text = fullText.Replace(currentLineInEditor, newVal);
                        }
                        else if (!string.IsNullOrEmpty(originalEnLine) && fullText.Contains(originalEnLine))
                        {
                            TxtEditorContent.Text = fullText.Replace(originalEnLine, newVal);
                        }
                        if (TxtStatus != null) TxtStatus.Text = string.Format("Đã cập nhật dòng văn bản thường {0} thành công!", lineNum);
                    }
                }, out chkCard, out viBox, out wikilinks, out trayRow);

                _activeProseCards.Add(new ProseCardItem
                {
                    LineNum = lineNum,
                    OriginalText = originalEnLine,
                    ViBox = viBox,
                    Wikilinks = wikilinks,
                    CheckBox = chkCard
                });

                string secName;
                Panel targetContainer = (_assistantProseSectionNames.TryGetValue(lineNum, out secName) && !string.IsNullOrEmpty(secName))
                    ? GetOrCreateProseSectionStack(secName)
                    : StackProseRows;

                if (row != null) targetContainer.Children.Add(row);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(string.Format("Error creating prose row {0}: {1}", lineNum, ex.Message));
            }
        }

        private string _proseFilterMode = "all"; // "all" | "section" | "ref"

        private void BtnProseFilterAll_Click(object sender, RoutedEventArgs e)
        {
            if (_proseFilterMode == "all") return;
            _proseFilterMode = "all";
            UpdateProseFilterButtonStyles();
            ApplyProseAppliedFilter();
            AnimateProseFilterTransition();
        }

        private void BtnProseFilterSection_Click(object sender, RoutedEventArgs e)
        {
            if (_proseFilterMode == "section") return;
            _proseFilterMode = "section";
            UpdateProseFilterButtonStyles();
            ApplyProseAppliedFilter();
            AnimateProseFilterTransition();
        }

        private void BtnProseFilterRef_Click(object sender, RoutedEventArgs e)
        {
            if (_proseFilterMode == "ref") return;
            _proseFilterMode = "ref";
            if (ExpanderSectionRef != null && ExpanderSectionRef.Visibility == Visibility.Visible)
            {
                ExpanderSectionRef.IsExpanded = true;
            }
            UpdateProseFilterButtonStyles();
            ApplyProseAppliedFilter();
            AnimateProseFilterTransition();
        }

        private void UpdateProseFilterButtonStyles()
        {
            var inactiveFg = TryFindResource("TextSecondaryBrush") as Brush ?? Brushes.Gray;
            if (BtnProseFilterAll != null)
            {
                BtnProseFilterAll.Background = Brushes.Transparent;
                BtnProseFilterAll.Foreground = _proseFilterMode == "all" ? Brushes.White : inactiveFg;
            }
            if (BtnProseFilterSection != null)
            {
                BtnProseFilterSection.Background = Brushes.Transparent;
                BtnProseFilterSection.Foreground = _proseFilterMode == "section" ? Brushes.White : inactiveFg;
            }
            if (BtnProseFilterRef != null)
            {
                BtnProseFilterRef.Background = Brushes.Transparent;
                BtnProseFilterRef.Foreground = _proseFilterMode == "ref" ? Brushes.White : inactiveFg;
            }
            AnimateProseFilterPill();
        }

        private void AnimateProseFilterPill()
        {
            if (ProseFilterActivePill == null || ProseFilterPillTranslate == null || GridProseFilterTrack == null) return;
            Button targetBtn = _proseFilterMode == "section" ? BtnProseFilterSection
                             : _proseFilterMode == "ref" ? BtnProseFilterRef
                             : BtnProseFilterAll;
            if (targetBtn == null) return;

            if (targetBtn.ActualWidth <= 0)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(AnimateProseFilterPill));
                return;
            }

            double targetX = targetBtn.TranslatePoint(new Point(0, 0), GridProseFilterTrack).X;
            double targetW = targetBtn.ActualWidth;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var dur = TimeSpan.FromMilliseconds(180);

            if (ProseFilterActivePill.Width <= 0 || double.IsNaN(ProseFilterActivePill.Width))
            {
                ProseFilterActivePill.Width = targetW;
                ProseFilterPillTranslate.X = targetX;
                return;
            }

            ProseFilterActivePill.BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation(targetW, dur) { EasingFunction = ease });
            ProseFilterPillTranslate.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(targetX, dur) { EasingFunction = ease });
        }

        private void AnimateProseFilterTransition()
        {
            if (StackProseContentHost == null || ProseContentSlideTransform == null) return;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var dur = TimeSpan.FromMilliseconds(180);
            StackProseContentHost.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.35, 1.0, dur) { EasingFunction = ease });
            ProseContentSlideTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(6, 0, dur) { EasingFunction = ease });
        }

        private void ChkHideAppliedProse_Click(object sender, RoutedEventArgs e)
        {
            ApplyProseAppliedFilter();
        }

        private void ApplyProseAppliedFilter()
        {
            bool hideApplied = ChkHideAppliedProse != null && ChkHideAppliedProse.IsChecked == true;

            bool hasRefs = (StackRefNeedInput != null && StackRefNeedInput.Children.Count > 0)
                        || (StackRefMatched != null && StackRefMatched.Children.Count > 0)
                        || (StackRefRows != null && StackRefRows.Children.Count > 0);
            bool hasSections = false;
            if (StackProseRows != null)
            {
                foreach (var child in StackProseRows.Children)
                {
                    var b = child as Border;
                    if (b != null && b.Tag is string && (string)b.Tag == "SectionGroup")
                    {
                        hasSections = true;
                        break;
                    }
                }
            }

            if (BtnProseFilterSection != null) BtnProseFilterSection.Visibility = hasSections ? Visibility.Visible : Visibility.Collapsed;
            if (BtnProseFilterRef != null) BtnProseFilterRef.Visibility = hasRefs ? Visibility.Visible : Visibility.Collapsed;
            var filterOuterBorder = GridProseFilterTrack != null ? GridProseFilterTrack.Parent as Border : null;
            if (filterOuterBorder != null) filterOuterBorder.Visibility = (hasSections || hasRefs) ? Visibility.Visible : Visibility.Collapsed;

            if ((_proseFilterMode == "section" && !hasSections) || (_proseFilterMode == "ref" && !hasRefs))
            {
                _proseFilterMode = "all";
                UpdateProseFilterButtonStyles();
            }

            bool showRef = _proseFilterMode == "all" || _proseFilterMode == "ref";
            bool showProse = _proseFilterMode == "all" || _proseFilterMode == "section";

            if (ExpanderSectionRef != null)
            {
                UpdateRefGroupVisibility();
                ExpanderSectionRef.Visibility = (showRef && hasRefs) ? Visibility.Visible : Visibility.Collapsed;
                if (_proseFilterMode == "ref" && hasRefs) ExpanderSectionRef.IsExpanded = true;
            }

            if (ExpanderSectionLeftover != null)
            {
                bool hasLeftover = StackLeftoverRows != null && StackLeftoverRows.Children.Count > 0;
                ExpanderSectionLeftover.Visibility = (_proseFilterMode == "all" && hasLeftover) ? Visibility.Visible : Visibility.Collapsed;
            }

            if (StackProseRows == null) return;
            foreach (var child in StackProseRows.Children)
            {
                var b = child as Border;
                if (b == null) continue;
                if (!showProse)
                {
                    b.Visibility = Visibility.Collapsed;
                    continue;
                }
                if (b.Tag is string && (string)b.Tag == "SectionGroup")
                {
                    bool anyVisible = false;
                    var groupStack = b.Child as StackPanel;
                    if (groupStack != null && groupStack.Children.Count > 1)
                    {
                        var itemsStack = groupStack.Children[1] as StackPanel;
                        if (itemsStack != null)
                        {
                            foreach (var sub in itemsStack.Children)
                            {
                                var subCard = sub as Border;
                                if (subCard != null && subCard.Tag is int)
                                {
                                    int sln = (int)subCard.Tag;
                                    bool vis = !(hideApplied && _assistantAppliedProseLines.Contains(sln));
                                    subCard.Visibility = vis ? Visibility.Visible : Visibility.Collapsed;
                                    if (vis) anyVisible = true;
                                }
                            }
                        }
                    }
                    b.Visibility = anyVisible ? Visibility.Visible : Visibility.Collapsed;
                }
                else if (b.Tag is int || (b.Tag is string && (string)b.Tag == "LeftoverCard"))
                {
                    bool vis = _proseFilterMode == "all";
                    if (b.Tag is int)
                    {
                        int ln = (int)b.Tag;
                        vis = vis && !(hideApplied && _assistantAppliedProseLines.Contains(ln));
                    }
                    b.Visibility = vis ? Visibility.Visible : Visibility.Collapsed;
                }
            }
        }

        private void ChkSelectAllProse_Click(object sender, RoutedEventArgs e)
        {
            bool isChecked = ChkSelectAllProse.IsChecked == true;
            foreach (var item in _activeProseCards)
            {
                if (item.CheckBox != null) item.CheckBox.IsChecked = isChecked;
            }
            UpdateProseBatchBarState();
        }

        private List<ProseCardItem> _currentBatchTargetCards = new List<ProseCardItem>();
        private string _proseBatchNumberedLines = "";
        private string _customBatchPrompt = null;



        private void BtnRightTabDbLookup_Click(object sender, RoutedEventArgs e)
        {
            SwitchRightDrawerTab("db");
        }

        private void BtnRightTabGlossary_Click(object sender, RoutedEventArgs e)
        {
            SwitchRightDrawerTab("glossary");
        }

        private void BtnRightTabProseBulk_Click(object sender, RoutedEventArgs e)
        {
            SwitchRightDrawerTab("bulk");
        }

        private void AnimateAssistantRightTabIndicator(Button targetBtn, bool immediate = false)
        {
            if (BorderAssistantRightTabIndicator == null || targetBtn == null || GridAssistantRightTabBar == null) return;

            if (targetBtn.ActualWidth <= 0 || GridAssistantRightTabBar.ActualWidth <= 0)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
                {
                    AnimateAssistantRightTabIndicator(targetBtn, immediate);
                }));
                return;
            }

            try
            {
                Point relPoint = targetBtn.TransformToAncestor(GridAssistantRightTabBar).Transform(new Point(0, 0));
                double targetX = relPoint.X;
                double targetWidth = targetBtn.ActualWidth;

                if (TransAssistantRightTabIndicator == null) return;

                bool isFirstTime = immediate || BorderAssistantRightTabIndicator.Opacity == 0;

                if (isFirstTime)
                {
                    TransAssistantRightTabIndicator.BeginAnimation(TranslateTransform.XProperty, null);
                    BorderAssistantRightTabIndicator.BeginAnimation(FrameworkElement.WidthProperty, null);
                    BorderAssistantRightTabIndicator.Width = targetWidth;
                    TransAssistantRightTabIndicator.X = targetX;
                    if (BorderAssistantRightTabIndicator.Opacity == 0)
                    {
                        var fadeIn = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(200));
                        BorderAssistantRightTabIndicator.BeginAnimation(UIElement.OpacityProperty, fadeIn);
                    }
                    else
                    {
                        BorderAssistantRightTabIndicator.Opacity = 1.0;
                    }
                }
                else
                {
                    double currentX = TransAssistantRightTabIndicator.X;
                    double currentW = BorderAssistantRightTabIndicator.ActualWidth > 0 ? BorderAssistantRightTabIndicator.ActualWidth : targetWidth;

                    var ease = new QuarticEase { EasingMode = EasingMode.EaseOut };

                    var animX = new DoubleAnimation(currentX, targetX, TimeSpan.FromMilliseconds(220))
                    {
                        EasingFunction = ease
                    };

                    var animW = new DoubleAnimation(currentW, targetWidth, TimeSpan.FromMilliseconds(220))
                    {
                        EasingFunction = ease
                    };

                    TransAssistantRightTabIndicator.BeginAnimation(TranslateTransform.XProperty, animX);
                    BorderAssistantRightTabIndicator.BeginAnimation(FrameworkElement.WidthProperty, animW);
                }
            }
            catch
            {
            }
        }

        private void AnimateAssistantRightPane(FrameworkElement pane)
        {
            if (pane == null) return;

            pane.BeginAnimation(UIElement.OpacityProperty, null);
            pane.RenderTransform = null; // Cố định vị trí, tuyệt đối không nhảy trục Y
            pane.Opacity = 0.0;

            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

            var animOpacity = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(150))
            {
                EasingFunction = ease,
                FillBehavior = FillBehavior.Stop
            };

            animOpacity.Completed += (s, e) =>
            {
                // CRITICAL FOR IMPECCABLE CRISPNESS:
                pane.BeginAnimation(UIElement.OpacityProperty, null);
                pane.RenderTransform = null;
                pane.Opacity = 1.0;
            };

            pane.BeginAnimation(UIElement.OpacityProperty, animOpacity);
        }

        private string GetActiveRightDrawerTabKey()
        {
            if (PaneRightGlossary != null && PaneRightGlossary.Visibility == Visibility.Visible) return "glossary";
            if (PaneRightProseBulk != null && PaneRightProseBulk.Visibility == Visibility.Visible) return "bulk";
            return "db";
        }

        private Button GetActiveRightDrawerTabButton()
        {
            string key = GetActiveRightDrawerTabKey();
            if (key == "glossary") return BtnRightTabGlossary;
            if (key == "bulk") return BtnRightTabProseBulk;
            return BtnRightTabDbLookup;
        }

        public void SwitchRightDrawerTab(bool isBulk)
        {
            SwitchRightDrawerTab(isBulk ? "bulk" : "db");
        }

        public void SwitchRightDrawerTab(string tabKey)
        {
            if (string.IsNullOrEmpty(tabKey)) tabKey = "db";
            tabKey = tabKey.ToLower();

            FrameworkElement targetPane = null;
            var inactivePanes = new List<FrameworkElement>();

            if (tabKey == "bulk")
            {
                targetPane = PaneRightProseBulk;
                if (PaneRightDbLookup != null) inactivePanes.Add(PaneRightDbLookup);
                if (PaneRightGlossary != null) inactivePanes.Add(PaneRightGlossary);
            }
            else if (tabKey == "glossary")
            {
                targetPane = PaneRightGlossary;
                if (PaneRightDbLookup != null) inactivePanes.Add(PaneRightDbLookup);
                if (PaneRightProseBulk != null) inactivePanes.Add(PaneRightProseBulk);
            }
            else // "db"
            {
                targetPane = PaneRightDbLookup;
                if (PaneRightGlossary != null) inactivePanes.Add(PaneRightGlossary);
                if (PaneRightProseBulk != null) inactivePanes.Add(PaneRightProseBulk);
            }

            foreach (var inactivePane in inactivePanes)
            {
                if (inactivePane != null && inactivePane.Visibility == Visibility.Visible)
                {
                    inactivePane.BeginAnimation(UIElement.OpacityProperty, null);
                    inactivePane.RenderTransform = null;
                    inactivePane.Opacity = 1.0;
                    inactivePane.Visibility = Visibility.Collapsed;
                }
            }

            if (targetPane != null)
            {
                if (targetPane.Visibility != Visibility.Visible)
                {
                    targetPane.Visibility = Visibility.Visible;
                    AnimateAssistantRightPane(targetPane);
                }
            }

            bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;
            var bgActive = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#ffffff")) : (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#18181c"));
            var fgActive = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0f172a")) : Brushes.White;

            var bgInactive = Brushes.Transparent;
            var fgInactive = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155")) : (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#cbd5e1"));

            Button activeBtn = BtnRightTabDbLookup;
            if (tabKey == "bulk") activeBtn = BtnRightTabProseBulk;
            else if (tabKey == "glossary") activeBtn = BtnRightTabGlossary;

            if (BtnRightTabDbLookup != null)
            {
                bool isThisActive = (tabKey == "db");
                SetIsTabActive(BtnRightTabDbLookup, isThisActive);
                BtnRightTabDbLookup.Background = isThisActive ? bgActive : bgInactive;
                BtnRightTabDbLookup.Foreground = isThisActive ? fgActive : fgInactive;
                BtnRightTabDbLookup.BorderBrush = Brushes.Transparent;
            }

            if (BtnRightTabGlossary != null)
            {
                bool isThisActive = (tabKey == "glossary");
                SetIsTabActive(BtnRightTabGlossary, isThisActive);
                BtnRightTabGlossary.Background = isThisActive ? bgActive : bgInactive;
                BtnRightTabGlossary.Foreground = isThisActive ? fgActive : fgInactive;
                BtnRightTabGlossary.BorderBrush = Brushes.Transparent;
            }

            if (BtnRightTabProseBulk != null)
            {
                bool isThisActive = (tabKey == "bulk");
                SetIsTabActive(BtnRightTabProseBulk, isThisActive);
                BtnRightTabProseBulk.Background = isThisActive ? bgActive : bgInactive;
                BtnRightTabProseBulk.Foreground = isThisActive ? fgActive : fgInactive;
                BtnRightTabProseBulk.BorderBrush = Brushes.Transparent;
            }

            if (activeBtn != null && BorderAssistantLookupPane != null && BorderAssistantLookupPane.Visibility == Visibility.Visible)
            {
                AnimateAssistantRightTabIndicator(activeBtn);
            }

            if (tabKey == "bulk")
            {
                PopulateProseBatchPrompt();
            }
            else if (tabKey == "glossary")
            {
                PopulateDrawerGlossaryCategories();
                RenderDrawerGlossaryUI();
            }
            else
            {
                PopulateInstalledGamesDropdown();
            }
        }

        public void PopulateProseBatchPrompt()
        {
            // Chỉ lấy các câu được tick chọn để dịch gom
            var selected = _activeProseCards.Where(c => c.CheckBox != null && c.CheckBox.IsChecked == true).ToList();
            _currentBatchTargetCards = selected;

            if (selected.Count == 0)
            {
                _proseBatchNumberedLines = "";
                if (TxtProseBatchSource != null) TxtProseBatchSource.Text = "";
                if (TxtProseBatchSourceCount != null)
                {
                    TxtProseBatchSourceCount.Text = "Chưa tick chọn câu nào (0 đoạn văn)";
                }
                return;
            }

            string gId = (GetSelectedGameId() ?? "").ToLowerInvariant();
            string gameDisplay = (gId == "hsr") ? "Honkai: Star Rail"
                               : (gId == "gi" || gId == "genshin") ? "Genshin Impact"
                               : (gId == "zzz") ? "Zenless Zone Zero"
                               : "wiki game";

            var sbPrompt = new StringBuilder();
            sbPrompt.AppendLine(string.Format("Hãy bật/sử dụng tính năng tìm kiếm (Web Search) để tra cứu thuật ngữ tiếng Việt chính thức trong game {0} trước khi dịch các đoạn wikitext sau:", gameDisplay));
            sbPrompt.AppendLine("- Giữ nguyên cấu trúc đánh số [1], [2]... tương ứng từng mục (mỗi mục [n] giữ trên 1 dòng, không gộp hay thêm lời giải thích ngoài bản dịch).");
            sbPrompt.AppendLine("- Giữ nguyên 100% cú pháp wiki: [[...]], {{...}} (như {{Enemy|...}}, {{Mission|...}}, {{Extra Effect|...|ID}}, {{Color|...}}, {{sic}}), thẻ <ref...>, '''...''', ''...'', ký hiệu đầu dòng (*, **, ;) và toàn bộ số liệu.");
            sbPrompt.AppendLine("- Phần tên riêng/bản mẫu nào đã ở Tiếng Việt sẵn thì giữ nguyên, chỉ dịch phần Tiếng Anh còn lại cho tự nhiên (tự bỏ hậu tố 's/s tiếng Anh dính sau thẻ ]], }}).");

            var sbLines = new StringBuilder();
            for (int i = 0; i < selected.Count; i++)
            {
                var card = selected[i];
                sbLines.AppendLine(string.Format("[{0}] {1}", i + 1, StripSectionTags(card.OriginalText)));
            }
            _proseBatchNumberedLines = sbLines.ToString().TrimEnd();

            if (TxtProseBatchSource != null)
            {
                TxtProseBatchSource.FontFamily = GetSelectedAssistantFontFamily();
                TxtProseBatchSource.FontSize = GetSelectedAssistantFontSize();
                TxtProseBatchSource.Text = !string.IsNullOrWhiteSpace(_customBatchPrompt)
                    ? _customBatchPrompt
                    : sbPrompt.ToString().TrimEnd();
            }
            if (TxtProseBatchResult != null)
            {
                TxtProseBatchResult.FontFamily = GetSelectedAssistantFontFamily();
                TxtProseBatchResult.FontSize = GetSelectedAssistantFontSize();
            }
            if (TxtProseBatchResultPlaceholder != null)
            {
                TxtProseBatchResultPlaceholder.FontFamily = GetSelectedAssistantFontFamily();
                TxtProseBatchResultPlaceholder.FontSize = GetSelectedAssistantFontSize();
            }
            if (TxtProseBatchSourceCount != null)
            {
                TxtProseBatchSourceCount.Text = string.Format("Tổng số: {0} đoạn văn ({1} câu đã chọn)", selected.Count, selected.Count);
            }

            if (TxtProseBatchSourcePlaceholder != null)
            {
                TxtProseBatchSourcePlaceholder.FontFamily = GetSelectedAssistantFontFamily();
                TxtProseBatchSourcePlaceholder.FontSize = GetSelectedAssistantFontSize();
                TxtProseBatchSourcePlaceholder.Visibility = (TxtProseBatchSource != null && !string.IsNullOrWhiteSpace(TxtProseBatchSource.Text))
                    ? Visibility.Collapsed
                    : Visibility.Visible;
            }
            if (TxtProseBatchResult != null && string.IsNullOrWhiteSpace(TxtProseBatchResult.Text))
            {
                if (TxtProseBatchResultPlaceholder != null) TxtProseBatchResultPlaceholder.Visibility = Visibility.Visible;
                if (TxtProseBatchParsedCount != null)
                {
                    TxtProseBatchParsedCount.Text = "Chưa có dữ liệu";
                    TxtProseBatchParsedCount.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#858585"));
                }
            }
        }

        private void BtnProseBatchEditPrompt_Click(object sender, RoutedEventArgs e)
        {
            if (TxtProseBatchSource == null) return;

            if (TxtProseBatchSource.IsReadOnly)
            {
                TxtProseBatchSource.IsReadOnly = false;
                TxtProseBatchSource.ContextMenu = BuildAssistantTextContextMenu(TxtProseBatchSource, false, null, false);
                if (TxtProseBatchEditPromptLabel != null) TxtProseBatchEditPromptLabel.Text = "Lưu";
                if (BtnProseBatchResetPrompt != null) BtnProseBatchResetPrompt.Visibility = Visibility.Visible;
                TxtProseBatchSource.Focus();
                TxtProseBatchSource.CaretIndex = TxtProseBatchSource.Text != null ? TxtProseBatchSource.Text.Length : 0;
            }
            else
            {
                _customBatchPrompt = (TxtProseBatchSource.Text ?? "").TrimEnd();
                SaveSettingsInstantly();
                TxtProseBatchSource.IsReadOnly = true;
                TxtProseBatchSource.ContextMenu = BuildAssistantTextContextMenu(TxtProseBatchSource, true, null, false);
                if (TxtProseBatchEditPromptLabel != null) TxtProseBatchEditPromptLabel.Text = "Sửa";
                if (BtnProseBatchResetPrompt != null) BtnProseBatchResetPrompt.Visibility = Visibility.Collapsed;
            }
        }

        private void BtnProseBatchResetPrompt_Click(object sender, RoutedEventArgs e)
        {
            _customBatchPrompt = null;
            SaveSettingsInstantly();
            if (TxtProseBatchSource != null)
            {
                TxtProseBatchSource.IsReadOnly = true;
                TxtProseBatchSource.ContextMenu = BuildAssistantTextContextMenu(TxtProseBatchSource, true, null, false);
            }
            if (TxtProseBatchEditPromptLabel != null) TxtProseBatchEditPromptLabel.Text = "Sửa";
            if (BtnProseBatchResetPrompt != null) BtnProseBatchResetPrompt.Visibility = Visibility.Collapsed;
            PopulateProseBatchPrompt();
        }

        private void BtnProseBatchCopy_Click(object sender, RoutedEventArgs e)
        {
            if (TxtProseBatchSource == null) return;
            string promptText = (TxtProseBatchSource.Text ?? "").TrimEnd();
            string text = string.IsNullOrEmpty(_proseBatchNumberedLines)
                ? promptText
                : (string.IsNullOrEmpty(promptText) ? _proseBatchNumberedLines : (promptText + Environment.NewLine + Environment.NewLine + _proseBatchNumberedLines));
            if (string.IsNullOrWhiteSpace(text))
            {
                ShowNotification("Không có nội dung văn bản gốc để sao chép!", "Sao Chép Prompt", NotificationType.Warning);
                return;
            }

            try
            {
                Clipboard.SetText(text);
                ShowNotification(string.Format("Đã sao chép prompt ({0} đoạn văn) vào Clipboard!", _currentBatchTargetCards.Count), "Sao Chép Prompt", NotificationType.Success);
            }
            catch (Exception ex)
            {
                ShowNotification("Lỗi khi sao chép vào bộ nhớ tạm: " + ex.Message, "Sao Chép Prompt", NotificationType.Error);
            }
        }

        private void BtnProseBatchPasteClip_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!Clipboard.ContainsText())
                {
                    ShowNotification("Bộ nhớ tạm (Clipboard) không có văn bản!", "Dán Dữ Liệu", NotificationType.Warning);
                    return;
                }

                if (TxtProseBatchResult != null)
                {
                    TxtProseBatchResult.Text = Clipboard.GetText() ?? "";
                }
            }
            catch (Exception ex)
            {
                ShowNotification("Lỗi khi đọc bộ nhớ tạm: " + ex.Message, "Dán Dữ Liệu", NotificationType.Error);
            }
        }

        private void TxtProseBatchSource_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (TxtProseBatchSourcePlaceholder != null && TxtProseBatchSource != null)
            {
                TxtProseBatchSourcePlaceholder.Visibility = !string.IsNullOrWhiteSpace(TxtProseBatchSource.Text)
                    ? Visibility.Collapsed
                    : Visibility.Visible;
            }
        }

        private void TxtProseBatchResult_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (TxtProseBatchResult == null) return;
            string text = TxtProseBatchResult.Text ?? "";
            bool hasText = !string.IsNullOrWhiteSpace(text);

            if (TxtProseBatchResultPlaceholder != null)
            {
                TxtProseBatchResultPlaceholder.Visibility = hasText ? Visibility.Collapsed : Visibility.Visible;
            }

            if (!hasText)
            {
                if (TxtProseBatchParsedCount != null)
                {
                    TxtProseBatchParsedCount.Text = "Chưa có dữ liệu";
                    TxtProseBatchParsedCount.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#858585"));
                }
                return;
            }

            var parsedMap = ParseProseBatchTranslations(text, _currentBatchTargetCards.Count);
            int count = parsedMap.Count;

            if (TxtProseBatchParsedCount != null)
            {
                TxtProseBatchParsedCount.Text = string.Format("✓ Nhận diện được {0}/{1} đoạn văn bản dịch", count, _currentBatchTargetCards.Count);
                TxtProseBatchParsedCount.Foreground = count >= _currentBatchTargetCards.Count 
                    ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4ade80"))
                    : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#fbbf24"));
            }
        }

        private Dictionary<int, string> ParseProseBatchTranslations(string rawText, int targetCount)
        {
            var result = new Dictionary<int, string>();
            if (string.IsNullOrWhiteSpace(rawText)) return result;

            string[] lines = rawText.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);

            // Nghiêm ngặt chỉ đếm & tách các mục có tiền tố [n]
            var numRegex = new Regex(@"^(?:([*#:;]+)\s*)?\[\s*(\d+)\s*\](?:\s*[\.\:\-\–])?\s*(.*)$", RegexOptions.IgnoreCase);

            int currentIdx = -1;
            var currentContent = new StringBuilder();

            foreach (var line in lines)
            {
                string trimmed = line.Trim();
                if (string.IsNullOrEmpty(trimmed))
                {
                    // Giữ ngắt dòng bên trong đoạn văn nhiều dòng
                    if (currentIdx >= 0 && currentContent.Length > 0)
                    {
                        currentContent.AppendLine();
                    }
                    continue;
                }

                var m = numRegex.Match(trimmed);
                if (m.Success)
                {
                    // Lưu đoạn trước đó nếu có
                    if (currentIdx >= 0)
                    {
                        result[currentIdx] = currentContent.ToString().Trim();
                    }

                    string wikiPrefix = m.Groups[1].Value;
                    string numStr = m.Groups[2].Value;

                    int num;
                    if (int.TryParse(numStr, out num) && num >= 1)
                    {
                        currentIdx = num - 1;
                        currentContent.Clear();
                        string body = m.Groups[3].Value.Trim();
                        if (!string.IsNullOrEmpty(wikiPrefix) && !body.StartsWith(wikiPrefix))
                        {
                            body = wikiPrefix + " " + body;
                        }
                        currentContent.Append(body);
                    }
                    else
                    {
                        currentIdx = -1;
                    }
                }
                else if (currentIdx >= 0)
                {
                    // Dòng tiếp nối của đoạn văn đang xử lý
                    if (currentContent.Length > 0)
                    {
                        string currentStr = currentContent.ToString();
                        if (!currentStr.EndsWith("\n") && !currentStr.EndsWith("\r"))
                            currentContent.AppendLine();
                    }
                    currentContent.Append(trimmed);
                }
            }

            // Lưu đoạn cuối cùng
            if (currentIdx >= 0 && currentContent.Length > 0)
            {
                result[currentIdx] = currentContent.ToString().Trim();
            }

            return result;
        }

        private Dictionary<int, string> _prosePrePasteCardsBackup = null;
        private string _textBeforeProseApply = null;
        private bool _proseHasCardBackup = false;
        private bool _proseHasEditorBackup = false;

        private void BtnProseBatchApply_Click(object sender, RoutedEventArgs e)
        {
            if (TxtProseBatchResult == null) return;
            string text = TxtProseBatchResult.Text ?? "";
            if (string.IsNullOrWhiteSpace(text))
            {
                ShowNotification("Vui lòng dán kết quả dịch vào ô bên phải trước khi áp dụng!", "Dịch Gom Cụm", NotificationType.Warning);
                return;
            }

            var parsedMap = ParseProseBatchTranslations(text, _currentBatchTargetCards.Count);
            if (parsedMap.Count == 0)
            {
                ShowNotification("Không nhận diện được dòng dịch nào hợp lệ!", "Dịch Gom Cụm", NotificationType.Warning);
                return;
            }

            // Ghi nhớ bản sao lưu của các thẻ câu trước thời điểm dán
            _prosePrePasteCardsBackup = new Dictionary<int, string>();
            foreach (var c in _activeProseCards)
            {
                if (c.ViBox != null)
                {
                    _prosePrePasteCardsBackup[c.LineNum] = c.ViBox.Text;
                }
            }
            _proseHasCardBackup = true;
            if (BtnProseRevert != null)
            {
                BtnProseRevert.IsEnabled = true;
                BtnProseRevert.Opacity = 1.0;
                BtnProseRevert.ToolTip = "Khôi phục trạng thái các thẻ câu trước lần dán gần nhất";
            }

            int appliedCount = 0;
            for (int i = 0; i < _currentBatchTargetCards.Count; i++)
            {
                if (parsedMap.ContainsKey(i))
                {
                    var card = _currentBatchTargetCards[i];
                    string trans = parsedMap[i];

                    // Tự động giữ nguyên cấp độ bullet (*, **, ***, #, :) nếu bản dịch AI vô tình bị lược bỏ
                    var prefixMatch = Regex.Match(card.OriginalText, @"^([*#:;]+[\s]*)");
                    if (prefixMatch.Success && !Regex.IsMatch(trans.TrimStart(), @"^[*#:;]+"))
                    {
                        trans = prefixMatch.Groups[1].Value + trans.TrimStart();
                    }

                    if (card.ViBox != null)
                    {
                        trans = AutoWrapKnownWikilinksInProse(card.OriginalText, trans);
                        card.ViBox.Text = trans;
                        _assistantProseDrafts[card.LineNum] = trans;
                        appliedCount++;
                    }
                }
            }

            ShowNotification(string.Format("Đã áp dụng thành công {0}/{1} bản dịch sạch vào các thẻ câu!", appliedCount, _currentBatchTargetCards.Count), "Dịch Gom Cụm AI", NotificationType.Success);
            if (TxtProseStatus != null)
            {
                TxtProseStatus.Text = string.Format("Đã cập nhật {0}/{1} bản dịch từ chế độ gom cụm", appliedCount, _currentBatchTargetCards.Count);
            }
        }

        private void BtnProseCopyEn_Click(object sender, RoutedEventArgs e)
        {
            var selected = _activeProseCards.Where(c => c.CheckBox != null && c.CheckBox.IsChecked == true).ToList();

            if (selected.Count == 0)
            {
                ShowNotification("Vui lòng tick chọn ít nhất 1 câu để sao chép!", "Sao Chép Hàng Loạt", NotificationType.Warning);
                return;
            }

            var lines = selected.Select(c => c.OriginalText).ToList();
            string clipboardText = string.Join("\r\n", lines);

            try
            {
                Clipboard.SetText(clipboardText);
                ShowNotification(string.Format("Đã sao chép {0} đoạn văn gốc vào bộ nhớ tạm!", selected.Count), "Sao Chép Hàng Loạt", NotificationType.Success);
                if (TxtProseStatus != null)
                {
                    TxtProseStatus.Text = string.Format("Đã sao chép {0} đoạn văn gốc vào Clipboard", selected.Count);
                }
            }
            catch (Exception ex)
            {
                ShowNotification("Lỗi khi sao chép vào bộ nhớ tạm: " + ex.Message, "Sao Chép Hàng Loạt", NotificationType.Error);
            }
        }

        private void BtnProsePasteVi_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!Clipboard.ContainsText())
                {
                    ShowNotification("Bộ nhớ tạm (Clipboard) không có văn bản!", "Dán Hàng Loạt", NotificationType.Warning);
                    return;
                }

                string clipText = Clipboard.GetText() ?? "";
                if (string.IsNullOrWhiteSpace(clipText))
                {
                    ShowNotification("Nội dung trong bộ nhớ tạm trống!", "Dán Hàng Loạt", NotificationType.Warning);
                    return;
                }

                var selected = _activeProseCards.Where(c => c.CheckBox != null && c.CheckBox.IsChecked == true).ToList();

                if (selected.Count == 0)
                {
                    ShowNotification("Vui lòng tick chọn ít nhất 1 câu để dán bản dịch!", "Dán Hàng Loạt", NotificationType.Warning);
                    return;
                }

                var parsedMap = ParseProseBatchTranslations(clipText, selected.Count);
                if (parsedMap.Count == 0)
                {
                    ShowNotification("Không nhận diện được dòng dịch nào hợp lệ từ Clipboard!", "Dán Hàng Loạt", NotificationType.Warning);
                    return;
                }

                // Ghi nhớ bản sao lưu của các thẻ câu trước thời điểm dán
                _prosePrePasteCardsBackup = new Dictionary<int, string>();
                foreach (var c in _activeProseCards)
                {
                    if (c.ViBox != null)
                    {
                        _prosePrePasteCardsBackup[c.LineNum] = c.ViBox.Text;
                    }
                }
                _proseHasCardBackup = true;
                if (BtnProseRevert != null)
                {
                    BtnProseRevert.IsEnabled = true;
                    BtnProseRevert.Opacity = 1.0;
                    BtnProseRevert.ToolTip = "Khôi phục trạng thái các thẻ câu trước lần dán gần nhất";
                }

                int applied = 0;
                for (int i = 0; i < selected.Count; i++)
                {
                    if (parsedMap.ContainsKey(i))
                    {
                        var card = selected[i];
                        string trans = parsedMap[i];

                        // Tự động giữ nguyên cấp độ bullet (*, **, ***, #, :) nếu bản dịch AI vô tình bị lược bỏ
                        var prefixMatch = Regex.Match(card.OriginalText, @"^([*#:;]+[\s]*)");
                        if (prefixMatch.Success && !Regex.IsMatch(trans.TrimStart(), @"^[*#:;]+"))
                        {
                            trans = prefixMatch.Groups[1].Value + trans.TrimStart();
                        }

                        if (card.ViBox != null)
                        {
                            trans = AutoWrapKnownWikilinksInProse(card.OriginalText, trans);
                            card.ViBox.Text = trans;
                            _assistantProseDrafts[card.LineNum] = trans;
                            applied++;
                        }
                    }
                }

                ShowNotification(string.Format("Đã dán thành công {0}/{1} dòng bản dịch sạch vào các ô!", applied, selected.Count), "Dán Hàng Loạt", NotificationType.Success);
                if (TxtProseStatus != null)
                {
                    TxtProseStatus.Text = string.Format("Đã dán {0}/{1} dòng bản dịch từ Clipboard vào các ô", applied, selected.Count);
                }
            }
            catch (Exception ex)
            {
                ShowNotification("Lỗi khi dán từ bộ nhớ tạm: " + ex.Message, "Dán Hàng Loạt", NotificationType.Error);
            }
        }

        private void BtnApplyAllProse_Click(object sender, RoutedEventArgs e)
        {
            if (TxtEditorContent == null) return;
            string curText = TxtEditorContent.Text ?? "";
            _textBeforeProseApply = curText;
            _proseHasEditorBackup = true;
            if (BtnProseRevert != null)
            {
                BtnProseRevert.IsEnabled = true;
                BtnProseRevert.Opacity = 1.0;
                BtnProseRevert.ToolTip = "Hoàn tác nội dung bài viết về trước lúc áp dụng";
            }

            string[] allLines = curText.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
            int count = 0;

            if (StackProseRows != null)
            {
                foreach (var card in GetAllProseRowCards())
                {
                    FrameworkElement origTb = null;
                    TextBox viBox = null;
                    FindProseCardElements(card, ref origTb, ref viBox);

                    if (viBox == null || string.IsNullOrWhiteSpace(viBox.Text))
                    {
                        // Dòng chưa điền -> Giữ nguyên bình thường, không làm mờ/đen
                        card.Opacity = 1.0;
                        continue;
                    }

                    string repl = viBox.Text.Trim();
                    string origDisplay = "";
                    var otbCheck = origTb as TextBox;
                    var otblCheck = origTb as TextBlock;
                    if (otbCheck != null) origDisplay = (otbCheck.Text ?? "").Trim();
                    else if (otblCheck != null) origDisplay = (otblCheck.Text ?? "").Trim();

                    // Bỏ qua nếu người dùng chưa chỉnh sửa đoạn này so với Tiếng Anh gốc (tránh ghi đè <ref> bên trong)
                    if (!string.IsNullOrEmpty(origDisplay) && repl == origDisplay)
                    {
                        continue;
                    }
                    repl = AutoWrapKnownWikilinksInProse(origDisplay, repl);
                    if (viBox.Text != repl)
                    {
                        viBox.Text = repl;
                    }

                    int lineNum = card.Tag is int ? (int)card.Tag : -1;
                    int lineIdx = lineNum - 1;

                    if (lineIdx >= 0 && lineIdx < allLines.Length)
                    {
                        repl = PreserveProseLinePrefixes(allLines[lineIdx], repl);
                        if (allLines[lineIdx] != repl)
                        {
                            allLines[lineIdx] = repl;
                            count++;
                        }
                        _assistantAppliedProseLines.Add(lineNum);
                        _assistantProseDrafts[lineNum] = repl;

                        // Chỉ làm mờ/đen dòng đã điền hoặc điền một phần
                        card.Opacity = 0.45;
                    }
                    else if (origTb != null)
                    {
                        string orig = origDisplay;
                        if (!string.IsNullOrEmpty(orig) && curText.Contains(orig))
                        {
                            curText = curText.Replace(orig, repl);
                            count++;
                            card.Opacity = 0.45;
                        }
                    }
                }
                count += ApplyLeftoverToLines(allLines);
                if (count > 0 && allLines.Length > 0)
                {
                    TxtEditorContent.Text = string.Join("\n", allLines);
                }
            }

            // Áp dụng các thẻ <ref> sau khi cập nhật văn bản thường để bảo toàn bản dịch của cả <ref> lẫn văn xuôi
            BtnApplyAllRefs_Click(sender, e);

            if (TxtStatus != null) TxtStatus.Text = string.Format("Đã áp dụng {0} dòng văn bản thường vào bài viết!", count);
            ShowNotification(string.Format("Đã áp dụng thành công {0} dòng văn bản thường vào bài viết!", count), "Áp Dụng Văn Bản", NotificationType.Success);
            UpdateProseRevertState();
            ApplyProseAppliedFilter();
        }

        internal void SyncProseAndRefDraftsAfterAutoApply()
        {
            if (_assistantProseDrafts != null && _assistantProseDrafts.Count > 0)
            {
                var keys = _assistantProseDrafts.Keys.ToList();
                foreach (int ln in keys)
                {
                    string curDraft = _assistantProseDrafts[ln];
                    string synced = ApplyTranslatedWikilinksToString(curDraft);
                    if (!string.IsNullOrEmpty(synced) && synced != curDraft)
                    {
                        _assistantProseDrafts[ln] = synced;
                    }
                }
            }

            if (_assistantRefDrafts != null && _assistantRefDrafts.Count > 0)
            {
                var keys = _assistantRefDrafts.Keys.ToList();
                foreach (string k in keys)
                {
                    string curDraft = _assistantRefDrafts[k];
                    string synced = ApplyTranslatedWikilinksToString(curDraft);
                    if (!string.IsNullOrEmpty(synced) && synced != curDraft)
                    {
                        _assistantRefDrafts[k] = synced;
                    }
                }
            }

            _assistantTabLoadedText.Remove("prose");
            _assistantTabLoadedText.Remove("ref");
        }

        private void UpdateProseRevertState()
        {
            if (BtnProseRevert == null) return;
            bool canRevert = _proseHasEditorBackup 
                          || _proseHasCardBackup 
                          || (_assistantAppliedProseLines != null && _assistantAppliedProseLines.Count > 0);

            if (!canRevert && _activeProseCards != null)
            {
                foreach (var card in _activeProseCards)
                {
                    if (card.ViBox != null && !string.IsNullOrEmpty(card.OriginalText))
                    {
                        string cur = card.ViBox.Text;
                        if (!string.IsNullOrEmpty(cur) && cur != card.OriginalText)
                        {
                            canRevert = true;
                            break;
                        }
                    }
                }
            }

            BtnProseRevert.IsEnabled = canRevert;
            BtnProseRevert.Opacity = canRevert ? 1.0 : 0.4;
            if (BtnApplyAllProse != null)
            {
                BtnApplyAllProse.IsEnabled = true;
                BtnApplyAllProse.Opacity = 1.0;
            }
        }

        private void BtnProseRevert_Click(object sender, RoutedEventArgs e)
        {
            var checkedCards = _activeProseCards.Where(c => c.CheckBox != null && c.CheckBox.IsChecked == true).ToList();
            bool isAll = (checkedCards.Count == 0 || checkedCards.Count == _activeProseCards.Count);
            var targetCards = isAll ? _activeProseCards : checkedCards;

            // 1. Hoàn tác nội dung bài viết nếu vừa áp dụng
            if (_proseHasEditorBackup && !string.IsNullOrEmpty(_textBeforeProseApply) && TxtEditorContent != null)
            {
                if (isAll)
                {
                    TxtEditorContent.Text = _textBeforeProseApply;
                    _textBeforeProseApply = null;
                    _proseHasEditorBackup = false;
                    _assistantAppliedProseLines.Clear();

                    if (StackProseRows != null)
                    {
                        foreach (var card in GetAllProseRowCards())
                        {
                            card.Opacity = 1.0;
                        }
                    }

                    if (_proseHasCardBackup)
                    {
                        if (BtnProseRevert != null)
                        {
                            BtnProseRevert.ToolTip = "Khôi phục trạng thái các thẻ câu trước lần dán gần nhất";
                        }
                        ShowNotification("Đã hoàn tác toàn bộ bài viết! Bấm Khôi phục lần nữa để hoàn tác các thẻ câu về trước khi dán.", "Khôi Phục Bài Viết", NotificationType.Success);
                    }
                    else
                    {
                        ShowNotification("Đã hoàn tác toàn bộ bài viết về trước lúc áp dụng!", "Khôi Phục Bài Viết", NotificationType.Success);
                    }
                    UpdateProseRevertState();
                    return;
                }
                else
                {
                    // Chỉ hoàn tác các dòng bài viết được tick chọn
                    string curText = TxtEditorContent.Text ?? "";
                    string[] curLines = curText.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
                    string[] oldLines = _textBeforeProseApply.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
                    int revertedLinesCount = 0;

                    foreach (var card in targetCards)
                    {
                        int lineIdx = card.LineNum - 1;
                        if (lineIdx >= 0 && lineIdx < curLines.Length && lineIdx < oldLines.Length)
                        {
                            curLines[lineIdx] = oldLines[lineIdx];
                            _assistantAppliedProseLines.Remove(card.LineNum);
                            revertedLinesCount++;
                        }
                    }

                    TxtEditorContent.Text = string.Join("\n", curLines);

                    // Khôi phục opacity cho các card được chọn
                    if (StackProseRows != null)
                    {
                        var targetSet = new HashSet<int>(targetCards.Select(c => c.LineNum));
                        foreach (var b in GetAllProseRowCards())
                        {
                            if (b.Tag is int && targetSet.Contains((int)b.Tag))
                            {
                                b.Opacity = 1.0;
                            }
                        }
                    }

                    ShowNotification(string.Format("Đã hoàn tác {0} dòng bài viết được tick chọn!", revertedLinesCount), "Khôi Phục Bài Viết", NotificationType.Success);
                    UpdateProseRevertState();
                    return;
                }
            }

            // 2. Khôi phục các thẻ câu về trước lần dán gần nhất (hoặc câu gốc)
            if (_proseHasCardBackup && _prosePrePasteCardsBackup != null)
            {
                int restoredCount = 0;
                foreach (var card in targetCards)
                {
                    if (_prosePrePasteCardsBackup.ContainsKey(card.LineNum) && card.ViBox != null)
                    {
                        string oldVal = _prosePrePasteCardsBackup[card.LineNum];
                        card.ViBox.Text = oldVal;
                        _assistantProseDrafts[card.LineNum] = oldVal;
                        restoredCount++;
                    }
                }

                if (isAll)
                {
                    _proseHasCardBackup = false;
                    if (BtnProseRevert != null) BtnProseRevert.Visibility = Visibility.Visible;
                    ShowNotification(string.Format("Đã khôi phục tất cả {0} thẻ câu về trước lần dán gần nhất!", restoredCount), "Khôi Phục Thẻ Câu", NotificationType.Success);
                    if (TxtProseStatus != null)
                    {
                        TxtProseStatus.Text = string.Format("Đã khôi phục {0} thẻ câu về trước lần dán gần nhất", restoredCount);
                    }
                }
                else
                {
                    ShowNotification(string.Format("Đã khôi phục {0}/{1} thẻ câu được tick chọn về trước lần dán!", restoredCount, targetCards.Count), "Khôi Phục Thẻ Câu", NotificationType.Success);
                    if (TxtProseStatus != null)
                    {
                        TxtProseStatus.Text = string.Format("Đã khôi phục {0} thẻ câu được tick chọn", restoredCount);
                    }
                }
                UpdateProseRevertState();
                return;
            }

            // 3. Dự phòng: Nếu không có bản chụp paste, khôi phục các thẻ câu được tick về câu gốc ban đầu (OriginalText)
            {
                int resetCount = 0;
                foreach (var card in targetCards)
                {
                    if (card.ViBox != null && !string.IsNullOrEmpty(card.OriginalText))
                    {
                        card.ViBox.Text = card.OriginalText;
                        _assistantProseDrafts[card.LineNum] = card.OriginalText;
                        resetCount++;
                    }
                }
                if (isAll)
                {
                    ShowNotification(string.Format("Đã đặt lại tất cả {0} câu về nguyên bản tiếng Anh ban đầu!", resetCount), "Khôi Phục Nguyên Bản", NotificationType.Success);
                }
                else
                {
                    ShowNotification(string.Format("Đã đặt lại {0} câu được tick chọn về nguyên bản tiếng Anh ban đầu!", resetCount), "Khôi Phục Nguyên Bản", NotificationType.Success);
                }
            }

            UpdateProseRevertState();
        }

        private void FindProseCardElements(DependencyObject parent, ref FrameworkElement origTb, ref TextBox viBox)
        {
            if (parent == null) return;
            int childCount = VisualTreeHelper.GetChildrenCount(parent);
            if (childCount == 0)
            {
                var panel = parent as Panel;
                if (panel != null)
                {
                    foreach (UIElement c in panel.Children)
                    {
                        CheckProseTag(c, ref origTb, ref viBox);
                        FindProseCardElements(c, ref origTb, ref viBox);
                    }
                }
                var b = parent as Border;
                if (b != null && b.Child != null)
                {
                    CheckProseTag(b.Child, ref origTb, ref viBox);
                    FindProseCardElements(b.Child, ref origTb, ref viBox);
                }
                return;
            }

            for (int i = 0; i < childCount; i++)
            {
                var c = VisualTreeHelper.GetChild(parent, i);
                CheckProseTag(c, ref origTb, ref viBox);
                FindProseCardElements(c, ref origTb, ref viBox);
            }
        }

        private void CheckProseTag(DependencyObject elem, ref FrameworkElement origTb, ref TextBox viBox)
        {
            var fe = elem as FrameworkElement;
            if (fe != null && fe.Tag != null && fe.Tag.ToString() == "OrigText")
            {
                origTb = fe;
            }
            var txt = elem as TextBox;
            if (txt != null && txt.Tag != null && txt.Tag.ToString() == "ViText")
            {
                viBox = txt;
            }
        }

        private Border CreateAssistantProseRow(
            int lineNum, 
            string originalText, 
            Action<string> onApply, 
            out CheckBox outCheckBox,
            out TextBox outViBox,
            out List<Tuple<string, string, string>> outWikilinks,
            out Border outTrayBorder)
        {
            outTrayBorder = null;
            bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;

            var cardBorder = new Border
            {
                Tag = lineNum,
                Background = isLight ? Brushes.White : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#181920")),
                BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#e2e8f0")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2b2d35")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(8, 4, 8, 4)
            };

            var mainStack = new StackPanel { Orientation = Orientation.Vertical };

            // ========== TẦNG 1: HEADER (CHECKBOX VÀ BADGE DÒNG BÊN TRÁI, NÚT ÁP DỤNG BÊN PHẢI) ==========
            var headerGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var leftHeader = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            
            // CheckBox Chọn câu gom cụm
            var chkCard = new CheckBox
            {
                IsChecked = true,
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                Style = TryFindResource("ModernCardCheckBox") as Style,
                ToolTip = "Chọn câu này để sao chép / áp dụng hàng loạt"
            };
            chkCard.Click += (s, ev) =>
            {
                UpdateProseBatchBarState();
            };
            leftHeader.Children.Add(chkCard);

            // Badge Dòng #... (click để nhảy đến đúng dòng trong bài viết)
            var badgeBorder = new Border
            {
                Background = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#eff6ff")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1e293b")),
                BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#bfdbfe")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(6, 2, 6, 2),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                ToolTip = "Nhấn để cuộn đến dòng này trong bài viết",
                Child = new TextBlock
                {
                    Text = string.Format("#{0}", lineNum),
                    Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0284c7")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#60a5fa")),
                    FontSize = 11,
                    FontWeight = FontWeights.Bold
                }
            };
            badgeBorder.MouseLeftButtonDown += (s, ev) =>
            {
                ev.Handled = true;
                ScrollToLineInEditor(lineNum, originalText);
            };
            leftHeader.Children.Add(badgeBorder);
            Grid.SetColumn(leftHeader, 0);
            headerGrid.Children.Add(leftHeader);

            if (_assistantAppliedProseLines.Contains(lineNum))
            {
                cardBorder.BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#86efac")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#15803d"));
                cardBorder.Opacity = 0.45;
            }
            if (ChkHideAppliedProse != null && ChkHideAppliedProse.IsChecked == true && _assistantAppliedProseLines.Contains(lineNum))
            {
                cardBorder.Visibility = Visibility.Collapsed;
            }

            // Khung chứa văn bản EN
            var enContainer = new Border
            {
                Background = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#f8fafc")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#13141a")),
                BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#e2e8f0")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#262936")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                MinHeight = 32,
                Padding = new Thickness(10, 8, 10, 8)
            };

            string displayOrigText = StripSectionTags(originalText);
            var tbOrig = new TextBox
            {
                Text = displayOrigText,
                Tag = "OrigText",
                Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0f172a")) : Brushes.White,
                FontSize = GetSelectedAssistantFontSize(),
                FontFamily = GetSelectedAssistantFontFamily(),
                FontWeight = FontWeights.Medium,
                TextWrapping = TextWrapping.Wrap,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                IsReadOnly = true,
                IsReadOnlyCaretVisible = true,
                Cursor = Cursors.IBeam,
                IsInactiveSelectionHighlightEnabled = false,
                SelectionBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#bfdbfe")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#264f78")),
                VerticalAlignment = VerticalAlignment.Center
            };
            Typography.SetStandardLigatures(tbOrig, false);
            Typography.SetContextualAlternates(tbOrig, false);
            enContainer.Child = tbOrig;
            enContainer.MouseLeftButtonDown += (s, ev) =>
            {
                if (!tbOrig.IsKeyboardFocused) tbOrig.Focus();
            };
            AttachEnglishAreaContextMenu(tbOrig, () => originalText);
            enContainer.ContextMenu = tbOrig.ContextMenu;

            // ========== QUÉT WIKILINK CỦA DÒNG NÀY (ĐÃ ĐIỀN VI BÊN TAB WIKILINK) ==========
            var lineWikilinks = new List<Tuple<string, string, string>>(); // rawLink, target, linkedFormattedWikilink
            var linkMatches = Regex.Matches(originalText, @"\[\[([\s\S]*?)\]\]");
            foreach (Match m in linkMatches)
            {
                string raw = m.Value;
                string inner = raw.Length >= 4 ? raw.Substring(2, raw.Length - 4).Trim() : raw;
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
                if (inner.Contains("|"))
                {
                    var parts = inner.Split(new[] { '|' }, 2);
                    target = parts[0].Trim();
                }
                if (string.IsNullOrEmpty(target)) continue;

                // Điều kiện xuất hiện chip: lấy từ tab Wikilink hoặc tra cứu trực tiếp CSDL / từ điển ưu tiên
                string viFromTab = "";
                if (_assistantWikilinkMap != null && _assistantWikilinkMap.ContainsKey(target) && !string.IsNullOrWhiteSpace(_assistantWikilinkMap[target]))
                {
                    viFromTab = _assistantWikilinkMap[target].Trim();
                }
                if (string.IsNullOrEmpty(viFromTab))
                {
                    string lookedUp = LookupTermWithPriority(target);
                    if (!string.IsNullOrWhiteSpace(lookedUp))
                    {
                        viFromTab = lookedUp.Trim();
                    }
                }
                if (string.IsNullOrEmpty(viFromTab)) continue;

                string linkedFormatted = string.Format("[[{0}]]", viFromTab);

                bool exists = false;
                foreach (var ex in lineWikilinks)
                {
                    if (ex.Item2 == target) { exists = true; break; }
                }
                if (!exists)
                {
                    lineWikilinks.Add(Tuple.Create(raw, target, linkedFormatted));
                }
            }

            // ========== NHÃN TIẾNG ANH VÀ KHUNG CHỨA (Ở TRÊN) ==========
            var lblSource = new TextBlock
            {
                Text = "Tiếng Anh",
                Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#475569")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#94a3b8")),
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 4)
            };

            // ========== NHÃN TIẾNG VIỆT (Ở DƯỚI) ==========
            var lblTarget = new TextBlock
            {
                Text = "Tiếng Việt",
                Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#475569")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#94a3b8")),
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 8, 0, 4)
            };

            var viBoxBorder = new Border
            {
                Background = isLight ? Brushes.White : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#121318")),
                BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#cbd5e1")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2d3142")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 0)
            };

            string initialVal = "";
            if (_assistantProseDrafts.ContainsKey(lineNum))
            {
                initialVal = StripSectionTags(_assistantProseDrafts[lineNum]);
            }

            var txtVi = new TextBox
            {
                Text = initialVal,
                Tag = "ViText",
                Background = Brushes.Transparent,
                Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0f172a")) : Brushes.White,
                CaretBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0284c7")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#007acc")),
                BorderThickness = new Thickness(0),
                FontSize = GetSelectedAssistantFontSize(),
                FontFamily = GetSelectedAssistantFontFamily(),
                FontWeight = FontWeights.Medium,
                TextWrapping = TextWrapping.Wrap,
                AcceptsReturn = false,
                VerticalAlignment = VerticalAlignment.Center,
                IsInactiveSelectionHighlightEnabled = false,
                SelectionBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#bae6fd")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0284c7")),
                SelectionOpacity = 0.65
            };
            Typography.SetStandardLigatures(txtVi, false);
            Typography.SetContextualAlternates(txtVi, false);

            AttachSmartDropTarget(txtVi);

            // Menu ngữ cảnh chuột phải trên ô soạn thảo (dùng chung chuẩn trợ lý + truyền lineNum thật & onApplySingle)
            Action applySingleAction = null;
            if (onApply != null)
            {
                applySingleAction = () =>
                {
                    string val = AutoWrapKnownWikilinksInProse(originalText, (txtVi.Text ?? "").Trim());
                    if (txtVi.Text != val) txtVi.Text = val;
                    if (string.IsNullOrEmpty(val))
                    {
                        ShowNotification("Ô tiếng Việt đang trống.", "Áp Dụng Văn Bản", NotificationType.Info);
                        return;
                    }
                    if (!_proseHasEditorBackup && TxtEditorContent != null)
                    {
                        _textBeforeProseApply = TxtEditorContent.Text ?? "";
                        _proseHasEditorBackup = true;
                    }
                    onApply(val);
                    cardBorder.BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#86efac")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#15803d"));
                    cardBorder.Opacity = 0.45;
                    if (ChkHideAppliedProse != null && ChkHideAppliedProse.IsChecked == true)
                    {
                        cardBorder.Visibility = Visibility.Collapsed;
                    }
                    UpdateProseRevertState();
                };
            }

            AttachAssistantViContextMenu(txtVi, () => originalText, lineNum, applySingleAction, null, cardBorder);
            var ctxMenu = txtVi.ContextMenu;

            if (lineWikilinks.Count > 0 && ctxMenu != null)
            {
                ctxMenu.Items.Add(new Separator());
                foreach (var wl in lineWikilinks)
                {
                    string insertLink = wl.Item3;
                    var mi = new MenuItem
                    {
                        Header = string.Format("🔗 Chèn {0}", insertLink),
                        FontSize = 12
                    };
                    mi.Click += (s, ev) =>
                    {
                        txtVi.Focus();
                        int selStart = txtVi.SelectionStart;
                        int selLen = txtVi.SelectionLength;
                        if (selLen > 0)
                        {
                            string cur = txtVi.Text ?? "";
                            int sStart = selStart;
                            int sEnd = selStart + selLen;
                            var matches = Regex.Matches(cur, @"\[\[[\s\S]*?\]\]");
                            foreach (Match m in matches)
                            {
                                int mStart = m.Index;
                                int mEnd = m.Index + m.Length;
                                if (sStart < mEnd && sEnd > mStart)
                                {
                                    sStart = Math.Min(sStart, mStart);
                                    sEnd = Math.Max(sEnd, mEnd);
                                }
                            }
                            string updated = cur.Remove(sStart, sEnd - sStart).Insert(sStart, insertLink);
                            txtVi.Text = CleanDuplicateWikilinkBrackets(updated);
                            txtVi.SelectionLength = 0;
                            txtVi.SelectionStart = Math.Min(sStart + insertLink.Length, txtVi.Text.Length);
                        }
                        else
                        {
                            int insertPos = (selStart >= 0 && selStart <= txtVi.Text.Length) ? selStart : txtVi.Text.Length;
                            string cur = txtVi.Text ?? "";
                            int wlStart, wlLen;
                            if (GetWikilinkRangeAtCharIndex(cur, insertPos, out wlStart, out wlLen))
                            {
                                string updated = cur.Remove(wlStart, wlLen).Insert(wlStart, insertLink);
                                txtVi.Text = CleanDuplicateWikilinkBrackets(updated);
                                txtVi.SelectionStart = Math.Min(wlStart + insertLink.Length, txtVi.Text.Length);
                            }
                            else
                            {
                                string updated = cur.Insert(insertPos, insertLink);
                                txtVi.Text = CleanDuplicateWikilinkBrackets(updated);
                                txtVi.SelectionStart = Math.Min(insertPos + insertLink.Length, txtVi.Text.Length);
                            }
                        }
                    };
                    ctxMenu.Items.Add(mi);
                }
                ctxMenu.Items.Add(new Separator());
                var miAuto = new MenuItem
                {
                    Header = "⚡ Tự động thay thế tất cả Wikilink vào câu",
                    FontSize = 12
                };
                miAuto.Click += (s, ev) =>
                {
                    txtVi.Text = AutoWrapKnownWikilinksInProse(originalText, ApplyTranslatedWikilinksToString(txtVi.Text ?? ""));
                };
                ctxMenu.Items.Add(miAuto);
            }
            txtVi.ContextMenu = ctxMenu;

            if (_lastFocusedProseTextBox == null)
            {
                _lastFocusedProseTextBox = txtVi;
            }

            AttachAssistantInputFocusAnimation(
                txtVi,
                viBoxBorder,
                cardBorder,
                isLight,
                normalBorderThickness: new Thickness(1),
                focusBorderThickness: new Thickness(1),
                normalBorderColor: (Color)ColorConverter.ConvertFromString(isLight ? "#cbd5e1" : "#2d3142"),
                normalBgColor: isLight ? Colors.White : (Color)ColorConverter.ConvertFromString("#121318"),
                normalRowBgColor: isLight ? Colors.White : (Color)ColorConverter.ConvertFromString("#181920"),
                focusRowBgColor: (Color)ColorConverter.ConvertFromString(isLight ? "#f8fafc" : "#1e222d"));

            txtVi.GotFocus += (s, ev) =>
            {
                _lastFocusedProseTextBox = txtVi;
            };

            viBoxBorder.Child = CreatePlaceholderTextBoxHost(txtVi, "Nhập văn bản tiếng Việt...");
            viBoxBorder.MouseLeftButtonDown += (s, ev) =>
            {
                if (!txtVi.IsKeyboardFocused) txtVi.Focus();
            };

            // ========== TẠO HỘP KHAY WIKILINK ĐỘC LẬP (NẰM DƯỚI THẺ # NÀY VÀ TRÊN THẺ KẾ TIẾP) ==========
            if (lineWikilinks.Count > 0)
            {
                var trayBorder = new Border
                {
                    Tag = lineNum,
                    Background = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#f8fafc")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#10131e")),
                    BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#e2e8f0")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#232943")),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(12, 8, 12, 8),
                    Margin = new Thickness(8, 0, 8, 4)
                };

                var trayStack = new StackPanel { Orientation = Orientation.Vertical };
                
                // Header của Khay: [#LineNum] WIKILINK:
                var trayHeaderLeft = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 0, 4)
                };

                // Badge [#lineNum] đồng bộ với hộp trên
                var trayBadgeBorder = new Border
                {
                    Background = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#eff6ff")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1e293b")),
                    BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#bfdbfe")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155")),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(3),
                    Padding = new Thickness(6, 2, 6, 2),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = string.Format("#{0}", lineNum),
                        Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0284c7")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#60a5fa")),
                        FontSize = 11,
                        FontWeight = FontWeights.Bold
                    }
                };

                var trayTitle = new TextBlock
                {
                    Text = "WIKILINK:",
                    Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#475569")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#94a3b8")),
                    FontSize = 11,
                    FontWeight = FontWeights.Bold,
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };

                trayHeaderLeft.Children.Add(trayBadgeBorder);
                trayHeaderLeft.Children.Add(trayTitle);
                trayStack.Children.Add(trayHeaderLeft);

                // Các tầng Wikilink: Tự động (kèm nút Tự động điền ở góc phải), Kéo thả (Phân cách bằng đường gạch nối liền)
                var gridMatchedHeader = new Grid
                {
                    Margin = new Thickness(0, 4, 0, 2)
                };
                gridMatchedHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                gridMatchedHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var lblMatched = new TextBlock
                {
                    Text = "Tự động:",
                    Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0284c7")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#38bdf8")),
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(lblMatched, 0);
                gridMatchedHeader.Children.Add(lblMatched);

                var btnAutoFillMatched = new Button
                {
                    Content = "⚡ Tự động điền",
                    Height = 20,
                    Padding = new Thickness(8, 0, 8, 0),
                    Background = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#eff6ff")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1e1b4b")),
                    BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#bfdbfe")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#6366f1")),
                    BorderThickness = new Thickness(1),
                    Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0284c7")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#a5b4fc")),
                    FontSize = 10,
                    FontWeight = FontWeights.SemiBold,
                    Cursor = Cursors.Hand,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    ToolTip = "Tự động quét và thay thế tất cả các Wikilink khớp trong mục Tự động vào câu"
                };
                ApplyModernButtonCorner(btnAutoFillMatched, 4);
                Grid.SetColumn(btnAutoFillMatched, 1);
                gridMatchedHeader.Children.Add(btnAutoFillMatched);

                var wrapMatched = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 4) };
                var divider1 = new Border { Height = 1, Background = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#e2e8f0")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#232943")), Margin = new Thickness(0, 4, 0, 4) };

                var lblUnmatched = new TextBlock
                {
                    Text = "Kéo thả:",
                    Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#b45309")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#fbbf24")),
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(0, 4, 0, 2)
                };
                var wrapUnmatched = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 4) };

                var chipControls = new List<Tuple<Button, string, string, string>>();

                foreach (var wlink in lineWikilinks)
                {
                    string currentRaw = wlink.Item1;
                    string currentTarget = wlink.Item2;
                    string currentLinked = wlink.Item3;

                    var chipBtn = new Button
                    {
                        Content = currentLinked,
                        Height = 25,
                        Padding = new Thickness(10, 0, 10, 0),
                        Margin = new Thickness(0, 0, 6, 4),
                        Background = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#e0f2fe")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#172554")),
                        BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#7dd3fc")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#38bdf8")),
                        BorderThickness = new Thickness(1.5),
                        Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0369a1")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#7dd3fc")),
                        FontSize = 11,
                        FontWeight = FontWeights.Bold,
                        Cursor = Cursors.Hand,
                        ToolTip = string.Format("Kéo-thả trực tiếp vào vị trí bất kỳ trong câu hoặc Bấm để chèn '{0}'", currentLinked)
                    };
                    ApplyModernButtonCorner(chipBtn, 5);

                    // Kéo & Thả (Drag & Drop) từ Chip vào Ô nhập liệu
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
                                try
                                {
                                    _isDraggingWikilink = true;
                                    _isDraggingPipedWikilink = !string.IsNullOrEmpty(currentRaw) && currentRaw.Contains("|");
                                    _draggedWikilinkText = currentLinked;
                                    _activeDragTargetTextBox = txtVi;
                                    _dragSourceTargetTextBox = txtVi;
                                    _dragReplaceWordCount = 1; // Mặc định tự động chọn 1 từ chính xác dưới con trỏ
                                    StartDragMouseHook();
                                    DragDrop.DoDragDrop(chipBtn, currentLinked, DragDropEffects.Copy);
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
                    chipBtn.PreviewMouseLeftButtonUp += (s, ev) =>
                    {
                        isMouseDown = false;
                    };

                    chipBtn.Click += (s, ev) =>
                    {
                        int selStart = txtVi.SelectionStart;
                        int selLen = txtVi.SelectionLength;
                        string insertVal = currentLinked;
                        if (selLen == 0)
                        {
                            int landStart, landLen;
                            if (TryFindUnwrappedWikilinkLandingSpot(txtVi.Text, insertVal, out landStart, out landLen))
                            {
                                string cur = txtVi.Text ?? "";
                                txtVi.Text = CleanDuplicateWikilinkBrackets(cur.Remove(landStart, landLen).Insert(landStart, insertVal));
                                txtVi.Focus();
                                txtVi.SelectionStart = Math.Min(landStart + insertVal.Length, txtVi.Text.Length);
                                txtVi.SelectionLength = 0;
                                return;
                            }
                        }
                        if (selLen > 0)
                        {
                            string cur = txtVi.Text ?? "";
                            int sStart = selStart;
                            int sEnd = selStart + selLen;
                            var matches = Regex.Matches(cur, @"\[\[[\s\S]*?\]\]");
                            foreach (Match m in matches)
                            {
                                int mStart = m.Index;
                                int mEnd = m.Index + m.Length;
                                if (sStart < mEnd && sEnd > mStart)
                                {
                                    sStart = Math.Min(sStart, mStart);
                                    sEnd = Math.Max(sEnd, mEnd);
                                }
                            }
                            string selectedRaw = cur.Substring(sStart, sEnd - sStart);
                            string finalInsert = BuildPipedWikilinkFromText(insertVal, selectedRaw, preserveOuterWhitespace: true);
                            string updated = cur.Remove(sStart, sEnd - sStart).Insert(sStart, finalInsert);
                            txtVi.Text = CleanDuplicateWikilinkBrackets(updated);
                            txtVi.SelectionLength = 0;
                            txtVi.SelectionStart = Math.Min(sStart + finalInsert.Length, txtVi.Text.Length);
                        }
                        else
                        {
                            // TỰ ĐỘNG THAY THẾ KHI CÂU CÓ TỪ KHỚP (EN hoặc VI)
                            string cur = txtVi.Text ?? "";
                            if (!string.IsNullOrEmpty(currentRaw) && cur.Contains(currentRaw))
                            {
                                txtVi.Text = CleanDuplicateWikilinkBrackets(cur.Replace(currentRaw, insertVal));
                            }
                            else if (!string.IsNullOrEmpty(currentTarget) && cur.Contains("[[" + currentTarget + "]]"))
                            {
                                txtVi.Text = CleanDuplicateWikilinkBrackets(cur.Replace("[[" + currentTarget + "]]", insertVal));
                            }
                            else if (!string.IsNullOrEmpty(currentTarget) && cur.Contains(currentTarget))
                            {
                                txtVi.Text = CleanDuplicateWikilinkBrackets(cur.Replace(currentTarget, insertVal));
                            }
                            else
                            {
                                string pureVi = insertVal.Replace("[[", "").Replace("]]", "").Trim();
                                if (!string.IsNullOrEmpty(pureVi) && !pureVi.Equals(currentTarget, StringComparison.OrdinalIgnoreCase) && cur.Contains(pureVi))
                                {
                                    try
                                    {
                                        string pattern = @"(?<!\[\[)\b" + Regex.Escape(pureVi) + @"\b(?!\]\])";
                                        txtVi.Text = CleanDuplicateWikilinkBrackets(Regex.Replace(cur, pattern, insertVal));
                                    }
                                    catch
                                    {
                                        txtVi.Text = CleanDuplicateWikilinkBrackets(cur.Replace(pureVi, insertVal));
                                    }
                                }
                                else
                                {
                                    // Không có từ ngữ khớp trong câu -> chèn vào vị trí con trỏ
                                    int insertPos = (selStart >= 0 && selStart <= txtVi.Text.Length) ? selStart : txtVi.Text.Length;
                                    int wlStart, wlLen;
                                    if (GetWikilinkRangeAtCharIndex(txtVi.Text, insertPos, out wlStart, out wlLen))
                                    {
                                        string updated = cur.Remove(wlStart, wlLen).Insert(wlStart, insertVal);
                                        txtVi.Text = CleanDuplicateWikilinkBrackets(updated);
                                        txtVi.SelectionStart = Math.Min(wlStart + insertVal.Length, txtVi.Text.Length);
                                    }
                                    else
                                    {
                                        string updated = cur.Insert(insertPos, insertVal);
                                        txtVi.Text = CleanDuplicateWikilinkBrackets(updated);
                                        txtVi.SelectionStart = Math.Min(insertPos + insertVal.Length, txtVi.Text.Length);
                                    }
                                }
                            }
                        }
                        txtVi.Focus();
                    };

                    chipControls.Add(Tuple.Create(chipBtn, currentRaw, currentTarget, currentLinked));
                }

                btnAutoFillMatched.Click += (s, ev) =>
                {
                    string cur = txtVi.Text ?? "";
                    foreach (var chipInfo in chipControls)
                    {
                        string raw = chipInfo.Item2;
                        string target = chipInfo.Item3;
                        string linked = chipInfo.Item4;
                        string pureVi = linked.Replace("[[", "").Replace("]]", "").Trim();

                        bool hasFormattedWikilink = cur.Contains(linked);
                        if (hasFormattedWikilink) continue;

                        bool hasEnTarget = !string.IsNullOrEmpty(target) && cur.Contains(target);
                        bool hasPureVi = !string.IsNullOrEmpty(pureVi) && !pureVi.Equals(target, StringComparison.OrdinalIgnoreCase) && cur.Contains(pureVi);

                        if (hasEnTarget)
                        {
                            cur = cur.Replace(target, linked);
                        }
                        else if (hasPureVi)
                        {
                            try
                            {
                                string pattern = @"(?<!\[\[)\b" + Regex.Escape(pureVi) + @"\b(?!\]\])";
                                cur = Regex.Replace(cur, pattern, linked);
                            }
                            catch
                            {
                                cur = cur.Replace(pureVi, linked);
                            }
                        }
                        else if (!string.IsNullOrEmpty(raw) && cur.Contains(raw))
                        {
                            cur = cur.Replace(raw, linked);
                        }
                    }
                    txtVi.Text = CleanDuplicateWikilinkBrackets(cur);
                    txtVi.Focus();
                };

                // XỬ LÝ PHÂN TẦNG: TỰ ĐỘNG, KÉO THẢ (KHI HOÀN THÀNH CHỈ CẦN LÀM MỜ TẠI CHỖ)
                Action updateChipStates = () =>
                {
                    string cur = txtVi.Text ?? "";
                    int pendingMatchedCount = 0;

                    wrapMatched.Children.Clear();
                    wrapUnmatched.Children.Clear();

                    foreach (var chipInfo in chipControls)
                    {
                        var btn = chipInfo.Item1;
                        var p = btn.Parent as Panel;
                        if (p != null) p.Children.Remove(btn);

                        string raw = chipInfo.Item2;
                        string target = chipInfo.Item3;
                        string linked = chipInfo.Item4;
                        string pureVi = linked.Replace("[[", "").Replace("]]", "").Trim();

                        bool isPipedSource = !string.IsNullOrEmpty(raw) && raw.Contains("|");
                        string pureViBase = (!string.IsNullOrEmpty(pureVi) && pureVi.Contains("#"))
                            ? pureVi.Substring(0, pureVi.IndexOf('#')).Trim()
                            : pureVi;
                        bool hasFormattedWikilink = cur.IndexOf(linked, StringComparison.OrdinalIgnoreCase) >= 0 ||
                            (!string.IsNullOrEmpty(pureVi) && Regex.IsMatch(cur, @"\[\[\s*" + Regex.Escape(pureVi) + @"(?:\s*\|[^\]]*)?\s*\]\]", RegexOptions.IgnoreCase)) ||
                            (!string.IsNullOrEmpty(pureViBase) && pureViBase != pureVi && Regex.IsMatch(cur, @"\[\[\s*" + Regex.Escape(pureViBase) + @"\s*#[^\]|]*(?:\s*\|[^\]]*)?\s*\]\]", RegexOptions.IgnoreCase));
                        bool hasEnTarget = !string.IsNullOrEmpty(target) && cur.Contains(target);
                        bool hasPureVi = !string.IsNullOrEmpty(pureVi) && !pureVi.Equals(target, StringComparison.OrdinalIgnoreCase) && cur.Contains(pureVi);

                        if (!isPipedSource && hasFormattedWikilink)
                        {
                            // Wikilink đơn đã tự bọc xong -> ẩn khỏi khay để khay chỉ giữ dạng hiển thị & dạng đơn còn sót
                            continue;
                        }

                        if (!isPipedSource && (hasEnTarget || hasPureVi))
                        {
                            // NHÓM TỰ ĐỘNG: TRÙNG EN / VI KHỚP SẴN
                            if (hasFormattedWikilink)
                            {
                                // ĐÃ HOÀN THÀNH -> LÀM MỜ VÀ VÔ HIỆU HÓA
                                btn.IsEnabled = false;
                                btn.Opacity = 0.5;
                                btn.Cursor = Cursors.Arrow;
                                btn.Content = string.Format("✓ {0}", linked);
                                btn.Background = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#f1f5f9")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#18181b"));
                                btn.BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#e2e8f0")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3f3f46"));
                                btn.Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#94a3b8")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#71717a"));
                                btn.ToolTip = string.Format("✓ Đã hoàn thành (đã có '{0}' trong câu)", linked);
                            }
                            else
                            {
                                btn.IsEnabled = true;
                                btn.Opacity = 1.0;
                                btn.Cursor = Cursors.Hand;
                                btn.Content = linked;
                                btn.Background = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#e0f2fe")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0c4a6e"));
                                btn.BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#7dd3fc")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0284c7"));
                                btn.Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0369a1")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#38bdf8"));
                                btn.ToolTip = string.Format("⚡ Có từ khớp trong câu! Bấm để tự động thay thế ngay sang {0}", linked);
                                pendingMatchedCount++;
                            }
                            wrapMatched.Children.Add(btn);
                        }
                        else
                        {
                            // NHÓM KÉO THẢ: KHÔNG KHỚP TỪ NGỮ
                            if (hasFormattedWikilink)
                            {
                                // ĐÃ HOÀN THÀNH -> LÀM MỜ VÀ VÔ HIỆU HÓA
                                btn.IsEnabled = false;
                                btn.Opacity = 0.5;
                                btn.Cursor = Cursors.Arrow;
                                btn.Content = string.Format("✓ {0}", linked);
                                btn.Background = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#f1f5f9")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#18181b"));
                                btn.BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#e2e8f0")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3f3f46"));
                                btn.Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#94a3b8")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#71717a"));
                                btn.ToolTip = string.Format("✓ Đã hoàn thành (đã có '{0}' trong câu)", linked);
                            }
                            else
                            {
                                btn.IsEnabled = true;
                                btn.Opacity = 1.0;
                                btn.Cursor = Cursors.Hand;
                                btn.Content = linked;
                                btn.Background = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#fef3c7")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#451a03"));
                                btn.BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#fcd34d")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#f59e0b"));
                                btn.Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#b45309")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#fbbf24"));
                                btn.ToolTip = string.Format("✋ Giữ chuột KÉO & THẢ chip này vào vị trí mong muốn trong câu: {0}", linked);
                            }
                            wrapUnmatched.Children.Add(btn);
                        }
                    }

                    // Cập nhật trạng thái nút Tự động điền
                    btnAutoFillMatched.IsEnabled = pendingMatchedCount > 0;
                    btnAutoFillMatched.Opacity = pendingMatchedCount > 0 ? 1.0 : 0.45;

                    // Ẩn/Hiện từng tầng và đường gạch nối liền
                    bool hasMatched = wrapMatched.Children.Count > 0;
                    gridMatchedHeader.Visibility = hasMatched ? Visibility.Visible : Visibility.Collapsed;
                    wrapMatched.Visibility = hasMatched ? Visibility.Visible : Visibility.Collapsed;

                    bool hasUnmatched = wrapUnmatched.Children.Count > 0;
                    lblUnmatched.Visibility = hasUnmatched ? Visibility.Visible : Visibility.Collapsed;
                    wrapUnmatched.Visibility = hasUnmatched ? Visibility.Visible : Visibility.Collapsed;

                    divider1.Visibility = (hasMatched && hasUnmatched) ? Visibility.Visible : Visibility.Collapsed;
                };

                var autoWrapDebounce = new System.Windows.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(1000)
                };
                bool isAutoWrappingThisBox = false;

                Action runVisibleAutoWrap = () =>
                {
                    if (isAutoWrappingThisBox) return;
                    string cur = txtVi.Text ?? "";
                    string wrapped = AutoWrapKnownWikilinksInProse(originalText, cur);
                    if (wrapped != cur)
                    {
                        isAutoWrappingThisBox = true;
                        try
                        {
                            int oldCaret = txtVi.SelectionStart;
                            int distFromEnd = cur.Length - oldCaret;
                            txtVi.Text = wrapped;
                            int nextCaret = distFromEnd <= 0 ? wrapped.Length : Math.Max(0, wrapped.Length - distFromEnd);
                            txtVi.SelectionStart = Math.Min(nextCaret, wrapped.Length);
                        }
                        finally
                        {
                            isAutoWrappingThisBox = false;
                        }

                        var origBrush = viBoxBorder.BorderBrush;
                        viBoxBorder.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#22c55e"));
                        var flashTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
                        flashTimer.Tick += (fs, fe) =>
                        {
                            flashTimer.Stop();
                            viBoxBorder.BorderBrush = origBrush;
                        };
                        flashTimer.Start();
                    }
                };

                autoWrapDebounce.Tick += (s, ev) =>
                {
                    autoWrapDebounce.Stop();
                    runVisibleAutoWrap();
                };

                txtVi.Unloaded += (s, ev) =>
                {
                    autoWrapDebounce.Stop();
                };

                txtVi.TextChanged += (s, ev) =>
                {
                    _assistantProseDrafts[lineNum] = txtVi.Text;
                    ScheduleAssistantDraftsAutoSave();
                    updateChipStates();
                    if (!isAutoWrappingThisBox)
                    {
                        autoWrapDebounce.Stop();
                        autoWrapDebounce.Start();
                    }
                };

                DataObject.AddPastingHandler(txtVi, (s, ev) =>
                {
                    autoWrapDebounce.Stop();
                    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() =>
                    {
                        runVisibleAutoWrap();
                    }));
                });

                if (!string.IsNullOrWhiteSpace(txtVi.Text))
                {
                    string initWrapped = AutoWrapKnownWikilinksInProse(originalText, txtVi.Text);
                    if (initWrapped != txtVi.Text)
                    {
                        isAutoWrappingThisBox = true;
                        try
                        {
                            txtVi.Text = initWrapped;
                        }
                        finally
                        {
                            isAutoWrappingThisBox = false;
                        }
                    }
                }

                // Thêm các tầng và đường gạch nối liền vào khay
                trayStack.Children.Add(gridMatchedHeader);
                trayStack.Children.Add(wrapMatched);
                trayStack.Children.Add(divider1);
                trayStack.Children.Add(lblUnmatched);
                trayStack.Children.Add(wrapUnmatched);

                // Kích hoạt kiểm tra trạng thái ban đầu
                updateChipStates();

                trayBorder.Child = trayStack;

                outTrayBorder = trayBorder;
            }

            // Assemble Card: Header -> EN on top -> VI below

            mainStack.Children.Add(headerGrid);
            mainStack.Children.Add(lblSource);
            mainStack.Children.Add(enContainer);
            mainStack.Children.Add(lblTarget);
            mainStack.Children.Add(viBoxBorder);

            var noteTray = BuildParentheticalNoteTray(txtVi, originalText, isLight);
            if (noteTray != null)
            {
                mainStack.Children.Add(noteTray);
            }

            cardBorder.Child = mainStack;

            cardBorder.MouseEnter += (s, ev) =>
            {
                if (!txtVi.IsFocused) cardBorder.Background = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#f8fafc")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#20212b"));
            };
            cardBorder.MouseLeave += (s, ev) =>
            {
                if (!txtVi.IsFocused) cardBorder.Background = isLight ? Brushes.White : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#181920"));
            };

            cardBorder.MouseLeftButtonDown += (s, ev) =>
            {
                if (ev.OriginalSource is CheckBox || ev.OriginalSource is Button || ev.OriginalSource is TextBox) return;
                if (!txtVi.IsKeyboardFocused) txtVi.Focus();
            };

            outCheckBox = chkCard;
            outViBox = txtVi;
            outWikilinks = lineWikilinks;

            return cardBorder;
        }

        private static bool IsIndexInsideWikilink(string text, int idx)
        {
            if (string.IsNullOrEmpty(text)) return false;
            var matches = Regex.Matches(text, @"\[\[[\s\S]*?\]\]");
            foreach (Match m in matches)
            {
                if (idx >= m.Index && idx < m.Index + m.Length) return true;
            }
            return false;
        }

        private static List<string> ExtractWikilinkCandidateTerms(string token)
        {
            var terms = new List<string>();
            if (string.IsNullOrWhiteSpace(token)) return terms;
            string inner = token.Trim();
            if (inner.StartsWith("[[") && inner.EndsWith("]]") && inner.Length >= 4)
            {
                inner = inner.Substring(2, inner.Length - 4);
            }
            if (inner.Contains("|"))
            {
                var parts = inner.Split(new[] { '|' }, 2);
                string lbl = parts[1].Trim();
                string tgt = parts[0].Trim();
                if (!string.IsNullOrEmpty(lbl)) terms.Add(lbl);
                if (!string.IsNullOrEmpty(tgt) && !tgt.Equals(lbl, StringComparison.OrdinalIgnoreCase)) terms.Add(tgt);
            }
            else if (!string.IsNullOrEmpty(inner.Trim()))
            {
                terms.Add(inner.Trim());
            }
            return terms;
        }

        private static bool TryFindUnwrappedWikilinkLandingSpot(string text, string chipToken, out int start, out int len)
        {
            start = -1;
            len = 0;
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(chipToken)) return false;
            foreach (var term in ExtractWikilinkCandidateTerms(chipToken))
            {
                var matches = Regex.Matches(text, @"(?<!\w)" + Regex.Escape(term) + @"(?!\w)", RegexOptions.IgnoreCase);
                foreach (Match m in matches)
                {
                    if (!IsIndexInsideWikilink(text, m.Index))
                    {
                        start = m.Index;
                        len = m.Length;
                        return true;
                    }
                }
            }
            return false;
        }

        private static bool TryFindSmartWikilinkDropSpan(string text, string draggedToken, int charIdx, out int start, out int len)
        {
            start = -1;
            len = 0;
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(draggedToken) || charIdx < 0) return false;

            int bestDist = int.MaxValue;
            foreach (var term in ExtractWikilinkCandidateTerms(draggedToken))
            {
                var matches = Regex.Matches(text, @"(?<!\w)" + Regex.Escape(term) + @"(?!\w)", RegexOptions.IgnoreCase);
                foreach (Match m in matches)
                {
                    if (IsIndexInsideWikilink(text, m.Index)) continue;
                    int mStart = m.Index;
                    int mEnd = m.Index + m.Length;
                    int dist = (charIdx >= mStart && charIdx <= mEnd)
                        ? 0
                        : Math.Min(Math.Abs(charIdx - mStart), Math.Abs(charIdx - mEnd));
                    if (dist <= 12 && dist < bestDist)
                    {
                        bestDist = dist;
                        start = mStart;
                        len = m.Length;
                    }
                }
            }
            return len > 0;
        }

        private static string InsertTokenWithSmartSpacing(string text, int start, int len, string token, out int caretPos)
        {
            string cur = text ?? "";
            if (start < 0) start = 0;
            if (start > cur.Length) start = cur.Length;
            if (len < 0) len = 0;
            if (start + len > cur.Length) len = cur.Length - start;

            string val = token ?? "";
            bool isRef = val.StartsWith("<ref", StringComparison.OrdinalIgnoreCase);

            if (!isRef && start > 0 && !string.IsNullOrEmpty(val) && !char.IsWhiteSpace(val[0]))
            {
                char prev = cur[start - 1];
                if (char.IsLetterOrDigit(prev) || prev == ']' || prev == ')' || prev == '"' || prev == '”')
                {
                    val = " " + val;
                }
            }

            int afterIdx = start + len;
            if (afterIdx < cur.Length && !string.IsNullOrEmpty(val) && !char.IsWhiteSpace(val[val.Length - 1]))
            {
                char next = cur[afterIdx];
                if (char.IsLetterOrDigit(next) || next == '[' || next == '(' || next == '"' || next == '“')
                {
                    val = val + " ";
                }
            }

            string updated = cur.Remove(start, len).Insert(start, val);
            caretPos = Math.Min(start + val.Length, updated.Length);
            return updated;
        }

        private static bool TryResolveStrictWikilinkDropTarget(string text, string draggedToken, int charIdx, out int start, out int len)
        {
            start = -1;
            len = 0;
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(draggedToken)) return false;
            if (charIdx >= 0 && TryFindSmartWikilinkDropSpan(text, draggedToken, charIdx, out start, out len))
            {
                return true;
            }
            return TryFindUnwrappedWikilinkLandingSpot(text, draggedToken, out start, out len);
        }

        private string AutoWrapKnownWikilinksInProse(string enSource, string viText)
        {
            if (string.IsNullOrEmpty(enSource) || string.IsNullOrWhiteSpace(viText) || !enSource.Contains("[["))
                return viText;

            string result = viText;
            var matches = Regex.Matches(enSource, @"\[\[([\s\S]*?)\]\]");
            foreach (Match m in matches)
            {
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

                // Chỉ tự động chèn wikilink đơn (không chứa |); wikilink tên hiển thị giữ trong khay Kéo thả
                if (inner.Contains("|")) continue;

                string target = inner;
                if (string.IsNullOrEmpty(target)) continue;

                string viTarget = "";
                if (_assistantWikilinkMap != null)
                {
                    _assistantWikilinkMap.TryGetValue(target, out viTarget);
                }
                if (string.IsNullOrWhiteSpace(viTarget)) continue;
                viTarget = viTarget.Trim();

                // Chốt an toàn cho văn bản thường: chỉ đồng bộ ngầm từ đủ rõ (>= 4 ký tự hoặc >= 2 từ)
                if (viTarget.Length < 4 && !viTarget.Contains(" ")) continue;

                string linked = string.Format("[[{0}]]", viTarget);
                if (result.IndexOf("[[" + viTarget + "]]", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    result.IndexOf("[[" + viTarget + "|", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    continue;
                }

                int landStart, landLen;
                if (TryFindUnwrappedWikilinkLandingSpot(result, linked, out landStart, out landLen))
                {
                    result = CleanDuplicateWikilinkBrackets(result.Remove(landStart, landLen).Insert(landStart, linked));
                }
            }
            return result;
        }

        private static string BuildPipedWikilinkFromText(string chipToken, string rawSelection, bool preserveOuterWhitespace)
        {
            if (string.IsNullOrEmpty(chipToken) || string.IsNullOrWhiteSpace(rawSelection)) return chipToken;
            string trimmed = rawSelection.Trim();
            string chipTarget = chipToken.Replace("[[", "").Replace("]]", "").Trim();
            if (chipTarget.Contains("|")) chipTarget = chipTarget.Split('|')[0].Trim();
            if (string.IsNullOrEmpty(chipTarget) ||
                trimmed.Contains("[[") ||
                trimmed.Contains("]]") ||
                string.Equals(trimmed, chipTarget, StringComparison.Ordinal))
            {
                return string.Format("[[{0}]]", chipTarget);
            }
            if (!preserveOuterWhitespace)
            {
                return string.Format("[[{0}|{1}]]", chipTarget, trimmed);
            }
            int leadWs = rawSelection.Length - rawSelection.TrimStart().Length;
            int trailWs = rawSelection.Length - rawSelection.TrimEnd().Length;
            string lead = leadWs > 0 ? rawSelection.Substring(0, leadWs) : "";
            string trail = trailWs > 0 ? rawSelection.Substring(rawSelection.Length - trailWs) : "";
            return string.Format("{0}[[{1}|{2}]]{3}", lead, chipTarget, trimmed, trail);
        }

        private static bool _isDraggingPipedWikilink = false;

        private static bool TryResolveWikilinkDragSpan(string text, string draggedToken, int charIdx, int wordCount, bool requireWordSwallow, out int start, out int len, out bool isSmartMatched)
        {
            start = -1;
            len = 0;
            isSmartMatched = false;
            if (draggedToken == null) return false;
            string safeText = text ?? "";

            if (!requireWordSwallow)
            {
                if (wordCount <= 1 && !string.IsNullOrEmpty(safeText) && TryResolveStrictWikilinkDropTarget(safeText, draggedToken, charIdx, out start, out len))
                {
                    isSmartMatched = true;
                    return true;
                }
                if (charIdx >= 0 && !string.IsNullOrEmpty(safeText))
                {
                    int wlStart, wlLen;
                    if (GetWikilinkRangeAtCharIndex(safeText, charIdx, out wlStart, out wlLen))
                    {
                        start = wlStart;
                        len = wlLen;
                        isSmartMatched = true;
                        return true;
                    }
                    start = Math.Max(0, Math.Min(charIdx, safeText.Length));
                    len = 0;
                    isSmartMatched = true;
                    return true;
                }
                start = safeText.Length;
                len = 0;
                isSmartMatched = true;
                return true;
            }

            if (string.IsNullOrEmpty(safeText) || charIdx < 0) return false;

            int pWlStart, pWlLen;
            if (GetWikilinkRangeAtCharIndex(safeText, charIdx, out pWlStart, out pWlLen))
            {
                start = pWlStart;
                len = pWlLen;
                isSmartMatched = true;
                return true;
            }

            if (wordCount > 0)
            {
                GetWordRange(safeText, charIdx, wordCount, out start, out len);
                if (len > 0)
                {
                    var matches = Regex.Matches(safeText, @"\[\[[\s\S]*?\]\]");
                    foreach (Match m in matches)
                    {
                        int mStart = m.Index;
                        int mEnd = m.Index + m.Length;
                        int selStart = start;
                        int selEnd = start + len;
                        if (selStart < mEnd && selEnd > mStart)
                        {
                            start = Math.Min(start, mStart);
                            len = Math.Max(selEnd, mEnd) - start;
                        }
                    }
                    return true;
                }
            }
            return false;
        }

        private void AttachSmartDropTarget(TextBox txtVi)
        {
            if (txtVi == null) return;
            txtVi.AllowDrop = true;
            int lastCharIdxUnderMouse = -1;
            Func<string, bool> isWikilinkDrag = (tok) => !string.IsNullOrEmpty(tok) && tok.Trim().StartsWith("[[");

            Action updateDragSelection = () =>
            {
                if (lastCharIdxUnderMouse >= 0 && txtVi.Text != null)
                {
                    txtVi.Focus();
                    int start, len;
                    if (isWikilinkDrag(_draggedWikilinkText))
                    {
                        bool isSmartMatched;
                        if (TryResolveWikilinkDragSpan(txtVi.Text, _draggedWikilinkText, lastCharIdxUnderMouse, _dragReplaceWordCount, _isDraggingPipedWikilink, out start, out len, out isSmartMatched))
                        {
                            txtVi.Select(start, len);
                        }
                        else
                        {
                            txtVi.SelectionLength = 0;
                        }
                        return;
                    }
                    int wlStart, wlLen;
                    if (GetWikilinkRangeAtCharIndex(txtVi.Text, lastCharIdxUnderMouse, out wlStart, out wlLen))
                    {
                        start = wlStart;
                        len = wlLen;
                    }
                    else if (_dragReplaceWordCount == 1 && TryFindSmartWikilinkDropSpan(txtVi.Text, _draggedWikilinkText, lastCharIdxUnderMouse, out start, out len))
                    {
                        // Đã tự động nhận diện trọn cụm từ khớp với chip đang kéo
                    }
                    else
                    {
                        GetWordRange(txtVi.Text, lastCharIdxUnderMouse, _dragReplaceWordCount, out start, out len);
                        if (len > 0)
                        {
                            var matches = Regex.Matches(txtVi.Text, @"\[\[[\s\S]*?\]\]");
                            foreach (Match m in matches)
                            {
                                int mStart = m.Index;
                                int mEnd = m.Index + m.Length;
                                int selStart = start;
                                int selEnd = start + len;
                                if (selStart < mEnd && selEnd > mStart)
                                {
                                    start = Math.Min(start, mStart);
                                    len = Math.Max(selEnd, mEnd) - start;
                                }
                            }
                        }
                    }
                    txtVi.Select(start, len);
                }
            };

            txtVi.PreviewDragOver += (s, ev) =>
            {
                if (_dragSourceTargetTextBox != null && !ReferenceEquals(_dragSourceTargetTextBox, txtVi))
                {
                    ev.Effects = DragDropEffects.None;
                    ev.Handled = true;
                    return;
                }
                if (ev.Data.GetDataPresent(DataFormats.UnicodeText) || ev.Data.GetDataPresent(DataFormats.StringFormat) || ev.Data.GetDataPresent(DataFormats.Text))
                {
                    _activeDragTargetTextBox = txtVi;
                    Point pt = ev.GetPosition(txtVi);
                    lastCharIdxUnderMouse = txtVi.GetCharacterIndexFromPoint(pt, true);

                    if (isWikilinkDrag(_draggedWikilinkText))
                    {
                        int dummyS, dummyL;
                        bool dummySmart;
                        bool canDrop = TryResolveWikilinkDragSpan(txtVi.Text ?? "", _draggedWikilinkText, lastCharIdxUnderMouse, _dragReplaceWordCount, _isDraggingPipedWikilink, out dummyS, out dummyL, out dummySmart);
                        ev.Effects = canDrop ? DragDropEffects.Copy : DragDropEffects.None;
                        ev.Handled = true;
                        _refreshDragSelection = updateDragSelection;
                        updateDragSelection();
                        return;
                    }

                    ev.Effects = DragDropEffects.Copy;
                    ev.Handled = true;
                    _refreshDragSelection = updateDragSelection;
                    updateDragSelection();
                }
                else
                {
                    ev.Effects = DragDropEffects.None;
                }
            };

            txtVi.PreviewDragLeave += (s, ev) =>
            {
                if (_activeDragTargetTextBox == txtVi)
                {
                    _refreshDragSelection = null;
                }
            };

            txtVi.PreviewDrop += (s, ev) =>
            {
                if (_dragSourceTargetTextBox != null && !ReferenceEquals(_dragSourceTargetTextBox, txtVi))
                {
                    ev.Effects = DragDropEffects.None;
                    ev.Handled = true;
                    return;
                }
                string dropText = null;
                if (ev.Data.GetDataPresent(DataFormats.UnicodeText))
                    dropText = ev.Data.GetData(DataFormats.UnicodeText) as string;
                else if (ev.Data.GetDataPresent(DataFormats.StringFormat))
                    dropText = ev.Data.GetData(DataFormats.StringFormat) as string;
                else if (ev.Data.GetDataPresent(DataFormats.Text))
                    dropText = ev.Data.GetData(DataFormats.Text) as string;

                if (!string.IsNullOrEmpty(dropText))
                {
                    ev.Handled = true;
                    txtVi.Focus();

                    int start = -1;
                    int len = 0;

                    if (isWikilinkDrag(dropText))
                    {
                        string cur = txtVi.Text ?? "";
                        bool isSmartMatched;
                        if (TryResolveWikilinkDragSpan(cur, dropText, lastCharIdxUnderMouse, _dragReplaceWordCount, _isDraggingPipedWikilink, out start, out len, out isSmartMatched))
                        {
                            string finalToken = isSmartMatched
                                ? dropText
                                : BuildPipedWikilinkFromText(dropText, cur.Substring(start, len), preserveOuterWhitespace: false);
                            int nextCaret;
                            string updated = InsertTokenWithSmartSpacing(cur, start, len, finalToken, out nextCaret);
                            txtVi.Text = CleanDuplicateWikilinkBrackets(updated);
                            txtVi.SelectionStart = Math.Min(nextCaret, txtVi.Text.Length);
                            txtVi.SelectionLength = 0;
                        }
                        _refreshDragSelection = null;
                        return;
                    }

                    if (lastCharIdxUnderMouse >= 0 && txtVi.Text != null)
                    {
                        int dropWlStart, dropWlLen;
                        if (GetWikilinkRangeAtCharIndex(txtVi.Text, lastCharIdxUnderMouse, out dropWlStart, out dropWlLen))
                        {
                            start = dropWlStart;
                            len = dropWlLen;
                        }
                        else if (_dragReplaceWordCount == 1 && TryFindSmartWikilinkDropSpan(txtVi.Text, _draggedWikilinkText, lastCharIdxUnderMouse, out start, out len))
                        {
                            // Đã tự động nhận diện trọn cụm từ khớp với chip đang thả
                        }
                        else if (_dragReplaceWordCount > 0)
                        {
                            GetWordRange(txtVi.Text, lastCharIdxUnderMouse, _dragReplaceWordCount, out start, out len);
                            if (len > 0)
                            {
                                var matches = Regex.Matches(txtVi.Text, @"\[\[[\s\S]*?\]\]");
                                foreach (Match m in matches)
                                {
                                    int mStart = m.Index;
                                    int mEnd = m.Index + m.Length;
                                    int selStart = start;
                                    int selEnd = start + len;
                                    if (selStart < mEnd && selEnd > mStart)
                                    {
                                        start = Math.Min(start, mStart);
                                        len = Math.Max(selEnd, mEnd) - start;
                                    }
                                }
                            }
                        }
                    }

                    if (start >= 0 && len > 0 && start <= txtVi.Text.Length && (start + len) <= txtVi.Text.Length)
                    {
                        int nextCaret;
                        string updated = InsertTokenWithSmartSpacing(txtVi.Text, start, len, dropText, out nextCaret);
                        txtVi.Text = CleanDuplicateWikilinkBrackets(updated);
                        txtVi.SelectionStart = Math.Min(nextCaret, txtVi.Text.Length);
                        txtVi.SelectionLength = 0;
                    }
                    else
                    {
                        Point pt = ev.GetPosition(txtVi);
                        int dropCharIdx = txtVi.GetCharacterIndexFromPoint(pt, true);
                        int insertPos = (dropCharIdx >= 0 && dropCharIdx <= txtVi.Text.Length) ? dropCharIdx : txtVi.Text.Length;

                        int dropWlStart, dropWlLen;
                        if (GetWikilinkRangeAtCharIndex(txtVi.Text, insertPos, out dropWlStart, out dropWlLen))
                        {
                            int nextCaret;
                            string updated = InsertTokenWithSmartSpacing(txtVi.Text, dropWlStart, dropWlLen, dropText, out nextCaret);
                            txtVi.Text = CleanDuplicateWikilinkBrackets(updated);
                            txtVi.SelectionStart = Math.Min(nextCaret, txtVi.Text.Length);
                            txtVi.SelectionLength = 0;
                        }
                        else
                        {
                            int nextCaret;
                            string updated = InsertTokenWithSmartSpacing(txtVi.Text, insertPos, 0, dropText, out nextCaret);
                            txtVi.Text = CleanDuplicateWikilinkBrackets(updated);
                            txtVi.SelectionStart = Math.Min(nextCaret, txtVi.Text.Length);
                            txtVi.SelectionLength = 0;
                        }
                    }
                }
                _refreshDragSelection = null;
            };
        }

        private WrapPanel BuildParentheticalNoteTray(TextBox txtVi, string enText, bool isLight)
        {
            if (txtVi == null || string.IsNullOrEmpty(enText) || _dbService == null) return null;

            var notes = _dbService.ExtractTranslatedParentheticalNotes(GetSelectedGameId(), enText);
            var chipItems = new List<Tuple<string, string, string>>(); // label, insertText, toolTip
            foreach (var n in notes)
            {
                chipItems.Add(Tuple.Create(n.Item1, n.Item2, string.Format("Kéo vào ô Tiếng Việt để thả đúng vị trí, hoặc bấm để chèn '{0}'", n.Item2)));
            }

            if (enText.IndexOf("<ref", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var refMatches = Regex.Matches(enText, @"<ref\b[^>]*>[\s\S]*?</ref>|<ref\b[^>]*/>", RegexOptions.IgnoreCase);
                int refIdx = 1;
                foreach (Match rm in refMatches)
                {
                    string lbl = string.Format("<ref {0}>", refIdx++);
                    chipItems.Add(Tuple.Create(lbl, rm.Value, string.Format("Kéo vào ô Tiếng Việt để thả thẻ ref:\n{0}", rm.Value)));
                }
            }

            if (chipItems.Count == 0) return null;

            var wrap = new WrapPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 6, 0, 0)
            };

            var chipButtons = new List<Tuple<Button, string, string>>();

            foreach (var item in chipItems)
            {
                string currentLabel = item.Item1;
                string currentInsert = item.Item2;
                var chipBtn = new Button
                {
                    Content = currentLabel,
                    Height = 22,
                    Padding = new Thickness(8, 0, 8, 0),
                    Margin = new Thickness(0, 0, 5, 4),
                    Background = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#fef3c7")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2a2211")),
                    BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#fcd34d")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#d97706")),
                    BorderThickness = new Thickness(1),
                    Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#b45309")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#fbbf24")),
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold,
                    Cursor = Cursors.Hand,
                    ToolTip = item.Item3
                };
                ApplyModernButtonCorner(chipBtn, 5);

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
                            try
                            {
                                _isDraggingWikilink = true;
                                _draggedWikilinkText = currentInsert;
                                _activeDragTargetTextBox = txtVi;
                                _dragSourceTargetTextBox = txtVi;
                                _dragReplaceWordCount = 0;
                                StartDragMouseHook();
                                DragDrop.DoDragDrop(chipBtn, currentInsert, DragDropEffects.Copy);
                            }
                            finally
                            {
                                StopDragMouseHook();
                                _isDraggingWikilink = false;
                                _draggedWikilinkText = null;
                                _activeDragTargetTextBox = null;
                                _dragSourceTargetTextBox = null;
                                _refreshDragSelection = null;
                            }
                        }
                    }
                };
                chipBtn.PreviewMouseLeftButtonUp += (s, ev) =>
                {
                    isMouseDown = false;
                };

                chipBtn.Click += (s, ev) =>
                {
                    txtVi.Focus();
                    string cur = txtVi.Text ?? "";
                    int selStart = (txtVi.SelectionStart >= 0 && txtVi.SelectionStart <= cur.Length) ? txtVi.SelectionStart : cur.Length;
                    int selLen = txtVi.SelectionLength;
                    int nextCaret;
                    txtVi.Text = InsertTokenWithSmartSpacing(cur, selStart, selLen, currentInsert, out nextCaret);
                    txtVi.SelectionLength = 0;
                    txtVi.SelectionStart = Math.Min(nextCaret, txtVi.Text.Length);
                };

                chipButtons.Add(Tuple.Create(chipBtn, currentLabel, currentInsert));
                wrap.Children.Add(chipBtn);
            }

            Action updateStates = () =>
            {
                string cur = txtVi.Text ?? "";
                foreach (var pair in chipButtons)
                {
                    var btn = pair.Item1;
                    string lbl = pair.Item2;
                    string ins = pair.Item3;
                    bool exists = cur.Contains(ins);
                    btn.IsEnabled = !exists;
                    btn.Opacity = exists ? 0.5 : 1.0;
                    btn.Cursor = exists ? Cursors.Arrow : Cursors.Hand;
                    btn.Content = exists ? ("✓ " + lbl) : lbl;
                    if (exists)
                    {
                        btn.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#f1f5f9" : "#18181b"));
                        btn.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#e2e8f0" : "#3f3f46"));
                        btn.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#94a3b8" : "#71717a"));
                    }
                    else
                    {
                        btn.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#fef3c7" : "#2a2211"));
                        btn.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#fcd34d" : "#d97706"));
                        btn.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#b45309" : "#fbbf24"));
                    }
                }
            };

            txtVi.TextChanged += (s, ev) => updateStates();
            updateStates();

            return wrap;
        }
    }
}
