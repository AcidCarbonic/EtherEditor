using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.TextFormatting;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using EtherEditorNative;
using EtherEditorNative.Backend;

namespace EtherEditorNative.Views
{
    public class HighlightToken
    {
        public string Text { get; set; }
        public Brush Foreground { get; set; }
        public FontWeight Weight { get; set; }
        public FontStyle Style { get; set; }

        public HighlightToken()
        {
            Weight = FontWeights.Normal;
            Style = FontStyles.Normal;
        }
    }

    public class WikitextRichTextBox : TextEditor
    {
        private bool _isInternalChange = false;
        public bool IsInternalChange
        {
            get { return _isInternalChange; }
        }
        private string _syntaxMode = "WikiText";
        private readonly WikitextLineColorizer _colorizer;

        #region Theme-Aware Frozen Brushes (Zero Garbage Collection & Instant WPF Render)
        private static bool IsLightMode
        {
            get { return ThemeManager.CurrentTheme == AppTheme.Light; }
        }

        // Dark theme brushes
        private static readonly Brush DarkNormalBrush = CreateFrozenBrush(0xd4, 0xd4, 0xd4);
        private static readonly Brush DarkHeadingMarkBrush = CreateFrozenBrush(0x56, 0x9c, 0xd6);
        private static readonly Brush DarkHeadingTitleBrush = CreateFrozenBrush(0xdc, 0xdc, 0xaa);
        private static readonly Brush DarkBracketBrush = CreateFrozenBrush(0xff, 0x79, 0xc6);
        private static readonly Brush DarkTargetBrush = CreateFrozenBrush(0x4e, 0xc9, 0xb0);
        private static readonly Brush DarkPipeBrush = CreateFrozenBrush(0x80, 0x80, 0x80);
        private static readonly Brush DarkDisplayBrush = CreateFrozenBrush(0x98, 0xc3, 0x79);
        private static readonly Brush DarkTemplateBracketBrush = CreateFrozenBrush(0xc5, 0x86, 0xc0);
        private static readonly Brush DarkTemplateNameBrush = CreateFrozenBrush(0xce, 0x91, 0x78);
        private static readonly Brush DarkInfoboxHeaderBrush = CreateFrozenBrush(0xe5, 0xc0, 0x7b);
        private static readonly Brush DarkParamKeyBrush = CreateFrozenBrush(0x9c, 0xdc, 0xfe);
        private static readonly Brush DarkParamValBrush = CreateFrozenBrush(0xdc, 0xdc, 0xaa);
        private static readonly Brush DarkCommentBrush = CreateFrozenBrushArgb(0x8c, 0x94, 0xa3, 0xb8);
        private static readonly Brush DarkTagBrush = CreateFrozenBrush(0x4e, 0xc9, 0xb0);
        private static readonly Brush DarkBoldBrush = CreateFrozenBrush(0xce, 0x91, 0x78);
        private static readonly Brush DarkLinkUrlBrush = CreateFrozenBrush(0x37, 0x94, 0xff);
        private static readonly Brush DarkTableBrush = CreateFrozenBrush(0xe5, 0xc0, 0x7b);
        private static readonly Brush DarkTableHeaderBrush = CreateFrozenBrush(0xe0, 0x6c, 0x75);
        private static readonly Brush DarkListMarkerBrush = CreateFrozenBrush(0x61, 0xaf, 0xef);
        private static readonly Brush DarkVariableBrush = CreateFrozenBrush(0xd1, 0x9a, 0x66);
        private static readonly Brush DarkParserFuncBrush = CreateFrozenBrush(0xc6, 0x78, 0xdd);
        private static readonly Brush DarkNamespaceBrush = CreateFrozenBrush(0xe5, 0xc0, 0x7b);
        private static readonly Brush DarkMagicWordBrush = CreateFrozenBrush(0x56, 0xb6, 0xc2);
        private static readonly Brush DarkHrBrush = CreateFrozenBrush(0x7f, 0x84, 0x8e);
        private static readonly Brush DarkTagAttrBrush = CreateFrozenBrush(0x9c, 0xdc, 0xfe);
        private static readonly Brush DarkTagStringBrush = CreateFrozenBrush(0xce, 0x91, 0x78);

        // Light theme brushes
        private static readonly Brush LightNormalBrush = CreateFrozenBrush(0x0f, 0x17, 0x2a);
        private static readonly Brush LightHeadingMarkBrush = CreateFrozenBrush(0x02, 0x84, 0xc7);
        private static readonly Brush LightHeadingTitleBrush = CreateFrozenBrush(0x03, 0x69, 0xa1);
        private static readonly Brush LightBracketBrush = CreateFrozenBrush(0x7c, 0x3a, 0xed);
        private static readonly Brush LightTargetBrush = CreateFrozenBrush(0x05, 0x96, 0x69);
        private static readonly Brush LightPipeBrush = CreateFrozenBrush(0x64, 0x74, 0x8b);
        private static readonly Brush LightDisplayBrush = CreateFrozenBrush(0x15, 0x80, 0x3d);
        private static readonly Brush LightTemplateBracketBrush = CreateFrozenBrush(0x93, 0x33, 0xea);
        private static readonly Brush LightTemplateNameBrush = CreateFrozenBrush(0xb4, 0x53, 0x09);
        private static readonly Brush LightInfoboxHeaderBrush = CreateFrozenBrush(0xc2, 0x41, 0x0c);
        private static readonly Brush LightParamKeyBrush = CreateFrozenBrush(0x25, 0x63, 0xeb);
        private static readonly Brush LightParamValBrush = CreateFrozenBrush(0x47, 0x55, 0x69);
        private static readonly Brush LightCommentBrush = CreateFrozenBrushArgb(0x8c, 0x64, 0x74, 0x8b);
        private static readonly Brush LightTagBrush = CreateFrozenBrush(0x0d, 0x94, 0x88);
        private static readonly Brush LightBoldBrush = CreateFrozenBrush(0x0f, 0x17, 0x2a);
        private static readonly Brush LightLinkUrlBrush = CreateFrozenBrush(0x02, 0x84, 0xc7);
        private static readonly Brush LightTableBrush = CreateFrozenBrush(0xb4, 0x53, 0x09);
        private static readonly Brush LightTableHeaderBrush = CreateFrozenBrush(0xb9, 0x1c, 0x1c);
        private static readonly Brush LightListMarkerBrush = CreateFrozenBrush(0x02, 0x84, 0xc7);
        private static readonly Brush LightVariableBrush = CreateFrozenBrush(0xb4, 0x53, 0x09);
        private static readonly Brush LightParserFuncBrush = CreateFrozenBrush(0x7c, 0x3a, 0xed);
        private static readonly Brush LightNamespaceBrush = CreateFrozenBrush(0xb4, 0x53, 0x09);
        private static readonly Brush LightMagicWordBrush = CreateFrozenBrush(0x08, 0x91, 0xb2);
        private static readonly Brush LightHrBrush = CreateFrozenBrush(0x94, 0xa3, 0xb8);
        private static readonly Brush LightTagAttrBrush = CreateFrozenBrush(0x25, 0x63, 0xeb);
        private static readonly Brush LightTagStringBrush = CreateFrozenBrush(0xb4, 0x53, 0x09);

        // Selection & Background Brushes (VS Code Light+ & Dark+ translucent selection)
        private static readonly Brush DarkBgBrush = CreateFrozenBrush(0x1e, 0x1e, 0x1e);
        private static readonly Brush DarkSelectionBrush = CreateFrozenBrushArgb(0x90, 0x26, 0x4f, 0x78);
        private static readonly Brush LightSelectionBrush = CreateFrozenBrushArgb(0x99, 0xad, 0xd6, 0xff);

        // Dynamic tokens resolved based on active theme
        private static Brush NormalBrush { get { return IsLightMode ? LightNormalBrush : DarkNormalBrush; } }
        private static Brush HeadingMarkBrush { get { return IsLightMode ? LightHeadingMarkBrush : DarkHeadingMarkBrush; } }
        private static Brush HeadingTitleBrush { get { return IsLightMode ? LightHeadingTitleBrush : DarkHeadingTitleBrush; } }
        private static Brush BracketBrush { get { return IsLightMode ? LightBracketBrush : DarkBracketBrush; } }
        private static Brush TargetBrush { get { return IsLightMode ? LightTargetBrush : DarkTargetBrush; } }
        private static Brush PipeBrush { get { return IsLightMode ? LightPipeBrush : DarkPipeBrush; } }
        private static Brush DisplayBrush { get { return IsLightMode ? LightDisplayBrush : DarkDisplayBrush; } }
        private static Brush TemplateBracketBrush { get { return IsLightMode ? LightTemplateBracketBrush : DarkTemplateBracketBrush; } }
        private static Brush TemplateNameBrush { get { return IsLightMode ? LightTemplateNameBrush : DarkTemplateNameBrush; } }
        private static Brush InfoboxHeaderBrush { get { return IsLightMode ? LightInfoboxHeaderBrush : DarkInfoboxHeaderBrush; } }
        private static Brush ParamKeyBrush { get { return IsLightMode ? LightParamKeyBrush : DarkParamKeyBrush; } }
        private static Brush ParamValBrush { get { return IsLightMode ? LightParamValBrush : DarkParamValBrush; } }
        private static Brush CommentBrush { get { return IsLightMode ? LightCommentBrush : DarkCommentBrush; } }
        private static Brush TagBrush { get { return IsLightMode ? LightTagBrush : DarkTagBrush; } }
        private static Brush BoldBrush { get { return IsLightMode ? LightBoldBrush : DarkBoldBrush; } }
        private static Brush LinkUrlBrush { get { return IsLightMode ? LightLinkUrlBrush : DarkLinkUrlBrush; } }
        private static Brush TableBrush { get { return IsLightMode ? LightTableBrush : DarkTableBrush; } }
        private static Brush TableHeaderBrush { get { return IsLightMode ? LightTableHeaderBrush : DarkTableHeaderBrush; } }
        private static Brush ListMarkerBrush { get { return IsLightMode ? LightListMarkerBrush : DarkListMarkerBrush; } }
        private static Brush VariableBrush { get { return IsLightMode ? LightVariableBrush : DarkVariableBrush; } }
        private static Brush ParserFuncBrush { get { return IsLightMode ? LightParserFuncBrush : DarkParserFuncBrush; } }
        private static Brush NamespaceBrush { get { return IsLightMode ? LightNamespaceBrush : DarkNamespaceBrush; } }
        private static Brush MagicWordBrush { get { return IsLightMode ? LightMagicWordBrush : DarkMagicWordBrush; } }
        private static Brush HrBrush { get { return IsLightMode ? LightHrBrush : DarkHrBrush; } }
        private static Brush TagAttrBrush { get { return IsLightMode ? LightTagAttrBrush : DarkTagAttrBrush; } }
        private static Brush TagStringBrush { get { return IsLightMode ? LightTagStringBrush : DarkTagStringBrush; } }

