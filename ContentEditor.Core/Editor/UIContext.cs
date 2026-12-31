using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using ContentEditor.Core;
using ContentEditor.Editor;

namespace ContentEditor;

public class UIContext
{
    private List<UIContextStateVariable> State { get; } = new(0);
    public UIOptions options;
    public object? target;
    public UIContext root;
    public UIContext? parent;

    public string _label => label.String;
    public TranslatableBase label { get; set; }
    public TranslatableBase? annotation;

    public object? originalValue;
    private Func<UIContext, object?> getter;
    private Action<UIContext, object?> setter;
    public IObjectUIHandler? uiHandler;

    public readonly List<UIContext> children = new();
    private bool wasChanged;
    public bool IsChanged => wasChanged;

    public bool HasChildren => children.Count != 0;
    public bool StateBool {
        get => (bool)GetStateValue<bool>(1, false).value!;
        set => GetStateValue<bool>(1, value).value = value;
    }
    public bool HasBoolState => GetStateOrNull(1) != null;
    public ref string Filter => ref GetStateRef<string>(2, "");
    public ref string InputClassname => ref GetStateRef<string>(3, "");
    public ref string ClassnameFilter => ref GetStateRef<string>(4, "");
    public ref string CachedString => ref GetStateRef<string>(5, "");
    public EntityParams? EntityParams {
        get => GetStateOrNull(6)?.value as EntityParams;
        set => GetStateRef<EntityParams>(6, EntityParams.Placeholder) = value ?? throw new ArgumentNullException(nameof(value));
    }

    public bool Changed
    {
        get => wasChanged;
        set { if (value) SetChangedInParents(); else SetUnchanged(); }
    }

    public bool DisableUndo => (options & UIOptions.DisableUndoRedo) != 0;

    private class UIContextStateVariable(int id, object? value)
    {
        public int id = id;
        public object? value = value;
    }

    public UIContext(TranslatableBase label, object? target, UIContext root, Func<UIContext, object?> getter, Action<UIContext, object?> setter, UIOptions options)
    {
        this.target = target;
        this.label = label;
        this.getter = getter;
        this.setter = setter;
        this.options = options;
        this.root = root;
        originalValue = GetRaw();
    }

    public T[]? GetStateArray<T>() => GetStateOrNull(7)?.value as T[];
    public void SetStateArray<T>(T[] list) => GetStateRef<T[]>(7, list) = list;

    public string InitFilterDefault(string? defaultFilter) => GetStateRef<string>(2, defaultFilter ?? "");

    public void ResetState()
    {
        State.Clear();
        foreach (var child in children) child.ResetState();
    }

    private unsafe ref T GetStateRef<T>(int id, T defaultValue) where T : class
    {
        UIContextStateVariable? state = null;
        foreach (var item in State) {
            if (item.id == id) {
                state = item;
                break;
            }
        }
        if (state == null) {
            state = new UIContextStateVariable(id, defaultValue);
            State.Add(state);
        }

        return ref Unsafe.AsRef<T>(Unsafe.AsPointer(ref state.value));
    }

    private UIContextStateVariable GetStateValue<T>(int id, T defaultValue) where T : unmanaged
    {
        UIContextStateVariable? state = null;
        foreach (var item in State) {
            if (item.id == id) {
                state = item;
                break;
            }
        }
        if (state == null) {
            state = new UIContextStateVariable(id, defaultValue);
            State.Add(state);
        }

        return state;
    }

    private UIContextStateVariable? GetStateOrNull(int id)
    {
        UIContextStateVariable? state = null;
        foreach (var item in State) {
            if (item.id == id) {
                state = item;
                break;
            }
        }
        if (state == null) {
            return null;
        }

        return state;
    }

    public static UIContext CreateRootContext(string label, object instance, UIOptions? options = null)
    {
        var root = new UIContext(label, instance, null!, (ctx) => ctx.target, (_, _) => throw new NotImplementedException(), options ?? new UIOptions());
        root.root = root;
        return root;
    }

