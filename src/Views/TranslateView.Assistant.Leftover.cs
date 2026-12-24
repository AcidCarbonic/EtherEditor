using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using EtherEditorNative.Backend;

namespace EtherEditorNative.Views
{
    public partial class TranslateView
    {
        private class AssistantLeftoverItem
        {
            public int LineNum { get; set; }
            public string Category { get; set; }
            public string Prefix { get; set; }
            public string OriginalText { get; set; }
            public string Suffix { get; set; }
            public string RawLine { get; set; }
            public CheckBox CheckBox { get; set; }
            public TextBox ViBox { get; set; }
            public Border RowBorder { get; set; }
        }

        private readonly Dictionary<int, string> _assistantLeftoverDrafts = new Dictionary<int, string>();
        private readonly List<AssistantLeftoverItem> _activeLeftoverItems = new List<AssistantLeftoverItem>();
        private bool _isUpdatingLeftoverSelectAll = false;

        private static List<AssistantLeftoverItem> ExtractLeftoverLines(string text, bool includeTables = false, bool tablesOnly = false)
        {
            var results = new List<AssistantLeftoverItem>();
            if (string.IsNullOrEmpty(text)) return results;

            string[] lines = text.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
            var tracker = new TemplateTracker();

            int templateDepth = 0;
            bool inTable = false;
            bool inComment = false;
            bool inGallery = false;

            for (int i = 0; i < lines.Length; i++)
            {
                int lineNum = i + 1;
                string raw = lines[i];
                string tr = raw.Trim();

                if (string.IsNullOrEmpty(tr))
                {
                    tracker.TrackLine(raw);
                    continue;
                }

                // 1. HTML comments <!-- ... -->
                if (inComment)
                {
                    if (tr.Contains("-->")) inComment = false;
                    tracker.TrackLine(raw);
                    continue;
                }
                if (tr.StartsWith("<!--"))
                {
                    if (!tr.Contains("-->")) inComment = true;
                    tracker.TrackLine(raw);
                    continue;
                }

                // 2. Bảng wikitext {| ... |}
                bool enteredTableThisLine = false;
                if (tr.StartsWith("{|"))
                {
                    inTable = true;
                    enteredTableThisLine = true;
                }

                // 3. Khối <gallery> ... </gallery> (hỗ trợ cả tiền tố :, *, # ở đầu dòng như :<gallery>)
                if (Regex.IsMatch(tr, @"^[:;*#\s]*<gallery\b", RegexOptions.IgnoreCase))
                {
                    if (!Regex.IsMatch(tr, @"</gallery>", RegexOptions.IgnoreCase)) inGallery = true;
                    tracker.TrackLine(raw);
                    continue;
                }
                if (inGallery)
                {
                    if (Regex.IsMatch(tr, @"</gallery>", RegexOptions.IgnoreCase))
                    {
                        inGallery = false;
                        tracker.TrackLine(raw);
                        continue;
                    }
                    // Dòng ảnh trong gallery: File:abc.png|Chú thích
                    int pipeIdx = raw.IndexOf('|');
                    if (pipeIdx >= 0 && pipeIdx + 1 < raw.Length)
                    {
                        string prefix = raw.Substring(0, pipeIdx + 1);
                        string caption = raw.Substring(pipeIdx + 1).Trim();
                        if (!tablesOnly && HasTranslatableLetters(caption) && !tablesOnly)
                        {
                            results.Add(new AssistantLeftoverItem
                            {
                                LineNum = lineNum,
                                Category = "Thư viện ảnh",
                                Prefix = prefix + (raw.Length > pipeIdx + 1 && raw[pipeIdx + 1] == ' ' ? " " : ""),
                                OriginalText = caption,
                                Suffix = "",
                                RawLine = raw
                            });
                        }
                    }
                    tracker.TrackLine(raw);
                    continue;
                }

                // 4. Theo dõi độ sâu bản mẫu {{ ... }} (đã xử lý ở tab Bản mẫu / Infobox)
                int openBraces = Regex.Matches(raw, @"\{\{").Count;
                int closeBraces = Regex.Matches(raw, @"\}\}").Count;
                if (templateDepth > 0)
                {
                    templateDepth += openBraces - closeBraces;
                    if (templateDepth < 0) templateDepth = 0;
                    tracker.TrackLine(raw);
                    continue;
                }
                if (openBraces > closeBraces)
                {
                    templateDepth += openBraces - closeBraces;
                    tracker.TrackLine(raw);
                    continue;
                }

                if (Regex.IsMatch(tr, @"^[:;*#\s]*\{\{.*\}\}\s*$"))
                {
                    tracker.TrackLine(raw);
                    continue;
                }

                // 5. Nếu đang ở trong bảng wikitext
                if (inTable)
                {
                    if (enteredTableThisLine || tr.StartsWith("|-") || tr.StartsWith("|}"))
                    {
                        if (tr.StartsWith("|}")) inTable = false;
                        tracker.TrackLine(raw);
                        continue;
                    }

                    // Trích xuất nội dung ô bảng (!, |+, |)
                    var mTable = Regex.Match(raw, @"^(\s*(?:\|\+|!+|\|+)\s*)(.*)$");
                    if (mTable.Success)
                    {
                        string prefix = mTable.Groups[1].Value;
                        string cellBody = mTable.Groups[2].Value.Trim();

                        // Nếu có thuộc tính HTML trước dấu | (vd: style="text-align:center;" | Text)
                        string attrPrefix = "";
                        if (!prefix.Contains("|+") && cellBody.Contains("|"))
                        {
                            int attrPipe = FindTableAttributePipe(cellBody);
                            if (attrPipe >= 0)
                            {
                                attrPrefix = cellBody.Substring(0, attrPipe + 1);
                                if (attrPipe + 1 < cellBody.Length && cellBody[attrPipe + 1] == ' ')
                                    attrPrefix += " ";
                                cellBody = cellBody.Substring(attrPipe + 1).Trim();
                            }
                        }

                        string cellCategory = prefix.Contains("|+") ? "Tiêu đề bảng" : (prefix.Contains("!") ? "Cột bảng" : "Ô bảng");
                        bool isDataCell = cellCategory == "Ô bảng";
                        if ((tablesOnly ? isDataCell : (includeTables || !isDataCell)) &&
                            !string.IsNullOrEmpty(cellBody) &&
                            !Regex.IsMatch(cellBody, @"^(?:class|style|width|align|valign|colspan|rowspan)\s*=", RegexOptions.IgnoreCase) &&
                            HasTranslatableLetters(cellBody))
                        {
                            results.Add(new AssistantLeftoverItem
                            {
                                LineNum = lineNum,
                                Category = cellCategory,
                                Prefix = prefix + attrPrefix,
                                OriginalText = cellBody,
                                Suffix = "",
                                RawLine = raw
                            });
                        }
                    }
                    tracker.TrackLine(raw);
                    continue;
                }

                // 6. Các dòng thuộc danh mục / tệp / interwiki
                var mFile = Regex.Match(raw, @"^(\s*[*#:\s]*\[\[(?:File|Image|Tệp|Hình):[^|\]]+\|(?:[^|\]]+\|)*)(.+?)(\]\]\s*)$", RegexOptions.IgnoreCase);
                if (mFile.Success)
                {
                    string caption = mFile.Groups[2].Value.Trim();
                    if (!tablesOnly && HasTranslatableLetters(caption) &&
                        !Regex.IsMatch(caption, @"^(?:thumb|thumbnail|frame|frameless|border|left|right|center|none|\d+px)$", RegexOptions.IgnoreCase))
                    {
                        results.Add(new AssistantLeftoverItem
                        {
                            LineNum = lineNum,
                            Category = "Chú thích ảnh",
                            Prefix = mFile.Groups[1].Value,
                            OriginalText = caption,
                            Suffix = mFile.Groups[3].Value,
                            RawLine = raw
                        });
                    }
                    tracker.TrackLine(raw);
                    continue;
                }

                if (Regex.IsMatch(tr, @"^[*#:\s]*\[\[(?:Category|Thể loại|File|Image|Tệp|Hình|Media):", RegexOptions.IgnoreCase))
                {
                    tracker.TrackLine(raw);
                    continue;
                }

                string withoutInterwikis = Regex.Replace(tr, @"\[\[[a-z]{2,3}(?:-[a-z]+)?:[^\]]+\]\]", "", RegexOptions.IgnoreCase).Trim();
                if (string.IsNullOrEmpty(withoutInterwikis) || Regex.IsMatch(tr, @"^-{3,}$") || tr.StartsWith("=="))
                {
                    tracker.TrackLine(raw);
                    continue;
                }

                // 7. Bỏ qua nếu đã khớp tab Tự động (AssistantRuleService)
                string extractedAuto;
                AssistantRule matchedAutoRule;
                if (AssistantRuleService.Instance.MatchLine(raw, out extractedAuto, out matchedAutoRule, tracker.CurrentTemplate))
                {
                    tracker.TrackLine(raw);
                    continue;
                }

                // 8. Các dòng bị Prose.cs bỏ qua nhưng chưa vào tab Tự động (trừ đoạn văn bản có thẻ <section ... /> đã đưa vào Văn bản thường)
                if (Regex.IsMatch(tr, @"^<section\b[^>]*/>", RegexOptions.IgnoreCase))
                {
                    tracker.TrackLine(raw);
                    continue;
                }

                bool skippedByProse =
                    Regex.IsMatch(tr, @"^[{}!|=<_]") ||
                    IsDialogueLine(tr) ||
                    Regex.IsMatch(tr, @"^[:*#\s]*(?:'''[^':\n\r""]+'''[:\s]|:\{\{A\||:\{\{DIcon|\{\{Dialogue|\{\{Traveler\b)") ||
                    Regex.IsMatch(tr, @"^[:\s]*#+");

                if (skippedByProse)
                {
                    var mPrefix = Regex.Match(raw, @"^(\s*[:;*#!|]+\s*)(.*)$");
                    string prefix = mPrefix.Success ? mPrefix.Groups[1].Value : "";
                    string content = mPrefix.Success ? mPrefix.Groups[2].Value.Trim() : tr;
                    if (!tablesOnly && HasTranslatableLetters(content))
                    {
                        results.Add(new AssistantLeftoverItem
                        {
                            LineNum = lineNum,
                            Category = "Chưa phân loại",
                            Prefix = prefix,
                            OriginalText = content,
                            Suffix = "",
                            RawLine = raw
                        });
                    }
                }

                tracker.TrackLine(raw);
            }

            return results;
        }

