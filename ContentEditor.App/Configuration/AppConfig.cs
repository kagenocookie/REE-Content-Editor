using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using ContentEditor.App;
using ContentEditor.App.Github;
using ContentEditor.Core;
using ContentPatcher;
using ContentPatcher.FileFormats;
using ReeLib;
using ReeLib.Msg;

namespace ContentEditor;

public class AppConfig : Singleton<AppConfig>
{
    public static class Keys
    {
        public const string IsFirstTime = "first_time";
        public const string MaxFps = "max_fps";
        public const string BackgroundMaxFps = "max_fps_background";
        public const string MainWindowGame = "main_selected_game";
        public const string MainActiveBundle = "main_active_bundle";
        public const string BlenderPath = "blender_path";
        public const string RemoteDataSource = "remote_data_source";
        public const string UnpackMaxThreads = "unpack_max_threads";
        public const string GameConfigBaseFilepath = "game_configs_base_filepath";
        public const string UseExperimentalGltfLoader = "use_experimental_gltf_loader";
        public const string BackgroundColor = "background_color";
        public const string MeshHighlightColor = "mesh_highlight_color";
        public const string LogLevel = "log_level";
        public const string LogToFile = "log_to_file";
        public const string ShowFps = "show_fps";
        public const string MaxUndoSteps = "max_undo_steps";
        public const string PrettyLabels = "pretty_labels";
        public const string QuaternionsAsEuler = "quaternions_as_euler";
        public const string QuaternionsDisableAutoNormalize = "quaternions_disable_auto_normalize";
        public const string RecentFiles = "recent_files";
        public const string LoadFromNatives = "load_natives";
        public const string BundleDefaultSaveFullPath = "bundle_save_full_path";
        public const string BundleCustomBaseTargetPath = "bundle_custom_base_path";
        public const string AlwaysIncludeBundleInPublish = "bundle_include_in_publish";
        public const string Theme = "theme";
        public const string EnableUpdateCheck = "enable_update_check";
        public const string EnableKeyboardNavigation = "enable_keyboard_nav";
        public const string EnableGpuTexCompression = "enable_gpu_tex_compression";
        public const string LastUpdateCheck = "last_update_check";
        public const string AutoExpandFieldsCount = "auto_expand_fields_count";
        public const string FontSize = "font_size";
        public const string UsePakFilePreviewWindow = "use_pak_preview_window";
        public const string UsePakCompactFilePaths = "use_pak_compact_file_paths";
        public const string PakDisplayMode = "pak_display_mode";
        public const string PakTreeExpandMaxDepth = "pak_tree_expand_max_depth";
        public const string PakTreeExpandMaxDirs = "pak_tree_expand_max_dirs";
        public const string BundleDisplayMode = "bundle_display_mode";
        public const string MacroDisplayMode = "macro_display_mode";
        public const string ThumbnailCacheFilepath = "thumbnail_cache_path";
        public const string CacheFilepath = "cache_path";
        public const string UseBookmarkWindow = "use_bookmark_window";
        public const string BookmarksFilepath = "bookmarks_path";
        public const string ResourcesFilepath = "resources_path";
        public const string ExternalTextEditor = "external_text_editor";
        public const string WindowRect = "window_rect";
        public const string PauseAnimPlayerOnSeek = "pause_anim_player_on_seek";
        public const string UseFullscreenAnimPlayback = "use_fullscreen_anim_playback";
        public const string ShowMeshViewerOutlinerOnLeftSide = "show_meshviewer_outliner_leftside";
        public const string UseMeshViewerOutlinerHighlight = "meshviewer_outliner_highlight";
        public const string ExpandSettings = "expand_settings";
        public const string DateFormat = "date_format";
        public const string ClockFormat = "clock_format";
        public const string AutoCloseFiles = "auto_close_files";
        public const string DisableFileCloseWarning = "disable_close_warning";
        public const string UseMDFGroupedParams = "use_mdf_grouped_params";
        public const string UseMDFCompactView = "use_mdf_compact_view";
        public const string DisableScriptSafetyWarning = "disable_script_safety_warning";
        public const string UseSubPakForLooseTextures = "use_sub_pak_for_textures";
        public const string UseSymlinkPatching = "use_symlink_patching";
        public const string GameLaunchType = "game_launch_type";
        public const string Language = "language";

        public const string RenderAxis = "render_axis";
        public const string RenderMeshes = "render_meshes";
        public const string RenderColliders = "render_colliders";
        public const string RenderRequestSetColliders = "render_rcol";
        public const string RenderLights = "render_lights";
        public const string RenderChains = "render_chains";
        public const string RenderOcclusion = "render_occlusion";

        public const string Key_Undo = "key_undo";
        public const string Key_Redo = "key_redo";
        public const string Key_Copy = "key_copy";
        public const string Key_Paste = "key_paste";
        public const string Key_Save = "key_save";
        public const string Key_Open = "key_open";
        public const string Key_OpenPakBrowser = "key_open_pak_browser";
        public const string Key_OpenFileSearch = "key_open_file_search";
        public const string Key_OpenMacroShelf = "key_open_macro_shelf";
        public const string Key_Back = "key_back";
        public const string Key_Close = "key_close";
        public const string Key_HomePage = "key_homepage";
        public const string Key_HotkeyHint = "key_hotkeyhint";
        public const string Key_PakBrowser_Bookmark = "key_pakbrowser_bookmark";
        public const string Key_PakBrowser_OpenBookmarks = "key_pakbrowser_openbookmarks";
        public const string Key_PakBrowser_JumpToPageTop = "key_pakbrowser_jumptopagetop";
        public const string Key_MeshViewer_PauseAnim = "key_meshviewer_pauseanim";
        public const string Key_MeshViewer_NextAnimFrame = "key_meshviewer_nextanimframe";
        public const string Key_MeshViewer_PrevAnimFrame = "key_meshviewer_prevanimframe";
        public const string Key_MeshViewer_IncreaseAnimSpeed = "key_meshviewer_increaseanimspeed";
        public const string Key_MeshViewer_DecreaseAnimSpeed = "key_meshviewer_decreaseanimspeed";
        public const string Key_MeshViewer_CameraTranslate = "key_meshviewer_fps_camera_translate";
        public const string Key_MeshViewer_CameraRotate = "key_meshviewer_fps_camera_rotate";
        public const string Key_MeshViewer_CameraZoom = "key_meshviewer_fps_camera_zoom";
        public const string Key_MeshViewer_CameraTranslateInvert = "key_meshviewer_fps_camera_translate_invert";
        public const string Key_MeshViewer_CameraRotateInvert = "key_meshviewer_fps_camera_rotate_invert";
        public const string Key_MeshViewer_CameraZoomInvert = "key_meshviewer_fps_camera_zoom_invert";
        public const string Key_MeshViewer_OrthoCameraTranslate = "key_meshviewer_ortho_camera_translate";
        public const string Key_MeshViewer_OrthoCameraRotate = "key_meshviewer_ortho_camera_rotate";
        public const string Key_MeshViewer_OrthoCameraZoom = "key_meshviewer_ortho_camera_zoom";
        public const string Key_MeshViewer_OrthoCameraTranslateInvert = "key_meshviewer_ortho_camera_translate_invert";
        public const string Key_MeshViewer_OrthoCameraRotateInvert = "key_meshviewer_ortho_camera_rotate_invert";
        public const string Key_MeshViewer_OrthoCameraZoomInvert = "key_meshviewer_ortho_camera_zoom_invert";
        public const string Key_MeshViewer_PivotCameraTranslate = "key_meshviewer_pivot_camera_translate";
        public const string Key_MeshViewer_PivotCameraRotate = "key_meshviewer_pivot_camera_rotate";
        public const string Key_MeshViewer_PivotCameraZoom = "key_meshviewer_pivot_camera_zoom";
        public const string Key_MeshViewer_PivotCameraTranslateInvert = "key_meshviewer_pivot_camera_translate_invert";
        public const string Key_MeshViewer_PivotCameraRotateInvert = "key_meshviewer_pivot_camera_rotate_invert";
        public const string Key_MeshViewer_PivotCameraZoomInvert = "key_meshviewer_pivot_camera_zoom_invert";
        public const string Key_MeshViewer_MoveGeometry = "key_meshviewer_move_geometry";
        public const string Key_MeshViewer_SelectAll = "key_meshviewer_select_all";
        public const string Key_MeshViewer_VertexSelection = "key_meshviewer_vertex_selection";
        public const string Key_MeshViewer_EdgeSelection = "key_meshviewer_edge_selection";
        public const string Key_MeshViewer_FaceSelection = "key_meshviewer_face_selection";
        public const string Key_MeshViewer_ToggleOutliner = "key_meshviewer_toggle_outliner";
        public const string Key_MeshViewer_ResetView = "key_meshviewer_resetview";
        public const string Key_TextureViewer_ResetView = "key_textureviewer_resetview";
        public const string Key_TextureViewer_ZoomIn = "key_textureviewer_zoomin";
        public const string Key_TextureViewer_ZoomOut = "key_textureviewer_zoomout";
        public const string Key_TextureViewer_NextChannel = "key_textureviewer_nextchannel";
        public const string Key_TextureViewer_PrevChannel = "key_textureviewer_prevchannel";
        public const string Key_Scene_Hide = "key_hide";
        public const string Key_Scene_UnhideAll = "key_unhide_all";
        public const string Key_Scene_Focus3D = "key_focus";
        public const string Key_Scene_FocusUI = "key_focus_ui";
        public const string Key_Scene_Delete = "key_delete";
        public const string Key_UVS_Pause = "key_uvs_pause";
        public const string Key_UVS_NextPattern = "key_uvs_nextpattern";
        public const string Key_UVS_PrevPattern = "key_uvs_prevpattern";
        public const string Key_UVS_IncreaseSpeed = "key_uvs_increasespeed";
        public const string Key_UVS_DecreaseSpeed = "key_uvs_decreasespeed";

        public const string Platform = "platform";
        public const string Gamepath = "game_path";
        public const string GameExePath = "game_exe_path";
        public const string GameExtractPath = "game_extract_path";
        public const string RszJsonPath = "rsz_json_path";
        public const string FilelistPath = "file_list_path";
    }

    private class AppGameConfig
    {
        public Platform platform;
        public string gamepath = string.Empty;
        public string gameExe = string.Empty;
        public string? gameExtractPath;

        public string? filelist;
        public string? rszJson;
    }

    private static readonly ReaderWriterLockSlim _lock = new ReaderWriterLockSlim();

    private const string IniFilename = "ce_config.ini";
    private const string JsonFilename = "ce_config.json";

    public static readonly string Version = FileVersionInfo.GetVersionInfo(Assembly.GetExecutingAssembly().Location).ProductVersion ?? "";
    public static readonly string? RevisionHash = Version.Contains("-r") ? Version.Substring(Version.IndexOf("-r")+2) : null;

    #if DEBUG
    public static readonly bool IsDebugBuild = true;
    #else
    public static readonly bool IsDebugBuild = false;
    #endif

    public static bool IsOutdatedVersion { get; internal set; }
    public static AppJsonSettings Settings => Instance.JsonSettings;

    public abstract class SettingWrapperBase<T>(string settingKey)
    {
        public string SettingKey { get; } = settingKey;

        public event Action<T>? ValueChanged;
        public abstract T Get();

        protected void OnValueChanged(T value) => ValueChanged?.Invoke(value);
    }

    public sealed class SettingWrapper<T>(string settingKey, ReaderWriterLockSlim _lock, T initial)
        : SettingWrapperBase<T>(settingKey) where T : struct, IEquatable<T>
    {
        internal T value = initial;

        private readonly T Initial = initial;

        public bool IsInitial => Initial.Equals(value);
        public override T Get() => _lock.Read(() => value);
        public void Set(T value) => SetAndSave(value, (v) => {
            this.value = value;
            OnValueChanged(v);
        });
        public void Reset() => Set(Initial);

        public override string ToString() => Get().ToString()!;

        public static implicit operator T(SettingWrapper<T> vv) => vv.Get();
    }

