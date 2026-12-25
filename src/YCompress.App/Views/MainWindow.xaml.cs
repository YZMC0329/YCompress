using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using YCompress.Services;
using YCompress.ViewModels;

namespace YCompress.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private bool _allowClose;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;

        Width = Math.Max(860, viewModel.Settings.WindowWidth);
        Height = Math.Max(540, viewModel.Settings.WindowHeight);
        if (viewModel.Settings.WindowMaximized)
            WindowState = WindowState.Maximized;

        Loaded += (_, _) => SearchBox.Focus();
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths)
            _viewModel.HandleDrop(paths);
        e.Handled = true;
    }

    private async void Window_Closing(object sender, CancelEventArgs e)
    {
        Logger.Info("主窗口正在关闭");
        if (_viewModel.IsBusy && !_allowClose)
        {
            var answer = MessageBox.Show(
                this,
                "当前有任务正在进行。退出会中止任务，确定要退出吗？",
                "Y压缩",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (answer != MessageBoxResult.Yes)
            {
                e.Cancel = true;
                return;
            }

            e.Cancel = true;
            _viewModel.CancelCommand.Execute(null);
            for (int i = 0; i < 50 && _viewModel.IsBusy; i++)
                await Task.Delay(100);
            _allowClose = true;
            Close();
            return;
        }

        var width = WindowState == WindowState.Normal ? ActualWidth : RestoreBounds.Width;
        var height = WindowState == WindowState.Normal ? ActualHeight : RestoreBounds.Height;
        _viewModel.SaveWindowState(width, height, WindowState == WindowState.Maximized);
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
        }
        else if (e.Key == Key.Delete && _viewModel.SelectedEntry != null)
        {
            _viewModel.SelectedEntry.IsSelected = false;
            _viewModel.RefreshSelectionCount();
            e.Handled = true;
        }
    }

    private void ExtractSelected_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.SelectedEntry != null)
        {
            _viewModel.SelectedEntry.IsSelected = true;
            _viewModel.RefreshSelectionCount();
        }
        _viewModel.ExtractCommand.Execute(null);
    }

    private void CopyPath_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.CopyPathCommand.Execute(null);
    }

    private void SelectAll_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.SelectAllCommand.Execute(null);
    }

    private void SelectNone_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.SelectNoneCommand.Execute(null);
    }
}
