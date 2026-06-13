using System.Text.Json;

using AutoTinyClone.Core;

namespace AutoTinyClone.Core.Tests;

public sealed class AutoflowPackageTests
{
    [Fact]
    public void Package_validator_rejects_schema_version_less_than_one()
    {
        var package = ValidPackage();
        package.SchemaVersion = 0;

        var issues = PackageValidator.Validate(package);

        Assert.Contains(issues, issue => issue.Code == "SchemaVersion.Invalid");
    }

    [Fact]
    public void Package_validator_rejects_empty_package_id()
    {
        var package = ValidPackage();
        package.PackageId = " ";

        var issues = PackageValidator.Validate(package);

        Assert.Contains(issues, issue => issue.Code == "PackageId.Required");
    }

    [Fact]
    public void Package_validator_rejects_missing_metadata()
    {
        var package = ValidPackage();
        package.Metadata = null;

        var issues = PackageValidator.Validate(package);

        Assert.Contains(issues, issue => issue.Code == "Metadata.Required");
    }

    [Fact]
    public void Project_tree_validator_rejects_empty_nodes()
    {
        var issues = ProjectTreeValidator.Validate([], "root");

        Assert.Contains(issues, issue => issue.Code == "Project.Nodes.Required");
    }

    [Fact]
    public void Project_tree_validator_rejects_duplicate_node_ids()
    {
        var nodes = new[]
        {
            new ProjectNode { NodeId = "root", Kind = ProjectNodeKinds.Flow },
            new ProjectNode { NodeId = "root", Kind = ProjectNodeKinds.Flow }
        };

        var issues = ProjectTreeValidator.Validate(nodes, "root");

        Assert.Contains(issues, issue => issue.Code == "Project.NodeId.Duplicate");
    }

    [Fact]
    public void Project_tree_validator_rejects_multiple_root_nodes()
    {
        var nodes = new[]
        {
            new ProjectNode { NodeId = "root-a", Kind = ProjectNodeKinds.Flow },
            new ProjectNode { NodeId = "root-b", Kind = ProjectNodeKinds.Folder }
        };

        var issues = ProjectTreeValidator.Validate(nodes, "root-a");

        Assert.Contains(issues, issue => issue.Code == "Project.Root.Multiple");
    }

    [Fact]
    public void Project_tree_validator_rejects_entrypoint_that_is_not_a_flow()
    {
        var nodes = new[]
        {
            new ProjectNode { NodeId = "root", Kind = ProjectNodeKinds.Folder }
        };

        var issues = ProjectTreeValidator.Validate(nodes, "root");

        Assert.Contains(issues, issue => issue.Code == "Project.Entrypoint.NotFlow");
    }

    [Fact]
    public void Step_tree_validator_rejects_invalid_class_name()
    {
        var steps = new[]
        {
            new FlowStep
            {
                StepId = "step-1",
                Action = new ActionSpec { ClassName = "123 Bad", ComponentVersion = "1.0.0" }
            }
        };

        var issues = StepTreeValidator.Validate(steps);

        Assert.Contains(issues, issue => issue.Code == "Action.ClassName.Invalid");
    }

    [Fact]
    public void Step_tree_validator_rejects_non_semver_component_version()
    {
        var steps = new[]
        {
            new FlowStep
            {
                StepId = "step-1",
                Action = new ActionSpec { ClassName = "AutoTinyClone.Actions.Click", ComponentVersion = "v1" }
            }
        };

        var issues = StepTreeValidator.Validate(steps);

        Assert.Contains(issues, issue => issue.Code == "Action.ComponentVersion.Invalid");
    }

    [Fact]
    public void Variable_validator_rejects_names_outside_identifier_regex()
    {
        var variables = new[]
        {
            new VariableSpec { Name = "1bad-name", Type = "string", Value = "value" }
        };

        var issues = VariableValidator.Validate(variables);

        Assert.Contains(issues, issue => issue.Code == "Variable.Name.Invalid");
    }