    public sealed class ClassSettingWrapper<T>(string settingKey, ReaderWriterLockSlim _lock, Func<T>? initial = default)
        : SettingWrapperBase<T?>(settingKey) where T : class
    {
        internal T? value = initial?.Invoke() ?? default;

        private readonly T? Initial = initial?.Invoke() ?? default;

        public bool IsInitial => value == null ? Initial == null : value.Equals(Initial);
        public override T? Get() => _lock.Read(() => value);
        public void Set(T? value) => SetAndSave(value, (v) => {
            this.value = value;
            OnValueChanged(v!);
        });
        public void Reset() => Set(Initial);

        public override string? ToString() => Get()?.ToString();

        public static implicit operator T?(ClassSettingWrapper<T> vv) => vv.Get();
    }

    public sealed class ComputedSetting<S1, T> : IDisposable
    {
        private readonly SettingWrapperBase<S1> setting;
        private readonly Func<S1, T> func;
        private T value = default!;

        public T Value {
            get {
                if (!_isInitialized) {
                    value = func.Invoke(setting.Get());
                    _isInitialized = true;
                }
                return value;
            }
        }

        private bool _isInitialized;

        public ComputedSetting(SettingWrapperBase<S1> setting, Func<S1, T> func)
        {
            setting.ValueChanged += UpdateValue;
            this.setting = setting;
            this.func = func;
        }

        private void UpdateValue(S1 source) => value = func.Invoke(source);

        public void Dispose()
        {
            setting.ValueChanged -= UpdateValue;
        }

        public static implicit operator T(ComputedSetting<S1, T> set) => set.Value;
    }

    public sealed class ComputedSetting2<S1, S2, T> : IDisposable
    {
        private readonly SettingWrapperBase<S1> setting1;
        private readonly SettingWrapperBase<S2> setting2;
        private readonly Func<S1, S2, T> func;
        private T value = default!;
        private S1 source1;
        private S2 source2;
        private bool _isInitialized;

        public T Value {
            get {
                if (!_isInitialized) {
                    value = func.Invoke(source1 = setting1.Get(), source2 = setting2.Get());
                    _isInitialized = true;
                }
                return value;
            }
        }

        public ComputedSetting2(SettingWrapperBase<S1> setting1, SettingWrapperBase<S2> setting2, Func<S1, S2, T> func)
        {
            setting1.ValueChanged += UpdateValue1;
            setting2.ValueChanged += UpdateValue2;
            source1 = default!;
            source2 = default!;
            this.setting1 = setting1;
            this.setting2 = setting2;
            this.func = func;
        }

        private void UpdateValue1(S1 source) => value = func.Invoke(source1 = source, source2);
        private void UpdateValue2(S2 source) => value = func.Invoke(source1, source2 = source);

        public void Dispose()
        {
            setting1.ValueChanged -= UpdateValue1;
            setting2.ValueChanged -= UpdateValue2;
        }

        public static implicit operator T(ComputedSetting2<S1, S2, T> set) => set.Value;
    }

    private Dictionary<string, AppGameConfig> gameConfigs = new();

