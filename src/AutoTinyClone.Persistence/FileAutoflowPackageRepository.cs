using System.Text.Json;

using AutoTinyClone.Core;

namespace AutoTinyClone.Persistence;

public sealed record PackageSummary(
    string PackageId,
    string Name,
    string Version,
    DateTimeOffset LastModifiedAt);

public sealed class PackageStorageException : InvalidOperationException
{
    public PackageStorageException(string message)
        : base(message)
    {
    }
}

public interface IAutoflowPackageRepository
{
    Task SaveAsync(AutoflowPackage package, CancellationToken cancellationToken = default);

    Task<AutoflowPackage> LoadAsync(string packageId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PackageSummary>> ListAsync(CancellationToken cancellationToken = default);
}

public sealed class FileAutoflowPackageRepository : IAutoflowPackageRepository
{
    private const string PackageFileName = "package.autoflow.json";
    private readonly string _rootDirectory;

    public FileAutoflowPackageRepository(string rootDirectory)
    {
        if (string.IsNullOrWhiteSpace(rootDirectory))
        {
            throw new ArgumentException("Storage root is required.", nameof(rootDirectory));
        }

        _rootDirectory = Path.GetFullPath(rootDirectory);
        Directory.CreateDirectory(_rootDirectory);
    }

    public async Task SaveAsync(AutoflowPackage package, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(package);
        var issues = PackageValidator.Validate(package);
        if (issues.Count > 0)
        {
            throw new PackageStorageException(string.Join("; ", issues.Select(issue => issue.Code)));
        }

        var packageDirectory = GetPackageDirectory(package.PackageId!);
        Directory.CreateDirectory(packageDirectory);
        var targetPath = Path.Combine(packageDirectory, PackageFileName);
        var json = PackageJsonSerializer.Serialize(package);
        await File.WriteAllTextAsync(targetPath, json, cancellationToken);
    }

    public async Task<AutoflowPackage> LoadAsync(string packageId, CancellationToken cancellationToken = default)
    {
        var path = Path.Combine(GetPackageDirectory(packageId), PackageFileName);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Package '{packageId}' was not found.", path);
        }

        var json = await File.ReadAllTextAsync(path, cancellationToken);
        var package = PackageJsonSerializer.Deserialize(json);
        var issues = PackageValidator.Validate(package);
        if (issues.Count > 0)
        {
            throw new PackageStorageException(string.Join("; ", issues.Select(issue => issue.Code)));
        }

        return package;
    }

    public async Task<IReadOnlyList<PackageSummary>> ListAsync(CancellationToken cancellationToken = default)
    {
        var summaries = new List<PackageSummary>();
        foreach (var packageFile in Directory.EnumerateFiles(_rootDirectory, PackageFileName, SearchOption.AllDirectories))
        {
            var json = await File.ReadAllTextAsync(packageFile, cancellationToken);
            var package = PackageJsonSerializer.Deserialize(json);
            summaries.Add(new PackageSummary(
                package.PackageId ?? string.Empty,
                package.Metadata?.Name ?? string.Empty,
                package.Metadata?.Version ?? string.Empty,
                File.GetLastWriteTimeUtc(packageFile)));
        }

        return summaries.OrderBy(summary => summary.PackageId, StringComparer.Ordinal).ToArray();
    }

    private string GetPackageDirectory(string packageId)
    {
        var safeId = SafePath.RequireSafeSegment(packageId, nameof(packageId));
        var fullPath = Path.GetFullPath(Path.Combine(_rootDirectory, "packages", safeId));
        if (!fullPath.StartsWith(_rootDirectory, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Package path escapes the storage root.", nameof(packageId));
        }

        return fullPath;
    }
}

public interface IRunRepository
{
    Task SaveRunAsync(RunRecord run, CancellationToken cancellationToken = default);

    Task<RunRecord> LoadRunAsync(string runId, CancellationToken cancellationToken = default);
}

public sealed class FileRunRepository : IRunRepository
{
    private const string RunFileName = "run.json";
    private readonly string _rootDirectory;
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public FileRunRepository(string rootDirectory)
    {
        _rootDirectory = Path.GetFullPath(rootDirectory);
        Directory.CreateDirectory(_rootDirectory);
    }

    public async Task SaveRunAsync(RunRecord run, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        var runId = SafePath.RequireSafeSegment(run.RunId, nameof(run.RunId));
        foreach (var evidence in run.Evidence)
        {
            SafePath.RequireSafeRelativePath(evidence.Path, nameof(evidence.Path));
        }

        var directory = Path.Combine(_rootDirectory, "runs", runId);
        Directory.CreateDirectory(directory);
        var json = JsonSerializer.Serialize(run, Options);
        await File.WriteAllTextAsync(Path.Combine(directory, RunFileName), json, cancellationToken);
    }

    public async Task<RunRecord> LoadRunAsync(string runId, CancellationToken cancellationToken = default)
    {
        var safeRunId = SafePath.RequireSafeSegment(runId, nameof(runId));
        var path = Path.Combine(_rootDirectory, "runs", safeRunId, RunFileName);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Run '{runId}' was not found.", path);
        }

        var json = await File.ReadAllTextAsync(path, cancellationToken);
        return JsonSerializer.Deserialize<RunRecord>(json, Options)
            ?? throw new JsonException("Run record JSON did not contain an object.");
    }
}

internal static class SafePath
{
    public static string RequireSafeSegment(string? segment, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(segment))
        {
            throw new ArgumentException("Path segment is required.", parameterName);
        }

        if (segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || segment.Contains('/', StringComparison.Ordinal)
            || segment.Contains('\\', StringComparison.Ordinal)
            || segment is "." or "..")
        {
            throw new ArgumentException("Path segment must be a safe file name.", parameterName);
        }

        return segment;
    }

    public static string RequireSafeRelativePath(string? relativePath, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            throw new ArgumentException("Relative path is required.", parameterName);
        }

        if (Path.IsPathRooted(relativePath))
        {
            throw new ArgumentException("Path must be relative.", parameterName);
        }

        var normalized = relativePath.Replace('\\', '/');
        if (normalized.Split('/').Any(part => part is "" or "." or ".."))
        {
            throw new ArgumentException("Path must not contain traversal.", parameterName);
        }

        return normalized;
    }
}