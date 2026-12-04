using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;

namespace VideoDownloader.Services;

public class HistoryService
{
    private static readonly string _filePath = AppPaths.HistoryFile;
       // Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "search_history.json");
    private Dictionary<string, HashSet<string>> _history = new();

    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true, // Красивое форматирование JSON
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All) // Сохранение кириллицы без \uXXXX
    };

    public HistoryService()
    {
        LoadHistory();
    }

    /// <summary>
    /// Загружает историю из файла при старте
    /// </summary>
    private void LoadHistory()
    {
        try
        {
            if (File.Exists(_filePath))
            {
                string json = File.ReadAllText(_filePath);
                var loaded = JsonSerializer.Deserialize<Dictionary<string, HashSet<string>>>(json);
                if (loaded != null)
                {
                    _history = loaded;
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[История] Ошибка загрузки файла истории: {ex.Message}");
            _history = new Dictionary<string, HashSet<string>>();
        }
    }

    /// <summary>
    /// Проверяет, просматривали ли мы уже этот Shorts для указанного канала
    /// </summary>
    public bool IsVideoProcessed(string channelId, string videoId)
    {
        if (_history.TryGetValue(channelId, out var videos))
        {
            return videos.Contains(videoId);
        }
        return false;
    }

    /// <summary>
    /// Добавляет ID видео в историю канала и сохраняет на диск
    /// </summary>
    public void AddVideo(string channelId, string videoId)
    {
        if (!_history.ContainsKey(channelId))
        {
            _history[channelId] = new HashSet<string>();
        }

        if (_history[channelId].Add(videoId))
        {
            SaveHistory();
        }
    }

    /// <summary>
    /// Сохраняет текущее состояние истории в JSON файл
    /// </summary>
    private void SaveHistory()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.HistoryDirectory);

            string json = JsonSerializer.Serialize(
                _history,
                _jsonOptions);

            File.WriteAllText(_filePath, json);
        }
        catch (Exception ex)
        {
            Console.WriteLine(
                $"[История] Ошибка сохранения файла истории: {ex.Message}");
        }
    }
}