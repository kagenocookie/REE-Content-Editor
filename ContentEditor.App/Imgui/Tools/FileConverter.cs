using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using ContentEditor.App.FileLoaders;
using ContentEditor.App.Graphics;
using ContentEditor.App.Windowing;
using ContentEditor.BackgroundTasks;
using ContentEditor.Core;
using ContentPatcher;
using ReeLib;
using ReeLib.DDS;

namespace ContentEditor.App;

public class FileConverter : BaseWindowHandler
{
    public override string HandlerName => "File Conversion";

    private string sourceFolder = "";
    private string destinationFolder = "";

    private HashSet<string> sourcePaks = new();
    private HashSet<string> targetPaks = new();

    private List<string> upgradeableFileList = new();
    private List<string> notUpgradeableFileList = new();

    private enum ConversionMode
    {
        Conversion,
        Upgrade,
    }

    private static int[] ConversionInts = [(int)ConversionMode.Conversion, (int)ConversionMode.Upgrade];

    private ConversionMode mode = ConversionMode.Conversion;

    private Dictionary<REFileFormatFull, FileConversionHandler?> sourceFormats = new();

    private static Type[] AvailableConverters = typeof(FileConverter).GetNestedTypes(System.Reflection.BindingFlags.NonPublic).Where(t => t.IsAssignableTo(typeof(FileConversionHandler)) && !t.IsAbstract).ToArray();
    private static FileConversionHandler[] StaticConverters = AvailableConverters.Select(c => (FileConversionHandler)Activator.CreateInstance(c)!).ToArray();
    private readonly List<FileConversionHandler> Converters = new();

