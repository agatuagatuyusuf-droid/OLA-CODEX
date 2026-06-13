using AutoTinyClone.Core;
using AutoTinyClone.Persistence;

namespace AutoTinyClone.Persistence.Tests;

public sealed class FileAutoflowPackageRepositoryTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"autotinyclone-persistence-{Guid.NewGuid():N}");

    [Fact]
    public async Task SaveAndLoadRoundTripsValidPackage()
    {
        var repository = new FileAutoflowPackageRepository(_root);
        var package = CreatePackage("pkg-1");

        await repository.SaveAsync(package);
        var loaded = await repository.LoadAsync("pkg-1");

        Assert.Equal("pkg-1", loaded.PackageId);
        Assert.Equal("Sample", loaded.Metadata?.Name);
        Assert.Equal("flow", loaded.ExecutionProfile?.EntrypointNodeId);
    }

    [Fact]
    public async Task SaveRejectsInvalidPackage()
    {
        var repository = new FileAutoflowPackageRepository(_root);
        var invalid = CreatePackage("pkg-2");
        invalid.Metadata = null;

        var exception = await Assert.ThrowsAsync<PackageStorageException>(() => repository.SaveAsync(invalid));

        Assert.Contains("Metadata.Required", exception.Message);
    }

    [Theory]
    [InlineData("../escape")]
    [InlineData("C:/escape")]
    [InlineData("bad\\id")]
    public async Task PackageIdCannotEscapeRoot(string packageId)
    {
        var repository = new FileAutoflowPackageRepository(_root);
        var package = CreatePackage(packageId);

        await Assert.ThrowsAsync<ArgumentException>(() => repository.SaveAsync(package));
    }

    [Fact]
    public async Task ListReturnsSavedPackageSummaries()
    {
        var repository = new FileAutoflowPackageRepository(_root);
        await repository.SaveAsync(CreatePackage("pkg-a"));
        await repository.SaveAsync(CreatePackage("pkg-b"));

        var summaries = await repository.ListAsync();

        Assert.Equal(["pkg-a", "pkg-b"], summaries.Select(summary => summary.PackageId).Order());
    }

    [Fact]
    public async Task RunRepositoryRejectsUnsafeEvidencePath()
    {
        var repository = new FileRunRepository(_root);
        var run = new RunRecord
        {
            RunId = "run-1",
            Evidence = [new EvidenceRecord { EvidenceId = "ev-1", Path = "../escape.txt" }]
        };

        await Assert.ThrowsAsync<ArgumentException>(() => repository.SaveRunAsync(run));
    }

    [Fact]
    public async Task RunRepositoryStoresEvidenceIndex()
    {
        var repository = new FileRunRepository(_root);
        var run = new RunRecord
        {
            RunId = "run-2",
            Evidence = [new EvidenceRecord { EvidenceId = "ev-1", Path = "runs/run-2/log.txt", MediaType = "text/plain" }]
        };

        await repository.SaveRunAsync(run);
        var loaded = await repository.LoadRunAsync("run-2");

        Assert.Single(loaded.Evidence);
        Assert.Equal("runs/run-2/log.txt", loaded.Evidence[0].Path);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static AutoflowPackage CreatePackage(string id)
    {
        return new AutoflowPackage
        {
            PackageId = id,
            Metadata = new PackageMetadata { Name = "Sample", Version = "1.0.0" },
            Nodes =
            [
                new ProjectNode { NodeId = "root", Kind = ProjectNodeKinds.Folder, Name = "Root" },
                new ProjectNode { NodeId = "flow", ParentNodeId = "root", Kind = ProjectNodeKinds.Flow, Name = "Flow" }
            ],
            ExecutionProfile = new ExecutionProfile { EntrypointNodeId = "flow" }
        };
    }
}