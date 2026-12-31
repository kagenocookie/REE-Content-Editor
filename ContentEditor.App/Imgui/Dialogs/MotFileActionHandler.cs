using System.Numerics;
using ContentEditor.App.ImguiHandling;
using ContentEditor.App.Windowing;
using ContentEditor.Core;
using ContentPatcher;
using ReeLib;
using ReeLib.Common;

namespace ContentEditor.App.Widgets;

internal class MotFileActionHandler(IObjectUIHandler inner) : IObjectUIHandler
{
    private MotlistRetargetWindow? retargetWindow;

    public void OnIMGUI(UIContext context)
    {
        var show = ImguiHelpers.TreeNodeSuffix(context.label, context.GetRaw()?.ToString() ?? string.Empty);
        if (ImGui.BeginPopupContextItem(context.label)) {
            if (ShowContextMenuItems(context)) {
                ImGui.CloseCurrentPopup();
            }
            ImGui.EndPopup();
        }
        if (show) {
            inner.OnIMGUI(context);
            ImGui.TreePop();
        }
        if (retargetWindow?.Show() == false) {
            retargetWindow = null;
        }
    }

    private bool ShowContextMenuItems(UIContext context)
    {
        if (ImGui.Selectable(UiText.Label("Copy motion data"))) {
            var mot = context.Get<MotFileBase>();
            MotionDataResource motData;
            if (mot is MotFile mf) {
                motData = new MotionDataResource(mf);
            } else {
                Logger.Error("Unsupported mot type");
                return true;
            }

            var ws = context.GetWorkspace();
            if (Logger.ErrorIf(ws == null)) return true;
            // try and add a failsafe in case somehow the paste later fails for reasons unknown
            motData.VerificationId = VirtualClipboard.Store(motData);
            EditorWindow.CurrentWindow?.CopyToClipboard(motData.ToJsonString(ws.Env), "Copied motion " + motData.MotName + " to clipboard (JSON)");
            return true;
        }

        var clipData = EditorWindow.CurrentWindow?.GetClipboard();
        if (!string.IsNullOrEmpty(clipData)) {
            var paste = ImGui.Selectable(UiText.Label("Paste motion data"));
            var pasteExtra = ImGui.Selectable(UiText.Label("Paste motion data (Customize) ..."));
            paste = paste || pasteExtra;
            if (paste) {
                if (MotionDataResource.TryDeserialize(clipData, out var motData, out var error)) {
                    // TODO motpack support
                    var editor = (FileEditor?)context.GetEditor<MotlistEditor>() ?? (FileEditor?)context.GetEditor<MotFileEditor>() ?? context.GetEditor<MotpackEditor>();
                    var file = editor?.Handle;
                    if (Logger.ErrorIf(file == null, "Could not find parent motion file")) return true;

                    var prevMot = context.Get<MotFileBase>();
                    MotFileBase? newMot = null;
                    try {
                        if (VirtualClipboard.TryGetById<MotionDataResource>(motData.VerificationId, out var originalMotData)) {
                            newMot = originalMotData.ToMotFile();
                        }
                    } catch (Exception e) {
                        // ignore, try failsafe
                        Logger.Debug($"Virtual clipboard data is invalid ({e.Message})");
                    }

                    if (newMot == null) {
                        try {
                            newMot = motData.ToMotFile()!;
                            if (newMot == null) throw new NullReferenceException("Deserialized file is null");
                        } catch (Exception e) {
                            Logger.Warn($"Pasted data is invalid ({e.Message})");
                            return true;
                        }
                    }

                    if (newMot == null) return true;

                    if (pasteExtra) {
                        retargetWindow = new MotlistRetargetWindow(file, prevMot, newMot, editor);
                    } else {
                        ConfirmPaste(file, prevMot, newMot, editor, false, false, false, false);
                    }
                } else {
                    Logger.Error("Failed to deserialize motion data: " + error);
                }
                return true;
            }
        }

        if (ImGui.Selectable(UiText.Label("Retargeting ..."))) {
            var editor = (FileEditor?)context.GetEditor<MotlistEditor>() ?? (FileEditor?)context.GetEditor<MotFileEditor>() ?? context.GetEditor<MotpackEditor>();
            var file = editor?.Handle;
            if (Logger.ErrorIf(file == null, "Could not find parent motion file")) return true;
            var mot = context.Get<MotFileBase>();
            retargetWindow = new MotlistRetargetWindow(file, mot, mot, editor);
        }

        if (ImGui.Selectable(UiText.Label("Save as single mot ..."))) {
            var mot = context.Get<MotFileBase>();
            var ext = "mot." + (int)((mot as MotFile)?.Header.version ?? 0);
            PlatformUtils.ShowSaveFileDialog((path) => {
                mot.WriteTo(path);
            }, filters: new FileFilter("MOT file", ext));
        }

        return false;
    }

