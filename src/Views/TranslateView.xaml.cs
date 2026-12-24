using System;

using System.Collections;

using System.Collections.Generic;

using System.Diagnostics;

using System.IO;

using System.Linq;

using System.Net;

using System.Net.Http;

using System.Runtime.InteropServices;

using System.Text;

using System.Text.RegularExpressions;

using System.Threading;

using System.Threading.Tasks;

using System.Windows;

using System.Windows.Controls;

using System.Windows.Controls.Primitives;

using System.Windows.Documents;

using System.Windows.Input;

using System.Windows.Media;

using System.Windows.Media.Animation;

using System.Windows.Threading;

using System.Web.Script.Serialization;

using System.Windows.Interop;

using EtherEditorNative.Backend;

using Microsoft.Win32;

namespace EtherEditorNative.Views

{

public partial class TranslateView : UserControl

{

public class TextMapItem

{

public string Id { get; set; }

public string SourceText { get; set; }

public string TargetText { get; set; }

public string GameId { get; set; }

}

private readonly DatabaseService _dbService;

private readonly LogicService _logicService;

private readonly ProjectService _projectService;

private string _currentFilePath = "";

private string _currentGame = "hsr";

private bool _isPreviewActive = false;

public static readonly DependencyProperty IsTabActiveProperty =

DependencyProperty.RegisterAttached("IsTabActive", typeof(bool), typeof(TranslateView), new PropertyMetadata(false));

public static bool GetIsTabActive(DependencyObject obj)

{

return (bool)obj.GetValue(IsTabActiveProperty);

}

public static void SetIsTabActive(DependencyObject obj, bool value)

{

obj.SetValue(IsTabActiveProperty, value);

}

private static readonly Geometry _geoBotPassCheck = (Geometry)Geometry.Parse("M 6.5 12.5 L 10 16 L 17.5 8.5").GetAsFrozen();

private static readonly Geometry _geoBotPassCross = (Geometry)Geometry.Parse("M 8 8 L 16 16 M 16 8 L 8 16").GetAsFrozen();

// Trạng thái Kéo Thả Wikilink & Điều chỉnh số từ thay thế qua Lăn chuột (Mouse Wheel)

private static bool _isDraggingWikilink = false;

private static string _draggedWikilinkText = null;

private static TextBox _activeDragTargetTextBox = null;
private static TextBox _dragSourceTargetTextBox = null;

private static int _dragReplaceWordCount = 1;

private static Action _refreshDragSelection = null;

// Win32 Low-Level Mouse Hook bắt sự kiện Lăn chuột chính xác 100% trong lúc Kéo Thả OLE

private delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

[DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]

private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

[DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]

[return: MarshalAs(UnmanagedType.Bool)]

private static extern bool UnhookWindowsHookEx(IntPtr hhk);

[DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]

private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

[DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]

private static extern IntPtr GetModuleHandle(string lpModuleName);

[StructLayout(LayoutKind.Sequential)]

private struct POINT

{

public int x;

public int y;

}

[StructLayout(LayoutKind.Sequential)]

private struct MSLLHOOKSTRUCT

{

public POINT pt;

public uint mouseData;

public uint flags;

public uint time;

public IntPtr dwExtraInfo;

}

private const int WH_MOUSE_LL = 14;

private const int WM_MOUSEWHEEL = 0x020A;

private static IntPtr _dragMouseHookId = IntPtr.Zero;

private static LowLevelMouseProc _dragMouseHookProc = null;

private static void StartDragMouseHook()

{

try

{

if (_dragMouseHookId != IntPtr.Zero) return;

_dragMouseHookProc = DragMouseHookCallback;

using (var curProcess = Process.GetCurrentProcess())

using (var curModule = curProcess.MainModule)

{

_dragMouseHookId = SetWindowsHookEx(WH_MOUSE_LL, _dragMouseHookProc, GetModuleHandle(curModule.ModuleName), 0);

}

}

catch { }

}

private static void StopDragMouseHook()

{

try

{

if (_dragMouseHookId != IntPtr.Zero)

{

UnhookWindowsHookEx(_dragMouseHookId);

_dragMouseHookId = IntPtr.Zero;

_dragMouseHookProc = null;

}

}

catch { }

}

private static IntPtr DragMouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)

{

if (nCode >= 0 && wParam == (IntPtr)WM_MOUSEWHEEL && _isDraggingWikilink)

{

try

{

var hookStruct = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));

short delta = (short)((hookStruct.mouseData >> 16) & 0xFFFF);

if (delta > 0)

{

_dragReplaceWordCount = Math.Min(15, _dragReplaceWordCount + 1);

}

else if (delta < 0)

{

_dragReplaceWordCount = Math.Max(0, _dragReplaceWordCount - 1);

}

if (_refreshDragSelection != null && Application.Current != null && Application.Current.Dispatcher != null)

{

Application.Current.Dispatcher.BeginInvoke(new Action(() =>

{

try

{

if (_refreshDragSelection != null)

_refreshDragSelection();

}

catch { }

}));

}

}

catch { }

return (IntPtr)1;

}

return CallNextHookEx(_dragMouseHookId, nCode, wParam, lParam);

}

public class TabItemData

{

public int Id { get; set; }

public string Title { get; set; }

public string TitleVi { get; set; }

public string TitleEn { get; set; }

public string Content { get; set; }

public string SourceContent { get; set; }

public string FilePath { get; set; }

public string PreviewHtml { get; set; }

public string LastParsedWikitext { get; set; }

public string LastParsedGame { get; set; }

public bool IsPreviewActive { get; set; }

public Border TabBorder { get; set; }

public Border TopIndicator { get; set; }

public System.Windows.Shapes.Path IconPath { get; set; }

public TextBlock TitleBlock { get; set; }

public System.Windows.Shapes.Path ClosePath { get; set; }

public Dictionary<string, object> AssistantState { get; set; }

}

public class TabSessionItem

{

public int Id { get; set; }

public string Title { get; set; }

public string TitleVi { get; set; }

public string TitleEn { get; set; }

public string Content { get; set; }

public string SourceContent { get; set; }

public string FilePath { get; set; }

public string PreviewHtml { get; set; }

public string LastParsedWikitext { get; set; }

public string LastParsedGame { get; set; }

public bool IsActive { get; set; }

public bool IsPreviewActive { get; set; }

public Dictionary<string, object> AssistantState { get; set; }

}

public class TabSessionContainer

{

public int ActiveTabId { get; set; }

public int TabCounter { get; set; }

public string CurrentFilePath { get; set; }

public string CurrentGame { get; set; }

public string TitleEn { get; set; }

public string TitleVi { get; set; }

public string LastSavedTime { get; set; }

public bool IsPreviewActive { get; set; }

public string LastParsedHtml { get; set; }

public string LastParsedWikitext { get; set; }

public string LastParsedGame { get; set; }

public string PreviewArticleTitle { get; set; }

public string PreviewArticleMeta { get; set; }

public List<string> ArticleQueue { get; set; }

public int CurrentQueueIndex { get; set; }

public List<TabSessionItem> Tabs { get; set; }

public TabSessionContainer()

{

Tabs = new List<TabSessionItem>();

ArticleQueue = new List<string>();

}

}

private DispatcherTimer _autoSaveDebounceTimer;

private DispatcherTimer _autoSavePeriodicTimer;
private DateTime _lastAutoSaveTime = DateTime.MinValue;

private string FormatSavedElapsedText()
{
    if (_lastAutoSaveTime == DateTime.MinValue) return "Đã lưu";
    int mins = (int)(DateTime.Now - _lastAutoSaveTime).TotalMinutes;
    if (mins < 1) return "Đã lưu (vừa xong)";
    if (mins < 60) return string.Format("Đã lưu ({0} phút trước)", mins);
    return string.Format("Đã lưu ({0} giờ trước)", mins / 60);
}

private DispatcherTimer _healthStatsTimer;

private Process _currentProcess;

private TimeSpan _lastCpuTime;

private DateTime _lastCpuCheckTime;

private int _tabCounter = 1;

private List<TabItemData> _tabList = new List<TabItemData>();

private TabItemData _activeTab = null;

private readonly SortedSet<int> _recycledTabIds = new SortedSet<int>();

private TabItemData _dragTabItem = null;

private Point _dragTabStartPoint;

private bool _isReorderingTab = false;

// Article Queue state fields

private List<string> _articleQueue = new List<string>();

private int _currentQueueIndex = -1;

private readonly FandomRecentChangesService _recentChangesService = new FandomRecentChangesService();

private DispatcherTimer _recentChangesTimer;

private int _recentChangesCountdown = 1800;

private int _recentChangesInterval = 1800;

private string _latestRecentChangesTimestamp = null;

private List<WikiRecentChangeItem> _localChangesList = new List<WikiRecentChangeItem>();

private bool _isFetchingRecentChanges = false;

// Assistant Session State Caches (Preserves user drafts and original English parsed values)

private readonly Dictionary<string, string> _assistantWikilinkMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

private readonly Dictionary<string, string> _assistantWikilinkReverseMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

private readonly HashSet<string> _assistantReplacedWikilinks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

private bool _isAssistantApplying = false;

private bool _isSwitchingTab = false;

private readonly Dictionary<string, string> _assistantInfoboxDrafts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

private readonly Dictionary<string, string> _assistantInfoboxOriginals = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

private readonly HashSet<string> _assistantAppliedInfobox = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

private readonly Dictionary<string, string> _assistantTemplateDrafts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

private readonly Dictionary<string, string> _assistantTemplateOriginals = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

private readonly HashSet<string> _assistantAppliedTemplates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

private readonly Dictionary<string, string> _assistantRefDrafts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

private readonly Dictionary<string, string> _assistantRefOriginals = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

private readonly HashSet<string> _assistantAppliedRefs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

private readonly Dictionary<int, string> _assistantProseDrafts = new Dictionary<int, string>();

private readonly Dictionary<int, string> _assistantProseOriginals = new Dictionary<int, string>();

private readonly HashSet<int> _assistantAppliedProseLines = new HashSet<int>();

private readonly Dictionary<int, string> _assistantAutoDrafts = new Dictionary<int, string>();

private readonly Dictionary<int, string> _assistantAutoOriginals = new Dictionary<int, string>();

private readonly HashSet<int> _assistantAppliedAutoLines = new HashSet<int>();

private readonly Dictionary<string, string> _assistantInterwikiDrafts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

private readonly HashSet<string> _assistantAppliedInterwiki = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

private readonly Dictionary<string, string> _assistantTabLoadedText = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

public void UpdateAssistantRevertButton(Button btn, bool canRevert)

{

if (btn == null) return;

btn.IsEnabled = canRevert;

btn.Opacity = canRevert ? 1.0 : 0.4;

}

public void UpdateAllAssistantRevertButtons()

{

bool canRevertInterwiki = !string.IsNullOrEmpty(_textBeforeInterwikiApply);
UpdateAssistantRevertButton(BtnInterwikiRevert, canRevertInterwiki);
UpdateAssistantRevertButton(BtnApplyAllInterwiki, true);

bool canRevertProse = _proseHasEditorBackup || !string.IsNullOrEmpty(_textBeforeProseApply);
UpdateAssistantRevertButton(BtnProseRevert, canRevertProse);
UpdateAssistantRevertButton(BtnApplyAllProse, true);

// Hợp nhất trạng thái nút Khôi phục toàn tab
bool canRevert = !string.IsNullOrEmpty(_textBeforeTierAutoApplyAll)
              || !string.IsNullOrEmpty(_textBeforeAutoReplace)
              || !string.IsNullOrEmpty(_textBeforeWikilinkApply)
              || !string.IsNullOrEmpty(_textBeforeTemplateApply)
              || !string.IsNullOrEmpty(_textBeforeRefApply)
              || !string.IsNullOrEmpty(_textBeforeInfoboxApply)
              || _proseHasEditorBackup
              || !string.IsNullOrEmpty(_textBeforeProseApply)
              || !string.IsNullOrEmpty(_textBeforeInterwikiApply);
UpdateAssistantRevertButton(BtnTierAutoRevertAll, canRevert);
UpdateAssistantRevertButton(BtnTierAutoApplyAll, true);

}

public void InvalidateAssistantTabCache(string specificTab = null)

{

if (string.IsNullOrEmpty(specificTab))

{

_assistantTabLoadedText.Clear();

_cachedAutoItems = null;

_cachedAutoWorkingText = null;

_preloadedAutoWorkingText = null;

_precountedAutoText = null;

}

else

{

_assistantTabLoadedText.Remove(specificTab);

if (specificTab.Equals("auto", StringComparison.OrdinalIgnoreCase))

{

_cachedAutoItems = null;

_cachedAutoWorkingText = null;

_preloadedAutoWorkingText = null;

_precountedAutoText = null;

}

}

}

private TextBox _lastFocusedProseTextBox = null;

public void ResetAssistantSession()

{

_assistantTabLoadedText.Clear();

_cachedAutoItems = null;

_cachedAutoWorkingText = null;

_preloadedAutoWorkingText = null;

_precountedAutoText = null;

_assistantWikilinkMap.Clear();

_assistantWikilinkReverseMap.Clear();

_assistantReplacedWikilinks.Clear();

_assistantInfoboxDrafts.Clear();

_assistantInfoboxOriginals.Clear();

_assistantAppliedInfobox.Clear();

_assistantTemplateDrafts.Clear();

_assistantTemplateOriginals.Clear();

_assistantAppliedTemplates.Clear();

_assistantRefDrafts.Clear();

_assistantRefOriginals.Clear();

_assistantAppliedRefs.Clear();

_assistantProseDrafts.Clear();

_assistantProseOriginals.Clear();

_assistantAppliedProseLines.Clear();

_assistantAutoDrafts.Clear();

_assistantAutoOriginals.Clear();

_assistantAppliedAutoLines.Clear();

_textBeforeWikilinkApply = null;

_textBeforeInfoboxApply = null;

_textBeforeTemplateApply = null;

_textBeforeRefApply = null;

_textBeforeInterwikiApply = null;

_textBeforeProseApply = null;

_proseHasEditorBackup = false;

_textBeforeAutoReplace = null;

_appliedLinesBeforeAutoReplace = null;

_assistantInterwikiDrafts.Clear();

_assistantAppliedInterwiki.Clear();

_hasRunAssistantAutoLookup = false;
_precountedAutoText = null;
_precountInProgressText = null;
_precountedWiki = 0;
_precountedInfo = 0;
_precountedTpl = 0;
_precountedAuto = 0;
_lastAssistantEditTextBox = null;
_lastAssistantSelStart = 0;
_lastAssistantSelLength = 0;
_lastAssistantEnTextBox = null;
_lastSelectedAssistantEnText = "";
_lastAssistantEnInteractedMoreRecently = false;
_lastParsedHtml = "";
_lastParsedWikitext = "";
_isWbPreviewLoaded = false;

foreach (var sp in new StackPanel[]
{
    StackWikilinkNeedInput, StackWikilinkMatched, StackWikilinkRows,
    StackInfoboxNeedInput, StackInfoboxMatched, StackInfoboxRows,
    StackTemplateNeedInput, StackTemplateMatched, StackTemplateRows,
    StackAutoNeedInput, StackAutoMatched, StackAutoRows,
    StackInterwikiRows, StackRefNeedInput, StackRefMatched, StackRefRows, StackProseRows
})
{
    if (sp != null) sp.Children.Clear();
}

SetTierAutoLookupButtonState("idle");

_lookupFlagQueue.Clear();
_activeLookupFlagIndex = -1;
RefreshLookupFlagBarUI();

UpdateAllAssistantRevertButtons();

}

public Dictionary<string, object> CollectAssistantState()

{

var state = new Dictionary<string, object>();

// Wikilink

state["wikilink_map"] = new Dictionary<string, string>(_assistantWikilinkMap);

state["wikilink_reverse_map"] = new Dictionary<string, string>(_assistantWikilinkReverseMap);

state["wikilink_replaced"] = new List<string>(_assistantReplacedWikilinks);

// Revert Backup Texts

if (_textBeforeWikilinkApply != null) state["backup_wikilink"] = _textBeforeWikilinkApply;

if (_textBeforeInfoboxApply != null) state["backup_infobox"] = _textBeforeInfoboxApply;

if (_textBeforeTemplateApply != null) state["backup_template"] = _textBeforeTemplateApply;

if (_textBeforeRefApply != null) state["backup_ref"] = _textBeforeRefApply;

if (_textBeforeInterwikiApply != null) state["backup_interwiki"] = _textBeforeInterwikiApply;

if (_textBeforeProseApply != null) state["backup_prose"] = _textBeforeProseApply;

if (_textBeforeAutoReplace != null) state["backup_auto"] = _textBeforeAutoReplace;

// Infobox

state["infobox_drafts"] = new Dictionary<string, string>(_assistantInfoboxDrafts);

state["infobox_originals"] = new Dictionary<string, string>(_assistantInfoboxOriginals);

state["infobox_applied"] = new List<string>(_assistantAppliedInfobox);

// Templates

state["template_drafts"] = new Dictionary<string, string>(_assistantTemplateDrafts);

state["template_originals"] = new Dictionary<string, string>(_assistantTemplateOriginals);

state["template_applied"] = new List<string>(_assistantAppliedTemplates);

// Ref

state["ref_drafts"] = new Dictionary<string, string>(_assistantRefDrafts);

state["ref_originals"] = new Dictionary<string, string>(_assistantRefOriginals);

state["ref_applied"] = new List<string>(_assistantAppliedRefs);

// Prose (convert int keys to string for JSON compatibility)

var proseDrafts = new Dictionary<string, string>();

foreach (var kvp in _assistantProseDrafts) proseDrafts[kvp.Key.ToString()] = kvp.Value;

state["prose_drafts"] = proseDrafts;

var proseOriginals = new Dictionary<string, string>();

foreach (var kvp in _assistantProseOriginals) proseOriginals[kvp.Key.ToString()] = kvp.Value;

state["prose_originals"] = proseOriginals;

var proseApplied = new List<int>(_assistantAppliedProseLines);

state["prose_applied"] = proseApplied;

// Auto

var autoDrafts = new Dictionary<string, string>();

foreach (var kvp in _assistantAutoDrafts) autoDrafts[kvp.Key.ToString()] = kvp.Value;

state["auto_drafts"] = autoDrafts;

var autoOriginals = new Dictionary<string, string>();

foreach (var kvp in _assistantAutoOriginals) autoOriginals[kvp.Key.ToString()] = kvp.Value;

state["auto_originals"] = autoOriginals;

var autoApplied = new List<int>(_assistantAppliedAutoLines);

state["auto_applied"] = autoApplied;

// Interwiki

state["interwiki_drafts"] = new Dictionary<string, string>(_assistantInterwikiDrafts);

state["interwiki_applied"] = new List<string>(_assistantAppliedInterwiki);

state["has_run_auto_lookup"] = _hasRunAssistantAutoLookup;

if (_textBeforeTierAutoApplyAll != null) state["backup_global"] = _textBeforeTierAutoApplyAll;

var flagList = new List<Dictionary<string, object>>();
foreach (var flag in _lookupFlagQueue)
{
    var itemDict = new Dictionary<string, object>();
    itemDict["phrase"] = flag.Phrase ?? "";
    itemDict["is_done"] = flag.IsDone;
    itemDict["lines"] = flag.MatchedLineNums != null ? new List<int>(flag.MatchedLineNums) : new List<int>();
    flagList.Add(itemDict);
}
state["lookup_flags"] = flagList;
state["active_lookup_flag_index"] = _activeLookupFlagIndex;

return state;

}

public void RestoreAssistantState(Dictionary<string, object> state)

{

if (state == null) return;

ResetAssistantSession();

try

{

// Helper to restore dictionary

Action<Dictionary<string, string>, string> restoreDict = delegate(Dictionary<string, string> target, string key)

{

if (state.ContainsKey(key))

{

var dict = state[key] as System.Collections.IDictionary;

if (dict != null)

{

foreach (System.Collections.DictionaryEntry entry in dict)

{

if (entry.Key != null && entry.Value != null)

{

target[entry.Key.ToString()] = entry.Value.ToString();

}

}

}

}

};

// Helper to restore string hashset

Action<HashSet<string>, string> restoreSet = delegate(HashSet<string> target, string key)

{

if (state.ContainsKey(key))

{

var list = state[key] as System.Collections.IEnumerable;

if (list != null)

{

foreach (object item in list)

{

if (item != null)

{

target.Add(item.ToString());

}

}

}

}

};

restoreDict(_assistantWikilinkMap, "wikilink_map");

restoreDict(_assistantWikilinkReverseMap, "wikilink_reverse_map");

restoreSet(_assistantReplacedWikilinks, "wikilink_replaced");

restoreDict(_assistantInfoboxDrafts, "infobox_drafts");

restoreDict(_assistantInfoboxOriginals, "infobox_originals");

restoreSet(_assistantAppliedInfobox, "infobox_applied");

restoreDict(_assistantTemplateDrafts, "template_drafts");

restoreDict(_assistantTemplateOriginals, "template_originals");

restoreSet(_assistantAppliedTemplates, "template_applied");

restoreDict(_assistantRefDrafts, "ref_drafts");

restoreDict(_assistantRefOriginals, "ref_originals");

restoreSet(_assistantAppliedRefs, "ref_applied");

if (state.ContainsKey("prose_drafts"))

{

var pd = state["prose_drafts"] as System.Collections.IDictionary;

if (pd != null)

{

foreach (System.Collections.DictionaryEntry entry in pd)

{

int lineNum;

if (entry.Key != null && int.TryParse(entry.Key.ToString(), out lineNum) && entry.Value != null)

{

_assistantProseDrafts[lineNum] = entry.Value.ToString();

}

}

}

}

if (state.ContainsKey("prose_originals"))

{

var po = state["prose_originals"] as System.Collections.IDictionary;

if (po != null)

{

foreach (System.Collections.DictionaryEntry entry in po)

{

int lineNum;

if (entry.Key != null && int.TryParse(entry.Key.ToString(), out lineNum) && entry.Value != null)

{

_assistantProseOriginals[lineNum] = entry.Value.ToString();

}

}

}

}

if (state.ContainsKey("prose_applied"))

{

var pl = state["prose_applied"] as System.Collections.IEnumerable;

if (pl != null)

{

foreach (object item in pl)

{

if (item != null)

{

int lineNum;

if (int.TryParse(item.ToString(), out lineNum))

{

_assistantAppliedProseLines.Add(lineNum);

}

}

}

}

}

// Restore Auto

if (state.ContainsKey("auto_drafts"))

{

var dict = state["auto_drafts"] as System.Collections.IDictionary;

if (dict != null)

{

foreach (System.Collections.DictionaryEntry entry in dict)

{

int lineNum;

if (entry.Key != null && int.TryParse(entry.Key.ToString(), out lineNum) && entry.Value != null)

{

_assistantAutoDrafts[lineNum] = entry.Value.ToString();

}

}

}

}

if (state.ContainsKey("auto_originals"))

{

var dict = state["auto_originals"] as System.Collections.IDictionary;

if (dict != null)

{

foreach (System.Collections.DictionaryEntry entry in dict)

{

int lineNum;

if (entry.Key != null && int.TryParse(entry.Key.ToString(), out lineNum) && entry.Value != null)

{

_assistantAutoOriginals[lineNum] = entry.Value.ToString();

}

}

}

}

if (state.ContainsKey("auto_applied"))

{

var al = state["auto_applied"] as System.Collections.IEnumerable;

if (al != null)

{

foreach (object item in al)

{

if (item != null)

{

int lineNum;

if (int.TryParse(item.ToString(), out lineNum))

{

_assistantAppliedAutoLines.Add(lineNum);

}

}

}

}

}

restoreDict(_assistantInterwikiDrafts, "interwiki_drafts");

restoreSet(_assistantAppliedInterwiki, "interwiki_applied");

if (state.ContainsKey("backup_wikilink") && state["backup_wikilink"] != null) _textBeforeWikilinkApply = state["backup_wikilink"].ToString();

if (state.ContainsKey("backup_infobox") && state["backup_infobox"] != null) _textBeforeInfoboxApply = state["backup_infobox"].ToString();

if (state.ContainsKey("backup_template") && state["backup_template"] != null) _textBeforeTemplateApply = state["backup_template"].ToString();

if (state.ContainsKey("backup_ref") && state["backup_ref"] != null) _textBeforeRefApply = state["backup_ref"].ToString();

if (state.ContainsKey("backup_interwiki") && state["backup_interwiki"] != null) _textBeforeInterwikiApply = state["backup_interwiki"].ToString();

if (state.ContainsKey("backup_prose") && state["backup_prose"] != null)

{

_textBeforeProseApply = state["backup_prose"].ToString();

_proseHasEditorBackup = !string.IsNullOrEmpty(_textBeforeProseApply);

}

if (state.ContainsKey("backup_auto") && state["backup_auto"] != null) _textBeforeAutoReplace = state["backup_auto"].ToString();

if (state.ContainsKey("backup_global") && state["backup_global"] != null) _textBeforeTierAutoApplyAll = state["backup_global"].ToString();

bool hasRunLookup = false;
if (state.ContainsKey("has_run_auto_lookup") && state["has_run_auto_lookup"] != null)
{
    bool.TryParse(state["has_run_auto_lookup"].ToString(), out hasRunLookup);
}
_hasRunAssistantAutoLookup = hasRunLookup;
SetTierAutoLookupButtonState(hasRunLookup ? "completed" : "idle");

if (state.ContainsKey("lookup_flags"))
{
    var fl = state["lookup_flags"] as System.Collections.IEnumerable;
    if (fl != null)
    {
        foreach (object entryObj in fl)
        {
            var dict = entryObj as System.Collections.IDictionary;
            if (dict == null) continue;
            string phrase = dict.Contains("phrase") && dict["phrase"] != null ? dict["phrase"].ToString() : "";
            if (string.IsNullOrWhiteSpace(phrase)) continue;

            bool isDone = false;
            if (dict.Contains("is_done") && dict["is_done"] != null)
            {
                bool.TryParse(dict["is_done"].ToString(), out isDone);
            }

            var lines = new List<int>();
            if (dict.Contains("lines"))
            {
                var lineList = dict["lines"] as System.Collections.IEnumerable;
                if (lineList != null)
                {
                    foreach (object lnObj in lineList)
                    {
                        int ln;
                        if (lnObj != null && int.TryParse(lnObj.ToString(), out ln))
                        {
                            lines.Add(ln);
                        }
                    }
                }
            }

            _lookupFlagQueue.Add(new LookupFlagItem
            {
                Phrase = phrase,
                IsDone = isDone,
                MatchedLineNums = lines
            });
        }
    }
}

int savedFlagIdx = -1;
if (state.ContainsKey("active_lookup_flag_index") && state["active_lookup_flag_index"] != null)
{
    int.TryParse(state["active_lookup_flag_index"].ToString(), out savedFlagIdx);
}
_activeLookupFlagIndex = (_lookupFlagQueue.Count == 0)
    ? -1
    : Math.Max(-1, Math.Min(savedFlagIdx, _lookupFlagQueue.Count - 1));
RefreshLookupFlagBarUI();

UpdateAllAssistantRevertButtons();

}

catch { }

}

public class ProseCardItem

{

public int LineNum;

public string OriginalText;

public TextBox ViBox;

public List<Tuple<string, string, string>> Wikilinks;

public CheckBox CheckBox;

}

private readonly List<ProseCardItem> _activeProseCards = new List<ProseCardItem>();

public static TranslateView Instance { get; private set; }

public void SetActiveGame(string gameId)

{

if (!string.IsNullOrEmpty(gameId))

{

_currentGame = gameId.Trim().ToLowerInvariant();

PopulateGameDropdowns();

SetSelectedGameId(_currentGame);

}

}

private string _lastInstalledGamesCacheKey = null;

public void PopulateGameDropdowns()

{

if (_dbService == null) return;

var installedGames = _dbService.GetInstalledGames();

string currentKey = installedGames != null && installedGames.Count > 0

? string.Join(",", installedGames.ConvertAll(g => g.GameId))

: "";

// Tránh xóa và nạp lại ComboBox tốn tài nguyên nếu danh sách game không thay đổi

if (_lastInstalledGamesCacheKey != null && _lastInstalledGamesCacheKey == currentKey &&

CmbGameSelect != null && CmbGameSelect.Items.Count > 0)

{

return;

}

bool listChanged = _lastInstalledGamesCacheKey != null && _lastInstalledGamesCacheKey != currentKey;
_lastInstalledGamesCacheKey = currentKey;
if (listChanged)
{
    InvalidateAssistantTabCache();
    if (IsVisible && TxtEditorContent != null && !string.IsNullOrWhiteSpace(TxtEditorContent.Text))
    {
        RunPasteFreezeAndPrecountAsync(TxtEditorContent.Text);
    }
}

// 1. Sidebar Game Selector (CmbGameSelect - Bước 1: Chọn game)

if (CmbGameSelect != null)

{

string previousGame = GetSelectedGameId();

if (string.IsNullOrEmpty(previousGame))

{

previousGame = _currentGame;

}

CmbGameSelect.SelectionChanged -= CmbGameSelect_SelectionChanged;

CmbGameSelect.Items.Clear();

if (installedGames != null && installedGames.Count > 0)

{

ComboBoxItem selectedItem = null;

foreach (var g in installedGames)

{

var item = new ComboBoxItem

{

Content = g.FullName,

Tag = g.GameId

};

CmbGameSelect.Items.Add(item);

if (selectedItem == null && (string.Equals(g.GameId, previousGame, StringComparison.OrdinalIgnoreCase) ||

string.Equals(g.GameId, _currentGame, StringComparison.OrdinalIgnoreCase)))

{

selectedItem = item;

}

}

if (selectedItem == null && CmbGameSelect.Items.Count > 0)

{

selectedItem = CmbGameSelect.Items[0] as ComboBoxItem;

}

CmbGameSelect.SelectedItem = selectedItem;

if (selectedItem != null && selectedItem.Tag != null)

{

_currentGame = selectedItem.Tag.ToString();

}

}

else

{

var emptyItem = new ComboBoxItem

{

Content = "Chưa có CSDL game nào",

Tag = "",

IsEnabled = false

};

CmbGameSelect.Items.Add(emptyItem);

CmbGameSelect.SelectedItem = emptyItem;

_currentGame = "";

}

CmbGameSelect.SelectionChanged += CmbGameSelect_SelectionChanged;

}

// 3. Quick Lookup Game Selector (CmbLookupGame - Tra cứu nhanh)

PopulateInstalledGamesDropdown();

}

public TranslateView()

{

Instance = this;

InitializeComponent();

string projectRoot = GetProjectRootDir();

_dbService = new DatabaseService(projectRoot);

_logicService = new LogicService(projectRoot);

_projectService = new ProjectService(projectRoot);

PopulateGameDropdowns();

ResetLookupUI();

PreviewKeyDown += TranslateView_PreviewKeyDown;

Unloaded += TranslateView_Unloaded;

Loaded += (s, e) =>

{

PopulateGameDropdowns();

UpdateQueueStatusUI();

if (StackLookupResults != null && StackLookupResults.Children.Count == 0)

{

ResetLookupUI();

}

};

IsVisibleChanged += (s, e) =>

{

if (IsVisible)

{

PopulateGameDropdowns();

if (TxtEditorContent != null && !string.IsNullOrWhiteSpace(TxtEditorContent.Text) &&
    _precountedAutoText != TxtEditorContent.Text &&
    _precountInProgressText != TxtEditorContent.Text)
{
    RunPasteFreezeAndPrecountAsync(TxtEditorContent.Text);
}

}

};

_autoSaveDebounceTimer = new DispatcherTimer();

_autoSaveDebounceTimer.Interval = TimeSpan.FromMilliseconds(1200);

_autoSaveDebounceTimer.Tick += (s, e) =>

{

_autoSaveDebounceTimer.Stop();

SaveTabSession();

};

_autoSavePeriodicTimer = new DispatcherTimer();

_autoSavePeriodicTimer.Interval = TimeSpan.FromMinutes(5);

_autoSavePeriodicTimer.Tick += (s, e) =>

{

if (_lastAutoSaveTime == DateTime.MinValue || (TxtAutoSaveStatus != null && TxtAutoSaveStatus.Text == "Đang sửa..."))
{
    SaveTabSession();
}

};

_autoSavePeriodicTimer.Start();

if (ScrollTabContainer != null)

{

ScrollTabContainer.PreviewMouseWheel += (s, e) =>

{

if (e.Delta < 0) ScrollTabContainer.LineRight();

else ScrollTabContainer.LineLeft();

e.Handled = true;

};

}

ComponentDispatcher.ThreadFilterMessage += OnGlobalThreadFilterMessage;

try

{

ThemeManager.ThemeChanged += OnThemeChanged;
_isThemeSubscribed = true;
Loaded += (s, e) =>
{
    if (!_isThemeSubscribed)
    {
        ThemeManager.ThemeChanged += OnThemeChanged;
        _isThemeSubscribed = true;
    }
};

}

catch { }

}

private bool _isThemeSubscribed = false;

private void OnThemeChanged(AppTheme theme)
{
    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() =>
    {
        _lastParsedHtml = null;
        lock (_previewCacheLock)
        {
            _globalPreviewCache.Clear();
        }
        foreach (var tab in _tabList)
        {
            tab.PreviewHtml = null;
        }
        UpdateTabBarThemeColors(_activeTab);
        if (GridHtmlPreview != null && GridHtmlPreview.Visibility == Visibility.Visible)
        {
            var ignoredTask = UpdatePreviewContentAsync();
        }
        if (_localChangesList != null && _localChangesList.Count > 0)
        {
            RenderWikiRecentChanges(_localChangesList, false);
        }
        if (BorderModalAssistant != null && BorderModalAssistant.Visibility == Visibility.Visible)
        {
            _assistantTabLoadedText.Clear();
            SwitchAssistantTab(_currentAssistantTab ?? "auto");
        }
        if (BorderModalSettings != null && BorderModalSettings.Visibility == Visibility.Visible)
        {
            SwitchSettingsTab(_currentSettingsTabKey ?? "display");
        }
        if (BorderAssistantLookupPane != null && BorderAssistantLookupPane.Visibility == Visibility.Visible)
        {
            string currentQuery = TxtLookupQuery != null ? TxtLookupQuery.Text : null;
            if (string.IsNullOrWhiteSpace(currentQuery))
            {
                ResetLookupUI();
            }
            else
            {
                PerformLookupSearch(currentQuery, _lookupCurrentPage);
            }
        }
        else if (StackLookupResults != null)
        {
            StackLookupResults.Children.Clear();
        }
    }));
}

private void OnGlobalThreadFilterMessage(ref MSG msg, ref bool handled)

{

const int WM_MOUSEWHEEL = 0x020A;

if (msg.message == WM_MOUSEWHEEL && _isDraggingWikilink)

{

short delta = (short)((msg.wParam.ToInt64() >> 16) & 0xFFFF);

if (delta > 0)

{

_dragReplaceWordCount = Math.Min(15, _dragReplaceWordCount + 1);

}

else if (delta < 0)

{

_dragReplaceWordCount = Math.Max(0, _dragReplaceWordCount - 1);

}

if (_refreshDragSelection != null)

{

try

{

_refreshDragSelection();

}

catch { }

}

handled = true;

}

}

private static bool IsWordBoundaryChar(char c)

{

return char.IsWhiteSpace(c) || char.IsPunctuation(c) || char.IsSymbol(c);

}

private static bool IsMajorPunctuation(char c)

{

return c == '.' || c == ',' || c == ';' || c == ':' || c == '!' || c == '?' || 

c == '(' || c == ')' || c == '[' || c == ']' || c == '{' || c == '}' || 

c == '“' || c == '”' || c == '"' || c == '«' || c == '»' || c == '。' || c == '、';

}

private static void GetWordRange(string text, int charIndex, int wordCount, out int start, out int length)

{

start = 0;

length = 0;

if (string.IsNullOrEmpty(text)) return;

if (charIndex < 0) charIndex = 0;

if (charIndex >= text.Length) charIndex = text.Length - 1;

if (wordCount <= 0)

{

start = charIndex;

length = 0;

return;

}

int cur = charIndex;

if (IsWordBoundaryChar(text[cur]))

{

while (cur > 0 && IsWordBoundaryChar(text[cur])) cur--;

}

int wStart = cur;

while (wStart > 0 && !IsWordBoundaryChar(text[wStart - 1]))

{

wStart--;

}

int wEnd = cur;

while (wEnd < text.Length && !IsWordBoundaryChar(text[wEnd]))

{

wEnd++;

}

int wordsFound = 1;

while (wordsFound < wordCount && wEnd < text.Length)

{

if (IsMajorPunctuation(text[wEnd]))

break;

int nextStart = wEnd;

while (nextStart < text.Length && char.IsWhiteSpace(text[nextStart]))

{

nextStart++;

}

if (nextStart >= text.Length || IsMajorPunctuation(text[nextStart]))

break;

int nextEnd = nextStart;

while (nextEnd < text.Length && !IsWordBoundaryChar(text[nextEnd]))

{

nextEnd++;

}

wEnd = nextEnd;

wordsFound++;

}

start = wStart;

length = Math.Max(0, wEnd - wStart);

}

private static bool GetWikilinkRangeAtCharIndex(string text, int charIndex, out int start, out int length)

{

start = -1;

length = 0;

if (string.IsNullOrEmpty(text) || charIndex < 0 || charIndex > text.Length) return false;

var matches = Regex.Matches(text, @"\[\[[\s\S]*?\]\]");

foreach (Match m in matches)

{

if (charIndex >= m.Index && charIndex <= (m.Index + m.Length))

{

start = m.Index;

length = m.Length;

return true;

}

}

return false;

}

private static string CleanDuplicateWikilinkBrackets(string text)

{

if (string.IsNullOrEmpty(text)) return text;

while (Regex.IsMatch(text, @"\[\[\s*\[+"))

{

text = Regex.Replace(text, @"\[\[\s*\[+", "[[");

}

while (Regex.IsMatch(text, @"\]+\s*\]\]"))

{

text = Regex.Replace(text, @"\]+\s*\]\]", "]]");

}

return text;

}

private string GetProjectRootDir()

{

string dir = Path.GetDirectoryName(typeof(TranslateView).Assembly.Location);

if (string.IsNullOrEmpty(dir)) dir = AppDomain.CurrentDomain.BaseDirectory;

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

return AppDomain.CurrentDomain.BaseDirectory;

}

private void UserControl_Loaded(object sender, RoutedEventArgs e)

{

if (TxtEditorContent != null)

{

TxtEditorContent.PreviewMouseWheel += (s, ev) => { if (Keyboard.Modifiers == ModifierKeys.Control) { ev.Handled = true; ApplyEditorFontSize(TxtEditorContent.FontSize + (ev.Delta > 0 ? 1 : -1)); } };

}

LoadAppSettings();

StartHealthStatsMonitoring();

InitTabManager();

InitRecentChangesSync();

if (BorderModalAssistant != null)

{

BorderModalAssistant.AddHandler(TextBoxBase.SelectionChangedEvent, new RoutedEventHandler(AssistantTextBox_SelectionChanged));

}

if (TxtQueueInput != null)
{
    DataObject.AddPastingHandler(TxtQueueInput, TxtQueueInput_Pasting);
}

if (TxtEditorContent != null)
{
    DependencyObject pasteTarget = TxtEditorContent.TextArea != null
        ? (DependencyObject)TxtEditorContent.TextArea
        : (DependencyObject)TxtEditorContent;
    DataObject.AddPastingHandler(pasteTarget, TxtEditorContent_Pasting);
    CommandManager.AddPreviewExecutedHandler(TxtEditorContent, (ps, pe) =>
    {
        if (pe.Command == ApplicationCommands.Paste)
        {
            _isPastingInEditor = true;
            int totalLen = TxtEditorContent != null && TxtEditorContent.Text != null ? TxtEditorContent.Text.Length : 0;
            int selLen = TxtEditorContent != null ? TxtEditorContent.SelectionLength : 0;
            _wasAllSelectedBeforePaste = (totalLen == 0) || (selLen >= totalLen);
            try
            {
                if (Clipboard.ContainsText())
                {
                    string clip = Clipboard.GetText();
                    if (clip != null) _lastPastedCharCount = clip.Length;
                }
            }
            catch { }
        }
    });
}

SetupEditorContextMenu();

UpdateSidebarActionButtonsState();

if (GridEditorTabTrack != null)

{

GridEditorTabTrack.SizeChanged += (s, ev) =>

{

if (_activeTab != null) AnimateEditorTabIndicator(_activeTab, true);

};

}

if (GridAssistantTabBar != null)

{

GridAssistantTabBar.SizeChanged += (s, ev) =>

{

var activeBtn = GetActiveAssistantTabButton();

if (activeBtn != null) AnimateAssistantTabIndicator(activeBtn, true);

};

}

if (GridAssistantRightTabBar != null)

{

GridAssistantRightTabBar.SizeChanged += (s, ev) =>

{

var activeBtn = GetActiveRightDrawerTabButton();

if (activeBtn != null) AnimateAssistantRightTabIndicator(activeBtn, true);

};

}

}

private DispatcherTimer _assistantDynamicTabsDebounceTimer = null;

private bool _isLayoutAnimating = false;

private void TriggerAssistantDynamicTabsDebounced()

{

if (_assistantDynamicTabsDebounceTimer == null)

{

_assistantDynamicTabsDebounceTimer = new DispatcherTimer

{

Interval = TimeSpan.FromMilliseconds(250)

};

_assistantDynamicTabsDebounceTimer.Tick += (s, ev) =>

{

_assistantDynamicTabsDebounceTimer.Stop();

UpdateAssistantDynamicTabs();

if (BorderModalAssistant != null && BorderModalAssistant.Visibility == Visibility.Visible && _assistantHasVisibleTabs)

{

SwitchAssistantTab(_currentAssistantTab ?? "auto");

}

};

}

_assistantDynamicTabsDebounceTimer.Stop();

_assistantDynamicTabsDebounceTimer.Start();

}

private string GetSelectedGameId()
{
    if (!string.IsNullOrEmpty(_currentGame)) return _currentGame;
    return "hsr";
}

public string GetArticleTitleForRpc()

{

// 1. Ưu tiên số 1: Tên của tab đang mở

if (_activeTab != null && !string.IsNullOrWhiteSpace(_activeTab.Title))

{

string tabTitle = _activeTab.Title.Replace("*", "").Trim();

if (!string.IsNullOrEmpty(tabTitle))

{

return tabTitle;

}

}

// 2. Tên file từ đường dẫn lưu nếu có

if (!string.IsNullOrEmpty(_currentFilePath))

{

try

{

string fName = System.IO.Path.GetFileName(_currentFilePath);

if (!string.IsNullOrEmpty(fName)) return fName;

}

catch { }

}

// 3. Tên bài viết tiếng Việt

string rawVi = TxtTitleVi != null ? TxtTitleVi.Text.Trim() : "";

string vi = ExtractTitleFromUrlOrInput(rawVi);

if (!string.IsNullOrEmpty(vi) && vi != "Hãy nhập tên bài viết..." && vi != "Hãy nhập tên một bài viết hoặc link..." && vi != "Tên bài Việt...")

{

return vi;

}

// 4. Tên bài viết tiếng Anh

string rawEn = TxtTitleEn != null ? TxtTitleEn.Text.Trim() : "";

string en = ExtractTitleFromUrlOrInput(rawEn);

if (!string.IsNullOrEmpty(en) && en != "Hãy nhập tên bài viết..." && en != "Hãy nhập tên một bài viết hoặc link..." && en != "Tên bài Anh...")

{

return en;

}

return "Chưa tiêu đề";

}

public void UpdateDiscordRpcStatus(string customStatus = null, bool isIdle = false)

{

try

{

string game = GetSelectedGameDisplayName();

string article = GetArticleTitleForRpc();

string mode = customStatus ?? (_isPreviewActive ? "Đang xem trước" : "Đang soạn thảo");

EtherEditorNative.Backend.DiscordRpcService.Instance.SetTranslatingPresence(game, article, mode, isIdle);

}

catch { }

}

private bool _isSidebarCollapsed = false;

private void CmbGameSelect_SelectionChanged(object sender, SelectionChangedEventArgs e)

{

if (IsLoaded)

{

string selectedGame = GetSelectedGameId();

_currentGame = selectedGame;

_latestRecentChangesTimestamp = null;

_localChangesList.Clear();

FetchWikiRecentChangesAsync(selectedGame, null);

UpdateDiscordRpcStatus();

if (CmbLookupGame != null && !string.IsNullOrEmpty(selectedGame))
{
    foreach (var item in CmbLookupGame.Items)
    {
        var cbi = item as ComboBoxItem;
        if (cbi != null && cbi.Tag != null && string.Equals(cbi.Tag.ToString(), selectedGame, StringComparison.OrdinalIgnoreCase))
        {
            CmbLookupGame.SelectedItem = cbi;
            break;
        }
    }
}

InvalidateAssistantTabCache();
if (IsVisible && TxtEditorContent != null && !string.IsNullOrWhiteSpace(TxtEditorContent.Text))
{
    RunPasteFreezeAndPrecountAsync(TxtEditorContent.Text);
}

}

}

private void BtnToggleSidebar_Click(object sender, RoutedEventArgs e)

{

SetSidebarCollapsed(!_isSidebarCollapsed);

}

private void FreezeEditorLayoutForAnimation(bool freeze)

{

if (freeze)

{

if (!_isLayoutAnimating)

{

_isLayoutAnimating = true;

if (GridEditPane != null)
{
    GridEditPane.HorizontalAlignment = HorizontalAlignment.Left;
    GridEditPane.VerticalAlignment = VerticalAlignment.Top;
    GridEditPane.Width = GridEditPane.ActualWidth;
    GridEditPane.Height = GridEditPane.ActualHeight;
    GridEditPane.CacheMode = new BitmapCache();
}

}

}

else

{

_isLayoutAnimating = false;

if (GridEditPane != null)
{
    GridEditPane.CacheMode = null;
    GridEditPane.ClearValue(FrameworkElement.HorizontalAlignmentProperty);
    GridEditPane.ClearValue(FrameworkElement.VerticalAlignmentProperty);
    GridEditPane.ClearValue(FrameworkElement.WidthProperty);
    GridEditPane.ClearValue(FrameworkElement.HeightProperty);
}

}

}

public void SetSidebarCollapsed(bool collapsed)

{

_isSidebarCollapsed = collapsed;

double targetWidth = collapsed ? 42 : 280;

if (BorderSidebar == null) return;

BorderSidebar.ClipToBounds = true;
if (SidebarScrollViewer != null)
{
    SidebarScrollViewer.Width = 280;
}

FreezeEditorLayoutForAnimation(true);

if (collapsed)

{

if (BtnToggleSidebar != null)

{

BtnToggleSidebar.HorizontalAlignment = HorizontalAlignment.Center;

ToolTipService.SetToolTip(BtnToggleSidebar, "Mở rộng quy trình xuất bản");

}

if (PathToggleSidebar != null)

{

PathToggleSidebar.Data = Geometry.Parse("M 9 5 L 16 12 L 9 19");

}

if (BorderSidebarHeader != null)

{

BorderSidebarHeader.Padding = new Thickness(0, 12, 0, 12);

}

if (SidebarScrollViewer != null)

{

SidebarScrollViewer.CacheMode = new BitmapCache();

DoubleAnimation contentFade = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(90))

{

EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }

};

Timeline.SetDesiredFrameRate(contentFade, 60);

contentFade.Completed += (s, e) =>

{

if (SidebarScrollViewer != null)

{

SidebarScrollViewer.Visibility = Visibility.Collapsed;

SidebarScrollViewer.CacheMode = null;

}

};

SidebarScrollViewer.BeginAnimation(UIElement.OpacityProperty, contentFade);

}

if (PanelSidebarTitle != null)

{

DoubleAnimation titleFade = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(90))

{

EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }

};

Timeline.SetDesiredFrameRate(titleFade, 60);

titleFade.Completed += (s, e) =>

{

if (PanelSidebarTitle != null) PanelSidebarTitle.Visibility = Visibility.Collapsed;

};

PanelSidebarTitle.BeginAnimation(UIElement.OpacityProperty, titleFade);

}

DoubleAnimation widthAnim = new DoubleAnimation(targetWidth, TimeSpan.FromMilliseconds(160))

{

EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }

};

Timeline.SetDesiredFrameRate(widthAnim, 60);

widthAnim.Completed += (s, e) =>

{

BorderSidebar.BeginAnimation(FrameworkElement.WidthProperty, null);

BorderSidebar.Width = targetWidth;

if (SidebarScrollViewer != null)
{
    SidebarScrollViewer.CacheMode = null;
}

Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>

{

FreezeEditorLayoutForAnimation(false);

}));

};

BorderSidebar.BeginAnimation(FrameworkElement.WidthProperty, widthAnim);

}

else

{

if (PanelSidebarTitle != null)

{

PanelSidebarTitle.Visibility = Visibility.Visible;

PanelSidebarTitle.Opacity = 0.0;

}

if (SidebarScrollViewer != null)

{

SidebarScrollViewer.CacheMode = new BitmapCache();

SidebarScrollViewer.Visibility = Visibility.Visible;

SidebarScrollViewer.Opacity = 0.0;

}

if (BorderSidebarHeader != null)

{

BorderSidebarHeader.Padding = new Thickness(14, 12, 12, 12);

}

if (BtnToggleSidebar != null)

{

BtnToggleSidebar.HorizontalAlignment = HorizontalAlignment.Right;

ToolTipService.SetToolTip(BtnToggleSidebar, "Thu gọn quy trình xuất bản");

}

if (PathToggleSidebar != null)

{

PathToggleSidebar.Data = Geometry.Parse("M 15 5 L 8 12 L 15 19");

}

DoubleAnimation widthAnim = new DoubleAnimation(targetWidth, TimeSpan.FromMilliseconds(160))

{

EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }

};

Timeline.SetDesiredFrameRate(widthAnim, 60);

widthAnim.Completed += (s, e) =>

{

BorderSidebar.BeginAnimation(FrameworkElement.WidthProperty, null);

BorderSidebar.Width = targetWidth;

if (SidebarScrollViewer != null)
{
    SidebarScrollViewer.CacheMode = null;
}

Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>

{

FreezeEditorLayoutForAnimation(false);

}));

};

BorderSidebar.BeginAnimation(FrameworkElement.WidthProperty, widthAnim);

DoubleAnimation fadeIn = new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(160))

{

EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }

};

Timeline.SetDesiredFrameRate(fadeIn, 60);

if (PanelSidebarTitle != null) PanelSidebarTitle.BeginAnimation(UIElement.OpacityProperty, fadeIn);

if (SidebarScrollViewer != null) SidebarScrollViewer.BeginAnimation(UIElement.OpacityProperty, fadeIn);

}

}

private bool _isRibbonCollapsed = false;

private void BtnToggleRibbon_Click(object sender, RoutedEventArgs e)

{

SetRibbonCollapsed(!_isRibbonCollapsed);

}

private double _ribbonRequiredWidth = 0;
private double _perfSectionWidth = 0;
private bool _isRibbonPerfShown = true;

private void BorderRibbonToolbar_SizeChanged(object sender, SizeChangedEventArgs e)
{
    if (BorderRibbonToolbar == null || PanelRibbonPerfContainer == null || RibbonGroupsStack == null) return;
    if (_ribbonRequiredWidth <= 0 && PanelRibbonPerfContainer.Visibility == Visibility.Visible)
    {
        RibbonGroupsStack.Measure(new Size(double.PositiveInfinity, 104));
        if (RibbonGroupsStack.DesiredSize.Width > 0)
            _ribbonRequiredWidth = RibbonGroupsStack.DesiredSize.Width + 24;
        if (PanelRibbonPerfContainer.DesiredSize.Width > 0)
            _perfSectionWidth = PanelRibbonPerfContainer.DesiredSize.Width;
    }

    double threshold = _ribbonRequiredWidth > 0 ? _ribbonRequiredWidth : 1140;
    double targetW = _perfSectionWidth > 0 ? _perfSectionWidth : 260;
    bool shouldShow = BorderRibbonToolbar.ActualWidth >= threshold;
    if (shouldShow == _isRibbonPerfShown) return;
    _isRibbonPerfShown = shouldShow;

    var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
    if (shouldShow)
    {
        PanelRibbonPerfContainer.Visibility = Visibility.Visible;
        var wAnim = new DoubleAnimation(PanelRibbonPerfContainer.ActualWidth, targetW, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease };
        var oAnim = new DoubleAnimation(PanelRibbonPerfContainer.Opacity, 1.0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease };
        var xAnim = new DoubleAnimation(-60, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease };
        wAnim.Completed += (s2, e2) =>
        {
            if (_isRibbonPerfShown)
            {
                PanelRibbonPerfContainer.BeginAnimation(FrameworkElement.MaxWidthProperty, null);
                PanelRibbonPerfContainer.MaxWidth = double.PositiveInfinity;
            }
        };
        PanelRibbonPerfContainer.BeginAnimation(FrameworkElement.MaxWidthProperty, wAnim);
        PanelRibbonPerfContainer.BeginAnimation(UIElement.OpacityProperty, oAnim);
        if (RibbonPerfSlideTransform != null) RibbonPerfSlideTransform.BeginAnimation(TranslateTransform.XProperty, xAnim);
    }
    else
    {
        double fromW = PanelRibbonPerfContainer.ActualWidth > 0 ? PanelRibbonPerfContainer.ActualWidth : targetW;
        var wAnim = new DoubleAnimation(fromW, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease };
        var oAnim = new DoubleAnimation(PanelRibbonPerfContainer.Opacity, 0.0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease };
        var xAnim = new DoubleAnimation(0, -60, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease };
        wAnim.Completed += (s2, e2) =>
        {
            if (!_isRibbonPerfShown)
            {
                PanelRibbonPerfContainer.Visibility = Visibility.Collapsed;
                PanelRibbonPerfContainer.BeginAnimation(FrameworkElement.MaxWidthProperty, null);
                PanelRibbonPerfContainer.MaxWidth = double.PositiveInfinity;
            }
        };
        PanelRibbonPerfContainer.BeginAnimation(FrameworkElement.MaxWidthProperty, wAnim);
        PanelRibbonPerfContainer.BeginAnimation(UIElement.OpacityProperty, oAnim);
        if (RibbonPerfSlideTransform != null) RibbonPerfSlideTransform.BeginAnimation(TranslateTransform.XProperty, xAnim);
    }
}

public void SetRibbonCollapsed(bool collapsed)

{

_isRibbonCollapsed = collapsed;

if (BorderRibbonToolbar == null) return;

FreezeEditorLayoutForAnimation(true);

if (PathToggleRibbon != null)

{

PathToggleRibbon.Data = Geometry.Parse(_isRibbonCollapsed ? "M 5 9 L 12 16 L 19 9" : "M 5 15 L 12 8 L 19 15");

}

if (BtnToggleRibbon != null)

{

ToolTipService.SetToolTip(BtnToggleRibbon, _isRibbonCollapsed ? "Mở rộng thanh công cụ (Ctrl + F1)" : "Thu gọn thanh công cụ (Ctrl + F1)");

}

BorderRibbonToolbar.CacheMode = new BitmapCache();

if (collapsed)

{

DoubleAnimation heightAnim = new DoubleAnimation(0, TimeSpan.FromMilliseconds(140))

{

EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }

};

Timeline.SetDesiredFrameRate(heightAnim, 60);

DoubleAnimation fadeOut = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(100))

{

EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }

};

Timeline.SetDesiredFrameRate(fadeOut, 60);

heightAnim.Completed += (s, e) =>

{

BorderRibbonToolbar.BeginAnimation(FrameworkElement.HeightProperty, null);

BorderRibbonToolbar.BeginAnimation(UIElement.OpacityProperty, null);

BorderRibbonToolbar.Height = 0;

BorderRibbonToolbar.Opacity = 0.0;

BorderRibbonToolbar.Visibility = Visibility.Collapsed;

BorderRibbonToolbar.CacheMode = null;

Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>

{

FreezeEditorLayoutForAnimation(false);

}));

};

BorderRibbonToolbar.BeginAnimation(UIElement.OpacityProperty, fadeOut);

BorderRibbonToolbar.BeginAnimation(FrameworkElement.HeightProperty, heightAnim);

}

else

{

BorderRibbonToolbar.Visibility = Visibility.Visible;

BorderRibbonToolbar.Opacity = 0.0;

DoubleAnimation heightAnim = new DoubleAnimation(104, TimeSpan.FromMilliseconds(140))

{

EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }

};

Timeline.SetDesiredFrameRate(heightAnim, 60);

DoubleAnimation fadeIn = new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(140))

{

EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }

};

Timeline.SetDesiredFrameRate(fadeIn, 60);

heightAnim.Completed += (s, e) =>

{

BorderRibbonToolbar.BeginAnimation(FrameworkElement.HeightProperty, null);

BorderRibbonToolbar.BeginAnimation(UIElement.OpacityProperty, null);

BorderRibbonToolbar.Height = 104;

BorderRibbonToolbar.Opacity = 1.0;

BorderRibbonToolbar.CacheMode = null;

Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>

{

FreezeEditorLayoutForAnimation(false);

}));

};

BorderRibbonToolbar.BeginAnimation(UIElement.OpacityProperty, fadeIn);

BorderRibbonToolbar.BeginAnimation(FrameworkElement.HeightProperty, heightAnim);

}

}

private void ToolbarScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)

{

ScrollViewer sv = sender as ScrollViewer;

if (sv != null)

{

if (e.Delta < 0)

sv.LineRight();

else

sv.LineLeft();

e.Handled = true;

}

}

// --- EDITOR EVENT HANDLERS & LINE NUMBERS ---

private bool _isPastingInEditor = false;
private int _lastPastedCharCount = 0;
private bool _wasAllSelectedBeforePaste = false;

private void TxtEditorContent_Pasting(object sender, DataObjectPastingEventArgs e)
{
    _isPastingInEditor = true;
    _lastPastedCharCount = 0;
    int totalLen = TxtEditorContent != null && TxtEditorContent.Text != null ? TxtEditorContent.Text.Length : 0;
    int selLen = TxtEditorContent != null ? TxtEditorContent.SelectionLength : 0;
    _wasAllSelectedBeforePaste = (totalLen == 0) || (selLen >= totalLen);
    try
    {
        if (e != null && e.DataObject != null)
        {
            string pasted = e.DataObject.GetData(DataFormats.UnicodeText) as string
                ?? e.DataObject.GetData(DataFormats.Text) as string;
            if (pasted != null) _lastPastedCharCount = pasted.Length;
        }
    }
    catch { }
}

private void UpdateEditorCharCount(string text)
{
    if (TxtCharCount != null)
    {
        int len = string.IsNullOrEmpty(text) ? 0 : text.Length;
        TxtCharCount.Text = string.Format("{0:N0} ký tự", len);
    }
}

private void TxtEditorContent_TextChanged(object sender, TextChangedEventArgs e)

{

_isWbPreviewLoaded = false;

if (TxtEditorContent == null || TxtEditorContent.IsInternalChange || _isBatchApplyingAssistant) return;

_hasRunAssistantAutoLookup = false;

string text = TxtEditorContent.Text ?? "";
UpdateEditorCharCount(text);

bool enableTypeAutoSave = ChkAutoSaveOnType == null || ChkAutoSaveOnType.IsChecked == true;

UpdateAutoSaveIndicator("Đang sửa...", "#f59e0b");

if (_autoSaveDebounceTimer != null)
{
    _autoSaveDebounceTimer.Stop();
    if (enableTypeAutoSave)
    {
        _autoSaveDebounceTimer.Start();
    }
}

if (_activeTab != null)

{

_activeTab.Content = text;

// Khi người dùng dán hoặc sửa văn bản từ bên ngoài (không phải Assistant tự apply)

if (!_isAssistantApplying)

{

_activeTab.AssistantState = null;

// Tự động nhận diện và cập nhật tên tab khi dán wikitext mới

if (!_isSwitchingTab)

{

CheckAndUpdateTabTitleFromOtherLanguages(text);

}

bool wasPaste = _isPastingInEditor;
bool wasAllSelected = _wasAllSelectedBeforePaste;
int pastedLen = _lastPastedCharCount;
_isPastingInEditor = false;
_lastPastedCharCount = 0;
_wasAllSelectedBeforePaste = false;

// Chỉ xóa sạch toàn bộ session Biên Tập Nhanh & đóng băng khi bôi đen toàn bộ (hoặc ô đang trống) rồi paste
bool isNewArticlePaste = wasPaste && wasAllSelected && !string.IsNullOrWhiteSpace(text);
if (isNewArticlePaste)
{
    ResetAssistantSession();
}
else
{
    InvalidateAssistantTabCache();
}

if (isNewArticlePaste)
{
    RunPasteFreezeAndPrecountAsync(text);
}
else
{
    ScheduleBackgroundAssistantPrecount(text);
}

// Nếu cửa sổ Hỗ trợ biên tập đang mở, lập tức reset session cũ và phân tích bài mới

if (BorderModalAssistant != null && BorderModalAssistant.Visibility == Visibility.Visible)

{

if (!isNewArticlePaste)
{
    ResetAssistantSession();
}

TriggerAssistantDynamicTabsDebounced();

}

}

}

}

private void TxtEditorContent_SelectionChanged(object sender, RoutedEventArgs e)

{

if (TxtEditorContent == null || TxtCursorPos == null) return;

try

{

int line, col;

TxtEditorContent.GetCaretLineAndColumn(out line, out col);

TxtCursorPos.Text = string.Format("Ln {0}, Col {1}", line, col);

//                 if (!string.IsNullOrWhiteSpace(TxtEditorContent.SelectedText))

//                 {

//                     SyncSelectedTextToLookup(TxtEditorContent.SelectedText);

//                 }

}

catch

{

TxtCursorPos.Text = "Ln 1, Col 1";

}

}

private bool _isWikiLinkMode = false;

private bool _isSyntaxModeSwitching = false;

private void BtnSyntaxModeToggle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)

{

e.Handled = true;

if (_isSyntaxModeSwitching || e.ClickCount > 1) return;

_isSyntaxModeSwitching = true;

try

{

bool currentlyWikiLink = (TxtEditorContent != null && TxtEditorContent.SyntaxMode == "WikiLink");

bool nextIsWikiLink = !currentlyWikiLink;

_isWikiLinkMode = nextIsWikiLink;

if (nextIsWikiLink)

{

if (PathSyntaxIcon != null) PathSyntaxIcon.Data = Geometry.Parse("M3.9,12c0-1.71 1.39-3.1 3.1-3.1h4V7H7c-2.76,0-5,2.24-5,5s2.24,5 5,5h4v-1.9H7c-1.71,0-3.1-1.39-3.1-3.1z M8,13h8v-2H8v2z M17,7h-4v1.9h4c1.71,0 3.1,1.39 3.1,3.1s-1.39,3.1-3.1,3.1h-4V17h4c2.76,0 5-2.24 5-5s-2.24-5-5-5z");

if (TxtSyntaxMode != null) TxtSyntaxMode.Text = "WikiLink";

if (TxtEditorContent != null) TxtEditorContent.SyntaxMode = "WikiLink";

}

else

{

if (PathSyntaxIcon != null) PathSyntaxIcon.Data = Geometry.Parse("M3 17.25V21h3.75L17.81 9.94l-3.75-3.75L3 17.25zM20.71 7.04c.39-.39.39-1.02 0-1.41l-2.34-2.34c-.39-.39-1.02-.39-1.41 0l-1.83 1.83 3.75 3.75 1.83-1.83z");

if (TxtSyntaxMode != null) TxtSyntaxMode.Text = "WikiText";

if (TxtEditorContent != null) TxtEditorContent.SyntaxMode = "WikiText";

}

}

finally

{

_isSyntaxModeSwitching = false;

}

}

private void AnimatePaneTransition(UIElement targetElement)

{

if (targetElement == null) return;

targetElement.RenderTransform = null; // Đảm bảo tuyệt đối KHÔNG TRƯỢT

targetElement.BeginAnimation(UIElement.OpacityProperty, null);

targetElement.Opacity = 0.0;

targetElement.Visibility = Visibility.Visible;

DoubleAnimation fadeAnim = new DoubleAnimation

{

From = 0.0,

To = 1.0,

Duration = TimeSpan.FromMilliseconds(180),

EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }

};

fadeAnim.Completed += (s, e) =>

{

targetElement.BeginAnimation(UIElement.OpacityProperty, null);

targetElement.Opacity = 1.0;

};

targetElement.BeginAnimation(UIElement.OpacityProperty, fadeAnim);

}

private bool _wbPreviewCopyHooked = false;

private bool CopyPreviewSelectionAsPlainText()
{
    try
    {
        if (WbPreview == null || WbPreview.Document == null) return false;
        dynamic doc = WbPreview.Document;
        string sel = null;
        try { sel = doc.parentWindow.getSelection().toString(); } catch { }
        if (string.IsNullOrEmpty(sel))
        {
            try { sel = doc.selection.createRange().text; } catch { }
        }
        if (!string.IsNullOrEmpty(sel))
        {
            Clipboard.SetText(sel);
            return true;
        }
    }
    catch { }
    return false;
}

private void WbPreview_Loaded(object sender, RoutedEventArgs e)

{

try

{

WebBrowser wb = sender as WebBrowser;

if (wb != null)

{

if (!_wbPreviewCopyHooked)
{
    _wbPreviewCopyHooked = true;
    wb.PreviewKeyDown += (ks, ke) =>
    {
        if (ke.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (CopyPreviewSelectionAsPlainText())
            {
                ke.Handled = true;
            }
        }
    };
}

dynamic activeX = wb.GetType().InvokeMember("ActiveXInstance",

System.Reflection.BindingFlags.GetProperty | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,

null, wb, new object[0]);

if (activeX != null)

{

activeX.Silent = true;

}

}

}

catch { }

}

private void WbPreview_Navigating(object sender, System.Windows.Navigation.NavigatingCancelEventArgs e)

{

if (e.Uri == null) return;

string uriString = e.Uri.ToString();

if (uriString.StartsWith("about:", StringComparison.OrdinalIgnoreCase) || uriString.StartsWith("#"))

{

return;

}

// Vô hiệu hóa toàn bộ wikilink và url mở trình duyệt bên ngoài

e.Cancel = true;

}

private static bool ContainsWikitextMarkup(string text)

{

if (string.IsNullOrWhiteSpace(text)) return false;

return text.Contains("{{") ||

text.Contains("[[") ||

text.Contains("{|") ||

text.Contains("#invoke:") ||

text.Contains("<gallery") ||

text.Contains("<tabber") ||

Regex.IsMatch(text, @"^={2,6}.+={2,6}\s*$", RegexOptions.Multiline);

}

private string GetCurrentGameFandomHost()

{

string g = (_currentGame ?? "hsr").ToLowerInvariant().Trim();

if (g.EndsWith("_en")) g = g.Replace("_en", "");

if (g.Contains("genshin") || g == "gi") return "genshin-impact.fandom.com";

if (g.Contains("zenless") || g.Contains("zzz")) return "zenless-zone-zero.fandom.com";

return "honkai-star-rail.fandom.com";

}

private string _lastParsedWikitext = null;

private string _lastParsedGame = null;

private string _lastParsedHtml = null;

private DateTime _lastPreviewParseTime = DateTime.MinValue;

private bool _isPreviewParsing = false;

// BỘ NHỚ ĐỆM PREVIEW ĐA TAB & TOÀN CỤC (MULTI-TAB PREVIEW CACHE POOL)

private static readonly Dictionary<string, string> _globalPreviewCache = new Dictionary<string, string>(StringComparer.Ordinal);

private static readonly object _previewCacheLock = new object();

private static string GetPreviewCacheKey(string game, string text)

{

if (string.IsNullOrEmpty(text)) return "";

string g = (game ?? "HSR").ToUpperInvariant();

string normalized = text.Replace("\r\n", "\n").Replace("\r", "\n").Trim();

using (var md5 = System.Security.Cryptography.MD5.Create())

{

byte[] hash = md5.ComputeHash(Encoding.UTF8.GetBytes(normalized));

StringBuilder sb = new StringBuilder(g).Append(":");

for (int i = 0; i < hash.Length; i++)

{

sb.Append(hash[i].ToString("x2"));

}

return sb.ToString();

}

}

private static string NormalizeWikitextForComparison(string s)

{

if (string.IsNullOrEmpty(s)) return "";

return s.Replace("\r\n", "\n").Replace("\r", "\n").Trim();

}

private bool TryGetCachedPreview(TabItemData tab, string text, out string cachedHtml)

{

cachedHtml = null;

if (string.IsNullOrEmpty(text)) return false;

string game = (_currentGame ?? "HSR").ToUpperInvariant();

// 1. Kiểm tra cache riêng của tab (so sánh wikitext chuẩn hóa xuống dòng)

if (tab != null && !string.IsNullOrEmpty(tab.PreviewHtml))

{

string normText = NormalizeWikitextForComparison(text);

string normParsed = NormalizeWikitextForComparison(tab.LastParsedWikitext);

if (string.IsNullOrEmpty(normParsed) || normText == normParsed)

{

cachedHtml = tab.PreviewHtml;

return true;

}

}

// 2. Kiểm tra bộ nhớ đệm đa tab toàn cục (Global pool)

string cacheKey = GetPreviewCacheKey(game, text);

lock (_previewCacheLock)

{

if (_globalPreviewCache.TryGetValue(cacheKey, out cachedHtml) && !string.IsNullOrEmpty(cachedHtml))

{

if (tab != null)

{

tab.PreviewHtml = cachedHtml;

tab.LastParsedWikitext = text;

tab.LastParsedGame = game;

}

return false;

}

}

return false;

}

private void StoreCachedPreview(TabItemData tab, string text, string fullHtml)

{

if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(fullHtml)) return;

string game = (_currentGame ?? "HSR").ToUpperInvariant();

// 1. Lưu vào cache của tab

if (tab != null)

{

tab.PreviewHtml = fullHtml;

tab.LastParsedWikitext = text;

tab.LastParsedGame = game;

}

// 2. Cập nhật cache toàn cục

string cacheKey = GetPreviewCacheKey(game, text);

lock (_previewCacheLock)

{

_globalPreviewCache[cacheKey] = fullHtml;

}

// Đồng bộ biến hiển thị nếu là tab đang hoạt động

if (tab == _activeTab)

{

_lastParsedHtml = fullHtml;

_lastParsedWikitext = text;

_lastParsedGame = (_currentGame ?? "HSR").ToUpperInvariant();

}

}

private bool _isWbPreviewLoaded = false;

private static string EscapeLongDataString(string value)

{

if (string.IsNullOrEmpty(value)) return "";

if (value.Length <= 16000) return Uri.EscapeDataString(value);

StringBuilder sb = new StringBuilder();

int limit = 16000;

for (int i = 0; i < value.Length; i += limit)

{

int len = Math.Min(limit, value.Length - i);

if (i + len < value.Length && char.IsHighSurrogate(value[i + len - 1]))

{

len--;

}

sb.Append(Uri.EscapeDataString(value.Substring(i, len)));

}

return sb.ToString();

}

private async Task UpdatePreviewContentAsync(TabItemData targetTab = null)

{

TabItemData requestTab = targetTab ?? _activeTab;

if (requestTab == null) return;

// Nếu đang gọi cho active tab thì lấy text mới nhất từ TxtEditorContent, ngược lại lấy từ requestTab.Content

string text = (requestTab == _activeTab && TxtEditorContent != null) ? TxtEditorContent.Text : (requestTab.Content ?? "");

requestTab.Content = text;

string title = (!string.IsNullOrWhiteSpace(requestTab.TitleVi)) ? requestTab.TitleVi : ((!string.IsNullOrWhiteSpace(requestTab.Title)) ? requestTab.Title.Replace("*", "").Trim() : "Chưa tiêu đề");

if (requestTab == _activeTab && TxtPreviewArticleTitle != null)

{

TxtPreviewArticleTitle.Text = title;

}

string gameName = (_currentGame ?? "HSR").ToUpper();

if (gameName.Contains("HSR") || gameName.Contains("STAR")) gameName = "Honkai: Star Rail";

else if (gameName.Contains("GENSHIN") || gameName == "GI") gameName = "Genshin Impact";

else if (gameName.Contains("ZENLESS") || gameName.Contains("ZZZ")) gameName = "Zenless Zone Zero";

if (requestTab == _activeTab && TxtPreviewArticleMeta != null)

{

TxtPreviewArticleMeta.Text = string.Format("Fandom {0} • Bản dịch Wikitext", gameName);

}

// 1. Kiểm tra văn bản rỗng

if (string.IsNullOrWhiteSpace(text))

{

if (requestTab == _activeTab)

{

if (GridPreviewLoading != null) GridPreviewLoading.Visibility = Visibility.Collapsed;

if (ScrollLocalPreview != null) ScrollLocalPreview.Visibility = Visibility.Visible;

if (GridHtmlPreview != null) GridHtmlPreview.Visibility = Visibility.Collapsed;

if (TxtPreviewContent != null) TxtPreviewContent.Text = "(Chưa có nội dung văn bản để xem trước)";

if (TxtPreviewStatus != null) TxtPreviewStatus.Text = "Chưa có nội dung";

}

return;

}

// 2. Không chứa cú pháp wiki -> Render trực tiếp cục bộ 0ms

if (!ContainsWikitextMarkup(text))

{

if (requestTab == _activeTab)

{

if (GridPreviewLoading != null) GridPreviewLoading.Visibility = Visibility.Collapsed;

if (ScrollLocalPreview != null) ScrollLocalPreview.Visibility = Visibility.Visible;

if (GridHtmlPreview != null) GridHtmlPreview.Visibility = Visibility.Collapsed;

if (TxtPreviewContent != null) TxtPreviewContent.Text = text;

if (TxtPreviewStatus != null) TxtPreviewStatus.Text = "Sẵn sàng";

}

return;

}

// 3. Có cú pháp wiki -> Kiểm tra bộ nhớ đệm Cache (Đa tab & Toàn cục)

string cachedHtml = null;

if (TryGetCachedPreview(requestTab, text, out cachedHtml))

{

if (requestTab == _activeTab)

                {

                    _lastParsedHtml = cachedHtml;

                    _lastParsedWikitext = text;

                    _lastParsedGame = (_currentGame ?? "HSR").ToUpperInvariant();

if (GridPreviewLoading != null) GridPreviewLoading.Visibility = Visibility.Collapsed;

if (ScrollLocalPreview != null) ScrollLocalPreview.Visibility = Visibility.Collapsed;

if (GridHtmlPreview != null) GridHtmlPreview.Visibility = Visibility.Visible;

if (!_isWbPreviewLoaded)

{

try

{

if (WbPreview != null)

{

WbPreview.NavigateToString(cachedHtml);

_isWbPreviewLoaded = true;

}

}

catch { }

}

if (TxtPreviewStatus != null) TxtPreviewStatus.Text = "Sẵn sàng";

}

return;

}

// 4. Kiểm tra đang nạp (Single-flight lock)

if (_isPreviewParsing)

{

if (requestTab == _activeTab)

{

if (GridPreviewLoading != null) GridPreviewLoading.Visibility = Visibility.Visible;

if (TxtPreviewStatus != null) TxtPreviewStatus.Text = "Đang nạp từ Fandom...";

}

return;

}

// 5. Gửi request parse qua Vercel Proxy

_isPreviewParsing = true;

_lastPreviewParseTime = DateTime.Now;

if (requestTab == _activeTab)

{

if (TxtPreviewStatus != null) TxtPreviewStatus.Text = "Đang nạp từ Fandom...";

if (ScrollLocalPreview != null) ScrollLocalPreview.Visibility = Visibility.Collapsed;

if (GridPreviewLoading != null) GridPreviewLoading.Visibility = Visibility.Visible;

}

try

{

ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;

ServicePointManager.Expect100Continue = false;

var handler = new HttpClientHandler

{

UseCookies = false,

AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate

};

using (HttpClient client = new HttpClient(handler))

{

client.Timeout = TimeSpan.FromSeconds(20);

client.DefaultRequestHeaders.ExpectContinue = false;

client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36 EtherEditor/2.0");

client.DefaultRequestHeaders.Add("x-target-host", GetCurrentGameFandomHost());

client.DefaultRequestHeaders.Add("x-ether-auth-token", "434f4684a91c025d273ccf7a0e76810e4f1cb532224587f8724450e94c680cb61fc419f1b51ff998155d865c6f6a7a43d6e45b5e5c7a5ad6663055a7f2de5d4c");

client.DefaultRequestHeaders.Add("x-ether-client", "EtherEditorNative/2.0");

string postBody = "action=parse&format=json&title=" + EscapeLongDataString(title) +

"&prop=text&disablelimitreport=true&wrapoutputclass=mw-parser-output&text=" +

EscapeLongDataString(text);

using (StringContent content = new StringContent(postBody, Encoding.UTF8, "application/x-www-form-urlencoded"))

{

HttpResponseMessage resp = await client.PostAsync("https://fandom-api-smoky.vercel.app/proxy/vi/api.php", content);

if (resp.IsSuccessStatusCode)

{

string json = await resp.Content.ReadAsStringAsync();

var serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

var root = serializer.Deserialize<Dictionary<string, object>>(json);

if (root != null && root.ContainsKey("parse"))

{

var parseObj = root["parse"] as Dictionary<string, object>;

if (parseObj != null && parseObj.ContainsKey("text"))

{

var textObj = parseObj["text"] as Dictionary<string, object>;

if (textObj != null && textObj.ContainsKey("*"))

{

string bodyHtml = textObj["*"] as string ?? "";

string fullHtml = WrapFandomHtml(bodyHtml, GetCurrentGameFandomHost(), title, gameName);

// Lưu vào cache của tab yêu cầu và cache toàn cục đa tab

StoreCachedPreview(requestTab, text, fullHtml);

// Chỉ render vào WebBrowser nếu tab này vẫn đang là tab active

if (requestTab == _activeTab && _isPreviewActive)

{

if (GridPreviewLoading != null) GridPreviewLoading.Visibility = Visibility.Collapsed;

if (ScrollLocalPreview != null) ScrollLocalPreview.Visibility = Visibility.Collapsed;

if (GridHtmlPreview != null) GridHtmlPreview.Visibility = Visibility.Visible;

try

{

if (WbPreview != null) { WbPreview.NavigateToString(fullHtml); _isWbPreviewLoaded = true; }

}

catch (Exception wbEx)

{

Console.WriteLine("WbPreview navigate error: " + wbEx.Message);

}

if (TxtPreviewStatus != null) TxtPreviewStatus.Text = "Sẵn sàng";

}

return;

}

}

}

}

}

}

}

catch (Exception ex)

{

Console.WriteLine("Preview API request error: " + ex.Message);

}

finally

{

_isPreviewParsing = false;

}

// Fallback sang xem văn bản cục bộ nếu API gặp sự cố

if (requestTab == _activeTab)

{

_isWbPreviewLoaded = false;

if (GridPreviewLoading != null) GridPreviewLoading.Visibility = Visibility.Collapsed;

if (ScrollLocalPreview != null) ScrollLocalPreview.Visibility = Visibility.Visible;

if (GridHtmlPreview != null) GridHtmlPreview.Visibility = Visibility.Collapsed;

if (TxtPreviewContent != null) TxtPreviewContent.Text = text;

if (TxtPreviewStatus != null && !TxtPreviewStatus.Text.StartsWith("Lỗi kết nối:"))

{

TxtPreviewStatus.Text = "Lỗi kết nối Fandom";

}

}

}

private string WrapFandomHtml(string bodyHtml, string targetHost, string title, string gameName)

{

if (!string.IsNullOrEmpty(bodyHtml))

{

// 1. Xoa bo srcset de WebBrowser khong tai nham dinh dang webp chua ho tro

bodyHtml = Regex.Replace(bodyHtml, @"\ssrcset=([""']).*?\1", "", RegexOptions.IgnoreCase);

// 2. Chuyen doi tat ca anh lazy-load (data-src) sang src thuc

bodyHtml = Regex.Replace(bodyHtml, @"<img\b([^>]*?)\sdata-src=([""'])(.*?)\2([^>]*?)>", match =>

{

string before = match.Groups[1].Value;

string realSrc = match.Groups[3].Value;

string after = match.Groups[4].Value;

before = Regex.Replace(before, @"\ssrc=([""']).*?\1", "", RegexOptions.IgnoreCase);

after = Regex.Replace(after, @"\ssrc=([""']).*?\1", "", RegexOptions.IgnoreCase);

return string.Format("<img {0} src=\"{1}\" {2}>", before, realSrc, after);

}, RegexOptions.IgnoreCase);

// 3. Chuan hoa duong dan protocol relative //static.wikia... thanh https://

bodyHtml = Regex.Replace(bodyHtml, @"\ssrc=([""'])//", " src=$1https://", RegexOptions.IgnoreCase);

bodyHtml = Regex.Replace(bodyHtml, @"\shref=([""'])//", " href=$1https://", RegexOptions.IgnoreCase);

// 4. Ep buoc CDN Fandom tra ve dinh dang PNG tuong thich 100% voi WebBrowser (IE11) thay vi WebP

bodyHtml = Regex.Replace(bodyHtml, @"src=([""'])(https?://static\.wikia\.nocookie\.net/[^""']+)\1", match =>

{

string url = match.Groups[2].Value;

if (!url.Contains("format=png"))

{

url += (url.Contains("?") ? "&" : "?") + "format=png";

}

return "src=\"" + url + "\"";

}, RegexOptions.IgnoreCase);

}

bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;

string themeExtraCss = isLight ? @"

body { background-color: #ffffff !important; color: #0f172a !important; }

.preview-header { border-bottom: 1px solid #e2e8f0 !important; }

.preview-title { color: #0f172a !important; }

.preview-meta { color: #64748b !important; }

h1, h2, h3, h4, h5, h6 { color: #0f172a !important; border-bottom: 1px solid #e2e8f0 !important; }

a { color: #2563eb !important; }

a.new { color: #dc2626 !important; }

.mbox { background-color: #f8fafc !important; border: 1px solid #e2e8f0 !important; border-left: 4px solid #3b82f6 !important; }

.mbox__content__header { color: #0f172a !important; }

.mbox__content__text { color: #475569 !important; }

.portable-infobox, .infobox, aside.portable-infobox { background-color: #f8fafc !important; border: 1px solid #e2e8f0 !important; box-shadow: 0 4px 16px rgba(0,0,0,0.08) !important; }

.pi-data { border-top: 1px solid #e2e8f0 !important; }

.pi-data-label { color: #64748b !important; }

.pi-data-value { color: #0f172a !important; }

.wds-tabs__wrapper { border-bottom: 1px solid #e2e8f0 !important; }

.wds-tabs__tab { color: #64748b !important; }

.wds-tabs__tab:hover { color: #0f172a !important; }

#toc, .toc { background-color: #f8fafc !important; border: 1px solid #e2e8f0 !important; }

.toctitle h2, #mw-toc-heading { color: #0f172a !important; }

.tocnumber { color: #64748b !important; }

.toctext { color: #2563eb !important; }

table, .wikitable { background-color: #ffffff !important; color: #0f172a !important; border: 1px solid #cbd5e1 !important; }

table th, .wikitable th { background-color: #f1f5f9 !important; color: #0f172a !important; border: 1px solid #cbd5e1 !important; }

table td, .wikitable td { border: 1px solid #e2e8f0 !important; }

table.navbox, .navbox { background-color: #f8fafc !important; border: 1px solid #e2e8f0 !important; }

.navbox-title { background-color: #f1f5f9 !important; color: #0f172a !important; border: 1px solid #e2e8f0 !important; }

.navbox-title a { color: #0f172a !important; }

.navbox-group { background-color: #f8fafc !important; color: #334155 !important; border: 1px solid #e2e8f0 !important; }

.navbox-list { background-color: #ffffff !important; border: 1px solid #e2e8f0 !important; }

.navbox-even { background-color: #f8fafc !important; }

.navbox-odd { background-color: #ffffff !important; }

.gallerybox { background-color: #f8fafc !important; border: 1px solid #e2e8f0 !important; }

.gallerytext { color: #64748b !important; }

blockquote { background-color: #f8fafc !important; color: #334155 !important; }

pre, code { background-color: #f1f5f9 !important; color: #db2777 !important; }

" : "";

string template = @"<!DOCTYPE html>

<html>

<head>

<meta charset=""utf-8"">

<meta http-equiv=""X-UA-Compatible"" content=""IE=edge"">

<meta name=""referrer"" content=""no-referrer"">

<meta name=""viewport"" content=""width=device-width, initial-scale=1.0"">

<base href=""https://{{TARGET_HOST}}/vi/wiki/"">

<style>

* { box-sizing: border-box; }

html {

scroll-behavior: smooth;

}

body {

background-color: #141416;

color: #e4e4e7;

font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, Helvetica, Arial, sans-serif;

font-size: 14.5px;

line-height: 1.65;

padding: 24px 32px 56px 32px;

margin: 0;

overflow-x: hidden;

word-wrap: break-word;

}

.preview-header {

margin-bottom: 20px;

padding-bottom: 14px;

border-bottom: 1px solid #27272a;

}

.preview-title {

font-size: 26px;

font-weight: 700;

color: #ffffff;

margin: 0 0 4px 0;

border: none;

padding: 0;

}

.preview-meta {

font-size: 12px;

color: #71717a;

}

h1, h2, h3, h4, h5, h6 {

color: #ffffff;

font-weight: 600;

margin-top: 28px;

margin-bottom: 12px;

border-bottom: 1px solid #27272a;

padding-bottom: 6px;

}

h1 { font-size: 22px; }

h2 { font-size: 18px; }

h3 { font-size: 16px; }

a {

color: #60a5fa;

text-decoration: none;

}

a:hover {

text-decoration: underline;

}

a.new {

color: #f87171;

}

/* CUSTOM TOP TABS (TỔNG QUAN, KỸ NĂNG, V.V.) */

.custom-tabs-default, .custom-tabs {

display: block;

background: #fbcfe8;

color: #831843;

border-radius: 4px;

padding: 8px 16px;

font-weight: 700;

text-align: center;

margin: 16px 0;

font-size: 15px;

}

.custom-tabs a, .custom-tabs strong, .custom-tabs span {

color: #831843 !important;

text-decoration: none;

}

/* VOHIEU HOA LINK ANH THU NHO */

a.image, a.image-thumbnail, figure.pi-image a, .mw-file-description, .pi-image a {

pointer-events: none;

cursor: default;

}

/* FANDOM MBOX & STUB */

.mbox {

background-color: #1f1f23;

border-left: 4px solid #3b82f6;

border-radius: 4px;

padding: 12px 16px;

margin: 16px 0;

display: table;

width: 100%;

}

.mbox.stub {

border-left-color: #f59e0b;

}

.mbox__content {

display: table-row;

}

.mbox__content__image {

display: table-cell;

vertical-align: middle;

padding-right: 14px;

width: 65px;

}

.mbox__content__wrapper {

display: table-cell;

vertical-align: middle;

}

.mbox__content__header {

font-weight: bold;

color: #f3f4f6;

margin-bottom: 4px;

}

.mbox__content__text {

color: #a1a1aa;

font-size: 13.5px;

}

/* FANDOM PORTABLE INFOBOX */

.portable-infobox, .infobox, aside.portable-infobox {

background-color: #1f1f23;

border: 1px solid #333338;

border-radius: 8px;

padding: 0;

float: right;

margin: 0 0 16px 20px;

max-width: 320px;

width: 320px;

overflow: hidden;

box-shadow: 0 4px 16px rgba(0,0,0,0.4);

}

.pi-title, .portable-infobox .pi-header {

background: #fbcfe8 !important;

color: #831843 !important;

font-weight: 700;

padding: 10px 14px;

text-align: center;

margin: 0;

font-size: 16px;

border-bottom: 1px solid rgba(0,0,0,0.1);

}

.pi-secondary-background {

background: #fbcfe8;

color: #831843;

}

.pi-group {

padding: 8px 12px;

}

.pi-image {

text-align: center;

margin: 8px 0;

}

.pi-image img, .pi-image-thumbnail {

border-radius: 6px;

max-width: 100%;

display: block;

margin: 0 auto;

}

.pi-item {

margin: 4px 0;

}

.pi-data {

display: flex;

justify-content: space-between;

align-items: center;

padding: 6px 12px;

border-top: 1px solid #27272a;

font-size: 13px;

}

.pi-data-label {

color: #a1a1aa;

font-weight: 600;

}

.pi-data-value {

color: #f4f4f5;

text-align: right;

}

/* WDS TABS (TABBER IN INFOBOX) */

.wds-tabs__wrapper {

overflow-x: auto;

border-bottom: 1px solid #333338;

margin-bottom: 10px;

}

.wds-tabs {

display: flex;

list-style: none;

padding: 0;

margin: 0;

justify-content: center;

gap: 4px;

}

.wds-tabs__tab {

padding: 6px 12px;

font-size: 13px;

font-weight: 600;

cursor: pointer;

color: #a1a1aa;

border-bottom: 2px solid transparent;

transition: all 0.15s ease;

user-select: none;

}

.wds-tabs__tab:hover {

color: #ffffff;

}

.wds-tabs__tab.wds-is-current {

color: #f472b6 !important;

border-bottom: 2px solid #f472b6 !important;

}

.wds-tab__content {

display: none !important;

}

.wds-tab__content.wds-is-current {

display: block !important;

text-align: center;

}

/* TOC (TABLE OF CONTENTS / MỤC LỤC) */

#toc, .toc {

background-color: #1a1a1e;

border: 1px solid #333338;

border-radius: 6px;

padding: 12px 18px;

margin: 16px 0;

display: table;

min-width: 240px;

max-width: 100%;

font-size: 13.5px;

line-height: 1.6;

}

.toctitle {

display: flex;

align-items: center;

justify-content: space-between;

margin-bottom: 6px;

}

.toctitle h2, #mw-toc-heading {

font-size: 15px !important;

font-weight: 700 !important;

color: #ffffff !important;

margin: 0 !important;

padding: 0 !important;

border-bottom: none !important;

}

.toc ul {

list-style: none;

padding-left: 0;

margin: 0;

}

.toc ul ul {

padding-left: 18px;

}

.toc li {

margin: 3px 0;

}

.tocnumber {

color: #71717a;

margin-right: 6px;

font-weight: 500;

}

.toctext {

color: #60a5fa;

}

/* TABLES */

table, .wikitable {

background-color: #1f1f23;

color: #e4e4e7;

border: 1px solid #333338;

border-collapse: collapse;

margin: 16px 0;

width: auto;

max-width: 100%;

}

table th, .wikitable th {

background-color: #27272a;

color: #ffffff;

font-weight: bold;

padding: 8px 12px;

border: 1px solid #333338;

}

table td, .wikitable td {

padding: 8px 12px;

border: 1px solid #27272a;

}

/* NAVBOX / NAVIGATION BOXES */

table.navbox, .navbox {

width: 100% !important;

box-sizing: border-box;

background-color: #1a1a1e;

border: 1px solid #333338;

border-radius: 6px;

margin: 20px 0;

font-size: 13px;

border-collapse: collapse;

overflow: hidden;

}

.navbox-inner {

width: 100% !important;

border-collapse: collapse;

}

.navbox-title {

background-color: #27272a !important;

color: #ffffff !important;

font-size: 14px;

font-weight: 700;

padding: 8px 12px;

text-align: center;

border: 1px solid #333338;

}

.navbox-title a {

color: #ffffff !important;

font-weight: 700;

}

.navbox-group {

background-color: #222226 !important;

color: #e4e4e7 !important;

font-weight: 600;

padding: 8px 12px;

text-align: center;

vertical-align: middle;

width: 130px;

min-width: 110px;

max-width: 160px;

border: 1px solid #2e2e33;

font-size: 12.5px;

}

.navbox-list {

background-color: #141416 !important;

padding: 6px 10px !important;

border: 1px solid #2e2e33;

vertical-align: middle;

line-height: 1.5;

}

.navbox-even {

background-color: #18181b !important;

}

.navbox-odd {

background-color: #141416 !important;

}

/* HLIST (HORIZONTAL LISTS IN NAVBOX & TEMPLATES) */

.hlist ul, .hlist ol, .hlist dl {

list-style: none;

margin: 0;

padding: 0;

display: inline;

}

.hlist li, .hlist dd, .hlist dt {

display: inline-block;

margin: 0;

padding: 0;

white-space: nowrap;

}

.hlist li:after, .hlist dd:after {

content: "" • "";

color: #71717a;

font-weight: bold;

padding: 0 5px;

}

.hlist li:last-child:after, .hlist dd:last-child:after {

content: none;

}

/* CHARACTER / ITEM MINI-CARDS IN NAVBOX */

.card-list-container {

display: inline-flex;

flex-wrap: wrap;

align-items: center;

gap: 4px;

margin: 2px 0;

vertical-align: middle;

}

.card-container, .card-container.mini-card {

display: inline-block !important;

position: relative;

vertical-align: middle;

margin: 2px;

width: 44px;

height: 44px;

overflow: hidden;

border-radius: 4px;

background-color: #27272a;

border: 1px solid #3f3f46;

flex-shrink: 0;

}

.card-wrapper {

display: block;

width: 100%;

height: 100%;

position: relative;

}

.card-body {

display: block;

width: 100%;

height: 100%;

position: relative;

}

.card-body.card-5 {

border: 2px solid #eab308;

box-sizing: border-box;

border-radius: 4px;

}

.card-body.card-4 {

border: 2px solid #a855f7;

box-sizing: border-box;

border-radius: 4px;

}

.card-body.card-3 {

border: 2px solid #3b82f6;

box-sizing: border-box;

border-radius: 4px;

}

.card-image-container {

display: block;

width: 100%;

height: 100%;

overflow: hidden;

}

.card-image-container img {

width: 100% !important;

height: 100% !important;

object-fit: cover;

display: block;

}

.card-icon {

position: absolute;

top: 1px;

left: 1px;

z-index: 3;

width: 14px;

height: 14px;

background: rgba(0, 0, 0, 0.6);

border-radius: 2px;

padding: 1px;

}

.card-icon img {

width: 12px !important;

height: 12px !important;

display: block;

}

.srw-icon {

display: inline-block;

vertical-align: middle;

margin-bottom: 2px;

}

.srw-icon img {

width: 25px;

height: 25px;

vertical-align: middle;

}

/* GALLERY */

.gallery {

display: flex;

flex-wrap: wrap;

gap: 12px;

margin: 16px 0;

padding: 0;

list-style: none;

}

.gallerybox {

background-color: #1f1f23;

border: 1px solid #333338;

border-radius: 6px;

padding: 8px;

text-align: center;

}

.gallerytext {

font-size: 12px;

color: #a1a1aa;

margin-top: 6px;

}

img {

max-width: 100%;

height: auto;

vertical-align: middle;

}

.inline-block img, .srw-icon img, span[typeof=""mw:File""] img {

vertical-align: middle;

display: inline-block;

}

blockquote {

border-left: 3px solid #3b82f6;

margin: 16px 0;

padding: 10px 18px;

background-color: #1f1f23;

color: #d4d4d8;

font-style: italic;

border-radius: 4px;

}

pre, code {

background-color: #1f1f23;

color: #f472b6;

font-family: Consolas, 'Cascadia Code', monospace;

border-radius: 4px;

padding: 2px 6px;

}

pre {

padding: 12px;

overflow-x: auto;

}

.mw-empty-elt, .mw-editsection {

display: none;

}

{{THEME_EXTRA_CSS}}

</style>

</head>

<body>

<div class=""preview-header"">

<h1 class=""preview-title"">{{PAGE_TITLE}}</h1>

<div class=""preview-meta"">Fandom {{GAME_NAME}} • Bản dịch Wikitext</div>

</div>

<div class=""mw-parser-output"">

{{PAGE_BODY}}

</div>

<script>

// Force plain-text copy in Preview (strip HTML markup)
document.addEventListener('copy', function(e) {
    var sel = '';
    if (window.getSelection) sel = window.getSelection().toString();
    else if (document.selection && document.selection.createRange) sel = document.selection.createRange().text;
    if (sel && window.clipboardData && window.clipboardData.setData) {
        window.clipboardData.setData('Text', sel);
        if (e.preventDefault) e.preventDefault();
        return false;
    }
});

// Smooth Anchor Target Finder

function findAnchorTarget(id) {

if (!id) return null;

var el = document.getElementById(id);

if (el) return el;

try {

var decoded = decodeURIComponent(id);

el = document.getElementById(decoded);

if (el) return el;

} catch(ex) {}

try {

var under = id.replace(/ /g, '_');

el = document.getElementById(under);

if (el) return el;

} catch(ex) {}

try {

var decodedUnder = decodeURIComponent(id).replace(/ /g, '_');

el = document.getElementById(decodedUnder);

if (el) return el;

} catch(ex) {}

var names = document.getElementsByName(id);

if (names && names.length > 0) return names[0];

try {

var decodedNames = document.getElementsByName(decodeURIComponent(id));

if (decodedNames && decodedNames.length > 0) return decodedNames[0];

} catch(ex) {}

var headlines = document.querySelectorAll('.mw-headline');

for (var i = 0; i < headlines.length; i++) {

var h = headlines[i];

if (h.id === id || h.getAttribute('id') === id || h.innerText === id || h.textContent === id) {

return h;

}

}

return null;

}

// Intercept In-Page Anchor & TOC Clicks (Stay in preview, don't open browser)

document.addEventListener('click', function(e) {

var el = e.target;

while (el && el !== document && el.tagName !== 'A') {

el = el.parentNode;

}

if (el && el.tagName === 'A') {

var href = el.getAttribute('href') || '';

var hashIdx = href.indexOf('#');

if (hashIdx !== -1 && (hashIdx === 0 || href.indexOf('://') === -1)) {

var rawId = href.substring(hashIdx + 1);

if (rawId) {

var targetEl = findAnchorTarget(rawId);

if (targetEl) {

e.preventDefault();

if (e.stopPropagation) e.stopPropagation();

targetEl.scrollIntoView(true);

return false;

}

} else if (hashIdx === 0 && (href === '#' || href === '#top')) {

e.preventDefault();

if (e.stopPropagation) e.stopPropagation();

window.scrollTo(0, 0);

return false;

}

}

// Vo hieu hoa wikilink va lien ket de khong mo web/trinh duyet

e.preventDefault();

if (e.stopPropagation) e.stopPropagation();

return false;

}

}, false);

// Interactive Tabber Switching (Vanilla JS for IE11/WebBrowser)

document.addEventListener('click', function(e) {

var el = e.target;

while (el && el !== document) {

if (el.classList && el.classList.contains('wds-tabs__tab')) {

var tabber = el.parentNode;

while (tabber && !tabber.classList.contains('wds-tabber') && !tabber.classList.contains('pi-image-collection')) {

tabber = tabber.parentNode;

}

if (tabber) {

var tabs = tabber.querySelectorAll('.wds-tabs__tab');

var panels = tabber.querySelectorAll('.wds-tab__content');

var idx = -1;

for (var i = 0; i < tabs.length; i++) {

if (tabs[i] === el) { idx = i; }

tabs[i].className = tabs[i].className.replace(/\bwds-is-current\b/g, '').trim();

}

el.className += ' wds-is-current';

for (var j = 0; j < panels.length; j++) {

panels[j].className = panels[j].className.replace(/\bwds-is-current\b/g, '').trim();

if (j === idx) {

panels[j].className += ' wds-is-current';

}

}

}

break;

}

el = el.parentNode;

}

});

</script>

</body>

</html>";

return template

.Replace("{{TARGET_HOST}}", targetHost ?? "honkai-star-rail.fandom.com")

.Replace("{{PAGE_TITLE}}", string.IsNullOrEmpty(title) ? "Chưa tiêu đề" : title)

.Replace("{{GAME_NAME}}", string.IsNullOrEmpty(gameName) ? "Honkai: Star Rail" : gameName)

.Replace("{{THEME_EXTRA_CSS}}", themeExtraCss)

.Replace("{{PAGE_BODY}}", bodyHtml ?? "");

}

private bool _isPreviewTransitioning = false;

private async void BtnPreviewToggle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)

{

if (e != null) e.Handled = true;

if (_isPreviewTransitioning) return;

_isPreviewActive = !_isPreviewActive;

if (_activeTab != null) _activeTab.IsPreviewActive = _isPreviewActive;

_isPreviewTransitioning = true;

try

{

if (_isPreviewActive)

{

if (TxtPreviewBtnLabel != null) TxtPreviewBtnLabel.Text = "Soạn thảo";

// 1. Chuẩn bị nội dung và kiểm tra cache đa tab trước khi chuyển cảnh

string curText = TxtEditorContent != null ? TxtEditorContent.Text : "";

bool hasMarkup = ContainsWikitextMarkup(curText);

string cachedHtml = null;

bool isCached = hasMarkup && TryGetCachedPreview(_activeTab, curText, out cachedHtml);

if (isCached)

{

// ĐÃ CÓ CACHE ĐA TAB: Hiển thị trực tiếp trang Fandom đã render trong bộ nhớ đệm

// TUYỆT ĐỐI KHÔNG mở ScrollLocalPreview để tránh hiện "dạng thô"

if (ScrollLocalPreview != null) ScrollLocalPreview.Visibility = Visibility.Collapsed;

if (GridPreviewLoading != null) GridPreviewLoading.Visibility = Visibility.Collapsed;

if (GridHtmlPreview != null) GridHtmlPreview.Visibility = Visibility.Visible;

try

{

if (WbPreview != null)

{

WbPreview.NavigateToString(cachedHtml);

_isWbPreviewLoaded = true;

}

}

catch { }

_lastParsedHtml = cachedHtml;

_lastParsedWikitext = curText;

_lastParsedGame = (_currentGame ?? "HSR").ToUpperInvariant();

if (_activeTab != null)

{

_activeTab.PreviewHtml = cachedHtml;

_activeTab.LastParsedWikitext = curText;

_activeTab.LastParsedGame = _lastParsedGame;

}

if (TxtPreviewStatus != null) TxtPreviewStatus.Text = "Sẵn sàng";

}

else if (!hasMarkup)

{

// Văn bản thuần túy không chứa cú pháp wiki

if (GridPreviewLoading != null) GridPreviewLoading.Visibility = Visibility.Collapsed;

if (GridHtmlPreview != null) GridHtmlPreview.Visibility = Visibility.Collapsed;

if (ScrollLocalPreview != null) ScrollLocalPreview.Visibility = Visibility.Visible;

if (TxtPreviewContent != null) TxtPreviewContent.Text = string.IsNullOrWhiteSpace(curText) ? "(Chưa có nội dung văn bản để xem trước)" : curText;

if (TxtPreviewStatus != null) TxtPreviewStatus.Text = string.IsNullOrWhiteSpace(curText) ? "Chưa có nội dung" : "Sẵn sàng";

}

else

{

// Cần gửi API lên Fandom: Ẩn dạng thô, hiển thị hộp thoại loading trang nhã

if (ScrollLocalPreview != null) ScrollLocalPreview.Visibility = Visibility.Collapsed;

if (GridHtmlPreview != null) GridHtmlPreview.Visibility = Visibility.Collapsed;

if (GridPreviewLoading != null) GridPreviewLoading.Visibility = Visibility.Visible;

if (TxtPreviewStatus != null) TxtPreviewStatus.Text = "Đang nạp từ Fandom...";

}

// 2. Fade-in GridPreviewPane mượt mà 180ms (KHÔNG TRƯỢT, đứng yên tại chỗ)

if (GridPreviewPane != null)

{

GridPreviewPane.RenderTransform = null;

GridPreviewPane.BeginAnimation(UIElement.OpacityProperty, null);

GridPreviewPane.Opacity = 0.0;

GridPreviewPane.Visibility = Visibility.Visible;

var tcs = new TaskCompletionSource<bool>();

var fadeInAnim = new DoubleAnimation

{

From = 0.0,

To = 1.0,

Duration = TimeSpan.FromMilliseconds(180),

EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }

};

fadeInAnim.Completed += (s, ev) =>

{

GridPreviewPane.BeginAnimation(UIElement.OpacityProperty, null);

GridPreviewPane.Opacity = 1.0;

if (GridEditPane != null) GridEditPane.Visibility = Visibility.Collapsed;

tcs.TrySetResult(true);

};

GridPreviewPane.BeginAnimation(UIElement.OpacityProperty, fadeInAnim);

await tcs.Task;

}

// 3. Nếu chưa có cache thì tải từ Fandom và nạp vào WebBrowser khi có phản hồi

if (!isCached && hasMarkup)

{

await UpdatePreviewContentAsync();

}

}

else

{

if (TxtPreviewBtnLabel != null) TxtPreviewBtnLabel.Text = "Xem trước";

// 1. Ẩn loading và đảm bảo ScrollLocalPreview dạng thô luôn bị ẩn

if (GridPreviewLoading != null) GridPreviewLoading.Visibility = Visibility.Collapsed;

if (ScrollLocalPreview != null) ScrollLocalPreview.Visibility = Visibility.Collapsed;

// 2. Đóng GridPreviewPane ngay ngắn và hiện lại GridEditPane với hiệu ứng fade nhẹ

if (GridPreviewPane != null)

{

GridPreviewPane.BeginAnimation(UIElement.OpacityProperty, null);

GridPreviewPane.Visibility = Visibility.Collapsed;

GridPreviewPane.Opacity = 1.0;

}

if (GridEditPane != null)

{

AnimatePaneTransition(GridEditPane);

if (TxtEditorContent != null) TxtEditorContent.Focus();

}

}

SaveTabSession();

UpdateDiscordRpcStatus();

}

finally

{

_isPreviewTransitioning = false;

}

}

// --- RIBBON ACTIONS ---

private void BtnUndo_Click(object sender, RoutedEventArgs e)

{

if (TxtEditorContent != null)

{

TxtEditorContent.Focus();

if (TxtEditorContent.CanUndo)

{

TxtEditorContent.Undo();

}

else if (ApplicationCommands.Undo.CanExecute(null, TxtEditorContent))

{

ApplicationCommands.Undo.Execute(null, TxtEditorContent);

}

}

}

private void BtnRedo_Click(object sender, RoutedEventArgs e)

{

if (TxtEditorContent != null)

{

TxtEditorContent.Focus();

if (TxtEditorContent.CanRedo)

{

TxtEditorContent.Redo();

}

else if (ApplicationCommands.Redo.CanExecute(null, TxtEditorContent))

{

ApplicationCommands.Redo.Execute(null, TxtEditorContent);

}

}

}

private void BtnCut_Click(object sender, RoutedEventArgs e)

{

if (TxtEditorContent != null)

{

string sel = TxtEditorContent.SelectedText;

if (!string.IsNullOrEmpty(sel))

{

Clipboard.SetText(sel);

TxtEditorContent.SelectedText = "";

}

else

{

TxtEditorContent.Cut();

}

TxtEditorContent.Focus();

}

}

private void BtnCopy_Click(object sender, RoutedEventArgs e)

{

if (_isPreviewActive && CopyPreviewSelectionAsPlainText())
{
    return;
}

if (TxtEditorContent != null)

{

string sel = TxtEditorContent.SelectedText;

if (!string.IsNullOrEmpty(sel))

{

Clipboard.SetText(sel);

}

else

{

TxtEditorContent.Copy();

}

TxtEditorContent.Focus();

}

}

private void BtnPaste_Click(object sender, RoutedEventArgs e)

{

if (TxtEditorContent != null)

{

if (Clipboard.ContainsText())

{

string text = Clipboard.GetText();

if (!string.IsNullOrEmpty(text))

{

TxtEditorContent.SelectedText = text;

}

}

else

{

TxtEditorContent.Paste();

}

TxtEditorContent.Focus();

}

}

private void BtnDelete_Click(object sender, RoutedEventArgs e)

{

if (TxtEditorContent != null)

{

if (!string.IsNullOrEmpty(TxtEditorContent.SelectedText))

{

TxtEditorContent.SelectedText = "";

}

else
{
    TxtEditorContent.DeleteNextChar();
}

TxtEditorContent.Focus();

}

}

private void BtnSelectAll_Click(object sender, RoutedEventArgs e)

{

if (TxtEditorContent != null)

{

TxtEditorContent.SelectAll();

TxtEditorContent.Focus();

}

}

private void BtnLookup_Click(object sender, RoutedEventArgs e)

{

string sel = TxtEditorContent != null ? TxtEditorContent.SelectedText : "";

if (!string.IsNullOrWhiteSpace(sel))

{

ShowModalLookup(sel.Trim());

}

else

{

ShowModalLookup();

}

}

private void BtnToolLink_Click(object sender, RoutedEventArgs e)

{

InsertOrWrapText("[[", "]]", "Tên_Bài_Viết");

}

private void BtnToolPipe_Click(object sender, RoutedEventArgs e)

{

InsertOrWrapText("[[", "|Tên_Hiển_Thị]]", "Tên_Bài_Viết");

}

private void BtnToolBold_Click(object sender, RoutedEventArgs e)

{

InsertOrWrapText("'''", "'''", "Văn bản in đậm");

}

private void BtnToolItalic_Click(object sender, RoutedEventArgs e)

{

InsertOrWrapText("''", "''", "Văn bản in nghiêng");

}

private void BtnToolAddGlossary_Click(object sender, RoutedEventArgs e)
{
    ShowModalGlossary();
}

// --- MASTER UNIFIED ASSISTANT CONTROLLER (7 TABS: WIKILINK, REF, INTERWIKI, INFOBOX, TEMPLATE, PROSE, AUTO) ---

private string _currentAssistantTab = "auto";

private bool _assistantHasVisibleTabs = false;

private List<string> _interwikiLanguagesList = new List<string>();

private bool _isModalClosing = false;

private void AnimateShowModal(FrameworkElement targetModal)

{

if (GridModalOverlay == null || targetModal == null) return;

_isModalClosing = false;

// AIRSPACE FIX: Tạm ẩn WebBrowser xem trước để không đè xuyên qua các cửa sổ Modal

if (_isPreviewActive && GridPreviewPane != null && GridPreviewPane.Visibility == Visibility.Visible)

{

GridPreviewPane.Visibility = Visibility.Hidden;

}

GridModalOverlay.BeginAnimation(UIElement.OpacityProperty, null);

targetModal.BeginAnimation(UIElement.OpacityProperty, null);

GridModalOverlay.IsHitTestVisible = true;
GridModalOverlay.Visibility = Visibility.Visible;

GridModalOverlay.Opacity = 0;

DoubleAnimation overlayFade = new DoubleAnimation

{

From = 0.0,

To = 1.0,

Duration = TimeSpan.FromMilliseconds(180),

EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }

};

GridModalOverlay.BeginAnimation(UIElement.OpacityProperty, overlayFade);

targetModal.IsHitTestVisible = true;
targetModal.Visibility = Visibility.Visible;

targetModal.Opacity = 0;

ScaleTransform scale = new ScaleTransform(0.97, 0.97);

targetModal.RenderTransformOrigin = new Point(0.5, 0.5);

targetModal.RenderTransform = scale;

DoubleAnimation scaleAnim = new DoubleAnimation

{

From = 0.97,

To = 1.0,

Duration = TimeSpan.FromMilliseconds(200),

EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }

};

DoubleAnimation modalFade = new DoubleAnimation

{

From = 0.0,

To = 1.0,

Duration = TimeSpan.FromMilliseconds(180),

EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }

};

scaleAnim.Completed += (s, e) =>

{

targetModal.RenderTransform = null;

};

targetModal.BeginAnimation(UIElement.OpacityProperty, modalFade);

scale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);

scale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);

}

private void RestoreEditorFocus()
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    if (TxtEditorContent != null && TxtEditorContent.Visibility == Visibility.Visible)
                    {
                        TxtEditorContent.Focus();
                        Keyboard.Focus(TxtEditorContent);
                    }
                }
                catch { }
            }), System.Windows.Threading.DispatcherPriority.Input);
        }

        private void AnimateCloseModal(Action onClosed = null)

{

if (GridModalOverlay == null || GridModalOverlay.Visibility != Visibility.Visible || _isModalClosing) return;
            RestoreEditorFocus();

FrameworkElement activeModal = null;

if (BorderModalSettings != null && BorderModalSettings.Visibility == Visibility.Visible) activeModal = BorderModalSettings;

else if (BorderModalAssistant != null && BorderModalAssistant.Visibility == Visibility.Visible) activeModal = BorderModalAssistant;

else if (BorderModalConfirm != null && BorderModalConfirm.Visibility == Visibility.Visible) activeModal = BorderModalConfirm;

else if (BorderModalQueue != null && BorderModalQueue.Visibility == Visibility.Visible) activeModal = BorderModalQueue;

else if (BorderModalShortcuts != null && BorderModalShortcuts.Visibility == Visibility.Visible) activeModal = BorderModalShortcuts;

_isModalClosing = true;

DoubleAnimation overlayFade = new DoubleAnimation

{

From = GridModalOverlay.Opacity > 0 ? GridModalOverlay.Opacity : 1.0,

To = 0.0,

Duration = TimeSpan.FromMilliseconds(150),

EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }

};

if (activeModal != null)

{

ScaleTransform scale = new ScaleTransform(1.0, 1.0);

activeModal.RenderTransformOrigin = new Point(0.5, 0.5);

activeModal.RenderTransform = scale;

DoubleAnimation scaleAnim = new DoubleAnimation

{

From = 1.0,

To = 0.97,

Duration = TimeSpan.FromMilliseconds(150),

EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }

};

DoubleAnimation modalFade = new DoubleAnimation

{

From = activeModal.Opacity > 0 ? activeModal.Opacity : 1.0,

To = 0.0,

Duration = TimeSpan.FromMilliseconds(150),

EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }

};

activeModal.BeginAnimation(UIElement.OpacityProperty, modalFade);

scale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);

scale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);

}

overlayFade.Completed += (s, e) =>

{

if (GridModalOverlay != null)

{

GridModalOverlay.BeginAnimation(UIElement.OpacityProperty, null);

GridModalOverlay.Visibility = Visibility.Collapsed;

GridModalOverlay.Opacity = 1.0;

}

if (BorderModalSettings != null)

{

BorderModalSettings.BeginAnimation(UIElement.OpacityProperty, null);

BorderModalSettings.Visibility = Visibility.Collapsed;

BorderModalSettings.RenderTransform = null;

BorderModalSettings.Opacity = 1.0;

}

if (BorderModalAssistant != null)

{

BorderModalAssistant.BeginAnimation(UIElement.OpacityProperty, null);

BorderModalAssistant.Visibility = Visibility.Collapsed;

BorderModalAssistant.RenderTransform = null;

BorderModalAssistant.Opacity = 1.0;

if (BorderAssistantTabIndicator != null)

{

BorderAssistantTabIndicator.BeginAnimation(UIElement.OpacityProperty, null);

BorderAssistantTabIndicator.Opacity = 0.0;

}

if (BorderAssistantRightTabIndicator != null)

{

BorderAssistantRightTabIndicator.BeginAnimation(UIElement.OpacityProperty, null);

BorderAssistantRightTabIndicator.Opacity = 0.0;

}

}

if (BorderModalConfirm != null)

{

BorderModalConfirm.BeginAnimation(UIElement.OpacityProperty, null);

BorderModalConfirm.Visibility = Visibility.Collapsed;

BorderModalConfirm.RenderTransform = null;

BorderModalConfirm.Opacity = 1.0;

}

if (BorderModalQueue != null)

{

BorderModalQueue.BeginAnimation(UIElement.OpacityProperty, null);

BorderModalQueue.Visibility = Visibility.Collapsed;

BorderModalQueue.RenderTransform = null;

BorderModalQueue.Opacity = 1.0;

}

if (BorderModalShortcuts != null)

{

BorderModalShortcuts.BeginAnimation(UIElement.OpacityProperty, null);

BorderModalShortcuts.Visibility = Visibility.Collapsed;

BorderModalShortcuts.RenderTransform = null;

BorderModalShortcuts.Opacity = 1.0;

}

_isModalClosing = false;

// AIRSPACE FIX: Khôi phục lại hiển thị WebBrowser nếu tab hiện tại đang ở chế độ xem trước

if (_isPreviewActive && GridPreviewPane != null)

{

GridPreviewPane.Visibility = Visibility.Visible;

}

if (onClosed != null)

{

onClosed();

}
                RestoreEditorFocus();

};

GridModalOverlay.BeginAnimation(UIElement.OpacityProperty, overlayFade);

}

private void GridModalOverlay_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)

{

if (_isModalClosing) return;

FrameworkElement activeModal = null;

if (BorderModalSettings != null && BorderModalSettings.Visibility == Visibility.Visible) activeModal = BorderModalSettings;

else if (BorderModalAssistant != null && BorderModalAssistant.Visibility == Visibility.Visible) activeModal = BorderModalAssistant;

else if (BorderModalConfirm != null && BorderModalConfirm.Visibility == Visibility.Visible) activeModal = BorderModalConfirm;

else if (BorderModalQueue != null && BorderModalQueue.Visibility == Visibility.Visible) activeModal = BorderModalQueue;

else if (BorderModalShortcuts != null && BorderModalShortcuts.Visibility == Visibility.Visible) activeModal = BorderModalShortcuts;

if (activeModal != null)

{

Point pos = e.GetPosition(activeModal);

Rect modalRect = new Rect(0, 0, activeModal.ActualWidth, activeModal.ActualHeight);

if (!modalRect.Contains(pos))

{

if (activeModal == BorderModalConfirm)

{

CloseConfirmModal(MessageBoxResult.Cancel);

}

else

{

AnimateCloseModal();

}

}

}

else

{

AnimateCloseModal();

}

}

private void TranslateView_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control)
            {
                if (GridModalOverlay == null || GridModalOverlay.Visibility != Visibility.Visible)
                {
                    var focused = Keyboard.FocusedElement as DependencyObject;
                    bool isInput = focused is System.Windows.Controls.Primitives.TextBoxBase || focused is PasswordBox;
                    if (!isInput)
                    {
                        BtnPaste_Click(null, null);
                        e.Handled = true;
                        return;
                    }
                }
            }

if (e.Key == Key.Escape)

{

if (GridModalOverlay != null && GridModalOverlay.Visibility == Visibility.Visible)

{

AnimateCloseModal();

e.Handled = true;

return;

}

else if (BorderEditorSearchBar != null && BorderEditorSearchBar.Visibility == Visibility.Visible)

{

CloseEditorSearchBar();

e.Handled = true;

return;

}

}

// F1: Bảng phím tắt

if (e.Key == Key.F1 && Keyboard.Modifiers == ModifierKeys.None)

{

e.Handled = true;

ShowModalShortcuts();

return;

}

// Ctrl + S / Ctrl + Shift + S: Lưu / Lưu thành tệp mới
if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
{
    e.Handled = true;
    SaveCurrentProject();
    return;
}
if (e.Key == Key.S && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
{
    e.Handled = true;
    SaveProjectAsDialog();
    return;
}

// Ctrl + O: Mở tệp dự án
if (e.Key == Key.O && Keyboard.Modifiers == ModifierKeys.Control)
{
    e.Handled = true;
    OpenProjectDialog();
    return;
}

// Ctrl + N: Tạo tab mới
if (e.Key == Key.N && Keyboard.Modifiers == ModifierKeys.Control)
{
    e.Handled = true;
    CreateNewProject();
    return;
}

// Ctrl + W: Đóng tab đang mở
if (e.Key == Key.W && Keyboard.Modifiers == ModifierKeys.Control)
{
    e.Handled = true;
    if (_activeTab != null) CloseTab(_activeTab);
    return;
}

// Ctrl + K / Ctrl + Shift + K: Wikilink & Pipe link
if (e.Key == Key.K && Keyboard.Modifiers == ModifierKeys.Control)
{
    e.Handled = true;
    BtnToolLink_Click(null, null);
    return;
}
if (e.Key == Key.K && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
{
    e.Handled = true;
    BtnToolPipe_Click(null, null);
    return;
}

// Ctrl + B: In đậm văn bản (khi đang focus trong trình soạn thảo)
if (e.Key == Key.B && Keyboard.Modifiers == ModifierKeys.Control)
{
    if (TxtEditorContent != null && TxtEditorContent.IsKeyboardFocusWithin)
    {
        e.Handled = true;
        BtnToolBold_Click(null, null);
        return;
    }
    e.Handled = true;
    SetSidebarCollapsed(!_isSidebarCollapsed);
    return;
}

// Ctrl + I: In nghiêng văn bản
if (e.Key == Key.I && Keyboard.Modifiers == ModifierKeys.Control)
{
    if (TxtEditorContent != null && TxtEditorContent.IsKeyboardFocusWithin)
    {
        e.Handled = true;
        BtnToolItalic_Click(null, null);
        return;
    }
}

// Ctrl + F / Ctrl + H: Tìm kiếm & Thay thế trong bài viết
if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
{
    e.Handled = true;
    OpenEditorSearchBar(false);
    return;
}
if (e.Key == Key.H && Keyboard.Modifiers == ModifierKeys.Control)
{
    e.Handled = true;
    OpenEditorSearchBar(true);
    return;
}
if (e.Key == Key.F3 && (Keyboard.Modifiers == ModifierKeys.None || Keyboard.Modifiers == ModifierKeys.Shift))
{
    if (BorderEditorSearchBar != null && BorderEditorSearchBar.Visibility == Visibility.Visible)
    {
        e.Handled = true;
        NavigateSearchMatch(Keyboard.Modifiers == ModifierKeys.Shift ? -1 : 1);
        return;
    }
}

// Ctrl + R / Ctrl + F1: Ẩn / Hiện thanh Ribbon
if ((e.Key == Key.R || e.Key == Key.F1) && Keyboard.Modifiers == ModifierKeys.Control)
{
    e.Handled = true;
    SetRibbonCollapsed(!_isRibbonCollapsed);
    return;
}

// Ctrl + Q: Ẩn / Hiện quy trình xuất bản (tay trái)
if (e.Key == Key.Q && Keyboard.Modifiers == ModifierKeys.Control)
{
    e.Handled = true;
    SetSidebarCollapsed(!_isSidebarCollapsed);
    return;
}

// Ctrl + G / Ctrl + J: Bật/Tắt bảng Trợ lý biên tập
if ((e.Key == Key.G || e.Key == Key.J) && Keyboard.Modifiers == ModifierKeys.Control)
{
    e.Handled = true;
    if (BorderModalAssistant != null && BorderModalAssistant.Visibility == Visibility.Visible)
        AnimateCloseModal();
    else
        ShowModalAssistant();
    return;
}

// Ctrl + E / Ctrl + P: Bật/Tắt chế độ xem trước Wikitext
if ((e.Key == Key.E || e.Key == Key.P) && Keyboard.Modifiers == ModifierKeys.Control)
{
    e.Handled = true;
    BtnPreviewToggle_MouseLeftButtonDown(null, null);
    return;
}

// F11 hoặc Ctrl + Shift + F: Bật/Tắt Chế độ tập trung (ẩn Sidebar & Ribbon)
if ((e.Key == Key.F11 && Keyboard.Modifiers == ModifierKeys.None) ||
    (e.Key == Key.F && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift)))
{
    e.Handled = true;
    ToggleFocusMode();
    return;
}

// Ctrl + OemPlus / Ctrl + Add: Phóng to chữ

if ((e.Key == Key.OemPlus || e.Key == Key.Add) && Keyboard.Modifiers == ModifierKeys.Control)

{

if (TxtEditorContent != null && TxtEditorContent.FontSize < 32)

{

e.Handled = true;

ApplyEditorFontSize(TxtEditorContent.FontSize + 1);

return;

}

}

// Ctrl + OemMinus / Ctrl + Subtract: Thu nhỏ chữ

if ((e.Key == Key.OemMinus || e.Key == Key.Subtract) && Keyboard.Modifiers == ModifierKeys.Control)

{

if (TxtEditorContent != null && TxtEditorContent.FontSize > 11)

{

e.Handled = true;

ApplyEditorFontSize(TxtEditorContent.FontSize - 1);

return;

}

}

// Ctrl + D0 / NumPad0: Reset cỡ chữ & khoảng cách dòng về mặc định

if ((e.Key == Key.D0 || e.Key == Key.NumPad0) && Keyboard.Modifiers == ModifierKeys.Control)

{

if (TxtEditorContent != null)

{

e.Handled = true;

ApplyEditorFontSize(15);

ApplyEditorLineHeight(1.6);

return;

}

}

}

public async void ShowModalAssistant(string targetTab = "auto")

{
if (_isPreloadingAutoCards || !string.IsNullOrEmpty(_precountInProgressText)) return;

try

{

Logger.Info("Assistant", "Opening Assistant modal (targetTab=" + targetTab + ")...");

if (BorderModalSettings != null) BorderModalSettings.Visibility = Visibility.Collapsed;

if (BorderAssistantLookupPane != null) BorderAssistantLookupPane.Visibility = Visibility.Collapsed;

if (ColAssistantLookup != null) ColAssistantLookup.Width = GridLength.Auto;

if (BtnToggleAssistantLookup != null) BtnToggleAssistantLookup.IsChecked = false;

// KIỂM TRA VĂN BẢN MỚI: Nếu văn bản hiện tại khác với văn bản Assistant đã nạp trước đó -> Xóa session cũ!

string currentWorkingText = GetAssistantWorkingText() ?? "";

bool isTextDifferent = false;

if (_assistantTabLoadedText.Count == 0)

{

isTextDifferent = true;

}

else

{

foreach (var val in _assistantTabLoadedText.Values)

{

if (val != currentWorkingText)

{

isTextDifferent = true;

break;

}

}

}

if (isTextDifferent)
{
    string savedPrecountText = _precountedAutoText;
    string savedPreloadedText = _preloadedAutoWorkingText;
    var savedCachedItems = _cachedAutoItems;
    string savedCachedText = _cachedAutoWorkingText;

    InvalidateAssistantTabCache();

    // Giữ lại kết quả đếm & nạp sẵn nếu khớp với văn bản hiện tại để tránh đếm/nạp lại khi mở modal
    if (savedPrecountText == currentWorkingText)
    {
        _precountedAutoText = savedPrecountText;
        _cachedAutoItems = savedCachedItems;
        _cachedAutoWorkingText = savedCachedText;
    }
    if (savedPreloadedText == currentWorkingText)
    {
        _preloadedAutoWorkingText = savedPreloadedText;
        _assistantTabLoadedText["auto"] = savedPreloadedText;
        _assistantTabLoadedText["wikilink"] = savedPreloadedText;
        _assistantTabLoadedText["infobox"] = savedPreloadedText;
        _assistantTabLoadedText["template"] = savedPreloadedText;
    }
}

UpdateAllAssistantRevertButtons();

if (_hasRunAssistantAutoLookup && targetTab == "auto")
{
    if (ExpanderSectionInfobox != null) ExpanderSectionInfobox.IsExpanded = false;
    if (ExpanderSectionTemplate != null) ExpanderSectionTemplate.IsExpanded = false;
    if (ExpanderSectionAutoTerms != null) ExpanderSectionAutoTerms.IsExpanded = false;
}

if (!_hasRunAssistantAutoLookup && !string.IsNullOrWhiteSpace(currentWorkingText) && _precountedAutoText == currentWorkingText)
{
    ApplyPendingCountsToUi(_precountedWiki, _precountedInfo, _precountedTpl, _precountedAuto);
}

UpdateAssistantDynamicTabs();
SwitchAssistantTab(targetTab);

FreezeEditorLayoutForAnimation(true);
try
{
    AnimateShowModal(BorderModalAssistant);
    await Task.Delay(200);
}
finally
{
    FreezeEditorLayoutForAnimation(false);
}

if (TxtEditorContent != null && !string.IsNullOrWhiteSpace(TxtEditorContent.SelectedText) && TxtLookupQuery != null)

{

TxtLookupQuery.Text = TxtEditorContent.SelectedText.Trim();

}

}

catch (Exception ex)

{

Logger.Error("Assistant", "Error in ShowModalAssistant", ex);

}

}

private void BtnAssistant_Click(object sender, RoutedEventArgs e)

{

ShowModalAssistant("auto");

}

private void BtnTabAssistant_Click(object sender, RoutedEventArgs e)

{

Button btn = sender as Button;

if (btn != null && btn.Tag != null)

{

SwitchAssistantTab(btn.Tag.ToString());

}

}

private string GetAssistantWorkingText()
{
    if (TxtEditorContent != null && !string.IsNullOrWhiteSpace(TxtEditorContent.Text))
    {
        return TxtEditorContent.Text;
    }

    if (_activeTab != null)
    {
        if (!string.IsNullOrWhiteSpace(_activeTab.Content)) return _activeTab.Content;
        if (!string.IsNullOrWhiteSpace(_activeTab.SourceContent)) return _activeTab.SourceContent;
    }

    return "";
}

private static readonly HashSet<string> KnownInterwikiCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)

{

"de", "en", "es", "fr", "id", "it", "ja", "ko", "pl", "pt", "ru", "th", "tr", 

"zh", "zhs", "zht", "zh-cn", "zh-tw", "vi", "uk", "ar", "he", "nl", "sv", "no", 

"fi", "da", "cs", "hu", "ro", "bg", "el", "fa", "hi", "ms", "tl"

};

private static bool IsInterwikiLink(string inner)

{

if (string.IsNullOrEmpty(inner)) return false;

string clean = inner.Trim().TrimStart(':');

int colonIdx = clean.IndexOf(':');

if (colonIdx > 0)

{

string prefix = clean.Substring(0, colonIdx).Trim().ToLowerInvariant();

if (KnownInterwikiCodes.Contains(prefix)) return true;

}

return false;
}

#region Assistant Unified Navigation & Controls
private int _countWikilinks = 0;
private int _countRefs = 0;
private int _countInterwiki = 0;
private int _countInfobox = 0;
private int _countTemplates = 0;
private int _countProse = 0;
private int _countAuto = 0;

private void FilterSubTabsByTier()
{
    // Các tab cũ đã gộp vào tab Tự động nên luôn giữ Collapsed (tránh hiện nút rỗng nhỏ thừa trên thanh tab)
    if (BtnTabWikilink != null) BtnTabWikilink.Visibility = Visibility.Collapsed;
    if (BtnTabRef != null) BtnTabRef.Visibility = Visibility.Collapsed;
    if (BtnTabInfobox != null) BtnTabInfobox.Visibility = Visibility.Collapsed;
    if (BtnTabTemplate != null) BtnTabTemplate.Visibility = Visibility.Collapsed;

    bool hasAuto = _countWikilinks > 0 || _countRefs > 0 || _countInfobox > 0 || _countTemplates > 0 || _countAuto > 0;
    bool hasManual = _countInterwiki > 0 || _countProse > 0;

    if (BtnTabAuto != null) BtnTabAuto.Visibility = hasAuto ? Visibility.Visible : Visibility.Collapsed;
    if (BtnTabInterwiki != null) BtnTabInterwiki.Visibility = _countInterwiki > 0 ? Visibility.Visible : Visibility.Collapsed;
    if (BtnTabProse != null) BtnTabProse.Visibility = _countProse > 0 ? Visibility.Visible : Visibility.Collapsed;
    if (SepAssistantTabs != null) SepAssistantTabs.Visibility = (hasAuto && hasManual) ? Visibility.Visible : Visibility.Collapsed;
}

private TextBox GetTextBoxFromElement(UIElement element)
{
    if (element == null) return null;
    var tb = element as TextBox;
    if (tb != null) return tb;
    var b = element as Border;
    if (b != null) return GetTextBoxFromElement(b.Child);
    var p = element as Panel;
    if (p != null)
    {
        foreach (UIElement child in p.Children)
        {
            var res = GetTextBoxFromElement(child);
            if (res != null) return res;
        }
    }
    return null;
}

private Grid CreatePlaceholderTextBoxHost(TextBox textBox, string placeholderText = "Nhập văn bản tiếng Việt...")
{
    var gridHost = new Grid();
    var tbPlaceholder = new TextBlock
    {
        Text = placeholderText,
        FontSize = textBox.FontSize,
        FontFamily = textBox.FontFamily,
        FontStyle = FontStyles.Normal,
        VerticalAlignment = textBox.VerticalAlignment,
        HorizontalAlignment = HorizontalAlignment.Left,
        Padding = textBox.Padding,
        Margin = textBox.Margin,
        IsHitTestVisible = false,
        Opacity = 0.65
    };
    tbPlaceholder.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");

    Action updateVisibility = () =>
    {
        tbPlaceholder.Visibility = (string.IsNullOrWhiteSpace(textBox.Text) && !textBox.IsFocused)
            ? Visibility.Visible
            : Visibility.Collapsed;
    };

    updateVisibility();

    textBox.GotFocus += (s, e) => updateVisibility();
    textBox.LostFocus += (s, e) => updateVisibility();
    textBox.TextChanged += (s, e) => updateVisibility();

    gridHost.Children.Add(tbPlaceholder);
    gridHost.Children.Add(textBox);
    return gridHost;
}

private Grid CreateAssistantColumnGrid(bool hasThirdCol = true, double thirdColWidth = 140)
{
    var grid = new Grid();
    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0) });
    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
    if (hasThirdCol)
    {
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(thirdColWidth) });
    }
    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
    return grid;
}

private Border CreateAssistantFlatEnTextBox(string text, bool isItalicEmpty = false, FontWeight? fontWeight = null)
{
    bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;
    bool isEmpty = isItalicEmpty && string.IsNullOrEmpty(text);
    var enBorder = new Border
    {
        Background = Brushes.Transparent,
        BorderBrush = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#cbd5e1")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155")),
        BorderThickness = new Thickness(0, 0, 0, 1),
        CornerRadius = new CornerRadius(2),
        Padding = new Thickness(4, 2, 4, 2),
        VerticalAlignment = VerticalAlignment.Stretch,
        Margin = new Thickness(6, 0, 6, 0)
    };
    var tb = new TextBox
    {
        Text = isEmpty ? "(trống)" : (text ?? ""),
        Foreground = isEmpty
            ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#94a3b8" : "#64748b"))
            : (isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0f172a")) : Brushes.White),
        FontStyle = isEmpty ? FontStyles.Italic : FontStyles.Normal,
        FontSize = GetSelectedAssistantFontSize(),
        FontFamily = GetSelectedAssistantFontFamily(),
        FontWeight = fontWeight ?? FontWeights.Medium,
        TextWrapping = TextWrapping.Wrap,
        VerticalAlignment = VerticalAlignment.Center,
        IsReadOnly = true,
        IsReadOnlyCaretVisible = false,
        IsInactiveSelectionHighlightEnabled = false,
        Cursor = Cursors.IBeam,
        Background = Brushes.Transparent,
        BorderThickness = new Thickness(0),
        Padding = new Thickness(0)
    };
    Typography.SetStandardLigatures(tb, false);
    Typography.SetContextualAlternates(tb, false);
    enBorder.Child = tb;
    AttachEnglishAreaContextMenu(enBorder, () => text ?? "");
    return enBorder;
}

private Border CreateAssistantFlatViInput(
    string initialText,
    string placeholder,
    Border rowBorder,
    out TextBox txtViOut,
    bool acceptsReturn = false,
    FontWeight? fontWeight = null,
    bool wrapWithPlaceholder = true)
{
    bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;
    var viBoxBorder = new Border
    {
        Background = Brushes.Transparent,
        BorderBrush = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#cbd5e1")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155")),
        BorderThickness = new Thickness(0, 0, 0, 1),
        CornerRadius = new CornerRadius(2),
        Padding = new Thickness(4, 2, 4, 2),
        VerticalAlignment = VerticalAlignment.Stretch,
        Margin = new Thickness(6, 0, 6, 0)
    };

    var txtVi = new TextBox
    {
        Text = initialText ?? "",
        Background = Brushes.Transparent,
        Foreground = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0f172a")) : Brushes.White,
        CaretBrush = isLight ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0284c7")) : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#007acc")),
        BorderThickness = new Thickness(0),
        FontSize = GetSelectedAssistantFontSize(),
        FontFamily = GetSelectedAssistantFontFamily(),
        FontWeight = fontWeight ?? FontWeights.Medium,
        TextWrapping = TextWrapping.Wrap,
        AcceptsReturn = acceptsReturn,
        VerticalAlignment = VerticalAlignment.Center,
        Padding = new Thickness(0)
    };
    Typography.SetStandardLigatures(txtVi, false);
    Typography.SetContextualAlternates(txtVi, false);

    AttachAssistantInputFocusAnimation(txtVi, viBoxBorder, rowBorder, isLight);

    if (wrapWithPlaceholder)
    {
        viBoxBorder.Child = CreatePlaceholderTextBoxHost(txtVi, placeholder);
    }
    txtViOut = txtVi;
    return viBoxBorder;
}

private static void FadeBorderBrushColor(Border target, DependencyProperty brushProp, Color fromColor, Color toColor, int durationMs)
{
    if (target == null) return;
    var brush = target.GetValue(brushProp) as SolidColorBrush;
    Color startColor = (brush != null && brush.Color.A > 0) ? brush.Color : fromColor;
    if (brush == null || brush.IsFrozen)
    {
        brush = new SolidColorBrush(startColor);
        target.SetValue(brushProp, brush);
    }
    var anim = new System.Windows.Media.Animation.ColorAnimation
    {
        From = startColor,
        To = toColor,
        Duration = TimeSpan.FromMilliseconds(durationMs),
        EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
    };
    brush.BeginAnimation(SolidColorBrush.ColorProperty, anim);
}

private void AttachAssistantInputFocusAnimation(
    TextBox txtVi,
    Border viBoxBorder,
    Border rowBorder = null,
    bool isLight = false,
    Thickness? normalBorderThickness = null,
    Thickness? focusBorderThickness = null,
    Color? normalBorderColor = null,
    Color? normalBgColor = null,
    Color? focusBorderColor = null,
    Color? focusBgColor = null,
    Color? normalRowBgColor = null,
    Color? focusRowBgColor = null)
{
    if (txtVi == null || viBoxBorder == null) return;
    GlobalInputFocusFadeHelper.SetHasCustomFocusFade(viBoxBorder, true);
    GlobalInputFocusFadeHelper.SetHasCustomFocusFade(txtVi, true);

    Thickness normThick = normalBorderThickness ?? new Thickness(0, 0, 0, 1);
    Thickness focThick = focusBorderThickness ?? new Thickness(1);
    Thickness normPad = viBoxBorder.Padding;
    Thickness focPad = new Thickness(
        Math.Max(0, normPad.Left - (focThick.Left - normThick.Left)),
        Math.Max(0, normPad.Top - (focThick.Top - normThick.Top)),
        Math.Max(0, normPad.Right - (focThick.Right - normThick.Right)),
        Math.Max(0, normPad.Bottom - (focThick.Bottom - normThick.Bottom)));

    Color normBorderCol = normalBorderColor ?? (Color)ColorConverter.ConvertFromString(isLight ? "#cbd5e1" : "#334155");
    Color focBorderCol = focusBorderColor ?? (Color)ColorConverter.ConvertFromString(isLight ? "#0284c7" : "#38bdf8");
    Color focBgCol = focusBgColor ?? (Color)ColorConverter.ConvertFromString(isLight ? "#f0f9ff" : "#182234");
    Color normBgCol = normalBgColor ?? Color.FromArgb(0, focBgCol.R, focBgCol.G, focBgCol.B);
    Color focRowCol = focusRowBgColor ?? (Color)ColorConverter.ConvertFromString(isLight ? "#f8fafc" : "#1d2230");
    Color normRowCol = normalRowBgColor ?? Color.FromArgb(0, focRowCol.R, focRowCol.G, focRowCol.B);

    viBoxBorder.MouseLeftButtonDown += (s, ev) =>
    {
        if (!txtVi.IsKeyboardFocused) txtVi.Focus();
    };

    txtVi.GotFocus += (s, ev) =>
    {
        viBoxBorder.BorderThickness = focThick;
        viBoxBorder.Padding = focPad;
        FadeBorderBrushColor(viBoxBorder, Border.BorderBrushProperty, normBorderCol, focBorderCol, 200);
        FadeBorderBrushColor(viBoxBorder, Border.BackgroundProperty, normBgCol, focBgCol, 200);
        if (rowBorder != null)
        {
            FadeBorderBrushColor(rowBorder, Border.BackgroundProperty, normRowCol, focRowCol, 200);
        }
    };

    txtVi.LostFocus += (s, ev) =>
    {
        viBoxBorder.BorderThickness = normThick;
        viBoxBorder.Padding = normPad;
        FadeBorderBrushColor(viBoxBorder, Border.BorderBrushProperty, focBorderCol, normBorderCol, 180);
        FadeBorderBrushColor(viBoxBorder, Border.BackgroundProperty, focBgCol, normBgCol, 180);
        if (rowBorder != null)
        {
            FadeBorderBrushColor(rowBorder, Border.BackgroundProperty, focRowCol, normRowCol, 180);
        }
    };
}

private void ChkAutoFilterUntranslated_Click(object sender, RoutedEventArgs e)
{
    bool onlyUntranslated = ChkAutoFilterUntranslated != null && ChkAutoFilterUntranslated.IsChecked == true;
    ApplyAutoFilter(onlyUntranslated);
    ApplyWikilinkFilter(onlyUntranslated);
    ApplyTemplateFilter(onlyUntranslated);
}

private class LookupStepToken
{
    public string Stage;
    public bool HasMatch;
    public Action ApplyUi;
}

private CancellationTokenSource _tierAutoLookupCts = null;

private void SetTierAutoLookupButtonState(string mode)
{
    if (BtnTierAutoLookupAll == null || TxtTierAutoLookupAll == null) return;
    if (mode == "running")
    {
        BtnTierAutoLookupAll.IsEnabled = true;
        BtnTierAutoLookupAll.Opacity = 1.0;
        BtnTierAutoLookupAll.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#dc2626"));
        BtnTierAutoLookupAll.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#ef4444"));
        TxtTierAutoLookupAll.Text = "Hủy";
        TxtTierAutoLookupAll.Foreground = Brushes.White;
        if (PathTierAutoLookupAll != null)
        {
            PathTierAutoLookupAll.Data = Geometry.Parse("M19 6.41L17.59 5 12 10.59 6.41 5 5 6.41 10.59 12 5 17.59 6.41 19 12 13.41 17.59 19 19 17.59 13.41 12z");
            PathTierAutoLookupAll.Fill = Brushes.White;
        }
    }
    else
    {
        BtnTierAutoLookupAll.IsEnabled = mode != "completed";
        BtnTierAutoLookupAll.Opacity = mode == "completed" ? 0.45 : 1.0;
        BtnTierAutoLookupAll.SetResourceReference(Button.BackgroundProperty, "BtnRevertBgBrush");
        BtnTierAutoLookupAll.SetResourceReference(Button.BorderBrushProperty, "BtnRevertBorderBrush");
        TxtTierAutoLookupAll.Text = "Tra cứu";
        TxtTierAutoLookupAll.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        if (PathTierAutoLookupAll != null)
        {
            PathTierAutoLookupAll.Data = Geometry.Parse("M9.5 3A6.5 6.5 0 0 1 16 9.5c0 1.61-.59 3.09-1.57 4.23l.28.27h.79l5 5-1.5 1.5-5-5v-.79l-.27-.28A6.5 6.5 0 1 1 9.5 3m0 2C7 5 5 7 5 9.5S7 14 9.5 14 14 12 14 9.5 12 5 9.5 5z");
            PathTierAutoLookupAll.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#38bdf8"));
        }
    }
}

private async Task HandleAutoLookupCancelledAsync()
{
    _isAutoLookupRunning = false;
    _hasRunAssistantAutoLookup = false;
    _lookupTotalSteps = 0;
    _lookupBaseStep = 0;

    // Không hiện phân loại, đóng dòng, đảo tiến trình về 0
    ShowAssistantAutoPendingState();
    string normalSummary = TxtAutoProgressSummary != null ? TxtAutoProgressSummary.Text : "";
    SetAutoProgressBarValue(0, animate: false);
    if (TxtAutoProgressPercent != null) TxtAutoProgressPercent.Text = "0%";
    if (TxtAutoProgressSummary != null) TxtAutoProgressSummary.Text = "✕ Đã hủy tra cứu";
    SetTierAutoLookupButtonState("idle");

    await Task.Delay(1800);
    if (!_isAutoLookupRunning && !_hasRunAssistantAutoLookup && TxtAutoProgressSummary != null && TxtAutoProgressSummary.Text == "✕ Đã hủy tra cứu")
    {
        TxtAutoProgressSummary.Text = normalSummary;
    }
}

private async void BtnTierAutoLookupAll_Click(object sender, RoutedEventArgs e)
{
    if (_currentAssistantTab == "auto")
    {
        // Nếu đang tra cứu thì bấm nút sẽ thực hiện HỦY
        if (_isAutoLookupRunning)
        {
            if (_tierAutoLookupCts != null && !_tierAutoLookupCts.IsCancellationRequested)
            {
                _tierAutoLookupCts.Cancel();
            }
            if (BtnTierAutoLookupAll != null) BtnTierAutoLookupAll.IsEnabled = false;
            return;
        }

        _tierAutoLookupCts = new CancellationTokenSource();
        var cancelToken = _tierAutoLookupCts.Token;
        bool completed100 = false;

        _hasRunAssistantAutoLookup = true;
        _isAutoLookupRunning = true;
        SetTierAutoLookupButtonState("running");
        if (TxtAutoProgressSummary != null) TxtAutoProgressSummary.Text = "⏳ Đang chuẩn bị dữ liệu tra cứu...";
        await Task.Yield();

        // 1. Tạm ẩn các nhóm Cần nhập tay & Đã khớp trong khi đang tra cứu (xong 100% mới hiện)
        if (GroupWikilinkNeedInput != null) GroupWikilinkNeedInput.Visibility = Visibility.Collapsed;
        if (GroupWikilinkMatched != null) GroupWikilinkMatched.Visibility = Visibility.Collapsed;
        if (GroupInfoboxNeedInput != null) GroupInfoboxNeedInput.Visibility = Visibility.Collapsed;
        if (GroupInfoboxMatched != null) GroupInfoboxMatched.Visibility = Visibility.Collapsed;
        if (GroupTemplateNeedInput != null) GroupTemplateNeedInput.Visibility = Visibility.Collapsed;
        if (GroupTemplateMatched != null) GroupTemplateMatched.Visibility = Visibility.Collapsed;
        if (GroupAutoNeedInput != null) GroupAutoNeedInput.Visibility = Visibility.Collapsed;
        if (GroupAutoMatched != null) GroupAutoMatched.Visibility = Visibility.Collapsed;

        // 2. Tạm đóng các Expander để không bung toang khi chưa xong
        if (ExpanderSectionWikilink != null) ExpanderSectionWikilink.IsExpanded = false;
        if (ExpanderSectionInfobox != null) ExpanderSectionInfobox.IsExpanded = false;
        if (ExpanderSectionTemplate != null) ExpanderSectionTemplate.IsExpanded = false;
        if (ExpanderSectionAutoTerms != null) ExpanderSectionAutoTerms.IsExpanded = false;

        try
        {
            // BƯỚC 1: NẠP DỮ LIỆU (NẾU CHƯA ĐƯỢC NẠP SẴN TỪ LÚC MỞ TAB)
            string curWorkingText = (TxtEditorContent != null && !string.IsNullOrWhiteSpace(TxtEditorContent.Text))
                ? TxtEditorContent.Text
                : (GetAssistantWorkingText() ?? "");

            while (_isPreloadingAutoCards && !cancelToken.IsCancellationRequested)
            {
                await Task.Delay(15);
            }
            if (cancelToken.IsCancellationRequested) { await HandleAutoLookupCancelledAsync(); return; }

            SetAutoProgressBarValue(0, animate: false);
            if (TxtAutoProgressPercent != null) TxtAutoProgressPercent.Text = "0%";

            if (_preloadedAutoWorkingText != curWorkingText)
            {
                if (TxtAutoProgressSummary != null) TxtAutoProgressSummary.Text = "⏳ Đang chuẩn bị dữ liệu tra cứu";
                await Task.Yield();

                await LoadAssistantWikilinksAsync();
                if (cancelToken.IsCancellationRequested) { await HandleAutoLookupCancelledAsync(); return; }
                await Task.Yield();
                await LoadAssistantInfoboxAsync();
                if (cancelToken.IsCancellationRequested) { await HandleAutoLookupCancelledAsync(); return; }
                await Task.Yield();
                await LoadAssistantTemplateAsync();
                if (cancelToken.IsCancellationRequested) { await HandleAutoLookupCancelledAsync(); return; }
                await LoadAssistantAutoAsync();
                if (cancelToken.IsCancellationRequested) { await HandleAutoLookupCancelledAsync(); return; }

                _preloadedAutoWorkingText = curWorkingText;
            }

            SyncWikilinksToTemplateBoxes();
            UpdateAutoProgressState();
            UpdateWikilinkProgressState();

            // Đảm bảo các nhóm vẫn tạm ẩn trong lúc đang tra cứu
            if (GroupWikilinkNeedInput != null) GroupWikilinkNeedInput.Visibility = Visibility.Collapsed;
            if (GroupWikilinkMatched != null) GroupWikilinkMatched.Visibility = Visibility.Collapsed;
            if (GroupInfoboxNeedInput != null) GroupInfoboxNeedInput.Visibility = Visibility.Collapsed;
            if (GroupInfoboxMatched != null) GroupInfoboxMatched.Visibility = Visibility.Collapsed;
            if (GroupTemplateNeedInput != null) GroupTemplateNeedInput.Visibility = Visibility.Collapsed;
            if (GroupTemplateMatched != null) GroupTemplateMatched.Visibility = Visibility.Collapsed;
            if (GroupAutoNeedInput != null) GroupAutoNeedInput.Visibility = Visibility.Collapsed;
            if (GroupAutoMatched != null) GroupAutoMatched.Visibility = Visibility.Collapsed;

            // BƯỚC 2: THU THẬP TẤT CẢ PHẦN TỬ CẦN TRA CỨU
            // 1. Wikilinks
            var wikiCandidates = new List<Tuple<Border, string, string, TextBox, TextBox>>();
            if (StackWikilinkNeedInput != null)
            {
                foreach (UIElement elem in StackWikilinkNeedInput.Children)
                {
                    var border = elem as Border;
                    if (border == null) continue;
                    var tuple = border.Tag as Tuple<string, string, string>;
                    if (tuple == null) continue;
                    string target = tuple.Item2;
                    string label = tuple.Item3;
                    TextBox tbTarget = null;
                    TextBox tbLabel = null;
                    var grid = border.Child as Grid;
                    if (grid != null)
                    {
                        foreach (UIElement e1 in grid.Children)
                        {
                            var sp = e1 as StackPanel;
                            if (Grid.GetColumn(e1) == 3 && sp != null)
                            {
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
                                                if (tb.Tag as string == "wikilink_target") tbTarget = tb;
                                                else if (tb.Tag as string == "wikilink_label") tbLabel = tb;
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                    wikiCandidates.Add(Tuple.Create(border, target, label, tbTarget, tbLabel));
                }
            }

            // 2. Infobox
            var infoCandidates = new List<AssistantInfoboxCardData>();
            if (StackInfoboxNeedInput != null)
            {
                foreach (UIElement elem in StackInfoboxNeedInput.Children)
                {
                    var border = elem as Border;
                    if (border != null)
                    {
                        var cardData = border.Tag as AssistantInfoboxCardData;
                        if (cardData != null && cardData.ViBox != null && !string.IsNullOrWhiteSpace(cardData.EnVal))
                        {
                            infoCandidates.Add(cardData);
                        }
                    }
                }
            }

            // 3. Templates (Bản mẫu) - gom theo từng thẻ để mỗi thẻ = 1 bước tiến độ
            var tplCardCandidates = new List<Tuple<Border, AssistantTemplateRowData, List<Tuple<AssistantTemplateSubItem, AssistantTemplateVarItem, TextBox, string>>>>();
            if (StackTemplateNeedInput != null)
            {
                foreach (UIElement elem in StackTemplateNeedInput.Children)
                {
                    var card = elem as Border;
                    if (card == null) continue;
                    var rowData = card.Tag as AssistantTemplateRowData;
                    if (rowData == null) continue;
                    var varTargets = new List<Tuple<AssistantTemplateSubItem, AssistantTemplateVarItem, TextBox, string>>();
                    if (rowData.Variables != null && rowData.Variables.Count > 0)
                    {
                        foreach (var v in rowData.Variables)
                        {
                            if (v.SubItems != null && v.SubItems.Count > 0)
                            {
                                foreach (var sub in v.SubItems)
                                {
                                    if (sub != null && sub.ValueBox != null && !string.IsNullOrWhiteSpace(sub.ItemName))
                                    {
                                        varTargets.Add(Tuple.Create(sub, v, sub.ValueBox, sub.ItemName.Trim()));
                                    }
                                }
                            }
                            else if (v != null && v.ValueBox != null && !string.IsNullOrWhiteSpace(v.LookupTerm))
                            {
                                varTargets.Add(Tuple.Create((AssistantTemplateSubItem)null, v, v.ValueBox, v.LookupTerm.Trim()));
                            }
                        }
                    }
                    else if (rowData.SingleNameBox != null && !string.IsNullOrWhiteSpace(rowData.TemplateName))
                    {
                        varTargets.Add(Tuple.Create((AssistantTemplateSubItem)null, (AssistantTemplateVarItem)null, rowData.SingleNameBox, rowData.TemplateName.Trim()));
                    }
                    if (varTargets.Count > 0)
                    {
                        tplCardCandidates.Add(Tuple.Create(card, rowData, varTargets));
                    }
                }
            }

            // 4. Mẫu văn bản (Auto dialogue & headers)
            var autoCandidates = new List<AssistantAutoRowItem>();
            if (StackAutoNeedInput != null)
            {
                foreach (UIElement elem in StackAutoNeedInput.Children)
                {
                    var border = elem as Border;
                    if (border != null)
                    {
                        var meta = border.Tag as AssistantAutoRowMeta;
                        if (meta != null && meta.ViBox != null)
                        {
                            bool isHeader = meta.MatchedRule != null && (meta.MatchedRule.Id == "rule_header" || (meta.MatchedRule.RuleType == "Regex" && meta.ExtractedContent.StartsWith("==")));
                            bool isTableCell = meta.MatchedRule != null && meta.MatchedRule.RuleType == "TableCell";
                            autoCandidates.Add(new AssistantAutoRowItem
                            {
                                Border = border,
                                CheckBox = meta.CheckBox,
                                ViBox = meta.ViBox,
                                ViContainer = meta.ViContainer,
                                LineNum = meta.LineNum,
                                LineText = meta.ExtractedContent,
                                IsHeader = isHeader,
                                IsDialogue = !isHeader && !isTableCell,
                                IsStory = false,
                                IsTableCell = isTableCell
                            });
                        }
                    }
                }
            }

            int alreadyMatchedWiki = StackWikilinkMatched != null ? StackWikilinkMatched.Children.Count : 0;
            int alreadyMatchedInfo = StackInfoboxMatched != null ? StackInfoboxMatched.Children.Count : 0;
            int alreadyMatchedTpl = StackTemplateMatched != null ? StackTemplateMatched.Children.Count : 0;
            int alreadyMatchedAuto = StackAutoMatched != null ? StackAutoMatched.Children.Count : 0;
            int baseMatched = alreadyMatchedWiki + alreadyMatchedInfo + alreadyMatchedTpl + alreadyMatchedAuto;

            int totalOverall = baseMatched + wikiCandidates.Count + infoCandidates.Count + tplCardCandidates.Count + autoCandidates.Count;
            int totalSteps = totalOverall;

            _lookupTotalSteps = totalOverall;
            _lookupTotalMatched = 0;

            if (totalOverall == 0)
            {
                UpdateLookupRunningProgress(100, 100, "Hoàn tất", 0);
                ShowNotification("Bài viết không có mục nào cần tra cứu.", "Tra Cứu Tự Động", NotificationType.Info);
                return;
            }

            string firstStage = (alreadyMatchedWiki + wikiCandidates.Count) > 0 ? "Wikilink"
                              : (alreadyMatchedInfo + infoCandidates.Count) > 0 ? "Infobox"
                              : (alreadyMatchedTpl + tplCardCandidates.Count) > 0 ? "Bản mẫu"
                              : "Mẫu văn bản";
            UpdateLookupRunningProgress(0, Math.Max(1, totalOverall), firstStage, 0);
            await Task.Delay(10);

            // =========================================================================
            // KIẾN TRÚC 2 LUỒNG (PRODUCER - CONSUMER PIPELINE):
            // - Luồng 1 (Producer Worker): Chạy ngầm trong Task.Run, quét CSDL tốc độ tối đa không chạm UI
            // - Luồng 2 (Consumer Listener): Chạy trên UI thread với await Task.Delay(12) mượt 60 FPS,
            //   lắng nghe hàng đợi update và live-update thanh tiến độ cùng từng dòng dữ liệu.
            // =========================================================================
            var updateQueue = new System.Collections.Concurrent.ConcurrentQueue<LookupStepToken>();
            bool workerFinished = false;
            string currentGame = GetSelectedGameId();

            // KHỞI CHẠY LUỒNG 1: WORKER TRA CỨU NGẦM TỐC ĐỘ CAO
            var bgWorkerTask = Task.Run(() =>
            {
                try
                {
                    // =========================================================================
                    // TỐI ƯU SIÊU TỐC (BULK PRE-LOOKUP):
                    // Gom toàn bộ thuật ngữ từ Wikilink, Infobox, Bản mẫu để tra CSDL 1 lần duy nhất
                    // =========================================================================
                    var allUniqueTerms = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    var delimiters = new[] { ';', ',', '\n', '\r', '|', '/', '•' };

                    // 1. Thu thập từ Wikilinks (tách cả phần trước & sau dấu # nếu có)
                    Action<string> addTermWithAnchor = (s) =>
                    {
                        if (string.IsNullOrWhiteSpace(s)) return;
                        string st = s.Trim();
                        allUniqueTerms.Add(st);
                        int hashIdx = st.IndexOf('#');
                        if (hashIdx >= 0)
                        {
                            string p1 = st.Substring(0, hashIdx).Trim();
                            string p2 = st.Substring(hashIdx + 1).Trim();
                            if (!string.IsNullOrEmpty(p1)) allUniqueTerms.Add(p1);
                            if (!string.IsNullOrEmpty(p2)) allUniqueTerms.Add(p2);
                        }
                    };
                    foreach (var w in wikiCandidates)
                    {
                        addTermWithAnchor(w.Item2);
                        addTermWithAnchor(w.Item3);
                    }

                    // 2. Thu thập từ Infobox (cả nguyên chuỗi lẫn các từ con ngăn bởi ;, ,, |)
                    foreach (var itm in infoCandidates)
                    {
                        string raw = (itm.EnVal ?? "").Trim();
                        if (!string.IsNullOrEmpty(raw))
                        {
                            allUniqueTerms.Add(raw);
                            string clean = StripWikilinksForSearch(raw);
                            if (!string.IsNullOrEmpty(clean))
                            {
                                allUniqueTerms.Add(clean);
                                string singleItem, singleSfx;
                                ParseTemplateSubItem(clean, out singleItem, out singleSfx);
                                if (!string.IsNullOrEmpty(singleItem)) allUniqueTerms.Add(singleItem);
                            }
                            if (clean.IndexOfAny(delimiters) >= 0)
                            {
                                var parts = clean.Split(delimiters, StringSplitOptions.RemoveEmptyEntries);
                                foreach (var p in parts)
                                {
                                    string pTrim = p.Trim();
                                    if (!string.IsNullOrEmpty(pTrim))
                                    {
                                        allUniqueTerms.Add(pTrim);
                                        string subItem, subSfx;
                                        ParseTemplateSubItem(pTrim, out subItem, out subSfx);
                                        if (!string.IsNullOrEmpty(subItem)) allUniqueTerms.Add(subItem);
                                    }
                                }
                            }
                        }
                    }

                    // 3. Thu thập từ Templates
                    foreach (var tc in tplCardCandidates)
                    {
                        foreach (var t in tc.Item3)
                        {
                            string term = (t.Item4 ?? "").Trim();
                            if (!string.IsNullOrEmpty(term))
                            {
                                allUniqueTerms.Add(term);
                                if (term.IndexOf("{{Color|", StringComparison.OrdinalIgnoreCase) >= 0 && term.IndexOf("nobold=1", StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    string altColor1 = Regex.Replace(term, @"\{\{Color\|([^|{}]+)\|([^|{}]+)\|(nobold=1)\}\}", "{{Color|$1|$3|$2}}", RegexOptions.IgnoreCase);
                                    if (altColor1 != term) allUniqueTerms.Add(altColor1);
                                    string altColor2 = Regex.Replace(term, @"\{\{Color\|([^|{}]+)\|(nobold=1)\|([^|{}]+)\}\}", "{{Color|$1|$3|$2}}", RegexOptions.IgnoreCase);
                                    if (altColor2 != term) allUniqueTerms.Add(altColor2);
                                }
                                string clean = StripWikilinksForSearch(term);
                                if (!string.IsNullOrEmpty(clean)) allUniqueTerms.Add(clean);
                                string brNormalized = Regex.Replace(clean ?? "", @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
                                if (brNormalized.IndexOfAny(delimiters) >= 0)
                                {
                                    var parts = brNormalized.Split(delimiters, StringSplitOptions.RemoveEmptyEntries);
                                    foreach (var p in parts)
                                    {
                                        string pTrim = p.Trim();
                                        if (!string.IsNullOrEmpty(pTrim)) allUniqueTerms.Add(pTrim);
                                    }
                                }
                            }
                        }
                    }

                    // 4. Thu thập từ Ô bảng trong Tab Tự động
                    foreach (var ac in autoCandidates)
                    {
                        if (!ac.IsTableCell) continue;
                        string raw = (ac.LineText ?? "").Trim();
                        if (!string.IsNullOrEmpty(raw)) allUniqueTerms.Add(raw);
                    }

                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (_isAutoLookupRunning && TxtAutoProgressSummary != null)
                        {
                            TxtAutoProgressSummary.Text = string.Format("⏳ Đang nạp nhanh {0} thuật ngữ từ CSDL...", allUniqueTerms.Count);
                        }
                    }));

                    // Tra cứu hàng loạt 1 lần duy nhất trong CSDL
                    var termCache = GetBulkTranslationsWithPriority(allUniqueTerms.ToList());
                    if (termCache == null) termCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                    // Helper tra cứu có cache bộ nhớ siêu tốc (0 ms)
                    Func<string, string> lookupCachedTerm = null;
                    lookupCachedTerm = (term) =>
                    {
                        if (string.IsNullOrWhiteSpace(term)) return "";
                        string tTrim = term.Trim();
                        string val;
                        if (termCache.TryGetValue(tTrim, out val) && !string.IsNullOrEmpty(val)) return val;
                        if (tTrim.IndexOf("{{Color|", StringComparison.OrdinalIgnoreCase) >= 0 && tTrim.IndexOf("nobold=1", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            string alt1 = Regex.Replace(tTrim, @"\{\{Color\|([^|{}]+)\|([^|{}]+)\|(nobold=1)\}\}", "{{Color|$1|$3|$2}}", RegexOptions.IgnoreCase);
                            if (alt1 != tTrim && termCache.TryGetValue(alt1, out val) && !string.IsNullOrEmpty(val)) return val;
                            string alt2 = Regex.Replace(tTrim, @"\{\{Color\|([^|{}]+)\|(nobold=1)\|([^|{}]+)\}\}", "{{Color|$1|$3|$2}}", RegexOptions.IgnoreCase);
                            if (alt2 != tTrim && termCache.TryGetValue(alt2, out val) && !string.IsNullOrEmpty(val)) return val;
                        }
                        string clean = StripWikilinksForSearch(tTrim);
                        if (termCache.TryGetValue(clean, out val) && !string.IsNullOrEmpty(val)) return val;

                        int hashIdx = tTrim.IndexOf('#');
                        if (hashIdx >= 0)
                        {
                            string pagePart = tTrim.Substring(0, hashIdx).Trim();
                            string anchorPart = tTrim.Substring(hashIdx + 1).Trim();
                            string viPage = !string.IsNullOrEmpty(pagePart) ? lookupCachedTerm(pagePart) : "";
                            string viAnchor = !string.IsNullOrEmpty(anchorPart) ? lookupCachedTerm(anchorPart) : "";
                            bool okPage = string.IsNullOrEmpty(pagePart) || !string.IsNullOrEmpty(viPage);
                            bool okAnchor = string.IsNullOrEmpty(anchorPart) || !string.IsNullOrEmpty(viAnchor);
                            string combined = (okPage && okAnchor)
                                ? ((string.IsNullOrEmpty(pagePart) ? "" : viPage) + "#" + (string.IsNullOrEmpty(anchorPart) ? "" : viAnchor))
                                : "";
                            termCache[tTrim] = combined;
                            return combined;
                        }

                        // Tránh truy vấn SQLite lặp lại từng từ nếu từ đó đã được GetBulkTranslationsWithPriority quét ở trên
                        string found = allUniqueTerms.Contains(tTrim) ? "" : LookupTermWithPriority(tTrim);
                        termCache[tTrim] = found ?? "";
                        return found ?? "";
                    };

                    // Helper phân giải thông minh cho Infobox / Bản mẫu hoàn toàn trong bộ nhớ
                    Func<string, string> lookupSmartCached = (raw) =>
                    {
                        if (string.IsNullOrWhiteSpace(raw)) return "";

                        var mLinks = Regex.Matches(raw, @"\[\[([\s\S]*?)\]\]");
                        if (mLinks.Count > 0)
                        {
                            string transStr = raw;
                            bool allTranslated = true;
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
                                string viTarget = "";
                                if (_assistantWikilinkMap != null) _assistantWikilinkMap.TryGetValue(target, out viTarget);
                                if (string.IsNullOrWhiteSpace(viTarget)) viTarget = lookupCachedTerm(target);

                                if (string.IsNullOrWhiteSpace(viTarget)) allTranslated = false;
                                if (string.IsNullOrEmpty(viTarget)) viTarget = target;

                                string newLink = string.Format("[[{0}]]", viTarget);
                                transStr = transStr.Replace(m.Value, newLink);
                            }
                            string outsideText = Regex.Replace(raw, @"\[\[[\s\S]*?\]\]", "").Trim();
                            if (!Regex.IsMatch(outsideText, @"[A-Za-z]") && (transStr != raw || allTranslated)) return transStr;
                        }

                        string clean = StripWikilinksForSearch(raw.Trim());
                        string singleMatch = lookupCachedTerm(clean);
                        if (!string.IsNullOrEmpty(singleMatch)) return singleMatch;

                        string brMatchClean = Regex.Replace(clean, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
                        if (brMatchClean != clean)
                        {
                            string brSingle = lookupCachedTerm(brMatchClean);
                            if (!string.IsNullOrEmpty(brSingle)) return brSingle.Replace("\r\n", "<br />").Replace("\n", "<br />");

                            var brParts = Regex.Split(clean, @"<br\s*/?>", RegexOptions.IgnoreCase);
                            if (brParts.Length > 1)
                            {
                                var transParts = new List<string>();
                                bool allBrMatched = true;
                                foreach (var bp in brParts)
                                {
                                    string bpTrim = bp.Trim();
                                    if (string.IsNullOrEmpty(bpTrim)) { transParts.Add(""); continue; }
                                    string bpTrans = lookupCachedTerm(bpTrim);
                                    if (string.IsNullOrEmpty(bpTrans)) { allBrMatched = false; break; }
                                    transParts.Add(bpTrans);
                                }
                                if (allBrMatched && transParts.Count > 0) return string.Join("<br />", transParts.ToArray());
                            }
                        }

                        string singleName, singleSuffix;
                        ParseTemplateSubItem(clean, out singleName, out singleSuffix);
                        if (!string.IsNullOrEmpty(singleSuffix) && !string.IsNullOrEmpty(singleName))
                        {
                            string baseMatch = lookupCachedTerm(singleName);
                            if (!string.IsNullOrEmpty(baseMatch) && !baseMatch.Equals(singleName, StringComparison.OrdinalIgnoreCase))
                                return baseMatch + singleSuffix;
                        }

                        if (clean.IndexOfAny(delimiters) >= 0)
                        {
                            var parts = clean.Split(delimiters, StringSplitOptions.RemoveEmptyEntries);
                            string replaced = clean;
                            bool hasRepl = false;
                            foreach (var p in parts)
                            {
                                string cp = p.Trim();
                                if (string.IsNullOrEmpty(cp)) continue;
                                string subTrans = lookupCachedTerm(cp);
                                string targetRepl = subTrans;
                                if (string.IsNullOrEmpty(targetRepl))
                                {
                                    string itemName, itemSuffix;
                                    ParseTemplateSubItem(cp, out itemName, out itemSuffix);
                                    if (!string.IsNullOrEmpty(itemName) && !string.IsNullOrEmpty(itemSuffix))
                                    {
                                        string baseTrans = lookupCachedTerm(itemName);
                                        if (!string.IsNullOrEmpty(baseTrans) && !baseTrans.Equals(itemName, StringComparison.OrdinalIgnoreCase))
                                        {
                                            targetRepl = baseTrans + itemSuffix;
                                        }
                                    }
                                }
                                if (!string.IsNullOrEmpty(targetRepl) && !targetRepl.Equals(cp, StringComparison.OrdinalIgnoreCase))
                                {
                                    replaced = Regex.Replace(replaced, @"(?<!\w)" + Regex.Escape(cp) + @"(?!\w)", targetRepl, RegexOptions.IgnoreCase);
                                    hasRepl = true;
                                }
                            }
                            if (hasRepl) return replaced;
                        }

                        return "";
                    };

                    // 1. Wikilinks (bao gồm các mục đã khớp sẵn để tiến độ chạy tuần tự từ 0%)
                    for (int m = 0; m < alreadyMatchedWiki; m++)
                    {
                        if (cancelToken.IsCancellationRequested) break;
                        updateQueue.Enqueue(new LookupStepToken { Stage = "Wikilink", HasMatch = true, ApplyUi = null });
                    }
                    foreach (var item in wikiCandidates)
                    {
                        if (cancelToken.IsCancellationRequested) break;
                        string target = item.Item2;
                        string label = item.Item3;
                        var border = item.Item1;
                        var tbTarget = item.Item4;
                        var tbLabel = item.Item5;

                        string tFound = lookupCachedTerm(target);
                        bool isFullyMatched = !string.IsNullOrEmpty(tFound);

                        updateQueue.Enqueue(new LookupStepToken
                        {
                            Stage = "Wikilink",
                            HasMatch = isFullyMatched,
                            ApplyUi = () =>
                            {
                                if (!string.IsNullOrEmpty(tFound))
                                {
                                    _assistantWikilinkMap[target] = tFound;
                                    if (tbTarget != null) tbTarget.Text = tFound;
                                }
                                // Chỉ chuyển sang Đã khớp CSDL khi khớp hoàn chỉnh 100%. Nếu 50/50 thì giữ ở Cần nhập tay.
                                if (isFullyMatched)
                                {
                                    if (StackWikilinkNeedInput != null && StackWikilinkMatched != null && StackWikilinkNeedInput.Children.Contains(border))
                                    {
                                        StackWikilinkNeedInput.Children.Remove(border);
                                        StackWikilinkMatched.Children.Add(border);
                                    }
                                }
                            }
                        });
                    }

                    // 2. Infobox (bao gồm các mục đã khớp sẵn)
                    for (int m = 0; m < alreadyMatchedInfo; m++)
                    {
                        if (cancelToken.IsCancellationRequested) break;
                        updateQueue.Enqueue(new LookupStepToken { Stage = "Infobox", HasMatch = true, ApplyUi = null });
                    }
                    foreach (var itm in infoCandidates)
                    {
                        if (cancelToken.IsCancellationRequested) break;
                        string raw = itm.EnVal.Trim();
                        string res = lookupSmartCached(raw);
                        if (string.IsNullOrEmpty(res)) res = lookupCachedTerm(raw);
                        bool hasMatch = !string.IsNullOrEmpty(res);

                        updateQueue.Enqueue(new LookupStepToken
                        {
                            Stage = "Infobox",
                            HasMatch = hasMatch,
                            ApplyUi = () =>
                            {
                                if (hasMatch)
                                {
                                    string cleanRes, dummyRefs;
                                    Backend.DatabaseService.SplitTrailingRefTags(res, out cleanRes, out dummyRefs);
                                    if (!string.IsNullOrEmpty(cleanRes)) res = cleanRes;
                                    itm.ViBox.Text = res;
                                    string draftKey = string.Format("#{0}_{1}", itm.LineNum, itm.Key);
                                    _assistantInfoboxDrafts[draftKey] = res;
                                    if (StackInfoboxNeedInput != null && StackInfoboxMatched != null && itm.CardBorder != null && StackInfoboxNeedInput.Children.Contains(itm.CardBorder))
                                    {
                                        StackInfoboxNeedInput.Children.Remove(itm.CardBorder);
                                        StackInfoboxMatched.Children.Add(itm.CardBorder);
                                    }
                                }
                            }
                        });
                    }

                    // 3. Templates (Bản mẫu) (Tra cứu từ cache bộ nhớ siêu tốc, mỗi thẻ = 1 bước)
                    for (int m = 0; m < alreadyMatchedTpl; m++)
                    {
                        if (cancelToken.IsCancellationRequested) break;
                        updateQueue.Enqueue(new LookupStepToken { Stage = "Bản mẫu", HasMatch = true, ApplyUi = null });
                    }
                    foreach (var tc in tplCardCandidates)
                    {
                        if (cancelToken.IsCancellationRequested) break;
                        var card = tc.Item1;
                        var rowData = tc.Item2;
                        var varTargets = tc.Item3;
                        var matchedUpdates = new List<Tuple<AssistantTemplateSubItem, AssistantTemplateVarItem, TextBox, string>>();

                        foreach (var itm in varTargets)
                        {
                            string term = itm.Item4;
                            string trans = lookupSmartCached(term);
                            if (string.IsNullOrEmpty(trans)) trans = lookupCachedTerm(term);
                            if (!string.IsNullOrEmpty(trans))
                            {
                                matchedUpdates.Add(Tuple.Create(itm.Item1, itm.Item2, itm.Item3, trans));
                            }
                        }

                        bool anyMatched = matchedUpdates.Count > 0;
                        updateQueue.Enqueue(new LookupStepToken
                        {
                            Stage = "Bản mẫu",
                            HasMatch = anyMatched,
                            ApplyUi = () =>
                            {
                                if (anyMatched)
                                {
                                    foreach (var upd in matchedUpdates)
                                    {
                                        var sub = upd.Item1;
                                        var v = upd.Item2;
                                        var box = upd.Item3;
                                        string trans = upd.Item4;
                                        box.Text = trans;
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

                                    bool allCardBoxesFilled = true;
                                    if (rowData != null && rowData.Variables != null && rowData.Variables.Count > 0)
                                    {
                                        foreach (var vItem in rowData.Variables)
                                        {
                                            if (vItem.SubItems != null && vItem.SubItems.Count > 0)
                                            {
                                                foreach (var sItm in vItem.SubItems)
                                                {
                                                    if (sItm != null && sItm.ValueBox != null && string.IsNullOrWhiteSpace(sItm.ValueBox.Text))
                                                    {
                                                        allCardBoxesFilled = false;
                                                        break;
                                                    }
                                                }
                                            }
                                            else if (vItem != null && vItem.ValueBox != null && string.IsNullOrWhiteSpace(vItem.ValueBox.Text))
                                            {
                                                allCardBoxesFilled = false;
                                                break;
                                            }
                                            if (!allCardBoxesFilled) break;
                                        }
                                    }

                                    // Nếu biến có chữ tiếng Anh nằm ngoài [[...]] (vd: "the [[NPC]]"), giữ thẻ ở Cần nhập tay để kiểm tra lại
                                    if (allCardBoxesFilled && rowData != null && rowData.Variables != null)
                                    {
                                        foreach (var vItem in rowData.Variables)
                                        {
                                            if (vItem.SubItems != null)
                                            {
                                                foreach (var sItm in vItem.SubItems)
                                                {
                                                    if (sItm != null && !string.IsNullOrEmpty(sItm.ItemName) && sItm.ItemName.Contains("[["))
                                                    {
                                                        string outside = Regex.Replace(sItm.ItemName, @"\[\[[\s\S]*?\]\]", "").Trim();
                                                        if (Regex.IsMatch(outside, @"[A-Za-z]") && sItm.ValueBox != null && sItm.ValueBox.Text.IndexOf(outside, StringComparison.OrdinalIgnoreCase) >= 0)
                                                        {
                                                            allCardBoxesFilled = false;
                                                            break;
                                                        }
                                                    }
                                                }
                                            }
                                            if (!allCardBoxesFilled) break;
                                        }
                                    }

                                    if (allCardBoxesFilled && StackTemplateNeedInput != null && StackTemplateMatched != null && StackTemplateNeedInput.Children.Contains(card))
                                    {
                                        StackTemplateNeedInput.Children.Remove(card);
                                        StackTemplateMatched.Children.Add(card);
                                    }
                                }
                            }
                        });
                    }

                    // 4. Mẫu văn bản (Auto dialogue & headers - bao gồm các mục đã khớp sẵn)
                    for (int m = 0; m < alreadyMatchedAuto; m++)
                    {
                        if (cancelToken.IsCancellationRequested) break;
                        updateQueue.Enqueue(new LookupStepToken { Stage = "Mẫu văn bản", HasMatch = true, ApplyUi = null });
                    }
                    var localCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var itm in autoCandidates)
                    {
                        if (cancelToken.IsCancellationRequested) break;
                        string rawLine = itm.LineText ?? "";
                        string trans = "";
                        string cacheKey = (itm.IsHeader ? "H:" : (itm.IsTableCell ? "T:" : "D:")) + rawLine;
                        if (!localCache.TryGetValue(cacheKey, out trans))
                        {
                            try
                            {
                                if (itm.IsTableCell)
                                {
                                    trans = lookupCachedTerm(rawLine.Trim());
                                }
                                else if (itm.IsHeader) trans = _logicService.ProcessHeaderLine(rawLine, currentGame, "en_to_vi");
                                else trans = _logicService.ProcessDialogueLineOptimized(rawLine, currentGame, "en_to_vi", allowFuzzy: false);
                            }
                            catch { trans = ""; }
                            localCache[cacheKey] = trans;
                        }
                        bool hasMatch = !string.IsNullOrEmpty(trans) && !string.Equals(trans.Trim(), rawLine.Trim(), StringComparison.OrdinalIgnoreCase);

                        updateQueue.Enqueue(new LookupStepToken
                        {
                            Stage = "Mẫu văn bản",
                            HasMatch = hasMatch,
                            ApplyUi = () =>
                            {
                                if (hasMatch)
                                {
                                    itm.ViBox.Text = trans;
                                    _assistantAutoDrafts[itm.LineNum] = trans;
                                    if (itm.ViContainer != null)
                                    {
                                        itm.ViContainer.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3b82f6"));
                                    }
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
                            }
                        });
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine("Error in background lookup worker: " + ex);
                }
                finally
                {
                    workerFinished = true;
                }
            });

            // LUỒNG 2: CONSUMER LISTENER TRÊN UI THREAD (60 FPS MƯỢT MÀ)
            int currentStep = 0;
            int currentMatched = 0;

            LookupStepToken token;

            // DRAIN SMOOTHLY:
            // Bắt đầu nhịp nhàng từng 1 mục ở các frame đầu để UI phản hồi tức thì và người dùng thấy tiến trình chạy ngay lập tức.
            // Sau đó tối đa 3-4 mục mỗi tick (~200 mục/giây) để đảm bảo WPF luôn render mượt 60 FPS, không bao giờ bị nhảy cóc.
            int processedCount = 0;
            while ((!workerFinished || !updateQueue.IsEmpty) && !cancelToken.IsCancellationRequested)
            {
                int maxDrainPerTick;
                if (totalSteps <= 30) maxDrainPerTick = 1;
                else if (processedCount < 8) maxDrainPerTick = 1;
                else if (processedCount < 20) maxDrainPerTick = 2;
                else maxDrainPerTick = Math.Min(4, Math.Max(1, updateQueue.Count / 40));

                int drainedThisTick = 0;
                string lastStage = "Tra cứu";
                while (drainedThisTick < maxDrainPerTick && !cancelToken.IsCancellationRequested && updateQueue.TryDequeue(out token))
                {
                    drainedThisTick++;
                    processedCount++;
                    currentStep++;
                    if (token.HasMatch) currentMatched++;
                    lastStage = token.Stage;
                    try { if (token.ApplyUi != null) token.ApplyUi(); } catch { }
                }

                if (drainedThisTick > 0 && !cancelToken.IsCancellationRequested)
                {
                    UpdateLookupRunningProgress(currentStep, Math.Max(1, totalOverall), lastStage, currentMatched);
                }

                // Nhường chu kỳ render cho WPF (~12ms = 60-80 FPS)
                await Task.Delay(12);
            }

            if (cancelToken.IsCancellationRequested)
            {
                await HandleAutoLookupCancelledAsync();
                return;
            }

            // Xử lý nốt các token còn sót lại trong hàng đợi
            while (updateQueue.TryDequeue(out token))
            {
                currentStep++;
                if (token.HasMatch) currentMatched++;
                try { if (token.ApplyUi != null) token.ApplyUi(); } catch { }
            }

            _lookupTotalMatched = currentMatched;
            int finalTotal = Math.Max(1, totalOverall);
            UpdateLookupRunningProgress(finalTotal, finalTotal, "Hoàn tất", _lookupTotalMatched);
            await Task.Yield();

            _isAutoLookupRunning = false;
            _lookupTotalSteps = 0;
            _lookupBaseStep = 0;

            // HOÀN TẤT 100%: HIỆN CẦN DỊCH TAY VÀ TỰ ĐỘNG
            ExpandAllAssistantResultContainers();
            if (GroupWikilinkNeedInput != null) GroupWikilinkNeedInput.Visibility = Visibility.Visible;
            if (GroupWikilinkMatched != null) GroupWikilinkMatched.Visibility = Visibility.Visible;
            if (GroupInfoboxNeedInput != null) GroupInfoboxNeedInput.Visibility = Visibility.Visible;
            if (GroupInfoboxMatched != null) GroupInfoboxMatched.Visibility = Visibility.Visible;
            if (GroupTemplateNeedInput != null) GroupTemplateNeedInput.Visibility = Visibility.Visible;
            if (GroupTemplateMatched != null) GroupTemplateMatched.Visibility = Visibility.Visible;
            if (GroupAutoNeedInput != null) GroupAutoNeedInput.Visibility = Visibility.Visible;
            if (GroupAutoMatched != null) GroupAutoMatched.Visibility = Visibility.Visible;

            SyncWikilinksToTemplateBoxes();
            UpdateAutoProgressState();
            UpdateWikilinkProgressState();
            if (StackWikilinkMatched != null && StackWikilinkMatched.Children.Count > 0)
            {
                BtnApplyAllWikilinks_Click(null, null);
            }

            // Mở các Expander theo đúng thứ tự (Wikilink ➔ Infobox ➔ Bản mẫu ➔ Mẫu văn bản)
            if (ExpanderSectionWikilink != null) { ExpanderSectionWikilink.Tag = null; ExpanderSectionWikilink.ToolTip = null; ExpanderSectionWikilink.IsExpanded = true; }
            if (ExpanderSectionInfobox != null) { ExpanderSectionInfobox.Tag = null; ExpanderSectionInfobox.ToolTip = null; ExpanderSectionInfobox.IsExpanded = true; }
            if (ExpanderSectionTemplate != null) { ExpanderSectionTemplate.Tag = null; ExpanderSectionTemplate.ToolTip = null; ExpanderSectionTemplate.IsExpanded = true; }
            if (ExpanderSectionAutoTerms != null) { ExpanderSectionAutoTerms.Tag = null; ExpanderSectionAutoTerms.ToolTip = null; ExpanderSectionAutoTerms.IsExpanded = true; }

            completed100 = true;
            ShowNotification("Đã hoàn tất tra cứu CSDL toàn diện cho toàn bài viết!", "Tra Cứu Tự Động", NotificationType.Success);
        }
        finally
        {
            bool isCurrentRun = _tierAutoLookupCts == null || _tierAutoLookupCts.Token == cancelToken;
            if (_tierAutoLookupCts != null && _tierAutoLookupCts.Token == cancelToken)
            {
                _tierAutoLookupCts.Dispose();
                _tierAutoLookupCts = null;
            }
            if (isCurrentRun)
            {
                _isAutoLookupRunning = false;
                SetTierAutoLookupButtonState(completed100 ? "completed" : "idle");
            }
        }
    }
    else if (_currentAssistantTab == "wikilink")
    {
        LoadAssistantWikilinks();
    }
    else if (_currentAssistantTab == "template")
    {
        LoadAssistantTemplate();
        await RunAutoLookupTemplateAllAsync();
    }
    else if (_currentAssistantTab == "ref")
    {
        LoadAssistantRefs();
    }
    else if (_currentAssistantTab == "infobox")
    {
        LoadAssistantInfobox();
        await RunAutoLookupInfoboxAllAsync();
    }
    else
    {
        BtnAutoTranslateAll_Click(sender, e);
    }
}

private string _textBeforeTierAutoApplyAll = null;
private bool _isBatchApplyingAssistant = false;

private void BtnExportAssistantData_Click(object sender, RoutedEventArgs e)
{
    try
    {
        var sb = new StringBuilder();
        string titleEn = TxtTitleEn != null ? (TxtTitleEn.Text ?? "").Trim() : "";
        string titleVi = TxtTitleVi != null ? (TxtTitleVi.Text ?? "").Trim() : "";
        sb.AppendLine("=== DỮ LIỆU BIÊN TẬP NHANH ===");
        if (!string.IsNullOrEmpty(titleEn)) sb.AppendLine("TitleEn: " + titleEn);
        if (!string.IsNullOrEmpty(titleVi)) sb.AppendLine("TitleVi: " + titleVi);

        Action<string, System.Collections.IDictionary> appendDict = (header, dict) =>
        {
            if (dict == null || dict.Count == 0) return;
            sb.AppendLine();
            sb.AppendLine("--- " + header + " ---");
            foreach (System.Collections.DictionaryEntry kv in dict)
            {
                sb.AppendLine(string.Format("{0} => {1}", kv.Key, kv.Value));
            }
        };

        appendDict("WIKILINK", _assistantWikilinkMap);
        appendDict("INFOBOX", _assistantInfoboxDrafts);
        appendDict("TEMPLATE", _assistantTemplateDrafts);
        appendDict("REF", _assistantRefDrafts);
        appendDict("PROSE", _assistantProseDrafts);
        appendDict("AUTO", _assistantAutoDrafts);
        appendDict("INTERWIKI", _assistantInterwikiDrafts);

        sb.AppendLine();
        sb.AppendLine("--- VĂN BẢN HIỆN TẠI TRONG KHUNG SOẠN THẢO ---");
        sb.AppendLine(TxtEditorContent != null ? (TxtEditorContent.Text ?? "") : "");

        string baseName = GetDefaultSaveFileName();
        if (baseName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            baseName = baseName.Substring(0, baseName.Length - 5);

        SaveFileDialog dlg = new SaveFileDialog();
        dlg.Filter = "Text Export (*.txt)|*.txt";
        dlg.InitialDirectory = _projectService != null ? _projectService.GetSavesDirectory() : GetProjectRootDir();
        dlg.FileName = baseName + "_bien_tap.txt";
        if (dlg.ShowDialog() == true)
        {
            EtherEditorNative.Backend.ProjectService.WriteTextAtomic(dlg.FileName, sb.ToString());
            ShowNotification("Đã xuất dữ liệu biên tập ra tệp: " + Path.GetFileName(dlg.FileName), "Xuất Dữ Liệu", NotificationType.Success, 3500);
        }
    }
    catch (Exception ex)
    {
        ShowNotification("Không thể xuất dữ liệu: " + ex.Message, "Lỗi Xuất Dữ Liệu", NotificationType.Error, 4000);
    }
}

private void BtnTierAutoRevertAll_Click(object sender, RoutedEventArgs e)
{
    string savedGlobal = _textBeforeTierAutoApplyAll;
    if (string.IsNullOrEmpty(savedGlobal))
    {
        savedGlobal = _textBeforeWikilinkApply
                   ?? _textBeforeInfoboxApply
                   ?? _textBeforeTemplateApply
                   ?? _textBeforeAutoReplace
                   ?? _textBeforeProseApply
                   ?? _textBeforeRefApply
                   ?? _textBeforeInterwikiApply;
    }
    _textBeforeTierAutoApplyAll = null;

    _isBatchApplyingAssistant = true;
    try
    {
        if (!string.IsNullOrEmpty(savedGlobal) && TxtEditorContent != null)
        {
            TxtEditorContent.Text = savedGlobal;
        }

        _textBeforeAutoReplace = null;
        _textBeforeTemplateApply = null;
        _textBeforeInfoboxApply = null;
        _textBeforeWikilinkApply = null;
        _textBeforeRefApply = null;
        _textBeforeInterwikiApply = null;
        _textBeforeProseApply = null;
        _proseHasEditorBackup = false;

        _assistantAppliedAutoLines.Clear();
        _assistantAppliedTemplates.Clear();
        _assistantAppliedInfobox.Clear();
        _assistantAppliedRefs.Clear();
        _assistantAppliedInterwiki.Clear();
        _assistantAppliedProseLines.Clear();
        _assistantWikilinkReverseMap.Clear();
        _assistantReplacedWikilinks.Clear();

        InvalidateAssistantTabCache();
        UpdateAutoProgressState();
        UpdateWikilinkProgressState();
    }
    finally
    {
        _isBatchApplyingAssistant = false;
        if (TxtEditorContent != null)
        {
            string cur = TxtEditorContent.Text ?? "";
            UpdateEditorCharCount(cur);
            if (_activeTab != null) _activeTab.Content = cur;
        }
    }
    UpdateAllAssistantRevertButtons();
    if (_currentAssistantTab == "auto") LoadAssistantAuto();
    else if (_currentAssistantTab == "wikilink") LoadAssistantWikilinks();
    else if (_currentAssistantTab == "infobox") LoadAssistantInfobox();
    else if (_currentAssistantTab == "template") LoadAssistantTemplate();
    else if (_currentAssistantTab == "ref") LoadAssistantRefs();
    else if (_currentAssistantTab == "prose") LoadAssistantProse();
    else if (_currentAssistantTab == "interwiki") LoadAssistantInterwiki();
    ShowNotification("Đã hoàn tác toàn bộ bài viết về trước lúc áp dụng!", "Khôi Phục", NotificationType.Success);
}

private void BtnTierAutoApplyAll_Click(object sender, RoutedEventArgs e)
{
    if (TxtEditorContent != null && string.IsNullOrEmpty(_textBeforeTierAutoApplyAll))
    {
        _textBeforeTierAutoApplyAll = TxtEditorContent.Text;
    }

    _isBatchApplyingAssistant = true;
    try
    {
        BtnApplyAllWikilinks_Click(sender, e);
        BtnApplyAllInfobox_Click(sender, e);
        BtnApplyAllTemplate_Click(sender, e);
        BtnExecuteAuto_Click(sender, e);
        SyncProseAndRefDraftsAfterAutoApply();
        BtnApplyAllProse_Click(sender, e);
        BtnApplyAllInterwiki_Click(sender, e);
        UpdateAutoProgressState();
    }
    finally
    {
        _isBatchApplyingAssistant = false;
        if (TxtEditorContent != null)
        {
            string cur = TxtEditorContent.Text ?? "";
            UpdateEditorCharCount(cur);
            if (_activeTab != null) _activeTab.Content = cur;
        }
    }

    UpdateAllAssistantRevertButtons();
    ShowNotification("Đã áp dụng toàn bộ các tab vào khu soạn thảo!", "Áp Dụng Toàn Tab", NotificationType.Success);
}
#endregion

private void UpdateAssistantDynamicTabs()
{
    try
    {
        string text = GetAssistantWorkingText();
        if (string.IsNullOrWhiteSpace(text))
        {
            _countWikilinks = 0;
            _countRefs = 0;
            _countInterwiki = 0;
            _countInfobox = 0;
            _countTemplates = 0;
            _countProse = 0;
            _countAuto = 0;
        }
        else if (_precountedAutoText == text)
        {
            _countWikilinks = _precountedWiki;
            _countRefs = 0;
            _countInterwiki = Regex.IsMatch(text, @"\[\[[a-z]{2,3}(?:-[a-z]+)?:[^\]]+\]\]|\{\{(?:Otherlang|Other\s+Languages)", RegexOptions.IgnoreCase) ? 1 : 0;
            _countInfobox = _precountedInfo;
            _countTemplates = _precountedTpl;
            _countProse = 1;
            _countAuto = _precountedAuto;
        }
        else
        {
            // Không chạy regex nặng đồng bộ trên UI thread khi mới dán văn bản — hiển thị ngay tab và để luồng nền cập nhật
            _countWikilinks = 1;
            _countRefs = 0;
            _countInterwiki = 1;
            _countInfobox = 1;
            _countTemplates = 1;
            _countProse = 1;
            _countAuto = 1;
        }

        int visibleCount = (_countWikilinks > 0 ? 1 : 0) +
                           (_countRefs > 0 ? 1 : 0) +
                           (_countInterwiki > 0 ? 1 : 0) +
                           (_countInfobox > 0 ? 1 : 0) +
                           (_countTemplates > 0 ? 1 : 0) +
                           (_countProse > 0 ? 1 : 0) +
                           (_countAuto > 0 ? 1 : 0);

bool hasAnyTabs = visibleCount > 0;
_assistantHasVisibleTabs = hasAnyTabs;

FilterSubTabsByTier();

if (GridAssistantTabBar != null)
{
    GridAssistantTabBar.Visibility = hasAnyTabs ? Visibility.Visible : Visibility.Collapsed;
}

if (!hasAnyTabs)

{

if (PaneWikilink != null) PaneWikilink.Visibility = Visibility.Collapsed;

if (PaneRef != null) PaneRef.Visibility = Visibility.Collapsed;

if (PaneInterwiki != null) PaneInterwiki.Visibility = Visibility.Collapsed;

if (PaneInfobox != null) PaneInfobox.Visibility = Visibility.Collapsed;

if (PaneTemplate != null) PaneTemplate.Visibility = Visibility.Collapsed;

if (PaneProse != null) PaneProse.Visibility = Visibility.Collapsed;

if (PaneAuto != null) PaneAuto.Visibility = Visibility.Collapsed;

if (PaneAssistantEmpty != null)

{

PaneAssistantEmpty.Visibility = Visibility.Visible;

AnimateAssistantPane(PaneAssistantEmpty);

}

}

else

{

bool wasEmpty = PaneAssistantEmpty != null && PaneAssistantEmpty.Visibility == Visibility.Visible;

if (PaneAssistantEmpty != null)

{

PaneAssistantEmpty.Visibility = Visibility.Collapsed;

}

if (wasEmpty)

{

SwitchAssistantTab(_currentAssistantTab);

}

}

}

catch (Exception ex)

{

Logger.Error("Assistant", "Error in UpdateAssistantDynamicTabs", ex);

}

}

private Button GetActiveAssistantTabButton()

{

switch (_currentAssistantTab)

{

case "wikilink": return BtnTabWikilink;

case "ref": return BtnTabRef;

case "interwiki": return BtnTabInterwiki;

case "infobox": return BtnTabInfobox;

case "template": return BtnTabTemplate;

case "prose": return BtnTabProse;

case "auto": return BtnTabAuto;

default: return BtnTabAuto;

}

}

private void AnimateAssistantTabIndicator(Button targetBtn, bool immediate = false)

{

if (BorderAssistantTabIndicator == null || targetBtn == null || GridAssistantTabBar == null) return;

if (targetBtn.ActualWidth <= 0 || GridAssistantTabBar.ActualWidth <= 0 || !targetBtn.IsArrangeValid || !GridAssistantTabBar.IsArrangeValid)

{

Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>

{

AnimateAssistantTabIndicator(targetBtn, immediate);

}));

return;

}

try

{

Point relPoint = targetBtn.TransformToAncestor(GridAssistantTabBar).Transform(new Point(0, 0));

double targetX = relPoint.X;

double targetWidth = targetBtn.ActualWidth;

if (TransAssistantTabIndicator == null) return;

bool isFirstTime = immediate || BorderAssistantTabIndicator.Opacity == 0;

if (isFirstTime)

{

TransAssistantTabIndicator.BeginAnimation(TranslateTransform.XProperty, null);

BorderAssistantTabIndicator.BeginAnimation(FrameworkElement.WidthProperty, null);

BorderAssistantTabIndicator.Width = targetWidth;

TransAssistantTabIndicator.X = targetX;

if (BorderAssistantTabIndicator.Opacity == 0)

{

var fadeIn = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(200));

BorderAssistantTabIndicator.BeginAnimation(UIElement.OpacityProperty, fadeIn);

}

else

{

BorderAssistantTabIndicator.Opacity = 1.0;

}

}

else

{

double currentX = TransAssistantTabIndicator.X;

double currentW = BorderAssistantTabIndicator.ActualWidth > 0 ? BorderAssistantTabIndicator.ActualWidth : targetWidth;

var ease = new QuarticEase { EasingMode = EasingMode.EaseOut };

var animX = new DoubleAnimation(currentX, targetX, TimeSpan.FromMilliseconds(220))

{

EasingFunction = ease

};

var animW = new DoubleAnimation(currentW, targetWidth, TimeSpan.FromMilliseconds(220))

{

EasingFunction = ease

};

TransAssistantTabIndicator.BeginAnimation(TranslateTransform.XProperty, animX);

BorderAssistantTabIndicator.BeginAnimation(FrameworkElement.WidthProperty, animW);

}

}

catch

{

}

}

private int _animatePaneGen = 0;

private void AnimateAssistantPane(FrameworkElement pane)
{
if (pane == null) return;
int gen = ++_animatePaneGen;
pane.BeginAnimation(UIElement.OpacityProperty, null);
pane.RenderTransform = null;
pane.Opacity = 0.0;

Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
{
if (gen != _animatePaneGen || pane.Visibility != Visibility.Visible)
{
pane.Opacity = 1.0;
return;
}

var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
var animOpacity = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(140))
{
EasingFunction = ease,
FillBehavior = FillBehavior.Stop
};
animOpacity.Completed += (s, e) =>
{
// Xóa bỏ animation clock và gán Opacity = 1.0 tĩnh ngay khi hoàn thành
pane.BeginAnimation(UIElement.OpacityProperty, null);
pane.RenderTransform = null;
pane.Opacity = 1.0;
};
pane.BeginAnimation(UIElement.OpacityProperty, animOpacity);
}));
}

private void SwitchAssistantTab(string tabName)

{

try

{

if (!_assistantHasVisibleTabs)

{

if (GridAssistantTabBar != null) GridAssistantTabBar.Visibility = Visibility.Collapsed;

if (PaneWikilink != null) PaneWikilink.Visibility = Visibility.Collapsed;

if (PaneRef != null) PaneRef.Visibility = Visibility.Collapsed;

if (PaneInterwiki != null) PaneInterwiki.Visibility = Visibility.Collapsed;

if (PaneInfobox != null) PaneInfobox.Visibility = Visibility.Collapsed;

if (PaneTemplate != null) PaneTemplate.Visibility = Visibility.Collapsed;

if (PaneProse != null) PaneProse.Visibility = Visibility.Collapsed;

if (PaneAuto != null) PaneAuto.Visibility = Visibility.Collapsed;

if (PaneAssistantEmpty != null)

{

PaneAssistantEmpty.Visibility = Visibility.Visible;

AnimateAssistantPane(PaneAssistantEmpty);

}

return;

}

if (GridAssistantTabBar != null) GridAssistantTabBar.Visibility = Visibility.Visible;

if (PaneAssistantEmpty != null) PaneAssistantEmpty.Visibility = Visibility.Collapsed;

var tabs = new Dictionary<string, Button>

{

{ "wikilink", BtnTabWikilink },

{ "ref", BtnTabRef },

{ "interwiki", BtnTabInterwiki },

{ "infobox", BtnTabInfobox },

{ "template", BtnTabTemplate },

{ "prose", BtnTabProse },

{ "auto", BtnTabAuto }

};

// Nếu tabName không hiển thị hoặc null, tự chọn tab đầu tiên hiển thị

if (string.IsNullOrEmpty(tabName) || !tabs.ContainsKey(tabName) || tabs[tabName] == null || tabs[tabName].Visibility != Visibility.Visible)

{

foreach (var kvp in tabs)

{

if (kvp.Value != null && kvp.Value.Visibility == Visibility.Visible)

{

tabName = kvp.Key;

break;

}

}

}

if (string.IsNullOrEmpty(tabName)) tabName = "auto";

_currentAssistantTab = tabName;

bool isManualTab = tabName == "prose" || tabName == "interwiki";
if (BtnTierAutoLookupAll != null)
{
    BtnTierAutoLookupAll.Visibility = isManualTab ? Visibility.Collapsed : Visibility.Visible;
}
if (ChkAutoFilterUntranslated != null)
{
    ChkAutoFilterUntranslated.Visibility = Visibility.Collapsed;
}
UpdateAllAssistantRevertButtons();

Logger.Info("Assistant", "Switching to Assistant tab: " + tabName);

Button activeBtn = null;

bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;

foreach (var kvp in tabs)

{

if (kvp.Value == null) continue;

bool isActive = kvp.Key.Equals(tabName, StringComparison.OrdinalIgnoreCase);

SetIsTabActive(kvp.Value, isActive);

kvp.Value.BorderBrush = Brushes.Transparent;

if (isLight)

{

kvp.Value.Foreground = isActive ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0f172a")) : (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#334155"));

kvp.Value.Background = isActive ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#ffffff")) : Brushes.Transparent;

}

else

{

kvp.Value.Foreground = isActive ? Brushes.White : (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#cbd5e1"));

kvp.Value.Background = isActive ? (SolidColorBrush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#18181c")) : Brushes.Transparent;

}

if (isActive) activeBtn = kvp.Value;

}

if (activeBtn != null)

{

AnimateAssistantTabIndicator(activeBtn);

}

FrameworkElement activePane = null;

if (tabName == "wikilink") activePane = PaneWikilink;

else if (tabName == "ref") activePane = PaneRef;

else if (tabName == "interwiki") activePane = PaneInterwiki;

else if (tabName == "infobox") activePane = PaneInfobox;

else if (tabName == "template") activePane = PaneTemplate;

else if (tabName == "prose") activePane = PaneProse;

else if (tabName == "auto") activePane = PaneAuto;

// Cleanly reset and collapse all inactive panes

var allPanes = new[] { PaneWikilink, PaneRef, PaneInterwiki, PaneInfobox, PaneTemplate, PaneProse, PaneAuto };

foreach (var p in allPanes)

{

if (p != null && p != activePane && p.Visibility == Visibility.Visible)

{

p.BeginAnimation(UIElement.OpacityProperty, null);

p.RenderTransform = null;

p.Opacity = 1.0;

p.Visibility = Visibility.Collapsed;

}

}

if (activePane != null)

{

if (activePane.Visibility != Visibility.Visible)

{

activePane.Visibility = Visibility.Visible;

AnimateAssistantPane(activePane);

}

}

// Right drawer tabs: Tra CSDL is always visible; Prose Bulk is only visible in Prose tab

bool isProseTab = tabName.Equals("prose", StringComparison.OrdinalIgnoreCase);

if (BtnRightTabProseBulk != null)

{

BtnRightTabProseBulk.Visibility = isProseTab ? Visibility.Visible : Visibility.Collapsed;

}

if (!isProseTab && PaneRightProseBulk != null && PaneRightProseBulk.Visibility == Visibility.Visible)
{
SwitchRightDrawerTab(false);
}

string currentWorkingText = GetAssistantWorkingText() ?? "";

string loadedText;

bool needReload = !_assistantTabLoadedText.TryGetValue(tabName, out loadedText) || loadedText != currentWorkingText;

if (needReload)

{

switch (tabName)

{

case "wikilink":

LoadAssistantWikilinks();

break;

case "ref":

LoadAssistantRefs();

break;

case "interwiki":

LoadAssistantInterwiki();

break;

case "infobox":

LoadAssistantInfobox();

break;

case "template":

LoadAssistantTemplate();

break;

case "prose":

Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
{
    if (!string.Equals(_currentAssistantTab, "prose", StringComparison.OrdinalIgnoreCase)) return;
    LoadAssistantRefs();
    LoadAssistantProse();
    LoadAssistantLeftover();
    ApplyProseAppliedFilter();
}));

break;

case "auto":
if (!_hasRunAssistantAutoLookup)
{
    ShowAssistantAutoPendingState();
}
else
{
    string expectedTab = tabName;
    Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(async () =>
    {
        if (!string.Equals(_currentAssistantTab, expectedTab, StringComparison.OrdinalIgnoreCase)) return;
        if (ExpanderSectionWikilink != null) { ExpanderSectionWikilink.Tag = null; ExpanderSectionWikilink.ToolTip = null; }
        if (ExpanderSectionInfobox != null) { ExpanderSectionInfobox.Tag = null; ExpanderSectionInfobox.ToolTip = null; }
        if (ExpanderSectionTemplate != null) { ExpanderSectionTemplate.Tag = null; ExpanderSectionTemplate.ToolTip = null; }
        if (ExpanderSectionAutoTerms != null) { ExpanderSectionAutoTerms.Tag = null; ExpanderSectionAutoTerms.ToolTip = null; }
        if (_preloadedAutoWorkingText != currentWorkingText)
        {
            await LoadAssistantWikilinksAsync();
            await Task.Yield();
            if (!string.Equals(_currentAssistantTab, expectedTab, StringComparison.OrdinalIgnoreCase)) return;
            await LoadAssistantInfoboxAsync();
            await Task.Yield();
            if (!string.Equals(_currentAssistantTab, expectedTab, StringComparison.OrdinalIgnoreCase)) return;
            await LoadAssistantTemplateAsync();
            await Task.Yield();
            if (!string.Equals(_currentAssistantTab, expectedTab, StringComparison.OrdinalIgnoreCase)) return;
            await LoadAssistantAutoAsync();
            _preloadedAutoWorkingText = currentWorkingText;
        }
        ExpandAllAssistantResultContainers();
        StaggerExpandAutoSectionsAsync(expectedTab);
        UpdateAutoProgressState();
        UpdateWikilinkProgressState();
        SetTierAutoLookupButtonState("completed");
        if (ChkAutoFilterUntranslated != null && ChkAutoFilterUntranslated.IsChecked == true)
        {
            ApplyAutoFilter(true);
            ApplyWikilinkFilter(true);
            ApplyTemplateFilter(true);
        }
    }));
}
break;

}

_assistantTabLoadedText[tabName] = currentWorkingText;

if (tabName != "auto" && ChkAutoFilterUntranslated != null && ChkAutoFilterUntranslated.IsChecked == true)
{
    ApplyAutoFilter(true);
    ApplyWikilinkFilter(true);
    ApplyTemplateFilter(true);
}

}
else if (string.Equals(tabName, "auto", StringComparison.OrdinalIgnoreCase))
{
    if (!_hasRunAssistantAutoLookup)
    {
        ShowAssistantAutoPendingState();
    }
    else
    {
        ExpandAllAssistantResultContainers();
        StaggerExpandAutoSectionsAsync(tabName);
        UpdateAutoProgressState();
        UpdateWikilinkProgressState();
        SetTierAutoLookupButtonState("completed");
    }
}

}

catch (Exception ex)

{

Logger.Error("Assistant", "Error in SwitchAssistantTab for tab: " + tabName, ex);

}

}

// ==================== ASSISTANT MODULES (PARTIAL CLASSES) ====================

private async void StaggerExpandAutoSectionsAsync(string expectedTab)
{
    var expanders = new[] { ExpanderSectionWikilink, ExpanderSectionInfobox, ExpanderSectionTemplate, ExpanderSectionAutoTerms };
    foreach (var exp in expanders)
    {
        if (exp == null) continue;
        if (!string.Equals(_currentAssistantTab, expectedTab, StringComparison.OrdinalIgnoreCase)) return;
        exp.IsExpanded = true;
        await Task.Delay(25);
    }
}

private void ExpandAllAssistantResultContainers()
{
    var pairs = new Tuple<FrameworkElement, TextBlock>[]
    {
        Tuple.Create<FrameworkElement, TextBlock>(ContainerWikilinkNeedInput, BtnToggleWikilinkNeedInput),
        Tuple.Create<FrameworkElement, TextBlock>(ContainerWikilinkMatched, BtnToggleWikilinkMatched),
        Tuple.Create<FrameworkElement, TextBlock>(ContainerInfoboxNeedInput, BtnToggleInfoboxNeedInput),
        Tuple.Create<FrameworkElement, TextBlock>(ContainerInfoboxMatched, BtnToggleInfoboxMatched),
        Tuple.Create<FrameworkElement, TextBlock>(ContainerTemplateNeedInput, BtnToggleTemplateNeedInput),
        Tuple.Create<FrameworkElement, TextBlock>(ContainerTemplateMatched, BtnToggleTemplateMatched),
        Tuple.Create<FrameworkElement, TextBlock>(ContainerAutoNeedInput, BtnToggleAutoNeedInput),
        Tuple.Create<FrameworkElement, TextBlock>(ContainerAutoMatched, BtnToggleAutoMatched)
    };
    foreach (var p in pairs)
    {
        if (p.Item1 != null) p.Item1.Visibility = Visibility.Visible;
        if (p.Item2 != null) p.Item2.Text = "[Ẩn]";
    }
}

// Tab 1 (Wikilinks), Tab 2 (Refs), Tab 3 (Interwiki), Tab 4 (Infobox): TranslateView.Assistant.Wikilinks.cs

// Tab 5 (Templates): TranslateView.Assistant.Templates.cs

// Tab 6 (Prose): TranslateView.Assistant.Prose.cs

// Tab 7 (Auto): TranslateView.Assistant.Auto.cs

// AI & NMT Translation: TranslateView.Assistant.Ai.cs

// ==============================================================================

// Assistant tabs (Wikilinks, Refs, Interwiki, Infobox, Templates, Prose, AI, Auto) are in partial classes TranslateView.Assistant.*.cs

private MenuItem CreateVsMenuItem(string iconText, string headerText, RoutedEventHandler onClick)

{

return CreateVsMenuItem(iconText, headerText, "", onClick);

}

private MenuItem CreateVsMenuItem(string iconText, string headerText, string gestureText, RoutedEventHandler onClick)

{

object iconVisual;
if (iconText == "✓")
{
    var tick = new System.Windows.Shapes.Path
    {
        Data = Geometry.Parse("M 2.5 8.5 L 6 12 L 13.5 4"),
        Width = 12,
        Height = 10,
        Stretch = Stretch.Uniform,
        StrokeThickness = 1.8,
        StrokeStartLineCap = PenLineCap.Round,
        StrokeEndLineCap = PenLineCap.Round,
        StrokeLineJoin = PenLineJoin.Round,
        Margin = new Thickness(0, -1, 0, 1),
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center
    };
    tick.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground")
    {
        RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(MenuItem), 1)
    });
    iconVisual = tick;
}
else if (iconText == "💬" || iconText == "🐙" || iconText == "🔄" || iconText == "↺" || iconText == "📄" || iconText == "📂" || iconText == "💾" || iconText == "💾+" || iconText == "⌨" || iconText == "📜" || iconText == "📁")
{
    Geometry iconGeometry;
    if (iconText == "💬" || iconText == "🐙")
    {
        string svgData = iconText == "💬"
            ? "M20.317 4.37a19.791 19.791 0 0 0-4.885-1.515.074.074 0 0 0-.079.037c-.21.375-.444.864-.608 1.25a18.27 18.27 0 0 0-5.487 0 12.64 12.64 0 0 0-.617-1.25.077.077 0 0 0-.079-.037A19.736 19.736 0 0 0 3.677 4.37a.07.07 0 0 0-.032.027C.533 9.046-.32 13.58.099 18.057a.082.082 0 0 0 .031.057 19.9 19.9 0 0 0 5.993 3.03.078.078 0 0 0 .084-.028c.462-.63.874-1.295 1.226-1.994.021-.041.001-.09-.041-.106a13.107 13.107 0 0 1-1.872-.892.077.077 0 0 1-.008-.128 10.2 10.2 0 0 0 .372-.292.074.074 0 0 1 .077-.01c3.928 1.793 8.18 1.793 12.062 0a.074.074 0 0 1 .078.01c.12.098.246.198.373.292a.077.077 0 0 1-.006.127 12.299 12.299 0 0 1-1.873.892.077.077 0 0 0-.041.107c.36.698.772 1.362 1.225 1.993a.076.076 0 0 0 .084.028 19.839 19.839 0 0 0 6.002-3.03.077.077 0 0 0 .032-.054c.5-5.177-.838-9.674-3.549-13.66a.061.061 0 0 0-.031-.03zM8.02 15.33c-1.183 0-2.157-1.085-2.157-2.419 0-1.333.956-2.419 2.157-2.419 1.21 0 2.176 1.096 2.157 2.42 0 1.333-.956 2.418-2.157 2.418zm7.975 0c-1.183 0-2.157-1.085-2.157-2.419 0-1.333.955-2.419 2.157-2.419 1.21 0 2.176 1.096 2.157 2.42 0 1.333-.946 2.418-2.157 2.418z"
            : "M12 .297c-6.63 0-12 5.373-12 12 0 5.303 3.438 9.8 8.205 11.385.6.113.82-.258.82-.577 0-.285-.01-1.04-.015-2.04-3.338.724-4.042-1.61-4.042-1.61C4.422 18.07 3.633 17.7 3.633 17.7c-1.087-.744.084-.729.084-.729 1.205.084 1.838 1.236 1.838 1.236 1.07 1.835 2.809 1.305 3.495.998.108-.776.417-1.305.76-1.605-2.665-.3-5.466-1.332-5.466-5.93 0-1.31.465-2.38 1.235-3.22-.135-.303-.54-1.523.105-3.176 0 0 1.005-.322 3.3 1.23.96-.267 1.98-.399 3-.405 1.02.006 2.04.138 3 .405 2.28-1.552 3.285-1.23 3.285-1.23.645 1.653.24 2.873.12 3.176.765.84 1.23 1.91 1.23 3.22 0 4.61-2.805 5.625-5.475 5.92.42.36.81 1.096.81 2.22 0 1.606-.015 2.896-.015 3.286 0 .315.21.69.825.57C20.565 22.092 24 17.592 24 12.297c0-6.627-5.373-12-12-12";
        iconGeometry = Geometry.Parse(svgData);
    }
    else
    {
        double strokeW = (iconText == "💾" || iconText == "💾+") ? 1.6 : ((iconText == "⌨" || iconText == "🔄") ? 1.5 : 1.55);
        var outlineStroke = new Pen(Brushes.Black, strokeW)
        {
            LineJoin = PenLineJoin.Round,
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        };
        if (iconText == "📄" || iconText == "📜")
        {
            var doc = Geometry.Parse("M13.5 3H6 A1.5 1.5 0 0 0 4.5 4.5 V19.5 A1.5 1.5 0 0 0 6 21 H18 A1.5 1.5 0 0 0 19.5 19.5 V9 Z").GetWidenedPathGeometry(outlineStroke);
            var fold = Geometry.Parse("M13.5 3 V9 H19.5").GetWidenedPathGeometry(outlineStroke);
            iconGeometry = new CombinedGeometry(GeometryCombineMode.Union, doc, fold);
            if (iconText == "📄")
            {
                var plus = Geometry.Parse("M17.5 14 V20 M14.5 17 H20.5").GetWidenedPathGeometry(outlineStroke);
                var plusCut = Geometry.Parse("M13 12.5 H22 V22 H13 Z");
                iconGeometry = new CombinedGeometry(GeometryCombineMode.Exclude, iconGeometry, plusCut);
                iconGeometry = new CombinedGeometry(GeometryCombineMode.Union, iconGeometry, plus);
            }
            else
            {
                var linePen = new Pen(Brushes.Black, 1.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                var lines = Geometry.Parse("M8.2 12.5 H15.8 M8.2 15.5 H15.8 M8.2 18 H12.5").GetWidenedPathGeometry(linePen);
                iconGeometry = new CombinedGeometry(GeometryCombineMode.Union, iconGeometry, lines);
            }
        }
        else if (iconText == "📂")
        {
            var folderBack = Geometry.Parse("M2.5 18.5 V5.5 H9 L11 7.5 H18.5 V10.5").GetWidenedPathGeometry(outlineStroke);
            var folderFront = Geometry.Parse("M2.5 18.5 L5.8 10.5 H21.5 L18.2 18.5 Z").GetWidenedPathGeometry(outlineStroke);
            iconGeometry = new CombinedGeometry(GeometryCombineMode.Union, folderBack, folderFront);
        }
        else if (iconText == "📁")
        {
            iconGeometry = Geometry.Parse("M3 7 A1.5 1.5 0 0 1 4.5 5.5 H9.5 L11.5 7.8 H19.5 A1.5 1.5 0 0 1 21 9.3 V17.5 A1.5 1.5 0 0 1 19.5 19 H4.5 A1.5 1.5 0 0 1 3 17.5 Z").GetWidenedPathGeometry(outlineStroke);
        }
        else if (iconText == "⌨")
        {
            var box = Geometry.Parse("M2.5 7 A2 2 0 0 1 4.5 5 H19.5 A2 2 0 0 1 21.5 7 V17 A2 2 0 0 1 19.5 19 H4.5 A2 2 0 0 1 2.5 17 Z").GetWidenedPathGeometry(outlineStroke);
            var keyPen = new Pen(Brushes.Black, 1.35) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            var keys = Geometry.Parse("M6.2 9 H7.5 M11.35 9 H12.65 M16.5 9 H17.8 M6.2 12.2 H7.5 M11.35 12.2 H12.65 M16.5 12.2 H17.8 M8 15.3 H16").GetWidenedPathGeometry(keyPen);
            iconGeometry = new CombinedGeometry(GeometryCombineMode.Union, box, keys);
        }
        else if (iconText == "↺")
        {
            var arc = Geometry.Parse("M4 12 A8 8 0 1 0 6.3 6.3 L3.8 8.8").GetWidenedPathGeometry(outlineStroke);
            var head = Geometry.Parse("M3.8 4.3 V8.8 H8.3").GetWidenedPathGeometry(outlineStroke);
            iconGeometry = new CombinedGeometry(GeometryCombineMode.Union, arc, head);
        }
        else if (iconText == "🔄")
        {
            var a1 = Geometry.Parse("M3.5 11.5 A8.5 8.5 0 0 1 18.2 6.0 L20.2 7.8 M20.2 3.8 V7.8 H16.2").GetWidenedPathGeometry(outlineStroke);
            var a2 = Geometry.Parse("M20.5 12.5 A8.5 8.5 0 0 1 5.8 18.0 L3.8 16.2 M3.8 20.2 V16.2 H7.8").GetWidenedPathGeometry(outlineStroke);
            iconGeometry = new CombinedGeometry(GeometryCombineMode.Union, a1, a2);
        }
        else
        {
            var diskOuter = Geometry.Parse("M19 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h11l5 5v11a2 2 0 0 1-2 2z").GetWidenedPathGeometry(outlineStroke);
            var diskTop = Geometry.Parse("M7 3v5h8V3").GetWidenedPathGeometry(outlineStroke);
            var diskBot = Geometry.Parse(iconText == "💾+" ? "M7 21v-7h6.5" : "M7 21v-7h10v7").GetWidenedPathGeometry(outlineStroke);
            iconGeometry = new CombinedGeometry(GeometryCombineMode.Union, diskOuter, diskTop);
            iconGeometry = new CombinedGeometry(GeometryCombineMode.Union, iconGeometry, diskBot);

            if (iconText == "💾+")
            {
                var penGeom = Geometry.Parse("M11.6 21.4 L12.0 18.2 L19.1 11.1 A1.45 1.45 0 0 1 21.15 13.15 L14.05 20.25 Z");
                var haloPen = new Pen(Brushes.Black, 2.8) { LineJoin = PenLineJoin.Round };
                var cutMask = new CombinedGeometry(GeometryCombineMode.Union, penGeom, penGeom.GetWidenedPathGeometry(haloPen));
                var rightBlocker = Geometry.Parse("M11.6 21.4 L21.6 11.4 L25 11.4 L25 25 L11.6 25 Z");
                cutMask = new CombinedGeometry(GeometryCombineMode.Union, cutMask, rightBlocker);
                var cutDisk = new CombinedGeometry(GeometryCombineMode.Exclude, iconGeometry, cutMask);

                var penStroke = new Pen(Brushes.Black, 1.35) { LineJoin = PenLineJoin.Round };
                iconGeometry = new CombinedGeometry(GeometryCombineMode.Union, cutDisk, penGeom.GetWidenedPathGeometry(penStroke));
            }
        }
    }

    double iconDim = (iconText == "💬" || iconText == "🐙") ? 13 : 14;
    var vectorIcon = new System.Windows.Shapes.Path
    {
        Data = iconGeometry,
        Width = iconDim,
        Height = iconDim,
        Stretch = Stretch.Uniform,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center
    };
    vectorIcon.SetBinding(System.Windows.Shapes.Shape.FillProperty, new System.Windows.Data.Binding("Foreground")
    {
        RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(MenuItem), 1)
    });
    iconVisual = vectorIcon;
}
else
{
    iconVisual = new TextBlock
    {
        Text = iconText,
        FontSize = 13,
        VerticalAlignment = VerticalAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center
    };
}

var item = new MenuItem
{
    Header = headerText,
    InputGestureText = gestureText ?? "",
    Icon = iconVisual
};

if (onClick != null) item.Click += onClick;

return item;

}

// --- SUB-MENU & FILE ATTRIBUTES MANAGEMENT ---

private void BtnFileMenu_Click(object sender, RoutedEventArgs e)

{

ContextMenu fileMenu = new ContextMenu();

Style menuStyle = FindResource("VsContextMenuStyle") as Style;

if (menuStyle != null) fileMenu.Style = menuStyle;

MenuItem newFile = CreateVsMenuItem("📄", "Tạo tệp dự án mới", (s, ev) => CreateNewProject());

MenuItem openFile = CreateVsMenuItem("📂", "Mở tệp dự án JSON / MediaWiki...", (s, ev) => OpenProjectDialog());

MenuItem saveFile = CreateVsMenuItem("💾", "Lưu dự án hiện tại", (s, ev) => SaveCurrentProject());

MenuItem saveAsFile = CreateVsMenuItem("💾+", "Lưu như...", (s, ev) => SaveProjectAsDialog());

MenuItem exitApp = CreateVsMenuItem("", "Thoát ứng dụng", (s, ev) => Application.Current.Shutdown());

var exitIcon = new System.Windows.Shapes.Path
{
    Data = Geometry.Parse("M 9 21 H 5 A 2 2 0 0 1 3 19 V 5 A 2 2 0 0 1 5 3 H 9 M 16 17 L 21 12 L 16 7 M 21 12 H 9"),
    Width = 13,
    Height = 13,
    Stretch = Stretch.Uniform,
    StrokeThickness = 1.6,
    StrokeStartLineCap = PenLineCap.Round,
    StrokeEndLineCap = PenLineCap.Round,
    StrokeLineJoin = PenLineJoin.Round,
    Margin = new Thickness(0, -1, 0, 1),
    HorizontalAlignment = HorizontalAlignment.Center,
    VerticalAlignment = VerticalAlignment.Center
};
exitIcon.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground")
{
    RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(MenuItem), 1)
});
exitApp.Icon = exitIcon;

fileMenu.Items.Add(newFile);

fileMenu.Items.Add(openFile);

fileMenu.Items.Add(saveFile);

fileMenu.Items.Add(saveAsFile);

fileMenu.Items.Add(new Separator());

fileMenu.Items.Add(exitApp);

if (BtnFileMenu != null)

{

fileMenu.PlacementTarget = BtnFileMenu;

fileMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Custom;

fileMenu.CustomPopupPlacementCallback = delegate(Size popupSize, Size targetSize, Point offset)

{

return new System.Windows.Controls.Primitives.CustomPopupPlacement[]

{

new System.Windows.Controls.Primitives.CustomPopupPlacement(new Point(4, targetSize.Height), System.Windows.Controls.Primitives.PopupPrimaryAxis.Horizontal)

};

};

fileMenu.IsOpen = true;

}

}

private void ToggleFocusMode()
{
    bool isFocus = _isSidebarCollapsed && _isRibbonCollapsed;
    SetSidebarCollapsed(!isFocus);
    SetRibbonCollapsed(!isFocus);
}

private void ApplyEditorFontSize(double newSize)
{
    if (TxtEditorContent == null) return;
    double clamped = Math.Max(11, Math.Min(32, newSize));
    TxtEditorContent.FontSize = clamped;
}

private void ApplyEditorLineHeight(double newScale)
{
    if (TxtEditorContent == null) return;
    double clamped = Math.Round(Math.Max(1.0, Math.Min(2.6, newScale)), 1);
    TxtEditorContent.LineHeightScale = clamped;
}

private Border CreateStepperButton(string symbol, Action onClick)
{
    var btn = new Border
    {
        Width = 24,
        Height = 22,
        Background = Brushes.Transparent,
        Cursor = Cursors.Hand,
        Child = new TextBlock
        {
            Text = symbol,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        }
    };
    btn.SetResourceReference(TextElement.ForegroundProperty, "ContextMenuFgBrush");
    btn.MouseEnter += (s, e) => btn.SetResourceReference(Border.BackgroundProperty, "SurfaceActiveBrush");
    btn.MouseLeave += (s, e) => btn.Background = Brushes.Transparent;
    btn.MouseLeftButtonDown += (s, e) =>
    {
        e.Handled = true;
        if (onClick != null) onClick();
    };
    return btn;
}

private MenuItem CreateViewStepperRow(string iconText, string labelText, Func<string> getDisplayText, Action onMinus, Action onPlus)
{
    var row = new Grid
    {
        VerticalAlignment = VerticalAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Stretch
    };
    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
    row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

    UIElement iconEl;
    if (iconText == "↕")
    {
        var arrowPath = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M 6 1 L 6 13 M 3 4 L 6 1 L 9 4 M 3 10 L 6 13 L 9 10"),
            Width = 10,
            Height = 13,
            Stretch = Stretch.Uniform,
            StrokeThickness = 1.4,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 1, 4, 0)
        };
        arrowPath.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "ContextMenuFgBrush");
        iconEl = arrowPath;
    }
    else
    {
        var iconTb = new TextBlock
        {
            Text = iconText,
            FontSize = 13,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 1, 0, 0)
        };
        iconTb.SetResourceReference(TextBlock.ForegroundProperty, "ContextMenuFgBrush");
        iconEl = iconTb;
    }
    Grid.SetColumn(iconEl, 0);
    row.Children.Add(iconEl);

    var labelTb = new TextBlock
    {
        Text = labelText,
        FontSize = 12.5,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(6, 1, 14, 0)
    };
    labelTb.SetResourceReference(TextBlock.ForegroundProperty, "ContextMenuFgBrush");
    Grid.SetColumn(labelTb, 1);
    row.Children.Add(labelTb);

    var valueTb = new TextBlock
    {
        Text = getDisplayText(),
        FontSize = 11.5,
        FontWeight = FontWeights.SemiBold,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center
    };
    valueTb.SetResourceReference(TextBlock.ForegroundProperty, "ContextMenuFgBrush");

    var valueBox = new Border
    {
        Width = 42,
        Height = 22,
        BorderThickness = new Thickness(1, 0, 1, 0),
        Child = valueTb
    };
    valueBox.SetResourceReference(Border.BorderBrushProperty, "BorderStandardBrush");

    var minusBtn = CreateStepperButton("−", () => { onMinus(); valueTb.Text = getDisplayText(); });
    var plusBtn = CreateStepperButton("+", () => { onPlus(); valueTb.Text = getDisplayText(); });

    var pillPanel = new StackPanel { Orientation = Orientation.Horizontal };
    pillPanel.Children.Add(minusBtn);
    pillPanel.Children.Add(valueBox);
    pillPanel.Children.Add(plusBtn);

    var pill = new Border
    {
        CornerRadius = new CornerRadius(5),
        BorderThickness = new Thickness(1),
        Height = 24,
        HorizontalAlignment = HorizontalAlignment.Right,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(0),
        Child = pillPanel
    };
    pill.SetResourceReference(Border.BorderBrushProperty, "BorderStandardBrush");
    pill.SetResourceReference(Border.BackgroundProperty, "SurfaceCardInnerBrush");
    Grid.SetColumn(pill, 2);
    row.Children.Add(pill);

    var bdFactory = new FrameworkElementFactory(typeof(Border));
    bdFactory.SetValue(Border.BackgroundProperty, Brushes.Transparent);
    bdFactory.SetValue(Border.PaddingProperty, new Thickness(6, 0, 4, 0));
    bdFactory.SetValue(Border.MinHeightProperty, 28.0);
    var presenterFactory = new FrameworkElementFactory(typeof(ContentPresenter));
    presenterFactory.SetValue(ContentPresenter.ContentSourceProperty, "Header");
    presenterFactory.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
    presenterFactory.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
    bdFactory.AppendChild(presenterFactory);

    return new MenuItem
    {
        OverridesDefaultStyle = true,
        StaysOpenOnClick = true,
        Focusable = false,
        Margin = new Thickness(2, 1, 2, 1),
        Header = row,
        Template = new ControlTemplate(typeof(MenuItem)) { VisualTree = bdFactory }
    };
}

private void BtnViewMenu_Click(object sender, RoutedEventArgs e)

{

ContextMenu viewMenu = new ContextMenu();

Style menuStyle = FindResource("VsContextMenuStyle") as Style;

if (menuStyle != null) viewMenu.Style = menuStyle;

bool isFocus = _isSidebarCollapsed && _isRibbonCollapsed;

bool showRecentChanges = BorderSidebarRecentChanges == null || BorderSidebarRecentChanges.Visibility == Visibility.Visible;

MenuItem miFocus = CreateVsMenuItem(isFocus ? "✓" : "", "Chế độ tập trung", "F11", (s, ev) => ToggleFocusMode());

MenuItem miSidebar = CreateVsMenuItem(!_isSidebarCollapsed ? "✓" : "", "Thanh quy trình xuất bản", "Ctrl+Q", (s, ev) => SetSidebarCollapsed(!_isSidebarCollapsed));

MenuItem miRecentChanges = CreateVsMenuItem(showRecentChanges ? "✓" : "", "Thay đổi gần đây", (s, ev) =>
{
    if (BorderSidebarRecentChanges == null) return;
    bool nextVis = BorderSidebarRecentChanges.Visibility != Visibility.Visible;
    BorderSidebarRecentChanges.Visibility = nextVis ? Visibility.Visible : Visibility.Collapsed;
    if (nextVis)
    {
        if (_recentChangesTimer != null && (ChkAutoScanRecent == null || ChkAutoScanRecent.IsChecked != false))
        {
            _recentChangesCountdown = _recentChangesInterval;
            _recentChangesTimer.Start();
        }
        FetchWikiRecentChangesAsync(GetSelectedGameId(), _latestRecentChangesTimestamp);
    }
    else
    {
        if (_recentChangesTimer != null) _recentChangesTimer.Stop();
    }
});

MenuItem miRibbon = CreateVsMenuItem(!_isRibbonCollapsed ? "✓" : "", "Thanh công cụ Ribbon", "Ctrl+R", (s, ev) => SetRibbonCollapsed(!_isRibbonCollapsed));

viewMenu.Items.Add(miFocus);

viewMenu.Items.Add(miSidebar);

viewMenu.Items.Add(miRecentChanges);

viewMenu.Items.Add(miRibbon);

viewMenu.Items.Add(new Separator());

MenuItem miPreview = CreateVsMenuItem(_isPreviewActive ? "✓" : "", "Chế độ Xem trước Wikitext", "Ctrl+E", (s, ev) => BtnPreviewToggle_MouseLeftButtonDown(null, null));

bool isHighlightLine = TxtEditorContent != null && TxtEditorContent.Options.HighlightCurrentLine;

MenuItem miHighlightLine = CreateVsMenuItem(isHighlightLine ? "✓" : "", "Tô sáng dòng hiện tại", (s, ev) => { if (TxtEditorContent != null) TxtEditorContent.Options.HighlightCurrentLine = !TxtEditorContent.Options.HighlightCurrentLine; });

viewMenu.Items.Add(miPreview);

viewMenu.Items.Add(miHighlightLine);

viewMenu.Items.Add(new Separator());

var fontSizeRow = CreateViewStepperRow(
    "Aa",
    "Cỡ chữ",
    () => (TxtEditorContent != null ? ((int)Math.Round(TxtEditorContent.FontSize)).ToString() : "15") + "px",
    () => { if (TxtEditorContent != null) ApplyEditorFontSize(TxtEditorContent.FontSize - 1); },
    () => { if (TxtEditorContent != null) ApplyEditorFontSize(TxtEditorContent.FontSize + 1); }
);

var lineHeightRow = CreateViewStepperRow(
    "↕",
    "Khoảng cách dòng",
    () => (TxtEditorContent != null ? TxtEditorContent.LineHeightScale.ToString("0.0") : "1.6") + "x",
    () => { if (TxtEditorContent != null) ApplyEditorLineHeight(TxtEditorContent.LineHeightScale - 0.1); },
    () => { if (TxtEditorContent != null) ApplyEditorLineHeight(TxtEditorContent.LineHeightScale + 0.1); }
);

MenuItem miZoomReset = CreateVsMenuItem("↺", "Đặt lại mặc định", "Ctrl+0", (s, ev) =>
{
    ApplyEditorFontSize(15);
    ApplyEditorLineHeight(1.6);
});

viewMenu.Items.Add(fontSizeRow);

viewMenu.Items.Add(lineHeightRow);

viewMenu.Items.Add(miZoomReset);

if (BtnViewMenu != null)

{

viewMenu.PlacementTarget = BtnViewMenu;

viewMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Custom;

viewMenu.CustomPopupPlacementCallback = delegate(Size popupSize, Size targetSize, Point offset)

{

return new System.Windows.Controls.Primitives.CustomPopupPlacement[]

{

new System.Windows.Controls.Primitives.CustomPopupPlacement(new Point(4, targetSize.Height), System.Windows.Controls.Primitives.PopupPrimaryAxis.Horizontal)

};

};

viewMenu.IsOpen = true;

}

}

private bool _shortcutsUiBuilt = false;

private void ShowModalShortcuts()
{
    if (BorderModalShortcuts == null) return;
    if (!_shortcutsUiBuilt && PanelShortcutsContent != null)
    {
        BuildShortcutsKeyboardUI();
        _shortcutsUiBuilt = true;
    }
    AnimateShowModal(BorderModalShortcuts);
}

private class ShortcutDef
{
    public string Group;
    public string[] Keys;
    public string Desc;
}

private void BuildShortcutsKeyboardUI()
{
    PanelShortcutsContent.Children.Clear();

    var shortcuts = new List<ShortcutDef>
    {
        new ShortcutDef { Group = "Tệp & Tab", Keys = new[] { "Ctrl", "S" }, Desc = "Lưu bài viết hiện tại" },
        new ShortcutDef { Group = "Tệp & Tab", Keys = new[] { "Ctrl", "Shift", "S" }, Desc = "Lưu thành tệp mới" },
        new ShortcutDef { Group = "Tệp & Tab", Keys = new[] { "Ctrl", "O" }, Desc = "Mở tệp JSON / MediaWiki" },
        new ShortcutDef { Group = "Tệp & Tab", Keys = new[] { "Ctrl", "N" }, Desc = "Tạo tab mới" },
        new ShortcutDef { Group = "Tệp & Tab", Keys = new[] { "Ctrl", "W" }, Desc = "Đóng tab đang mở" },

        new ShortcutDef { Group = "Tra cứu & Cờ", Keys = new[] { "Ctrl", "M" }, Desc = "Đánh dấu tra cứu (#n)" },
        new ShortcutDef { Group = "Tra cứu & Cờ", Keys = new[] { "Alt", "←" }, Desc = "Chuyển cờ trước" },
        new ShortcutDef { Group = "Tra cứu & Cờ", Keys = new[] { "Alt", "→" }, Desc = "Chuyển cờ tiếp theo" },
        new ShortcutDef { Group = "Tra cứu & Cờ", Keys = new[] { "F3" }, Desc = "Tìm kết quả tiếp" },
        new ShortcutDef { Group = "Tra cứu & Cờ", Keys = new[] { "Shift", "F3" }, Desc = "Tìm kết quả trước" },

        new ShortcutDef { Group = "Giao diện", Keys = new[] { "F11" }, Desc = "Chế độ tập trung (Ctrl+Shift+F)" },
        new ShortcutDef { Group = "Giao diện", Keys = new[] { "Esc" }, Desc = "Đóng bảng / hộp thoại" },
        new ShortcutDef { Group = "Giao diện", Keys = new[] { "Ctrl", "Q" }, Desc = "Ẩn / Hiện quy trình" },
        new ShortcutDef { Group = "Giao diện", Keys = new[] { "Ctrl", "R" }, Desc = "Ẩn / Hiện thanh Ribbon" },
        new ShortcutDef { Group = "Giao diện", Keys = new[] { "Ctrl", "E" }, Desc = "Xem trước Wikitext" },
        new ShortcutDef { Group = "Giao diện", Keys = new[] { "Ctrl", "G" }, Desc = "Mở Biên tập nhanh" },
        new ShortcutDef { Group = "Giao diện", Keys = new[] { "Ctrl", "=" }, Desc = "Phóng to cỡ chữ" },
        new ShortcutDef { Group = "Giao diện", Keys = new[] { "Ctrl", "-" }, Desc = "Thu nhỏ cỡ chữ" },
        new ShortcutDef { Group = "Giao diện", Keys = new[] { "Ctrl", "0" }, Desc = "Đặt lại mặc định" },

        new ShortcutDef { Group = "Soạn thảo", Keys = new[] { "Ctrl", "B" }, Desc = "In đậm văn bản" },
        new ShortcutDef { Group = "Soạn thảo", Keys = new[] { "Ctrl", "I" }, Desc = "In nghiêng văn bản" },
        new ShortcutDef { Group = "Soạn thảo", Keys = new[] { "Ctrl", "K" }, Desc = "Tạo Wikilink [[...]]" },
        new ShortcutDef { Group = "Soạn thảo", Keys = new[] { "Ctrl", "Shift", "K" }, Desc = "Tạo Pipe link [[...|...]]" },
        new ShortcutDef { Group = "Soạn thảo", Keys = new[] { "Ctrl", "A" }, Desc = "Chọn toàn bộ" },
        new ShortcutDef { Group = "Soạn thảo", Keys = new[] { "Ctrl", "X" }, Desc = "Cắt văn bản" },
        new ShortcutDef { Group = "Soạn thảo", Keys = new[] { "Ctrl", "C" }, Desc = "Sao chép" },
        new ShortcutDef { Group = "Soạn thảo", Keys = new[] { "Ctrl", "V" }, Desc = "Dán văn bản" },
        new ShortcutDef { Group = "Soạn thảo", Keys = new[] { "Ctrl", "F" }, Desc = "Tìm kiếm trong bài" },
        new ShortcutDef { Group = "Soạn thảo", Keys = new[] { "Ctrl", "H" }, Desc = "Tìm & Thay thế" },
        new ShortcutDef { Group = "Soạn thảo", Keys = new[] { "Ctrl", "Z" }, Desc = "Hoàn tác" },
        new ShortcutDef { Group = "Soạn thảo", Keys = new[] { "Ctrl", "Y" }, Desc = "Làm lại" },
        new ShortcutDef { Group = "Soạn thảo", Keys = new[] { "F1" }, Desc = "Mở bảng phím tắt" }
    };

    var activeShortcutKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (var sc in shortcuts)
        foreach (var k in sc.Keys) activeShortcutKeys.Add(k);

    var keycapMap = new Dictionary<string, List<Border>>(StringComparer.OrdinalIgnoreCase);

    var previewLabel = new TextBlock
    {
        Text = "",
        FontSize = 11.5,
        HorizontalAlignment = HorizontalAlignment.Center,
        Margin = new Thickness(0, 8, 0, 0),
        Visibility = Visibility.Hidden
    };
    previewLabel.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");

    Action<Border, bool, bool> styleKeycap = (cap, hasShortcut, isHot) =>
    {
        if (isHot)
        {
            cap.Background = new SolidColorBrush(Color.FromRgb(14, 165, 233));
            cap.BorderBrush = new SolidColorBrush(Color.FromRgb(56, 189, 248));
            var tb = cap.Child as TextBlock;
            if (tb != null) tb.Foreground = Brushes.White;
        }
        else if (hasShortcut)
        {
            cap.Background = new SolidColorBrush(Color.FromArgb(34, 56, 189, 248));
            cap.BorderBrush = new SolidColorBrush(Color.FromArgb(140, 56, 189, 248));
            var tb = cap.Child as TextBlock;
            if (tb != null) tb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        }
        else
        {
            cap.SetResourceReference(Border.BackgroundProperty, "SurfaceCardInnerBrush");
            cap.SetResourceReference(Border.BorderBrushProperty, "BorderStandardBrush");
            var tb = cap.Child as TextBlock;
            if (tb != null) tb.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        }
    };

    Action<string[]> highlightKeys = (keysToHighlight) =>
    {
        var hotSet = new HashSet<string>(keysToHighlight ?? new string[0], StringComparer.OrdinalIgnoreCase);
        foreach (var kv in keycapMap)
        {
            bool hasSc = activeShortcutKeys.Contains(kv.Key);
            bool hot = hotSet.Contains(kv.Key);
            foreach (var b in kv.Value) styleKeycap(b, hasSc, hot);
        }
    };

    var rowsData = new[]
    {
        new[] { "Esc:1.2", "F1:1", "F2:1", "F3:1", "F4:1", "F5:1", "F6:1", "F7:1", "F8:1", "F9:1", "F10:1", "F11:1", "F12:1", "Del:1.7" },
        new[] { "`:1", "1:1", "2:1", "3:1", "4:1", "5:1", "6:1", "7:1", "8:1", "9:1", "0:1", "-:1", "=:1", "Bksp:1.9" },
        new[] { "Tab:1.4", "Q:1", "W:1", "E:1", "R:1", "T:1", "Y:1", "U:1", "I:1", "O:1", "P:1", "[:1", "]:1", "\\:1.5" },
        new[] { "Caps:1.7", "A:1", "S:1", "D:1", "F:1", "G:1", "H:1", "J:1", "K:1", "L:1", ";:1", "':1", "Enter:2.2" },
        new[] { "Shift:2.2", "Z:1", "X:1", "C:1", "V:1", "B:1", "N:1", "M:1", ",:1", ".:1", "/:1", "Shift:2.7" },
        new[] { "Ctrl:1.3", "Win:1.1", "Alt:1.1", "Space:5.9", "Alt:1.1", "Ctrl:1.4", "←:1", "↑↓:1", "→:1" }
    };

    var kbBox = new Border
    {
        CornerRadius = new CornerRadius(8),
        BorderThickness = new Thickness(1),
        Padding = new Thickness(10, 10, 10, 8),
        Margin = new Thickness(0, 0, 0, 14)
    };
    kbBox.SetResourceReference(Border.BackgroundProperty, "SurfaceHeaderBrush");
    kbBox.SetResourceReference(Border.BorderBrushProperty, "BorderStandardBrush");

    var kbRowsPanel = new StackPanel();
    const double unitW = 42.0;
    const double gap = 4.0;

    foreach (var rowDef in rowsData)
    {
        var rowPanel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
        foreach (var spec in rowDef)
        {
            var parts = spec.Split(':');
            string label = parts[0];
            double mult = double.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
            double w = unitW * mult + gap * (mult - 1.0);
            bool isRightModifier = (label == "Ctrl" || label == "Shift") && keycapMap.ContainsKey(label);
            bool hasSc = !isRightModifier && activeShortcutKeys.Contains(label);

            var tb = new TextBlock
            {
                Text = label == "Space" ? "" : label,
                FontSize = label.Length > 2 ? 10.5 : 11.5,
                FontWeight = hasSc ? FontWeights.SemiBold : FontWeights.Normal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            var cap = new Border
            {
                Width = w,
                Height = 28,
                Margin = new Thickness(0, 0, gap, 0),
                CornerRadius = new CornerRadius(5),
                BorderThickness = new Thickness(1, 1, 1, 2),
                Cursor = hasSc ? Cursors.Hand : Cursors.Arrow,
                Child = tb
            };
            styleKeycap(cap, hasSc, false);

            if (!isRightModifier)
            {
                if (!keycapMap.ContainsKey(label)) keycapMap[label] = new List<Border>();
                keycapMap[label].Add(cap);
            }

            if (hasSc)
            {
                string capturedKey = label;
                cap.MouseEnter += (s, ev) =>
                {
                    highlightKeys(new[] { capturedKey });
                };
                cap.MouseLeave += (s, ev) =>
                {
                    highlightKeys(null);
                };
            }

            rowPanel.Children.Add(cap);
        }
        kbRowsPanel.Children.Add(rowPanel);
    }

    kbRowsPanel.Children.Add(previewLabel);
    kbBox.Child = kbRowsPanel;
    PanelShortcutsContent.Children.Add(kbBox);

    var colsGrid = new Grid();
    string[][] columnGroupSets =
    {
        new[] { "Tệp & Tab", "Tra cứu & Cờ" },
        new[] { "Giao diện" },
        new[] { "Soạn thảo" }
    };
    for (int c = 0; c < columnGroupSets.Length; c++)
    {
        colsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var colPanel = new StackPanel { Margin = new Thickness(c == 0 ? 0 : 10, 0, c == columnGroupSets.Length - 1 ? 0 : 10, 0) };

        for (int gIdx = 0; gIdx < columnGroupSets[c].Length; gIdx++)
        {
            string grpName = columnGroupSets[c][gIdx];
            var grpHeader = new TextBlock
            {
                Text = grpName.ToUpperInvariant(),
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(4, gIdx > 0 ? 10 : 0, 0, 6)
            };
            grpHeader.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            colPanel.Children.Add(grpHeader);

            foreach (var sc in shortcuts)
            {
                if (sc.Group != grpName) continue;

                var rowItem = new Border
                {
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(6, 4, 6, 4),
                    Margin = new Thickness(0, 0, 0, 2),
                    Background = Brushes.Transparent,
                    Cursor = Cursors.Hand
                };

                var rowDock = new DockPanel();
                var keysPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(keysPanel, Dock.Left);

            for (int i = 0; i < sc.Keys.Length; i++)
            {
                if (i > 0)
                {
                    var plus = new TextBlock { Text = "+", FontSize = 10, Margin = new Thickness(2, 0, 2, 0), VerticalAlignment = VerticalAlignment.Center };
                    plus.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
                    keysPanel.Children.Add(plus);
                }
                var kBadge = new Border
                {
                    CornerRadius = new CornerRadius(4),
                    BorderThickness = new Thickness(1, 1, 1, 2),
                    Padding = new Thickness(5, 1, 5, 1),
                    Child = new TextBlock { Text = sc.Keys[i], FontSize = 10.5, FontWeight = FontWeights.SemiBold }
                };
                kBadge.SetResourceReference(Border.BackgroundProperty, "SurfaceCardInnerBrush");
                kBadge.SetResourceReference(Border.BorderBrushProperty, "BorderStandardBrush");
                ((TextBlock)kBadge.Child).SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                keysPanel.Children.Add(kBadge);
            }

            var descTb = new TextBlock
            {
                Text = sc.Desc,
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            descTb.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");

            rowDock.Children.Add(keysPanel);
            rowDock.Children.Add(descTb);
            rowItem.Child = rowDock;

            var capturedSc = sc;
            rowItem.MouseEnter += (s, ev) =>
            {
                rowItem.SetResourceReference(Border.BackgroundProperty, "SurfaceActiveBrush");
                highlightKeys(capturedSc.Keys);
                previewLabel.Text = string.Join(" + ", capturedSc.Keys) + ": " + capturedSc.Desc;
                previewLabel.Visibility = Visibility.Visible;
            };
            rowItem.MouseLeave += (s, ev) =>
            {
                rowItem.Background = Brushes.Transparent;
                highlightKeys(null);
                previewLabel.Text = "";
                previewLabel.Visibility = Visibility.Hidden;
            };

            colPanel.Children.Add(rowItem);
            }
        }

        Grid.SetColumn(colPanel, c);
        colsGrid.Children.Add(colPanel);
    }

    PanelShortcutsContent.Children.Add(colsGrid);
}

private List<Tuple<int, int>> _searchMatches = new List<Tuple<int, int>>();
private int _currentSearchMatchIndex = -1;

private bool _searchBarResizeHooked = false;
private void UpdateEditorSearchBarWidth()
{
    if (BorderEditorSearchBar == null) return;
    var parent = BorderEditorSearchBar.Parent as FrameworkElement;
    if (parent == null) return;

    if (!_searchBarResizeHooked)
    {
        _searchBarResizeHooked = true;
        parent.SizeChanged += (s, e) => UpdateEditorSearchBarWidth();
    }

    double availW = parent.ActualWidth;
    if (availW > 100)
    {
        double targetW = Math.Max(340, Math.Min(640, availW * 0.48));
        BorderEditorSearchBar.Width = targetW;
    }
}

private void OpenEditorSearchBar(bool showReplace)
{
    if (BorderEditorSearchBar == null) return;
    UpdateEditorSearchBarWidth();
    BorderEditorSearchBar.Visibility = Visibility.Visible;
    SetReplaceRowVisible(showReplace);

    if (TxtEditorContent != null && TxtEditorFind != null)
    {
        string sel = TxtEditorContent.SelectedText;
        if (!string.IsNullOrEmpty(sel) && sel.IndexOf('\n') < 0 && sel.IndexOf('\r') < 0 && sel.Length <= 120)
        {
            TxtEditorFind.Text = sel;
        }
    }

    UpdateEditorSearchMatches(true);
    Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
    {
        if (showReplace && TxtEditorFind != null && !string.IsNullOrEmpty(TxtEditorFind.Text) && TxtEditorReplace != null)
        {
            TxtEditorReplace.Focus();
            TxtEditorReplace.SelectAll();
        }
        else if (TxtEditorFind != null)
        {
            TxtEditorFind.Focus();
            TxtEditorFind.SelectAll();
        }
    }));
}

private void CloseEditorSearchBar()
{
    if (BorderEditorSearchBar != null) BorderEditorSearchBar.Visibility = Visibility.Collapsed;
    _searchMatches.Clear();
    _currentSearchMatchIndex = -1;
    if (TxtEditorContent != null)
    {
        TxtEditorContent.SetSearchHighlights(_searchMatches, -1);
        TxtEditorContent.Focus();
    }
}

private void SetReplaceRowVisible(bool visible)
{
    if (PanelEditorReplaceRow != null)
        PanelEditorReplaceRow.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
    if (BtnToggleReplaceRow != null)
        BtnToggleReplaceRow.Content = visible ? "▾" : "▸";
}

private void UpdateEditorSearchMatches(bool jumpToNearest)
{
    _searchMatches.Clear();
    _currentSearchMatchIndex = -1;

    string query = TxtEditorFind != null ? TxtEditorFind.Text : "";
    string text = TxtEditorContent != null ? TxtEditorContent.Text : "";

    if (!string.IsNullOrEmpty(query) && !string.IsNullOrEmpty(text))
    {
        bool matchCase = BtnFindMatchCase != null && BtnFindMatchCase.IsChecked == true;
        bool useRegex = BtnFindRegex != null && BtnFindRegex.IsChecked == true;

        try
        {
            if (useRegex)
            {
                var opts = matchCase ? System.Text.RegularExpressions.RegexOptions.None : System.Text.RegularExpressions.RegexOptions.IgnoreCase;
                var matches = System.Text.RegularExpressions.Regex.Matches(text, query, opts);
                foreach (System.Text.RegularExpressions.Match m in matches)
                {
                    if (m.Length > 0) _searchMatches.Add(Tuple.Create(m.Index, m.Length));
                }
            }
            else
            {
                var comp = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
                int idx = 0;
                while ((idx = text.IndexOf(query, idx, comp)) >= 0)
                {
                    _searchMatches.Add(Tuple.Create(idx, query.Length));
                    idx += query.Length;
                }
            }
        }
        catch
        {
            // Regex chưa hoàn chỉnh khi đang gõ
        }
    }

    if (_searchMatches.Count > 0)
    {
        if (jumpToNearest && TxtEditorContent != null)
        {
            int caret = TxtEditorContent.CaretOffset;
            _currentSearchMatchIndex = 0;
            for (int i = 0; i < _searchMatches.Count; i++)
            {
                if (_searchMatches[i].Item1 >= caret)
                {
                    _currentSearchMatchIndex = i;
                    break;
                }
            }
            ScrollToActiveSearchMatch(false);
        }
        else
        {
            _currentSearchMatchIndex = 0;
        }
    }

    RefreshSearchMatchUi();
}

private void RefreshSearchMatchUi()
{
    if (TxtFindMatchCount != null)
    {
        if (_searchMatches.Count == 0)
            TxtFindMatchCount.Text = "0 kết quả";
        else
            TxtFindMatchCount.Text = (_currentSearchMatchIndex + 1) + " / " + _searchMatches.Count;
    }
    if (TxtEditorContent != null)
        TxtEditorContent.SetSearchHighlights(_searchMatches, _currentSearchMatchIndex);
}

private void ScrollToActiveSearchMatch(bool selectInEditor)
{
    if (TxtEditorContent == null || _currentSearchMatchIndex < 0 || _currentSearchMatchIndex >= _searchMatches.Count) return;
    var match = _searchMatches[_currentSearchMatchIndex];
    var loc = TxtEditorContent.Document.GetLocation(match.Item1);
    TxtEditorContent.ScrollTo(loc.Line, loc.Column);
    if (selectInEditor)
    {
        TxtEditorContent.Select(match.Item1, match.Item2);
    }
}

private void NavigateSearchMatch(int delta)
{
    if (_searchMatches.Count == 0)
    {
        UpdateEditorSearchMatches(true);
        return;
    }
    _currentSearchMatchIndex = (_currentSearchMatchIndex + delta + _searchMatches.Count) % _searchMatches.Count;
    ScrollToActiveSearchMatch(false);
    RefreshSearchMatchUi();
}

private void ReplaceCurrentMatch()
{
    if (TxtEditorContent == null || _searchMatches.Count == 0) return;
    if (_currentSearchMatchIndex < 0 || _currentSearchMatchIndex >= _searchMatches.Count) _currentSearchMatchIndex = 0;

    var match = _searchMatches[_currentSearchMatchIndex];
    string replacement = TxtEditorReplace != null ? (TxtEditorReplace.Text ?? "") : "";
    TxtEditorContent.Document.Replace(match.Item1, match.Item2, replacement);
    TxtEditorContent.CaretOffset = match.Item1 + replacement.Length;
    UpdateEditorSearchMatches(true);
}

private void ReplaceAllMatches()
{
    if (TxtEditorContent == null || _searchMatches.Count == 0) return;
    string replacement = TxtEditorReplace != null ? (TxtEditorReplace.Text ?? "") : "";

    TxtEditorContent.Document.BeginUpdate();
    try
    {
        for (int i = _searchMatches.Count - 1; i >= 0; i--)
        {
            var m = _searchMatches[i];
            TxtEditorContent.Document.Replace(m.Item1, m.Item2, replacement);
        }
    }
    finally
    {
        TxtEditorContent.Document.EndUpdate();
    }
    UpdateEditorSearchMatches(false);
}

private void BtnToggleReplaceRow_Click(object sender, RoutedEventArgs e)
{
    bool isVisible = PanelEditorReplaceRow != null && PanelEditorReplaceRow.Visibility == Visibility.Visible;
    SetReplaceRowVisible(!isVisible);
}

private void TxtEditorFind_TextChanged(object sender, TextChangedEventArgs e)
{
    if (TxtEditorFindPlaceholder != null)
        TxtEditorFindPlaceholder.Visibility = string.IsNullOrEmpty(TxtEditorFind.Text) ? Visibility.Visible : Visibility.Collapsed;
    UpdateEditorSearchMatches(true);
}

private void TxtEditorFind_PreviewKeyDown(object sender, KeyEventArgs e)
{
    if (e.Key == Key.Enter)
    {
        e.Handled = true;
        NavigateSearchMatch(Keyboard.Modifiers == ModifierKeys.Shift ? -1 : 1);
    }
    else if (e.Key == Key.Escape)
    {
        e.Handled = true;
        CloseEditorSearchBar();
    }
}

private void TxtEditorReplace_TextChanged(object sender, TextChangedEventArgs e)
{
    if (TxtEditorReplacePlaceholder != null)
        TxtEditorReplacePlaceholder.Visibility = string.IsNullOrEmpty(TxtEditorReplace.Text) ? Visibility.Visible : Visibility.Collapsed;
}

private void TxtEditorReplace_PreviewKeyDown(object sender, KeyEventArgs e)
{
    if (e.Key == Key.Enter)
    {
        e.Handled = true;
        ReplaceCurrentMatch();
    }
    else if (e.Key == Key.Escape)
    {
        e.Handled = true;
        CloseEditorSearchBar();
    }
}

private void FindOption_Changed(object sender, RoutedEventArgs e)
{
    UpdateEditorSearchMatches(true);
}

private void BtnToolFind_Click(object sender, RoutedEventArgs e) { OpenEditorSearchBar(true); }
private void BtnFindPrev_Click(object sender, RoutedEventArgs e) { NavigateSearchMatch(-1); }
private void BtnFindNext_Click(object sender, RoutedEventArgs e) { NavigateSearchMatch(1); }
private void BtnFindClose_Click(object sender, RoutedEventArgs e) { CloseEditorSearchBar(); }
private void BtnReplaceOne_Click(object sender, RoutedEventArgs e) { ReplaceCurrentMatch(); }
private void BtnReplaceAll_Click(object sender, RoutedEventArgs e) { ReplaceAllMatches(); }

private void BtnHelpMenu_Click(object sender, RoutedEventArgs e)

{

ContextMenu helpMenu = new ContextMenu();

Style menuStyle = FindResource("VsContextMenuStyle") as Style;

if (menuStyle != null) helpMenu.Style = menuStyle;

MenuItem miShortcuts = CreateVsMenuItem("⌨", "Bảng phím tắt", "F1", (s, ev) => ShowModalShortcuts());

MenuItem miLog = CreateVsMenuItem("📜", "Nhật ký ứng dụng", (s, ev) =>

{

EtherEditorNative.Backend.Logger.OpenTodayLogFile();

});

MenuItem miFolder = CreateVsMenuItem("📁", "Mở thư mục ứng dụng", (s, ev) =>

{

try

{

System.Diagnostics.Process.Start("explorer.exe", AppDomain.CurrentDomain.BaseDirectory);

}

catch { }

});

string githubRepo = "AcidCarbonic/EtherEditor";

MenuItem miDiscord = CreateVsMenuItem("💬", "Discord", (s, ev) =>
{
    string discordUrl = "https://discord.gg/KpvzQd3uKp";
    if (string.IsNullOrWhiteSpace(discordUrl))
    {
        ShowNotification("Chưa cấu hình đường dẫn Discord.", "Discord", NotificationType.Info);
        return;
    }
    try { System.Diagnostics.Process.Start(discordUrl); } catch { }
});

MenuItem miGithub = CreateVsMenuItem("🐙", "GitHub", (s, ev) =>
{
    if (string.IsNullOrWhiteSpace(githubRepo))
    {
        ShowNotification("Chưa cấu hình đường dẫn GitHub.", "GitHub", NotificationType.Info);
        return;
    }
    try { System.Diagnostics.Process.Start("https://github.com/" + githubRepo.Trim('/')); } catch { }
});

MenuItem miUpdate = CreateVsMenuItem("🔄", "Kiểm tra cập nhật", async (s, ev) =>
{
    string currentVersion = "1.0.0";
    if (string.IsNullOrWhiteSpace(githubRepo))
    {
        ShowNotification("Chưa cấu hình GitHub repository.", "Kiểm tra cập nhật", NotificationType.Info);
        return;
    }

    string errMsg = null;
    string tagName = "";
    string htmlUrl = "https://github.com/" + githubRepo.Trim('/') + "/releases";
    string pkgUrl = "";
    bool isRarPkg = false;
    try
    {
        using (var client = new System.Net.Http.HttpClient())
        {
            client.Timeout = TimeSpan.FromSeconds(10);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("EtherEditor");
            string apiUrl = "https://api.github.com/repos/" + githubRepo.Trim('/') + "/releases/latest";
            string json = await client.GetStringAsync(apiUrl);
            var tagMatch = System.Text.RegularExpressions.Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
            if (tagMatch.Success) tagName = tagMatch.Groups[1].Value;
            var urlMatch = System.Text.RegularExpressions.Regex.Match(json, "\"html_url\"\\s*:\\s*\"([^\"]+)\"");
            if (urlMatch.Success) htmlUrl = urlMatch.Groups[1].Value;
            var rarMatch = System.Text.RegularExpressions.Regex.Match(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]+\\.rar)\"", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (rarMatch.Success)
            {
                pkgUrl = rarMatch.Groups[1].Value;
                isRarPkg = true;
            }
            else
            {
                var zipMatch = System.Text.RegularExpressions.Regex.Match(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]+\\.zip)\"", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (zipMatch.Success) pkgUrl = zipMatch.Groups[1].Value;
            }
        }
    }
    catch (Exception ex)
    {
        errMsg = ex.Message;
    }

    if (errMsg != null)
    {
        ShowNotification("Không thể kiểm tra cập nhật lúc này.", "Kiểm tra cập nhật", NotificationType.Warning);
        return;
    }

    string latestStr = tagName.TrimStart('v', 'V').Trim();
    Version latestVer, currVer;
    bool hasNewer = (Version.TryParse(latestStr, out latestVer) && Version.TryParse(currentVersion, out currVer))
        ? latestVer > currVer
        : (!string.IsNullOrEmpty(latestStr) && !string.Equals(latestStr, currentVersion, StringComparison.OrdinalIgnoreCase));

    if (hasNewer)
    {
        bool hasPkg = !string.IsNullOrEmpty(pkgUrl);
        var res = await ShowConfirmModalAsync(
            "Có bản cập nhật mới!",
            "Phiên bản mới: " + tagName + "\nPhiên bản hiện tại: " + currentVersion + (hasPkg ? "\n\nỨng dụng sẽ tự tải, giải nén và khởi động lại." : "\n\nBạn có muốn mở trang tải về trên GitHub không?"),
            hasPkg ? "Cập nhật ngay" : "Mở GitHub",
            "Để sau");
        if (res == MessageBoxResult.Yes)
        {
            if (!hasPkg)
            {
                try { System.Diagnostics.Process.Start(htmlUrl); } catch { }
                return;
            }
            string dlErr = null;
            string tempPkg = System.IO.Path.Combine(System.IO.Path.GetTempPath(), isRarPkg ? "EtherEditorUpdate.rar" : "EtherEditorUpdate.zip");
            try
            {
                using (var dlClient = new System.Net.Http.HttpClient())
                {
                    dlClient.Timeout = TimeSpan.FromMinutes(3);
                    dlClient.DefaultRequestHeaders.UserAgent.ParseAdd("EtherEditor");
                    byte[] data = await dlClient.GetByteArrayAsync(pkgUrl);
                    System.IO.File.WriteAllBytes(tempPkg, data);
                }
            }
            catch (Exception ex)
            {
                dlErr = ex.Message;
            }
            if (dlErr != null)
            {
                ShowNotification("Không thể tải gói cập nhật: " + dlErr, "Lỗi tải cập nhật", NotificationType.Error);
                return;
            }
            string appDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            string exePath = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
            string batPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ether_update.bat");
            string extractCmd = isRarPkg
                ? "if exist \"%ProgramFiles%\\WinRAR\\UnRAR.exe\" (\"%ProgramFiles%\\WinRAR\\UnRAR.exe\" x -o+ -y \"" + tempPkg + "\" \"" + appDir + "\\\") " +
                  "else if exist \"%ProgramFiles%\\WinRAR\\WinRAR.exe\" (\"%ProgramFiles%\\WinRAR\\WinRAR.exe\" x -ibck -o+ -y \"" + tempPkg + "\" \"" + appDir + "\\\") " +
                  "else if exist \"%ProgramFiles(x86)%\\WinRAR\\UnRAR.exe\" (\"%ProgramFiles(x86)%\\WinRAR\\UnRAR.exe\" x -o+ -y \"" + tempPkg + "\" \"" + appDir + "\\\") " +
                  "else if exist \"%ProgramFiles%\\7-Zip\\7z.exe\" (\"%ProgramFiles%\\7-Zip\\7z.exe\" x -y -o\"" + appDir + "\" \"" + tempPkg + "\") " +
                  "else (tar -xf \"" + tempPkg + "\" -C \"" + appDir + "\")\r\n"
                : "powershell -NoProfile -Command \"Expand-Archive -Path '" + tempPkg + "' -DestinationPath '" + appDir + "' -Force\"\r\n";
            string batContent = "@echo off\r\n" +
                "timeout /t 2 /nobreak >nul\r\n" +
                extractCmd +
                "del \"" + tempPkg + "\"\r\n" +
                "start \"\" \"" + exePath + "\"\r\n" +
                "del \"%~f0\"\r\n";
            System.IO.File.WriteAllText(batPath, batContent, System.Text.Encoding.Default);
            var psi = new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c \"" + batPath + "\"");
            psi.CreateNoWindow = true;
            psi.UseShellExecute = false;
            System.Diagnostics.Process.Start(psi);
            Application.Current.Shutdown();
        }
    }
    else
    {
        ShowNotification("Bạn đang sử dụng phiên bản mới nhất (" + currentVersion + ").", "Kiểm tra cập nhật", NotificationType.Success);
    }
});

helpMenu.Items.Add(miShortcuts);
helpMenu.Items.Add(miLog);
helpMenu.Items.Add(miFolder);
helpMenu.Items.Add(new Separator());
helpMenu.Items.Add(miDiscord);
helpMenu.Items.Add(miGithub);
helpMenu.Items.Add(miUpdate);

if (BtnHelpMenu != null)

{

helpMenu.PlacementTarget = BtnHelpMenu;

helpMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Custom;

helpMenu.CustomPopupPlacementCallback = delegate(Size popupSize, Size targetSize, Point offset)

{

return new System.Windows.Controls.Primitives.CustomPopupPlacement[]

{

new System.Windows.Controls.Primitives.CustomPopupPlacement(new Point(4, targetSize.Height), System.Windows.Controls.Primitives.PopupPrimaryAxis.Horizontal)

};

};

helpMenu.IsOpen = true;

}

}

private void BtnSearchMenu_Click(object sender, RoutedEventArgs e)

{

ShowModalLookup();

}

// --- MODAL DIALOGS CONTROLLER & HANDLERS ---

public void ShowModalSettings(string defaultTab = "display")

{

if (BorderModalAssistant != null) BorderModalAssistant.Visibility = Visibility.Collapsed;

AnimateShowModal(BorderModalSettings);

SwitchSettingsTab(string.IsNullOrEmpty(defaultTab) ? "display" : defaultTab);

if (TxtSettingBotUser != null && string.IsNullOrEmpty(TxtSettingBotUser.Text) && !string.IsNullOrEmpty(_currentBotUser))

{

TxtSettingBotUser.Text = _currentBotUser;

}

if (TxtSettingBotPass != null && string.IsNullOrEmpty(TxtSettingBotPass.Password) && !string.IsNullOrEmpty(_currentBotPassword))

{

TxtSettingBotPass.Password = _currentBotPassword;

}

ValidateBotAccountInput();

}

private void HeaderGroupSystem_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)

{

if (string.Equals(_currentSettingsTabKey, "display", StringComparison.OrdinalIgnoreCase)) return;

SwitchSettingsTab("display");

}

private void HeaderGroupWiki_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)

{

if (string.Equals(_currentSettingsTabKey, "wiki", StringComparison.OrdinalIgnoreCase)) return;

SwitchSettingsTab("wiki");

}

private string _currentSettingsTabKey = "";

private void BtnTabSetting_Click(object sender, RoutedEventArgs e)

{

Button btn = sender as Button;

if (btn == null || btn.Tag == null) return;

string tabKey = btn.Tag.ToString();

// Khóa nhấp: Nếu đang chọn mục này rồi thì không thực hiện lại

if (string.Equals(_currentSettingsTabKey, tabKey, StringComparison.OrdinalIgnoreCase)) return;

SwitchSettingsTab(tabKey);

}

private string _currentCategory = "";

private void AnimateSettingsPane(FrameworkElement pane)

{

if (pane == null) return;

pane.BeginAnimation(UIElement.OpacityProperty, null);

pane.RenderTransform = null;

pane.Opacity = 1.0;

}

private bool _isProgrammaticSettingsScroll = false;

private Button UpdateSettingsSidebarSelection(string tabKey)
{
_currentSettingsTabKey = tabKey;

Button activeBtn = null;
if (tabKey == "display") activeBtn = BtnTabSettingDisplay;
else if (tabKey == "update") activeBtn = BtnTabSettingUpdate;
else if (tabKey == "autosave") activeBtn = BtnTabSettingAutoSave;
else if (tabKey == "discord") activeBtn = BtnTabSettingDiscord;
else if (tabKey == "wiki") activeBtn = BtnTabSettingWiki;

SetTabButtonActive(BtnTabSettingDisplay, IconTabSettingDisplay, tabKey == "display");
SetTabButtonActive(BtnTabSettingUpdate, IconTabSettingUpdate, tabKey == "update");
SetTabButtonActive(BtnTabSettingAutoSave, IconTabSettingAutoSave, tabKey == "autosave");
SetTabButtonActive(BtnTabSettingDiscord, IconTabSettingDiscord, tabKey == "discord");
SetTabButtonActive(BtnTabSettingWiki, IconTabSettingWiki, tabKey == "wiki");

if (activeBtn != null)
{
    AnimateTabIndicatorTo(activeBtn, false);
}

return activeBtn;
}

private void ScrollSystemSettings_ScrollChanged(object sender, ScrollChangedEventArgs e)
{
if (_isProgrammaticSettingsScroll || _currentCategory != "system" || Math.Abs(e.VerticalChange) < 0.5) return;
if (ScrollSystemSettings == null || BorderModalSettings == null || BorderModalSettings.Visibility != Visibility.Visible) return;

try
{
    string detectedKey = "display";
    if (ScrollSystemSettings.ScrollableHeight > 0 && ScrollSystemSettings.VerticalOffset >= ScrollSystemSettings.ScrollableHeight - 24)
    {
        detectedKey = "discord";
    }
    else
    {
        double triggerY = Math.Max(160, Math.Min(260, ScrollSystemSettings.ViewportHeight * 0.42));
        var sections = new[]
        {
            new { Key = "display", Element = (FrameworkElement)PaneSettingDisplay },
            new { Key = "update", Element = (FrameworkElement)PaneSettingUpdate },
            new { Key = "autosave", Element = (FrameworkElement)PaneSettingAutoSave },
            new { Key = "discord", Element = (FrameworkElement)PaneSettingDiscord }
        };

        foreach (var sec in sections)
        {
            if (sec.Element == null || sec.Element.Visibility != Visibility.Visible) continue;
            Point pos = sec.Element.TransformToAncestor(ScrollSystemSettings).Transform(new Point(0, 0));
            if (pos.Y <= triggerY)
            {
                detectedKey = sec.Key;
            }
        }
    }

    if (!string.Equals(_currentSettingsTabKey, detectedKey, StringComparison.OrdinalIgnoreCase))
    {
        UpdateSettingsSidebarSelection(detectedKey);
    }
}
catch { }
}

private void SwitchSettingsTab(string tabKey)

{

bool isSystemActive = (tabKey == "display" || tabKey == "update" || tabKey == "autosave" || tabKey == "discord");

bool isWikiActive = (tabKey == "wiki");

if (PaneSettingGroupSystem != null) PaneSettingGroupSystem.Visibility = isSystemActive ? Visibility.Visible : Visibility.Collapsed;

if (PaneSettingWiki != null) PaneSettingWiki.Visibility = isWikiActive ? Visibility.Visible : Visibility.Collapsed;

// Accordion tree expansion: expand only sub-items of active category

if (TreeGroupSystem != null) TreeGroupSystem.Visibility = isSystemActive ? Visibility.Visible : Visibility.Collapsed;

if (TreeGroupWiki != null) TreeGroupWiki.Visibility = isWikiActive ? Visibility.Visible : Visibility.Collapsed;

SetCategoryHeaderActive(HeaderGroupSystem, IconHeaderGroupSystem, TxtHeaderGroupSystem, isSystemActive);

SetCategoryHeaderActive(HeaderGroupWiki, IconHeaderGroupWiki, TxtHeaderGroupWiki, isWikiActive);

// Hiển thị nối tiếp cả 4 mục hệ thống trong 1 trang cuộn chung; giữ BotPassword riêng biệt
if (PaneSettingDisplay != null) PaneSettingDisplay.Visibility = Visibility.Visible;
if (PaneSettingUpdate != null) PaneSettingUpdate.Visibility = Visibility.Visible;
if (PaneSettingAutoSave != null) PaneSettingAutoSave.Visibility = Visibility.Visible;
if (PaneSettingDiscord != null) PaneSettingDiscord.Visibility = Visibility.Visible;

FrameworkElement targetSection = null;
if (tabKey == "display") targetSection = PaneSettingDisplay;
else if (tabKey == "update") targetSection = PaneSettingUpdate;
else if (tabKey == "autosave") targetSection = PaneSettingAutoSave;
else if (tabKey == "discord") targetSection = PaneSettingDiscord;
else if (tabKey == "wiki") targetSection = PaneSettingWiki;

string newCategory = isSystemActive ? "system" : "wiki";
bool categoryChanged = (_currentCategory != newCategory);
_currentCategory = newCategory;

UpdateSettingsSidebarSelection(tabKey);

if (isSystemActive && ScrollSystemSettings != null)
{
    if (tabKey == "display" || targetSection == null)
    {
        _isProgrammaticSettingsScroll = true;
        try { ScrollSystemSettings.ScrollToTop(); }
        finally { _isProgrammaticSettingsScroll = false; }
    }
    else
    {
        FrameworkElement scrollTarget = targetSection;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            _isProgrammaticSettingsScroll = true;
            try
            {
                ScrollSystemSettings.UpdateLayout();
                var contentVisual = ScrollSystemSettings.Content as Visual;
                if (contentVisual != null)
                {
                    Point pos = scrollTarget.TransformToAncestor(contentVisual).Transform(new Point(0, 0));
                    ScrollSystemSettings.ScrollToVerticalOffset(Math.Max(0, pos.Y - 12));
                    ScrollSystemSettings.UpdateLayout();
                }
            }
            catch { }
            finally { _isProgrammaticSettingsScroll = false; }
        }), DispatcherPriority.Loaded);
    }
}

if (categoryChanged)
{
    AnimateSettingsPane(isSystemActive ? (FrameworkElement)PaneSettingGroupSystem : PaneSettingWiki);
}

}

public static void ApplyModernButtonCorner(Button btn, double cornerRadius)
{
    if (btn == null) return;
    var template = new ControlTemplate(typeof(Button));
    var borderFactory = new FrameworkElementFactory(typeof(Border));
    borderFactory.Name = "btnBorder";
    borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(cornerRadius));
    borderFactory.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
    borderFactory.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
    borderFactory.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
    borderFactory.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });

    var presenterFactory = new FrameworkElementFactory(typeof(ContentPresenter));
    presenterFactory.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
    presenterFactory.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);

    borderFactory.AppendChild(presenterFactory);
    template.VisualTree = borderFactory;
    btn.Template = template;
}

private void SetCategoryHeaderActive(Border headerBorder, System.Windows.Shapes.Path iconPath, TextBlock headerText, bool isActive)

{

if (headerBorder != null)

{

headerBorder.Background = Brushes.Transparent;

}

bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;

if (iconPath != null)

{

string colorStr = isActive 

? (isLight ? "#0284c7" : "#38bdf8") 

: (isLight ? "#64748b" : "#80848e");

iconPath.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colorStr));

}

if (headerText != null)

{

string colorStr = isActive 

? (isLight ? "#0f172a" : "#ffffff") 

: (isLight ? "#64748b" : "#80848e");

headerText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colorStr));

}

}

private void SetTabButtonActive(Button btn, System.Windows.Shapes.Path iconPath, bool isActive)

{

if (btn == null) return;

bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;

string fgColor = isActive

? (isLight ? "#0f172a" : "#ffffff")

: (isLight ? "#475569" : "#949ba4");

btn.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(fgColor));

btn.FontWeight = isActive ? FontWeights.Bold : FontWeights.Normal;

btn.Background = Brushes.Transparent;

btn.BorderBrush = Brushes.Transparent;

if (iconPath != null)

{

string iconColor = isActive 

? (isLight ? "#0284c7" : "#38bdf8") 

: (isLight ? "#64748b" : "#80848e");

iconPath.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(iconColor));

}

}

private void AnimateTabIndicatorTo(Button targetBtn, bool snapImmediately = false)

{

if (targetBtn == null || ActiveTabIndicatorTransform == null || SidebarNavContainer == null) return;

Dispatcher.BeginInvoke(new Action(() =>

{

try

{

SidebarNavContainer.UpdateLayout();

GeneralTransform transform = targetBtn.TransformToVisual(SidebarNavContainer);

Point pos = transform.Transform(new Point(0, 0));

double targetY = pos.Y;

if (snapImmediately)

{

ActiveTabIndicatorTransform.BeginAnimation(TranslateTransform.YProperty, null);

ActiveTabIndicatorTransform.Y = targetY;

}

else

{

DoubleAnimation anim = new DoubleAnimation

{

To = targetY,

Duration = TimeSpan.FromMilliseconds(200),

EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }

};

ActiveTabIndicatorTransform.BeginAnimation(TranslateTransform.YProperty, anim);

}

}

catch { }

}), DispatcherPriority.Loaded);

}

public class AppSettingsConfig

{

public string FontFamily { get; set; }

public string FontSize { get; set; }

public string LineHeight { get; set; }

public string UpdateInterval { get; set; }

public bool AutoScanRecent { get; set; }

public string AutoSaveInterval { get; set; }

public bool AutoSaveOnType { get; set; }

public bool EnableDiscordRpc { get; set; }

public bool PromptSaveOnExitApp { get; set; }

public string BotUser { get; set; }

public string BotPassword { get; set; }

public string CustomBatchPrompt { get; set; }

public List<string> ScannedFonts { get; set; }

public AppSettingsConfig()

{

FontFamily = "Segoe UI (Mặc định)";

FontSize = "14 (Mặc định)";

LineHeight = "1.6 (Mặc định)";

UpdateInterval = "10 phút (Mặc định)";

AutoScanRecent = true;

AutoSaveInterval = "5 phút (Mặc định)";

AutoSaveOnType = true;

EnableDiscordRpc = false;

PromptSaveOnExitApp = false;

BotUser = "";

BotPassword = "";

ScannedFonts = new List<string>();

}

}

private string _currentBotUser = "";

private string _currentBotPassword = "";

private bool _isLoadingSettings = false;

private string GetAppSettingsFilePath()

{

string baseDir = AppDomain.CurrentDomain.BaseDirectory;

return Path.Combine(baseDir, "app_settings.json");

}

private void LoadAppSettings()

{

_isLoadingSettings = true;

try

{

string settingsFile = GetAppSettingsFilePath();

if (!File.Exists(settingsFile)) return;

string json = File.ReadAllText(settingsFile, Encoding.UTF8);

if (string.IsNullOrWhiteSpace(json)) return;

JavaScriptSerializer serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

AppSettingsConfig config = serializer.Deserialize<AppSettingsConfig>(json);

if (config == null) return;

// Cache bot credentials early to prevent accidental erasure during combobox events

if (!string.IsNullOrWhiteSpace(config.BotUser))

{

_currentBotUser = config.BotUser;

}

if (!string.IsNullOrWhiteSpace(config.BotPassword))

{

_currentBotPassword = config.BotPassword;

}

// 1. Restore scanned fonts if present

if (config.ScannedFonts != null && config.ScannedFonts.Count > 0 && CmbFontFamily != null)

{

CmbFontFamily.Items.Clear();

foreach (string f in config.ScannedFonts)

{

if (!string.IsNullOrWhiteSpace(f))

{

CmbFontFamily.Items.Add(new ComboBoxItem { Content = f });

}

}

}

// 2. Restore FontFamily selection

if (!string.IsNullOrWhiteSpace(config.FontFamily) && CmbFontFamily != null)

{

if (config.FontFamily.Contains("Segoe UI (Mặc định)"))

{

config.FontFamily = "JetBrains Mono";

}

bool found = false;

for (int i = 0; i < CmbFontFamily.Items.Count; i++)

{

ComboBoxItem item = CmbFontFamily.Items[i] as ComboBoxItem;

if (item != null && item.Content != null)

{

string itemText = item.Content.ToString();

if (itemText.Equals(config.FontFamily, StringComparison.OrdinalIgnoreCase) ||

(config.FontFamily.Contains("(") && itemText.StartsWith(config.FontFamily.Split('(')[0].Trim(), StringComparison.OrdinalIgnoreCase)) ||

(itemText.Contains("(") && config.FontFamily.StartsWith(itemText.Split('(')[0].Trim(), StringComparison.OrdinalIgnoreCase)))

{

CmbFontFamily.SelectedIndex = i;

found = true;

break;

}

}

}

if (!found)

{

ComboBoxItem customItem = new ComboBoxItem { Content = config.FontFamily };

CmbFontFamily.Items.Insert(0, customItem);

CmbFontFamily.SelectedIndex = 0;

}

}

// 3. Restore FontSize selection

if (!string.IsNullOrWhiteSpace(config.FontSize) && CmbFontSize != null)

{

for (int i = 0; i < CmbFontSize.Items.Count; i++)

{

ComboBoxItem item = CmbFontSize.Items[i] as ComboBoxItem;

if (item != null && item.Content != null)

{

string itemText = item.Content.ToString();

if (itemText.Equals(config.FontSize, StringComparison.OrdinalIgnoreCase) ||

itemText.Split('(')[0].Trim().Equals(config.FontSize.Split('(')[0].Trim(), StringComparison.OrdinalIgnoreCase))

{

CmbFontSize.SelectedIndex = i;

break;

}

}

}

}

// 4. Restore LineHeight selection

if (!string.IsNullOrWhiteSpace(config.LineHeight) && CmbLineHeight != null)

{

for (int i = 0; i < CmbLineHeight.Items.Count; i++)

{

ComboBoxItem item = CmbLineHeight.Items[i] as ComboBoxItem;

if (item != null && item.Content != null)

{

string itemText = item.Content.ToString();

if (itemText.Equals(config.LineHeight, StringComparison.OrdinalIgnoreCase) ||

itemText.Split('(')[0].Trim().Equals(config.LineHeight.Split('(')[0].Trim(), StringComparison.OrdinalIgnoreCase))

{

CmbLineHeight.SelectedIndex = i;

break;

}

}

}

}

// 5. Restore UpdateInterval selection

if (!string.IsNullOrWhiteSpace(config.UpdateInterval) && CmbUpdateInterval != null)

{

for (int i = 0; i < CmbUpdateInterval.Items.Count; i++)

{

ComboBoxItem item = CmbUpdateInterval.Items[i] as ComboBoxItem;

if (item != null && item.Content != null)

{

string itemText = item.Content.ToString();

if (itemText.Equals(config.UpdateInterval, StringComparison.OrdinalIgnoreCase) ||

itemText.Split('(')[0].Trim().Equals(config.UpdateInterval.Split('(')[0].Trim(), StringComparison.OrdinalIgnoreCase))

{

CmbUpdateInterval.SelectedIndex = i;

break;

}

}

}

}

// 6. Restore AutoScanRecent

if (ChkAutoScanRecent != null)

{

ChkAutoScanRecent.IsChecked = config.AutoScanRecent;

}

// 7. Restore AutoSaveInterval selection

if (!string.IsNullOrWhiteSpace(config.AutoSaveInterval) && CmbAutoSaveInterval != null)

{

for (int i = 0; i < CmbAutoSaveInterval.Items.Count; i++)

{

ComboBoxItem item = CmbAutoSaveInterval.Items[i] as ComboBoxItem;

if (item != null && item.Content != null)

{

string itemText = item.Content.ToString();

if (itemText.Equals(config.AutoSaveInterval, StringComparison.OrdinalIgnoreCase) ||

itemText.Split('(')[0].Trim().Equals(config.AutoSaveInterval.Split('(')[0].Trim(), StringComparison.OrdinalIgnoreCase))

{

CmbAutoSaveInterval.SelectedIndex = i;

break;

}

}

}

}

// 8. Restore AutoSaveOnType

if (ChkAutoSaveOnType != null)

{

ChkAutoSaveOnType.IsChecked = config.AutoSaveOnType;

}

// 9. Restore BotUser and BotPassword

if (!string.IsNullOrWhiteSpace(_currentBotUser) && TxtSettingBotUser != null)

{

TxtSettingBotUser.Text = _currentBotUser;

}

if (!string.IsNullOrWhiteSpace(_currentBotPassword) && TxtSettingBotPass != null)

{

TxtSettingBotPass.Password = _currentBotPassword;

}

// 10. Restore Discord RPC state

if (ChkEnableDiscordRpc != null)

{

ChkEnableDiscordRpc.IsChecked = config.EnableDiscordRpc;

}

if (DiscordRpcService.Instance != null)

{

DiscordRpcService.Instance.IsEnabled = config.EnableDiscordRpc;

}

_customBatchPrompt = config.CustomBatchPrompt;

// Apply restored settings

ApplyFontSettingsToAssistantUI();

UpdateRecentChangesIntervalFromSettings();

UpdateAutoSaveIntervalFromSettings();

}

catch (Exception ex)

{

Console.WriteLine("LoadAppSettings error: " + ex.Message);

}

finally

{

_isLoadingSettings = false;

ValidateBotAccountInput();

UpdateSidebarActionButtonsState();

}

}

private void BtnScanFonts_Click(object sender, RoutedEventArgs e)

{

try

{

if (CmbFontFamily == null) return;

ComboBoxItem selItem = CmbFontFamily.SelectedItem as ComboBoxItem;

string currentSelected = (selItem != null && selItem.Content != null) ? selItem.Content.ToString() : "Consolas";

// Scan all system installed font families via WPF SystemFontFamilies

var installedFonts = System.Windows.Media.Fonts.SystemFontFamilies

.Select(f => f.Source)

.Where(f => !string.IsNullOrWhiteSpace(f))

.OrderBy(f => f)

.ToList();

if (installedFonts.Count > 0)

{

CmbFontFamily.Items.Clear();

int selectIndex = 0;

for (int i = 0; i < installedFonts.Count; i++)

{

string fontName = installedFonts[i];

var item = new ComboBoxItem { Content = fontName };

if (fontName.Equals(currentSelected, StringComparison.OrdinalIgnoreCase) ||

currentSelected.StartsWith(fontName, StringComparison.OrdinalIgnoreCase))

{

item.IsSelected = true;

selectIndex = i;

}

CmbFontFamily.Items.Add(item);

}

CmbFontFamily.SelectedIndex = selectIndex;

SaveSettingsInstantly();

ShowNotification(string.Format("Đã quét và nạp thành công {0} phông chữ hệ thống vào danh sách!", installedFonts.Count), "Quét Font Hệ Thống", NotificationType.Success);

}

}

catch (Exception ex)

{

ShowNotification("Không thể quét danh sách phông chữ: " + ex.Message, "Lỗi Quét Font", NotificationType.Error);

}

}

private bool _isSavingInstantly = false;

private static readonly Dictionary<string, string> _fontFallbacks = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
{
    { "JetBrains Mono", "JetBrains Mono, Cascadia Code, Fira Code, Consolas, Segoe UI, sans-serif" },
    { "Cascadia Code", "Cascadia Code, Cascadia Mono, Consolas, Segoe UI, sans-serif" },
    { "Fira Code", "Fira Code, Cascadia Code, Consolas, Segoe UI, sans-serif" },
    { "Bahnschrift", "Bahnschrift, Segoe UI, sans-serif" },
    { "Consolas", "Consolas, Courier New, monospace" },
    { "Inter", "Inter, Segoe UI, Roboto, sans-serif" },
    { "Segoe UI", "Segoe UI Variable Text, Segoe UI, Inter, Arial, sans-serif" }
};

private FontFamily GetSelectedAssistantFontFamily()
{
    return new FontFamily("Segoe UI, Arial, sans-serif");
}

private FontFamily GetSelectedEditorFontFamily()
{
    try
    {
        var item = CmbFontFamily != null ? CmbFontFamily.SelectedItem as ComboBoxItem : null;
        string raw = item != null && item.Content != null ? item.Content.ToString() : null;
        if (!string.IsNullOrWhiteSpace(raw))
        {
            string fontName = raw.Contains("(") ? raw.Split('(')[0].Trim() : raw.Trim();
            if (!string.IsNullOrEmpty(fontName))
            {
                string mapped;
                return new FontFamily(_fontFallbacks.TryGetValue(fontName, out mapped)
                    ? mapped
                    : (fontName + ", Segoe UI, Consolas, sans-serif"));
            }
        }
    }
    catch { }
    return new FontFamily("Segoe UI, Consolas, sans-serif");
}

private double GetSelectedAssistantFontSize()

{

try

{

if (CmbFontSize != null)

{

ComboBoxItem item = CmbFontSize.SelectedItem as ComboBoxItem;

if (item != null && item.Content != null)

{

string szStr = item.Content.ToString();

if (szStr.Contains("("))

{

szStr = szStr.Split('(')[0].Trim();

}

double sz = 0;

if (double.TryParse(szStr, out sz) && sz > 0)

{

return sz;

}

}

}

}

catch { }

return 12.5;

}

private double GetSelectedAssistantLineHeight()
{
    try
    {
        if (CmbLineHeight != null)
        {
            ComboBoxItem item = CmbLineHeight.SelectedItem as ComboBoxItem;
            if (item != null && item.Content != null)
            {
                string lhStr = item.Content.ToString();
                if (lhStr.Contains("("))
                {
                    lhStr = lhStr.Split('(')[0].Trim();
                }
                double lh = 0;
                if (double.TryParse(lhStr, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out lh) && lh > 0)
                {
                    return lh;
                }
            }
        }
    }
    catch { }
    return 1.6;
}

private void OnSettingChanged(object sender, RoutedEventArgs e)

{

if (_isLoadingSettings) return;

if (ChkEnableDiscordRpc != null && DiscordRpcService.Instance != null)

{

DiscordRpcService.Instance.IsEnabled = ChkEnableDiscordRpc.IsChecked == true;

}

SaveSettingsInstantly();

ApplyFontSettingsToAssistantUI();

UpdateRecentChangesIntervalFromSettings();

UpdateAutoSaveIntervalFromSettings();

UpdateSidebarActionButtonsState();

bool isAutoScan = ChkAutoScanRecent == null || ChkAutoScanRecent.IsChecked == true;

if (_recentChangesTimer != null)

{

if (isAutoScan)

{

if (!_recentChangesTimer.IsEnabled)

{

_recentChangesCountdown = _recentChangesInterval;

_recentChangesTimer.Start();

}

}

else

{

_recentChangesTimer.Stop();

if (TxtSyncTime != null) TxtSyncTime.Text = "Tắt";

}

}

}

private void ApplyFontSettingsToAssistantUI()

{

FontFamily selectedFont = GetSelectedAssistantFontFamily();

double selectedSize = GetSelectedAssistantFontSize();
double selectedLineHeight = GetSelectedAssistantLineHeight();

if (TxtEditorContent != null)
{
    TxtEditorContent.FontFamily = GetSelectedEditorFontFamily();
    TxtEditorContent.FontSize = selectedSize;
    TxtEditorContent.LineHeightScale = selectedLineHeight;
    TxtEditorContent.ApplyHighlighting();
}

if (TxtProseBatchSource != null) { TxtProseBatchSource.FontFamily = selectedFont; TxtProseBatchSource.FontSize = selectedSize; }
if (TxtProseBatchSourcePlaceholder != null) { TxtProseBatchSourcePlaceholder.FontFamily = selectedFont; TxtProseBatchSourcePlaceholder.FontSize = selectedSize; }
if (TxtProseBatchResult != null) { TxtProseBatchResult.FontFamily = selectedFont; TxtProseBatchResult.FontSize = selectedSize; }
if (TxtProseBatchResultPlaceholder != null) { TxtProseBatchResultPlaceholder.FontFamily = selectedFont; TxtProseBatchResultPlaceholder.FontSize = selectedSize; }

StackPanel[] stacks = new StackPanel[]

{

StackProseRows, StackWikilinkRows, StackRefRows,

StackInfoboxRows, StackTemplateRows, StackAutoRows, StackInterwikiRows, StackLookupResults

};

foreach (var stack in stacks)

{

if (stack == null) continue;

foreach (UIElement child in stack.Children)

{

UpdateElementFont(child, selectedFont, selectedSize);

}

}

}

private void UpdateElementFont(UIElement element, FontFamily font, double size)

{

if (element == null) return;

TextBlock tb = element as TextBlock;

if (tb != null)

{

if (tb.Text == null || !tb.Text.StartsWith("#"))

{

tb.FontFamily = font;

if (tb.FontSize >= 11.5) tb.FontSize = size;

}

return;

}

TextBox txt = element as TextBox;

if (txt != null)

{

txt.FontFamily = font;

if (txt.FontSize >= 11.5) txt.FontSize = size;

return;

}

Panel panel = element as Panel;

if (panel != null)

{

foreach (UIElement child in panel.Children)

{

UpdateElementFont(child, font, size);

}

return;

}

Border border = element as Border;

if (border != null && border.Child != null)

{

UpdateElementFont(border.Child, font, size);

return;

}

}

private void SaveSettingsInstantly()

{

if (_isSavingInstantly || _isLoadingSettings || !IsLoaded) return;

try

{

_isSavingInstantly = true;

AppSettingsConfig config = new AppSettingsConfig();

if (CmbFontFamily != null)

{

ComboBoxItem item = CmbFontFamily.SelectedItem as ComboBoxItem;

if (item != null && item.Content != null)

{

config.FontFamily = item.Content.ToString();

}

if (CmbFontFamily.Items.Count > 0)

{

foreach (object obj in CmbFontFamily.Items)

{

ComboBoxItem ci = obj as ComboBoxItem;

if (ci != null && ci.Content != null)

{

config.ScannedFonts.Add(ci.Content.ToString());

}

}

}

}

if (CmbFontSize != null)

{

ComboBoxItem item = CmbFontSize.SelectedItem as ComboBoxItem;

if (item != null && item.Content != null)

{

config.FontSize = item.Content.ToString();

}

}

if (CmbLineHeight != null)

{

ComboBoxItem item = CmbLineHeight.SelectedItem as ComboBoxItem;

if (item != null && item.Content != null)

{

config.LineHeight = item.Content.ToString();

}

}

if (CmbUpdateInterval != null)

{

ComboBoxItem item = CmbUpdateInterval.SelectedItem as ComboBoxItem;

if (item != null && item.Content != null)

{

config.UpdateInterval = item.Content.ToString();

}

}

if (ChkAutoScanRecent != null)

{

config.AutoScanRecent = ChkAutoScanRecent.IsChecked == true;

}

if (CmbAutoSaveInterval != null)

{

ComboBoxItem item = CmbAutoSaveInterval.SelectedItem as ComboBoxItem;

if (item != null && item.Content != null)

{

config.AutoSaveInterval = item.Content.ToString();

}

}

if (ChkAutoSaveOnType != null)

{

config.AutoSaveOnType = ChkAutoSaveOnType.IsChecked == true;

}

if (ChkEnableDiscordRpc != null)

{

config.EnableDiscordRpc = ChkEnableDiscordRpc.IsChecked == true;

}

if (TxtSettingBotUser != null && !string.IsNullOrWhiteSpace(TxtSettingBotUser.Text))

{

_currentBotUser = TxtSettingBotUser.Text.Trim();

}

config.BotUser = _currentBotUser ?? "";
config.CustomBatchPrompt = _customBatchPrompt;

if (TxtSettingBotPass != null && !string.IsNullOrWhiteSpace(TxtSettingBotPass.Password))

{

_currentBotPassword = TxtSettingBotPass.Password.Trim();

}

config.BotPassword = _currentBotPassword ?? "";

JavaScriptSerializer serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

string json = serializer.Serialize(config);

File.WriteAllText(GetAppSettingsFilePath(), json, Encoding.UTF8);

}

catch (Exception ex)

{

Console.WriteLine("Auto-save settings error: " + ex.Message);

}

finally

{

_isSavingInstantly = false;

}

}

private bool ValidateBotAccountInput()

{

if (TxtSettingBotUser == null || TxtSettingBotPass == null) return false;

string botUser = TxtSettingBotUser.Text != null ? TxtSettingBotUser.Text.Trim() : "";

string botPass = TxtSettingBotPass.Password != null ? TxtSettingBotPass.Password : "";

bool isUserEmpty = string.IsNullOrEmpty(botUser);

bool isPassEmpty = string.IsNullOrEmpty(botPass);

if (TxtBotPassPlaceholder != null)
{
    TxtBotPassPlaceholder.Visibility = isPassEmpty ? Visibility.Visible : Visibility.Collapsed;
}

// Cả 2 đều rỗng: người dùng chưa điền -> ẩn cảnh báo và vô hiệu hóa nút lưu

if (isUserEmpty && isPassEmpty)

{

if (TxtBotUserValidation != null) TxtBotUserValidation.Visibility = Visibility.Collapsed;

if (TxtBotPassValidation != null) TxtBotPassValidation.Visibility = Visibility.Collapsed;

bool hadSavedBot = !string.IsNullOrEmpty(_currentBotUser) || !string.IsNullOrEmpty(_currentBotPassword);

if (BtnSaveBotAccount != null) BtnSaveBotAccount.IsEnabled = hadSavedBot;

return hadSavedBot;

}

// Kiểm tra định dạng Bot User:

// MediaWiki Bot Password account có format: Username@BotName

bool isUserValid = !isUserEmpty && !botUser.Contains(" ");

if (botUser.Contains("@"))

{

int atIndex = botUser.IndexOf('@');

isUserValid = (atIndex > 0 && atIndex < botUser.Length - 1 && botUser.IndexOf('@', atIndex + 1) == -1);

}

// Kiểm tra Bot Password:

// - Không chứa khoảng trắng

// - Tối thiểu 8 ký tự

bool isPassValid = !isPassEmpty && !botPass.Contains(" ") && botPass.Length >= 8;

if (TxtBotUserValidation != null)

{

TxtBotUserValidation.Visibility = (!isUserEmpty && !isUserValid) ? Visibility.Visible : Visibility.Collapsed;

}

if (TxtBotPassValidation != null)

{

TxtBotPassValidation.Visibility = (!isPassEmpty && !isPassValid) ? Visibility.Visible : Visibility.Collapsed;

}

bool canSave = isUserValid && isPassValid;

if (BtnSaveBotAccount != null)

{

BtnSaveBotAccount.IsEnabled = canSave;

}

return canSave;

}

private void TxtSettingBotAccount_Changed(object sender, RoutedEventArgs e)

{

if (_isLoadingSettings) return;

if (TxtBotSaveStatus != null)

{

TxtBotSaveStatus.Visibility = Visibility.Collapsed;

}

ValidateBotAccountInput();

}

private void BtnSaveBotAccount_Click(object sender, RoutedEventArgs e)

{

if (!ValidateBotAccountInput()) return;

if (TxtSettingBotUser != null)

{

_currentBotUser = TxtSettingBotUser.Text != null ? TxtSettingBotUser.Text.Trim() : "";

}

if (TxtSettingBotPass != null)

{

_currentBotPassword = TxtSettingBotPass.Password != null ? TxtSettingBotPass.Password.Trim() : "";

}

SaveSettingsInstantly();

UpdateSidebarActionButtonsState();

if (TxtBotSaveStatus != null)

{

TxtBotSaveStatus.Text = "✓ Đã lưu tài khoản Bot thành công!";

TxtBotSaveStatus.Visibility = Visibility.Visible;

DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };

timer.Tick += (s, args) =>

{

timer.Stop();

if (TxtBotSaveStatus != null) TxtBotSaveStatus.Visibility = Visibility.Collapsed;

};

timer.Start();

}

ShowNotification("Đã lưu thông tin tài khoản Bot Wiki thành công!", "Cài đặt Wiki", NotificationType.Success);

}

public enum NotificationType

{

Info,

Success,

Warning,

Error

}

public void ShowNotification(string message, string title = "Thông báo", NotificationType type = NotificationType.Info, int durationMs = 3500, string actionText = null, Action onAction = null)

{

if (!Dispatcher.CheckAccess())

{

Dispatcher.BeginInvoke(new Action(() => ShowNotification(message, title, type, durationMs, actionText, onAction)));

return;

}

if (NotificationToastContainer == null) return;

// 1. Quản lý số lượng toast tối đa (giới hạn tối đa 4 toast cùng lúc để tránh che khuất màn hình)

while (NotificationToastContainer.Children.Count >= 4)

{

NotificationToastContainer.Children.RemoveAt(0);

}

bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;

string iconData;

string accentColor;

string badgeBg;

switch (type)

{

case NotificationType.Success:

iconData = "M9 16.17L4.83 12l-1.42 1.41L9 19 21 7l-1.41-1.41z";

accentColor = isLight ? "#16a34a" : "#10b981";

badgeBg = isLight ? "#dcfce7" : "#064e3b";

break;

case NotificationType.Warning:

iconData = "M1 21h22L12 2 1 21zm12-3h-2v-2h2v2zm0-4h-2v-4h2v4z";

accentColor = isLight ? "#d97706" : "#f59e0b";

badgeBg = isLight ? "#fef3c7" : "#78350f";

break;

case NotificationType.Error:

iconData = "M12 2C6.48 2 2 6.48 2 12s4.48 10 10 10 10-4.48 10-10S17.52 2 12 2zm1 15h-2v-2h2v2zm0-4h-2V7h2v6z";

accentColor = isLight ? "#dc2626" : "#ef4444";

badgeBg = isLight ? "#fee2e2" : "#7f1d1d";

break;

case NotificationType.Info:

default:

iconData = "M12 2C6.48 2 2 6.48 2 12s4.48 10 10 10 10-4.48 10-10S17.52 2 12 2zm1 15h-2v-6h2v6zm0-8h-2V7h2v2z";

accentColor = isLight ? "#0284c7" : "#38bdf8";

badgeBg = isLight ? "#e0f2fe" : "#0c4a6e";

break;

}

Border toastBorder = new Border

{

Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#ffffff" : "#18181b")),

BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#e2e8f0" : "#27272a")),

BorderThickness = new Thickness(1),

CornerRadius = new CornerRadius(8),

Padding = new Thickness(0),

Margin = new Thickness(0, 8, 0, 0),

MinWidth = 290,

MaxWidth = 440,

Opacity = 0,

ClipToBounds = true,

RenderTransform = new TranslateTransform(40, 0),

Effect = new System.Windows.Media.Effects.DropShadowEffect

{

Color = isLight ? (Color)ColorConverter.ConvertFromString("#64748b") : Colors.Black,

Direction = 315,

ShadowDepth = isLight ? 2 : 4,

BlurRadius = 16,

Opacity = isLight ? 0.18 : 0.5

}

};

Grid toastOuterGrid = new Grid();

Grid toastContentGrid = new Grid

{

Margin = new Thickness(12, 10, 12, 12)

};

toastContentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // 0: Left Accent

toastContentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // 1: Icon Badge

toastContentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // 2: Text & Action

toastContentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // 3: Close Button

// 1. Dải màu định danh (Left Accent Bar)

Border leftAccentBar = new Border

{

Width = 3.5,

CornerRadius = new CornerRadius(1.75),

Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(accentColor)),

Margin = new Thickness(0, 0, 10, 0),

VerticalAlignment = VerticalAlignment.Stretch

};

Grid.SetColumn(leftAccentBar, 0);

toastContentGrid.Children.Add(leftAccentBar);

// 2. Icon circle badge

Border iconBadge = new Border

{

Width = 26,

Height = 26,

CornerRadius = new CornerRadius(13),

Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(badgeBg)),

Margin = new Thickness(0, 1, 10, 0),

VerticalAlignment = VerticalAlignment.Top

};

System.Windows.Shapes.Path iconPath = new System.Windows.Shapes.Path

{

Data = Geometry.Parse(iconData),

Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(accentColor)),

Width = 13,

Height = 13,

Stretch = Stretch.Uniform,

HorizontalAlignment = HorizontalAlignment.Center,

VerticalAlignment = VerticalAlignment.Center

};

iconBadge.Child = iconPath;

Grid.SetColumn(iconBadge, 1);

toastContentGrid.Children.Add(iconBadge);

// 3. Khối nội dung văn bản & Nút thao tác

StackPanel textPanel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };

if (!string.IsNullOrWhiteSpace(title))

{

TextBlock titleBlock = new TextBlock

{

Text = title,

Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(accentColor)),

FontSize = 12.5,

FontWeight = FontWeights.Bold,

Margin = new Thickness(0, 0, 0, 2)

};

textPanel.Children.Add(titleBlock);

}

TextBlock msgBlock = new TextBlock

{

Text = message,

Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#334155" : "#e4e4e7")),

FontSize = 12,

TextWrapping = TextWrapping.Wrap,

LineHeight = 17

};

textPanel.Children.Add(msgBlock);

Action dismissAction = null;

if (!string.IsNullOrEmpty(actionText) && onAction != null)

{

Button actionBtn = new Button

{

Content = actionText + "  →",

FontSize = 11,

FontWeight = FontWeights.SemiBold,

Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(accentColor)),

Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(badgeBg)),

BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(accentColor)),

BorderThickness = new Thickness(0.8),

Padding = new Thickness(8, 2, 8, 2),

Margin = new Thickness(0, 6, 0, 0),

Cursor = Cursors.Hand,

HorizontalAlignment = HorizontalAlignment.Left

};

ApplyModernButtonCorner(actionBtn, 4);

actionBtn.Click += (s, e) =>

{

e.Handled = true;

try { onAction(); } catch { }

if (dismissAction != null) dismissAction();

};

textPanel.Children.Add(actionBtn);

}

Grid.SetColumn(textPanel, 2);

toastContentGrid.Children.Add(textPanel);

// 4. Nút đóng (X)

Border closeBtn = new Border

{

Width = 20,

Height = 20,

CornerRadius = new CornerRadius(4),

Background = Brushes.Transparent,

Margin = new Thickness(8, 0, 0, 0),

VerticalAlignment = VerticalAlignment.Top,

Cursor = Cursors.Hand

};

System.Windows.Shapes.Path closeIcon = new System.Windows.Shapes.Path

{

Data = Geometry.Parse("M19 6.41L17.59 5 12 10.59 6.41 5 5 6.41 10.59 12 5 17.59 6.41 19 12 13.41 17.59 19 19 17.59 13.41 12z"),

Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#94a3b8" : "#71717a")),

Width = 10,

Height = 10,

Stretch = Stretch.Uniform,

HorizontalAlignment = HorizontalAlignment.Center,

VerticalAlignment = VerticalAlignment.Center

};

closeBtn.Child = closeIcon;

closeBtn.MouseEnter += (s, e) => closeIcon.Fill = isLight ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0f172a")) : Brushes.White;

closeBtn.MouseLeave += (s, e) => closeIcon.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#94a3b8" : "#71717a"));

Grid.SetColumn(closeBtn, 3);

toastContentGrid.Children.Add(closeBtn);

toastOuterGrid.Children.Add(toastContentGrid);

// 5. Thanh tiến trình đếm ngược (Countdown Progress Bar ở mép dưới)

ScaleTransform progressScale = new ScaleTransform(1.0, 1.0);

Border progressBar = new Border

{

Height = 2.5,

Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(accentColor)),

Opacity = 0.85,

VerticalAlignment = VerticalAlignment.Bottom,

HorizontalAlignment = HorizontalAlignment.Stretch,

RenderTransformOrigin = new Point(0, 0.5),

RenderTransform = progressScale

};

toastOuterGrid.Children.Add(progressBar);

toastBorder.Child = toastOuterGrid;

bool isDismissing = false;

dismissAction = () =>

{

if (isDismissing) return;

isDismissing = true;

try

{

DoubleAnimation fadeOut = new DoubleAnimation(0, TimeSpan.FromMilliseconds(200));

DoubleAnimation slideOut = new DoubleAnimation(40, TimeSpan.FromMilliseconds(200));

fadeOut.Completed += (s, e) =>

{

try { NotificationToastContainer.Children.Remove(toastBorder); } catch { }

};

toastBorder.BeginAnimation(UIElement.OpacityProperty, fadeOut);

toastBorder.RenderTransform.BeginAnimation(TranslateTransform.XProperty, slideOut);

}

catch

{

try { NotificationToastContainer.Children.Remove(toastBorder); } catch { }

}

};

closeBtn.MouseLeftButtonDown += (s, e) =>

{

e.Handled = true;

dismissAction();

};

toastBorder.MouseLeftButtonDown += (s, e) =>

{

e.Handled = true;

if (onAction != null)

{

try { onAction(); } catch { }

}

dismissAction();

};

NotificationToastContainer.Children.Add(toastBorder);

// Hiệu ứng trượt vào (Slide-in)

DoubleAnimation fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(250))

{

EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }

};

DoubleAnimation slideIn = new DoubleAnimation(40, 0, TimeSpan.FromMilliseconds(250))

{

EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }

};

toastBorder.BeginAnimation(UIElement.OpacityProperty, fadeIn);

toastBorder.RenderTransform.BeginAnimation(TranslateTransform.XProperty, slideIn);

// Hiệu ứng thanh tiến trình đếm ngược

DoubleAnimation progressAnim = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(durationMs));

progressScale.BeginAnimation(ScaleTransform.ScaleXProperty, progressAnim);

// Auto dismiss timer

DispatcherTimer timer = new DispatcherTimer();

timer.Interval = TimeSpan.FromMilliseconds(durationMs);

timer.Tick += (s, e) =>

{

timer.Stop();

dismissAction();

};

timer.Start();

// Rê chuột vào: tạm dừng đếm ngược để người dùng đọc thông tin

toastBorder.MouseEnter += (s, e) =>

{

timer.Stop();

progressScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);

};

// Rời chuột ra: đếm ngược 1.5s rồi đóng

toastBorder.MouseLeave += (s, e) =>

{

timer.Interval = TimeSpan.FromMilliseconds(1500);

timer.Start();

DoubleAnimation resumeAnim = new DoubleAnimation(progressScale.ScaleX, 0, TimeSpan.FromMilliseconds(1500));

progressScale.BeginAnimation(ScaleTransform.ScaleXProperty, resumeAnim);

};

}

// Glossary and Lookup side panel are in partial class TranslateView.Lookup.cs

private void TxtTitleEn_TextChanged(object sender, TextChangedEventArgs e)

{

if (_activeTab != null && TxtTitleEn != null)

{

_activeTab.TitleEn = TxtTitleEn.Text;

}

            UpdateSidebarActionButtonsState();
            UpdateDiscordRpcStatus();
        }

private void TxtTitleVi_TextChanged(object sender, TextChangedEventArgs e)

{

if (_activeTab != null && TxtTitleVi != null)

{

_activeTab.TitleVi = TxtTitleVi.Text;

}

            UpdateSidebarActionButtonsState();
            UpdateDiscordRpcStatus();
        }

        private async void BtnCheckViExists_Click(object sender, RoutedEventArgs e)
        {
            string titleVi = TxtTitleVi != null ? (TxtTitleVi.Text ?? "").Trim() : "";
            if (string.IsNullOrEmpty(titleVi))
            {
                ShowNotification("Vui lòng nhập tên bài tiếng Việt trước khi kiểm tra!", "Kiểm tra Wiki VI", NotificationType.Warning);
                return;
            }
            string gameId = GetSelectedGameId();
            string gameName = GetSelectedGameDisplayName();
            if (BtnCheckViExists != null) { BtnCheckViExists.IsEnabled = false; BtnCheckViExists.Opacity = 0.6; }
            try
            {
                var checkRes = await _recentChangesService.CheckWikiViPageExistsAsync(gameId, titleVi);
                if (checkRes.Exists)
                {
                    ShowNotification(string.Format("Trang '{0}' ĐÃ TỒN TẠI trên Wiki VI ({1}).", checkRes.NormalizedTitle ?? titleVi, gameName), "Kiểm tra Wiki VI", NotificationType.Warning);
                }
                else
                {
                    ShowNotification(string.Format("Trang '{0}' CHƯA TỒN TẠI trên Wiki VI ({1}).", titleVi, gameName), "Kiểm tra Wiki VI", NotificationType.Success);
                }
            }
            catch (Exception ex)
            {
                ShowNotification("Lỗi kiểm tra Wiki VI: " + ex.Message, "Kiểm tra Wiki VI", NotificationType.Error);
            }
            finally
            {
                if (BtnCheckViExists != null) { BtnCheckViExists.IsEnabled = true; BtnCheckViExists.Opacity = 1.0; }
            }
        }

private void BadgeBotPass_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)

{

ShowModalSettings("wiki");

}

public bool IsBotPasswordConfigured()

{

string pass = !string.IsNullOrEmpty(_currentBotPassword)

? _currentBotPassword.Trim()

: (TxtSettingBotPass != null ? TxtSettingBotPass.Password.Trim() : "");

string user = !string.IsNullOrEmpty(_currentBotUser)

? _currentBotUser.Trim()

: (TxtSettingBotUser != null ? TxtSettingBotUser.Text.Trim() : "");

if (string.IsNullOrEmpty(pass) || pass == "••••••••••••••••") return false;

if (string.IsNullOrEmpty(user) || user == "TenBot@MatKhauBot") return false;

return true;

}

public static string ExtractTitleFromUrlOrInput(string input)

{

if (string.IsNullOrWhiteSpace(input)) return "";

string trimmed = input.Trim();

// Neu paste nguyen link URL Fandom thi tu dong tach tieu de

if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || 

trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || 

trimmed.Contains(".fandom.com/") ||

trimmed.Contains("/wiki/"))

{

try

{

int wikiIdx = trimmed.IndexOf("/wiki/", StringComparison.OrdinalIgnoreCase);

if (wikiIdx >= 0)

{

string sub = trimmed.Substring(wikiIdx + 6);

int qIdx = sub.IndexOfAny(new char[] { '?', '#' });

if (qIdx >= 0)

{

sub = sub.Substring(0, qIdx);

}

sub = Uri.UnescapeDataString(sub);

sub = sub.Replace('_', ' ').Trim();

if (!string.IsNullOrEmpty(sub)) return sub;

}

}

catch { }

}

return trimmed.Replace('_', ' ').Trim();

}

public void UpdateSidebarActionButtonsState()

{

if (!Dispatcher.CheckAccess())

{

Dispatcher.BeginInvoke(new Action(UpdateSidebarActionButtonsState));

return;

}

bool hasBotPass = IsBotPasswordConfigured();

// 1. Cap nhat Badge BotPass tren Status Bar

if (DotBotPass != null)

{

DotBotPass.Fill = hasBotPass

? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2ecc71"))

: new SolidColorBrush((Color)ColorConverter.ConvertFromString("#e74c3c"));

}

if (PathBotPassIcon != null)

{

PathBotPassIcon.Data = hasBotPass ? _geoBotPassCheck : _geoBotPassCross;

}

if (TxtBotPassBadge != null)

{

TxtBotPassBadge.Text = "BotPass";

}

if (BadgeBotPass != null)

{

BadgeBotPass.ToolTip = hasBotPass

? "BotPassword đã được cấu hình. Bấm để mở Cài đặt!"

: "Chưa cấu hình BotPassword! Bấm để mở Cài đặt và nhập tài khoản Bot.";

}

// 2. Nut Nhap bai tu Wiki EN (BtnFetchEn)

string rawTitleEn = TxtTitleEn != null ? TxtTitleEn.Text.Trim() : "";

string titleEn = ExtractTitleFromUrlOrInput(rawTitleEn);

bool hasTitleEn = !string.IsNullOrEmpty(titleEn) && titleEn != "Hãy nhập tên bài viết..." && titleEn != "Hãy nhập tên một bài viết hoặc link..." && titleEn != "Tên bài Anh...";

bool canFetchEn = hasBotPass && hasTitleEn;

if (BtnFetchEn != null)

{

BtnFetchEn.IsEnabled = canFetchEn;

BtnFetchEn.Opacity = canFetchEn ? 1.0 : 0.45;

if (!hasBotPass)

{

BtnFetchEn.ToolTip = "Vui lòng nhập BotPassword trong Cài đặt (bấm badge BotPass ở góc dưới) để kích hoạt tải bài!";

}

else if (!hasTitleEn)

{

BtnFetchEn.ToolTip = "Vui lòng nhập tên một bài viết hoặc link trước khi tải!";

}

else

{

BtnFetchEn.ToolTip = string.Format("Tải dữ liệu bài viết '{0}' từ Wiki EN", titleEn);

}

}

// 3. Nut Tai bai len / Dang bai Wiki VI (BtnPublishVi)

string rawTitleVi = TxtTitleVi != null ? TxtTitleVi.Text.Trim() : "";

string titleVi = ExtractTitleFromUrlOrInput(rawTitleVi);

bool hasTitleVi = !string.IsNullOrEmpty(titleVi) && titleVi != "Hãy nhập tên bài viết..." && titleVi != "Hãy nhập tên một bài viết hoặc link..." && titleVi != "Tên bài Việt...";

bool canPublishVi = hasBotPass && hasTitleVi;

if (BtnPublishVi != null)

{

BtnPublishVi.IsEnabled = canPublishVi;

BtnPublishVi.Opacity = canPublishVi ? 1.0 : 0.45;

if (!hasBotPass)

{

BtnPublishVi.ToolTip = "Vui lòng nhập BotPassword trong Cài đặt (bấm badge BotPass ở góc dưới) để kích hoạt đăng bài!";

}

else if (!hasTitleVi)

{

BtnPublishVi.ToolTip = "Vui lòng nhập tên một bài viết hoặc link (tự động trích xuất từ Other Languages) trước khi đăng bài!";

}

else

{

BtnPublishVi.ToolTip = string.Format("Đăng tải bài viết '{0}' lên Wiki VI / Lưu tệp", titleVi);

}

}

}

public string GetSelectedGameDisplayName()

{

if (CmbGameSelect != null)

{

var item = CmbGameSelect.SelectedItem as ComboBoxItem;

if (item != null && item.Content != null)

{

return item.Content.ToString();

}

}

string id = GetSelectedGameId();

if (id == "hsr") return "Honkai: Star Rail";

if (id == "genshin") return "Genshin Impact";

if (id == "zzz") return "Zenless Zone Zero";

return "Honkai: Star Rail";

}

#region Article Input Mode & Queue System

private void UpdateQueueStatusUI()

{

if (PanelQueueControls != null)

{

PanelQueueControls.Visibility = Visibility.Visible;

}

if (_articleQueue == null || _articleQueue.Count == 0)

{

if (TxtQueueCounter != null) TxtQueueCounter.Text = "Hàng đợi (0)";

if (BtnQueuePrev != null)

{

BtnQueuePrev.IsEnabled = false;

BtnQueuePrev.Opacity = 0.35;

}

if (BtnQueueNext != null)

{

BtnQueueNext.IsEnabled = false;

BtnQueueNext.Opacity = 0.35;

}

}

else

{

int displayIdx = _currentQueueIndex >= 0 ? (_currentQueueIndex + 1) : 0;

if (TxtQueueCounter != null)

{

TxtQueueCounter.Text = string.Format("Hàng đợi ({0}/{1})", displayIdx, _articleQueue.Count);

}

if (BtnQueuePrev != null)

{

bool canPrev = _currentQueueIndex > 0;

BtnQueuePrev.IsEnabled = canPrev;

BtnQueuePrev.Opacity = canPrev ? 1.0 : 0.35;

}

if (BtnQueueNext != null)

{

bool canNext = _currentQueueIndex < _articleQueue.Count - 1;

BtnQueueNext.IsEnabled = canNext;

BtnQueueNext.Opacity = canNext ? 1.0 : 0.35;

}

}

}

private void AdvanceQueueTo(int newIndex)

{

if (_articleQueue == null || newIndex < 0 || newIndex >= _articleQueue.Count) return;

_currentQueueIndex = newIndex;

string title = _articleQueue[_currentQueueIndex].Trim();

            if (TxtTitleEn != null)
            {
                TxtTitleEn.Text = title;
            }
            if (TxtTitleVi != null)
            {
                string viTitle = LookupSingleTerm(title);
                TxtTitleVi.Text = !string.IsNullOrEmpty(viTitle) ? viTitle : "";
            }
            UpdateQueueStatusUI();

SaveTabSession();

}

private void BtnQueueNext_Click(object sender, RoutedEventArgs e)

{

if (_articleQueue == null || _articleQueue.Count == 0)

{

BtnOpenQueueModal_Click(this, null);

return;

}

int nextIdx = _currentQueueIndex + 1;

if (nextIdx >= _articleQueue.Count)

{

ShowNotification("Đã tới bài cuối cùng trong hàng đợi!", "Hàng Đợi", NotificationType.Info);

return;

}

AdvanceQueueTo(nextIdx);

}

private void BtnQueuePrev_Click(object sender, RoutedEventArgs e)

{

if (_articleQueue == null || _articleQueue.Count == 0 || _currentQueueIndex <= 0) return;

AdvanceQueueTo(_currentQueueIndex - 1);

}

private void BtnOpenQueueModal_Click(object sender, RoutedEventArgs e)

{

if (TxtQueueInput != null)

{

TxtQueueInput.Text = _articleQueue != null ? string.Join(Environment.NewLine, _articleQueue) : "";

}

UpdateQueueModalLineCount();

AnimateShowModal(BorderModalQueue);

}

private void BtnCloseQueueModal_Click(object sender, RoutedEventArgs e)

{

AnimateCloseModal();

}

private void BtnClearQueueText_Click(object sender, RoutedEventArgs e)

{

if (TxtQueueInput != null)

{

TxtQueueInput.Text = string.Empty;

}

UpdateQueueModalLineCount();

}

private void TxtQueueInput_TextChanged(object sender, TextChangedEventArgs e)

{

UpdateQueueModalLineCount();

}

private void TxtQueueInput_Pasting(object sender, DataObjectPastingEventArgs e)
{
    try
    {
        if (TxtQueueInput == null || e.DataObject == null) return;
        if (!e.DataObject.GetDataPresent(DataFormats.Html)) return;

        string html = e.DataObject.GetData(DataFormats.Html) as string;
        if (string.IsNullOrEmpty(html)) return;

        int startFrag = html.IndexOf("<!--StartFragment-->", StringComparison.OrdinalIgnoreCase);
        int endFrag = html.IndexOf("<!--EndFragment-->", StringComparison.OrdinalIgnoreCase);
        if (startFrag >= 0 && endFrag > startFrag)
        {
            html = html.Substring(startFrag, endFrag - startFrag);
        }

        var matches = Regex.Matches(html, @"href\s*=\s*[""'](?:https?:)?//[^""']*/wiki/([^""'#?]+)|href\s*=\s*[""']/wiki/([^""'#?]+)", RegexOptions.IgnoreCase);
        if (matches.Count == 0) return;

        var titles = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in matches)
        {
            string rawSlug = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
            if (string.IsNullOrWhiteSpace(rawSlug)) continue;
            string decoded;
            try { decoded = Uri.UnescapeDataString(rawSlug); }
            catch { decoded = rawSlug; }
            decoded = decoded.Replace('_', ' ').Replace("&amp;", "&").Replace("&#39;", "'").Replace("&quot;", "\"").Trim();
            if (string.IsNullOrEmpty(decoded)) continue;
            if (decoded.StartsWith("File:", StringComparison.OrdinalIgnoreCase) ||
                decoded.StartsWith("Special:", StringComparison.OrdinalIgnoreCase) ||
                decoded.StartsWith("Template:", StringComparison.OrdinalIgnoreCase) ||
                decoded.StartsWith("Category:", StringComparison.OrdinalIgnoreCase) ||
                decoded.StartsWith("Help:", StringComparison.OrdinalIgnoreCase) ||
                decoded.StartsWith("User:", StringComparison.OrdinalIgnoreCase) ||
                decoded.StartsWith("Talk:", StringComparison.OrdinalIgnoreCase) ||
                decoded.StartsWith("Tập tin:", StringComparison.OrdinalIgnoreCase) ||
                decoded.StartsWith("Đặc biệt:", StringComparison.OrdinalIgnoreCase) ||
                decoded.StartsWith("Bản mẫu:", StringComparison.OrdinalIgnoreCase) ||
                decoded.StartsWith("Thể loại:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            if (seen.Add(decoded))
            {
                titles.Add(decoded);
            }
        }

        if (titles.Count == 0) return;

        e.CancelCommand();
        string joined = string.Join(Environment.NewLine, titles.ToArray());
        int selStart = TxtQueueInput.SelectionStart;
        string cur = TxtQueueInput.Text ?? "";
        string prefix = (selStart > 0 && cur[selStart - 1] != '\n' && cur[selStart - 1] != '\r') ? Environment.NewLine : "";
        TxtQueueInput.SelectedText = prefix + joined;
        TxtQueueInput.SelectionStart = selStart + prefix.Length + joined.Length;
        TxtQueueInput.SelectionLength = 0;
    }
    catch { }
}

private static List<string> ParseQueueInputTitles(string raw)
{
    var results = new List<string>();
    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    if (string.IsNullOrWhiteSpace(raw)) return results;

    Action<string> addTitle = t =>
    {
        if (string.IsNullOrWhiteSpace(t)) return;
        string clean = t.Trim();
        if (!string.IsNullOrEmpty(clean) && seen.Add(clean))
        {
            results.Add(clean);
        }
    };

    var lines = raw.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
    foreach (string rawLine in lines)
    {
        string line = rawLine.Trim();
        if (string.IsNullOrEmpty(line)) continue;

        // 1. Markdown links: [Title](https://.../wiki/Title)
        var mdMatches = Regex.Matches(line, @"\[([^\]]+)\]\(([^)\s]+(?:\([^)]*\)[^)\s]*)*)\)");
        if (mdMatches.Count > 0)
        {
            foreach (Match m in mdMatches)
            {
                string label = m.Groups[1].Value.Trim();
                string url = m.Groups[2].Value.Replace(@"\(", "(").Replace(@"\)", ")").Trim();
                string fromUrl = ExtractTitleFromUrlOrInput(url);
                addTitle(!string.IsNullOrEmpty(fromUrl) && url.IndexOf("/wiki/", StringComparison.OrdinalIgnoreCase) >= 0 ? fromUrl : label);
            }
            continue;
        }

        // 2. Wikitext links: [[Target|Display]] or [[Target]]
        var wikiMatches = Regex.Matches(line, @"\[\[([^\]|#]+)(?:#[^\]|]*)?(?:\|[^\]]*)?\]\]");
        if (wikiMatches.Count > 0)
        {
            foreach (Match m in wikiMatches)
            {
                addTitle(m.Groups[1].Value);
            }
            continue;
        }

        // 3. Navbox / bullet / semicolon separated lists: "A • B • C" or "A; B; C"
        if (line.IndexOf('•') >= 0 || line.IndexOf('·') >= 0 || (line.IndexOf(';') >= 0 && !line.StartsWith("http", StringComparison.OrdinalIgnoreCase)))
        {
            var parts = line.Split(new[] { '•', '·', ';' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string part in parts)
            {
                addTitle(ExtractTitleFromUrlOrInput(part.Trim()));
            }
            continue;
        }

        addTitle(ExtractTitleFromUrlOrInput(line));
    }

    return results;
}

private void UpdateQueueModalLineCount()

{

if (TxtQueueInput == null || TxtQueueSummary == null) return;

var lines = ParseQueueInputTitles(TxtQueueInput.Text ?? "");

TxtQueueSummary.Text = string.Format("{0} bài viết hợp lệ trong danh sách", lines.Count);

}

private void BtnSaveQueueModal_Click(object sender, RoutedEventArgs e)

{

if (TxtQueueInput == null) return;

var lines = ParseQueueInputTitles(TxtQueueInput.Text ?? "");

_articleQueue = lines;

_currentQueueIndex = -1;

AnimateCloseModal();

if (_articleQueue.Count > 0)

{

AdvanceQueueTo(0);

ShowNotification(string.Format("Đã nạp bài '{0}' vào ô nhập (1/{1}). Bấm nút tải để bắt đầu!", _articleQueue[0], _articleQueue.Count), "Hàng Đợi", NotificationType.Success);

}

else

{

UpdateQueueStatusUI();

SaveTabSession();

ShowNotification("Hàng đợi bài viết trống.", "Hàng Đợi", NotificationType.Info);

}

}

#endregion

private async void BtnFetchEn_Click(object sender, RoutedEventArgs e)

{

if (!IsBotPasswordConfigured())

{

ShowNotification("Vui lòng cấu hình BotPassword trong Cài đặt trước khi tải bài!", "Bot Password", NotificationType.Warning);

ShowModalSettings("wiki");

return;

}

string rawTitleEn = TxtTitleEn != null ? TxtTitleEn.Text.Trim() : "";

string titleEn = ExtractTitleFromUrlOrInput(rawTitleEn);

if (string.IsNullOrEmpty(titleEn) || titleEn == "Hãy nhập tên bài viết..." || titleEn == "Hãy nhập tên một bài viết hoặc link..." || titleEn == "Tên bài Anh...")

{

ShowNotification("Vui lòng nhập tên một bài viết hoặc link trước khi tải!", "Wiki EN", NotificationType.Warning);

return;

}

// Hoi xac nhan khi bam tai bai neu dang co noi dung trong editor

if (TxtEditorContent != null && !string.IsNullOrWhiteSpace(TxtEditorContent.Text) && TxtEditorContent.Text.Trim().Length > 10)

{

var confirmResult = await ShowConfirmModalAsync(

"Tải bài từ Wiki EN?",

string.Format("Trình soạn thảo đang có nội dung bài viết.\n\nBạn có chắc chắn muốn tải bài mới '{0}' từ Wiki EN không?\n(Dữ liệu hiện tại trong trình soạn thảo sẽ được thay thế bằng bài mới)", titleEn),

primaryBtnText: "Tải bài mới",

cancelBtnText: "Hủy"

);

if (confirmResult != MessageBoxResult.Yes)

{

return;

}

}

string game = GetSelectedGameId();

if (TxtStatus != null) TxtStatus.Text = string.Format("Đang tải dữ liệu bài '{0}' từ Wiki EN ({1})...", titleEn, game.ToUpper());

string wikitext = await _recentChangesService.FetchWikiEnContentAsync(game, titleEn);

if (!string.IsNullOrEmpty(wikitext))

{

if (_activeTab != null) _activeTab.AssistantState = null;
if (TxtTitleVi != null) TxtTitleVi.Text = "";
if (TxtEditorContent != null) TxtEditorContent.Text = wikitext;
UpdateEditorCharCount(wikitext);
ResetAssistantSession();
RunPasteFreezeAndPrecountAsync(wikitext);

// Tự động tìm tên tiếng Việt trong {{Other Languages}}

string titleVi = ExtractVietnameseTitleFromWikitext(wikitext);

if (string.IsNullOrEmpty(titleVi))

{

// Fallback thử subpage /Other Languages nếu bài chính tách riêng subpage

try

{

string otherLangSubpage = await _recentChangesService.FetchWikiEnContentAsync(game, titleEn + "/Other Languages");

if (!string.IsNullOrEmpty(otherLangSubpage))

{

titleVi = ExtractVietnameseTitleFromWikitext(otherLangSubpage);

}

}

catch { }

}

if (!string.IsNullOrEmpty(titleVi) && TxtTitleVi != null)

{

TxtTitleVi.Text = titleVi;

}

if (_activeTab != null)

{

_activeTab.TitleVi = titleVi ?? "";

_activeTab.TitleEn = titleEn ?? "";

}

// Tu dong dat ten tab theo ten Other Languages (VI) hoac EN neu tab chua luu

string tabCandidate = !string.IsNullOrEmpty(titleVi) ? titleVi : titleEn;

if (_activeTab != null && (string.IsNullOrEmpty(_activeTab.FilePath) || _activeTab.Title.StartsWith("Chưa tiêu đề")))

{

_activeTab.Title = tabCandidate + " *";

if (_activeTab.TitleBlock != null)

{

_activeTab.TitleBlock.Text = _activeTab.Title;

_activeTab.TitleBlock.ToolTip = tabCandidate;

}

UpdateDiscordRpcStatus();

}

UpdateSidebarActionButtonsState();

if (TxtStatus != null)

{

TxtStatus.Text = !string.IsNullOrEmpty(titleVi)

? string.Format("Đã tải bài EN '{0}' & tự động điền tên VI: '{1}'", titleEn, titleVi)

: string.Format("Đã tải thành công dữ liệu EN cho bài '{0}'!", titleEn);

}

ShowNotification(string.Format("Đã tải bài '{0}' từ Wiki EN{1}!", titleEn, !string.IsNullOrEmpty(titleVi) ? " (Tên VI: " + titleVi + ")" : ""), "Wiki EN", NotificationType.Success);

}

else

{

// Kiểm tra nếu bài hiện tại thuộc hàng đợi và chưa phải bài cuối cùng -> Tự động bỏ qua bài lỗi và nạp bài tiếp theo!

bool isCurrentQueueItem = _articleQueue != null && _currentQueueIndex >= 0 && _currentQueueIndex < _articleQueue.Count

&& string.Equals(titleEn, _articleQueue[_currentQueueIndex].Trim(), StringComparison.OrdinalIgnoreCase);

bool hasQueueNext = isCurrentQueueItem && _currentQueueIndex < _articleQueue.Count - 1;

if (hasQueueNext)

{

string skippedTitle = titleEn;

AdvanceQueueTo(_currentQueueIndex + 1);

string nextTitle = (_articleQueue != null && _currentQueueIndex < _articleQueue.Count) ? _articleQueue[_currentQueueIndex].Trim() : "";

if (TxtStatus != null)

{

TxtStatus.Text = string.Format("Bài '{0}' không tồn tại, đã tự động bỏ qua và nạp bài tiếp: '{1}'", skippedTitle, nextTitle);

}

ShowNotification(string.Format("Bài '{0}' không tồn tại trên Wiki EN! Đã tự động bỏ qua và nạp bài tiếp theo: '{1}'. Bấm nút tải để tiếp tục.", skippedTitle, nextTitle), "Wiki EN", NotificationType.Warning, 5000);

}

else

{

if (TxtStatus != null)

{

TxtStatus.Text = string.Format("Không tìm thấy bài viết '{0}' trên Wiki EN ({1})!", titleEn, game.ToUpper());

}

ShowNotification(string.Format("Không tìm thấy bài viết '{0}' trên Wiki EN ({1})!", titleEn, game.ToUpper()), "Wiki EN", NotificationType.Warning, 4000);

}

}

}

public static string CleanWikiMarkupTitle(string raw)

{

if (string.IsNullOrWhiteSpace(raw)) return null;

string val = raw.Trim();

// 1. Loại bỏ chú thích HTML <!-- ... -->

val = Regex.Replace(val, @"<!--[\s\S]*?-->", "").Trim();

// 2. Bóc tách bản mẫu lồng như {{tt|Tên thật|Nghĩa}} hoặc {{Rubi|Tên thật|furigana}} -> Tên thật

val = Regex.Replace(val, @"\{\{\s*(?:tt|rubi|tooltip)\s*\|\s*([^|{}]+)(?:\|[^{}]*)?\}\}", "$1", RegexOptions.IgnoreCase).Trim();

// 3. Bóc tách {{lang|vi|Tên thật}} -> Tên thật

val = Regex.Replace(val, @"\{\{\s*lang\s*\|\s*[^|{}]+(?:\|([^|{}]+))?\}\}", "$1", RegexOptions.IgnoreCase).Trim();

// 4. Loại bỏ bất kỳ bản mẫu đơn giản nào còn sót lại {{...}}

val = Regex.Replace(val, @"\{\{[^{}]*\}\}", "").Trim();

// 5. Bóc tách liên kết wikilink [[Trang|Tên hiển thị]] -> Tên hiển thị, [[Tên thật]] -> Tên thật

val = Regex.Replace(val, @"\[\[(?:[^|\]]*\|)?([^\]]+)\]\]", "$1").Trim();

// 6. Loại bỏ dấu in đậm/nghiêng (''', '')

val = val.Replace("'''", "").Replace("''", "").Trim();

// 7. Loại bỏ ký tự phân cách thừa ở đuôi nếu có: |, }}

val = Regex.Replace(val, @"[\|}]+$", "").Trim();

return string.IsNullOrWhiteSpace(val) ? null : val;

}

public static string ExtractVietnameseTitleFromWikitext(string wikitext)

{

if (string.IsNullOrWhiteSpace(wikitext)) return null;

// 1. Tìm trực tiếp theo dòng: |vi = ... hoặc |vietnamese = ... hoặc |vi_vn = ... (tránh lỗi ngắt sớm của nested templates)

var mParam = Regex.Match(wikitext, @"\|\s*(?:vi|vietnamese|vi_vn)\s*=\s*([^\r\n]+)", RegexOptions.IgnoreCase);

if (mParam.Success)

{

string cleaned = CleanWikiMarkupTitle(mParam.Groups[1].Value);

if (!string.IsNullOrEmpty(cleaned)) return cleaned;

}

// 2. Tìm dạng {{Other Languages/Line|vi|Tên bài|...}} hoặc {{Otherlang/Line|vi|Tên bài|...}}

var mLine = Regex.Match(wikitext, @"\{\{\s*(?:Other\s+Languages|Otherlang)\/Line\s*\|\s*(?:vi|vietnamese)\s*\|\s*([^|\}\r\n]+)", RegexOptions.IgnoreCase);

if (mLine.Success)

{

string cleaned = CleanWikiMarkupTitle(mLine.Groups[1].Value);

if (!string.IsNullOrEmpty(cleaned)) return cleaned;

}

// 3. Tìm dạng {{Other Languages/Line|1=vi|2=Tên bài|...}}

var mLineNumbered = Regex.Match(wikitext, @"\{\{\s*(?:Other\s+Languages|Otherlang)\/Line\s*\|\s*1\s*=\s*(?:vi|vietnamese)\s*\|\s*2\s*=\s*([^|\}\r\n]+)", RegexOptions.IgnoreCase);

if (mLineNumbered.Success)

{

string cleaned = CleanWikiMarkupTitle(mLineNumbered.Groups[1].Value);

if (!string.IsNullOrEmpty(cleaned)) return cleaned;

}

// 4. Tìm dạng liên kết interwiki [[vi:Tên bài]]

var mInterwiki = Regex.Match(wikitext, @"\[\[\s*vi\s*:\s*([^\]\|]+)", RegexOptions.IgnoreCase);

if (mInterwiki.Success)

{

string cleaned = CleanWikiMarkupTitle(mInterwiki.Groups[1].Value);

if (!string.IsNullOrEmpty(cleaned)) return cleaned;

}

return null;

}

public bool CheckAndUpdateTabTitleFromOtherLanguages(string wikitext)

{

if (string.IsNullOrWhiteSpace(wikitext) || _activeTab == null) return false;

string viTitle = ExtractVietnameseTitleFromWikitext(wikitext);

if (!string.IsNullOrWhiteSpace(viTitle))

{

_activeTab.TitleVi = viTitle;

// 1. Tự động điền vào ô Tên bài Việt nếu đang trống hoặc placeholder hoặc khác tên hiện tại

if (TxtTitleVi != null)

{

TxtTitleVi.Text = viTitle;

}

// 2. Tự động đổi tên tab nếu tab là tab mới hoặc tên tab hiện tại đang chứa "Chưa tiêu đề"

bool isUntitled = string.IsNullOrEmpty(_activeTab.FilePath) || 

(!string.IsNullOrEmpty(_activeTab.Title) && _activeTab.Title.IndexOf("Chưa tiêu đề", StringComparison.OrdinalIgnoreCase) >= 0);

if (isUntitled)

{

string newTabTitle = viTitle + " *";

if (_activeTab.Title != newTabTitle)

{

_activeTab.Title = newTabTitle;

if (_activeTab.TitleBlock != null)

{

_activeTab.TitleBlock.Text = newTabTitle;

_activeTab.TitleBlock.ToolTip = viTitle;

}

if (TabContainer != null)

{

TabContainer.UpdateLayout();

AnimateEditorTabIndicator(_activeTab);

}

UpdateDiscordRpcStatus();

return true;

}

}

}

return false;

}

private async void BtnPublishVi_Click(object sender, RoutedEventArgs e)

{

if (!IsBotPasswordConfigured())

{

ShowNotification("Vui lòng cấu hình BotPassword trong Cài đặt trước khi tải bài lên!", "Bot Password", NotificationType.Warning);

ShowModalSettings("wiki");

return;

}

string rawTitleVi = TxtTitleVi != null ? TxtTitleVi.Text.Trim() : "";

string titleVi = ExtractTitleFromUrlOrInput(rawTitleVi);

if (string.IsNullOrEmpty(titleVi) || titleVi == "Hãy nhập tên bài viết..." || titleVi == "Hãy nhập tên một bài viết hoặc link..." || titleVi == "Tên bài Việt...")

{

ShowNotification("Vui lòng nhập tên một bài viết hoặc link trước khi xuất bản!", "Xuất Bản", NotificationType.Warning);

return;

}

string content = TxtEditorContent != null ? (TxtEditorContent.Text ?? "") : "";
if (string.IsNullOrWhiteSpace(content))
{
    ShowNotification("Nội dung bài viết đang trống, không thể xuất bản!", "Xuất Bản", NotificationType.Warning);
    return;
}

string gameId = GetSelectedGameId();
string gameName = GetSelectedGameDisplayName();

if (BtnPublishVi != null) { BtnPublishVi.IsEnabled = false; BtnPublishVi.Opacity = 0.6; }
var checkRes = await _recentChangesService.CheckWikiViPageExistsAsync(gameId, titleVi);
if (BtnPublishVi != null) { BtnPublishVi.IsEnabled = true; BtnPublishVi.Opacity = 1.0; }

string modalTitle = checkRes.Exists ? "Bài viết đã tồn tại trên Wiki VI" : "Xác nhận xuất bản bài?";
string modalMsg = checkRes.Exists
    ? string.Format("Trang '{0}' đã có sẵn trên Wiki VI ({1}).\nBạn có chắc chắn muốn GHI ĐÈ toàn bộ nội dung trang này không?", checkRes.NormalizedTitle ?? titleVi, gameName)
    : string.Format("Bạn có chắc chắn muốn lưu và xuất bản bài viết mới '{0}' cho Fandom {1} không?", titleVi, gameName);
string primaryText = checkRes.Exists ? "Ghi đè & Xuất bản" : "Xuất bản";

var confirmResult = await ShowConfirmModalAsync(
    modalTitle,
    modalMsg,
    primaryBtnText: primaryText,
    cancelBtnText: "Hủy"
);

if (confirmResult != MessageBoxResult.Yes)

{

return;

}

SaveCurrentProject();

try
{
    if (BtnPublishVi != null) { BtnPublishVi.IsEnabled = false; BtnPublishVi.Opacity = 0.6; }
    var pubRes = await _recentChangesService.PublishWikiViAsync(
        gameId,
        _currentBotUser,
        _currentBotPassword,
        titleVi,
        content,
        "Xuất bản bởi Ether Editor",
        checkRes.BaseTimestamp,
        checkRes.StartTimestamp);

    if (pubRes != null && pubRes.Success)
    {
        ShowNotification(pubRes.Message, "Xuất Bản Thành Công", NotificationType.Success, 4000);
    }
    else
    {
        ShowNotification(pubRes != null ? pubRes.Message : "Xuất bản thất bại!", "Lỗi Xuất Bản", NotificationType.Error, 5000);
    }
}
finally
{
    if (BtnPublishVi != null) { BtnPublishVi.IsEnabled = true; BtnPublishVi.Opacity = 1.0; }
}

}

private void CreateNewProject()

{

_currentFilePath = "";

if (TxtTitleEn != null) TxtTitleEn.Text = "";

if (TxtTitleVi != null) TxtTitleVi.Text = "";

if (TxtEditorContent != null) TxtEditorContent.Text = "";
UpdateEditorCharCount("");

if (TxtStatus != null) TxtStatus.Text = "Đã tạo bản thảo dự án mới";

}

private void OpenProjectDialog()

{

OpenFileDialog dlg = new OpenFileDialog();

dlg.Filter = "EtherEditor Project Files (*.json)|*.json|MediaWiki Text (*.mediawiki;*.txt)|*.mediawiki;*.txt|All Files (*.*)|*.*";

dlg.InitialDirectory = _projectService.GetSavesDirectory();

if (dlg.ShowDialog() == true)

{

LoadProjectFromFile(dlg.FileName);

}

}

public void LoadProjectFromFile(string filePath)

{

if (string.IsNullOrEmpty(filePath)) return;

// Check if tab with this file is already open

var existingTab = _tabList.Find(t => !string.IsNullOrEmpty(t.FilePath) && 

string.Equals(Path.GetFullPath(t.FilePath), Path.GetFullPath(filePath), StringComparison.OrdinalIgnoreCase));

if (existingTab != null)

{

SelectTab(existingTab);

return;

}

var res = _projectService.LoadFile(filePath);

if (res != null && res.Status == "success")

{

_currentFilePath = res.Path ?? filePath;

string fileName = Path.GetFileName(_currentFilePath);

bool canReuseActive = _activeTab != null && string.IsNullOrEmpty(_activeTab.FilePath) && 

string.IsNullOrEmpty(_activeTab.Content) && string.IsNullOrEmpty(_activeTab.SourceContent);

if (_tabList.Count == 0 || !canReuseActive)

{

// 1. Nếu tab hiện tại có chữ -> Tạo tab mới

var newTab = AddNewTab(fileName, res.Target ?? res.Source ?? "", res.Source ?? "", _currentFilePath);

}

else if (_activeTab != null)

{

// 2. Nếu tab hiện tại là tab trống -> Tái sử dụng tab đó

_activeTab.FilePath = _currentFilePath;

_activeTab.Title = fileName;

_activeTab.Content = res.Target ?? res.Source ?? "";

_activeTab.SourceContent = res.Source ?? "";

if (_activeTab.TitleBlock != null) _activeTab.TitleBlock.Text = fileName;

if (TxtEditorContent != null) TxtEditorContent.Text = _activeTab.Content;
UpdateEditorCharCount(_activeTab.Content);
RunPasteFreezeAndPrecountAsync(_activeTab.Content);

// =========================================================================

// ĐOẠN QUAN TRỌNG: ÉP TÍNH LẠI ĐỘ DÀI VÀ CẬP NHẬT VẠCH XANH NGAY LẬP TỨC

// =========================================================================

TabContainer.UpdateLayout();

AnimateEditorTabIndicator(_activeTab, immediate: true);

}

if (res.Type == "project")

{

if (TxtTitleEn != null && !string.IsNullOrEmpty(res.TitleEn)) TxtTitleEn.Text = res.TitleEn;

else if (TxtTitleEn != null && string.IsNullOrEmpty(TxtTitleEn.Text)) TxtTitleEn.Text = res.Source ?? "";

if (TxtTitleVi != null && !string.IsNullOrEmpty(res.TitleVi)) TxtTitleVi.Text = res.TitleVi;

else if (TxtTitleVi != null && string.IsNullOrEmpty(TxtTitleVi.Text)) TxtTitleVi.Text = res.Target ?? "";

}

if (res.AssistantState != null)

{

RestoreAssistantState(res.AssistantState);

if (BorderModalAssistant != null && BorderModalAssistant.Visibility == Visibility.Visible)

{

ShowModalAssistant(_currentAssistantTab ?? "auto");

}

}

if (TxtStatus != null) TxtStatus.Text = string.Format("Đã mở tệp: {0}", fileName);

ShowNotification(string.Format("Đã mở tệp: {0}", fileName), "Mở Tệp Thành Công", NotificationType.Success);

}

else

{

ShowNotification(res != null ? res.Message : "Lỗi đọc tệp!", "Lỗi Mở Tệp", NotificationType.Error);

}

}

private void SaveCurrentProject()

{

if (string.IsNullOrEmpty(_currentFilePath))

{

SaveProjectAsDialog();

}

else

{

SaveToPath(_currentFilePath);

}

}

private string GetDefaultSaveFileName()

{

if (!string.IsNullOrEmpty(_currentFilePath))

{

return Path.GetFileName(_currentFilePath);

}

// 1. Uu tien so 1: Ten tieng Viet tu {{Other Languages}} trong noi dung wikitext

string content = TxtEditorContent != null ? TxtEditorContent.Text : "";

string candidate = ExtractVietnameseTitleFromWikitext(content);

// 2. Uu tien so 2: TxtTitleVi neu co

if (string.IsNullOrWhiteSpace(candidate) && TxtTitleVi != null)

{

string rawVi = TxtTitleVi.Text.Trim();

string vi = ExtractTitleFromUrlOrInput(rawVi);

if (!string.IsNullOrEmpty(vi) && vi != "Hãy nhập tên bài viết..." && vi != "Hãy nhập tên một bài viết hoặc link..." && vi != "Tên bài Việt...")

{

candidate = vi;

}

}

// 3. Uu tien so 3: Ten tab hien tai

if (string.IsNullOrWhiteSpace(candidate) && _activeTab != null && !string.IsNullOrWhiteSpace(_activeTab.Title))

{

string tabTitle = _activeTab.Title.Replace("*", "").Trim();

if (!string.IsNullOrEmpty(tabTitle) && !tabTitle.StartsWith("Chưa tiêu đề"))

{

candidate = tabTitle;

}

}

// 4. Uu tien so 4: TxtTitleEn neu co

if (string.IsNullOrWhiteSpace(candidate) && TxtTitleEn != null)

{

string rawEn = TxtTitleEn.Text.Trim();

string en = ExtractTitleFromUrlOrInput(rawEn);

if (!string.IsNullOrEmpty(en) && en != "Hãy nhập tên bài viết..." && en != "Hãy nhập tên một bài viết hoặc link..." && en != "Tên bài Anh...")

{

candidate = en;

}

}

if (string.IsNullOrWhiteSpace(candidate))

{

candidate = "kết_quả";

}

// Lam sach cac ky tu khong hop le trong ten tap tin tren Windows (\ / : * ? " < > |)

string invalidChars = new string(Path.GetInvalidFileNameChars());

string clean = Regex.Replace(candidate, "[" + Regex.Escape(invalidChars) + "]", "_").Trim();

if (string.IsNullOrWhiteSpace(clean)) clean = "kết_quả";

return clean + ".json";

}

private void SaveProjectAsDialog()

{

SaveFileDialog dlg = new SaveFileDialog();

dlg.Filter = "EtherEditor Project JSON (*.json)|*.json|MediaWiki Text (*.mediawiki)|*.mediawiki";

dlg.InitialDirectory = _projectService.GetSavesDirectory();

dlg.FileName = GetDefaultSaveFileName();

if (dlg.ShowDialog() == true)

{

SaveToPath(dlg.FileName);

}

}

private void SaveToPath(string filePath)

{

string src = (_activeTab != null && !string.IsNullOrEmpty(_activeTab.SourceContent)) ? _activeTab.SourceContent : (TxtTitleEn != null ? TxtTitleEn.Text : "");

string tgt = TxtEditorContent != null ? TxtEditorContent.Text : "";

string titleEn = TxtTitleEn != null ? TxtTitleEn.Text : "";

string titleVi = TxtTitleVi != null ? TxtTitleVi.Text : "";

string gameId = GetSelectedGameId();

var assistantState = CollectAssistantState();

var res = _projectService.SaveWorkspace(filePath, src, tgt, gameId, titleEn, titleVi, assistantState);

if (res != null && res.Status == "success")

{

try
{
    var hs = new HistoryService(GetProjectRootDir());
    string savedPath = res.Path ?? filePath;
    string ext = Path.GetExtension(savedPath).TrimStart('.').ToUpper();
    if (string.IsNullOrEmpty(ext)) ext = "JSON";
    hs.AddEntry(gameId, savedPath, Path.GetFileName(savedPath), ext);
}
catch { }

_currentFilePath = res.Path;

if (_activeTab != null)

{

_activeTab.FilePath = _currentFilePath;

_activeTab.Title = Path.GetFileName(_currentFilePath);

if (_activeTab.TitleBlock != null) _activeTab.TitleBlock.Text = _activeTab.Title;

}

if (TxtStatus != null) TxtStatus.Text = string.Format("Đã lưu dự án với đầy đủ thuộc tính vào: {0}", Path.GetFileName(_currentFilePath));

ShowNotification(string.Format("Đã lưu tệp: {0}", Path.GetFileName(_currentFilePath)), "Lưu Dự Án", NotificationType.Success);

}

else

{

ShowNotification(res != null ? res.Message : "Lỗi khi lưu tệp!", "Lỗi Lưu Dự Án", NotificationType.Error);

}

}

#region SYSTEM HEALTH & TAB MONITORING LOGIC

private void StartHealthStatsMonitoring()

{

try

{

if (_currentProcess == null)

{

_currentProcess = Process.GetCurrentProcess();

}

_lastCpuTime = _currentProcess.TotalProcessorTime;

_lastCpuCheckTime = DateTime.UtcNow;

if (_healthStatsTimer != null)

{

_healthStatsTimer.Stop();

_healthStatsTimer.Tick -= HealthStatsTimer_Tick;

_healthStatsTimer = null;

}

_healthStatsTimer = new DispatcherTimer();

_healthStatsTimer.Interval = TimeSpan.FromSeconds(1);

_healthStatsTimer.Tick += HealthStatsTimer_Tick;

_healthStatsTimer.Start();

UpdateSystemHealthStats();

}

catch { }

}

private void TranslateView_Unloaded(object sender, RoutedEventArgs e)

{

try

{

if (_isThemeSubscribed)
{
    ThemeManager.ThemeChanged -= OnThemeChanged;
    _isThemeSubscribed = false;
}
if (_autoSaveDebounceTimer != null) _autoSaveDebounceTimer.Stop();
if (_autoSavePeriodicTimer != null) _autoSavePeriodicTimer.Stop();
if (_recentChangesTimer != null) _recentChangesTimer.Stop();
if (_bgPrecountTimer != null) _bgPrecountTimer.Stop();
if (_assistantDynamicTabsDebounceTimer != null) _assistantDynamicTabsDebounceTimer.Stop();
if (_healthStatsTimer != null)

{

_healthStatsTimer.Stop();

_healthStatsTimer.Tick -= HealthStatsTimer_Tick;

_healthStatsTimer = null;

}

if (_currentProcess != null)

{

_currentProcess.Dispose();

_currentProcess = null;

}

}

catch { }

}

private void HealthStatsTimer_Tick(object sender, EventArgs e)

{

UpdateSystemHealthStats();
if (_lastAutoSaveTime != DateTime.MinValue && TxtAutoSaveStatus != null && TxtAutoSaveStatus.Text.StartsWith("Đã lưu"))
{
    string elapsedText = FormatSavedElapsedText();
    if (TxtAutoSaveStatus.Text != elapsedText) TxtAutoSaveStatus.Text = elapsedText;
}

}

private void UpdateSystemHealthStats()

{

try

{

if (_currentProcess == null)

{

_currentProcess = Process.GetCurrentProcess();

}

else

{

_currentProcess.Refresh();

}

// 1. RAM Usage

double ramMb = _currentProcess.WorkingSet64 / (1024.0 * 1024.0);

if (TxtRamVal != null)

{

TxtRamVal.Text = string.Format("{0:F1} MB", ramMb);

}

// 2. CPU Usage Calculation

DateTime now = DateTime.UtcNow;

TimeSpan currentCpuTime = _currentProcess.TotalProcessorTime;

double timeWindowSeconds = (now - _lastCpuCheckTime).TotalSeconds;

double cpuUsedSeconds = (currentCpuTime - _lastCpuTime).TotalSeconds;

_lastCpuCheckTime = now;

_lastCpuTime = currentCpuTime;

double cpuPercent = 0.0;

if (timeWindowSeconds > 0)

{

cpuPercent = (cpuUsedSeconds / timeWindowSeconds / Math.Max(1, Environment.ProcessorCount)) * 100.0;

}

if (cpuPercent < 0) cpuPercent = 0.0;

if (cpuPercent > 100) cpuPercent = 100.0;

if (TxtCpuVal != null)

{

TxtCpuVal.Text = string.Format("{0:F1} %", cpuPercent);

}

// 3. Tab Count Logic

int tabCount = GetOpenTabCount();

if (TxtTabVal != null)

{

TxtTabVal.Text = tabCount == 1 ? "1 Tab" : string.Format("{0} Tabs", tabCount);

}

}

catch { }

}

public void SetSelectedGameId(string gameId)

{

if (CmbGameSelect == null || string.IsNullOrEmpty(gameId)) return;

foreach (var item in CmbGameSelect.Items)

{

var cbi = item as ComboBoxItem;

if (cbi != null && cbi.Tag != null && string.Equals(cbi.Tag.ToString(), gameId, StringComparison.OrdinalIgnoreCase))

{

CmbGameSelect.SelectedItem = cbi;

break;

}

}

}

public void UpdateAutoSaveIndicator(string status, string hexColor = "#4ade80")

{

try

{

if (Dispatcher.CheckAccess())

{

if (TxtAutoSaveStatus != null) TxtAutoSaveStatus.Text = status;

if (DotAutoSave != null) DotAutoSave.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hexColor));

}

else

{

Dispatcher.Invoke((Action)(() =>

{

if (TxtAutoSaveStatus != null) TxtAutoSaveStatus.Text = status;

if (DotAutoSave != null) DotAutoSave.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hexColor));

}));

}

}

catch { }

}

public void SaveLastSessionOnClose()

{

SaveTabSession();

}

private string GetSessionFilePath()

{

string baseDir = AppDomain.CurrentDomain.BaseDirectory;

return Path.Combine(baseDir, "tabs_session.json");

}

public void SaveTabSession()

{

try

{

if (_activeTab != null)

{

if (TxtEditorContent != null)

{

_activeTab.Content = TxtEditorContent.Text;

}

if (TxtTitleVi != null)

{

_activeTab.TitleVi = TxtTitleVi.Text;

}

if (TxtTitleEn != null)

{

_activeTab.TitleEn = TxtTitleEn.Text;

}

if (!string.IsNullOrEmpty(_lastParsedHtml)) _activeTab.PreviewHtml = _lastParsedHtml;

if (!string.IsNullOrEmpty(_lastParsedWikitext)) _activeTab.LastParsedWikitext = _lastParsedWikitext;

if (!string.IsNullOrEmpty(_lastParsedGame)) _activeTab.LastParsedGame = _lastParsedGame;

_activeTab.IsPreviewActive = _isPreviewActive;

_activeTab.AssistantState = CollectAssistantState();

}

TabSessionContainer container = new TabSessionContainer();

container.TabCounter = _tabCounter;

container.ActiveTabId = _activeTab != null ? _activeTab.Id : 1;

container.CurrentFilePath = _currentFilePath;

container.CurrentGame = GetSelectedGameId();

container.TitleEn = TxtTitleEn != null ? TxtTitleEn.Text : "";

container.TitleVi = TxtTitleVi != null ? TxtTitleVi.Text : "";

container.LastSavedTime = DateTime.Now.ToString("HH:mm:ss");

container.IsPreviewActive = _isPreviewActive;

container.LastParsedHtml = _lastParsedHtml;

container.LastParsedWikitext = _lastParsedWikitext;

container.LastParsedGame = _lastParsedGame;

if (TxtPreviewArticleTitle != null) container.PreviewArticleTitle = TxtPreviewArticleTitle.Text;

if (TxtPreviewArticleMeta != null) container.PreviewArticleMeta = TxtPreviewArticleMeta.Text;

container.ArticleQueue = _articleQueue != null ? new List<string>(_articleQueue) : new List<string>();

container.CurrentQueueIndex = _currentQueueIndex;

foreach (var tab in _tabList)

{

container.Tabs.Add(new TabSessionItem

{

Id = tab.Id,

Title = tab.Title,

TitleVi = tab.TitleVi,

TitleEn = tab.TitleEn,

Content = tab.Content,

SourceContent = tab.SourceContent,

FilePath = tab.FilePath,

PreviewHtml = tab.PreviewHtml,

LastParsedWikitext = tab.LastParsedWikitext,

LastParsedGame = tab.LastParsedGame,

IsPreviewActive = tab.IsPreviewActive,

IsActive = (tab == _activeTab),

AssistantState = tab.AssistantState

});

}

JavaScriptSerializer serializer = new JavaScriptSerializer();

serializer.MaxJsonLength = int.MaxValue;

string json = serializer.Serialize(container);

string sessionFile = GetSessionFilePath();

EtherEditorNative.Backend.ProjectService.WriteTextAtomic(sessionFile, json);

_lastAutoSaveTime = DateTime.Now;
UpdateAutoSaveIndicator(FormatSavedElapsedText(), "#4ade80");
if (_autoSavePeriodicTimer != null && _autoSavePeriodicTimer.IsEnabled)
{
    _autoSavePeriodicTimer.Stop();
    _autoSavePeriodicTimer.Start();
}

}

catch (Exception ex)
{
    UpdateAutoSaveIndicator("Lỗi lưu!", "#ef4444");
    ShowNotification("Không thể lưu phiên làm việc: " + ex.Message, "Lỗi Lưu", NotificationType.Error, 3500);
}

}

private Border BuildTabUI(TabItemData tabData)

{

bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;

string initialBg = isLight ? "#f1f5f9" : "#2d2d2d";

string initialBorder = isLight ? "#e2e8f0" : "#252526";

string initialIcon = isLight ? "#64748b" : "#6e6e6e";

string initialText = isLight ? "#475569" : "#808080";

string initialClose = isLight ? "#94a3b8" : "#666666";

Border tabBorder = new Border

{

Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(initialBg)),

BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(initialBorder)),

BorderThickness = new Thickness(0, 0, 1, 0),

Padding = new Thickness(0),

VerticalAlignment = VerticalAlignment.Stretch,

Cursor = Cursors.Hand

};

Grid tabGrid = new Grid();

Border topIndicator = new Border

{

Height = 2,

VerticalAlignment = VerticalAlignment.Top,

HorizontalAlignment = HorizontalAlignment.Stretch,

Background = Brushes.Transparent

};

StackPanel sp = new StackPanel

{

Orientation = Orientation.Horizontal,

VerticalAlignment = VerticalAlignment.Center,

Margin = new Thickness(12, 0, 4, 0)

};

System.Windows.Shapes.Path iconPath = new System.Windows.Shapes.Path

{

Data = Geometry.Parse("M6 2a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8l-6-6H6zm7 1.5L18.5 9H13V3.5zM6 4h5v6h6v10H6V4z"),

Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(initialIcon)),

Width = 12,

Height = 12,

Stretch = Stretch.Uniform,

Margin = new Thickness(0, 0, 6, 0),

VerticalAlignment = VerticalAlignment.Center

};

TextBlock titleBlock = new TextBlock

{

Text = tabData.Title,

ToolTip = tabData.Title != null ? tabData.Title.Replace("*", "").Trim() : null,

Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(initialText)),

FontSize = 12,

FontWeight = FontWeights.Normal,

VerticalAlignment = VerticalAlignment.Center,

Margin = new Thickness(0, 0, 4, 0)

};

System.Windows.Shapes.Path closePath = new System.Windows.Shapes.Path

{

Data = Geometry.Parse("M18.3 5.71a1 1 0 0 0-1.41 0L12 10.59 7.11 5.7A1 1 0 0 0 5.7 7.11L10.59 12 5.7 16.89a1 1 0 1 0 1.41 1.41L12 13.41l4.89 4.89a1 1 0 0 0 1.41-1.41L13.41 12l4.89-4.89a1 1 0 0 0 0-1.4z"),

Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(initialClose)),

Width = 9,

Height = 9,

Stretch = Stretch.Uniform,

VerticalAlignment = VerticalAlignment.Center,

HorizontalAlignment = HorizontalAlignment.Center

};

Border closeBorder = new Border

{

Width = 22,

Height = 22,

Margin = new Thickness(6, 0, 2, 0),

CornerRadius = new CornerRadius(3),

Background = Brushes.Transparent,

Cursor = Cursors.Hand,

ToolTip = "Đóng tab",

VerticalAlignment = VerticalAlignment.Center,

HorizontalAlignment = HorizontalAlignment.Center,

Child = closePath

};

closeBorder.MouseEnter += (s, e) =>

{

bool isLightMode = ThemeManager.CurrentTheme == AppTheme.Light;

closeBorder.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLightMode ? "#fee2e2" : "#451a1a"));

closePath.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLightMode ? "#dc2626" : "#f87171"));

};

closeBorder.MouseLeave += (s, e) =>

{

closeBorder.Background = Brushes.Transparent;

bool isLightMode = ThemeManager.CurrentTheme == AppTheme.Light;

bool isActive = (tabData == _activeTab);

closePath.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isActive ? (isLightMode ? "#64748b" : "#999999") : (isLightMode ? "#94a3b8" : "#666666")));

};

// Impeccable Tab Hover Effects

tabBorder.MouseEnter += (s, args) =>

{

if (tabData != _activeTab)

{

bool isLightMode = ThemeManager.CurrentTheme == AppTheme.Light;

// 1. Chỉ đổi màu nền và viền khung:

tabBorder.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLightMode ? "#ffffff" : "#383838"));

tabBorder.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLightMode ? "#cbd5e1" : "#3e3e42"));

// 2. Nút X hiện rõ lên một chút để dễ bấm:

closePath.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLightMode ? "#64748b" : "#999999"));

// ĐÃ XÓA DÒNG NÀY ĐỂ CHỮ KHÔNG BỊ TRẮNG LÊN:

// titleBlock.Foreground = ...

}

};

tabBorder.MouseLeave += (s, args) =>

{

if (tabData != _activeTab)

{

bool isLightMode = ThemeManager.CurrentTheme == AppTheme.Light;

// Trả lại màu nền và viền khung cũ:

tabBorder.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLightMode ? "#f1f5f9" : "#2d2d2d"));

tabBorder.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLightMode ? "#e2e8f0" : "#252526"));

// Trả lại nút X mờ:

closePath.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLightMode ? "#94a3b8" : "#666666"));

}

};

sp.Children.Add(iconPath);

sp.Children.Add(titleBlock);

sp.Children.Add(closeBorder);

tabGrid.Children.Add(topIndicator);

tabGrid.Children.Add(sp);

            tabBorder.Child = tabGrid;
            tabData.TabBorder = tabBorder;
            tabBorder.SizeChanged += (s, args) =>
            {
                if (_activeTab != null) AnimateEditorTabIndicator(_activeTab, true);
            };

tabData.TopIndicator = topIndicator;

tabData.IconPath = iconPath;

tabData.TitleBlock = titleBlock;

tabData.ClosePath = closePath;

// Sleek dark VS Code Context Menu cho Tab

ContextMenu tabMenu = new ContextMenu();

Style tabMenuStyle = FindResource("VsContextMenuStyle") as Style;

if (tabMenuStyle != null) tabMenu.Style = tabMenuStyle;

var itemClose = new MenuItem { Header = "Đóng tab", InputGestureText = "Ctrl+W" };

itemClose.Click += (s, e) => CloseTab(tabData);

var itemCloseOthers = new MenuItem { Header = "Đóng các tab khác" };

itemCloseOthers.Click += (s, e) => CloseOtherTabs(tabData);

var itemCloseToRight = new MenuItem { Header = "Đóng các tab bên phải" };

itemCloseToRight.Click += (s, e) => CloseTabsToRight(tabData);

var itemCloseAll = new MenuItem { Header = "Đóng tất cả tab" };

itemCloseAll.Click += (s, e) => CloseAllTabs();

var itemNewTab = new MenuItem { Header = "Thêm tab mới", InputGestureText = "Ctrl+T" };

itemNewTab.Click += (s, e) => AddNewTab();

tabMenu.Items.Add(itemClose);

tabMenu.Items.Add(new Separator());

tabMenu.Items.Add(itemCloseOthers);

tabMenu.Items.Add(itemCloseToRight);

tabMenu.Items.Add(itemCloseAll);

tabMenu.Items.Add(new Separator());

tabMenu.Items.Add(itemNewTab);

tabBorder.ContextMenu = tabMenu;

tabBorder.MouseRightButtonDown += (s, args) =>

{

SelectTab(tabData);

};

tabBorder.MouseLeftButtonDown += (s, args) =>

{

_dragTabItem = tabData;

_dragTabStartPoint = args.GetPosition(TabContainer);

_isReorderingTab = false;

SelectTab(tabData);

};

tabBorder.MouseMove += (s, args) =>

{

if (args.LeftButton == MouseButtonState.Pressed && _dragTabItem == tabData)

{

Point curPoint = args.GetPosition(TabContainer);

if (!_isReorderingTab && Math.Abs(curPoint.X - _dragTabStartPoint.X) > 8)

{

_isReorderingTab = true;

}

if (_isReorderingTab)

{

foreach (var target in _tabList)

{

if (target == _dragTabItem || target.TabBorder == null) continue;

Point p = args.GetPosition(target.TabBorder);

if (p.X >= 0 && p.X <= target.TabBorder.ActualWidth &&

p.Y >= 0 && p.Y <= target.TabBorder.ActualHeight)

{

int oldIdx = _tabList.IndexOf(_dragTabItem);

int newIdx = _tabList.IndexOf(target);

if (oldIdx != newIdx && oldIdx >= 0 && newIdx >= 0)

{

_tabList.RemoveAt(oldIdx);

_tabList.Insert(newIdx, _dragTabItem);

TabContainer.Children.Remove(_dragTabItem.TabBorder);

TabContainer.Children.Insert(newIdx, _dragTabItem.TabBorder);

_dragTabStartPoint = curPoint;

SaveTabSession();

if (_activeTab != null) AnimateEditorTabIndicator(_activeTab, true);

break;

}

}

}

}

}

};

tabBorder.MouseLeftButtonUp += (s, args) =>

{

if (_isReorderingTab)

{

args.Handled = true;

_isReorderingTab = false;

if (_activeTab != null) AnimateEditorTabIndicator(_activeTab, true);

}

_dragTabItem = null;

};

closeBorder.MouseLeftButtonDown += (s, args) =>

{

args.Handled = true;

CloseTab(tabData);

};

return tabBorder;

}

// ponytail: Tinh toan so thu tu N nho nhat bat dau tu 1 chua duoc dat ten boi tab "Chua tieu de" nao

private int GetNextAvailableUntitledNumber()

{

var usedNumbers = new HashSet<int>();

foreach (var t in _tabList)

{

if (t == null) continue;

var m = Regex.Match(t.Title ?? "", @"Chưa\s+tiêu\s+đề-(\d+)", RegexOptions.IgnoreCase);

if (m.Success)

{

int n;

if (int.TryParse(m.Groups[1].Value, out n)) usedNumbers.Add(n);

}

}

for (int i = 1; i <= 10000; i++)

{

if (!usedNumbers.Contains(i))

{

return i;

}

}

return 1;

}

public TabItemData AddNewTab(string title = null, string content = null, string sourceContent = null, string filePath = null)

{

if (TabContainer == null) return null;

int untitledNum = GetNextAvailableUntitledNumber();

int tabId = _tabCounter++;

string tabTitle = title;

string otherLangVi = !string.IsNullOrWhiteSpace(content) ? ExtractVietnameseTitleFromWikitext(content) : null;

if (string.IsNullOrWhiteSpace(otherLangVi) && !string.IsNullOrWhiteSpace(sourceContent))

{

otherLangVi = ExtractVietnameseTitleFromWikitext(sourceContent);

}

if (string.IsNullOrEmpty(tabTitle))

{

if (!string.IsNullOrWhiteSpace(otherLangVi))

{

tabTitle = otherLangVi + " *";

}

else

{

tabTitle = string.IsNullOrWhiteSpace(content)

? string.Format("Chưa tiêu đề-{0}", untitledNum)

: string.Format("Chưa tiêu đề-{0} *", untitledNum);

}

}

TabItemData newTab = new TabItemData

{

Id = tabId,

Title = tabTitle,

TitleVi = otherLangVi ?? "",

TitleEn = "",

Content = content ?? "",

SourceContent = sourceContent ?? "",

FilePath = filePath ?? ""

};

Border tabBorder = BuildTabUI(newTab);

_tabList.Add(newTab);

if (BtnAddTab != null)

{

int insertIndex = TabContainer.Children.IndexOf(BtnAddTab);

if (insertIndex < 0)

{

TabContainer.Children.Add(tabBorder);

TabContainer.Children.Add(BtnAddTab);

}

else

{

TabContainer.Children.Insert(insertIndex, tabBorder);

}

}

else

{

TabContainer.Children.Add(tabBorder);

}

// Ép WPF đo xong kích thước tab mới trước khi chạy animation trượt

TabContainer.UpdateLayout();

SelectTab(newTab);

return newTab;

}

private void InitTabManager()

{

if (_tabList.Count > 0) return;

string sessionFile = GetSessionFilePath();

if (File.Exists(sessionFile))

{

try

{

string json = File.ReadAllText(sessionFile, Encoding.UTF8);

JavaScriptSerializer serializer = new JavaScriptSerializer();

serializer.MaxJsonLength = int.MaxValue;

TabSessionContainer container = serializer.Deserialize<TabSessionContainer>(json);

if (container != null && container.Tabs != null && container.Tabs.Count > 0)

{

_tabCounter = Math.Max(1, container.TabCounter);

_tabList.Clear();

if (TabContainer != null)

{

TabContainer.Children.Clear();

}

if (!string.IsNullOrEmpty(container.CurrentFilePath))

{

_currentFilePath = container.CurrentFilePath;

}

if (!string.IsNullOrEmpty(container.TitleEn) && TxtTitleEn != null)

{

TxtTitleEn.Text = container.TitleEn;

}

if (!string.IsNullOrEmpty(container.TitleVi) && TxtTitleVi != null)

{

TxtTitleVi.Text = container.TitleVi;

}

if (!string.IsNullOrEmpty(container.CurrentGame))

{

SetSelectedGameId(container.CurrentGame);

}

_lastParsedHtml = container.LastParsedHtml;

_lastParsedWikitext = container.LastParsedWikitext;

_lastParsedGame = container.LastParsedGame;

if (!string.IsNullOrEmpty(container.PreviewArticleTitle) && TxtPreviewArticleTitle != null)

{

TxtPreviewArticleTitle.Text = container.PreviewArticleTitle;

}

if (!string.IsNullOrEmpty(container.PreviewArticleMeta) && TxtPreviewArticleMeta != null)

{

TxtPreviewArticleMeta.Text = container.PreviewArticleMeta;

}

if (container.ArticleQueue != null && container.ArticleQueue.Count > 0)

{

_articleQueue = container.ArticleQueue;

_currentQueueIndex = container.CurrentQueueIndex;

UpdateQueueStatusUI();

}

TabItemData targetActiveTab = null;

foreach (var item in container.Tabs)

{

string validPath = (!string.IsNullOrEmpty(item.FilePath) && File.Exists(item.FilePath)) ? item.FilePath : "";

string title = item.Title;

if (string.IsNullOrEmpty(validPath) && !string.IsNullOrEmpty(title) && title.EndsWith(".json", StringComparison.OrdinalIgnoreCase))

{

title = string.Format("Chưa tiêu đề-{0} *", item.Id);

}

TabItemData tabData = new TabItemData

{

Id = item.Id,

Title = title,

TitleVi = item.TitleVi ?? "",

TitleEn = item.TitleEn ?? "",

Content = item.Content,

SourceContent = item.SourceContent,

FilePath = validPath,

PreviewHtml = item.PreviewHtml,

LastParsedWikitext = item.LastParsedWikitext,

LastParsedGame = item.LastParsedGame,

IsPreviewActive = false,

AssistantState = item.AssistantState

};

// Đưa vào bộ nhớ đệm preview đa tab toàn cục ngay khi khởi động

if (!string.IsNullOrEmpty(item.PreviewHtml) && !string.IsNullOrEmpty(item.LastParsedWikitext))

{

string cKey = GetPreviewCacheKey(item.LastParsedGame, item.LastParsedWikitext);

lock (_previewCacheLock)

{

_globalPreviewCache[cKey] = item.PreviewHtml;

}

}

Border tabBorder = BuildTabUI(tabData);

_tabList.Add(tabData);

if (TabContainer != null)

{

TabContainer.Children.Add(tabBorder);

}

if (item.IsActive || item.Id == container.ActiveTabId)

{

targetActiveTab = tabData;

}

}

if (BtnAddTab != null && TabContainer != null)

{

TabContainer.Children.Add(BtnAddTab);

}

if (targetActiveTab == null && _tabList.Count > 0)

{

targetActiveTab = _tabList[0];

}

if (targetActiveTab != null)

{

SelectTab(targetActiveTab);

_lastAutoSaveTime = DateTime.Now;
UpdateAutoSaveIndicator(FormatSavedElapsedText(), "#4ade80");
if (_autoSavePeriodicTimer != null && _autoSavePeriodicTimer.IsEnabled)
{
    _autoSavePeriodicTimer.Stop();
    _autoSavePeriodicTimer.Start();
}

return;

}

}

}

catch { }

}

if (TabContainer != null)

{

TabContainer.Children.Clear();

if (BtnAddTab != null)

{

TabContainer.Children.Add(BtnAddTab);

}

}

_tabCounter = 1;

AddNewTab("Chưa tiêu đề-1 *", TxtEditorContent != null ? TxtEditorContent.Text : "", "");

}

private void ShowNoTabsState()

{

if (GridNoTabs != null) GridNoTabs.Visibility = Visibility.Visible;

if (GridEditPane != null) GridEditPane.Visibility = Visibility.Collapsed;

if (GridPreviewPane != null) GridPreviewPane.Visibility = Visibility.Collapsed;

if (TxtTabVal != null) TxtTabVal.Text = "0 Tab";

// Automatically collapse ribbon toolbar and publishing sidebar in empty state

SetRibbonCollapsed(true);

SetSidebarCollapsed(true);

if (BorderEditorTabIndicator != null)

{

BorderEditorTabIndicator.BeginAnimation(UIElement.OpacityProperty, null);

BorderEditorTabIndicator.Opacity = 0.0;

}

SaveTabSession();

}

private void HideNoTabsState()

{

if (GridNoTabs != null && GridNoTabs.Visibility == Visibility.Visible)

{

GridNoTabs.Visibility = Visibility.Collapsed;

SetRibbonCollapsed(false);

SetSidebarCollapsed(false);

if (GridEditPane != null) AnimatePaneTransition(GridEditPane);

}

if (TxtTabVal != null) TxtTabVal.Text = string.Format("{0} Tab", Math.Max(1, _tabList.Count));

}

private void BtnEmptyNewTab_Click(object sender, RoutedEventArgs e)

{

AddNewTab();

}

private void BtnEmptyOpenFile_Click(object sender, RoutedEventArgs e)

{

OpenProjectDialog();

}

private void UpdateTabBarThemeColors(TabItemData targetTab)
{
    bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;
    string activeBg = isLight ? "#ffffff" : "#1e1e1e";
    string inactiveBg = isLight ? "#f1f5f9" : "#2d2d2d";
    string borderCol = isLight ? "#e2e8f0" : "#252526";
    string activeFg = isLight ? "#0f172a" : "#ffffff";
    string inactiveFg = isLight ? "#475569" : "#808080";
    string activeIcon = isLight ? "#0284c7" : "#38bdf8";
    string inactiveIcon = isLight ? "#64748b" : "#6e6e6e";
    string activeClose = isLight ? "#64748b" : "#999999";
    string inactiveClose = isLight ? "#94a3b8" : "#666666";

    foreach (var tab in _tabList)
    {
        bool isActive = (tab == targetTab);
        if (tab.TabBorder != null)
        {
            tab.TabBorder.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isActive ? activeBg : inactiveBg));
            tab.TabBorder.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(borderCol));
            tab.TabBorder.BorderThickness = new Thickness(0, 0, 1, 0);
        }
        if (tab.TopIndicator != null)
        {
            tab.TopIndicator.Background = Brushes.Transparent;
        }
        if (tab.IconPath != null)
        {
            tab.IconPath.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isActive ? activeIcon : inactiveIcon));
        }
        if (tab.TitleBlock != null)
        {
            tab.TitleBlock.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isActive ? activeFg : inactiveFg));
            tab.TitleBlock.FontWeight = FontWeights.SemiBold;
        }
        if (tab.ClosePath != null)
        {
            tab.ClosePath.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isActive ? activeClose : inactiveClose));
        }
    }
}

private void SelectTab(TabItemData targetTab)

{

if (targetTab == null) return;

HideNoTabsState();

_isSwitchingTab = true;

try

{

if (_activeTab != null && _activeTab != targetTab)

{

if (TxtEditorContent != null)

{

_activeTab.Content = TxtEditorContent.Text;

}

if (TxtTitleVi != null)

{

_activeTab.TitleVi = TxtTitleVi.Text;

}

if (TxtTitleEn != null)

{

_activeTab.TitleEn = TxtTitleEn.Text;

}

if (!string.IsNullOrEmpty(_lastParsedHtml)) _activeTab.PreviewHtml = _lastParsedHtml;

if (!string.IsNullOrEmpty(_lastParsedWikitext)) _activeTab.LastParsedWikitext = _lastParsedWikitext;

if (!string.IsNullOrEmpty(_lastParsedGame)) _activeTab.LastParsedGame = _lastParsedGame;

_activeTab.IsPreviewActive = _isPreviewActive;

_activeTab.AssistantState = CollectAssistantState();

ResetAssistantSession();

}

_activeTab = targetTab;

_currentFilePath = targetTab.FilePath ?? "";

if (!string.IsNullOrEmpty(targetTab.PreviewHtml)) _lastParsedHtml = targetTab.PreviewHtml;

if (!string.IsNullOrEmpty(targetTab.LastParsedWikitext)) _lastParsedWikitext = targetTab.LastParsedWikitext;

if (!string.IsNullOrEmpty(targetTab.LastParsedGame)) _lastParsedGame = targetTab.LastParsedGame;

_isWbPreviewLoaded = false;

// KHÔI PHỤC CHẾ ĐỘ XEM TRƯỚC RIÊNG CỦA TAB ĐƯỢC CHỌN (MỖI TAB ĐỘC LẬP)

_isPreviewActive = targetTab.IsPreviewActive;

if (_isPreviewActive)

{

if (GridEditPane != null) GridEditPane.Visibility = Visibility.Collapsed;

if (GridPreviewPane != null)

{

GridPreviewPane.BeginAnimation(UIElement.OpacityProperty, null);

GridPreviewPane.Opacity = 1.0;

GridPreviewPane.Visibility = Visibility.Visible;

}

if (TxtPreviewBtnLabel != null) TxtPreviewBtnLabel.Text = "Soạn thảo";

string tabText = targetTab.Content ?? "";

bool hasMarkup = ContainsWikitextMarkup(tabText);

string cachedHtml = null;

bool isCached = false;

// Uu tien cao nhat: nap ngay tu PreviewHtml cua chinh tab nay neu da co san

if (!string.IsNullOrEmpty(targetTab.PreviewHtml))

{

cachedHtml = targetTab.PreviewHtml;

isCached = true;

}

else if (hasMarkup)

{

isCached = TryGetCachedPreview(targetTab, tabText, out cachedHtml);

}

if (isCached)

{

if (ScrollLocalPreview != null) ScrollLocalPreview.Visibility = Visibility.Collapsed;

if (GridPreviewLoading != null) GridPreviewLoading.Visibility = Visibility.Collapsed;

if (GridHtmlPreview != null) GridHtmlPreview.Visibility = Visibility.Visible;

try

{

if (WbPreview != null)

{

WbPreview.NavigateToString(cachedHtml);

_isWbPreviewLoaded = true;

}

}

catch { }

if (TxtPreviewStatus != null) TxtPreviewStatus.Text = "Sẵn sàng";

}

else if (!hasMarkup)

{

if (GridPreviewLoading != null) GridPreviewLoading.Visibility = Visibility.Collapsed;

if (GridHtmlPreview != null) GridHtmlPreview.Visibility = Visibility.Collapsed;

if (ScrollLocalPreview != null) ScrollLocalPreview.Visibility = Visibility.Visible;

if (TxtPreviewContent != null) TxtPreviewContent.Text = string.IsNullOrWhiteSpace(tabText) ? "(Chưa có nội dung văn bản để xem trước)" : tabText;

if (TxtPreviewStatus != null) TxtPreviewStatus.Text = string.IsNullOrWhiteSpace(tabText) ? "Chưa có nội dung" : "Sẵn sàng";

}

else

{

// Cần parse từ Fandom: hiện loading và tải ngầm

if (ScrollLocalPreview != null) ScrollLocalPreview.Visibility = Visibility.Collapsed;

if (GridHtmlPreview != null) GridHtmlPreview.Visibility = Visibility.Collapsed;

if (GridPreviewLoading != null) GridPreviewLoading.Visibility = Visibility.Visible;

if (TxtPreviewStatus != null) TxtPreviewStatus.Text = "Đang nạp từ Fandom...";

Dispatcher.BeginInvoke(new Action(async () =>

{

await UpdatePreviewContentAsync();

}), DispatcherPriority.Background);

}

}

else

{

// Tab này ở chế độ Soạn thảo: đóng khung xem trước

if (GridPreviewPane != null)

{

GridPreviewPane.BeginAnimation(UIElement.OpacityProperty, null);

GridPreviewPane.Visibility = Visibility.Collapsed;

GridPreviewPane.Opacity = 1.0;

}

if (GridPreviewLoading != null) GridPreviewLoading.Visibility = Visibility.Collapsed;

if (ScrollLocalPreview != null) ScrollLocalPreview.Visibility = Visibility.Collapsed;

if (TxtPreviewBtnLabel != null) TxtPreviewBtnLabel.Text = "Xem trước";

if (GridEditPane != null && GridNoTabs != null && GridNoTabs.Visibility != Visibility.Visible)

{

AnimatePaneTransition(GridEditPane);

}

}

if (TxtEditorContent != null)

{

TxtEditorContent.Text = targetTab.Content ?? "";
UpdateEditorCharCount(targetTab.Content ?? "");
RunPasteFreezeAndPrecountAsync(targetTab.Content ?? "");

if (string.IsNullOrWhiteSpace(targetTab.Content))

{

TxtEditorContent.ScrollToVerticalOffset(0);

}

}

string currentVi = targetTab.TitleVi;

if (string.IsNullOrWhiteSpace(currentVi))

{

if (!string.IsNullOrWhiteSpace(targetTab.Content))

{

currentVi = ExtractVietnameseTitleFromWikitext(targetTab.Content);

if (!string.IsNullOrWhiteSpace(currentVi))

{

targetTab.TitleVi = currentVi;

if (string.IsNullOrEmpty(targetTab.FilePath) || (!string.IsNullOrEmpty(targetTab.Title) && targetTab.Title.IndexOf("Chưa tiêu đề", StringComparison.OrdinalIgnoreCase) >= 0))

{

targetTab.Title = currentVi + " *";

if (targetTab.TitleBlock != null)

{

targetTab.TitleBlock.Text = targetTab.Title;

targetTab.TitleBlock.ToolTip = currentVi;

}

}

}

}

}

if (TxtTitleVi != null)

{

TxtTitleVi.Text = currentVi ?? "";

}

if (TxtTitleEn != null)

{

TxtTitleEn.Text = targetTab.TitleEn ?? "";

}

if (_activeTab != null && _activeTab.AssistantState != null)

{

RestoreAssistantState(_activeTab.AssistantState);

if (BorderModalAssistant != null && BorderModalAssistant.Visibility == Visibility.Visible)

{

ShowModalAssistant(_currentAssistantTab ?? "auto");

}

}

bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;

UpdateTabBarThemeColors(targetTab);

if (TxtTabVal != null) TxtTabVal.Text = string.Format("{0} Tab", Math.Max(1, _tabList.Count));

if (targetTab.TabBorder != null && ScrollTabContainer != null)

{

// Kiểm tra: nếu tab đang bị khuất ra ngoài mép cuộn thì mới cuộn vào, tránh giật tab

Point tabPos = targetTab.TabBorder.TranslatePoint(new Point(0, 0), ScrollTabContainer);

if (tabPos.X < 0 || (tabPos.X + targetTab.TabBorder.ActualWidth) > ScrollTabContainer.ActualWidth)

{

targetTab.TabBorder.BringIntoView();

}

}

// =========================================================================

// ÉP WPF CẬP NHẬT LẠI KÍCH THƯỚC CHỮ IN ĐẬM TRƯỚC KHI TÍNH VẠCH XANH

// =========================================================================

TabContainer.UpdateLayout();

// Kích hoạt thanh trượt lướt sang tab được chọn

AnimateEditorTabIndicator(targetTab);

SaveTabSession();

UpdateDiscordRpcStatus();

}

finally

{

_isSwitchingTab = false;

}

}

public bool SaveTabWithDialog(TabItemData tab)

{

if (tab == null) return false;

if (_activeTab != tab)

{

SelectTab(tab);

}

else if (TxtEditorContent != null)

{

tab.Content = TxtEditorContent.Text;

}

if (!string.IsNullOrEmpty(tab.FilePath))

{

SaveToPath(tab.FilePath);

return !string.IsNullOrEmpty(_currentFilePath);

}

else

{

SaveFileDialog dlg = new SaveFileDialog();

dlg.Filter = "EtherEditor Project JSON (*.json)|*.json|MediaWiki Text (*.mediawiki)|*.mediawiki";

dlg.InitialDirectory = _projectService.GetSavesDirectory();

dlg.FileName = GetDefaultSaveFileName();

if (dlg.ShowDialog() == true)

{

SaveToPath(dlg.FileName);

return true;

}

return false;

}

}

private void AutoSaveTabSilently(TabItemData tab)

{

if (tab == null) return;

string tgt = (tab == _activeTab && TxtEditorContent != null) ? TxtEditorContent.Text : (tab.Content ?? "");

string src = tab.SourceContent ?? "";

string filePath = tab.FilePath;

if (string.IsNullOrEmpty(filePath))

{

string candidate = ExtractVietnameseTitleFromWikitext(tgt);

if (string.IsNullOrWhiteSpace(candidate))

{

candidate = tab.Title != null ? tab.Title.Replace("*", "").Trim() : "kết_quả";

}

string invalidChars = new string(Path.GetInvalidFileNameChars());

string clean = Regex.Replace(candidate, "[" + Regex.Escape(invalidChars) + "]", "_").Trim();

if (string.IsNullOrWhiteSpace(clean)) clean = "kết_quả";

string savesDir = _projectService.GetSavesDirectory();

filePath = Path.Combine(savesDir, clean + ".json");

}

string titleEn = TxtTitleEn != null ? TxtTitleEn.Text : "";

string titleVi = TxtTitleVi != null ? TxtTitleVi.Text : "";

string gameId = GetSelectedGameId();

var assistantState = (tab == _activeTab ? CollectAssistantState() : tab.AssistantState);

var res = _projectService.SaveWorkspace(filePath, src, tgt, gameId, titleEn, titleVi, assistantState);

if (res != null && res.Status == "success")

{

try
{
    var hs = new HistoryService(GetProjectRootDir());
    string savedPath = res.Path ?? filePath;
    string ext = Path.GetExtension(savedPath).TrimStart('.').ToUpper();
    if (string.IsNullOrEmpty(ext)) ext = "JSON";
    hs.AddEntry(gameId, savedPath, Path.GetFileName(savedPath), ext);
}
catch { }

tab.FilePath = res.Path;

tab.Title = Path.GetFileName(res.Path);

if (tab.TitleBlock != null) tab.TitleBlock.Text = tab.Title;

}

}

private TaskCompletionSource<MessageBoxResult> _confirmModalTcs = null;

public Task<MessageBoxResult> ShowConfirmModalAsync(string title, string message, string primaryBtnText = "Lưu", string cancelBtnText = "Hủy")

{

if (_confirmModalTcs != null && !_confirmModalTcs.Task.IsCompleted)
{
    _confirmModalTcs.TrySetResult(MessageBoxResult.Cancel);
}

_confirmModalTcs = new TaskCompletionSource<MessageBoxResult>();
_isModalClosing = false;

if (BorderModalSettings != null) BorderModalSettings.Visibility = Visibility.Collapsed;
if (BorderModalAssistant != null) BorderModalAssistant.Visibility = Visibility.Collapsed;
if (BorderModalQueue != null) BorderModalQueue.Visibility = Visibility.Collapsed;
if (BorderModalShortcuts != null) BorderModalShortcuts.Visibility = Visibility.Collapsed;

if (TxtConfirmModalTitle != null) TxtConfirmModalTitle.Text = title;

if (TxtConfirmModalMessage != null) TxtConfirmModalMessage.Text = message;

if (BtnConfirmModalSave != null) BtnConfirmModalSave.Content = primaryBtnText;

if (BtnConfirmModalCancel != null) BtnConfirmModalCancel.Content = cancelBtnText;

AnimateShowModal(BorderModalConfirm);

return _confirmModalTcs.Task;

}

private void CloseConfirmModal(MessageBoxResult result)

{

Action resolve = () =>
{
    if (_confirmModalTcs != null && !_confirmModalTcs.Task.IsCompleted)
    {
        _confirmModalTcs.TrySetResult(result);
    }
};

if (GridModalOverlay == null || GridModalOverlay.Visibility != Visibility.Visible || _isModalClosing)
{
    if (BorderModalConfirm != null) BorderModalConfirm.Visibility = Visibility.Collapsed;
    if (GridModalOverlay != null) GridModalOverlay.Visibility = Visibility.Collapsed;
    _isModalClosing = false;
    resolve();
    return;
}

AnimateCloseModal(resolve);

}

private void BtnConfirmModalSave_Click(object sender, RoutedEventArgs e)

{

CloseConfirmModal(MessageBoxResult.Yes);

}

private void BtnConfirmModalCancel_Click(object sender, RoutedEventArgs e)

{

CloseConfirmModal(MessageBoxResult.Cancel);

}

public async Task<bool> PromptSaveAllDirtyTabsOnCloseAsync()

{

return await Task.FromResult(true);

}

private void AnimateEditorTabIndicator(TabItemData targetTab, bool immediate = false)

{

if (BorderEditorTabIndicator == null || targetTab == null || targetTab.TabBorder == null || _tabList == null) return;

// Đảm bảo Border luôn hiển thị

BorderEditorTabIndicator.Visibility = Visibility.Visible;

// Nếu giao diện chưa đo xong kích thước tab, đợi 1 nhịp layout rồi chạy lại

if (targetTab.TabBorder.ActualWidth <= 0)

{

Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>

{

AnimateEditorTabIndicator(targetTab, immediate);

}));

return;

}

try

{

// 1. Tính toán tọa độ mép trái bằng tổng chiều rộng các tab đứng trước

double targetX = 0;

int targetIndex = _tabList.IndexOf(targetTab);

for (int i = 0; i < targetIndex; i++)

{

if (_tabList[i].TabBorder != null)

{

targetX += _tabList[i].TabBorder.ActualWidth;

}

}

double targetWidth = targetTab.TabBorder.ActualWidth;

// =============================================================

// CHỈ BÙ TRÚ ĐÚNG 1PX ĐƯỜNG VIỀN RANH GIỚI:

// =============================================================

if (targetIndex > 0)

{

targetX -= 1; // Chỉ lùi đúng 1px để phủ khít đường viền dọc

}

if (TransEditorTabIndicator == null) return;

bool isFirstTime = immediate || BorderEditorTabIndicator.Opacity == 0;

if (isFirstTime)

{

TransEditorTabIndicator.BeginAnimation(TranslateTransform.XProperty, null);

BorderEditorTabIndicator.BeginAnimation(FrameworkElement.WidthProperty, null);

BorderEditorTabIndicator.Width = targetWidth;

TransEditorTabIndicator.X = targetX;

var fadeIn = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(180));

BorderEditorTabIndicator.BeginAnimation(UIElement.OpacityProperty, fadeIn);

}

else

{

double currentX = TransEditorTabIndicator.X;

double currentW = BorderEditorTabIndicator.ActualWidth > 0 ? BorderEditorTabIndicator.ActualWidth : targetWidth;

// Hiệu ứng trượt lướt sang tab mới

var ease = new QuarticEase { EasingMode = EasingMode.EaseOut };

var animX = new DoubleAnimation(currentX, targetX, TimeSpan.FromMilliseconds(220))

{

EasingFunction = ease

};

var animW = new DoubleAnimation(currentW, targetWidth, TimeSpan.FromMilliseconds(220))

{

EasingFunction = ease

};

TransEditorTabIndicator.BeginAnimation(TranslateTransform.XProperty, animX);

BorderEditorTabIndicator.BeginAnimation(FrameworkElement.WidthProperty, animW);

}

}

catch { }

}

private async void CloseTab(TabItemData tabToClose)

{

if (tabToClose == null || !_tabList.Contains(tabToClose)) return;

// Dong bo noi dung neu tab chuan bi dong la tab dang mo trong editor

if (tabToClose == _activeTab && TxtEditorContent != null)

{

tabToClose.Content = TxtEditorContent.Text;

}

// Neu noi dung trong (empty hoac chi toan khoang trang) thi khong can hien modal xac nhan luu

bool isContentEmpty = string.IsNullOrWhiteSpace(tabToClose.Content);

// Kiem tra xem tab co thay doi chua luu khong

bool isDirty = !isContentEmpty && (

(tabToClose.Title != null && tabToClose.Title.EndsWith("*")) ||

(!string.IsNullOrEmpty(tabToClose.Content) && string.IsNullOrEmpty(tabToClose.FilePath))

);

if (isDirty)

{

string cleanTitle = tabToClose.Title != null ? tabToClose.Title.Replace("*", "").Trim() : "Bài viết";

// Đổi chữ nút thành "Không lưu" (hoặc "Hủy lưu") cho rõ nghĩa

var res = await ShowConfirmModalAsync(

"Lưu thay đổi bài viết?",

string.Format("Bạn có muốn lưu các thay đổi cho '{0}' trước khi đóng không?", cleanTitle),

primaryBtnText: "Có",

cancelBtnText: "Không");

if (res == MessageBoxResult.Yes)

{

// Chọn "Lưu": Mở hộp thoại lưu file. Nếu lưu thành công thì đi tiếp xuống dưới để đóng tab

bool saved = SaveTabWithDialog(tabToClose);

if (!saved) return; // Nếu người dùng hủy ở cửa sổ chọn file thì không đóng tab

}

// Nếu chọn "Không lưu": Bỏ qua việc lưu, KHÔNG return mà đi thẳng xuống dưới để TẮT TAB LUÔN!

}

// Ghi nhan id tab de tai su dung

if (tabToClose.Id > 0)

{

_recycledTabIds.Add(tabToClose.Id);

}

if (!string.IsNullOrEmpty(tabToClose.Title))

{

var matchNum = Regex.Match(tabToClose.Title, @"Chưa\s+tiêu\s+đề-(\d+)", RegexOptions.IgnoreCase);

if (matchNum.Success)

{

int num;

if (int.TryParse(matchNum.Groups[1].Value, out num))

{

_recycledTabIds.Add(num);

}

}

}

int index = _tabList.IndexOf(tabToClose);

bool isClosingActive = (_activeTab == tabToClose);

_tabList.Remove(tabToClose);

// Animation tat tab muot ma: Fade out + Thu hep Width ve 0 (cac tab ben phai truot muot vao vi tri)

Border tabBorder = tabToClose.TabBorder;

if (tabBorder != null && TabContainer != null)

{

tabBorder.IsHitTestVisible = false;

tabBorder.ClipToBounds = true;

double initialWidth = tabBorder.ActualWidth > 0 ? tabBorder.ActualWidth : 120;

tabBorder.Width = initialWidth;

var animFade = new DoubleAnimation(tabBorder.Opacity, 0.0, TimeSpan.FromMilliseconds(160))

{

EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }

};

var animWidth = new DoubleAnimation(initialWidth, 0.0, TimeSpan.FromMilliseconds(180))

{

EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }

};

animWidth.Completed += (s, e) =>

{

if (TabContainer != null)

{

TabContainer.Children.Remove(tabBorder);

}

try

{

tabToClose.Content = null;

tabToClose.SourceContent = null;

tabToClose.PreviewHtml = null;

tabToClose.LastParsedWikitext = null;

tabToClose.LastParsedGame = null;

tabToClose.TabBorder = null;

tabToClose.TopIndicator = null;

tabToClose.IconPath = null;

tabToClose.TitleBlock = null;

tabToClose.ClosePath = null;

if (tabToClose.AssistantState != null)

{

tabToClose.AssistantState.Clear();

tabToClose.AssistantState = null;

}

}

catch { }

};

tabBorder.BeginAnimation(UIElement.OpacityProperty, animFade);

tabBorder.BeginAnimation(FrameworkElement.WidthProperty, animWidth);

}

if (_tabList.Count == 0)

{

_activeTab = null;

_tabCounter = 1;

ShowNoTabsState();

UpdateDiscordRpcStatus();

return;

}

if (isClosingActive)

{

int targetIndex = (index > 0) ? index - 1 : 0;

SelectTab(_tabList[targetIndex]);

}

else

{

if (TxtTabVal != null) TxtTabVal.Text = string.Format("{0} Tab", Math.Max(1, _tabList.Count));

if (_activeTab != null) AnimateEditorTabIndicator(_activeTab);

SaveTabSession();

UpdateDiscordRpcStatus();

}

}

private void CloseOtherTabs(TabItemData keepTab)

{

if (keepTab == null) return;

var others = _tabList.Where(t => t != keepTab).ToList();

foreach (var t in others)

{

CloseTab(t);

}

}

private void CloseTabsToRight(TabItemData currentTab)

{

if (currentTab == null) return;

int idx = _tabList.IndexOf(currentTab);

if (idx >= 0 && idx < _tabList.Count - 1)

{

var toRight = _tabList.Skip(idx + 1).ToList();

foreach (var t in toRight)

{

CloseTab(t);

}

}

}

private void CloseAllTabs()

{

var all = _tabList.ToList();

foreach (var t in all)

{

CloseTab(t);

}

}

private int GetOpenTabCount()

{

return Math.Max(0, _tabList.Count);

}

private void BtnAddTab_Click(object sender, RoutedEventArgs e)

{

AddNewTab();

}

private void BtnCloseFirstTab_Click(object sender, MouseButtonEventArgs e)

{

e.Handled = true;

if (_tabList.Count > 0)

{

CloseTab(_tabList[0]);

}

}

#endregion

#region Fandom Wiki Recent Changes Sync

private void InitRecentChangesSync()

{

UpdateRecentChangesIntervalFromSettings();

string game = GetSelectedGameId();

_latestRecentChangesTimestamp = null;

_localChangesList.Clear();

FetchWikiRecentChangesAsync(game, null);

if (_recentChangesTimer == null)

{

_recentChangesTimer = new DispatcherTimer();

_recentChangesTimer.Interval = TimeSpan.FromSeconds(1);

_recentChangesTimer.Tick += RecentChangesTimer_Tick;

}

bool isAutoScanEnabled = ChkAutoScanRecent == null || ChkAutoScanRecent.IsChecked == true;

if (isAutoScanEnabled)

{

_recentChangesCountdown = _recentChangesInterval;

_recentChangesTimer.Start();

}

else

{

_recentChangesTimer.Stop();

if (TxtSyncTime != null) TxtSyncTime.Text = "Tắt";

}

}

private void UpdateRecentChangesIntervalFromSettings()

{

if (CmbUpdateInterval != null)

{

switch (CmbUpdateInterval.SelectedIndex)

{

case 0: _recentChangesInterval = 1200; break; // 20 phút

case 1: _recentChangesInterval = 1800; break; // 30 phút (Mặc định)

case 2: _recentChangesInterval = 3600; break; // 60 phút (1 giờ)

case 3: _recentChangesInterval = 5400; break; // 90 phút (1.5 giờ)

case 4: _recentChangesInterval = 7200; break; // 120 phút (2 giờ)

default: _recentChangesInterval = 1800; break;

}

}

}

private void UpdateAutoSaveIntervalFromSettings()

{

if (_autoSavePeriodicTimer == null) return;

if (CmbAutoSaveInterval != null)

{

switch (CmbAutoSaveInterval.SelectedIndex)

{

case 0: // 5 phút (Mặc định)

_autoSavePeriodicTimer.Interval = TimeSpan.FromMinutes(5);

if (!_autoSavePeriodicTimer.IsEnabled) _autoSavePeriodicTimer.Start();

break;

case 1: // 10 phút

_autoSavePeriodicTimer.Interval = TimeSpan.FromMinutes(10);

if (!_autoSavePeriodicTimer.IsEnabled) _autoSavePeriodicTimer.Start();

break;

case 2: // 15 phút

_autoSavePeriodicTimer.Interval = TimeSpan.FromMinutes(15);

if (!_autoSavePeriodicTimer.IsEnabled) _autoSavePeriodicTimer.Start();

break;

case 3: // 25 phút

_autoSavePeriodicTimer.Interval = TimeSpan.FromMinutes(25);

if (!_autoSavePeriodicTimer.IsEnabled) _autoSavePeriodicTimer.Start();

break;

case 4: // 40 phút

_autoSavePeriodicTimer.Interval = TimeSpan.FromMinutes(40);

if (!_autoSavePeriodicTimer.IsEnabled) _autoSavePeriodicTimer.Start();

break;

case 5: // Tắt tự động lưu định kỳ

_autoSavePeriodicTimer.Stop();

break;

default:

_autoSavePeriodicTimer.Interval = TimeSpan.FromMinutes(5);

if (!_autoSavePeriodicTimer.IsEnabled) _autoSavePeriodicTimer.Start();

break;

}

}

}

private void RecentChangesTimer_Tick(object sender, EventArgs e)

{

if (_lastAutoSaveTime != DateTime.MinValue && TxtAutoSaveStatus != null && TxtAutoSaveStatus.Text.StartsWith("Đã lưu"))
{
    string elapsedText = FormatSavedElapsedText();
    if (TxtAutoSaveStatus.Text != elapsedText) TxtAutoSaveStatus.Text = elapsedText;
}

if (BorderSidebarRecentChanges != null && BorderSidebarRecentChanges.Visibility != Visibility.Visible) return;

if (ChkAutoScanRecent != null && ChkAutoScanRecent.IsChecked == false)

{

if (TxtSyncTime != null) TxtSyncTime.Text = "Tắt";

return;

}

_recentChangesCountdown--;

if (_recentChangesCountdown < 0)

{

_recentChangesCountdown = _recentChangesInterval;

string game = GetSelectedGameId();

FetchWikiRecentChangesAsync(game, _latestRecentChangesTimestamp);

}

}

private async void FetchWikiRecentChangesAsync(string game, string since)

{

if (_lastAutoSaveTime != DateTime.MinValue && TxtAutoSaveStatus != null && TxtAutoSaveStatus.Text.StartsWith("Đã lưu"))
{
    string elapsedText = FormatSavedElapsedText();
    if (TxtAutoSaveStatus.Text != elapsedText) TxtAutoSaveStatus.Text = elapsedText;
}

if (BorderSidebarRecentChanges != null && BorderSidebarRecentChanges.Visibility != Visibility.Visible) return;

if (_isFetchingRecentChanges) return;

_isFetchingRecentChanges = true;

if (string.IsNullOrEmpty(since) && _localChangesList.Count == 0)

{

if (TxtWikiHistoryLoading != null) TxtWikiHistoryLoading.Visibility = Visibility.Visible;

if (TxtWikiHistoryStatus != null) TxtWikiHistoryStatus.Visibility = Visibility.Collapsed;

}

try

{

var res = await _recentChangesService.FetchRecentChangesAsync(game, since);

if (TxtWikiHistoryLoading != null) TxtWikiHistoryLoading.Visibility = Visibility.Collapsed;

if (res != null && res.status == "success" && res.changes != null)

{

RenderWikiRecentChanges(res.changes, !string.IsNullOrEmpty(since));

}

else if (_localChangesList.Count == 0)

{

if (TxtWikiHistoryStatus != null)

{

TxtWikiHistoryStatus.Text = "Không lấy được hoạt động";

TxtWikiHistoryStatus.Visibility = Visibility.Visible;

}

}

}

catch (Exception ex)

{

if (TxtWikiHistoryLoading != null) TxtWikiHistoryLoading.Visibility = Visibility.Collapsed;

if (_localChangesList.Count == 0 && TxtWikiHistoryStatus != null)

{

TxtWikiHistoryStatus.Text = "Lỗi tải hoạt động Wiki";

TxtWikiHistoryStatus.Visibility = Visibility.Visible;

}

Console.WriteLine("Recent Changes fetch error: " + ex.Message);

}

finally

{

_isFetchingRecentChanges = false;

}

}

private void RenderWikiRecentChanges(List<WikiRecentChangeItem> changes, bool isDelta)

{

_recentChangesCountdown = _recentChangesInterval;

// XỬ LÝ ĐỒNG BỘ ĐỊNH KỲ (DELTA UPDATE): KHI CÓ THAY ĐỔI MỚI -> CHẠY ANIMATION ĐẨY XUỐNG

if (isDelta && _localChangesList.Count > 0)

{

// Lọc ra các mục thực sự mới (chưa có trong danh sách hiện tại)

var newItems = new List<WikiRecentChangeItem>();

if (changes != null && changes.Count > 0)

{

foreach (var ch in changes)

{

bool exists = false;

for (int k = 0; k < _localChangesList.Count; k++)

{

if (_localChangesList[k].timestamp == ch.timestamp && _localChangesList[k].title == ch.title)

{

exists = true;

break;

}

}

if (!exists)

{

newItems.Add(ch);

}

}

}

// Nếu KHÔNG có mục mới nào -> Hoàn toàn không làm gì cả (không reflow, không animation)

if (newItems.Count == 0)

{

return;

}

// CÓ MỤC MỚI -> Chớp sáng nhẹ nhãn thời gian đồng bộ màu xanh nước biển

if (TxtSyncTime != null)

{

TxtSyncTime.Foreground = new SolidColorBrush(Color.FromRgb(56, 189, 248));

DispatcherTimer flashTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.2) };

flashTimer.Tick += (flSender, flArgs) =>

{

flashTimer.Stop();

if (TxtSyncTime != null) TxtSyncTime.Foreground = new SolidColorBrush(Color.FromRgb(133, 133, 133));

};

flashTimer.Start();

}

// Cập nhật danh sách bộ nhớ đệm

var updatedList = new List<WikiRecentChangeItem>(newItems);

updatedList.AddRange(_localChangesList);

if (updatedList.Count > 9)

{

updatedList = updatedList.GetRange(0, 9);

}

_localChangesList = updatedList;

if (_localChangesList.Count > 0)

{

_latestRecentChangesTimestamp = _localChangesList[0].timestamp;

}

if (StackWikiHistory == null) return;

if (TxtWikiHistoryStatus != null) TxtWikiHistoryStatus.Visibility = Visibility.Collapsed;

double rowHeight = 65.0;

double totalPushOffset = newItems.Count * rowHeight;

var easeFunction = new CubicEase { EasingMode = EasingMode.EaseOut };

var animDuration = TimeSpan.FromMilliseconds(420);

// 1. Áp dụng hiệu ứng đẩy xuống (Push-Down) cho tất cả các hàng cũ đã có

foreach (UIElement oldChild in StackWikiHistory.Children)

{

var tt = new TranslateTransform(0, -totalPushOffset);

oldChild.RenderTransform = tt;

var slideAnim = new DoubleAnimation

{

From = -totalPushOffset,

To = 0,

Duration = animDuration,

EasingFunction = easeFunction

};

tt.BeginAnimation(TranslateTransform.YProperty, slideAnim);

}

// 2. Chèn các hàng mới lên đầu và chạy animation Slide Down + Fade In

for (int i = newItems.Count - 1; i >= 0; i--)

{

var item = newItems[i];

Border card = CreateRecentChangeCard(item, i, false);

double startY = -((newItems.Count - i) * rowHeight);

var tt = new TranslateTransform(0, startY);

card.RenderTransform = tt;

card.Opacity = 0.0;

StackWikiHistory.Children.Insert(0, card);

var slideAnim = new DoubleAnimation

{

From = startY,

To = 0,

Duration = animDuration,

EasingFunction = easeFunction

};

var fadeAnim = new DoubleAnimation

{

From = 0.0,

To = 1.0,

Duration = TimeSpan.FromMilliseconds(350),

EasingFunction = easeFunction

};

tt.BeginAnimation(TranslateTransform.YProperty, slideAnim);

card.BeginAnimation(UIElement.OpacityProperty, fadeAnim);

}

// 3. Giới hạn tối đa 9 hàng trên giao diện (xóa bớt hàng dư ở cuối)

while (StackWikiHistory.Children.Count > 9)

{

StackWikiHistory.Children.RemoveAt(StackWikiHistory.Children.Count - 1);

}

// Cập nhật lại đường viền hàng cuối cùng

for (int i = 0; i < StackWikiHistory.Children.Count; i++)

{

var b = StackWikiHistory.Children[i] as Border;

if (b != null)

{

b.BorderThickness = (i == StackWikiHistory.Children.Count - 1) ? new Thickness(0) : new Thickness(0, 0, 0, 1);

b.BorderBrush = _recentChangeDividerBrush;

}

}

return;

}

// NẠP DỮ LIỆU BAN ĐẦU HOẶC KHI CHUYỂN TAB GAME

if (changes != null && changes.Count > 0)

{

_localChangesList = new List<WikiRecentChangeItem>(changes);

if (_localChangesList.Count > 9)

{

_localChangesList = _localChangesList.GetRange(0, 9);

}

if (_localChangesList.Count > 0)

{

_latestRecentChangesTimestamp = _localChangesList[0].timestamp;

}

}

if (StackWikiHistory == null) return;

StackWikiHistory.Children.Clear();

if (_localChangesList.Count == 0)

{

if (TxtWikiHistoryStatus != null)

{

TxtWikiHistoryStatus.Text = "Chưa có hoạt động gần đây";

TxtWikiHistoryStatus.Visibility = Visibility.Visible;

}

return;

}

else

{

if (TxtWikiHistoryStatus != null) TxtWikiHistoryStatus.Visibility = Visibility.Collapsed;

}

for (int i = 0; i < _localChangesList.Count; i++)

{

bool isLast = (i == _localChangesList.Count - 1);

Border card = CreateRecentChangeCard(_localChangesList[i], i, isLast);

StackWikiHistory.Children.Add(card);

}

}

// Đường gạch ngăn cách giữa các mục: Mờ dần ở 2 đầu mút

private static readonly LinearGradientBrush _recentChangeDividerBrush = new Func<LinearGradientBrush>(() =>

{

var brush = new LinearGradientBrush

{

StartPoint = new Point(0, 0),

EndPoint = new Point(1, 0)

};

brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.0));

brush.GradientStops.Add(new GradientStop(Color.FromArgb(20, 255, 255, 255), 0.15));

brush.GradientStops.Add(new GradientStop(Color.FromArgb(55, 255, 255, 255), 0.5));

brush.GradientStops.Add(new GradientStop(Color.FromArgb(20, 255, 255, 255), 0.85));

brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 1.0));

brush.Freeze();

return brush;

})();

private Border CreateRecentChangeCard(WikiRecentChangeItem item, int index, bool isLastItem)

{

bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;

var baseBg = Brushes.Transparent;

var hoverBg = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#f1f5f9" : "#24242b"));

var card = new Border

{

Background = baseBg,

BorderBrush = isLight ? (Brush)new SolidColorBrush((Color)ColorConverter.ConvertFromString("#e2e8f0")) : (Brush)_recentChangeDividerBrush,

BorderThickness = isLastItem ? new Thickness(0) : new Thickness(0, 0, 0, 1),

Padding = new Thickness(14, 13, 12, 13),

MinHeight = 65.0,

VerticalAlignment = VerticalAlignment.Stretch,

Cursor = Cursors.Arrow

};

var cardStack = new StackPanel

{

VerticalAlignment = VerticalAlignment.Center

};

// Row 1: Title with file icon (Single line with ellipsis)

var titleGrid = new Grid { Margin = new Thickness(0, 0, 0, 5) };

titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

var fileIcon = new System.Windows.Shapes.Path

{

Data = Geometry.Parse("M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z M14 2v6h6"),

Stroke = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#64748b" : "#94a3b8")),

StrokeThickness = 1.3,

Width = 12,

Height = 12,

Stretch = Stretch.Uniform,

Margin = new Thickness(0, 1, 6, 0),

VerticalAlignment = VerticalAlignment.Center

};

Grid.SetColumn(fileIcon, 0);

var txtTitle = new TextBlock

{

Text = item.title ?? "",

Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#0f172a" : "#f8fafc")),

FontSize = 12.5,

FontWeight = FontWeights.SemiBold,

TextTrimming = TextTrimming.CharacterEllipsis,

TextWrapping = TextWrapping.NoWrap,

MaxHeight = 18,

LineHeight = 18,

VerticalAlignment = VerticalAlignment.Center

};

Grid.SetColumn(txtTitle, 1);

titleGrid.Children.Add(fileIcon);

titleGrid.Children.Add(txtTitle);

cardStack.Children.Add(titleGrid);

// Row 2: Metadata (User + Time)

var metaRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

var userIcon = new System.Windows.Shapes.Path

{

Data = Geometry.Parse("M20 21v-2a4 4 0 0 0-4-4H8a4 4 0 0 0-4 4v2 M12 3a4 4 0 1 0 0 8 4 4 0 0 0 0-8z"),

Stroke = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#2563eb" : "#60a5fa")),

StrokeThickness = 1.3,

Width = 11,

Height = 11,

Stretch = Stretch.Uniform,

Margin = new Thickness(0, 0, 5, 0),

VerticalAlignment = VerticalAlignment.Center

};

var txtUser = new TextBlock

{

Text = item.user ?? "",

Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#2563eb" : "#93c5fd")),

FontSize = 11,

FontWeight = FontWeights.SemiBold,

VerticalAlignment = VerticalAlignment.Center

};

var txtDot = new TextBlock

{

Text = " · ",

Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#64748b")),

FontSize = 10.5,

VerticalAlignment = VerticalAlignment.Center

};

var txtTime = new TextBlock

{

Text = item.FormattedTime,

Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#64748b" : "#94a3b8")),

FontSize = 10.5,

VerticalAlignment = VerticalAlignment.Center

};

metaRow.Children.Add(userIcon);

metaRow.Children.Add(txtUser);

metaRow.Children.Add(txtDot);

metaRow.Children.Add(txtTime);

cardStack.Children.Add(metaRow);

card.Child = cardStack;

// Rich Tooltip with full metadata and comment

card.ToolTip = string.Format("📄 {0}\n👤 {1} · {2}\n💬 {3}",

item.title ?? "",

item.user ?? "Không rõ",

item.FormattedTime,

item.SafeComment);

// Hover effect

card.MouseEnter += (s, ev) =>

{

card.Background = hoverBg;

};

card.MouseLeave += (s, ev) =>

{

card.Background = baseBg;

};

return card;

}

#endregion

#region UI & Editor Helpers

public static bool IsDialogueLine(string tr)

{

if (string.IsNullOrWhiteSpace(tr)) return false;

// 1. Skip delimiters {{Dialogue start}} and {{Dialogue end}}

if (Regex.IsMatch(tr, @"^\{\{\s*[Dd]ialogue\s+(?:start|end)\b", RegexOptions.IgnoreCase))

{

return false;

}

// 2. Pure standalone structural templates (bắt đầu dòng bằng template danh sách quái/combat/navbox không có speaker/tiêu đề đợt)

if (Regex.IsMatch(tr, @"^\{\{\s*(?:[Ee]nemy\s+[Ll]ist|[Ee]nemies|[Dd]rop|[Ii]tem\s+[Ll]ist|[Cc]ombat|[Bb]attle|[Cc]ard|[Nn]avbox|[Ii]nfobox|[Cc]haracter\s+[Aa]scension)\b", RegexOptions.IgnoreCase))

{

return false;

}

// 3. Dialogue templates: {{Dialogue|...}}, {{DIcon|...}}, {{Vo|...}}, {{A|...}}, {{Traveler}} (kể cả có tiền tố bullet :;*# hoặc chú thích <!--...-->)
if (Regex.IsMatch(tr, @"^[:;*#\s]*(?:<!--[\s\S]*?-->\s*)*\{\{\s*(?:Dialogue|Vo|VO|DIcon|dicon|A|Sound|PlayMusic|Audio|Traveler)\b", RegexOptions.IgnoreCase))
{
    return true;
}

// 4. Speaker line (bắt buộc phải có thụt dòng [:;*#] HOẶC có dấu hai chấm ':' của người nói)
// Ví dụ: :'''March 7th:''', :::{{A|VO...}} '''Asat Pramad''', #* '''Battle 1:''', '''Paimon:''' Lời thoại, :''"Speaker:"'', ::'''[[Welt]]:'''
// Tránh bắt nhầm văn bản thường mở đầu bài: '''Frigid Prowlers''' are [[Enemy/Elite|Elite]] enemies...
if (Regex.IsMatch(tr, @"^(?::+|;+|#+[*#]*)\s*(?:(?:\{\{[^}]+\}\}|<!--[\s\S]*?-->)\s*)*(?:'''|''""|'""|'''""|""'|''|"")(?:\s*\[\[.+?\]\]\s*|[^:\n\r'""“”]+?):?('''|""''|""'''|""'|'""|''|""|'|”)", RegexOptions.IgnoreCase)
    || Regex.IsMatch(tr, @"^(?:(?::+|;+|#+[*#]*)\s*(?:(?:\{\{[^}]+\}\}|<!--[\s\S]*?-->)\s*)*|(?:\s*(?:\{\{[^}]+\}\}|<!--[\s\S]*?-->)\s*)*)(?:'''|''""|'""|'''""|""'|''|"")(?:\s*\[\[.+?\]\]\s*|[^:\n\r'""“”]+?)(?::\s*(?:'''|""''|""'''|""'|'""|''|""|'|”)|(?:'''|""''|""'''|""'|'""|''|""|'|”)\s*:)", RegexOptions.IgnoreCase))
{
    return true;
}

// 5. Dialogue line starting with colon bullet & quotes: : "..." or : “...” or ::; "..."

if (Regex.IsMatch(tr, @"^[:;*#\s]+[""“]", RegexOptions.IgnoreCase))

{

return true;

}

// 6. Dialogue branch/action note in parentheses: ::;(If the roll is a Miss) or :(Chạy trốn...)

if (Regex.IsMatch(tr, @"^[:;*#\s]+\([^)]{2,}\)", RegexOptions.IgnoreCase))

{

return false;

}

return false;

}

private void InsertOrWrapText(string prefix, string suffix, string defaultText)
        {
            if (TxtEditorContent == null) return;
            string selected = TxtEditorContent.SelectedText;
            if (!string.IsNullOrEmpty(selected))
            {
                string trimmed = selected.Trim();
                if (!string.IsNullOrEmpty(trimmed))
                {
                    int startIdx = selected.IndexOf(trimmed, StringComparison.Ordinal);
                    string leading = startIdx > 0 ? selected.Substring(0, startIdx) : "";
                    string trailing = selected.Substring(startIdx + trimmed.Length);
                    string actualSuffix = suffix == "|Tên_Hiển_Thị]]" ? ("|" + trimmed + "]]") : suffix;
                    TxtEditorContent.SelectedText = leading + prefix + trimmed + actualSuffix + trailing;
                }
                else
                {
                    TxtEditorContent.SelectedText = prefix + defaultText + suffix;
                }
            }
            else
            {
                TxtEditorContent.Focus();
                string insertText = prefix + defaultText + suffix;
                TxtEditorContent.SelectedText = insertText;
            }
            TxtEditorContent.Focus();
        }

        private TextBox _lastAssistantEditTextBox = null;
        private int _lastAssistantSelStart = 0;
        private int _lastAssistantSelLength = 0;

        private void InsertTextIntoEditor(string text)
        {
            if (string.IsNullOrEmpty(text)) return;

            // Khi bảng Hỗ trợ biên tập đang mở: chèn trực tiếp vào ô nhập liệu (bôi đen / con trỏ) đang thao tác
            if (BorderModalAssistant != null && BorderModalAssistant.Visibility == Visibility.Visible)
            {
                if (_lastAssistantEnInteractedMoreRecently && _lastAssistantEnTextBox != null && _lastAssistantEnTextBox.IsLoaded)
                {
                    var siblingVi = FindSiblingEditableViBox(_lastAssistantEnTextBox);
                    if (siblingVi != null && !ReferenceEquals(siblingVi, _lastAssistantEditTextBox))
                    {
                        _lastAssistantEditTextBox = siblingVi;
                        _lastAssistantSelStart = siblingVi.SelectionStart;
                        _lastAssistantSelLength = siblingVi.SelectionLength;
                    }
                    _lastAssistantEnInteractedMoreRecently = false;
                }

                if (_lastAssistantEditTextBox != null && _lastAssistantEditTextBox.IsLoaded && !_lastAssistantEditTextBox.IsReadOnly)
                {
                    string current = _lastAssistantEditTextBox.Text ?? "";
                    int start = Math.Max(0, Math.Min(_lastAssistantSelStart, current.Length));
                    int len = Math.Max(0, Math.Min(_lastAssistantSelLength, current.Length - start));

                    // Nếu đang bôi đen bên ô Tiếng Anh mà chưa bôi đen bên ô Tiếng Việt, tự tìm đúng cụm đó trong ô Tiếng Việt
                    if (len == 0 && !string.IsNullOrWhiteSpace(_lastSelectedAssistantEnText))
                    {
                        string enNeedle = _lastSelectedAssistantEnText.Trim();
                        int matchIdx = current.IndexOf(enNeedle, StringComparison.OrdinalIgnoreCase);
                        if (matchIdx >= 0)
                        {
                            start = matchIdx;
                            len = enNeedle.Length;
                        }
                    }

                    _lastAssistantEditTextBox.Text = current.Substring(0, start) + text + current.Substring(start + len);
                    _lastAssistantEditTextBox.Focus();
                    _lastAssistantEditTextBox.SelectionStart = start + text.Length;
                    _lastAssistantEditTextBox.SelectionLength = 0;
                    _lastAssistantSelStart = start + text.Length;
                    _lastAssistantSelLength = 0;
                    return;
                }

                if (!string.IsNullOrWhiteSpace(_lastSelectedAssistantEnText))
                {
                    string enNeedle = _lastSelectedAssistantEnText.Trim();
                    var matched = FindMatchingProseCardsForTerm(enNeedle);
                    if (matched.Count > 0 && matched[0].ViBox != null)
                    {
                        var targetBox = matched[0].ViBox;
                        string cur = targetBox.Text ?? "";
                        int matchIdx = cur.IndexOf(enNeedle, StringComparison.OrdinalIgnoreCase);
                        if (matchIdx >= 0)
                        {
                            targetBox.Text = cur.Substring(0, matchIdx) + text + cur.Substring(matchIdx + enNeedle.Length);
                            _assistantProseDrafts[matched[0].LineNum] = targetBox.Text;
                            targetBox.Focus();
                            targetBox.SelectionStart = matchIdx + text.Length;
                            targetBox.SelectionLength = 0;
                            return;
                        }
                    }
                }

                ShowNotification("Vui lòng đặt con trỏ hoặc bôi đen vị trí cần chèn trong ô bản dịch trước!", "Chèn", NotificationType.Info);
                return;
            }

            if (TxtEditorContent != null)
            {
                TxtEditorContent.Focus();
                TxtEditorContent.SelectedText = text;
                TxtEditorContent.Focus();
            }
        }

private void BtnCloseModal_Click(object sender, RoutedEventArgs e)

{

AnimateCloseModal();

}

private void BtnSettingsMenu_Click(object sender, RoutedEventArgs e)

{

ShowModalSettings();

}

private void AssistantTextBox_SelectionChanged(object sender, RoutedEventArgs e)
{
    var tb = e.OriginalSource as TextBox;
    if (tb != null && tb.IsKeyboardFocused && tb != TxtLookupQuery && !tb.IsReadOnly)
    {
        if (_lastAssistantEnTextBox != null && !ReferenceEquals(_lastAssistantEnTextBox, FindSiblingEnBoxForVi(tb)))
        {
            if (_lastAssistantEnTextBox.SelectionLength > 0)
                _lastAssistantEnTextBox.SelectionLength = 0;
            _lastSelectedAssistantEnText = "";
        }
        _lastAssistantEditTextBox = tb;
        _lastAssistantSelStart = tb.SelectionStart;
        _lastAssistantSelLength = tb.SelectionLength;
        _lastAssistantEnInteractedMoreRecently = false;
    }
}

private static TextBox FindSiblingEnBoxForVi(DependencyObject viBox)
{
    if (viBox == null) return null;
    DependencyObject cur = viBox;
    for (int depth = 0; depth < 6 && cur != null; depth++)
    {
        cur = VisualTreeHelper.GetParent(cur);
        if (cur == null) break;
        if (cur is Grid || cur is StackPanel)
        {
            int count = VisualTreeHelper.GetChildrenCount(cur);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(cur, i);
                if (ReferenceEquals(child, viBox)) continue;
                var tb = FindTextBoxInElement(child);
                if (tb != null && tb.IsReadOnly && tb.IsVisible) return tb;
            }
        }
    }
    return null;
}

private string _lastSelectedAssistantEnText = "";
private TextBox _lastAssistantEnTextBox = null;
private bool _lastAssistantEnInteractedMoreRecently = false;

private static TextBox FindSiblingEditableViBox(DependencyObject enBox)
{
    if (enBox == null) return null;
    DependencyObject cur = enBox;
    for (int depth = 0; depth < 6 && cur != null; depth++)
    {
        cur = VisualTreeHelper.GetParent(cur);
        if (cur == null) break;
        if (cur is Grid || cur is StackPanel)
        {
            var found = FindFirstEditableTextBoxVisual(cur, enBox);
            if (found != null) return found;
        }
    }
    return null;
}

private static TextBox FindFirstEditableTextBoxVisual(DependencyObject root, DependencyObject skipBranch)
{
    if (root == null || ReferenceEquals(root, skipBranch)) return null;
    var tb = root as TextBox;
    if (tb != null && !tb.IsReadOnly && tb.IsVisible) return tb;
    int count = VisualTreeHelper.GetChildrenCount(root);
    for (int i = 0; i < count; i++)
    {
        var child = VisualTreeHelper.GetChild(root, i);
        var res = FindFirstEditableTextBoxVisual(child, skipBranch);
        if (res != null) return res;
    }
    return null;
}

private static TextBox FindTextBoxInElement(DependencyObject root)
{
    if (root == null) return null;
    var tb = root as TextBox;
    if (tb != null) return tb;
    var border = root as Border;
    if (border != null && border.Child != null)
    {
        var inner = FindTextBoxInElement(border.Child);
        if (inner != null) return inner;
    }
    var panel = root as Panel;
    if (panel != null)
    {
        foreach (UIElement child in panel.Children)
        {
            var inner = FindTextBoxInElement(child);
            if (inner != null) return inner;
        }
    }
    return null;
}

public void AttachEnglishAreaContextMenu(FrameworkElement element, Func<string> getFallbackText = null)
{
    if (element == null) return;
    var enTb = FindTextBoxInElement(element);
    if (enTb != null)
    {
        enTb.SelectionChanged += (s, e) =>
        {
            if (_lastAssistantEnTextBox != null && !ReferenceEquals(_lastAssistantEnTextBox, enTb) && _lastAssistantEnTextBox.SelectionLength > 0)
            {
                _lastAssistantEnTextBox.SelectionLength = 0;
            }
            _lastAssistantEnTextBox = enTb;
            _lastAssistantEnInteractedMoreRecently = true;
            if (!string.IsNullOrWhiteSpace(enTb.SelectedText))
            {
                _lastSelectedAssistantEnText = enTb.SelectedText;
            }
            else if (enTb.IsKeyboardFocusWithin)
            {
                _lastSelectedAssistantEnText = "";
            }
        };
        var menu = BuildAssistantTextContextMenu(enTb, true, getFallbackText);
        enTb.ContextMenu = menu;
        if (!ReferenceEquals(element, enTb))
        {
            element.ContextMenu = menu;
        }
    }
    else
    {
        element.ContextMenu = BuildAssistantTextContextMenu(null, true, getFallbackText);
    }
}

private static int ParseLineBadgeNumber(string badgeText)
{
    if (string.IsNullOrEmpty(badgeText)) return -1;
    int parsed;
    return int.TryParse(badgeText.Trim().TrimStart('#'), out parsed) ? parsed : -1;
}

private void MakeLineBadgeClickable(Border badge, int lineNum, Func<string> getFindText = null)
{
    if (badge == null) return;
    if (lineNum <= 0 && getFindText == null) return;
    badge.Cursor = Cursors.Hand;
    if (badge.ToolTip == null)
    {
        badge.ToolTip = lineNum > 0
            ? string.Format("Nhấn để nhảy tới dòng #{0} trong bài viết", lineNum)
            : "Nhấn để nhảy tới vị trí trong bài viết";
    }
    badge.MouseLeftButtonUp += (s, e) =>
    {
        string findText = getFindText != null ? getFindText() : null;
        ScrollToLineInEditor(lineNum, findText);
        e.Handled = true;
    };
}

private int BatchRenameSectionTag(string oldName, string newName)
{
    if (TxtEditorContent == null || oldName == null || string.IsNullOrWhiteSpace(newName) || oldName == newName) return 0;
    string text = TxtEditorContent.Text ?? "";
    int count = 0;
    string updated = Regex.Replace(
        text,
        @"(<section\s+(?:begin|end)\s*=\s*)(?:""([^""]*)""|'([^']*)'|([^\s/>]+))(\s*/>)",
        m =>
        {
            string val = m.Groups[2].Success ? m.Groups[2].Value : (m.Groups[3].Success ? m.Groups[3].Value : m.Groups[4].Value);
            if (string.Equals(val, oldName, StringComparison.Ordinal))
            {
                count++;
                return m.Groups[1].Value + "\"" + newName + "\"" + m.Groups[5].Value;
            }
            return m.Value;
        },
        RegexOptions.IgnoreCase);

    if (count > 0)
    {
        if (TxtEditorContent.Document != null)
            TxtEditorContent.Document.Replace(0, TxtEditorContent.Document.TextLength, updated);
        else
            TxtEditorContent.Text = updated;
    }
    return count;
}

private int BatchRenameRefTag(string oldName, string newName)
{
    if (TxtEditorContent == null || string.IsNullOrWhiteSpace(oldName) || string.IsNullOrWhiteSpace(newName) || oldName == newName) return 0;
    string text = TxtEditorContent.Text ?? "";
    int count = 0;
    string updated = Regex.Replace(
        text,
        @"(<ref\b[^>]*?\bname\s*=\s*)(?:""([^""]+)""|'([^']+)'|([^\s/>]+))",
        m =>
        {
            string val = m.Groups[2].Success ? m.Groups[2].Value : (m.Groups[3].Success ? m.Groups[3].Value : m.Groups[4].Value);
            if (string.Equals(val, oldName, StringComparison.Ordinal))
            {
                count++;
                return m.Groups[1].Value + "\"" + newName + "\"";
            }
            return m.Value;
        },
        RegexOptions.IgnoreCase);

    if (count > 0)
    {
        if (TxtEditorContent.Document != null)
            TxtEditorContent.Document.Replace(0, TxtEditorContent.Document.TextLength, updated);
        else
            TxtEditorContent.Text = updated;
    }
    return count;
}

public void ScrollToLineInEditor(int lineNum, string findText = null)
{
    if (TxtEditorContent == null || TxtEditorContent.Document == null) return;
    try
    {
        if (BorderModalAssistant != null && BorderModalAssistant.Visibility == Visibility.Visible)
        {
            AnimateCloseModal();
        }

        var doc = TxtEditorContent.Document;
        int targetLine = -1;
        int selOffset = -1;
        int selLength = 0;

        if (lineNum > 0 && lineNum <= doc.LineCount)
        {
            targetLine = lineNum;
            var docLine = doc.GetLineByNumber(lineNum);
            selOffset = docLine.Offset;
            selLength = docLine.Length;
            if (!string.IsNullOrEmpty(findText))
            {
                string lineStr = doc.GetText(docLine);
                int inLineIdx = lineStr.IndexOf(findText, StringComparison.OrdinalIgnoreCase);
                if (inLineIdx >= 0)
                {
                    selOffset = docLine.Offset + inLineIdx;
                    selLength = findText.Length;
                }
            }
        }
        else if (!string.IsNullOrEmpty(findText))
        {
            string fullText = doc.Text ?? "";
            int idx = fullText.IndexOf(findText, StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                var docLine = doc.GetLineByOffset(idx);
                targetLine = docLine.LineNumber;
                selOffset = idx;
                selLength = findText.Length;
            }
        }

        if (targetLine > 0)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (selOffset >= 0 && selOffset <= doc.TextLength)
                {
                    TxtEditorContent.Select(selOffset, 0);
                }
                TxtEditorContent.ScrollToLine(targetLine);
                TxtEditorContent.Focus();
            }));
        }
    }
    catch { }
}

private ContextMenu BuildAssistantTextContextMenu(TextBox tb, bool isReadOnly, Func<string> getFallbackText = null, bool includeAssistantActions = true)
{
    var menu = new ContextMenu();
    var vsMenuStyle = TryFindResource("VsContextMenuStyle") as Style;
    if (vsMenuStyle != null) menu.Style = vsMenuStyle;

    if (!isReadOnly && tb != null)
    {
        menu.Items.Add(new MenuItem
        {
            Header = "Hoàn tác",
            Icon = CreateRibbonMenuIcon(RibbonIconUndo),
            InputGestureText = "Ctrl+Z",
            Command = ApplicationCommands.Undo,
            CommandTarget = tb
        });
        menu.Items.Add(new MenuItem
        {
            Header = "Làm lại",
            Icon = CreateRibbonMenuIcon(RibbonIconRedo),
            InputGestureText = "Ctrl+Y",
            Command = ApplicationCommands.Redo,
            CommandTarget = tb
        });
        menu.Items.Add(new Separator());
        menu.Items.Add(new MenuItem
        {
            Header = "Cắt",
            Icon = CreateRibbonMenuIcon(RibbonIconCut),
            InputGestureText = "Ctrl+X",
            Command = ApplicationCommands.Cut,
            CommandTarget = tb
        });
    }

    var miCopy = new MenuItem
    {
        Header = "Sao chép",
        Icon = CreateRibbonMenuIcon(RibbonIconCopy, 1.8),
        InputGestureText = "Ctrl+C"
    };
    if (tb != null && !isReadOnly)
    {
        miCopy.Command = ApplicationCommands.Copy;
        miCopy.CommandTarget = tb;
    }
    else
    {
        miCopy.Click += (s, e) =>
        {
            string txt = tb != null
                ? (!string.IsNullOrEmpty(tb.SelectedText) ? tb.SelectedText : tb.Text)
                : "";
            if (string.IsNullOrEmpty(txt) && getFallbackText != null)
            {
                txt = getFallbackText();
            }
            if (!string.IsNullOrEmpty(txt))
            {
                try { Clipboard.SetText(txt); } catch { }
            }
        };
    }
    menu.Items.Add(miCopy);

    if (!isReadOnly && tb != null)
    {
        menu.Items.Add(new MenuItem
        {
            Header = "Dán",
            Icon = CreateRibbonMenuIcon(RibbonIconPaste, 1.8),
            InputGestureText = "Ctrl+V",
            Command = ApplicationCommands.Paste,
            CommandTarget = tb
        });
        var miDelete = new MenuItem
        {
            Header = "Xóa",
            Icon = CreateRibbonMenuIcon(RibbonIconDelete),
            InputGestureText = "Del"
        };
        miDelete.Click += (s, e) =>
        {
            if (!string.IsNullOrEmpty(tb.SelectedText)) tb.SelectedText = "";
            else tb.Clear();
        };
        menu.Items.Add(miDelete);
    }

    if (tb != null)
    {
        menu.Items.Add(new Separator());
        menu.Items.Add(new MenuItem
        {
            Header = "Chọn tất cả",
            Icon = CreateRibbonMenuIcon(RibbonIconSelectAll),
            InputGestureText = "Ctrl+A",
            Command = ApplicationCommands.SelectAll,
            CommandTarget = tb
        });
    }

    if (!includeAssistantActions)
    {
        return menu;
    }

    menu.Items.Add(new Separator());
    Func<string> resolveLookupText = () =>
    {
        string text = (tb != null && !string.IsNullOrEmpty(tb.SelectedText)) ? tb.SelectedText : "";
        if (!isReadOnly && string.IsNullOrWhiteSpace(text) && !string.IsNullOrWhiteSpace(_lastSelectedAssistantEnText))
        {
            text = _lastSelectedAssistantEnText;
        }
        if (string.IsNullOrWhiteSpace(text) && tb != null) text = tb.Text;
        if (string.IsNullOrWhiteSpace(text) && getFallbackText != null) text = getFallbackText();
        return text;
    };

    var miLookup = new MenuItem
    {
        Header = "Tra cứu",
        Icon = CreateRibbonMenuIcon(RibbonIconSearch)
    };
    miLookup.Click += (s, e) =>
    {
        string text = resolveLookupText();
        if (!string.IsNullOrWhiteSpace(text))
        {
            SwitchRightDrawerTab("lookup");
            ShowModalLookup(text.Trim());
        }
    };
    menu.Items.Add(miLookup);

    var miFlagLookup = new MenuItem
    {
        Header = "Đánh dấu tra cứu (#1)",
        Icon = CreateRibbonMenuIcon(RibbonIconSearch),
        InputGestureText = "Ctrl+M"
    };
    miFlagLookup.Click += (s, e) =>
    {
        string text = resolveLookupText();
        if (!string.IsNullOrWhiteSpace(text))
        {
            AddLookupFlag(text.Trim());
        }
    };
    menu.Items.Add(miFlagLookup);

    if (tb != null)
    {
        tb.PreviewKeyDown += (s, e) =>
        {
            if (e.Key == Key.M && Keyboard.Modifiers == ModifierKeys.Control)
            {
                string text = resolveLookupText();
                if (!string.IsNullOrWhiteSpace(text))
                {
                    AddLookupFlag(text.Trim());
                    e.Handled = true;
                }
            }
            else if (Keyboard.Modifiers == ModifierKeys.Alt && e.SystemKey == Key.Right)
            {
                BtnNextLookupFlag_Click(s, null);
                e.Handled = true;
            }
            else if (Keyboard.Modifiers == ModifierKeys.Alt && e.SystemKey == Key.Left)
            {
                BtnPrevLookupFlag_Click(s, null);
                e.Handled = true;
            }
        };
    }

    menu.Opened += (s, e) =>
    {
        miFlagLookup.Header = string.Format("Đánh dấu tra cứu (#{0})", _lookupFlagQueue.Count + 1);
    };

    if (!isReadOnly && tb != null)
    {
        var miExtraEffect = new MenuItem
        {
            Header = "Thêm Hiệu Ứng Thêm",
            Icon = CreateRibbonMenuIcon(RibbonIconLink),
            Visibility = Visibility.Collapsed
        };
        menu.Items.Add(miExtraEffect);

        menu.Opened += (s, e) =>
        {
            string enOrig = getFallbackText != null ? (getFallbackText() ?? "").Trim() : "";
            bool isHsr = string.Equals(GetSelectedGameId(), "hsr", StringComparison.OrdinalIgnoreCase);
            bool hasExtraEffect = isHsr && (
                enOrig.IndexOf("{{Extra Effect", StringComparison.OrdinalIgnoreCase) >= 0 ||
                (tb.Text ?? "").IndexOf("{{Extra Effect", StringComparison.OrdinalIgnoreCase) >= 0);
            if (!hasExtraEffect)
            {
                miExtraEffect.Visibility = Visibility.Collapsed;
                return;
            }

            miExtraEffect.Visibility = Visibility.Visible;
            miExtraEffect.Items.Clear();

            string sel = (tb.SelectedText ?? "").Trim();
            if (!string.IsNullOrEmpty(sel) && !sel.Contains("{{") && !sel.Contains("}}"))
            {
                var miSel = new MenuItem { Header = "Bọc \"" + sel + "\"" };
                miSel.Click += (cs, ce) =>
                {
                    int start = tb.SelectionStart;
                    int len = tb.SelectionLength;
                    if (len > 0)
                    {
                        string cur = tb.Text ?? "";
                        string innerSel = cur.Substring(start, len).Trim();
                        tb.Text = cur.Remove(start, len).Insert(start, "{{Extra Effect|" + innerSel + "}}");
                    }
                };
                miExtraEffect.Items.Add(miSel);
            }

            var candidates = ExtractTitleCaseExtraEffectCandidates(tb.Text);
            if (candidates.Count > 0 && miExtraEffect.Items.Count > 0)
            {
                miExtraEffect.Items.Add(new Separator());
            }
            foreach (string cand in candidates)
            {
                string captured = cand;
                var miCand = new MenuItem { Header = captured };
                miCand.Click += (cs, ce) =>
                {
                    tb.Text = WrapExtraEffectOutsideMarkup(tb.Text ?? "", captured);
                };
                miExtraEffect.Items.Add(miCand);
            }

            if (miExtraEffect.Items.Count == 0)
            {
                miExtraEffect.Items.Add(new MenuItem { Header = "(Không có cụm viết hoa)", IsEnabled = false });
            }
        };

        var miPinHeaderGlossary = new MenuItem
        {
            Header = "Thêm vào Từ Điển Ưu Tiên",
            Icon = CreateRibbonMenuIcon(RibbonIconGlossary),
            Visibility = Visibility.Collapsed
        };
        menu.Items.Add(miPinHeaderGlossary);
        menu.Opened += (s, e) =>
        {
            string enOrig = getFallbackText != null ? (getFallbackText() ?? "").Trim() : "";
            bool isHeaderRow = !string.IsNullOrEmpty(enOrig) && Regex.IsMatch(enOrig, @"^={2,}[^=\r\n].*={2,}$");
            miPinHeaderGlossary.Visibility = isHeaderRow ? Visibility.Visible : Visibility.Collapsed;
        };
        miPinHeaderGlossary.Click += (s, e) =>
        {
            string enRaw = getFallbackText != null ? (getFallbackText() ?? "").Trim() : "";
            string viRaw = (tb.Text ?? "").Trim();
            string cleanEn = Regex.Replace(enRaw, @"^=+\s*|\s*=+$", "").Trim();
            string cleanVi = Regex.Replace(viRaw, @"^=+\s*|\s*=+$", "").Trim();
            if (string.IsNullOrWhiteSpace(cleanEn) || string.IsNullOrWhiteSpace(cleanVi))
            {
                ShowNotification("Vui lòng nhập nội dung Tiếng Việt cho tiêu đề trước khi lưu!", "Từ Điển Ưu Tiên", NotificationType.Warning, 2500);
                return;
            }
            string cat = GetSelectedGameId() ?? "global";
            GlossaryService.Instance.AddTermToCategory(cat, cleanEn, cleanVi);
            OnGlossaryUpdated();
            RenderDrawerGlossaryUI();
            ShowNotification(string.Format("✓ Đã lưu tiêu đề '{0}' → '{1}' vào Từ điển ưu tiên ({2})", cleanEn, cleanVi, cat.ToUpper()), "Từ Điển Ưu Tiên", NotificationType.Success, 3000);
        };
    }

    return menu;
}

public void AttachAssistantViContextMenu(TextBox txtVi, Func<string> getOrigText = null, int lineNum = -1, Action onApplyThis = null, Action onRevertThis = null, FrameworkElement rowElement = null)
{
    if (txtVi == null) return;

    var menu = BuildAssistantTextContextMenu(txtVi, false, getOrigText);
    txtVi.ContextMenu = menu;

    if (rowElement != null)
    {
        rowElement.ContextMenu = menu;
    }
}

private static string MaskMarkupPreservingLength(string input)
{
    if (string.IsNullOrEmpty(input)) return "";
    return Regex.Replace(input, @"\{\{[\s\S]*?\}\}|\[\[[\s\S]*?\]\]|<[^>]+>", m => new string(' ', m.Length));
}

private static List<string> ExtractTitleCaseExtraEffectCandidates(string text)
{
    var results = new List<string>();
    if (string.IsNullOrWhiteSpace(text)) return results;

    string masked = MaskMarkupPreservingLength(text);
    var seen = new HashSet<string>(StringComparer.Ordinal);

    // 1. Cụm 2+ chữ viết hoa chữ cái đầu (vd: Xâm Thực, Phá Vỡ Điểm Yếu, Sát Thương Duy Trì)
    var multiMatches = Regex.Matches(masked, @"(?<!\p{L})\p{Lu}\p{Ll}+(?:\s+\p{Lu}\p{Ll}+)+(?!\p{L})");
    foreach (Match m in multiMatches)
    {
        string val = m.Value.Trim();
        if (val.Length >= 3 && seen.Add(val)) results.Add(val);
    }

    // 2. Từ đơn viết hoa nằm giữa câu (không đứng đầu câu sau dấu . ! ? : ;)
    var singleMatches = Regex.Matches(masked, @"(?<!\p{L})\p{Lu}\p{Ll}{2,}(?!\p{L})");
    foreach (Match m in singleMatches)
    {
        int idx = m.Index;
        if (idx == 0) continue;
        // Bỏ qua nếu đã nằm trong một cụm nhiều từ vừa thêm
        bool partOfMulti = false;
        foreach (Match mm in multiMatches)
        {
            if (idx >= mm.Index && idx + m.Length <= mm.Index + mm.Length) { partOfMulti = true; break; }
        }
        if (partOfMulti) continue;

        int p = idx - 1;
        while (p >= 0 && char.IsWhiteSpace(text[p])) p--;
        if (p < 0 || text[p] == '.' || text[p] == '!' || text[p] == '?' || text[p] == ':' || text[p] == ';' || text[p] == '>')
            continue;

        string val = m.Value.Trim();
        if (seen.Add(val)) results.Add(val);
    }

    return results;
}

private static string WrapExtraEffectOutsideMarkup(string text, string term)
{
    if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(term)) return text ?? "";
    string pattern = @"(\{\{[\s\S]*?\}\}|\[\[[\s\S]*?\]\]|<[^>]+>)|(?<!\p{L})(" + Regex.Escape(term) + @")(?!\p{L})";
    return Regex.Replace(text, pattern, m =>
    {
        if (m.Groups[1].Success) return m.Groups[1].Value;
        return "{{Extra Effect|" + m.Groups[2].Value + "}}";
    });
}

#region Editor Context Menu Helpers & Setup

// Bộ icon nét vẽ (Stroke-based line icons) đồng bộ 100% với Thanh công cụ Ribbon

private const string RibbonIconUndo = "M10 8H5V3m.291 13.357a8 8 0 1 0 .188-8.991";

private const string RibbonIconRedo = "M14 8h5V3m-.291 13.357a8 8 0 1 1-.188-8.991";

private const string RibbonIconCut = "M6 3a3 3 0 1 0 0 6 3 3 0 0 0 0-6z M18 3a3 3 0 1 0 0 6 3 3 0 0 0 0-6z M8.12 8.12L12 12 M14.8 14.8L20 20 M15.88 8.12L4 20";

private const string RibbonIconCopy = "M9 9V6.2c0-1.12 0-1.68.218-2.108c.192-.377.497-.682.874-.874C10.52 3 11.08 3 12.2 3h5.6c1.12 0 1.68 0 2.108.218a2 2 0 0 1 .874.874C21 4.52 21 5.08 21 6.2v5.6c0 1.12 0 1.68-.218 2.108a2 2 0 0 1-.874.874C19.48 15 18.92 15 17.803 15H15M9 9H6.2c-1.12 0-1.68 0-2.108.218a2 2 0 0 0-.874.874C3 10.52 3 11.08 3 12.2v5.6c0 1.12 0 1.68.218 2.108a2 2 0 0 0 .874.874c.427.218.987.218 2.105.218h5.607c1.117 0 1.676 0 2.104-.218a2 2 0 0 0 .874-.874c.218-.428.218-.987.218-2.105V15M9 9h2.8c1.12 0 1.68 0 2.108.218a2 2 0 0 1 .874.874c.218.427.218.987.218 2.105V15";

private const string RibbonIconPaste = "M9 17h6m-6-3h6M13 3H8.2c-1.12 0-1.68 0-2.108.218a2 2 0 0 0-.874.874C5 4.52 5 5.08 5 6.2v11.6c0 1.12 0 1.68.218 2.108a2 2 0 0 0 .874.874c.427.218.987.218 2.105.218h7.606c1.118 0 1.677 0 2.104-.218c.377-.192.683-.498.875-.874c.218-.428.218-.986.218-2.104V9.326L18.999 9M13 3c.286.003.466.014.638.055c.204.05.4.13.579.24c.202.124.375.297.72.643l3.126 3.125c.346.346.518.518.642.72q.165.271.24.578c.04.173.051.354.054.639M13 3v2.8c0 1.12 0 1.68.218 2.108a2 2 0 0 0 .874.874c.427.218.987.218 2.105.218h2.802";

private const string RibbonIconDelete = "M3 6h18m-2 0v14c0 1-1 2-2 2H7c-1 0-2-1-2-2V6m3 0V4c0-1 1-2 2-2h4c1 0 2 1 2 2v2m-6 5v6m4-6v6";

private const string RibbonIconLink = "m9.172 14.829l5.657-5.657M7.05 11.293l-1.414 1.414a4 4 0 1 0 5.657 5.657l1.412-1.414m-1.413-9.9l1.414-1.414a4 4 0 1 1 5.657 5.657l-1.414 1.414";

private const string RibbonIconPipe = "m15 7l5 5l-5 5m-6 0l-5-5l5-5";

private const string RibbonIconBold = "M8 12h4.5M8 12V5h4.5a3.5 3.5 0 1 1 0 7M8 12v7h5.5a3.5 3.5 0 1 0 0-7h-1";

private const string RibbonIconItalic = "M8 19h2m0 0h2m-2 0l4-14m-2 0h2m0 0h2";

private const string RibbonIconSelectAll = "M9 11l3 3L22 4M21 12v7a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h11";

private const string RibbonIconSearch = "m21 21-4.3-4.3M11 19a8 8 0 1 0 0-16 8 8 0 0 0 0 16z";

private const string RibbonIconGlossary = "M4 5a2 2 0 0 1 2-2h12v16H6a2 2 0 0 0-2 2V5zm0 14h14M9 9h6M12 6v6";

private static readonly Dictionary<string, Geometry> _cachedRibbonGeometries = new Dictionary<string, Geometry>();

private static Viewbox CreateRibbonMenuIcon(string pathData, double strokeThickness = 1.8, double size = 15)

{

bool isLight = ThemeManager.CurrentTheme == AppTheme.Light;

var defaultBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(isLight ? "#1e293b" : "#cccccc"));

defaultBrush.Freeze();

Geometry geom;

if (!_cachedRibbonGeometries.TryGetValue(pathData, out geom))

{

geom = Geometry.Parse(pathData);

geom.Freeze();

_cachedRibbonGeometries[pathData] = geom;

}

var path = new System.Windows.Shapes.Path

{

Data = geom,

Fill = Brushes.Transparent,

Stroke = defaultBrush,

StrokeThickness = strokeThickness,

StrokeStartLineCap = PenLineCap.Round,

StrokeEndLineCap = PenLineCap.Round,

StrokeLineJoin = PenLineJoin.Round

};

path.SetResourceReference(System.Windows.Shapes.Path.StrokeProperty, "ContextMenuFgBrush");

var canvas = new Canvas

{

Width = 24,

Height = 24

};

canvas.Children.Add(path);

return new Viewbox

{

Width = size,

Height = size,

Child = canvas,

Margin = new Thickness(0, 1, 0, 0),

VerticalAlignment = VerticalAlignment.Center,

HorizontalAlignment = HorizontalAlignment.Center

};

}

private void SetupEditorContextMenu()

{

if (TxtEditorContent == null) return;

Style menuStyle = FindResource("VsContextMenuStyle") as Style;

// Context menu cho TxtEditorContent (WikitextRichTextBox)

var menu = new ContextMenu();

if (menuStyle != null) menu.Style = menuStyle;

// Nhóm 1: Hoàn tác & Làm lại

var undoItem = new MenuItem { Header = "Hoàn tác", Icon = CreateRibbonMenuIcon(RibbonIconUndo), InputGestureText = "Ctrl+Z" };

undoItem.Click += (s, e) => BtnUndo_Click(s, e);

var redoItem = new MenuItem { Header = "Làm lại", Icon = CreateRibbonMenuIcon(RibbonIconRedo), InputGestureText = "Ctrl+Y" };

redoItem.Click += (s, e) => BtnRedo_Click(s, e);

// Nhóm 2: Cắt, Sao chép, Dán, Xoá

var cutItem = new MenuItem { Header = "Cắt", Icon = CreateRibbonMenuIcon(RibbonIconCut), InputGestureText = "Ctrl+X" };

cutItem.Click += (s, e) => BtnCut_Click(s, e);

var copyItem = new MenuItem { Header = "Sao chép", Icon = CreateRibbonMenuIcon(RibbonIconCopy, 1.8), InputGestureText = "Ctrl+C" };

copyItem.Click += (s, e) => BtnCopy_Click(s, e);

var pasteItem = new MenuItem { Header = "Dán", Icon = CreateRibbonMenuIcon(RibbonIconPaste, 1.8), InputGestureText = "Ctrl+V" };

pasteItem.Click += (s, e) => BtnPaste_Click(s, e);

var deleteItem = new MenuItem { Header = "Xóa", Icon = CreateRibbonMenuIcon(RibbonIconDelete), InputGestureText = "Del" };

deleteItem.Click += (s, e) => BtnDelete_Click(s, e);

// Nhóm 3: Định dạng Wikitext đặc thù

var linkItem = new MenuItem { Header = "Tạo Wikilink", Icon = CreateRibbonMenuIcon(RibbonIconLink), InputGestureText = "Ctrl+K" };

linkItem.Click += (s, e) => InsertOrWrapText("[[", "]]", "Tên_Bài_Viết");

var pipeItem = new MenuItem { Header = "Tạo liên kết Pipe", Icon = CreateRibbonMenuIcon(RibbonIconPipe), InputGestureText = "Ctrl+Shift+K" };

pipeItem.Click += (s, e) => InsertOrWrapText("[[", "|Tên_Hiển_Thị]]", "Tên_Bài_Viết");

var boldItem = new MenuItem { Header = "In đậm", Icon = CreateRibbonMenuIcon(RibbonIconBold), InputGestureText = "Ctrl+B" };

boldItem.Click += (s, e) => InsertOrWrapText("'''", "'''", "Văn bản in đậm");

var italicItem = new MenuItem { Header = "In nghiêng", Icon = CreateRibbonMenuIcon(RibbonIconItalic), InputGestureText = "Ctrl+I" };

italicItem.Click += (s, e) => InsertOrWrapText("''", "''", "Văn bản in nghiêng");

// Nhóm 4: Chọn tất cả & Tra cứu CSDL

var selectAllItem = new MenuItem { Header = "Chọn tất cả", Icon = CreateRibbonMenuIcon(RibbonIconSelectAll), InputGestureText = "Ctrl+A" };

selectAllItem.Click += (s, e) => BtnSelectAll_Click(s, e);

var lookupItem = new MenuItem { Header = "Tra cứu TextMap CSDL", Icon = CreateRibbonMenuIcon(RibbonIconSearch) };

lookupItem.Click += (s, e) =>

{

string sel = TxtEditorContent.SelectedText;

if (!string.IsNullOrWhiteSpace(sel))

{

ShowModalLookup(sel.Trim());

}

else

{

ShowModalLookup();

}

};

menu.Items.Add(undoItem);

menu.Items.Add(redoItem);

menu.Items.Add(new Separator());

menu.Items.Add(cutItem);

menu.Items.Add(copyItem);

menu.Items.Add(pasteItem);

menu.Items.Add(deleteItem);

menu.Items.Add(new Separator());

menu.Items.Add(linkItem);

menu.Items.Add(pipeItem);

menu.Items.Add(boldItem);

menu.Items.Add(italicItem);

menu.Items.Add(new Separator());

menu.Items.Add(selectAllItem);

menu.Items.Add(new Separator());

menu.Items.Add(lookupItem);

var flagLookupItem = new MenuItem { Header = "Đánh dấu tra cứu (#1)", Icon = CreateRibbonMenuIcon(RibbonIconSearch), InputGestureText = "Ctrl+M" };
flagLookupItem.Click += (s, e) =>
{
    string sel = TxtEditorContent.SelectedText;
    if (!string.IsNullOrWhiteSpace(sel))
    {
        AddLookupFlag(sel.Trim());
    }
};
menu.Items.Add(flagLookupItem);

menu.Opened += (s, e) =>
{
    flagLookupItem.Header = string.Format("Đánh dấu tra cứu (#{0})", _lookupFlagQueue.Count + 1);
};

TxtEditorContent.ContextMenu = menu;

if (TxtLookupQuery != null) TxtLookupQuery.ContextMenu = BuildAssistantTextContextMenu(TxtLookupQuery, false, null, false);
if (TxtProseBatchSource != null) TxtProseBatchSource.ContextMenu = BuildAssistantTextContextMenu(TxtProseBatchSource, true, null, false);
if (TxtProseBatchResult != null) TxtProseBatchResult.ContextMenu = BuildAssistantTextContextMenu(TxtProseBatchResult, false, null, false);
if (TxtSettingBotPass != null)
{
    var passMenu = new ContextMenu();
    var vsPassStyle = TryFindResource("VsContextMenuStyle") as Style;
    if (vsPassStyle != null) passMenu.Style = vsPassStyle;

    var miPassPaste = new MenuItem { Header = "Dán", Icon = CreateRibbonMenuIcon(RibbonIconPaste, 1.8), InputGestureText = "Ctrl+V" };
    miPassPaste.Click += (ps, pe) => TxtSettingBotPass.Paste();
    var miPassDelete = new MenuItem { Header = "Xóa", Icon = CreateRibbonMenuIcon(RibbonIconDelete), InputGestureText = "Del" };
    miPassDelete.Click += (ps, pe) => TxtSettingBotPass.Clear();
    var miPassSelectAll = new MenuItem { Header = "Chọn tất cả", Icon = CreateRibbonMenuIcon(RibbonIconSelectAll), InputGestureText = "Ctrl+A" };
    miPassSelectAll.Click += (ps, pe) => TxtSettingBotPass.SelectAll();

    passMenu.Items.Add(miPassPaste);
    passMenu.Items.Add(miPassDelete);
    passMenu.Items.Add(new Separator());
    passMenu.Items.Add(miPassSelectAll);
    TxtSettingBotPass.ContextMenu = passMenu;
}

}

#endregion

#endregion

}

}

