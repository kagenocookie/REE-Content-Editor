using System.Numerics;
using ContentEditor.App.Graphics;
using ContentEditor.App.ImguiHandling;
using ContentEditor.App.Windowing;
using ContentEditor.Core;
using ReeLib;
using ReeLib.Common;

namespace ContentEditor.App;

public partial class PakBrowser
{

    private readonly record struct TreeRow(
        string Path,
        string ParentPath,
        int Depth,
        bool IsFolder,
        bool IsExpanded
    );

    private readonly HashSet<string> _treeExpandedDirs = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _treeSelectedPaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<TreeRow> _treeVisibleRows = new();
    private readonly Dictionary<string, int> _treePathToIndex = new(StringComparer.OrdinalIgnoreCase);

    private string? _treeFocusedPath;
    private string? _treeAnchorPath;
    private bool _treeScrollToFocused;
    private bool _treeRowsDirty = true;

    private string? _treeCachedRootDir;
    private short _treeCachedSortCol;
    private ImGuiSortDirection _treeCachedSortDir;
    private int _treeCachedFilterIdx = -1;
    private bool _treeCachedIncludeBase;
    private bool _treeCachedIncludeBundle;

    private void ResetTreeListState()
    {
        _treeExpandedDirs.Clear();
        _treeSelectedPaths.Clear();
        _treeFocusedPath = null;
        _treeAnchorPath = null;
        _treeScrollToFocused = false;
        _treeRowsDirty = true;
    }

    private void InvalidateTreeListRows()
    {
        _treeRowsDirty = true;
    }

    private void RebuildTreeVisibleRows(ListFileWrapper baseList, short sortCol, ImGuiSortDirection sortDir)
    {
        _treeVisibleRows.Clear();
        _treePathToIndex.Clear();
        var visitedDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { CurrentDir };

        void AppendLevel(string dir, int depth)
        {
            if (depth >= 64) return;
            var entries = GetDirectoryEntries(baseList, dir, sortCol, sortDir);
            foreach (var entry in entries) {
                if (string.Equals(entry, dir, StringComparison.OrdinalIgnoreCase)) continue;
                var isFolder = IsTreeFolder(entry);
                var isExpanded = isFolder && _treeExpandedDirs.Contains(entry);
                var rowIndex = _treeVisibleRows.Count;
                _treeVisibleRows.Add(new TreeRow(entry, dir, depth, isFolder, isExpanded));
                _treePathToIndex[entry] = rowIndex;

                if (isExpanded && visitedDirs.Add(entry)) {
                    AppendLevel(entry, depth + 1);
                }
            }
        }

        AppendLevel(CurrentDir, 0);

        // Prune selection/focus to currently visible rows so keyboard nav stays consistent
        if (_treeSelectedPaths.Count > 0) {
            _treeSelectedPaths.RemoveWhere(p => !_treePathToIndex.ContainsKey(p));
        }
        if (_treeFocusedPath != null && !_treePathToIndex.ContainsKey(_treeFocusedPath)) {
            _treeFocusedPath = null;
        }
        if (_treeAnchorPath != null && !_treePathToIndex.ContainsKey(_treeAnchorPath)) {
            _treeAnchorPath = _treeFocusedPath;
        }

        _treeCachedRootDir = CurrentDir;
        _treeCachedSortCol = sortCol;
        _treeCachedSortDir = sortDir;
        _treeCachedFilterIdx = fileTypeFilterIDX;
        _treeCachedIncludeBase = includeBasegameFiles;
        _treeCachedIncludeBundle = includeBundleFiles;
        _treeRowsDirty = false;
    }

    private bool IsTreeFolder(string path) => !Path.HasExtension(path) && (reader == null || !reader.FileExists(path));

    private static string GetTreeDisplayName(string path)
    {
        var span = path.AsSpan().TrimEnd('/');
        var lastSlash = span.LastIndexOf('/');
        return lastSlash >= 0 ? span[(lastSlash + 1)..].ToString() : span.ToString();
    }

