using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Text.RegularExpressions;
using EtherEditorNative.Backend;

namespace EtherEditorNative.Views
{
    public partial class TranslateView : UserControl
    {
        private struct GlossaryCatDef
        {
            public string Id;
            public string Name;
            public GlossaryCatDef(string id, string name) { Id = id; Name = name; }
        }

        private readonly List<GlossaryCatDef> _glossaryCategoryDefs = new List<GlossaryCatDef>
        {
            new GlossaryCatDef("global", "Dùng chung"),
            new GlossaryCatDef("hsr", "Honkai: Star Rail"),
            new GlossaryCatDef("genshin", "Genshin Impact"),
            new GlossaryCatDef("zzz", "Zenless Zone Zero")
        };

        private Dictionary<string, bool> _glossaryCollapsedState = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        private string _drawerAddingCategory = null;
        private string _drawerEditingCategory = null;
        private string _drawerEditingKey = null;

        public void ShowModalGlossary()
        {
            ShowModalAssistant();
            SwitchRightDrawerTab("glossary");
            AnimateOpenAssistantDrawer(() =>
            {
                PopulateDrawerGlossaryCategories();
                RenderDrawerGlossaryUI();
                if (BtnRightTabGlossary != null)
                {
                    AnimateAssistantRightTabIndicator(BtnRightTabGlossary, true);
                }
                if (TxtDrawerGlossarySearch != null)
                {
                    TxtDrawerGlossarySearch.Focus();
                }
            });
        }

        private bool _isAssistantDrawerAnimating = false;

        private static void AnimateDrawerElementIn(FrameworkElement el, int delayMs = 0, double slideY = 6.0, int durationMs = 150, double finalOpacity = 1.0)
        {
            if (el == null) return;
            el.BeginAnimation(UIElement.OpacityProperty, null);
            el.RenderTransform = null;
            el.Opacity = 0.0;

            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var begin = delayMs > 0 ? TimeSpan.FromMilliseconds(delayMs) : TimeSpan.Zero;
            var dur = TimeSpan.FromMilliseconds(durationMs);

            var opAnim = new DoubleAnimation(0.0, finalOpacity, dur)
            {
                BeginTime = begin,
                EasingFunction = ease,
                FillBehavior = FillBehavior.Stop
            };
            opAnim.Completed += (s, e) =>
            {
                el.BeginAnimation(UIElement.OpacityProperty, null);
                el.RenderTransform = null;
                el.Opacity = finalOpacity;
            };

            if (Math.Abs(slideY) > 0.01)
            {
                var tt = new TranslateTransform(0, slideY);
                el.RenderTransform = tt;
                var yAnim = new DoubleAnimation(slideY, 0.0, dur)
                {
                    BeginTime = begin,
                    EasingFunction = ease,
                    FillBehavior = FillBehavior.Stop
                };
                tt.BeginAnimation(TranslateTransform.YProperty, yAnim);
            }

            el.BeginAnimation(UIElement.OpacityProperty, opAnim);
        }

        public void AnimateOpenAssistantDrawer(Action onCompleted = null)
        {
            if (BorderAssistantLookupPane == null || ColAssistantLookup == null) return;

            if (BorderAssistantLookupPane.Visibility == Visibility.Visible && BorderAssistantLookupPane.ActualWidth >= 395 && !_isAssistantDrawerAnimating)
            {
                if (onCompleted != null) onCompleted();
                return;
            }

            _isAssistantDrawerAnimating = true;
            BorderAssistantLookupPane.Visibility = Visibility.Visible;
            BorderAssistantLookupPane.ClipToBounds = true;
            ColAssistantLookup.Width = GridLength.Auto;

            if (BtnToggleAssistantLookup != null) BtnToggleAssistantLookup.IsChecked = true;

            double fromWidth = (BorderAssistantLookupPane.ActualWidth > 0 && BorderAssistantLookupPane.ActualWidth < 400)
                ? BorderAssistantLookupPane.ActualWidth
                : 0.0;

            var widthAnim = new DoubleAnimation
            {
                From = fromWidth,
                To = 400.0,
                Duration = TimeSpan.FromMilliseconds(220),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };

            var opacityAnim = new DoubleAnimation
            {
                From = fromWidth > 0 ? (fromWidth / 400.0) : 0.0,
                To = 1.0,
                Duration = TimeSpan.FromMilliseconds(200),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };

            widthAnim.Completed += (s, e) =>
            {
                BorderAssistantLookupPane.BeginAnimation(FrameworkElement.WidthProperty, null);
                BorderAssistantLookupPane.BeginAnimation(UIElement.OpacityProperty, null);
                BorderAssistantLookupPane.Width = 400.0;
                BorderAssistantLookupPane.Opacity = 1.0;
                _isAssistantDrawerAnimating = false;
                if (onCompleted != null) onCompleted();
            };

            BorderAssistantLookupPane.BeginAnimation(FrameworkElement.WidthProperty, widthAnim);
            BorderAssistantLookupPane.BeginAnimation(UIElement.OpacityProperty, opacityAnim);
        }

        public void AnimateCloseAssistantDrawer(Action onCompleted = null)
        {
            if (BorderAssistantLookupPane == null || ColAssistantLookup == null) return;

            if (BorderAssistantLookupPane.Visibility != Visibility.Visible && !_isAssistantDrawerAnimating)
            {
                if (onCompleted != null) onCompleted();
                return;
            }

            _isAssistantDrawerAnimating = true;
            BorderAssistantLookupPane.ClipToBounds = true;
            if (BtnToggleAssistantLookup != null) BtnToggleAssistantLookup.IsChecked = false;

            if (BorderAssistantRightTabIndicator != null)
            {
                BorderAssistantRightTabIndicator.BeginAnimation(UIElement.OpacityProperty, null);
                BorderAssistantRightTabIndicator.Opacity = 0.0;
            }

            double currentW = (BorderAssistantLookupPane.ActualWidth > 0) ? BorderAssistantLookupPane.ActualWidth : 400.0;

            var widthAnim = new DoubleAnimation
            {
                From = currentW,
                To = 0.0,
                Duration = TimeSpan.FromMilliseconds(180),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            };

            var opacityAnim = new DoubleAnimation
            {
                From = BorderAssistantLookupPane.Opacity > 0 ? BorderAssistantLookupPane.Opacity : 1.0,
                To = 0.0,
                Duration = TimeSpan.FromMilliseconds(160),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            };

            widthAnim.Completed += (s, e) =>
            {
                BorderAssistantLookupPane.BeginAnimation(FrameworkElement.WidthProperty, null);
                BorderAssistantLookupPane.BeginAnimation(UIElement.OpacityProperty, null);
                BorderAssistantLookupPane.Visibility = Visibility.Collapsed;
                BorderAssistantLookupPane.Width = 400.0;
                BorderAssistantLookupPane.Opacity = 1.0;
                ColAssistantLookup.Width = GridLength.Auto;
                _isAssistantDrawerAnimating = false;
                if (onCompleted != null) onCompleted();
            };

            BorderAssistantLookupPane.BeginAnimation(FrameworkElement.WidthProperty, widthAnim);
            BorderAssistantLookupPane.BeginAnimation(UIElement.OpacityProperty, opacityAnim);
        }

        private void BtnToggleAssistantLookup_Click(object sender, RoutedEventArgs e)
        {
            if (BorderAssistantLookupPane == null || ColAssistantLookup == null) return;
            bool isVisible = (BorderAssistantLookupPane.Visibility == Visibility.Visible && BorderAssistantLookupPane.ActualWidth > 50);

            if (isVisible)
            {
                AnimateCloseAssistantDrawer();
            }
            else
            {
                AnimateOpenAssistantDrawer(() =>
                {
                    PopulateInstalledGamesDropdown();
                    if (StackLookupResults != null && StackLookupResults.Children.Count == 0)
                    {
                        ResetLookupUI();
                    }
                    if (TxtLookupQuery != null)
                    {
                        TxtLookupQuery.Focus();
                        TxtLookupQuery.SelectAll();
                    }

                    Button activeBtn = GetActiveRightDrawerTabButton();
                    if (activeBtn != null)
                    {
                        AnimateAssistantRightTabIndicator(activeBtn, true);
                    }
                });
            }
        }

        public void OpenAssistantLookupPanel(string query)
        {
            SwitchRightDrawerTab(false);

            AnimateOpenAssistantDrawer(() =>
            {
                if (BtnRightTabDbLookup != null)
                {
                    AnimateAssistantRightTabIndicator(BtnRightTabDbLookup, true);
                }

                PopulateInstalledGamesDropdown();

                if (!string.IsNullOrEmpty(query))
                {
                    if (TxtLookupQuery != null) TxtLookupQuery.Text = query;
                    PerformLookupSearch(query, 1);
                }
                else
                {
                    if (StackLookupResults != null && StackLookupResults.Children.Count == 0)
                    {
                        ResetLookupUI();
                    }
                }

                if (TxtLookupQuery != null)
                {
                    TxtLookupQuery.Focus();
                    TxtLookupQuery.SelectAll();
                }
            });
        }

        private class LookupFlagItem
        {
            public string Phrase { get; set; }
            public bool IsDone { get; set; }
            public List<int> MatchedLineNums { get; set; }
        }

        private readonly List<LookupFlagItem> _lookupFlagQueue = new List<LookupFlagItem>();
        private int _activeLookupFlagIndex = -1;
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, Task<PaginatedSearchResult>> _lookupSearchCache
            = new System.Collections.Concurrent.ConcurrentDictionary<string, Task<PaginatedSearchResult>>(StringComparer.OrdinalIgnoreCase);

        private string GetCurrentLookupGameTag()
        {
            string selectedGame = "hsr";
            ComboBoxItem gameItem = CmbLookupGame != null ? CmbLookupGame.SelectedItem as ComboBoxItem : null;
            if (gameItem != null && gameItem.Tag != null) selectedGame = gameItem.Tag.ToString();
            return selectedGame;
        }

        private string GetCurrentLookupColumnTag()
        {
            string searchIn = "all";
            ComboBoxItem colItem = CmbLookupColumn != null ? CmbLookupColumn.SelectedItem as ComboBoxItem : null;
            if (colItem != null && colItem.Tag != null) searchIn = colItem.Tag.ToString();
            return searchIn;
        }

