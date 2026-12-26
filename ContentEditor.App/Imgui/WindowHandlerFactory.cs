using System.Collections;
using System.Collections.ObjectModel;
using System.Numerics;
using System.Reflection;
using System.Text.Json.Nodes;
using ContentEditor.App.FileLoaders;
using ContentEditor.App.ImguiHandling;
using ContentEditor.App.ImguiHandling.Chain;
using ContentEditor.App.ImguiHandling.Mdf2;
using ContentEditor.App.Widgets;
using ContentEditor.App.Windowing;
using ContentEditor.Core;
using ContentEditor.Editor;
using ContentPatcher;
using ReeLib;
using ReeLib.Efx;
using ReeLib.Motbank;

namespace ContentEditor.App;

public class OpenFileContext
{
    public REFileFormat format;
    public string? gamePath;
    public string? diskFilepath;

    public OpenFileContext(string filepath, bool isLocalFile)
    {
        format = PathUtils.ParseFileFormat(filepath);
        if (isLocalFile) {
            diskFilepath = filepath;
        } else {
            gamePath = filepath;
        }
    }
}

public static class WindowHandlerFactory
{
    private static HashSet<string> NonEnumIntegerTypes = [
        "System.Byte", "System.SByte",
        "System.Int16", "System.UInt16",
        "System.Int32", "System.UInt32",
        "System.Int64", "System.UInt64",
    ];

    private static readonly Dictionary<RszClass, StringFormatter> classFormatters = new();
    private static readonly Dictionary<RszField, Func<IObjectUIHandler, IObjectUIHandler>> fieldOverrides = new();

    private static bool showPrettyLabels = true;
    private static readonly Dictionary<string, string> prettyLabels = new();
    private static readonly HashSet<Type> reflectionIgnoredTypes = [typeof(FileHandler), typeof(RszFileOption), typeof(RszParser), typeof(RszClass)];
    private static readonly HashSet<string> ignoredProperties = ["set_Item", "get_Item"];
    private static readonly HashSet<(Type type, string field)> ignoredFields = [
        (typeof(BaseModel), nameof(BaseModel.Start)),
        (typeof(BaseFile), nameof(BaseFile.Size)),
        (typeof(BaseFile), nameof(BaseFile.Embedded)),
        (typeof(BaseRszFile), nameof(BaseRszFile.StructChanged)),
        (typeof(MotbankEntry), nameof(MotbankEntry.Version)),
        (typeof(EFXAttribute), nameof(EFXAttribute.Version)),
        (typeof(EFXAttribute), nameof(EFXAttribute.type)),
        (typeof(EFXAttribute), nameof(EFXAttribute.IsTypeAttribute))
    ];
    private static HashSet<Type> genericListTypes = [typeof(List<>), typeof(ObservableCollection<>)];
    private static readonly Dictionary<Type, MemberInfo[]> typeMembers = new();

    private static readonly Dictionary<Type, Func<IObjectUIHandler>> csharpTypeHandlers = new()
    {
        { typeof(sbyte), () => new NumericFieldHandler<sbyte>(ImGuiDataType.S8) },
        { typeof(byte), () => new NumericFieldHandler<byte>(ImGuiDataType.U8) },
        { typeof(short), () => new NumericFieldHandler<short>(ImGuiDataType.S16) },
        { typeof(ushort), () => new NumericFieldHandler<ushort>(ImGuiDataType.U16) },
        { typeof(int), () => new NumericFieldHandler<int>(ImGuiDataType.S32) },
        { typeof(uint), () => new NumericFieldHandler<uint>(ImGuiDataType.U32) },
        { typeof(long), () => new NumericFieldHandler<long>(ImGuiDataType.S64) },
        { typeof(ulong), () => new NumericFieldHandler<ulong>(ImGuiDataType.U64) },
        { typeof(float), () => new NumericFieldHandler<float>(ImGuiDataType.Float) },
        { typeof(Half), () => HalfFloatFieldHandler.Instance },
        { typeof(double), () => new NumericFieldHandler<double>(ImGuiDataType.Double) },
        { typeof(byte[]), () => new ByteArrayHandler() },
        { typeof(string), () => StringFieldHandler.Instance },
        { typeof(Guid), () => GuidFieldHandler.Instance },
        { typeof(bool), () => BoolFieldHandler.Instance },
        { typeof(Vector2), () => Vector2FieldHandler.Instance },
        { typeof(Vector3), () => Vector3FieldHandler.Instance },
        { typeof(Vector4), () => Vector4FieldHandler.Instance },
        { typeof(ReeLib.via.Position), () => PositionFieldHandler.Instance },
        { typeof(ReeLib.via.Range), () => RangeFieldHandler.Instance },
        { typeof(ReeLib.via.RangeI), () => IntRangeFieldHandler.Instance },
        { typeof(ReeLib.via.Size), () => SizeFieldHandler.Instance },
        { typeof(ReeLib.via.Color), () => ColorFieldHandler.Instance },
        { typeof(ReeLib.via.Rect), () => RectFieldHandler.Instance },
        { typeof(Quaternion), () => QuaternionFieldHandler.Instance },
        { typeof(RszInstance), () => new NestedRszInstanceHandler() },
    };

    private static readonly HashSet<GameIdentifier> setupGames = new();
    private static readonly Dictionary<RszClass, List<Func<UIContext, bool>>> classActions = new();
    private static readonly Dictionary<RszClass, Func<IObjectUIHandler>> classHandlers = new();
    private static readonly Dictionary<string, Func<IObjectUIHandler>> customHandlers = new();
    private static readonly Dictionary<Type, Func<UIContext, object>> instantiators = new();
    private static readonly Dictionary<string, Func<IObjectUIHandler>> inputHandlers = new();

