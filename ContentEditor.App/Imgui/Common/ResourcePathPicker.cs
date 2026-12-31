using System.Collections;
using System.Numerics;
using ContentEditor.App.Windowing;
using ContentEditor.Core;
using ContentPatcher;
using ReeLib;
using ReeLib.Il2cpp;

namespace ContentEditor.App.ImguiHandling;

public class ResourcePathPicker : IObjectUIHandler
{
    public FileFilter[]? FileExtensionFilter { get; } = FileFilters.AllFiles;
    public KnownFileFormats[] FileFormats { get; }

    public PathPickerFlags Flags { get; init; } = PathPickerFlags.IngameDefault;

    private ContentWorkspace? workspace;

    [Flags]
    public enum PathPickerFlags
    {
        None = 0,
        /// <summary>
        /// Skips the confirmation buttons when updating the file path, immediately updating the value when a change is made.
        /// </summary>
        NoConfirmation = 1,
        /// <summary>
        /// If set, will show additional warnings in case of potential issues with ingame behavior.
        /// </summary>
        IsPathForIngame = 2,
        /// <summary>
        /// When set, path is expected to be a target path (appsystem/stm/texture.tex.71567213).
        /// Otherwise, path is expected to be a resource path (appsystem/stm/texture.tex).
        /// </summary>
        UseTargetPath = 4,
        /// <summary>
        /// Disable warnings for potentially invalid file formats.
        /// </summary>
        DisableFormatWarning = 8,
        /// <summary>
        /// Hide file content preview / dropdown button.
        /// </summary>
        HideContentPreview = 16,
        /// <summary>
        /// Hide the "Open in new window" button.
        /// </summary>
        HideOpenInWindow = 32,

        IngameDefault = IsPathForIngame,
        IngameDefaultNoConfirm = IsPathForIngame|NoConfirmation,
        EditorOnly = UseTargetPath|NoConfirmation|DisableFormatWarning|HideContentPreview,
        EditorOnlyConfirmed = UseTargetPath|DisableFormatWarning|HideContentPreview,
    }

    public ResourcePathPicker()
    {
        FileFormats = [];
    }

    public ResourcePathPicker(ContentWorkspace? ws, params KnownFileFormats[] allowedFormats)
    {
        workspace = ws;
        var isKnownFormats = (allowedFormats.Length > 1 || allowedFormats.Length == 1 && allowedFormats[0] != KnownFileFormats.Unknown);
        FileFormats = isKnownFormats ? allowedFormats : [];
        if (ws != null && isKnownFormats) {
            var reFormats = allowedFormats.SelectMany(format => ws.Env
                .GetFileExtensionsForFormat(format)
                .Select(ext => new FileFilter(format.ToString(), [$"{ext}.*"])))
                .ToArray();

            var combinedFilter = reFormats.SelectMany(x => x.extensions)
                .Distinct()
                .ToArray();

            if (combinedFilter.Length > 1) {
                FileExtensionFilter = reFormats
                    .Prepend(new FileFilter("Any supported file", combinedFilter))
                    .ToArray();
            } else {
                FileExtensionFilter = reFormats;
            }
        }
    }

    public ResourcePathPicker(ContentWorkspace? ws, FileFilter[] additionalFilters, params KnownFileFormats[] allowedFormats)
    {
        workspace = ws;
        var isKnownFormats = (allowedFormats.Length > 1 || allowedFormats.Length == 1 && allowedFormats[0] != KnownFileFormats.Unknown);
        FileFormats = isKnownFormats ? allowedFormats : [];
        if (ws != null && isKnownFormats) {
            var reFormats = allowedFormats.SelectMany(format => ws.Env
                .GetFileExtensionsForFormat(format)
                .Select(ext => new FileFilter(format.ToString(), [$"{ext}.*"])))
                .ToArray();

            var combinedFilter = reFormats.SelectMany(x => x.extensions)
                .Concat(additionalFilters.SelectMany(x => x.extensions))
                .Distinct()
                .ToArray();

            if (combinedFilter.Length > 1 && !additionalFilters.Any(f => f.extensions.Order().SequenceEqual(combinedFilter.Order()))) {
                FileExtensionFilter = reFormats
                    .Prepend(new FileFilter("Any supported file", combinedFilter))
                    .Concat(additionalFilters)
                    .ToArray();
            } else {
                FileExtensionFilter = reFormats
                    .Concat(additionalFilters)
                    .ToArray();
            }

        } else {
            FileExtensionFilter = additionalFilters;
        }
    }