    private class MotlistRetargetWindow(FileHandle file, MotFileBase replacedFile, MotFileBase newFile, FileEditor? editor)
    {
        public static readonly string WindowName = "Motion Paste Settings";
        private bool hasShown;

        private Dictionary<string, MotRetargetConfig> configs = null!;
        private string[] MapTypes = [];

        private string selectedArmatureType = "";
        private string sourceType = "";
        private string targetRenameConfig = "";
        // private string parentRemapType = "";
        private bool mapToBone1;

        private static string? lastSelectedType;
        private static string? lastSelectedSource;
        private static string? lastSelectedTarget;

        private void LoadConfigs()
        {
            var path = Path.Combine(AppContext.BaseDirectory, "configs/mot_retargeting");
            configs = RetargetDesigner.LoadRetargetingConfigs();
            selectedArmatureType = lastSelectedType ?? "";
            sourceType = lastSelectedSource ?? "";
            targetRenameConfig = lastSelectedTarget ?? "";
            MapTypes = configs.Select(c => c.Key).Distinct().ToArray();
        }

        private bool overwriteBoneList;
        private bool maintainExistingChannelsOnly;
        private bool copyBehaviorClips;
        private bool removeExistingBehaviorClips;
        private bool copyOnlyBehaviorClips;

        public bool Show()
        {
            if (!hasShown) {
                hasShown = true;
                LoadConfigs();
                ImGui.OpenPopup(UiText.Label(WindowName));
            }

            var keepShowing = true;
            ImGui.PushStyleColor(ImGuiCol.ModalWindowDimBg, ImguiHelpers.GetColor(ImGuiCol.ModalWindowDimBg) with { W = 0.5f });
            if (ImGui.BeginPopupModal(UiText.Label(WindowName), ImGuiWindowFlags.AlwaysAutoResize)) {
                if (newFile == replacedFile) {
                    ImGui.Text(UiText.T("Retarget mot ") + newFile);
                } else {
                    ImGui.Text(UiText.T("Attempting to paste mot ") + newFile + UiText.T(" over mot ") + replacedFile);
                }
                ImGui.Spacing();
                ImGui.Spacing();
                ImGui.Spacing();

                ImGuiT.SeparatorText("Additional options");
                ImGui.Checkbox(UiText.Label("Only paste already existing channels"), ref maintainExistingChannelsOnly);
                ImguiHelpers.Tooltip("Only channels that already exist in the target motion will be kept, while the rest are ignored.\nCan be used to make pure edits and avoid modifying bones that should not be modified by the animation.");
                ImGui.Checkbox(UiText.Label("Add all source mot file behavior clips"), ref copyBehaviorClips);
                if (copyBehaviorClips) {
                    ImGui.Checkbox(UiText.Label("Remove all behavior clips from the target mot file (fully replace with copied)"), ref removeExistingBehaviorClips);
                    ImGui.Checkbox(UiText.Label("Copy only behavior clips (ignore animation)"), ref copyOnlyBehaviorClips);
                }
                if (newFile != replacedFile) {
                    if (newFile is MotFile m1 && replacedFile is MotFile m2 && !m1.Bones.Select(b => b.boneHash).Order().SequenceEqual(m2.Bones.Select(x => x.boneHash).Order())) {
                        ImGui.Checkbox(UiText.Label("Overwrite bone list"), ref overwriteBoneList);
                        ImGuiT.TextColored(Colors.Note, "The bone list between the two animations is different. This option will overwrite the target bone list with the source one.");
                        if (MotlistFile.HasSharedBoneList(m2.Header.version)) {
                            ImGuiT.TextColored(Colors.Danger, "The target mot's file format version only contains one set of bones for all animations in the motlist.");
                            ImGuiT.TextColored(Colors.Danger, "Replacing it may affect other animations. When using this, make sure all the required bones are present in the source mesh.");
                        }
                    }
                }

                ImGuiT.SeparatorText("Skeleton adjustments");
                if (ImguiHelpers.ValueCombo(UiText.Label("Armature Type"), MapTypes, MapTypes, ref selectedArmatureType)) {
                    lastSelectedType = selectedArmatureType;
                }

                if (!string.IsNullOrEmpty(selectedArmatureType) && configs.TryGetValue(selectedArmatureType, out var config)) {
                    var renameSourceGames = config.Renames.SelectMany(r => r.Version1).Concat(config.Renames.SelectMany(r => r.Version2)).Distinct().ToArray();
                    if (renameSourceGames.Length == 0) {
                        ImGuiT.TextColored(Colors.Info, "No rename configs available for selected armature type");
                    } else {
                        ImGuiT.SeparatorText("Bone name remapping");
                        if (ImguiHelpers.ValueCombo(UiText.Label("Source"), renameSourceGames, renameSourceGames, ref sourceType)) {
                            lastSelectedSource = sourceType;
                        }
                        if (ImGui.IsItemHovered()) ImGuiT.SetItemTooltip("Select the game from which the clip was copied from");
                        if (!string.IsNullOrEmpty(sourceType)) {
                            var targets = new List<string>();
                            foreach (var c in config.Renames) {
                                if (c.Version1.Contains(sourceType) || c.Version2.Contains(sourceType)) targets.Add(c.Name);
                            }

                            var targetsArray = targets.Distinct().ToArray();
                            if (ImguiHelpers.ValueCombo(UiText.Label("Remap Config"), targetsArray, targetsArray, ref targetRenameConfig)) {
                                lastSelectedTarget = targetRenameConfig;
                            }

                            var remapConfig = config.Renames.FirstOrDefault(r => r.Name == targetRenameConfig);
                            if (remapConfig?.Version1.Contains(sourceType) == true && remapConfig?.Version2.Contains(sourceType) == true) {
                                ImGui.Checkbox(UiText.Label("Map from bone set 2 to set 1"), ref mapToBone1);
                                if (ImGui.IsItemHovered()) ImGuiT.SetItemTooltip("The selected configuration can work within the same game, you need to choose which name transfer to use");
                            } else {
                                mapToBone1 = false;
                            }
                            if (!string.IsNullOrEmpty(targetRenameConfig) && targetsArray.Contains(targetRenameConfig) && remapConfig != null && ImGui.Button(UiText.Label("Execute Rename"))) {
                                ExecuteRename(remapConfig, sourceType, mapToBone1 ? 1 : 2);
                            }
                        }
                    }
                    // var parentOptions = config.Parents.Select(p => p.Name).Distinct().ToArray();
                    // if (parentOptions.Length == 0) {
                    //     ImGui.TextColored(Colors.Info, "No remap configs available for selected armature type");
                    // } else {
                    //     ImGui.SeparatorText("Bone parent remapping");

                    //     ImguiHelpers.ValueCombo("Parent remap config", parentOptions, parentOptions, ref parentRemapType);
                    //     if (!string.IsNullOrEmpty(parentRemapType) && ImGui.Button("Execute Reparenting")) {
                    //         var remapConfig = config.Parents.FirstOrDefault(p => p.Name == parentRemapType);
                    //         if (remapConfig != null) {
                    //             ExecuteRemapParents(remapConfig);
                    //         }
                    //     }
                    // }
                }

                ImGui.Spacing();
                ImGui.Separator();
                ImGui.Spacing();
                if (replacedFile == newFile) {
                    if (ImGuiT.Button("Close")) {
                        keepShowing = false;
                    }
                } else {
                    if (motPreviewContext == null) {
                        motPreviewContext = UIContext.CreateRootContext("File preview", newFile);
                        motPreviewContext.uiHandler = new UIHandlerWorkspaceWrapper(new MotFileHandler(), editor?.Context.GetWorkspace()!);
                    }
                    if (ImGui.TreeNode(UiText.Label("MOT preview"))) {
                        motPreviewContext.ShowUI();
                        ImGui.TreePop();
                    }
                    ImGui.Spacing();
                    ImGui.Separator();
                    ImguiHelpers.TextColoredWrapped(Colors.Note, UiText.Utf8("Mot replacement does not support undo/redo. If you need to revert applied changes, reopen the file or restore it from a backup."));

                    ImGui.Spacing();
                    if (ImGui.Button(UiText.Label("Confirm Replace"), new Vector2(170, 0))) {
                        if (replacedFile != newFile) {
                            if (copyBehaviorClips && copyOnlyBehaviorClips) {
                                if (replacedFile is MotFile mf1 && newFile is MotFile mf2) {
                                    if (removeExistingBehaviorClips) mf1.Clips.Clear();
                                    mf1.Clips.AddRange(mf2.Clips);
                                } else {
                                    Logger.Error("Clip copy not supported for the given mot file types");
                                }
                            } else {
                                ConfirmPaste(file, replacedFile, newFile, editor, overwriteBoneList, maintainExistingChannelsOnly, copyBehaviorClips, removeExistingBehaviorClips);
                            }
                        }
                        keepShowing = false;
                    }
                    ImGui.SameLine();
                    if (ImGui.Button(UiText.Label("Cancel"), new Vector2(170, 0))) {
                        keepShowing = false;
                    }
                }

                if (!keepShowing) ImGui.CloseCurrentPopup();
                ImGui.EndPopup();
            }
            ImGui.PopStyleColor();
            return keepShowing;
        }