    private List<string> GetTreeDirTargets(string anchorDir)
    {
        if (_treeSelectedPaths.Count > 1 && _treeSelectedPaths.Contains(anchorDir)) {
            var dirs = new List<string>(_treeSelectedPaths.Count);
            foreach (var row in _treeVisibleRows) {
                if (row.IsFolder && _treeSelectedPaths.Contains(row.Path)) {
                    dirs.Add(row.Path);
                }
            }
            if (dirs.Count > 0) {
                return dirs;
            }
        }
        return [anchorDir];
    }

    private void ToggleTreeDirAction(ListFileWrapper baseList, string dir, bool deep, short sortCol, ImGuiSortDirection sortDir)
    {
        bool wasExpanded = _treeExpandedDirs.Contains(dir);
        var targets = GetTreeDirTargets(dir);

        if (deep) {
            if (wasExpanded) {
                CollapseTreeSubtrees(targets);
            } else {
                ExpandTreeSubtrees(baseList, targets, AppConfig.Instance.PakTreeExpandMaxDepth.Get(), sortCol, sortDir);
            }
            return;
        }

        if (wasExpanded) {
            foreach (var target in targets) {
                _treeExpandedDirs.Remove(target);
            }
            _treeRowsDirty = true;
        } else {
            ExpandTreeSubtrees(baseList, targets, 1, sortCol, sortDir);
        }
    }

    private void CollapseTreeSubtrees(List<string> dirs)
    {
        foreach (var dir in dirs) {
            var normalized = dir.TrimEnd('/');
            var prefix = normalized + "/";
            _treeExpandedDirs.RemoveWhere(p =>
                string.Equals(p.TrimEnd('/'), normalized, StringComparison.OrdinalIgnoreCase) ||
                p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        }
        _treeRowsDirty = true;
    }

    private void ExpandTreeSubtrees(ListFileWrapper baseList, List<string> rootDirs, int maxDepth, short sortCol, ImGuiSortDirection sortDir)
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

            _treeExpandedDirs.Add(dir);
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

        _treeRowsDirty = true;
    }

    private void SelectTreeRow(int rowIndex, bool ctrlDown, bool shiftDown)
    {
        if (rowIndex < 0 || rowIndex >= _treeVisibleRows.Count) return;
        var path = _treeVisibleRows[rowIndex].Path;

        if (shiftDown && _treeAnchorPath != null && _treePathToIndex.TryGetValue(_treeAnchorPath, out var anchorIndex)) {
            if (!ctrlDown) {
                _treeSelectedPaths.Clear();
            }
            int start = Math.Min(anchorIndex, rowIndex);
            int end = Math.Max(anchorIndex, rowIndex);
            for (int i = start; i <= end; i++) {
                _treeSelectedPaths.Add(_treeVisibleRows[i].Path);
            }
            _treeFocusedPath = path;
        } else if (ctrlDown) {
            if (!_treeSelectedPaths.Add(path)) {
                _treeSelectedPaths.Remove(path);
            }
            _treeFocusedPath = path;
            _treeAnchorPath = path;
        } else {
            _treeSelectedPaths.Clear();
            _treeSelectedPaths.Add(path);
            _treeFocusedPath = path;
            _treeAnchorPath = path;
        }
    }

