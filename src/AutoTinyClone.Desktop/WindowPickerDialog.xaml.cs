using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Input;

namespace AutoTinyClone.Desktop;

public partial class WindowPickerDialog : Window
{
    public WindowPickerDialog()
    {
        InitializeComponent();
        DataContext = this;
        RefreshWindows();
    }

    public ObservableCollection<WindowChoice> Windows { get; } = [];

    public WindowChoice? SelectedWindow
    {
        get => WindowList.SelectedItem as WindowChoice;
        set => WindowList.SelectedItem = value;
    }

    private void Refresh_Click(object sender, RoutedEventArgs e)
    {
        RefreshWindows();
    }

    private void Select_Click(object sender, RoutedEventArgs e)
    {
        AcceptSelection();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    private void WindowList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        AcceptSelection();
    }

    private void AcceptSelection()
    {
        if (SelectedWindow is not null)
        {
            DialogResult = true;
        }
    }

    private void RefreshWindows()
    {
        Windows.Clear();
        EnumWindows((handle, _) =>
        {
            if (!IsWindowVisible(handle) || GetWindowTextLength(handle) == 0)
            {
                return true;
            }

            var title = new StringBuilder(GetWindowTextLength(handle) + 1);
            _ = GetWindowText(handle, title, title.Capacity);
            Windows.Add(new WindowChoice(handle, title.ToString()));
            return true;
        }, IntPtr.Zero);
    }

    private delegate bool EnumWindowsProc(IntPtr handle, IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr handle);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr handle, StringBuilder text, int maximumCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(IntPtr handle);
}

public sealed record WindowChoice(IntPtr Handle, string Title)
{
    public string HandleText => $"0x{Handle.ToInt64():X}";
}