        private UIContext? motPreviewContext;

        private void ExecuteRename(MotRetargetNamesConfig remapConfig, string source, int directionTieBreaker)
        {
            if (newFile is MotFile mot) {
                var renames = RetargetDesigner.ExecuteRemap(mot, remapConfig, source, directionTieBreaker);
                Logger.Info($"Renamed {renames.Count} bones:\n" + string.Join("\n", renames));
                motPreviewContext = null;
            }
        }

        private void ExecuteRemapParents(MotRetargetParentsConfig remapConfig)
        {
            // TODO do we need to worry about bone indices?
            // NOTE: we're not modifying the mot.Bones/mot.RootBones - most motlist versions only have the list on mot 1
            // which also means that there's no point in reparenting anything here
            // may be used for offset adjustments later
            var boneHashes = remapConfig.Parents.ToDictionary(kv => MurMur3HashUtils.GetHash(kv.Key), kv => kv.Value);
            var renames = new List<string>();

            if (newFile is MotFile mot) {
                if (mot.Bones.Count == 0) {
                    Logger.Error("Mot file contains no bone data");
                    return;
                }

                foreach (var bone in mot.Bones) {
                    if (bone.boneName != null && remapConfig.Parents.TryGetValue(bone.boneName, out var newName) || boneHashes.TryGetValue(bone.boneHash, out newName)) {
                        renames.Add((bone.boneName ?? bone.boneHash.ToString()) + " => " + newName);
                        // bone.boneName = newName;
                        // bone.boneHash = MurMur3HashUtils.GetHash(newName);
                    }
                }

                foreach (var clip in mot.BoneClips) {
                    if (clip.ClipHeader.boneName != null && remapConfig.Parents.TryGetValue(clip.ClipHeader.boneName, out var newName) || boneHashes.TryGetValue(clip.ClipHeader.boneHash, out newName)) {
                        renames.Add((clip.ClipHeader.boneName ?? clip.ClipHeader.boneHash.ToString()) + " => " + newName);
                        clip.ClipHeader.boneName = newName;
                        clip.ClipHeader.boneHash = MurMur3HashUtils.GetHash(newName);
                    }
                }
            }
        }
    }

