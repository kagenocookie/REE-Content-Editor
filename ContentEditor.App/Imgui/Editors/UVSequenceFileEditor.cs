using ContentEditor.App.Graphics;
using ContentEditor.App.Windowing;
using ContentEditor.Core;
using ContentPatcher;
using ReeLib;
using ReeLib.Msg;
using ReeLib.Uvs;
using System.Numerics;
using System.Runtime.InteropServices;

namespace ContentEditor.App.ImguiHandling;

public sealed class UVSequenceFileEditor : FileEditor, IWorkspaceContainer, IDisposable
{
    public override string HandlerName => "UV Sequence Editor";
    public string Filename => Handle.Filepath;

    public UvsFile File => Handle.GetFile<UvsFile>();

    public ContentWorkspace Workspace { get; }

    private readonly Dictionary<string, Texture?> referencedTextures = new();

    private static bool _defaultTrimTextures = true;
    internal bool _allowAutoTrimTextures = _defaultTrimTextures;

    private string texFilter = "";

    public UVSequenceFileEditor(ContentWorkspace env, FileHandle file) : base(file)
    {
        Workspace = env;
        windowFlags = ImGuiWindowFlags.HorizontalScrollbar;
    }

    protected override void OnFileSaved()
    {
        if (_allowAutoTrimTextures) {
            File.TrimOrphanTextures();
        }
        Reset();
        base.OnFileSaved();
    }

    protected override void Reset()
    {
        base.Reset();
        selectedPattern = null;
    }

    private sealed class MessageNameComparer : Singleton<MessageNameComparer>, IComparer<MessageEntry>
    {
        public int Compare(MessageEntry? x, MessageEntry? y) => x == null || y == null ? 0 : x.Header.entryName.CompareTo(y.Header.entryName);
    }
    private sealed class MessageTextComparer(int langIndex) : IComparer<MessageEntry>
    {
        public int Compare(MessageEntry? x, MessageEntry? y) => x == null || y == null ? 0 : x.Strings[langIndex].CompareTo(y.Strings[langIndex]);

        public static readonly MessageTextComparer[] LanguageComparers = Enum.GetValues<Language>().Select(l => new MessageTextComparer((int)l)).ToArray();
    }

    private record struct IndexedItem(MessageEntry entry, int index);
    private bool shouldAnimate;
    private UvsPattern? selectedPattern;
    private SequenceBlock? selectedSequence;
    private int selectedSequenceIndex = 0;
    private int animationFrame;
    private float animationTime;
    private Vector4 animationColor = new Vector4(1, 1, 1, 1);
    private readonly int[] fpsOptions = new[] { 1, 12, 24, 30, 60 };
    private int selectedFpsIDX = 4;
    private float playbackFps => fpsOptions[selectedFpsIDX];
    private int? dragPatternIDX;
    private int? dragTargetIDX;
    private bool isDraggingPattern;

    [StructLayout(LayoutKind.Sequential)]
    private class SequencePatternArrangementHelper()
    {
        public int x = 1;
        public int y = 1;
        public Vector2 topLeftMargin;
        public Vector2 botRightMargin;
        public Vector2 padding;
        public bool autoRearrange;
        public bool columnMajor;

        public void Infer(SequenceBlock sequence)
        {
            if (sequence.patterns.Count == 0) return;

            x = 0;
            y = 0;
            topLeftMargin.X = 5;
            topLeftMargin.Y = 5;
            var lastX = -1f;
            var lastY = -1f;
            foreach (var p in sequence.patterns) {
                if (p.right > lastX) {x++; lastX = p.right; }
                if (p.bottom > lastY) {y++; lastY = p.bottom; }
                if (p.left < topLeftMargin.X) topLeftMargin.X = p.left;
                if (p.top < topLeftMargin.Y) topLeftMargin.Y = p.top;
            }
            botRightMargin.X = 1 - lastX;
            botRightMargin.Y = 1 - lastY;
        }