    public ResourcePathPicker(ContentWorkspace? ws, RszField field)
        : this(ws, Workspace.GetFormatIncludingSubtypes(TypeCache.GetResourceFormat(field.original_type)))
    {
    }

    public void OnIMGUI(UIContext context)
    {
        var currentPath = context.Get<string>();
        var newPath = context.InitFilterDefault(currentPath);
        var ws = workspace ??= context.GetWorkspace();
        var wnd = context.GetNativeWindow();
        var allowPreview = !Flags.HasFlag(PathPickerFlags.HideContentPreview);
        var showPreview = allowPreview && context.StateBool;

        var w = ImGui.CalcItemWidth();
        ImGui.PushID(context.label);

        var x = ImGui.GetCursorPosX();
        if (!Flags.HasFlag(PathPickerFlags.HideOpenInWindow)) {
            ImGui.BeginDisabled(string.IsNullOrEmpty(currentPath) && ws != null);
            if (ImGui.Button($"{AppIcons.SI_WindowOpenNew}")) {
                if (ws!.ResourceManager.TryResolveGameFile(currentPath, out var handle)) {
                    EditorWindow.CurrentWindow?.AddFileEditor(handle, context);
                } else {
                    Logger.Warn("Failed to open file " + currentPath);
                }
            }
            ImguiHelpers.Tooltip(Lang.General.OpenInNewWindow);
            ImGui.SameLine();
            ImGui.EndDisabled();
        }

        if (allowPreview) {
            if (ImguiHelpers.ToggleButton($"{AppIcons.Eye}", ref showPreview, Colors.IconActive)) {
                context.StateBool = showPreview;
            }
            ImguiHelpers.Tooltip(Lang.General.PreviewFile);
            ImGui.SameLine();
        }

        var x2 = ImGui.GetCursorPosX();
        ImGui.SetNextItemWidth(w - (x2 - x));
        ImGui.PopID();

        var changed = Show(context.label, ref currentPath, ref newPath, ref context.ClassnameFilter, ws!, FileFormats, FileExtensionFilter ?? [], Flags, (nativePath) => {
            wnd?.InvokeFromUIThread(() => {
                ApplyPathChange(context, nativePath, wnd);
            });
        });
        if (changed) {
            context.Changed = false;
            context.Filter = currentPath ?? "";
            ApplyPathChange(context, currentPath ?? "");
        } else {
            context.Filter = newPath;
        }
        if (showPreview) {
            if (string.IsNullOrEmpty(currentPath)) {
                ImGui.TextColored(Colors.Note, "File is empty. Enter a valid file path.");
            } else {
                if (context.children.Count == 0) {
                    context.AddChild("", this, new EmbeddedFileHandle(), getter: c => c.parent?.Get<string>() ?? context.Get<string>());
                }
                ImGui.Spacing();
                context.ShowChildrenUI();
            }
        }
    }

