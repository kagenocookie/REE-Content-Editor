namespace ContentEditor.Core;

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Nodes;
using ReeLib;

public class BundleManager
{
    public List<Bundle> AllBundles { get; } = new();
    private List<Bundle>? _activeBundles;
    public List<Bundle> ActiveBundles {
        get {
            if (_activeBundles == null) {
                LoadDataBundles();
            }
            return _activeBundles ??= new();
        }
    }
    public List<SerializedEnum> Enums { get; } = new();
    public BundleRuntimeMapping? Mapping { get; set; }

    public List<string> UninitializedBundleFolders { get; } = new();

    public event Action<Dictionary<string, Bundle>>? EntitiesCreated;
    public event Action<Dictionary<string, Bundle>>? EntitiesUpdated;

    public string? GamePath { get; set; }
    public string? VersionHash { get; set; }

    public string AppBundlePath => Path.Combine(GamePath ?? string.Empty, "content/bundles/").Replace('\\', '/');
    public string RuntimeBundlePath => Path.Combine(GamePath ?? string.Empty, "reframework/data/usercontent/bundles/").Replace('\\', '/');
    public string EnumsPath => Path.Combine(GamePath ?? string.Empty, "reframework/data/usercontent/enums/").Replace('\\', '/');
    public string SettingsPath => Path.Combine(GamePath ?? string.Empty, "reframework/data/usercontent/editor_settings.json").Replace('\\', '/');
    public string ResourcePatchLogPath => Path.Combine(GamePath ?? string.Empty, "reframework/content_patch_metadata.json").Replace('\\', '/');

    private EditorSettings? settings;

    public bool IsLoaded => settings != null;

    private readonly struct ImportSummary(Dictionary<string, Bundle> created, Dictionary<string, Bundle> updated)
    {
        public Dictionary<string, Bundle> Created => created;
        public Dictionary<string, Bundle> Updated => updated;
    }

    public void LoadSettings()
    {
        if (!TryDeserialize<EditorSettings>(SettingsPath, out settings)) {
            settings = new EditorSettings();
        }
        settings.BundleOrder ??= new();
        settings.BundleSettings ??= new();
    }

    public void SaveSettings()
    {
        using var fs = File.Create(SettingsPath);
        JsonSerializer.Serialize(fs, settings, JsonConfig.luaJsonOptions);
    }