    public static readonly string AppDataPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "REE-Content-Editor");

    private static readonly string IniFilepath = Path.Combine(AppDataPath, IniFilename);
    private static readonly string JsonFilepath = Path.Combine(AppDataPath, JsonFilename);

    public readonly SettingWrapper<int> MaxFps = new SettingWrapper<int>(Keys.MaxFps, _lock, 60);
    public readonly SettingWrapper<int> BackgroundMaxFps = new SettingWrapper<int>(Keys.BackgroundMaxFps, _lock, 30);
    public readonly ClassSettingWrapper<string> MainSelectedGame = new ClassSettingWrapper<string>(Keys.MainWindowGame, _lock);
    public readonly ClassSettingWrapper<string> MainActiveBundle = new ClassSettingWrapper<string>(Keys.MainActiveBundle, _lock);
    public readonly ClassSettingWrapper<string> BlenderPath = new ClassSettingWrapper<string>(Keys.BlenderPath, _lock);
    public readonly ClassSettingWrapper<string> RemoteDataSource = new ClassSettingWrapper<string>(Keys.RemoteDataSource, _lock);
    public readonly ClassSettingWrapper<string> GameConfigBaseFilepath = new ClassSettingWrapper<string>(Keys.GameConfigBaseFilepath, _lock);
    public readonly ClassSettingWrapper<string> CacheFilepath = new ClassSettingWrapper<string>(Keys.CacheFilepath, _lock, () => Path.Combine(AppDataPath, "cache"));
    public readonly ClassSettingWrapper<string> ThumbnailCacheFilepath = new ClassSettingWrapper<string>(Keys.ThumbnailCacheFilepath, _lock, () => Path.Combine(AppDataPath, "thumbs"));
    public readonly ClassSettingWrapper<string> BookmarksFilepath = new ClassSettingWrapper<string>(Keys.BookmarksFilepath, _lock, () => Path.Combine(AppDataPath, "user"));
    public readonly ClassSettingWrapper<string> ResourcesFilepath = new ClassSettingWrapper<string>(Keys.ResourcesFilepath, _lock, () => ResourceRepository.LocalResourceRepositoryFolder);
    public readonly ClassSettingWrapper<string> Theme = new ClassSettingWrapper<string>(Keys.Theme, _lock, () => "default");
    public readonly ClassSettingWrapper<string> ExternalTextEditor = new ClassSettingWrapper<string>(Keys.ExternalTextEditor, _lock);
    public readonly SettingWrapper<int> UnpackMaxThreads = new SettingWrapper<int>(Keys.UnpackMaxThreads, _lock, 4);
    public readonly SettingWrapper<ReeLib.via.Color> BackgroundColor = new SettingWrapper<ReeLib.via.Color>(Keys.BackgroundColor, _lock, new ReeLib.via.Color(115, 140, 153, 255));
    public readonly SettingWrapper<ReeLib.via.Color> MeshHighlightColor = new SettingWrapper<ReeLib.via.Color>(Keys.MeshHighlightColor, _lock, new ReeLib.via.Color(255, 128, 0, 150));
    public readonly SettingWrapper<bool> PrettyFieldLabels = new SettingWrapper<bool>(Keys.PrettyLabels, _lock, true);
    public readonly SettingWrapper<bool> ShowQuaternionsAsEuler = new SettingWrapper<bool>(Keys.QuaternionsAsEuler, _lock, true);
    public readonly SettingWrapper<bool> QuaternionsDisableAutoNormalize = new SettingWrapper<bool>(Keys.QuaternionsDisableAutoNormalize, _lock, false);
    public readonly SettingWrapper<int> LogLevel = new SettingWrapper<int>(Keys.LogLevel, _lock, (int)LogSeverity.Info);
    public readonly SettingWrapper<int> MaxUndoSteps = new SettingWrapper<int>(Keys.MaxUndoSteps, _lock, 250);
    public readonly SettingWrapper<int> AutoExpandFieldsCount = new SettingWrapper<int>(Keys.AutoExpandFieldsCount, _lock, 3);
    public readonly SettingWrapper<int> FontSize = new SettingWrapper<int>(Keys.FontSize, _lock, 20);
    public readonly SettingWrapper<bool> EnableUpdateCheck = new SettingWrapper<bool>(Keys.EnableUpdateCheck, _lock, true);
    public readonly SettingWrapper<bool> EnableKeyboardNavigation = new SettingWrapper<bool>(Keys.EnableKeyboardNavigation, _lock, true);
    public readonly SettingWrapper<bool> EnableGpuTexCompression = new SettingWrapper<bool>(Keys.EnableGpuTexCompression, _lock, true);
    public readonly SettingWrapper<bool> UsePakFilePreviewWindow = new SettingWrapper<bool>(Keys.UsePakFilePreviewWindow, _lock, true);
    public readonly SettingWrapper<bool> UsePakCompactFilePaths = new SettingWrapper<bool>(Keys.UsePakCompactFilePaths, _lock, true);
    public readonly SettingWrapper<int> PakTreeExpandMaxDepth = new SettingWrapper<int>(Keys.PakTreeExpandMaxDepth, _lock, 4);
    public readonly SettingWrapper<int> PakTreeExpandMaxDirs = new SettingWrapper<int>(Keys.PakTreeExpandMaxDirs, _lock, 250);
    public readonly SettingWrapper<bool> UseExperimentalGltfLoader = new SettingWrapper<bool>(Keys.UseExperimentalGltfLoader, _lock, true);
    public readonly SettingWrapper<bool> ShowFps = new SettingWrapper<bool>(Keys.ShowFps, _lock, false);
    public readonly SettingWrapper<bool> LogToFile = new SettingWrapper<bool>(Keys.LogToFile, _lock, true);
    public readonly SettingWrapper<bool> IsFirstTime = new SettingWrapper<bool>(Keys.IsFirstTime, _lock, true);
    public readonly SettingWrapper<bool> LoadFromNatives = new SettingWrapper<bool>(Keys.LoadFromNatives, _lock, false);
    public readonly SettingWrapper<bool> BundleDefaultSaveFullPath = new SettingWrapper<bool>(Keys.BundleDefaultSaveFullPath, _lock, false);
    public readonly ClassSettingWrapper<string> BundleCustomBaseTargetPath = new ClassSettingWrapper<string>(Keys.BundleCustomBaseTargetPath, _lock);
    public readonly SettingWrapper<bool> AlwaysIncludeBundleInPublish = new SettingWrapper<bool>(Keys.AlwaysIncludeBundleInPublish, _lock, true);
    public readonly SettingWrapper<Vector4> WindowRect = new SettingWrapper<Vector4>(Keys.WindowRect, _lock, new Vector4(50, 50, 1280, 720));
    public readonly SettingWrapper<DateTime> LastUpdateCheck = new SettingWrapper<DateTime>(Keys.LastUpdateCheck, _lock, DateTime.MinValue);
    public readonly SettingWrapper<bool> PauseAnimPlayerOnSeek = new SettingWrapper<bool>(Keys.PauseAnimPlayerOnSeek, _lock, true);
    public readonly SettingWrapper<bool> UseFullscreenAnimPlayback = new SettingWrapper<bool>(Keys.UseFullscreenAnimPlayback, _lock, false);
    public readonly SettingWrapper<bool> ShowMeshViewerOutlinerOnLeftSide = new SettingWrapper<bool>(Keys.ShowMeshViewerOutlinerOnLeftSide, _lock, false);
    public readonly SettingWrapper<bool> UseMeshViewerOutlinerHighlight = new SettingWrapper<bool>(Keys.UseMeshViewerOutlinerHighlight, _lock, true);
    public readonly SettingWrapper<bool> ExpandSettings = new SettingWrapper<bool>(Keys.ExpandSettings, _lock, false);
    public readonly SettingWrapper<int> DateFormat = new SettingWrapper<int>(Keys.DateFormat, _lock, 0);
    public readonly SettingWrapper<bool> ClockFormat = new SettingWrapper<bool>(Keys.ClockFormat, _lock, false);
    public readonly SettingWrapper<bool> DisableFileCloseWarning = new SettingWrapper<bool>(Keys.DisableFileCloseWarning, _lock, false);
    public readonly SettingWrapper<bool> AutoCloseFiles = new SettingWrapper<bool>(Keys.AutoCloseFiles, _lock, true);
    public readonly SettingWrapper<bool> UseMDFGroupedParams = new SettingWrapper<bool>(Keys.UseMDFGroupedParams, _lock, false);
    public readonly SettingWrapper<bool> UseMDFCompactView = new SettingWrapper<bool>(Keys.UseMDFCompactView, _lock, false);
    public readonly SettingWrapper<bool> UseBookmarkWindow = new SettingWrapper<bool>(Keys.UseBookmarkWindow, _lock, false);
    public readonly SettingWrapper<bool> DisableScriptSafetyWarning = new SettingWrapper<bool>(Keys.DisableScriptSafetyWarning, _lock, false);
    public readonly SettingWrapper<bool> UseSubPakForLooseTextures = new SettingWrapper<bool>(Keys.UseSubPakForLooseTextures, _lock, false);
    public readonly SettingWrapper<bool> UseSymlinkPatching = new SettingWrapper<bool>(Keys.UseSymlinkPatching, _lock, false);
    public readonly SettingWrapper<int> GameLaunchType = new SettingWrapper<int>(Keys.GameLaunchType, _lock, 0);
    public readonly SettingWrapper<int> PreferredLanguage = new SettingWrapper<int>(Keys.Language, _lock, (int)Language.English);
    public Language Language { get => (Language)PreferredLanguage.Get(); set => PreferredLanguage.Set((int)value); }

    public readonly SettingWrapper<int> PakDisplayModeValue = new SettingWrapper<int>(Keys.LogToFile, _lock, (int)FileDisplayMode.List);
    public FileDisplayMode PakDisplayMode { get => (FileDisplayMode)PakDisplayModeValue.Get(); set => PakDisplayModeValue.Set((int)value); }

    public readonly SettingWrapper<int> BundleDisplayModeValue = new SettingWrapper<int>(Keys.LogToFile, _lock, (int)BundleDisplayMode.Grid);
    public BundleDisplayMode BundleDisplayMode { get => (BundleDisplayMode)BundleDisplayModeValue.Get(); set => BundleDisplayModeValue.Set((int)value); }

    public readonly SettingWrapper<int> MacroDisplayModeValue = new SettingWrapper<int>(Keys.LogToFile, _lock, (int)MacroDisplayMode.Full);
    public MacroDisplayMode MacroDisplayMode { get => (MacroDisplayMode)MacroDisplayModeValue.Get(); set => MacroDisplayModeValue.Set((int)value); }

    public readonly SettingWrapper<bool> RenderAxis = new SettingWrapper<bool>(Keys.RenderAxis, _lock, true);
    public readonly SettingWrapper<bool> RenderMeshes = new SettingWrapper<bool>(Keys.RenderMeshes, _lock, true);
    public readonly SettingWrapper<bool> RenderColliders = new SettingWrapper<bool>(Keys.RenderColliders, _lock, true);
    public readonly SettingWrapper<bool> RenderRequestSetColliders = new SettingWrapper<bool>(Keys.RenderRequestSetColliders, _lock, true);
    public readonly SettingWrapper<bool> RenderLights = new SettingWrapper<bool>(Keys.RenderLights, _lock, true);
    public readonly SettingWrapper<bool> RenderChains = new SettingWrapper<bool>(Keys.RenderChains, _lock, true);
    public readonly SettingWrapper<bool> RenderOcclusion = new SettingWrapper<bool>(Keys.RenderOcclusion, _lock, true);

    public readonly SettingWrapper<KeyBinding> Key_Undo = new SettingWrapper<KeyBinding>(Keys.Key_Undo, _lock, new KeyBinding(ImGuiKey.Z, ctrl: true));
    public readonly SettingWrapper<KeyBinding> Key_Redo = new SettingWrapper<KeyBinding>(Keys.Key_Redo, _lock, new KeyBinding(ImGuiKey.Y, ctrl: true));
    public readonly SettingWrapper<KeyBinding> Key_Copy = new SettingWrapper<KeyBinding>(Keys.Key_Copy, _lock, new KeyBinding(ImGuiKey.C, ctrl: true));
    public readonly SettingWrapper<KeyBinding> Key_Paste = new SettingWrapper<KeyBinding>(Keys.Key_Paste, _lock, new KeyBinding(ImGuiKey.V, ctrl: true));
    public readonly SettingWrapper<KeyBinding> Key_Save = new SettingWrapper<KeyBinding>(Keys.Key_Save, _lock, new KeyBinding(ImGuiKey.S, ctrl: true));
    public readonly SettingWrapper<KeyBinding> Key_Open = new SettingWrapper<KeyBinding>(Keys.Key_Open, _lock, new KeyBinding(ImGuiKey.O, ctrl: true));
    public readonly SettingWrapper<KeyBinding> Key_OpenPakBrowser = new SettingWrapper<KeyBinding>(Keys.Key_OpenPakBrowser, _lock, new KeyBinding(ImGuiKey.B, ctrl: true));
    public readonly SettingWrapper<KeyBinding> Key_OpenFileSearch = new SettingWrapper<KeyBinding>(Keys.Key_OpenFileSearch, _lock, new KeyBinding(ImGuiKey.F, ctrl: true, shift: true));
    public readonly SettingWrapper<KeyBinding> Key_OpenMacroShelf = new SettingWrapper<KeyBinding>(Keys.Key_OpenMacroShelf, _lock, new KeyBinding(ImGuiKey.M, ctrl: true));
    public readonly SettingWrapper<KeyBinding> Key_Back = new SettingWrapper<KeyBinding>(Keys.Key_Back, _lock, new KeyBinding(ImGuiKey.Backspace));
    public readonly SettingWrapper<KeyBinding> Key_Close = new SettingWrapper<KeyBinding>(Keys.Key_Close, _lock, new KeyBinding(ImGuiKey.W, ctrl: true));
    public readonly SettingWrapper<KeyBinding> Key_HomePage = new SettingWrapper<KeyBinding>(Keys.Key_HomePage, _lock, new KeyBinding(ImGuiKey.H, ctrl: true, shift: true));
    public readonly SettingWrapper<KeyBinding> Key_HotkeyHint = new SettingWrapper<KeyBinding>(Keys.Key_HotkeyHint, _lock, new KeyBinding(ImGuiKey.F1));
    public readonly SettingWrapper<KeyBinding> Key_PakBrowser_Bookmark = new SettingWrapper<KeyBinding>(Keys.Key_PakBrowser_Bookmark, _lock, new KeyBinding(ImGuiKey.D, ctrl: true));
    public readonly SettingWrapper<KeyBinding> Key_PakBrowser_OpenBookmarks = new SettingWrapper<KeyBinding>(Keys.Key_PakBrowser_OpenBookmarks, _lock, new KeyBinding(ImGuiKey.B, ctrl: true, shift: true));
    public readonly SettingWrapper<KeyBinding> Key_PakBrowser_JumpToPageTop = new SettingWrapper<KeyBinding>(Keys.Key_PakBrowser_JumpToPageTop, _lock, new KeyBinding(ImGuiKey.Home));
    public readonly SettingWrapper<KeyBinding> Key_MeshViewer_PauseAnim = new SettingWrapper<KeyBinding>(Keys.Key_MeshViewer_PauseAnim, _lock, new KeyBinding(ImGuiKey.Space));
    public readonly SettingWrapper<KeyBinding> Key_MeshViewer_NextAnimFrame = new SettingWrapper<KeyBinding>(Keys.Key_MeshViewer_NextAnimFrame, _lock, new KeyBinding(ImGuiKey.RightArrow));
    public readonly SettingWrapper<KeyBinding> Key_MeshViewer_PrevAnimFrame = new SettingWrapper<KeyBinding>(Keys.Key_MeshViewer_PrevAnimFrame, _lock, new KeyBinding(ImGuiKey.LeftArrow));
    public readonly SettingWrapper<KeyBinding> Key_MeshViewer_IncreaseAnimSpeed = new SettingWrapper<KeyBinding>(Keys.Key_MeshViewer_IncreaseAnimSpeed, _lock, new KeyBinding(ImGuiKey.UpArrow));
    public readonly SettingWrapper<KeyBinding> Key_MeshViewer_DecreaseAnimSpeed = new SettingWrapper<KeyBinding>(Keys.Key_MeshViewer_DecreaseAnimSpeed, _lock, new KeyBinding(ImGuiKey.DownArrow));
    public readonly SettingWrapper<KeyBinding> Key_MeshViewer_CameraTranslate = new SettingWrapper<KeyBinding>(Keys.Key_MeshViewer_CameraTranslate, _lock, new KeyBinding(ImGuiKey.MouseRight, wasd: true));
    public readonly SettingWrapper<KeyBinding> Key_MeshViewer_CameraRotate = new SettingWrapper<KeyBinding>(Keys.Key_MeshViewer_CameraRotate, _lock, new KeyBinding(ImGuiKey.MouseRight));
    public readonly SettingWrapper<KeyBinding> Key_MeshViewer_CameraZoom = new SettingWrapper<KeyBinding>(Keys.Key_MeshViewer_CameraZoom, _lock, new KeyBinding(ImGuiKey.MouseWheelY));
    public readonly SettingWrapper<bool> Key_MeshViewer_CameraTranslateInvert = new SettingWrapper<bool>(Keys.Key_MeshViewer_CameraTranslateInvert, _lock, false);
    public readonly SettingWrapper<bool> Key_MeshViewer_CameraRotateInvert = new SettingWrapper<bool>(Keys.Key_MeshViewer_CameraRotateInvert, _lock, false);
    public readonly SettingWrapper<bool> Key_MeshViewer_CameraZoomInvert = new SettingWrapper<bool>(Keys.Key_MeshViewer_CameraZoomInvert, _lock, false);
    public readonly SettingWrapper<KeyBinding> Key_MeshViewer_OrthoCameraTranslate = new SettingWrapper<KeyBinding>(Keys.Key_MeshViewer_OrthoCameraTranslate, _lock, new KeyBinding(ImGuiKey.MouseMiddle, shift: true));
    public readonly SettingWrapper<KeyBinding> Key_MeshViewer_OrthoCameraRotate = new SettingWrapper<KeyBinding>(Keys.Key_MeshViewer_OrthoCameraRotate, _lock, new KeyBinding(ImGuiKey.MouseMiddle));
    public readonly SettingWrapper<KeyBinding> Key_MeshViewer_OrthoCameraZoom = new SettingWrapper<KeyBinding>(Keys.Key_MeshViewer_OrthoCameraZoom, _lock, new KeyBinding(ImGuiKey.MouseWheelY));
    public readonly SettingWrapper<bool> Key_MeshViewer_OrthoCameraTranslateInvert = new SettingWrapper<bool>(Keys.Key_MeshViewer_OrthoCameraTranslateInvert, _lock, true);
    public readonly SettingWrapper<bool> Key_MeshViewer_OrthoCameraRotateInvert = new SettingWrapper<bool>(Keys.Key_MeshViewer_OrthoCameraRotateInvert, _lock, false);
    public readonly SettingWrapper<bool> Key_MeshViewer_OrthoCameraZoomInvert = new SettingWrapper<bool>(Keys.Key_MeshViewer_OrthoCameraZoomInvert, _lock, false);
    public readonly SettingWrapper<KeyBinding> Key_MeshViewer_PivotCameraTranslate = new SettingWrapper<KeyBinding>(Keys.Key_MeshViewer_PivotCameraTranslate, _lock, new KeyBinding(ImGuiKey.MouseMiddle, shift: true));
    public readonly SettingWrapper<KeyBinding> Key_MeshViewer_PivotCameraRotate = new SettingWrapper<KeyBinding>(Keys.Key_MeshViewer_PivotCameraRotate, _lock, new KeyBinding(ImGuiKey.MouseMiddle));
    public readonly SettingWrapper<KeyBinding> Key_MeshViewer_PivotCameraZoom = new SettingWrapper<KeyBinding>(Keys.Key_MeshViewer_PivotCameraZoom, _lock, new KeyBinding(ImGuiKey.MouseWheelY));
    public readonly SettingWrapper<bool> Key_MeshViewer_PivotCameraTranslateInvert = new SettingWrapper<bool>(Keys.Key_MeshViewer_PivotCameraTranslateInvert, _lock, true);
    public readonly SettingWrapper<bool> Key_MeshViewer_PivotCameraRotateInvert = new SettingWrapper<bool>(Keys.Key_MeshViewer_PivotCameraRotateInvert, _lock, false);
    public readonly SettingWrapper<bool> Key_MeshViewer_PivotCameraZoomInvert = new SettingWrapper<bool>(Keys.Key_MeshViewer_PivotCameraZoomInvert, _lock, false);
    public readonly SettingWrapper<KeyBinding> Key_MeshViewer_MoveGeometry = new SettingWrapper<KeyBinding>(Keys.Key_MeshViewer_MoveGeometry, _lock, new KeyBinding(ImGuiKey.G));
    public readonly SettingWrapper<KeyBinding> Key_MeshViewer_SelectAll = new SettingWrapper<KeyBinding>(Keys.Key_MeshViewer_SelectAll, _lock, new KeyBinding(ImGuiKey.A));
    public readonly SettingWrapper<KeyBinding> Key_MeshViewer_VertexSelection = new SettingWrapper<KeyBinding>(Keys.Key_MeshViewer_VertexSelection, _lock, new KeyBinding(ImGuiKey.Key1));
    public readonly SettingWrapper<KeyBinding> Key_MeshViewer_EdgeSelection = new SettingWrapper<KeyBinding>(Keys.Key_MeshViewer_EdgeSelection, _lock, new KeyBinding(ImGuiKey.Key2));
    public readonly SettingWrapper<KeyBinding> Key_MeshViewer_FaceSelection = new SettingWrapper<KeyBinding>(Keys.Key_MeshViewer_FaceSelection, _lock, new KeyBinding(ImGuiKey.Key3));
    public readonly SettingWrapper<KeyBinding> Key_MeshViewer_ToggleOutliner = new SettingWrapper<KeyBinding>(Keys.Key_MeshViewer_ToggleOutliner, _lock, new KeyBinding(ImGuiKey.T, ctrl: true));
    public readonly SettingWrapper<KeyBinding> Key_MeshViewer_ResetView = new SettingWrapper<KeyBinding>(Keys.Key_MeshViewer_ResetView, _lock, new KeyBinding(ImGuiKey.Keypad0, ctrl: true));
    public readonly SettingWrapper<KeyBinding> Key_TextureViewer_ResetView = new SettingWrapper<KeyBinding>(Keys.Key_TextureViewer_ResetView, _lock, new KeyBinding(ImGuiKey.Keypad0, ctrl: true));
    public readonly SettingWrapper<KeyBinding> Key_TextureViewer_ZoomIn = new SettingWrapper<KeyBinding>(Keys.Key_TextureViewer_ZoomIn, _lock, new KeyBinding(ImGuiKey.Equal, ctrl: true));
    public readonly SettingWrapper<KeyBinding> Key_TextureViewer_ZoomOut = new SettingWrapper<KeyBinding>(Keys.Key_TextureViewer_ZoomOut, _lock, new KeyBinding(ImGuiKey.Minus, ctrl: true));
    public readonly SettingWrapper<KeyBinding> Key_TextureViewer_NextChannel = new SettingWrapper<KeyBinding>(Keys.Key_TextureViewer_NextChannel, _lock, new KeyBinding(ImGuiKey.RightArrow));
    public readonly SettingWrapper<KeyBinding> Key_TextureViewer_PrevChannel = new SettingWrapper<KeyBinding>(Keys.Key_TextureViewer_PrevChannel, _lock, new KeyBinding(ImGuiKey.LeftArrow));
    public readonly SettingWrapper<KeyBinding> Key_Scene_Hide = new SettingWrapper<KeyBinding>(Keys.Key_Scene_Hide, _lock, new KeyBinding(ImGuiKey.H));
    public readonly SettingWrapper<KeyBinding> Key_Scene_UnhideAll = new SettingWrapper<KeyBinding>(Keys.Key_Scene_UnhideAll, _lock, new KeyBinding(ImGuiKey.H, alt: true));
    public readonly SettingWrapper<KeyBinding> Key_Scene_Focus3D = new SettingWrapper<KeyBinding>(Keys.Key_Scene_Focus3D, _lock, new KeyBinding(ImGuiKey.F));
    public readonly SettingWrapper<KeyBinding> Key_Scene_FocusUI = new SettingWrapper<KeyBinding>(Keys.Key_Scene_FocusUI, _lock, new KeyBinding(ImGuiKey.F, shift: true));
    public readonly SettingWrapper<KeyBinding> Key_Scene_Delete = new SettingWrapper<KeyBinding>(Keys.Key_Scene_Delete, _lock, new KeyBinding(ImGuiKey.Delete));
    public readonly SettingWrapper<KeyBinding> Key_UVS_Pause = new SettingWrapper<KeyBinding>(Keys.Key_UVS_Pause, _lock, new KeyBinding(ImGuiKey.Space));
    public readonly SettingWrapper<KeyBinding> Key_UVS_NextPattern = new SettingWrapper<KeyBinding>(Keys.Key_UVS_NextPattern, _lock, new KeyBinding(ImGuiKey.RightArrow));
    public readonly SettingWrapper<KeyBinding> Key_UVS_PrevPattern = new SettingWrapper<KeyBinding>(Keys.Key_UVS_PrevPattern, _lock, new KeyBinding(ImGuiKey.LeftArrow));
    public readonly SettingWrapper<KeyBinding> Key_UVS_IncreaseSpeed = new SettingWrapper<KeyBinding>(Keys.Key_UVS_IncreaseSpeed, _lock, new KeyBinding(ImGuiKey.UpArrow));
    public readonly SettingWrapper<KeyBinding> Key_UVS_DecreaseSpeed = new SettingWrapper<KeyBinding>(Keys.Key_UVS_DecreaseSpeed, _lock, new KeyBinding(ImGuiKey.DownArrow));

    public string ConfigBasePath => GameConfigBaseFilepath.Get() ?? Path.Combine(AppContext.BaseDirectory, "configs");

    public AppJsonSettings JsonSettings { get; private set; } = new();

    public static ComputedSetting<S1, T> Computed<S1, T>(SettingWrapperBase<S1> s1, Func<S1, T> func) => new ComputedSetting<S1, T>(s1, func);
    public static ComputedSetting2<S1, S2, T> Computed<S1, S2, T>(SettingWrapperBase<S1> s1, SettingWrapperBase<S2> s2, Func<S1, S2, T> func) => new ComputedSetting2<S1, S2, T>(s1, s2, func);

    public string? GetGamePath(GameIdentifier game) => _lock.Read(() => gameConfigs.GetValueOrDefault(game.name)?.gamepath);
    public void SetGamePath(GameIdentifier game, string path) => SetForGameAndSave(game.name, path, (cfg, val) => cfg.gamepath = val);
    public string? GetGameExtractPath(GameIdentifier game) => _lock.Read(() => gameConfigs.GetValueOrDefault(game.name)?.gameExtractPath);
    public void SetGameExtractPath(GameIdentifier game, string path) => SetForGameAndSave(game.name, path, (cfg, val) => cfg.gameExtractPath = val);
    public string? GetGameRszJsonPath(GameIdentifier game) => _lock.Read(() => gameConfigs.GetValueOrDefault(game.name)?.rszJson);
    public void SetGameRszJsonPath(GameIdentifier game, string path) => SetForGameAndSave(game.name, path, (cfg, val) => cfg.rszJson = val);
    public string? GetGameFilelist(GameIdentifier game) => _lock.Read(() => gameConfigs.GetValueOrDefault(game.name)?.filelist);
    public void SetGameFilelist(GameIdentifier game, string path) => SetForGameAndSave(game.name, path, (cfg, val) => cfg.filelist = val);
    public string? GetGameExecutablePath(GameIdentifier game) => _lock.Read(() => gameConfigs.GetValueOrDefault(game.name)?.gameExe);
    public void SetGameExecutablePath(GameIdentifier game, string path) => SetForGameAndSave(game.name, path, (cfg, val) => cfg.gameExe = val);
    public Platform GetGamePlatform(GameIdentifier game) => _lock.Read(() => gameConfigs.GetValueOrDefault(game.name)?.platform ?? Platform.Unknown);
    public void SetGamePlatform(GameIdentifier game, Platform platformId) => SetForGameAndSave(game.name, platformId, (cfg, val) => cfg.platform = val);

    public string GetGameUserPath(GameIdentifier game) => Path.Combine(BookmarksFilepath.Get() ?? Path.Combine(AppDataPath, "user"), game.name);
    public string LuaUserPath => Path.Combine(BookmarksFilepath.Get() ?? AppDataPath, "lua");

    public bool HasAnyGameConfigured => _lock.Read(() => gameConfigs.Any(g => !string.IsNullOrEmpty(g.Value?.gamepath)));
    public IEnumerable<string> ConfiguredGames => _lock.Read(() => gameConfigs.Where(kv => !string.IsNullOrEmpty(kv.Value.gamepath)).Select(kv => kv.Key));


    public List<(string name, bool supported)> GetGamelist()
    {
        var names = Enum.GetNames<GameName>().Except([nameof(GameName.unknown)]).Select(name => (name, false)).ToList();
        var configured = _lock.Read(() => gameConfigs.Where(kv => !string.IsNullOrEmpty(kv.Value.gamepath)).Select(kv => kv.Key));
        foreach (var conf in configured) {
            var index = names.IndexOf((conf, false));
            if (index == -1) {
                names.Add((conf, true));
            } else {
                names[index] = (conf, true);
            }
        }
        return names;
    }

    private static void SetAndSave<TValue>(TValue value, Action<TValue> func)
    {
        _lock.Write(value, func);
        _lock.ReadCallback(SaveConfigToIni);
    }

    private static void SetForGameAndSave<TValue>(string game, TValue value, Action<AppGameConfig, TValue> func)
    {
        _lock.EnterWriteLock();
        try {
            var instance = Instance;
            if (!instance.gameConfigs.TryGetValue(game, out var data)){
                instance.gameConfigs[game] = data = new ();
            }
            func.Invoke(data, value);
        } finally {
            _lock.ExitWriteLock();
        }
        _lock.ReadCallback(SaveConfigToIni);
    }

    public void SaveJsonConfig()
    {
        var dir = Path.GetDirectoryName(JsonFilepath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        using var fs = File.Create(JsonFilepath);
        JsonSerializer.Serialize(fs, JsonSettings, JsonConfig.configJsonOptions);
    }

    public void LoadJsonConfig()
    {
        var path = JsonFilepath;
        if (!File.Exists(path)) {
            if (!File.Exists(JsonFilename)) return;
            path = JsonFilename;
        }

        using var fs = File.OpenRead(path);
        try {
            var settings = JsonSerializer.Deserialize<AppJsonSettings>(fs, JsonConfig.configJsonOptions);
            if (settings == null) throw new Exception("Null settings");
            JsonSettings = settings;
        } catch (Exception e) {
            Logger.Error("Failed to load app settings from JSON: " + e.Message);
        }
    }

    public static void SaveConfigToIni()
    {
        var instance = Instance;
        var items = new List<(string, string, string?)>() {
            (Keys.MaxFps, instance.MaxFps.value.ToString(CultureInfo.InvariantCulture), null),
            (Keys.BackgroundMaxFps, instance.BackgroundMaxFps.value.ToString(CultureInfo.InvariantCulture), null),
            (Keys.ShowFps, instance.ShowFps.value.ToString(), null),
            (Keys.LogToFile, instance.LogToFile.value.ToString(), null),
            (Keys.IsFirstTime, instance.IsFirstTime.value.ToString(), null),
            (Keys.LoadFromNatives, instance.LoadFromNatives.value.ToString(), null),
            (Keys.BundleDefaultSaveFullPath, instance.BundleDefaultSaveFullPath.value.ToString(), null),
            (Keys.AlwaysIncludeBundleInPublish, instance.AlwaysIncludeBundleInPublish.value.ToString(), null),
            (Keys.MainWindowGame, instance.MainSelectedGame.value?.ToString() ?? "", null),
            (Keys.MainActiveBundle, instance.MainActiveBundle.value?.ToString() ?? "", null),
            (Keys.BlenderPath, instance.BlenderPath.value?.ToString() ?? "", null),
            (Keys.UnpackMaxThreads, instance.UnpackMaxThreads.value.ToString(), null),
            (Keys.RemoteDataSource, instance.RemoteDataSource.value?.ToString() ?? "", null),
            (Keys.GameConfigBaseFilepath, instance.GameConfigBaseFilepath.value?.ToString() ?? "", null),
            (Keys.CacheFilepath, instance.CacheFilepath.value?.ToString() ?? "", null),
            (Keys.ThumbnailCacheFilepath, instance.ThumbnailCacheFilepath.value?.ToString() ?? "", null),
            (Keys.BookmarksFilepath, instance.BookmarksFilepath.value?.ToString() ?? "", null),
            (Keys.ResourcesFilepath, instance.ResourcesFilepath.value?.ToString() ?? "", null),
            (Keys.ExternalTextEditor, instance.ExternalTextEditor.value?.ToString() ?? "", null),
            (Keys.BundleCustomBaseTargetPath, instance.BundleCustomBaseTargetPath.value?.ToString() ?? "", null),
            (Keys.Theme, instance.Theme.value?.ToString() ?? "", null),
            (Keys.BackgroundColor, instance.BackgroundColor.value.ToString(), null),
            (Keys.MeshHighlightColor, instance.MeshHighlightColor.value.ToString(), null),
            (Keys.LogLevel, instance.LogLevel.value.ToString(), null),
            (Keys.MaxUndoSteps, instance.MaxUndoSteps.value.ToString(), null),
            (Keys.AutoExpandFieldsCount, instance.AutoExpandFieldsCount.value.ToString(), null),
            (Keys.FontSize, instance.FontSize.value.ToString(), null),
            (Keys.WindowRect, instance.WindowRect.value.ToString("", CultureInfo.InvariantCulture).Replace("<", "").Replace(">", ""), null),
            (Keys.LastUpdateCheck, instance.LastUpdateCheck.value.ToString("O"), null),
            (Keys.EnableUpdateCheck, instance.EnableUpdateCheck.value.ToString(), null),
            (Keys.EnableKeyboardNavigation, instance.EnableKeyboardNavigation.value.ToString(), null),
            (Keys.EnableGpuTexCompression, instance.EnableGpuTexCompression.value.ToString(), null),
            (Keys.UsePakFilePreviewWindow, instance.UsePakFilePreviewWindow.value.ToString(), null),
            (Keys.UsePakCompactFilePaths, instance.UsePakCompactFilePaths.value.ToString(), null),
            (Keys.UseExperimentalGltfLoader, instance.UseExperimentalGltfLoader.value.ToString(), null),
            (Keys.PakDisplayMode, instance.PakDisplayModeValue.value.ToString(), null),
            (Keys.PakTreeExpandMaxDepth, instance.PakTreeExpandMaxDepth.value.ToString(), null),
            (Keys.PakTreeExpandMaxDirs, instance.PakTreeExpandMaxDirs.value.ToString(), null),
            (Keys.BundleDisplayMode, instance.BundleDisplayModeValue.value.ToString(), null),
            (Keys.MacroDisplayMode, instance.MacroDisplayModeValue.value.ToString(), null),
            (Keys.PrettyLabels, instance.PrettyFieldLabels.value.ToString(), null),
            (Keys.QuaternionsAsEuler, instance.ShowQuaternionsAsEuler.value.ToString(), null),
            (Keys.QuaternionsDisableAutoNormalize, instance.QuaternionsDisableAutoNormalize.value.ToString(), null),
            (Keys.PauseAnimPlayerOnSeek, instance.PauseAnimPlayerOnSeek.value.ToString(), null),
            (Keys.UseFullscreenAnimPlayback, instance.UseFullscreenAnimPlayback.value.ToString(), null),
            (Keys.ShowMeshViewerOutlinerOnLeftSide, instance.ShowMeshViewerOutlinerOnLeftSide.value.ToString(), null),
            (Keys.UseMeshViewerOutlinerHighlight, instance.UseMeshViewerOutlinerHighlight.value.ToString(), null),
            (Keys.ExpandSettings, instance.ExpandSettings.value.ToString(), null),
            (Keys.DateFormat, instance.DateFormat.value.ToString(), null),
            (Keys.ClockFormat, instance.ClockFormat.value.ToString(), null),
            (Keys.DisableFileCloseWarning, instance.DisableFileCloseWarning.value.ToString(), null),
            (Keys.AutoCloseFiles, instance.AutoCloseFiles.value.ToString(), null),
            (Keys.UseMDFGroupedParams, instance.UseMDFGroupedParams.value.ToString(), null),
            (Keys.UseMDFCompactView, instance.UseMDFCompactView.value.ToString(), null),
            (Keys.UseBookmarkWindow, instance.UseBookmarkWindow.value.ToString(), null),
            (Keys.DisableScriptSafetyWarning, instance.DisableScriptSafetyWarning.value.ToString(), null),
            (Keys.UseSubPakForLooseTextures, instance.UseSubPakForLooseTextures.value.ToString(), null),
            (Keys.UseSymlinkPatching, instance.UseSymlinkPatching.value.ToString(), null),
            (Keys.GameLaunchType, instance.GameLaunchType.value.ToString(), null),
            (Keys.Language, ((Language)instance.PreferredLanguage.value).ToString(), null),

            (Keys.RenderAxis, instance.RenderAxis.value.ToString(), null),
            (Keys.RenderMeshes, instance.RenderMeshes.value.ToString(), null),
            (Keys.RenderColliders, instance.RenderColliders.value.ToString(), null),
            (Keys.RenderRequestSetColliders, instance.RenderRequestSetColliders.value.ToString(), null),
            (Keys.RenderLights, instance.RenderLights.value.ToString(), null),
            (Keys.RenderChains, instance.RenderChains.value.ToString(), null),
            (Keys.RenderOcclusion, instance.RenderOcclusion.value.ToString(), null),

            (Keys.Key_Undo, instance.Key_Undo.value.ToString(), "Keys"),
            (Keys.Key_Redo, instance.Key_Redo.value.ToString(), "Keys"),
            (Keys.Key_Copy, instance.Key_Copy.value.ToString(), "Keys"),
            (Keys.Key_Paste, instance.Key_Paste.value.ToString(), "Keys"),
            (Keys.Key_Save, instance.Key_Save.value.ToString(), "Keys"),
            (Keys.Key_Open, instance.Key_Open.value.ToString(), "Keys"),
            (Keys.Key_OpenPakBrowser, instance.Key_OpenPakBrowser.value.ToString(), "Keys"),
            (Keys.Key_OpenFileSearch, instance.Key_OpenFileSearch.value.ToString(), "Keys"),
            (Keys.Key_OpenMacroShelf, instance.Key_OpenMacroShelf.value.ToString(), "Keys"),
            (Keys.Key_Back, instance.Key_Back.value.ToString(), "Keys"),
            (Keys.Key_Close, instance.Key_Close.value.ToString(), "Keys"),
            (Keys.Key_HomePage, instance.Key_HomePage.value.ToString(), "Keys"),
            (Keys.Key_HotkeyHint, instance.Key_HotkeyHint.value.ToString(), "Keys"),
            (Keys.Key_PakBrowser_Bookmark, instance.Key_PakBrowser_Bookmark.value.ToString(), "Keys"),
            (Keys.Key_PakBrowser_OpenBookmarks, instance.Key_PakBrowser_OpenBookmarks.value.ToString(), "Keys"),
            (Keys.Key_PakBrowser_OpenBookmarks, instance.Key_PakBrowser_OpenBookmarks.value.ToString(), "Keys"),
            (Keys.Key_PakBrowser_JumpToPageTop, instance.Key_PakBrowser_JumpToPageTop.value.ToString(), "Keys"),
            (Keys.Key_MeshViewer_PauseAnim, instance.Key_MeshViewer_PauseAnim.value.ToString(), "Keys"),
            (Keys.Key_MeshViewer_NextAnimFrame, instance.Key_MeshViewer_NextAnimFrame.value.ToString(), "Keys"),
            (Keys.Key_MeshViewer_PrevAnimFrame, instance.Key_MeshViewer_PrevAnimFrame.value.ToString(), "Keys"),
            (Keys.Key_MeshViewer_IncreaseAnimSpeed, instance.Key_MeshViewer_IncreaseAnimSpeed.value.ToString(), "Keys"),
            (Keys.Key_MeshViewer_DecreaseAnimSpeed, instance.Key_MeshViewer_DecreaseAnimSpeed.value.ToString(), "Keys"),
            (Keys.Key_MeshViewer_CameraTranslate, instance.Key_MeshViewer_CameraTranslate.value.ToString(), "Keys"),
            (Keys.Key_MeshViewer_CameraRotate, instance.Key_MeshViewer_CameraRotate.value.ToString(), "Keys"),
            (Keys.Key_MeshViewer_CameraZoom, instance.Key_MeshViewer_CameraZoom.value.ToString(), "Keys"),
            (Keys.Key_MeshViewer_CameraTranslateInvert, instance.Key_MeshViewer_CameraTranslateInvert.value.ToString(), "Keys"),
            (Keys.Key_MeshViewer_CameraRotateInvert, instance.Key_MeshViewer_CameraRotateInvert.value.ToString(), "Keys"),
            (Keys.Key_MeshViewer_CameraZoomInvert, instance.Key_MeshViewer_CameraZoomInvert.value.ToString(), "Keys"),
            (Keys.Key_MeshViewer_OrthoCameraTranslate, instance.Key_MeshViewer_OrthoCameraTranslate.value.ToString(), "Keys"),
            (Keys.Key_MeshViewer_OrthoCameraRotate, instance.Key_MeshViewer_OrthoCameraRotate.value.ToString(), "Keys"),
            (Keys.Key_MeshViewer_OrthoCameraZoom, instance.Key_MeshViewer_OrthoCameraZoom.value.ToString(), "Keys"),
            (Keys.Key_MeshViewer_OrthoCameraTranslateInvert, instance.Key_MeshViewer_OrthoCameraTranslateInvert.value.ToString(), "Keys"),
            (Keys.Key_MeshViewer_OrthoCameraRotateInvert, instance.Key_MeshViewer_OrthoCameraRotateInvert.value.ToString(), "Keys"),
            (Keys.Key_MeshViewer_OrthoCameraZoomInvert, instance.Key_MeshViewer_OrthoCameraZoomInvert.value.ToString(), "Keys"),
            (Keys.Key_MeshViewer_PivotCameraTranslate, instance.Key_MeshViewer_PivotCameraTranslate.value.ToString(), "Keys"),
            (Keys.Key_MeshViewer_PivotCameraRotate, instance.Key_MeshViewer_PivotCameraRotate.value.ToString(), "Keys"),
            (Keys.Key_MeshViewer_PivotCameraZoom, instance.Key_MeshViewer_PivotCameraZoom.value.ToString(), "Keys"),
            (Keys.Key_MeshViewer_PivotCameraTranslateInvert, instance.Key_MeshViewer_PivotCameraTranslateInvert.value.ToString(), "Keys"),
            (Keys.Key_MeshViewer_PivotCameraRotateInvert, instance.Key_MeshViewer_PivotCameraRotateInvert.value.ToString(), "Keys"),
            (Keys.Key_MeshViewer_PivotCameraZoomInvert, instance.Key_MeshViewer_PivotCameraZoomInvert.value.ToString(), "Keys"),
            (Keys.Key_MeshViewer_MoveGeometry, instance.Key_MeshViewer_MoveGeometry.value.ToString(), "Keys"),
            (Keys.Key_MeshViewer_SelectAll, instance.Key_MeshViewer_SelectAll.value.ToString(), "Keys"),
            (Keys.Key_MeshViewer_VertexSelection, instance.Key_MeshViewer_VertexSelection.value.ToString(), "Keys"),
            (Keys.Key_MeshViewer_EdgeSelection, instance.Key_MeshViewer_EdgeSelection.value.ToString(), "Keys"),
            (Keys.Key_MeshViewer_FaceSelection, instance.Key_MeshViewer_FaceSelection.value.ToString(), "Keys"),
            (Keys.Key_MeshViewer_ToggleOutliner, instance.Key_MeshViewer_ToggleOutliner.value.ToString(), "Keys"),
            (Keys.Key_MeshViewer_ResetView, instance.Key_MeshViewer_ResetView.value.ToString(), "Keys"),
            (Keys.Key_TextureViewer_ResetView, instance.Key_TextureViewer_ResetView.value.ToString(), "Keys"),
            (Keys.Key_TextureViewer_ZoomIn, instance.Key_TextureViewer_ZoomIn.value.ToString(), "Keys"),
            (Keys.Key_TextureViewer_ZoomOut, instance.Key_TextureViewer_ZoomOut.value.ToString(), "Keys"),
            (Keys.Key_TextureViewer_NextChannel, instance.Key_TextureViewer_NextChannel.value.ToString(), "Keys"),
            (Keys.Key_TextureViewer_PrevChannel, instance.Key_TextureViewer_PrevChannel.value.ToString(), "Keys"),
            (Keys.Key_Scene_Hide, instance.Key_Scene_Hide.value.ToString(), "Keys"),
            (Keys.Key_Scene_UnhideAll, instance.Key_Scene_UnhideAll.value.ToString(), "Keys"),
            (Keys.Key_Scene_Focus3D, instance.Key_Scene_Focus3D.value.ToString(), "Keys"),
            (Keys.Key_Scene_FocusUI, instance.Key_Scene_FocusUI.value.ToString(), "Keys"),
            (Keys.Key_Scene_Delete, instance.Key_Scene_Delete.value.ToString(), "Keys"),
            (Keys.Key_UVS_Pause, instance.Key_UVS_Pause.value.ToString(), "Keys"),
            (Keys.Key_UVS_NextPattern, instance.Key_UVS_NextPattern.value.ToString(), "Keys"),
            (Keys.Key_UVS_PrevPattern, instance.Key_UVS_PrevPattern.value.ToString(), "Keys"),
            (Keys.Key_UVS_IncreaseSpeed, instance.Key_UVS_IncreaseSpeed.value.ToString(), "Keys"),
            (Keys.Key_UVS_DecreaseSpeed, instance.Key_UVS_DecreaseSpeed.value.ToString(), "Keys"),
        };
        foreach (var (game, data) in instance.gameConfigs) {
            if (!string.IsNullOrEmpty(data.gamepath)) {
                items.Add((Keys.Gamepath, data.gamepath, game));
            }
            if (data.platform != Platform.Unknown) {
                items.Add((Keys.Platform, data.platform.ToString(), game));
            }
            if (!string.IsNullOrEmpty(data.gameExe)) {
                items.Add((Keys.GameExePath, data.gameExe, game));
            }
            if (!string.IsNullOrEmpty(data.gameExtractPath)) {
                items.Add((Keys.GameExtractPath, data.gameExtractPath, game));
            }
            if (!string.IsNullOrEmpty(data.filelist)) {
                items.Add((Keys.FilelistPath, data.filelist, game));
            }
            if (!string.IsNullOrEmpty(data.rszJson)) {
                items.Add((Keys.RszJsonPath, data.rszJson, game));
            }
        }
        IniFile.WriteToFile(IniFilepath, items);
    }

    public static void LoadConfigs()
    {
        if (!File.Exists(IniFilepath)) {
            // migrate legacy configs to new path
            Instance.LoadConfigs(IniFile.ReadFile(IniFilename));
        } else {
            Instance.LoadConfigs(IniFile.ReadFile(IniFilepath));
        }
        Instance.LoadJsonConfig();
    }

    private void LoadConfigs(IEnumerable<(string key, string value, string? group)> values)
    {
        static bool ReadBool(string str) => str.Equals("true", StringComparison.OrdinalIgnoreCase) || str.Equals("yes", StringComparison.OrdinalIgnoreCase) || str == "1";
        static string? ReadString(string str) => string.IsNullOrEmpty(str) ? null : str;

        _lock.EnterWriteLock();
        try {
            foreach (var (key, value, group) in values) {
                if (group == null) {
                    switch (key) {
                        case Keys.MaxFps:
                            MaxFps.value = Math.Max(int.Parse(value), 10);
                            break;
                        case Keys.BackgroundMaxFps:
                            BackgroundMaxFps.value = Math.Clamp(int.Parse(value), 5, MaxFps.value);
                            break;
                        case Keys.ShowFps:
                            ShowFps.value = ReadBool(value);
                            break;
                        case Keys.LogToFile:
                            LogToFile.value = ReadBool(value);
                            break;
                        case Keys.IsFirstTime:
                            IsFirstTime.value = ReadBool(value);
                            break;
                        case Keys.LoadFromNatives:
                            LoadFromNatives.value = ReadBool(value);
                            break;
                        case Keys.BundleDefaultSaveFullPath:
                            BundleDefaultSaveFullPath.value = ReadBool(value);
                            break;
                        case Keys.AlwaysIncludeBundleInPublish:
                            AlwaysIncludeBundleInPublish.value = ReadBool(value);
                            break;
                        case Keys.MainWindowGame:
                            MainSelectedGame.value = ReadString(value);
                            break;
                        case Keys.MainActiveBundle:
                            MainActiveBundle.value = ReadString(value);
                            break;
                        case Keys.BlenderPath:
                            BlenderPath.value = ReadString(value);
                            break;
                        case Keys.RemoteDataSource:
                            RemoteDataSource.value = ReadString(value);
                            break;
                        case Keys.GameConfigBaseFilepath:
                            GameConfigBaseFilepath.value = ReadString(value);
                            break;
                        case Keys.ThumbnailCacheFilepath:
                            ThumbnailCacheFilepath.value = ReadString(value);
                            break;
                        case Keys.CacheFilepath:
                            CacheFilepath.value = ReadString(value);
                            break;
                        case Keys.BookmarksFilepath:
                            BookmarksFilepath.value = ReadString(value);
                            break;
                        case Keys.ResourcesFilepath:
                            ResourcesFilepath.value = ReadString(value);
                            break;
                        case Keys.ExternalTextEditor:
                            ExternalTextEditor.value = ReadString(value);
                            break;
                        case Keys.BundleCustomBaseTargetPath:
                            BundleCustomBaseTargetPath.value = ReadString(value);
                            break;
                        case Keys.Theme:
                            Theme.value = string.IsNullOrEmpty(value) ? "default" : value;
                            break;
                        case Keys.UnpackMaxThreads:
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)) UnpackMaxThreads.value = Math.Clamp(parsed, 1, 64);
                            break;
                        case Keys.BackgroundColor:
                            if (ReeLib.via.Color.TryParse(value, out var _col)) BackgroundColor.value = _col;
                            break;
                        case Keys.MeshHighlightColor:
                            if (ReeLib.via.Color.TryParse(value, out _col)) MeshHighlightColor.value = _col;
                            break;
                        case Keys.LogLevel:
                            if (int.TryParse(value, out var _intvalue)) LogLevel.value = _intvalue;
                            break;
                        case Keys.DateFormat:
                            if (int.TryParse(value, out _intvalue)) DateFormat.value = _intvalue;
                            break;
                        case Keys.MaxUndoSteps:
                            if (int.TryParse(value, out _intvalue)) MaxUndoSteps.value = Math.Max(_intvalue, 0);
                            break;
                        case Keys.AutoExpandFieldsCount:
                            if (int.TryParse(value, out _intvalue)) AutoExpandFieldsCount.value = Math.Max(_intvalue, 0);
                            break;
                        case Keys.FontSize:
                            if (int.TryParse(value, out _intvalue)) FontSize.value = Math.Max(_intvalue, 10);
                            break;
                        case Keys.PrettyLabels:
                            PrettyFieldLabels.value = ReadBool(value);
                            break;
                        case Keys.QuaternionsAsEuler:
                            ShowQuaternionsAsEuler.value = ReadBool(value);
                            break;
                        case Keys.QuaternionsDisableAutoNormalize:
                            QuaternionsDisableAutoNormalize.value = ReadBool(value);
                            break;
                        case Keys.PauseAnimPlayerOnSeek:
                            PauseAnimPlayerOnSeek.value = ReadBool(value);
                            break;
                        case Keys.UseFullscreenAnimPlayback:
                            UseFullscreenAnimPlayback.value = ReadBool(value);
                            break;
                        case Keys.ShowMeshViewerOutlinerOnLeftSide:
                            ShowMeshViewerOutlinerOnLeftSide.value = ReadBool(value);
                            break;
                        case Keys.UseMeshViewerOutlinerHighlight:
                            UseMeshViewerOutlinerHighlight.value = ReadBool(value);
                            break;
                        case Keys.ExpandSettings:
                            ExpandSettings.value = ReadBool(value);
                            break;
                        case Keys.ClockFormat:
                            ClockFormat.value = ReadBool(value);
                            break;
                        case Keys.DisableFileCloseWarning:
                            DisableFileCloseWarning.value = ReadBool(value);
                            break;
                        case Keys.AutoCloseFiles:
                            AutoCloseFiles.value = ReadBool(value);
                            break;
                        case Keys.RecentFiles:
                            JsonSettings.RecentFiles.AddRange(value.Split('|', StringSplitOptions.RemoveEmptyEntries));
                            break;
                        case Keys.EnableUpdateCheck:
                            EnableUpdateCheck.value = ReadBool(value);
                            break;
                        case Keys.EnableKeyboardNavigation:
                            EnableKeyboardNavigation.value = ReadBool(value);
                            break;
                        case Keys.EnableGpuTexCompression:
                            EnableGpuTexCompression.value = ReadBool(value);
                            break;
                        case Keys.UsePakFilePreviewWindow:
                            UsePakFilePreviewWindow.value = ReadBool(value);
                            break;
                        case Keys.PakDisplayMode:
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed)) PakDisplayModeValue.value = Math.Clamp(parsed, (int)FileDisplayMode.List, (int)FileDisplayMode.TreeGrid);
                            break;
                        case Keys.PakTreeExpandMaxDepth:
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed)) PakTreeExpandMaxDepth.value = Math.Clamp(parsed, 1, 16);
                            break;
                        case Keys.PakTreeExpandMaxDirs:
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed)) PakTreeExpandMaxDirs.value = Math.Clamp(parsed, 10, 5000);
                            break;
                        case Keys.BundleDisplayMode:
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed)) BundleDisplayModeValue.value = Math.Clamp(parsed, (int)BundleDisplayMode.Grid, (int)BundleDisplayMode.List);
                            break;
                        case Keys.MacroDisplayMode:
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed)) MacroDisplayModeValue.value = Math.Clamp(parsed, (int)MacroDisplayMode.Full, (int)MacroDisplayMode.Compact);
                            break;
                        case Keys.UsePakCompactFilePaths:
                            UsePakCompactFilePaths.value = ReadBool(value);
                            break;
                        case Keys.UseExperimentalGltfLoader:
                            UseExperimentalGltfLoader.value = ReadBool(value);
                            break;
                        case Keys.UseMDFGroupedParams:
                            UseMDFGroupedParams.value = ReadBool(value);
                            break;
                        case Keys.UseMDFCompactView:
                            UseMDFCompactView.value = ReadBool(value);
                            break;
                        case Keys.UseBookmarkWindow:
                            UseBookmarkWindow.value = ReadBool(value);
                            break;
                        case Keys.DisableScriptSafetyWarning:
                            DisableScriptSafetyWarning.value = ReadBool(value);
                            break;
                        case Keys.UseSubPakForLooseTextures:
                            UseSubPakForLooseTextures.value = ReadBool(value);
                            break;
                        case Keys.UseSymlinkPatching:
                            UseSymlinkPatching.value = ReadBool(value);
                            break;
                        case Keys.GameLaunchType:
                            if (int.TryParse(value, out _intvalue)) GameLaunchType.value = _intvalue;
                            break;
                        case Keys.Language:
                            if (Enum.TryParse<Language>(value, out var _lang)) PreferredLanguage.value = (int)_lang;
                            break;
                        case Keys.LastUpdateCheck:
                            if (DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var _updateCheck)) LastUpdateCheck.value = _updateCheck;
                            break;
                        case Keys.WindowRect: {
                                var vals = value.Split(',');
                                var vec = new Vector4(
                                    float.Parse(vals[0].Trim(), CultureInfo.InvariantCulture),
                                    float.Parse(vals[1].Trim(), CultureInfo.InvariantCulture),
                                    float.Parse(vals[2].Trim(), CultureInfo.InvariantCulture),
                                    float.Parse(vals[3].Trim(), CultureInfo.InvariantCulture)
                                );
                                if (vec.Z > 0 && vec.W > 0) {
                                    WindowRect.value = vec;
                                }
                                break;
                            }

                        case Keys.RenderAxis:
                            RenderAxis.value = ReadBool(value);
                            break;
                        case Keys.RenderMeshes:
                            RenderMeshes.value = ReadBool(value);
                            break;
                        case Keys.RenderColliders:
                            RenderColliders.value = ReadBool(value);
                            break;
                        case Keys.RenderRequestSetColliders:
                            RenderRequestSetColliders.value = ReadBool(value);
                            break;
                        case Keys.RenderLights:
                            RenderLights.value = ReadBool(value);
                            break;
                        case Keys.RenderChains:
                            RenderChains.value = ReadBool(value);
                            break;
                        case Keys.RenderOcclusion:
                            RenderOcclusion.value = ReadBool(value);
                            break;
                    }
                } else if (group == "Keys") {
                    switch (key) {
                        case Keys.Key_Undo: if (KeyBinding.TryParse(value, out var _key)) Key_Undo.value = _key; break;
                        case Keys.Key_Redo: if (KeyBinding.TryParse(value, out _key)) Key_Redo.value = _key; break;
                        case Keys.Key_Copy: if (KeyBinding.TryParse(value, out _key)) Key_Copy.value = _key; break;
                        case Keys.Key_Paste: if (KeyBinding.TryParse(value, out _key)) Key_Paste.value = _key; break;
                        case Keys.Key_Save: if (KeyBinding.TryParse(value, out _key)) Key_Save.value = _key; break;
                        case Keys.Key_Open: if (KeyBinding.TryParse(value, out _key)) Key_Open.value = _key; break;
                        case Keys.Key_OpenPakBrowser: if (KeyBinding.TryParse(value, out _key)) Key_OpenPakBrowser.value = _key; break;
                        case Keys.Key_OpenFileSearch: if (KeyBinding.TryParse(value, out _key)) Key_OpenFileSearch.value = _key; break;
                        case Keys.Key_OpenMacroShelf: if (KeyBinding.TryParse(value, out _key)) Key_OpenMacroShelf.value = _key; break;
                        case Keys.Key_Back: if (KeyBinding.TryParse(value, out _key)) Key_Back.value = _key; break;
                        case Keys.Key_Close: if (KeyBinding.TryParse(value, out _key)) Key_Close.value = _key; break;
                        case Keys.Key_HomePage: if (KeyBinding.TryParse(value, out _key)) Key_HomePage.value = _key; break;
                        case Keys.Key_HotkeyHint: if (KeyBinding.TryParse(value, out _key)) Key_HotkeyHint.value = _key; break;
                        case Keys.Key_PakBrowser_Bookmark: if (KeyBinding.TryParse(value, out _key)) Key_PakBrowser_Bookmark.value = _key; break;
                        case Keys.Key_PakBrowser_OpenBookmarks: if (KeyBinding.TryParse(value, out _key)) Key_PakBrowser_OpenBookmarks.value = _key; break;
                        case Keys.Key_PakBrowser_JumpToPageTop: if (KeyBinding.TryParse(value, out _key)) Key_PakBrowser_JumpToPageTop.value = _key; break;
                        case Keys.Key_MeshViewer_PauseAnim: if (KeyBinding.TryParse(value, out _key)) Key_MeshViewer_PauseAnim.value = _key; break;
                        case Keys.Key_MeshViewer_NextAnimFrame: if (KeyBinding.TryParse(value, out _key)) Key_MeshViewer_NextAnimFrame.value = _key; break;
                        case Keys.Key_MeshViewer_PrevAnimFrame: if (KeyBinding.TryParse(value, out _key)) Key_MeshViewer_PrevAnimFrame.value = _key; break;
                        case Keys.Key_MeshViewer_IncreaseAnimSpeed: if (KeyBinding.TryParse(value, out _key)) Key_MeshViewer_IncreaseAnimSpeed.value = _key; break;
                        case Keys.Key_MeshViewer_DecreaseAnimSpeed: if (KeyBinding.TryParse(value, out _key)) Key_MeshViewer_DecreaseAnimSpeed.value = _key; break;
                        case Keys.Key_MeshViewer_CameraTranslate: if (KeyBinding.TryParse(value, out _key)) Key_MeshViewer_CameraTranslate.value = _key; break;
                        case Keys.Key_MeshViewer_CameraRotate: if (KeyBinding.TryParse(value, out _key)) Key_MeshViewer_CameraRotate.value = _key; break;
                        case Keys.Key_MeshViewer_CameraZoom: if (KeyBinding.TryParse(value, out _key)) Key_MeshViewer_CameraZoom.value = _key; break;
                        case Keys.Key_MeshViewer_CameraTranslateInvert: Key_MeshViewer_CameraTranslateInvert.value = ReadBool(value); break;
                        case Keys.Key_MeshViewer_CameraRotateInvert: Key_MeshViewer_CameraRotateInvert.value = ReadBool(value); break;
                        case Keys.Key_MeshViewer_CameraZoomInvert: Key_MeshViewer_CameraZoomInvert.value = ReadBool(value); break;
                        case Keys.Key_MeshViewer_OrthoCameraTranslate: if (KeyBinding.TryParse(value, out _key)) Key_MeshViewer_OrthoCameraTranslate.value = _key; break;
                        case Keys.Key_MeshViewer_OrthoCameraRotate: if (KeyBinding.TryParse(value, out _key)) Key_MeshViewer_OrthoCameraRotate.value = _key; break;
                        case Keys.Key_MeshViewer_OrthoCameraZoom: if (KeyBinding.TryParse(value, out _key)) Key_MeshViewer_OrthoCameraZoom.value = _key; break;
                        case Keys.Key_MeshViewer_OrthoCameraTranslateInvert: Key_MeshViewer_OrthoCameraTranslateInvert.value = ReadBool(value); break;
                        case Keys.Key_MeshViewer_OrthoCameraRotateInvert: Key_MeshViewer_OrthoCameraRotateInvert.value = ReadBool(value); break;
                        case Keys.Key_MeshViewer_OrthoCameraZoomInvert: Key_MeshViewer_OrthoCameraZoomInvert.value = ReadBool(value); break;
                        case Keys.Key_MeshViewer_PivotCameraTranslate: if (KeyBinding.TryParse(value, out _key)) Key_MeshViewer_PivotCameraTranslate.value = _key; break;
                        case Keys.Key_MeshViewer_PivotCameraRotate: if (KeyBinding.TryParse(value, out _key)) Key_MeshViewer_PivotCameraRotate.value = _key; break;
                        case Keys.Key_MeshViewer_PivotCameraZoom: if (KeyBinding.TryParse(value, out _key)) Key_MeshViewer_PivotCameraZoom.value = _key; break;
                        case Keys.Key_MeshViewer_PivotCameraTranslateInvert: Key_MeshViewer_PivotCameraTranslateInvert.value = ReadBool(value); break;
                        case Keys.Key_MeshViewer_PivotCameraRotateInvert: Key_MeshViewer_PivotCameraRotateInvert.value = ReadBool(value); break;
                        case Keys.Key_MeshViewer_PivotCameraZoomInvert: Key_MeshViewer_PivotCameraZoomInvert.value = ReadBool(value); break;
                        case Keys.Key_MeshViewer_MoveGeometry: if (KeyBinding.TryParse(value, out _key)) Key_MeshViewer_MoveGeometry.value = _key; break;
                        case Keys.Key_MeshViewer_SelectAll: if (KeyBinding.TryParse(value, out _key)) Key_MeshViewer_SelectAll.value = _key; break;
                        case Keys.Key_MeshViewer_VertexSelection: if (KeyBinding.TryParse(value, out _key)) Key_MeshViewer_VertexSelection.value = _key; break;
                        case Keys.Key_MeshViewer_EdgeSelection: if (KeyBinding.TryParse(value, out _key)) Key_MeshViewer_EdgeSelection.value = _key; break;
                        case Keys.Key_MeshViewer_FaceSelection: if (KeyBinding.TryParse(value, out _key)) Key_MeshViewer_FaceSelection.value = _key; break;
                        case Keys.Key_MeshViewer_ToggleOutliner: if (KeyBinding.TryParse(value, out _key)) Key_MeshViewer_ToggleOutliner.value = _key; break;
                        case Keys.Key_MeshViewer_ResetView: if (KeyBinding.TryParse(value, out _key)) Key_MeshViewer_ResetView.value = _key; break;
                        case Keys.Key_TextureViewer_ResetView: if (KeyBinding.TryParse(value, out _key)) Key_TextureViewer_ResetView.value = _key; break;
                        case Keys.Key_TextureViewer_ZoomIn: if (KeyBinding.TryParse(value, out _key)) Key_TextureViewer_ZoomIn.value = _key; break;
                        case Keys.Key_TextureViewer_ZoomOut: if (KeyBinding.TryParse(value, out _key)) Key_TextureViewer_ZoomOut.value = _key; break;
                        case Keys.Key_TextureViewer_NextChannel: if (KeyBinding.TryParse(value, out _key)) Key_TextureViewer_NextChannel.value = _key; break;
                        case Keys.Key_TextureViewer_PrevChannel: if (KeyBinding.TryParse(value, out _key)) Key_TextureViewer_PrevChannel.value = _key; break;
                        case Keys.Key_Scene_Hide: if (KeyBinding.TryParse(value, out _key)) Key_Scene_Hide.value = _key; break;
                        case Keys.Key_Scene_UnhideAll: if (KeyBinding.TryParse(value, out _key)) Key_Scene_UnhideAll.value = _key; break;
                        case Keys.Key_Scene_Focus3D: if (KeyBinding.TryParse(value, out _key)) Key_Scene_Focus3D.value = _key; break;
                        case Keys.Key_Scene_FocusUI: if (KeyBinding.TryParse(value, out _key)) Key_Scene_FocusUI.value = _key; break;
                        case Keys.Key_Scene_Delete: if (KeyBinding.TryParse(value, out _key)) Key_Scene_Delete.value = _key; break;
                        case Keys.Key_UVS_Pause: if (KeyBinding.TryParse(value, out _key)) Key_UVS_Pause.value = _key; break;
                        case Keys.Key_UVS_NextPattern: if (KeyBinding.TryParse(value, out _key)) Key_UVS_NextPattern.value = _key; break;
                        case Keys.Key_UVS_PrevPattern: if (KeyBinding.TryParse(value, out _key)) Key_UVS_PrevPattern.value = _key; break;
                        case Keys.Key_UVS_IncreaseSpeed: if (KeyBinding.TryParse(value, out _key)) Key_UVS_IncreaseSpeed.value = _key; break;
                        case Keys.Key_UVS_DecreaseSpeed: if (KeyBinding.TryParse(value, out _key)) Key_UVS_DecreaseSpeed.value = _key; break;
                    }
                } else {
                    var config = gameConfigs.GetValueOrDefault(group);
                    if (config == null) {
                        gameConfigs[group] = config = new AppGameConfig();
                    }

                    switch (key) {
                        case Keys.Platform:
                            if (Enum.TryParse<Platform>(value, out var platformId)) {
                                config.platform = (PlatformIdentifier)platformId;
                            } else {
                                config.platform = PlatformIdentifier.IsX64Game(((GameIdentifier)group).GameEnum) ? Platform.X64 : Platform.Steam;
                            }
                            break;
                        case Keys.Gamepath:
                            config.gamepath = value;
                            break;
                        case Keys.GameExePath:
                            config.gameExe = value;
                            break;
                        case Keys.GameExtractPath:
                            config.gameExtractPath = value;
                            break;
                        case Keys.RszJsonPath:
                            config.rszJson = value;
                            break;
                        case Keys.FilelistPath:
                            config.filelist = value;
                            break;
                    }
                }
            }
        } finally {
            _lock.ExitWriteLock();
        }
    }
}

