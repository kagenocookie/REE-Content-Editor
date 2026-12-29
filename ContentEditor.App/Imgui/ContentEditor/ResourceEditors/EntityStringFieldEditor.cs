using ContentEditor.Core;
using ContentPatcher;

namespace ContentEditor.App.ImguiHandling.EntityResources;

[ObjectImguiHandler(typeof(StringResource))]
public class EntityStringFieldEditor : IObjectUIHandler
{
    public void OnIMGUI(UIContext context)
    {
        var entity = context.GetOwnerEntity();
        var field = context.GetEntityField<StringCustomField>()!;
        if (entity == null) {
            ImGui.TextColored(Colors.Error, context.label + UiText.T(": Entity not found"));
            return;
        }
        var data = entity.Get<StringResource>(field);
        if (data == null) {
            var ws = context.GetWorkspace()!;
            if (!field.Field.IsRequired) {
                ImGui.Text(context.label + UiText.T(": NULL"));
                ImGui.SameLine();
                if (ImGui.Button(UiText.Label("Add"))) {
                    data = new StringResource(field.Field.Config, "");
                    ws.ResourceManager.UpdateEntityField(entity, field.Field.name, data);
                }
                return;
            }

            data = new StringResource(field.Field.Config, "");
            ws.ResourceManager.UpdateEntityField(entity, field.Field.name, data);
        }

        var text = data.Text;
        using var _ = ImguiHelpers.Disabled(field.Field.config.GetParam<bool>("read_only", false));
        if (ImGui.InputText(context.label, ref text, 512)) {
            data.Text = text;
            context.Changed = true;
        }
        if (field.Regex != null) {
            var isValid = field.Regex.IsMatch(text);
            if (!isValid) {
                ImGui.TextColored(Colors.Error, UiText.T("Invalid text - it should match the regex pattern: ") + field.Regex);
                if (field.RegexDescription != null) {
                    ImGui.TextColored(Colors.Error, field.RegexDescription);
                }
            }
        }
        if (!string.IsNullOrEmpty(field.Tooltip) && ImGui.IsItemHovered()) {
            ImGui.SetItemTooltip(field.Tooltip);
        }
    }
}