    [Fact]
    public void Variable_validator_rejects_names_longer_than_128_characters()
    {
        var variables = new[]
        {
            new VariableSpec { Name = $"v{new string('a', 128)}", Type = "string", Value = "value" }
        };

        var issues = VariableValidator.Validate(variables);

        Assert.Contains(issues, issue => issue.Code == "Variable.Name.Invalid");
    }

    [Theory]
    [InlineData("C:\\temp\\shot.png")]
    [InlineData("/tmp/shot.png")]
    [InlineData("../shot.png")]
    [InlineData("logs/../shot.png")]
    [InlineData("\\tmp\\shot.png")]
    [InlineData("logs/./shot.png")]
    [InlineData("logs//shot.png")]
    public void Target_spec_validator_rejects_absolute_or_parent_traversal_evidence_paths(string evidencePath)
    {
        var target = new TargetSpec
        {
            Evidence = new EvidenceRecord { EvidenceId = "ev-1", Path = evidencePath }
        };

        var issues = TargetSpecValidator.Validate(target);

        Assert.Contains(issues, issue => issue.Code == "Evidence.Path.Invalid");
    }

    [Fact]
    public void Package_json_serializer_rejects_future_schema_versions()
    {
        const string json = """
            {
              "schemaVersion": 99,
              "packageId": "pkg",
              "metadata": { "name": "Package", "version": "1.0.0" },
              "nodes": [{ "nodeId": "root", "kind": "flow" }],
              "executionProfile": { "entrypointNodeId": "root" }
            }
            """;

        Assert.Throws<NotSupportedException>(() => PackageJsonSerializer.Deserialize(json));
    }

    [Fact]
    public void Package_migration_pipeline_preserves_extension_fields()
    {
        const string json = """
            {
              "schemaVersion": 1,
              "packageId": "pkg",
              "metadata": { "name": "Package", "version": "1.0.0" },
              "nodes": [{ "nodeId": "root", "kind": "flow" }],
              "executionProfile": { "entrypointNodeId": "root" },
              "x-vendor": { "answer": 42 }
            }
            """;
        var package = PackageJsonSerializer.Deserialize(json);
        var pipeline = new PackageMigrationPipeline([new RenamePackageMigration()]);

        var migrated = pipeline.Migrate(package);
        var output = PackageJsonSerializer.Serialize(migrated);

        using var document = JsonDocument.Parse(output);
        Assert.Equal("Renamed", migrated.Metadata?.Name);
        Assert.True(document.RootElement.TryGetProperty("x-vendor", out var extension));
        Assert.Equal(42, extension.GetProperty("answer").GetInt32());
    }

    private static AutoflowPackage ValidPackage()
    {
        return new AutoflowPackage
        {
            SchemaVersion = 1,
            PackageId = "pkg",
            Metadata = new PackageMetadata { Name = "Package", Version = "1.0.0" },
            Nodes =
            [
                new ProjectNode
                {
                    NodeId = "root",
                    Kind = ProjectNodeKinds.Flow,
                    Steps =
                    [
                        new FlowStep
                        {
                            StepId = "step-1",
                            Action = new ActionSpec
                            {
                                ClassName = "AutoTinyClone.Actions.Click",
                                ComponentVersion = "1.0.0"
                            },
                            Variables =
                            [
                                new VariableSpec { Name = "targetName", Type = "string", Value = "Submit" }
                            ],
                            Target = new TargetSpec
                            {
                                Evidence = new EvidenceRecord { EvidenceId = "ev-1", Path = "evidence/shot.png" }
                            }
                        }
                    ]
                }
            ],
            ExecutionProfile = new ExecutionProfile { EntrypointNodeId = "root" }
        };
    }

    private sealed class RenamePackageMigration : IPackageMigration
    {
        public int FromSchemaVersion => 1;

        public int ToSchemaVersion => 1;

        public AutoflowPackage Migrate(AutoflowPackage package)
        {
            package.Metadata!.Name = "Renamed";
            return package;
        }
    }
}