    public static bool Show(
        ReadOnlySpan<byte> label,
        ref string currentPath,
        ref string pendingPath,
        ref string searchFilter,
        ContentWorkspace workspace,
        KnownFileFormats[] formats,
        FileFilter[] fileFilters,
        PathPickerFlags flags,
        Action<string>? delayedSaveCallback = null)
    {
        ImGui.PushID(label);
        if (flags.HasFlag(PathPickerFlags.NoConfirmation)) {
            pendingPath = currentPath;
        } else {
            pendingPath ??= currentPath;
        }
        var changed = false;
        var spos = ImGui.GetCursorScreenPos();
        var w = ImGui.CalcItemWidth();
        if (AppImguiHelpers.InputFilepath(label, ref pendingPath, fileFilters, allowOverlap: true)) {
            if (flags.HasFlag(PathPickerFlags.NoConfirmation)) {
                changed = true;
                currentPath = pendingPath;
            }
        }

        if (ImGui.BeginPopupContextItem()) {
            if (!string.IsNullOrWhiteSpace(pendingPath) && ImGui.Selectable(UiText.Label("Open file"))) {
                ImGui.CloseCurrentPopup();
                if (workspace.ResourceManager.TryResolveGameFile(currentPath, out var newFileHandle)) {
                    EditorWindow.CurrentWindow?.AddFileEditor(newFileHandle);
                } else {
                    Logger.Error("Failed to load file: " + currentPath);
                }
            }
            if (!string.IsNullOrWhiteSpace(pendingPath) && ImGui.Selectable(UiText.Label("Extract file ..."))) {
                ImGui.CloseCurrentPopup();
                var resolvedPath = workspace.Env.ResolveFilepath(currentPath);
                if (resolvedPath == null) {
                    Logger.Error("File not found: " + currentPath);
                } else {
                    PlatformUtils.ShowSaveFileDialog(
                        initialFile: Path.GetFileName(resolvedPath),
                        filters: [new FileFilter(PathUtils.ParseFileFormat(currentPath).format, currentPath)],
                        callback: (outpath) => {
                            using var file = workspace.Env.FindSingleFile(resolvedPath);
                            using var outfs = File.Create(outpath);
                            file?.CopyTo(outfs);
                        });
                }
            }
            if (workspace.CurrentBundle != null) {
                var saveToB = ImGui.Selectable(Lang.Buttons.SaveToBundle);
                var saveBundleNew = ImGui.Selectable(Lang.Buttons.SaveToBundleNewFile);
                if (saveToB || saveBundleNew) {
                    if (workspace.ResourceManager.TryResolveGameFile(currentPath, out var file)) {
                        var wnd = EditorWindow.CurrentWindow!;
                        SaveFileToBundle(workspace, file, (savePath, localPath, nativePath) => {
                            if (!file.Save(workspace, savePath)) return false;

                            Logger.Info("File saved to " + savePath);
                            delayedSaveCallback?.Invoke(nativePath);
                            return true;
                        }, useNewTargetPath: saveBundleNew);
                    } else {
                        Logger.Error("File could not be found!");
                    }
                }
            }
            if (ImGui.Selectable(UiText.Label("Find files ..."))) {
                var exts = fileFilters ?? [];
                var extRegex = string.Join("|", exts.SelectMany(e => e.extensions).Distinct()).Replace(".*", "");
                if (exts.Length == 0) {
                    EditorWindow.CurrentWindow!.AddSubwindow(new PakBrowser(workspace, null));
                } else {
                    if (exts.Length > 1) {
                        extRegex = "(?:" + extRegex + ")";
                    }
                    var pattern = workspace.Env.BasePath + "**\\." + extRegex + "\\.**";
                    EditorWindow.CurrentWindow!.AddSubwindow(new PakBrowser(workspace, null) { CurrentDir = pattern });
                }
            }
            ImGui.EndPopup();
        }

        if ((ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem | ImGuiHoveredFlags.AllowWhenOverlappedByItem) || ImGui.IsPopupOpen("Suggestions"))) {
            var bundleFiles = workspace.ResourceManager.GetBundleFilesByFormats(formats);
            if (bundleFiles.Any()) {
                var rect = ImGui.GetItemRectSize();
                var buttonWidth = ImGui.CalcTextSize($"{AppIcons.SI_FolderBrowse}").X + ImGui.GetStyle().ItemSpacing.X;
                var buttonMargin = ImGui.GetStyle().FramePadding.X * 2;
                rect.X = w - ImGui.GetFrameHeight();
                ImGui.SameLine();
                ImGui.SetCursorScreenPos(spos + new Vector2(rect.X, 0));
                if (ImGui.ArrowButton("##btnSuggest"u8, ImGuiDir.Down)) {
                    ImGui.OpenPopup("Suggestions"u8);
                }
                ImGui.SetNextWindowPos(new Vector2(spos.X + buttonWidth + buttonMargin, spos.Y + rect.Y));
                ImGui.SetNextWindowSizeConstraints(new Vector2(rect.X - buttonMargin, ImGui.GetTextLineHeightWithSpacing() * 5), new Vector2(float.MaxValue));
                if (ImGui.BeginPopup("Suggestions"u8)) {
                    ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
                    if (ImGui.IsWindowAppearing()) ImGui.SetKeyboardFocusHere();
                    ImGui.InputTextWithHint("##Filter"u8, UiText.F($"{AppIcons.Search} Filter"), ref searchFilter, 100);

                    ImGui.SeparatorText(UiText.Utf8("Suggestions from active bundle"));
                    ImGui.SetNextWindowSizeConstraints(new Vector2(0, 0), new Vector2(float.MaxValue, 600));
                    ImGui.BeginChild("##contents"u8, new Vector2(0, 0), ImGuiChildFlags.AutoResizeY);
                    bool matchedAny = false;
                    foreach (var suggest in bundleFiles) {
                        var suggestDisplay = flags.HasFlag(PathPickerFlags.UseTargetPath) ? suggest : workspace.Env.GetResourcePath(suggest).ToString();
                        if (!string.IsNullOrEmpty(searchFilter) && !suggestDisplay.Contains(searchFilter)) continue;
                        if (flags.HasFlag(PathPickerFlags.IsPathForIngame) && suggestDisplay.StartsWith("streaming/", StringComparison.OrdinalIgnoreCase)) continue;

                        matchedAny |= true;
                        var isCurrent = suggestDisplay.Equals(currentPath, StringComparison.OrdinalIgnoreCase);
                        if (ImGui.Selectable(suggestDisplay, isCurrent)) {
                            currentPath = pendingPath = suggestDisplay;
                            changed = true;
                            ImGui.CloseCurrentPopup();
                        }

                        if (isCurrent && ImGui.IsWindowAppearing()) ImGui.SetScrollHereY();
                    }
                    if (!matchedAny) {
                        ImGui.TextColored(Colors.Faded, UiText.Utf8("No matching results"));
                    }
                    ImGui.EndChild();
                    ImGui.EndPopup();
                }
            }
        }