    private bool allConverterSettingsReady = false;
    private bool sourceChanged = true;
    private bool ConvertInPlace => string.IsNullOrEmpty(destinationFolder);
    public override void OnIMGUI()
    {
        sourceChanged |= AppImguiHelpers.InputFolder(UiText.LabelUtf8("Source Folder"), ref sourceFolder);
        ImguiHelpers.Tooltip("The folder containing the files you wish to upgrade.");

        AppImguiHelpers.InputFolder(UiText.LabelUtf8("Destination Folder"), ref destinationFolder);
        ImguiHelpers.Tooltip("The folder into which to store the upgraded files.");

        // TODO non-RT to RT conversion option

        if (string.IsNullOrEmpty(sourceFolder)) {
            return;
        }

        var mode_n = (int)mode;
        if (ImguiHelpers.InlineRadioGroup(Enum.GetNames<ConversionMode>(), ConversionInts, ref mode_n)) {
            sourceChanged = true;
        }
        mode = (ConversionMode)mode_n;
        if (!ConvertInPlace && sourceFolder == destinationFolder) {
            ImGui.TextColored(Colors.Warning, UiText.Utf8("The source and target folders should not be the same."));
            return;
        }

        if (mode == ConversionMode.Upgrade) {
            ImGui.SameLine();
            ImGui.TextColored(Colors.Note, UiText.Utf8("Upgrade mode is intended for upgrading files from one version of a game to another (e.g. updating from a previous patch)."));
        }
        if (mode == ConversionMode.Conversion) {
            ImGui.SameLine();
            ImGui.TextColored(Colors.Note, UiText.Utf8("Conversion mode is used to batch convert several files to a different file format."));
        }

        if (sourcePaks.Count == 0) {
            sourcePaks = workspace.Env.PakReader.PakFilePriority.ToHashSet();
        }
        if (targetPaks.Count == 0) {
            targetPaks = workspace.Env.PakReader.PakFilePriority.ToHashSet();
        }

        if (sourceChanged || upgradeableFileList.Count == 0 && notUpgradeableFileList.Count == 0) {
            sourceFormats.Clear();
            Converters.Clear();
            notUpgradeableFileList.Clear();
            upgradeableFileList.Clear();
            if (!Directory.Exists(sourceFolder)) {
                ImGuiT.TextColoredFormatted(Colors.Error, $"Folder {sourceFolder} not found");
                return;
            }

            foreach (var filepath in Directory.EnumerateFiles(sourceFolder, "*.*", SearchOption.AllDirectories)) {
                var file = Path.GetFileName(filepath.AsSpan());
                var relativePath = Path.GetRelativePath(sourceFolder, filepath);
                var format = PathUtils.ParseFileFormatFull(file);

                var converter = Converters.FirstOrDefault(c => mode == ConversionMode.Conversion ? c.CanConvert(filepath, format) : c.CanUpgrade(filepath, format));
                if (converter == null) {
                    converter = StaticConverters.FirstOrDefault(c => mode == ConversionMode.Conversion ? c.CanConvert(filepath, format) : c.CanUpgrade(filepath, format));
                    if (converter != null) {
                        Converters.Add(converter = (FileConversionHandler)Activator.CreateInstance(converter.GetType())!);
                        converter.Init(workspace);
                    }
                }
                sourceFormats.TryAdd(format, converter);
                if (converter == null) {
                    notUpgradeableFileList.Add(relativePath);
                } else {
                    upgradeableFileList.Add(relativePath);
                    converter.AddFormat(format);
                }
            }
            sourceChanged = false;
        }

        using (var _ = ImguiHelpers.Disabled(!allConverterSettingsReady)) {
            if (ImGui.Button(mode == ConversionMode.Conversion ? UiText.LabelUtf8("Start conversion") : UiText.LabelUtf8("Start upgrade"))) {
                AttemptConvert();
            }
            if (mode == ConversionMode.Upgrade) {
                ImGui.SameLine();
                if (ImGui.Button(UiText.LabelUtf8("Find Vanilla Changes"))) {
                    CompareChangedFiles();
                }
            }
            if (!allConverterSettingsReady) {
                ImGui.SameLine();
                ImGuiT.TextColored(Colors.Faded, "Ensure all the file format conversion settings are either fully configured or disabled");
            } else if (ConvertInPlace) {
                ImGui.SameLine();
                ImGui.TextColored(Colors.Note, UiText.T("Conversion will be done in place. Original file will be backed up to ") + Path.Combine(sourceFolder, ".backup"));
            }
        }
        var avail = ImGui.GetContentRegionAvail();
        if (!ImGui.BeginChild("FileList", avail)) {
            ImGui.EndChild();
            return;
        }

        if (ImGui.BeginTabBar("UpgradeTabs"u8)) {
            var unconvertable = new List<REFileFormatFull>();
            if (ImGui.BeginTabItem(UiText.LabelUtf8("File Formats"))) {
                var allReady = true;
                var atLeastOneReady = false;
                var shownConverters = new HashSet<FileConversionHandler>();
                foreach (var (format, converter) in sourceFormats.OrderBy(f => f.Key.format)) {
                    if (converter == null) {
                        unconvertable.Add(format);
                        continue;
                    }
                    if (!shownConverters.Add(converter)) continue;
                    ImGui.PushID(format.GetHashCode());

                    var firstFmt = converter.SourceFormats.FirstOrDefault();
                    var label = string.IsNullOrEmpty(converter.Label) ? $"{firstFmt}" : converter.Label;
                    ImGui.Checkbox(label, ref converter.enabled);
                    if (converter.SourceFormats.Count >= 2 && ImGui.BeginItemTooltip()) {
                        ImGui.SeparatorText(UiText.Utf8("Format List"));
                        foreach (var fmt in converter.SourceFormats) {
                            ImGui.BulletText(fmt.ToString());
                        }
                        ImGui.EndTooltip();
                    }
                    if (converter.enabled) {
                        var isReady = converter.ShowSettings(mode);
                        if (!isReady) {
                            allReady = false;
                        } else {
                            atLeastOneReady = true;
                        }
                        ImGui.Separator();
                        ImGui.Spacing();
                    }

                    ImGui.PopID();
                }

                allConverterSettingsReady = allReady && atLeastOneReady;

                if (unconvertable.Count > 0 && ImGui.TreeNode(UiText.Label("Not convertable file formats"))) {
                    foreach (var format in unconvertable) {
                        ImGui.Text(format.ToString());
                        if (ImGui.IsItemClicked(ImGuiMouseButton.Left)) {
                            EditorWindow.CurrentWindow?.CopyToClipboard(format.ToString());
                        }
                    }
                    ImGui.TreePop();
                }
                ImGui.EndTabItem();
            }
            if (mode == ConversionMode.Upgrade && ImGui.BeginTabItem(UiText.LabelUtf8("PAK List"))) {
                ImGui.TextColored(Colors.Note, UiText.Utf8("The PAK file list is used to compare the files with their original counterparts and only apply the minimal necessary changes to make the file equivalent.\r\nThis may or may not work correctly for all files depending on what kind of changes have been made both on the mod side and on the original file side."));
                foreach (var pak in workspace.Env.PakReader.PakFilePriority) {
                    ImGui.PushID(pak);
                    var source = sourcePaks.Contains(pak);
                    if (ImGui.Checkbox(UiText.LabelUtf8("Source"), ref source)) {
                        if (source) sourcePaks.Add(pak);
                        else sourcePaks.Remove(pak);
                    }

                    var target = targetPaks.Contains(pak);
                    ImGui.SameLine();
                    if (ImGui.Checkbox(UiText.LabelUtf8("Target"), ref target)) {
                        if (target) targetPaks.Add(pak);
                        else targetPaks.Remove(pak);
                    }

                    ImGui.SameLine();
                    ImGui.Text("|"u8);
                    ImGui.SameLine();
                    ImGui.Text(pak);
                    ImGui.PopID();
                }
                ImGui.EndTabItem();
            }
            if (ImGui.BeginTabItem(UiText.LabelUtf8("File List"))) {
                ImGui.SetNextItemOpen(true, ImGuiCond.Appearing);
                if (ImGui.TreeNode(UiText.FormatLabel($"Convertable Files ({upgradeableFileList.Count})"))) {
                    foreach (var file in upgradeableFileList) {
                        ImGui.Text(file);
                        if (mode == ConversionMode.Upgrade && !file.StartsWith("natives")) {
                            ImGui.SameLine();
                            ImGui.PushID(file);
                            ImGui.Button($"{AppIcons.SI_GenericWarning}");
                            ImguiHelpers.TooltipColored("The file path is not contained in the natives/ path, the upgrader is unable to compare with original game files.\nRSZ data upgrade will be attempted but might not work as expected.", Colors.Warning);
                            ImGui.PopID();
                        }
                    }
                    ImGui.TreePop();
                }

                if (notUpgradeableFileList.Count > 0 && ImGui.TreeNode(UiText.FormatLabel($"NOT Convertable Files ({notUpgradeableFileList.Count})"))) {
                    foreach (var file in notUpgradeableFileList) {
                        ImGui.Text(file);
                    }
                    ImGui.TreePop();
                }
                ImGui.EndTabItem();
            }
            ImGui.EndTabBar();
        }

        ImGui.EndChild();
        if (upgradeableFileList.Count == 0) {
            return;
        }
        if (!string.IsNullOrEmpty(destinationFolder) && !Directory.Exists(destinationFolder)) {
            if (!Path.IsPathFullyQualified(destinationFolder)) {
                return;
            }
            if (ImGui.Button(UiText.LabelUtf8("Create destination folder"))) {
                try {
                    Directory.CreateDirectory(destinationFolder);
                } catch (Exception e) {
                    Logger.Error("Failed to create destination folder: " + e.Message);
                }
            }
            return;
        }
    }

