using System.Numerics;
using ContentEditor.App.ImguiHandling;
using ContentEditor.Core;
using ReeLib;

namespace ContentEditor.App;

public partial class PakBrowser
{
    private readonly HashSet<string> _tgExpandedDirs = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _tgSelectedPaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<TreeRow> _tgVisibleRows = new();
    private readonly Dictionary<string, int> _tgPathToIndex = new(StringComparer.OrdinalIgnoreCase);

    private string? _tgFocusedPath;
    private string? _tgAnchorPath;
    private string? _tgActiveGridDir;
    private bool _tgScrollToFocused;
    private bool _tgRowsDirty = true;
    private float _tgSplitterRatio = 0.30f;

    private string? _tgCachedRootDir;
    private short _tgCachedSortCol;
    private ImGuiSortDirection _tgCachedSortDir;
    private int _tgCachedFilterIdx = -1;
    private bool _tgCachedIncludeBase;
    private bool _tgCachedIncludeBundle;

    private string[] _tgCurrentGridEntries = [];

    private void ResetTreeGridState()
    {
        _tgExpandedDirs.Clear();
        _tgSelectedPaths.Clear();
        _tgFocusedPath = null;
        _tgAnchorPath = null;
        _tgActiveGridDir = null;
        _tgScrollToFocused = false;
        _tgRowsDirty = true;
        pagination.page = 0;
    }

    private void InvalidateTreeGridRows()
    {
        _tgRowsDirty = true;
    }

    private string ActiveTreeGridDir => _tgActiveGridDir ?? CurrentDir;

    private void SetActiveTreeGridDir(string dir)
    {
        if (!string.Equals(_tgActiveGridDir, dir, StringComparison.OrdinalIgnoreCase)) {
            _tgActiveGridDir = dir;
            pagination.page = 0;
            jumpToPageTop = true;
            previewGenerator?.CancelCurrentQueue();
        }
    }

    private void RebuildTreeGridVisibleRows(ListFileWrapper baseList, short sortCol, ImGuiSortDirection sortDir)
    {
        _tgVisibleRows.Clear();
        _tgPathToIndex.Clear();
        var visitedDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { CurrentDir };

        void AppendLevel(string dir, int depth)
        {
            if (depth >= 64) return;
            var entries = GetDirectoryEntries(baseList, dir, sortCol, sortDir);
            foreach (var entry in entries) {
                if (string.Equals(entry, dir, StringComparison.OrdinalIgnoreCase)) continue;
                if (!IsTreeFolder(entry)) continue;

                var isExpanded = _tgExpandedDirs.Contains(entry);
                var rowIndex = _tgVisibleRows.Count;
                _tgVisibleRows.Add(new TreeRow(entry, dir, depth, true, isExpanded));
                _tgPathToIndex[entry] = rowIndex;

                if (isExpanded && visitedDirs.Add(entry)) {
                    AppendLevel(entry, depth + 1);
                }
            }
        }

        AppendLevel(CurrentDir, 0);

        if (_tgSelectedPaths.Count > 0) {
            _tgSelectedPaths.RemoveWhere(p => !_tgPathToIndex.ContainsKey(p));
        }
        if (_tgFocusedPath != null && !_tgPathToIndex.ContainsKey(_tgFocusedPath)) {
            _tgFocusedPath = null;
        }
        if (_tgAnchorPath != null && !_tgPathToIndex.ContainsKey(_tgAnchorPath)) {
            _tgAnchorPath = _tgFocusedPath;
        }

        _tgCachedRootDir = CurrentDir;
        _tgCachedSortCol = sortCol;
        _tgCachedSortDir = sortDir;
        _tgCachedFilterIdx = fileTypeFilterIDX;
        _tgCachedIncludeBase = includeBasegameFiles;
        _tgCachedIncludeBundle = includeBundleFiles;
        _tgRowsDirty = false;
    }

