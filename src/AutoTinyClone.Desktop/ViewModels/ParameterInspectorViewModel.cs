using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;

using AutoTinyClone.Components;

namespace AutoTinyClone.Desktop.ViewModels;

public sealed class ParameterInspectorViewModel : ObservableObject
{
    private string _selectedComponentName = "加载订单";

    public ParameterInspectorViewModel()
    {
        LoadSampleFlow();
    }

    public ObservableCollection<ParameterFieldViewModel> Fields { get; } = [];

    public event EventHandler? ParametersChanged;

    public string SelectedComponentName
    {
        get => _selectedComponentName;
        set => SetProperty(ref _selectedComponentName, value);
    }

    public ParameterFieldViewModel CreateNumberField(string name, string draftValue)
    {
        return new ParameterFieldViewModel(name, ParameterFieldKind.Number, draftValue, isSecret: false, reference: null);
    }

    public ParameterFieldViewModel CreateSecretReferenceField(string name, string reference)
    {
        return new ParameterFieldViewModel(name, ParameterFieldKind.SecretReference, reference, isSecret: true, reference: reference);
    }

    public ParameterFieldViewModel CreateTextField(string name, string draftValue)
    {
        return new ParameterFieldViewModel(name, ParameterFieldKind.Text, draftValue, isSecret: false, reference: null);
    }

    public IReadOnlyDictionary<string, string> CreateSnapshot()
    {
        return Fields.ToDictionary(field => field.Name, field => field.DisplayValue, StringComparer.Ordinal);
    }

    public IReadOnlyDictionary<string, JsonElement> CreateJsonSnapshot()
    {
        return Fields.ToDictionary(
            field => field.Name,
            CreateJsonValue,
            StringComparer.Ordinal);
    }

    public string CreateParameterSummary()
    {
        return string.Join(", ", Fields.Select(field => $"{field.DisplayName}={field.DisplayValue}"));
    }