        public void Rearrange(SequenceBlock sequence)
        {
            var textureIndices = sequence.patterns.Select(p => p.textureIndex).Distinct().ToList();
            if (textureIndices.Count > 1) {
                Logger.Error("Can't auto re-arrange: sequence has multiple textures defined");
                return;
            }

            var listBefore = new List<UvsPattern>(sequence.patterns);
            var texIndex = textureIndices.Count == 0 ? 0 : textureIndices[0];
            sequence.patterns.Clear();
            var itemSize = new Vector2(1f / x, 1f / y);
            if (columnMajor) {
                for (int i = 0; i < x; ++i) {
                    for (int k = 0; k < y; ++k) {
                        sequence.patterns.Add(new UvsPattern() {
                            left = topLeftMargin.X + i * itemSize.X * (1f - botRightMargin.X - topLeftMargin.X) + padding.X * itemSize.X,
                            top = topLeftMargin.Y + k * itemSize.Y * (1f - botRightMargin.Y - topLeftMargin.Y) + padding.Y * itemSize.Y,
                            right = topLeftMargin.X + (i + 1) * itemSize.X * (1f - botRightMargin.X - topLeftMargin.X) - padding.X * itemSize.X,
                            bottom = topLeftMargin.Y + (k + 1) * itemSize.Y * (1f - botRightMargin.Y - topLeftMargin.Y) - padding.Y * itemSize.Y,
                            textureIndex = texIndex,
                        });
                    }
                }
            } else {
                for (int k = 0; k < y; ++k) {
                    for (int i = 0; i < x; ++i) {
                        sequence.patterns.Add(new UvsPattern() {
                            left = topLeftMargin.X + i * itemSize.X * (1f - botRightMargin.X - topLeftMargin.X) + padding.X * itemSize.X,
                            top = topLeftMargin.Y + k * itemSize.Y * (1f - botRightMargin.Y - topLeftMargin.Y) + padding.Y * itemSize.Y,
                            right = topLeftMargin.X + (i + 1) * itemSize.X * (1f - botRightMargin.X - topLeftMargin.X) - padding.X * itemSize.X,
                            bottom = topLeftMargin.Y + (k + 1) * itemSize.Y * (1f - botRightMargin.Y - topLeftMargin.Y) - padding.Y * itemSize.Y,
                            textureIndex = texIndex,
                        });
                    }
                }
            }
            var listAfter = new List<UvsPattern>(sequence.patterns);
            UndoRedo.RecordCallback(null, () => {
                sequence.patterns.Clear();
                sequence.patterns.AddRange(listAfter);
            }, () => {
                sequence.patterns.Clear();
                sequence.patterns.AddRange(listBefore);
            });
            sequence.patternCount = sequence.patterns.Count;
        }

        private static string[] RowColMajor = ["Row Major", "Column Major"];
        private static bool[] FalseTrue = [false, true];

        public void OnIMGUI(SequenceBlock sequence)
        {
            var changed = ImGui.DragInt2(UiText.Label("Count X/Y"), ref x, 0.025f, 1, 20);

            changed |= ImGui.DragFloat2(UiText.Label("Margin Top/Left"), ref topLeftMargin, 0.001f, 0, 1);
            changed |= ImGui.DragFloat2(UiText.Label("Margin Bottom/Right"), ref botRightMargin, 0.001f, 0, 1);
            changed |= ImGui.DragFloat2(UiText.Label("Item Padding"), ref padding, 0.001f, 0, 0.4999f);
            changed |= ImguiHelpers.InlineRadioGroup(RowColMajor, FalseTrue, ref columnMajor);
            ImguiHelpers.Tooltip("Order: RowMajor fills left-to-right then top-to-bottom. ColumnMajor fills top-to-bottom then left-to-right.");
            ImGui.Checkbox(UiText.Label("Automatically re-arrange"), ref autoRearrange);

            if (autoRearrange ? changed : ImguiHelpers.SameLine() && ImGui.Button(UiText.Label("Re-arrange"))) {
                Rearrange(sequence);
            }
            if (ImguiHelpers.SameLine() && ImGui.Button(UiText.Label("Reset"))) {
                Infer(sequence);
            }
        }
    }

