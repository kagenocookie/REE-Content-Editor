using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using ContentEditor.App.Github;
using ContentEditor.App.ImguiHandling;
using ContentEditor.App.Internal;
using ContentEditor.App.Windowing;
using ContentEditor.BackgroundTasks;
using ContentEditor.Core;
using ContentEditor.Themes;
using ContentPatcher;
using ReeLib;

namespace ContentEditor.App;

public enum BundleDisplayMode
{
    Grid,
    List
}

public class HomeWindow : IWindowHandler
{
    public string HandlerName => "Home";
    public bool HasUnsavedChanges => false;
    public int FixedID => -123164;
    protected UIContext context = null!;

    private string recentFileFilter = string.Empty;
    private bool showFavoritesOnly = false;
    private bool isRecentFileFilterMatchCase = false;
    private readonly HashSet<string> _activeRecentFileGameFilters = new();
    private string bundleFilter = string.Empty;
    private bool isBundleFilterMatchCase = false;
    private readonly HashSet<string> _activeBundleGameFilters = new();

    private static string[] gameNames = null!;
    private static string[] gameNameCodes = null!;
    private string chosenGame = "";
    private bool customGame;
    public BundleDisplayMode DisplayMode { get; set; } = AppConfig.Instance.BundleDisplayMode;

    private bool wasPreviouslyNotSetup;
    private DateTime notSetupTimeStart;
    private static readonly TimeSpan SetupAutoSwitchDelay = TimeSpan.FromSeconds(1);

    private static Dictionary<string, Func<Vector4[]>> GameColors = new() // TODO SILVER: Add the rest of the games
    {
        { "re2", () => new[] { Colors.Game_RE2Primary, Colors.Game_RE2Secondary, Colors.Game_RE2Secondary }},
        { "re2rt", () => new[] { Colors.Game_RE2RTPrimary, Colors.Game_RE2RTSecondary, Colors.Game_RE2RTSecondary }},
        { "re3", () => new[] { Colors.Game_RE3Primary, Colors.Game_RE3Secondary, Colors.Game_RE3Secondary }},
        { "re3rt", () => new[] { Colors.Game_RE3RTPrimary, Colors.Game_RE3RTSecondary, Colors.Game_RE3RTSecondary }},
        { "re4", () => new[] { Colors.Game_RE4Primary, Colors.Game_RE4Secondary, Colors.Game_RE4Secondary }},
        { "re7", () => new[] { Colors.Game_RE7Primary, Colors.Game_RE7Secondary, Colors.Game_RE7Secondary }},
        { "re7rt", () => new[] { Colors.Game_RE7RTPrimary, Colors.Game_RE7RTSecondary, Colors.Game_RE7RTSecondary }},
        { "re8", () => new[] { Colors.Game_RE8Primary, Colors.Game_RE8Secondary, Colors.Game_RE8Secondary }},
        { "re9", () => new[] { Colors.Game_RE9Primary, Colors.Game_RE9Secondary, Colors.Game_RE9Secondary }},
        { "mhsto3", () => new[] { Colors.Game_MHSTO3Primary, Colors.Game_MHSTO3Secondary, Colors.Game_MHSTO3Secondary }},
        { "mhrise", () => new[] { Colors.Game_MHRISEPrimary, Colors.Game_MHRISESecondary, Colors.Game_MHRISESecondary }},
        { "mhwilds", () => new[] { Colors.Game_MHWILDSPrimary, Colors.Game_MHWILDSSecondary, Colors.Game_MHWILDSSecondary }},
    };
    private float loadingAnimTime;
    private bool loadingFadeOutActive;
    private float loadingFadeOutTimer;
    private float loadingFadeOutDuration = 0.7f;
    private float[] loadingRNDArray = null!;
    private int currentTipsIDX = 0;
    private float tipTimer;
    private float tipDuration = 15f;
    private static readonly Random randomTipsIDX = new();

    private readonly string[] tips = // SILVER: Probably not the best place/way to store these?
    {
        "Hotkeys for the different editors can be customized by clicking Edit > Settings > Hotkeys",
        "Hold Left Shift to speed up camera movement in 3D scenes.",
        "Content Editor supports both orthographic and perspective camera projections.",
        "Drag & drop a supported RE Engine resource file directly onto Content Editor, or use the menu to open one.",
        "To configure game(s), go to Edit > Settings > Games.",
        "Switch to Grid View in the PAK File Browser to quickly preview textures and models.",
        "You can modify or create new custom themes through Edit > Theme Editor.",
        "You can change the 3D scene background color at any time in Edit > Settings > Display > Theme.",
        "You can open multiple mesh parts in the Mesh Viewer using the Mesh Collection toolbar menu"
    };

    public void Init(UIContext context)
    {
        this.context = context;
        var games = AppConfig.Instance.GetGamelist().Select(gs => gs.name).Select(code => new { Code = code, Name = Lang.TranslateGame(code)}).OrderBy(x => x.Name).ToArray();
        gameNameCodes = games.Select(g => g.Code).ToArray();
        gameNames = games.Select(g => g.Name).ToArray();
        if (tips.Length > 0) currentTipsIDX = randomTipsIDX.Next(tips.Length);

        loadingRNDArray = new float[32];
        for (int i = 0; i < loadingRNDArray.Length; i++) loadingRNDArray[i] = (float)randomTipsIDX.NextDouble();
    }
    public void OnWindow()
    {
        var data = context.Get<WindowData>();
        var offset = EditorWindow.CurrentWindow?.ViewportOffset ?? new();
        ImGui.SetNextWindowPos(offset, ImGuiCond.Always);
        ImGui.SetNextWindowSize(ImGui.GetWindowViewport().Size - offset, ImGuiCond.Always);
        ImGui.Begin(HandlerName, ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize);
        if (data.Context != null) {
            data.Context.StateBool = ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows);
        }