    public void LoadDataBundles()
    {
        AllBundles.Clear();
        _activeBundles ??= new();
        _activeBundles.Clear();
        if (settings == null) LoadSettings();
        if (settings == null) throw new Exception();

        var orderedBundles = new SortedList<int, Bundle>();
        var unorderedBundles = new List<Bundle>();
        var bundleImports = new ImportSummary(new (), new());
        Directory.CreateDirectory(AppBundlePath);
        Directory.CreateDirectory(RuntimeBundlePath);
        UninitializedBundleFolders.Clear();

        // CE.NET+ bundles
        foreach (var entry in Directory.EnumerateDirectories(AppBundlePath)) {
            string bundleJsonFile = Path.Combine(entry, "bundle.json");
            if (!File.Exists(bundleJsonFile)) {
                if (Directory.EnumerateFileSystemEntries(entry).Any()) {
                    UninitializedBundleFolders.Add(entry);
                }
                continue;
            }

            if (!TryDeserialize<Bundle>(bundleJsonFile, out var bundle)) {
                Logger.Error("Failed to open bundle " + bundleJsonFile);
                continue;
            }
            if (string.IsNullOrEmpty(bundle.Name)) {
                Logger.Error("Found invalid, unnamed bundle " + bundleJsonFile);
                continue;
            }
            bundle.StoragePath = entry.NormalizeFilepath();
            bundle.Init(this);

            var idx = settings.BundleOrder.IndexOf(bundle.Name);
            if (idx != -1) {
                if (orderedBundles.ContainsKey(idx)) {
                    var renames = 1;
                    var orgname = bundle.Name;
                    Logger.Error("Found duplicate bundle name, renaming automatically ...");
                    do {
                        bundle.Name = orgname + "_" + renames++;
                        idx = settings.BundleOrder.IndexOf(bundle.Name);
                    } while (orderedBundles.ContainsKey(idx));
                    Logger.Error($"Renamed repeated bundle name {orgname} to {bundle.Name}");
                }
                orderedBundles.Add(idx, bundle);
            } else {
                unorderedBundles.Add(bundle);
            }
        }

        // legacy & runtime-only light bundles
        foreach (var entry in Directory.EnumerateFileSystemEntries(RuntimeBundlePath, "*.json")) {
            if (!TryDeserialize<RuntimeBundle>(entry, out var runtimeBundle)) {
                Logger.Error("Failed to open bundle " + entry);
                continue;
            }
            if (string.IsNullOrEmpty(runtimeBundle.Name)) {
                Logger.Error("Found invalid, unnamed bundle " + entry);
                continue;
            }
            runtimeBundle.StoragePath = entry.NormalizeFilepath();
            var mainBundle = orderedBundles.FirstOrDefault(b => b.Value.Name == runtimeBundle.Name).Value
                ?? unorderedBundles.FirstOrDefault(b => b.Name == runtimeBundle.Name);
            if (mainBundle == null) {
                mainBundle = new Bundle() { StoragePath = ConstructBundleFolder(runtimeBundle.Name) };
                mainBundle.CopyFrom(runtimeBundle);
                mainBundle.RuntimeBundle = runtimeBundle;
                MigrateRuntimeToDesktop(mainBundle, false);
                mainBundle.Touch();

                var idx = settings.BundleOrder.IndexOf(runtimeBundle.Name);
                if (idx != -1) {
                    orderedBundles.Add(idx, mainBundle);
                } else {
                    unorderedBundles.Add(mainBundle);
                }
            }

            mainBundle.RuntimeBundle = runtimeBundle;
            if (runtimeBundle.UpdatedAtTime > mainBundle.UpdatedAtTime) {
                Logger.Info($"Updating main bundle data from changes in runtime bundle {mainBundle.Name}...");
                mainBundle.UpdateFrom(runtimeBundle);
                MigrateRuntimeToDesktop(mainBundle, false);
            } else {
                MigrateRuntimeToDesktop(mainBundle, true);
            }
        }

        foreach (var bundle in orderedBundles.Values) {
            if (settings.BundleSettings.TryGetValue(bundle.Name, out var bundleSettings)) {
                if (!bundleSettings.Disabled) {
                    _activeBundles.Add(bundle);
                }
            } else {
                _activeBundles.Add(bundle);
            }
            AllBundles.Add(bundle);
        }

        foreach (var bundle in unorderedBundles) {
            _activeBundles.Add(bundle);
            settings.BundleOrder.Add(bundle.Name);
            AllBundles.Add(bundle);
        }

        if (unorderedBundles.Count > 0) {
            SaveSettings();
        }

        RefreshEnums();
        if (bundleImports.Created.Count > 0) EntitiesCreated?.Invoke(bundleImports.Created);
        if (bundleImports.Updated.Count > 0) EntitiesUpdated?.Invoke(bundleImports.Updated);
    }

    private void MigrateRuntimeToDesktop(Bundle bundle, bool onlyNewEntities)
    {
        if (Mapping == null || bundle.RuntimeBundle?.RuntimeEntities == null) return;

        foreach (var runtimeEntityRaw in bundle.RuntimeBundle.RuntimeEntities) {
            MinimalEntity? runtimeEntity;
            try {
                runtimeEntity = runtimeEntityRaw.Deserialize<MinimalEntity>(JsonConfig.luaJsonOptions);
                if (runtimeEntity == null) {
                    continue;
                }
            } catch (Exception) {
                continue;
            }

            if (runtimeEntity.Id == 0 || string.IsNullOrEmpty(runtimeEntity.Type)) {
                continue;
            }

            if (!Mapping.HasRuntimeMapping(runtimeEntity.Type, out var editorType)) {
                continue;
            }

            var desktopEntity = bundle.GetEntity(editorType, runtimeEntity.Id);
            if (desktopEntity == null) {
                desktopEntity = new Entity() { Id = runtimeEntity.Id, Type = editorType };
                bundle.RecordEntity(desktopEntity);
                bundle.MarkEntityIncomplete(desktopEntity.Id, desktopEntity.Type);
            } else if (onlyNewEntities) {
                continue;
            }

            desktopEntity.Label = runtimeEntity.Label;

            if (Mapping.MapToDesktop(runtimeEntity.Type, runtimeEntityRaw, desktopEntity)) {
                // Logger.Info($"Auto-migrated bundle \"{bundle.Name}\" runtime entity \"{runtimeEntity}\" to desktop entity");
            } else {
                Logger.Warn($"Failed to migrate bundle \"{bundle.Name}\" runtime entity \"{runtimeEntity}\" to desktop entity \"{desktopEntity}\"");
            }
        }
    }

