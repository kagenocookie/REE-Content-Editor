using ContentEditor.App;
using ContentEditor.App.ImguiHandling;
using ContentEditor.App.Windowing;
using ContentEditor.Core;
using ContentPatcher;
using ReeLib;
using ReeLib.Pak;

namespace ContentEditor.BackgroundTasks;

public class ListFileGeneratorTask(ContentWorkspace workspace) : IBackgroundTask
{
    private FileListGenerator generator = new FileListGenerator(workspace.Env.Config.GamePath, workspace.Platform);

    public override string ToString() => UiText.T("Generating File List");

    public string? Status => generator.Phase.ToString();

    public float Progress => generator.PhaseProgress;

    public TaskStatus TaskStatus { get; set; }
    public bool LatestPAKsOnly { get; set; }
    public FileListGenerator.ScanFlags? Flags { get; set; }
    public bool IncludeOtherGameLists { get; set; }
    public string[] AdditionalLists { get; set; } = [];
    public Dictionary<KnownFileFormats, int> VersionOverrides { get; set; } = new();

    public Task Execute(CancellationToken token = default)
    {
        var paks = PakUtils.ScanPakFiles(generator.GameDirectory);
        if (LatestPAKsOnly) {
            var dated = paks.Select(pak => (pak, new FileInfo(pak).LastWriteTime)).OrderByDescending(x => x.LastWriteTime).ToList();
            var latest = dated.First().LastWriteTime;
            var leeway = latest - TimeSpan.FromMinutes(15);
            paks = dated.Where(d => d.LastWriteTime >= leeway).Select(x => x.pak).ToList();
            Logger.Info($"Scanning PAK files:\n" + string.Join('\n', paks));
        }
        generator.PakFiles.AddRange(paks);
        if (workspace.Env.Config.Resources.TryGetListFilePath(out var listPath)) {
            generator.PreviousListFile = listPath;
        }

        if (Flags != null) {
            generator.Flags = Flags.Value;
        }

        if (IncludeOtherGameLists) {
            generator.ReferenceListFiles = ResourceRepository.Initialize()?.LocalInfo
                .Select(loc => loc.Value.TryGetListFilePath(out var ff) ? ff : null!)
                .Where(ff => ff != null)
                .ToArray() ?? [];
        }
        if (AdditionalLists.Length > 0) {
            generator.ReferenceListFiles = generator.ReferenceListFiles.Concat(AdditionalLists).Distinct().ToArray();
        }
        if (VersionOverrides.Count > 0) {
            generator.FormatVersionOverrides = VersionOverrides;
        }

        var files = generator.Scan();
        var outputPath = Path.Combine(Directory.GetCurrentDirectory(), $"output/{workspace.Game.name}.list");
        FileSystemUtils.EnsureDirectoryExists(Path.GetDirectoryName(outputPath)!);
        File.WriteAllLines(outputPath, files);
        Logger.Info($"Generated file list written to {outputPath}");
        return Task.CompletedTask;
    }
}

public class ListFileGeneratorTaskWindow : BaseWindowHandler
{
    public override string HandlerName => "List File Generator";

    private FileListGenerator.ScanFlags options = FileListGenerator.ScanFlags.Executable|FileListGenerator.ScanFlags.Files|FileListGenerator.ScanFlags.MaintainPreviousList;
    private bool includeOtherGameLists;
    private bool latestPAKsOnly;
    private List<(KnownFileFormats, int)> formatOverrides = new();
    private KnownFileFormats _pendingFormat;
    private string formatFilter = "";
    public List<string> additionalLists = new();
    private string additonalListInput = "";