        private string NormalizeLookupDbQuery(string query)
        {
            string dbQuery = (query ?? "").Trim();
            if (!string.IsNullOrWhiteSpace(dbQuery) && Backend.LogicService.ContainsItemQuantity(dbQuery))
            {
                var chunks = Regex.Split(dbQuery, @"(;|\r?\n|,(?!\d))");
                if (chunks.Length > 0)
                {
                    var mName = Regex.Match(chunks[0], @"^(?<name>[^*]+?)(?:\s*\*\s*[\d,.\s]+)?$");
                    if (mName.Success && !string.IsNullOrWhiteSpace(mName.Groups["name"].Value))
                    {
                        dbQuery = mName.Groups["name"].Value.Trim();
                    }
                }
            }
            return dbQuery;
        }

        private Task<PaginatedSearchResult> SearchLookupCachedAsync(string selectedGame, string query, string searchIn, int page)
        {
            if (_dbService == null || string.IsNullOrWhiteSpace(query))
                return Task.FromResult<PaginatedSearchResult>(null);

            string dbQuery = NormalizeLookupDbQuery(query);
            string cacheKey = string.Format("{0}||{1}||{2}||{3}", selectedGame, searchIn, page, dbQuery.ToLowerInvariant());

            if (_lookupSearchCache.Count > 80)
            {
                _lookupSearchCache.Clear();
            }

            return _lookupSearchCache.GetOrAdd(cacheKey, _ =>
                Task.Run(() => _dbService.SearchGameDataPaginated(selectedGame, dbQuery, searchIn, false, page, _lookupPageSize))
            );
        }

        private void PrefetchLookupFlag(string phrase)
        {
            if (_dbService == null || string.IsNullOrWhiteSpace(phrase)) return;
            string g = GetCurrentLookupGameTag();
            string col = GetCurrentLookupColumnTag();
            var ignored = SearchLookupCachedAsync(g, phrase, col, 1);
        }

        public void AddLookupFlag(string rawPhrase)
        {
            string phrase = (rawPhrase ?? "").Trim();
            if (string.IsNullOrEmpty(phrase)) return;

            PrefetchLookupFlag(phrase);
            var matchedLines = FindMatchingProseCardsForTerm(phrase).Select(c => c.LineNum).ToList();

            int existingIdx = _lookupFlagQueue.FindIndex(x => string.Equals(x.Phrase, phrase, StringComparison.OrdinalIgnoreCase));
            if (existingIdx < 0)
            {
                _lookupFlagQueue.Add(new LookupFlagItem { Phrase = phrase, IsDone = false, MatchedLineNums = matchedLines });
                existingIdx = _lookupFlagQueue.Count - 1;
            }
            else
            {
                _lookupFlagQueue[existingIdx].MatchedLineNums = matchedLines;
            }

            if (matchedLines.Count > 1)
            {
                ShowNotification(string.Format("Cờ #{0} \"{1}\" đã tự gom {2} câu Văn bản thường.", existingIdx + 1, phrase, matchedLines.Count), "Cờ Tra Cứu", NotificationType.Info, 2200);
            }

            if (_activeLookupFlagIndex < 0 || _lookupFlagQueue.Count == 1)
            {
                SelectLookupFlag(existingIdx, false);
            }
            else
            {
                RefreshLookupFlagBarUI();
                SwitchRightDrawerTab("lookup");
                if (BorderAssistantLookupPane != null && BorderAssistantLookupPane.Visibility != Visibility.Visible)
                {
                    AnimateOpenAssistantDrawer();
                }
            }
        }

        private void SelectLookupFlag(int index, bool focusQueryBox = true)
        {
            if (index < 0 || index >= _lookupFlagQueue.Count) return;
            _activeLookupFlagIndex = index;
            RefreshLookupFlagBarUI();
            SwitchRightDrawerTab("lookup");
            ShowModalLookup(_lookupFlagQueue[index].Phrase, focusQueryBox);
        }

        private void CompleteActiveLookupFlagAndAdvance()
        {
            if (_activeLookupFlagIndex < 0 || _activeLookupFlagIndex >= _lookupFlagQueue.Count) return;
            _lookupFlagQueue[_activeLookupFlagIndex].IsDone = true;

            int nextIdx = -1;
            for (int step = 1; step <= _lookupFlagQueue.Count; step++)
            {
                int cand = (_activeLookupFlagIndex + step) % _lookupFlagQueue.Count;
                if (!_lookupFlagQueue[cand].IsDone)
                {
                    nextIdx = cand;
                    break;
                }
            }

            if (nextIdx >= 0 && nextIdx != _activeLookupFlagIndex)
            {
                SelectLookupFlag(nextIdx, false);
            }
            else
            {
                RefreshLookupFlagBarUI();
            }
        }

        private void RemoveLookupFlag(int index)
        {
            if (index < 0 || index >= _lookupFlagQueue.Count) return;
            _lookupFlagQueue.RemoveAt(index);
            if (_lookupFlagQueue.Count == 0)
            {
                _activeLookupFlagIndex = -1;
            }
            else if (_activeLookupFlagIndex >= _lookupFlagQueue.Count)
            {
                _activeLookupFlagIndex = _lookupFlagQueue.Count - 1;
            }
            RefreshLookupFlagBarUI();
        }

        private void RefreshLookupFlagBarUI()
        {
            if (BorderLookupFlagBar == null || WrapLookupFlags == null) return;
            WrapLookupFlags.Children.Clear();

            if (_lookupFlagQueue.Count == 0)
            {
                BorderLookupFlagBar.Visibility = Visibility.Collapsed;
                return;
            }

            bool wasCollapsed = BorderLookupFlagBar.Visibility != Visibility.Visible;
            BorderLookupFlagBar.Visibility = Visibility.Visible;
            if (wasCollapsed)
            {
                AnimateDrawerElementIn(BorderLookupFlagBar, 0, -4.0, 160);
            }
            bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;

            if (TxtLookupFlagHeader != null)
            {
                int doneCount = _lookupFlagQueue.Count(x => x.IsDone);
                TxtLookupFlagHeader.Text = _activeLookupFlagIndex >= 0
                    ? string.Format("Cờ tra cứu ({0}/{1} • xong {2})", _activeLookupFlagIndex + 1, _lookupFlagQueue.Count, doneCount)
                    : string.Format("Cờ tra cứu ({0})", _lookupFlagQueue.Count);
            }
            if (BtnPrevLookupFlag != null) BtnPrevLookupFlag.IsEnabled = _lookupFlagQueue.Count > 1;
            if (BtnNextLookupFlag != null) BtnNextLookupFlag.IsEnabled = _lookupFlagQueue.Count > 1;

            for (int i = 0; i < _lookupFlagQueue.Count; i++)
            {
                int idx = i;
                var item = _lookupFlagQueue[i];
                string phrase = item.Phrase;
                bool isActive = (i == _activeLookupFlagIndex);
                bool isDone = item.IsDone;

                string bgHex = isActive
                    ? (isLight ? "#dbeafe" : "#1e3a5f")
                    : (isDone ? (isLight ? "#dcfce7" : "#143321") : (isLight ? "#f1f5f9" : "#222530"));
                string borderHex = isActive
                    ? "#0284c7"
                    : (isDone ? "#16a34a" : (isLight ? "#cbd5e1" : "#3f4454"));
                string badgeHex = isActive ? "#0284c7" : (isDone ? "#16a34a" : "#d97706");
                int matchCount = item.MatchedLineNums != null ? item.MatchedLineNums.Count : 0;
                string matchHint = matchCount > 1
                    ? string.Format("\nTự gom {0} câu Văn bản thường ({1}{2})",
                        matchCount,
                        string.Join(", ", item.MatchedLineNums.Take(8).Select(n => "#" + n)),
                        matchCount > 8 ? ", ..." : "")
                    : "";

                var pill = new Border
                {
                    CornerRadius = new CornerRadius(5),
                    Margin = new Thickness(0, 0, 5, 4),
                    Padding = new Thickness(6, 3, 5, 3),
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand,
                    Opacity = (isDone && !isActive) ? 0.65 : 1.0,
                    Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(bgHex)),
                    BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(borderHex)),
                    ToolTip = string.Format("Cờ #{0}: {1}{2}\n(Nhấn để tra cứu • Ctrl+M để cắm cờ mới • Alt+◀/▶ chuyển cờ)", idx + 1, phrase, matchHint)
                };

                var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

                var badge = new Border
                {
                    CornerRadius = new CornerRadius(3),
                    MinWidth = 18,
                    Padding = new Thickness(4, 0, 4, 0),
                    Margin = new Thickness(0, 0, 5, 0),
                    Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(badgeHex)),
                    Child = new TextBlock
                    {
                        Text = isDone ? string.Format("✓{0}", idx + 1) : (idx + 1).ToString(),
                        Foreground = Brushes.White,
                        FontSize = 10,
                        FontWeight = FontWeights.Bold,
                        TextAlignment = TextAlignment.Center
                    }
                };
                sp.Children.Add(badge);