        if (!flags.HasFlag(PathPickerFlags.NoConfirmation) && pendingPath != currentPath && (!string.IsNullOrEmpty(pendingPath) || !string.IsNullOrEmpty(currentPath))) {
            if (ImGui.Button(UiText.Label("Update path"))) {
                currentPath = pendingPath;
                changed = true;
            }
            if (ImguiHelpers.SameLine() && ImGui.Button(UiText.Label("Cancel change"))) {
                pendingPath = currentPath ?? "";
                changed = true;
            }
        }

        // validate resource file paths
        if (flags.HasFlag(PathPickerFlags.IsPathForIngame) && !flags.HasFlag(PathPickerFlags.UseTargetPath)) {
            if ((Path.IsPathFullyQualified(pendingPath) || PathUtils.ParseFileFormat(pendingPath).version != -1 || pendingPath.Contains("natives/"))) {
                ImGuiT.TextColored(Colors.Warning, "The given file path may not resolve properly ingame.\nEnsure it's an internal path (without the natives/stm/ part and no file extension version)");
            }
        }

        if (!flags.HasFlag(PathPickerFlags.DisableFormatWarning) && formats.Length > 0 && fileFilters?.Length > 0 && !string.IsNullOrEmpty(currentPath)) {
            var parsed = PathUtils.ParseFileFormat(pendingPath);
            if (!formats.Contains(parsed.format)) {
                ImGui.TextColored(Colors.Warning, UiText.T("The file may be an incorrect type. Expected file types: ") + string.Join(", ", fileFilters.SelectMany(x => x.extensions)).Replace(".*", ""));
            }
        }