public struct KeyBinding : IEquatable<KeyBinding>
{
    public ImGuiKey Key;
    public bool ctrl;
    public bool shift;
    public bool alt;
    public bool wasd;

    private ImGuiKey ModKey => Key | (ctrl ? ImGuiKey.ModCtrl : 0) | (shift ? ImGuiKey.ModShift : 0) | (alt ? ImGuiKey.ModAlt : 0);

    public KeyBinding(ImGuiKey key, bool ctrl = false, bool shift = false, bool alt = false, bool wasd = false)
    {
        Key = key;
        this.ctrl = ctrl;
        this.shift = shift;
        this.alt = alt;
        this.wasd = wasd;
    }

    public static bool TryParse(string str, out KeyBinding binding)
    {
        var parts = str.Split('|');
        str = parts[0];
        for (var index = 1; index < parts.Length; index++) {
            if (parts[index] != "WASD") {
                binding = default;
                return false;
            }
        }
        var wasd = parts.AsSpan(1).Contains("WASD", StringComparer.Ordinal);
        var plus = str.IndexOf('+');
        if (plus == -1) {
            if (Enum.TryParse<ImGuiKey>(str, out var key)) {
                binding = new KeyBinding(key, wasd: wasd);
                return true;
            }
        } else {
            var mods = str.AsSpan().Slice(plus + 1);
            if (Enum.TryParse<ImGuiKey>(str.AsSpan().Slice(0, plus).TrimEnd(), out var key)) {
                binding = new KeyBinding(key, ctrl: mods.Contains('C'), shift: mods.Contains('S'), alt: mods.Contains('A'), wasd: wasd);
                return true;
            }
        }
        binding = default;
        return false;
    }