                string shortText = phrase.Length > 22 ? (phrase.Substring(0, 20) + "…") : phrase;
                sp.Children.Add(new TextBlock
                {
                    Text = shortText,
                    Foreground = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0f172a")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#e2e8f0")),
                    FontSize = 10.5,
                    FontWeight = FontWeights.Medium,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, matchCount > 1 ? 3 : 5, 0)
                });
                if (matchCount > 1)
                {
                    sp.Children.Add(new TextBlock
                    {
                        Text = string.Format("×{0}", matchCount),
                        Foreground = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#6d28d9")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#c4b5fd")),
                        FontSize = 10,
                        FontWeight = FontWeights.Bold,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(0, 0, 5, 0)
                    });
                }

                var closeBtn = new TextBlock
                {
                    Text = "✕",
                    Foreground = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#64748b")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#94a3b8")),
                    FontSize = 9.5,
                    VerticalAlignment = VerticalAlignment.Center,
                    Cursor = Cursors.Hand,
                    ToolTip = "Bỏ cờ này"
                };
                closeBtn.MouseLeftButtonDown += (s, ev) =>
                {
                    ev.Handled = true;
                    RemoveLookupFlag(idx);
                };
                sp.Children.Add(closeBtn);

                pill.Child = sp;
                pill.MouseLeftButtonDown += (s, ev) =>
                {
                    if (!ev.Handled) SelectLookupFlag(idx, false);
                };

                WrapLookupFlags.Children.Add(pill);
                if (isActive)
                {
                    AnimateDrawerElementIn(pill, 0, 0.0, 120, 1.0);
                    var activePill = pill;
                    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
                    {
                        activePill.BringIntoView();
                    }));
                }
            }
        }

        private void BtnPrevLookupFlag_Click(object sender, RoutedEventArgs e)
        {
            if (_lookupFlagQueue.Count == 0) return;
            int next = _activeLookupFlagIndex <= 0 ? _lookupFlagQueue.Count - 1 : _activeLookupFlagIndex - 1;
            SelectLookupFlag(next, false);
        }

        private void BtnNextLookupFlag_Click(object sender, RoutedEventArgs e)
        {
            if (_lookupFlagQueue.Count == 0) return;
            int next = (_activeLookupFlagIndex + 1) % _lookupFlagQueue.Count;
            SelectLookupFlag(next, false);
        }

        private void BtnClearLookupFlags_Click(object sender, RoutedEventArgs e)
        {
            _lookupFlagQueue.Clear();
            _activeLookupFlagIndex = -1;
            _lookupSearchCache.Clear();
            RefreshLookupFlagBarUI();
        }

        public void ShowModalLookup(string initialQuery = null, bool focusQueryBox = true)
        {
            if (BorderModalAssistant == null || BorderModalAssistant.Visibility != Visibility.Visible)
            {
                ShowModalAssistant("auto");
            }

            AnimateOpenAssistantDrawer(() =>
            {
                PopulateInstalledGamesDropdown();

                if (!string.IsNullOrEmpty(initialQuery))
                {
                    if (TxtLookupQuery != null)
                    {
                        TxtLookupQuery.Text = initialQuery;
                        TxtLookupQuery.CaretIndex = 0;
                        TxtLookupQuery.ScrollToHome();
                    }
                    PerformLookupSearch(initialQuery, 1);
                }
                else
                {
                    string q = TxtLookupQuery != null ? TxtLookupQuery.Text.Trim() : "";
                    if (!string.IsNullOrEmpty(q))
                    {
                        PerformLookupSearch(q, 1);
                    }
                    else
                    {
                        ResetLookupUI();
                    }
                }

                if (focusQueryBox && TxtLookupQuery != null)
                {
                    TxtLookupQuery.Focus();
                    TxtLookupQuery.SelectAll();
                }
            });
        }

        public void PopulateInstalledGamesDropdown()
        {
            if (CmbLookupGame == null) return;

            string currentSelectedTag = null;
            ComboBoxItem curItem = CmbLookupGame.SelectedItem as ComboBoxItem;
            if (curItem != null && curItem.Tag != null)
            {
                currentSelectedTag = curItem.Tag.ToString();
            }

            var installedGames = _dbService != null ? _dbService.GetInstalledGames() : new List<GameRecord>();

            CmbLookupGame.SelectionChanged -= OnLookupFilterChanged;
            CmbLookupGame.Items.Clear();

            if (installedGames != null && installedGames.Count > 0)
            {
                ComboBoxItem firstItem = null;
                ComboBoxItem matchedItem = null;

                foreach (var g in installedGames)
                {
                    var item = new ComboBoxItem
                    {
                        Content = g.FullName,
                        Tag = g.GameId
                    };
                    CmbLookupGame.Items.Add(item);
                    if (firstItem == null) firstItem = item;
                    if (currentSelectedTag != null && g.GameId.Equals(currentSelectedTag, StringComparison.OrdinalIgnoreCase))
                    {
                        matchedItem = item;
                    }
                }

                if (installedGames.Count > 1)
                {
                    var allItem = new ComboBoxItem
                    {
                        Content = "Tất cả Game",
                        Tag = "all"
                    };
                    CmbLookupGame.Items.Add(allItem);
                    if (currentSelectedTag != null && currentSelectedTag.Equals("all", StringComparison.OrdinalIgnoreCase))
                    {
                        matchedItem = allItem;
                    }
                }

                CmbLookupGame.SelectedItem = matchedItem ?? firstItem;
            }
            else
            {
                var emptyItem = new ComboBoxItem { Content = "Chưa có CSDL game nào", Tag = "", IsEnabled = false };
                CmbLookupGame.Items.Add(emptyItem);
                CmbLookupGame.SelectedItem = emptyItem;
            }

            CmbLookupGame.SelectionChanged += OnLookupFilterChanged;
        }


        private void TxtDrawerGlossarySearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (TxtDrawerGlossarySearchPlaceholder != null && TxtDrawerGlossarySearch != null)
            {
                TxtDrawerGlossarySearchPlaceholder.Visibility = string.IsNullOrEmpty(TxtDrawerGlossarySearch.Text) ? Visibility.Visible : Visibility.Collapsed;
            }
            RenderDrawerGlossaryUI();
        }

        private void OnDrawerGlossaryCategoryChanged(object sender, SelectionChangedEventArgs e)
        {
            _drawerAddingCategory = null;
            _drawerEditingCategory = null;
            _drawerEditingKey = null;
            RenderDrawerGlossaryUI();
        }

        public void PopulateDrawerGlossaryCategories()
        {
            if (CmbDrawerGlossaryCategory == null) return;
            string prevSelected = null;
            var curItem = CmbDrawerGlossaryCategory.SelectedItem as ComboBoxItem;
            if (curItem != null && curItem.Tag != null)
            {
                prevSelected = curItem.Tag.ToString();
            }

            CmbDrawerGlossaryCategory.SelectionChanged -= OnDrawerGlossaryCategoryChanged;
            CmbDrawerGlossaryCategory.Items.Clear();

            ComboBoxItem selectedItem = null;
            ComboBoxItem firstItem = null;
            string selG = GetSelectedGameId();
            string curGame = !string.IsNullOrEmpty(selG) ? selG.ToLower() : "hsr";

            foreach (var catDef in _glossaryCategoryDefs)
            {
                var item = new ComboBoxItem
                {
                    Content = catDef.Name,
                    Tag = catDef.Id
                };
                CmbDrawerGlossaryCategory.Items.Add(item);
                if (firstItem == null) firstItem = item;

                if (prevSelected != null && catDef.Id.Equals(prevSelected, StringComparison.OrdinalIgnoreCase))
                {
                    selectedItem = item;
                }
                else if (selectedItem == null && catDef.Id.Equals(curGame, StringComparison.OrdinalIgnoreCase))
                {
                    selectedItem = item;
                }
            }

            CmbDrawerGlossaryCategory.SelectedItem = selectedItem ?? firstItem;
            CmbDrawerGlossaryCategory.SelectionChanged += OnDrawerGlossaryCategoryChanged;
        }

        public void RenderDrawerGlossaryUI()
        {
            if (StackDrawerGlossaryItems == null) return;
            StackDrawerGlossaryItems.Children.Clear();

            string search = TxtDrawerGlossarySearch != null ? TxtDrawerGlossarySearch.Text.Trim().ToLower() : "";
            string selectedCat = "hsr";
            if (CmbDrawerGlossaryCategory != null)
            {
                var catItem = CmbDrawerGlossaryCategory.SelectedItem as ComboBoxItem;
                if (catItem != null && catItem.Tag != null)
                {
                    selectedCat = catItem.Tag.ToString().ToLower();
                }
            }

            var categorizedData = GlossaryService.Instance.GetCategorizedGlossary();
            bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;

            foreach (var catDef in _glossaryCategoryDefs)
            {
                string catId = catDef.Id.ToLower();
                if (!selectedCat.Equals(catId, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                Dictionary<string, string> termDict;
                if (!categorizedData.TryGetValue(catId, out termDict) || termDict == null)
                {
                    termDict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                }

                var filteredKeys = new List<string>();
                foreach (var k in termDict.Keys)
                {
                    string v = termDict[k] ?? "";
                    if (string.IsNullOrEmpty(search) || k.ToLower().Contains(search) || v.ToLower().Contains(search))
                    {
                        filteredKeys.Add(k);
                    }
                }
                filteredKeys.Sort();

                // Category Header Badge with "+ Thêm" button
                var catHeaderBorder = new Border
                {
                    Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#e2e8f0" : "#22232a")),
                    BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#cbd5e1" : "#2e303b")),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(10, 6, 8, 6),
                    Margin = new Thickness(0, 4, 0, 4)
                };

                var catHeaderGrid = new Grid();
                catHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                catHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var catHeaderTxt = new TextBlock
                {
                    Text = string.Format("📁 {0} ({1})", catDef.Name, filteredKeys.Count),
                    Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#0f172a" : "#f1f5f9")),
                    FontSize = 11.5,
                    FontWeight = FontWeights.Bold,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(catHeaderTxt, 0);

                var catActionStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

                var btnExportGl = new Button
                {
                    Content = "⬆ Xuất",
                    Style = (Style)FindResource("VsLightSecondaryBtn"),
                    Height = 22,
                    Padding = new Thickness(6, 0, 6, 0),
                    Margin = new Thickness(0, 0, 4, 0),
                    FontSize = 10.5,
                    ToolTip = "Xuất từ điển ưu tiên ra tệp JSON để đồng bộ",
                    VerticalAlignment = VerticalAlignment.Center
                };
                btnExportGl.Click += (s, e) =>
                {
                    try
                    {
                        var dlg = new Microsoft.Win32.SaveFileDialog
                        {
                            Title = "Xuất từ điển ưu tiên",
                            Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*",
                            FileName = "ether_glossary_sync.json"
                        };
                        if (dlg.ShowDialog() == true)
                        {
                            var ser = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                            string json = ser.Serialize(GlossaryService.Instance.GetCategorizedGlossary());
                            System.IO.File.WriteAllText(dlg.FileName, json, System.Text.Encoding.UTF8);
                            ShowNotification("Đã xuất từ điển ưu tiên thành công!", "Đồng Bộ Từ Điển", NotificationType.Success);
                        }
                    }
                    catch (Exception ex)
                    {
                        ShowNotification("Lỗi xuất từ điển: " + ex.Message, "Đồng Bộ Từ Điển", NotificationType.Error);
                    }
                };

                var btnImportGl = new Button
                {
                    Content = "⬇ Đồng bộ",
                    Style = (Style)FindResource("VsLightSecondaryBtn"),
                    Height = 22,
                    Padding = new Thickness(6, 0, 6, 0),
                    Margin = new Thickness(0, 0, 4, 0),
                    FontSize = 10.5,
                    ToolTip = "Nhập và gộp từ điển ưu tiên từ tệp JSON",
                    VerticalAlignment = VerticalAlignment.Center
                };
                btnImportGl.Click += (s, e) =>
                {
                    try
                    {
                        var dlg = new Microsoft.Win32.OpenFileDialog
                        {
                            Title = "Nhập & đồng bộ từ điển ưu tiên",
                            Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*"
                        };
                        if (dlg.ShowDialog() == true)
                        {
                            string json = System.IO.File.ReadAllText(dlg.FileName, System.Text.Encoding.UTF8);
                            var ser = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                            int synced = 0;
                            var nested = ser.Deserialize<Dictionary<string, Dictionary<string, string>>>(json);
                            if (nested != null)
                            {
                                foreach (var catKvp in nested)
                                {
                                    if (catKvp.Value == null) continue;
                                    foreach (var termKvp in catKvp.Value)
                                    {
                                        if (!string.IsNullOrWhiteSpace(termKvp.Key) && !string.IsNullOrWhiteSpace(termKvp.Value))
                                        {
                                            GlossaryService.Instance.AddTermToCategory(catKvp.Key, termKvp.Key.Trim(), termKvp.Value.Trim());
                                            synced++;
                                        }
                                    }
                                }
                            }
                            GlossaryService.Instance.SaveCategorizedGlossary();
                            RenderDrawerGlossaryUI();
                            ShowNotification(string.Format("Đã đồng bộ {0} thuật ngữ vào từ điển ưu tiên!", synced), "Đồng Bộ Từ Điển", NotificationType.Success);
                        }
                    }
                    catch (Exception ex)
                    {
                        ShowNotification("Lỗi đồng bộ từ điển: " + ex.Message, "Đồng Bộ Từ Điển", NotificationType.Error);
                    }
                };

                var btnAddInCat = new Button
                {
                    Content = "+ Thêm",
                    Style = (Style)FindResource("VsLightPrimaryBtn"),
                    Height = 22,
                    Padding = new Thickness(8, 0, 8, 0),
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold,
                    ToolTip = "Thêm thuật ngữ mới vào mục " + catDef.Name,
                    VerticalAlignment = VerticalAlignment.Center
                };
                string catForAdd = catId;
                btnAddInCat.Click += (s, e) =>
                {
                    if (_drawerAddingCategory == catForAdd)
                    {
                        _drawerAddingCategory = null;
                    }
                    else
                    {
                        _drawerAddingCategory = catForAdd;
                        _drawerEditingCategory = null;
                        _drawerEditingKey = null;
                    }
                    RenderDrawerGlossaryUI();
                };
                catActionStack.Children.Add(btnExportGl);
                catActionStack.Children.Add(btnImportGl);
                catActionStack.Children.Add(btnAddInCat);
                Grid.SetColumn(catActionStack, 1);

                catHeaderGrid.Children.Add(catHeaderTxt);
                catHeaderGrid.Children.Add(catActionStack);
                catHeaderBorder.Child = catHeaderGrid;
                StackDrawerGlossaryItems.Children.Add(catHeaderBorder);

                // Khung nhập thêm mới khi bấm "+ Thêm" (Mở trong hàng)
                if (_drawerAddingCategory == catId)
                {
                    var addBorder = new Border
                    {
                        Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#f0fdf4" : "#14231b")),
                        BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#86efac" : "#166534")),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(4),
                        Padding = new Thickness(6, 4, 6, 4),
                        Margin = new Thickness(0, 0, 0, 4)
                    };

                    var addGrid = new Grid();
                    addGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    addGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    addGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    var txtNewEn = new TextBox
                    {
                        Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#ffffff" : "#1a1a20")),
                        Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#0284c7" : "#38bdf8")),
                        BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#cbd5e1" : "#3b3d4a")),
                        BorderThickness = new Thickness(1),
                        FontSize = 11.5,
                        FontWeight = FontWeights.SemiBold,
                        Padding = new Thickness(6, 4, 6, 4),
                        Margin = new Thickness(0, 0, 4, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        ToolTip = "Thuật ngữ Tiếng Anh"
                    };
                    Grid.SetColumn(txtNewEn, 0);

                    var txtNewVi = new TextBox
                    {
                        Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#ffffff" : "#1a1a20")),
                        Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#16a34a" : "#4ade80")),
                        BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#cbd5e1" : "#3b3d4a")),
                        BorderThickness = new Thickness(1),
                        FontSize = 11.5,
                        Padding = new Thickness(6, 4, 6, 4),
                        Margin = new Thickness(0, 0, 6, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        ToolTip = "Bản dịch Tiếng Việt"
                    };
                    Grid.SetColumn(txtNewVi, 1);

                    var addBtnStack = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        VerticalAlignment = VerticalAlignment.Center
                    };

                    var btnSaveAdd = new Button
                    {
                        Content = "✓",
                        Style = (Style)FindResource("VsLightPrimaryBtn"),
                        Height = 26,
                        Width = 28,
                        FontSize = 12,
                        FontWeight = FontWeights.Bold,
                        Padding = new Thickness(0),
                        Margin = new Thickness(0, 0, 4, 0),
                        ToolTip = "Thêm từ mới (Enter)"
                    };

                    var btnCancelAdd = new Button
                    {
                        Content = "✕",
                        Style = (Style)FindResource("VsLightSecondaryBtn"),
                        Height = 26,
                        Width = 28,
                        FontSize = 11,
                        Padding = new Thickness(0),
                        ToolTip = "Hủy (Esc)"
                    };

                    string addTargetCat = catId;
                    Action doSaveAdd = () =>
                    {
                        string en = txtNewEn.Text.Trim();
                        string vi = txtNewVi.Text.Trim();
                        if (string.IsNullOrEmpty(en) || string.IsNullOrEmpty(vi))
                        {
                            ShowNotification("Vui lòng nhập cả Tiếng Anh và Tiếng Việt!", "Từ Điển Ưu Tiên", NotificationType.Warning, 2500);
                            return;
                        }
                        GlossaryService.Instance.AddTermToCategory(addTargetCat, en, vi);
                        OnGlossaryUpdated();
                        _drawerAddingCategory = null;
                        RenderDrawerGlossaryUI();

                        ShowNotification(string.Format("✓ Đã thêm '{0}' → '{1}' ({2})", en, vi, catDef.Name), "Từ Điển Ưu Tiên", NotificationType.Success, 2500);
                    };

                    Action doCancelAdd = () =>
                    {
                        _drawerAddingCategory = null;
                        RenderDrawerGlossaryUI();
                    };

                    btnSaveAdd.Click += (s, e) => doSaveAdd();
                    btnCancelAdd.Click += (s, e) => doCancelAdd();

                    KeyEventHandler onAddKeyDown = (s, e) =>
                    {
                        if (e.Key == Key.Enter)
                        {
                            e.Handled = true;
                            doSaveAdd();
                        }
                        else if (e.Key == Key.Escape)
                        {
                            e.Handled = true;
                            doCancelAdd();
                        }
                    };
                    txtNewEn.KeyDown += onAddKeyDown;
                    txtNewVi.KeyDown += onAddKeyDown;

                    addBtnStack.Children.Add(btnSaveAdd);
                    addBtnStack.Children.Add(btnCancelAdd);
                    Grid.SetColumn(addBtnStack, 2);

                    addGrid.Children.Add(txtNewEn);
                    addGrid.Children.Add(txtNewVi);
                    addGrid.Children.Add(addBtnStack);

                    addBorder.Child = addGrid;
                    StackDrawerGlossaryItems.Children.Add(addBorder);

                    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, new Action(() =>
                    {
                        txtNewEn.Focus();
                    }));
                }

                if (filteredKeys.Count == 0 && _drawerAddingCategory != catId)
                {
                    var emptyNotice = new Border
                    {
                        Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#f8fafc" : "#18181c")),
                        BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#e2e8f0" : "#2d2d2d")),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(5),
                        Padding = new Thickness(12, 14, 12, 14),
                        Margin = new Thickness(0, 2, 0, 6)
                    };
                    var emptyTxt = new TextBlock
                    {
                        Text = string.IsNullOrEmpty(search) ? "Chưa có thuật ngữ nào. Bấm '+ Thêm' để thêm từ mới." : "Không tìm thấy thuật ngữ phù hợp với từ khóa.",
                        Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#64748b" : "#80848e")),
                        FontSize = 11,
                        FontStyle = FontStyles.Italic,
                        TextAlignment = TextAlignment.Center
                    };
                    emptyNotice.Child = emptyTxt;
                    StackDrawerGlossaryItems.Children.Add(emptyNotice);
                }

                int rowIndex = 0;
                foreach (var sourceKey in filteredKeys)
                {
                    string targetVal = termDict[sourceKey];
                    bool isEditingThis = (_drawerEditingCategory == catId && _drawerEditingKey == sourceKey);

                    if (isEditingThis)
                    {
                        var rowBorder = new Border
                        {
                            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#eff6ff" : "#132338")),
                            BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#38bdf8" : "#0284c7")),
                            BorderThickness = new Thickness(1),
                            CornerRadius = new CornerRadius(4),
                            Padding = new Thickness(6, 4, 6, 4),
                            Margin = new Thickness(0, 0, 0, 4)
                        };

                        var rowGrid = new Grid();
                        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                        var txtEditEn = new TextBox
                        {
                            Text = sourceKey,
                            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#ffffff" : "#1a1a20")),
                            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#0284c7" : "#38bdf8")),
                            BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#bfdbfe" : "#1e3a5f")),
                            BorderThickness = new Thickness(1),
                            FontSize = 11.5,
                            FontWeight = FontWeights.SemiBold,
                            Padding = new Thickness(6, 4, 6, 4),
                            Margin = new Thickness(0, 0, 4, 0),
                            VerticalAlignment = VerticalAlignment.Center,
                            ToolTip = "Thuật ngữ Tiếng Anh (Enter để Lưu, Esc để Hủy)"
                        };
                        Grid.SetColumn(txtEditEn, 0);

                        var txtEditVi = new TextBox
                        {
                            Text = targetVal,
                            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#ffffff" : "#1a1a20")),
                            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#16a34a" : "#4ade80")),
                            BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#bbf7d0" : "#143823")),
                            BorderThickness = new Thickness(1),
                            FontSize = 11.5,
                            Padding = new Thickness(6, 4, 6, 4),
                            Margin = new Thickness(0, 0, 6, 0),
                            VerticalAlignment = VerticalAlignment.Center,
                            ToolTip = "Bản dịch Tiếng Việt (Enter để Lưu, Esc để Hủy)"
                        };
                        Grid.SetColumn(txtEditVi, 1);

                        var btnStack = new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            VerticalAlignment = VerticalAlignment.Center
                        };

                        var btnSave = new Button
                        {
                            Content = "✓",
                            Style = (Style)FindResource("VsLightPrimaryBtn"),
                            Height = 26,
                            Width = 28,
                            FontSize = 12,
                            FontWeight = FontWeights.Bold,
                            Padding = new Thickness(0),
                            Margin = new Thickness(0, 0, 4, 0),
                            ToolTip = "Lưu thay đổi (Enter)"
                        };

                        var btnCancel = new Button
                        {
                            Content = "✕",
                            Style = (Style)FindResource("VsLightSecondaryBtn"),
                            Height = 26,
                            Width = 28,
                            FontSize = 11,
                            Padding = new Thickness(0),
                            ToolTip = "Hủy (Esc)"
                        };

                        string origSourceKey = sourceKey;
                        string editCat = catId;
                        Action doSave = () =>
                        {
                            string newEn = txtEditEn.Text.Trim();
                            string newVi = txtEditVi.Text.Trim();
                            if (string.IsNullOrEmpty(newEn) || string.IsNullOrEmpty(newVi))
                            {
                                ShowNotification("Vui lòng nhập đầy đủ Tiếng Anh và Tiếng Việt!", "Từ Điển Ưu Tiên", NotificationType.Warning, 2500);
                                return;
                            }
                            if (!origSourceKey.Equals(newEn, StringComparison.OrdinalIgnoreCase))
                            {
                                GlossaryService.Instance.RemoveTermFromCategory(editCat, origSourceKey);
                            }
                            GlossaryService.Instance.AddTermToCategory(editCat, newEn, newVi);
                            OnGlossaryUpdated();
                            _drawerEditingCategory = null;
                            _drawerEditingKey = null;
                            RenderDrawerGlossaryUI();
    
                            ShowNotification(string.Format("✓ Đã cập nhật '{0}' → '{1}'", newEn, newVi), "Từ Điển Ưu Tiên", NotificationType.Success, 2500);
                        };

                        Action doCancel = () =>
                        {
                            _drawerEditingCategory = null;
                            _drawerEditingKey = null;
                            RenderDrawerGlossaryUI();
                        };

                        btnSave.Click += (s, e) => doSave();
                        btnCancel.Click += (s, e) => doCancel();

                        KeyEventHandler onKeyDown = (s, e) =>
                        {
                            if (e.Key == Key.Enter)
                            {
                                e.Handled = true;
                                doSave();
                            }
                            else if (e.Key == Key.Escape)
                            {
                                e.Handled = true;
                                doCancel();
                            }
                        };
                        txtEditEn.KeyDown += onKeyDown;
                        txtEditVi.KeyDown += onKeyDown;

                        btnStack.Children.Add(btnSave);
                        btnStack.Children.Add(btnCancel);
                        Grid.SetColumn(btnStack, 2);

                        rowGrid.Children.Add(txtEditEn);
                        rowGrid.Children.Add(txtEditVi);
                        rowGrid.Children.Add(btnStack);

                        rowBorder.Child = rowGrid;
                        StackDrawerGlossaryItems.Children.Add(rowBorder);

                        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, new Action(() =>
                        {
                            txtEditVi.Focus();
                            txtEditVi.SelectAll();
                        }));
                    }
                    else
                    {
                        var rowBorder = new Border
                        {
                            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(
                                isLight ? (rowIndex % 2 == 0 ? "#ffffff" : "#f8fafc") : (rowIndex % 2 == 0 ? "#18181c" : "#1e1e24"))),
                            BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#e2e8f0" : "#2d2d2d")),
                            BorderThickness = new Thickness(1),
                            CornerRadius = new CornerRadius(4),
                            Padding = new Thickness(8, 6, 8, 6),
                            Margin = new Thickness(0, 0, 0, 4)
                        };

                        var rowGrid = new Grid();
                        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                        var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                        var txtEn = new TextBlock
                        {
                            Text = sourceKey,
                            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#0284c7" : "#38bdf8")),
                            FontSize = 11.5,
                            FontWeight = FontWeights.SemiBold,
                            TextWrapping = TextWrapping.Wrap
                        };
                        var txtVi = new TextBlock
                        {
                            Text = "→ " + targetVal,
                            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#16a34a" : "#4ade80")),
                            FontSize = 11.5,
                            TextWrapping = TextWrapping.Wrap,
                            Margin = new Thickness(0, 2, 0, 0)
                        };
                        textStack.Children.Add(txtEn);
                        textStack.Children.Add(txtVi);
                        Grid.SetColumn(textStack, 0);

                        var btnStack = new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            VerticalAlignment = VerticalAlignment.Center,
                            Margin = new Thickness(6, 0, 0, 0)
                        };

                        var btnEdit = new Button
                        {
                            Content = "✏️",
                            ToolTip = "Chỉnh sửa thuật ngữ này",
                            Style = (Style)FindResource("VsLightSecondaryBtn"),
                            Height = 24,
                            Padding = new Thickness(6, 0, 6, 0),
                            Margin = new Thickness(0, 0, 4, 0)
                        };
                        string capturedKey = sourceKey;
                        string capturedCat = catId;
                        btnEdit.Click += (s, ev) =>
                        {
                            _drawerEditingCategory = capturedCat;
                            _drawerEditingKey = capturedKey;
                            _drawerAddingCategory = null;
                            RenderDrawerGlossaryUI();
                        };

                        var btnDelete = new Button
                        {
                            Content = "🗑️",
                            ToolTip = "Xóa thuật ngữ này khỏi Từ điển ưu tiên",
                            Style = (Style)FindResource("VsLightSecondaryBtn"),
                            Height = 24,
                            Padding = new Thickness(6, 0, 6, 0)
                        };
                        btnDelete.Click += (s, ev) =>
                        {
                            GlossaryService.Instance.RemoveTermFromCategory(capturedCat, capturedKey);
                            OnGlossaryUpdated();
                            RenderDrawerGlossaryUI();
    
                            ShowNotification(string.Format("✓ Đã xóa '{0}' khỏi Từ điển ưu tiên", capturedKey), "Từ Điển Ưu Tiên", NotificationType.Info, 2500);
                        };

                        btnStack.Children.Add(btnEdit);
                        btnStack.Children.Add(btnDelete);
                        Grid.SetColumn(btnStack, 1);

                        rowGrid.Children.Add(textStack);
                        rowGrid.Children.Add(btnStack);
                        rowBorder.Child = rowGrid;
                        StackDrawerGlossaryItems.Children.Add(rowBorder);
                        rowIndex++;
                    }
                }
            }

            int animCount = Math.Min(StackDrawerGlossaryItems.Children.Count, 16);
            for (int gAnimIdx = 0; gAnimIdx < animCount; gAnimIdx++)
            {
                var fe = StackDrawerGlossaryItems.Children[gAnimIdx] as FrameworkElement;
                if (fe != null) AnimateDrawerElementIn(fe, gAnimIdx * 12, 4.0, 130);
            }
        }

        private int _lookupCurrentPage = 1;
        private readonly int _lookupPageSize = 10;

        // ponytail: Reusable state panel for lookup (empty result / initial prompt / error) matching PaneAssistantEmpty aesthetic
        private FrameworkElement CreateLookupStatePanel(string iconData, string title, string description, string actionText = null, Action actionClick = null)
        {
            bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;
            var panel = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(20, 50, 20, 24)
            };

            var badge = new Border
            {
                Width = 54,
                Height = 54,
                CornerRadius = new CornerRadius(27),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#f1f5f9" : "#131418")),
                BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#cbd5e1" : "#26262b")),
                BorderThickness = new Thickness(1.5),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 16)
            };

            var iconPath = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(iconData),
                Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#0284c7" : "#64748b")),
                Width = 22,
                Height = 22,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            badge.Child = iconPath;
            panel.Children.Add(badge);

            var txtTitle = new TextBlock
            {
                Text = title,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#0f172a" : "#f1f5f9")),
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 0, 0, 6)
            };
            panel.Children.Add(txtTitle);

            var txtDesc = new TextBlock
            {
                Text = description,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#475569" : "#80848e")),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                LineHeight = 18,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                HorizontalAlignment = HorizontalAlignment.Center,
                MaxWidth = 320
            };
            panel.Children.Add(txtDesc);

            if (!string.IsNullOrEmpty(actionText) && actionClick != null)
            {
                var btnAction = new Button
                {
                    Content = actionText,
                    Style = TryFindResource("VsLightPrimaryBtn") as Style,
                    Height = 28,
                    Padding = new Thickness(14, 0, 14, 0),
                    Margin = new Thickness(0, 14, 0, 0),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Cursor = Cursors.Hand
                };
                btnAction.Click += (s, e) => actionClick();
                panel.Children.Add(btnAction);
            }

            AnimateDrawerElementIn(panel, 0, 5.0, 150);
            return panel;
        }

        private void ResetLookupUI()
        {
            if (StackLookupResults != null)
            {
                StackLookupResults.Children.Clear();
                StackLookupResults.Children.Add(CreateLookupStatePanel(
                    "M11 2a9 9 0 1 0 5.618 16.032l4.675 4.675a1 1 0 0 0 1.414-1.414l-4.675-4.675A9 9 0 0 0 11 2zm-7 9a7 7 0 1 1 14 0 7 7 0 0 1-14 0z",
                    "Tra cứu CSDL TextMap",
                    "Nhập từ khóa vào ô trên và bấm 'Tìm' (hoặc Enter) để tra cứu thuật ngữ, câu thoại và ID game."
                ));
            }

            if (StackLookupPagination != null)
            {
                StackLookupPagination.Children.Clear();
            }

            if (TxtLookupSummary != null)
            {
                TxtLookupSummary.Text = "Sẵn sàng tra cứu";
            }
        }

        private int _lookupSearchGeneration = 0;

        private async void PerformLookupSearch(string query, int page = 1)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                ResetLookupUI();
                return;
            }

            int currentGeneration = ++_lookupSearchGeneration;
            _lookupCurrentPage = page;
            if (StackLookupResults == null) return;
            StackLookupResults.Children.Clear();

            if (TxtLookupSummary != null)
            {
                TxtLookupSummary.Text = "Đang tìm kiếm dữ liệu...";
            }

            try
            {
                string selectedGame = GetCurrentLookupGameTag();
                string searchIn = GetCurrentLookupColumnTag();

                Logger.Info("Lookup", string.Format("PerformLookupSearch starting: query='{0}', game='{1}', searchIn='{2}', page={3}", query, selectedGame, searchIn, page));

                PaginatedSearchResult result = null;
                if (_dbService != null)
                {
                    result = await SearchLookupCachedAsync(selectedGame, query, searchIn, _lookupCurrentPage);
                }

                // Nếu trong lúc tìm kiếm đã có lượt tra cứu mới hơn được kích hoạt, bỏ qua kết quả cũ này
                if (currentGeneration != _lookupSearchGeneration) return;
                if (TxtLookupQuery != null && !string.IsNullOrWhiteSpace(TxtLookupQuery.Text) && !string.Equals(TxtLookupQuery.Text.Trim(), query.Trim(), StringComparison.OrdinalIgnoreCase)) return;

                // If DB returned 0 items or wasn't available, check Glossary as fallback
                if (result == null || result.Items == null || result.Items.Count == 0)
                {
                    var glossaryResults = GlossaryService.Instance != null ? GlossaryService.Instance.SearchTerms(query) : null;
                    if (glossaryResults != null && glossaryResults.Count > 0)
                    {
                        result = new PaginatedSearchResult();
                        result.TotalCount = glossaryResults.Count;
                        int startIndex = (_lookupCurrentPage - 1) * _lookupPageSize;
                        int count = 0;
                        foreach (var kvp in glossaryResults)
                        {
                            if (count >= startIndex && result.Items.Count < _lookupPageSize)
                            {
                                result.Items.Add(new GameDataRecord
                                {
                                    GameId = selectedGame,
                                    ItemId = "GLOSSARY",
                                    NameEn = kvp.Key,
                                    NameVi = kvp.Value
                                });
                            }
                            count++;
                        }
                    }
                }

                int totalCount = (result != null) ? result.TotalCount : 0;
                var items = (result != null && result.Items != null) ? result.Items : new List<GameDataRecord>();

                if (page == 1 && !string.IsNullOrWhiteSpace(query) && GlossaryService.Instance != null)
                {
                    var glossaryMap = GlossaryService.Instance.GetGlossary();
                    string gVi;
                    if (glossaryMap != null && glossaryMap.TryGetValue(query.Trim(), out gVi) && !string.IsNullOrWhiteSpace(gVi))
                    {
                        items.Insert(0, new GameDataRecord
                        {
                            GameId = selectedGame,
                            ItemId = "⭐ TỪ ĐIỂN ƯU TIÊN",
                            NameEn = query.Trim(),
                            NameVi = gVi.Trim()
                        });
                        totalCount++;
                    }
                }

                if (_logicService != null && !string.IsNullOrWhiteSpace(query))
                {
                    try
                    {
                        string autoTrans = "";
                        if (query.StartsWith("==") && query.EndsWith("=="))
                        {
                            autoTrans = _logicService.ProcessHeaderLine(query, selectedGame, "en_to_vi");
                        }
                        else if (IsDialogueLine(query) || query.Length > 10 || Backend.LogicService.ContainsItemQuantity(query))
                        {
                            autoTrans = _logicService.ProcessDialogueLineOptimized(query, selectedGame, "en_to_vi", allowFuzzy: true);
                        }

                        if (!string.IsNullOrEmpty(autoTrans) && !autoTrans.Equals(query, StringComparison.OrdinalIgnoreCase))
                        {
                            bool alreadyHas = false;
                            foreach (var it in items)
                            {
                                if ((!string.IsNullOrEmpty(it.NameVi) && it.NameVi.Equals(autoTrans, StringComparison.OrdinalIgnoreCase)) ||
                                    (!string.IsNullOrEmpty(it.DescriptionVi) && it.DescriptionVi.Equals(autoTrans, StringComparison.OrdinalIgnoreCase)))
                                {
                                    alreadyHas = true;
                                    break;
                                }
                            }
                            if (!alreadyHas)
                            {
                                items.Insert(0, new GameDataRecord
                                {
                                    GameId = selectedGame,
                                    ItemId = "⚡ TỰ ĐỘNG CSDL",
                                    NameEn = query,
                                    NameVi = autoTrans
                                });
                                totalCount++;
                            }
                        }
                    }
                    catch { }
                }

                if (page == 1 && query.Contains(";"))
                {
                    try
                    {
                        var rawParts = query.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                        var parts = new List<string>();
                        foreach (string rp in rawParts)
                        {
                            string tr = rp.Trim();
                            if (!string.IsNullOrEmpty(tr)) parts.Add(tr);
                        }
                        if (parts.Count > 1)
                        {
                            var translatedParts = new List<string>();
                            bool anyTranslated = false;
                            foreach (string part in parts)
                            {
                                string partVi = null;
                                if (_dbService != null)
                                {
                                    var partRes = await SearchLookupCachedAsync(selectedGame, part, searchIn, 1);
                                    if (partRes != null && partRes.Items != null && partRes.Items.Count > 0)
                                    {
                                        var top = partRes.Items[0];
                                        partVi = !string.IsNullOrEmpty(top.NameVi) ? top.NameVi : top.DescriptionVi;
                                    }
                                }
                                if (string.IsNullOrEmpty(partVi) && GlossaryService.Instance != null)
                                {
                                    var gRes = GlossaryService.Instance.SearchTerms(part);
                                    if (gRes != null && gRes.Count > 0)
                                    {
                                        foreach (var kv in gRes)
                                        {
                                            partVi = kv.Value;
                                            break;
                                        }
                                    }
                                }
                                if (!string.IsNullOrEmpty(partVi) && !partVi.Equals(part, StringComparison.OrdinalIgnoreCase))
                                {
                                    translatedParts.Add(partVi);
                                    anyTranslated = true;
                                }
                                else
                                {
                                    translatedParts.Add(part);
                                }
                            }

                            if (anyTranslated)
                            {
                                string joinedVi = string.Join(";", translatedParts.ToArray());
                                bool alreadyHasJoined = false;
                                foreach (var it in items)
                                {
                                    if (!string.IsNullOrEmpty(it.NameVi) && it.NameVi.Equals(joinedVi, StringComparison.OrdinalIgnoreCase))
                                    {
                                        alreadyHasJoined = true;
                                        break;
                                    }
                                }
                                if (!alreadyHasJoined)
                                {
                                    items.Insert(0, new GameDataRecord
                                    {
                                        GameId = selectedGame,
                                        ItemId = "⚡ TÁCH DẤU ;",
                                        NameEn = query.Trim(),
                                        NameVi = joinedVi
                                    });
                                    totalCount++;
                                }
                            }
                        }
                    }
                    catch { }
                }

                if (currentGeneration != _lookupSearchGeneration) return;

                if (items.Count == 0)
                {
                    string emptyDesc = string.Format("Không tìm thấy kết quả nào khớp với \"{0}\".", query);
                    string actionText = null;
                    Action actionClick = null;

                    if (searchIn != "all")
                    {
                        emptyDesc += " Thử tìm lại trong tất cả các loại dữ liệu.";
                        actionText = "🔍 Tìm trong 'Tất cả'";
                        actionClick = () =>
                        {
                            if (CmbLookupColumn != null)
                            {
                                CmbLookupColumn.SelectedIndex = 0;
                            }
                            PerformLookupSearch(query, 1);
                        };
                    }
                    else
                    {
                        emptyDesc += " Hãy thử kiểm tra lại chính tả hoặc tìm với từ khóa ngắn hơn.";
                    }

                    StackLookupResults.Children.Add(CreateLookupStatePanel(
                        "M12 2C6.48 2 2 6.48 2 12s4.48 10 10 10 10-4.48 10-10S17.52 2 12 2zm1 15h-2v-2h2v2zm0-4h-2V7h2v6z",
                        "Không tìm thấy kết quả",
                        emptyDesc,
                        actionText,
                        actionClick
                    ));
                }
                else
                {
                    // ponytail: Trich xuat cac the {{Color|...}} chua so hoac dai so ti le tu cau query de anh xa nguoc vao ket qua
                    var queryTokens = new List<string>();
                    if (!string.IsNullOrEmpty(query))
                    {
                        List<string> unusedPlaceholders;
                        Backend.DatabaseService.ExtractNumericColorTokens(query, out queryTokens, out unusedPlaceholders);
                        if (queryTokens.Count == 0)
                        {
                            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(query, @"\d+(?:\.\d+)?%\s*[-–—~]\s*\d+(?:\.\d+)?%"))
                            {
                                queryTokens.Add(string.Format("{{{{Color|h|{0}}}}}", m.Value));
                            }
                        }
                    }

                    int rowIndex = 0;
                    foreach (var rec in items)
                    {
                        string displayEn = !string.IsNullOrEmpty(rec.NameEn) ? rec.NameEn : rec.DescriptionEn;
                        string displayVi = !string.IsNullOrEmpty(rec.NameVi) ? rec.NameVi : rec.DescriptionVi;

                        if (queryTokens.Count > 0)
                        {
                            displayVi = Backend.DatabaseService.RestoreColorPlaceholders(displayVi, queryTokens);
                            displayEn = Backend.DatabaseService.RestoreColorPlaceholders(displayEn, queryTokens);
                        }

                        bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;
                        Border rowBorder = new Border();
                        rowBorder.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(
                            isLight ? (rowIndex % 2 == 0 ? "#ffffff" : "#f8fafc") : (rowIndex % 2 == 0 ? "#18181c" : "#1e1e24")));
                        rowBorder.BorderBrush = isLight 
                            ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#e2e8f0")) 
                            : (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2b2d35"));
                        rowBorder.BorderThickness = new Thickness(0, 0, 0, 1);
                        rowBorder.Padding = new Thickness(10, 8, 10, 8);

                        Grid rowGrid = new Grid();
                        rowGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                        rowGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                        rowGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                        rowGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                        // Row 0: ID
                        TextBlock txtId = new TextBlock
                        {
                            Text = "#" + rec.ItemId,
                            Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#94a3b8")) : (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#858585")),
                            FontSize = 10.5,
                            FontFamily = new FontFamily("Consolas, Courier New"),
                            VerticalAlignment = VerticalAlignment.Center,
                            Margin = new Thickness(0, 0, 0, 3)
                        };
                        Grid.SetRow(txtId, 0);

                        // Row 1: English
                        TextBox txtEn = new TextBox
                        {
                            Text = displayEn,
                            Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0284c7")) : (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#38bdf8")),
                            Background = Brushes.Transparent,
                            BorderThickness = new Thickness(0),
                            Padding = new Thickness(0),
                            IsReadOnly = true,
                            IsReadOnlyCaretVisible = true,
                            IsInactiveSelectionHighlightEnabled = true,
                            Cursor = Cursors.IBeam,
                            FontSize = GetSelectedAssistantFontSize(),
                            FontFamily = GetSelectedAssistantFontFamily(),
                            FontWeight = FontWeights.SemiBold,
                            TextWrapping = TextWrapping.Wrap,
                            Margin = new Thickness(0, 0, 0, 3)
                        };
                        Grid.SetRow(txtEn, 1);

                        // Row 2: Vietnamese
                        TextBox txtVi = new TextBox
                        {
                            Text = displayVi,
                            Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0f172a")) : (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#ffffff")),
                            Background = Brushes.Transparent,
                            BorderThickness = new Thickness(0),
                            Padding = new Thickness(0),
                            IsReadOnly = true,
                            IsReadOnlyCaretVisible = true,
                            IsInactiveSelectionHighlightEnabled = true,
                            Cursor = Cursors.IBeam,
                            FontSize = GetSelectedAssistantFontSize(),
                            FontFamily = GetSelectedAssistantFontFamily(),
                            FontWeight = FontWeights.Normal,
                            TextWrapping = TextWrapping.Wrap,
                            Margin = new Thickness(0, 0, 0, 6)
                        };
                        Grid.SetRow(txtVi, 2);

                        // Row 3: Actions
                        StackPanel actionStack = new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            HorizontalAlignment = HorizontalAlignment.Right
                        };

                        Button btnCopyId = new Button
                        {
                            Content = "📋 ID",
                            Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#475569")) : (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#cbd5e1")),
                            Background = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#f1f5f9")) : (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#232632")),
                            BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#cbd5e1")) : (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3f4454")),
                            BorderThickness = new Thickness(1),
                            Padding = new Thickness(8, 2, 8, 2),
                            FontSize = 10.5,
                            FontWeight = FontWeights.SemiBold,
                            Cursor = Cursors.Hand,
                            Margin = new Thickness(0, 0, 6, 0),
                            ToolTip = "Sao chép ID: " + rec.ItemId
                        };
                        string copyIdStr = rec.ItemId ?? "";
                        btnCopyId.Click += (s, e) =>
                        {
                            try { Clipboard.SetText(copyIdStr); } catch { }
                        };

                        Button btnCopyEn = new Button
                        {
                            Content = "📋 EN",
                            Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0369a1")) : (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#38bdf8")),
                            Background = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#eff6ff")) : (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#102538")),
                            BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#bfdbfe")) : (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1e3a5f")),
                            BorderThickness = new Thickness(1),
                            Padding = new Thickness(8, 2, 8, 2),
                            FontSize = 10.5,
                            FontWeight = FontWeights.SemiBold,
                            Cursor = Cursors.Hand,
                            Margin = new Thickness(0, 0, 6, 0),
                            ToolTip = "Sao chép Tiếng Anh"
                        };
                        string copyEnStr = displayEn;
                        btnCopyEn.Click += (s, e) =>
                        {
                            string selEn = !string.IsNullOrEmpty(txtEn.SelectedText) ? txtEn.SelectedText : copyEnStr;
                            try { Clipboard.SetText(selEn); } catch { }
                        };

                        Button btnCopyVi = new Button
                        {
                            Content = "📋 VI",
                            Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#15803d")) : (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4ade80")),
                            Background = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#f0fdf4")) : (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#143823")),
                            BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#bbf7d0")) : (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#225e3b")),
                            BorderThickness = new Thickness(1),
                            Padding = new Thickness(8, 2, 8, 2),
                            FontSize = 10.5,
                            FontWeight = FontWeights.SemiBold,
                            Cursor = Cursors.Hand,
                            Margin = new Thickness(0, 0, 6, 0),
                            ToolTip = "Sao chép Tiếng Việt"
                        };
                        string copyViStr = displayVi;
                        btnCopyVi.Click += (s, e) =>
                        {
                            string selVi = !string.IsNullOrEmpty(txtVi.SelectedText) ? txtVi.SelectedText : copyViStr;
                            try { Clipboard.SetText(selVi); } catch { }
                            CompleteActiveLookupFlagAndAdvance();
                        };

                        Button btnIns = new Button
                        {
                            Content = "➔| Chèn",
                            Foreground = Brushes.White,
                            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0284c7")),
                            BorderThickness = new Thickness(0),
                            Padding = new Thickness(10, 2, 10, 2),
                            FontSize = 10.5,
                            FontWeight = FontWeights.Bold,
                            Cursor = Cursors.Hand,
                            ToolTip = "Chèn nghĩa VI (hoặc đoạn đang bôi đen trong kết quả VI) vào bài viết"
                        };
                        btnIns.Click += (s, e) =>
                        {
                            string insVi = !string.IsNullOrEmpty(txtVi.SelectedText) ? txtVi.SelectedText : copyViStr;
                            InsertTextIntoEditor(insVi);
                            CompleteActiveLookupFlagAndAdvance();
                        };

                        Button btnPin = new Button
                        {
                            Content = "⭐ Ghim",
                            Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#b45309")) : (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#facc15")),
                            Background = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#fefce8")) : (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2e2609")),
                            BorderBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#fde047")) : (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#635118")),
                            BorderThickness = new Thickness(1),
                            Padding = new Thickness(8, 2, 8, 2),
                            FontSize = 10.5,
                            FontWeight = FontWeights.SemiBold,
                            Cursor = Cursors.Hand,
                            Margin = new Thickness(0, 0, 6, 0),
                            ToolTip = "Ghim thuật ngữ này vào Từ điển ưu tiên của Game"
                        };
                        string pinEn = displayEn;
                        string pinVi = displayVi;
                        string pinGame = rec.GameId;
                        btnPin.Click += (s, ev) =>
                        {
                            if (string.IsNullOrWhiteSpace(pinEn) || string.IsNullOrWhiteSpace(pinVi)) return;
                            string cat = !string.IsNullOrEmpty(pinGame) && pinGame != "all" ? pinGame.ToLower() : (GetSelectedGameId() ?? "global");
                            GlossaryService.Instance.AddTermToCategory(cat, pinEn.Trim(), pinVi.Trim());
                            OnGlossaryUpdated();
                            RenderDrawerGlossaryUI();
    
                            ShowNotification(string.Format("✓ Đã ghim '{0}' → '{1}' vào Từ điển ưu tiên ({2})", pinEn, pinVi, cat.ToUpper()), "Từ Điển Ưu Tiên", NotificationType.Success, 3000);
                        };

                        actionStack.Children.Add(btnCopyId);
                        actionStack.Children.Add(btnCopyEn);
                        actionStack.Children.Add(btnCopyVi);
                        actionStack.Children.Add(btnIns);

                        string replacePhrase = !string.IsNullOrWhiteSpace(query) ? query.Trim() : (displayEn ?? "").Trim();
                        var matchingProseCards = FindMatchingProseCardsForTerm(replacePhrase);
                        if (matchingProseCards.Count == 0 && !string.IsNullOrWhiteSpace(displayEn) && !string.Equals(replacePhrase, displayEn.Trim(), StringComparison.OrdinalIgnoreCase))
                        {
                            replacePhrase = displayEn.Trim();
                            matchingProseCards = FindMatchingProseCardsForTerm(replacePhrase);
                        }
                        if (matchingProseCards.Count == 0 && _activeLookupFlagIndex >= 0 && _activeLookupFlagIndex < _lookupFlagQueue.Count)
                        {
                            string activeFlagPhrase = (_lookupFlagQueue[_activeLookupFlagIndex].Phrase ?? "").Trim();
                            if (!string.IsNullOrEmpty(activeFlagPhrase) && !string.Equals(replacePhrase, activeFlagPhrase, StringComparison.OrdinalIgnoreCase))
                            {
                                replacePhrase = activeFlagPhrase;
                                matchingProseCards = FindMatchingProseCardsForTerm(replacePhrase);
                            }
                        }
                        if (matchingProseCards.Count > 0 && !string.IsNullOrWhiteSpace(copyViStr))
                        {
                            string capturedOld = replacePhrase;
                            string capturedNew = copyViStr;
                            var capturedCards = matchingProseCards;
                            string lineSummary = string.Join(", ", capturedCards.Take(8).Select(c => "#" + c.LineNum)) + (capturedCards.Count > 8 ? ", ..." : "");
                            Button btnBatchReplace = new Button
                            {
                                Content = string.Format("⚡ Thay ({0})", capturedCards.Count),
                                Foreground = Brushes.White,
                                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#7c3aed")),
                                BorderThickness = new Thickness(0),
                                Padding = new Thickness(8, 2, 8, 2),
                                Margin = new Thickness(6, 0, 0, 0),
                                FontSize = 10.5,
                                FontWeight = FontWeights.Bold,
                                Cursor = Cursors.Hand,
                                ToolTip = string.Format("Thay '{0}' → '{1}' trong {2} câu Văn bản thường ({3})", capturedOld, capturedNew, capturedCards.Count, lineSummary)
                            };
                            btnBatchReplace.Click += (s, ev) =>
                            {
                                int replacedCount = ReplaceTermAcrossProseCards(capturedOld, capturedNew);
                                if (TxtStatus != null)
                                {
                                    TxtStatus.Text = string.Format("✓ Đã thay '{0}' → '{1}' ở {2} câu Văn bản thường!", capturedOld, capturedNew, replacedCount);
                                }
                                ShowNotification(string.Format("Đã thay '{0}' → '{1}' ở {2} câu Văn bản thường!", capturedOld, capturedNew, replacedCount), "Thay Hàng Loạt", NotificationType.Success, 2500);
                                CompleteActiveLookupFlagAndAdvance();
                            };
                            actionStack.Children.Add(btnBatchReplace);
                        }
                        Grid.SetRow(actionStack, 3);

                        rowGrid.Children.Add(txtId);
                        rowGrid.Children.Add(txtEn);
                        rowGrid.Children.Add(txtVi);
                        rowGrid.Children.Add(actionStack);

                        rowBorder.Child = rowGrid;
                        StackLookupResults.Children.Add(rowBorder);
                        AnimateDrawerElementIn(rowBorder, Math.Min(rowIndex, 8) * 16, 6.0, 150);
                        rowIndex++;
                    }
                }

                RenderLookupPagination(_lookupCurrentPage, totalCount, query);
                if (StackLookupPagination != null && StackLookupPagination.Children.Count > 0)
                {
                    AnimateDrawerElementIn(StackLookupPagination, 0, 0.0, 130);
                }
            }
            catch (Exception ex)
            {
                Logger.Error("Lookup", "Error during PerformLookupSearch for query: " + query, ex);
                if (TxtLookupSummary != null)
                {
                    TxtLookupSummary.Text = "Lỗi khi tra cứu: " + ex.Message;
                }
                if (StackLookupResults != null && StackLookupResults.Children.Count == 0)
                {
                    StackLookupResults.Children.Add(CreateLookupStatePanel(
                        "M12 2C6.48 2 2 6.48 2 12s4.48 10 10 10 10-4.48 10-10S17.52 2 12 2zm1 15h-2v-2h2v2zm0-4h-2V7h2v6z",
                        "Lỗi tra cứu",
                        "Không thể hoàn tất tra cứu: " + ex.Message
                    ));
                }
            }
        }

        private void BtnOpenLookupLog_Click(object sender, RoutedEventArgs e)
        {
            Logger.OpenTodayLogFile();
        }

        private void RenderLookupPagination(int currentPage, int totalCount, string query)
        {
            if (StackLookupPagination == null) return;
            StackLookupPagination.Children.Clear();

            if (totalCount <= 0)
            {
                if (TxtLookupSummary != null)
                {
                    TxtLookupSummary.Text = "Không có kết quả nào";
                }
                return;
            }

            int totalPages = (int)Math.Ceiling((double)totalCount / _lookupPageSize);
            if (totalPages < 1) totalPages = 1;

            int startItem = (currentPage - 1) * _lookupPageSize + 1;
            int endItem = Math.Min(currentPage * _lookupPageSize, totalCount);

            if (TxtLookupSummary != null)
            {
                TxtLookupSummary.Text = string.Format("Hiển thị {0} - {1} trong tổng số {2} kết quả", startItem, endItem, totalCount);
            }

            Style baseBtnStyle = TryFindResource("LookupPaginationBtn") as Style;
            Style activeBtnStyle = TryFindResource("LookupPaginationActiveBtn") as Style;

            // Previous Button <
            Button btnPrev = new Button();
            btnPrev.Content = "‹";
            btnPrev.FontSize = 14;
            btnPrev.FontWeight = FontWeights.Bold;
            if (baseBtnStyle != null) btnPrev.Style = baseBtnStyle;
            btnPrev.IsEnabled = (currentPage > 1);
            btnPrev.Cursor = btnPrev.IsEnabled ? Cursors.Hand : Cursors.Arrow;
            btnPrev.Click += (s, e) =>
            {
                PerformLookupSearch(query, currentPage - 1);
            };
            StackLookupPagination.Children.Add(btnPrev);

            // Compute visible page numbers (max 5 items)
            List<int> pagesToRender = new List<int>();
            if (totalPages <= 5)
            {
                for (int i = 1; i <= totalPages; i++) pagesToRender.Add(i);
            }
            else
            {
                if (currentPage <= 3)
                {
                    pagesToRender.Add(1);
                    pagesToRender.Add(2);
                    pagesToRender.Add(3);
                    pagesToRender.Add(-1);
                    pagesToRender.Add(totalPages);
                }
                else if (currentPage >= totalPages - 2)
                {
                    pagesToRender.Add(1);
                    pagesToRender.Add(-1);
                    pagesToRender.Add(totalPages - 2);
                    pagesToRender.Add(totalPages - 1);
                    pagesToRender.Add(totalPages);
                }
                else
                {
                    pagesToRender.Add(1);
                    pagesToRender.Add(-1);
                    pagesToRender.Add(currentPage);
                    pagesToRender.Add(-1);
                    pagesToRender.Add(totalPages);
                }
            }

            foreach (int pNum in pagesToRender)
            {
                if (pNum == -1)
                {
                    TextBlock txtDots = new TextBlock();
                    txtDots.Text = "…";
                    txtDots.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(ThemeManager.CurrentTheme == AppTheme.Light ? "#94a3b8" : "#6b7280"));
                    txtDots.VerticalAlignment = VerticalAlignment.Center;
                    txtDots.Margin = new Thickness(3, 0, 3, 0);
                    txtDots.FontSize = 11;
                    StackLookupPagination.Children.Add(txtDots);
                }
                else
                {
                    Button btnP = new Button();
                    btnP.Content = pNum.ToString();
                    btnP.Cursor = Cursors.Hand;

                    if (pNum == currentPage)
                    {
                        if (activeBtnStyle != null) btnP.Style = activeBtnStyle;
                    }
                    else
                    {
                        if (baseBtnStyle != null) btnP.Style = baseBtnStyle;
                    }

                    int targetPage = pNum;
                    btnP.Click += (s, e) =>
                    {
                        PerformLookupSearch(query, targetPage);
                    };
                    StackLookupPagination.Children.Add(btnP);
                }
            }

            // Next Button >
            Button btnNext = new Button();
            btnNext.Content = "›";
            btnNext.FontSize = 14;
            btnNext.FontWeight = FontWeights.Bold;
            if (baseBtnStyle != null) btnNext.Style = baseBtnStyle;
            btnNext.IsEnabled = (currentPage < totalPages);
            btnNext.Cursor = btnNext.IsEnabled ? Cursors.Hand : Cursors.Arrow;
            btnNext.Click += (s, e) =>
            {
                PerformLookupSearch(query, currentPage + 1);
            };
            StackLookupPagination.Children.Add(btnNext);
        }

        private void BtnPerformLookup_Click(object sender, RoutedEventArgs e)
        {
            string q = TxtLookupQuery != null ? TxtLookupQuery.Text.Trim() : "";
            PerformLookupSearch(q, 1);
        }

        private void OnLookupFilterChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded) return;
            string q = TxtLookupQuery != null ? TxtLookupQuery.Text.Trim() : "";
            PerformLookupSearch(q, 1);
        }

        private void BtnLookupPrev_Click(object sender, RoutedEventArgs e)
        {
            string q = TxtLookupQuery != null ? TxtLookupQuery.Text.Trim() : "";
            if (_lookupCurrentPage > 1)
            {
                PerformLookupSearch(q, _lookupCurrentPage - 1);
            }
        }

        private void BtnLookupNext_Click(object sender, RoutedEventArgs e)
        {
            string q = TxtLookupQuery != null ? TxtLookupQuery.Text.Trim() : "";
            PerformLookupSearch(q, _lookupCurrentPage + 1);
        }

        private void TxtLookupQuery_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                BtnPerformLookup_Click(null, null);
            }
        }

        private List<ProseCardItem> FindMatchingProseCardsForTerm(string term)
        {
            var list = new List<ProseCardItem>();
            if (string.IsNullOrWhiteSpace(term) || _activeProseCards == null || _activeProseCards.Count == 0)
                return list;

            string needle = term.Trim();
            foreach (var card in _activeProseCards)
            {
                if (card == null || card.ViBox == null) continue;
                string viText = card.ViBox.Text ?? "";
                if (viText.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    list.Add(card);
                }
            }
            return list;
        }

        private int ReplaceTermAcrossProseCards(string oldTerm, string newTerm)
        {
            if (string.IsNullOrWhiteSpace(oldTerm) || string.IsNullOrEmpty(newTerm) || _activeProseCards == null)
                return 0;

            string pattern = Regex.Escape(oldTerm.Trim());
            int count = 0;
            foreach (var card in _activeProseCards)
            {
                if (card == null || card.ViBox == null) continue;
                string cur = card.ViBox.Text ?? "";
                if (cur.IndexOf(oldTerm.Trim(), StringComparison.OrdinalIgnoreCase) < 0) continue;

                string updated = Regex.Replace(cur, pattern, newTerm, RegexOptions.IgnoreCase);
                if (updated != cur)
                {
                    card.ViBox.Text = updated;
                    _assistantProseDrafts[card.LineNum] = updated;
                    count++;
                }
            }
            return count;
        }

        private void BtnInsertLookupResult_Click(object sender, RoutedEventArgs e)
        {
            // Retained for backward compatibility
        }

        private void BtnGlossaryMenu_Click(object sender, RoutedEventArgs e)
        {
            ShowModalGlossary();
        }

        private void OnGlossaryUpdated()
        {
            GlossaryService.Instance.SaveCategorizedGlossary();
            InvalidateAssistantTabCache();
            if (BorderModalAssistant != null && BorderModalAssistant.Visibility == Visibility.Visible)
            {
                SwitchAssistantTab(_currentAssistantTab ?? "auto");
            }
        }
    }
}
