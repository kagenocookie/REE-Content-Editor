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
    private readonly List<string> _colChain = new();
    private readonly HashSet<string> _colSelectedPaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string Dir, int SortCol, ImGuiSortDirection SortDir, int FilterIdx, int ScaleKey), float> _colWidthCache = new();

    private int _colActiveIndex;
    private string? _colFocusedPath;
    private string? _colAnchorPath;
    private int _colScrollStripRightFrames;
    private int _colScrollToFocusedCol = -1;
    private bool _colEnsureActiveHorizVisible;
    private int _colActiveItemCount;

    private void ResetColumnsState()
    {
        _colChain.Clear();
        _colSelectedPaths.Clear();
        _colActiveIndex = 0;
        _colFocusedPath = null;
        _colAnchorPath = null;
        _colScrollStripRightFrames = 0;
        _colScrollToFocusedCol = -1;
        _colEnsureActiveHorizVisible = false;
        _colActiveItemCount = 0;
    }

    private void InvalidateColumnsCache()
    {
        _colWidthCache.Clear();
    }

    private string GetColumnDir(int colIndex)
    {
        if (colIndex <= 0) return CurrentDir;
        int chainIdx = colIndex - 1;
        return chainIdx < _colChain.Count ? _colChain[chainIdx] : CurrentDir;
    }

    private string[] GetColumnEntries(ListFileWrapper baseList, int colIndex)
    {
        var dir = GetColumnDir(colIndex);
        return GetDirectoryEntries(baseList, dir, (short)gridSortColumn, gridSortDir);
    }

    private float GetAutoFitColumnWidth(string dir, string[] entries)
    {
        int scaleKey = (int)MathF.Round(UI.UIScale * 100f);
        var key = (dir, gridSortColumn, gridSortDir, fileTypeFilterIDX, scaleKey);
        if (_colWidthCache.TryGetValue(key, out var cached)) {
            return cached;
        }

        var style = ImGui.GetStyle();
        float minW = 180f * UI.UIScale;
        float maxW = 380f * UI.UIScale;
        float iconW = ImGui.CalcTextSize($"{AppIcons.SI_FolderEmpty}").X;
        // Column padding (12) + vertical scrollbar + left inset (4) + icon + gap (4) + chevron reserve (14) + right margin (10)
        float chrome = style.ScrollbarSize + iconW + 44f * UI.UIScale;

        float widest = 0f;
        int sampleLimit = Math.Min(entries.Length, 250);
        for (int i = 0; i < sampleLimit; i++) {
            var name = GetTreeDisplayName(entries[i]);
            float w = ImGui.CalcTextSize(name).X;
            if (w > widest) {
                widest = w;
                if (widest + chrome >= maxW) break;
            }
        }

        float width = Math.Clamp(widest + chrome, minW, maxW);
        _colWidthCache[key] = width;
        return width;
    }

    private void OpenFolderInNextColumn(int colIndex, string folderPath)
    {
        if (colIndex < _colChain.Count && string.Equals(_colChain[colIndex], folderPath, StringComparison.OrdinalIgnoreCase)) {
            return;
        }

        if (colIndex < _colChain.Count) {
            _colChain.RemoveRange(colIndex, _colChain.Count - colIndex);
        }
        _colChain.Add(folderPath);
        _colScrollStripRightFrames = 2;
    }

    private void SelectColumnItem(int colIndex, string[] entries, int rowIndex, bool ctrlDown, bool shiftDown, bool focusOnly = false)
    {
        if (rowIndex < 0 || rowIndex >= entries.Length) return;
        var path = entries[rowIndex];
        _colActiveIndex = colIndex;

        if (focusOnly) {
            _colFocusedPath = path;
            return;
        }

        if (shiftDown && _colAnchorPath != null) {
            int anchorIdx = Array.FindIndex(entries, e => string.Equals(e, _colAnchorPath, StringComparison.OrdinalIgnoreCase));
            if (anchorIdx >= 0) {
                if (!ctrlDown) {
                    _colSelectedPaths.Clear();
                }
                int start = Math.Min(anchorIdx, rowIndex);
                int end = Math.Max(anchorIdx, rowIndex);
                for (int i = start; i <= end; i++) {
                    _colSelectedPaths.Add(entries[i]);
                }
                _colFocusedPath = path;
                return;
            }
        }

        if (ctrlDown) {
            if (!_colSelectedPaths.Add(path)) {
                _colSelectedPaths.Remove(path);
            }
            _colFocusedPath = path;
            _colAnchorPath = path;
            return;
        }

        _colSelectedPaths.Clear();
        _colSelectedPaths.Add(path);
        _colFocusedPath = path;
        _colAnchorPath = path;
    }

    private void HandleColumnsKeyboardNavigation(ListFileWrapper baseList, int visibleRowsEstimate)
    {
        if (ImGui.GetIO().WantTextInput) return;
        if (!ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows)) return;
        if (ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopupId)) return;

        int maxCol = _colChain.Count;
        _colActiveIndex = Math.Clamp(_colActiveIndex, 0, maxCol);
        var activeEntries = GetColumnEntries(baseList, _colActiveIndex);

        bool shift = ImGui.IsKeyDown(ImGuiKey.ModShift);
        bool ctrl = ImGui.IsKeyDown(ImGuiKey.ModCtrl);

        if (ctrl && ImGui.IsKeyPressed(ImGuiKey.A)) {
            _colSelectedPaths.Clear();
            foreach (var entry in activeEntries) {
                _colSelectedPaths.Add(entry);
            }
            return;
        }

        if (ImGui.IsKeyPressed(ImGuiKey.Escape)) {
            _colSelectedPaths.Clear();
            _colFocusedPath = null;
            _colAnchorPath = null;
            return;
        }

        if (ctrl && ImGui.IsKeyPressed(ImGuiKey.Space) && _colFocusedPath != null) {
            if (!_colSelectedPaths.Add(_colFocusedPath)) {
                _colSelectedPaths.Remove(_colFocusedPath);
            }
            _colAnchorPath = _colFocusedPath;
            return;
        }

        int curIdx = _colFocusedPath != null
            ? Array.FindIndex(activeEntries, e => string.Equals(e, _colFocusedPath, StringComparison.OrdinalIgnoreCase))
            : -1;

        // Right: open focused folder in next column (if not already open) and focus its first item
        if (!shift && !ctrl && ImGui.IsKeyPressed(ImGuiKey.RightArrow)) {
            if (curIdx >= 0) {
                var focused = activeEntries[curIdx];
                if (IsTreeFolder(focused)) {
                    OpenFolderInNextColumn(_colActiveIndex, focused);
                    int nextCol = _colActiveIndex + 1;
                    var nextEntries = GetColumnEntries(baseList, nextCol);
                    if (nextEntries.Length > 0) {
                        SelectColumnItem(nextCol, nextEntries, 0, ctrlDown: false, shiftDown: false);
                        _colScrollToFocusedCol = nextCol;
                    } else {
                        _colActiveIndex = nextCol;
                        _colSelectedPaths.Clear();
                        _colFocusedPath = null;
                        _colAnchorPath = null;
                    }
                    _colEnsureActiveHorizVisible = true;
                }
            }
            return;
        }

        // Left: move focus back to parent folder in previous column without collapsing open columns
        if (!shift && !ctrl && ImGui.IsKeyPressed(ImGuiKey.LeftArrow)) {
            if (_colActiveIndex > 0) {
                int parentCol = _colActiveIndex - 1;
                if (parentCol < _colChain.Count) {
                    var parentPath = _colChain[parentCol];
                    var parentEntries = GetColumnEntries(baseList, parentCol);
                    int parentRowIdx = Array.FindIndex(parentEntries, e => string.Equals(e, parentPath, StringComparison.OrdinalIgnoreCase));
                    _colActiveIndex = parentCol;
                    if (parentRowIdx >= 0) {
                        SelectColumnItem(parentCol, parentEntries, parentRowIdx, ctrlDown: false, shiftDown: false);
                        _colScrollToFocusedCol = parentCol;
                    }
                    _colEnsureActiveHorizVisible = true;
                }
            }
            return;
        }

        if (activeEntries.Length == 0) return;

        int? nextIdx = null;
        if (ImGui.IsKeyPressed(ImGuiKey.DownArrow)) {
            nextIdx = curIdx < 0 ? 0 : Math.Min(curIdx + 1, activeEntries.Length - 1);
        } else if (ImGui.IsKeyPressed(ImGuiKey.UpArrow)) {
            nextIdx = curIdx < 0 ? activeEntries.Length - 1 : Math.Max(curIdx - 1, 0);
        } else if (ImGui.IsKeyPressed(ImGuiKey.Home)) {
            nextIdx = 0;
        } else if (ImGui.IsKeyPressed(ImGuiKey.End)) {
            nextIdx = activeEntries.Length - 1;
        } else if (ImGui.IsKeyPressed(ImGuiKey.PageDown)) {
            int step = Math.Max(1, visibleRowsEstimate - 1);
            nextIdx = curIdx < 0 ? 0 : Math.Min(curIdx + step, activeEntries.Length - 1);
        } else if (ImGui.IsKeyPressed(ImGuiKey.PageUp)) {
            int step = Math.Max(1, visibleRowsEstimate - 1);
            nextIdx = curIdx < 0 ? 0 : Math.Max(curIdx - step, 0);
        }

        if (nextIdx.HasValue) {
            bool focusOnly = ctrl && !shift;
            if (shift && _colAnchorPath == null && _colFocusedPath != null) {
                _colAnchorPath = _colFocusedPath;
            }
            SelectColumnItem(_colActiveIndex, activeEntries, nextIdx.Value, ctrlDown: false, shiftDown: shift, focusOnly: focusOnly);
            _colScrollToFocusedCol = _colActiveIndex;
            return;
        }

        if (curIdx >= 0 && (ImGui.IsKeyPressed(ImGuiKey.Enter) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter))) {
            HandleFileClick(baseList, activeEntries[curIdx]);
        }
    }

    private void ShowFileColumns(float remainingHeight)
    {
        var baseList = currentList!;
        if (isFilePreviewEnabled) {
            previewGenerator ??= new(contentWorkspace, EditorWindow.CurrentWindow?.GLContext!, PakFilePaths);
        }

        var style = ImGui.GetStyle();
        float rowHeight = MathF.Max(ImGui.GetTextLineHeight() + 2f * UI.UIScale, ImGui.GetFrameHeight() * 0.85f);
        float rowStep = rowHeight + style.ItemSpacing.Y;
        float scrollbarH = style.ScrollbarSize + 2f * UI.UIScale;
        float colInnerHeight = MathF.Max(40f, remainingHeight - scrollbarH);
        int visibleRowsEstimate = Math.Max(1, (int)(colInnerHeight / rowStep));

        HandleColumnsKeyboardNavigation(baseList, visibleRowsEstimate);

        int colCount = 1 + _colChain.Count;
        _colActiveIndex = Math.Clamp(_colActiveIndex, 0, colCount - 1);

        // Precompute alternating column background colors
        var baseBg = style.Colors[(int)ImGuiCol.ChildBg];
        if (baseBg.W <= 0.01f) {
            baseBg = style.Colors[(int)ImGuiCol.WindowBg];
        }
        var altRowBg = style.Colors[(int)ImGuiCol.TableRowBgAlt];
        float altAlpha = altRowBg.W > 0.01f ? altRowBg.W : 0.06f;
        float colStripeAlpha = Math.Clamp(altAlpha * 0.35f, 0.015f, 0.035f);
        var stripeBg = new Vector4(
            baseBg.X * (1f - colStripeAlpha) + altRowBg.X * colStripeAlpha,
            baseBg.Y * (1f - colStripeAlpha) + altRowBg.Y * colStripeAlpha,
            baseBg.Z * (1f - colStripeAlpha) + altRowBg.Z * colStripeAlpha,
            1f);

        uint inChainBg = ImGui.ColorConvertFloat4ToU32(new Vector4(Colors.IconActive.X, Colors.IconActive.Y, Colors.IconActive.Z, 0.20f));
        uint focusRingColor = ImGui.ColorConvertFloat4ToU32(Colors.IconActive);
        uint chevColor = ImGui.ColorConvertFloat4ToU32(style.Colors[(int)ImGuiCol.TextDisabled]);

        string? pendingOpenPath = null;
        (int ColIdx, string FolderPath)? pendingOpenColumn = null;

        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(0f, 0f));
        if (ImGui.BeginChild("MillerStrip"u8, new Vector2(0, remainingHeight), ImGuiChildFlags.None, ImGuiWindowFlags.HorizontalScrollbar)) {
            if (_colScrollStripRightFrames > 0) {
                ImGui.SetScrollX(ImGui.GetScrollMaxX());
                _colScrollStripRightFrames--;
                _colEnsureActiveHorizVisible = false;
            } else if (_colEnsureActiveHorizVisible) {
                float activeLeft = 0f;
                float activeW = 0f;
                for (int c = 0; c <= _colActiveIndex && c < colCount; c++) {
                    float w = GetAutoFitColumnWidth(GetColumnDir(c), GetColumnEntries(baseList, c));
                    if (c < _colActiveIndex) activeLeft += w;
                    else activeW = w;
                }
                float stripScrollX = ImGui.GetScrollX();
                float stripVisW = ImGui.GetWindowWidth();
                if (activeLeft < stripScrollX) {
                    ImGui.SetScrollX(activeLeft);
                } else if (activeLeft + activeW > stripScrollX + stripVisW) {
                    ImGui.SetScrollX(activeLeft + activeW - stripVisW);
                }
                _colEnsureActiveHorizVisible = false;
            }

            for (int colIdx = 0; colIdx < colCount; colIdx++) {
                if (colIdx > 0) {
                    ImGui.SameLine(0f, 0f);
                }

                var colDir = GetColumnDir(colIdx);
                var entries = GetColumnEntries(baseList, colIdx);
                if (colIdx == _colActiveIndex) {
                    _colActiveItemCount = entries.Length;
                }

                float colWidth = GetAutoFitColumnWidth(colDir, entries);
                string? activeChildInChain = colIdx < _colChain.Count ? _colChain[colIdx] : null;

                ImGui.PushID(colIdx);
                ImGui.PushStyleColor(ImGuiCol.ChildBg, (colIdx & 1) == 1 ? stripeBg : baseBg);
                ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(6f * UI.UIScale, 4f * UI.UIScale));

                if (ImGui.BeginChild($"##MillerCol_{colIdx}", new Vector2(colWidth, colInnerHeight), ImGuiChildFlags.Borders)) {
                    if (jumpToPageTop && colIdx == _colActiveIndex) {
                        ImGui.SetScrollY(0);
                        jumpToPageTop = false;
                    }

                    if (_colScrollToFocusedCol == colIdx && _colFocusedPath != null) {
                        int focusIdx = Array.FindIndex(entries, e => string.Equals(e, _colFocusedPath, StringComparison.OrdinalIgnoreCase));
                        if (focusIdx >= 0) {
                            float targetY = focusIdx * rowStep;
                            float scrollY = ImGui.GetScrollY();
                            float visH = MathF.Max(rowStep, ImGui.GetWindowHeight() - 8f * UI.UIScale);
                            if (targetY < scrollY) {
                                ImGui.SetScrollY(targetY);
                            } else if (targetY + rowStep > scrollY + visH) {
                                ImGui.SetScrollY(targetY + rowStep - visH);
                            }
                        }
                        _colScrollToFocusedCol = -1;
                    }

                    if (entries.Length == 0) {
                        ImGui.TextDisabled("Empty folder");
                    } else {
                        var drawList = ImGui.GetWindowDrawList();
                        int total = entries.Length;
                        float maxColScrollY = MathF.Max(0f, total * rowStep - MathF.Max(rowStep, ImGui.GetWindowHeight() - 8f * UI.UIScale));
                        float curColScrollY = ImGui.GetScrollY();
                        if (curColScrollY > maxColScrollY) {
                            curColScrollY = maxColScrollY;
                            ImGui.SetScrollY(maxColScrollY);
                        }
                        int startIdx = Math.Clamp((int)MathF.Floor(curColScrollY / rowStep) - 1, 0, total - 1);
                        int endIdx = Math.Min(total, startIdx + visibleRowsEstimate + 4);

                        if (startIdx > 0) {
                            ImGui.Dummy(new Vector2(0, MathF.Max(0, startIdx * rowStep - style.ItemSpacing.Y)));
                        }

                        float itemGap = 4f * UI.UIScale;
                        float chevronReserve = 14f * UI.UIScale;
                        var evenRowBgCol = style.Colors[(int)ImGuiCol.TableRowBg];
                        uint evenRowBgU32 = evenRowBgCol.W > 0.001f ? ImGui.ColorConvertFloat4ToU32(evenRowBgCol) : 0u;
                        uint oddRowBgU32 = ImGui.ColorConvertFloat4ToU32(altRowBg.W > 0.001f ? altRowBg : new Vector4(1f, 1f, 1f, 0.06f));

                        for (int rowIdx = startIdx; rowIdx < endIdx; rowIdx++) {
                            var file = entries[rowIdx];
                            bool isFolder = IsTreeFolder(file);
                            bool isSelected = _colSelectedPaths.Contains(file);
                            bool isFocused = colIdx == _colActiveIndex && string.Equals(_colFocusedPath, file, StringComparison.OrdinalIgnoreCase);
                            bool isInChain = activeChildInChain != null && string.Equals(activeChildInChain, file, StringComparison.OrdinalIgnoreCase);
                            bool isBookmarked = _bookmarks.User.IsBookmarked(Workspace.Config.Game.name, file);

                            ImGui.PushID(rowIdx);
                            Vector2 rowPos = ImGui.GetCursorScreenPos();
                            float availW = ImGui.GetContentRegionAvail().X;

                            uint rowBg = (rowIdx & 1) == 1 ? oddRowBgU32 : evenRowBgU32;
                            if (rowBg != 0u) {
                                drawList.AddRectFilled(rowPos, new Vector2(rowPos.X + availW, rowPos.Y + rowHeight), rowBg);
                            }

                            bool clicked = ImGui.Selectable("##colRow", isSelected, ImGuiSelectableFlags.AllowDoubleClick, new Vector2(availW, rowHeight));
                            bool doubleClicked = clicked && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);
                            Vector2 selMin = ImGui.GetItemRectMin();
                            Vector2 selMax = ImGui.GetItemRectMax();

                            if (isInChain) {
                                if (!isSelected) {
                                    drawList.AddRectFilled(selMin, selMax, inChainBg, 2f * UI.UIScale);
                                }
                                drawList.AddRectFilled(selMin, new Vector2(selMin.X + 2.5f * UI.UIScale, selMax.Y), focusRingColor);
                            }
                            if (isFocused) {
                                drawList.AddRect(selMin, selMax, focusRingColor, 2f * UI.UIScale, ImDrawFlags.None, 1f);
                            }

                            // Right-click selects item and opens context menu
                            if (ImGui.IsItemClicked(ImGuiMouseButton.Right) && !isSelected) {
                                SelectColumnItem(colIdx, entries, rowIdx, ctrlDown: false, shiftDown: false);
                            }
                            ShowFileContextMenu(file, isBookmarked, showSort: true);

                            // Hover preview tooltip (or full name tooltip when truncated)
                            if (ImGui.IsItemHovered()) {
                                bool shownPreview = false;
                                if (isFilePreviewEnabled && !isFolder) {
                                    var previewStatus = previewGenerator!.FetchPreview(file, out var previewTex, thumbnailDiscriminator);
                                    if (previewStatus == PreviewImageStatus.Ready) {
                                        ImGui.BeginTooltip();
                                        ImGui.TextUnformatted(GetTreeDisplayName(file));
                                        ImGui.Image(previewTex!.AsTextureRef(), new Vector2(256, 256));
                                        ImGui.EndTooltip();
                                        shownPreview = true;
                                    }
                                }
                                if (!shownPreview) {
                                    var leaf = GetTreeDisplayName(file);
                                    float textAvail = availW - (isFolder ? chevronReserve : 0f) - 26f * UI.UIScale;
                                    if (ImGui.CalcTextSize(leaf).X > textAvail) {
                                        ImGui.BeginTooltip();
                                        ImGui.TextUnformatted(leaf);
                                        var prettySize = GetFileSizeString(file);
                                        if (prettySize != null) {
                                            ImGui.PushStyleColor(ImGuiCol.Text, style.Colors[(int)ImGuiCol.TextDisabled]);
                                            ImGui.Text(prettySize);
                                            ImGui.PopStyleColor();
                                        }
                                        ImGui.EndTooltip();
                                    }
                                }
                            }

                            // Draw icon + leaf name clipped inside the row
                            float curX = rowPos.X + 4f * UI.UIScale;
                            float textY = rowPos.Y + (rowHeight - ImGui.GetTextLineHeight()) * 0.5f;
                            ImGui.SetCursorScreenPos(new Vector2(curX, textY));

                            if (isBookmarked) {
                                ImGui.PushStyleColor(ImGuiCol.Text, Colors.TextActive);
                            } else {
                                ImGui.PushStyleColor(ImGuiCol.Text, style.Colors[(int)ImGuiCol.Text]);
                            }

                            if (!isFolder) {
                                var (icon, col) = AppIcons.GetIcon(PathUtils.ParseFileFormat(file).format);
                                if (icon == '\0') {
                                    ImGui.Text($"{AppIcons.SI_File}");
                                } else if (icon == AppIcons.SI_FolderEmpty) {
                                    ImGui.TextColored(col, $"{AppIcons.SI_FolderLink}");
                                } else {
                                    ImGui.TextColored(col, $"{icon}");
                                }
                            } else if (isInChain) {
                                ImGui.TextColored(Colors.IconActive, $"{AppIcons.SI_FolderOpen}");
                            } else {
                                ImGui.Text($"{AppIcons.SI_FolderEmpty}");
                            }

                            if (includeBundleFiles && IsFileOrFolderInBundle(file)) {
                                ImGui.SameLine();
                                ImguiHelpers.DrawOverlayIcon($"{AppIcons.SI_Bundle}", 0.6f, 2f, 1.5f, ImGui.GetItemRectMin(), ImGui.GetItemRectMax(), Colors.IconOverlay, Colors.IconOverlayBackground);
                            }

                            ImGui.SameLine(0f, itemGap);
                            float clipMaxX = selMax.X - (isFolder ? chevronReserve + 4f * UI.UIScale : 4f * UI.UIScale);
                            ImGui.PushClipRect(selMin, new Vector2(clipMaxX, selMax.Y), true);
                            ImGui.TextUnformatted(GetTreeDisplayName(file));
                            ImGui.PopClipRect();
                            ImGui.PopStyleColor();

                            // Right-edge chevron indicator for folders
                            if (isFolder) {
                                var chevCenter = new Vector2(selMax.X - chevronReserve * 0.55f, (selMin.Y + selMax.Y) * 0.5f);
                                DrawTreeChevron(drawList, chevCenter, 3.2f * UI.UIScale, expanded: false, isInChain ? focusRingColor : chevColor);
                            }

                            // Advance cursor cleanly below the row for the next item
                            ImGui.SetCursorScreenPos(new Vector2(rowPos.X, rowPos.Y + rowHeight));
                            ImGui.Dummy(Vector2.Zero);

                            if (clicked) {
                                bool ctrl = ImGui.IsKeyDown(ImGuiKey.ModCtrl);
                                bool shift = ImGui.IsKeyDown(ImGuiKey.ModShift);
                                if (doubleClicked) {
                                    SelectColumnItem(colIdx, entries, rowIdx, ctrlDown: false, shiftDown: false);
                                    pendingOpenPath = file;
                                } else {
                                    SelectColumnItem(colIdx, entries, rowIdx, ctrlDown: ctrl, shiftDown: shift);
                                    if (!ctrl && !shift && isFolder) {
                                        pendingOpenColumn = (colIdx, file);
                                    }
                                }
                            }

                            ImGui.PopID();
                        }

                        if (endIdx < total) {
                            ImGui.Dummy(new Vector2(0, MathF.Max(0, (total - endIdx) * rowStep - style.ItemSpacing.Y)));
                        }
                    }

                    // Clicking empty space inside a column focuses that column without collapsing open columns
                    if (ImGui.IsWindowHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Left) && !ImGui.IsAnyItemHovered()) {
                        _colActiveIndex = colIdx;
                    }
                }
                ImGui.EndChild();
                ImGui.PopStyleVar();
                ImGui.PopStyleColor();
                ImGui.PopID();
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleVar();

        // Apply column/navigation mutations after rendering completes
        if (pendingOpenPath != null) {
            HandleFileClick(baseList, pendingOpenPath);
        } else if (pendingOpenColumn.HasValue) {
            OpenFolderInNextColumn(pendingOpenColumn.Value.ColIdx, pendingOpenColumn.Value.FolderPath);
        }
    }

    private void DrawColumnsFooter()
    {
        var activeDir = GetColumnDir(_colActiveIndex);
        ImGui.Text($"Column {_colActiveIndex + 1}/{1 + _colChain.Count}: {GetTreeDisplayName(activeDir)}");
        ImGui.SameLine();
        ImguiHelpers.VerticalSeparator();
        ImGui.SameLine();
        ImGui.Text($"Items: {_colActiveItemCount}");
        if (_colSelectedPaths.Count > 0) {
            ImGui.SameLine();
            ImguiHelpers.VerticalSeparator();
            ImGui.SameLine();
            ImGui.Text($"Selected: {_colSelectedPaths.Count}");
        }
        ImGui.SameLine();
        ImguiHelpers.AlignElementRight(ImGui.GetFrameHeight());
        if (ImGui.ArrowButton("##JumpToPageTop", ImGuiDir.Up) || ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows) && AppConfig.Instance.Key_PakBrowser_JumpToPageTop.Get().IsPressed()) {
            jumpToPageTop = true;
        }
        ImguiHelpers.Tooltip("Jump to page top");
    }
}
