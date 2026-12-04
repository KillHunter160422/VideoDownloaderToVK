using System;
public class YoutubeVideoItem
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public TimeSpan? Duration { get; set; }
    public string ChannelTitle { get; set; } = string.Empty;
    
    public bool IsShort { get; set; }
}