using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using YCompress.Models;

namespace YCompress.Views;

public partial class ResultDialog : Window
{
    private readonly OperationResult _result;

    public ResultDialog(OperationResult result)
    {
        InitializeComponent();
        _result = result;

        var partial = !result.Success && result.Partial;
        var success = result.Success;

        if (success)
        {
            IconBorder.Background = (Brush)FindResource("SuccessSoftBrush");
            IconGlyph.Foreground = (Brush)FindResource("SuccessBrush");
            IconGlyph.Text = "\uE73E";
            TitleText.Text = "操作完成";
        }
        else if (partial)
        {
            IconBorder.Background = (Brush)FindResource("WarningSoftBrush");
            IconGlyph.Foreground = (Brush)FindResource("WarningBrush");
            IconGlyph.Text = "\uE7BA";
            TitleText.Text = "操作完成，但有问题";
        }
        else
        {
            IconBorder.Background = (Brush)FindResource("DangerSoftBrush");
            IconGlyph.Foreground = (Brush)FindResource("DangerBrush");
            IconGlyph.Text = "\uE783";
            TitleText.Text = "操作失败";
        }

        MessageText.Text = string.IsNullOrWhiteSpace(result.Message)
            ? (success ? "操作已完成。" : "操作未完成。")
            : result.Message;

        BuildSummary();
        BuildLists();
        BuildDetails();
    }

    public static void Show(Window? owner, OperationResult result)
    {
        var dialog = new ResultDialog(result);
        if (owner != null && !ReferenceEquals(owner, dialog))
            dialog.Owner = owner;
        dialog.ShowDialog();
    }

    private void BuildSummary()
    {
        bool extract = !string.IsNullOrWhiteSpace(_result.TargetDirectory);
        bool create = !string.IsNullOrWhiteSpace(_result.OutputPath);

        if (extract)
        {
            TargetText.Text = "目标文件夹：" + _result.TargetDirectory;
            AddStat("写入文件", _result.ExtractedFiles.ToString("N0"));
            if (_result.OverwrittenFiles > 0) AddStat("覆盖", _result.OverwrittenFiles.ToString("N0"));
            if (_result.SkippedFiles > 0) AddStat("跳过", _result.SkippedFiles.ToString("N0"));
            if (_result.RenamedFiles > 0) AddStat("重命名", _result.RenamedFiles.ToString("N0"));
            if (_result.CreatedFolders > 0) AddStat("新建文件夹", _result.CreatedFolders.ToString("N0"));
        }
        else if (create)
        {
            TargetText.Text = "输出文件：" + _result.OutputPath;
            if (_result.ArchiveSize > 0)
                AddStat("压缩包大小", FormatUtil.FormatSize(_result.ArchiveSize));
            AddStat("格式", Path.GetExtension(_result.OutputPath ?? "").TrimStart('.').ToUpperInvariant());
        }
        else
        {
            TargetText.Text = "";
            AddStat("测试结果", _result.Success ? "完整" : "发现问题");
        }

        if (string.IsNullOrWhiteSpace(TargetText.Text))
            TargetText.Visibility = Visibility.Collapsed;

        if (StatsPanel.Children.Count == 0 && TargetText.Visibility == Visibility.Collapsed)
            StatsCard.Visibility = Visibility.Collapsed;

        if (create)
        {
            var file = _result.OutputPath ?? "";
            if (File.Exists(file))
            {
                OpenOutputButton.Visibility = Visibility.Visible;
                OpenOutputButton.ToolTip = file;
            }
        }
        else if (extract)
        {
            var dir = _result.TargetDirectory ?? "";
            if (Directory.Exists(dir))
            {
                OpenFolderButton.Visibility = Visibility.Visible;
                OpenFolderButton.ToolTip = dir;
            }
        }
    }

    private void AddStat(string label, string value)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 11,
            Foreground = (Brush)FindResource("TextSecondaryBrush"),
            Margin = new Thickness(0, 0, 7, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        panel.Children.Add(new TextBlock
        {
            Text = value,
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        });

        var border = new Border
        {
            Background = (Brush)FindResource("SurfaceAltBrush"),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(8, 4, 8, 4),
            Margin = new Thickness(0, 0, 8, 8),
            Child = panel
        };
        StatsPanel.Children.Add(border);
    }

    private void BuildLists()
    {
        if (_result.Warnings.Count > 0)
        {
            WarningCard.Visibility = Visibility.Visible;
            WarningList.ItemsSource = _result.Warnings;
        }

        if (_result.Failures.Count > 0)
        {
            FailureCard.Visibility = Visibility.Visible;
            FailureList.ItemsSource = _result.Failures;
        }
    }

    private void BuildDetails()
    {
        var text = BuildDetailsText();
        if (string.IsNullOrWhiteSpace(text))
        {
            DetailsExpander.Visibility = Visibility.Collapsed;
            return;
        }

        DetailsBox.Text = text;
        if (_result.Failures.Count > 0 || _result.Warnings.Count > 0)
            DetailsExpander.IsExpanded = false;
    }

    private string BuildDetailsText()
    {
        var builder = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(_result.Message))
            builder.AppendLine(_result.Message);
        if (!string.IsNullOrWhiteSpace(_result.TargetDirectory))
            builder.AppendLine("目标：" + _result.TargetDirectory);
        if (!string.IsNullOrWhiteSpace(_result.OutputPath))
            builder.AppendLine("输出：" + _result.OutputPath);

        if (_result.Warnings.Count > 0)
        {
            builder.AppendLine();
            builder.AppendLine("提示：");
            foreach (var warning in _result.Warnings)
                builder.AppendLine("  " + warning);
        }

        if (_result.Failures.Count > 0)
        {
            builder.AppendLine();
            builder.AppendLine("失败：");
            foreach (var failure in _result.Failures)
                builder.AppendLine("  " + failure);
        }

        if (!string.IsNullOrWhiteSpace(_result.Details))
        {
            builder.AppendLine();
            builder.AppendLine("引擎输出：");
            builder.AppendLine(_result.Details.Trim());
        }

        return builder.ToString().Trim();
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        OpenWithExplorer(_result.TargetDirectory, false);
    }

    private void OpenOutput_Click(object sender, RoutedEventArgs e)
    {
        OpenWithExplorer(_result.OutputPath, true);
    }

    private static void OpenWithExplorer(string? path, bool selectFile)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = selectFile ? $"/select,\"{path}\"" : $"\"{path}\"",
                UseShellExecute = true
            });
        }
        catch
        {
            // ignore
        }
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(BuildDetailsText());
        }
        catch
        {
            // ignore
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