    public bool IsPressed()
    {
        if (Key == ImGuiKey.None || !ImGui.IsKeyPressed(Key)) return false;
        return AreModifiersDown();
    }

    public bool IsDown(bool allowExtraShift = false)
    {
        if (Key == ImGuiKey.None || !ImGui.IsKeyDown(Key)) return false;
        return AreModifiersDown(allowExtraShift);
    }

    public bool AreModifiersDown(bool allowExtraShift = false)
    {
        // strictly check modifiers, so ctrl+shift+s doesn't trigger a ctrl+s hotkey
        if (ctrl != ImGui.IsKeyDown(ImGuiKey.ModCtrl)) return false;
        var shiftDown = ImGui.IsKeyDown(ImGuiKey.ModShift);
        if (shift ? !shiftDown : shiftDown && !allowExtraShift) return false;
        if (alt != ImGui.IsKeyDown(ImGuiKey.ModAlt)) return false;
        if (Key != ImGuiKey.MouseRight && ImGui.IsKeyDown(ImGuiKey.MouseRight)) return false;
        return true;
    }

    public bool Equals(KeyBinding other) => other.Key == Key && other.ctrl == ctrl && other.shift == shift && other.alt == alt && other.wasd == wasd;

    public override string ToString()
    {
        var key = ctrl || shift || alt ? $"{Key}+{(ctrl ? "C" : "")}{(shift ? "S" : "")}{(alt ? "A" : "")}" : Key.ToString();
        if (wasd) key += "|WASD";
        return key;
    }
}