        ImGui.PopID();
        return changed;
    }

    private void ApplyPathChange(UIContext context, string newPath, WindowBase? window = null)
    {
        newPath = newPath.NormalizeFilepath();
        if (!Flags.HasFlag(PathPickerFlags.IsPathForIngame)) {
            UndoRedo.RecordSet(context, newPath, window);
            UndoRedo.AttachCallbackToLastAction(UndoRedo.CallbackType.Both, () => context.Filter = context.Get<string>());
            context.Filter = newPath;
            return;
        }

        var workspace = context.GetWorkspace()!;
        if (Path.IsPathRooted(newPath)) {
            newPath = PathUtils.GetTargetFromFullFilepath(newPath) ?? newPath;
        }

        if (Flags.HasFlag(PathPickerFlags.UseTargetPath)) {
            newPath = workspace.Env.GetTargetPath(newPath);
        } else {
            newPath = workspace.Env.GetResourcePath(newPath).ToString();
        }

        UndoRedo.RecordSet(context, newPath, window);
        UndoRedo.AttachCallbackToLastAction(UndoRedo.CallbackType.Both, () => context.Filter = context.Get<string>());
        context.Filter = newPath;
    }

    public delegate bool BundleSaveFileCallback(string savePath, string localPath, string targetPath);
    public delegate void BundleSaveFileCallbackVoid(string savePath, string localPath, string targetPath);

    public static void ShowSaveToBundle(IFileLoader loader, IResourceFile resource, ContentWorkspace workspace, string initialFilename, string? nativePath = null, BundleSaveFileCallbackVoid? callback = null)
    {
        if (!string.IsNullOrEmpty(nativePath) && !Path.IsPathFullyQualified(initialFilename) && !initialFilename.IsNativePath()) nativePath = Path.Combine(Path.GetDirectoryName(nativePath)!, initialFilename).NormalizeFilepath();

        var tempHandle = FileHandle.CreateEmbedded(loader, resource, initialFilename, nativePath);

        ResourcePathPicker.SaveFileToBundle(workspace, tempHandle, (savePath, localPath, nativePath) => {
            var saveSuccess = tempHandle.Save(workspace, savePath);
            callback?.Invoke(savePath, localPath, nativePath);
            return saveSuccess;
        });
    }

    public static void SaveFileToBundle(ContentWorkspace workspace, FileHandle file, BundleSaveFileCallback saveCallback, bool closeFile = true, bool useNewTargetPath = false)
    {
        var bundle = workspace.CurrentBundle;
        if (bundle == null) {
            Logger.Error("Can't save file - no active bundle");
            return;
        }

        var fn = file.Filename.ToString();
        var bundleFolder = workspace.BundleManager.GetBundleFolder(bundle);
        var targetFilepath = workspace.Env.RemoveBasePath(file.TargetPath ?? PathUtils.GetTargetFromFullFilepath(file.Filepath) ?? fn).ToString();
        var localFilepath = fn;
        string suggestedSavePath;
        if (AppConfig.Instance.BundleDefaultSaveFullPath) {
            localFilepath = workspace.Env.PrependBasePath(targetFilepath);
            suggestedSavePath = Path.Combine(bundleFolder, localFilepath);
        } else {
            suggestedSavePath = Path.Combine(bundleFolder, localFilepath);
            if (File.Exists(suggestedSavePath)) {
                localFilepath = targetFilepath;
                suggestedSavePath = Path.Combine(bundleFolder, localFilepath);
                Logger.Warn($"The file {suggestedSavePath} already exists, defaulting to the full file path instead.");
            }
        }
        var orgFilename = Path.GetFileName(suggestedSavePath);
        var saveFolder = Path.GetDirectoryName(suggestedSavePath)!;
        if (!Directory.Exists(saveFolder)) {
            Directory.CreateDirectory(saveFolder);
        }
        PlatformUtils.ShowSaveFileDialog((path) => {
            path = path.NormalizeFilepath();
            if (!path.StartsWith(bundleFolder)) {
                Logger.Error("Chosen filepath is not inside the bundle folder! Use Save As instead if it was intentional.");
                return;
            }
            localFilepath = path.Replace(bundleFolder, "").TrimStart('/').ToString();
            var newFilename = Path.GetFileName(path);

            if (File.Exists(path)) {
                Logger.Info($"Target bundle file {path} already exists, replacing it.");
            }

            if (useNewTargetPath) {
                targetFilepath = PathUtils.RemovePlatformPrefix(localFilepath).ToString();
            }

            var customBasePath = AppConfig.Instance.BundleCustomBaseTargetPath.Get()?
                .Replace("{AUTHOR}", bundle.Author)
                .Replace("{BUNDLE_NAME}", bundle.Name)
                .NormalizeFilepath()
                .Trim('/');

            if (!string.IsNullOrEmpty(customBasePath) && (useNewTargetPath || file.TargetPath == null)) {
                targetFilepath = Path.Combine(customBasePath, PathUtils.RemovePlatformPrefix(localFilepath).ToString()).NormalizeFilepath();
            }

            if (bundle.TryFindResourceByLocalPath(localFilepath, out var previousListing) && previousListing.Target != targetFilepath) {
                Logger.Info($"File is already stored in the bundle.json. Re-using existing file's target path.");
                targetFilepath = previousListing.Target;
            }

            if (!saveCallback.Invoke(path, localFilepath, targetFilepath)) {
                Logger.Error("Failed to save file to bundle in path " + localFilepath);
                return;
            }

            if (useNewTargetPath) {
                workspace.UI.ShowMessage(UiText.F($"Saved as new file to bundle with target path:\n{targetFilepath}\nPath can be modified through the Bundle Manager"));
            }

            if (!bundle.ContainsResource(targetFilepath)) {
                bundle.AddResource(localFilepath, targetFilepath, file.Format.format.IsDefaultReplacedBundleResource());
                workspace.Env.ResetListFile();
            }

            bundle.Save();
            if (closeFile && file.References.Count == 0) {
                workspace.ResourceManager.CloseFile(file);
            }
        }, suggestedSavePath);
    }
}

public class ResourceListPathPicker : ListHandlerTyped<string>
{
    private ContentWorkspace? ws;
    private KnownFileFormats[] allowedFormats;

    public ResourceListPathPicker(ContentWorkspace? ws, params KnownFileFormats[] allowedFormats)
    {
        this.ws = ws;
        this.allowedFormats = allowedFormats;
    }

    protected override UIContext CreateElementContext(UIContext context, IList list, int elementIndex)
    {
        var ctx = WindowHandlerFactory.CreateListElementContext(context, elementIndex);
        ctx.uiHandler = new ResourcePathPicker(ws, allowedFormats);
        return ctx;
    }
}