        OnIMGUI();
        ImGui.End();
    }
    public void OnIMGUI()
    {
        ImGui.BeginChild("Logo", new Vector2(250, 250 * UI.UIScale));
        ShowLogo();
        ImGui.EndChild();
        ImGui.SameLine();
        ImGui.BeginChild("WelcomeText", new Vector2(0, 250 * UI.UIScale));
        ShowWelcomeText();
        ImGui.EndChild();

        ImGui.BeginChild("GameList", new Vector2(250 * UI.UIScale, 0), ImGuiChildFlags.Borders);
        ShowGameList(this.context);
        ImGui.EndChild();
        ImGui.SameLine();
        float minTabsWidth = 500f * UI.UIScale;
        float tabsFooterHeight = ImGui.GetFrameHeight() + ImGui.GetTextLineHeightWithSpacing() - ImGui.GetStyle().ItemSpacing.Y * 2;
        ImGui.SetNextWindowSizeConstraints(new Vector2(minTabsWidth, 0), new Vector2(minTabsWidth * 3, float.MaxValue));
        ImGui.BeginChild("Tabs", new Vector2((ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ItemSpacing.X) / 3 * 2, ImGui.GetContentRegionAvail().Y - tabsFooterHeight - ImGui.GetStyle().ItemSpacing.Y * 2), ImGuiChildFlags.Borders | ImGuiChildFlags.ResizeX);
        float currentTabsWidth = ImGui.GetWindowWidth();
        ShowTabs(this.context);
        ImGui.EndChild();
        ImGui.SameLine();
        ImGui.BeginChild("RecentFiles", new Vector2(ImGui.GetContentRegionAvail().X, 0), ImGuiChildFlags.Borders);
        ShowRecentFilesList();
        ImGui.EndChild();
        ImGui.SameLine();

        ImGui.SetCursorPosX(250 * UI.UIScale + ImGui.GetStyle().ItemSpacing.X * 2);
        float remainingTabsSpace = ImGui.GetContentRegionAvail().Y;
        if (remainingTabsSpace > tabsFooterHeight) ImGui.SetCursorPosY(ImGui.GetCursorPosY() + (remainingTabsSpace - tabsFooterHeight));
        ImGui.BeginChild("Tips", new Vector2(currentTabsWidth, tabsFooterHeight), ImGuiChildFlags.Borders, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        ShowTips();
        ImGui.EndChild();
    }
    private static void ShowLogo()
    {
        ImGui.PushFont(ImFontPtr.Null, UI.FontSizeLarge + 150);
        ImGui.PushStyleColor(ImGuiCol.Button, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, Vector4.Zero);
        ImguiHelpers.ButtonMultiColor(AppIcons.REECE_LogoFull, [Colors.IconSecondary, Colors.IconSecondary, Colors.IconSecondary, Colors.IconPrimary, Colors.IconSecondary]);
        ImGui.PopFont();
        ImGui.PopStyleColor(3);
    }
    private static void ShowWelcomeText()
    {
        ImGui.PushFont(ImFontPtr.Null, UI.FontSizeLarge + 100);
        var text = UiText.T("Welcome to Content Editor");
        var textSize = ImGui.CalcTextSize(text);
        var availSpace = ImGui.GetContentRegionAvail();
        var posX = (availSpace.X - textSize.X - 250 - ImGui.GetStyle().ItemSpacing.X) * 0.5f;
        var posY = (availSpace.Y - textSize.Y) * 0.5f;

        if (posX > 0) ImGui.SetCursorPosX(ImGui.GetCursorPosX() + posX);
        if (posY > 0) ImGui.SetCursorPosY(ImGui.GetCursorPosY() + posY);

        ImGui.Text(text);
        ImGui.PopFont();
    }
    private static void ShowGameList(UIContext context)
    {
        var data = context.Get<WindowData>();
        using (var _ = ImguiHelpers.Disabled(AppConfig.Instance.IsFirstTime)) {
            if (ImguiHelpers.ButtonMultiColor(AppIcons.SIC_PakBrowse, [Colors.IconPrimary, Colors.IconSecondary, Colors.IconPrimary], null, Lang.Home.Tooltip_BrowseFiles.String) && EditorWindow.CurrentWindow?.Workspace != null) {
                EditorWindow.CurrentWindow?.AddSubwindow(new PakBrowser(EditorWindow.CurrentWindow.Workspace, null));
            }
            ImGui.SameLine();
            ImguiHelpers.AlignElementRight((ImGui.CalcTextSize($"{AppIcons.SI_Settings}").X + ImGui.GetStyle().FramePadding.X * 2) * 2 + ImGui.GetStyle().ItemSpacing.X);
            if (ImguiHelpers.ButtonMultiColor(AppIcons.SIC_FolderOpenGameFile, [Colors.IconPrimary, Colors.IconPrimary, Colors.IconSecondary, Colors.IconSecondary])) {
                PlatformUtils.ShowFileDialog((files) => {
                    MainLoop.Instance.MainWindow.InvokeFromUIThread(() => {
                        Logger.Info(string.Join("\n", files));
                        EditorWindow.CurrentWindow?.OpenFiles(files);
                    });
                });
            }
            ImguiHelpers.Tooltip(Lang.Home.Button_OpenFile);
            ImGui.SameLine();
            if (ImGui.Button($"{AppIcons.SI_Settings}")) {
                EditorWindow.CurrentWindow?.AddUniqueSubwindow(new SettingsWindowHandler());
            }
            ImguiHelpers.Tooltip(Lang.Home.Tooltip_Settings);

            if (!AppConfig.Instance.IsFirstTime) {
                var games = AppConfig.Instance.GetGamelist();
                var orderedGames = games.Where(g => g.supported)
                    .OrderBy(g => {
                        var key = g.name;
                        if (key.StartsWith("re")) return 0;
                        if (key.StartsWith("mh")) return 1;
                        return 2;
                    }).ThenBy(g => g.name, StringComparer.OrdinalIgnoreCase);

                var currentActiveGame = EditorWindow.CurrentWindow?.Workspace?.Env.Config.Game.name;
                int? lastGroup = null;
                foreach (var (game, configured) in orderedGames) {
                    int currentGroup = game.StartsWith("re") ? 0 : game.StartsWith("mh") ? 1 : 2;
                    var color = currentActiveGame == game ? Colors.TextActive : ImguiHelpers.GetColor(ImGuiCol.Text);
                    if (lastGroup == null || currentGroup != lastGroup) {
                        ImGui.Spacing();
                        ImGui.Separator();
                        ImGui.Spacing();
                    }
                    lastGroup = currentGroup;

                    ImGui.PushStyleColor(ImGuiCol.Text, color);
                    if (ImGui.Selectable(Lang.TranslateGame(game))) {
                        EditorWindow.CurrentWindow?.SetWorkspace(game, null);
                    }
                    ImGui.PopStyleColor();
                }
                ImGui.Spacing();
                ImGui.Separator();
                ImGui.Spacing();
            } else {
                ImGui.TextWrapped(Lang.Home.FirstTimeSetup_Note);
            }

            float remainingSpace = ImGui.GetContentRegionAvail().Y;
            float footerHeight = ImGui.GetFrameHeight() + ImGui.GetStyle().ItemSpacing.Y + ImGui.GetTextLineHeightWithSpacing() * 3;
            if (remainingSpace > footerHeight) ImGui.SetCursorPosY(ImGui.GetCursorPosY() + (remainingSpace - footerHeight));
            if (ImGui.Button(Lang.Home.Button_SupportDev, new Vector2(ImGui.GetContentRegionAvail().X, 0))) {
                FileSystemUtils.OpenURL("https://ko-fi.com/shadowcookie");
            }
            ImGui.Spacing();
            var availSpace = ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ItemSpacing.X * 2;
            if (ImGui.Button($"{AppIcons.SI_Github}", new Vector2(availSpace / 3, 0))) {
                FileSystemUtils.OpenURL(GithubApi.MainRepositoryUrl);
            }
            ImguiHelpers.Tooltip(Lang.Home.Tooltip_GitHub);
            ImGui.SameLine();
            if (ImGui.Button($"{AppIcons.SI_GenericWiki}", new Vector2(availSpace / 3, 0))) {
                FileSystemUtils.OpenURL(GithubApi.WikiUrl);
            }
            ImguiHelpers.Tooltip(Lang.Home.Tooltip_Wiki);
            ImGui.SameLine();
            if (ImGui.Button($"{AppIcons.SI_Discord}", new Vector2(availSpace / 3, 0))) {
                FileSystemUtils.OpenURL("https://discord.gg/9Vr2SJ3");
            }
            ImguiHelpers.Tooltip(Lang.Home.Tooltip_Discord);

            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();

            ImGui.Text(Lang.Home.AppVersion.Format(AppConfig.Version));
            if (AppConfig.IsOutdatedVersion) {
                ImGui.SameLine();
                ImguiHelpers.AlignElementRight(ImGui.GetContentRegionAvail().X - (ImGui.GetItemRectMax().X - ImGui.GetStyle().FramePadding.X));
                ImGui.PushStyleColor(ImGuiCol.Text, Colors.IconActive);
                if (ImGui.Button($"{AppIcons.SI_Update}")) {
                    FileSystemUtils.OpenURL(GithubApi.LatestReleaseUrl);
                }
                ImGui.PopStyleColor();
                ImguiHelpers.Tooltip(AppConfig.IsDebugBuild ? Lang.Home.Tooltip_NewVersion : Lang.Home.Tooltip_LatestVersion.Format(AppConfig.Settings.Changelogs.LatestReleaseVersion!));
            }
        }
    }

    private void ShowTabs(UIContext context)
    {
        if (ImGui.BeginTabBar("HomeTabs")) {
            if (AppConfig.Instance.IsFirstTime && ImGui.BeginTabItem(Lang.Home.Tab_FirstTimeSetup)) {
                ShowFirstTimeSetupTab();
                ImGui.EndTabItem();
            }
            if (!AppConfig.Instance.IsFirstTime) {
                var window = EditorWindow.CurrentWindow;
                var isReady = window?.IsReady == true;
                if (!isReady && !wasPreviouslyNotSetup) {
                    notSetupTimeStart = DateTime.Now;
                    loadingAnimTime = 0f;
                }
                if (isReady && wasPreviouslyNotSetup && !loadingFadeOutActive) {
                    loadingFadeOutActive = true;
                    loadingFadeOutTimer = 0f;
                }
                if (loadingFadeOutActive) {
                    loadingFadeOutTimer += ImGui.GetIO().DeltaTime;
                    if (loadingFadeOutTimer >= loadingFadeOutDuration) {
                        loadingFadeOutActive = false;
                    }
                }
                wasPreviouslyNotSetup = !isReady;

                if (!isReady || loadingFadeOutActive) {
                    if (ImGui.BeginTabItem(Lang.Home.Tab_Loading)) {
                        float fadeAlpha = loadingFadeOutActive ? MathF.Max(0f, 1f - loadingFadeOutTimer / loadingFadeOutDuration) : 1f;
                        ShowLoadingAnimation(window!, isReady, fadeAlpha);
                        ImGui.EndTabItem();
                    }
                    ImGui.EndTabBar();
                    return;
                }

                if (ImGui.BeginTabItem(Lang.Home.Tab_Bundles, wasPreviouslyNotSetup ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None)) {
                    ShowBundlesTab(context);
                    ImGui.EndTabItem();
                }
                if (ImGui.BeginTabItem(AppConfig.IsOutdatedVersion ? Lang.Home.Tab_Updates_A : Lang.Home.Tab_Updates_B)) {
                    ShowUpdateLog();
                    ImGui.EndTabItem();
                }
                if (AppConfig.Settings.Changelogs.Commits.Count > 0 && ImGui.BeginTabItem(Lang.Home.Tab_LatestChanges)) {
                    ShowCommitLog();
                    ImGui.EndTabItem();
                }
                if (ImGui.BeginTabItem(Lang.Home.Tab_GameSetup, window?.ResourceSetupFailure != null ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None)) {
                    ShowGameConfigTab();
                    ImGui.EndTabItem();
                }
            }
            ImGui.EndTabBar();
        }
    }

    private void ShowFirstTimeSetupTab()
    {
        ImGui.SeparatorText(Lang.Home.Sep_ThemeColor);
        var theme = AppConfig.Instance.Theme.Get();
        if (ImguiHelpers.ValueCombo(Lang.Settings.Theme.String, DefaultThemes.AvailableThemes, DefaultThemes.AvailableThemes, ref theme)) {
            UI.ApplyTheme(theme!);
            AppConfig.Instance.Theme.Set(theme);
        }
        ImguiHelpers.Tooltip(Lang.Home.Tooltip_FirstTimeSetup_Theme);

        var color = AppConfig.Instance.BackgroundColor.Get().ToVector4();
        if (ImGui.ColorEdit4(Lang.Settings.BackgroundColor.String, ref color)) {
            var newColor = ReeLib.via.Color.FromVector4(color);
            AppConfig.Instance.BackgroundColor.Set(newColor);
            foreach (var wnd in MainLoop.Instance.Windows) {
                wnd.ClearColor = newColor;
            }
        }
        ImguiHelpers.Tooltip(Lang.Home.Tooltip_FirstTimeSetup_SceneBGColor);

        ImGui.SeparatorText(Lang.Home.Sep_ChooseGame);

        ImGui.Checkbox(Lang.Home.FirstTimeSetup_CustomGame, ref customGame);
        ImguiHelpers.Tooltip(Lang.Home.Tooltip_FirstTimeSetup_CustomGame);
        if (customGame) {
            if (!string.IsNullOrEmpty(chosenGame) && !Enum.TryParse<GameName>(chosenGame, out _)) {
                ImGui.SameLine();
                ImGui.Button($"{AppIcons.SI_GenericInfo}");
                ImguiHelpers.TooltipColored(Lang.Home.Tooltip_FirstTimeSetup_CustomGameNote, Colors.Note);
            }
            ImGui.InputText(Lang.Settings.Custom_ShortName, ref chosenGame, 20);
            ImguiHelpers.IsRequired();
            chosenGame = chosenGame.Replace(" ", "");
        } else {
            ImguiHelpers.ValueCombo("##Game", gameNames, gameNameCodes, ref chosenGame);
            ImguiHelpers.IsRequired();
        }
        if (!string.IsNullOrEmpty(chosenGame)) {
            var gamepath = AppConfig.Instance.GetGamePath(chosenGame);
            var gameExe = AppConfig.Instance.GetGameExecutablePath(chosenGame);
            var rszPath = AppConfig.Instance.GetGameRszJsonPath(chosenGame);
            var filelist = AppConfig.Instance.GetGameFilelist(chosenGame);
            var extractPath = AppConfig.Instance.GetGameExtractPath(chosenGame);
            var isCustomGame = !Enum.TryParse<GameName>(chosenGame, out _);

            if (AppImguiHelpers.InputFolder(Lang.Settings.GamePath.Text, ref gamepath) && Directory.Exists(gamepath)) {
                AppConfig.Instance.SetGamePath(chosenGame, gamepath);
            }
            if (!ImGui.IsItemActive() && string.IsNullOrEmpty(gamepath) && !string.IsNullOrEmpty(gameExe)) {
                AppConfig.Instance.SetGamePath(chosenGame, Path.GetDirectoryName(gameExe)!);
            }
            ImguiHelpers.Tooltip(Lang.Home.Tooltip_FirstTimeSetup_GamePath);
            ImguiHelpers.IsRequired();

            if (AppImguiHelpers.InputFilepath(Lang.Settings.ExePath.Text, ref gameExe, FileFilters.Executable)) {
                AppConfig.Instance.SetGameExecutablePath(chosenGame, gameExe);
            }
            if (!ImGui.IsItemActive() && !string.IsNullOrEmpty(gamepath) && string.IsNullOrEmpty(gameExe)) {
                AppConfig.Instance.SetGameExecutablePath(chosenGame, AppUtils.FindGameExecutable(gamepath, chosenGame)!);
            }
            ImguiHelpers.Tooltip(Lang.Settings.ExePath.Tooltip);
            ImguiHelpers.IsRequired();

            if (isCustomGame) {
                if (AppImguiHelpers.InputFilepath(Lang.Settings.RszPath.Text, ref rszPath, FileFilters.JsonFile) && File.Exists(gamepath)) {
                    AppConfig.Instance.SetGameRszJsonPath(chosenGame, rszPath);
                }
                ImguiHelpers.Tooltip(Lang.Settings.RszPath.Tooltip);

                if (AppImguiHelpers.InputFilepath(Lang.Settings.FileList.Text, ref filelist) && File.Exists(gamepath)) {
                    AppConfig.Instance.SetGameFilelist(chosenGame, filelist);
                }
                ImguiHelpers.Tooltip(Lang.Settings.FileList.Tooltip);

                if (AppImguiHelpers.InputFilepath(Lang.Settings.ExtractPath.Text, ref extractPath) && File.Exists(gamepath)) {
                    AppConfig.Instance.SetGameExtractPath(chosenGame, extractPath);
                }
                ImguiHelpers.Tooltip(Lang.Settings.ExtractPath.Tooltip);
            }
        }
        ImGui.SameLine();
        string finishText = UiText.T("Finish Setup");
        ImguiHelpers.AlignElementRight(ImGui.CalcTextSize(finishText).X + ImGui.GetStyle().ItemSpacing.X + ImGui.GetStyle().FramePadding.X);
        using (var _ = ImguiHelpers.Disabled((string.IsNullOrEmpty(chosenGame) || string.IsNullOrEmpty(AppConfig.Instance.GetGamePath(chosenGame)) || string.IsNullOrEmpty(AppConfig.Instance.GetGameExecutablePath(chosenGame))))) {
            if (ImGui.Button(finishText)) {
                AppConfig.Instance.IsFirstTime.Set(false);
                EditorWindow.CurrentWindow?.SetWorkspace(chosenGame, null);
            }
        }
        ImGui.SeparatorText("##LoremIpsum");
    }

    private void ShowGameConfigTab()
    {
        var updateInProgress = MainLoop.Instance.BackgroundTasks.HasPendingTask<ReeLibResourceUpdateTask>();
        if (updateInProgress) {
            ImGui.PushFont(ImFontPtr.Null, UI.FontSize * 2);
            ImGui.TextColored(Colors.Info, UiText.Utf8("Resource update is currently in progress."));
            ImGui.Spacing();
            ImGui.PopFont();
            OverlaysWindow.ShowBackgroundTaskProgress(ImGui.GetContentRegionAvail().X);
        }
        var window = EditorWindow.CurrentWindow;
        if (window == null) return;
        if (window.IsReady != true) {
            if (!updateInProgress) {
                if (window.ResourceSetupFailure == null) {
                    ShowLoadingAnimation(window);
                } else {
                    ImGui.PushFont(ImFontPtr.Null, UI.FontSize * 2);
                    ImGui.TextColored(Colors.Error, UiText.T("Workspace failed to set up:\n") + window.ResourceSetupFailure);
                    if (ImGui.Button(Lang.Buttons.Retry)) {
                        window.SetWorkspace(window.LastRequestedGame, null, true);
                    }
                    ImGui.SameLine();
                    if (ImGui.Button(Lang.Buttons.CheckForDataUpdate)) {
                        ResourceRepository.ResetCache(window.LastRequestedGame);
                        ResourceRepository.Initialize(true);
                        window.SetWorkspace(window.LastRequestedGame, window.Workspace?.CurrentBundle?.Name, true);
                    }
                    ImGui.PopFont();
                }
            }
            return;
        }
        var workspace = EditorWindow.CurrentWindow?.Workspace;
        if (workspace == null || string.IsNullOrEmpty(workspace.Game.name)) {
            ImGui.PushFont(ImFontPtr.Null, UI.FontSize * 2);
            ImGuiT.TextColored(Colors.Error, "Game is not selected! Select a game from the main toolbar.");
            ImGui.PopFont();
            return;
        }
        var game = workspace.Game;

        var gamepath = AppConfig.Instance.GetGamePath(game);
        var gameExe = AppConfig.Instance.GetGameExecutablePath(game);

        var rszPath = AppConfig.Instance.GetGameRszJsonPath(game);
        var filelist = AppConfig.Instance.GetGameFilelist(game);
        var isCustomGame = game.GameEnum == GameName.unknown;

        ImGuiT.SeparatorText("Paths");
        if (AppImguiHelpers.InputFolder(Lang.Settings.GamePath.Text, ref gamepath)) {
            AppConfig.Instance.SetGamePath(game, gamepath);
        }
        if (AppImguiHelpers.InputFilepath(Lang.Settings.ExePath.Text, ref gameExe, FileFilters.Executable)) {
            AppConfig.Instance.SetGameExecutablePath(game, gameExe);
        }
        if (Directory.Exists(gamepath) && ImGui.Button(UiText.Label("Auto-Detect Executable path"))) {
            AppConfig.Instance.SetGameExecutablePath(game, AppUtils.FindGameExecutable(gamepath, game.name) ?? gameExe);
        }
        ImGuiT.SeparatorText("Resources");
        if (ResourceRepository.RemoteInfo.FileExtensions == null) {
            ImGuiT.TextColored(Colors.Warning, "Remote resource data has not been fetched yet.");
        } else {
            // TODO make FileExtensionsPath accessible
            // ImGui.TextColored(Colors.Faded, "Last file extension cache update: " + Languages.FormatDate(ResourceRepository.RemoteInfo.FileExtensions.LastUpdatedAt));
        }

        if (ImGui.Button(UiText.Label("Open Local Resource Folder"))) {
            FileSystemUtils.ShowFileInExplorer(ResourceRepository.LocalResourceRepositoryFolder);
        }
        ImGui.SameLine();
        if (ImGui.Button(Lang.Buttons.CheckForDataUpdate)) {
            ResourceRepository.ResetCache(window.LastRequestedGame);
            ResourceRepository.Initialize(true);
            window.SetWorkspace(window.LastRequestedGame, window.Workspace?.CurrentBundle?.Name, true);
        }

        var remote = ResourceRepository.RemoteInfo.Resources.GetValueOrDefault(game.name);
        if (isCustomGame) {
            ImGuiT.TextColored(Colors.Info, "This is a custom game. All resource files need to be manually defined.");
        } else if (remote == null) {
            ImGuiT.TextColored(Colors.Info, "No known resource lists currently available for this game. All resource files need to be manually defined.");
        }

        ImGui.TextColored(Colors.Info, UiText.T("This game's resource data was last updated at: ") + Lang.FormatDate(remote?.LastUpdatedAtUtc));

        var rszFullySupported = remote?.IsRSZFullySupported == true;

        var rszLabel = rszFullySupported ? Lang.Settings.RszPath_Custom : Lang.Settings.RszPath;
        if (AppImguiHelpers.InputFilepath(rszLabel.Text, ref rszPath, FileFilters.JsonFile)) {
            AppConfig.Instance.SetGameRszJsonPath(game, rszPath);
            WindowHandlerFactory.ResetGameTypes(game);
            Component.ResetGameTypes(game);
        }
        // TODO show actual currently used file path
        ImguiHelpers.Tooltip(rszLabel.Tooltip);
        if (remote?.RszPatchFiles.Length > 0) {
            ImGuiT.TextColoredFormatted(Colors.Info, $"Remote URL: {remote.RszPatchFiles[0]}");
            if (ImGui.IsItemClicked()) {
                window.CopyToClipboard(remote.RszPatchFiles[0], UiText.T("URL copied!"));
            }
            // TODO
            // ImGui.SameLine();
            // if (ImGui.Button("Re-Download")) {
            //     // ResourceRepository.UpdateLocalCache
            // }
        }

        if (AppImguiHelpers.InputFilepath(Lang.Settings.FileList.Text, ref filelist)) {
            AppConfig.Instance.SetGameFilelist(game, filelist);
        }
        // TODO show actual currently used file path
        if (!string.IsNullOrEmpty(remote?.FileList)) {
            ImGuiT.TextColoredFormatted(Colors.Info, $"Remote URL: {remote.FileList}");
            if (ImGui.IsItemClicked()) {
                window.CopyToClipboard(remote.FileList, UiText.T("URL copied!"));
            }
            // TODO
            // ImGui.SameLine();
            // if (ImGui.Button("Re-Download")) {
            //     ResourceRepository.UpdateLocalCache
            // }
        }
    }

    private void ShowLoadingAnimation(EditorWindow window, bool isComplete = false, float fadeAlpha = 1f)
    {
        var deltaTime = ImGui.GetIO().DeltaTime;
        loadingAnimTime += deltaTime;

        float percentRampTarget = 58f;
        float rampDuration = 1.42f;
        float percentTau = 3.6f;

        float percent;
        if (isComplete) {
            percent = 100f;
        } else if (loadingAnimTime < rampDuration) {
            percent = percentRampTarget * (loadingAnimTime / rampDuration);
        } else {
            var rate = MathF.Exp(-(loadingAnimTime - rampDuration) / percentTau);
            percent = MathF.Min(99.999f, 100f - (100f - percentRampTarget) * rate);
        }
        var progressFract = percent / 100f;

        var dots = new string('.', 1 + (int)(loadingAnimTime * 2f) % 3);
        var gameLabel = string.IsNullOrEmpty(window.LastRequestedGame.name) ? "--" : window.LastRequestedGame.name.ToUpper();
        var drawList = ImGui.GetWindowDrawList();
        var themePrimaryColor = isComplete ? Colors.IconPrimary : Colors.IconSecondary;
        Vector4 AccentColor(float alpha) => new Vector4(themePrimaryColor.X, themePrimaryColor.Y, themePrimaryColor.Z, alpha * fadeAlpha);

        ImGui.PushStyleVar(ImGuiStyleVar.Alpha, fadeAlpha);
        ImGui.Spacing();
        var rowStart = ImGui.GetCursorScreenPos();
        var rowAvail = ImGui.GetContentRegionAvail();
        var percentText = $"{percent.ToString("0.000", CultureInfo.InvariantCulture)}%";
        var dotIDX = percentText.IndexOf('.');
        var intPart = percentText[..dotIDX];
        var fractPart = percentText[dotIDX..];
        var intFontSize = UI.FontSizeLarge + 60;
        var fractFontSize = UI.FontSize * 1.5f;
        float fractTopAlign = 0.28f;
        var fractYOffset = fractTopAlign * (intFontSize - fractFontSize);

        ImGui.PushFont(ImFontPtr.Null, intFontSize);
        var intW = ImGui.CalcTextSize(intPart).X;
        var numberH = ImGui.GetTextLineHeight();
        var numColW = ImGui.CalcTextSize("100").X + 6f * UI.UIScale;
        ImGui.PopFont();

        ImGui.PushFont(ImFontPtr.Null, fractFontSize);
        var fractW = ImGui.CalcTextSize(fractPart).X;
        numColW += ImGui.CalcTextSize(".000%%").X;
        ImGui.PopFont();

        var numberW = rowStart.X + (numColW - (intW + fractW));
        ImGui.PushStyleColor(ImGuiCol.Text, themePrimaryColor);
        ImGui.PushFont(ImFontPtr.Null, intFontSize);
        ImGui.SetCursorScreenPos(new Vector2(numberW, rowStart.Y));
        ImGui.Text(intPart);
        ImGui.PopFont();
        ImGui.PushFont(ImFontPtr.Null, fractFontSize);
        ImGui.SetCursorScreenPos(new Vector2(numberW + intW, rowStart.Y + fractYOffset));
        ImGui.Text(fractPart);
        ImGui.PopFont();
        ImGui.PopStyleColor();

        float textColumnWidth = 260f;
        var scaledTextColW = textColumnWidth * UI.UIScale;
        var textColumnW = rowStart.X + numColW + 16f * UI.UIScale;

        ImGui.SetCursorScreenPos(new Vector2(textColumnW, rowStart.Y + 6f * UI.UIScale));
        ImGui.BeginGroup();
        ImGui.TextColored(Colors.TextActive, isComplete ? "WORKSPACE READY" : "PREPARING WORKSPACE" + dots);
        ImGui.TextColored(Colors.Faded, $"GAME: {gameLabel}");
        ImGui.EndGroup();
        var textH = ImGui.GetTextLineHeightWithSpacing() * 3f;
        var rowH = MathF.Max(numberH, textH + 6f * UI.UIScale);

        void DrawStatusPanel(Vector2 topLeft, Vector2 bottomRight)
        {
            var panelW = bottomRight.X - topLeft.X;
            if (panelW < 100f * UI.UIScale) return;

            drawList.AddRect(topLeft, bottomRight, ImGui.GetColorU32(AccentColor(0.45f)), 0f, ImDrawFlags.None, 1.5f * UI.UIScale);

            var padding = 6f * UI.UIScale;
            var boxesTop = new Vector2(topLeft.X + padding, topLeft.Y + padding);
            var boxesBottom = new Vector2(bottomRight.X - padding, bottomRight.Y - padding);
            var boxesAreaW = boxesBottom.X - boxesTop.X;

            var spacing = 4f * UI.UIScale;
            var targetBoxW = 14f * UI.UIScale;
            var boxCount = Math.Clamp((int)(boxesAreaW / (targetBoxW + spacing)), 6, 24);
            var boxW = (boxesAreaW - spacing * (boxCount - 1)) / boxCount;

            float activeBox = 0.95f;
            for (int i = 0; i < boxCount; i++) {
                bool isReady;
                float sinceActivate;
                if (isComplete) {
                    isReady = true;
                    sinceActivate = 1f;
                } else {
                    var activateAt = loadingRNDArray[i % loadingRNDArray.Length] * activeBox;
                    isReady = progressFract >= activateAt;
                    sinceActivate = progressFract - activateAt;
                }

                var boxX = boxesTop.X + i * (boxW + spacing);
                var boxMin = new Vector2(boxX, boxesTop.Y);
                var boxMax = new Vector2(boxX + boxW, boxesBottom.Y);

                uint textColor;
                if (isReady) {
                    var flashAlpha = sinceActivate < 0.02f ? 1f : 0.7f;
                    drawList.AddRectFilled(boxMin, boxMax, ImGui.GetColorU32(AccentColor(flashAlpha)));
                    textColor = ImGui.GetColorU32(ImGuiCol.WindowBg);
                } else {
                    drawList.AddRect(boxMin, boxMax, ImGui.GetColorU32(AccentColor(0.4f)), 0f, ImDrawFlags.None, 1f * UI.UIScale);
                    textColor = ImGui.GetColorU32(AccentColor(0.8f));
                }

                var boxLabel = isReady ? "READY" : "NULL";
                var charStep = ImGui.GetTextLineHeight() * 0.68f;
                var charY = boxMin.Y + (boxMax.Y - boxMin.Y - charStep * boxLabel.Length) * 0.5f;
                foreach (var character in boxLabel) {
                    var charSize = ImGui.CalcTextSize(character.ToString());
                    drawList.AddText(new Vector2(boxX + (boxW - charSize.X) * 0.5f, charY), textColor, character.ToString());
                    charY += charStep;
                }
            }
        }

        var panelLeft = textColumnW + scaledTextColW;
        if (panelLeft < rowStart.X + rowAvail.X) {
            DrawStatusPanel(new Vector2(panelLeft, rowStart.Y), new Vector2(rowStart.X + rowAvail.X, rowStart.Y + rowH));
        }

        ImGui.SetCursorScreenPos(new Vector2(rowStart.X, rowStart.Y + rowH));
        ImGui.Spacing();
        ImGui.Spacing();

        var avail = ImGui.GetContentRegionAvail();
        var dummyH = MathF.Max(100f * UI.UIScale, MathF.Min(220f * UI.UIScale, avail.Y - 20f * UI.UIScale));
        var origin = ImGui.GetCursorScreenPos();
        ImGui.Dummy(new Vector2(avail.X, dummyH));

        void DrawBackgroundGrid()
        {
            var spacing = new Vector2(46f, 38f) * UI.UIScale;
            var columns = (int)(avail.X / spacing.X) + 1;
            var rows = (int)(dummyH / spacing.Y) + 1;
            var halfPlusSize = ImGui.CalcTextSize("+") * 0.5f;

            for (int i = 0; i < columns * rows; i++) {
                var alpha = 0.105f + 0.055f * MathF.Sin(loadingAnimTime * 1.1f + i);
                var pos = origin + new Vector2(i % columns, i / columns) * spacing - halfPlusSize;
                drawList.AddText(pos, ImGui.GetColorU32(AccentColor(alpha)), "+");
            }
        }

        void DrawMultilineProgressionBars(float startY, float regionHeight)
        {
            int rowCount = 14;
            var rowSpacing = regionHeight / rowCount;
            var diagonalStep = (avail.X * 0.14f) / rowCount;
            var rightMargin = 6f * UI.UIScale;

            for (int i = 0; i < rowCount; i++) {
                var lineX = origin.X + i * diagonalStep;
                var fullLengthToEdge = MathF.Max(0f, origin.X + avail.X - rightMargin - lineX);
                var lineY = origin.Y + startY + i * rowSpacing;
                float length;
                bool isFinished;
                var localFract = 1f;

                if (isComplete) {
                    length = fullLengthToEdge;
                    isFinished = true;
                } else {
                    var normalizedIDX = i / (float)(rowCount - 1);
                    var envelope = 1f - MathF.Abs(normalizedIDX - 0.5f) * 2f;
                    var rowFactor = 0.3f + 0.7f * envelope;

                    var jitter = 0.85f + 0.3f * loadingRNDArray[i % loadingRNDArray.Length];
                    rowFactor = MathF.Min(1f, rowFactor * jitter);

                    var rowStartFract = normalizedIDX * 0.27f;
                    localFract = Math.Clamp((progressFract - rowStartFract) / (1f - rowStartFract), 0f, 1f);
                    var eased = 1f - MathF.Pow(1f - localFract, 2.5f);

                    length = fullLengthToEdge * rowFactor * eased;
                    isFinished = eased > 0.95f;
                    if (length <= 0.5f) continue;
                }
                if (i % 2 == 0) {
                    var rowLabel = (i + 1).ToString("00", CultureInfo.InvariantCulture);
                    var labelSize = ImGui.CalcTextSize(rowLabel);
                    drawList.AddText( new Vector2(lineX - labelSize.X - 8f * UI.UIScale, lineY - labelSize.Y * 0.5f), ImGui.GetColorU32(AccentColor(0.45f)), rowLabel);
                }
                drawList.AddLine(new Vector2(lineX, lineY + 3f * UI.UIScale), new Vector2(lineX + length, lineY + 3f * UI.UIScale), ImGui.GetColorU32(AccentColor(0.35f)), 1f);
                drawList.AddLine(new Vector2(lineX, lineY), new Vector2(lineX + length, lineY), ImGui.GetColorU32(AccentColor(isFinished ? 1f : 0.85f)), (isFinished ? 3f : 2.4f) * UI.UIScale);

                if (!isComplete && localFract < 0.999f) {
                    var tipLength = MathF.Min(14f * UI.UIScale, length);
                    drawList.AddLine(new Vector2(lineX + length - tipLength, lineY), new Vector2(lineX + length, lineY), ImGui.GetColorU32(Colors.IconPrimary), 2.6f * UI.UIScale);
                }
            }
        }

        void DrawBackgroundGridCorners()
        {
            var size = 10f * UI.UIScale;
            var color = ImGui.GetColorU32(AccentColor(0.5f));
            var min = origin;
            var max = new Vector2(origin.X + avail.X, origin.Y + dummyH);
            var corners = new (Vector2 point, float dirX, float dirY)[] {
                (min, 1, 1),
                (new Vector2(max.X, min.Y), -1, 1),
                (new Vector2(min.X, max.Y), 1, -1),
                (max, -1, -1),
            };

            foreach (var (point, dirX, dirY) in corners) {
                drawList.AddLine(point, new Vector2(point.X + dirX * size, point.Y), color, 1.5f * UI.UIScale);
                drawList.AddLine(point, new Vector2(point.X, point.Y + dirY * size), color, 1.5f * UI.UIScale);
            }
        }

        DrawBackgroundGrid();
        DrawMultilineProgressionBars(dummyH * 0.08f, dummyH * 0.84f);
        DrawBackgroundGridCorners();

        ImGui.Spacing();
        ImGui.PopStyleVar();
    }
    private void ShowBundlesTab(UIContext context)
    {
        var data = context.Get<WindowData>();
        var window = EditorWindow.CurrentWindow;
        var workspace = window?.Workspace;
        bool isCompactView = ImGui.GetWindowWidth() <= 550 * UI.UIScale;
        ImGui.Spacing();
        if (ImGui.Button(isCompactView ? $"{AppIcons.SI_Bundle}" : UiText.FormatLabel($"{AppIcons.SI_Bundle} Bundle Manager"))) {
            window?.ShowBundleManagement();
        }
        if (isCompactView) {
            ImguiHelpers.Tooltip(Lang.Windows.BundleManager);
        }
        ImGui.SameLine();
        using (var _ = ImguiHelpers.Disabled(workspace?.CurrentBundle == null)) {
            if (ImguiHelpers.ButtonMultiColor(AppIcons.SIC_BundleUnload, [Colors.IconPrimary, Colors.IconPrimary, Colors.IconPrimary, Colors.IconTertiary, Colors.IconTertiary, Colors.IconTertiary])) {
                window?.SetWorkspace(workspace!.Game, null);
            }
            ImguiHelpers.Tooltip(Lang.Bundles.UnloadCurrentBundle);
        }

        ImguiHelpers.InlineVerticalSeparator();
        if (ImguiHelpers.ButtonMultiColor(AppIcons.SIC_FolderContain, [Colors.IconPrimary, Colors.IconSecondary])) {
            FileSystemUtils.ShowFileInExplorer(workspace?.BundleManager.AppBundlePath);
        }
        ImguiHelpers.Tooltip(Lang.Bundles.OpenBundlesFolder);
        ImGui.SameLine();
        if (ImGui.Button($"{AppIcons.SI_GenericClear}")) {
            AppConfig.Settings.RecentBundles.Clear();
            AppConfig.Instance.SaveJsonConfig();
        }
        ImguiHelpers.Tooltip(UiText.Utf8("Clear recent bundles list"));

        ImguiHelpers.InlineVerticalSeparator();
        ImguiHelpers.ToggleButton($"{AppIcons.SI_GenericMatchCase}", ref isBundleFilterMatchCase, Colors.IconActive);
        ImguiHelpers.Tooltip(UiText.Utf8("Match Case"));
        ImGui.SameLine();
        string filterLabelDisplayText;
        if (isCompactView) {
            filterLabelDisplayText = _activeBundleGameFilters.Count == 0 ? $"{AppIcons.SI_Filter}" : $"{AppIcons.SI_Filter} {_activeBundleGameFilters.Count}";
        } else {
            filterLabelDisplayText = _activeBundleGameFilters.Count == 0 ? UiText.F($"{AppIcons.SI_Filter} All Games") : UiText.F($"{AppIcons.SI_Filter} {_activeBundleGameFilters.Count} Selected");
        }
        float filterComboWidth = ImGui.CalcTextSize(filterLabelDisplayText).X + ImGui.GetStyle().FramePadding.X * 2 + ImGui.GetStyle().ItemSpacing.X + ImGui.GetFontSize();
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - (((filterComboWidth + ImGui.GetStyle().ItemSpacing.X) + (ImGui.GetStyle().FramePadding.X + ImGui.GetStyle().ItemSpacing.X) * 3) + (ImGui.GetStyle().ItemSpacing.X) * 6));
        AppImguiHelpers.ClearableInputText("##BundleFilter"u8, isCompactView ? UiText.F($"{AppIcons.SI_GenericMagnifyingGlass} Search") : Lang.Home.BundleFilter.ToString(), ref bundleFilter, 128);
        ImGui.SameLine();
        ImGui.SetNextItemWidth(filterComboWidth);
        if (ImGui.BeginCombo("##BundleGameFilterCombo", filterLabelDisplayText, ImGuiComboFlags.HeightLargest)) {
            for (int i = 0; i < gameNameCodes.Length; i++) {
                var code = gameNameCodes[i];
                var displayName = gameNames[i];
                bool isSelected = _activeBundleGameFilters.Contains(code);

                if (ImGui.Checkbox(displayName, ref isSelected)) {
                    if (isSelected) {
                        _activeBundleGameFilters.Add(code);
                    } else {
                        _activeBundleGameFilters.Remove(code);
                    }
                }
            }
            ImGui.EndCombo();
        }
        ImGui.SameLine();
        using (var _ = ImguiHelpers.Disabled(_activeBundleGameFilters.Count == 0)) {
            if (ImguiHelpers.ButtonMultiColor(AppIcons.SIC_FilterClear, [Colors.IconTertiary, Colors.IconPrimary])) {
                _activeBundleGameFilters.Clear();
            }
            ImguiHelpers.Tooltip(UiText.Utf8("Clear Game Filters"));
        }
        ImguiHelpers.InlineVerticalSeparator();
        if (ImGui.Button(DisplayMode == BundleDisplayMode.Grid ? $"{AppIcons.SI_ViewGridSmall}" : $"{AppIcons.List}")) {
            AppConfig.Instance.BundleDisplayMode = DisplayMode = DisplayMode == BundleDisplayMode.Grid ? BundleDisplayMode.List : BundleDisplayMode.Grid;
        }
        ImguiHelpers.Tooltip(DisplayMode == BundleDisplayMode.Grid ? UiText.Utf8("Grid View") : UiText.Utf8("List View"));
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        ImGui.BeginChild("BundleList");
        string? gameToSet = null;
        string? bundleToOpen = null;
        var availSpace = ImGui.GetContentRegionAvail();
        var buttonSize = new Vector2(((availSpace.X - (ImGui.GetStyle().ItemSpacing.X * 2 + ImGui.GetStyle().FramePadding.X)) / 3) * UI.UIScale, 175 * UI.UIScale);
        var curX = 0f;
        foreach (var bundle in AppConfig.Settings.RecentBundles.ToList()) {
            var sep = bundle.IndexOf('|');
            var gamePrefix = sep == -1 ? null : bundle.Substring(0, sep);
            var bundleName = sep == -1 ? bundle : bundle.Substring(sep + 1);
            string gameDisplay = gamePrefix != null ? Lang.TranslateGame(gamePrefix) : "";
            if (_activeBundleGameFilters.Count > 0 && (gamePrefix == null || !_activeBundleGameFilters.Contains(gamePrefix))) {
                continue;
            }
            if (!string.IsNullOrEmpty(bundleFilter) && !bundle.Contains(bundleFilter, isBundleFilterMatchCase ? StringComparison.InvariantCulture : StringComparison.InvariantCultureIgnoreCase)) {
                continue;
            }
            if (DisplayMode == BundleDisplayMode.Grid) {
                if (curX > 0) {
                    if (curX > availSpace.X - buttonSize.X) {
                        ImGui.Spacing();
                        curX = 0;
                    } else {
                        ImGui.SameLine();
                    }
                }
                curX += buttonSize.X + ImGui.GetStyle().ItemSpacing.X;
                bool clicked = ImGui.InvisibleButton(bundle, buttonSize);
                bool isHovered = ImGui.IsItemHovered();
                var min = ImGui.GetItemRectMin();
                var max = ImGui.GetItemRectMax();
                var size = max - min;
                var drawList = ImGui.GetWindowDrawList();

                drawList.AddRect(min, max, ImGui.GetColorU32(Colors.TextActive), 0f, ImDrawFlags.None, 2f);

                ImGui.PushFont(ImFontPtr.Null, UI.FontSizeLarge + 75);
                var iconChars = AppIcons.SIC_BundleContain;
                var iconSize = ImGui.CalcTextSize(iconChars[0].ToString());
                var iconPos = new Vector2(min.X + ImGui.GetStyle().ItemSpacing.X, min.Y + ((size.Y - iconSize.Y) + ImGui.GetStyle().ItemSpacing.Y * 2) * 0.5f);
                var colors = GetGameColors(gamePrefix, isHovered);
                for (int i = 0; i < iconChars.Length; i++) {
                    var c = colors[i];
                    drawList.AddText(iconPos, ImGui.ColorConvertFloat4ToU32(c), iconChars[i].ToString());
                }
                ImGui.PopFont();

                var textSize = ImGui.CalcTextSize(bundleName);
                float textOffset = iconSize.X + ImGui.GetStyle().ItemSpacing.X * 2;
                float availableTextWidth = max.X - (min.X + textOffset) - ImGui.GetStyle().ItemSpacing.X * 2;
                string bundleDisplayName = AppImguiHelpers.Ellipsize(bundleName, availableTextWidth);
                var textPos = new Vector2(min.X + textOffset, iconPos.Y);
                ImGui.PushStyleColor(ImGuiCol.Text, isHovered ? Colors.TextActive : ImguiHelpers.GetColor(ImGuiCol.Text));
                drawList.AddText(textPos, ImGui.GetColorU32(ImGuiCol.Text), bundleDisplayName);
                ImGui.PopStyleColor();
                if (availableTextWidth <= 0) {
                    gameDisplay = string.Empty;
                } else if (ImGui.CalcTextSize(gameDisplay).X > availableTextWidth && gamePrefix != null) {
                    float gamePrefixWidth = ImGui.CalcTextSize(gamePrefix.ToUpper()).X;

                    if (gamePrefixWidth > availableTextWidth) {
                        gameDisplay = string.Empty;
                    } else {
                        for (int i = gameDisplay.Length - 1; i > 0; i--) {
                            string adjustedGameDisplayName = gamePrefix.ToUpper();

                            if (ImGui.CalcTextSize(adjustedGameDisplayName).X <= availableTextWidth) {
                                gameDisplay = adjustedGameDisplayName;
                                break;
                            }
                        }
                    }
                }
                var gameTextPos = new Vector2(min.X + textOffset, iconPos.Y + ImGui.GetFrameHeight());
                drawList.AddText(gameTextPos, ImGui.GetColorU32(ImGuiCol.TextDisabled), gameDisplay);

                if (clicked && gamePrefix != null) {
                    gameToSet = gamePrefix;
                    bundleToOpen = bundleName;
                }
            } else {
                if (ImguiHelpers.SelectableItemMultiColor($"##{gamePrefix}{bundleName}", AppIcons.SIC_BundleContain, bundleName, GetGameColors(gamePrefix, false))) {
                    if (gamePrefix != null) {
                        gameToSet = gamePrefix;
                        bundleToOpen = bundleName;
                    }
                }
                ImGui.SameLine(ImGui.GetContentRegionAvail().X - (ImGui.CalcTextSize($"{gameDisplay}").X + ImGui.GetStyle().FramePadding.X));
                ImGui.TextColored(ImguiHelpers.GetColor(ImGuiCol.TextDisabled), gameDisplay);
            }
        }
        if (gameToSet != null && bundleToOpen != null) {
            window?.SetWorkspace(gameToSet, bundleToOpen);
        }
        ImGui.EndChild();
    }

    private static readonly Dictionary<string, string[]> ChangelogRenderData = new();
    private void ShowUpdateLog()
    {
        ImGui.Spacing();
        using (var _ = ImguiHelpers.Disabled(AutoUpdater.UpdateCheckInProgress)) {
            if (ImGui.Button(UiText.FormatLabel($"{AppIcons.SI_Update} Check for updates"))) {
                AutoUpdater.CheckForUpdateInBackground();
            }
        }
        var releases = AppConfig.Settings.Changelogs.FindCurrentAndNewReleaseList();
        if (releases.Count == 0) {
            ImGuiT.TextFormatted($"No release data is currently available. You can manually check the repository for changes: {GithubApi.MainRepositoryUrl}");
            if (ImGui.Button(UiText.Label("Open in browser"))) {
                FileSystemUtils.OpenURL(GithubApi.MainRepositoryUrl);
            }
            return;
        }
        foreach (var release in releases) {
            if (!string.IsNullOrEmpty(release.TagName)) {
                ImGui.PushFont(ImFontPtr.Null, UI.FontSize * 2);
                ImGui.Text(UiText.T("Version ") + release.TagName);
                ImGui.PopFont();
                ImGuiT.TextColoredFormatted(Colors.Faded, $"Release date: {Lang.FormatDate(release.ReleaseDate.ToLocalTime())}");

                if (release.TagName == AppConfig.Version) {
                    ImGui.SameLine();
                    ImGuiT.TextColored(Colors.Success, "(Current version)");
                } else {
                    ImGui.SameLine();
                    if (ImGui.Button($"{AppIcons.Download}")) {
                        var releaseZipName = System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "ContentEditor-win64.zip" : "ContentEditor-linux.zip";
                        var downloadLink = release.Assets.FirstOrDefault(asset => asset.Name == releaseZipName)?.BrowserDownloadUrl;
                        if (string.IsNullOrEmpty(downloadLink)) downloadLink = GithubApi.LatestReleaseUrl;
                        FileSystemUtils.OpenURL(downloadLink);
                    }
                    ImguiHelpers.Tooltip(UiText.Utf8("Download this version"));
                    ImGui.SameLine();
                    if (ImGui.Button($"{AppIcons.SI_WindowOpenNew}")) {
                        FileSystemUtils.OpenURL(release.HtmlUrl ?? GithubApi.LatestReleaseUrl);
                    }
                    ImguiHelpers.Tooltip(UiText.Utf8("Open release details in browser"));
                }

                ImGui.Spacing();

                if (!ChangelogRenderData.TryGetValue(release.TagName, out var renderData)) {
                    ChangelogRenderData[release.TagName] = renderData = release.Body?.Split("\n", StringSplitOptions.TrimEntries).ToArray() ?? [];
                }
                if (renderData.Length == 0) {
                    ImGuiT.Text("No changelog data available for this release");
                } else {
                    foreach (var line in renderData) {
                        if (line == "") {
                            ImGui.Spacing();
                            ImGui.Spacing();
                        } else if (line.StartsWith("## ")) {
                            ImGui.PushFont(ImFontPtr.Null, UI.FontSize * 1.5f);
                            ImGui.Text(line.AsSpan(3).Trim().ToString());
                            ImGui.PopFont();
                        } else if (line.StartsWith("- ") || line.StartsWith("* ")) {
                            ImGui.BulletText(line.AsSpan(2).Trim().ToString());
                        } else {
                            ImGui.Text(line);
                        }
                        if (line.Contains("https://") && ImGui.IsItemClicked(ImGuiMouseButton.Left)) {
                            var url = line.Substring(line.IndexOf("https://"));
                            FileSystemUtils.OpenURL(url);
                            EditorWindow.CurrentWindow?.Overlays.ShowTooltip(UiText.T("Opening URL in browser: ") + url, 3f);
                        }
                        if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) {
                            EditorWindow.CurrentWindow?.CopyToClipboard(line);
                        }
                    }
                }
                ImGui.Separator();
                ImGui.Spacing();
                ImGui.Spacing();
            }
        }
    }

    private void ShowCommitLog()
    {
        ImGui.TextColored(Colors.Info, UiText.Utf8("The latest changes are always available in the debug builds.\nThese might not yet be fully tested and some features may be incomplete.\nA GitHub account is required to download."));
        if (ImGui.Button(UiText.Label("View debug builds"))) {
            FileSystemUtils.OpenURL("https://github.com/kagenocookie/REE-Content-Editor/actions");
        }
        ImGui.Separator();

        var commits = AppConfig.Settings.Changelogs.FindCurrentAndNewCommits();
        ImGui.BeginChild("CommitLog");
        foreach (var commit in commits) {
            if (commit.Commit.Message?.StartsWith("Merge branch") == true) continue;
            ImGui.TextColored(Colors.Faded, Lang.FormatDate(commit.Commit.Author?.Date));
            ImGui.SameLine();
            ImGui.Text(commit.Commit.Message ?? "<no message>");
            if (AppConfig.RevisionHash != null && commit.Sha?.StartsWith(AppConfig.RevisionHash) == true) {
                ImGui.SameLine();
                ImGuiT.TextColored(Colors.Success, "(current)");
            }
            ImGui.Spacing();
        }
        ImGui.EndChild();
    }

    private void ShowRecentFilesList()
    {
        var curGame = context.GetWorkspace()?.Game.name;
        if (ImGui.Button($"{AppIcons.SI_GenericClear}")) {
            AppConfig.Settings.RecentFiles.Clear();
            AppConfig.Instance.SaveJsonConfig();
        }
        ImguiHelpers.Tooltip(UiText.Utf8("Clear recent files"));

        ImguiHelpers.InlineVerticalSeparator();
        var favorites = AppConfig.Settings.GetGameSettings(curGame)?.Favorites;
        var hasFavorites = favorites?.Count > 0;
        if (!string.IsNullOrEmpty(curGame) && !hasFavorites) {
            showFavoritesOnly = false;
        }
        ImGui.BeginDisabled(!hasFavorites);
        ImguiHelpers.ToggleButton($"{AppIcons.Star}", ref showFavoritesOnly, Colors.IconActive);
        ImGui.EndDisabled();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) ImGui.SetItemTooltip(hasFavorites ? Lang.Home.ShowFavoritesOnly : Lang.Home.ShowFavoritesOnly_NoFavorites);

        ImguiHelpers.InlineVerticalSeparator();
        ImguiHelpers.ToggleButton($"{AppIcons.SI_GenericMatchCase}", ref isRecentFileFilterMatchCase, Colors.IconActive);
        ImguiHelpers.Tooltip(UiText.Utf8("Match Case"));

        ImGui.SameLine();
        string filterLabelDisplayText = _activeRecentFileGameFilters.Count == 0 ? $"{AppIcons.SI_Filter} " + UiText.T("All Games") : $"{AppIcons.SI_Filter} " + UiText.F($"{_activeRecentFileGameFilters.Count} Selected");
        float filterComboWidth = ImGui.CalcTextSize(filterLabelDisplayText).X + ImGui.GetStyle().FramePadding.X * 2 + ImGui.GetStyle().ItemSpacing.X + ImGui.GetFontSize();
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - (((filterComboWidth + ImGui.GetStyle().ItemSpacing.X) + (ImGui.GetStyle().FramePadding.X + ImGui.GetStyle().ItemSpacing.X) * 3)));
        AppImguiHelpers.ClearableInputText("##RecentFileFilter"u8, Lang.Home.Hint_SearchRecentFiles.ToString(), ref recentFileFilter, 128);
        ImGui.SameLine();
        ImGui.SetNextItemWidth(filterComboWidth);
        if (ImGui.BeginCombo("##RecentGameFilterCombo", filterLabelDisplayText, ImGuiComboFlags.HeightLargest)) {
            for (int i = 0; i < gameNameCodes.Length; i++) {
                var code = gameNameCodes[i];
                var displayName = gameNames[i];
                bool isSelected = _activeRecentFileGameFilters.Contains(code);

                if (ImGui.Checkbox(displayName, ref isSelected)) {
                    if (isSelected) {
                        _activeRecentFileGameFilters.Add(code);
                    } else {
                        _activeRecentFileGameFilters.Remove(code);
                    }
                }
            }
            ImGui.EndCombo();
        }

        ImGui.SameLine();
        using (var _ = ImguiHelpers.Disabled(_activeRecentFileGameFilters.Count == 0)) {
            if (ImguiHelpers.ButtonMultiColor(AppIcons.SIC_FilterClear, [Colors.IconTertiary, Colors.IconPrimary])) {
                _activeRecentFileGameFilters.Clear();
            }
            ImguiHelpers.Tooltip(UiText.Utf8("Clear Game Filters"));
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();
        bool foundMatchingFile = false;
        ImGui.BeginChild("RecentFileList");
        var isReady = EditorWindow.CurrentWindow?.IsReady == true;
        if (!isReady) ImGui.BeginDisabled();

        var files = AppConfig.Settings.RecentFiles as List<string>;
        if (favorites != null && showFavoritesOnly) {
            files = favorites
                .OrderBy(f => (uint)files.FindIndex(other => other.GetStringAfterDelimiter('|').SequenceEqual(f)))
                .ToList();
        }

        foreach (var file in files) {
            var sep = file.IndexOf('|');
            var game = sep == -1 ? null : file.Substring(0, sep);
            var fileToOpen = sep == -1 ? file : file.AsSpan(sep + 1);
            var isFavorite = hasFavorites && AppConfig.Settings.GetGameSettings(curGame)?.Favorites.Contains(fileToOpen.ToString()) == true;

            if (_activeRecentFileGameFilters.Count > 0 && (game == null || !_activeRecentFileGameFilters.Contains(game))) {
                continue;
            }
            if (!string.IsNullOrEmpty(recentFileFilter) && !file.Contains(recentFileFilter, isRecentFileFilterMatchCase ? StringComparison.InvariantCulture : StringComparison.InvariantCultureIgnoreCase)) {
                continue;
            }
            foundMatchingFile = true;
            if (ImGui.Selectable(file)) {
                EditorWindow.CurrentWindow?.OpenFiles(new[] { fileToOpen.ToString() });
                break;
            }
            if (ImGui.BeginPopupContextItem()) {
                if (Path.IsPathRooted(fileToOpen) && ImGui.Selectable(UiText.FormatLabel($"{AppIcons.SI_Blank} Open Containing Folder"))) {
                    FileSystemUtils.ShowFileInExplorer(Path.GetDirectoryName(fileToOpen.ToString()));
                }
                if (!string.IsNullOrEmpty(curGame)) {
                    if (ImGui.Selectable(isFavorite ? Lang.Home.File_RemoveFromFavorites : Lang.Home.File_MarkAsFavorite)) {
                        isFavorite = !isFavorite;
                        AppConfig.Settings.SetFileFavorite(curGame, fileToOpen.ToString(), isFavorite);
                    }
                }
                ImGui.EndPopup();
            }
        }
        if (!isReady) ImGui.EndDisabled();
        if (!foundMatchingFile) {
            ImGui.TextDisabled(!string.IsNullOrEmpty(recentFileFilter) || _activeRecentFileGameFilters.Count > 0 ? UiText.T("No files match the current filters.") : UiText.T("There are no recent files."));
        }
        ImGui.EndChild();
    }

    private void ShowTips()
    {
        tipTimer += ImGui.GetIO().DeltaTime;
        if (tipTimer >= tipDuration) {
            NextTip();
            tipTimer = 0;
        }
        if (ImGui.ArrowButton("##previous", ImGuiDir.Left)) {
            PreviousTip();
            tipTimer = 0;
        }
        ImGui.SameLine();
        if (ImGui.ArrowButton("##next", ImGuiDir.Right)) {
            NextTip();
            tipTimer = 0;
        }
        ImGui.SameLine();
        var currentTip = AppImguiHelpers.Ellipsize(UiText.T(tips[currentTipsIDX]), ImGui.GetContentRegionAvail().X);
        ImGui.Text(currentTip);

        float progress = tipTimer / tipDuration;
        ImGui.ProgressBar(progress, new Vector2(-1, 2));
    }
    private void NextTip()
    {
        currentTipsIDX = (currentTipsIDX + 1) % tips.Length;
    }
    private void PreviousTip()
    {
        currentTipsIDX--;
        if (currentTipsIDX < 0) currentTipsIDX = tips.Length - 1;
    }
    private static Vector4[] GetGameColors(string? prefix, bool hovered)
    {
        if (hovered) {
            return new[] { Colors.IconActive, Colors.IconActive, Colors.IconActive };
        }
        if (string.IsNullOrEmpty(prefix)) {
            return new[] { Colors.IconPrimary, Colors.IconPrimary, Colors.IconPrimary };
        }
        if (GameColors.TryGetValue($"{prefix}", out var colors)) {
            return colors();
        }
        return new[] { Colors.IconPrimary, Colors.IconPrimary, Colors.IconPrimary };
    }
    public bool RequestClose()
    {
        return false;
    }
}