public class AppJsonSettings
{
    public SceneViewSettings SceneView { get; init; } = new();
    public MeshViewerSettings MeshViewer { get; init; } = new();
    public BundleDefaults BundleDefaults { get; init; } = new();
    public ImportSettings Import { get; init; } = new();
    public DevSettings Dev { get; init; } = new();

    public RecentFileList RecentBundles { get; init; } = new() { Limit = 50 };
    public RecentFileList RecentFiles { get; init; } = new() { Limit = 100 };
    public RecentFileList RecentRcols { get; init; } = new();
    public RecentFileList RecentMotlists { get; init; } = new();
    public RecentFileList RecentNavmeshes { get; init; } = new();
    public RecentFileList RecentMeshes { get; init; } = new();
    public RecentFileList RecentSkeletons { get; init; } = new();
    public RecentFileList RecentChains { get; init; } = new();
    public RecentFileList RecentClsp { get; init; } = new();
    public RecentFileList RecentCloth { get; init; } = new();

    public Dictionary<string, AppGameJsonSettings> GameSettings { get; set; } = new();
    public ChangelogData Changelogs { get; init; } = new();

    public RecentFileList? GetRecentForFormat(KnownFileFormats format)
    {
        return format switch {
            KnownFileFormats.Mesh => RecentMeshes,
            KnownFileFormats.AIMap => RecentNavmeshes,
            KnownFileFormats.RequestSetCollider => RecentRcols,
            KnownFileFormats.MotionList => RecentMotlists,
            KnownFileFormats.Motion => RecentMotlists,
            KnownFileFormats.Skeleton => RecentSkeletons,
            KnownFileFormats.Chain or KnownFileFormats.Chain2 => RecentChains,
            KnownFileFormats.CollisionShapePreset => RecentClsp,
            KnownFileFormats.GpuCloth => RecentCloth,
            _ => null,
        };
    }