    public void LoadNewFlowDefaults()
    {
        LoadParameters(
            "手动作业",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["retryDelaySeconds"] = "1",
                ["maxAttempts"] = "1",
                ["downloadFolder"] = "%USERPROFILE%\\Documents\\AutoTiny",
                ["apiToken"] = "secrets://project/api-token"
            });
    }

    public void LoadSampleFlow()
    {
        LoadParameters(
            "加载订单",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["retryDelaySeconds"] = "1.5",
                ["maxAttempts"] = "3",
                ["downloadFolder"] = "%USERPROFILE%\\Downloads\\AutoTiny",
                ["apiToken"] = "secrets://project/api-token"
            });
    }

    public void LoadParameters(string componentName, IReadOnlyDictionary<string, string> parameters)
    {
        LoadParameters(componentName, parameters, componentId: null);
    }

    public void LoadParameters(string componentName, IReadOnlyDictionary<string, string> parameters, string? componentId)
    {
        SelectedComponentName = componentName;
        Fields.Clear();
        ComponentSchema? schema = ResolveSchema(componentId);

        foreach ((string name, string value) in parameters)
        {
            AddField(CreateField(name, value, TryGetSchemaParameter(schema, name)));
        }

        if (parameters.Count == 0 && schema is not null)
        {
            foreach ((string name, ComponentParameter parameter) in schema.Parameters)
            {
                AddField(CreateField(name, DefaultValue(name, parameter), parameter));
            }
        }
    }

    public void LoadActionParameters(string componentName, IReadOnlyDictionary<string, JsonElement> parameters)
    {
        LoadActionParameters(componentName, componentId: null, parameters);
    }

    public void LoadActionParameters(string componentName, string? componentId, IReadOnlyDictionary<string, JsonElement> parameters)
    {
        SelectedComponentName = componentName;
        Fields.Clear();
        ComponentSchema? schema = ResolveSchema(componentId);

        foreach ((string name, JsonElement value) in parameters)
        {
            AddField(CreateField(name, value, TryGetSchemaParameter(schema, name)));
        }
    }

    private void AddField(ParameterFieldViewModel field)
    {
        field.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(ParameterFieldViewModel.DraftValue)
                or nameof(ParameterFieldViewModel.DisplayValue))
            {
                ParametersChanged?.Invoke(this, EventArgs.Empty);
            }
        };

        Fields.Add(field);
    }

    private ParameterFieldViewModel CreateField(string name, string value, ComponentParameter? parameter)
    {
        if (value.StartsWith("secrets://", StringComparison.OrdinalIgnoreCase))
        {
            return CreateSecretReferenceField(name, value);
        }

        ParameterFieldKind kind = ResolveKind(name, value, parameter);
        return new ParameterFieldViewModel(
            name,
            kind,
            value,
            isSecret: false,
            reference: null,
            description: parameter?.Description,
            isRequired: parameter?.Required == true,
            options: CreateOptions(name, parameter));
    }

    private ParameterFieldViewModel CreateField(string name, JsonElement value, ComponentParameter? parameter)
    {
        return value.ValueKind switch
        {
            JsonValueKind.Number => CreateField(name, value.GetRawText(), parameter),
            JsonValueKind.String => CreateField(name, value.GetString() ?? string.Empty, parameter),
            JsonValueKind.True => CreateField(name, "true", parameter ?? new ComponentParameter("boolean")),
            JsonValueKind.False => CreateField(name, "false", parameter ?? new ComponentParameter("boolean")),
            _ => CreateField(name, value.GetRawText(), parameter ?? new ComponentParameter("object", ControlKind: "json"))
        };
    }

    private static JsonElement CreateJsonValue(ParameterFieldViewModel field)
    {
        if (field.Kind is ParameterFieldKind.Number or ParameterFieldKind.Slider
            && decimal.TryParse(field.DisplayValue, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal number))
        {
            return JsonSerializer.SerializeToElement(number);
        }

        if (field.Kind is ParameterFieldKind.Boolean
            && bool.TryParse(field.DisplayValue, out bool boolValue))
        {
            return JsonSerializer.SerializeToElement(boolValue);
        }

        if (field.Kind is ParameterFieldKind.Json)
        {
            try
            {
                using JsonDocument document = JsonDocument.Parse(field.DisplayValue);
                return JsonSerializer.SerializeToElement(document.RootElement);
            }
            catch (JsonException)
            {
                return JsonSerializer.SerializeToElement(field.DisplayValue);
            }
        }

        return JsonSerializer.SerializeToElement(field.DisplayValue);
    }

    private static ComponentSchema? ResolveSchema(string? componentId)
    {
        if (string.IsNullOrWhiteSpace(componentId))
        {
            return null;
        }

        try
        {
            return BuiltInComponentRegistry.Default.Resolve(componentId).Definition.Schema;
        }
        catch (Exception exception) when (exception is ArgumentException or UnknownComponentException or AmbiguousComponentAliasException)
        {
            return null;
        }
    }

    private static ComponentParameter? TryGetSchemaParameter(ComponentSchema? schema, string name)
    {
        return schema?.Parameters.TryGetValue(name, out ComponentParameter? parameter) == true
            ? parameter
            : null;
    }

    private static ParameterFieldKind ResolveKind(string name, string value, ComponentParameter? parameter)
    {
        string control = parameter?.ControlKind?.Trim().ToLowerInvariant() ?? string.Empty;
        return control switch
        {
            "window" => ParameterFieldKind.Window,
            "select" => ParameterFieldKind.Select,
            "file" => ParameterFieldKind.File,
            "folder" => ParameterFieldKind.Folder,
            "color" => ParameterFieldKind.Color,
            "json" => ParameterFieldKind.Json,
            "multiline" => ParameterFieldKind.Multiline,
            "slider" => ParameterFieldKind.Slider,
            "number" => ParameterFieldKind.Number,
            "variable" => ParameterFieldKind.Variable,
            _ => ResolveKindFromTypeAndName(name, value, parameter)
        };
    }

    private static ParameterFieldKind ResolveKindFromTypeAndName(string name, string value, ComponentParameter? parameter)
    {
        string type = parameter?.Type?.Trim().ToLowerInvariant() ?? string.Empty;
        if (type is "integer" or "number")
        {
            return ParameterFieldKind.Number;
        }

        if (type is "boolean")
        {
            return ParameterFieldKind.Boolean;
        }

        if (type is "object" or "array" or "any")
        {
            return ParameterFieldKind.Json;
        }

        if (name.Contains("color", StringComparison.OrdinalIgnoreCase) || value.StartsWith('#'))
        {
            return ParameterFieldKind.Color;
        }

        if (name.Contains("folder", StringComparison.OrdinalIgnoreCase) || name.Contains("directory", StringComparison.OrdinalIgnoreCase))
        {
            return ParameterFieldKind.Folder;
        }

        if (name.Contains("file", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith("Path", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith("Ref", StringComparison.OrdinalIgnoreCase))
        {
            return ParameterFieldKind.File;
        }

        return decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out _)
            ? ParameterFieldKind.Number
            : ParameterFieldKind.Text;
    }

    private static IReadOnlyList<string> CreateOptions(string name, ComponentParameter? parameter)
    {
        if (!string.Equals(parameter?.ControlKind, "select", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        return name switch
        {
            "display" => ["dx", "dx2", "gdi", "gdi2", "normal", "opengl"],
            "mouse" => ["dx", "dx2", "windows", "normal"],
            "keyboard" => ["dx", "windows", "normal"],
            "method" => ["GET", "POST", "PUT", "PATCH", "DELETE"],
            "browser" => ["Chrome", "Edge", "Firefox"],
            "mode" => ["0", "1", "2"],
            _ => []
        };
    }

    private static string DefaultValue(string name, ComponentParameter parameter)
    {
        return parameter.ControlKind switch
        {
            "json" => "{}",
            "select" when CreateOptions(name, parameter).Count > 0 => CreateOptions(name, parameter)[0],
            "color" => "#FFFFFF",
            "file" => "assets/template.png",
            "folder" => "%USERPROFILE%\\Documents\\AutoTiny",
            "window" => "0",
            _ => parameter.Type.ToLowerInvariant() switch
            {
                "integer" or "number" => "0",
                "boolean" => "false",
                "array" => "[]",
                "object" or "any" => "{}",
                _ => string.Empty
            }
        };
    }
}

public sealed class ParameterFieldViewModel : ObservableObject
{
    private string _draftValue;

    public ParameterFieldViewModel(
        string name,
        ParameterFieldKind kind,
        string draftValue,
        bool isSecret,
        string? reference,
        string? description = null,
        bool isRequired = false,
        IReadOnlyList<string>? options = null)
    {
        Name = name;
        Kind = kind;
        _draftValue = draftValue;
        IsSecret = isSecret;
        Reference = reference;
        Description = description ?? string.Empty;
        IsRequired = isRequired;
        Options = options ?? [];
    }

    public string Name { get; }

    public string DisplayName => Name switch
    {
        "retryDelaySeconds" => "重试延迟（秒）",
        "maxAttempts" => "最大尝试次数",
        "downloadFolder" => "下载目录",
        "apiToken" => "密钥引用",
        "message" => "消息内容",
        "folder" => "归档目录",
        "targetRef" => "目标引用",
        "roi" => "识别区域",
        "imageRef" => "图片素材",
        "threshold" => "匹配阈值",
        "color" => "目标颜色",
        "hwnd" => "窗口句柄",
        "display" => "后台图色模式",
        "mouse" => "后台鼠标模式",
        "keyboard" => "后台键盘模式",
        "mode" => "绑定模式",
        "x" => "X 坐标",
        "y" => "Y 坐标",
        "x1" => "左上角 X",
        "y1" => "左上角 Y",
        "x2" => "右下角 X",
        "y2" => "右下角 Y",
        "picName" => "图片模板",
        "similarity" => "相似度",
        "sim" => "相似度",
        "argsJson" => "JSON 参数",
        "output" => "输出变量",
        _ => Name
    };

    public ParameterFieldKind Kind { get; }

    public string KindDisplayName => Kind switch
    {
        ParameterFieldKind.Number => "数字",
        ParameterFieldKind.SecretReference => "密钥引用",
        ParameterFieldKind.Boolean => "开关",
        ParameterFieldKind.Select => "下拉",
        ParameterFieldKind.File => "文件",
        ParameterFieldKind.Folder => "文件夹",
        ParameterFieldKind.Color => "颜色",
        ParameterFieldKind.Window => "窗口",
        ParameterFieldKind.Json => "JSON",
        ParameterFieldKind.Multiline => "多行文本",
        ParameterFieldKind.Slider => "滑块",
        ParameterFieldKind.Variable => "变量",
        _ => "文本"
    };

    public string Description { get; }

    public bool IsRequired { get; }

    public IReadOnlyList<string> Options { get; }

    public bool IsSecret { get; }

    public bool IsEditable => !IsSecret;

    public bool IsReadOnly => IsSecret;

    public string? Reference { get; }

    public bool UsesSingleLineText => Kind is ParameterFieldKind.Text
        or ParameterFieldKind.Number
        or ParameterFieldKind.SecretReference
        or ParameterFieldKind.File
        or ParameterFieldKind.Folder
        or ParameterFieldKind.Color
        or ParameterFieldKind.Window
        or ParameterFieldKind.Slider
        or ParameterFieldKind.Variable;

    public bool UsesBoolean => Kind is ParameterFieldKind.Boolean;

    public bool UsesSelect => Kind is ParameterFieldKind.Select;

    public bool UsesMultilineEditor => Kind is ParameterFieldKind.Multiline or ParameterFieldKind.Json;

    public bool UsesPickerButton => Kind is ParameterFieldKind.File
        or ParameterFieldKind.Folder
        or ParameterFieldKind.Color
        or ParameterFieldKind.Window;

    public string PickerButtonText => Kind switch
    {
        ParameterFieldKind.File => "选择文件",
        ParameterFieldKind.Folder => "选择目录",
        ParameterFieldKind.Color => "取色",
        ParameterFieldKind.Window => "选择窗口",
        _ => "选择"
    };

    public string DraftValue
    {
        get => IsSecret ? Reference ?? string.Empty : _draftValue;
        set
        {
            if (IsSecret)
            {
                return;
            }

            if (SetProperty(ref _draftValue, value))
            {
                OnPropertyChanged(nameof(DisplayValue));
                OnPropertyChanged(nameof(BooleanValue));
                OnPropertyChanged(nameof(HasCommittedNumber));
            }
        }
    }

    public string DisplayValue => IsSecret ? Reference ?? string.Empty : DraftValue;

    public bool BooleanValue
    {
        get => bool.TryParse(DisplayValue, out bool value) && value;
        set => DraftValue = value ? "true" : "false";
    }

    public bool HasCommittedNumber
    {
        get
        {
            if (Kind is not ParameterFieldKind.Number and not ParameterFieldKind.Slider)
            {
                return false;
            }

            string draft = DraftValue;
            if (draft.Length == 0 || draft is "-" or "+" || draft.EndsWith(".", StringComparison.Ordinal))
            {
                return false;
            }

            return decimal.TryParse(draft, NumberStyles.Number, CultureInfo.InvariantCulture, out _);
        }
    }
}

public enum ParameterFieldKind
{
    Text,
    Number,
    SecretReference,
    Boolean,
    Select,
    File,
    Folder,
    Color,
    Window,
    Json,
    Multiline,
    Slider,
    Variable
}