    private List<string> GetTreeGridDirTargets(string anchorDir)
    {
        if (_tgSelectedPaths.Count > 1 && _tgSelectedPaths.Contains(anchorDir)) {
            var dirs = new List<string>(_tgSelectedPaths.Count);
            foreach (var row in _tgVisibleRows) {
                if (row.IsFolder && _tgSelectedPaths.Contains(row.Path)) {
                    dirs.Add(row.Path);
                }
            }
            if (dirs.Count > 0) {
                return dirs;
            }
        }
        return [anchorDir];
    }

    private void ToggleTreeGridDirAction(ListFileWrapper baseList, string dir, bool deep, short sortCol, ImGuiSortDirection sortDir)
    {
        bool wasExpanded = _tgExpandedDirs.Contains(dir);
        var targets = GetTreeGridDirTargets(dir);

        if (deep) {
            if (wasExpanded) {
                CollapseTreeGridSubtrees(targets);
            } else {
                ExpandTreeGridSubtrees(baseList, targets, AppConfig.Instance.PakTreeExpandMaxDepth.Get(), sortCol, sortDir);
            }
            return;
        }

        if (wasExpanded) {
            foreach (var target in targets) {
                _tgExpandedDirs.Remove(target);
            }
            _tgRowsDirty = true;
        } else {
            ExpandTreeGridSubtrees(baseList, targets, 1, sortCol, sortDir);
        }
    }

    private void CollapseTreeGridSubtrees(List<string> dirs)
    {
        foreach (var dir in dirs) {
            var normalized = dir.TrimEnd('/');
            var prefix = normalized + "/";
            _tgExpandedDirs.RemoveWhere(p =>
                string.Equals(p.TrimEnd('/'), normalized, StringComparison.OrdinalIgnoreCase) ||
                p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        }
        _tgRowsDirty = true;
    }

    private void ExpandTreeGridSubtrees(ListFileWrapper baseList, List<string> rootDirs, int maxDepth, short sortCol, ImGuiSortDirection sortDir)
    {
        if (maxDepth <= 0 || rootDirs.Count == 0) return;

        var queue = new Queue<(string Dir, int Depth)>();
        foreach (var rootDir in rootDirs) {
            queue.Enqueue((rootDir, 1));
        }

        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int maxDirs = Math.Max(1, AppConfig.Instance.PakTreeExpandMaxDirs.Get());
        int expandedCount = 0;

        while (queue.Count > 0 && expandedCount < maxDirs) {
            var (dir, depth) = queue.Dequeue();
            if (!visited.Add(dir)) continue;

            _tgExpandedDirs.Add(dir);
            expandedCount++;

            if (depth < maxDepth) {
                var children = GetDirectoryEntries(baseList, dir, sortCol, sortDir);
                foreach (var child in children) {
                    if (IsTreeFolder(child)) {
                        queue.Enqueue((child, depth + 1));
                    }
                }
            }
        }

        _tgRowsDirty = true;
    }

    private void SelectTreeGridRow(int rowIndex, bool ctrlDown, bool shiftDown, bool focusOnly = false)
    {
        if (rowIndex < 0 || rowIndex >= _tgVisibleRows.Count) return;
        var row = _tgVisibleRows[rowIndex];
        var path = row.Path;

        if (focusOnly) {
            _tgFocusedPath = path;
            return;
        }

        if (shiftDown && _tgAnchorPath != null && _tgPathToIndex.TryGetValue(_tgAnchorPath, out var anchorIndex)) {
            if (!ctrlDown) {
                _tgSelectedPaths.Clear();
            }
            int start = Math.Min(anchorIndex, rowIndex);
            int end = Math.Max(anchorIndex, rowIndex);
            for (int i = start; i <= end; i++) {
                _tgSelectedPaths.Add(_tgVisibleRows[i].Path);
            }
            _tgFocusedPath = path;
        } else if (ctrlDown) {
            if (!_tgSelectedPaths.Add(path)) {
                _tgSelectedPaths.Remove(path);
            }
            _tgFocusedPath = path;
            _tgAnchorPath = path;
        } else {
            _tgSelectedPaths.Clear();
            _tgSelectedPaths.Add(path);
            _tgFocusedPath = path;
            _tgAnchorPath = path;
        }

        SetActiveTreeGridDir(row.Path);
    }

    private void RevealFolderInTreeGrid(string folderPath)
    {
        // Expand every ancestor between CurrentDir and folderPath so it becomes visible in the tree
        var normRoot = CurrentDir.TrimEnd('/');
        var normTarget = folderPath.TrimEnd('/');

        if (string.IsNullOrEmpty(normRoot)) {
            int slashIdx = normTarget.IndexOf('/');
            while (slashIdx > 0) {
                _tgExpandedDirs.Add(normTarget[..slashIdx]);
                slashIdx = normTarget.IndexOf('/', slashIdx + 1);
            }
        } else if (normTarget.StartsWith(normRoot + "/", StringComparison.OrdinalIgnoreCase)) {
            int searchStart = normRoot.Length + 1;
            int slashIdx = normTarget.IndexOf('/', searchStart);
            while (slashIdx > 0) {
                _tgExpandedDirs.Add(normTarget[..slashIdx]);
                slashIdx = normTarget.IndexOf('/', slashIdx + 1);
            }
        }

        _tgSelectedPaths.Clear();
        _tgSelectedPaths.Add(folderPath);
        _tgFocusedPath = folderPath;
        _tgAnchorPath = folderPath;
        _tgScrollToFocused = true;
        _tgRowsDirty = true;
        SetActiveTreeGridDir(folderPath);
    }

    private void HandleTreeGridKeyboardNavigation(ListFileWrapper baseList, short sortCol, ImGuiSortDirection sortDir, int visibleRowsEstimate)
    {
        if (_tgVisibleRows.Count == 0 || ImGui.GetIO().WantTextInput) return;
        if (!ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows)) return;
        if (ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopupId)) return;

