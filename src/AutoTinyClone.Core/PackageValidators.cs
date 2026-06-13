using System.Text.RegularExpressions;

namespace AutoTinyClone.Core;

public static class PackageValidator
{
    public static IReadOnlyList<ValidationIssue> Validate(AutoflowPackage? package)
    {
        var issues = new List<ValidationIssue>();
        if (package is null)
        {
            issues.Add(new ValidationIssue("Package.Required", "Package is required.", "$"));
            return issues;
        }

        if (package.SchemaVersion < 1)
        {
            issues.Add(new ValidationIssue("SchemaVersion.Invalid", "Schema version must be at least 1.", "$.schemaVersion"));
        }

        if (package.SchemaVersion > PackageJsonSerializer.CurrentSchemaVersion)
        {
            issues.Add(new ValidationIssue("SchemaVersion.Future", "Schema version is newer than this reader supports.", "$.schemaVersion"));
        }

        if (string.IsNullOrWhiteSpace(package.PackageId))
        {
            issues.Add(new ValidationIssue("PackageId.Required", "Package id is required.", "$.packageId"));
        }

        if (package.Metadata is null)
        {
            issues.Add(new ValidationIssue("Metadata.Required", "Metadata is required.", "$.metadata"));
        }

        issues.AddRange(ProjectTreeValidator.Validate(package.Nodes, package.ExecutionProfile?.EntrypointNodeId));

        foreach (var node in package.Nodes)
        {
            issues.AddRange(ComponentValidators.ValidateClassName(node.ClassName, "$.nodes[].className", "ProjectNode.ClassName.Invalid", required: false));
            issues.AddRange(ComponentValidators.ValidateComponentVersion(node.ComponentVersion, "$.nodes[].componentVersion", "ProjectNode.ComponentVersion.Invalid", required: false));
            issues.AddRange(StepTreeValidator.Validate(node.Steps));
        }

        foreach (var run in package.Runs)
        {
            foreach (var evidence in run.Evidence)
            {
                issues.AddRange(TargetSpecValidator.ValidateEvidence(evidence, "$.runs[].evidence[]"));
            }
        }

        return issues;
    }
}

public static class ProjectTreeValidator
{
    public static IReadOnlyList<ValidationIssue> Validate(IEnumerable<ProjectNode>? nodes, string? entrypointNodeId)
    {
        var nodeList = nodes?.ToList() ?? [];
        var issues = new List<ValidationIssue>();

        if (nodeList.Count == 0)
        {
            issues.Add(new ValidationIssue("Project.Nodes.Required", "At least one project node is required.", "$.nodes"));
            return issues;
        }

        var duplicateIds = nodeList
            .Where(node => !string.IsNullOrWhiteSpace(node.NodeId))
            .GroupBy(node => node.NodeId, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key);

        foreach (var duplicateId in duplicateIds)
        {
            issues.Add(new ValidationIssue("Project.NodeId.Duplicate", $"Duplicate project node id '{duplicateId}'.", "$.nodes"));
        }

        var rootNodes = nodeList.Where(node => string.IsNullOrWhiteSpace(node.ParentNodeId)).ToList();
        if (rootNodes.Count > 1)
        {
            issues.Add(new ValidationIssue("Project.Root.Multiple", "Project tree must contain exactly one root node.", "$.nodes"));
        }

        if (!string.IsNullOrWhiteSpace(entrypointNodeId))
        {
            var entrypoint = nodeList.FirstOrDefault(node => string.Equals(node.NodeId, entrypointNodeId, StringComparison.Ordinal));
            if (entrypoint is null)
            {
                issues.Add(new ValidationIssue("Project.Entrypoint.Missing", "Entrypoint node was not found.", "$.executionProfile.entrypointNodeId"));
            }
            else if (!string.Equals(entrypoint.Kind, ProjectNodeKinds.Flow, StringComparison.OrdinalIgnoreCase))
            {
                issues.Add(new ValidationIssue("Project.Entrypoint.NotFlow", "Entrypoint node must be a flow.", "$.executionProfile.entrypointNodeId"));
            }
        }

        return issues;
    }
}