    internal static void ConfirmPaste(
        FileHandle targetFile,
        MotFileBase prevMot,
        MotFileBase newMot,
        FileEditor? editor,
        bool replaceBoneList,
        bool maintainExistingChannelsOnly,
        bool copyBehaviorClips,
        bool removeExistingBehaviorClips)
    {
        if (newMot is MotFile motSrc && prevMot is MotFile motTarget) {
            // replace values, keep instance
            foreach (var clip in motTarget.BoneClips) {
                // ensure that for any names that were manually modified, the hashes also update to match
                if (!string.IsNullOrEmpty(clip.ClipHeader.boneName) && clip.ClipHeader.boneName != clip.ClipHeader.OriginalName) {
                    clip.ClipHeader.boneHash = MurMur3HashUtils.GetHash(clip.ClipHeader.boneName);
                }
            }
            motTarget.CopyValuesFrom(motSrc, copyBehaviorClips, replaceBoneList, maintainExistingChannelsOnly, replaceBehaviorClips: removeExistingBehaviorClips);
            var motlist = targetFile.Format.format == KnownFileFormats.MotionList ? targetFile.GetFile<MotlistFile>() : null;
            if (motlist != null) {
                // ensure unique name
                motTarget.Header.motName = motTarget.Header.motName
                    .GetUniqueName((newName) => motlist.MotFiles.Any(m => m != motTarget && m is MotFile mm && mm.Header.motName == newName));
            }
            targetFile.Modified = true;
            if (editor is MotlistEditor me) {
                me.RefreshUI();
            } else {
                editor?.Context.ResetState();
            }
        } else
        if (prevMot.GetType() != newMot.GetType()) {
            var motlist = targetFile.Format.format == KnownFileFormats.MotionList ? targetFile.GetFile<MotlistFile>() : null;
            if (motlist == null) {
                Logger.Error("Can't change individual motion file types outside of motlist");
                return;
            }
            motlist.ReplaceMotFile(prevMot, newMot);
            targetFile.Modified = true;
            if (editor is MotlistEditor me) {
                me.RefreshUI();
            } else {
                editor?.Context.ResetState();
            }
            return;
        } else {
            Logger.Error($"Mot types {prevMot.GetType().Name} and {newMot.GetType().Name} unsupported for paste");
        }
    }
}
