using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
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
        private bool _hasRunAssistantAutoLookup = false;
        private bool _isAutoLookupRunning = false;

        private string _preloadedAutoWorkingText = null;
        private bool _isPreloadingAutoCards = false;
        private string _precountedAutoText = null;
        private string _precountInProgressText = null;
        private int _precountGeneration = 0;
        private int _precountedWiki = 0;
        private int _precountedInfo = 0;
        private int _precountedTpl = 0;
        private int _precountedAuto = 0;
        private DispatcherTimer _bgPrecountTimer = null;

        private Tuple<int, int, int, int, List<AutoRowData>> ComputeAssistantAutoCounts(string text)
        {
            int cntWiki = 0;
            int cntInfo = 0;
            int cntTpl = 0;
            int cntAuto = 0;
            List<AutoRowData> autoRows = null;

            if (!string.IsNullOrWhiteSpace(text))
            {
                string[] lines = text.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);

                // 1. Wikilink: Lọc giống hệt LoadAssistantWikilinks (bỏ File/Image/Category/Interwiki)
                var wikiTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < lines.Length; i++)
                {
                    var mWiki = Regex.Matches(lines[i], @"\[\[([\s\S]*?)\]\]");
                    foreach (Match m in mWiki)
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

                        string target = inner;
                        string label = inner;
                        if (inner.Contains("|"))
                        {
                            var parts = inner.Split(new[] { '|' }, 2);
                            target = parts[0].Trim();
                            label = parts[1].Trim();
                        }
                        if (string.IsNullOrEmpty(target)) continue;

                        wikiTargets.Add(string.Format("{0}|||{1}", target, label));
                    }
                }
                cntWiki = wikiTargets.Count;

                // 2. Infobox: Đếm các tham số Infobox hợp lệ (bỏ qua other_languages, Enemy Attacks, file .png và số thuần túy)
                int skipInfoboxTplDepth = 0;
                bool inInfoTable = false;
                for (int i = 0; i < lines.Length; i++)
                {
                    string tr = lines[i].Trim();
                    if (tr.StartsWith("{|")) { inInfoTable = true; continue; }
                    if (inInfoTable)
                    {
                        if (tr.StartsWith("|}") || tr.Contains("|}")) inInfoTable = false;
                        continue;
                    }
                    if (skipInfoboxTplDepth == 0 && Regex.IsMatch(tr, @"^\{\{\s*(?:(?:Other\s+Languages|Change\s+History|Navigation|Navbox|Card\s+Table|Enemy\s+Attacks)\b|VO\s*/|[^|{}]*\bNavbox\b)", RegexOptions.IgnoreCase))
                    {
                        int openB = Regex.Matches(lines[i], @"\{\{").Count;
                        int closeB = Regex.Matches(lines[i], @"\}\}").Count;
                        skipInfoboxTplDepth = Math.Max(0, openB - closeB);
                        continue;
                    }
                    if (skipInfoboxTplDepth > 0)
                    {
                        int openB = Regex.Matches(lines[i], @"\{\{").Count;
                        int closeB = Regex.Matches(lines[i], @"\}\}").Count;
                        skipInfoboxTplDepth += openB - closeB;
                        if (skipInfoboxTplDepth < 0) skipInfoboxTplDepth = 0;
                        continue;
                    }
                    var m = Regex.Match(lines[i], @"^\s*\|\s*([^=\r\n]+)=(.*)$");
                    if (m.Success)
                    {
                        string key = m.Groups[1].Value.Trim();
                        string val = m.Groups[2].Value.Trim();
                        if (ShouldSkipInfoboxParam(key, val)) continue;
                        cntInfo++;
                    }
                }

                // 4. Bản mẫu (Templates): Đếm các bản mẫu duy nhất không bị loại trừ
                var tplSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < lines.Length; i++)
                {
                    var tMatches = ExtractTopLevelTemplates(lines[i]);
                    foreach (var tMatch in tMatches)
                    {
                        string full = tMatch.Item1;
                        string inner = tMatch.Item2;
                        string tName = inner.Split('|')[0].Trim();
                        if (AssistantRuleService.Instance.IsTemplateExcluded(tName, inner) ||
                            ShouldSkipInlineTemplateInLine(lines[i], full, tName)) continue;

                        if (inner.Contains("|"))
                        {
                            var parts = SplitTemplateParts(inner);
                            bool hasValidVar = false;
                            for (int p = 1; p < parts.Count; p++)
                            {
                                string rawPart = parts[p].Trim();
                                if (string.IsNullOrEmpty(rawPart) || AssistantRuleService.Instance.IsTemplateExcluded(rawPart)) continue;
                                string k, v;
                                bool isNamed = TrySplitParamKeyValue(rawPart, out k, out v);
                                string actual = isNamed ? v : rawPart;
                                if (AssistantRuleService.Instance.IsTemplateExcluded(actual)) continue;
                                if (IsTemplateParamNonTranslatable(tName, isNamed, k, actual)) continue;
                                hasValidVar = true;
                                break;
                            }
                            if (hasValidVar) tplSet.Add(full.Trim());
                        }
                    }
                }
                cntTpl = tplSet.Count;

                // 5. Mẫu văn bản & Thoại
                autoRows = GetOrExtractAutoRows(text);
                cntAuto = autoRows != null ? autoRows.Count : 0;
            }

            return Tuple.Create(cntWiki, cntInfo, cntTpl, cntAuto, autoRows);
        }

        private int _pasteFreezeGeneration = 0;

        private bool _hasPrewarmedAssistantModal = false;

        private void SetEditorFreezeOverlay(bool freeze, string statusText = null)
        {
            SetAssistantToolbarPrecountBusy(freeze);
            if (freeze)
            {
                if (BorderEditorPasteFreezeOverlay != null)
                {
                    bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;
                    BorderEditorPasteFreezeOverlay.Background = new SolidColorBrush(
                        isLight ? Color.FromArgb(0x66, 0xE2, 0xE8, 0xF0) : Color.FromArgb(0x66, 0x0F, 0x17, 0x2A));
                    if (TxtEditorPasteFreezeStatus != null && !string.IsNullOrEmpty(statusText))
                    {
                        TxtEditorPasteFreezeStatus.Text = statusText;
                    }
                    BorderEditorPasteFreezeOverlay.Visibility = Visibility.Visible;
                }
                if (TxtEditorContent != null)
                {
                    TxtEditorContent.IsEnabled = false;
                    TxtEditorContent.Opacity = 0.55;
                }
            }
            else
            {
                if (BorderEditorPasteFreezeOverlay != null)
                {
                    BorderEditorPasteFreezeOverlay.Visibility = Visibility.Collapsed;
                }
                if (TxtEditorContent != null)
                {
                    TxtEditorContent.IsEnabled = true;
                    TxtEditorContent.Opacity = 1.0;
                    TxtEditorContent.Focus();
                }
            }
        }

        private async void RunPasteFreezeAndPrecountAsync(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                _precountedAutoText = null;
                _precountInProgressText = null;
                return;
            }
            if (_precountedAutoText == text || _precountInProgressText == text) return;

            if (!IsLoaded || !IsVisible)
            {
                if (!IsLoaded)
                {
                    RoutedEventHandler onLoaded = null;
                    onLoaded = (s, e) =>
                    {
                        Loaded -= onLoaded;
                        if (IsVisible)
                        {
                            string cur = (TxtEditorContent != null && !string.IsNullOrWhiteSpace(TxtEditorContent.Text))
                                ? TxtEditorContent.Text
                                : text;
                            RunPasteFreezeAndPrecountAsync(cur);
                        }
                    };
                    Loaded += onLoaded;
                }
                return;
            }

            int gen = ++_pasteFreezeGeneration;
            int countGen = ++_precountGeneration;
            _precountInProgressText = text;
            if (_bgPrecountTimer != null) _bgPrecountTimer.Stop();

            try
            {
                SetEditorFreezeOverlay(true, "Đang phân tích và đếm mục trong văn bản...");

                await Task.Delay(45);

                var sw = System.Diagnostics.Stopwatch.StartNew();
                var res = await Task.Run(() => ComputeAssistantAutoCounts(text));
                sw.Stop();

                // Tùy theo độ dài văn bản: co giãn mượt để thấy rõ trạng thái đóng băng (kể cả sau animation chuyển tab 220ms)
                int minDisplayMs = Math.Min(950, Math.Max(600, text.Length / 35));
                int remainMs = minDisplayMs - (int)sw.ElapsedMilliseconds;
                if (remainMs > 0)
                {
                    await Task.Delay(remainMs);
                }

                // Pre-warm layout của cả GridModalOverlay & BorderModalAssistant một lần ngay trong lúc đang đóng băng để khi bấm mở không bị khựng ~2s
                if (!_hasPrewarmedAssistantModal && GridModalOverlay != null && BorderModalAssistant != null && GridModalOverlay.Visibility == Visibility.Collapsed)
                {
                    _hasPrewarmedAssistantModal = true;
                    try
                    {
                        GridModalOverlay.Opacity = 0;
                        GridModalOverlay.IsHitTestVisible = false;
                        GridModalOverlay.Visibility = Visibility.Visible;
                        BorderModalAssistant.Opacity = 0;
                        BorderModalAssistant.IsHitTestVisible = false;
                        BorderModalAssistant.Visibility = Visibility.Visible;
                        GridModalOverlay.UpdateLayout();
                    }
                    finally
                    {
                        BorderModalAssistant.Visibility = Visibility.Collapsed;
                        BorderModalAssistant.Opacity = 1.0;
                        BorderModalAssistant.IsHitTestVisible = true;
                        GridModalOverlay.Visibility = Visibility.Collapsed;
                        GridModalOverlay.Opacity = 1.0;
                        GridModalOverlay.IsHitTestVisible = true;
                    }
                }

                if (gen != _pasteFreezeGeneration || countGen != _precountGeneration) return;

                string afterText = (TxtEditorContent != null && !string.IsNullOrWhiteSpace(TxtEditorContent.Text))
                    ? TxtEditorContent.Text
                    : (GetAssistantWorkingText() ?? "");
                if (afterText == text)
                {
                    _precountedWiki = res.Item1;
                    _precountedInfo = res.Item2;
                    _precountedTpl = res.Item3;
                    _precountedAuto = res.Item4;
                    if (res.Item5 != null)
                    {
                        _cachedAutoItems = res.Item5;
                        _cachedAutoWorkingText = text;
                    }
                    _precountedAutoText = text;
                    if (!_hasRunAssistantAutoLookup)
                    {
                        ApplyPendingCountsToUi(_precountedWiki, _precountedInfo, _precountedTpl, _precountedAuto);
                    }

                    // Nạp sẵn luôn các thẻ Biên Tập Nhanh ngay trong lúc đang đóng băng để mở bảng không bị khựng
                    if (!_isAutoLookupRunning && _preloadedAutoWorkingText != text)
                    {
                        if (TxtEditorPasteFreezeStatus != null)
                        {
                            TxtEditorPasteFreezeStatus.Text = "Đang nạp sẵn dữ liệu Biên tập nhanh...";
                        }
                        await PreloadAssistantCardsAsync(text, () => gen != _pasteFreezeGeneration || countGen != _precountGeneration);
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error("Assistant", "Error in RunPasteFreezeAndPrecountAsync", ex);
            }
            finally
            {
                if (countGen == _precountGeneration) _precountInProgressText = null;
                if (gen == _pasteFreezeGeneration)
                {
                    SetEditorFreezeOverlay(false);
                }
            }
        }

        private void ScheduleBackgroundAssistantPrecount(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                _precountedAutoText = null;
                _precountInProgressText = null;
                return;
            }
            if (!IsVisible) return;
            if (_precountedAutoText == text || _precountInProgressText == text) return;

            if (_bgPrecountTimer == null)
            {
                _bgPrecountTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
                _bgPrecountTimer.Tick += (s, e) =>
                {
                    _bgPrecountTimer.Stop();
                    if (_isAutoLookupRunning) return;
                    string curText = (TxtEditorContent != null && !string.IsNullOrWhiteSpace(TxtEditorContent.Text))
                        ? TxtEditorContent.Text
                        : (GetAssistantWorkingText() ?? "");
                    if (string.IsNullOrWhiteSpace(curText) || _precountedAutoText == curText || _precountInProgressText == curText) return;
                    PrecountAutoCountsAsync(curText, false);
                };
            }
            _bgPrecountTimer.Stop();
            _bgPrecountTimer.Start();
        }

        private void ApplyPendingCountsToUi(int cntWiki, int cntInfo, int cntTpl, int cntAuto)
        {
            int totalAll = cntWiki + cntInfo + cntTpl + cntAuto;
            if (TxtSectionWikilinkBadge != null) TxtSectionWikilinkBadge.Text = string.Format("{0} mục", cntWiki);
            if (TxtSectionInfoboxBadge != null) TxtSectionInfoboxBadge.Text = string.Format("{0} mục", cntInfo);
            if (TxtSectionTemplateBadge != null) TxtSectionTemplateBadge.Text = string.Format("{0} mục", cntTpl);
            if (TxtSectionAutoBadge != null) TxtSectionAutoBadge.Text = string.Format("{0} mục", cntAuto);

            if (TxtWikilinkNeedInputBadge != null) TxtWikilinkNeedInputBadge.Text = "0 mục";
            if (TxtWikilinkMatchedBadge != null) TxtWikilinkMatchedBadge.Text = "0 mục";
            if (TxtAutoNeedInputBadge != null) TxtAutoNeedInputBadge.Text = "0 mục";
            if (TxtAutoMatchedBadge != null) TxtAutoMatchedBadge.Text = "0 mục";

            SetAutoProgressBarValue(0, animate: false);
            if (TxtAutoProgressPercent != null) TxtAutoProgressPercent.Text = "0%";
            if (TxtAutoProgressSummary != null)
            {
                TxtAutoProgressSummary.Text = string.Format("Tổng: {0} mục", totalAll);
            }
        }

        public void ShowAssistantAutoPendingState()
        {
            _hasRunAssistantAutoLookup = false;
            _preloadedAutoWorkingText = null;

            if (StackWikilinkNeedInput != null) StackWikilinkNeedInput.Children.Clear();
            if (StackWikilinkMatched != null) StackWikilinkMatched.Children.Clear();
            if (StackWikilinkRows != null) StackWikilinkRows.Children.Clear();
            if (StackInfoboxNeedInput != null) StackInfoboxNeedInput.Children.Clear();
            if (StackInfoboxMatched != null) StackInfoboxMatched.Children.Clear();
            if (StackInfoboxRows != null) StackInfoboxRows.Children.Clear();
            if (StackTemplateNeedInput != null) StackTemplateNeedInput.Children.Clear();
            if (StackTemplateMatched != null) StackTemplateMatched.Children.Clear();
            if (StackTemplateRows != null) StackTemplateRows.Children.Clear();
            if (StackAutoNeedInput != null) StackAutoNeedInput.Children.Clear();
            if (StackAutoMatched != null) StackAutoMatched.Children.Clear();
            if (StackAutoRows != null) StackAutoRows.Children.Clear();

            // 1. Thu gọn cả 4 khối lớn và khóa mũi tên (ẩn mũi tên khi chưa quét)
            if (ExpanderSectionWikilink != null) { ExpanderSectionWikilink.IsExpanded = false; ExpanderSectionWikilink.Tag = "locked"; ExpanderSectionWikilink.ToolTip = null; }
            if (ExpanderSectionInfobox != null) { ExpanderSectionInfobox.IsExpanded = false; ExpanderSectionInfobox.Tag = "locked"; ExpanderSectionInfobox.ToolTip = null; }
            if (ExpanderSectionTemplate != null) { ExpanderSectionTemplate.IsExpanded = false; ExpanderSectionTemplate.Tag = "locked"; ExpanderSectionTemplate.ToolTip = null; }
            if (ExpanderSectionAutoTerms != null) { ExpanderSectionAutoTerms.IsExpanded = false; ExpanderSectionAutoTerms.Tag = "locked"; ExpanderSectionAutoTerms.ToolTip = null; }

            // 2. Ẩn hoàn toàn các thanh phân loại (Chưa chạy tra cứu thì tuyệt đối không hiển thị Cần nhập tay hay Đã khớp CSDL)
            if (GroupWikilinkNeedInput != null) GroupWikilinkNeedInput.Visibility = Visibility.Collapsed;
            if (GroupWikilinkMatched != null) GroupWikilinkMatched.Visibility = Visibility.Collapsed;
            if (GroupInfoboxNeedInput != null) GroupInfoboxNeedInput.Visibility = Visibility.Collapsed;
            if (GroupInfoboxMatched != null) GroupInfoboxMatched.Visibility = Visibility.Collapsed;
            if (GroupTemplateNeedInput != null) GroupTemplateNeedInput.Visibility = Visibility.Collapsed;
            if (GroupTemplateMatched != null) GroupTemplateMatched.Visibility = Visibility.Collapsed;
            if (GroupAutoNeedInput != null) GroupAutoNeedInput.Visibility = Visibility.Collapsed;
            if (GroupAutoMatched != null) GroupAutoMatched.Visibility = Visibility.Collapsed;
            if (TxtInfoboxNeedInputBadge != null) TxtInfoboxNeedInputBadge.Text = "0 mục";
            if (TxtInfoboxMatchedBadge != null) TxtInfoboxMatchedBadge.Text = "0 mục";
            if (TxtSectionInfoboxBadge != null) TxtSectionInfoboxBadge.Text = "0 mục";

            string text = (TxtEditorContent != null && !string.IsNullOrWhiteSpace(TxtEditorContent.Text))
                ? TxtEditorContent.Text
                : (GetAssistantWorkingText() ?? "");

            if (BtnTierAutoLookupAll != null)
            {
                BtnTierAutoLookupAll.IsEnabled = true;
                BtnTierAutoLookupAll.Opacity = 1.0;
            }
            if (TxtTierAutoLookupAll != null)
            {
                TxtTierAutoLookupAll.Text = "Tra cứu";
                TxtTierAutoLookupAll.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
            }

            if (!string.IsNullOrWhiteSpace(text) && _precountedAutoText != text)
            {
                ApplyPendingCountsToUi(0, 0, 0, 0);
                PrecountAutoCountsAsync(text, true);
                return;
            }

            int w = string.IsNullOrWhiteSpace(text) ? 0 : _precountedWiki;
            int inf = string.IsNullOrWhiteSpace(text) ? 0 : _precountedInfo;
            int tpl = string.IsNullOrWhiteSpace(text) ? 0 : _precountedTpl;
            int au = string.IsNullOrWhiteSpace(text) ? 0 : _precountedAuto;
            ApplyPendingCountsToUi(w, inf, tpl, au);
        }

        private void SetAssistantToolbarPrecountBusy(bool isBusy)
        {
            if (BtnAssistant != null)
            {
                BtnAssistant.IsEnabled = !isBusy;
                BtnAssistant.Opacity = isBusy ? 0.55 : 1.0;
                BtnAssistant.ToolTip = isBusy
                    ? "Đang phân tích và nạp sẵn dữ liệu Biên tập nhanh..."
                    : "Mở Bảng phụ Trợ lý Biên tập & Dịch thuật AI";
            }
        }

        private async void PrecountAutoCountsAsync(string targetText, bool applyPendingUi)
        {
            int countGen = ++_precountGeneration;
            _precountInProgressText = targetText;
            try
            {
                var res = await Task.Run(() => ComputeAssistantAutoCounts(targetText));
                if (countGen != _precountGeneration) return;
                string afterText = (TxtEditorContent != null && !string.IsNullOrWhiteSpace(TxtEditorContent.Text))
                    ? TxtEditorContent.Text
                    : (GetAssistantWorkingText() ?? "");
                if (afterText != targetText) return;
                _precountedWiki = res.Item1;
                _precountedInfo = res.Item2;
                _precountedTpl = res.Item3;
                _precountedAuto = res.Item4;
                if (res.Item5 != null)
                {
                    _cachedAutoItems = res.Item5;
                    _cachedAutoWorkingText = targetText;
                }
                _precountedAutoText = targetText;
                if (applyPendingUi && !_hasRunAssistantAutoLookup)
                {
                    ApplyPendingCountsToUi(_precountedWiki, _precountedInfo, _precountedTpl, _precountedAuto);
                }

                // Gộp nạp sẵn thẻ khi đã từng tra cứu (vd lúc khởi động lại phiên) để mở bảng không bị khựng
                if (_hasRunAssistantAutoLookup && !_isAutoLookupRunning && _preloadedAutoWorkingText != targetText)
                {
                    await PreloadAssistantCardsAsync(targetText, () => countGen != _precountGeneration);
                }
            }
            catch { }
            finally
            {
                if (countGen == _precountGeneration)
                {
                    _precountInProgressText = null;
                }
            }
        }

        private async Task PreloadAssistantCardsAsync(string targetText, Func<bool> isCancelled)
        {
            _isPreloadingAutoCards = true;
            try
            {
                await LoadAssistantWikilinksAsync();
                await Task.Yield();
                if (isCancelled != null && isCancelled()) return;
                await LoadAssistantInfoboxAsync();
                await Task.Yield();
                if (isCancelled != null && isCancelled()) return;
                await LoadAssistantTemplateAsync();
                await Task.Yield();
                if (isCancelled != null && isCancelled()) return;
                await LoadAssistantAutoAsync();
                if (isCancelled != null && isCancelled()) return;
                if (_hasRunAssistantAutoLookup)
                {
                    ExpandAllAssistantResultContainers();
                    UpdateAutoProgressState();
                    UpdateWikilinkProgressState();
                }
                else
                {
                    ApplyPendingCountsToUi(_precountedWiki, _precountedInfo, _precountedTpl, _precountedAuto);
                }
                _preloadedAutoWorkingText = targetText;
                _assistantTabLoadedText["auto"] = targetText;
                _assistantTabLoadedText["wikilink"] = targetText;
                _assistantTabLoadedText["infobox"] = targetText;
                _assistantTabLoadedText["template"] = targetText;
            }
            finally
            {
                _isPreloadingAutoCards = false;
            }
        }

        private void AssistantAutoSection_Expanded(object sender, RoutedEventArgs e)
        {
            if (!_hasRunAssistantAutoLookup)
            {
                var exp = sender as Expander;
                if (exp != null)
                {
                    exp.IsExpanded = false;
                }
            }
        }

        // ==================== 7. AUTO TAB ====================
        private static SolidColorBrush CreateFrozenBrush(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }

        private static readonly SolidColorBrush _brushAutoRowBorderDark = CreateFrozenBrush("#2d2d2d");
        private static readonly SolidColorBrush _brushAutoRowBorderLight = CreateFrozenBrush("#e2e8f0");
        private static readonly SolidColorBrush _brushAutoLineBadgeBgDark = CreateFrozenBrush("#202225");
        private static readonly SolidColorBrush _brushAutoLineBadgeBgLight = CreateFrozenBrush("#eff6ff");
        private static readonly SolidColorBrush _brushAutoLineBadgeBorderDark = CreateFrozenBrush("#2d3142");
        private static readonly SolidColorBrush _brushAutoLineBadgeBorderLight = CreateFrozenBrush("#bfdbfe");
        private static readonly SolidColorBrush _brushAutoLineBadgeFgDark = CreateFrozenBrush("#60a5fa");
        private static readonly SolidColorBrush _brushAutoLineBadgeFgLight = CreateFrozenBrush("#0284c7");
        private static readonly SolidColorBrush _brushAutoTypeBadgeBgDark = CreateFrozenBrush("#25252a");
        private static readonly SolidColorBrush _brushAutoTypeBadgeBgLight = CreateFrozenBrush("#f1f5f9");
        private static readonly SolidColorBrush _brushAutoTextBgDark = CreateFrozenBrush("#18181c");
        private static readonly SolidColorBrush _brushAutoTextBgLight = CreateFrozenBrush("#f8fafc");
        private static readonly SolidColorBrush _brushAutoTextBorderDark = CreateFrozenBrush("#2d2d30");
        private static readonly SolidColorBrush _brushAutoTextBorderLight = CreateFrozenBrush("#cbd5e1");
        private static readonly SolidColorBrush _brushAutoTextFgDark = CreateFrozenBrush("#ffffff");
        private static readonly SolidColorBrush _brushAutoTextFgLight = CreateFrozenBrush("#0f172a");
        private static readonly SolidColorBrush _brushAutoAppliedGreen = CreateFrozenBrush("#16a34a");

        private static readonly Dictionary<string, SolidColorBrush> _autoBadgeBrushCache = new Dictionary<string, SolidColorBrush>(StringComparer.OrdinalIgnoreCase);

        private static SolidColorBrush GetCachedAutoBadgeBrush(string hex)
        {
            if (string.IsNullOrEmpty(hex)) hex = "#a78bfa";
            SolidColorBrush b;
            if (!_autoBadgeBrushCache.TryGetValue(hex, out b))
            {
                try
                {
                    b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
                    b.Freeze();
                }
                catch
                {
                    b = _brushAutoLineBadgeFgDark;
                }
                _autoBadgeBrushCache[hex] = b;
            }
            return b;
        }

        private class AutoRowData
        {
            public int LineNum;
            public string OriginalContent;
            public string Translated;
            public bool IsApplied;
            public Backend.AssistantRule MatchedRule;
            public string Badge;
            public string Color;
            public string TablePrefix;
            public string TableSuffix;
        }

        private int _autoLoadGeneration = 0;

        private string _cachedAutoWorkingText = null;
        private List<AutoRowData> _cachedAutoItems = null;

        private List<AutoRowData> GetOrExtractAutoRows(string text)
        {
            if (text == null) text = "";

            // Nếu text không đổi và cache đã có dữ liệu thì mới dùng lại
            if (_cachedAutoItems != null && _cachedAutoWorkingText == text)
            {
                foreach (var item in _cachedAutoItems)
                {
                    item.IsApplied = _assistantAppliedAutoLines != null && _assistantAppliedAutoLines.Contains(item.LineNum);
                    if (_assistantAutoDrafts != null && _assistantAutoDrafts.ContainsKey(item.LineNum))
                    {
                        item.Translated = _assistantAutoDrafts[item.LineNum];
                    }
                }
                return _cachedAutoItems;
            }

            var items = new List<AutoRowData>();
            string[] lines = text.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
            var tracker = new Backend.TemplateTracker();

            for (int i = 0; i < lines.Length; i++)
            {
                int lineNum = i + 1;
                string line = lines[i];
                string tr = line.Trim();
                if (string.IsNullOrEmpty(tr)) continue;

                string extractedContent;
                Backend.AssistantRule matchedRule;
                if (Backend.AssistantRuleService.Instance.MatchLine(line, out extractedContent, out matchedRule, tracker.CurrentTemplate))
                {
                    // Tự động lọc bỏ thẻ <section ... /> và <ref ...>...</ref> / <ref ... /> khỏi nội dung hiển thị ở Tab Tự động
                    if (!string.IsNullOrEmpty(extractedContent))
                    {
                        extractedContent = Regex.Replace(extractedContent, @"<section\b[^>]*/>\s*", "", RegexOptions.IgnoreCase);
                        extractedContent = Regex.Replace(extractedContent, @"<ref(?:\s+[^>]*)?>.*?</ref>|<ref(?:\s+[^>]*)?\s*/>", "", RegexOptions.IgnoreCase).Trim();
                    }
                    if (string.IsNullOrWhiteSpace(extractedContent))
                    {
                        tracker.TrackLine(line);
                        continue;
                    }

                    bool isApplied = _assistantAppliedAutoLines != null && _assistantAppliedAutoLines.Contains(lineNum);
                    if (_assistantAutoOriginals != null && (!isApplied || !_assistantAutoOriginals.ContainsKey(lineNum)))
                    {
                        _assistantAutoOriginals[lineNum] = extractedContent;
                    }
                    string originalContent = (_assistantAutoOriginals != null && _assistantAutoOriginals.ContainsKey(lineNum)) 
                        ? _assistantAutoOriginals[lineNum] 
                        : extractedContent;
                    string translated = "";
                    if (_assistantAutoDrafts != null && _assistantAutoDrafts.ContainsKey(lineNum))
                    {
                        translated = _assistantAutoDrafts[lineNum];
                    }

                    string badge = matchedRule.Badge ?? "📖 Văn bản";
                    string color = matchedRule.BadgeColor ?? "#a78bfa";

                    items.Add(new AutoRowData
                    {
                        LineNum = lineNum,
                        OriginalContent = originalContent,
                        Translated = translated,
                        IsApplied = isApplied,
                        MatchedRule = matchedRule,
                        Badge = badge,
                        Color = color
                    });
                }
                tracker.TrackLine(line);
            }

            // Gộp các ô bảng / cột bảng ({| ... |}) vào Tab Tự động
            var tableItems = ExtractLeftoverLines(text, includeTables: true, tablesOnly: true);
            if (tableItems != null && tableItems.Count > 0)
            {
                var existingLineNums = new HashSet<int>();
                foreach (var it in items) existingLineNums.Add(it.LineNum);

                foreach (var ti in tableItems)
                {
                    if (existingLineNums.Contains(ti.LineNum)) continue;
                    if (_assistantAutoOriginals != null && !_assistantAutoOriginals.ContainsKey(ti.LineNum))
                    {
                        _assistantAutoOriginals[ti.LineNum] = ti.OriginalText;
                    }
                    string origContent = (_assistantAutoOriginals != null && _assistantAutoOriginals.ContainsKey(ti.LineNum))
                        ? _assistantAutoOriginals[ti.LineNum]
                        : ti.OriginalText;
                    bool isApplied = _assistantAppliedAutoLines != null && _assistantAppliedAutoLines.Contains(ti.LineNum);
                    string translated = (_assistantAutoDrafts != null && _assistantAutoDrafts.ContainsKey(ti.LineNum))
                        ? _assistantAutoDrafts[ti.LineNum]
                        : "";

                    items.Add(new AutoRowData
                    {
                        LineNum = ti.LineNum,
                        OriginalContent = origContent,
                        Translated = translated,
                        IsApplied = isApplied,
                        MatchedRule = new Backend.AssistantRule { Id = "rule_table_cell", Name = ti.Category, RuleType = "TableCell" },
                        Badge = ti.Category,
                        Color = "#38bdf8",
                        TablePrefix = ti.Prefix ?? "",
                        TableSuffix = ti.Suffix ?? ""
                    });
                }
                items.Sort((a, b) => a.LineNum.CompareTo(b.LineNum));
            }

            _cachedAutoWorkingText = text;
            _cachedAutoItems = items;
            return items;
        }

        private void BtnToggleAutoNeedInput_Click(object sender, MouseButtonEventArgs e)
        {
            if (ContainerAutoNeedInput == null) return;
            bool isVisible = ContainerAutoNeedInput.Visibility == Visibility.Visible;
            ContainerAutoNeedInput.Visibility = isVisible ? Visibility.Collapsed : Visibility.Visible;
            if (BtnToggleAutoNeedInput != null)
            {
                BtnToggleAutoNeedInput.Text = isVisible ? "[Hiện]" : "[Ẩn]";
            }
        }

        private void BtnToggleAutoMatched_Click(object sender, MouseButtonEventArgs e)
        {
            if (ContainerAutoMatched == null) return;
            bool isVisible = ContainerAutoMatched.Visibility == Visibility.Visible;
            ContainerAutoMatched.Visibility = isVisible ? Visibility.Collapsed : Visibility.Visible;
            if (BtnToggleAutoMatched != null)
            {
                BtnToggleAutoMatched.Text = isVisible ? "[Hiện]" : "[Ẩn]";
            }
        }

        // ==================== 7. AUTO TAB ====================
        private void LoadAssistantAuto()
        {
            var t = LoadAssistantAutoAsync();
        }

        private async Task LoadAssistantAutoAsync()
        {
            if (StackAutoRows == null) return;
            _autoLoadGeneration++;
            int currentGen = _autoLoadGeneration;

            // 1. ƯU TIÊN LẤY TRỰC TIẾP TỪ Ô SOẠN THẢO (NƠI VỪA ĐƯỢC DÁN VĂN BẢN VÀO)
            string text = (TxtEditorContent != null && !string.IsNullOrWhiteSpace(TxtEditorContent.Text))
                ? TxtEditorContent.Text
                : (GetAssistantWorkingText() ?? "");

            // Nếu nội dung bài viết không đổi và danh sách dòng đã được dựng sẵn, giữ nguyên không cần render lại!
            int renderedCount = (StackAutoNeedInput != null ? StackAutoNeedInput.Children.Count : 0) + (StackAutoMatched != null ? StackAutoMatched.Children.Count : 0) + (StackAutoRows != null ? StackAutoRows.Children.Count : 0);
            if (_cachedAutoItems != null && _cachedAutoWorkingText == text && renderedCount > 0)
            {
                UpdateAutoSelectAllState();
                return;
            }

            if (StackAutoNeedInput != null) StackAutoNeedInput.Children.Clear();
            if (StackAutoMatched != null) StackAutoMatched.Children.Clear();
            if (StackAutoRows != null) StackAutoRows.Children.Clear();

            if (GroupAutoNeedInput != null) GroupAutoNeedInput.Visibility = Visibility.Visible;
            if (GroupAutoMatched != null) GroupAutoMatched.Visibility = Visibility.Visible;
            if (ContainerAutoNeedInput != null) ContainerAutoNeedInput.Visibility = Visibility.Collapsed;
            if (BtnToggleAutoNeedInput != null) BtnToggleAutoNeedInput.Text = "[Hiện]";
            if (ContainerAutoMatched != null) ContainerAutoMatched.Visibility = Visibility.Collapsed;
            if (BtnToggleAutoMatched != null) BtnToggleAutoMatched.Text = "[Hiện]";
            if (StackAutoRows != null) StackAutoRows.Visibility = Visibility.Collapsed;
            SetAutoTranslateBtnState(false);

            var items = GetOrExtractAutoRows(text);
            int totalDetected = items.Count;

            if (TxtAutoStatus != null)
            {
                if (totalDetected > 0)
                    TxtAutoStatus.Text = string.Format("Phát hiện {0} mục văn bản / hội thoại theo bộ quy tắc trong bài viết", totalDetected);
                else
                    TxtAutoStatus.Text = "Chưa tìm thấy dòng hội thoại, tiêu đề hoặc nội dung khớp với quy tắc nào.";
            }

            if (totalDetected == 0)
            {
                StackAutoRows.Children.Add(CreateAssistantEmptyNotice("Chưa tìm thấy dòng hội thoại, tiêu đề hoặc nội dung khớp với quy tắc nào. Bạn có thể thêm quy tắc trong Cài Đặt > Dịch Tự Động."));
                UpdateAutoSelectAllState();
                return;
            }

            // Cache styles & typography metrics once for the whole render
            Style chkStyle = TryFindResource("ModernCardCheckBox") as Style;
            double fontSize = GetSelectedAssistantFontSize();
            FontFamily fontFamily = GetSelectedAssistantFontFamily();

            if (ChkAutoSelectAll != null)
            {
                ChkAutoSelectAll.IsChecked = true;
            }

            int batchSize = 500;
            int initialCount = Math.Min(1000, totalDetected);

            if (_isAutoLookupRunning || _isPreloadingAutoCards)
            {
                int yieldBatch = _isAutoLookupRunning ? 100 : (_isPreloadingAutoCards ? 5 : 15);
                for (int i = 0; i < items.Count; i++)
                {
                    if (!_isAutoLookupRunning && !_isPreloadingAutoCards) break;
                    RenderAutoRowItem(items[i], chkStyle, fontSize, fontFamily);
                    if ((i + 1) % yieldBatch == 0)
                    {
                        await Task.Delay(1);
                    }
                }
                UpdateAutoSelectAllState();
            }
            else if (totalDetected <= initialCount)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    RenderAutoRowItem(items[i], chkStyle, fontSize, fontFamily);
                }
                UpdateAutoSelectAllState();
            }
            else
            {
                for (int k = 0; k < initialCount; k++)
                {
                    RenderAutoRowItem(items[k], chkStyle, fontSize, fontFamily);
                }
                // Render remaining rows in progressive background chunks
                RenderRemainingAutoRowsChunked(items, initialCount, batchSize, currentGen, chkStyle, fontSize, fontFamily);
            }
        }

        private void RenderRemainingAutoRowsChunked(List<AutoRowData> items, int startIndex, int batchSize, int gen, Style chkStyle, double fontSize, FontFamily fontFamily)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                if (gen != _autoLoadGeneration || StackAutoRows == null) return;

                int endIndex = Math.Min(startIndex + batchSize, items.Count);
                for (int i = startIndex; i < endIndex; i++)
                {
                    RenderAutoRowItem(items[i], chkStyle, fontSize, fontFamily);
                }

                if (endIndex < items.Count)
                {
                    RenderRemainingAutoRowsChunked(items, endIndex, batchSize, gen, chkStyle, fontSize, fontFamily);
                }
                else
                {
                    // Chỉ cập nhật trạng thái chọn tất cả 1 lần duy nhất khi toàn bộ các dòng đã tải xong!
                    UpdateAutoSelectAllState();
                }
            }));
        }

        private IEnumerable<Border> GetAllAutoRowBorders()
        {
            if (StackAutoNeedInput != null)
            {
                foreach (UIElement child in StackAutoNeedInput.Children)
                {
                    var b = child as Border;
                    if (b != null) yield return b;
                }
            }
            if (StackAutoMatched != null)
            {
                foreach (UIElement child in StackAutoMatched.Children)
                {
                    var b = child as Border;
                    if (b != null) yield return b;
                }
            }
            if (StackAutoRows != null)
            {
                foreach (UIElement child in StackAutoRows.Children)
                {
                    var b = child as Border;
                    if (b != null) yield return b;
                }
            }
        }

        private int _lookupBaseStep = 0;
        private int _lookupTotalSteps = 0;
        private int _lookupTotalMatched = 0;

        private double _lastAutoProgressTarget = 0;

        public void SetAutoProgressBarValue(double targetPercent, bool animate = true)
        {
            if (PbAutoProgress == null) return;
            double clamped = Math.Max(0.0, Math.Min(100.0, targetPercent));
            if (!animate || clamped <= 0.0)
            {
                PbAutoProgress.BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty, null);
                PbAutoProgress.Value = clamped;
                _lastAutoProgressTarget = clamped;
                return;
            }
            if (Math.Abs(clamped - _lastAutoProgressTarget) < 0.05) return;
            _lastAutoProgressTarget = clamped;
            var anim = new System.Windows.Media.Animation.DoubleAnimation(clamped, TimeSpan.FromMilliseconds(160))
            {
                EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
            };
            PbAutoProgress.BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty, anim);
        }

        public void UpdateLookupRunningProgress(int currentStep, int totalSteps, string stageName, int matchedSoFar)
        {
            if (Dispatcher != null && !Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(() => UpdateLookupRunningProgress(currentStep, totalSteps, stageName, matchedSoFar)));
                return;
            }

            double percent = totalSteps > 0 ? Math.Min(100.0, currentStep * 100.0 / totalSteps) : 100.0;
            SetAutoProgressBarValue(percent, animate: true);
            if (TxtAutoProgressPercent != null) TxtAutoProgressPercent.Text = string.Format("{0:0.#}%", percent);

            if (stageName == "Hoàn tất" || (totalSteps > 0 && currentStep >= totalSteps))
            {
                if (TxtAutoProgressSummary != null)
                {
                    TxtAutoProgressSummary.Text = string.Format("✓ Đã hoàn tất tra cứu: {0}/{1} mục (Đã khớp: {2})", currentStep, totalSteps, matchedSoFar);
                }
                return;
            }

            if (stageName == "Bắt đầu")
            {
                if (TxtAutoProgressSummary != null)
                {
                    TxtAutoProgressSummary.Text = string.Format("Bắt đầu tra cứu CSDL: {0}/{1} mục", currentStep, totalSteps);
                }
                return;
            }

            if (TxtAutoProgressSummary != null)
            {
                TxtAutoProgressSummary.Text = string.Format("Đang tra cứu {0}: {1}/{2} mục (Đã khớp: {3})", stageName, currentStep, totalSteps, matchedSoFar);
            }
        }

        public void UpdateAutoProgressState()
        {
            ScheduleAssistantDraftsAutoSave();
            if (_isPreloadingAutoCards || (!_hasRunAssistantAutoLookup && !_isAutoLookupRunning)) return;

            if (Dispatcher != null && !Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(UpdateAutoProgressState));
                return;
            }

            // 1. Mẫu văn bản (Auto terms) - đếm O(1) qua Children.Count
            int autoNeedInput = StackAutoNeedInput != null ? StackAutoNeedInput.Children.Count : 0;
            int autoMatched = StackAutoMatched != null ? StackAutoMatched.Children.Count : 0;
            int autoTotal = autoNeedInput + autoMatched;
            if (autoTotal == 0 && StackAutoRows != null && StackAutoRows.Children.Count > 0)
            {
                autoTotal = StackAutoRows.Children.Count;
            }

            if (TxtAutoNeedInputBadge != null) TxtAutoNeedInputBadge.Text = string.Format("{0} mục", autoNeedInput);
            if (TxtAutoMatchedBadge != null) TxtAutoMatchedBadge.Text = string.Format("{0} mục", autoMatched);
            if (TxtSectionAutoBadge != null) TxtSectionAutoBadge.Text = string.Format("{0} mục", autoTotal);

            if (!_isAutoLookupRunning)
            {
                if (GroupAutoNeedInput != null) GroupAutoNeedInput.Visibility = autoNeedInput > 0 ? Visibility.Visible : Visibility.Collapsed;
                if (GroupAutoMatched != null) GroupAutoMatched.Visibility = autoMatched > 0 ? Visibility.Visible : Visibility.Collapsed;
            }

            // 2. Wikilinks - đếm O(1) qua Children.Count
            int wikiNeedInput = StackWikilinkNeedInput != null ? StackWikilinkNeedInput.Children.Count : 0;
            int wikiMatched = StackWikilinkMatched != null ? StackWikilinkMatched.Children.Count : 0;
            int wikiTotal = wikiNeedInput + wikiMatched;
            if (wikiTotal == 0 && StackWikilinkRows != null && StackWikilinkRows.Children.Count > 0)
            {
                wikiTotal = StackWikilinkRows.Children.Count;
            }

            if (TxtWikilinkNeedInputBadge != null) TxtWikilinkNeedInputBadge.Text = string.Format("{0} mục", wikiNeedInput);
            if (TxtWikilinkMatchedBadge != null) TxtWikilinkMatchedBadge.Text = string.Format("{0} mục", wikiMatched);
            if (TxtSectionWikilinkBadge != null) TxtSectionWikilinkBadge.Text = string.Format("{0} mục", wikiTotal);

            if (!_isAutoLookupRunning)
            {
                if (GroupWikilinkNeedInput != null) GroupWikilinkNeedInput.Visibility = wikiNeedInput > 0 ? Visibility.Visible : Visibility.Collapsed;
                if (GroupWikilinkMatched != null) GroupWikilinkMatched.Visibility = wikiMatched > 0 ? Visibility.Visible : Visibility.Collapsed;
            }

            // 3. Infobox & 4. Templates
            int infoNeedInput = StackInfoboxNeedInput != null ? StackInfoboxNeedInput.Children.Count : 0;
            int infoMatched = StackInfoboxMatched != null ? StackInfoboxMatched.Children.Count : 0;
            int infoTotal = infoNeedInput + infoMatched;
            if (infoTotal == 0 && StackInfoboxRows != null && StackInfoboxRows.Children.Count > 0)
            {
                infoTotal = StackInfoboxRows.Children.Count;
            }
            if (TxtInfoboxNeedInputBadge != null) TxtInfoboxNeedInputBadge.Text = string.Format("{0} mục", infoNeedInput);
            if (TxtInfoboxMatchedBadge != null) TxtInfoboxMatchedBadge.Text = string.Format("{0} mục", infoMatched);
            if (TxtSectionInfoboxBadge != null) TxtSectionInfoboxBadge.Text = string.Format("{0} mục", infoTotal);

            int templateNeedInput = StackTemplateNeedInput != null ? StackTemplateNeedInput.Children.Count : 0;
            int templateMatched = StackTemplateMatched != null ? StackTemplateMatched.Children.Count : 0;
            int templateTotal = templateNeedInput + templateMatched;
            if (templateTotal == 0 && StackTemplateRows != null && StackTemplateRows.Children.Count > 0)
            {
                templateTotal = StackTemplateRows.Children.Count;
            }
            if (TxtTemplateNeedInputBadge != null) TxtTemplateNeedInputBadge.Text = string.Format("{0} mục", templateNeedInput);
            if (TxtTemplateMatchedBadge != null) TxtTemplateMatchedBadge.Text = string.Format("{0} mục", templateMatched);
            if (TxtSectionTemplateBadge != null) TxtSectionTemplateBadge.Text = string.Format("{0} mục", templateTotal);

            if (!_isAutoLookupRunning)
            {
                if (GroupInfoboxNeedInput != null) GroupInfoboxNeedInput.Visibility = infoNeedInput > 0 ? Visibility.Visible : Visibility.Collapsed;
                if (GroupInfoboxMatched != null) GroupInfoboxMatched.Visibility = infoMatched > 0 ? Visibility.Visible : Visibility.Collapsed;
                if (GroupTemplateNeedInput != null) GroupTemplateNeedInput.Visibility = templateNeedInput > 0 ? Visibility.Visible : Visibility.Collapsed;
                if (GroupTemplateMatched != null) GroupTemplateMatched.Visibility = templateMatched > 0 ? Visibility.Visible : Visibility.Collapsed;
            }

            // TỔNG TIẾN ĐỘ CHUNG TOÀN DIỆN (Live update theo số ô đã có chữ)
            int total = autoTotal + wikiTotal + infoTotal + templateTotal;
            int matched = autoMatched + wikiMatched + infoMatched + templateMatched;
            int needInput = autoNeedInput + wikiNeedInput + infoNeedInput + templateNeedInput;

            if (!_isAutoLookupRunning && _hasRunAssistantAutoLookup)
            {
                int liveMatched = 0;
                foreach (var p in new[] { StackAutoNeedInput, StackAutoMatched })
                {
                    if (p == null) continue;
                    foreach (UIElement el in p.Children)
                    {
                        var b = el as Border;
                        var m = b != null ? b.Tag as AssistantAutoRowMeta : null;
                        if (m != null && m.ViBox != null && !string.IsNullOrWhiteSpace(m.ViBox.Text)) liveMatched++;
                    }
                }
                foreach (var p in new[] { StackInfoboxNeedInput, StackInfoboxMatched })
                {
                    if (p == null) continue;
                    foreach (UIElement el in p.Children)
                    {
                        var b = el as Border;
                        var d = b != null ? b.Tag as AssistantInfoboxCardData : null;
                        if (d != null && d.ViBox != null && !string.IsNullOrWhiteSpace(d.ViBox.Text)) liveMatched++;
                    }
                }
                foreach (var p in new[] { StackTemplateNeedInput, StackTemplateMatched })
                {
                    if (p == null) continue;
                    foreach (UIElement el in p.Children)
                    {
                        var b = el as Border;
                        var rd = b != null ? b.Tag as AssistantTemplateRowData : null;
                        if (rd != null && rd.HasAnyFilledValue()) liveMatched++;
                    }
                }
                foreach (var p in new[] { StackWikilinkNeedInput, StackWikilinkMatched })
                {
                    if (p == null) continue;
                    foreach (UIElement el in p.Children)
                    {
                        var b = el as Border;
                        var g = b != null ? b.Child as Grid : null;
                        if (g == null) continue;
                        bool filled = false;
                        foreach (UIElement gc in g.Children)
                        {
                            if (Grid.GetColumn(gc) == 3 && gc is StackPanel)
                            {
                                var sp = (StackPanel)gc;
                                foreach (UIElement spChild in sp.Children)
                                {
                                    var ib = spChild as Border;
                                    var ig = ib != null ? ib.Child as Grid : null;
                                    if (ig == null) continue;
                                    foreach (UIElement igc in ig.Children)
                                    {
                                        var tb = igc as TextBox;
                                        if (tb != null && !string.IsNullOrWhiteSpace(tb.Text)) { filled = true; break; }
                                    }
                                    if (filled) break;
                                }
                                if (filled) break;
                            }
                        }
                        if (filled) liveMatched++;
                    }
                }
                matched = Math.Min(total, liveMatched);
                needInput = Math.Max(0, total - matched);
            }

            double matchRate = total > 0 ? Math.Min(100.0, matched * 100.0 / total) : 0;

            if (!_isAutoLookupRunning)
            {
                // Khi đã tra cứu xong, giữ thanh tiến độ ở 100% (đã quét xong toàn bộ), không giật tụt ngược về tỷ lệ khớp
                double barPercent = _hasRunAssistantAutoLookup ? (total > 0 ? 100.0 : 0.0) : matchRate;
                SetAutoProgressBarValue(barPercent, animate: true);
                if (TxtAutoProgressPercent != null) TxtAutoProgressPercent.Text = string.Format("{0:0.#}%", barPercent);
                if (TxtAutoProgressSummary != null)
                {
                    if (_hasRunAssistantAutoLookup)
                    {
                        TxtAutoProgressSummary.Text = string.Format("✓ Đã khớp: {1} • Cần nhập: {3} • {2:0.#}%", total, matched, matchRate, needInput);
                    }
                    else
                    {
                        TxtAutoProgressSummary.Text = string.Format("Tổng: {0} mục (Đã khớp: {1} • Còn lại: {2})", total, matched, needInput);
                    }
                }
            }
        }

        private void RenderAutoRowItem(AutoRowData data, Style chkStyle, double fontSize, FontFamily fontFamily)
        {
            CheckBox chk;
            TextBox txtVi;
            Border viContainer;
            var row = CreateAssistantAutoRow(data.LineNum, data.Badge, data.Color, data.OriginalContent, data.Translated, chkStyle, fontSize, fontFamily, out chk, out txtVi, out viContainer, isCompact: true);

            if (data.IsApplied)
            {
                if (chk != null) chk.IsChecked = false;
                row.Opacity = 0.55;
                if (viContainer != null)
                {
                    viContainer.BorderBrush = _brushAutoAppliedGreen;
                }
            }

            if (txtVi != null)
            {
                txtVi.TextChanged += (s, ev) =>
                {
                    if (_isAutoLookupRunning) return;
                    UpdateAutoProgressState();
                };
            }

            row.Tag = new AssistantAutoRowMeta
            {
                LineNum = data.LineNum,
                ExtractedContent = data.OriginalContent,
                MatchedRule = data.MatchedRule,
                CheckBox = chk,
                ViBox = txtVi,
                ViContainer = viContainer,
                TablePrefix = data.TablePrefix,
                TableSuffix = data.TableSuffix
            };

            if (string.IsNullOrWhiteSpace(data.Translated))
            {
                if (StackAutoNeedInput != null) StackAutoNeedInput.Children.Add(row);
                else if (StackAutoRows != null) StackAutoRows.Children.Add(row);
            }
            else
            {
                if (StackAutoMatched != null) StackAutoMatched.Children.Add(row);
                else if (StackAutoRows != null) StackAutoRows.Children.Add(row);
            }
            UpdateAutoProgressState();
        }

        public void ApplyAutoFilter(bool onlyUntranslated)
        {
            int hiddenCount = 0;
            int visibleCount = 0;

            foreach (var border in GetAllAutoRowBorders())
            {
                if (border == null) continue;
                var meta = border.Tag as AssistantAutoRowMeta;
                if (meta == null || meta.ViBox == null) continue;

                if (onlyUntranslated)
                {
                    // Liệt kê dòng KHÔNG dịch tự động được (ô bản dịch tiếng Việt đang trống)
                    bool isUntranslated = string.IsNullOrWhiteSpace(meta.ViBox.Text);
                    border.Visibility = isUntranslated ? Visibility.Visible : Visibility.Collapsed;
                    if (isUntranslated)
                    {
                        visibleCount++;
                    }
                    else
                    {
                        hiddenCount++;
                    }
                }
                else
                {
                    border.Visibility = Visibility.Visible;
                    visibleCount++;
                }
            }

            UpdateAutoSelectAllState();

            if (TxtAutoStatus != null)
            {
                if (onlyUntranslated && hiddenCount > 0)
                {
                    TxtAutoStatus.Text = string.Format("Đang hiện {0} dòng không dịch được tự động (đã ẩn {1} dòng có sẵn bản dịch)", visibleCount, hiddenCount);
                }
                else if (visibleCount > 0)
                {
                    TxtAutoStatus.Text = string.Format("Hiển thị {0} dòng theo quy tắc", visibleCount);
                }
            }
        }

        private void UpdateAutoSelectAllState()
        {
            int total = 0;
            int checkedCount = 0;

            foreach (var border in GetAllAutoRowBorders())
            {
                if (border == null || border.Visibility != Visibility.Visible) continue;
                var meta = border.Tag as AssistantAutoRowMeta;
                if (meta != null && meta.CheckBox != null)
                {
                    total++;
                    if (meta.CheckBox.IsChecked == true) checkedCount++;
                }
            }

            if (ChkAutoSelectAll != null)
            {
                if (total == 0 || checkedCount == 0)
                {
                    ChkAutoSelectAll.IsChecked = false;
                }
                else if (checkedCount == total)
                {
                    ChkAutoSelectAll.IsChecked = true;
                }
                else
                {
                    ChkAutoSelectAll.IsChecked = null;
                }
            }

            UpdateSingleAutoGroupSelectAllCheckbox(ChkAutoNeedInputSelectAll, StackAutoNeedInput);
            UpdateSingleAutoGroupSelectAllCheckbox(ChkAutoMatchedSelectAll, StackAutoMatched);

            if (TxtAutoStatus != null && total > 0)
            {
                TxtAutoStatus.Text = string.Format("Đã chọn {0}/{1} dòng để tra cứu theo cơ sở dữ liệu", checkedCount, total);
            }

            UpdateAutoProgressState();
        }

        private void UpdateSingleAutoGroupSelectAllCheckbox(CheckBox chkHeader, StackPanel container)
        {
            if (chkHeader == null || container == null) return;
            int total = 0, checkedCount = 0;
            foreach (UIElement child in container.Children)
            {
                var border = child as Border;
                if (border == null || border.Visibility != Visibility.Visible) continue;
                var meta = border.Tag as AssistantAutoRowMeta;
                if (meta != null && meta.CheckBox != null)
                {
                    total++;
                    if (meta.CheckBox.IsChecked == true) checkedCount++;
                }
            }
            if (total == 0 || checkedCount == 0) chkHeader.IsChecked = false;
            else if (checkedCount == total) chkHeader.IsChecked = true;
            else chkHeader.IsChecked = null;
        }

        private void ToggleAutoContainerSelection(StackPanel container, bool isChecked)
        {
            if (container == null) return;
            foreach (UIElement child in container.Children)
            {
                var border = child as Border;
                if (border == null) continue;
                var tagMeta = border.Tag as AssistantAutoRowMeta;
                int lineNum = tagMeta != null ? tagMeta.LineNum : (border.Tag is int ? (int)border.Tag : -1);
                bool isApplied = _assistantAppliedAutoLines.Contains(lineNum);
                border.Opacity = isChecked ? (isApplied ? 0.45 : 1.0) : 0.35;

                var grid = border.Child as Grid;
                if (grid != null)
                {
                    foreach (UIElement elem in grid.Children)
                    {
                        var chk = elem as CheckBox;
                        if (chk != null)
                        {
                            chk.IsChecked = isChecked;
                        }
                    }
                }
            }
        }

        private void ChkAutoNeedInputSelectAll_Click(object sender, RoutedEventArgs e)
        {
            bool isChecked = ChkAutoNeedInputSelectAll != null && ChkAutoNeedInputSelectAll.IsChecked == true;
            ToggleAutoContainerSelection(StackAutoNeedInput, isChecked);
            UpdateAutoSelectAllState();
        }

        private void ChkAutoMatchedSelectAll_Click(object sender, RoutedEventArgs e)
        {
            bool isChecked = ChkAutoMatchedSelectAll != null && ChkAutoMatchedSelectAll.IsChecked == true;
            ToggleAutoContainerSelection(StackAutoMatched, isChecked);
            UpdateAutoSelectAllState();
        }

        private void ChkAutoSelectAll_Click(object sender, RoutedEventArgs e)
        {
            bool isChecked = ChkAutoSelectAll != null && ChkAutoSelectAll.IsChecked == true;
            foreach (Border border in GetAllAutoRowBorders())
            {
                if (border != null)
                {
                    var tagMeta = border.Tag as AssistantAutoRowMeta;
                    int lineNum = tagMeta != null ? tagMeta.LineNum : (border.Tag is int ? (int)border.Tag : -1);
                    bool isApplied = _assistantAppliedAutoLines.Contains(lineNum);
                    border.Opacity = isChecked ? (isApplied ? 0.45 : 1.0) : 0.35;

                    var grid = border.Child as Grid;
                    if (grid != null)
                    {
                        foreach (UIElement elem in grid.Children)
                        {
                            var chk = elem as CheckBox;
                            if (chk != null)
                            {
                                chk.IsChecked = isChecked;
                            }
                        }
                    }
                }
            }
            UpdateAutoSelectAllState();
        }

        private class AssistantAutoRowMeta
        {
            public int LineNum { get; set; }
            public string ExtractedContent { get; set; }
            public Backend.AssistantRule MatchedRule { get; set; }
            public CheckBox CheckBox { get; set; }
            public TextBox ViBox { get; set; }
            public Border ViContainer { get; set; }
            public string TablePrefix { get; set; }
            public string TableSuffix { get; set; }
        }

        private class AssistantAutoRowItem
        {
            public Border Border { get; set; }
            public CheckBox CheckBox { get; set; }
            public TextBox ViBox { get; set; }
            public Border ViContainer { get; set; }
            public int LineNum { get; set; }
            public string LineText { get; set; }
            public bool IsHeader { get; set; }
            public bool IsDialogue { get; set; }
            public bool IsStory { get; set; }
            public bool IsTableCell { get; set; }
        }

        private CancellationTokenSource _autoTranslateCts = null;
        private string _textBeforeAutoReplace = null;
        private HashSet<int> _appliedLinesBeforeAutoReplace = null;

        private void SetAutoTranslateBtnState(bool isRunning)
        {
            if (BtnAutoStop != null)
            {
                BtnAutoStop.Visibility = isRunning ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void BtnAutoStop_Click(object sender, RoutedEventArgs e)
        {
            if (_autoTranslateCts != null)
            {
                _autoTranslateCts.Cancel();
                if (TxtAutoStatus != null)
                {
                    TxtAutoStatus.Text = "Đang tạm dừng quá trình tra cứu...";
                }
            }
        }

        public async Task<int> RunAutoTranslateAllAsync(CancellationToken token = default(CancellationToken))
        {
            if (TxtEditorContent == null || _logicService == null) return 0;
            string text = TxtEditorContent.Text ?? "";
            string[] lines = text.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);

            var targetRows = new List<AssistantAutoRowItem>();

            foreach (Border border in GetAllAutoRowBorders())
            {
                if (border == null) continue;

                var meta = border.Tag as AssistantAutoRowMeta;
                if (meta != null && meta.ViBox != null)
                {
                    bool isHeader = meta.MatchedRule != null && (meta.MatchedRule.Id == "rule_header" || (meta.MatchedRule.RuleType == "Regex" && meta.ExtractedContent.StartsWith("==")));
                    targetRows.Add(new AssistantAutoRowItem
                    {
                        Border = border,
                        CheckBox = meta.CheckBox,
                        ViBox = meta.ViBox,
                        ViContainer = meta.ViContainer,
                        LineNum = meta.LineNum,
                        LineText = meta.ExtractedContent,
                        IsHeader = isHeader,
                        IsDialogue = !isHeader,
                        IsStory = false
                    });
                }
            }

            int totalCandidates = targetRows.Count;
            if (totalCandidates == 0)
            {
                return 0;
            }

            int queriedCount = 0;
            int matchedCount = 0;
            string currentGame = GetSelectedGameId();

            var localCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            int batchSize = 15;

            try
            {
                for (int i = 0; i < totalCandidates; i += batchSize)
                {
                    if (token.IsCancellationRequested) break;

                    int countInBatch = Math.Min(batchSize, totalCandidates - i);
                    var batchItems = new List<AssistantAutoRowItem>(countInBatch);
                    for (int b = 0; b < countInBatch; b++)
                    {
                        batchItems.Add(targetRows[i + b]);
                    }

                    int currentNum = Math.Min(i + countInBatch, totalCandidates);

                    var batchResults = await Task.Run(() =>
                    {
                        var resList = new List<string>(batchItems.Count);
                        foreach (var itm in batchItems)
                        {
                            if (token.IsCancellationRequested) break;
                            string rawLine = itm.LineText ?? "";
                            bool isHdr = itm.IsHeader;
                            string cacheKey = (isHdr ? "H:" : "D:") + rawLine;

                            string trans;
                            if (!localCache.TryGetValue(cacheKey, out trans))
                            {
                                try
                                {
                                    if (isHdr)
                                    {
                                        trans = _logicService.ProcessHeaderLine(rawLine, currentGame, "en_to_vi");
                                    }
                                    else
                                    {
                                        trans = _logicService.ProcessDialogueLineOptimized(rawLine, currentGame, "en_to_vi", allowFuzzy: false);
                                    }
                                }
                                catch
                                {
                                    trans = "";
                                }
                                localCache[cacheKey] = trans;
                            }
                            resList.Add(trans);
                        }
                        return resList;
                    });

                    if (token.IsCancellationRequested) break;

                    for (int b = 0; b < batchResults.Count; b++)
                    {
                        var itm = batchItems[b];
                        string translated = batchResults[b];

                        string origLineTrim = (itm.LineText ?? "").Trim();
                        bool isActualMatch = !string.IsNullOrEmpty(translated) && !string.Equals(translated.Trim(), origLineTrim, StringComparison.OrdinalIgnoreCase);

                        if (isActualMatch)
                        {
                            translated = AutoWrapKnownWikilinksInProse(itm.LineText, translated);
                            translated = ApplyTranslatedWikilinksToString(translated);
                            itm.ViBox.Text = translated;
                            _assistantAutoDrafts[itm.LineNum] = translated;
                            matchedCount++;
                            if (itm.ViContainer != null)
                            {
                                itm.ViContainer.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3b82f6"));
                            }

                            // Chuyển sang nhóm đã khớp nếu đang ở nhóm cần nhập tay
                            if (StackAutoNeedInput != null && StackAutoMatched != null && StackAutoNeedInput.Children.Contains(itm.Border))
                            {
                                StackAutoNeedInput.Children.Remove(itm.Border);
                                StackAutoMatched.Children.Add(itm.Border);
                            }
                        }
                        else
                        {
                            itm.ViBox.Text = "";
                            _assistantAutoDrafts[itm.LineNum] = "";
                        }

                        _assistantAppliedAutoLines.Remove(itm.LineNum);
                        itm.Border.Opacity = 1.0;
                        queriedCount++;

                        // Cập nhật tiến độ trực tiếp live-time từng dòng 1
                        int currentDone = _lookupBaseStep + queriedCount;
                        int totalAll = _lookupTotalSteps > 0 ? _lookupTotalSteps : totalCandidates;
                        UpdateLookupRunningProgress(currentDone, totalAll, "Mẫu văn bản", _lookupTotalMatched + matchedCount);
                        await Task.Delay(1);
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("Error during auto translate: " + ex.Message);
            }
            finally
            {
                UpdateAutoProgressState();
            }

            return matchedCount;
        }

        private async void BtnAutoTranslateAll_Click(object sender, RoutedEventArgs e)
        {
            // If already running, clicking the button triggers STOP / CANCEL
            if (_autoTranslateCts != null)
            {
                _autoTranslateCts.Cancel();
                if (TxtAutoStatus != null)
                {
                    TxtAutoStatus.Text = "Đang dừng quá trình tra cứu...";
                }
                return;
            }

            _autoTranslateCts = new CancellationTokenSource();
            var token = _autoTranslateCts.Token;

            SetAutoTranslateBtnState(true);

            int matched = 0;
            try
            {
                matched = await RunAutoTranslateAllAsync(token);
            }
            finally
            {
                _autoTranslateCts = null;
                SetAutoTranslateBtnState(false);
                UpdateAutoProgressState();
                UpdateAllAssistantRevertButtons();
            }

            if (token.IsCancellationRequested)
            {
                UpdateAutoSelectAllState();
                ShowNotification("Đã tạm dừng tra cứu!", "Dịch Tự Động", NotificationType.Info);
            }
            else
            {
                if (ChkAutoFilterUntranslated != null && ChkAutoFilterUntranslated.IsChecked == true)
                {
                    ApplyAutoFilter(true);
                }
                ShowNotification(string.Format("Đã tra cứu xong: tìm thấy {0} bản dịch!", matched), "Dịch Tự Động", NotificationType.Success);
            }
        }

        private void BtnExecuteAuto_Click(object sender, RoutedEventArgs e)
        {
            if (TxtEditorContent == null) return;
            string text = TxtEditorContent.Text ?? "";
            string[] lines = text.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);

            // Lưu snapshot trước khi áp dụng để có thể huỷ (hoàn tác) về trước lúc replace
            string backupText = text;
            var backupApplied = new HashSet<int>(_assistantAppliedAutoLines);

            int appliedCount = 0;
            int totalSelected = 0;
            foreach (Border border in GetAllAutoRowBorders())
            {
                if (border == null) continue;

                var meta = border.Tag as AssistantAutoRowMeta;
                if (meta == null || meta.CheckBox == null || meta.ViBox == null) continue;

                    CheckBox chk = meta.CheckBox;
                    TextBox txtVi = meta.ViBox;
                    Border viContainer = meta.ViContainer;
                    int lineNum = meta.LineNum;

                    if (chk.IsChecked == true)
                    {
                        totalSelected++;
                        // QUAN TRỌNG: Chỉ áp dụng những dòng được TICK chọn và ĐÃ ĐIỀN hoặc ĐIỀN MỘT PHẦN!
                        if (lineNum > 0 && txtVi != null)
                        {
                            string newVal = txtVi.Text.Trim();
                            if (string.IsNullOrWhiteSpace(newVal))
                            {
                                // Chưa điền -> Bỏ qua, giữ nguyên không làm mờ/đen
                                continue;
                            }
                            if (lineNum - 1 < lines.Length)
                            {
                                string oldLine = lines[lineNum - 1];
								var bMatch = Regex.Match(oldLine, @"^(?<head>[:*#\s]*(?:'''|''""|'""|'''""|""'|''|"")[^':\n\r""“”]+:?(?:'''|""''|""'''|""'|'""|''|"")(?::)?)\s+(?<template>\{\{.*\}\})$", RegexOptions.IgnoreCase);
								var pMatch = Regex.Match(oldLine, @"^(?<prefix>\s*\|\s*[^=]+?\s*=\s*)(?<content>.*)$", RegexOptions.IgnoreCase);
								// [XỬ LÝ TẠM THỜI] Kiểm tra tiền tố audio/icon ở đầu dòng cũ
								var frontMatch = Regex.Match(oldLine, @"^(?<prefix>[:*#\s]*(?:(?:\{\{[^}]+\}\}|<!--.*?-->)\s*)+)(?<content>.*)$");
								var stepMatch = Regex.Match(oldLine, @"^(?<prefix>[:\s]*[#*]+\s*)(?<content>.*)$");
								var noteMatch = Regex.Match(oldLine, @"^(?<prefix>[:;*#\s]+)(?<content>\([^)]{2,}\)\s*)$");
								var hMatch = Regex.Match(oldLine, @"^(?<prefix>={2,}\s*)(?<content>.*?)(\s*(?<suffix>={2,}))$");
								bool isKeyRule = meta != null && meta.MatchedRule != null && "Key".Equals(meta.MatchedRule.ExtractTarget, StringComparison.OrdinalIgnoreCase);

								if (meta != null && meta.MatchedRule != null && meta.MatchedRule.RuleType == "TableCell")
								{
									lines[lineNum - 1] = (meta.TablePrefix ?? "") + newVal + (meta.TableSuffix ?? "");
								}
								else if (isKeyRule)
								{
									int eqIdx = oldLine.IndexOf('=');
									int pipeIdx = oldLine.IndexOf('|');
									string pipePrefix = pipeIdx >= 0 ? oldLine.Substring(0, pipeIdx + 1) : "|";
									if (eqIdx >= 0)
									{
										string afterEq = oldLine.Substring(eqIdx);
										lines[lineNum - 1] = pipePrefix + newVal + " " + afterEq.TrimStart();
									}
									else
									{
										lines[lineNum - 1] = pipePrefix + newVal;
									}
								}
								else if (frontMatch.Success && !newVal.Contains("{{A|") && !newVal.Contains("<!--") && !newVal.Contains(frontMatch.Groups["prefix"].Value.Trim()))
                                {
                                    string frontPrefix = frontMatch.Groups["prefix"].Value;
                                    // Nếu newVal vô tình có dấu : ở đầu thì bỏ bớt để không bị trùng với frontPrefix
                                    string cleanVal = newVal.TrimStart(':', ' ');
                                    lines[lineNum - 1] = frontPrefix + cleanVal;
                                }
								else if (noteMatch.Success && !Regex.IsMatch(oldLine, @"^[:;*#\s]*\{\{"))
								{
									string prefix = noteMatch.Groups["prefix"].Value;
									string cleanVal = Regex.Replace(newVal, @"^[:;*#\s]+", "");
									lines[lineNum - 1] = prefix + cleanVal;
								}
								else if (stepMatch.Success)
								{
									string prefix = stepMatch.Groups["prefix"].Value;
									string cleanVal = Regex.Replace(newVal, @"^[:\s]*[#*]+\s*", "");
									lines[lineNum - 1] = prefix + cleanVal;
								}
								else if (hMatch.Success && !newVal.StartsWith("=="))
								{
									lines[lineNum - 1] = hMatch.Groups["prefix"].Value + newVal + hMatch.Groups["suffix"].Value;
								}
								else if (bMatch.Success && !newVal.Contains("{{"))
								{
									string templatePart = bMatch.Groups["template"].Value;
									lines[lineNum - 1] = newVal + " " + templatePart;
								}
								else if (pMatch.Success && !newVal.StartsWith("|"))
								{
									string prefix = pMatch.Groups["prefix"].Value;
									lines[lineNum - 1] = prefix + newVal;
								}
								else
								{
									lines[lineNum - 1] = newVal;
								}

                                _assistantAppliedAutoLines.Add(lineNum);
                                _assistantAutoDrafts[lineNum] = newVal;
                                if (meta != null && !string.IsNullOrEmpty(meta.ExtractedContent))
                                {
                                    _assistantAutoOriginals[lineNum] = meta.ExtractedContent;
                                }
                                appliedCount++;

                                if (viContainer != null)
                                {
                                    viContainer.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#16a34a"));
                                }
                                // Làm mờ câu đã hoàn tất áp dụng vào bài viết và bỏ tick chọn
                                border.Opacity = 0.55;
                                if (chk != null) chk.IsChecked = false;
                            }
                        }
                    }
                }

            if (appliedCount == 0)
            {
                ShowNotification("Vui lòng tích chọn ít nhất một dòng để áp dụng!", "Dịch Tự Động", NotificationType.Warning);
                return;
            }

            _textBeforeAutoReplace = backupText;
            _appliedLinesBeforeAutoReplace = backupApplied;

            TxtEditorContent.Text = string.Join("\n", lines);
            UpdateAllAssistantRevertButtons();
            if (TxtStatus != null) TxtStatus.Text = string.Format("Đã áp dụng {0}/{1} dòng đã chọn vào bài viết thành công!", appliedCount, totalSelected);
            ShowNotification(string.Format("Đã áp dụng {0}/{1} dòng vào bài viết!", appliedCount, totalSelected), "Dịch Tự Động", NotificationType.Success);
            if (TxtAutoStatus != null) TxtAutoStatus.Text = string.Format("Đã áp dụng {0}/{1} dòng đã chọn vào bài viết thành công!", appliedCount, totalSelected);
        }

        private void BtnAutoRevert_Click(object sender, RoutedEventArgs e)
        {
            if (StackAutoRows == null) return;

            // Thu thập các dòng được tick chọn
            var checkedLines = new List<int>();
            int totalRows = 0;

            foreach (Border border in GetAllAutoRowBorders())
            {
                if (border == null) continue;
                var grid = border.Child as Grid;
                if (grid == null) continue;

                foreach (UIElement elem in grid.Children)
                {
                    var chk = elem as CheckBox;
                    if (chk != null)
                    {
                        totalRows++;
                        if (chk.IsChecked == true && chk.Tag != null)
                        {
                            int lNum;
                            if (int.TryParse(chk.Tag.ToString(), out lNum))
                            {
                                checkedLines.Add(lNum);
                            }
                        }
                    }
                }
            }

            bool isAll = (checkedLines.Count == 0 || checkedLines.Count == totalRows);
            var checkedSet = new HashSet<int>(checkedLines);

            // TRƯỜNG HỢP 1: ĐÃ ÁP DỤNG VÀO BÀI VIẾT (_textBeforeAutoReplace != null)
            if (!string.IsNullOrEmpty(_textBeforeAutoReplace) && TxtEditorContent != null)
            {
                if (isAll)
                {
                    // 1. Hoàn tác toàn bộ nội dung editor về trước lúc thay thế
                    TxtEditorContent.Text = _textBeforeAutoReplace;

                    // 2. Khôi phục danh sách _assistantAppliedAutoLines
                    _assistantAppliedAutoLines.Clear();
                    if (_appliedLinesBeforeAutoReplace != null)
                    {
                        foreach (var l in _appliedLinesBeforeAutoReplace)
                        {
                            _assistantAppliedAutoLines.Add(l);
                        }
                    }

                    // 3. Khôi phục giao diện tất cả các hàng
                    foreach (Border border in GetAllAutoRowBorders())
                    {
                        if (border == null) continue;

                        var grid = border.Child as Grid;
                        if (grid == null) continue;

                        CheckBox chk = null;
                        Border viContainer = null;
                        int lineNum = -1;

                        foreach (UIElement elem in grid.Children)
                        {
                            if (elem is CheckBox) chk = (CheckBox)elem;
                            else if (elem is Border && ((Border)elem).Child is TextBox)
                            {
                                viContainer = (Border)elem;
                            }
                        }

                        if (chk != null && chk.Tag != null)
                        {
                            int.TryParse(chk.Tag.ToString(), out lineNum);
                        }

                        if (lineNum > 0)
                        {
                            bool wasApplied = _assistantAppliedAutoLines.Contains(lineNum);
                            border.Opacity = wasApplied ? 0.55 : 1.0;
                            if (chk != null)
                            {
                                chk.IsChecked = !wasApplied;
                            }
                            if (viContainer != null)
                            {
                                string draft = "";
                                _assistantAutoDrafts.TryGetValue(lineNum, out draft);
                                if (!string.IsNullOrEmpty(draft))
                                {
                                    viContainer.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3b82f6"));
                                }
                                else
                                {
                                    viContainer.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2d2d2d"));
                                }
                            }
                        }
                    }

                    UpdateAutoSelectAllState();

                    // Xoá snapshot nhưng giữ nút Khôi phục luôn hiển thị
                    _textBeforeAutoReplace = null;
                    _appliedLinesBeforeAutoReplace = null;

                    if (TxtAutoStatus != null)
                    {
                        TxtAutoStatus.Text = "Đã hoàn tác toàn bộ bài viết về trước lúc áp dụng.";
                    }
                    ShowNotification("Đã hoàn tác toàn bộ bài viết về trước lúc áp dụng!", "Dịch Tự Động", NotificationType.Success);
                }
                else
                {
                    // Chỉ hoàn tác các dòng bài viết được tick chọn
                    string curText = TxtEditorContent.Text ?? "";
                    string[] curLines = curText.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
                    string[] oldLines = _textBeforeAutoReplace.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
                    int revertedCount = 0;

                    foreach (int lineNum in checkedSet)
                    {
                        int lineIdx = lineNum - 1;
                        if (lineIdx >= 0 && lineIdx < curLines.Length && lineIdx < oldLines.Length)
                        {
                            curLines[lineIdx] = oldLines[lineIdx];
                            revertedCount++;
                        }

                        if (_appliedLinesBeforeAutoReplace != null && _appliedLinesBeforeAutoReplace.Contains(lineNum))
                        {
                            _assistantAppliedAutoLines.Add(lineNum);
                        }
                        else
                        {
                            _assistantAppliedAutoLines.Remove(lineNum);
                        }
                    }

                    TxtEditorContent.Text = string.Join("\n", curLines);

                    // Khôi phục giao diện các hàng được tick
                    foreach (Border border in GetAllAutoRowBorders())
                    {
                        if (border == null) continue;

                        var grid = border.Child as Grid;
                        if (grid == null) continue;

                        CheckBox chk = null;
                        Border viContainer = null;
                        int lineNum = -1;

                        foreach (UIElement elem in grid.Children)
                        {
                            if (elem is CheckBox) chk = (CheckBox)elem;
                            else if (elem is Border && ((Border)elem).Child is TextBox)
                            {
                                viContainer = (Border)elem;
                            }
                        }

                        if (chk != null && chk.Tag != null)
                        {
                            int.TryParse(chk.Tag.ToString(), out lineNum);
                        }

                        if (lineNum > 0 && checkedSet.Contains(lineNum))
                        {
                            bool wasApplied = _assistantAppliedAutoLines.Contains(lineNum);
                            border.Opacity = wasApplied ? 0.55 : 1.0;
                            if (chk != null)
                            {
                                chk.IsChecked = !wasApplied;
                            }
                            if (viContainer != null)
                            {
                                string draft = "";
                                _assistantAutoDrafts.TryGetValue(lineNum, out draft);
                                if (!string.IsNullOrEmpty(draft))
                                {
                                    viContainer.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3b82f6"));
                                }
                                else
                                {
                                    viContainer.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2d2d2d"));
                                }
                            }
                        }
                    }

                    UpdateAutoSelectAllState();

                    if (TxtAutoStatus != null)
                    {
                        TxtAutoStatus.Text = string.Format("Đã hoàn tác {0} dòng được tick chọn trong bài viết.", revertedCount);
                    }
                    ShowNotification(string.Format("Đã hoàn tác {0} dòng được tick chọn trong bài viết!", revertedCount), "Dịch Tự Động", NotificationType.Success);
                }
                return;
            }

            // TRƯỜNG HỢP 2: CHƯA ÁP DỤNG BÀI VIẾT (HOẶC ĐÃ HOÀN TÁC BÀI VIẾT XONG)
            // Khôi phục ô nhập bản dịch của các dòng về câu gốc ban đầu (OriginalContent)
            int resetRowsCount = 0;
            foreach (Border border in GetAllAutoRowBorders())
            {
                if (border == null) continue;

                var grid = border.Child as Grid;
                if (grid == null) continue;

                CheckBox chk = null;
                TextBox txtVi = null;
                Border viContainer = null;
                int lineNum = -1;

                foreach (UIElement elem in grid.Children)
                {
                    if (elem is CheckBox) chk = (CheckBox)elem;
                    else if (elem is Border && Grid.GetColumn(elem) == 4)
                    {
                        viContainer = (Border)elem;
                        txtVi = GetTextBoxFromElement(viContainer);
                    }
                }

                if (chk != null && chk.Tag != null)
                {
                    int.TryParse(chk.Tag.ToString(), out lineNum);
                }

                if (lineNum > 0 && (isAll || checkedSet.Contains(lineNum)))
                {
                    var meta = border.Tag as AssistantAutoRowMeta;
                    string orig = (meta != null && !string.IsNullOrEmpty(meta.ExtractedContent)) ? meta.ExtractedContent : "";
                    if (txtVi != null && !string.IsNullOrEmpty(orig))
                    {
                        txtVi.Text = orig;
                        _assistantAutoDrafts[lineNum] = orig;
                        if (viContainer != null)
                        {
                            viContainer.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2d2d2d"));
                        }
                        resetRowsCount++;
                    }
                }
            }

            if (resetRowsCount > 0)
            {
                if (TxtAutoStatus != null)
                {
                    TxtAutoStatus.Text = string.Format("Đã khôi phục {0} dòng về câu gốc ban đầu.", resetRowsCount);
                }
                ShowNotification(string.Format("Đã khôi phục {0} dòng về câu gốc ban đầu!", resetRowsCount), "Khôi Phục Dịch Tự Động", NotificationType.Success);
            }
            else
            {
                ShowNotification("Không có nội dung nào cần khôi phục!", "Khôi Phục Dịch Tự Động", NotificationType.Info);
            }

            UpdateAutoProgressState();
        }

        private Border CreateAssistantAutoRow(int lineNum, string typeName, string badgeHexColor, string lineText, string translatedText, Style chkStyle, double fontSize, FontFamily fontFamily, out CheckBox chkOut, out TextBox txtViOut, out Border viContainerOut, bool isCompact = false)
        {
            bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;
            var border = new Border
            {
                Background = Brushes.Transparent,
                BorderBrush = isLight ? _brushAutoRowBorderLight : _brushAutoRowBorderDark,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = isCompact ? new Thickness(12, 7, 12, 7) : new Thickness(12, 8, 12, 8)
            };

            var grid = CreateAssistantColumnGrid(hasThirdCol: true, thirdColWidth: 140);

            var chk = new CheckBox
            {
                Style = chkStyle,
                IsChecked = true,
                Visibility = Visibility.Collapsed,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Tag = lineNum
            };
            chk.Click += (s, e) =>
            {
                UpdateAutoSelectAllState();
            };
            Grid.SetColumn(chk, 0);
            chkOut = chk;

            var badgeLine = new Border
            {
                Background = isLight ? _brushAutoLineBadgeBgLight : _brushAutoLineBadgeBgDark,
                BorderBrush = isLight ? _brushAutoLineBadgeBorderLight : _brushAutoLineBadgeBorderDark,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = isCompact ? new Thickness(5, 1, 5, 1) : new Thickness(6, 2, 6, 2),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = string.Format("#{0}", lineNum),
                    Foreground = isLight ? _brushAutoLineBadgeFgLight : _brushAutoLineBadgeFgDark,
                    FontSize = isCompact ? 10.5 : 11,
                    FontWeight = FontWeights.Bold
                }
            };
            MakeLineBadgeClickable(badgeLine, lineNum, () => lineText);
            Grid.SetColumn(badgeLine, 1);

            SolidColorBrush badgeBrush = GetCachedAutoBadgeBrush(badgeHexColor);

            var badgeType = new Border
            {
                Background = isLight ? _brushAutoTypeBadgeBgLight : _brushAutoTypeBadgeBgDark,
                BorderBrush = badgeBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = isCompact ? new Thickness(6, 1, 6, 1) : new Thickness(8, 2, 8, 2),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 6, 0),
                Child = new TextBlock
                {
                    Text = typeName,
                    Foreground = badgeBrush,
                    FontSize = isCompact ? 11 : 11.5,
                    FontWeight = FontWeights.Bold
                }
            };
            Grid.SetColumn(badgeType, 2);

            var enBorder = new Border
            {
                Background = isCompact ? Brushes.Transparent : (isLight ? _brushAutoTextBgLight : _brushAutoTextBgDark),
                BorderBrush = isCompact ? (isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#cbd5e1")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155"))) : (isLight ? _brushAutoTextBorderLight : _brushAutoTextBorderDark),
                BorderThickness = isCompact ? new Thickness(0, 0, 0, 1) : new Thickness(1),
                CornerRadius = isCompact ? new CornerRadius(2) : new CornerRadius(3),
                Padding = isCompact ? new Thickness(4, 2, 4, 2) : new Thickness(8, 6, 8, 6),
                Margin = new Thickness(6, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            var tbText = new TextBox
            {
                Text = lineText,
                Foreground = isLight ? _brushAutoTextFgLight : _brushAutoTextFgDark,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                FontSize = fontSize,
                FontFamily = fontFamily,
                FontWeight = FontWeights.Medium,
                TextWrapping = TextWrapping.Wrap,
                AcceptsReturn = true,
                IsReadOnly = true,
                IsReadOnlyCaretVisible = true,
                IsInactiveSelectionHighlightEnabled = false,
                SelectionBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#bfdbfe")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#264f78")),
                Cursor = Cursors.IBeam,
                VerticalAlignment = VerticalAlignment.Center
            };
            System.Windows.Documents.Typography.SetStandardLigatures(tbText, false);
            System.Windows.Documents.Typography.SetContextualAlternates(tbText, false);
            enBorder.Child = tbText;
            Grid.SetColumn(enBorder, 3);
            AttachEnglishAreaContextMenu(enBorder, () => lineText);

            var viContainer = new Border
            {
                Background = isCompact ? Brushes.Transparent : (isLight ? Brushes.White : _brushAutoTextBgDark),
                BorderBrush = isCompact ? (isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#cbd5e1")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155"))) : (isLight ? _brushAutoTextBorderLight : _brushAutoTextBorderDark),
                BorderThickness = isCompact ? new Thickness(0, 0, 0, 1) : new Thickness(1),
                CornerRadius = isCompact ? new CornerRadius(2) : new CornerRadius(3),
                Margin = new Thickness(4, 0, 4, 0)
            };

            var txtVi = new TextBox
            {
                Text = translatedText ?? "",
                Foreground = isLight ? _brushAutoTextFgLight : Brushes.White,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                CaretBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0284c7")) : (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#007acc")),
                Padding = isCompact ? new Thickness(4, 2, 4, 2) : new Thickness(8, 6, 8, 6),
                FontSize = fontSize,
                FontFamily = fontFamily,
                FontWeight = FontWeights.Medium,
                TextWrapping = TextWrapping.Wrap,
                AcceptsReturn = true,
                VerticalAlignment = VerticalAlignment.Center
            };

            AttachAssistantInputFocusAnimation(
                txtVi,
                viContainer,
                border,
                isLight,
                normalBorderThickness: isCompact ? new Thickness(0, 0, 0, 1) : new Thickness(1),
                focusBorderThickness: new Thickness(1),
                normalBorderColor: isCompact
                    ? (Color)ColorConverter.ConvertFromString(isLight ? "#e2e8f0" : "#2a2b36")
                    : (isLight ? _brushAutoTextBorderLight.Color : _brushAutoTextBorderDark.Color),
                normalBgColor: isCompact
                    ? (Color?)null
                    : (isLight ? Colors.White : _brushAutoTextBgDark.Color),
                focusBorderColor: (Color)ColorConverter.ConvertFromString(isLight ? "#0284c7" : "#007acc"));

            txtVi.TextChanged += (s, e) =>
            {
                _assistantAutoDrafts[lineNum] = txtVi.Text;
                UpdateAutoProgressState();
            };

            var headerAutoMatch = Regex.Match(lineText ?? "", @"^(?<prefix>={2,}\s*)(?<content>.*?)(?<suffix>\s*={2,})$");
            if (headerAutoMatch.Success)
            {
                txtVi.LostFocus += (s, ev) =>
                {
                    string raw = (txtVi.Text ?? "").Trim();
                    if (!string.IsNullOrEmpty(raw) && !Regex.IsMatch(raw, @"^={2,}.*={2,}$"))
                    {
                        string inner = raw.Trim('=').Trim();
                        if (!string.IsNullOrEmpty(inner))
                        {
                            txtVi.Text = headerAutoMatch.Groups["prefix"].Value + inner + headerAutoMatch.Groups["suffix"].Value;
                        }
                    }
                };
            }

            border.MouseEnter += (s, ev) =>
            {
                if (!txtVi.IsFocused) border.Background = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#f1f5f9")) : (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#222228"));
            };
            border.MouseLeave += (s, ev) =>
            {
                if (!txtVi.IsFocused) border.Background = Brushes.Transparent;
            };

            viContainer.Child = CreatePlaceholderTextBoxHost(txtVi, "Nhập văn bản tiếng Việt...");
            Grid.SetColumn(viContainer, 4);
            txtViOut = txtVi;
            viContainerOut = viContainer;

            // Context Menu riêng cho ô dịch & hàng mục Hỗ trợ biên tập
            AttachAssistantViContextMenu(txtVi, () => lineText, lineNum,
                onApplyThis: () => ApplySingleAutoRow(lineNum, txtVi.Text),
                onRevertThis: () => RevertSingleAutoRow(lineNum),
                rowElement: border);

            grid.Children.Add(chk);
            grid.Children.Add(badgeLine);
            grid.Children.Add(badgeType);
            grid.Children.Add(tbText.Parent as UIElement ?? tbText);
            grid.Children.Add(viContainer);

            border.Child = grid;
            return border;
        }

        public void ApplySingleAutoRow(int targetLineNum, string newVal)
        {
            if (TxtEditorContent == null || targetLineNum <= 0 || string.IsNullOrWhiteSpace(newVal)) return;

            string text = TxtEditorContent.Text ?? "";
            string[] lines = text.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
            if (targetLineNum - 1 >= lines.Length) return;

            if (string.IsNullOrEmpty(_textBeforeAutoReplace))
            {
                _textBeforeAutoReplace = text;
                _appliedLinesBeforeAutoReplace = new HashSet<int>(_assistantAppliedAutoLines);
                UpdateAllAssistantRevertButtons();
            }

            string oldLine = lines[targetLineNum - 1];

            AssistantAutoRowMeta meta = null;
            Border targetBorder = null;
            Border viContainer = null;
            if (StackAutoRows != null)
            {
                foreach (UIElement child in StackAutoRows.Children)
                {
                    var b = child as Border;
                    if (b != null && b.Tag is AssistantAutoRowMeta)
                    {
                        var m = b.Tag as AssistantAutoRowMeta;
                        if (m.LineNum == targetLineNum)
                        {
                            meta = m;
                            targetBorder = b;
                            var g = b.Child as Grid;
                            if (g != null)
                            {
                                foreach (UIElement elem in g.Children)
                                {
                                    if (elem is Border && ((Border)elem).Child is TextBox)
                                    {
                                        viContainer = (Border)elem;
                                    }
                                }
                            }
                            break;
                        }
                    }
                }
            }

            string cleanVal = newVal.Trim();
            var bMatch = Regex.Match(oldLine, @"^(?<head>[:*#\s]*(?:'''|''""|'""|'''""|""'|''|"")[^':\n\r""“”]+:?(?:'''|""''|""'''|""'|'""|''|"")(?::)?)\s+(?<template>\{\{.*\}\})$", RegexOptions.IgnoreCase);
            var pMatch = Regex.Match(oldLine, @"^(?<prefix>\s*\|\s*[^=]+?\s*=\s*)(?<content>.*)$", RegexOptions.IgnoreCase);
            var frontMatch = Regex.Match(oldLine, @"^(?<prefix>[:*#\s]*(?:(?:\{\{[^}]+\}\}|<!--.*?-->)\s*)+)(?<content>.*)$");
            var stepMatch = Regex.Match(oldLine, @"^(?<prefix>[:\s]*[#*]+\s*)(?<content>.*)$");
            var noteMatch = Regex.Match(oldLine, @"^(?<prefix>[:;*#\s]+)(?<content>\([^)]{2,}\)\s*)$");
            var hMatch = Regex.Match(oldLine, @"^(?<prefix>={2,}\s*)(?<content>.*?)(\s*(?<suffix>={2,}))$");
            bool isKeyRule = meta != null && meta.MatchedRule != null && "Key".Equals(meta.MatchedRule.ExtractTarget, StringComparison.OrdinalIgnoreCase);

            if (meta != null && meta.MatchedRule != null && meta.MatchedRule.RuleType == "TableCell")
            {
                lines[targetLineNum - 1] = (meta.TablePrefix ?? "") + cleanVal + (meta.TableSuffix ?? "");
            }
            else if (isKeyRule)
            {
                int eqIdx = oldLine.IndexOf('=');
                int pipeIdx = oldLine.IndexOf('|');
                string pipePrefix = pipeIdx >= 0 ? oldLine.Substring(0, pipeIdx + 1) : "|";
                if (eqIdx >= 0)
                {
                    string afterEq = oldLine.Substring(eqIdx);
                    lines[targetLineNum - 1] = pipePrefix + cleanVal + " " + afterEq.TrimStart();
                }
                else
                {
                    lines[targetLineNum - 1] = pipePrefix + cleanVal;
                }
            }
            else if (frontMatch.Success && !cleanVal.Contains("{{A|") && !cleanVal.Contains("<!--") && !cleanVal.Contains(frontMatch.Groups["prefix"].Value.Trim()))
            {
                string frontPrefix = frontMatch.Groups["prefix"].Value;
                string vClean = cleanVal.TrimStart(':', ' ');
                lines[targetLineNum - 1] = frontPrefix + vClean;
            }
            else if (noteMatch.Success && !Regex.IsMatch(oldLine, @"^[:;*#\s]*\{\{"))
            {
                string prefix = noteMatch.Groups["prefix"].Value;
                string vClean = Regex.Replace(cleanVal, @"^[:;*#\s]+", "");
                lines[targetLineNum - 1] = prefix + vClean;
            }
            else if (stepMatch.Success)
            {
                string prefix = stepMatch.Groups["prefix"].Value;
                string vClean = Regex.Replace(cleanVal, @"^[:\s]*[#*]+\s*", "");
                lines[targetLineNum - 1] = prefix + vClean;
            }
            else if (hMatch.Success && !cleanVal.StartsWith("=="))
            {
                lines[targetLineNum - 1] = hMatch.Groups["prefix"].Value + cleanVal + hMatch.Groups["suffix"].Value;
            }
            else if (bMatch.Success && !cleanVal.Contains("{{"))
            {
                string templatePart = bMatch.Groups["template"].Value;
                lines[targetLineNum - 1] = cleanVal + " " + templatePart;
            }
            else if (pMatch.Success && !cleanVal.StartsWith("|"))
            {
                string prefix = pMatch.Groups["prefix"].Value;
                lines[targetLineNum - 1] = prefix + cleanVal;
            }
            else
            {
                lines[targetLineNum - 1] = cleanVal;
            }

            TxtEditorContent.Text = string.Join("\r\n", lines);
            _assistantAppliedAutoLines.Add(targetLineNum);
            _assistantAutoDrafts[targetLineNum] = cleanVal;

            if (targetBorder != null)
            {
                targetBorder.Opacity = 0.55;
            }
            if (viContainer != null)
            {
                viContainer.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#16a34a"));
            }

            ShowNotification(string.Format("Đã áp dụng dòng #{0} vào bài viết!", targetLineNum), "Dịch Tự Động", NotificationType.Success);
        }

        public void RevertSingleAutoRow(int targetLineNum)
        {
            if (TxtEditorContent == null || targetLineNum <= 0) return;

            if (!string.IsNullOrEmpty(_textBeforeAutoReplace))
            {
                string curText = TxtEditorContent.Text ?? "";
                string[] curLines = curText.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
                string[] oldLines = _textBeforeAutoReplace.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);
                int lineIdx = targetLineNum - 1;
                if (lineIdx >= 0 && lineIdx < curLines.Length && lineIdx < oldLines.Length)
                {
                    curLines[lineIdx] = oldLines[lineIdx];
                    TxtEditorContent.Text = string.Join("\r\n", curLines);
                }
            }

            _assistantAppliedAutoLines.Remove(targetLineNum);

            if (StackAutoRows != null)
            {
                foreach (UIElement child in StackAutoRows.Children)
                {
                    var b = child as Border;
                    if (b != null && b.Tag is AssistantAutoRowMeta)
                    {
                        var m = b.Tag as AssistantAutoRowMeta;
                        if (m.LineNum == targetLineNum)
                        {
                            b.Opacity = 1.0;
                            var g = b.Child as Grid;
                            if (g != null)
                            {
                                foreach (UIElement elem in g.Children)
                                {
                                    if (elem is Border && ((Border)elem).Child is TextBox)
                                    {
                                        ((Border)elem).BorderBrush = ThemeManager.CurrentTheme == AppTheme.Light ? _brushAutoTextBorderLight : _brushAutoTextBorderDark;
                                    }
                                }
                            }
                            break;
                        }
                    }
                }
            }

            ShowNotification(string.Format("Đã khôi phục dòng #{0}!", targetLineNum), "Dịch Tự Động", NotificationType.Success);
        }
    }
}

