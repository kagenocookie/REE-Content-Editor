using System.Globalization;
using ContentEditor.Core;
using ContentPatcher;
using ReeLib;
using ReeLib.Jcns22;

namespace ContentEditor.App.ImguiHandling;

public class JcnsEditor(ContentWorkspace env, FileHandle file) : FileEditor(file), IWorkspaceContainer, IObjectUIHandler
{
    public override string HandlerName => "JCNS";
    public ContentWorkspace Workspace { get; } = env;
    protected override bool IsRevertable => context.Changed;
    protected override bool CanSave => Handle.GetFile<JcnsFile>().Version22 != null;

    protected override void DrawFileContents()
    {
        var data = Handle.GetFile<JcnsFile>().Version22;
        if (data == null) {
            ImGui.Text("Editing is available for JCNS version 22.");
            return;
        }
        if (context.children.Count == 0) {
            context.AddChild("Constraints", data.Constraints, new JcnsConstraintListHandler());
            context.AddChild("Cone drivers", data.ConeDrivers, new JcnsConeListHandler());
        }
        context.ShowChildrenUI();
    }

    void IObjectUIHandler.OnIMGUI(UIContext container) => this.OnIMGUI();
}

[ObjectImguiHandler(typeof(List<Constraint22>), Stateless = true)]
public class JcnsConstraintListHandler : ListHandlerTyped<Constraint22>
{
    protected override string FilterHint => "Name / Hash";
    public JcnsConstraintListHandler() { Filterable = true; }
    protected override bool MatchesFilter(object? obj, string filter) =>
        obj is Constraint22 c && (JcnsSearch.Matches(c.Name, c.Hash, filter) ||
            c.Sources.Any(s => JcnsSearch.Matches(s.Name, s.Hash, filter)));
}

[ObjectImguiHandler(typeof(Constraint22), Stateless = true)]
public class JcnsConstraintHandler : IObjectUIHandler
{
    public void OnIMGUI(UIContext context)
    {
        var constraint = context.Get<Constraint22>();
        if (!ImguiHelpers.TreeNodeSuffix(context.label, constraint.Name)) return;
        if (context.children.Count == 0) {
            WindowHandlerFactory.SetupObjectUIContext(context, typeof(Constraint22));
            var name = context.GetChild(WindowHandlerFactory.GetFieldLabel(nameof(Constraint22.Property)));
            var hash = context.GetChild(WindowHandlerFactory.GetFieldLabel(nameof(Constraint22.PropertyHash)));
            if (name != null) name.label = "Property Name";
            if (hash != null) hash.label = "Property";
            var sources = context.GetChild(WindowHandlerFactory.GetFieldLabel(nameof(Constraint22.Sources)));
            if (sources != null) sources.uiHandler = new JcnsSourceListHandler();
        }
        context.ShowChildrenUI();
        ImGui.TreePop();
    }
}

[ObjectImguiHandler(typeof(List<ConstraintSource22>), Stateless = true)]
public class JcnsSourceListHandler : ListHandlerTyped<ConstraintSource22>
{
}

[ObjectImguiHandler(typeof(List<ConeDriver22>), Stateless = true)]
public class JcnsConeListHandler : ListHandlerTyped<ConeDriver22>
{
    protected override string FilterHint => "Name / Hash";
    public JcnsConeListHandler() { Filterable = true; }
    protected override bool MatchesFilter(object? obj, string filter) =>
        obj is ConeDriver22 c && (JcnsSearch.Matches(c.Name,c.JointHash,filter) ||
            JcnsSearch.Matches(c.Joint,c.ParentHash,filter) ||
            c.ParentJoint.Contains(filter,StringComparison.OrdinalIgnoreCase));
}

internal static class JcnsSearch
{
    public static bool Matches(string name, uint id, string filter)
    {
        if (name.Contains(filter,StringComparison.OrdinalIgnoreCase)) return true;
        if (uint.TryParse(filter, NumberStyles.Integer, CultureInfo.InvariantCulture, out var dec) && dec == id) return true;
        var hex = filter.StartsWith("0x",StringComparison.OrdinalIgnoreCase) ? filter[2..] : filter;
        return uint.TryParse(hex,NumberStyles.HexNumber,CultureInfo.InvariantCulture,out var value) && value == id;
    }
}