        bool shift = ImGui.IsKeyDown(ImGuiKey.ModShift);
        bool ctrl = ImGui.IsKeyDown(ImGuiKey.ModCtrl);

        if (ctrl && ImGui.IsKeyPressed(ImGuiKey.A)) {
            _tgSelectedPaths.Clear();
            foreach (var row in _tgVisibleRows) {
                _tgSelectedPaths.Add(row.Path);
            }
            return;
        }

        if (ImGui.IsKeyPressed(ImGuiKey.Escape)) {
            _tgSelectedPaths.Clear();
            _tgFocusedPath = null;
            _tgAnchorPath = null;
            SetActiveTreeGridDir(CurrentDir);
            return;
        }

        if (ctrl && ImGui.IsKeyPressed(ImGuiKey.Space) && _tgFocusedPath != null) {
            if (!_tgSelectedPaths.Add(_tgFocusedPath)) {
                _tgSelectedPaths.Remove(_tgFocusedPath);
            }
            _tgAnchorPath = _tgFocusedPath;
            return;
        }

        int currentIndex = _tgFocusedPath != null && _tgPathToIndex.TryGetValue(_tgFocusedPath, out var idx) ? idx : -1;
        bool focusOnly = ctrl && !shift;

        int? targetIndex = null;
        if (ImGui.IsKeyPressed(ImGuiKey.DownArrow)) {
            targetIndex = currentIndex < 0 ? 0 : Math.Min(currentIndex + 1, _tgVisibleRows.Count - 1);
        } else if (ImGui.IsKeyPressed(ImGuiKey.UpArrow)) {
            targetIndex = currentIndex < 0 ? _tgVisibleRows.Count - 1 : Math.Max(currentIndex - 1, 0);
        } else if (ImGui.IsKeyPressed(ImGuiKey.Home)) {
            targetIndex = 0;
        } else if (ImGui.IsKeyPressed(ImGuiKey.End)) {
            targetIndex = _tgVisibleRows.Count - 1;
        } else if (ImGui.IsKeyPressed(ImGuiKey.PageDown)) {
            int step = Math.Max(1, visibleRowsEstimate - 1);
            targetIndex = currentIndex < 0 ? 0 : Math.Min(currentIndex + step, _tgVisibleRows.Count - 1);
        } else if (ImGui.IsKeyPressed(ImGuiKey.PageUp)) {
            int step = Math.Max(1, visibleRowsEstimate - 1);
            targetIndex = currentIndex < 0 ? 0 : Math.Max(currentIndex - step, 0);
        }