    protected override void DrawFileContents()
    {
        ImGui.PushID(Filename);
        if (File.Sequences.Count == 0) {
            File.Read();
        }

        var workspace = context.GetWorkspace();
        var sequence = selectedSequenceIndex >= 0 && selectedSequenceIndex < File.Sequences.Count ? File.Sequences[selectedSequenceIndex] : null;
        this.selectedSequence = sequence;
        float minW = 350 * UI.UIScale;

        ImGui.Separator();
        ImGui.Spacing();
        ImGui.SetNextWindowSizeConstraints(new Vector2(minW, 0), new Vector2(minW * 3, float.MaxValue));
        ImGui.BeginChild("Sequence Tabs", new System.Numerics.Vector2(), ImGuiChildFlags.ResizeX | ImGuiChildFlags.Borders);
        if (sequence != null) {
            ShowTabs(sequence);
        }
        ImGui.EndChild();

        if (sequence != null && workspace != null) {
            ShowToolbar(sequence, workspace);
            ImGui.Spacing();
            ShowTimeline(sequence);
            if (selectedPattern != null) {
                ShowPreview(sequence);
                ImGui.SameLine();
                ShowSelectedPattern(selectedPattern, sequence);
            }
            ImGui.EndChild();
        }
        ImGui.PopID();
    }

    private void ShowTabs(SequenceBlock sequence)
    {
        var seqCtx = context.GetChildByTarget(sequence) ?? context.AddChild($"Sequence {selectedSequenceIndex}", sequence);

        ImGui.BeginTabBar($"Sequence");
        if (ImGui.BeginTabItem(UiText.Label("Overview"))) {
            ShowOverview(sequence);
            ImGuiT.SeparatorText("Grid Arrangement");
            ShowArrangement(sequence, seqCtx);
            ImGui.EndTabItem();
        }

        if (ImGui.BeginTabItem(UiText.LabelUtf8("Individual Patterns"))) {
            ImGui.PushStyleColor(ImGuiCol.Text, Colors.IconSecondary);
            if (ImGui.Button($"{AppIcons.SI_GenericAdd}")) {
                UndoRedo.RecordListAdd(context, sequence.patterns, new UvsPattern());
                sequence.patternCount = sequence.patterns.Count;
            }
            ImGui.PopStyleColor();
            ImguiHelpers.Tooltip("Add pattern");
            ImGui.Separator();

            int patId = 0;
            foreach (var pattern in sequence.patterns) {
                if (ImguiHelpers.TreeNodeSuffix(Lang.UVS.PatternLabel.Format(patId++), $"[{pattern}]")) {
                    ShowPatternEdit(pattern, sequence);
                    ImGui.TreePop();
                }
            }
            ImGui.EndTabItem();
        }

        if (ImGui.BeginTabItem("Textures"u8)) {
            if (ImGui.Checkbox("Trim unused textures on save"u8, ref _allowAutoTrimTextures)) {
                _defaultTrimTextures = _allowAutoTrimTextures;
            }
            ImGui.SetNextItemOpen(true, ImGuiCond.Always);
            var texCtx = context.GetChildByValue<List<TextureBlock>>();
            if (texCtx == null) {
                texCtx = context.AddChild("Textures", File.Textures);
                texCtx.AddDefaultHandler();
            }
            texCtx.ShowUI();

            ImGui.EndTabItem();
        }
        ImGui.EndTabBar();
    }

