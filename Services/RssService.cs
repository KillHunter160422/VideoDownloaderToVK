using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using VideoDownloader.Models;

namespace VideoDownloader.Services;

public class RssService
{
    private static readonly HttpClient HttpClient = new();

    /// <summary>
    /// Получение списка последних видео с YouTube-канала через его RSS-ленту
    /// </summary>
    /// <param name="channelId">ID канала (начинается на UC...)</param>
    public async Task<List<YoutubeVideoItem>> GetChannelVideosViaRssAsync(
        string channelId, 
        CancellationToken cancellationToken = default)
    {
        var videos = new List<YoutubeVideoItem>();

        if (string.IsNullOrWhiteSpace(channelId))
            return videos;

        var rssUrl = $"https://www.youtube.com/feeds/videos.xml?channel_id={channelId.Trim()}";

        try
        {
            using var responseStream = await HttpClient.GetStreamAsync(rssUrl, cancellationToken);
            var doc = await XDocument.LoadAsync(responseStream, LoadOptions.None, cancellationToken);

            XNamespace atom = "http://www.w3.org/2005/Atom";
            XNamespace yt = "http://www.youtube.com/xml/schemas/2015";

            var entries = doc.Root?.Elements(atom + "entry");
            if (entries == null) return videos;

            var channelTitle = doc.Root?.Element(atom + "title")?.Value ?? string.Empty;

            foreach (var entry in entries)
            {
                var videoId = entry.Element(yt + "videoId")?.Value;
                var title = entry.Element(atom + "title")?.Value;
                var link = entry.Element(atom + "link")?.Attribute("href")?.Value;

                if (!string.IsNullOrEmpty(videoId))
                {
                    videos.Add(new YoutubeVideoItem
                    {
                        Id = videoId,
                        Title = title ?? string.Empty,
                        Url = link ?? $"https://www.youtube.com/watch?v={videoId}",
                        ChannelTitle = channelTitle
                    });
                }
            }
        }
        catch (Exception ex)
        {
            FileLogger.LogError($"Ошибка при получении RSS для канала {channelId}: {ex.Message}");
        }

        return videos;
    }
    // Эта проверка оказалась не нужной, но оставил ее на всякий. Если что я вижу твою злость друг)
    public async Task<bool> CheckIsShortAsync(string videoId, CancellationToken cancellationToken = default)
{
    try
    {
        using var request = new HttpRequestMessage(HttpMethod.Head, $"https://www.youtube.com/shorts/{videoId}");
        using var response = await HttpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        
        // Если URL остался /shorts/ - это Shorts. Если был редирект на /watch - это обычное видео.
        return response.RequestMessage?.RequestUri?.AbsolutePath.StartsWith("/shorts/", StringComparison.OrdinalIgnoreCase) ?? false;
    }
    catch
    {
        return false;
    }
}
}