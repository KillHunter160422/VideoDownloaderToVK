using System.Collections.Generic;

namespace VideoDownloader.Models;

public class ChannelBindingDto
{
    public string VkGroupId { get; set; } = string.Empty;
    public List<string> YoutubeChannelIds { get; set; } = new();
}