    public UIContext? GetChild(int index) => index >= 0 && index < children.Count ? children[index] : null;
    public UIContext? GetChild(TranslatableBase label) => GetChild(label.String);
    public UIContext? GetChild(string label)
    {
        foreach (var child in children) {
            if (child.label == label) return child;
        }
        return null;
    }
    public UIContext? GetChildByTarget(object target)
    {
        foreach (var child in children) {
            if (child.target == target) return child;
        }
        return null;
    }
    public UIContext? GetChild<T>() where T : IObjectUIHandler => children.FirstOrDefault(ch => ch.uiHandler is T);
    public UIContext? GetChildByValue<T>() => children.FirstOrDefault(ch => ch.GetRaw() is T);
    public IEnumerable<UIContext> GetChildrenByValue<T>() => children.Where(ch => ch.GetRaw() is T);
    public UIContext? GetChildByValue(object? value) => children.FirstOrDefault(ch => ch.GetRaw()?.Equals(value) == true);
    public T? GetChildValue<T>() => (T?)children.FirstOrDefault(ch => ch.target is T)?.target;
    public T? GetChildHandler<T>() => (T?)children.FirstOrDefault(ch => ch.uiHandler is T)?.uiHandler;
    public UIContext? FindNestedChildByHandler<T>() where T : class, IObjectUIHandler => children.Select(ch => (ch.uiHandler is T ? ch : ch.FindNestedChildByHandler<T>())).FirstOrDefault(cc => cc != null);

    private static object? DefaultGetter(UIContext ctx) => ctx.target;
    private static void NotImplementedSetter(UIContext ctx, object? val) => throw new NotImplementedException();

    public UIContext AddChild(TranslatableBase label, object? instance, IObjectUIHandler? handler = null, Func<UIContext, object?>? getter = null, Action<UIContext, object?>? setter = null, UIOptions options = UIOptions.None)
    {
        var child = new UIContext(label, instance, root, getter ?? DefaultGetter, setter ?? NotImplementedSetter, options) {
            parent = this,
            options = options,
        };
        child.uiHandler = handler;
        children.Add(child);
        return child;
    }
    public UIContext AddChild<TTarget, TValue>(TranslatableBase label, TTarget? instance, IObjectUIHandler? handler = null, Func<TTarget?, TValue?>? getter = null, Action<TTarget, TValue?>? setter = null, UIOptions options = UIOptions.None)
    {
        Func<UIContext, object?> boxedGetter = getter == null ? DefaultGetter : (ctx) => getter((TTarget?)ctx.target);
        Action<UIContext, object?> boxedSetter = setter == null ? NotImplementedSetter :  (ctx, val) => {
            setter.Invoke((TTarget)ctx.target!, (TValue?)val);
        };
        return AddChild(label, instance, handler, boxedGetter, boxedSetter, options);
    }
    public UIContext AddChildContextSetter<TTarget, TValue>(TranslatableBase label, TTarget? instance, IObjectUIHandler? handler = null, Func<TTarget?, TValue?>? getter = null, Action<UIContext, TTarget, TValue?>? setter = null)
    {
        Func<UIContext, object?> boxedGetter = getter == null ? DefaultGetter : (ctx) => getter((TTarget?)ctx.target);
        Action<UIContext, object?> boxedSetter = setter == null ? NotImplementedSetter :  (ctx, val) => {
            setter.Invoke(ctx, (TTarget)ctx.target!, (TValue?)val);
        };
        return AddChild(label, instance, handler, boxedGetter, boxedSetter);
    }

    public void MoveAfter(UIContext child)
    {
        var curIndex = parent?.children.IndexOf(child);
        if (curIndex == null) return;

        SetSiblingIndex(curIndex == -1 ? parent!.children.Count : curIndex.Value + 1);
    }

    public void SetSiblingIndex(int index)
    {
        var curIndex = parent?.children.IndexOf(this);
        if (curIndex == null || curIndex == index) return;
        if (index >= parent!.children.Count) {
            parent.children.RemoveAt(curIndex.Value);
            parent.children.Add(this);
        } else if (index > curIndex.Value) {
            parent.children.Insert(index, this);
            parent.children.RemoveAt(curIndex.Value);
        } else {
            parent.children.RemoveAt(curIndex.Value);
            parent.children.Insert(index, this);
        }
    }

    public bool IsChildOf(UIContext context)
    {
        var parent = this.parent;
        while (parent != null) {
            if (parent == context) return true;
            parent = parent.parent;
        }
        return false;
    }

    /// <summary>
    /// Marks the value as changed, propagates to parents.
    /// </summary>
    private void SetChangedInParents()
    {
        SetChangedInParentsImpl(new EditorUIEvent(UIContextEvent.Changed, this));
    }

