using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SkimStats.Views;

public partial class SharePromptWindow : Window
{
    public SharePromptWindow()
    {
        InitializeComponent();
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