    public void MapToRuntimeBundle(Bundle bundle)
    {
        if (Mapping == null) return;

        if (bundle.RuntimeBundle == null) {
            // verify if any entities require runtime data
            var entities = bundle.Entities.Select(e => e.Type).Distinct();
            if (!entities.Any(e => Mapping.IsRuntimeRequiredDesktopEntity(e))) {
                return;
            }
            bundle.RuntimeBundle = new RuntimeBundle() { StoragePath = Path.Combine(RuntimeBundlePath, bundle.Name + ".json").NormalizeFilepath() };
        }

        var runtimeEntites = bundle.RuntimeBundle.RuntimeEntities
            ?.Select(rr => (data: rr, entity: rr.Deserialize<MinimalEntity>(JsonConfig.luaJsonOptions)!))
            .GroupBy(e => e.entity?.Type ?? "")
            .ToDictionary(kv => kv.Key) ?? [];

        foreach (var entity in bundle.Entities) {
            if (bundle.IsEntityIncomplete(entity.Id, entity.Type)) continue;

            if (!Mapping.HasDesktopMapping(entity.Type, out var runtimeType)) {
                continue;
            }

            var runtimeList = runtimeEntites.GetValueOrDefault(runtimeType);

            var runtimeEntity = runtimeList?.FirstOrDefault(r => r.entity.Id == entity.Id) ?? default;
            if (runtimeEntity.data == null) {
                runtimeEntity.data = (JsonObject)JsonSerializer.SerializeToNode(new MinimalEntity() {
                    Id = entity.Id,
                    Type = runtimeType,
                    Label = entity.Label
                }, JsonConfig.luaJsonOptions)!;
                bundle.RuntimeBundle.RuntimeEntities ??= new();
                bundle.RuntimeBundle.RuntimeEntities.Add(runtimeEntity.data);
            }
            if (!Mapping.MapToRuntime(entity.Type, entity, runtimeEntity.data)) {
                Logger.Error($"Failed to map entity {entity} to runtime type {runtimeType}");
            }
        }
    }

    private void RefreshEnums()
    {
        Directory.CreateDirectory(EnumsPath);
        foreach (var file in Directory.EnumerateFiles(EnumsPath, "*.json")) {
            if (TryDeserialize<SerializedEnum>(file, out var data)) {
                Enums.Add(data);
            }
        }
    }

    private static bool TryDeserialize<T>(string filepath, [MaybeNullWhen(false)] out T data)
    {
        if (!File.Exists(filepath)) {
            data = default;
            return false;
        }
        using var fs = File.OpenRead(filepath);
        try {
            data = JsonSerializer.Deserialize<T>(fs, JsonConfig.luaJsonOptions);
            return data != null;
        } catch (Exception e) {
            Logger.Error($"Failed to deserialize {filepath} as {typeof(T)}: {e.Message}");
            data = default;
            return false;
        }
    }

    public Bundle? GetBundle(string bundleName, bool? active)
    {
        if (_activeBundles == null) LoadDataBundles();
        var bundleList = active == null ? AllBundles : active == true ? ActiveBundles : AllBundles.Where(b => !ActiveBundles.Contains(b));
        return bundleList.FirstOrDefault(b => b.Name == bundleName);
    }

    public string GetBundleFolder(Bundle bundle)
    {
        var path = bundle.StoragePath ??= ConstructBundleFolder(bundle.Name);
        if (Path.GetExtension(path.AsSpan()).SequenceEqual(".json")) {
            return Path.GetDirectoryName(path)!;
        }
        return path;
    }