    private void SetChangedInParentsImpl(EditorUIEvent eventData)
    {
        wasChanged = true;
        if (parent != null) {
            if (uiHandler is IUIContextEventHandler handler) {
                if (!handler.HandleEvent(this, eventData)) {
                    return;
                }
            } else if (uiHandler == null && TryCast<WindowData>(out var wnd)) {
                if (wnd.Handler is IUIContextEventHandler whandler && !whandler.HandleEvent(this, eventData)) {
                    return;
                }
            }
            parent.SetChangedInParentsImpl(eventData);
        }
    }
    public void SetChangedNoPropagate(bool changed)
    {
        wasChanged = changed;
    }

    /// <summary>
    /// Marks this value as unchanged, propagates to parents as long as all their children are also unchanged.
    /// </summary>
    private void SetUnchanged()
    {
        SetUnchangedImpl(new EditorUIEvent(UIContextEvent.Reverted, this));
    }

    private void SetUnchangedImpl(EditorUIEvent eventData)
    {
        if (!children.Any(c => c.Changed)) {
            wasChanged = false;
            if (parent != null) {
                if (uiHandler is IUIContextEventHandler handler) {
                    if (handler.HandleEvent(this, eventData)) {
                        return;
                    }
                }
                parent.SetUnchangedImpl(eventData);
            }
        } else {
            PropagateUpdateEvent(new EditorUIEvent(UIContextEvent.Updated, eventData.origin));
        }
    }

    private void PropagateUpdateEvent(EditorUIEvent eventData)
    {
        if (parent != null) {
            if (parent.uiHandler is IUIContextEventHandler handler) {
                if (handler.HandleEvent(parent, eventData)) {
                    return;
                }
            }

            parent.PropagateUpdateEvent(eventData);
        }
    }

    /// <summary>
    /// Revert this and children's value to their original values.
    /// </summary>
    public void Revert()
    {
        RevertImpl(new EditorUIEvent(UIContextEvent.Reverting, this));
    }

    private void RevertImpl(EditorUIEvent eventData)
    {
        if (uiHandler is IUIContextEventHandler changedHandler) {
            if (!changedHandler.HandleEvent(this, eventData)) {
                return;
            }
        }
        foreach (var child in children) {
            child.RevertImpl(eventData);
        }
        if (originalValue != null) {
            if (!originalValue.Equals(GetRaw())) {
                Set(originalValue);
            } else {
                wasChanged = false;
            }
        }
    }

    /// <summary>
    /// Notifies the value and all child values of a save event and update their original values.
    /// </summary>
    public void Save()
    {
        SaveImpl(new EditorUIEvent(UIContextEvent.Saved, this));
    }

    private void SaveImpl(EditorUIEvent eventData)
    {
        if (uiHandler is IUIContextEventHandler changedHandler) {
            if (!changedHandler.HandleEvent(this, eventData)) {
                return;
            }
        }
        if (getter != null) {
            originalValue = getter?.Invoke(this);
            wasChanged = false;
        }
        foreach (var child in children) {
            child.SaveImpl(eventData);
        }
    }

    public object? GetRaw() => getter.Invoke(this);
    public T Get<T>() => (T?)getter.Invoke(this)!;
    public T? Cast<T>() where T : class => getter.Invoke(this) as T;
    public bool TryCast<T>([MaybeNullWhen(false)] out T value) where T : class => (value = getter.Invoke(this) as T) != null;
    public void Set<T>(T value)
    {
        setter.Invoke(this, value);
        if (originalValue != null && originalValue.Equals(value)) {
            SetUnchanged();
        } else {
            SetChangedInParents();
        }
    }

    public void ClearChildren()
    {
        foreach (var child in children) {
            (child.uiHandler as IDisposable)?.Dispose();
            child.ClearChildren();
        }
        children.Clear();
    }

    public void ShowUI()
    {
        if (uiHandler != null) {
            uiHandler.OnIMGUI(this);
        } else {
            ImGui.TextColored(Colors.Error, UiText.F($"{label} (unsupported type {GetRaw()?.GetType().Name ?? "NULL"} for value {GetRaw()})"));
        }
    }

    public void ShowChildrenUI()
    {
        for (int i = 0; i < children.Count; i++) {
            children[i].ShowUI();
        }
    }