        if (targetIndex.HasValue) {
            if (shift && _tgAnchorPath == null && _tgFocusedPath != null) {
                _tgAnchorPath = _tgFocusedPath;
            }
            SelectTreeGridRow(targetIndex.Value, ctrlDown: false, shiftDown: shift, focusOnly: focusOnly);
            _tgScrollToFocused = true;
            return;
        }

        if (currentIndex < 0) return;
        var currentRow = _tgVisibleRows[currentIndex];

        if (!shift && !ctrl && ImGui.IsKeyPressed(ImGuiKey.RightArrow)) {
            if (_tgSelectedPaths.Count > 1) {
                var collapsedDirs = new List<string>();
                foreach (var row in _tgVisibleRows) {
                    if (row.IsFolder && !row.IsExpanded && _tgSelectedPaths.Contains(row.Path)) {
                        collapsedDirs.Add(row.Path);
                    }
                }
                if (collapsedDirs.Count > 0) {
                    ExpandTreeGridSubtrees(baseList, collapsedDirs, 1, sortCol, sortDir);
                    return;
                }
            }
            if (currentRow.IsFolder) {
                if (!currentRow.IsExpanded) {
                    ExpandTreeGridSubtrees(baseList, [currentRow.Path], 1, sortCol, sortDir);
                } else if (currentIndex + 1 < _tgVisibleRows.Count && _tgVisibleRows[currentIndex + 1].Depth > currentRow.Depth) {
                    SelectTreeGridRow(currentIndex + 1, ctrlDown: false, shiftDown: false);
                    _tgScrollToFocused = true;
                }
            }
            return;
        }

        if (!shift && !ctrl && ImGui.IsKeyPressed(ImGuiKey.LeftArrow)) {
            if (_tgSelectedPaths.Count > 1) {
                var expandedDirs = new List<string>();
                foreach (var row in _tgVisibleRows) {
                    if (row.IsFolder && row.IsExpanded && _tgSelectedPaths.Contains(row.Path)) {
                        expandedDirs.Add(row.Path);
                    }
                }
                if (expandedDirs.Count > 0) {
                    foreach (var dir in expandedDirs) {
                        _tgExpandedDirs.Remove(dir);
                    }
                    _tgRowsDirty = true;
                    return;
                }
            }
            if (currentRow.IsFolder && currentRow.IsExpanded) {
                _tgExpandedDirs.Remove(currentRow.Path);
                _tgRowsDirty = true;
            } else if (currentRow.Depth > 0 && _tgPathToIndex.TryGetValue(currentRow.ParentPath, out var parentIndex)) {
                SelectTreeGridRow(parentIndex, ctrlDown: false, shiftDown: false);
                _tgScrollToFocused = true;
            }
            return;
        }