        private static Brush CreateFrozenBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private static Brush CreateFrozenBrushArgb(byte a, byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            brush.Freeze();
            return brush;
        }
        #endregion

        public new event TextChangedEventHandler TextChanged;
        public event RoutedEventHandler SelectionChanged;

        public bool AcceptsReturn { get; set; }
        public bool AcceptsTab { get; set; }

        public static readonly DependencyProperty CaretBrushProperty = DependencyProperty.Register(
            "CaretBrush", typeof(Brush), typeof(WikitextRichTextBox),
            new PropertyMetadata(Brushes.White, OnCaretBrushChanged));

        private static void OnCaretBrushChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var ed = d as WikitextRichTextBox;
            if (ed != null && ed.TextArea != null && ed.TextArea.Caret != null && e.NewValue is Brush)
            {
                ed.TextArea.Caret.CaretBrush = (Brush)e.NewValue;
            }
        }

        public Brush CaretBrush
        {
            get { return (Brush)GetValue(CaretBrushProperty); }
            set { SetValue(CaretBrushProperty, value); }
        }

        public static readonly DependencyProperty SelectionBrushProperty = DependencyProperty.Register(
            "SelectionBrush", typeof(Brush), typeof(WikitextRichTextBox),
            new PropertyMetadata(DarkSelectionBrush, OnSelectionBrushChanged));

