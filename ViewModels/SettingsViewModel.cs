using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VideoDownloader.Models;
using VideoDownloader.Services;

namespace VideoDownloader.ViewModels;

public partial class SettingsViewModel : ViewModelBase
{
    public string Title => "Настройки аккаунтов ВК";

    public ObservableCollection<ChannelBindingViewModel> Bindings { get; } = new();

    private readonly Action? _navigateToHome;

    // Новое поле для токена ВК
    [ObservableProperty]
    private string _vkAccessToken = string.Empty;

    private string _statusMessage = string.Empty;
    private bool _isStatusVisible;

    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    public bool IsStatusVisible
    {
        get => _isStatusVisible;
        set => SetProperty(ref _isStatusVisible, value);
    }

    public SettingsViewModel(Action? navigateToHome = null)
    {
        _navigateToHome = navigateToHome;
        LoadConfig();
    }

    private void LoadConfig()
    {
        var config = ConfigService.Load();


        // Загружаем связки
        Bindings.Clear();
        foreach (var dto in config.Bindings)
        {
            Bindings.Add(new ChannelBindingViewModel(dto.VkGroupId, dto.YoutubeChannelIds));
        }

        // Если список пуст — создаем 1 пустую строку
        if (Bindings.Count == 0)
        {
            Bindings.Add(new ChannelBindingViewModel());
        }
    }

    [RelayCommand]
    private async Task SaveConfigAsync()
    {
        foreach (var binding in Bindings)
        {
            binding.VkGroupId = binding.VkGroupId?.Trim() ?? string.Empty;
        }

        // Сохраняем всё вместе (токен + связки)
        SaveToDisk();

        StatusMessage = "Настройки сохранены!";
        IsStatusVisible = true;

        await Task.Delay(3000);
        IsStatusVisible = false;
    }

    [RelayCommand]
    private void AddBinding()
    {
        Bindings.Add(new ChannelBindingViewModel());
    }

    [RelayCommand]
    private void MoveBinding(ChannelBindingViewModel item)
    {
        Bindings.Remove(item);
        SaveToDisk(); // Сохраняем актуальный список после удаления
    }
    [RelayCommand]
    private void OpenHome()
    {
        _navigateToHome?.Invoke();
    }

    // Вспомогательный метод сохранения объекта AppConfig
    private void SaveToDisk()
    {
        var config = new AppConfig
        {
            Bindings = Bindings.Select(b => new ChannelBindingDto
            {
                VkGroupId = b.VkGroupId,
                YoutubeChannelIds = b.YoutubeChannelIds.ToList()
            }).ToList()
        };

        ConfigService.Save(config);
    }
}