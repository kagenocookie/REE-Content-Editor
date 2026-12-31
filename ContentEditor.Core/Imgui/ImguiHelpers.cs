using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace ContentEditor.Core;

public static class ImguiHelpers
{
    private const int MarginX = 4;

    public const string DragDrop_File = "EXT_FILE";
    public const string DragDrop_Text = "EXT_TEXT";

    public static bool TreeNodeSuffix(ReadOnlySpan<byte> label, string suffix, Vector4 color = default)
    {
        var suffixLen = Encoding.UTF8.GetByteCount(suffix) + 1;
        Span<byte> suffixBytes = stackalloc byte[suffixLen];
        Encoding.UTF8.GetBytes(suffix, suffixBytes);
        suffixBytes[^1] = 0;
        return TreeNodeSuffix(label, suffixBytes, color);
    }

    public static bool TreeNodeSuffix(ReadOnlySpan<byte> label, ReadOnlySpan<byte> suffix, Vector4 color = default)
    {
        ImGui.BeginGroup();
        var show = ImGui.TreeNode(label);
        ImGui.SameLine();
        if (color.W == 0) {
            ImGui.TextColored(Colors.Faded, suffix);
        } else {
            ImGui.TextColored(color, suffix);
        }
        ImGui.EndGroup();
        // hack: doing BeginGroup means the indent doesn't apply, but we need the group if we want to have a context menu trigger on both node and suffix
        // doing a manual indent fixes that
        if (show) ImGui.Indent(ImGui.GetStyle().IndentSpacing);
        return show;
    }

    public static void TextSuffix(ReadOnlySpan<byte> label, ReadOnlySpan<byte> suffix, Vector4 color = default)
    {
        ImGui.Text(label);
        ImGui.SameLine();
        if (color.W == 0) {
            ImGui.TextColored(Colors.Faded, suffix);
        } else {
            ImGui.TextColored(color, suffix);
        }
    }

    public static bool CSharpEnumCombo<TEnum>(string label, ref TEnum selected, int height = -1) where TEnum : struct, Enum
    {
        var values = Enum.GetValues<TEnum>();
        var labels = Enum.GetNames<TEnum>();
        var selectedIndex = Array.IndexOf(values, selected);
        if (ImGui.Combo(label, ref selectedIndex, labels.Select(UiText.T).ToArray(), labels.Length, height)) {
            selected = values[selectedIndex];
            return true;
        }
        return false;
    }
    public static bool FilterableCSharpEnumCombo<TEnum>(ReadOnlySpan<byte> label, ref TEnum selected, ref string filter) where TEnum : struct, Enum
    {
        var values = Enum.GetValues<TEnum>();
        var labels = Enum.GetNames<TEnum>();
        if (FilterableCombo(label, labels, values, ref selected, ref filter)) {
            return true;
        }
        return false;
    }
    public static bool FilterableCSharpEnumComboTranslated<TEnum>(ReadOnlySpan<byte> label, ref TEnum selected, ref string filter, TranslatedEnum<TEnum> strs) where TEnum : struct, Enum
    {
        var values = strs.Values;
        var labels = strs.NameStrings;
        if (FilterableCombo(label, labels, values, ref selected, ref filter)) {
            return true;
        }
        return false;
    }
    public static bool EnumCombo<TEnumSource>(string label, TEnumSource enumDescriptor, ref object? selected)
        where TEnumSource : IEnumDataSource
    {
        var labels = enumDescriptor.GetLabels();
        var values = enumDescriptor.GetValues();
        // could be optimized with a dictionary lookup instead of array index - but we can add that later
        var selectedIndex = Array.IndexOf(values, selected);
        if (ImGui.Combo(label, ref selectedIndex, labels.Select(UiText.T).ToArray(), labels.Length)) {
            selected = values[selectedIndex];
            return true;
        }
        return false;
    }