    static WindowHandlerFactory()
    {
        AppConfig.Instance.PreferredLanguage.ValueChanged += (_) => prettyLabels.Clear();
        AppConfig.Instance.PrettyFieldLabels.ValueChanged += (bool newValue) => showPrettyLabels = newValue;
        showPrettyLabels = AppConfig.Instance.PrettyFieldLabels.Get();

        var types = typeof(WindowHandlerFactory).Assembly.GetTypes();
        var subtypes = types.Concat(typeof(EFXAttribute).Assembly.GetTypes());
        var dict = new Dictionary<Type, (int priority, Func<IObjectUIHandler> fact)>();
        foreach (var type in types) {
            var handlers = type.GetCustomAttributes<ObjectImguiHandlerAttribute>();
            if (handlers.Any()) {
                if (!type.IsAssignableTo(typeof(IObjectUIHandler))) {
                    Logger.Error($"Invalid [WindowHandlerFactory] type {type}");
                    continue;
                }

                foreach (var attr in handlers) {
                    Func<IObjectUIHandler> fact;
                    if (attr.Stateless) {
                        var inst = (IObjectUIHandler)Activator.CreateInstance(type)!;
                        fact = () => inst;
                    } else {
                        fact = () => (IObjectUIHandler)Activator.CreateInstance(type)!;
                    }
                    csharpTypeHandlers[attr.HandledFieldType] = fact;
                    if (!dict.TryGetValue(attr.HandledFieldType, out var entry) || attr.Priority < entry.priority) {
                        dict[attr.HandledFieldType] = (attr.Priority, fact);
                    }

                    if (attr.Inherited || attr.HandledFieldType.IsInterface) {
                        foreach (var subtype in subtypes.Where(t => !t.IsAbstract && t.IsAssignableTo(attr.HandledFieldType))) {
                            if (!dict.TryGetValue(subtype, out entry) || attr.Priority < entry.priority) {
                                dict[subtype] = (attr.Priority, fact);
                            }
                        }
                    }
                }
            }
        }

        foreach (var (type, data) in dict) {
            csharpTypeHandlers.TryAdd(type, data.fact);
        }
    }

    public static void DefineInstantiator<T>(Func<UIContext, object> instantiator)
    {
        instantiators[typeof(T)] = instantiator;
    }

    public static void ResetGameTypes(GameIdentifier game)
    {
        setupGames.Remove(game);
    }