    private void ShowOverview(SequenceBlock sequence)
    {
        ImGui.Spacing();
        foreach (var texId in sequence.patterns.Select(p => p.textureIndex).Distinct()) {
            ImGui.PushID(texId);
            var texPath = File.Textures.ElementAtOrDefault(texId)?.path;
            var tex = GetOrLoadTexture(texPath);
            if (tex == null) {
                ImGui.TextColored(Colors.Warning, UiText.T("Could not find texture ") + texPath);
            } else {
                var maxwidth = ImGui.GetWindowSize().X - ImGui.GetCursorPosX() - 40;
                var scale = (maxwidth / tex.Width);
                var size = new System.Numerics.Vector2(maxwidth, scale * tex.Height);
                var imageStart = ImGui.GetCursorScreenPos();
                ImguiHelpers.BeginRect();
                ImGui.Image(tex.AsTextureRef(), size);
                ImguiHelpers.EndRect(0);
                var afterImagePos = ImGui.GetCursorPos();

                var drawlist = ImGui.GetWindowDrawList();
                for (int pi = 0; pi < sequence.patterns.Count; pi++) {
                    var pattern = sequence.patterns[pi];
                    if (pattern.textureIndex != texId) continue;

                    var (uv0, uv1) = pattern.GetBoundingPoints();
                    var isActiveFrame = pi == animationFrame;
                    var color = isActiveFrame ? Colors.IconActive : (ImguiHelpers.GetColor(ImGuiCol.Border) with { W = 0.3f });
                    drawlist.AddRect(imageStart + size * uv0, imageStart + size * uv1, color.ToArgb());
                    ImGui.SetCursorScreenPos(imageStart + size * uv0);

                    ImGui.BeginGroup();
                    var patSize = new System.Numerics.Vector2(tex.Width * scale * (uv1.X - uv0.X), tex.Height * scale * (uv1.Y - uv0.Y));
                    using var btncol = ImguiHelpers.OverrideStyleCol(ImGuiCol.Button, 0);
                    using var hovcol = ImguiHelpers.OverrideStyleCol(ImGuiCol.ButtonHovered, ImguiHelpers.GetColor(ImGuiCol.ButtonHovered) with { W = 0.25f });
                    if (ImGui.Button($"##{pi}", patSize)) {
                        selectedPattern = pattern;
                    }
                    ImGui.EndGroup();
                }

                ImGui.SetCursorPos(afterImagePos);
                ImGui.Dummy(Vector2.Zero);
            }
            ImGui.PopID();
        }
    }

    private static void ShowArrangement(SequenceBlock sequence, UIContext seqCtx)
    {
        var arrange = seqCtx.GetChildValue<SequencePatternArrangementHelper>();
        if (arrange == null) {
            arrange = new SequencePatternArrangementHelper();
            seqCtx.AddChild("Arrangement", arrange);
            arrange.Infer(sequence);
        }

        arrange.OnIMGUI(sequence);
    }

    private void ShowToolbar(SequenceBlock sequence, ContentWorkspace workspace)
    {
        ImGui.SameLine();
        ImGui.BeginChild("Sequence Editor", new Vector2(ImGui.GetContentRegionAvail().X, 0), ImGuiChildFlags.AutoResizeX | ImGuiChildFlags.Borders);
        var seqlist = Enumerable.Range(0, File.Sequences.Count).Select(n => $"  {n}  ").ToArray();
        if (ImguiHelpers.Tabs(seqlist, ref selectedSequenceIndex, true, "Sequences:")) {
            selectedPattern = null;
            shouldAnimate = false;
        }
        ImGui.SameLine();
        ImguiHelpers.VerticalSeparator();
        ImGui.SameLine();
        if (ImGui.Button($"{AppIcons.SI_GenericAdd}")) {
            selectedSequenceIndex = File.Sequences.Count;
            UndoRedo.RecordListAdd(context, File.Sequences, new SequenceBlock() { patterns = new List<UvsPattern>() { new UvsPattern() { bottom = 1, right = 1 } } });
            selectedPattern = null;
            Handle.Modified = true;
        }
        ImguiHelpers.Tooltip(UiText.Utf8("New Sequence"));
        ImguiHelpers.SameLine();
        ImGui.PushStyleColor(ImGuiCol.Text, Colors.IconTertiary);
        if (selectedSequence != null) {
            if (ImGui.Button($"{AppIcons.SI_GenericDelete2}")) {
                EditorWindow.CurrentWindow!.AddSubwindow(new ConfirmationDialog(
                    UiText.T("Deleting sequence"),
                    UiText.T("Are you sure you wish to delete the sequence ") + selectedSequenceIndex + "?",
                    context.GetWindow() ?? throw new Exception("Missing parent window"),
                    () => {
                        UndoRedo.RecordListRemove(context, File.Sequences, selectedSequence);
                        if (selectedSequenceIndex >= File.Sequences.Count) {
                            selectedSequenceIndex = 0;
                        }
                        selectedPattern = null;
                        context.ClearChildren();
                    }
                ));
            }
        }
        ImGui.PopStyleColor();
        ImguiHelpers.Tooltip(UiText.Utf8("Delete Sequence"));
        ImGui.SameLine();
        ImguiHelpers.VerticalSeparator();
        ImGui.SameLine();

        var texPath = sequence.patterns.Count == 0 ? null : File.Textures.ElementAtOrDefault(sequence.patterns[0].textureIndex)?.path;
        if (ImGui.Button($"{AppIcons.SI_WindowOpenNew}") && !string.IsNullOrEmpty(texPath)) {
            if (workspace.ResourceManager.TryResolveGameFile(texPath, out var texHandle)) {
                EditorWindow.CurrentWindow?.AddSubwindow(new TextureViewer(workspace, texHandle));
            }
        }
        ImguiHelpers.Tooltip(UiText.F($"Open Texture - {texPath}"));
    }