    public static bool InlineRadioGroup<TValue>(string[] labels, TValue[] values, ref TValue selected) where TValue : IEquatable<TValue>
    {
        var changed = false;
        for (int i = 0; i < labels.Length; ++i) {
            if (i != 0) ImGui.SameLine();
            if (ImGui.RadioButton(UiText.Label(labels[i]), values[i].Equals(selected))) {
                changed = true;
                selected = values[i];
            }
        }
        return changed;
    }

    public static bool ValueCombo<TValue>(string label, string[] labels, TValue[] values, [AllowNull] ref TValue selected, int height = -1)
    {
        var selectedIndex = Array.IndexOf(values, selected);
        if (ImGui.Combo(label, ref selectedIndex, labels.Select(UiText.T).ToArray(), labels.Length, height)) {
            selected = values[selectedIndex];
            return true;
        }
        return false;
    }

    public static bool FilterableEnumCombo<TEnumSource>(ReadOnlySpan<byte> label, TEnumSource enumDescriptor, ref object? selected, ref string filter)
        where TEnumSource : IEnumDataSource
    {
        var labels = enumDescriptor.GetLabels();
        var values = enumDescriptor.GetValues();
        return FilterableCombo(label, labels, values, ref selected, ref filter);
    }

    public static bool FilterableEntityCombo<TEntityBaseType>(ReadOnlySpan<byte> label, IEnumerable<KeyValuePair<long, TEntityBaseType>> entities, ref long selected, ref string filter)
        where TEntityBaseType : Entity
    {
        var labels = entities.Select(kv => kv.Value.Label).ToArray();
        var values = entities.Select(kv => kv.Key).ToArray();
        return FilterableCombo(label, labels, values, ref selected, ref filter);
    }

    private static int BoxedIndexOf<T>(this ReadOnlySpan<T> span, T value)
    {
        int i = 0;
        foreach (var item in span) {
            if (item == null && value == null || item?.Equals(value) == true) return i;
            i++;
        }
        return -1;
    }

    public static bool FilterableCombo<TValue>(ReadOnlySpan<byte> label, string[] labels, ReadOnlySpan<TValue> values, ref TValue? selected, ref string filter)
    {
        var selectedIndex = values!.BoxedIndexOf(selected);
        if (!ImGui.BeginCombo(label, selectedIndex == -1 ? selected?.ToString() ?? "" : UiText.T(labels[selectedIndex]), ImGuiComboFlags.HeightLarge)) {
            return false;
        }

        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
        if (ImGui.IsWindowAppearing()) ImGui.SetKeyboardFocusHere();
        ImGui.InputTextWithHint("##filter"u8, UiText.Utf8("Filter..."), ref filter, 48);
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        ImGui.SetNextWindowSizeConstraints(new Vector2(0, 0), new Vector2(float.MaxValue, 400));
        ImGui.BeginChild("##contents"u8, new Vector2(0, 0), ImGuiChildFlags.AutoResizeY);
        var count = labels.Length;
        var changed = false;
        for (int i = 0; i < count; ++i) {
            var text = string.IsNullOrEmpty(labels[i]) ? "<empty>##" + i : labels[i];
            if (!string.IsNullOrEmpty(filter) && !text.Contains(filter, StringComparison.InvariantCultureIgnoreCase) && !UiText.T(text).Contains(filter, StringComparison.InvariantCultureIgnoreCase)) continue;
            ImGui.PushID(i);

            var isSelected = selected != null && selected.Equals(values[i]);
            if (ImGui.Selectable(UiText.Label(text), isSelected)) {
                selected = values[i];
                changed = true;
                ImGui.CloseCurrentPopup();
            }
            if (isSelected && ImGui.IsWindowAppearing()) {
                ImGui.SetScrollHereY();
            }
            ImGui.PopID();
        }

        ImGui.EndChild();

        ImGui.EndCombo();
        return changed;
    }

