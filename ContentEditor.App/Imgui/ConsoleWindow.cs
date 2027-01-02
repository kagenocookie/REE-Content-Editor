using System.Numerics;
using ContentEditor.App.Windowing;
using ContentEditor.Core;

namespace ContentEditor.App;

public class ConsoleWindow : IWindowHandler, IKeepEnabledWhileSaving
{
    public bool HasUnsavedChanges => false;

    public string HandlerName => "Log";

    private static string[] tabs = [];
    private static InterpolatedString<int>[] tabCountsLocalized = [
        Lang.General.LogCount_All,
        Lang.General.LogCount_Debug,
        Lang.General.LogCount_Info,
        Lang.General.LogCount_Warning,
        Lang.General.LogCount_Error,
    ];
    private static FixedString[] tabTooltips = [
        Lang.General.Log_All,
        Lang.General.Log_Debug,
        Lang.General.Log_Info,
        Lang.General.Log_Warning,
        Lang.General.Log_Error,
    ];

    private bool compactMultiline;
    private string filter = "";

    internal static EventLogger? EventLogger { get; set; }
    private bool isOpen = false;

    private sealed record LogEntry(string message, LogSeverity level);
    private readonly List<LogEntry> all = new();
    private readonly List<LogEntry> debug = new();
    private readonly List<LogEntry> info = new();
    private readonly List<LogEntry> warn = new();
    private readonly List<LogEntry> error = new();

    private WindowData? window;

    private WindowData data = null!;
    protected UIContext context = null!;

    private Dictionary<int, int> tabStrings = new();
    private const int AllTabsBits = 15;
    private int shownTabs = AllTabsBits;

    private static Vector4 GetColor(LogSeverity severity) => severity switch {
        LogSeverity.Debug => Colors.Faded,
        LogSeverity.Warning => Colors.Warning,
        LogSeverity.Error => Colors.Error,
        _ => Colors.Default,
    };

    private List<LogEntry> GetListForTab(int level) => level switch {
        0 => all,
        1 => debug,
        2 => info,
        3 => warn,
        4 => error,
        _ => info,
    };
    private List<LogEntry> GetListForLevel(LogSeverity level) => level switch {
        LogSeverity.Debug => debug,
        LogSeverity.Info => info,
        LogSeverity.Warning => warn,
        LogSeverity.Error => error,
        _ => info,
    };

    public void Init(UIContext context)
    {
        this.context = context;
        data = context.Get<WindowData>();
        UpdateCounts();
    }

    public void AddMessage(string message, LogSeverity level)
    {
        var entry = new LogEntry(string.Format("[{0:HH:mm:ss}] [{1}] {2}", DateTime.Now, level, message), level);
        all.Add(entry);
        var list = GetListForLevel(level);
        list.Add(entry);
    }

    private void UpdateCounts()
    {
        if (tabs.Length == 0) {
            tabs = new string[tabCountsLocalized.Length];
        }
        UpdateCount(tabStrings, 0, all.Count);
        UpdateCount(tabStrings, 1, debug.Count);
        UpdateCount(tabStrings, 2, info.Count);
        UpdateCount(tabStrings, 3, warn.Count);
        UpdateCount(tabStrings, 4, error.Count);
    }

    private static void UpdateCount(Dictionary<int, int> cache, int index, int currentCount)
    {
        if (!cache.TryGetValue(index, out var cachedCount) || cachedCount != currentCount) {
            tabs[index] = tabCountsLocalized[index].FormatRef(currentCount).String;
            cache[index] = currentCount;
        }
    }