        if (ImGui.IsKeyPressed(ImGuiKey.Enter) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter)) {
            HandleFileClick(baseList, currentRow.Path);
        }
    }

    private void ShowFileTreeGrid(float remainingHeight)
    {
        var baseList = currentList!;
        var style = ImGui.GetStyle();
        float totalW = ImGui.GetContentRegionAvail().X;
        float splitterW = 6f * UI.UIScale;
        float minTreeW = MathF.Min(180f * UI.UIScale, totalW * 0.45f);
        float maxTreeW = MathF.Max(minTreeW, totalW - 220f * UI.UIScale - splitterW);
        float treeW = Math.Clamp(totalW * _tgSplitterRatio, minTreeW, maxTreeW);
        float gridW = MathF.Max(100f, totalW - treeW - splitterW);

        // Left pane: Tree
        DrawTreeGridLeftPane(baseList, treeW, remainingHeight);

        // Draggable vertical splitter
        ImGui.SameLine(0f, 0f);
        Vector2 splitPos = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton("##TreeGridSplitter", new Vector2(splitterW, remainingHeight));
        bool splitHovered = ImGui.IsItemHovered();
        bool splitActive = ImGui.IsItemActive();
        if (splitHovered || splitActive) {
            ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeEw);
        }
        if (splitActive && totalW > 1f) {
            float delta = ImGui.GetIO().MouseDelta.X;
            if (MathF.Abs(delta) > 0.01f) {
                float newTreeW = Math.Clamp(treeW + delta, minTreeW, maxTreeW);
                _tgSplitterRatio = newTreeW / totalW;
            }
        }
        var drawList = ImGui.GetWindowDrawList();
        uint splitColor = ImGui.ColorConvertFloat4ToU32(splitActive
            ? Colors.IconActive
            : splitHovered
                ? style.Colors[(int)ImGuiCol.SeparatorHovered]
                : style.Colors[(int)ImGuiCol.Separator]);
        float lineX = MathF.Floor(splitPos.X + splitterW * 0.5f) + 0.5f;
        drawList.AddLine(new Vector2(lineX, splitPos.Y), new Vector2(lineX, splitPos.Y + remainingHeight), splitColor, splitActive || splitHovered ? 2f : 1f);

        // Right pane: Grid of the currently selected folder
        ImGui.SameLine(0f, 0f);
        var gridDir = ActiveTreeGridDir;
        _tgCurrentGridEntries = GetDirectoryEntries(baseList, gridDir, (short)gridSortColumn, gridSortDir);
        pagination.maxPage = (int)Math.Floor((float)_tgCurrentGridEntries.Length / itemsPerPage);
        pagination.totalCount = _tgCurrentGridEntries.Length;
        if (pagination.page > pagination.maxPage) {
            pagination.page = pagination.maxPage;
        }

        RenderFileGridEntries(baseList, _tgCurrentGridEntries, gridW, remainingHeight, onFolderClick: RevealFolderInTreeGrid);
    }

    private void DrawTreeGridLeftPane(ListFileWrapper baseList, float treeW, float remainingHeight)
    {
        short sortCol = 0;
        var sortDir = ImGuiSortDirection.Ascending;

        var tableFlags = ImGuiTableFlags.ScrollY
            | ImGuiTableFlags.RowBg
            | ImGuiTableFlags.BordersOuterV
            | ImGuiTableFlags.SizingStretchSame;

        if (!ImGui.BeginTable("TreeGridTree"u8, 1, tableFlags, new Vector2(treeW, remainingHeight))) {
            return;
        }

        ImGui.TableSetupColumn("Folders"u8, ImGuiTableColumnFlags.WidthStretch);

        if (_tgRowsDirty
            || !string.Equals(_tgCachedRootDir, CurrentDir, StringComparison.Ordinal)
            || _tgCachedSortCol != sortCol
            || _tgCachedSortDir != sortDir
            || _tgCachedFilterIdx != fileTypeFilterIDX
            || _tgCachedIncludeBase != includeBasegameFiles
            || _tgCachedIncludeBundle != includeBundleFiles) {
            RebuildTreeGridVisibleRows(baseList, sortCol, sortDir);
        }

        var style = ImGui.GetStyle();
        float rowHeight = MathF.Max(ImGui.GetTextLineHeight(), ImGui.GetFrameHeight() * 0.85f);
        float fullRowStep = rowHeight + style.CellPadding.Y * 2;
        float indentStep = 16f * UI.UIScale;
        float chevronSize = 16f * UI.UIScale;
        float itemGap = 4f * UI.UIScale;
        int visibleRowsEstimate = Math.Max(1, (int)(remainingHeight / fullRowStep));

        HandleTreeGridKeyboardNavigation(baseList, sortCol, sortDir, visibleRowsEstimate);

        if (_tgRowsDirty) {
            RebuildTreeGridVisibleRows(baseList, sortCol, sortDir);
        }

        if (_tgScrollToFocused && _tgFocusedPath != null && _tgPathToIndex.TryGetValue(_tgFocusedPath, out var focusIdx)) {
            float targetY = focusIdx * fullRowStep;
            float scrollY = ImGui.GetScrollY();
            float visibleH = MathF.Max(fullRowStep, remainingHeight);
            if (targetY < scrollY) {
                ImGui.SetScrollY(targetY);
            } else if (targetY + fullRowStep > scrollY + visibleH) {
                ImGui.SetScrollY(targetY + fullRowStep - visibleH);
            }
            _tgScrollToFocused = false;
        }

        var drawList = ImGui.GetWindowDrawList();
        var borderCol = style.Colors[(int)ImGuiCol.Border];
        uint guideColor = ImGui.ColorConvertFloat4ToU32(new Vector4(borderCol.X, borderCol.Y, borderCol.Z, MathF.Min(borderCol.W, 0.55f)));
        uint chevColor = ImGui.ColorConvertFloat4ToU32(style.Colors[(int)ImGuiCol.TextDisabled]);
        uint chevHoverBg = ImGui.ColorConvertFloat4ToU32(style.Colors[(int)ImGuiCol.HeaderHovered]);
        uint focusRingColor = ImGui.ColorConvertFloat4ToU32(Colors.IconActive);
        bool tableWindowHovered = ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem);
        bool anyPopupOpen = ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopupId);

        string? pendingOpenPath = null;
        (string Dir, bool Deep)? pendingToggle = null;

        int totalRows = _tgVisibleRows.Count;
        float maxScrollY = MathF.Max(0f, totalRows * fullRowStep - MathF.Max(fullRowStep, remainingHeight));
        float curScrollY = ImGui.GetScrollY();
        if (curScrollY > maxScrollY) {
            curScrollY = maxScrollY;
            ImGui.SetScrollY(maxScrollY);
        }
        int startIdx = totalRows == 0 ? 0 : Math.Clamp((int)MathF.Floor(curScrollY / fullRowStep) - 1, 0, totalRows - 1);
        if (startIdx > 0 && (startIdx & 1) == 0) startIdx--;
        int endIdx = Math.Min(totalRows, startIdx + visibleRowsEstimate + 4);

        if (totalRows == 0) {
            ImGui.TableNextRow();
            ImGui.TableSetColumnIndex(0);
            ImGui.TextDisabled("No subfolders");
        } else {
            if (startIdx > 0) {
                ImGui.TableNextRow(ImGuiTableRowFlags.None, startIdx * fullRowStep);
                ImGui.TableSetColumnIndex(0);
                ImGui.Dummy(new Vector2(0, MathF.Max(0, startIdx * fullRowStep - style.CellPadding.Y * 2)));
            }

            for (int rowIdx = startIdx; rowIdx < endIdx; rowIdx++) {
                var row = _tgVisibleRows[rowIdx];
                var file = row.Path;
                bool isSelected = _tgSelectedPaths.Contains(file);
                bool isFocused = string.Equals(_tgFocusedPath, file, StringComparison.OrdinalIgnoreCase);
                bool isBookmarked = _bookmarks.User.IsBookmarked(Workspace.Config.Game.name, file);

                ImGui.TableNextRow(ImGuiTableRowFlags.None, rowHeight);
                ImGui.TableSetColumnIndex(0);
                ImGui.PushID(rowIdx);

                Vector2 cellStart = ImGui.GetCursorScreenPos();
                float cellWidth = ImGui.GetContentRegionAvail().X;
                float rowTop = cellStart.Y - style.CellPadding.Y;
                float rowBottom = cellStart.Y + rowHeight + style.CellPadding.Y;

                ImGui.SetNextItemAllowOverlap();
                bool rowClicked = ImGui.Selectable("##tgRow", isSelected, ImGuiSelectableFlags.SpanAllColumns | ImGuiSelectableFlags.AllowDoubleClick, new Vector2(0, rowHeight));
                bool rowDoubleClicked = rowClicked && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);
                Vector2 selMin = ImGui.GetItemRectMin();
                Vector2 selMax = ImGui.GetItemRectMax();
                bool isRowHovered = tableWindowHovered && !anyPopupOpen && ImGui.IsMouseHoveringRect(new Vector2(selMin.X, rowTop), new Vector2(selMax.X, rowBottom), true);

                if (isFocused) {
                    drawList.AddRect(selMin, selMax, focusRingColor, 0f, ImDrawFlags.None, 1f);
                }

                if (ImGui.IsItemClicked(ImGuiMouseButton.Right) && !isSelected) {
                    SelectTreeGridRow(rowIdx, ctrlDown: false, shiftDown: false);
                }
                ShowFileContextMenu(file, isBookmarked);

                // Vertical tree guide lines
                for (int level = 0; level < row.Depth; level++) {
                    float lineX = MathF.Floor(cellStart.X + level * indentStep + chevronSize * 0.5f) + 0.5f;
                    drawList.AddLine(new Vector2(lineX, rowTop), new Vector2(lineX, rowBottom), guideColor, 1f);
                }

                float curX = cellStart.X + row.Depth * indentStep;
                bool subControlClicked = false;

                if (row.IsFolder) {
                    ImGui.SetCursorScreenPos(new Vector2(curX, cellStart.Y));
                    if (ImGui.InvisibleButton("##tgChev", new Vector2(chevronSize, rowHeight))) {
                        subControlClicked = true;
                        pendingToggle = (file, ImGui.IsKeyDown(ImGuiKey.ModShift));
                    }
                    if (ImGui.IsItemHovered()) {
                        drawList.AddRectFilled(
                            new Vector2(curX, cellStart.Y),
                            new Vector2(curX + chevronSize, cellStart.Y + rowHeight),
                            chevHoverBg,
                            3f * UI.UIScale);
                    }
                    DrawTreeChevron(drawList, new Vector2(curX + chevronSize * 0.5f, cellStart.Y + rowHeight * 0.5f), 3.5f * UI.UIScale, row.IsExpanded, chevColor);
                }
                curX += chevronSize + itemGap;

                // Hover-only dynamic Expand all / Collapse all button
                float reservedRightWidth = 0f;
                if (row.IsFolder && isRowHovered) {
                    string toggleLabel = row.IsExpanded ? "Collapse all" : "Expand all";
                    Vector2 labelSize = ImGui.CalcTextSize(toggleLabel);
                    float btnPadX = 6f * UI.UIScale;
                    float btnW = labelSize.X + btnPadX * 2f;
                    float btnH = MathF.Min(rowHeight, labelSize.Y + 2f * UI.UIScale);
                    float btnX = cellStart.X + cellWidth - btnW - 2f * UI.UIScale;
                    float btnY = cellStart.Y + (rowHeight - btnH) * 0.5f;

                    if (btnX > curX + 32f * UI.UIScale) {
                        reservedRightWidth = btnW + 6f * UI.UIScale;
                        ImGui.SetCursorScreenPos(new Vector2(btnX, btnY));
                        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(btnPadX, 0f));
                        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 3f * UI.UIScale);
                        ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0, 0, 0, 0));
                        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, style.Colors[(int)ImGuiCol.HeaderHovered]);
                        ImGui.PushStyleColor(ImGuiCol.ButtonActive, style.Colors[(int)ImGuiCol.HeaderActive]);
                        ImGui.PushStyleColor(ImGuiCol.Text, style.Colors[(int)ImGuiCol.Text]);
                        if (ImGui.Button(toggleLabel + "##tgToggleAll", new Vector2(btnW, btnH))) {
                            subControlClicked = true;
                            pendingToggle = (file, true);
                        }
                        ImGui.PopStyleColor(4);
                        ImGui.PopStyleVar(2);
                    }
                }

                // Icon + leaf name
                ImGui.SetCursorScreenPos(new Vector2(curX, cellStart.Y));
                if (isBookmarked) {
                    ImGui.PushStyleColor(ImGuiCol.Text, Colors.TextActive);
                } else {
                    ImGui.PushStyleColor(ImGuiCol.Text, style.Colors[(int)ImGuiCol.Text]);
                }

                ImGui.Text($"{AppIcons.SI_FolderEmpty}");
                if (includeBundleFiles && IsFileOrFolderInBundle(file)) {
                    ImGui.SameLine();
                    ImguiHelpers.DrawOverlayIcon($"{AppIcons.SI_Bundle}", 0.6f, 2f, 1.5f, ImGui.GetItemRectMin(), ImGui.GetItemRectMax(), Colors.IconOverlay, Colors.IconOverlayBackground);
                }

                ImGui.SameLine(0f, itemGap);
                float clipMaxX = cellStart.X + cellWidth - reservedRightWidth;
                ImGui.PushClipRect(new Vector2(selMin.X, rowTop), new Vector2(clipMaxX, rowBottom), true);
                ImGui.TextUnformatted(GetTreeDisplayName(file));
                ImGui.PopClipRect();
                ImGui.PopStyleColor();

                if (rowClicked && !subControlClicked) {
                    if (rowDoubleClicked) {
                        SelectTreeGridRow(rowIdx, ctrlDown: false, shiftDown: false);
                        pendingOpenPath = file;
                    } else {
                        SelectTreeGridRow(rowIdx, ImGui.IsKeyDown(ImGuiKey.ModCtrl), ImGui.IsKeyDown(ImGuiKey.ModShift));
                    }
                }

                ImGui.PopID();
            }

            if (endIdx < totalRows) {
                float tailH = (totalRows - endIdx) * fullRowStep;
                ImGui.TableNextRow(ImGuiTableRowFlags.None, tailH);
                ImGui.TableSetColumnIndex(0);
                ImGui.Dummy(new Vector2(0, MathF.Max(0, tailH - style.CellPadding.Y * 2)));
            }
        }

        ImGui.EndTable();

        if (pendingToggle.HasValue) {
            ToggleTreeGridDirAction(baseList, pendingToggle.Value.Dir, pendingToggle.Value.Deep, sortCol, sortDir);
        } else if (pendingOpenPath != null) {
            HandleFileClick(baseList, pendingOpenPath);
        }
    }

    private void DrawTreeGridFooter()
    {
        using (var _ = ImguiHelpers.Disabled(pagination.page <= 0)) {
            if (ImGui.ArrowButton("##prev"u8, ImGuiDir.Left)) {
                pagination.page--;
                jumpToPageTop = true;
                previewGenerator?.CancelCurrentQueue();
            }
        }
        ImGui.SameLine();
        var fileCount = _tgCurrentGridEntries.Length;
        ImGui.Text(fileCount == 0 ? "Page 0 / 0" : $"Page {pagination.page + 1} / {pagination.maxPage + 1}");
        ImGui.SameLine();
        using (var _ = ImguiHelpers.Disabled(pagination.page >= pagination.maxPage)) {
            if (ImGui.ArrowButton("##next"u8, ImGuiDir.Right)) {
                pagination.page++;
                jumpToPageTop = true;
                previewGenerator?.CancelCurrentQueue();
            }
        }
        ImGui.SameLine();
        ImGui.Text($"Folder: {GetTreeDisplayName(ActiveTreeGridDir)} ({fileCount})");
        ImGui.SameLine();
        ImguiHelpers.AlignElementRight(ImGui.GetFrameHeight());
        if (ImGui.ArrowButton("##JumpToPageTop", ImGuiDir.Up) || ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows) && AppConfig.Instance.Key_PakBrowser_JumpToPageTop.Get().IsPressed()) {
            jumpToPageTop = true;
        }
        ImguiHelpers.Tooltip("Jump to page top");
    }
}
