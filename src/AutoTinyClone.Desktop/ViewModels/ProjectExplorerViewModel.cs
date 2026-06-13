using System.Collections.ObjectModel;

using AutoTinyClone.Core;

namespace AutoTinyClone.Desktop.ViewModels;

public sealed class ProjectExplorerViewModel : ObservableObject
{
    private ProjectNodeViewModel? _selectedNode;

    public ProjectExplorerViewModel()
    {
        LoadSampleProject();
    }

    public ObservableCollection<ProjectNodeViewModel> Nodes { get; } = [];

    public ProjectNodeViewModel? SelectedNode
    {
        get => _selectedNode;
        set => SetProperty(ref _selectedNode, value);
    }

    public void LoadSampleProject()
    {
        Nodes.Clear();
        ProjectNodeViewModel root = new("AutoTiny 工作区", "项目", "root", null);
        ProjectNodeViewModel flows = new("流程", "文件夹", "flows", null);
        flows.Children.Add(new ProjectNodeViewModel("发票采集自动化", "流程", "invoice-flow", null));
        flows.Children.Add(new ProjectNodeViewModel("证据核对", "流程", "evidence-flow", null));

        ProjectNodeViewModel assets = new("资源", "文件夹", "assets", null);
        assets.Children.Add(new ProjectNodeViewModel("变量", "变量集", "variables", null));
        assets.Children.Add(new ProjectNodeViewModel("密钥引用", "密钥引用", "secrets", null));

        root.Children.Add(flows);
        root.Children.Add(assets);
        Nodes.Add(root);
        SelectedNode = flows.Children[0];
    }

    public void LoadPackage(string projectName, IEnumerable<ProjectNode> packageNodes, string? selectedStepId = null)
    {
        Nodes.Clear();
        var nodesById = packageNodes
            .Where(node => !string.IsNullOrWhiteSpace(node.NodeId))
            .ToDictionary(
                node => node.NodeId!,
                node => new ProjectNodeViewModel(
                    string.IsNullOrWhiteSpace(node.Name) ? node.NodeId! : node.Name!,
                    DisplayKind(node.Kind),
                    node.NodeId,
                    null),
                StringComparer.Ordinal);

        if (nodesById.Count == 0)
        {
            ProjectNodeViewModel fallback = new(projectName, "项目");
            Nodes.Add(fallback);
            SelectedNode = fallback;
            return;
        }

        foreach (ProjectNode packageNode in packageNodes.Where(node => !string.IsNullOrWhiteSpace(node.NodeId)))
        {
            ProjectNodeViewModel current = nodesById[packageNode.NodeId!];
            foreach (FlowStep step in packageNode.Steps)
            {
                current.Children.Add(new ProjectNodeViewModel(
                    string.IsNullOrWhiteSpace(step.Name) ? step.StepId ?? "步骤" : step.Name!,
                    "步骤",
                    packageNode.NodeId,
                    step.StepId));
            }

            if (string.IsNullOrWhiteSpace(packageNode.ParentNodeId)
                || !nodesById.TryGetValue(packageNode.ParentNodeId, out ProjectNodeViewModel? parent))
            {
                Nodes.Add(current);
                continue;
            }

            parent.Children.Add(current);
        }

        IEnumerable<ProjectNodeViewModel> flattenedNodes = Nodes.SelectMany(Flatten);
        ProjectNodeViewModel? selectedStep = string.IsNullOrWhiteSpace(selectedStepId)
            ? null
            : flattenedNodes.FirstOrDefault(node => string.Equals(node.StepId, selectedStepId, StringComparison.Ordinal));

        SelectedNode = selectedStep
            ?? Nodes.SelectMany(Flatten)
            .FirstOrDefault(node => string.Equals(node.Kind, "流程", StringComparison.OrdinalIgnoreCase))
            ?? Nodes.FirstOrDefault();
    }

    private static IEnumerable<ProjectNodeViewModel> Flatten(ProjectNodeViewModel node)
    {
        yield return node;
        foreach (ProjectNodeViewModel child in node.Children.SelectMany(Flatten))
        {
            yield return child;
        }
    }

    private static string DisplayKind(string? kind)
    {
        return kind switch
        {
            ProjectNodeKinds.Flow => "流程",
            ProjectNodeKinds.Folder => "文件夹",
            _ when string.IsNullOrWhiteSpace(kind) => "节点",
            _ => kind
        };
    }
}

public sealed class ProjectNodeViewModel : ObservableObject
{
    public ProjectNodeViewModel(string name, string kind, string? nodeId = null, string? stepId = null)
    {
        Name = name;
        Kind = kind;
        NodeId = nodeId;
        StepId = stepId;
    }

    public string Name { get; }

    public string Kind { get; }

    public string? NodeId { get; }

    public string? StepId { get; }

    public ObservableCollection<ProjectNodeViewModel> Children { get; } = [];
}