    public static bool Tabs(string[] tabs, ref int selectedTabIndex, bool inline = false, string? header = null)
    {
        var changed = false;
        if (!inline) {
            ImGui.Spacing();
            ImGui.Indent(16);
        }
        var startX = ImGui.GetCursorPosX();
        var endX = ImGui.GetWindowSize().X;
        var totalPadding = startX * 2;
        var w_total = endX - totalPadding;
        BeginRect();
        if (header != null) {
            ImGui.Text(header);
            if (inline) ImGui.SameLine();
        }
        var tabMargin = ImGui.GetStyle().FramePadding.X * 4;
        var x = 0f;
        for (int i = 0; i < tabs.Length; ++i) {
            var tab = UiText.T(tabs[i]);
            var tabWidth = ImGui.CalcTextSize(tab).X + tabMargin;
            if (i > 0) {
                if (x + tabWidth >= w_total) {
                    x = 0;
                } else {
                    ImGui.SameLine();
                }
            }
            x += tabWidth;

            if (i == selectedTabIndex) {
                ImGui.PushStyleColor(ImGuiCol.Text, Colors.TextActive);
                ImGui.Text(tab);
                ImGui.PopStyleColor();
            } else {
                if (ImGui.Button(tab)) {
                    selectedTabIndex = i;
                    changed = true;
                }
            }
        }
        EndRect(4);
        if (!inline) {
            ImGui.Unindent(16);
            ImGui.Spacing();
        }
        return changed;
    }

    public static void BeginRect()
    {
        ImGui.BeginGroup();
    }
    public static void EndRect(float additionalSize = -1)
    {
        if (additionalSize == -1) additionalSize = ImGui.GetStyle().FrameRounding;
        ImGui.EndGroup();
        var min = ImGui.GetItemRectMin() - new Vector2(additionalSize);
        var max = ImGui.GetItemRectMax() + new Vector2(additionalSize);

        ImGui.GetWindowDrawList().AddRect(min, max, ImGui.GetColorU32(ImGuiCol.Border), ImGui.GetStyle().FrameRounding, ImDrawFlags.RoundCornersAll, 1.0f);
    }

    public static bool BeginWindow(WindowData data, string? name = null, ImGuiWindowFlags flags = ImGuiWindowFlags.None)
    {
        ImGui.SetNextWindowSize(data.Size, ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowPos(data.Position, ImGuiCond.FirstUseEver);
        if (data.Context?.Changed == true && !data.Context.DisableUndo) {
            flags |= ImGuiWindowFlags.UnsavedDocument;
        }
        var open = true;
        ImGui.Begin(UiText.Label(name ?? data.Name ?? $"{data.Handler}##{data.ID}"), ref open, flags);
        if (data.Context != null) {
            data.Context.StateBool = ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows|ImGuiFocusedFlags.NoPopupHierarchy);
        }
        data.Size = ImGui.GetWindowSize();
        data.Position = ImGui.GetWindowPos();
        if (!open) {
            ImGui.End();
            return false;
        }
        return true;
    }

    public static unsafe bool InputScalar<TVal>(string label, ImGuiDataType type, ref TVal value) where TVal : unmanaged, INumber<TVal>
    {
        var num = value;
        if (ImGui.DragScalar(label, type, &num)) {
            value = num;
            return true;
        }
        return false;
    }

    public static void ScrollItemIntoView(float extraPadding = 4)
    {
        if (!ImGui.IsItemVisible()) {
            var itemY = ImGui.GetItemRectSize().Y + ImGui.GetStyle().FramePadding.Y * 2 + extraPadding;
            var scrollY = ImGui.GetScrollY();
            var curY = ImGui.GetCursorPosY() - itemY;
            if (curY < scrollY) {
                ImGui.SetScrollHereY(0);
            } else {
                ImGui.SetScrollHereY(1);
            }
        }
    }