        private static void OnSelectionBrushChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var ed = d as WikitextRichTextBox;
            if (ed != null && ed.TextArea != null && e.NewValue is Brush)
            {
                ed.TextArea.SelectionBrush = (Brush)e.NewValue;
            }
        }

        public Brush SelectionBrush
        {
            get { return (Brush)GetValue(SelectionBrushProperty); }
            set { SetValue(SelectionBrushProperty, value); }
        }

        public bool IsInactiveSelectionHighlightEnabled { get; set; }

        public string SyntaxMode
        {
            get { return _syntaxMode; }
            set
            {
                if (_syntaxMode != value)
                {
                    _syntaxMode = value;
                    ApplyHighlighting();
                }
            }
        }

        private static readonly Brush LightGutterDividerBrush = CreateFrozenBrush(0xe2, 0xe8, 0xf0);
        private static readonly Brush DarkGutterDividerBrush = CreateFrozenBrush(0x2d, 0x2d, 0x30);
        private static readonly FontFamily FixedGutterFont = new FontFamily("Consolas, Cascadia Mono, Courier New");
        private Border _gutterDivider = null;
        private ICSharpCode.AvalonEdit.Editing.LineNumberMargin _lineNumberMargin = null;
        private LineHeightElementGenerator _lineHeightGenerator = null;
        private SearchHighlightRenderer _searchRenderer = null;
        private double _lineHeightScale = 1.6;

        public void SetSearchHighlights(List<Tuple<int, int>> matches, int activeIndex)
        {
            if (_searchRenderer != null)
            {
                _searchRenderer.SetMatches(matches, activeIndex);
                if (TextArea != null && TextArea.TextView != null)
                {
                    TextArea.TextView.InvalidateLayer(ICSharpCode.AvalonEdit.Rendering.KnownLayer.Selection);
                }
            }
        }

        private class SearchHighlightRenderer : ICSharpCode.AvalonEdit.Rendering.IBackgroundRenderer
        {
            private readonly WikitextRichTextBox _owner;
            private List<Tuple<int, int>> _matches = new List<Tuple<int, int>>();
            private int _activeIndex = -1;
            private static readonly Brush MatchBrush = CreateFrozenBrush(Color.FromArgb(70, 250, 204, 21));
            private static readonly Brush ActiveMatchBrush = CreateFrozenBrush(Color.FromArgb(145, 249, 115, 22));
            private static readonly Pen ActiveMatchPen = CreateFrozenPen(Color.FromRgb(251, 146, 60));

            private static Brush CreateFrozenBrush(Color c)
            {
                var b = new SolidColorBrush(c);
                b.Freeze();
                return b;
            }

            private static Pen CreateFrozenPen(Color c)
            {
                var b = new SolidColorBrush(c);
                b.Freeze();
                var p = new Pen(b, 1.0);
                p.Freeze();
                return p;
            }

            public SearchHighlightRenderer(WikitextRichTextBox owner) { _owner = owner; }

            public void SetMatches(List<Tuple<int, int>> matches, int activeIndex)
            {
                _matches = matches ?? new List<Tuple<int, int>>();
                _activeIndex = activeIndex;
            }

            public ICSharpCode.AvalonEdit.Rendering.KnownLayer Layer
            {
                get { return ICSharpCode.AvalonEdit.Rendering.KnownLayer.Selection; }
            }

            public void Draw(ICSharpCode.AvalonEdit.Rendering.TextView textView, DrawingContext drawingContext)
            {
                if (_matches == null || _matches.Count == 0 || textView == null || !textView.VisualLinesValid) return;
                var doc = _owner.Document;
                if (doc == null) return;

                int viewStart = textView.VisualLines[0].FirstDocumentLine.Offset;
                int viewEnd = textView.VisualLines[textView.VisualLines.Count - 1].LastDocumentLine.EndOffset;

                for (int i = 0; i < _matches.Count; i++)
                {
                    int start = _matches[i].Item1;
                    int len = _matches[i].Item2;
                    int end = start + len;
                    if (end < viewStart || start > viewEnd || len <= 0 || end > doc.TextLength) continue;

                    var segment = new ICSharpCode.AvalonEdit.Document.TextSegment { StartOffset = start, Length = len };
                    bool isActive = (i == _activeIndex);
                    foreach (Rect rect in ICSharpCode.AvalonEdit.Rendering.BackgroundGeometryBuilder.GetRectsForSegment(textView, segment))
                    {
                        drawingContext.DrawRoundedRectangle(
                            isActive ? ActiveMatchBrush : MatchBrush,
                            isActive ? ActiveMatchPen : null,
                            new Rect(rect.Location, new Size(Math.Max(2, rect.Width), rect.Height)),
                            2, 2);
                    }
                }
            }
        }

        private class EmptyLineSelectionRenderer : IBackgroundRenderer
        {
            private readonly WikitextRichTextBox _owner;

            public EmptyLineSelectionRenderer(WikitextRichTextBox owner) { _owner = owner; }

            public ICSharpCode.AvalonEdit.Rendering.KnownLayer Layer
            {
                get { return ICSharpCode.AvalonEdit.Rendering.KnownLayer.Selection; }
            }

            public void Draw(ICSharpCode.AvalonEdit.Rendering.TextView textView, DrawingContext drawingContext)
            {
                if (_owner.TextArea == null || _owner.TextArea.Selection == null || _owner.TextArea.Selection.IsEmpty) return;
                if (textView == null || !textView.VisualLinesValid || textView.VisualLines.Count == 0) return;

                var selBrush = _owner.TextArea.SelectionBrush ?? DarkSelectionBrush;
                double emptyWidth = Math.Max(10.0, textView.WideSpaceWidth);
                double scrollX = textView.ScrollOffset.X;
                double scrollY = textView.ScrollOffset.Y;

                foreach (var vl in textView.VisualLines)
                {
                    var dl = vl.FirstDocumentLine;
                    if (dl == null || dl.Length > 0) continue;

                    int requiredEndOffset = dl.Offset + dl.TotalLength;
                    bool isSelected = false;
                    foreach (var seg in _owner.TextArea.Selection.Segments)
                    {
                        if (seg.Length > 0 && seg.StartOffset <= dl.Offset && seg.EndOffset >= requiredEndOffset)
                        {
                            isSelected = true;
                            break;
                        }
                    }
                    if (!isSelected) continue;

                    double startX = Math.Round((vl.VisualLength == 0 ? 1.0 : 0.0) - scrollX, MidpointRounding.AwayFromZero);
                    double width = Math.Round(emptyWidth - (vl.VisualLength == 0 ? 1.0 : 0.0), MidpointRounding.AwayFromZero);
                    double top = Math.Round(vl.VisualTop - scrollY, MidpointRounding.AwayFromZero);
                    double bottom = Math.Round(vl.VisualTop + vl.Height - scrollY, MidpointRounding.AwayFromZero);
                    double height = bottom - top;
                    if (width > 0 && height > 0)
                    {
                        drawingContext.DrawRectangle(selBrush, null, new Rect(startX, top, width, height));
                    }
                }
            }
        }

        public double LineHeightScale
        {
            get { return _lineHeightScale; }
            set
            {
                double clamped = value > 0.5 ? value : 1.0;
                if (Math.Abs(_lineHeightScale - clamped) > 0.001)
                {
                    _lineHeightScale = clamped;
                    EnsureLineHeightGenerator();
                    if (TextArea != null && TextArea.TextView != null)
                    {
                        TextArea.TextView.InvalidateMeasure();
                        TextArea.TextView.Redraw();
                    }
                    if (_lineNumberMargin != null)
                    {
                        _lineNumberMargin.InvalidateVisual();
                    }
                }
            }
        }

        public WikitextRichTextBox()
        {
            WordWrap = true;
            ShowLineNumbers = true;
            Options.EnableHyperlinks = false;
            Options.EnableEmailHyperlinks = false;
            Options.HighlightCurrentLine = false;
            Options.CutCopyWholeLine = false;
            Typography.SetStandardLigatures(this, false);
            Typography.SetContextualAlternates(this, false);

            _colorizer = new WikitextLineColorizer(this);
            if (TextArea != null)
            {
                Typography.SetStandardLigatures(TextArea, false);
                Typography.SetContextualAlternates(TextArea, false);
                TextArea.Margin = new Thickness(0, 8, 0, 8);
                TextArea.SelectionCornerRadius = 0;
                TextArea.SelectionBorder = null;
                TextArea.SelectionForeground = null;
                if (TextArea.TextView != null)
                {
                    Typography.SetStandardLigatures(TextArea.TextView, false);
                    Typography.SetContextualAlternates(TextArea.TextView, false);
                    TextArea.TextView.LineTransformers.Add(_colorizer);
                    TextArea.TextView.Margin = new Thickness(0, 0, 12, 0);
                    TextArea.TextView.CurrentLineBackground = new SolidColorBrush(Color.FromArgb(22, 148, 163, 184));
                    TextArea.TextView.CurrentLineBorder = new Pen(new SolidColorBrush(Color.FromArgb(42, 148, 163, 184)), 1);
                }
            }

            CustomizeLineNumberGutter();
            _searchRenderer = new SearchHighlightRenderer(this);
            if (TextArea != null && TextArea.TextView != null)
            {
                TextArea.TextView.BackgroundRenderers.Add(_searchRenderer);
                TextArea.TextView.BackgroundRenderers.Add(new EmptyLineSelectionRenderer(this));
            }
            EnsureLineHeightGenerator();
            SyncFontToTextArea();
            UpdateThemeColors();

            try
            {
                _themeChangedHandler = (theme) =>
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        UpdateThemeColors();
                        ApplyHighlighting();
                    }));
                };
                ThemeManager.ThemeChanged += _themeChangedHandler;
                _isThemeSubscribed = true;
            }
            catch { }

            base.TextChanged += (s, e) =>
            {
                var handler = TextChanged;
                if (handler != null)
                {
                    handler(this, new TextChangedEventArgs(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent, UndoAction.None));
                }
            };

            if (TextArea != null)
            {
                TextArea.SelectionChanged += (s, e) =>
                {
                    var handler = SelectionChanged;
                    if (handler != null) handler(this, new RoutedEventArgs());
                };
                if (TextArea.Caret != null)
                {
                    TextArea.Caret.PositionChanged += (s, e) =>
                    {
                        var handler = SelectionChanged;
                        if (handler != null) handler(this, new RoutedEventArgs());
                    };
                }
            }

            PreviewMouseWheel += OnEditorPreviewMouseWheel;
            Loaded += (s, e) =>
            {
                if (!_isThemeSubscribed && _themeChangedHandler != null)
                {
                    ThemeManager.ThemeChanged += _themeChangedHandler;
                    _isThemeSubscribed = true;
                }
            };
            Unloaded += (s, e) =>
            {
                StopSmoothScroll();
                if (_isThemeSubscribed && _themeChangedHandler != null)
                {
                    ThemeManager.ThemeChanged -= _themeChangedHandler;
                    _isThemeSubscribed = false;
                }
            };
        }

        private readonly Action<AppTheme> _themeChangedHandler;
        private bool _isThemeSubscribed = false;

        private ScrollViewer _cachedScrollViewer;
        private bool _isSmoothScrolling = false;
        private double _smoothStartY = 0;
        private double _smoothTargetY = 0;
        private double _smoothDurationMs = 120.0;
        private long _smoothStartTimestamp = 0;
        private const double SmoothBaseDurationMs = 120.0;
        private const double SmoothCatchupDurationMs = 52.0;

        private ScrollViewer GetEditorScrollViewer()
        {
            if (_cachedScrollViewer != null) return _cachedScrollViewer;
            if (Template != null)
            {
                _cachedScrollViewer = Template.FindName("PART_ScrollViewer", this) as ScrollViewer;
            }
            if (_cachedScrollViewer == null)
            {
                _cachedScrollViewer = FindVisualChild<ScrollViewer>(this);
            }
            return _cachedScrollViewer;
        }

        private static T FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
        {
            if (parent == null) return null;
            int count = VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, i);
                T typed = child as T;
                if (typed != null) return typed;
                T deeper = FindVisualChild<T>(child);
                if (deeper != null) return deeper;
            }
            return null;
        }

        private void OnEditorPreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (Keyboard.Modifiers == ModifierKeys.Control || Keyboard.Modifiers == ModifierKeys.Shift) return;
            ScrollViewer sv = GetEditorScrollViewer();
            if (sv == null || sv.ScrollableHeight <= 0) return;

            e.Handled = true;
            double lineH = (TextArea != null && TextArea.TextView != null && TextArea.TextView.DefaultLineHeight > 0)
                ? TextArea.TextView.DefaultLineHeight
                : Math.Max(18.0, FontSize * 1.6);
            double step = Math.Max(100.0, lineH * 4.5);
            double deltaY = -(e.Delta / 120.0) * step;

            // Chuột free-spin / touchpad gửi bước nhỏ (<120): cuộn thẳng 1:1 tránh trễ kép
            if (Math.Abs(e.Delta) < 120)
            {
                StopSmoothScroll();
                double directY = Math.Max(0, Math.Min(sv.ScrollableHeight, sv.VerticalOffset + deltaY));
                sv.ScrollToVerticalOffset(directY);
                return;
            }

            double currentY = sv.VerticalOffset;
            double baseTarget = _isSmoothScrolling ? _smoothTargetY : currentY;

            _smoothStartY = currentY;
            _smoothTargetY = Math.Max(0, Math.Min(sv.ScrollableHeight, baseTarget + deltaY));
            double remaining = Math.Abs(_smoothTargetY - currentY);
            _smoothDurationMs = remaining > step * 1.5 ? SmoothCatchupDurationMs : SmoothBaseDurationMs;
            _smoothStartTimestamp = System.Diagnostics.Stopwatch.GetTimestamp();

            if (!_isSmoothScrolling)
            {
                _isSmoothScrolling = true;
                CompositionTarget.Rendering += OnSmoothScrollRendering;
            }
        }

        private void OnSmoothScrollRendering(object sender, EventArgs e)
        {
            ScrollViewer sv = GetEditorScrollViewer();
            if (sv == null)
            {
                StopSmoothScroll();
                return;
            }

            double elapsedMs = (System.Diagnostics.Stopwatch.GetTimestamp() - _smoothStartTimestamp) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            double t = Math.Max(0.0, Math.Min(1.0, elapsedMs / _smoothDurationMs));

            if (t >= 1.0 || Math.Abs(_smoothTargetY - _smoothStartY) < 0.25)
            {
                sv.ScrollToVerticalOffset(_smoothTargetY);
                StopSmoothScroll();
                return;
            }

            // CubicEaseOut 85ms: bắt kịp tốc độ lăn chuột nhanh mà vẫn mượt ở đoạn dừng
            double inv = 1.0 - t;
            double eased = 1.0 - (inv * inv * inv);
            sv.ScrollToVerticalOffset(_smoothStartY + (_smoothTargetY - _smoothStartY) * eased);
        }

        private void StopSmoothScroll()
        {
            if (_isSmoothScrolling)
            {
                _isSmoothScrolling = false;
                CompositionTarget.Rendering -= OnSmoothScrollRendering;
            }
        }

        private void CustomizeLineNumberGutter()
        {
            if (TextArea == null || TextArea.LeftMargins == null) return;
            for (int i = TextArea.LeftMargins.Count - 1; i >= 0; i--)
            {
                var m = TextArea.LeftMargins[i];
                if (m is System.Windows.Shapes.Line)
                {
                    TextArea.LeftMargins.RemoveAt(i);
                }
                else if (m is ICSharpCode.AvalonEdit.Editing.LineNumberMargin)
                {
                    var aligned = new AlignedLineNumberMargin();
                    aligned.Margin = new Thickness(10, 0, 10, 0);
                    TextElement.SetFontFamily(aligned, FixedGutterFont);
                    TextElement.SetFontSize(aligned, Math.Max(10.0, FontSize - 2.5));
                    TextArea.LeftMargins[i] = aligned;
                    _lineNumberMargin = aligned;
                }
            }

            if (_gutterDivider == null)
            {
                _gutterDivider = new Border
                {
                    Width = 1,
                    Margin = new Thickness(0, 6, 12, 6),
                    IsHitTestVisible = false
                };
                TextArea.LeftMargins.Add(_gutterDivider);
            }
        }

        private void SyncFontToTextArea()
        {
            TextElement.SetFontFamily(this, FontFamily);
            TextElement.SetFontSize(this, FontSize);
            if (_lineNumberMargin != null)
            {
                TextElement.SetFontFamily(_lineNumberMargin, FixedGutterFont);
                TextElement.SetFontSize(_lineNumberMargin, Math.Max(10.0, FontSize - 2.5));
            }
            if (TextArea != null)
            {
                TextArea.FontFamily = FontFamily;
                TextArea.FontSize = FontSize;
                TextElement.SetFontFamily(TextArea, FontFamily);
                TextElement.SetFontSize(TextArea, FontSize);
                if (TextArea.TextView != null)
                {
                    EnsureLineHeightGenerator();
                    TextElement.SetFontFamily(TextArea.TextView, FontFamily);
                    TextElement.SetFontSize(TextArea.TextView, FontSize);
                    TextArea.TextView.InvalidateMeasure();
                    TextArea.TextView.Redraw();
                }
            }
        }

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            SyncFontToTextArea();
        }

        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.Property == FontFamilyProperty || e.Property == FontSizeProperty)
            {
                SyncFontToTextArea();
                ApplyHighlighting();
            }
        }

        public void UpdateThemeColors()
        {
            bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;
            if (isLight)
            {
                Background = Brushes.White;
                Foreground = LightNormalBrush;
                CaretBrush = LightNormalBrush;
                SelectionBrush = LightSelectionBrush;
                LineNumbersForeground = LightPipeBrush;
                if (_gutterDivider != null) _gutterDivider.Background = LightGutterDividerBrush;
            }
            else
            {
                Background = DarkBgBrush;
                Foreground = DarkNormalBrush;
                CaretBrush = Brushes.White;
                SelectionBrush = DarkSelectionBrush;
                LineNumbersForeground = DarkPipeBrush;
                if (_gutterDivider != null) _gutterDivider.Background = DarkGutterDividerBrush;
            }
        }

        public void ClearUndoHistory(string initialText = null)
        {
            if (Document != null) Document.UndoStack.ClearAll();
        }

        public void RecordSnapshot(bool force = false) { }
        public void HighlightCurrentParagraph() { }

        public void ApplyHighlighting()
        {
            if (TextArea != null && TextArea.TextView != null)
            {
                TextArea.TextView.Redraw();
            }
        }

        public void DeleteNextChar()
        {
            if (TextArea != null)
            {
                EditingCommands.Delete.Execute(null, TextArea);
            }
        }

        public new string Text
        {
            get { return base.Text ?? ""; }
            set
            {
                _isInternalChange = true;
                try
                {
                    base.Text = value ?? "";
                    if (Document != null) Document.UndoStack.ClearAll();
                }
                finally
                {
                    _isInternalChange = false;
                }
            }
        }

        public int CaretIndex
        {
            get { return CaretOffset; }
            set
            {
                if (Document != null)
                {
                    CaretOffset = Math.Max(0, Math.Min(value, Document.TextLength));
                }
            }
        }

        public new int LineCount
        {
            get { return Document != null ? Document.LineCount : 1; }
        }

        public new double ExtentHeight
        {
            get
            {
                if (TextArea != null && TextArea.TextView != null)
                {
                    return TextArea.TextView.DocumentHeight;
                }
                return base.ExtentHeight;
            }
        }

        public void GetCaretLineAndColumn(out int line, out int col)
        {
            if (TextArea != null && TextArea.Caret != null)
            {
                line = TextArea.Caret.Line;
                col = TextArea.Caret.Column;
                return;
            }
            line = 1;
            col = 1;
        }

        public int GetLineIndexFromCharacterIndex(int charIndex)
        {
            if (Document == null || charIndex <= 0) return 0;
            int off = Math.Min(charIndex, Document.TextLength);
            return Document.GetLineByOffset(off).LineNumber - 1;
        }

        public int GetCharacterIndexFromLineIndex(int lineIndex)
        {
            if (Document == null || lineIndex <= 0) return 0;
            int ln = Math.Min(lineIndex + 1, Document.LineCount);
            return Document.GetLineByNumber(ln).Offset;
        }

        public void WrapSelection(string prefix, string suffix)
        {
            try
            {
                string sel = SelectedText ?? "";
                if (!string.IsNullOrEmpty(sel))
                {
                    string trimmed = sel.Trim();
                    if (!string.IsNullOrEmpty(trimmed))
                    {
                        int startIdx = sel.IndexOf(trimmed, StringComparison.Ordinal);
                        string leading = startIdx > 0 ? sel.Substring(0, startIdx) : "";
                        string trailing = sel.Substring(startIdx + trimmed.Length);
                        SelectedText = leading + prefix + trimmed + suffix + trailing;
                    }
                    else
                    {
                        SelectedText = prefix + suffix;
                    }
                }
                else
                {
                    SelectedText = prefix + suffix;
                    if (suffix != null && CaretOffset >= suffix.Length)
                    {
                        CaretOffset -= suffix.Length;
                    }
                }
                Focus();
            }
            catch { }
        }

        public void WrapSelectionWithPipe()
        {
            try
            {
                string sel = SelectedText ?? "";
                if (!string.IsNullOrEmpty(sel))
                {
                    string trimmed = sel.Trim();
                    if (!string.IsNullOrEmpty(trimmed))
                    {
                        int startIdx = sel.IndexOf(trimmed, StringComparison.Ordinal);
                        string leading = startIdx > 0 ? sel.Substring(0, startIdx) : "";
                        string trailing = sel.Substring(startIdx + trimmed.Length);
                        SelectedText = leading + "[[" + trimmed + "|" + trimmed + "]]" + trailing;
                    }
                    else
                    {
                        SelectedText = "[[|]]";
                    }
                }
                else
                {
                    SelectedText = "[[|]]";
                    if (CaretOffset >= 2)
                    {
                        CaretOffset -= 2;
                    }
                }
                Focus();
            }
            catch { }
        }

        protected override void OnContextMenuOpening(ContextMenuEventArgs e)
        {
            if (ContextMenu != null)
            {
                base.OnContextMenuOpening(e);
                return;
            }
            e.Handled = true;
            base.OnContextMenuOpening(e);
        }

        private class AlignedLineNumberMargin : ICSharpCode.AvalonEdit.Editing.LineNumberMargin
        {
            protected override void OnRender(DrawingContext drawingContext)
            {
                var textView = TextView;
                if (textView == null || !textView.VisualLinesValid) return;

                var renderSize = RenderSize;
                var foreground = (Brush)GetValue(Control.ForegroundProperty);
                var fontFamily = (FontFamily)GetValue(TextElement.FontFamilyProperty);
                double fontSize = (double)GetValue(TextElement.FontSizeProperty);
                var typeface = new Typeface(fontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
                double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

                foreach (var line in textView.VisualLines)
                {
                    if (line.FirstDocumentLine == null || line.TextLines.Count == 0) continue;
                    string numText = line.FirstDocumentLine.LineNumber.ToString(System.Globalization.CultureInfo.CurrentCulture);
                    var ft = new FormattedText(
                        numText,
                        System.Globalization.CultureInfo.CurrentCulture,
                        FlowDirection.LeftToRight,
                        typeface,
                        fontSize,
                        foreground,
                        dpi);

                    // Khớp tuyệt đối theo đường chân chữ (Baseline) của dòng văn bản, không phụ thuộc phông/cỡ chữ/giãn dòng
                    double textBaselineY = line.GetTextLineVisualYPosition(line.TextLines[0], VisualYPosition.Baseline);
                    double drawY = textBaselineY - textView.VerticalOffset - ft.Baseline;
                    double drawX = renderSize.Width - ft.Width;

                    drawingContext.DrawText(ft, new Point(drawX, drawY));
                }
            }
        }

        private void EnsureLineHeightGenerator()
        {
            if (TextArea == null || TextArea.TextView == null) return;
            if (_lineHeightGenerator == null)
            {
                _lineHeightGenerator = new LineHeightElementGenerator(this);
                TextArea.TextView.ElementGenerators.Add(_lineHeightGenerator);
            }
        }

        private double GetEffectiveLineHeight()
        {
            double baseSize = FontSize > 0 ? FontSize : 12.5;
            return baseSize * _lineHeightScale;
        }

        private class LineHeightElementGenerator : VisualLineElementGenerator
        {
            private readonly WikitextRichTextBox _owner;
            private int _lastLineOffset = -1;

            public LineHeightElementGenerator(WikitextRichTextBox owner)
            {
                _owner = owner;
            }

            public override void StartGeneration(ITextRunConstructionContext context)
            {
                base.StartGeneration(context);
                _lastLineOffset = -1;
            }

            public override int GetFirstInterestedOffset(int startOffset)
            {
                if (CurrentContext == null || CurrentContext.VisualLine == null || CurrentContext.VisualLine.FirstDocumentLine == null)
                    return -1;
                int lineStart = CurrentContext.VisualLine.FirstDocumentLine.Offset;
                if (startOffset == lineStart && startOffset != _lastLineOffset)
                {
                    return startOffset;
                }
                return -1;
            }

            public override VisualLineElement ConstructElement(int offset)
            {
                _lastLineOffset = offset;
                double defaultHeight = CurrentContext.TextView.DefaultLineHeight;
                double defaultBaseline = CurrentContext.TextView.DefaultBaseline;
                double targetHeight = Math.Max(defaultHeight, _owner.GetEffectiveLineHeight());
                double baseline = defaultBaseline + Math.Max(0.0, targetHeight - defaultHeight) * 0.5;
                return new LineHeightSpacerElement(targetHeight, baseline);
            }
        }

        private class LineHeightSpacerElement : VisualLineElement
        {
            private readonly double _lineHeight;
            private readonly double _baseline;

            public LineHeightSpacerElement(double lineHeight, double baseline)
                : base(1, 0)
            {
                _lineHeight = lineHeight;
                _baseline = baseline;
            }

            public override TextRun CreateTextRun(int startVisualColumn, ITextRunConstructionContext context)
            {
                return new LineHeightSpacerRun(TextRunProperties, _lineHeight, _baseline);
            }
        }

        private class LineHeightSpacerRun : TextEmbeddedObject
        {
            private readonly TextRunProperties _properties;
            private readonly double _lineHeight;
            private readonly double _baseline;

            public LineHeightSpacerRun(TextRunProperties properties, double lineHeight, double baseline)
            {
                _properties = properties;
                _lineHeight = lineHeight;
                _baseline = baseline;
            }

            public override LineBreakCondition BreakBefore { get { return LineBreakCondition.BreakPossible; } }
            public override LineBreakCondition BreakAfter { get { return LineBreakCondition.BreakPossible; } }
            public override bool HasFixedSize { get { return true; } }
            public override CharacterBufferReference CharacterBufferReference { get { return new CharacterBufferReference(" ", 1); } }
            public override int Length { get { return 1; } }
            public override TextRunProperties Properties { get { return _properties; } }

            public override TextEmbeddedObjectMetrics Format(double remainingParagraphWidth)
            {
                return new TextEmbeddedObjectMetrics(0.0, _lineHeight, _baseline);
            }

            public override Rect ComputeBoundingBox(bool rightToLeft, bool sideways)
            {
                return Rect.Empty;
            }

            public override void Draw(DrawingContext drawingContext, Point origin, bool rightToLeft, bool sideways)
            {
            }
        }

        private sealed class NoLigaturesTypographyProperties : System.Windows.Media.TextFormatting.TextRunTypographyProperties
        {
            public static readonly NoLigaturesTypographyProperties Instance = new NoLigaturesTypographyProperties();
            public override bool StandardLigatures { get { return false; } }
            public override bool ContextualLigatures { get { return false; } }
            public override bool DiscretionaryLigatures { get { return false; } }
            public override bool HistoricalLigatures { get { return false; } }
            public override bool ContextualAlternates { get { return false; } }
            public override bool HistoricalForms { get { return false; } }
            public override bool Kerning { get { return true; } }
            public override bool CapitalSpacing { get { return false; } }
            public override bool CaseSensitiveForms { get { return false; } }
            public override bool StylisticSet1 { get { return false; } }
            public override bool StylisticSet2 { get { return false; } }
            public override bool StylisticSet3 { get { return false; } }
            public override bool StylisticSet4 { get { return false; } }
            public override bool StylisticSet5 { get { return false; } }
            public override bool StylisticSet6 { get { return false; } }
            public override bool StylisticSet7 { get { return false; } }
            public override bool StylisticSet8 { get { return false; } }
            public override bool StylisticSet9 { get { return false; } }
            public override bool StylisticSet10 { get { return false; } }
            public override bool StylisticSet11 { get { return false; } }
            public override bool StylisticSet12 { get { return false; } }
            public override bool StylisticSet13 { get { return false; } }
            public override bool StylisticSet14 { get { return false; } }
            public override bool StylisticSet15 { get { return false; } }
            public override bool StylisticSet16 { get { return false; } }
            public override bool StylisticSet17 { get { return false; } }
            public override bool StylisticSet18 { get { return false; } }
            public override bool StylisticSet19 { get { return false; } }
            public override bool StylisticSet20 { get { return false; } }
            public override bool SlashedZero { get { return false; } }
            public override bool MathematicalGreek { get { return false; } }
            public override bool EastAsianExpertForms { get { return false; } }
            public override FontVariants Variants { get { return FontVariants.Normal; } }
            public override FontCapitals Capitals { get { return FontCapitals.Normal; } }
            public override FontFraction Fraction { get { return FontFraction.Normal; } }
            public override FontNumeralStyle NumeralStyle { get { return FontNumeralStyle.Normal; } }
            public override FontNumeralAlignment NumeralAlignment { get { return FontNumeralAlignment.Normal; } }
            public override FontEastAsianWidths EastAsianWidths { get { return FontEastAsianWidths.Normal; } }
            public override FontEastAsianLanguage EastAsianLanguage { get { return FontEastAsianLanguage.Normal; } }
            public override int StandardSwashes { get { return 0; } }
            public override int ContextualSwashes { get { return 0; } }
            public override int StylisticAlternates { get { return 0; } }
            public override int AnnotationAlternates { get { return 0; } }
        }

        private class WikitextLineColorizer : DocumentColorizingTransformer
        {
            private readonly WikitextRichTextBox _owner;
            private static readonly Typeface PipeNormalTypeface = new Typeface(FixedGutterFont, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            private FontFamily _cachedFamily;
            private Typeface _cachedBoldTypeface;
            private Typeface _cachedItalicTypeface;
            private Typeface _cachedBoldItalicTypeface;

            public WikitextLineColorizer(WikitextRichTextBox owner) { _owner = owner; }

            private Typeface GetStyledTypeface(Typeface baseTf, FontStyle style, FontWeight weight)
            {
                FontFamily family = baseTf.FontFamily;
                if (!object.Equals(_cachedFamily, family))
                {
                    _cachedFamily = family;
                    _cachedBoldTypeface = null;
                    _cachedItalicTypeface = null;
                    _cachedBoldItalicTypeface = null;
                }
                if (weight != FontWeights.Normal && style != FontStyles.Normal)
                {
                    return _cachedBoldItalicTypeface ?? (_cachedBoldItalicTypeface = new Typeface(family, style, weight, baseTf.Stretch));
                }
                if (weight != FontWeights.Normal)
                {
                    return _cachedBoldTypeface ?? (_cachedBoldTypeface = new Typeface(family, style, weight, baseTf.Stretch));
                }
                if (style != FontStyles.Normal)
                {
                    return _cachedItalicTypeface ?? (_cachedItalicTypeface = new Typeface(family, style, weight, baseTf.Stretch));
                }
                return baseTf;
            }

            protected override void ColorizeLine(DocumentLine line)
            {
                if (line.Length == 0) return;
                ChangeLinePart(line.Offset, line.EndOffset, element =>
                {
                    element.TextRunProperties.SetTypographyProperties(NoLigaturesTypographyProperties.Instance);
                });
                string lineText = CurrentContext.Document.GetText(line);
                List<HighlightToken> tokens;
                try
                {
                    tokens = _owner._syntaxMode == "WikiText"
                        ? TokenizeWikiTextLine(lineText)
                        : TokenizeWikiLinkLine(lineText);
                }
                catch
                {
                    return;
                }

                int offset = line.Offset;
                for (int i = 0; i < tokens.Count; i++)
                {
                    var tok = tokens[i];
                    int len = tok.Text != null ? tok.Text.Length : 0;
                    if (len <= 0) continue;
                    if (offset + len > line.EndOffset) len = line.EndOffset - offset;
                    if (len <= 0) break;

                    var capturedTok = tok;
                    ChangeLinePart(offset, offset + len, element =>
                    {
                        if (capturedTok.Foreground != null)
                        {
                            element.TextRunProperties.SetForegroundBrush(capturedTok.Foreground);
                        }
                        if (capturedTok.Weight != FontWeights.Normal || capturedTok.Style != FontStyles.Normal)
                        {
                            element.TextRunProperties.SetTypeface(GetStyledTypeface(
                                element.TextRunProperties.Typeface, capturedTok.Style, capturedTok.Weight));
                        }
                    });
                    offset += len;
                }

                // Render ký tự '|' bằng phông monospace để có khoảng hở tự nhiên hai bên, tránh dính vào chữ kế bên khi dùng phông tỷ lệ (Segoe UI...)
                for (int p = 0; p < lineText.Length; p++)
                {
                    if (lineText[p] == '|')
                    {
                        int pipeOffset = line.Offset + p;
                        ChangeLinePart(pipeOffset, pipeOffset + 1, element =>
                        {
                            var tf = element.TextRunProperties.Typeface;
                            element.TextRunProperties.SetTypeface(
                                (tf.Style == FontStyles.Normal && tf.Weight == FontWeights.Normal)
                                    ? PipeNormalTypeface
                                    : new Typeface(FixedGutterFont, tf.Style, tf.Weight, tf.Stretch));
                        });
                    }
                }
            }
        }

        // --- TOKENIZERS ---
        public static List<HighlightToken> TokenizeWikiLinkLine(string line)
        {
            var tokens = new List<HighlightToken>();
            if (string.IsNullOrEmpty(line)) return tokens;

            int i = 0;
            int len = line.Length;
            StringBuilder plain = new StringBuilder();

            while (i < len)
            {
                if (i + 1 < len && line[i] == '[' && line[i + 1] == '[')
                {
                    if (plain.Length > 0)
                    {
                        tokens.Add(new HighlightToken { Text = plain.ToString(), Foreground = NormalBrush });
                        plain.Clear();
                    }

                    int end = line.IndexOf("]]", i + 2);
                    if (end != -1)
                    {
                        tokens.Add(new HighlightToken { Text = "[[", Foreground = BracketBrush, Weight = FontWeights.Bold });
                        string content = line.Substring(i + 2, end - (i + 2));
                        int pipeIndex = content.IndexOf('|');

                        if (pipeIndex != -1)
                        {
                            string target = content.Substring(0, pipeIndex);
                            string display = content.Substring(pipeIndex + 1);

                            if (target.Length > 0)
                                tokens.Add(new HighlightToken { Text = target, Foreground = TargetBrush });

                            tokens.Add(new HighlightToken { Text = "|", Foreground = PipeBrush });

                            if (display.Length > 0)
                                tokens.Add(new HighlightToken { Text = display, Foreground = DisplayBrush });
                        }
                        else
                        {
                            tokens.Add(new HighlightToken { Text = content, Foreground = TargetBrush });
                        }

                        tokens.Add(new HighlightToken { Text = "]]", Foreground = BracketBrush, Weight = FontWeights.Bold });
                        i = end + 2;
                        continue;
                    }
                }

                plain.Append(line[i]);
                i++;
            }

            if (plain.Length > 0)
            {
                tokens.Add(new HighlightToken { Text = plain.ToString(), Foreground = NormalBrush });
            }

            return tokens;
        }

        public static List<HighlightToken> TokenizeWikiTextLine(string line)
        {
            var tokens = new List<HighlightToken>();
            if (string.IsNullOrEmpty(line)) return tokens;

            string trimmed = line.Trim();

            // 1. Redirect: #REDIRECT [[Target]]
            if (trimmed.StartsWith("#REDIRECT", StringComparison.OrdinalIgnoreCase))
            {
                int rPos = line.IndexOf("#REDIRECT", StringComparison.OrdinalIgnoreCase);
                if (rPos > 0) tokens.Add(new HighlightToken { Text = line.Substring(0, rPos), Foreground = NormalBrush });
                tokens.Add(new HighlightToken { Text = line.Substring(rPos, 9), Foreground = MagicWordBrush, Weight = FontWeights.Bold });
                string restRedir = line.Substring(rPos + 9);
                var subTokens = TokenizeSubContent(restRedir, NormalBrush);
                foreach (var st in subTokens) tokens.Add(st);
                return tokens;
            }

            // 2. Horizontal Rule: ----
            if (trimmed.StartsWith("----") && trimmed.Trim('-').Length == 0)
            {
                tokens.Add(new HighlightToken { Text = line, Foreground = HrBrush, Weight = FontWeights.Bold });
                return tokens;
            }

            // 3. Magic Words: __NOTOC__, __TOC__, etc.
            if (trimmed == "__NOTOC__" || trimmed == "__TOC__" || trimmed == "__FORCETOC__" || trimmed == "__NOEDITSECTION__" || trimmed == "__INDEX__" || trimmed == "__NOINDEX__")
            {
                tokens.Add(new HighlightToken { Text = line, Foreground = MagicWordBrush, Weight = FontWeights.Bold });
                return tokens;
            }

            // 4. Heading == Title ==
            if (trimmed.StartsWith("=") && trimmed.EndsWith("=") && trimmed.Length >= 4)
            {
                int startEqualsCount = 0;
                while (startEqualsCount < line.Length && line[startEqualsCount] == '=') startEqualsCount++;

                int endEqualsCount = 0;
                while (endEqualsCount < line.Length && line[line.Length - 1 - endEqualsCount] == '=') endEqualsCount++;

                int equalsCount = Math.Min(startEqualsCount, endEqualsCount);
                int middleLen = line.Length - 2 * equalsCount;
                if (equalsCount > 0 && middleLen > 0)
                {
                    string startMarks = line.Substring(0, equalsCount);
                    string middle = line.Substring(equalsCount, middleLen);
                    string endMarks = line.Substring(line.Length - equalsCount);

                    tokens.Add(new HighlightToken { Text = startMarks, Foreground = HeadingMarkBrush, Weight = FontWeights.Bold });
                    tokens.Add(new HighlightToken { Text = middle, Foreground = HeadingTitleBrush, Weight = FontWeights.Bold });
                    tokens.Add(new HighlightToken { Text = endMarks, Foreground = HeadingMarkBrush, Weight = FontWeights.Bold });
                    return tokens;
                }
                if (equalsCount > 0)
                {
                    tokens.Add(new HighlightToken { Text = line, Foreground = HeadingMarkBrush, Weight = FontWeights.Bold });
                    return tokens;
                }
            }

            // 5. MediaWiki Tables: {| class="wikitable", |}, |-, !, |
            if (trimmed.StartsWith("{|"))
            {
                int idx = line.IndexOf("{|");
                if (idx > 0) tokens.Add(new HighlightToken { Text = line.Substring(0, idx), Foreground = NormalBrush });
                tokens.Add(new HighlightToken { Text = "{|", Foreground = TableBrush, Weight = FontWeights.Bold });
                string rest = line.Substring(idx + 2);
                if (rest.Length > 0) tokens.Add(new HighlightToken { Text = rest, Foreground = TagAttrBrush });
                return tokens;
            }

            if (trimmed == "|}" || (trimmed.StartsWith("|}") && !trimmed.StartsWith("|}-")))
            {
                int idx = line.IndexOf("|}");
                if (idx > 0) tokens.Add(new HighlightToken { Text = line.Substring(0, idx), Foreground = NormalBrush });
                tokens.Add(new HighlightToken { Text = "|}", Foreground = TableBrush, Weight = FontWeights.Bold });
                string rest = line.Substring(idx + 2);
                if (rest.Length > 0) tokens.Add(new HighlightToken { Text = rest, Foreground = NormalBrush });
                return tokens;
            }

            if (trimmed.StartsWith("|-"))
            {
                int idx = line.IndexOf("|-");
                if (idx > 0) tokens.Add(new HighlightToken { Text = line.Substring(0, idx), Foreground = NormalBrush });
                tokens.Add(new HighlightToken { Text = "|-", Foreground = TableBrush, Weight = FontWeights.Bold });
                string rest = line.Substring(idx + 2);
                if (rest.Length > 0) tokens.Add(new HighlightToken { Text = rest, Foreground = TagAttrBrush });
                return tokens;
            }

            if (trimmed.StartsWith("!"))
            {
                int idx = line.IndexOf('!');
                if (idx > 0) tokens.Add(new HighlightToken { Text = line.Substring(0, idx), Foreground = NormalBrush });
                tokens.Add(new HighlightToken { Text = "!", Foreground = TableHeaderBrush, Weight = FontWeights.Bold });
                string rest = line.Substring(idx + 1);
                var subTokens = TokenizeTableCells(rest, TableHeaderBrush, "!!");
                foreach (var st in subTokens) tokens.Add(st);
                return tokens;
            }

            // Template parameter line "| key = val" or Table cell "| col1 || col2"
            if (trimmed.StartsWith("|"))
            {
                int pipePos = line.IndexOf('|');
                if (pipePos > 0) tokens.Add(new HighlightToken { Text = line.Substring(0, pipePos), Foreground = NormalBrush });

                string rest = line.Substring(pipePos + 1);
                int eqPos = rest.IndexOf('=');

                if (eqPos != -1 && !rest.Substring(0, eqPos).Contains("|") && !rest.Substring(0, eqPos).Contains("["))
                {
                    tokens.Add(new HighlightToken { Text = "|", Foreground = TemplateBracketBrush, Weight = FontWeights.Bold });
                    string keyPart = rest.Substring(0, eqPos);
                    string valPart = rest.Substring(eqPos + 1);

                    tokens.Add(new HighlightToken { Text = keyPart, Foreground = ParamKeyBrush, Weight = FontWeights.SemiBold });
                    tokens.Add(new HighlightToken { Text = "=", Foreground = PipeBrush });

                    if (!string.IsNullOrEmpty(valPart))
                    {
                        var valTokens = TokenizeSubContent(valPart, ParamValBrush);
                        foreach (var vt in valTokens) tokens.Add(vt);
                    }
                    return tokens;
                }
                else
                {
                    tokens.Add(new HighlightToken { Text = "|", Foreground = TableBrush, Weight = FontWeights.Bold });
                    var subTokens = TokenizeTableCells(rest, NormalBrush, "||");
                    foreach (var st in subTokens) tokens.Add(st);
                    return tokens;
                }
            }

            // 6. Lists: *, #, ;, :
            if (trimmed.Length > 0 && (trimmed[0] == '*' || trimmed[0] == '#' || trimmed[0] == ';' || trimmed[0] == ':'))
            {
                int mLen = 0;
                while (mLen < trimmed.Length && (trimmed[mLen] == '*' || trimmed[mLen] == '#' || trimmed[mLen] == ';' || trimmed[mLen] == ':')) mLen++;
                int startIdx = line.IndexOf(trimmed.Substring(0, mLen));
                if (startIdx > 0) tokens.Add(new HighlightToken { Text = line.Substring(0, startIdx), Foreground = NormalBrush });
                tokens.Add(new HighlightToken { Text = trimmed.Substring(0, mLen), Foreground = ListMarkerBrush, Weight = FontWeights.Bold });
                string rest = line.Substring(startIdx + mLen);
                var subTokens = TokenizeSubContent(rest, NormalBrush);
                foreach (var st in subTokens) tokens.Add(st);
                return tokens;
            }

            // 6.5. Infobox / Template Close: }}
            if (trimmed.StartsWith("}}"))
            {
                int closeIdx = line.IndexOf("}}");
                if (closeIdx > 0) tokens.Add(new HighlightToken { Text = line.Substring(0, closeIdx), Foreground = NormalBrush });
                tokens.Add(new HighlightToken { Text = "}}", Foreground = TemplateBracketBrush, Weight = FontWeights.Bold });
                string rest = line.Substring(closeIdx + 2);
                if (rest.Length > 0)
                {
                    var subTokens = TokenizeSubContent(rest, NormalBrush);
                    foreach (var st in subTokens) tokens.Add(st);
                }
                return tokens;
            }

            // 7. General Inline scanning
            return TokenizeInlineWikiText(line, NormalBrush);
        }

        private static List<HighlightToken> TokenizeInlineWikiText(string line, Brush defaultBrush)
        {
            var tokens = new List<HighlightToken>();
            if (string.IsNullOrEmpty(line)) return tokens;

            int i = 0;
            int len = line.Length;
            StringBuilder plain = new StringBuilder();

            while (i < len)
            {
                // Variable close }}}
                if (i + 2 < len && line[i] == '}' && line[i + 1] == '}' && line[i + 2] == '}')
                {
                    if (plain.Length > 0) { tokens.Add(new HighlightToken { Text = plain.ToString(), Foreground = defaultBrush }); plain.Clear(); }
                    tokens.Add(new HighlightToken { Text = "}}}", Foreground = VariableBrush, Weight = FontWeights.Bold });
                    i += 3;
                    continue;
                }

                // Template / Infobox close }}
                if (i + 1 < len && line[i] == '}' && line[i + 1] == '}')
                {
                    if (plain.Length > 0) { tokens.Add(new HighlightToken { Text = plain.ToString(), Foreground = defaultBrush }); plain.Clear(); }
                    tokens.Add(new HighlightToken { Text = "}}", Foreground = TemplateBracketBrush, Weight = FontWeights.Bold });
                    i += 2;
                    continue;
                }

                // Comment <!-- ... -->
                if (i + 3 < len && line.Substring(i, 4) == "<!--")
                {
                    if (plain.Length > 0) { tokens.Add(new HighlightToken { Text = plain.ToString(), Foreground = defaultBrush }); plain.Clear(); }
                    int endCmt = line.IndexOf("-->", i + 4);
                    if (endCmt != -1)
                    {
                        tokens.Add(new HighlightToken { Text = line.Substring(i, (endCmt + 3) - i), Foreground = CommentBrush, Style = FontStyles.Italic });
                        i = endCmt + 3;
                        continue;
                    }
                }

                // Argument / Variable: {{{name|default}}} (3 curly braces)
                if (i + 2 < len && line[i] == '{' && line[i + 1] == '{' && line[i + 2] == '{')
                {
                    if (plain.Length > 0) { tokens.Add(new HighlightToken { Text = plain.ToString(), Foreground = defaultBrush }); plain.Clear(); }
                    int endVar = line.IndexOf("}}}", i + 3);
                    if (endVar != -1)
                    {
                        tokens.Add(new HighlightToken { Text = "{{{", Foreground = VariableBrush, Weight = FontWeights.Bold });
                        string varContent = line.Substring(i + 3, endVar - (i + 3));
                        int pipeIdx = varContent.IndexOf('|');
                        if (pipeIdx != -1)
                        {
                            tokens.Add(new HighlightToken { Text = varContent.Substring(0, pipeIdx), Foreground = ParamKeyBrush, Weight = FontWeights.SemiBold });
                            tokens.Add(new HighlightToken { Text = "|", Foreground = PipeBrush });
                            tokens.Add(new HighlightToken { Text = varContent.Substring(pipeIdx + 1), Foreground = ParamValBrush });
                        }
                        else
                        {
                            tokens.Add(new HighlightToken { Text = varContent, Foreground = VariableBrush, Weight = FontWeights.SemiBold });
                        }
                        tokens.Add(new HighlightToken { Text = "}}}", Foreground = VariableBrush, Weight = FontWeights.Bold });
                        i = endVar + 3;
                        continue;
                    }
                }

                // Template or Parser Function: {{#if:}} or {{Template|...}} (2 curly braces)
                if (i + 1 < len && line[i] == '{' && line[i + 1] == '{')
                {
                    if (plain.Length > 0) { tokens.Add(new HighlightToken { Text = plain.ToString(), Foreground = defaultBrush }); plain.Clear(); }
                    int endTpl = line.IndexOf("}}", i + 2);
                    if (endTpl != -1)
                    {
                        tokens.Add(new HighlightToken { Text = "{{", Foreground = TemplateBracketBrush, Weight = FontWeights.Bold });
                        string tplContent = line.Substring(i + 2, endTpl - (i + 2));
                        int pipeIndex = tplContent.IndexOf('|');

                        if (pipeIndex != -1)
                        {
                            string tplName = tplContent.Substring(0, pipeIndex);
                            string tplArgs = tplContent.Substring(pipeIndex);

                            // Parser Function or Regular Template
                            if (tplName.StartsWith("#"))
                            {
                                tokens.Add(new HighlightToken { Text = tplName, Foreground = ParserFuncBrush, Weight = FontWeights.Bold });
                            }
                            else if (tplName.IndexOf(':') > 0)
                            {
                                int colon = tplName.IndexOf(':');
                                tokens.Add(new HighlightToken { Text = tplName.Substring(0, colon + 1), Foreground = NamespaceBrush, Weight = FontWeights.SemiBold });
                                tokens.Add(new HighlightToken { Text = tplName.Substring(colon + 1), Foreground = TemplateNameBrush, Weight = FontWeights.SemiBold });
                            }
                            else
                            {
                                tokens.Add(new HighlightToken { Text = tplName, Foreground = TemplateNameBrush, Weight = FontWeights.SemiBold });
                            }

                            var argTokens = TokenizeTemplateArgs(tplArgs);
                            foreach (var at in argTokens) tokens.Add(at);
                        }
                        else
                        {
                            if (tplContent.StartsWith("#"))
                            {
                                tokens.Add(new HighlightToken { Text = tplContent, Foreground = ParserFuncBrush, Weight = FontWeights.Bold });
                            }
                            else
                            {
                                tokens.Add(new HighlightToken { Text = tplContent, Foreground = TemplateNameBrush, Weight = FontWeights.SemiBold });
                            }
                        }

                        tokens.Add(new HighlightToken { Text = "}}", Foreground = TemplateBracketBrush, Weight = FontWeights.Bold });
                        i = endTpl + 2;
                        continue;
                    }
                    else
                    {
                        tokens.Add(new HighlightToken { Text = "{{", Foreground = TemplateBracketBrush, Weight = FontWeights.Bold });
                        string tplName = line.Substring(i + 2);
                        if (tplName.Length > 0)
                        {
                            tokens.Add(new HighlightToken { Text = tplName, Foreground = InfoboxHeaderBrush, Weight = FontWeights.Bold });
                        }
                        i = len;
                        break;
                    }
                }

                // Wikilink [[Namespace:Target|Display]]
                if (i + 1 < len && line[i] == '[' && line[i + 1] == '[')
                {
                    if (plain.Length > 0) { tokens.Add(new HighlightToken { Text = plain.ToString(), Foreground = defaultBrush }); plain.Clear(); }
                    int endLink = line.IndexOf("]]", i + 2);
                    if (endLink != -1)
                    {
                        tokens.Add(new HighlightToken { Text = "[[", Foreground = BracketBrush, Weight = FontWeights.Bold });
                        string linkContent = line.Substring(i + 2, endLink - (i + 2));
                        int pipeIndex = linkContent.IndexOf('|');

                        if (pipeIndex != -1)
                        {
                            string target = linkContent.Substring(0, pipeIndex);
                            string display = linkContent.Substring(pipeIndex + 1);

                            // Check Namespace (e.g. File:, Category:, Template:)
                            int colonIdx = target.IndexOf(':');
                            if (colonIdx > 0 && !target.Contains("//"))
                            {
                                tokens.Add(new HighlightToken { Text = target.Substring(0, colonIdx + 1), Foreground = NamespaceBrush, Weight = FontWeights.SemiBold });
                                tokens.Add(new HighlightToken { Text = target.Substring(colonIdx + 1), Foreground = TargetBrush });
                            }
                            else
                            {
                                if (target.Length > 0) tokens.Add(new HighlightToken { Text = target, Foreground = TargetBrush });
                            }

                            tokens.Add(new HighlightToken { Text = "|", Foreground = PipeBrush });
                            if (display.Length > 0)
                            {
                                var dispTokens = TokenizeSubContent(display, DisplayBrush);
                                foreach (var dt in dispTokens) tokens.Add(dt);
                            }
                        }
                        else
                        {
                            int colonIdx = linkContent.IndexOf(':');
                            if (colonIdx > 0 && !linkContent.Contains("//"))
                            {
                                tokens.Add(new HighlightToken { Text = linkContent.Substring(0, colonIdx + 1), Foreground = NamespaceBrush, Weight = FontWeights.SemiBold });
                                tokens.Add(new HighlightToken { Text = linkContent.Substring(colonIdx + 1), Foreground = TargetBrush });
                            }
                            else
                            {
                                tokens.Add(new HighlightToken { Text = linkContent, Foreground = TargetBrush });
                            }
                        }

                        tokens.Add(new HighlightToken { Text = "]]", Foreground = BracketBrush, Weight = FontWeights.Bold });
                        i = endLink + 2;
                        continue;
                    }
                }

                // Bold-Italic '''''text''''' (5 quotes)
                if (i + 4 < len && line[i] == '\'' && line[i + 1] == '\'' && line[i + 2] == '\'' && line[i + 3] == '\'' && line[i + 4] == '\'')
                {
                    if (plain.Length > 0) { tokens.Add(new HighlightToken { Text = plain.ToString(), Foreground = defaultBrush }); plain.Clear(); }
                    int end5 = line.IndexOf("'''''", i + 5);
                    if (end5 != -1)
                    {
                        tokens.Add(new HighlightToken { Text = "'''''", Foreground = BoldBrush });
                        tokens.Add(new HighlightToken { Text = line.Substring(i + 5, end5 - (i + 5)), Foreground = BoldBrush, Weight = FontWeights.Bold, Style = FontStyles.Italic });
                        tokens.Add(new HighlightToken { Text = "'''''", Foreground = BoldBrush });
                        i = end5 + 5;
                        continue;
                    }
                }

                // Bold '''text''' (3 quotes)
                if (i + 2 < len && line[i] == '\'' && line[i + 1] == '\'' && line[i + 2] == '\'')
                {
                    if (plain.Length > 0) { tokens.Add(new HighlightToken { Text = plain.ToString(), Foreground = defaultBrush }); plain.Clear(); }
                    int endBold = line.IndexOf("'''", i + 3);
                    if (endBold != -1)
                    {
                        tokens.Add(new HighlightToken { Text = "'''", Foreground = BoldBrush });
                        tokens.Add(new HighlightToken { Text = line.Substring(i + 3, endBold - (i + 3)), Foreground = BoldBrush, Weight = FontWeights.Bold });
                        tokens.Add(new HighlightToken { Text = "'''", Foreground = BoldBrush });
                        i = endBold + 3;
                        continue;
                    }
                }

                // Italic ''text'' (2 quotes)
                if (i + 1 < len && line[i] == '\'' && line[i + 1] == '\'')
                {
                    if (plain.Length > 0) { tokens.Add(new HighlightToken { Text = plain.ToString(), Foreground = defaultBrush }); plain.Clear(); }
                    int endItalic = line.IndexOf("''", i + 2);
                    if (endItalic != -1)
                    {
                        tokens.Add(new HighlightToken { Text = "''", Foreground = HeadingTitleBrush });
                        tokens.Add(new HighlightToken { Text = line.Substring(i + 2, endItalic - (i + 2)), Foreground = HeadingTitleBrush, Style = FontStyles.Italic });
                        tokens.Add(new HighlightToken { Text = "''", Foreground = HeadingTitleBrush });
                        i = endItalic + 2;
                        continue;
                    }
                }

                // External links [http...]
                if (line[i] == '[' && (i + 7 < len) && (line.Substring(i + 1, 4) == "http" || line.Substring(i + 1, 5) == "https"))
                {
                    int endExt = line.IndexOf(']', i);
                    if (endExt != -1)
                    {
                        if (plain.Length > 0) { tokens.Add(new HighlightToken { Text = plain.ToString(), Foreground = defaultBrush }); plain.Clear(); }
                        tokens.Add(new HighlightToken { Text = "[", Foreground = PipeBrush });
                        string extContent = line.Substring(i + 1, endExt - (i + 1));
                        int spaceIdx = extContent.IndexOf(' ');
                        if (spaceIdx != -1)
                        {
                            tokens.Add(new HighlightToken { Text = extContent.Substring(0, spaceIdx), Foreground = LinkUrlBrush });
                            tokens.Add(new HighlightToken { Text = " ", Foreground = NormalBrush });
                            tokens.Add(new HighlightToken { Text = extContent.Substring(spaceIdx + 1), Foreground = DisplayBrush });
                        }
                        else
                        {
                            tokens.Add(new HighlightToken { Text = extContent, Foreground = LinkUrlBrush });
                        }
                        tokens.Add(new HighlightToken { Text = "]", Foreground = PipeBrush });
                        i = endExt + 1;
                        continue;
                    }
                }

                // HTML / XML Tags: <ref>, <ref name="...">, </ref>, <nowiki>, <gallery>
                if (line[i] == '<')
                {
                    int endTag = line.IndexOf('>', i);
                    if (endTag != -1)
                    {
                        if (plain.Length > 0) { tokens.Add(new HighlightToken { Text = plain.ToString(), Foreground = defaultBrush }); plain.Clear(); }
                        string tagBody = line.Substring(i, (endTag + 1) - i);
                        tokens.Add(new HighlightToken { Text = tagBody, Foreground = TagBrush, Weight = FontWeights.SemiBold });
                        i = endTag + 1;
                        continue;
                    }
                }

                plain.Append(line[i]);
                i++;
            }

            if (plain.Length > 0)
            {
                tokens.Add(new HighlightToken { Text = plain.ToString(), Foreground = defaultBrush });
            }

            return tokens;
        }

        private static List<HighlightToken> TokenizeTableCells(string content, Brush defaultBrush, string separator)
        {
            var tokens = new List<HighlightToken>();
            if (string.IsNullOrEmpty(content)) return tokens;

            int lastIdx = 0;
            int sepIdx = content.IndexOf(separator, StringComparison.Ordinal);

            while (sepIdx != -1)
            {
                string cellText = content.Substring(lastIdx, sepIdx - lastIdx);
                var cellTokens = TokenizeSubContent(cellText, defaultBrush);
                foreach (var ct in cellTokens) tokens.Add(ct);

                tokens.Add(new HighlightToken { Text = separator, Foreground = separator == "!!" ? TableHeaderBrush : TableBrush, Weight = FontWeights.Bold });
                lastIdx = sepIdx + separator.Length;
                sepIdx = content.IndexOf(separator, lastIdx, StringComparison.Ordinal);
            }

            if (lastIdx < content.Length)
            {
                string cellText = content.Substring(lastIdx);
                var cellTokens = TokenizeSubContent(cellText, defaultBrush);
                foreach (var ct in cellTokens) tokens.Add(ct);
            }

            return tokens;
        }

        private static List<HighlightToken> TokenizeSubContent(string content, Brush defaultBrush)
        {
            if (string.IsNullOrEmpty(content)) return new List<HighlightToken>();
            return TokenizeInlineWikiText(content, defaultBrush);
        }

        private static List<HighlightToken> TokenizeTemplateArgs(string tplArgs)
        {
            var tokens = new List<HighlightToken>();
            if (string.IsNullOrEmpty(tplArgs)) return tokens;

            int argPos = 0;
            StringBuilder argBuf = new StringBuilder();

            while (argPos < tplArgs.Length)
            {
                if (tplArgs[argPos] == '|')
                {
                    if (argBuf.Length > 0)
                    {
                        string argText = argBuf.ToString();
                        int eq = argText.IndexOf('=');
                        if (eq != -1)
                        {
                            tokens.Add(new HighlightToken { Text = argText.Substring(0, eq), Foreground = ParamKeyBrush, Weight = FontWeights.SemiBold });
                            tokens.Add(new HighlightToken { Text = "=", Foreground = PipeBrush });
                            string val = argText.Substring(eq + 1);
                            var vTokens = TokenizeSubContent(val, ParamValBrush);
                            foreach (var vt in vTokens) tokens.Add(vt);
                        }
                        else
                        {
                            var subTokens = TokenizeSubContent(argText, NormalBrush);
                            foreach (var st in subTokens) tokens.Add(st);
                        }
                        argBuf.Clear();
                    }
                    tokens.Add(new HighlightToken { Text = "|", Foreground = PipeBrush });
                }
                else
                {
                    argBuf.Append(tplArgs[argPos]);
                }
                argPos++;
            }

            if (argBuf.Length > 0)
            {
                string argText = argBuf.ToString();
                int eq = argText.IndexOf('=');
                if (eq != -1)
                {
                    tokens.Add(new HighlightToken { Text = argText.Substring(0, eq), Foreground = ParamKeyBrush, Weight = FontWeights.SemiBold });
                    tokens.Add(new HighlightToken { Text = "=", Foreground = PipeBrush });
                    string val = argText.Substring(eq + 1);
                    var vTokens = TokenizeSubContent(val, ParamValBrush);
                    foreach (var vt in vTokens) tokens.Add(vt);
                }
                else
                {
                    var subTokens = TokenizeSubContent(argText, NormalBrush);
                    foreach (var st in subTokens) tokens.Add(st);
                }
            }

            return tokens;
        }
    }
}