    void IWindowHandler.OnIMGUI() => OnWindow();
    private static bool IsFilteredLogEntry(LogSeverity severity, int bits)
    {
        return ((1 << (int)severity) & bits) != 0;
    }
    public void OnWindow()
    {
        this.window = data;

        if (all.Count > 0) isOpen = true;
        if (!isOpen) return;

        UpdateCounts();
        var windowSize = ImGui.GetWindowSize() - new Vector2(ImGui.GetStyle().WindowPadding.X * 2, 0);
        var height = windowSize.Y / 4;
        ImGui.SetNextWindowSize(new System.Numerics.Vector2(windowSize.X, height), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowPos(new System.Numerics.Vector2(0, windowSize.Y - height), ImGuiCond.FirstUseEver);
        if (ImGui.Begin("Log", ref isOpen)) {
            data.Size = ImGui.GetWindowSize();
            data.Position = ImGui.GetWindowPos();
            var displayedTabCount = HandleSeverityTabs();
            ImGui.SameLine();
            if (displayedTabCount == 0) {
                shownTabs = AllTabsBits;
                displayedTabCount = 1;
            }

            var list = shownTabs is 0 or AllTabsBits || displayedTabCount > 1 ? all : GetListForTab(BitOperations.TrailingZeroCount((uint)shownTabs) + 1);
            var filterBits = shownTabs == 0 ? AllTabsBits : shownTabs;
            var totalCount = list.Count;
            if (ImguiHelpers.ButtonMultiColor(AppIcons.SIC_LogCopyAll, [Colors.IconPrimary, Colors.IconPrimary, Colors.IconPrimary, Colors.IconSecondary])) {
                var filteredList = displayedTabCount <= 1 ? list : all.Where(f => IsFilteredLogEntry(f.level, filterBits));
                EditorWindow.CurrentWindow?.CopyToClipboard(string.Join("\n", filteredList.Select(l => l.message)), "Copied!");
            }
            ImguiHelpers.Tooltip("Copy All");
            ImGui.SameLine();
            ImguiHelpers.ToggleButton($"{AppIcons.SI_LogCompact}", ref compactMultiline, Colors.IconActive);
            ImguiHelpers.Tooltip("Compact multiline messages");
            ImGui.SameLine();
            if (ImGui.Button($"{AppIcons.SI_GenericClear}")) {
                Clear();
            }
            ImguiHelpers.Tooltip("Clear");
            ImGui.SameLine();
            ImguiHelpers.VerticalSeparator();
            ImGui.SameLine();
            ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
            AppImguiHelpers.ClearableInputText("##Filter"u8, UiText.T("Filter log entries"), ref filter);
            ImGui.Spacing();
            ImGui.Separator();
            ImGui.BeginChild("Content");
            var isMaxScrolled = ImGui.GetScrollY() >= ImGui.GetScrollMaxY();
            for (int i = 0; i < totalCount; i++) {
                var item = list[i];
                if (!IsFilteredLogEntry(item.level, filterBits)) continue;
                if (filter.Length > 0 && !item.message.Contains(filter, StringComparison.InvariantCultureIgnoreCase)) {
                    continue;
                }

                var col = GetColor(item.level);
                if (compactMultiline) {
                    var br = item.message.IndexOf('\n');
                    if (br != -1) {
                        ImguiHelpers.TextColoredWrapped(col, item.message[..br]);
                    } else {
                        ImguiHelpers.TextColoredWrapped(col, item.message);
                    }
                } else {
                    ImguiHelpers.TextColoredWrapped(col, item.message);
                }
                if (ImGui.IsItemHovered()) {
                    var pos = ImGui.GetCursorScreenPos();
                    var lineY = pos.Y - ImGui.GetStyle().FramePadding.Y;
                    ImGui.GetWindowDrawList()
                        .AddRectFilled(new Vector2(pos.X, lineY), new Vector2(data.Size.X, lineY - ImGui.GetItemRectSize().Y), 0x88fffff);
                }
                if (ImGui.IsItemClicked()) {
                    EditorWindow.CurrentWindow?.CopyToClipboard(item.message, "Copied!");
                }
            }

            if (isMaxScrolled) {
                ImGui.SetScrollHereY();
            }
            ImGui.EndChild();
        }

        ImGui.End();
        if (!isOpen) {
            Clear();
        }
    }

    private int HandleSeverityTabs()
    {
        var tabCount = 0;
        var startX = ImGui.GetCursorPosX();
        var endX = ImGui.GetWindowSize().X;
        var totalPadding = startX * 2;
        var w_total = endX - totalPadding;
        ImguiHelpers.BeginRect();
        ImGui.SameLine();
        var tabMargin = ImGui.GetStyle().FramePadding.X * 4;
        var x = 0f;
        for (int i = 0; i < tabs.Length; ++i) {
            var tab = tabs[i];
            var tabBit = i == 0 ? AllTabsBits : 1 << (i - 1);
            bool isActive;
            if (tabBit == AllTabsBits) {
                isActive = shownTabs == AllTabsBits;
            } else {
                isActive = shownTabs != AllTabsBits && ((shownTabs & tabBit) != 0);
            }
            var tabWidth = ImGui.CalcTextSize(tab).X + tabMargin;
            if (i > 0) {
                if (x + tabWidth >= w_total) {
                    x = 0;
                } else {
                    ImGui.SameLine();
                }
            }
            x += tabWidth;

            var doToggle = false;
            if (isActive) {
                ImGui.PushStyleColor(ImGuiCol.Text, Colors.TextActive);
                ImGui.Text(tab);
                ImguiHelpers.Tooltip(tabTooltips[i].UTF8);
                ImGui.PopStyleColor();
                if (ImGui.IsItemClicked()) {
                    doToggle = true;
                }
            } else {
                if (ImGui.Button(tab)) {
                    doToggle = true;
                }
                ImguiHelpers.Tooltip(tabTooltips[i].UTF8);
            }
            if (doToggle) {
                isActive = !isActive;
                if (!ImGui.IsKeyDown(ImGuiKey.LeftShift)) {
                    if (isActive) {
                        shownTabs = tabBit;
                    } else {
                        shownTabs = shownTabs == AllTabsBits ? tabBit : 0;
                    }
                } else {
                    if (isActive) {
                        shownTabs |= tabBit;
                    } else {
                        shownTabs &= ~tabBit;
                    }
                }
            }

            if (isActive) tabCount++;
        }
        ImguiHelpers.EndRect(4);
        return tabCount;
    }

    public void Clear()
    {
        all.Clear();
        debug.Clear();
        info.Clear();
        warn.Clear();
        error.Clear();
    }

    private void OnMesageReceived(string msg, LogSeverity severity)
    {
        if (MainLoop.IsMainThread && EditorWindow.CurrentWindow != null && window?.ParentWindow != EditorWindow.CurrentWindow) {
            return;
        }
        AddMessage(msg, severity);
    }

    public void OnOpen()
    {
        if (EventLogger != null) {
            EventLogger.MessageReceived += OnMesageReceived;
        }
    }

    public bool RequestClose()
    {
        if (EventLogger != null) {
            EventLogger.MessageReceived -= OnMesageReceived;
        }
        return false;
    }
}