    public override void OnIMGUI()
    {
        if (MainLoop.Instance.BackgroundTasks.HasPendingTask<ListFileGeneratorTask>()) {
            ImGuiT.TextColored(Colors.Note, "List file generation is in progress. Please wait for it to finish or restart Content Editor to cancel it.");
            return;
        }
        if (context.children.Count == 0) {
            context.AddChild("Options", this, new CsharpFlagsEnumFieldHandler<FileListGenerator.ScanFlags, int>() { HideNumberInput = true }, x => x!.options, (x, v) => x.options = v);
            context.AddChild("Include other game file lists", this, getter: x => x!.includeOtherGameLists, setter: (x, v) => x.includeOtherGameLists = v).AddDefaultHandler();
            context.AddChild("Latest PAK files only (based on last 15mins file modified date)", this, getter: x => x!.latestPAKsOnly, setter: (x, v) => x.latestPAKsOnly = v).AddDefaultHandler();
            context.options |= UIOptions.DisableUndoRedo;
        }
        context.ShowChildrenUI();
        int i = 0;
        ImGuiT.SeparatorText("File format version overrides");
        for (i = 0; i < formatOverrides.Count; i++) {
            (KnownFileFormats fmt, int version) = formatOverrides[i];
            ImGui.PushID((int)fmt);
            if (ImGui.Button($"{AppIcons.SI_GenericClose}")) {
                formatOverrides.RemoveAt(i--);
                ImGui.PopID();
                continue;
            }

            ImGui.SameLine();
            ImGui.Text(fmt.ToString());
            ImGui.SameLine();
            var autoguess = version == -1;
            if (version == -1) {
                if (ImGui.Checkbox(UiText.LabelUtf8("Force auto-detect"), ref autoguess)) {
                    formatOverrides[i] = (fmt, 0);
                }
            } else {
                if (ImGui.Checkbox(UiText.LabelUtf8("Force auto-detect"), ref autoguess)) {
                    formatOverrides[i] = (fmt, -1);
                }
                if (ImGui.InputInt(UiText.LabelUtf8("Version Override"), ref version)) {
                    formatOverrides[i] = (fmt, version);
                }
            }
            ImGui.PopID();
        }
        ImGui.Separator();
        ImguiHelpers.FilterableCSharpEnumCombo(UiText.LabelUtf8("New override format"), ref _pendingFormat, ref formatFilter);
        if (_pendingFormat != KnownFileFormats.Unknown && !formatOverrides.Any(fo => fo.Item1 == _pendingFormat)) {
            if (ImGui.Button(UiText.Label("Add"))) {
                var exts = workspace.Env.GetFileExtensionsForFormat(_pendingFormat);
                if (exts.Any() && workspace.Env.TryGetFileExtensionVersion(exts.First(), out var curv)) {
                    formatOverrides.Add((_pendingFormat, curv));
                } else {
                    formatOverrides.Add((_pendingFormat, -1));
                }
            }
        }
        ImGuiT.SeparatorText("Additional list files");
        foreach (var list in additionalLists) {
            ImGui.PushID(i++);
            if (ImGui.Button($"{AppIcons.SI_GenericDelete}")) {
                additionalLists.Remove(list);
                ImGui.PopID();
                break;
            }
            ImGui.SameLine();
            ImGui.Text(list);
            ImGui.PopID();
        }
        if (ImGui.Button($"{AppIcons.SI_GenericAdd}") && !string.IsNullOrEmpty(additonalListInput)) {
            if (!additionalLists.Contains(additonalListInput)) {
                additionalLists.Add(additonalListInput);
                additonalListInput = "";
            }
        }
        ImGui.SameLine();
        AppImguiHelpers.InputFilepath(UiText.LabelUtf8("Add file"), ref additonalListInput);
        ImGui.Separator();
        if (ImGui.Button(UiText.Label("Generate"))) {
            MainLoop.Instance.BackgroundTasks.Queue(new ListFileGeneratorTask(workspace) {
                Flags = options,
                IncludeOtherGameLists = includeOtherGameLists,
                LatestPAKsOnly = latestPAKsOnly,
                AdditionalLists = additionalLists.ToArray(),
                VersionOverrides = formatOverrides.ToDictionary(kv => kv.Item1, kv => kv.Item2),
            });
            EditorWindow.CurrentWindow?.CloseSubwindow(this);
        }
        ImGui.SameLine();
        if (ImGui.Button(UiText.Label("Cancel"))) {
            EditorWindow.CurrentWindow?.CloseSubwindow(this);
        }
    }
}