public static class StepTreeValidator
{
    public static IReadOnlyList<ValidationIssue> Validate(IEnumerable<FlowStep>? steps)
    {
        var issues = new List<ValidationIssue>();
        foreach (var step in steps ?? [])
        {
            if (step.Action is not null)
            {
                issues.AddRange(ComponentValidators.ValidateClassName(step.Action.ClassName, "$.steps[].action.className", "Action.ClassName.Invalid", required: true));
                issues.AddRange(ComponentValidators.ValidateComponentVersion(step.Action.ComponentVersion, "$.steps[].action.componentVersion", "Action.ComponentVersion.Invalid", required: true));
            }

            issues.AddRange(VariableValidator.Validate(step.Variables));
            if (step.Target is not null)
            {
                issues.AddRange(TargetSpecValidator.Validate(step.Target));
            }

            issues.AddRange(Validate(step.Children));
        }

        return issues;
    }
}

public static class VariableValidator
{
    private static readonly Regex NameRegex = new("^[A-Za-z_][A-Za-z0-9_]{0,127}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static IReadOnlyList<ValidationIssue> Validate(IEnumerable<VariableSpec>? variables)
    {
        var issues = new List<ValidationIssue>();
        foreach (var variable in variables ?? [])
        {
            if (string.IsNullOrWhiteSpace(variable.Name) || !NameRegex.IsMatch(variable.Name))
            {
                issues.Add(new ValidationIssue("Variable.Name.Invalid", "Variable name must be an identifier.", "$.variables[].name"));
            }
        }

        return issues;
    }
}

public static class TargetSpecValidator
{
    public static IReadOnlyList<ValidationIssue> Validate(TargetSpec? target)
    {
        if (target is null)
        {
            return [];
        }

        return ValidateEvidence(target.Evidence, "$.target.evidence");
    }

    public static IReadOnlyList<ValidationIssue> ValidateEvidence(EvidenceRecord? evidence, string path)
    {
        if (evidence is null || string.IsNullOrWhiteSpace(evidence.Path))
        {
            return [];
        }

        return IsSafeRelativePath(evidence.Path)
            ? []
            : [new ValidationIssue("Evidence.Path.Invalid", "Evidence paths must be relative and may not contain parent traversal.", path)];
    }

    private static bool IsSafeRelativePath(string path)
    {
        return SafeRelativePath.IsValid(path);
    }
}

internal static class ComponentValidators
{
    private static readonly Regex ClassNameRegex = new(
        "^[A-Za-z_][A-Za-z0-9_]*(\\.[A-Za-z_][A-Za-z0-9_]*)*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex SemVerRegex = new(
        "^(0|[1-9]\\d*)\\.(0|[1-9]\\d*)\\.(0|[1-9]\\d*)(?:-[0-9A-Za-z-]+(?:\\.[0-9A-Za-z-]+)*)?(?:\\+[0-9A-Za-z-]+(?:\\.[0-9A-Za-z-]+)*)?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static IReadOnlyList<ValidationIssue> ValidateClassName(string? className, string path, string code, bool required)
    {
        if (string.IsNullOrWhiteSpace(className))
        {
            return required ? [new ValidationIssue(code, "Class name is required.", path)] : [];
        }

        return ClassNameRegex.IsMatch(className)
            ? []
            : [new ValidationIssue(code, "Class name must be a dotted identifier.", path)];
    }

    public static IReadOnlyList<ValidationIssue> ValidateComponentVersion(string? version, string path, string code, bool required)
    {
        if (string.IsNullOrWhiteSpace(version))
        {
            return required ? [new ValidationIssue(code, "Component version is required.", path)] : [];
        }

        return SemVerRegex.IsMatch(version)
            ? []
            : [new ValidationIssue(code, "Component version must be SemVer.", path)];
    }
}