    public static void TextCentered(string text, float fullSize = -1)
    {
        text = UiText.T(text);
        if (fullSize <= 0) {
            fullSize = ImGui.GetContentRegionAvail().X;
        }
        var w = ImGui.CalcTextSize(text).X;
        ImGui.Indent(fullSize / 2 - w / 2);
        ImGui.Text(text);
        ImGui.Unindent(fullSize / 2 - w / 2);
    }

    public static bool TextMultilineAutoResize(string label, ref string text, float width, float maxHeight, float fontsize, uint maxLen = 2048, ImGuiInputTextFlags flags = ImGuiInputTextFlags.AllowTabInput)
    {
        var lineCount = text.Count(s => s == '\n') + 1;
        var requiredHeight = lineCount * fontsize + ImGui.GetStyle().FramePadding.Y * 2;
        if (ImGui.InputTextMultiline(label, ref text, maxLen, new System.Numerics.Vector2(width, Math.Min(requiredHeight, maxHeight)), flags)) {
            return true;
        }
        return false;
    }

    public static void TextColoredWrapped(Vector4 color, ReadOnlySpan<byte> text)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        ImGui.TextWrapped(text);
        ImGui.PopStyleColor();
    }
    public static void TextColoredWrapped(Vector4 color, string text)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        ImGui.TextWrapped(UiText.T(text));
        ImGui.PopStyleColor();
    }

    public static DisposableColorOverride OverrideStyleCol(ImGuiCol style, uint color)
    {
        ImGui.PushStyleColor(style, color);
        return new DisposableColorOverride();
    }
    public static DisposableColorOverride OverrideStyleCol(ImGuiCol style, Vector4 color)
    {
        ImGui.PushStyleColor(style, color);
        return new DisposableColorOverride();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static DisposableDisableOverride Disabled(bool disabled)
    {
        return new DisposableDisableOverride(disabled);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector4 GetColor(ImGuiCol style)
    {
        return ImGui.GetStyle().Colors[(int)style];
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint GetColorU32(ImGuiCol style)
    {
        return ImGui.ColorConvertFloat4ToU32(ImGui.GetStyle().Colors[(int)style]);
    }

    public struct DisposableStyleOverride() : IDisposable
    {
        public void Dispose() => ImGui.PopStyleVar();
    }
    public struct DisposableColorOverride() : IDisposable
    {
        public void Dispose() => ImGui.PopStyleColor();
    }
    public struct DisposableDisableOverride : IDisposable
    {
        private readonly bool disabled;

        public DisposableDisableOverride(bool disabled)
        {
            this.disabled = disabled;
            if (disabled) ImGui.BeginDisabled();
        }

        public void Dispose()
        {
            if (disabled) ImGui.EndDisabled();
        }
    }

    public static DisposableImguiID ScopedID(int id)
    {
        ImGui.PushID(id);
        return new DisposableImguiID();
    }

    public static DisposableImguiID ScopedID(ReadOnlySpan<byte> id)
    {
        ImGui.PushID(id);
        return new DisposableImguiID();
    }

    public static DisposableIndent ScopedIndent(float indent)
    {
        ImGui.Indent(indent);
        return new DisposableIndent(indent);
    }

    public static DisposableInlinePrefix InlinePrefix()
    {
        return new DisposableInlinePrefix();
    }

    public struct DisposableImguiID : IDisposable
    {
        public void Dispose()
        {
            ImGui.PopID();
        }
    }

    public struct DisposableIndent : IDisposable
    {
        private float indent;

        public DisposableIndent(float indent)
        {
            this.indent = indent;
        }

        public void Dispose()
        {
            ImGui.Unindent(indent);
        }
    }

    public struct DisposableInlinePrefix : IDisposable
    {
        private float startX;
        private float width;
        public DisposableInlinePrefix()
        {
            startX = ImGui.GetCursorPosX();
            width = ImGui.CalcItemWidth();
        }
        public void Dispose()
        {
            ImGui.SameLine();
            var endX = ImGui.GetCursorPosX();
            ImGui.SetNextItemWidth(width - (endX - startX));
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool SameLine()
    {
        ImGui.SameLine();
        return true;
    }

    public static string ElideFilepathString(string str, float maxWidth)
    {
        var size = ImGui.CalcTextSize(str).X;
        if (size < maxWidth) return str;

        string extension;
        var lastslash = str.LastIndexOf('/') + 1;
        var firstdot = str.IndexOf('.', lastslash);
        if (firstdot == -1) {
            extension = "";
        } else {
            var seconddot = str.IndexOf('.', firstdot + 1);
            if (seconddot == -1) {
                extension = string.Concat("..", str.AsSpan(firstdot));
            } else {
                extension = string.Concat("..", str.AsSpan()[firstdot..seconddot]);
            }
        }

        var extlen = ImGui.CalcTextSize(extension).X;

        var newstr = str;
        // approximate but good enough
        var shortenLen = (int)((maxWidth - extlen) / size * str.Length);
        if (shortenLen < 5) shortenLen = 5;
        var shortened = str.Substring(0, shortenLen);
        return shortened + extension;
    }

    public static bool SelectableSuffix(string text, string? suffix, bool selected)
    {
        if (suffix == null) return ImGui.Selectable(text, selected);

        ImGui.BeginGroup();
        var select = ImGui.Selectable(text, selected);
        ImGui.SameLine();
        ImGui.TextColored(Colors.Faded, suffix);
        ImGui.EndGroup();
        return select;
    }
    /// <summary>
    /// Draws an imgui button that behaves like a checkbox.
    /// </summary>
    public static bool ToggleButton(string label, ref bool value, Vector4? color = null, float frameSize = 2f, Vector2? buttonHeight = null)
    {
        var changed = false;
        if (value && color.HasValue) {
            ImGui.PushStyleColor(ImGuiCol.Text, color.Value);
            ImGui.PushStyleColor(ImGuiCol.Border, color.Value);
            ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, frameSize);

            if (buttonHeight.HasValue ? ImGui.Button(label, buttonHeight.Value) : ImGui.Button(label)) {
                value = !value;
                changed = true;
            }
            ImGui.PopStyleVar();
            ImGui.PopStyleColor(2);
        } else {
            if (buttonHeight.HasValue ? ImGui.Button(label, buttonHeight.Value) : ImGui.Button(label)) {
                value = !value;
                changed = true;
            }
        }
        return changed;
    }
    /// <summary>
    /// Draws an imgui button that behaves like a checkbox with a multi-colored icon
    /// </summary>
    public static bool ToggleButtonMultiColor(ReadOnlySpan<char> icons, ref bool toggleBool, ReadOnlySpan<Vector4> colors, Vector4 overrideColor, float frameSize = 2f)
    {
        var iconSize = ImGui.CalcTextSize(icons[0].ToString());
        var padding = ImGui.GetStyle().FramePadding;
        var size = iconSize + new Vector2(padding.X * 2, padding.Y * 2);

        bool changed = false;
        bool activeOverride = toggleBool;
        bool disabled = ImGui.GetStyle().Alpha < 1.0f; // SILVER: Diabolical way to track if we're inside a disabled section

        if (activeOverride) {
            ImGui.PushStyleColor(ImGuiCol.Text, overrideColor);
            ImGui.PushStyleColor(ImGuiCol.Border, overrideColor);
            ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, frameSize);
        }

        if (ImGui.Button("##ToggleButtonMultiColor" + new string(icons), size)) {
            toggleBool = !toggleBool;
            changed = true;
        }

        if (activeOverride) {
            ImGui.PopStyleVar();
            ImGui.PopStyleColor(2);
        }

        var drawList = ImGui.GetWindowDrawList();
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        Vector2 pos = new(
            min.X + (max.X - min.X - iconSize.X) * 0.5f,
            min.Y + (max.Y - min.Y - iconSize.Y) * 0.5f
        );

        for (int i = 0; i < icons.Length; i++) {
            Vector4 col = toggleBool ? overrideColor : colors[i];
            if (disabled) { col.W *= ImGui.GetStyle().DisabledAlpha; }

            drawList.AddText(pos, ImGui.ColorConvertFloat4ToU32(col), icons[i].ToString());
        }

        return changed;
    }
    public static bool ButtonMultiColor(ReadOnlySpan<char> icons, ReadOnlySpan<Vector4> colors, string? ID = null, string? label = null)
    {
        var style = ImGui.GetStyle();
        var iconSize = ImGui.CalcTextSize(icons[0].ToString());
        var textSize = label != null ? ImGui.CalcTextSize(label) : Vector2.Zero;
        float spacing = label != null ? style.ItemInnerSpacing.X : 0f;
        var size = new Vector2(
            iconSize.X + spacing + textSize.X + style.FramePadding.X * 2,
            Math.Max(iconSize.Y, textSize.Y) + style.FramePadding.Y * 2
        );

        bool changed = false;
        bool disabled = style.Alpha < 1.0f;

        if (ImGui.Button("##ButtonMultiColor" + new string(icons) + (ID ?? ""), size)) {
            changed = true;
        }

        var drawList = ImGui.GetWindowDrawList();
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        float btnW = iconSize.X + spacing + textSize.X;

        Vector2 pos = new(
            min.X + (max.X - min.X - btnW) * 0.5f,
            min.Y + (max.Y - min.Y - Math.Max(iconSize.Y, textSize.Y)) * 0.5f
        );

        for (int i = 0; i < icons.Length; i++) {
            var col = colors[i];
            if (disabled) { col.W *= style.DisabledAlpha; }
            drawList.AddText(pos, ImGui.ColorConvertFloat4ToU32(col), icons[i].ToString());
        }

        if (label != null) {
            Vector2 textPos = new(pos.X + iconSize.X + spacing, pos.Y);
            var textColor = GetColor(ImGuiCol.Text);
            if (disabled) { textColor.W *= style.DisabledAlpha; }
            drawList.AddText(textPos, ImGui.ColorConvertFloat4ToU32(textColor), label);
        }

        return changed;
    }
    /// <summary>
    /// Draws an imgui selectable with a multi-colored icon
    /// </summary>
    public static bool SelectableItemMultiColor(string id, ReadOnlySpan<char> icons, TranslatableBase label, ReadOnlySpan<Vector4> iconColors)
    {
        var style = ImGui.GetStyle();
        var drawList = ImGui.GetWindowDrawList();
        float fontSize = ImGui.GetFontSize();
        Vector2 start = ImGui.GetCursorScreenPos();

        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(style.ItemSpacing.X, 6f));
        bool clicked = ImGui.Selectable(id, false, ImGuiSelectableFlags.None, new Vector2(0, ImGui.GetFrameHeight()));
        ImGui.PopStyleVar();

        float textY = start.Y + style.FramePadding.Y;
        float x = start.X;

        for (int i = 0; i < icons.Length; i++) {
            string glyph = icons[i].ToString();
            float iconX = x + (fontSize - ImGui.CalcTextSize(glyph).X) * 0.5f;
            drawList.AddText(new Vector2(iconX, textY), ImGui.ColorConvertFloat4ToU32(iconColors[i]), glyph);
        }

        x += fontSize + style.ItemInnerSpacing.X;
        drawList.AddText(new Vector2(x, textY), ImGui.GetColorU32(ImGuiCol.Text), label);

        return clicked;
    }
    public static bool SelectableItem(string id, char icon, TranslatableBase label, Vector4 iconColor) => SelectableItemMultiColor(id, [icon], label, [iconColor]);
    public static void InlineVerticalSeparator()
    {
        ImGui.SameLine();
        ImguiHelpers.VerticalSeparator();
        ImGui.SameLine();
    }

    public static void VerticalSeparator(Vector4? color = null, float width = 2.0f, float padding = 4.0f, float? heightOverride = null)
    {
        var drawList = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        float height = heightOverride ?? ImGui.GetFrameHeight();
        float yMin = pos.Y + padding;
        float yMax = pos.Y + height - padding;

        color ??= GetColor(ImGuiCol.TextDisabled);
        drawList.AddRectFilled(new Vector2(pos.X, yMin), new Vector2(pos.X + width, yMax), ImGui.GetColorU32(color.Value));

        ImGui.Dummy(new Vector2(width, height));
    }
    /// <summary>
    /// A VerticalSeparator that can act as a resize splitter between 2 imgui elements.
    /// </summary>
    public static bool VerticalSplitter(ref float regionWidth, float regionMin = 100f, float regionMax = 500f, float splitterW = 2.0f, float splitterPadding = 2.0f, float? heightOverride = null)
    {
        var drawList = ImGui.GetWindowDrawList();
        var pos = ImGui.GetCursorScreenPos();
        float height = heightOverride ?? ImGui.GetFrameHeight();

        ImGui.InvisibleButton("##VSplitter", new Vector2(splitterPadding * 2, height));// SILVER: This invis button is the splitter's hitbox
        bool isActive = ImGui.IsItemActive();
        bool isHovered = ImGui.IsItemHovered();

        if (isActive) {
            regionWidth += ImGui.GetIO().MouseDelta.X;
            regionWidth = Math.Clamp(regionWidth, regionMin, regionMax);
        }
        if (isHovered || isActive) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeEw);

        float x = pos.X + splitterPadding * 0.5f;
        uint color = ImGui.GetColorU32(isActive ? ImGuiCol.SeparatorActive : isHovered ? ImGuiCol.SeparatorHovered : ImGuiCol.Separator);
        drawList.AddLine(new Vector2(x, pos.Y), new Vector2(x, pos.Y + height), color, splitterW);

        return isActive;
    }
    public static unsafe void DrawOverlayIcon(string icon, float iconScale, float iconPosX, float iconPosY, Vector2 iconMin, Vector2 iconMax, Vector4 iconColor, Vector4 bgColor)
    {
        var drawList = ImGui.GetWindowDrawList();
        float fontSize = ImGui.GetFontSize();
        float overlayFontSize = fontSize * iconScale;
        float bgPadding = 1f;
        Vector2 overlaySize = ImGui.CalcTextSize(icon) * iconScale;
        Vector2 overlayPos = new(iconMax.X - overlaySize.X + iconPosX, iconMin.Y - iconPosY);
        Vector2 bgMin = overlayPos - new Vector2(bgPadding, bgPadding);
        Vector2 bgMax = overlayPos + overlaySize + new Vector2(bgPadding, bgPadding);

        drawList.AddRectFilled(bgMin, bgMax, ImGui.GetColorU32(bgColor));
        drawList.AddText(ImGui.GetFont(), overlayFontSize, overlayPos, ImGui.GetColorU32(iconColor), icon);
    }
    public static void SplitButton(string id, string label, char arrowIcon, Vector4 buttonColor, Vector4 buttonHoverColor, Vector4 buttonActiveColor, int buttonRounding, Action? onMainButtonClick, Action drawMenu)
    {
        ImGui.PushID(id);
        var startY = ImGui.GetCursorPosY();
        var pos = ImGui.GetCursorScreenPos();
        var height = ImGui.GetFrameHeight();

        ImGui.PushStyleColor(ImGuiCol.Button, buttonColor);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, buttonHoverColor);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, buttonActiveColor);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, buttonRounding);
        ImGui.SetCursorPosY(startY + 1);
        var mainClicked = ImGui.Button(label, new Vector2(0, ImGui.GetTextLineHeightWithSpacing()));
        ImGui.SameLine(0, 1);
        ImGui.SetCursorPosY(startY + 1);
        var arrowClicked = ImGui.Button($"{arrowIcon}", new Vector2(0, ImGui.GetTextLineHeightWithSpacing()));
        ImGui.PopStyleColor(3);
        ImGui.PopStyleVar();

        ImGui.SetCursorPosY(startY);
        string popupId = "##splitMenu" + id;
        if (mainClicked && onMainButtonClick != null) onMainButtonClick();
        if ((mainClicked && onMainButtonClick == null) || arrowClicked) ImGui.OpenPopup(popupId);

        ImGui.SetNextWindowPos(new Vector2(pos.X, pos.Y + height));
        if (ImGui.BeginPopup(popupId)) {
            ImGui.PushItemFlag(ImGuiItemFlags.AutoClosePopups, false);
            drawMenu();
            ImGui.PopItemFlag();
            ImGui.EndPopup();
        }

        ImGui.PopID();
    }
    /// <summary>
    /// Draws a tooltip when item is hovered.
    /// </summary>
    public static void Tooltip(string text)
    {
        if (ImGui.IsItemHovered()) ImGui.SetItemTooltip(UiText.T(text));
    }
    public static void Tooltip(TranslatableBase text) => Tooltip(text.UTF8);
    /// <summary>
    /// Draws a tooltip when item is hovered.
    /// </summary>
    public static void Tooltip(ReadOnlySpan<byte> text)
    {
        if (ImGui.IsItemHovered()) ImGui.SetItemTooltip(text);
    }
    /// <summary>
    /// Draws a colored tooltip when item is hovered.
    /// </summary>
    public static void TooltipColored(string text, Vector4? color = null)
    {
        color ??= GetColor(ImGuiCol.Text);
        ImGui.PushStyleColor(ImGuiCol.Text, color.Value);
        if (ImGui.IsItemHovered()) ImGui.SetItemTooltip(UiText.T(text));
        ImGui.PopStyleColor();
    }
    public static void TooltipColored(TranslatableBase text, Vector4? color = null) => TooltipColored(text.UTF8, color);
    public static void TooltipColored(ReadOnlySpan<byte> text, Vector4? color = null)
    {
        color ??= GetColor(ImGuiCol.Text);
        ImGui.PushStyleColor(ImGuiCol.Text, color.Value);
        if (ImGui.IsItemHovered()) ImGui.SetItemTooltip(text);
        ImGui.PopStyleColor();
    }
    /// <summary>
    /// Draws a highlight over the last drawn menu bar item.
    /// </summary>
    public static void HighlightMenuItem(ReadOnlySpan<byte> text, Vector4? color = null)
    {
        color ??= ImguiHelpers.GetColor(ImGuiCol.TabSelected) with { W = 0.25f };
        var padding = ImGui.GetStyle().FramePadding;
        var spacing = ImGui.GetStyle().ItemSpacing;
        var size = ImGui.CalcTextSize(text) + new Vector2(spacing.X * 2, padding.Y * 2);
        var pos = ImGui.GetCursorScreenPos();
        ImGui.GetWindowDrawList().AddRectFilled(
            pos + new Vector2(-padding.X - size.X + 1, 0),
            pos + new Vector2(-padding.X, size.Y),
            ImGui.ColorConvertFloat4ToU32(color.Value)
        );
    }
    /// <summary>
    /// Pushes element(s) to the right side of the window.
    /// </summary>
    public static void AlignElementRight(float width)
    {
        float avail = ImGui.GetContentRegionAvail().X;
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + avail - width);
    }
    /// <summary>
    /// Draws an asterisk on the same line.
    /// </summary>
    public static void IsRequired()
    {
        ImGui.SameLine();
        ImGui.TextColored(Colors.TextActive, "*");
    }
}
