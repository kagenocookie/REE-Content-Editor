using System.Numerics;
using ContentEditor.App.ImguiHandling;
using ContentEditor.App.Internal;
using ContentEditor.App.Windowing;
using ContentEditor.Core;
using ContentEditor.Themes;
using ContentPatcher;
using ReeLib;
using ReeLib.Msg;

namespace ContentEditor.App;

public class SettingsWindowHandler : IWindowHandler, IKeepEnabledWhileSaving
{
    public string HandlerName => "Settings";
    public bool HasUnsavedChanges => false;
    public int FixedID => -10002;
    private WindowData data = null!;
    protected UIContext context = null!;
    private static readonly AppConfig config = AppConfig.Instance;
    private bool isShow = true;
    private int selectedGroup = -1;
    private int selectedSubGroup = -1;
    private static bool? _wasOriginallyAlphaBg;
    private static readonly string[] LogLevels = ["Debug", "Info", "Error"];
    private static readonly string[] DateFormats = ["DD/MM/YYYY [ EU ]", "MM/DD/YYYY [ US ]", "YYYY/MM/DD [ JP ]"];
    private string customGameNameInput = "", customGameFilepath = "";
    private static HashSet<string>? fullSupportedGames;
    // SILVER: If a tool has 2 or more settings, consider creating a separate tab.
    private enum SubGroupID
    {
        Preferences_General,
        Preferences_Editing,
        Preferences_Import,
        Preferences_Bundles,
        Display_General,
        Display_Theme,
        Display_MeshViewer,
        Hotkeys_Global,
        Hotkeys_PakBrowser,
        Hotkeys_MeshViewer,
        Hotkeys_TextureViewer,
        Hotkeys_Scene,
        Hotkeys_Camera,
        Hotkeys_UVSEditor,
        Games_ResidentEvil,
        Games_MonsterHunter,
        Games_Other,
        Games_Custom
    }
    private class SettingGroup
    {
        public required FixedString Name { get; set; }
        public List<SettingSubGroup> SubGroups { get; set; } = new();
    }
    private class SettingSubGroup
    {
        public required FixedString Name { get; set; }
        public required SubGroupID ID { get; set; }
    }

    private readonly List<SettingGroup> groups = new()
    {
        new SettingGroup { Name = Lang.Settings.Group_Preferences, SubGroups = {
                new SettingSubGroup { Name = Lang.Settings.Group_General, ID = SubGroupID.Preferences_General},
                new SettingSubGroup { Name = Lang.Settings.Group_Editing, ID = SubGroupID.Preferences_Editing},
                new SettingSubGroup { Name = Lang.Settings.Group_Import, ID = SubGroupID.Preferences_Import},
                new SettingSubGroup { Name = Lang.Settings.Group_Bundles, ID = SubGroupID.Preferences_Bundles},
            }
        },
        new SettingGroup { Name = Lang.Settings.Group_Display, SubGroups = {
                new SettingSubGroup { Name = Lang.Settings.Group_General, ID = SubGroupID.Display_General},
                new SettingSubGroup { Name = Lang.Settings.Group_Theme, ID = SubGroupID.Display_Theme},
                new SettingSubGroup { Name = Lang.Settings.Group_Mesh, ID = SubGroupID.Display_MeshViewer},
            }
        },
        new SettingGroup { Name = Lang.Settings.Group_Hotkeys, SubGroups = {
                new SettingSubGroup { Name = Lang.Settings.Group_Global, ID = SubGroupID.Hotkeys_Global},
                new SettingSubGroup { Name = Lang.Settings.Group_Camera, ID = SubGroupID.Hotkeys_Camera},
                new SettingSubGroup { Name = Lang.Settings.Group_Pak, ID = SubGroupID.Hotkeys_PakBrowser},
                new SettingSubGroup { Name = Lang.Settings.Group_Scene, ID = SubGroupID.Hotkeys_Scene},
                new SettingSubGroup { Name = Lang.Settings.Group_Mesh, ID = SubGroupID.Hotkeys_MeshViewer},
                new SettingSubGroup { Name = Lang.Settings.Group_Texture, ID = SubGroupID.Hotkeys_TextureViewer},
                new SettingSubGroup { Name = Lang.Settings.Group_UVS, ID = SubGroupID.Hotkeys_UVSEditor},
            }
        },
        new SettingGroup { Name = Lang.Settings.Group_Games, SubGroups = {
                new SettingSubGroup { Name = Lang.Settings.Group_Resident, ID = SubGroupID.Games_ResidentEvil},
                new SettingSubGroup { Name = Lang.Settings.Group_Monster, ID = SubGroupID.Games_MonsterHunter},
                new SettingSubGroup { Name = Lang.Settings.Group_Other, ID = SubGroupID.Games_Other},
                new SettingSubGroup { Name = Lang.Settings.Group_Custom, ID = SubGroupID.Games_Custom}
            }
        },
    };

    public void Init(UIContext context)
    {
        this.context = context;
        data = context.Get<WindowData>();
    }
    public void OnWindow() => this.ShowDefaultWindow(context);
    public void OnIMGUI()
    {
        fullSupportedGames ??= ResourceRepository.RemoteInfo.Resources.Where(kv => kv.Value.IsRSZFullySupported).Select(kv => kv.Key).ToHashSet();

        ShowSettingsMenu(ref isShow);
        if (!isShow) {
            EditorWindow.CurrentWindow?.CloseSubwindow(this);
        }
    }

    private void ShowSettingsMenu(ref bool isShow)
    {
        ImGui.BeginChild("GroupList"u8, new Vector2(200 * UI.UIScale, 0), ImGuiChildFlags.Borders);
        ShowGroupList();
        ImGui.EndChild();

        ImGui.SameLine();
        ImGui.BeginChild("SubGroupContent"u8, new Vector2(0, 0), ImGuiChildFlags.Borders);
        if (selectedGroup >= 0) {
            ShowSubGroupContent(groups[selectedGroup]);
        }
        ImGui.EndChild();
    }
    private void ShowGroupList()
    {
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(4, 4));
        ImGui.PushStyleVar(ImGuiStyleVar.IndentSpacing, 20);