    public string ConstructBundleFolder(string name)
    {
        return Path.Combine(AppBundlePath, name).NormalizeFilepath();
    }

    public string ResolvePathToBundleFile(Bundle bundle, string localPath)
    {
        var expectedPath = (string.IsNullOrEmpty(bundle.StoragePath)
            ? Path.Combine(AppBundlePath, bundle.Name, localPath)
            : Path.Combine(bundle.StoragePath, localPath));
        return expectedPath.NormalizeFilepath();
    }

    public bool IsBundleActive(Bundle bundle)
    {
        return ActiveBundles.Contains(bundle);
    }

    public void SwapBundleOrders(Bundle bundle1, Bundle bundle2)
    {
        var idx1 = AllBundles.IndexOf(bundle1);
        var idx2 = AllBundles.IndexOf(bundle2);
        if (idx1 != -1 && idx2 != -1) {
            AllBundles[idx1] = bundle2;
            AllBundles[idx2] = bundle1;
        }

        idx1 = ActiveBundles.IndexOf(bundle1);
        idx2 = ActiveBundles.IndexOf(bundle2);
        if (idx1 != -1 && idx2 != -1) {
            ActiveBundles[idx1] = bundle2;
            ActiveBundles[idx2] = bundle1;
        }

        if (settings == null) return;

        idx1 = settings.BundleOrder.IndexOf(bundle1.Name);
        idx2 = settings.BundleOrder.IndexOf(bundle2.Name);
        if (idx1 != -1 && idx2 != -1) {
            settings.BundleOrder[idx1] = bundle2.Name;
            settings.BundleOrder[idx2] = bundle1.Name;
        }
    }

    public void SetBundleActive(Bundle bundle, bool active)
    {
        if (active == IsBundleActive(bundle)) return;

        if (settings == null) LoadSettings();
        if (!settings!.BundleSettings.TryGetValue(bundle.Name, out var set)) {
            settings.BundleSettings[bundle.Name] = set = new();
        }
        set.Disabled = !active;

        if (!active) {
            ActiveBundles.Remove(bundle);
            SaveSettings();
            return;
        }

        // ensure the active bundles are inserted in the load order by comparing other active bundle indices
        var bundleIndex = AllBundles.IndexOf(bundle);
        if (bundleIndex == -1) {
            AllBundles.Add(bundle);
            ActiveBundles.Add(bundle);
            return;
        }

        var lowerIndexActive = AllBundles.Where((b, i) => i < bundleIndex && IsBundleActive(b)).FirstOrDefault();
        if (lowerIndexActive != null) {
            var index = ActiveBundles.IndexOf(lowerIndexActive);
            ActiveBundles.Insert(index + 1, bundle);
            return;
        }

        var higherIndexActive = AllBundles.Where((b, i) => i > bundleIndex && IsBundleActive(b)).FirstOrDefault();
        if (higherIndexActive != null) {
            var index = ActiveBundles.IndexOf(higherIndexActive);
            ActiveBundles.Insert(index, bundle);
            return;
        }

        ActiveBundles.Add(bundle);
        SaveSettings();
    }

    public Bundle GetOrCreateBundle(string bundleName, string? storageFolder = null)
    {
        var bundle = GetBundle(bundleName, null);
        if (bundle != null) return bundle;

        bundle = CreateBundle(bundleName, storageFolder)!;
        bundle.Author = null;
        bundle.Description = null;
        return bundle;
    }

    public Bundle? CreateBundle(string newBundleName, string? storageFolder = null)
    {
        var existing = GetBundle(newBundleName, null);
        if (existing != null) return null;

        var bundle = new Bundle() {
            Name = newBundleName,
            Author = GetEditorRootSetting("author_name")?.GetString() ?? "<unknown>",
            Description = GetEditorRootSetting("author_description")?.GetString() ?? "<unknown>",
            GameVersion = VersionHash,
            Version = "v1.0.0",
            StoragePath = storageFolder ?? ConstructBundleFolder(newBundleName),
            BundleVersion = 2,
        };
        bundle.Touch();
        AllBundles.Add(bundle);
        ActiveBundles.Add(bundle);
        return bundle;
    }

