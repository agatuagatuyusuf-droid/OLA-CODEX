using System.IO;

using AutoTinyClone.Core;

using Microsoft.Win32;

namespace AutoTinyClone.Desktop.ViewModels;

public interface IDesktopProjectFileStore
{
    DesktopProjectDocument Load(string filePath);

    void Save(string filePath, AutoflowPackage package);
}

public sealed record DesktopProjectDocument(string FilePath, AutoflowPackage Package);

public sealed class DesktopProjectFileStore : IDesktopProjectFileStore
{
    public DesktopProjectDocument Load(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        string json = File.ReadAllText(filePath);
        return new DesktopProjectDocument(filePath, PackageJsonSerializer.Deserialize(json));
    }

    public void Save(string filePath, AutoflowPackage package)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(package);

        string? directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(filePath, PackageJsonSerializer.Serialize(package));
    }
}

public interface IDesktopFileDialogService
{
    string? PickOpenProjectFile();

    string? PickSaveProjectFile(string projectName, string? currentFilePath);
}

public sealed class WpfDesktopFileDialogService : IDesktopFileDialogService
{
    private const string AutoflowFilter = "AutoTiny 流程文件 (*.autoflow.json)|*.autoflow.json|JSON 文件 (*.json)|*.json|所有文件 (*.*)|*.*";
    private const string AcceptanceOpenPathEnvironmentVariable = "AUTOTINYCLONE_ACCEPTANCE_OPEN_PATH";
    private const string AcceptanceSavePathEnvironmentVariable = "AUTOTINYCLONE_ACCEPTANCE_SAVE_PATH";

    public string? PickOpenProjectFile()
    {
        string? acceptancePath = Environment.GetEnvironmentVariable(AcceptanceOpenPathEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(acceptancePath))
        {
            return acceptancePath;
        }

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = AutoflowFilter,
            CheckFileExists = true,
            Multiselect = false,
            Title = "打开 AutoTiny 流程"
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? PickSaveProjectFile(string projectName, string? currentFilePath)
    {
        string? acceptancePath = Environment.GetEnvironmentVariable(AcceptanceSavePathEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(acceptancePath))
        {
            return acceptancePath;
        }

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = AutoflowFilter,
            FileName = string.IsNullOrWhiteSpace(currentFilePath)
                ? $"{SanitizeFileName(projectName)}.autoflow.json"
                : Path.GetFileName(currentFilePath),
            InitialDirectory = string.IsNullOrWhiteSpace(currentFilePath)
                ? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
                : Path.GetDirectoryName(currentFilePath),
            OverwritePrompt = true,
            Title = "保存 AutoTiny 流程"
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    private static string SanitizeFileName(string projectName)
    {
        string candidate = string.IsNullOrWhiteSpace(projectName) ? "未命名流程" : projectName.Trim();
        foreach (char invalid in Path.GetInvalidFileNameChars())
        {
            candidate = candidate.Replace(invalid, '-');
        }

        return candidate;
    }
}