    public AppGameJsonSettings? GetGameSettings(string? game)
    {
        return game == null ? null : GameSettings.GetValueOrDefault(game);
    }

    public void SetFileFavorite(string game, string file, bool favorite)
    {
        var settings = GameSettings.GetValueOrDefault(game) ?? (GameSettings[game] = new AppGameJsonSettings());
        if (favorite) {
            settings.Favorites.Add(file);
        } else {
            settings.Favorites.Remove(file);
        }
        Save();
    }

    public void Save() => AppConfig.Instance.SaveJsonConfig();
}

public class AppGameJsonSettings
{
    public HashSet<string> Favorites { get; set; } = new();
}

public class RecentFileList : List<string>
{
    public int Limit { get; set; } = 25;

    public new void Clear()
    {
        base.Clear();
        AppConfig.Instance.SaveJsonConfig();
    }

    public void AddRecent(GameIdentifier game, string path)
    {
        AddRecentString($"{game}|{path}", this, Limit);
    }

    public int FindPrefixedIndex(string path)
    {
        for (int i = 0; i < Count; i++) {
            if (this[i].GetStringAfterDelimiter('|').SequenceEqual(path)) return i;
        }

        return -1;
    }

    private static void AddRecentString(string file, List<string> list, int maxEntries)
    {
        var prevIndex = list.IndexOf(file);
        if (prevIndex == 0) return;

        if (prevIndex != -1) {
            list.RemoveAt(prevIndex);
            list.Insert(0, file);
        } else {
            list.Insert(0, file);
            if (list.Count > maxEntries) {
                list.RemoveAt(list.Count - 1);
            }
        }
        AppConfig.Instance.SaveJsonConfig();
    }
}

