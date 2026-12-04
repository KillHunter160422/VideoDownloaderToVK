using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace VideoDownloader.ViewModels;

public partial class ChannelBindingViewModel : ObservableObject
{

    [ObservableProperty]
    private string _vkGroupId = string.Empty;
    public ObservableCollection<string> YoutubeChannelIds {get; } = new();
    [ObservableProperty]
    private string _newYoutubeChannelId = string.Empty;

    public ChannelBindingViewModel()
    {
        
    }

    public ChannelBindingViewModel(string vkGroupId, IEnumerable<string>? youtubeChannelIds = null)
    {
        VkGroupId = vkGroupId;
        if(youtubeChannelIds != null)
        {
            foreach(var id in youtubeChannelIds)
            {
                YoutubeChannelIds.Add(id);
            }
        }
    }

    [RelayCommand]
    private void AddYoutubeChannel()
    {
        var trimmedId = NewYoutubeChannelId?.Trim();

        if (string.IsNullOrWhiteSpace(trimmedId))
        {
            return;
        }

        if(YoutubeChannelIds.Any(d => d.Equals(trimmedId, System.StringComparison.OrdinalIgnoreCase))){
            NewYoutubeChannelId = string.Empty;
            return;
        }

        YoutubeChannelIds.Add(trimmedId);
        NewYoutubeChannelId = string.Empty;

    }

    [RelayCommand]
    private void MoveYoutubeChannel(string channelId)
    {
        YoutubeChannelIds.Remove(channelId);
    }
}