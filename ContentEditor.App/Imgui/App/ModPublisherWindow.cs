using System.Text.Json;
using System.Text.Json.Nodes;
using ContentEditor.App.Windowing;
using ContentEditor.Core;
using ContentPatcher;

namespace ContentEditor.App;

public class ModPublisherWindow : IWindowHandler
{
    public string HandlerName => " Publish Mod ";

    public bool HasUnsavedChanges => false;
    public ContentWorkspace Workspace { get; }

    private UIContext context = null!;

    public ModPublisherWindow(ContentWorkspace workspace)
    {
        Workspace = workspace;
    }

    public void Init(UIContext context)
    {
        this.context = context;
    }

    public void OnIMGUI()
    {
        if (Workspace.CurrentBundle == null) {
            ImGuiT.TextColored(Colors.Error, "There is no active bundle!");
            return;
        }
        var bundle = Workspace.CurrentBundle;
        var window = EditorWindow.CurrentWindow!;

        ImGui.Text(UiText.T("Active bundle: ") + bundle.Name);
        ImGui.Text(UiText.T("Author: ") + bundle.Author);
        ImGui.Text(UiText.T("Version: ") + bundle.Version);
        if (!string.IsNullOrEmpty(bundle.Homepage)) ImGui.Text(UiText.T("Homepage: ") + bundle.Homepage);
        ImGui.Text(UiText.T("Description: ") + bundle.Description);
        ImGui.Text(UiText.T("Created at: ") + bundle.CreatedAt);

        if (ImGui.Button(UiText.Label("Edit metadata"))) {
            window.ShowBundleManagement();
        }
        var bundlePath = Workspace.BundleManager.GetBundleFolder(bundle);
        ImGui.SameLine();
        if (ImGui.Button(UiText.Label("Publish as loose files ..."))) {
            PlatformUtils.ShowFolderDialog((outputPath) => {
                WriteModinfo(outputPath, bundle, bundlePath);
                if (!window.ApplyContentPatches(PatchOutputType.Publish, false, outputPath, bundle.Name)) {
                    Logger.Error("Publishing failed");
                }
            });
        }
        ImGui.SameLine();
        if (ImGui.Button(UiText.Label("Publish as PAK ..."))) {
            var srcFolder = Workspace.BundleManager.GetBundleFolder(Workspace.CurrentBundle);
            PlatformUtils.ShowSaveFileDialog((outputPath) => {
                WriteModinfo(Path.GetDirectoryName(outputPath)!, bundle, bundlePath);
                if (!window.ApplyContentPatches(PatchOutputType.Publish, true, outputPath, bundle.Name)) {
                    Logger.Error("Publishing failed");
                }
            }, null, FileFilters.PakFile);
        }
        ImGui.SameLine();
        if (ImGui.Button("Publish as bundle ...")) {
            PlatformUtils.ShowFolderDialog((outputPath) => {
                var outBundleDir = Path.Combine(outputPath, "content/bundles", bundle.Name);
                if (bundle.ResourceListing != null) {
                    foreach (var (localPath, resource) in bundle.ResourceListing) {
                        var src = Path.Combine(bundlePath, localPath);
                        if (!File.Exists(src)) continue;

                        var target = Path.Combine(outBundleDir, localPath);
                        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                        File.Copy(src, target, true);
                    }
                }
                bundle.SaveToDir(outputPath);
                if (!string.IsNullOrEmpty(bundle.ImagePath) && File.Exists(Path.Combine(bundlePath, bundle.ImagePath))) {
                    File.Copy(Path.Combine(bundlePath, bundle.ImagePath), Path.Combine(outputPath, bundle.ImagePath), true);
                }
            });
        }

        ImGuiT.SeparatorText("Content");
        if (bundle.Entities.Count > 0 && ImGui.TreeNode(UiText.Label("Entities"))) {
            foreach (var e in bundle.Entities) {
                ImGui.Text($"{e.Type} {e.Id} : {e.Label}");
            }

            ImGui.TreePop();
        }
        if (bundle.HasFiles && ImGui.TreeNode(UiText.Label("Files"))) {
            foreach (var (localPath, resource) in bundle.ResourcesEntries) {
                ImGui.PushID(localPath);
                if (ImGui.Button(UiText.Label("Open"))) {
                    var fullPath = Workspace.BundleManager.ResolvePathToBundleFile(bundle, localPath);
                    if (!File.Exists(fullPath)) {
                        window.OpenFiles([resource.Target]);
                    } else {
                        window.OpenFiles([fullPath]);
                    }
                }
                ImGui.SameLine();

                if (resource.Diff != null && (resource.Diff is JsonObject odiff && odiff.Count > 1)) {
                    if (ImGui.Button(UiText.Label("Show diff"))) {
                        window.AddSubwindow(new JsonViewer(resource.Diff, $"{localPath} => {resource.Target}"));
                    }
                    if (ImGui.IsItemHovered()) ImGui.SetItemTooltip(UiText.T("Partial patch generated at: ") + resource.DiffTime.ToString("O"));
                    ImGui.SameLine();
                }
                ImGui.Text(localPath);
                ImGui.SameLine();
                ImGui.TextColored(Colors.Faded, resource.Target);
                ImGui.PopID();
            }

            ImGui.TreePop();
        }
        if (bundle.Entities.Count == 0 && !bundle.HasFiles) {
            ImGuiT.TextColored(Colors.Info, "There is currently no content inside the bundle.");
        }
    }

    private static void WriteModinfo(string outputPath, Bundle bundle, string bundlePath)
    {
        var modconfig = Path.Combine(outputPath, "modinfo.ini");
        if (!File.Exists(modconfig)) {
            File.WriteAllText(modconfig, bundle.ToModConfigIni());
            Logger.Info("Created modinfo.ini in " + modconfig);
        } else {
            Logger.Warn("modinfo.ini already exists, keeping existing file in " + modconfig);
        }
        if (!string.IsNullOrEmpty(bundle.ImagePath) && File.Exists(Path.Combine(bundlePath, bundle.ImagePath))) {
            File.Copy(Path.Combine(bundlePath, bundle.ImagePath), Path.Combine(outputPath, bundle.ImagePath), true);
        }
    }

    private static void WriteFile(string filepath, string contents)
    {
        var dir = Path.GetDirectoryName(filepath);
        if (!string.IsNullOrEmpty(dir)) {
            Directory.CreateDirectory(dir);
        }
        File.WriteAllText(filepath, contents);
    }

    public void OnWindow() => this.ShowDefaultWindow(context);

    public bool RequestClose()
    {
        return false;
    }
}