        for (int i = 0; i < groups.Count; i++) {
            var group = groups[i];
            bool isGroupSelected = selectedGroup == i;

            ImGui.PushStyleColor(ImGuiCol.Text, isGroupSelected ? Colors.TextActive : ImguiHelpers.GetColor(ImGuiCol.Text));
            bool openSubGroup = ImGui.TreeNodeEx(group.Name, ImGuiTreeNodeFlags.SpanFullWidth | ImGuiTreeNodeFlags.OpenOnArrow | ImGuiTreeNodeFlags.FramePadding | (AppConfig.Instance.ExpandSettings ? ImGuiTreeNodeFlags.DefaultOpen : ImGuiTreeNodeFlags.None));
            ImGui.PopStyleColor();

            if (ImGui.IsItemClicked()) {
                selectedGroup = i;
                selectedSubGroup = 0;
            }

            if (openSubGroup) {
                for (int j = 0; j < group.SubGroups.Count; j++) {
                    var sub = group.SubGroups[j];
                    bool isSubSelected = isGroupSelected && selectedSubGroup == j;

                    ImGui.PushStyleColor(ImGuiCol.Text, isSubSelected ? Colors.TextActive : ImguiHelpers.GetColor(ImGuiCol.Text));
                    ImGui.Bullet();
                    ImGui.PopStyleColor();
                    ImGui.SameLine();
                    if (ImGui.Selectable(sub.Name)) {
                        selectedGroup = i;
                        selectedSubGroup = j;
                    }
                }
                ImGui.TreePop();
            }
            ImGui.Separator();
        }
        ImGui.PopStyleVar(2);
    }
    private void ShowSubGroupContent(SettingGroup group)
    {
        int tabsPerRow = Math.Max(1, (int)(ImGui.GetContentRegionAvail().X / 110));
        for (int row = 0; row < group.SubGroups.Count; row += tabsPerRow) {
            bool isOnThisRow = selectedSubGroup >= row && selectedSubGroup < row + tabsPerRow;
            if (ImGui.BeginTabBar($"##SubGroupTabs{row}", ImGuiTabBarFlags.NoCloseWithMiddleMouseButton | ImGuiTabBarFlags.DrawSelectedOverline)) {
                ImGui.PushStyleColor(ImGuiCol.TabSelected, isOnThisRow ? ImguiHelpers.GetColor(ImGuiCol.TabSelected) : ImguiHelpers.GetColor(ImGuiCol.Tab));
                ImGui.PushStyleColor(ImGuiCol.TabSelectedOverline, isOnThisRow ? ImguiHelpers.GetColor(ImGuiCol.TabSelectedOverline) : ImguiHelpers.GetColor(ImGuiCol.Tab));
                for (int i = row; i < Math.Min(row + tabsPerRow, group.SubGroups.Count); i++) {
                    bool open = true;
                    var flags = (isOnThisRow && selectedSubGroup == i) ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;

                    ImGui.PushID(i);
                    if (ImGui.BeginTabItem(group.SubGroups[i].Name, ref open, flags)) {
                        ImGui.EndTabItem();
                    }
                    if (ImGui.IsItemClicked()) {
                        selectedSubGroup = i;
                    }
                    ImGui.PopID();
                }
                ImGui.PopStyleColor(2);
                ImGui.EndTabBar();
            }
        }

        if (selectedSubGroup >= 0 && selectedSubGroup < group.SubGroups.Count) {
            ShowSubGroupTabContent(group.SubGroups[selectedSubGroup].ID);
        }
    }
    private void ShowSubGroupTabContent(SubGroupID id)
    {
        switch (id) {
            case SubGroupID.Preferences_General: ShowPreferencesGeneralTab(); break;
            case SubGroupID.Preferences_Editing: ShowPreferencesEditingTab(); break;
            case SubGroupID.Preferences_Import: ShowPreferencesImportTab(); break;
            case SubGroupID.Preferences_Bundles: ShowBundlesEditingTab(); break;
            case SubGroupID.Display_General: ShowDisplayGeneralTab(); break;
            case SubGroupID.Display_Theme: ShowDisplayThemeTab(); break;
            case SubGroupID.Display_MeshViewer: ShowDisplayMeshViewerTab(); break;
            case SubGroupID.Hotkeys_Global: ShowHotkeysGlobalTab(); break;
            case SubGroupID.Hotkeys_PakBrowser: ShowHotkeysPakBrowserTab(); break;
            case SubGroupID.Hotkeys_MeshViewer: ShowHotkeysMeshViewerTab(); break;
            case SubGroupID.Hotkeys_TextureViewer: ShowHotkeysTextureViewerTab(); break;
            case SubGroupID.Hotkeys_Scene: ShowHotkeysSceneTab(); break;
            case SubGroupID.Hotkeys_UVSEditor: ShowHotkeysUVSEditorTab(); break;
            case SubGroupID.Hotkeys_Camera: ShowHotkeysCameraTab(); break;
            case SubGroupID.Games_ResidentEvil: ShowGamesResidentEvilTab(); break;
            case SubGroupID.Games_MonsterHunter: ShowGamesMonsterHunterTab(); break;
            case SubGroupID.Games_Other: ShowGamesOtherTab(); break;
            case SubGroupID.Games_Custom: ShowGamesCustomTab(); break;
            default: ImGui.Text("Lorem Ipsum"); break;
        }
    }

    private static void ShowPreferencesGeneralTab()
    {
        ImGui.Spacing();

        ShowSetting(config.EnableUpdateCheck, Lang.Settings.AutoUpdate);
        ImGui.SameLine();
        using (var _ = ImguiHelpers.Disabled(AutoUpdater.UpdateCheckInProgress)) {
            if (ImGui.Button(Lang.Buttons.CheckUpdates)) {
                AutoUpdater.CheckForUpdateInBackground();
            }
        }
        ShowSetting(config.DisableFileCloseWarning, Lang.Settings.DisableFileCloseWarning);
        var navchanged = ShowSetting(config.EnableKeyboardNavigation, Lang.Settings.EnableKeyboardNav);
        if (navchanged) {
            if (config.EnableKeyboardNavigation) {
                ImGui.GetIO().ConfigFlags |= ImGuiConfigFlags.NavEnableKeyboard;
            } else {
                ImGui.GetIO().ConfigFlags &= ~ImGuiConfigFlags.NavEnableKeyboard;
            }
        }
        ShowSetting(config.LoadFromNatives, Lang.Settings.LoadFromNatives);
        ShowSetting(config.UseSubPakForLooseTextures, Lang.Settings.UseSubPakForLooseTextures);
        ShowSetting(config.UseSymlinkPatching, Lang.Settings.UseSymlinkPatching);

        ImGui.SeparatorText(Lang.Settings.Section_Cache);
        var configPath = config.GameConfigBaseFilepath.Get();
        if (AppImguiHelpers.InputFolder(Lang.Settings.GameConfigBasePath.Text, ref configPath)) {
            if (configPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) configPath = Path.GetDirectoryName(configPath)!;
            config.GameConfigBaseFilepath.Set(configPath);
        }
        ImguiHelpers.Tooltip(Lang.Settings.GameConfigBasePath.Tooltip);
        ShowSetting(config.RemoteDataSource, Lang.Settings.RemoteDataSource);

        ShowFolderSetting(config.ResourcesFilepath, Lang.Settings.ResourcesFilepath);
        ShowFolderSetting(config.CacheFilepath, Lang.Settings.CacheFilepath);
        ShowFolderSetting(config.ThumbnailCacheFilepath, Lang.Settings.ThumbnailCacheFilepath);
        ShowFolderSetting(config.BookmarksFilepath, Lang.Settings.BookmarksFilepath);

        ImGui.SeparatorText(Lang.Settings.Section_Performance);
        ShowSlider(config.UnpackMaxThreads, Lang.Settings.MaxUnpackThreads, 1, 64);
        ShowSetting(config.EnableGpuTexCompression, Lang.Settings.EnableGpuTexCompression);

        ImGui.SeparatorText(Lang.Settings.Section_Debug);
        ShowSetting(config.LogToFile, Lang.Settings.LogToFile, Lang.Settings.LogToFile_Tooltip.UTF8);
        var logLevel = config.LogLevel.Get();
        if (ImGui.Combo(Lang.Settings.MinLogLevel.String, ref logLevel, LogLevels, LogLevels.Length)) {
            config.LogLevel.Set(logLevel);
        }
    }

    private static void ShowPreferencesEditingTab()
    {
        ImGui.Spacing();

        ShowExternalToolSetting(config.ExternalTextEditor, FileFilters.ExecutableTool, Lang.Settings.ExternalTextEditor);

        var maxUndo = config.MaxUndoSteps.Get();
        if (ImGui.DragInt(Lang.Settings.MaxUndoSteps.Text, ref maxUndo, 0.25f, 0)) {
            config.MaxUndoSteps.Set(maxUndo);
        }
        ImguiHelpers.Tooltip(Lang.Settings.MaxUndoSteps.Tooltip);

        ShowSetting(config.AutoCloseFiles, Lang.Settings.AutoCloseFiles);
        ShowSetting(config.ShowQuaternionsAsEuler, Lang.Settings.ShowQuaternionsAsEuler);
        ShowSetting(config.QuaternionsDisableAutoNormalize, Lang.Settings.QuaternionsDisableAutoNormalize);
        ShowSetting(config.PauseAnimPlayerOnSeek, Lang.Settings.PauseAnimPlayerOnSeek);
    }

    private static void ShowPreferencesImportTab()
    {
        ImGui.SeparatorText(Lang.Settings.Section_MeshImport);
        ShowExternalToolSetting(config.BlenderPath, FileFilters.ExecutableTool, Lang.Settings.BlenderPath);
        ShowMeshImportSettings();
    }

    public static void ShowMeshImportSettings()
    {
        ShowSetting(config.UseExperimentalGltfLoader, Lang.Settings.UseExperimentalGltFLoader);

        var scale = AppConfig.Settings.Import.Scale;
        if (ShowFloatWithReset(Lang.Settings.MeshImportScale, ref scale, 0.001f, 100, 1)) {
            AppConfig.Settings.Import.Scale = scale;
            AppConfig.Settings.Save();
        }

        var rootId = AppConfig.Settings.Import.ForceRootIdentity;
        if (ShowCheckbox(Lang.Settings.ImportResetRootOrientation, ref rootId)) {
            AppConfig.Settings.Import.ForceRootIdentity = rootId;
            AppConfig.Settings.Save();
        }

        var convertYUp = AppConfig.Settings.Import.ConvertZToYUpRootRotation;
        if (ShowCheckbox(Lang.Settings.ConvertRotationYAxis, ref convertYUp)) {
            AppConfig.Settings.Import.ConvertZToYUpRootRotation = convertYUp;
            AppConfig.Settings.Save();
        }
        var meshMatName = AppConfig.Settings.Import.ImportMaterialsFromMeshName;
        if (ShowCheckbox(Lang.Settings.ReadMaterialsFromNodeName, ref meshMatName)) {
            AppConfig.Settings.Import.ImportMaterialsFromMeshName = meshMatName;
            AppConfig.Settings.Save();
        }

        ImGui.SeparatorText(Lang.Settings.Section_MeshExport);

        scale = AppConfig.Settings.Import.ExportScale;
        if (ShowFloatWithReset(Lang.Settings.MeshExportScale, ref scale, 0.001f, 100, 1)) {
            AppConfig.Settings.Import.ExportScale = Math.Clamp(scale, 0.001f, 100);
            AppConfig.Settings.Save();
        }

        var bonesForW2 = AppConfig.Settings.Import.ExportSecondaryWeightAsBones;
        if (ShowCheckbox(Lang.Settings.ExportWeight2FlagAsBones, ref bonesForW2)) {
            AppConfig.Settings.Import.ExportSecondaryWeightAsBones = bonesForW2;
            AppConfig.Settings.Save();
        }
    }

    private static void ShowBundlesEditingTab()
    {
        ImGui.Spacing();
        ShowSetting(config.BundleDefaultSaveFullPath, Lang.Settings.BundleDefaultSaveFullPath);
        ShowSetting(config.AlwaysIncludeBundleInPublish, Lang.Settings.AlwaysIncludeBundleInPublish);
        ShowSetting(config.BundleCustomBaseTargetPath, Lang.Settings.CustomBundleBasePath);

        ImGui.SeparatorText(Lang.Settings.Section_BundleDefaults);
        var defaults = config.JsonSettings.BundleDefaults;

        var str = defaults.Author ?? "";
        if (ImGui.InputText(Lang.Settings.Author, ref str, 100)) {
            defaults.Author = str;
            config.SaveJsonConfig();
        }

        str = defaults.Description ?? "";
        if (ImGui.InputText(Lang.Settings.Description, ref str, 100)) {
            defaults.Description = str;
            config.SaveJsonConfig();
        }

        str = defaults.Homepage ?? "";
        if (ImGui.InputText(Lang.Settings.Homepage, ref str, 100)) {
            defaults.Homepage = str;
            config.SaveJsonConfig();
        }
    }
    private static void ShowDisplayGeneralTab()
    {
        ImGui.Spacing();

        ShowSlider(config.FontSize, Lang.Settings.FontSize, 10, 128);
        if (UI.FontSize != config.FontSize.Get()) {
            if (ImGui.Button(Lang.Settings.Button_UpdateUI)) {
                UI.FontSize = config.FontSize.Get();
                UI.FontSizeLarge = UI.FontSize * UI.FontSizeLargeMultiplier;
            }
        }
        ShowSetting(config.ExpandSettings, Lang.Settings.ExpandSettings);
        ShowSetting(config.UseBookmarkWindow, Lang.Settings.BookmarksDisplayMode);

        ImGui.SeparatorText(Lang.Settings.Section_Fields);
        ShowSetting(config.PrettyFieldLabels, Lang.Settings.PrettyFieldLabels);
        ShowSlider(config.AutoExpandFieldsCount, Lang.Settings.AutoExpand, 0, 16);

        ImGui.SeparatorText(Lang.Settings.Section_PakFileBrowser);
        ShowSlider(config.PakTreeExpandMaxDepth, Lang.Settings.PakTreeExpandMaxDepth, 1, 16);
        ShowSlider(config.PakTreeExpandMaxDirs, Lang.Settings.PakTreeExpandMaxDirs, 10, 2000);

        ImGui.SeparatorText(Lang.Settings.Section_FPS);
        var showFps = config.ShowFps.Get();
        if (ImGui.Checkbox(Lang.Settings.ShowFPS, ref showFps)) {
            config.ShowFps.Set(showFps);
        }
        ShowSlider(config.MaxFps, Lang.Settings.MaxFPS, 10, 240);
        ShowSlider(config.BackgroundMaxFps, Lang.Settings.MaxFPSBackground, 5, config.MaxFps.Get());

        ImGui.SeparatorText(Lang.Settings.Section_DateTime);
        var dateFormat = config.DateFormat.Get();
        if (ImGui.Combo(Lang.Settings.DateFormat.String, ref dateFormat, DateFormats, DateFormats.Length)) {
            config.DateFormat.Set(dateFormat);
        }
        ShowSetting(config.ClockFormat, Lang.Settings.ClockFormat);

        ImGui.SeparatorText(Lang.Settings.Section_Lang);
        var lang = config.PreferredLanguage.Get();
        if (ImGui.Combo(Lang.Settings.PreferredLanguage, ref lang, Lang.SupportableLanguageNames)) {
            var newLang = (Language)lang;
            Lang.ChangeLanguage(newLang);
            AppConfig.Instance.PreferredLanguage.Set(lang);
        }
    }
    private static void ShowDisplayThemeTab()
    {
        ImGui.Spacing();

        if (ImGui.Button(Lang.Settings.Button_OpenThemeEditor)) {
            EditorWindow.CurrentWindow?.AddUniqueSubwindow(new ThemeEditor());
        }

        ImGui.Spacing();
        var theme = config.Theme.Get();
        if (ImguiHelpers.ValueCombo(Lang.Settings.Theme.String, DefaultThemes.AvailableThemes, DefaultThemes.AvailableThemes, ref theme)) {
            UI.ApplyTheme(theme!);
            config.Theme.Set(theme);
        }

        var bgColor = config.BackgroundColor.Get().ToVector4();
        var isAlpha = bgColor.W < 1;
        if (_wasOriginallyAlphaBg == null) _wasOriginallyAlphaBg = isAlpha;
        if (ImGui.ColorEdit4(Lang.Settings.BackgroundColor.String, ref bgColor)) {
            var newColor = ReeLib.via.Color.FromVector4(bgColor);
            config.BackgroundColor.Set(newColor);
            foreach (var wnd in MainLoop.Instance.Windows) {
                wnd.ClearColor = newColor;
                foreach (var scn in (wnd as EditorWindow)?.SceneManager.RootScenes ?? []) {
                    scn.OwnRenderContext.ClearColor = newColor;
                }
            }
        }
        if (isAlpha && _wasOriginallyAlphaBg == false) {
            ImGui.TextColored(Colors.Warning, Lang.Settings.Warn_Transparency);
        }
        var highlightColor = config.MeshHighlightColor.Get().ToVector4();
        if (ImGui.ColorEdit4(Lang.Settings.HighlightColor.String, ref highlightColor)) {
            var newColor = ReeLib.via.Color.FromVector4(highlightColor);
            config.MeshHighlightColor.Set(newColor);
        }
    }
    private static void ShowDisplayMeshViewerTab()
    {
        ImGui.Spacing();
        ShowSetting(config.ShowMeshViewerOutlinerOnLeftSide, Lang.Settings.ShowMeshViewerOutlinerOnLeftSide);
        ShowSetting(config.UseFullscreenAnimPlayback, Lang.Settings.UseFullscreenAnimPlayback);
    }
    private void ShowHotkeysGlobalTab()
    {
        ImGui.Spacing();

        ImguiKeybinding(Lang.Settings.Bind_Undo, config.Key_Undo);
        if (config.Key_Undo.Get().Key != ImGuiKey.Z) ImGui.TextColored(Colors.Warning, Lang.Settings.Warn_UndoRedoBinding);

        ImguiKeybinding(Lang.Settings.Bind_Redo, config.Key_Redo);
        if (config.Key_Redo.Get().Key != ImGuiKey.Y) ImGui.TextColored(Colors.Warning, Lang.Settings.Warn_UndoRedoBinding);

        ImguiKeybinding(Lang.Settings.Bind_Copy, config.Key_Copy);
        ImguiKeybinding(Lang.Settings.Bind_Paste, config.Key_Paste);
        ImguiKeybinding(Lang.Settings.Bind_Save, config.Key_Save);
        ImguiKeybinding(Lang.Settings.Bind_Open, config.Key_Open);
        ImguiKeybinding(Lang.Settings.Bind_Close, config.Key_Close);
        ImguiKeybinding(Lang.Settings.Bind_HomePage, config.Key_HomePage);
        ImguiKeybinding(Lang.Settings.Bind_OpenPakBrowser, config.Key_OpenPakBrowser);
        ImguiKeybinding(Lang.Settings.Bind_OpenFileSearch, config.Key_OpenFileSearch);
        ImguiKeybinding(Lang.Settings.Bind_OpenMacroShelf, config.Key_OpenMacroShelf);
        ImguiKeybinding(Lang.Settings.Bind_ShowHotkeyHints, config.Key_HotkeyHint);
    }
    private void ShowHotkeysPakBrowserTab()
    {
        ImGui.Spacing();
        ImguiKeybinding(Lang.Settings.Bind_Back, config.Key_Back);
        ImguiKeybinding(Lang.Settings.Bind_PakBrowser_OpenBookmarks, config.Key_PakBrowser_OpenBookmarks);
        ImguiKeybinding(Lang.Settings.Bind_PakBrowser_Bookmark, config.Key_PakBrowser_Bookmark);
        ImguiKeybinding(Lang.Settings.Bind_PakBrowser_JumpToPageTop, config.Key_PakBrowser_JumpToPageTop);
    }
    private void ShowHotkeysMeshViewerTab()
    {
        ImGui.Spacing();
        ImguiKeybinding(Lang.Settings.Bind_MeshViewer_ToggleOutliner, config.Key_MeshViewer_ToggleOutliner);
        ImguiKeybinding(Lang.Settings.Bind_MeshViewer_ResetView, config.Key_MeshViewer_ResetView);
        ImGui.SeparatorText(Lang.Settings.Section_MeshEditor);
        ImguiKeybinding(Lang.Settings.Bind_MeshViewer_VertexSelection, config.Key_MeshViewer_VertexSelection);
        ImguiKeybinding(Lang.Settings.Bind_MeshViewer_EdgeSelection, config.Key_MeshViewer_EdgeSelection);
        ImguiKeybinding(Lang.Settings.Bind_MeshViewer_FaceSelection, config.Key_MeshViewer_FaceSelection);
        ImguiKeybinding(Lang.Settings.Bind_MeshViewer_MoveGeometry, config.Key_MeshViewer_MoveGeometry);
        ImguiKeybinding(Lang.Settings.Bind_MeshViewer_SelectAll, config.Key_MeshViewer_SelectAll);
        ImGui.Spacing();
        ImGui.SeparatorText(Lang.Settings.Section_Animator);
        ImguiKeybinding(Lang.Settings.Bind_MeshViewer_PauseAnim, config.Key_MeshViewer_PauseAnim);
        ImguiKeybinding(Lang.Settings.Bind_MeshViewer_NextAnimFrame, config.Key_MeshViewer_NextAnimFrame);
        ImguiKeybinding(Lang.Settings.Bind_MeshViewer_PrevAnimFrame, config.Key_MeshViewer_PrevAnimFrame);
        ImguiKeybinding(Lang.Settings.Bind_MeshViewer_IncreaseAnimSpeed, config.Key_MeshViewer_IncreaseAnimSpeed);
        ImguiKeybinding(Lang.Settings.Bind_MeshViewer_DecreaseAnimSpeed, config.Key_MeshViewer_DecreaseAnimSpeed);
    }
    private void ShowHotkeysCameraTab()
    {
        ImGui.Spacing();
        ImGui.SeparatorText(Lang.Settings.Section_FPSCamera);
        ImguiKeybinding(Lang.Settings.Bind_MeshViewer_CameraTranslate, config.Key_MeshViewer_CameraTranslate, wasdCompositeLabel: Lang.Settings.Key_MeshViewer_CameraTranslate.ToString(), invertSetting: config.Key_MeshViewer_CameraTranslateInvert);
        ImguiKeybinding(Lang.Settings.Bind_MeshViewer_CameraRotate, config.Key_MeshViewer_CameraRotate, wasdCompositeLabel: Lang.Settings.Key_MeshViewer_CameraRotate.ToString(), invertSetting: config.Key_MeshViewer_CameraRotateInvert);
        ImguiKeybinding(Lang.Settings.Bind_MeshViewer_CameraZoom, config.Key_MeshViewer_CameraZoom, labelOverrideKey: ImGuiKey.MouseWheelY, labelOverride: Lang.Settings.Key_MeshViewer_CameraZoom.ToString(), invertSetting: config.Key_MeshViewer_CameraZoomInvert);
        ImGui.Spacing();
        ImGui.SeparatorText(Lang.Settings.Section_PivotCamera);
        ImguiKeybinding(Lang.Settings.Bind_MeshViewer_CameraTranslate, config.Key_MeshViewer_PivotCameraTranslate, wasdCompositeLabel: Lang.Settings.Key_MeshViewer_CameraTranslate.ToString(), invertSetting: config.Key_MeshViewer_PivotCameraTranslateInvert);
        ImguiKeybinding(Lang.Settings.Bind_MeshViewer_CameraRotate, config.Key_MeshViewer_PivotCameraRotate, wasdCompositeLabel: Lang.Settings.Key_MeshViewer_CameraRotate.ToString(), invertSetting: config.Key_MeshViewer_PivotCameraRotateInvert);
        ImguiKeybinding(Lang.Settings.Bind_MeshViewer_CameraZoom, config.Key_MeshViewer_PivotCameraZoom, labelOverrideKey: ImGuiKey.MouseWheelY, labelOverride: Lang.Settings.Key_MeshViewer_CameraZoom.ToString(), invertSetting: config.Key_MeshViewer_PivotCameraZoomInvert);
        ImGui.Spacing();
        ImGui.SeparatorText(Lang.Settings.Section_OrthoCamera);
        ImguiKeybinding(Lang.Settings.Bind_MeshViewer_CameraTranslate, config.Key_MeshViewer_OrthoCameraTranslate, wasdCompositeLabel: Lang.Settings.Key_MeshViewer_CameraTranslate.ToString(), invertSetting: config.Key_MeshViewer_OrthoCameraTranslateInvert);
        ImguiKeybinding(Lang.Settings.Bind_MeshViewer_CameraRotate, config.Key_MeshViewer_OrthoCameraRotate, wasdCompositeLabel: Lang.Settings.Key_MeshViewer_CameraRotate.ToString(), invertSetting: config.Key_MeshViewer_OrthoCameraRotateInvert);
        ImguiKeybinding(Lang.Settings.Bind_MeshViewer_CameraZoom, config.Key_MeshViewer_OrthoCameraZoom, labelOverrideKey: ImGuiKey.MouseWheelY, labelOverride: Lang.Settings.Key_MeshViewer_CameraZoom.ToString(), invertSetting: config.Key_MeshViewer_OrthoCameraZoomInvert);
    }
    private void ShowHotkeysTextureViewerTab()
    {
        ImGui.Spacing();
        ImguiKeybinding(Lang.Settings.Bind_TextureViewer_ResetView, config.Key_TextureViewer_ResetView);
        ImguiKeybinding(Lang.Settings.Bind_TextureViewer_ZoomIn, config.Key_TextureViewer_ZoomIn);
        ImguiKeybinding(Lang.Settings.Bind_TextureViewer_ZoomOut, config.Key_TextureViewer_ZoomOut);
        ImguiKeybinding(Lang.Settings.Bind_TextureViewer_NextChannel, config.Key_TextureViewer_NextChannel);
        ImguiKeybinding(Lang.Settings.Bind_TextureViewer_PrevChannel, config.Key_TextureViewer_PrevChannel);
    }
    private void ShowHotkeysSceneTab()
    {
        ImGui.Spacing();
        ImguiKeybinding(Lang.Settings.Bind_Scene_Focus3D, config.Key_Scene_Focus3D);
        ImguiKeybinding(Lang.Settings.Bind_Scene_FocusUI, config.Key_Scene_FocusUI);
        ImguiKeybinding(Lang.Settings.Bind_Scene_Hide, config.Key_Scene_Hide);
        ImguiKeybinding(Lang.Settings.Bind_Scene_UnhideAll, config.Key_Scene_UnhideAll);
        ImguiKeybinding(Lang.Settings.Bind_Scene_Delete, config.Key_Scene_Delete);
    }
    private void ShowHotkeysUVSEditorTab()
    {
        ImGui.Spacing();
        ImguiKeybinding(Lang.Settings.Bind_UVS_Pause, config.Key_UVS_Pause);
        ImguiKeybinding(Lang.Settings.Bind_UVS_NextPattern, config.Key_UVS_NextPattern);
        ImguiKeybinding(Lang.Settings.Bind_UVS_PrevPattern, config.Key_UVS_PrevPattern);
        ImguiKeybinding(Lang.Settings.Bind_UVS_IncreaseSpeed, config.Key_UVS_IncreaseSpeed);
        ImguiKeybinding(Lang.Settings.Bind_UVS_DecreaseSpeed, config.Key_UVS_DecreaseSpeed);
    }

    private void ShowGamesResidentEvilTab()
    {
        ImGui.Spacing();
        var reGames = Enum.GetValues<GameName>().Where(g => g.ToString().StartsWith("re")).ToList();
        foreach (var game in reGames) {
            ShowGameSpecificMenu(game.ToString());
        }
        ImGui.Separator();
    }
    private void ShowGamesMonsterHunterTab()
    {
        ImGui.Spacing();
        var mhGames = Enum.GetValues<GameName>().Where(g => g.ToString().StartsWith("mh")).ToList();
        foreach (var game in mhGames) {
            ShowGameSpecificMenu(game.ToString());
        }
        ImGui.Separator();
    }
    private void ShowGamesOtherTab()
    {
        ImGui.Spacing();
        var otherGames = Enum.GetValues<GameName>().Where(g => g != GameName.unknown && !g.ToString().StartsWith("re") && !g.ToString().StartsWith("mh")).OrderBy(g => g.ToString());
        foreach (var game in otherGames) {
            ShowGameSpecificMenu(game.ToString());
        }
        ImGui.Separator();
    }
    private void ShowGamesCustomTab()
    {
        ImGui.Spacing();
        ImGui.SeparatorText(Lang.Settings.Section_AddCustom);
        ImGui.InputText(Lang.Settings.Custom_ShortName, ref customGameNameInput, 20);
        AppImguiHelpers.InputFolder(Lang.Settings.GamePath.Text, ref customGameFilepath);
        if (!string.IsNullOrEmpty(customGameNameInput) && !string.IsNullOrEmpty(customGameFilepath) && Directory.Exists(customGameFilepath)) {
            ImGui.SameLine();
            if (ImGui.Button(Lang.Buttons.Add)) {
                config.SetGamePath(customGameNameInput, customGameFilepath);
            }
        }
        ImGui.SeparatorText(Lang.Settings.CustomGames);

        var customGames = AppConfig.Instance.GetGamelist().Where(g => !Enum.TryParse<GameName>(g.name, true, out _)).Select(g => g.name);
        foreach (var game in customGames) {
            ShowGameSpecificMenu(game, true);
        }
    }
    private void ShowGameSpecificMenu(string gameShortName, bool isCustom = false)
    {
        GameIdentifier game = gameShortName;
        if (ImGui.TreeNodeEx(Lang.TranslateGame(game.name), ImGuiTreeNodeFlags.Framed)) {
            ImGui.Spacing();
            var gamepath = config.GetGamePath(game);
            var gameExe = config.GetGameExecutablePath(game);
            var extractPath = config.GetGameExtractPath(game);
            var rszPath = config.GetGameRszJsonPath(game);
            var filelist = config.GetGameFilelist(game);
            var isFullySupported = fullSupportedGames?.Contains(game.name) == true;

            if (AppImguiHelpers.InputFolder(Lang.Settings.GamePath.Text, ref gamepath)) {
                if (gamepath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) gamepath = Path.GetDirectoryName(gamepath)!;
                config.SetGamePath(game, gamepath);
            }
            if (!ImGui.IsItemActive() && string.IsNullOrEmpty(gamepath) && !string.IsNullOrEmpty(gameExe)) {
                config.SetGamePath(game, Path.GetDirectoryName(gameExe)!);
            }
            ImguiHelpers.Tooltip(Lang.Settings.GamePath.Tooltip);

            if (AppImguiHelpers.InputFolder(Lang.Settings.ExtractPath.Text, ref extractPath)) {
                extractPath = PathUtils.RemoveNativesFolder(extractPath.NormalizeFilepath(), context.GetWorkspace()?.Platform ?? PlatformIdentifier.GetDefaultIdentifier(game)).ToString();
                config.SetGameExtractPath(game, extractPath);
            }
            ImguiHelpers.Tooltip(Lang.Settings.ExtractPath.Tooltip);

            if (AppImguiHelpers.InputFilepath(Lang.Settings.ExePath.Text, ref gameExe, FileFilters.Executable)) {
                config.SetGameExecutablePath(game, gameExe);
            }
            if (!ImGui.IsItemActive() && !string.IsNullOrEmpty(gamepath) && string.IsNullOrEmpty(gameExe)) {
                config.SetGameExecutablePath(game, AppUtils.FindGameExecutable(gamepath, game.name)!);
            }
            ImguiHelpers.Tooltip(Lang.Settings.ExePath.Tooltip);

            if (AppImguiHelpers.InputFilepath(Lang.Settings.FileList.Text, ref filelist, FileFilters.ListFile)) {
                config.SetGameFilelist(game, filelist);
            }
            ImguiHelpers.Tooltip(Lang.Settings.FileList.Tooltip);

            var rszLabel = isFullySupported ? Lang.Settings.RszPath_Custom : Lang.Settings.RszPath;
            if (AppImguiHelpers.InputFilepath(rszLabel.Text, ref rszPath, FileFilters.JsonFile)) {
                config.SetGameRszJsonPath(game, rszPath);
                WindowHandlerFactory.ResetGameTypes(game);
                Component.ResetGameTypes(game);
            }
            ImguiHelpers.Tooltip(rszLabel.Tooltip);
            if (isCustom) {
                ImGui.PushStyleColor(ImGuiCol.Text, Colors.Warning);
                ImGui.TextWrapped(Lang.Settings.Note_CustomGame);
                ImGui.PopStyleColor();
            } else if (isFullySupported) {
                ImGui.PushStyleColor(ImGuiCol.Text, Colors.Info);
                ImGui.TextWrapped(Lang.Settings.Note_FullySupported);
                ImGui.PopStyleColor();
            }
            ImGui.PushStyleColor(ImGuiCol.Text, Colors.Info);
            ImGui.TextWrapped(Lang.Settings.Note_ChangesNeedRestart);
            ImGui.PopStyleColor();

            ImGui.Spacing();
            ImGui.TreePop();
        }
    }
    private static void ShowSetting(AppConfig.ClassSettingWrapper<string> setting, TextTooltip text) => ShowSetting(setting, text.Text, text.Tooltip);
    private static void ShowSetting(AppConfig.ClassSettingWrapper<string> setting, ReadOnlySpan<byte> label, ReadOnlySpan<byte> tooltip)
    {
        var remoteSource = setting.Get() ?? "";
        if (ImGui.InputText(label, ref remoteSource, 280)) {
            setting.Set(remoteSource);
        }
        ImguiHelpers.Tooltip(tooltip);
    }
    private static bool ShowSetting(AppConfig.SettingWrapper<bool> setting, TextTooltip text) => ShowSetting(setting, text.Text, text.Tooltip);
    private static bool ShowSetting(AppConfig.SettingWrapper<bool> setting, ReadOnlySpan<byte> label, ReadOnlySpan<byte> tooltip)
    {
        var value = setting.Get();
        var changed = false;
        if (ImGui.Checkbox(label, ref value)) {
            setting.Set(value);
            changed = true;
        }
        ImguiHelpers.Tooltip(tooltip);
        return changed;
    }
    private static void ShowSlider(AppConfig.SettingWrapper<int> setting, TextTooltip text, int min, int max)
    {
        var value = setting.Get();
        if (ImGui.SliderInt(text.Text, ref value, min, max)) {
            setting.Set(value);
        }
        ImguiHelpers.Tooltip(text.Tooltip);
    }
    public static bool ShowSliderFloatWithReset(FixedString label, ref float value, float min, float max, float defaultValue, string id, string format = "%.3f", ImGuiSliderFlags flags = ImGuiSliderFlags.None)
    {
        var showReset = Math.Abs(value - defaultValue) > 0.0001f;
        if (showReset) {
            var resetWidth = ImGui.CalcTextSize($"{AppIcons.SI_Reset}").X + ImGui.GetStyle().FramePadding.X * 2.0f;
            ImGui.SetNextItemWidth(Math.Max(1.0f, ImGui.CalcItemWidth() - resetWidth - ImGui.GetStyle().ItemSpacing.X));
        }

        var changed = ImGui.SliderFloat(label, ref value, min, max, format, flags);
        if (showReset) {
            ImGui.SameLine();
            if (ImGui.Button($"{AppIcons.SI_Reset}##Reset{id}")) {
                value = defaultValue;
                changed = true;
            }
            ImguiHelpers.Tooltip(Lang.Buttons.ResetToDefault);
        }
        return changed;
    }

    public static bool ShowFloatWithReset(TextTooltip label, ref float value, float min, float max, float defaultValue, string format = "%.2f")
    {
        ImGui.PushID(label.Text);
        var showReset = Math.Abs(value - defaultValue) > 0.0001f;
        if (showReset) {
            var resetWidth = ImGui.CalcTextSize($"{AppIcons.SI_Reset}").X + ImGui.GetStyle().FramePadding.X * 2.0f;
            ImGui.SetNextItemWidth(Math.Max(1.0f, ImGui.CalcItemWidth() - resetWidth - ImGui.GetStyle().ItemSpacing.X));
        }

        var changed = ImGui.InputFloat(label.Text, ref value, format);
        value = Math.Clamp(value, min, max);
        ImguiHelpers.Tooltip(label.Tooltip);
        if (showReset) {
            ImGui.SameLine();
            if (ImGui.Button($"{AppIcons.SI_Reset}")) {
                value = defaultValue;
                changed = true;
            }
            ImguiHelpers.Tooltip(Lang.Buttons.ResetToDefault);
        }
        ImGui.PopID();
        return changed;
    }
    public static bool ShowCheckbox(TextTooltip label, ref bool check)
    {
        var rootId = AppConfig.Settings.Import.ForceRootIdentity;
        var changed = ImGui.Checkbox(label.Text, ref check);
        ImguiHelpers.Tooltip(label.Tooltip);
        return changed;
    }

    private static void ShowFolderSetting(AppConfig.ClassSettingWrapper<string> setting, TextTooltip text)
    {
        var configPath = setting.Get();
        if (AppImguiHelpers.InputFolder(text.Text, ref configPath)) {
            setting.Set(configPath);
        }
        ImguiHelpers.Tooltip(text.Tooltip);
    }

    private static void ShowExternalToolSetting(AppConfig.ClassSettingWrapper<string> setting, FileFilter[] filter, TextTooltip text)
    {
        var configPath = setting.Get();
        var split = configPath?.Split('|', 2) ?? [];
        var exePath = split.FirstOrDefault() ?? configPath ?? "";
        var args = split.Skip(1).FirstOrDefault();
        if (AppImguiHelpers.InputFilepath(text.Text, ref exePath, filter)) {
            if (exePath.Contains('|')) {
                split = exePath.Split('|', 2);
                (exePath, args) = (split[0], split[1]);
            }
            if (string.IsNullOrEmpty(args)) {
                setting.Set(exePath);
            } else {
                setting.Set($"{exePath}|{args}");
            }
        }
        ImguiHelpers.Tooltip(text.Tooltip);
        if (!string.IsNullOrEmpty(exePath)) {
            args ??= "";
            if (ImGui.InputText(Lang.Settings.ToolPathArgsLabel.Format(text.Text), ref args, 128)) {
                setting.Set($"{exePath}|{args}");
            }
            ImguiHelpers.Tooltip(Lang.Settings.ToolPathArgsTooltip);
        }
    }

    private Dictionary<AppConfig.SettingWrapper<KeyBinding>, string> keyfilters = new();
    private readonly Dictionary<(ImGuiKey key, string name), (string[] source, string[] labels)> keyLabelOverrides = new();
    private readonly Dictionary<string, (string[] source, string[] labels, (ImGuiKey key, bool wasd)[] values)> compositeKeyOptions = new();

    private bool ImguiKeybinding(ReadOnlySpan<byte> label, AppConfig.SettingWrapper<KeyBinding> setting, ImGuiKey labelOverrideKey = ImGuiKey.None, string? labelOverride = null, string? wasdCompositeLabel = null, AppConfig.SettingWrapper<bool>? invertSetting = null)
    {
        var key = setting.Get();
        var filter = keyfilters.GetValueOrDefault(setting) ?? "";
        ImGui.PushID(setting.SettingKey);
        var changed = false;
        ImGui.PushItemWidth(50);
        changed = ImGui.Checkbox(Lang.Settings.Key_Ctrl, ref key.ctrl);
        ImGui.SameLine();
        changed = ImGui.Checkbox(Lang.Settings.Key_Shift, ref key.shift) || changed;
        ImGui.SameLine();
        changed = ImGui.Checkbox(Lang.Settings.Key_Alt, ref key.alt) || changed;
        if (invertSetting != null) {
            ImGui.SameLine();
            var canInvert = !key.wasd && key.Key is ImGuiKey.MouseRight or ImGuiKey.MouseMiddle;
            ImGui.BeginDisabled(!canInvert);
            var invert = invertSetting.Get();
            if (ImGui.Checkbox(Lang.Settings.Key_Invert, ref invert)) invertSetting.Set(invert);
            ImGui.EndDisabled();
            if (ImGui.IsItemHovered(canInvert ? ImGuiHoveredFlags.None : ImGuiHoveredFlags.AllowWhenDisabled)) {
                ImGui.SetItemTooltip(canInvert
                    ? Lang.Settings.Key_InvertMouseInputTooltip
                    : Lang.Settings.Key_InvertMouseInputUnavailableTooltip);
            }
        }
        ImGui.SameLine();
        ImGui.PopItemWidth();
        ImGui.SetNextItemWidth(ImGui.CalcItemWidth() - 200);
        if (wasdCompositeLabel != null) {
            var sourceLabels = Lang.Settings.Keys.NameStrings;
            if (!compositeKeyOptions.TryGetValue(wasdCompositeLabel, out var cached) || !ReferenceEquals(cached.source, sourceLabels)) {
                var labels = sourceLabels.Append(wasdCompositeLabel).ToArray();
                var values = Lang.Settings.Keys.Values.Select(key => (key, false))
                    .Append((ImGuiKey.MouseRight, true))
                    .ToArray();
                compositeKeyOptions[wasdCompositeLabel] = cached = (sourceLabels, labels, values);
            }
            var selected = (key.Key, key.wasd);
            if (ImguiHelpers.FilterableCombo(label, cached.labels, cached.values, ref selected, ref filter)) {
                key.Key = selected.Key;
                key.wasd = selected.wasd;
                changed = true;
            }
        } else if (labelOverrideKey != ImGuiKey.None && labelOverride != null) {
            var sourceLabels = Lang.Settings.Keys.NameStrings;
            var cacheKey = (labelOverrideKey, labelOverride);
            if (!keyLabelOverrides.TryGetValue(cacheKey, out var cached) || !ReferenceEquals(cached.source, sourceLabels)) {
                var labels = (string[])sourceLabels.Clone();
                var overrideIndex = Array.IndexOf(Lang.Settings.Keys.Values, labelOverrideKey);
                if (overrideIndex != -1) labels[overrideIndex] = labelOverride;
                keyLabelOverrides[cacheKey] = cached = (sourceLabels, labels);
            }
            if (ImguiHelpers.FilterableCombo(label, cached.labels, Lang.Settings.Keys.Values, ref key.Key, ref filter)) {
                key.wasd = false;
                changed = true;
            }
        } else {
            if (ImguiHelpers.FilterableCSharpEnumComboTranslated(label, ref key.Key, ref filter, Lang.Settings.Keys)) {
                key.wasd = false;
                changed = true;
            }
        }
        if (!setting.IsInitial || invertSetting?.IsInitial == false) {
            ImGui.SameLine();
            if (ImGui.Button($"{AppIcons.SI_Reset}")) {
                setting.Reset();
                invertSetting?.Reset();
                key = setting.Get();
                changed = true;
            }
        }
        ImGui.PopID();
        keyfilters[setting] = filter;
        if (changed) {
            setting.Set(key);
        }
        return changed;
    }
    public bool RequestClose()
    {
        return false;
    }
}