    private unsafe void ShowTimeline(SequenceBlock sequence)
    {
        ImGuiT.SeparatorText("Timeline");
        int frameCount = sequence.patternCount;
        if (frameCount > 0) {
            animationFrame = Math.Clamp(animationFrame, 0, frameCount - 1);
        } else {
            animationFrame = 0;
        }
        using (var _ = ImguiHelpers.Disabled(frameCount == 0)) {
            ImguiHelpers.ToggleButton($"{AppIcons.Play}", ref shouldAnimate, Colors.IconActive);
            if (ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows) && AppConfig.Instance.Key_UVS_Pause.Get().IsPressed()) {
                shouldAnimate = !shouldAnimate;
            }
            if (shouldAnimate && selectedPattern == null) {
                selectedPattern = sequence.patterns[0];
            }
            ImguiHelpers.Tooltip(UiText.Utf8("Animate"));
            ImGui.SameLine();
            if (ImGui.Button($"{AppIcons.Previous}") || ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows) && AppConfig.Instance.Key_UVS_PrevPattern.Get().IsPressed()) {
                animationFrame = (animationFrame - 1 + frameCount) % frameCount;
                shouldAnimate = false;
            }
            ImguiHelpers.Tooltip(UiText.Utf8("Previous pattern"));
            ImGui.SameLine();
            if (ImGui.Button($"{AppIcons.Next}") || ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows) && AppConfig.Instance.Key_UVS_NextPattern.Get().IsPressed()) {
                animationFrame = (animationFrame + 1) % frameCount;
                shouldAnimate = false;
            }
            ImguiHelpers.Tooltip(UiText.Utf8("Next pattern"));
            ImGui.SameLine();
            ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - 75 - ImGui.CalcTextSize(UiText.T("FPS")).X - ImGui.GetStyle().FramePadding.X * 3);
            if (ImGui.SliderInt("##Frame", ref animationFrame, 0, frameCount - 1)) {
                shouldAnimate = false;
            }
            if (ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows)) {
                if (AppConfig.Instance.Key_UVS_IncreaseSpeed.Get().IsPressed() && selectedFpsIDX < fpsOptions.Length - 1) {
                    selectedFpsIDX++;
                }
                if (AppConfig.Instance.Key_UVS_DecreaseSpeed.Get().IsPressed() && selectedFpsIDX > 0) {
                    selectedFpsIDX--;
                }
            }
            ImGui.SameLine();
            ImGui.SetNextItemWidth(75f);
            if (ImGui.BeginCombo(UiText.Label("FPS"), fpsOptions[selectedFpsIDX].ToString())) {
                for (int i = 0; i < fpsOptions.Length; i++) {
                    bool isSelected = i == selectedFpsIDX;
                    if (ImGui.Selectable(fpsOptions[i].ToString(), isSelected)) {
                        selectedFpsIDX = i;
                        animationFrame = 0;
                    }
                }
                ImGui.EndCombo();
            }
        }
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        for (int i = 0; i < sequence.patterns.Count; i++) {
            var pattern = sequence.patterns[i];
            float patternW = 30;
            var texPath = File.Textures.ElementAtOrDefault(pattern.textureIndex)?.path;
            var tex = GetOrLoadTexture(texPath);

            ImGui.PushID(i);
            if (i > 0) {
                if (ImGui.GetItemRectMax().X + ImGui.GetStyle().ItemSpacing.X + patternW < ImGui.GetWindowPos().X + ImGui.GetContentRegionAvail().X) {
                    ImGui.SameLine();
                }
            }

            var size = new Vector2(patternW, patternW);
            var cursor = ImGui.GetCursorScreenPos();
            var drawList = ImGui.GetWindowDrawList();

            if (tex != null) {
                var (uv0, uv1) = pattern.GetBoundingPoints();
                ImGui.Image(tex.AsTextureRef(), size, uv0, uv1);
            } else {
                drawList.AddRectFilled(cursor, cursor + size, ImGui.ColorConvertFloat4ToU32(Colors.Error));
            }

            ImGui.SetCursorScreenPos(cursor);
            ImGui.InvisibleButton("##timelinePattern", size);

            if (ImGui.IsItemClicked() && !ImGui.IsMouseDragging(ImGuiMouseButton.Left)) {
                animationFrame = i;
                selectedPattern = pattern;
                shouldAnimate = false;
            }
            if (ImGui.BeginDragDropSource(ImGuiDragDropFlags.PayloadNoCrossContext | ImGuiDragDropFlags.PayloadNoCrossProcess | ImGuiDragDropFlags.SourceNoPreviewTooltip)) {
                if (!isDraggingPattern) {
                    dragPatternIDX = i;
                    dragTargetIDX = i;
                    isDraggingPattern = true;
                }
                ImGui.SetDragDropPayload("PATTERN"u8, null, 0);
                ImGui.BeginTooltip();
                ImGuiT.TextFormatted($"Pattern {dragPatternIDX}");
                ImGui.EndTooltip();
                ImGui.EndDragDropSource();
            }

            bool isLast = i == sequence.patterns.Count - 1;
            if (isDraggingPattern && dragPatternIDX.HasValue && ImGui.BeginDragDropTarget()) {
                if (isLast && ImGui.IsMouseHoveringRect(cursor, cursor + size)) {
                    dragTargetIDX = sequence.patterns.Count;
                } else {
                    dragTargetIDX = i;
                }

                ImGui.EndDragDropTarget();
            }

            bool isActive = i == animationFrame;
            var borderColor = isActive ? Colors.IconActive : ImguiHelpers.GetColor(ImGuiCol.Border);
            drawList.AddRect(cursor, cursor + size, borderColor.ToArgb(), 0f, 0, isActive ? 2f : 1f);
            if (isDraggingPattern && (dragTargetIDX == i || (isLast && dragTargetIDX == sequence.patterns.Count))) {
                float lineX = (dragTargetIDX == sequence.patterns.Count) ? cursor.X + size.X + 2 : cursor.X - 2;
                drawList.AddLine(new Vector2(lineX, cursor.Y), new Vector2(lineX, cursor.Y + size.Y), Colors.IconActive.ToArgb(), 2f);
            }
            ImGui.PopID();
        }

        if (isDraggingPattern && !ImGui.IsMouseDown(ImGuiMouseButton.Left)) {
            if (dragPatternIDX.HasValue && dragTargetIDX.HasValue) {
                ReorderTimelinePattern(sequence, dragPatternIDX.Value, dragTargetIDX.Value);
            }

            dragPatternIDX = null;
            dragTargetIDX = null;
            isDraggingPattern = false;
        }
    }

    private void ShowPreview(SequenceBlock sequence)
    {
        ImGui.Spacing();
        ImGui.SetNextWindowSizeConstraints(new Vector2(ImGui.GetContentRegionAvail().X / 2, ImGui.GetContentRegionAvail().Y), new Vector2(ImGui.GetContentRegionAvail().X / 2, ImGui.GetContentRegionAvail().Y));
        ImGui.BeginChild("PatternPreview");
        ImGuiT.SeparatorText("Preview");
        if (sequence.patterns.Count > 0) {
            var pattern = sequence.patterns[animationFrame];
            var texPath = File.Textures.ElementAtOrDefault(pattern.textureIndex)?.path;
            var tex = GetOrLoadTexture(texPath);
            var (uv0, uv1) = pattern.GetBoundingPoints();
            var size = tex != null ? new Vector2(tex.Width, tex.Height) * (uv1 - uv0) : new Vector2();
            AnimationSequence(sequence, size, ref animationFrame, ref animationTime, ref animationColor, shouldAnimate, playbackFps);
        }
        ImGui.EndChild();
    }

    private void ShowSelectedPattern(UvsPattern pattern, SequenceBlock sequence)
    {
        ImGui.BeginChild("PatternSelect");
        ImGuiT.SeparatorText("Selected Pattern");
        ImGui.Text(pattern.ToString());
        ShowPatternEdit(pattern, sequence);
        ImGui.EndChild();
    }

    private void AnimationSequence(SequenceBlock sequence, Vector2 size, ref int frame, ref float time, ref Vector4 color, bool animate, float fps)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(fps, 1);
        if (animate) {
            time += Time.Delta;
            if (time > 1 / fps) {
                time -= 1 / fps;
                frame++;
            }

            if (frame >= sequence.patternCount) {
                frame = 0;
            }
        }

        var pattern = sequence.patterns[frame];
        var texPath = File.Textures.ElementAtOrDefault(pattern.textureIndex)?.path;
        if (string.IsNullOrEmpty(texPath)) return;

        var tex = GetOrLoadTexture(texPath);
        if (tex != null) {
            var (uv0, uv1) = pattern.GetBoundingPoints();
            ImGui.Image(tex.AsTextureRef(), size, uv0, uv1);
        }
    }

    private void ShowPatternEdit(UvsPattern pattern, SequenceBlock sequence)
    {
        var texObject = File.Textures.ElementAtOrDefault(pattern.textureIndex);
        var texPath = texObject?.path ?? "";
        var texPaths = File.Textures.Select(t => t.path).ToArray();
        if (ImguiHelpers.FilterableCombo("Texture"u8, texPaths, texPaths, ref texPath, ref texFilter)) {
            var newIndex = Math.Max(0, File.Textures.FindIndex(t => t.path == texPath));
            UndoRedo.RecordCallbackSetter(context, pattern, pattern.textureIndex, newIndex, (p, v) => p.textureIndex = v);
            Handle.Modified = true;
        }
        if (texObject == null || texPath == null) {
            ImGui.TextColored(Colors.Error, "Texture is missing");
            return;
        }
        var sequenceHasOtherTextures = sequence.patterns.Any(p => p.textureIndex != pattern.textureIndex);
        if (sequenceHasOtherTextures) {
            if (ImGui.Button("Copy texture to other patterns in sequence")) {
                var prev = sequence.patterns.ToDictionary(kv => kv, kv => kv.textureIndex);
                var newIndex = pattern.textureIndex;
                UndoRedo.RecordCallback(context, () => {
                    foreach (var (p, i) in prev) {
                        p.textureIndex = newIndex;
                    }
                }, () => {
                    foreach (var (p, i) in prev) {
                        p.textureIndex = i;
                    }
                });
            }
        }

        ImGui.Spacing();

        var tex = GetOrLoadTexture(texPath);
        if (tex == null) {
            ImGuiT.TextColored(Colors.Danger, "Could not find texture");
        } else {
            var backup = (pattern.left, pattern.right);
            if (ImGui.DragFloatRange2(UiText.Label("Left Right"), ref pattern.left, ref pattern.right, 0.01f, 0, 1)) {
                UndoRedo.RecordCallbackSetter(context, pattern, backup, (pattern.left, pattern.right), static (p, vals) => (p.left, p.right) = vals, $"Pattern {pattern.GetHashCode()} LR");
                Handle.Modified = true;
            }
            backup = (pattern.top, pattern.bottom);
            if (ImGui.DragFloatRange2(UiText.Label("Top Bottom"), ref pattern.top, ref pattern.bottom, 0.01f, 0, 1)) {
                UndoRedo.RecordCallbackSetter(context, pattern, backup, (pattern.top, pattern.bottom), static (p, vals) => (p.top, p.bottom) = vals, $"Pattern {pattern.GetHashCode()} TB");
                Handle.Modified = true;
            }
            float drag = 0;
            if (ImGui.DragFloat(UiText.Label("Move X"), ref drag, 0.001f)) {
                var span = pattern.right - pattern.left;
                backup = (pattern.left, pattern.right);
                pattern.left = Math.Min(1 - span, Math.Clamp(pattern.left + drag, 0, 1));
                pattern.right = Math.Max(span, Math.Clamp(pattern.right + drag, 0, 1));
                UndoRedo.RecordCallbackSetter(context, pattern, backup, (pattern.left, pattern.right), static (p, vals) => (p.left, p.right) = vals, $"Pattern {pattern.GetHashCode()} X");
                Handle.Modified = true;
            }
            drag = 0;
            if (ImGui.DragFloat(UiText.Label("Move Y"), ref drag, 0.001f)) {
                var span = pattern.bottom - pattern.top;
                backup = (pattern.top, pattern.bottom);
                pattern.top = Math.Min(1 - span, Math.Clamp(pattern.top + drag, 0, 1));
                pattern.bottom = Math.Max(span, Math.Clamp(pattern.bottom + drag, 0, 1));
                UndoRedo.RecordCallbackSetter(context, pattern, backup, (pattern.top, pattern.bottom), static (p, vals) => (p.top, p.bottom) = vals, $"Pattern {pattern.GetHashCode()} Y");
                Handle.Modified = true;
            }
            ImguiHelpers.BeginRect();
            var (uv0, uv1) = pattern.GetBoundingPoints();
            ImGui.Image(
                tex.AsTextureRef(),
                new System.Numerics.Vector2(tex.Width * (uv1.X - uv0.X), tex.Height * (uv1.Y - uv0.Y)),
                uv0,
                uv1
            );
            ImguiHelpers.EndRect(0);
        }
    }

    private Texture? GetOrLoadTexture(string? path)
    {
        if (string.IsNullOrEmpty(path)) return null;

        if (referencedTextures.TryGetValue(path, out var tex)) {
            return tex;
        }

        var workspace = context.GetWorkspace();
        if (workspace == null) {
            return referencedTextures[path] = null;
        }
        if (workspace.ResourceManager.TryResolveGameFile(path, out var resolvedFile) && resolvedFile.Format.format == KnownFileFormats.Texture) {
            var texture = new Texture().LoadFromTex(resolvedFile.GetFile<TexFile>());
            referencedTextures[path] = texture;
            return texture;
        }

        return referencedTextures[path] = null;
    }

    private void ReorderTimelinePattern(SequenceBlock sequence, int from, int to)
    {
        var item = sequence.patterns[from];
        sequence.patterns.RemoveAt(from);

        if (to > from) to--;

        sequence.patterns.Insert(to, item);
        sequence.patternCount = sequence.patterns.Count;
        Handle.Modified = true;
    }
    protected override void Dispose(bool disposing)
    {
        foreach (var tex in referencedTextures.Values) {
            tex?.Dispose();
        }
        referencedTextures.Clear();
        base.Dispose(disposing);
    }
}

[ObjectImguiHandler(typeof(TextureBlock))]
public class TextureBlockUIHandle : IObjectUIHandler
{
    public void OnIMGUI(UIContext context)
    {
        var t = context.Get<TextureBlock>();
        if (context.children.Count == 0) {
            context.AddChild("Texture Path", t, new ResourcePathPicker(context.GetWorkspace(), KnownFileFormats.Texture), x => x!.path, (x, v) => x.path = v ?? "");
        }

        context.ShowChildrenUI();
        var editor = context.GetEditor<UVSequenceFileEditor>();
        if (editor != null && editor._allowAutoTrimTextures) {
            var uvs = editor.File;
            var index = uvs.Textures.IndexOf(t);
            var sequences = uvs.Sequences;
            var isInUse = sequences.Any(s => s.patterns.Any(p => p.textureIndex == index));
            if (!isInUse) {
                ImGui.Indent();
                ImGui.TextColored(Colors.Warning, "This texture is currently not used by any pattern. It will be deleted when you save the file."u8);
                ImGui.Unindent();
            }
        }
    }
}