    private void HandleTreeKeyboardNavigation(ListFileWrapper baseList, short sortCol, ImGuiSortDirection sortDir, int visibleRowsEstimate)
    {
        if (_treeVisibleRows.Count == 0 || ImGui.GetIO().WantTextInput) return;
        if (!ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows)) return;
        if (ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopupId)) return;

        bool shift = ImGui.IsKeyDown(ImGuiKey.ModShift);
        bool ctrl = ImGui.IsKeyDown(ImGuiKey.ModCtrl);

        if (ctrl && ImGui.IsKeyPressed(ImGuiKey.A)) {
            _treeSelectedPaths.Clear();
            foreach (var row in _treeVisibleRows) {
                _treeSelectedPaths.Add(row.Path);
            }
            return;
        }

        if (ImGui.IsKeyPressed(ImGuiKey.Escape)) {
            _treeSelectedPaths.Clear();
            _treeFocusedPath = null;
            _treeAnchorPath = null;
            return;
        }

        if (ctrl && ImGui.IsKeyPressed(ImGuiKey.Space) && _treeFocusedPath != null) {
            if (!_treeSelectedPaths.Add(_treeFocusedPath)) {
                _treeSelectedPaths.Remove(_treeFocusedPath);
            }
            _treeAnchorPath = _treeFocusedPath;
            return;
        }

        int currentIndex = _treeFocusedPath != null && _treePathToIndex.TryGetValue(_treeFocusedPath, out var idx) ? idx : -1;
        bool focusOnly = ctrl && !shift;

        if (ImGui.IsKeyPressed(ImGuiKey.DownArrow)) {
            int next = currentIndex < 0 ? 0 : Math.Min(currentIndex + 1, _treeVisibleRows.Count - 1);
            MoveTreeFocus(next, shift, focusOnly);
            return;
        }
        if (ImGui.IsKeyPressed(ImGuiKey.UpArrow)) {
            int prev = currentIndex < 0 ? _treeVisibleRows.Count - 1 : Math.Max(currentIndex - 1, 0);
            MoveTreeFocus(prev, shift, focusOnly);
            return;
        }
        if (ImGui.IsKeyPressed(ImGuiKey.Home)) {
            MoveTreeFocus(0, shift, focusOnly);
            return;
        }
        if (ImGui.IsKeyPressed(ImGuiKey.End)) {
            MoveTreeFocus(_treeVisibleRows.Count - 1, shift, focusOnly);
            return;
        }
        if (ImGui.IsKeyPressed(ImGuiKey.PageDown)) {
            int step = Math.Max(1, visibleRowsEstimate - 1);
            int next = currentIndex < 0 ? 0 : Math.Min(currentIndex + step, _treeVisibleRows.Count - 1);
            MoveTreeFocus(next, shift, focusOnly);
            return;
        }
        if (ImGui.IsKeyPressed(ImGuiKey.PageUp)) {
            int step = Math.Max(1, visibleRowsEstimate - 1);
            int prev = currentIndex < 0 ? 0 : Math.Max(currentIndex - step, 0);
            MoveTreeFocus(prev, shift, focusOnly);
            return;
        }

        if (currentIndex < 0) return;
        var currentRow = _treeVisibleRows[currentIndex];

        if (!shift && !ctrl && ImGui.IsKeyPressed(ImGuiKey.RightArrow)) {
            HandleTreeRightKey(baseList, currentIndex, currentRow, sortCol, sortDir);
            return;
        }

        if (!shift && !ctrl && ImGui.IsKeyPressed(ImGuiKey.LeftArrow)) {
            HandleTreeLeftKey(currentRow);
            return;
        }

        if (ImGui.IsKeyPressed(ImGuiKey.Enter) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter)) {
            HandleFileClick(baseList, currentRow.Path);
        }
    }

    private void MoveTreeFocus(int targetIndex, bool shift, bool focusOnly)
    {
        if (targetIndex < 0 || targetIndex >= _treeVisibleRows.Count) return;
        if (focusOnly) {
            _treeFocusedPath = _treeVisibleRows[targetIndex].Path;
            _treeScrollToFocused = true;
            return;
        }
        if (shift && _treeAnchorPath == null && _treeFocusedPath != null) {
            _treeAnchorPath = _treeFocusedPath;
        }
        SelectTreeRow(targetIndex, ctrlDown: false, shiftDown: shift);
        _treeScrollToFocused = true;
    }

    private void HandleTreeRightKey(ListFileWrapper baseList, int currentIndex, TreeRow currentRow, short sortCol, ImGuiSortDirection sortDir)
    {
        // Multi-selection batching: expand any collapsed selected folders
        if (_treeSelectedPaths.Count > 1) {
            var collapsedSelectedDirs = new List<string>();
            foreach (var row in _treeVisibleRows) {
                if (row.IsFolder && !row.IsExpanded && _treeSelectedPaths.Contains(row.Path)) {
                    collapsedSelectedDirs.Add(row.Path);
                }
            }
            if (collapsedSelectedDirs.Count > 0) {
                ExpandTreeSubtrees(baseList, collapsedSelectedDirs, 1, sortCol, sortDir);
                return;
            }
        }

        if (!currentRow.IsFolder) return;

        if (!currentRow.IsExpanded) {
            ExpandTreeSubtrees(baseList, [currentRow.Path], 1, sortCol, sortDir);
        } else if (currentIndex + 1 < _treeVisibleRows.Count && _treeVisibleRows[currentIndex + 1].Depth > currentRow.Depth) {
            // Already expanded: move selection into the first child row
            SelectTreeRow(currentIndex + 1, ctrlDown: false, shiftDown: false);
            _treeScrollToFocused = true;
        }
    }

    private void HandleTreeLeftKey(TreeRow currentRow)
    {
        // Multi-selection batching: collapse any expanded selected folders
        if (_treeSelectedPaths.Count > 1) {
            var expandedSelectedDirs = new List<string>();
            foreach (var row in _treeVisibleRows) {
                if (row.IsFolder && row.IsExpanded && _treeSelectedPaths.Contains(row.Path)) {
                    expandedSelectedDirs.Add(row.Path);
                }
            }
            if (expandedSelectedDirs.Count > 0) {
                foreach (var dir in expandedSelectedDirs) {
                    _treeExpandedDirs.Remove(dir);
                }
                _treeRowsDirty = true;
                return;
            }
        }

        if (currentRow.IsFolder && currentRow.IsExpanded) {
            _treeExpandedDirs.Remove(currentRow.Path);
            _treeRowsDirty = true;
        } else if (currentRow.Depth > 0 && _treePathToIndex.TryGetValue(currentRow.ParentPath, out var parentIndex)) {
            // Already collapsed (or a file): jump selection up to the parent folder row
            SelectTreeRow(parentIndex, ctrlDown: false, shiftDown: false);
            _treeScrollToFocused = true;
        }
    }

    private void ShowFileTreeList(float remainingHeight)
    {
        var baseList = currentList!;
        if (isFilePreviewEnabled) {
            previewGenerator ??= new(contentWorkspace, EditorWindow.CurrentWindow?.GLContext!, PakFilePaths);
        }

        var tableFlags = ImGuiTableFlags.Resizable
            | ImGuiTableFlags.ScrollY
            | ImGuiTableFlags.SizingStretchProp
            | ImGuiTableFlags.RowBg
            | ImGuiTableFlags.BordersOuterV
            | ImGuiTableFlags.Sortable;

        if (!ImGui.BeginTable("TreeList"u8, 2, tableFlags, new Vector2(0, remainingHeight))) {
            return;
        }

        ImGui.TableSetupColumn("Path"u8, ImGuiTableColumnFlags.WidthStretch, 0.9f);
        ImGui.TableSetupColumn("Size"u8, ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.NoResize | ImGuiTableColumnFlags.PreferSortDescending, 100);
        ImGui.TableSetupScrollFreeze(0, 1);

        var sort = ImGui.TableGetSortSpecs();
        short sortCol = sort.Specs.ColumnIndex;
        var sortDir = sort.Specs.SortDirection;

        if (_treeRowsDirty
            || !string.Equals(_treeCachedRootDir, CurrentDir, StringComparison.Ordinal)
            || _treeCachedSortCol != sortCol
            || _treeCachedSortDir != sortDir
            || _treeCachedFilterIdx != fileTypeFilterIDX
            || _treeCachedIncludeBase != includeBasegameFiles
            || _treeCachedIncludeBundle != includeBundleFiles) {
            RebuildTreeVisibleRows(baseList, sortCol, sortDir);
        }

        ImGui.TableHeadersRow();

        if (jumpToPageTop) {
            ImGui.SetScrollY(0);
            jumpToPageTop = false;
        }

        var style = ImGui.GetStyle();
        float rowHeight = MathF.Max(ImGui.GetTextLineHeight(), ImGui.GetFrameHeight() * 0.85f);
        float indentStep = 16f * UI.UIScale;
        float chevronSize = 16f * UI.UIScale;
        float itemGap = 4f * UI.UIScale;
        int visibleRowsEstimate = Math.Max(1, (int)(remainingHeight / (rowHeight + style.CellPadding.Y * 2)));

        HandleTreeKeyboardNavigation(baseList, sortCol, sortDir, visibleRowsEstimate);

        // If keyboard nav mutated expansion state, rebuild immediately before drawing this frame
        if (_treeRowsDirty) {
            RebuildTreeVisibleRows(baseList, sortCol, sortDir);
        }

        float fullRowStep = rowHeight + style.CellPadding.Y * 2;
        if (_treeScrollToFocused && _treeFocusedPath != null && _treePathToIndex.TryGetValue(_treeFocusedPath, out var focusIdx)) {
            float targetY = focusIdx * fullRowStep;
            float scrollY = ImGui.GetScrollY();
            float visibleH = MathF.Max(fullRowStep, remainingHeight - ImGui.GetFrameHeight());
            if (targetY < scrollY) {
                ImGui.SetScrollY(targetY);
            } else if (targetY + fullRowStep > scrollY + visibleH) {
                ImGui.SetScrollY(targetY + fullRowStep - visibleH);
            }
            _treeScrollToFocused = false;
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
        int totalRows = _treeVisibleRows.Count;
        float maxScrollY = MathF.Max(0f, totalRows * fullRowStep - MathF.Max(fullRowStep, remainingHeight - ImGui.GetFrameHeight()));
        float curScrollY = ImGui.GetScrollY();
        if (curScrollY > maxScrollY) {
            curScrollY = maxScrollY;
            ImGui.SetScrollY(maxScrollY);
        }
        int startIdx = totalRows == 0 ? 0 : Math.Clamp((int)MathF.Floor(curScrollY / fullRowStep) - 1, 0, totalRows - 1);
        if (startIdx > 0 && (startIdx & 1) == 0) startIdx--; // Keep odd index after 1 spacer row so RowBg striping stays stable
        int endIdx = Math.Min(totalRows, startIdx + visibleRowsEstimate + 4);

        if (startIdx > 0) {
            ImGui.TableNextRow(ImGuiTableRowFlags.None, startIdx * fullRowStep);
            ImGui.TableSetColumnIndex(0);
            ImGui.Dummy(new Vector2(0, MathF.Max(0, startIdx * fullRowStep - style.CellPadding.Y * 2)));
        }

        for (int rowIdx = startIdx; rowIdx < endIdx; rowIdx++) {
                var row = _treeVisibleRows[rowIdx];
                var file = row.Path;
                bool isSelected = _treeSelectedPaths.Contains(file);
                bool isFocused = string.Equals(_treeFocusedPath, file, StringComparison.OrdinalIgnoreCase);
                bool isBookmarked = _bookmarks.User.IsBookmarked(Workspace.Config.Game.name, file);

                ImGui.TableNextRow(ImGuiTableRowFlags.None, rowHeight);
                ImGui.TableSetColumnIndex(0);
                ImGui.PushID(rowIdx);

                Vector2 cellStart = ImGui.GetCursorScreenPos();
                float cellWidth = ImGui.GetContentRegionAvail().X;
                float rowTop = cellStart.Y - style.CellPadding.Y;
                float rowBottom = cellStart.Y + rowHeight + style.CellPadding.Y;

                // Background selectable spans all columns; SetNextItemAllowOverlap lets chevron & hover button take clicks on top
                ImGui.SetNextItemAllowOverlap();
                bool rowClicked = ImGui.Selectable("##treeRow", isSelected, ImGuiSelectableFlags.SpanAllColumns | ImGuiSelectableFlags.AllowDoubleClick, new Vector2(0, rowHeight));
                bool rowDoubleClicked = rowClicked && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);
                Vector2 selMin = ImGui.GetItemRectMin();
                Vector2 selMax = ImGui.GetItemRectMax();
                bool isRowHovered = tableWindowHovered && !anyPopupOpen && ImGui.IsMouseHoveringRect(new Vector2(selMin.X, rowTop), new Vector2(selMax.X, rowBottom), true);

                if (isFocused) {
                    drawList.AddRect(selMin, selMax, focusRingColor, 0f, ImDrawFlags.None, 1f);
                }

                // Right-click context menu: select row if not already part of selection
                if (ImGui.IsItemClicked(ImGuiMouseButton.Right) && !isSelected) {
                    SelectTreeRow(rowIdx, ctrlDown: false, shiftDown: false);
                }
                ShowFileContextMenu(file, isBookmarked);

                // Hover file preview tooltip
                if (isFilePreviewEnabled && !row.IsFolder && ImGui.IsItemHovered()) {
                    var previewStatus = previewGenerator!.FetchPreview(file, out var previewTex, thumbnailDiscriminator);
                    if (previewStatus == PreviewImageStatus.Ready) {
                        ImGui.BeginTooltip();
                        ImGui.Image(previewTex!.AsTextureRef(), new Vector2(256, 256));
                        ImGui.EndTooltip();
                    }
                }

                // Draw vertical tree guide lines for each ancestor depth level
                for (int level = 0; level < row.Depth; level++) {
                    float lineX = MathF.Floor(cellStart.X + level * indentStep + chevronSize * 0.5f) + 0.5f;
                    drawList.AddLine(new Vector2(lineX, rowTop), new Vector2(lineX, rowBottom), guideColor, 1f);
                }

                float curX = cellStart.X + row.Depth * indentStep;
                bool subControlClicked = false;

                // Folder chevron button
                if (row.IsFolder) {
                    ImGui.SetCursorScreenPos(new Vector2(curX, cellStart.Y));
                    if (ImGui.InvisibleButton("##chev", new Vector2(chevronSize, rowHeight))) {
                        subControlClicked = true;
                        pendingToggle = (file, ImGui.IsKeyDown(ImGuiKey.ModShift));
                    }
                    bool chevHovered = ImGui.IsItemHovered();
                    if (chevHovered) {
                        drawList.AddRectFilled(
                            new Vector2(curX, cellStart.Y),
                            new Vector2(curX + chevronSize, cellStart.Y + rowHeight),
                            chevHoverBg,
                            3f * UI.UIScale);
                    }
                    DrawTreeChevron(drawList, new Vector2(curX + chevronSize * 0.5f, cellStart.Y + rowHeight * 0.5f), 3.5f * UI.UIScale, row.IsExpanded, chevColor);
                }
                curX += chevronSize + itemGap;

                // Hover-only dynamic Expand all / Collapse all button on the right edge of column 0
                float reservedRightWidth = 0f;
                if (row.IsFolder && isRowHovered) {
                    string toggleLabel = row.IsExpanded ? "Collapse all" : "Expand all";
                    Vector2 labelSize = ImGui.CalcTextSize(toggleLabel);
                    float btnPadX = 6f * UI.UIScale;
                    float btnW = labelSize.X + btnPadX * 2f;
                    float btnH = MathF.Min(rowHeight, labelSize.Y + 2f * UI.UIScale);
                    float btnX = cellStart.X + cellWidth - btnW - 2f * UI.UIScale;
                    float btnY = cellStart.Y + (rowHeight - btnH) * 0.5f;

                    if (btnX > curX + 40f * UI.UIScale) {
                        reservedRightWidth = btnW + 6f * UI.UIScale;
                        ImGui.SetCursorScreenPos(new Vector2(btnX, btnY));
                        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(btnPadX, 0f));
                        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 3f * UI.UIScale);
                        ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0, 0, 0, 0));
                        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, style.Colors[(int)ImGuiCol.HeaderHovered]);
                        ImGui.PushStyleColor(ImGuiCol.ButtonActive, style.Colors[(int)ImGuiCol.HeaderActive]);
                        ImGui.PushStyleColor(ImGuiCol.Text, style.Colors[(int)ImGuiCol.Text]);
                        if (ImGui.Button(toggleLabel + "##treeToggleAll", new Vector2(btnW, btnH))) {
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

                if (!row.IsFolder) {
                    var (icon, col) = AppIcons.GetIcon(PathUtils.ParseFileFormat(file).format);
                    if (icon == '\0') {
                        ImGui.Text($"{AppIcons.SI_File}");
                    } else if (icon == AppIcons.SI_FolderEmpty) {
                        ImGui.TextColored(col, $"{AppIcons.SI_FolderLink}");
                    } else {
                        ImGui.TextColored(col, $"{icon}");
                    }
                } else {
                    ImGui.Text($"{AppIcons.SI_FolderEmpty}");
                }
                if (includeBundleFiles && IsFileOrFolderInBundle(file)) {
                    ImGui.SameLine();
                    ImguiHelpers.DrawOverlayIcon($"{AppIcons.SI_Bundle}", 0.6f, 2f, 1.5f, ImGui.GetItemRectMin(), ImGui.GetItemRectMax(), Colors.IconOverlay, Colors.IconOverlayBackground);
                }

                ImGui.SameLine(0f, itemGap);
                var displayName = GetTreeDisplayName(file);
                if (reservedRightWidth > 0f) {
                    float clipMaxX = cellStart.X + cellWidth - reservedRightWidth;
                    ImGui.PushClipRect(new Vector2(selMin.X, rowTop), new Vector2(clipMaxX, rowBottom), true);
                    ImGui.TextUnformatted(displayName);
                    ImGui.PopClipRect();
                } else {
                    ImGui.TextUnformatted(displayName);
                }
                ImGui.PopStyleColor();

                // Row selection & double-click open
                if (rowClicked && !subControlClicked) {
                    if (rowDoubleClicked) {
                        SelectTreeRow(rowIdx, ctrlDown: false, shiftDown: false);
                        pendingOpenPath = file;
                    } else {
                        SelectTreeRow(rowIdx, ImGui.IsKeyDown(ImGuiKey.ModCtrl), ImGui.IsKeyDown(ImGuiKey.ModShift));
                    }
                }

                // Size column
                ImGui.TableSetColumnIndex(1);
                var prettySize = GetFileSizeString(file);
                if (prettySize != null) {
                    var posX = ImGui.GetCursorPosX() + ImGui.GetColumnWidth() - ImGui.CalcTextSize(prettySize).X - ImGui.GetScrollX() - style.ItemSpacing.X;
                    if (posX > ImGui.GetCursorPosX()) {
                        ImGui.SetCursorPosX(posX);
                    }
                    ImGui.Text(prettySize);
                }

            ImGui.PopID();
        }

        if (endIdx < totalRows) {
            float tailH = (totalRows - endIdx) * fullRowStep;
            ImGui.TableNextRow(ImGuiTableRowFlags.None, tailH);
            ImGui.TableSetColumnIndex(0);
            ImGui.Dummy(new Vector2(0, MathF.Max(0, tailH - style.CellPadding.Y * 2)));
        }

        ImGui.EndTable();

        // Apply mutations after table rendering completes
        if (pendingToggle.HasValue) {
            ToggleTreeDirAction(baseList, pendingToggle.Value.Dir, pendingToggle.Value.Deep, sortCol, sortDir);
        } else if (pendingOpenPath != null) {
            HandleFileClick(baseList, pendingOpenPath);
        }
    }

    private void DrawTreeListFooter()
    {
        ImGui.Text($"Items: {_treeVisibleRows.Count}");
        if (_treeSelectedPaths.Count > 0) {
            ImGui.SameLine();
            ImguiHelpers.VerticalSeparator();
            ImGui.SameLine();
            ImGui.Text($"Selected: {_treeSelectedPaths.Count}");
        }
        if (_treeExpandedDirs.Count > 0) {
            ImGui.SameLine();
            ImguiHelpers.VerticalSeparator();
            ImGui.SameLine();
            ImGui.Text($"Expanded: {_treeExpandedDirs.Count}");
        }
        ImGui.SameLine();
        ImguiHelpers.AlignElementRight(ImGui.GetFrameHeight());
        if (ImGui.ArrowButton("##JumpToPageTop", ImGuiDir.Up) || ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows) && AppConfig.Instance.Key_PakBrowser_JumpToPageTop.Get().IsPressed()) {
            jumpToPageTop = true;
        }
        ImguiHelpers.Tooltip("Jump to page top");
    }

    private static void DrawTreeChevron(ImDrawListPtr drawList, Vector2 center, float halfSize, bool expanded, uint color)
    {
        Vector2 p0, p1, p2;
        if (expanded) {
            // Down chevron (v)
            p0 = new Vector2(center.X - halfSize, center.Y - halfSize * 0.45f);
            p1 = new Vector2(center.X, center.Y + halfSize * 0.55f);
            p2 = new Vector2(center.X + halfSize, center.Y - halfSize * 0.45f);
        } else {
            // Right chevron (>)
            p0 = new Vector2(center.X - halfSize * 0.45f, center.Y - halfSize);
            p1 = new Vector2(center.X + halfSize * 0.55f, center.Y);
            p2 = new Vector2(center.X - halfSize * 0.45f, center.Y + halfSize);
        }
        float thickness = MathF.Max(1.25f, 1.35f * UI.UIScale);
        drawList.AddLine(p0, p1, color, thickness);
        drawList.AddLine(p1, p2, color, thickness);
    }
}
