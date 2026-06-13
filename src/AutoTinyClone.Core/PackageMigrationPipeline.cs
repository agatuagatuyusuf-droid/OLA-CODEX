namespace AutoTinyClone.Core;

public interface IPackageMigration
{
    int FromSchemaVersion { get; }

    int ToSchemaVersion { get; }

    AutoflowPackage Migrate(AutoflowPackage package);
}

public sealed class PackageMigrationPipeline
{
    private readonly IReadOnlyList<IPackageMigration> migrations;

    public PackageMigrationPipeline(IEnumerable<IPackageMigration> migrations)
    {
        this.migrations = migrations
            .OrderBy(migration => migration.FromSchemaVersion)
            .ThenBy(migration => migration.ToSchemaVersion)
            .ToList();
    }

    public AutoflowPackage Migrate(AutoflowPackage package)
    {
        ArgumentNullException.ThrowIfNull(package);

        var current = package;
        foreach (var migration in migrations)
        {
            if (current.SchemaVersion != migration.FromSchemaVersion)
            {
                continue;
            }

            current = migration.Migrate(current);
            if (current.SchemaVersion == migration.FromSchemaVersion && migration.ToSchemaVersion != migration.FromSchemaVersion)
            {
                current.SchemaVersion = migration.ToSchemaVersion;
            }
        }

        return current;
    }
}