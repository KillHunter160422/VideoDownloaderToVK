using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

namespace VideoDownloader.Views;

public partial class HomeView : UserControl
{
    public HomeView()
    {
        InitializeComponent();
    }
        private async void VkIdTest_Click(object? sender, RoutedEventArgs e)
    {
        await VkOAuthTest.OpenVkIdAsync();
    }
}