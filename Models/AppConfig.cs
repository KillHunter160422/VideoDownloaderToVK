using System.Collections.Generic;

namespace VideoDownloader.Models;

public class AppConfig
{
    public List<ChannelBindingDto> Bindings { get; set; } = new();
}