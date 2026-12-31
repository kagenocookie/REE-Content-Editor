using ContentEditor.App.Windowing;
using ContentEditor.Editor;
using ContentPatcher;

namespace ContentEditor.App.ImguiHandling;

public interface IWorkspaceContainer
{
    ContentWorkspace Workspace { get; }
}

public static class UIContextExtensions
{
    public static ContentWorkspace? GetWorkspace(this UIContext context)
    {
        return context.root.Cast<IWorkspaceContainer>()?.Workspace ?? context.root.Cast<ContentWorkspace>() ?? (context.root.uiHandler as IWorkspaceContainer)?.Workspace;
    }

    public static FileEditor? GetEditor(this UIContext context) => GetEditor<FileEditor>(context);

    public static T? GetEditor<T>(this UIContext context) where T : FileEditor
    {
        if (context.TryCast<WindowData>(out var wnd) && wnd.Handler is T tt) {
            return tt;
        }
        if (context.uiHandler is T tt2) {
            return tt2;
        }

        return context.parent?.GetEditor<T>();
    }

    public static IRectWindow? GetWindow(this UIContext context)
    {
        return context.Cast<IRectWindow>() ?? context.parent?.GetWindow() ?? EditorWindow.CurrentWindow;
    }

    public static EditorWindow? GetNativeWindow(this UIContext context)
    {
        return context.root.Cast<EditorWindow>();
    }

    public static T? FindObjectInspectorParent<T>(this UIContext context) where T : class, IWindowHandler
    {
        var inspector = context.FindHandlerInParents<ObjectInspector>();
        return inspector?.ParentWindow as T;
    }

    public static ResourceEntity? GetOwnerEntity(this UIContext context)
    {
        var parent = context.parent;
        while (parent != null && parent.target is not ResourceEntity entity) {
            parent = parent.parent;
        }
        return parent?.target as ResourceEntity;
    }

    public static EntityField? GetEntityField(this UIContext context)
    {
        var entity = context.EntityParams?.Entity ?? context.GetOwnerEntity();
        var field = context.EntityParams?.EntityField;
        if (entity == null || field == null) {
            return null;
        }
        return (entity as ResourceEntity)?.Config.GetField(field);
    }

    public static T? GetEntityField<T>(this UIContext context) where T : EntityFieldValueHandler
    {
        var entity = context.EntityParams?.Entity ?? context.GetOwnerEntity();
        var field = context.EntityParams?.EntityField;
        if (entity == null || field == null) {
            return null;
        }
        return (entity as ResourceEntity)?.Config.GetField(field)?.ValueHandler as T;
    }
}