    private void CompareChangedFiles()
    {
        using var context = PrepareWorkspace();

        foreach (var relativePath in upgradeableFileList) {
            try {
                var sourcePath = Path.Combine(sourceFolder, relativePath);
                var destinationPath = string.IsNullOrEmpty(destinationFolder) ? sourcePath : Path.Combine(destinationFolder, relativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
                if (!relativePath.StartsWith("natives")) {
                    continue;
                }

                string nativePath = relativePath;
                var sourceFile = context.sourceEnv.ResourceManager.ReadOrGetFileResource(nativePath, nativePath);
                if (sourceFile == null) {
                    // read error or does not exist in source, ignore
                    continue;
                }

                var updatedFile = context.updatedEnv.ResourceManager.ReadOrGetFileResource(nativePath, nativePath);
                if (updatedFile == null) {
                    Logger.Warn($"Could not load updated file: {nativePath}");
                    continue;
                }

                if (updatedFile.DiffHandler == null) {
                    continue;
                }

                updatedFile.DiffHandler.LoadBase(context.updatedEnv, sourceFile);
                var diff = updatedFile.DiffHandler.FindDiff(updatedFile);

                context.sourceEnv.ResourceManager.CloseFile(sourceFile);
                context.updatedEnv.ResourceManager.CloseFile(updatedFile);
                if (diff == null) {
                    Logger.Info($"No changes detected for file {nativePath}");
                    continue;
                }

                var diffOutputFile = destinationPath + ".diff.json";
                Directory.CreateDirectory(Path.GetDirectoryName(diffOutputFile)!);
                using var fs = File.Create(diffOutputFile);
                JsonSerializer.Serialize(fs, diff, JsonConfig.configJsonOptions);
                Logger.Info($"File changes for file {nativePath} written to path: {diffOutputFile}");
            } catch (Exception e) {
                Logger.Error($"Failed to find changes for file {relativePath}: {e.Message}");
            }
        }
    }

    private void AttemptConvert()
    {
        using var context = PrepareWorkspace();
        if (ConvertInPlace) {
            Logger.Info("Original files will be backed up to " + Path.Combine(sourceFolder, ".backup"));
        }

        foreach (var relativePath in upgradeableFileList) {
            try {
                var fmt = PathUtils.ParseFileFormatFull(relativePath);
                if (!sourceFormats.TryGetValue(fmt, out var converter) || converter?.enabled != true) {
                    continue;
                }

                var sourcePath = Path.Combine(sourceFolder, relativePath);
                var destinationPath = ConvertInPlace ? sourcePath : Path.Combine(destinationFolder, relativePath);
                var backupPath = ConvertInPlace ? Path.Combine(sourceFolder, ".backup", relativePath) : null;
                Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
                string? nativePath = null;
                if (relativePath.StartsWith("natives")) {
                    nativePath = relativePath;
                }

                var sourceFile = context.sourceEnv.ResourceManager.ReadOrGetFileResource(sourcePath, nativePath);
                if (sourceFile == null) {
                    Logger.Warn($"Could not load source file: {sourcePath} (native: {nativePath ?? "unknown"})");
                    continue;
                }
                if (backupPath != null) {
                    Directory.CreateDirectory(Path.GetDirectoryName(backupPath)!);
                    File.Copy(sourcePath, backupPath, true);
                }

                var convertSuccess = converter.Upgrade(sourceFile, destinationPath, context);
                context.sourceEnv.ResourceManager.CloseFile(sourceFile);
                if (!convertSuccess) {
                    Logger.Warn($"Failed to upgrade file: {sourcePath} (native: {nativePath ?? "unknown"})");
                    continue;
                }
                if (backupPath != null) {
                    File.Delete(sourcePath);
                }
            } catch (Exception e) {
                Logger.Error($"Failed to handle upgrade for file {relativePath}: {e.Message}");
            }
        }
    }


    private UpgradeContext PrepareWorkspace()
    {
        var originalEnv = new Workspace(workspace.Env.Config.Clone(workspace.Env.Config.Resources.Clone())) { AllowUseLooseFiles = false };
        var updatedEnv = new Workspace(workspace.Env.Config.Clone(workspace.Env.Config.Resources.Clone())) { AllowUseLooseFiles = false };

        if (Converters.OfType<RSZConverter>().FirstOrDefault() is RSZConverter rsz) {
            var customSrcEnv = !string.IsNullOrEmpty(rsz.sourceRszJsonPath) && rsz.sourceRszJsonPath != AppConfig.Instance.GetGameRszJsonPath(workspace.Game);
            var customTargetEnv = !string.IsNullOrEmpty(rsz.targetRszJsonPath) && rsz.targetRszJsonPath != AppConfig.Instance.GetGameRszJsonPath(workspace.Game);
            if (customSrcEnv) {
                originalEnv.Config.Resources.LocalPaths.RszPatchFiles = [rsz.sourceRszJsonPath];
            }
            if (customTargetEnv) {
                updatedEnv.Config.Resources.LocalPaths.RszPatchFiles = [rsz.targetRszJsonPath];
            }
        }

        originalEnv.Config.PakFiles = workspace.Env.PakReader.PakFilePriority.Where(sourcePaks.Contains).ToArray();
        updatedEnv.Config.PakFiles = workspace.Env.PakReader.PakFilePriority.Where(targetPaks.Contains).ToArray();

        var originalWs = new ContentWorkspace(originalEnv, new PatchConfig("!"), null);
        var updatedWs = new ContentWorkspace(updatedEnv, new PatchConfig("!"), null);
        originalWs.ResourceManager.SetupFileLoaders(typeof(MeshLoader).Assembly);
        updatedWs.ResourceManager.SetupFileLoaders(typeof(MeshLoader).Assembly);

        return new UpgradeContext(originalWs, updatedWs, mode);
    }

    private class UpgradeContext : IDisposable
    {
        public ContentWorkspace sourceEnv;
        public ContentWorkspace updatedEnv;
        public ConversionMode mode;

        public UpgradeContext(ContentWorkspace sourceEnv, ContentWorkspace targetEnv, ConversionMode mode)
        {
            this.sourceEnv = sourceEnv;
            this.updatedEnv = targetEnv;
            this.mode = mode;
        }

        public void Dispose()
        {
            sourceEnv.Dispose();
            updatedEnv.Dispose();
        }
    }


    private class TexConverter : FileConversionHandler
    {
        private string? exportFormat;
        private DxgiFormat dxgiFormat = DxgiFormat.BC7_UNORM;
        private bool generateMips = true;
        private bool autoSrgb = true;
        private string dxgiFilter = "";

        public override string? Label => "Textures";
        private static DxgiFormat[] PrioritizedFormatList = Enum.GetValues<DxgiFormat>().OrderBy(d => (uint)TextureViewer.DxgiFormats.IndexOf(d)).ToArray();
        private static string[] PrioritizedFormatStrings = PrioritizedFormatList.Select(s => s.ToString()).ToArray();

        private static readonly string[] ImageExtensions = { ".PNG", ".TGA", ".DDS" };
        private static readonly string[] ImageExtensions2 = { "png", "tga" };

        public override bool CanConvert(string sourceFile, REFileFormatFull format) => format.format == KnownFileFormats.Texture || ImageExtensions.Contains(Path.GetExtension(sourceFile).ToUpperInvariant());

        private static string[] AllVersionsInclExportsExt { get => field ??= ImageExtensions.Concat(TexFile.AllVersionConfigsWithExtension).ToArray(); }
        private static string[] AllVersionsInclExports { get => field ??= new string[] { "png", "tga", "dds" }.Concat(TexFile.AllVersionConfigs).ToArray(); }

        public override bool ShowSettings(ConversionMode mode)
        {
            ImGui.SameLine();
            var allext = mode == ConversionMode.Conversion ? AllVersionsInclExportsExt : TexFile.AllVersionConfigsWithExtension;
            var all = mode == ConversionMode.Conversion ? AllVersionsInclExports : TexFile.AllVersionConfigs;
            ImGui.SetNextItemWidth(Math.Max(ImGui.CalcItemWidth() / 2, ImGui.CalcTextSize(UiText.Utf8("RE9/Pragmata (.tex.2508131343) ____")).X));
            ImguiHelpers.ValueCombo(UiText.Label("Target format"), allext, all, ref exportFormat);
            if (mode == ConversionMode.Conversion && SourceFormats.Any(f => f.extension.Equals("png", StringComparison.OrdinalIgnoreCase) || f.extension.Equals("tga", StringComparison.OrdinalIgnoreCase)) && exportFormat != "png" && exportFormat != "tga") {
                ImGui.Indent(8);
                ImGui.Checkbox(UiText.Label("Generate MipMaps"), ref generateMips);
                ImguiHelpers.Tooltip("Only used for PNG/TGA source files");

                ImGui.SameLine();
                ImGui.Checkbox(UiText.Label("Automatically determine sRGB mode"), ref autoSrgb);
                ImguiHelpers.Tooltip("sRGB or non-sRGB will be guessed and swapped automatically per file based on the file name.\nOnly used for PNG/TGA source files.");

                ImGui.SameLine();
                ImGui.SetNextItemWidth(Math.Max(ImGui.CalcItemWidth() / 2, ImGui.CalcTextSize(UiText.Utf8("BC7_UNORM_SRGB")).X));
                ImguiHelpers.FilterableCombo(UiText.LabelUtf8("DXGI format"), PrioritizedFormatStrings, PrioritizedFormatList, ref dxgiFormat, ref dxgiFilter);
                ImguiHelpers.Tooltip("Only used for PNG/TGA source files");
                ImGui.Unindent(8);
            }

            return !string.IsNullOrEmpty(exportFormat);
        }

        public override bool Upgrade(FileHandle file, string destinationPath, UpgradeContext context)
        {
            if (exportFormat == null) return false;

            if (file.Format.format == KnownFileFormats.Texture) {
                var tex = file.GetFile<TexFile>();
                if (string.IsNullOrEmpty(exportFormat)) {
                    file.Save(context.updatedEnv, destinationPath);
                    Logger.Info($"Saved file {file.Filepath} to {destinationPath}");
                    return true;
                }

                if (exportFormat == "png" || exportFormat == "tga" || exportFormat == "dds") {
                    var dd = PathUtils.GetFilepathWithoutExtensionOrVersion(destinationPath);
                    // var updatedDest = Path.ChangeExtension(destinationPath, $".{exportFormat}");
                    destinationPath = dd.ToString() + "." + exportFormat;
                    var texture = new Texture().LoadFromTex(tex);
                    texture.SaveAs(destinationPath);
                    Logger.Info($"Saved file {file.Filepath} as {destinationPath}");
                } else {
                    var pathVersion = TexFile.GetFileExtension(exportFormat);
                    if (pathVersion != 0) {
                        destinationPath = PathUtils.ChangeFileVersion(destinationPath, (int)pathVersion);
                        tex.ChangeVersion(exportFormat);
                    }

                    file.Save(context.updatedEnv, destinationPath);
                    Logger.Info($"Saved file {file.Filepath} to {destinationPath}");
                }
            } else {

                if (exportFormat == "png" || exportFormat == "tga") {
                    using var texture = new Texture().LoadFromFile(file);
                    destinationPath = Path.ChangeExtension(destinationPath, $".{exportFormat}");
                    texture.SaveAs(destinationPath);
                    Logger.Info($"Saved file {file.Filepath} as {destinationPath}");
                } else {
                    if (exportFormat == "dds") {
                        destinationPath = Path.ChangeExtension(destinationPath, $".{exportFormat}");
                    } else {
                        var pathVersion = TexFile.GetFileExtension(exportFormat);
                        if (pathVersion == 0 || pathVersion == -1) {
                            context.updatedEnv.Env.TryGetFileExtensionVersion("tex", out pathVersion);
                        }

                        destinationPath = Path.ChangeExtension(destinationPath, ".tex");
                        destinationPath = PathUtils.ChangeFileVersion(destinationPath, (int)pathVersion);
                    }

                    void SaveDDS(DDSFile newDds)
                    {
                        if (exportFormat == "dds") {
                            using var fs = File.Create(destinationPath);
                            newDds.FileHandler.Seek(0);
                            newDds.FileHandler.Stream.CopyTo(fs);
                        } else {
                            var tex = new TexFile(new FileHandler());
                            tex.ChangeVersion(exportFormat);
                            tex.LoadDataFromDDS(newDds);
                            TextureLoader.SaveTo(tex, destinationPath);
                            tex.Dispose();
                        }
                        newDds.Dispose();
                        Logger.Info($"Saved file {file.Filepath} to {destinationPath}");
                    }

                    if (Path.GetExtension(file.Filepath) == ".dds") {
                        // no extra conversion needed
                        var ddsF = new DDSFile(new FileHandler(file.Stream));
                        ddsF.Read();
                        SaveDDS(ddsF);
                        return true;
                    }

                    var isSrgb = autoSrgb ? Texture.GuessIsSrgbFromFilename(file.Filepath) : dxgiFormat.IsSRGB();
                    using var texture = new Texture().LoadFromFile(file, isSrgb);
                    var ops = new List<TextureConversionTask.TextureOperation>();
                    if (dxgiFormat is not DxgiFormat.R8G8B8A8_UNORM and not DxgiFormat.R8G8B8A8_UNORM_SRGB) {
                        var targetFormat = dxgiFormat;
                        if (autoSrgb && isSrgb != dxgiFormat.IsSRGB()) {
                            var correctedSrgbFormat = isSrgb ? targetFormat.ToString() + "_SRGB" : targetFormat.ToString().Replace("_SRGB", "");
                            if (!Enum.TryParse<DxgiFormat>(correctedSrgbFormat, out targetFormat)) {
                                targetFormat = dxgiFormat; // fall back to the current value on failure
                            }
                        }
                        if (targetFormat != texture.Format) {
                            ops.Add(new TextureConversionTask.ChangeFormat(targetFormat));
                        }
                    }
                    if (generateMips) {
                        ops.Add(new TextureConversionTask.GenerateMipMaps());
                    }

                    var dds = texture.GetAsDDS(maxMipLevel: 1);

                    if (ops.Count == 0) {
                        // save directly
                        SaveDDS(dds);
                    } else {
                        // do async conversion
                        MainLoop.Instance.BackgroundTasks.Queue(new TextureConversionTask(dds, SaveDDS, ops.ToArray()));
                    }
                }
            }

            return true;
        }
    }

    private class MeshConverter : FileConversionHandler
    {
        private string? exportFormat;

        public override bool CanConvert(string sourceFile, REFileFormatFull format) => format.format == KnownFileFormats.Mesh;

        public override bool ShowSettings(ConversionMode mode)
        {
            ImGui.SameLine();
            ImguiHelpers.ValueCombo(UiText.Label("Export format"), MeshFile.AllVersionConfigsWithExtension, MeshFile.AllVersionConfigs, ref exportFormat);
            return !string.IsNullOrEmpty(exportFormat);
        }

        public override bool Upgrade(FileHandle file, string destinationPath, UpgradeContext context)
        {
            var mesh = file.GetFile<MeshFile>();
            if (!string.IsNullOrEmpty(exportFormat)) {
                var pathVersion = MeshFile.GetFilePathVersion(exportFormat);
                if (pathVersion != 0) {
                    destinationPath = PathUtils.ChangeFileVersion(destinationPath, (int)pathVersion);
                    mesh.ChangeVersion(exportFormat);
                }
            }

            if (file.Save(context.updatedEnv, destinationPath)) {
                Logger.Info($"Saved file {file.Filepath} to {destinationPath}");
                return true;
            }
            return false;
        }
    }

    private class MsgConverter : FileConversionHandler
    {
        public override bool CanUpgrade(string sourceFile, REFileFormatFull format) => format.format is KnownFileFormats.Message;
        public override bool CanConvert(string sourceFile, REFileFormatFull format) => format.format is KnownFileFormats.Message;

        private int updateVersion;

        public override bool ShowSettings(ConversionMode mode)
        {
            ImGui.InputInt(UiText.Label("New file version"), ref updateVersion);
            ImGuiT.TextColored(Colors.Note, "Leave the value at 0 to keep the current version");
            return true;
        }

        public override bool Upgrade(FileHandle file, string destinationPath, UpgradeContext context)
        {
            if (updateVersion != 0) {
                destinationPath = PathUtils.ChangeFileVersion(destinationPath, updateVersion);
            }

            return DoDefaultDiffPatch(file, destinationPath, context, out var updatedFile);
        }

        protected override bool ChangeVersion(FileHandle file, int version, UpgradeContext context)
        {
            var msg = file.GetFile<MsgFile>();
            msg.Header.version = updateVersion;
            return true;
        }
    }

    private class RSZConverter : FileConversionHandler
    {
        public override string? Label => "RSZ Files";

        public string sourceRszJsonPath = "";
        public string targetRszJsonPath = "";

        public override bool CanUpgrade(string sourceFile, REFileFormatFull format) => format.format is KnownFileFormats.UserData or KnownFileFormats.Prefab or KnownFileFormats.Scene;

        public override void Init(ContentWorkspace workspace)
        {
            sourceRszJsonPath = targetRszJsonPath = AppConfig.Instance.GetGameRszJsonPath(workspace.Game) ?? "";
        }

        public override bool ShowSettings(ConversionMode mode)
        {
            AppImguiHelpers.InputFilepath(UiText.LabelUtf8("Source Version RSZ JSON"), ref sourceRszJsonPath, FileFilters.JsonFile);
            ImguiHelpers.Tooltip("The RSZ JSON of the source file game version.");

            AppImguiHelpers.InputFilepath(UiText.LabelUtf8("Target Version RSZ JSON"), ref targetRszJsonPath, FileFilters.JsonFile);
            ImguiHelpers.Tooltip("The RSZ JSON of the upgraded game version.");

            ImGuiT.TextColored(Colors.Note, "Both RSZ JSON paths are optional. If unspecified, the currently active one will be used.");
            return true;
        }

        public override bool Upgrade(FileHandle file, string destinationPath, UpgradeContext context)
        {
            if (!DoDefaultDiffPatch(file, destinationPath, context, out var updatedFile)) {
                return false;
            }
            // note: at this point we could open the destination path and do additional upgrades on top of the base patch (eg. format changes, ...)
            return true;
        }
    }

    private abstract class FileConversionHandler
    {
        public bool enabled = true;

        public virtual string? Label => null;

        public readonly List<REFileFormatFull> SourceFormats = new();

        public virtual bool CanUpgrade(string sourceFile, REFileFormatFull format) => false;
        public virtual bool CanConvert(string sourceFile, REFileFormatFull format) => false;
        public virtual void Init(ContentWorkspace workspace) {}
        public abstract bool ShowSettings(ConversionMode mode);
        public abstract bool Upgrade(FileHandle file, string destinationPath, UpgradeContext context);

        // NOTE: would it make sense to implement this as part of the file loader directly?
        protected virtual bool ChangeVersion(FileHandle file, int version, UpgradeContext context) => false;

        public void AddFormat(REFileFormatFull format)
        {
            if (!SourceFormats.Contains(format)) {
                SourceFormats.Add(format);
            }
        }

        protected bool TryChangeFormatVersionIfNeeded(FileHandle file, REFileFormatFull destinationFormat, UpgradeContext context)
        {
            if (destinationFormat.version == file.Format.version) return true;

            if (ChangeVersion(file, destinationFormat.version, context)) {
                Logger.Info($"Changed file version: {file.Filepath} -> {destinationFormat} (target: {file.TargetPath ?? "unknown"})");
                return true;
            }

            return false;
        }

        protected bool DoDefaultDiffPatch(FileHandle sourceFile, string destinationPath, UpgradeContext context, [MaybeNullWhen(false)] out FileHandle updatedFile)
        {
            var sourcePath = sourceFile.Filepath;
            var nativePath = sourceFile.TargetPath;

            var destinationFormat = PathUtils.ParseFileFormatFull(destinationPath);

            if (sourceFile.DiffHandler == null) {
                if (destinationFormat.version != sourceFile.Format.version && TryChangeFormatVersionIfNeeded(sourceFile, destinationFormat, context)) {
                    updatedFile = sourceFile;
                    return true;
                }

                Logger.Warn($"File is not partially patchable: {sourcePath} (native: {nativePath ?? "unknown"})");
                File.Copy(sourcePath, destinationPath, true);
                updatedFile = null;
                return false;
            }

            var existsSourceNativesFile = !string.IsNullOrEmpty(nativePath) && context.updatedEnv.Env.PakReader.FileExists(nativePath);
            var diff = sourceFile.DiffHandler.FindDiff(sourceFile);
            updatedFile = nativePath == null ? null : context.updatedEnv.ResourceManager.ReadOrGetFileResource(nativePath, nativePath);

            // if there's no diff, there's 2 situations this could be:
            // - !existsSourceNativesFile: either the file is a fully custom file, in which case we might want to try and migrate any structural changes (versions, RSZ classes, ...)
            // - existsSourceNativesFile: or it's actually just functionally identical to the source file, in which case there's no reason to do anything
            if (existsSourceNativesFile && diff == null) {
                if (updatedFile != null) {
                    Logger.Info($"No changes detected for file {nativePath}, copying vanilla file from updated PAK list.");
                    using var ofs = File.Create(destinationPath);
                    updatedFile.Stream.CopyTo(ofs);
                } else {
                    Logger.Info($"No changes detected for file {nativePath}, copying with no changes.");
                    File.Copy(sourcePath, destinationPath, true);
                    updatedFile = context.updatedEnv.ResourceManager.ReadOrGetFileResource(destinationPath, nativePath);
                    if (updatedFile == null) {
                        Logger.Error($"Copied file could not be re-opened: {destinationPath}");
                        return false;
                    }
                }
                return true;
            }

            // we have a diff and a diffable file, let ApplyDiff handle the rest
            if (diff != null && updatedFile?.DiffHandler != null) {
                updatedFile.DiffHandler.ApplyDiff(diff);
                TryChangeFormatVersionIfNeeded(updatedFile, destinationFormat, context);
                if (updatedFile.Save(context.updatedEnv, destinationPath)) {
                    Logger.Info($"Successfully migrated changes for updated file {nativePath}");
                    return true;
                } else {
                    Logger.Error($"Failed to save updated file {nativePath}");
                    return false;
                }
            }

            Logger.Warn($"Copying file with no changes: {sourcePath} (native: {nativePath ?? "unknown"})");
            File.Copy(sourcePath, destinationPath, true);
            if (updatedFile == null) {
                updatedFile = context.updatedEnv.ResourceManager.ReadOrGetFileResource(destinationPath, nativePath);
                if (updatedFile == null) {
                    Logger.Error($"Copied file could not be re-opened: {destinationPath}");
                    return false;
                }
                if (destinationFormat.version != sourceFile.Format.version) {
                    if (TryChangeFormatVersionIfNeeded(updatedFile, destinationFormat, context)) {
                        updatedFile.Save(context.updatedEnv, PathUtils.ChangeFileVersion(destinationPath, destinationFormat.version));
                        return true;
                    } else {
                        Logger.Error($"Failed to upgrade file format for file: {destinationPath}");
                    }
                }
            }
            return true;
        }
    }
}