    public bool ImportBundle(string bundleDir, string? runtimeBundleDir, bool allowOverwrite, out bool targetBundleAlreadyExists)
    {
        var bundleFile = Path.Combine(bundleDir, "bundle.json");
        targetBundleAlreadyExists = false;
        Bundle? bundle;
        try {
            using var fs = File.OpenRead(bundleFile);
            bundle = JsonSerializer.Deserialize<Bundle>(fs, BaseBundle.JsonOptions);
            if (bundle == null) return false;
        } catch (Exception e) {
            Logger.Error($"Found bundle.json in {bundleDir} but failed to import its data: {e.Message}");
            return false;
        }

        var targetBundleDir = Path.Combine(AppBundlePath, bundle.Name);
        if (!allowOverwrite && Directory.Exists(targetBundleDir)) {
            targetBundleAlreadyExists = true;
            return false;
        }

        Directory.CreateDirectory(targetBundleDir);

        File.Move(bundleFile, Path.Combine(targetBundleDir, "bundle.json"), true);
        if (!string.IsNullOrEmpty(bundle.ImagePath) && File.Exists(Path.Combine(bundleDir, bundle.ImagePath))) {
            File.Move(Path.Combine(bundleDir, bundle.ImagePath), Path.Combine(targetBundleDir, bundle.ImagePath), true);
        }

        var runtimeBundleFile = runtimeBundleDir == null ? null : Path.Combine(runtimeBundleDir, bundle.Name + ".json");
        if (File.Exists(runtimeBundleFile)) {
            Directory.CreateDirectory(RuntimeBundlePath);
            File.Move(runtimeBundleFile, Path.Combine(RuntimeBundlePath, bundle.Name + ".json"), true);
        }

        if (bundle.ResourceListing == null) return true;

        foreach (var (local, target) in bundle.ResourceListing) {
            var srcFile = Path.Combine(bundleDir, local);
            if (!File.Exists(srcFile)) continue;

            var tgtFile = Path.Combine(targetBundleDir, local);
            Directory.CreateDirectory(Path.GetDirectoryName(tgtFile)!);
            File.Move(srcFile, tgtFile, true);
        }

        return true;
    }

    public void DeleteBundle(Bundle bundle)
    {
        if (Directory.Exists(bundle.StoragePath)) {
            Directory.Delete(bundle.StoragePath, true);
        }
        if (bundle.RuntimeBundle != null && File.Exists(bundle.RuntimeBundle.StoragePath)) {
            File.Delete(bundle.RuntimeBundle.StoragePath);
        }
        AllBundles.Remove(bundle);
        ActiveBundles.Remove(bundle);
    }

    public BundleManager CreateBundleSpecificManager(string? bundleName)
    {
        if (bundleName == null) {
            return this;
        }
        var manager = new BundleManager() { GamePath = GamePath, VersionHash = VersionHash };
        manager._activeBundles = new();
        var bundle = GetBundle(bundleName, null);
        if (bundle == null) {
            Logger.Info($"Bundle not found: {bundleName}. Creating new bundle");
            bundle = CreateBundle(bundleName);
            if (bundle == null) {
                Logger.Error($"Could not create bundle {bundleName}");
                return this;
            }
        }

        manager.AllBundles.AddRange(AllBundles);
        if (bundle.DependsOn?.Count > 0) {
            foreach (var dep in bundle.DependsOn) {
                var depBundle = GetBundle(dep, null);
                if (depBundle == null) {
                    WindowManager.Instance.ShowError(UiText.F($"Missing dependency bundle {dep}!\nData may not be correct, please check your installed content bundles."));
                    continue;
                }

                manager._activeBundles.Add(depBundle);
            }
        }
        manager._activeBundles.Add(bundle);
        manager.settings = settings;
        manager.Enums.AddRange(Enums);
        return manager;
    }

    private JsonElement? GetEditorRootSetting(string propName) => settings?.IngameEditor?.RootElement.TryGetProperty(propName, out var prop) == true ? prop : null;
}
