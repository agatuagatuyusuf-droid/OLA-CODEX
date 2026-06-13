using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

using AutoTinyClone.Desktop.ViewModels;

using Microsoft.Win32;

namespace AutoTinyClone.Desktop;

public partial class ParameterDialog : Window
{
    private const int GwlExStyle = -20;
    private const int WsExNoActivate = 0x08000000;

    public ParameterDialog()
    {
        InitializeComponent();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        IntPtr handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        int style = GetWindowLong(handle, GwlExStyle);
        _ = SetWindowLong(handle, GwlExStyle, style | WsExNoActivate);
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel)
        {
            viewModel.FlowEditor.ApplyParametersToSelectedNode(viewModel.ParameterInspector.CreateSnapshot());
        }

        DialogResult = true;
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void Picker_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: ParameterFieldViewModel field })
        {
            return;
        }

        switch (field.Kind)
        {
            case ParameterFieldKind.File:
                PickFile(field);
                break;
            case ParameterFieldKind.Folder:
                PickFolder(field);
                break;
            case ParameterFieldKind.Color:
                PickColor(field);
                break;
            case ParameterFieldKind.Window:
                PickWindow(field);
                break;
        }
    }

    private void PickFile(ParameterFieldViewModel field)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = $"选择{field.DisplayName}",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) == true)
        {
            field.DraftValue = dialog.FileName;
        }
    }

    private void PickFolder(ParameterFieldViewModel field)
    {
        var dialog = new OpenFolderDialog
        {
            Title = $"选择{field.DisplayName}",
            Multiselect = false
        };
        if (dialog.ShowDialog(this) == true)
        {
            field.DraftValue = dialog.FolderName;
        }
    }

    private static void PickColor(ParameterFieldViewModel field)
    {
        using var dialog = new System.Windows.Forms.ColorDialog
        {
            FullOpen = true
        };
        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            field.DraftValue = $"#{dialog.Color.R:X2}{dialog.Color.G:X2}{dialog.Color.B:X2}";
        }
    }

    private void PickWindow(ParameterFieldViewModel field)
    {
        var dialog = new WindowPickerDialog
        {
            Owner = this
        };
        if (dialog.ShowDialog() == true && dialog.SelectedWindow is not null)
        {
            field.DraftValue = dialog.SelectedWindow.Handle.ToInt64().ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(IntPtr window, int index);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowLong(IntPtr window, int index, int newStyle);
}