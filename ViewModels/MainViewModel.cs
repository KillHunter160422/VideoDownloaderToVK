using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VideoDownloader.Services;

namespace VideoDownloader.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    // Единый экземпляр мониторинга на всё время жизни приложения
    public MonitoringService MonitoringService { get; } = new();

    [ObservableProperty]
    private ViewModelBase _currentPage;

    public MainViewModel()
    {
        // При старте показываем HomeViewModel
        _currentPage = new HomeViewModel(
            MonitoringService,
            OpenSettings
        );
    }

    [RelayCommand]
    public void OpenHome()
    {
        CurrentPage = new HomeViewModel(
            MonitoringService,
            OpenSettings
        );
    }

    [RelayCommand]
    public void OpenSettings()
    {
        CurrentPage = new SettingsViewModel(
            OpenHome
        );
    }

    public void OnAppClosing()
    {
        MonitoringService.Stop();
    }
}
