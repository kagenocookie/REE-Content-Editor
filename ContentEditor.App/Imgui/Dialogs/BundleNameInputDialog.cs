
using System.Numerics;
using System.Text.RegularExpressions;
using ContentEditor.App.Windowing;
using ContentEditor.Core;
using ContentEditor.Editor;

namespace ContentEditor.App;

public partial class BundleNameInputDialog : IWindowHandler
{
    public bool HasUnsavedChanges => false;

    public string HandlerName => "Bundle Name Input";

    private readonly TranslatableBase title;
    private readonly TranslatableBase text;
    private readonly IRectWindow parent;
    public Action<string> OnConfirmed;
    public Action? OnCancelled;

    private string input;
    private readonly Regex validationRegex;

    private WindowData data = null!;
    protected UIContext context = null!;

    [System.Text.RegularExpressions.GeneratedRegex("^[ a-zA-Z0-9_()'-]+$")]
    public static partial System.Text.RegularExpressions.Regex FilenameRegex();

    public BundleNameInputDialog(TranslatableBase title, TranslatableBase text, string initialName, IRectWindow parent, Action<string> onConfirmed, Action? onCancelled = null, Regex? validationRegex = null)
    {
        this.title = title;
        this.text = text;
        this.input = initialName;
        this.validationRegex = validationRegex ?? FilenameRegex();
        this.parent = parent;
        OnConfirmed = onConfirmed;
        OnCancelled = onCancelled;
    }

    public void Init(UIContext context)
    {
        this.context = context;
        data = context.Get<WindowData>();
    }

    public void OnWindow()
    {
        var size = parent.Size;
        var modalSize = new Vector2(Math.Max(size.X / 2, 800), Math.Max(size.Y / 4, 200));
        var btnHeight = UI.FontSize + ImGui.GetStyle().FramePadding.X * 2;
        ImGui.SetNextWindowFocus();
        ImGui.SetNextWindowPos(parent.Position + new Vector2(size.X / 2 - modalSize.X / 2, size.Y / 2 - modalSize.Y / 2));
        ImGui.SetNextWindowSize(modalSize);
        ImGui.Begin(title, ImGuiWindowFlags.Modal|ImGuiWindowFlags.NoMove|ImGuiWindowFlags.NoDocking|ImGuiWindowFlags.NoResize);
        ImGui.Spacing();

        var ts = ImGui.CalcTextSize(title).X;
        ImGui.Indent(ts / 2);
        ImGui.Text(text);
        ImGui.Unindent(ts / 2);

        ImGui.Spacing();
        ImGui.Spacing();
        ImGui.InputText(UiText.Label("Name"), ref input, 300);
        input = input.Trim();
        var valid = validationRegex.IsMatch(input);
        if (!valid) {
            ImGuiT.TextColored(Colors.Error, "Chosen name contains invalid characters");
        } else {
            var workspace = EditorWindow.CurrentWindow?.Workspace;
            if (workspace != null) {
                var existing = workspace.BundleManager.GetBundle(input, null);
                if (existing != null) {
                    ImGuiT.TextColored(Colors.Note, "Bundle already exists and will be updated.");
                }
            }
        }


        ImGui.Spacing();
        ImGui.Spacing();
        ImGui.Spacing();
        if (!valid) ImGui.BeginDisabled();
        if (ImGui.Button(UiText.Label("Confirm"), new Vector2(modalSize.X / 2 - 12, btnHeight))) {
            OnConfirmed.Invoke(input);
            EditorWindow.CurrentWindow?.CloseSubwindow(this);
        }
        if (!valid) ImGui.EndDisabled();
        ImGui.SameLine();
        if (ImGui.Button(UiText.Label("Cancel"), new Vector2(modalSize.X / 2 - 12, btnHeight))) {
            OnCancelled?.Invoke();
            EditorWindow.CurrentWindow?.CloseSubwindow(this);
        }

        ImGui.End();
    }

    void IWindowHandler.OnIMGUI() => OnWindow();

    public bool RequestClose()
    {
        OnCancelled?.Invoke();
        return false;
    }
}