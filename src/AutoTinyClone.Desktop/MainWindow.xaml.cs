using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

using AutoTinyClone.Desktop.ViewModels;

namespace AutoTinyClone.Desktop;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainWindowViewModel();
    }

    private void ProjectTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (DataContext is MainWindowViewModel viewModel && e.NewValue is ProjectNodeViewModel projectNode)
        {
            viewModel.SelectProjectNode(projectNode);
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            return;
        }

        DragMove();
    }

    private void Minimize_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void Maximize_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void ModuleList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        AddSelectedModule();
    }

    private void ModuleList_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            AddSelectedModule();
            e.Handled = true;
        }
    }

    private void FlowStepsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        OpenParameterDialog();
    }

    private void EditStep_Click(object sender, RoutedEventArgs e)
    {
        OpenParameterDialog();
    }

    private void AddSelectedModule()
    {
        if (DataContext is MainWindowViewModel viewModel && viewModel.AddComponentCommand.CanExecute(viewModel.ComponentLibrary.SelectedComponent))
        {
            viewModel.AddComponentCommand.Execute(viewModel.ComponentLibrary.SelectedComponent);
        }
    }

    private void OpenParameterDialog()
    {
        if (DataContext is not MainWindowViewModel viewModel || viewModel.FlowEditor.SelectedNode?.IsEditableStep != true)
        {
            return;
        }

        var dialog = new ParameterDialog
        {
            Owner = this,
            DataContext = viewModel
        };
        dialog.ShowDialog();
    }
}