public record SceneViewSettings
{
    public SceneCameraMode CameraMode { get; set; } = SceneCameraMode.FPSCamera;
    public float MoveSpeed { get; set; } = 8f;
}
public record DevSettings
{
    public KnownFileFormats LastFileTestFormat { get; set; }
    public string? PythonPath { get; set; }
    public string? REFPath { get; set; }
    public string? ReasyPath { get; set; }
    public string[]? RefRSZList { get; set; }

    public string? ManualMergeSource { get; set; }
    public string? ManualMergeTarget { get; set; }
}

public record ChangelogData
{
    public List<GithubReleaseInfo> Releases { get; set; } = new();
    public List<GithubCommit> Commits { get; set; } = new();

    [JsonIgnore] public string? LatestReleaseVersion => Releases.FirstOrDefault()?.TagName?.Replace("v", "");

    public List<GithubReleaseInfo> FindCurrentAndNewReleaseList()
    {
        var list = new List<GithubReleaseInfo>();
        if (AppConfig.IsDebugBuild) {
            if (Releases.Count > 0) list.Add(Releases.First());
            return list;
        }

        var current = new Version(AppConfig.Version);
        foreach (var release in Releases) {
            if (string.IsNullOrEmpty(release.TagName)) continue;
            var versionString = release.TagName.Replace("v", "");

            var relVer = new Version(versionString);
            if (relVer >= current) {
                list.Add(release);
            } else {
                break;
            }
        }

        return list;
    }

    public List<GithubCommit> FindCurrentAndNewCommits()
    {
        var releaseBuildDate = AppConfig.IsDebugBuild ? null : FindCurrentAndNewReleaseList().LastOrDefault()?.ReleaseDate;

        var list = new List<GithubCommit>();
        foreach (var commit in Commits) {
            if (!AppConfig.IsDebugBuild && commit.Commit.Author?.Date < releaseBuildDate) {
                break;
            }

            list.Add(commit);
            if (AppConfig.IsDebugBuild) {
                if (!string.IsNullOrEmpty(AppConfig.RevisionHash) && !string.IsNullOrEmpty(commit.Sha) && commit.Sha.StartsWith(AppConfig.RevisionHash)) {
                    break;
                }
            }
        }

        return list;
    }
    internal void StoreReleaseInfo(GithubReleaseInfo release)
    {
        if (string.IsNullOrEmpty(release.TagName)) return;

        var exists = Releases.FirstOrDefault(r => r.TagName == release.TagName);
        if (exists == null) {
            Releases.Insert(0, release);
            AppConfig.Settings.Save();
        } else if (exists.Assets.Count != release.Assets.Count || exists.Body != release.Body || exists.PublishedAt == DateTime.MinValue) {
            exists.Assets = release.Assets;
            exists.PublishedAt = release.PublishedAt;
            AppConfig.Settings.Save();
        }
    }
}

public record ImportSettings
{
    public float Scale { get; set; } = 1f;
    public bool ForceRootIdentity { get; set; } = true;
    public bool ConvertZToYUpRootRotation { get; set; } = false;
    public bool ImportMaterialsFromMeshName { get; set; }

    public float ExportScale { get; set; } = 1f;
    public bool ExportSecondaryWeightAsBones { get; set; } = false;
}

public record MeshViewerSettings
{
    public const float DefaultEditorVertexSize = 6f;
    public const float DefaultEditorVertexSelectionRadius = 14f;
    public const float DefaultEditorMirrorRadius = 0.001f;

    public SceneCameraMode CameraMode { get; set; } = SceneCameraMode.FPSCamera;
    public float MoveSpeed { get; set; } = 5f;
    public bool DisableRootMotion { get; set; } = true;
    public float EditorVertexSize { get; set; } = DefaultEditorVertexSize;
    public float EditorVertexSelectionRadius { get; set; } = DefaultEditorVertexSelectionRadius;
    public bool EditorMirrorX { get; set; }
    public bool EditorMirrorY { get; set; }
    public bool EditorMirrorZ { get; set; }
    public float EditorMirrorRadius { get; set; } = DefaultEditorMirrorRadius;
    public float OutlinerWidth { get; set; } = 1f;
}

public class BundleDefaults
{
    public string? Author { get; set; }
    public string? Description { get; set; }
    public string? Homepage { get; set; }
}
