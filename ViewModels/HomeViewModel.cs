using System;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VideoDownloader.Services;

namespace VideoDownloader.ViewModels;

public partial class HomeViewModel : ViewModelBase
{
    private readonly MonitoringService _monitoringService;
    private readonly Action? _navigateToSettings;

    [ObservableProperty]
    private bool _isMonitoringRunning;

    [ObservableProperty]
    private string _statusText = "🔴 Мониторинг остановлен";

    [ObservableProperty]
    private string _timerText = "";

    [ObservableProperty]
    private string _buttonText = "▶ Старт";

    [ObservableProperty]
    private string _buttonBackground = "#4CAF50";

    // Свойства для прогресса скачивания
    [ObservableProperty]
    private string _currentVideoTitle = "";

    [ObservableProperty]
    private double _downloadProgress;

    [ObservableProperty]
    private bool _isDownloading;

    public HomeViewModel() : this(new MonitoringService(), null) { }

    public HomeViewModel(MonitoringService monitoringService, Action? navigateToSettings)
    {
        _monitoringService = monitoringService;
        _navigateToSettings = navigateToSettings;

        // Подписываемся на события MonitoringService
        SubscribeToMonitoringEvents();

        UpdateStatusUI();
    }

    private void SubscribeToMonitoringEvents()
    {
        // Изменение текстового статуса работы
        _monitoringService.StatusChanged += status =>
        {
            Dispatcher.UIThread.Post(() => StatusText = status);
        };

        // Секундный тикер обратного отсчета
        _monitoringService.CountdownTick += remaining =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                TimerText = $"Следующая проверка через: {remaining:mm\\:ss}";
            });
        };

        // Прогресс скачивания роликов
        _monitoringService.DownloadProgressChanged += (title, progress) =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                CurrentVideoTitle = title;
                DownloadProgress = progress;
                
                // Показываем плашку прогресса при скачивании и скрываем по завершении (100%)
                IsDownloading = progress > 0 && progress < 100;
            });
        };
    }

    [RelayCommand]
    private void ToggleMonitoring()
    {
        if (_monitoringService.IsRunning)
        {
             _monitoringService.Stop();
        }
        else
        {
            _monitoringService.Start();
        }

        UpdateStatusUI();
    }

    [RelayCommand]
    private void OpenSettings()
    {
        _navigateToSettings?.Invoke();
    }

    private void UpdateStatusUI()
    {
        IsMonitoringRunning = _monitoringService.IsRunning;

        if (IsMonitoringRunning)
        {
            ButtonText = "⏹ Стоп";
            ButtonBackground = "#E53935"; // Красный цвет
        }
        else
        {
            StatusText = "🔴 Мониторинг остановлен";
            TimerText = string.Empty; // Сбрасываем таймер при остановке
            IsDownloading = false;
            ButtonText = "▶ Старт";
            ButtonBackground = "#4CAF50"; // Зеленый цвет
        }
    }
}