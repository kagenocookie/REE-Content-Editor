using ContentEditor.App.ImguiHandling;
using ContentEditor.App.Windowing;
using ContentEditor.Core;
using ContentPatcher;

namespace ContentEditor.App.EntityResources;

[ObjectImguiHandler(typeof(PlaceholderResource<ResourceLinkCustomField>))]
public class EmbeddedResourceLinkFieldEditor : IObjectUIHandler
{
    private FileHandle? file;

    public void OnIMGUI(UIContext context)
    {
        var entity = context.GetOwnerEntity();
        var fieldRaw = context.GetEntityField()!;
        var field = context.GetEntityField<ResourceLinkCustomField>()!;
        var workspace = context.GetWorkspace();
        if (entity == null || workspace == null) {
            ImGuiT.TextColoredFormatted(Colors.Error, $"{field.Field.label} field requires a valid item entity and workspace");
            return;
        }

        var path = workspace.Env.GetResourcePath(field.GetPath(entity)).ToString();
        if (string.IsNullOrEmpty(path)) {
            ImGui.Text(context.label + UiText.T(": No resource"));
            if (file != null) {
                context.ClearChildren();
                file = null;
            }
            return;
        }

        if (entity == null || workspace == null) {
            ImGuiT.TextColoredFormatted(Colors.Error, $"{field.Field.label} field requires a valid item entity and workspace");
            return;
        }
        if (file == null || file.ResourcePath == null || !file.ResourcePath.Equals(path, StringComparison.InvariantCultureIgnoreCase)) {
            if (file != null) {
                context.ClearChildren();
                file = null;
            }

            if (!workspace.ResourceManager.TryResolveGameFile(path, out file)) {
                ImGui.TextColored(Colors.Warning, UiText.T("Could not resolve file ") + path);
                return;
            }
        }

        if (context.children.Count == 0) {
            var editor = WindowHandlerFactory.CreateFileResourceHandler(workspace, file);
            if (editor == null) {
                context.AddChild(context.label, null, ReadOnlyLabelHandler.Instance);
            } else {
                WindowData.CreateEmbeddedWindow(context, context.GetWindow()!, editor, context._label);
            }
        }

        ImGui.Text(field.Field.label);
        ImGui.SameLine();
        if (ImGui.Button(UiText.Label("Open in new window"))) {
            EditorWindow.CurrentWindow?.AddFileEditor(file);
        }
        ImguiHelpers.BeginRect();
        ImGui.Spacing();
        ImGui.Indent(4);
        ImGui.BeginChild(context.label);
        context.ShowChildrenUI();
        ImGui.EndChild();
        ImGui.Unindent(4);
        ImGui.Spacing();
        ImguiHelpers.EndRect();
        ImGui.Spacing();
    }
}