        private static int FindTableAttributePipe(string cellBody)
        {
            int depth = 0;
            for (int i = 0; i < cellBody.Length; i++)
            {
                char c = cellBody[i];
                if (c == '[' || c == '{') depth++;
                else if ((c == ']' || c == '}') && depth > 0) depth--;
                else if (c == '|' && depth == 0)
                {
                    string before = cellBody.Substring(0, i);
                    if (before.Contains("=")) return i;
                    return -1;
                }
            }
            return -1;
        }

        private static bool HasTranslatableLetters(string text)
        {
            if (string.IsNullOrWhiteSpace(text) || text.Trim().Length < 2) return false;
            return Regex.IsMatch(text, @"[A-Za-zÀ-ỹ]");
        }

        private void LoadAssistantLeftover()
        {
            var hostStack = StackProseRows ?? StackLeftoverRows;
            if (hostStack == null) return;
            if (StackLeftoverRows != null) StackLeftoverRows.Children.Clear();
            _activeLeftoverItems.Clear();

            string text = GetAssistantWorkingText() ?? "";
            var items = ExtractLeftoverLines(text);

            if (ExpanderSectionLeftover != null)
            {
                ExpanderSectionLeftover.Visibility = Visibility.Collapsed;
            }
            if (TxtSectionLeftoverBadge != null)
            {
                TxtSectionLeftoverBadge.Text = string.Format("{0} mục", items.Count);
            }

            if (items.Count == 0) return;

            if (hostStack == StackProseRows && StackProseRows.Children.Count == 1)
            {
                var firstB = StackProseRows.Children[0] as Border;
                if (firstB != null && firstB.Tag == null) StackProseRows.Children.Clear();
            }

            bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;
            var chkStyle = TryFindResource("ModernCardCheckBox") as Style;

            foreach (var item in items)
            {
                var cardBorder = new Border
                {
                    Tag = "LeftoverCard",
                    Background = isLight ? Brushes.White : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#181920")),
                    BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#e2e8f0")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2b2d35")),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(12, 8, 12, 8),
                    Margin = new Thickness(8, 4, 8, 4)
                };

                var chk = new CheckBox
                {
                    IsChecked = true,
                    Visibility = Visibility.Collapsed,
                    Style = chkStyle
                };

                var cardStack = new StackPanel();
                var headerGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
                var leftHeader = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var badgeLine = new Border
                {
                    Background = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#eff6ff")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1e293b")),
                    BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#bfdbfe")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155")),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(3),
                    Padding = new Thickness(6, 2, 6, 2),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = string.Format("#{0}", item.LineNum),
                        Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0284c7")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#60a5fa")),
                        FontSize = 11,
                        FontWeight = FontWeights.Bold
                    }
                };
                MakeLineBadgeClickable(badgeLine, item.LineNum, () => item.OriginalText);
                leftHeader.Children.Add(badgeLine);
                if (!string.IsNullOrEmpty(item.Category))
                {
                    leftHeader.Children.Add(new TextBlock
                    {
                        Text = item.Category,
                        Foreground = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#64748b")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#94a3b8")),
                        FontSize = 11,
                        FontWeight = FontWeights.SemiBold,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(8, 0, 0, 0)
                    });
                }
                headerGrid.Children.Add(leftHeader);
                cardStack.Children.Add(headerGrid);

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
                    Padding = new Thickness(10, 8, 10, 8)
                };
                var tbEn = new TextBox
                {
                    Text = item.OriginalText ?? "",
                    Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0f172a")) : Brushes.White,
                    FontSize = GetSelectedAssistantFontSize(),
                    FontFamily = GetSelectedAssistantFontFamily(),
                    FontWeight = FontWeights.Medium,
                    TextWrapping = TextWrapping.Wrap,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    IsReadOnly = true,
                    IsReadOnlyCaretVisible = false,
                    IsInactiveSelectionHighlightEnabled = false,
                    Cursor = System.Windows.Input.Cursors.IBeam,
                    VerticalAlignment = VerticalAlignment.Center
                };
                System.Windows.Documents.Typography.SetStandardLigatures(tbEn, false);
                System.Windows.Documents.Typography.SetContextualAlternates(tbEn, false);
                enContainer.Child = tbEn;
                AttachEnglishAreaContextMenu(enContainer, () => item.OriginalText);
                cardStack.Children.Add(enContainer);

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
                    Padding = new Thickness(10, 8, 10, 8)
                };
                string initVi = _assistantLeftoverDrafts.ContainsKey(item.LineNum) ? _assistantLeftoverDrafts[item.LineNum] : "";
                var txtVi = new TextBox
                {
                    Text = initVi,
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
                System.Windows.Documents.Typography.SetStandardLigatures(txtVi, false);
                System.Windows.Documents.Typography.SetContextualAlternates(txtVi, false);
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

                viBoxBorder.Child = CreatePlaceholderTextBoxHost(txtVi, "Nhập văn bản tiếng Việt...");
                AttachAssistantViContextMenu(txtVi, () => item.OriginalText, item.LineNum, rowElement: cardBorder);
                var localItem = item;
                txtVi.TextChanged += (s, e) =>
                {
                    _assistantLeftoverDrafts[localItem.LineNum] = txtVi.Text;
                };
                cardStack.Children.Add(viBoxBorder);
                cardBorder.Child = cardStack;

                item.CheckBox = chk;
                item.ViBox = txtVi;
                item.RowBorder = cardBorder;
                _activeLeftoverItems.Add(item);

                hostStack.Children.Add(cardBorder);
            }

            UpdateLeftoverSelectAllState();
        }

        private void UpdateLeftoverSelectAllState()
        {
            if (ChkLeftoverSelectAll == null || _activeLeftoverItems.Count == 0) return;
            _isUpdatingLeftoverSelectAll = true;
            try
            {
                int checkedCount = _activeLeftoverItems.Count(x => x.CheckBox != null && x.CheckBox.IsChecked == true);
                if (checkedCount == 0) ChkLeftoverSelectAll.IsChecked = false;
                else if (checkedCount == _activeLeftoverItems.Count) ChkLeftoverSelectAll.IsChecked = true;
                else ChkLeftoverSelectAll.IsChecked = null;
            }
            finally
            {
                _isUpdatingLeftoverSelectAll = false;
            }
        }

        private void ChkLeftoverSelectAll_Click(object sender, RoutedEventArgs e)
        {
            if (_isUpdatingLeftoverSelectAll) return;
            bool check = ChkLeftoverSelectAll != null && ChkLeftoverSelectAll.IsChecked == true;
            foreach (var item in _activeLeftoverItems)
            {
                if (item.CheckBox != null) item.CheckBox.IsChecked = check;
            }
        }

        private async void BtnLeftoverLookupAll_Click(object sender, RoutedEventArgs e)
        {
            if (_activeLeftoverItems.Count == 0) return;
            string gameId = GetSelectedGameId();

            var toLookup = _activeLeftoverItems
                .Where(x => x.CheckBox != null && x.CheckBox.IsChecked == true && x.ViBox != null && string.IsNullOrWhiteSpace(x.ViBox.Text))
                .ToList();

            if (toLookup.Count == 0)
            {
                ShowNotification("Các mục đã chọn đều đã có nội dung Tiếng Việt.", "Tra cứu", NotificationType.Info);
                return;
            }

            var termSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var it in toLookup)
            {
                termSet.Add(it.OriginalText.Trim());
            }

            var lookupMap = await Task.Run(() => _dbService != null
                ? _dbService.GetBulkTranslations(gameId, termSet.ToList())
                : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
            int matched = 0;

            foreach (var it in toLookup)
            {
                string key = it.OriginalText.Trim();
                string viFound = null;
                if (lookupMap.TryGetValue(key, out viFound) && !string.IsNullOrWhiteSpace(viFound))
                {
                    it.ViBox.Text = viFound;
                    matched++;
                }
                else
                {
                    // Thử dịch bán tự động các wikilink [[...]] bên trong dòng nếu có
                    string replaced = ApplyTranslatedWikilinksToString(it.OriginalText);
                    if (!string.IsNullOrEmpty(replaced) && replaced != it.OriginalText)
                    {
                        it.ViBox.Text = replaced;
                        matched++;
                    }
                }
            }

            if (TxtProseStatus != null)
            {
                TxtProseStatus.Text = string.Format("✓ Đã tra cứu bán tự động phần còn sót: khớp {0}/{1} mục", matched, toLookup.Count);
            }
        }

        private int ApplyLeftoverToLines(string[] lines)
        {
            if (_activeLeftoverItems.Count == 0 || lines == null) return 0;
            int applied = 0;

            foreach (var item in _activeLeftoverItems)
            {
                if (item.CheckBox == null || item.CheckBox.IsChecked != true || item.ViBox == null) continue;
                string newVal = (item.ViBox.Text ?? "").Trim();
                if (string.IsNullOrEmpty(newVal)) continue;

                int idx = item.LineNum - 1;
                if (idx >= 0 && idx < lines.Length)
                {
                    string repl = item.Prefix + newVal + item.Suffix;
                    if (lines[idx] != repl)
                    {
                        lines[idx] = repl;
                        applied++;
                    }
                    if (item.RowBorder != null) item.RowBorder.Opacity = 0.45;
                }
            }
            return applied;
        }
    }
}