    public static void SetupTypesForGame(GameIdentifier game, Workspace env)
    {
        if (!setupGames.Add(game)) return;
        RszParser parser;
        try {
            parser = env.RszParser;
        } catch (Exception e) {
            Logger.Error(e, "Could not setup RSZ UI handlers");
            return;
        }

        var types = typeof(WindowHandlerFactory).Assembly.GetTypes();
        foreach (var type in types) {
            if (type.IsInterface) continue;

            if (type.GetCustomAttribute<RszContextActionAttribute>() != null) {
                foreach (var method in type.GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)) {
                    var actions = method.GetCustomAttributes<RszContextActionAttribute>();
                    foreach (var attr in actions) {
                        if (attr.Games.Length > 0 && !attr.Games.Contains(game.name)) continue;

                        var cls = parser.GetRSZClass(attr.Classname);
                        if (cls == null) {
                            Logger.Debug($"Class {attr.Classname} not found for game {game}");
                            continue;
                        }

                        if (method.ReturnType != typeof(bool) || method.GetParameters().Length != 1 || method.GetParameters()[0].ParameterType != typeof(UIContext)) {
                            Logger.Error($"Method {type.FullName}.{method.Name}() is not valid for {nameof(RszContextActionAttribute)}. Should be `bool {method.Name}(UIContext context)`.");
                            continue;
                        }

                        if (!classActions.TryGetValue(cls, out var list)) {
                            classActions[cls] = list = new();
                        }

                        list.Add((ctx) => (bool)method.Invoke(null, [ctx])!);
                    }
                }
            }

            if (type.GetCustomAttribute<RszClassHandlerAttribute>() != null) {
                if (!type.IsAssignableTo(typeof(IObjectUIHandler))) {
                    Logger.Error($"RszClassHandler annotated class must implement {nameof(IObjectUIHandler)} (type {type.FullName})");
                    continue;
                }

                foreach (var attr in type.GetCustomAttributes<RszClassHandlerAttribute>()) {
                    if (attr.Games.Length > 0 && !attr.Games.Contains(game.name)) continue;

                    var cls = env.RszParser.GetRSZClass(attr.Classname);
                    if (cls == null) {
                        Logger.Debug($"Class {attr.Classname} not found for game {game}");
                        continue;
                    }

                    classHandlers[cls] = () => (IObjectUIHandler)Activator.CreateInstance(type)!;
                }
            }

            if (type.GetCustomAttribute<CustomUIHandlerTypeAttribute>() != null) {
                if (!type.IsAssignableTo(typeof(IObjectUIHandler))) {
                    Logger.Error($"{nameof(CustomUIHandlerTypeAttribute)} annotated class must implement {nameof(IObjectUIHandler)} (type {type.FullName})");
                    continue;
                }

                foreach (var attr in type.GetCustomAttributes<CustomUIHandlerTypeAttribute>()) {
                    if (attr.SupportedGames?.Length > 0 && !attr.SupportedGames.Contains(game.name)) continue;

                    customHandlers[attr.Name] = () => (IObjectUIHandler)Activator.CreateInstance(type)!;
                }
            }

            if (type.IsAssignableTo(typeof(IDialogInputComponent))) {
                var attr = type.GetCustomAttribute<DialogInputExtensionAttribute>();
                if (attr != null) {
                    inputHandlers[attr.Name] = () => (IDialogInputComponent)Activator.CreateInstance(type)!;
                }
            }
        }
    }

    public static DynamicInputHandler? CreateNewEntityDynamicInputs(EntityConfig entity, JsonObject? initialData, UIContext rootContext)
    {
        if (!(entity.SourceConfig.BeforeCreate?.Count > 0)) {
            return null;
        }

        if (entity.BeforeCreate == null) {
            entity.BeforeCreate = new List<IObjectUIHandler>();
            foreach (var src in entity.SourceConfig.BeforeCreate) {
                var type = src.GetValueOrDefault("type") as string;
                var fieldName = src.GetValueOrDefault("field") as string;
                if (string.IsNullOrEmpty(type) || string.IsNullOrEmpty(fieldName)) {
                    Logger.Warn($"Missing type or field for beforeCreate item in entity type {entity}");
                    continue;
                }

                if (!inputHandlers.TryGetValue(type, out var hhf)) {
                    Logger.Warn($"Unknown input handler type {type} for beforeCreate item in entity type {entity}");
                    continue;
                }

                var field = string.IsNullOrEmpty(fieldName) ? null : entity.GetField(fieldName);
                var handler = (IDialogInputComponent)hhf.Invoke();
                handler.FieldName = fieldName;
                handler.Init(src, entity, field);
                entity.BeforeCreate.Add(handler);
            }
        }
        if (entity.BeforeCreate.Count == 0) return null;

        initialData ??= new JsonObject();
        var window = EditorWindow.CurrentWindow;
        var ctx = rootContext.GetChildByValue(initialData) ?? rootContext.AddChild($"New {entity.Name}", initialData);
        var inputHandler = new DynamicInputHandler(ctx, initialData);
        foreach (var bc in entity.BeforeCreate) {
            var inputExt = (IDialogInputComponent)bc;
            ctx.AddChild<JsonObject, JsonNode>(inputExt.FieldName.PrettyPrint(), initialData, inputExt,
                getter: data => data![inputExt.FieldName],
                setter: (data, v) => data[inputExt.FieldName] = v);
        }
        if (ctx.children.Count == 0) return null;
        return inputHandler;
    }

    public static void InitClassConfig(ContentWorkspace workspace, ClassConfig config)
    {
        var data = config.SourceConfig;
        var cls = config.Class;
        if (config.StringFormatter != null) {
            classFormatters[cls] = config.StringFormatter;
        }

        if (data.Fields == null) return;

        foreach (var (fieldName, fdata) in data.Fields) {
            var field = cls.GetField(fieldName);
            if (field == null) {
                Logger.Warn($"Unknown field {fieldName} for class {cls}");
                continue;
            }

            var handlerGetter = CreateCustomUIHandler(workspace, fdata, field);
            if (handlerGetter != null) {
                fieldOverrides[field] = handlerGetter;
            }
        }
    }

    private static Func<IObjectUIHandler, IObjectUIHandler>? CreateCustomUIHandler(ContentWorkspace workspace, ClassFieldConfig fdata, RszField field)
    {
        if (fdata.Switch?.Cases?.Count > 0 && fdata.Switch.Property != null) {
            var cases = new List<(IResourceCondition condition, Func<IObjectUIHandler, IObjectUIHandler>? handler)>();
            Func<UIContext, IObjectUIHandler> defaultHandlerFunc = context => CreateRSZFieldElementHandlerRaw(context, field);
            foreach (var (val, subdata) in fdata.Switch.Cases) {
                // note: don't inherit any base settings; this way the base settings work as a fallback for when no case matches
                var condition = new ContextParentFieldValueCondition(fdata.Switch.Property, val);
                var subhandler = CreateCustomUIHandler(workspace, subdata, field);
                cases.Add((condition, subhandler));
            }
            return h => new ConditionalDynamicUIHandler(cases, defaultHandlerFunc);
        }

        Func<IObjectUIHandler, IObjectUIHandler>? handler = null;
        if (!string.IsNullOrEmpty(fdata.Enum)) {
            var ecfg = workspace.Config.GetEntityConfig(fdata.Enum);
            if (ecfg == null) {
                // normal enum
                var enumHandler = TryCreateEnumHandlerForClassname(workspace, fdata.Enum, field.type);
                if (enumHandler == null) {
                    Logger.Warn($"Failed to create \"{fdata.Enum}\" enum handler for field {field}");
                } else {
                    handler = (next) => enumHandler;
                }
            } else {
                // entity picker
                handler = (next) => new EntityPicker(workspace, fdata.Enum, field.type);
            }
        }

        if (!string.IsNullOrEmpty(fdata.Label)) {
            var inner = handler;
            handler = (next) => new LabelOverrideHandler(fdata.Label, inner?.Invoke(next) ?? next);
        }

        if (fdata.ReadOnly) {
            var inner = handler;
            handler = (next) => new ReadOnlyWrapperHandler(inner?.Invoke(next) ?? next);
        }

        return handler;
    }

    public static T Instantiate<T>(UIContext context) => (T)Instantiate(context, typeof(T));
    public static object Instantiate(UIContext context, Type type)
    {
        if (instantiators.TryGetValue(type, out var func)) {
            return func.Invoke(context);
        }
        return type.IsArray ? Array.CreateInstance(type, 0) : Activator.CreateInstance(type)!;
    }

    public static IWindowHandler? CreateFileResourceHandler(ContentWorkspace env, FileHandle file, UIContext? openContext = null)
    {
        switch (file.Format.format) {
            case KnownFileFormats.UserData:
                return new UserDataFileEditor(env, file);
            case KnownFileFormats.Message:
                return new MsgFileEditor(env, file);
            case KnownFileFormats.UVSequence:
                return new UVSequenceFileEditor(env, file);
            case KnownFileFormats.UserVariables:
                return new UvarEditor(env, file);
            case KnownFileFormats.MeshMaterial:
                return new MdfEditor(env, file);
            case KnownFileFormats.Prefab:
                return new PrefabEditor(env, file);
            case KnownFileFormats.Scene:
                return new SceneEditor(env, file);
            case KnownFileFormats.Effect:
                return new ImguiHandling.Efx.EfxEditor(env, file);
            case KnownFileFormats.RequestSetCollider:
                return new ImguiHandling.Rcol.RcolEditor(env, file, openContext?.FindValueInParentValues<RcolEditMode>()?.Target as RequestSetColliderComponent);
            case KnownFileFormats.MotionList:
                return new MotlistEditor(env, file);
            case KnownFileFormats.Motion:
                return new MotFileEditor(env, file);
            case KnownFileFormats.MotionCameraList:
                return new MotionCamListEditor(env, file);
            case KnownFileFormats.Clip:
            case KnownFileFormats.Timeline:
            case KnownFileFormats.UserCurve:
                return new ClipFileEditor(env, file);
            case KnownFileFormats.CollisionDefinition:
                return new RawDataEditor<CdefFile>(env, file);
            case KnownFileFormats.DynamicsDefinition:
                return new RawDataEditor<DefFile>(env, file);
            case KnownFileFormats.CollisionFilter:
                return new CfilEditor(env, file);
            case KnownFileFormats.JointConstraints:
                return new JcnsEditor(env, file);
            case KnownFileFormats.CollisionMesh:
                return new McolEditor(env, file);
            case KnownFileFormats.Terrain:
                return new TerrainEditor(env, file);
            case KnownFileFormats.Mesh:
                if (file.Resource is MeshCollection meshcol) {
                    if (!env.ResourceManager.TryResolveGameFile(meshcol.Items[0].Mesh ?? "", out var mesh)) {
                        return null;
                    }
                    var viewer = new MeshViewer(env, mesh, meshcol);
                    return viewer;
                }
                return new MeshViewer(env, file);
            case KnownFileFormats.Ground:
                return new GroundEditor(file);
            case KnownFileFormats.GroundTextureList:
                return new GroundTextureEditor(file);
            case KnownFileFormats.GroundMaterialList:
                return new GroundMaterialEditor(file);
            case KnownFileFormats.GUI:
                return new GuiEditor(env, file);
            case KnownFileFormats.AIMap:
                return new AimapEditor(env, file);
            case KnownFileFormats.Fsm2:
            case KnownFileFormats.BehaviorTree:
                return new BhvtEditor(env, file);
            case KnownFileFormats.MotionFsm2:
                return new MotFsm2FileEditor(env, file);
            case KnownFileFormats.TimelineFsm2:
                return new TmlFsm2FileEditor(env, file);
            case KnownFileFormats.WwiseAudioRSZ:
                return new RawRSZFileEditor(env, file);
            case KnownFileFormats.JointMap:
                return new JmapFileEditor(env, file);
            case KnownFileFormats.EventList:
                return new WelEditor(env, file);
            case KnownFileFormats.MotionPack:
                return new MotpackEditor(env, file);
            case KnownFileFormats.Chain:
                return new ChainEditor(env, file, openContext?.FindValueInParentValues<ChainEditMode>()?.Target as Chain);
            case KnownFileFormats.Chain2:
                return new Chain2Editor(env, file, openContext?.FindValueInParentValues<ChainEditMode>()?.Target as Chain);
            case KnownFileFormats.CollisionShapePreset:
                return new ClspEditor(env, file, openContext?.FindValueInParentValues<ChainEditMode>()?.Target as Chain);
        }

        if (TextureViewer.IsSupportedFileExtension(file.Filepath)) {
            return new TextureViewer(env, file);
        }

        if (MeshViewer.IsSupportedFileExtension(file.Filepath)) {
            return new MeshViewer(env, file);
        }

        if (file.Resource is LuaScript) {
            return new LuaScriptEditor(env, file);
        }

        if (file.Resource is not DummyFileResource) {
            return new RawDataEditor(env, file);
        }

        if (file.Filepath.EndsWith(".json") || file.Filepath.EndsWith(".txt") || file.Filepath.EndsWith(".ini")) {
            return new TextViewer(file.Stream, $"File ({file.HandleType} {file.FileSource})\n{file.Filepath}", true);
        }

        if (file.Filepath.EndsWith(".cs")) {
            var textedit = AppConfig.Instance.ExternalTextEditor.Get();
            if (!string.IsNullOrEmpty(textedit)) {
                FileSystemUtils.OpenInExternalEditor(file.Filepath, textedit);
                return new ErrorModal(Lang.Errors.OpenedInExternalEditor_Title, Lang.Errors.OpenedInExternalEditor_Text);
            } else {
                return new TextViewer(file.Stream, $"File ({file.HandleType} {file.FileSource})\n{file.Filepath}", true);
            }
        }

        return null;
    }

    public static IObjectUIHandler CreateRSZFieldHandler(UIContext context, RszField field)
    {
        if (field.array) {
            var fieldConfig = context.GetWorkspace()?.Config.GetClassFieldConfig((context.parent?.GetRaw() as RszInstance)?.RszClass.name ?? "", field.name);
            if (fieldConfig != null && fieldConfig.AutoExpand) {
                return context.uiHandler = new ArrayRSZHandler(field) { AutoExpand = true };
            }
            return context.uiHandler = new ArrayRSZHandler(field);
        }
        return CreateRSZFieldElementHandler(context, field);
    }

    public static IObjectUIHandler CreateRSZFieldElementHandler(UIContext context, RszField field)
    {
        var handler = CreateRSZFieldElementHandlerRaw(context, field);
        if (fieldOverrides.TryGetValue(field, out var over)) {
            return context.uiHandler = over.Invoke(handler);
        }
        return context.uiHandler = handler;
    }

    #region Reflection-based handlers

    /// <summary>
    /// Setup the UI context children for all fields in the given type based on C# type reflection.
    /// This method will never attempt to use any predefined handlers for the direct given type, always uses reflection to get the base field set unless specified by caller.
    /// </summary>
    public static bool SetupObjectUIContext(UIContext context, Type? type, bool includePrivate = false, MemberInfo[]? members = null, Func<MemberInfo, int, int>? orderFunc = null)
    {
        var instance = context.GetRaw();
        var ws = context.GetWorkspace();
        var targetType = instance?.GetType() ?? type;
        if (targetType == null || instance == null) {
            context.uiHandler = new UnsupportedHandler(targetType);
            return false;
        }

        var reflectionOptions = BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly;
        if (includePrivate) reflectionOptions |= BindingFlags.NonPublic;
        var isValueType = targetType.IsValueType;

        if (members == null && !typeMembers.TryGetValue(targetType, out members)) {
            var list = new List<MemberInfo>();
            // manually build up the class hierarchy so we can enforce correct inherited field ordering (base class fields first)
            var typelist = new List<Type>() { targetType };
            while (typelist[0].BaseType != null) {
                typelist.Insert(0, typelist[0].BaseType!);
            }
            foreach (var field in typelist.SelectMany(t => t.GetFields(reflectionOptions))) {
                if (reflectionIgnoredTypes.Contains(field.FieldType) || ignoredFields.Contains((field.DeclaringType ?? targetType, field.Name))) continue;
                if (field.Name.EndsWith(">k__BackingField")) continue;
                if (field.FieldType.IsGenericType && field.FieldType.GetGenericTypeDefinition() == typeof(Span<>)) continue;

                list.Add(field);
            }

            foreach (var prop in typelist.SelectMany(t => t.GetProperties(reflectionOptions))) {
                if (prop.IsSpecialName ||
                    prop.GetMethod == null ||
                    prop.GetMethod.IsAbstract ||
                    prop.PropertyType.IsGenericType && prop.PropertyType.GetGenericTypeDefinition() == typeof(Span<>) ||
                    reflectionIgnoredTypes.Contains(prop.PropertyType) ||
                    ignoredProperties.Contains(prop.GetMethod.Name) ||
                    ignoredFields.Contains((prop.DeclaringType ?? targetType, prop.Name))
                ) {
                    continue;
                }

                list.Add(prop);
            }

            if (orderFunc != null) {
                var remove = list.Where((item, i) => orderFunc.Invoke(item, i) == -1).ToList();
                foreach (var rem in remove) list.Remove(rem);
                var indices = list.Select((a, i) => (a, i)).ToDictionary(ai => ai.a, ai => ai.i);
                list.Sort((a, b) => orderFunc.Invoke(a, indices[a]).CompareTo(orderFunc.Invoke(b, indices[b])));
            }

            typeMembers[targetType] = members = list.ToArray();
        }

        foreach (var field in members) {
            var ctx = context.AddChild(
                GetFieldLabel(field.Name),
                    instance,
                    getter: field switch {
                        FieldInfo fi => (c) => fi.GetValue(c.target),
                        PropertyInfo prop => (c) => prop.GetValue(c.target),
                        _ => throw new Exception()
                    },
                    setter: field switch {
                        FieldInfo fi => !isValueType ? (c, v) => fi.SetValue(c.target, v) : (c, v) => {
                            fi.SetValue(c.target, v);
                            c.parent?.Set(c.target);
                        },
                        PropertyInfo prop => prop.SetMethod == null ? null : (c, v) => prop.SetValue(c.target, v),
                        _ => throw new Exception()
                    }
                );

            ctx.uiHandler = CreateReflectionFieldHandler(context, field);
            if (field is PropertyInfo pp && pp.SetMethod == null && pp.PropertyType.IsValueType) {
                ctx.uiHandler = new ReadOnlyWrapperHandler(ctx.uiHandler);
            }
        }

        return true;
    }

    public static IObjectUIHandler CreateReflectionFieldHandler(UIContext context, MemberInfo field)
    {
        var fieldType = ((field as FieldInfo)?.FieldType) ?? (field as PropertyInfo)?.PropertyType;
        if (fieldType == null) return new UnsupportedHandler();
        if (fieldType.IsClass && fieldType != typeof(string)) {
            var target = context.GetRaw();
            var value = (field as FieldInfo)?.GetValue(target) ?? (field as PropertyInfo)?.GetValue(target);
            if (value != null) {
                return CreateUIHandler(value, value.GetType());
            } else {
                return fieldType.IsArray ? new ResizableArrayHandler(fieldType.GetElementType()!, fieldType) : new LazyPlainObjectHandler(fieldType);
            }
        }
        return CreateUIHandler(context.GetRaw(), fieldType);
    }

    public static void AddDefaultHandler(this UIContext context)
    {
        context.uiHandler = CreateUIHandler(context.GetRaw(), context.GetRaw()?.GetType());
    }

    public static void AddDefaultHandler<T>(this UIContext context)
    {
        context.uiHandler = CreateUIHandler(context.GetRaw(), typeof(T));
    }

    public static IObjectUIHandler CreateUIHandler<T>(object? value)
    {
        return CreateUIHandler(value, typeof(T));
    }

    public static IObjectUIHandler CreateUIHandler(object? value, Type? valueType)
    {
        valueType ??= value?.GetType();
        if (valueType == null) {
            return new UnsupportedHandler();
        }

        if (csharpTypeHandlers.TryGetValue(valueType, out var fac)) {
            return fac.Invoke();
        }

        if (valueType.IsArray) {
            return new ArrayHandler(valueType.GetElementType()!);
        }

        if (valueType.IsEnum) {
            if (valueType.GetCustomAttribute<FlagsAttribute>() != null) {
                return (IObjectUIHandler)Activator.CreateInstance(typeof(CsharpFlagsEnumFieldHandler<,>).MakeGenericType(valueType, valueType.GetEnumUnderlyingType()))!;
            } else {
                return new CsharpEnumHandler(valueType);
            }
        }

        if (valueType.IsGenericType && genericListTypes.Contains(valueType.GetGenericTypeDefinition())) {
            return new ListHandler(valueType.GetGenericArguments()[0]) { CanCreateRemoveElements = true };
        }

        if (valueType.IsClass) {
            return new LazyPlainObjectHandler(valueType);
        }
        if (valueType.IsValueType) {
            return new LazyPlainObjectHandler(valueType);
        }
        if (valueType.IsAbstract) {
            if (value != null && value.GetType() != valueType) {
                return CreateUIHandler(value, value.GetType());
            }
        }

        return new UnsupportedHandler(valueType);
    }

    public static void SetupArrayElementHandler(UIContext context, Type elementType)
    {
        if (csharpTypeHandlers.TryGetValue(elementType, out var fac)) {
            context.uiHandler = fac.Invoke();
            return;
        }

        if (elementType.IsArray) {
            context.uiHandler = new UnsupportedHandler(elementType.MakeArrayType());
            return;
        }

        if (elementType.IsEnum) {
            if (elementType.GetCustomAttribute<FlagsAttribute>() != null) {
                context.uiHandler = (IObjectUIHandler)Activator.CreateInstance(typeof(CsharpFlagsEnumFieldHandler<,>).MakeGenericType(elementType, elementType.GetEnumUnderlyingType()))!;
            } else {
                context.uiHandler = new CsharpEnumHandler(elementType);
            }
            return;
        }

        if (elementType.IsClass || elementType.IsValueType) {
            context.uiHandler = new LazyPlainObjectHandler(elementType);
            // WindowHandlerFactory.SetupObjectUIContext(context, elementType);
            return;
        }

        context.uiHandler = new UnsupportedHandler(elementType);
    }
    #endregion

    #region RSZ based handlers
    private static IObjectUIHandler? TryCreateEnumHandlerForClassname(ContentWorkspace? workspace, string fieldClassname, RszFieldType fallbackType)
    {
        if (!string.IsNullOrEmpty(fieldClassname) && workspace != null && !NonEnumIntegerTypes.Contains(fieldClassname)) {
            var enumdesc = workspace.Env.TypeCache.GetEnumDescriptor(fieldClassname, fallbackType);
            var expectedBackingType = RszInstance.RszFieldTypeToCSharpType(fallbackType);
            Type? convertType = null;
            if (expectedBackingType != enumdesc.BackingType) {
                convertType = expectedBackingType;
            }
            if (enumdesc.IsFlags) {
                return new FlagsEnumFieldHandler(enumdesc);
            } else {
                return new RszEnumFieldHandler(enumdesc) { BackingConvertType = convertType };
            }
        }
        return null;
    }

    private static IObjectUIHandler CreateRSZFieldElementHandlerRaw(UIContext context, RszField field)
    {
        static IObjectUIHandler? TryCreateEnumHandler(ContentWorkspace? workspace, RszField field)
        {
            var fieldClassname = field.array ? RszInstance.GetElementType(field.original_type) : field.original_type;
            return TryCreateEnumHandlerForClassname(workspace, fieldClassname, field.type);
        }

        var ws = context.GetWorkspace();
        if (ws != null) {
            if (context.parent?.target is RszInstance parent) {
                var fieldConfig = ws.Config.GetClassFieldConfig(parent.RszClass.name, field.name);
                if (fieldConfig != null) {
                    if (fieldConfig.Handler != null && customHandlers.TryGetValue(fieldConfig.Handler, out var customhandler)) {
                        return customhandler.Invoke();
                    } else if (fieldConfig.Enum != null) {
                        var enumHandler = TryCreateEnumHandlerForClassname(ws, fieldConfig.Enum, field.type);
                        if (enumHandler != null) return enumHandler;
                    }
                }
            }
        }

        var originalClass = string.IsNullOrEmpty(field.original_type) ? null : ws?.Env.RszParser.GetRSZClass(field.original_type);
        if (originalClass != null && classHandlers.TryGetValue(originalClass, out var handlerFunc)) {
            return handlerFunc.Invoke();
        }

        static IObjectUIHandler CreateObjectHandler(RszField field, ContentWorkspace? workspace)
        {
            if (string.IsNullOrEmpty(field.original_type) || workspace == null) return new NestedRszInstanceHandler();
            var subtypes = workspace.Env.TypeCache.GetSubclasses(field.original_type);
            if (subtypes.Count == 0 || subtypes.Count == 1 && subtypes[0] == field.original_type) return new NestedRszInstanceHandler();

            return new NestedRszUIHandlerStringSuffixed(new RszClassnamePickerHandler(field.original_type));
        }

        return field.type switch {
            RszFieldType.Object => CreateObjectHandler(field, ws),
            RszFieldType.Struct => new NestedRszInstanceHandler(),
            RszFieldType.String => StringFieldHandler.Instance,
            RszFieldType.RuntimeType => StringFieldHandler.Instance, // TODO proper RuntimeType editor (use il2cpp data)
            RszFieldType.Resource => new ResourcePathPicker(ws, field),

            RszFieldType.UserData => new UserDataReferenceHandler(field.original_type),

            RszFieldType.S8  => TryCreateEnumHandler(ws, field) ?? new NumericFieldHandler<sbyte>(ImGuiDataType.S8),
            RszFieldType.S16 => TryCreateEnumHandler(ws, field) ?? new NumericFieldHandler<short>(ImGuiDataType.S16),
            RszFieldType.S32 => TryCreateEnumHandler(ws, field) ?? new NumericFieldHandler<int>(ImGuiDataType.S32),
            RszFieldType.S64 => TryCreateEnumHandler(ws, field) ?? new NumericFieldHandler<long>(ImGuiDataType.S64),
            RszFieldType.U8 or RszFieldType.UByte
                             => TryCreateEnumHandler(ws, field) ?? new NumericFieldHandler<byte>(ImGuiDataType.U8),
            RszFieldType.U16 => TryCreateEnumHandler(ws, field) ?? new NumericFieldHandler<ushort>(ImGuiDataType.U16),
            RszFieldType.U32 => TryCreateEnumHandler(ws, field) ?? new NumericFieldHandler<uint>(ImGuiDataType.U32),
            RszFieldType.U64 => TryCreateEnumHandler(ws, field) ?? new NumericFieldHandler<ulong>(ImGuiDataType.U64),
            RszFieldType.F32 => new NumericFieldHandler<float>(ImGuiDataType.Float),
            RszFieldType.F64 => new NumericFieldHandler<double>(ImGuiDataType.Double),
            RszFieldType.Bool => BoolFieldHandler.Instance,

            RszFieldType.Vec2 or ReeLib.RszFieldType.Float2 or RszFieldType.Point => Vector2FieldHandler.Instance,
            RszFieldType.Vec3 or RszFieldType.Float3 => Vector3FieldHandler.Instance,
            RszFieldType.Vec4 or RszFieldType.Float4 => Vector4FieldHandler.Instance,
            RszFieldType.Quaternion => QuaternionFieldHandler.Instance,
            RszFieldType.Position => PositionFieldHandler.Instance,
            RszFieldType.Range => RangeFieldHandler.Instance,
            RszFieldType.RangeI => IntRangeFieldHandler.Instance,
            RszFieldType.Size => SizeFieldHandler.Instance,
            RszFieldType.Color => ColorFieldHandler.Instance,
            RszFieldType.Rect => RectFieldHandler.Instance,

            // RszFieldType.Rect3D => variant.As<Rect3D>().ToRsz(),
            // RszFieldType.Mat3 => new ColorFieldHandler(),
            // RszFieldType.Mat4 => new ColorFieldHandler(),

            RszFieldType.Uint2 => Uint2FieldHandler.Instance,
            RszFieldType.Uint3 => Uint3FieldHandler.Instance,
            RszFieldType.Uint4 => Uint4FieldHandler.Instance,
            RszFieldType.Int2 => Int2FieldHandler.Instance,
            RszFieldType.Int3 => Int3FieldHandler.Instance,
            RszFieldType.Int4 => Int4FieldHandler.Instance,

            RszFieldType.Guid => GuidFieldHandler.Instance,

            // RszFieldType.OBB => variant.As<OrientedBoundingBox>().ToRsz(),
            // RszFieldType.AABB => (ReeLib.via.AABB)variant.AsAabb().ToRsz(),
            // RszFieldType.Sphere => variant.AsVector4().ToSphere(),
            // RszFieldType.Capsule => variant.As<Capsule>().ToRsz(),
            // RszFieldType.Area => variant.As<Area>().ToRsz(),
            // RszFieldType.TaperedCapsule => variant.As<TaperedCapsule>().ToRsz(),
            // RszFieldType.Cone => variant.As<Cone>().ToRsz(),
            // RszFieldType.Line => variant.As<Line>().ToRsz(),
            // RszFieldType.LineSegment => variant.As<LineSegment>().ToRsz(),
            // RszFieldType.Plane => variant.As<Plane>().ToRsz(),
            // RszFieldType.PlaneXZ => new ReeLib.via.PlaneXZ { dist = variant.AsSingle() },
            // RszFieldType.Ray => variant.As<Ray>().ToRsz(),
            // RszFieldType.RayY => variant.As<RayY>().ToRsz(),
            // RszFieldType.Segment => variant.As<Segment>().ToRsz(),
            // RszFieldType.Triangle => variant.As<Triangle>().ToRsz(),
            // RszFieldType.Cylinder => variant.As<Cylinder>().ToRsz(),
            // RszFieldType.Ellipsoid => variant.As<Ellipsoid>().ToRsz(),
            // RszFieldType.Torus => variant.As<Torus>().ToRsz(),
            // RszFieldType.Frustum => variant.As<Frustum>().ToRsz(),
            // RszFieldType.KeyFrame => variant.As<KeyFrame>().ToRsz(),
            // RszFieldType.Sfix => new ReeLib.via.sfix() { v = variant.AsInt32() },
            // RszFieldType.Sfix2 => variant.AsVector2I().ToSfix(),
            // RszFieldType.Sfix3 => variant.AsVector3I().ToSfix(),
            // RszFieldType.Sfix4 => variant.AsVector4I().ToSfix(),

            RszFieldType.Data => new ByteArrayHandler(),

            _ => RszInstance.RszFieldTypeToCSharpType(field.type) is Type otherType
                ? csharpTypeHandlers.GetValueOrDefault(otherType)?.Invoke() ?? new LazyPlainObjectHandler(otherType)
                : new UnsupportedHandler(field)
        };
    }

    public static void SetupRSZInstanceHandler(UIContext context)
    {
        var instance = context.Get<RszInstance>();
        if (instance == null) {
            context.uiHandler ??= RszInstanceHandler.Instance;
            return;
        }

        var ws = context.GetWorkspace();
        // var config = ws?.Config.Get(instance.RszClass.name);
        if (classFormatters.TryGetValue(instance.RszClass, out var fmt)) {
            context.annotation = new FormattedObjectString(fmt, instance);
        }
        if (classHandlers.TryGetValue(instance.RszClass, out var handlerFact)) {
            context.uiHandler = handlerFact.Invoke();
            // note: we  _might_ at some point want to not automatically include rsz children
            // for now, I think we can always include all
        } else if (context.uiHandler == null) {
            if (ws?.Env.TypeCache.IsComponent(instance.RszClass.name) == true) {
                context.uiHandler = new ComponentDataHandler(instance.RszClass.name);
            } else {
                context.uiHandler = RszInstanceHandler.Instance;
            }
        }

        if (context.uiHandler is NestedRszInstanceHandler lazy) {
            var ccfg = ws?.Config.GetClassConfig(instance.RszClass.name);
            if (ccfg?.ForceAutoExpand != null) {
                lazy.ForceAutoExpand = ccfg.ForceAutoExpand.Value;
            }
        }
        AddRszInstanceFieldChildren(instance, context, 0);
    }

    public static void AddRszInstanceFieldChildren(UIContext context, int startIndex = 0)
    {
        var instance = context.Get<RszInstance>();
        AddRszInstanceFieldChildren(instance, context, startIndex);
    }

    private static void AddRszInstanceFieldChildren(RszInstance instance, UIContext context, int startIndex = 0)
    {
        for (int i = startIndex; i < instance.RszClass.fields.Length; i++) {
            var field = instance.RszClass.fields[i];
            var fieldCtx = CreateRSZFieldContext(instance, i, field, context);
            context.children.Add(fieldCtx);
            CreateRSZFieldHandler(fieldCtx, field);
        }
    }

    public static UIContext CreateRSZFieldContext(RszInstance parent, string fieldName, UIContext parentContext)
    {
        var fieldIndex = parent.RszClass.IndexOfField(fieldName);
        var field = parent.RszClass.fields[fieldIndex];
        return CreateRSZFieldContext(parent, fieldIndex, field, parentContext);
    }

    public static UIContext CreateRSZFieldContext(RszInstance parent, int fieldIndex, RszField field, UIContext parentContext)
    {
        return new UIContext(
            GetFieldLabel(field.name),
            parent,
            parentContext.root,
            (ctx) => ((RszInstance)ctx.target!).Values[fieldIndex],
            !field.array ? (ctx, v) => ((RszInstance)ctx.target!).Values[fieldIndex] = v! : (ctx, v) => {
                ((RszInstance)ctx.target!).Values[fieldIndex] = v!;
                // array fields are likely to have semi-cached element handlers, ensure they get reset
                ctx.ClearChildren();
            },
            new UIOptions()
        ) {
            parent = parentContext
        };
    }

    public static bool ShowCustomActions(UIContext context)
    {
        static bool Invoke(List<Func<UIContext, bool>> actions, UIContext context)
        {
            var end = false;
            foreach (var act in actions) {
                end = act.Invoke(context) || end;
            }
            return end;
        }

        if (context.TryCast<RszInstance>(out var instance)) {
            // single instance
            if (classActions.TryGetValue(instance.RszClass, out var actions)) {
                return Invoke(actions, context);
            }
        } else if (context.TryCast<List<object>>(out var list)) {
            // multi instance or arbitrary value array
            var ws = context.GetWorkspace();
            if (ws == null) return false;

            if (context.parent?.TryCast<RszInstance>(out var parent) == true) {
                var fieldIndex = Array.IndexOf(parent.Values, list);
                if (fieldIndex == -1) {
                    Logger.Debug("Invalid rsz array parent for custom actions");
                    return false;
                }

                if (classActions.TryGetValue(ws.Env.RszParser.GetRSZClass(parent.Fields[fieldIndex].original_type)!, out var actions)) {
                    return Invoke(actions, context);
                }
            } else if (list.FirstOrDefault() is RszInstance first) {
                if (classActions.TryGetValue(first.RszClass, out var actions)) {
                    return Invoke(actions, context);
                }
            }
        }

        return false;
    }
    #endregion

    public static UIContext CreateEntityHandler(UIContext context)
    {
        var entity = context.Get<ResourceEntity>();
        if (context.uiHandler is not EntityHandler) {
            context.uiHandler = new EntityHandler();
        }
        var workspace = context.GetWorkspace()!;
        foreach (var field in entity.Config.DisplayFieldsOrder) {
            if (field.Condition?.IsEnabled(entity) == false) {
                continue;
            }

            var label = !string.IsNullOrEmpty(field.label) ? field.label : $"##{field.name}";
            var child = context.AddChild(label, entity,
                getter: (ctx) => ((ResourceEntity)ctx.target!).Get(field.name),
                setter: (ctx, val) => workspace.ResourceManager.UpdateEntityField((ResourceEntity)ctx.target!, field.name, val as IContentResource));
            SetupEntityResourceContent(child, field);
        }
        return context;
    }

    public static void SetupEntityResourceContent(UIContext context, EntityField entityField, ResourceConfig? subtype = null)
    {
        var resource = context.Get<IContentResource?>();
        var entity = context.GetOwnerEntity();
        var resourceId = entity?.GetFieldId(entityField.name) ?? -1;
        if (resourceId == -1) {
            resourceId = (resource as IAddressableContentResource)?.ID ?? -1;
        }
        if (subtype != null && !entityField.Config.ContainsSubResource(subtype)) {
            Logger.Warn($"Potentially wrong sub resource given for entity {entity} field {entityField}");
        }

        context.EntityParams = new EntityParams() {
            EntityField = entityField.name,
            ResourceType = subtype?.Type ?? entityField.ResourceType ?? entityField.Config.Type,
            ResourceId = resourceId,
            Entity = entity
        };

        if (resource == null) {
            return;
        }

        if (!string.IsNullOrEmpty(entityField.config.displayType)) {
            if (customHandlers.TryGetValue(entityField.config.displayType, out var handleFunc)) {
                context.uiHandler = handleFunc.Invoke();
                return;
            } else {
                Logger.Warn($"Unknown UI Handler type {entityField.config.displayType} for field {entityField}");
            }
        }

        context.uiHandler = CreateUIHandler(resource, resource.GetType());
    }

    public static string GetString(this RszInstance instance)
    {
        if (classFormatters.TryGetValue(instance.RszClass, out var fmt)) return fmt.GetString(instance);
#if DEBUG
        return instance.Name;
#else
        return instance.RszClass.name;
#endif
    }

    public static StringFormatter? GetStringFormatter(RszInstance instance)
    {
        return classFormatters.GetValueOrDefault(instance.RszClass);
    }

    public static UIContext CreateListElementContext(UIContext parent, int index)
    {
        return new UIContext(index.ToString(), parent.GetRaw()!, parent.root, (ctx) => ((IList)ctx.target!)[index], (ctx, v) => ((IList)ctx.target!)[index] = v, new UIOptions()) {
            parent = parent,
        };
    }

    public static string GetFieldLabel(string name)
    {
        if (!showPrettyLabels) return name;

        if (prettyLabels.TryGetValue(name, out var label)) {
            return label;
        }

        return prettyLabels[name] = FixedString.GetTranslation(name.PrettyPrint());
    }
}