    public void ShowChildrenUI(int startingIndex, int endIndex = int.MaxValue)
    {
        endIndex = Math.Min(endIndex, children.Count);
        for (int i = startingIndex; i < endIndex; i++) {
            children[i].ShowUI();
        }
    }

    public void ShowChildrenNestedUI()
    {
        if (ImguiHelpers.TreeNodeSuffix(label, GetRaw()?.ToString() ?? "")) {
            for (int i = 0; i < children.Count; i++) {
                children[i].ShowUI();
            }
            ImGui.TreePop();
        }
    }

    public void RemoveChild(string name)
    {
        foreach (var child in children) {
            if (child.label == name) {
                RemoveChild(child);
                return;
            }
        }
    }

    public void RemoveChild(UIContext? context)
    {
        children.Remove(context!);
    }

    public override string ToString() => $"{label} ({target})";
}

[Flags]
public enum UIOptions
{
    None,
    DisableUndoRedo = 1,
}

public interface IObjectUIHandler
{
    void OnIMGUI(UIContext context);
}

public interface ITooltipHandler
{
    bool HandleTooltip(UIContext context);
}

public enum UIContextEvent
{
    /// <summary>
    /// Any value was changed. Propagates upward.
    /// </summary>
    Changed,
    /// <summary>
    /// Any child value was reverted. Propagates upward.
    /// </summary>
    Reverted,
    /// <summary>
    /// The value was updated (any sort of change was triggered, unrelated to whether it's different from original or not). Propagates upward.
    /// </summary>
    Updated,
    /// <summary>
    /// The value is reverting. Propagates downward.
    /// </summary>
    Reverting,
    /// <summary>
    /// The value was saved. Propagates downward.
    /// </summary>
    Saved,
}


/// <summary>
/// A custom implementation for UIContext event handling.
/// </summary>
public interface IUIContextEventHandler
{
    /// <summary>
    /// Handles a triggered editor event.
    /// </summary>
    /// <param name="context">The context that is currently invoking the event</param>
    /// <param name="eventData">The event data</param>
    /// <returns>True if the event should propagate, false if it should stop here.</returns>
    bool HandleEvent(UIContext context, EditorUIEvent eventData);
}

/// <summary>
/// Contains an editor event data.
/// </summary>
/// <param name="type">The event type that was triggered.</param>
/// <param name="origin">The UIContext instance from which the event originates.</param>
public readonly record struct EditorUIEvent(UIContextEvent type, UIContext origin)
{
    public bool IsChangeFromChild => type is UIContextEvent.Changed or UIContextEvent.Reverted or UIContextEvent.Updated;
}

public static class UIContextExtensions
{
    public static IWindowHandler? GetWindowHandler(this UIContext context)
    {
        return context.FindValueInParentValues<WindowData>()?.Handler as IWindowHandler;
    }

    public static T? FindValueInParentValues<T>(this UIContext context) where T : class
    {
        return context.Cast<T>() ?? context.parent?.FindValueInParentValues<T>();
    }

    public static T? FindHandlerInParents<T>(this UIContext context, bool ignoreSelf = false) where T : class
    {
        if (ignoreSelf) {
            return context.parent?.FindHandlerInParents<T>();
        }

        return context.uiHandler as T ?? context.parent?.FindHandlerInParents<T>();
    }

    public static UIContext? FindParentContextByHandler<T>(this UIContext context, bool ignoreSelf = false) where T : class
    {
        if (ignoreSelf) {
            return context.parent?.FindParentContextByHandler<T>();
        }
        if (context.uiHandler is T) return context;

        return context.parent?.FindParentContextByHandler<T>();
    }

    public static UIContext? FindParentContextByValue<T>(this UIContext context, bool ignoreSelf = false) where T : class
    {
        if (ignoreSelf) {
            return context.parent?.FindParentContextByValue<T>();
        }
        if (context.Cast<T>() is T) return context;

        return context.parent?.FindParentContextByValue<T>();
    }

    public static UIContext? FindInHierarchy(this UIContext context, UIContext endParent, Func<UIContext, bool> condition, bool includeSelf = false)
    {
        var p = includeSelf ? context : context.parent;
        while (p != null && p != endParent) {
            if (condition.Invoke(p)) {
                return p;
            }
            p = p.parent;
        }

        return null;
    }
}
