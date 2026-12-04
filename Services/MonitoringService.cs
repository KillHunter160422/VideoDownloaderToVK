using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Net.Http;
using VideoDownloader.Models;

namespace VideoDownloader.Services;

public class MonitoringService
{
    private readonly RssService _rssService = new();
    private readonly YoutubeService _youtubeService = new();
    private readonly PlaywrightManager _playwrightManager;
    private readonly VkService _vkService;
    private readonly HistoryService _historyService = new();

    private Dictionary<string, List<string>> _processedHistory = new();
    private readonly HashSet<string> _processedVideoKeys = new();
    private Task _monitoringTask = Task.CompletedTask;

    private static readonly string ProcessedCacheFile = AppPaths.ProcessedFile;

    private CancellationTokenSource? _cts;

    public bool IsRunning => _cts != null && !_cts.IsCancellationRequested;

    public event Action<string, double>? DownloadProgressChanged;
    public event Action<string>? StatusChanged;
    public event Action<TimeSpan>? CountdownTick;

    public MonitoringService()
    {
        _playwrightManager = new PlaywrightManager();
        _vkService = new VkService(_playwrightManager);
        LoadProcessedHistory();
    }

    // Конструктор для DI контейнеров
    public MonitoringService(VkService vkService)
    {
        _vkService = vkService;
        _playwrightManager = new PlaywrightManager();
        LoadProcessedHistory();
    }

    public void Start()
    {
        if (IsRunning)
            return;

        _cts = new CancellationTokenSource();
        _monitoringTask = Task.Run(() => StartMonitoringLoopAsync(_cts.Token));
    }

public async Task Stop()
{
    var cts = _cts;

    if (cts == null)
    {
        FileLogger.LogInfo("[Мониторинг] Служба уже остановлена.");
    }
    else
    {
        StatusChanged?.Invoke("Остановка службы...");
        FileLogger.LogInfo("[Мониторинг] Запрашиваем остановку...");

        cts.Cancel();

        try
        {
            await _monitoringTask;
            FileLogger.LogInfo("[Мониторинг] Фоновая задача завершена.");
        }
        catch (OperationCanceledException)
        {
            FileLogger.LogInfo("[Мониторинг] Задача отменена.");
        }
        catch (Exception ex)
        {
            FileLogger.LogError($"[Мониторинг] Ошибка остановки: {ex}");
        }
        finally
        {
            if (ReferenceEquals(_cts, cts))
                _cts = null;

            cts.Dispose();
        }
    }

    try
    {
        StatusChanged?.Invoke("Открытие браузера VK...");
        FileLogger.LogInfo("[Мониторинг] Запускаем видимый браузер...");

        await _playwrightManager.OpenVisibleBrowserAsync(
            CancellationToken.None);

        StatusChanged?.Invoke("🔴 Мониторинг остановлен");
        FileLogger.LogInfo("[Мониторинг] Видимый браузер запущен.");
    }
    catch (Exception ex)
    {
        FileLogger.LogError(
            $"[Ошибка открытия видимого браузера] {ex}");

        StatusChanged?.Invoke("Ошибка открытия браузера. Проверь лог.");
    }
}    private async Task StartMonitoringLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            // Проверки перед началом работы мониторинга.
            StatusChanged?.Invoke("Проверка подключения...");
            await EnsureInternetConnectionAsync(cancellationToken);

            StatusChanged?.Invoke("Инициализация браузера...");
            await _playwrightManager.InitializeAsync(cancellationToken);
            if (!_playwrightManager.IsHeadless)
            {
                await _playwrightManager.SwitchToHeadlessAsync(
                    cancellationToken);
            }
            if (!await _playwrightManager.IsAuthorizedAsync(cancellationToken))
            {
                StatusChanged?.Invoke("Ожидание авторизации VK...");
                await _playwrightManager.WaitForManualLoginAsync(cancellationToken);
            }

            while (!cancellationToken.IsCancellationRequested)
            {
                Console.WriteLine("=== НАЧАЛО ПРОВЕРКИ ===");

                StatusChanged?.Invoke("Проверка новых видео...");
                await EnsureInternetConnectionAsync(cancellationToken);
                await CheckAllBindingsAsync(cancellationToken);
                Console.WriteLine("=== ПРОВЕРКА ЗАВЕРШЕНА ===");

                StatusChanged?.Invoke("🟢 Мониторинг активен (пауза)");
                FileLogger.LogInfo("Мониторинг приостановлен на 1 час.");

                var endTime = DateTime.Now.AddHours(1);
                using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));

                while (DateTime.Now < endTime)
                {
                    CountdownTick?.Invoke(endTime - DateTime.Now);
                    await timer.WaitForNextTickAsync(cancellationToken);
                }
            }
        }
        catch (HttpRequestException ex)
        {
            StatusChanged?.Invoke("⚠️ Ошибка сети");
            FileLogger.LogError($"[Ошибка сети] Потеряно соединение в ходе работы: {ex.Message}");
        }
        catch (OperationCanceledException)
        {
            StatusChanged?.Invoke("🔴 Мониторинг остановлен");
            FileLogger.LogInfo("[Мониторинг] Работа остановлена пользователем.");
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke("⚠️ Ошибка мониторинга");
            FileLogger.LogError($"[Мониторинг] Критическая ошибка: {ex}");
        }
    }

    public async Task CheckAllBindingsAsync(CancellationToken cancellationToken = default)
    {
        var config = ConfigService.Load();

        if (config.Bindings != null)
        {
            foreach (var binding in config.Bindings)
            {
                FileLogger.LogInfo(
                    $"BINDING: VK={binding.VkGroupId}, " +
                    $"YT={binding.YoutubeChannelIds?.Count ?? 0}");
            }
        }

        if (config.Bindings == null || config.Bindings.Count == 0)
        {
            FileLogger.LogInfo("[Мониторинг] Нет настроенных связок.");
            return;
        }

        foreach (var binding in config.Bindings)
        {
            if (cancellationToken.IsCancellationRequested)
                break;

            if (binding.YoutubeChannelIds == null || binding.YoutubeChannelIds.Count == 0 ||
                string.IsNullOrWhiteSpace(binding.VkGroupId))
            {
                continue;
            }

            var groupId = NormalizeGroupId(binding.VkGroupId);
            FileLogger.LogInfo($"[VK группа] {groupId}");

            // Получаем RSS со всех каналов
            var rssTasks = binding.YoutubeChannelIds
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(channelId => _rssService.GetChannelVideosViaRssAsync(channelId.Trim(), cancellationToken));

            var results = await Task.WhenAll(rssTasks);

            var allVideos = results
                .SelectMany(x => x)
                .GroupBy(x => x.Id)
                .Select(x => x.First())
                .ToList();

            FileLogger.LogInfo($"[Мониторинг] Получено видео: {allVideos.Count}");

            foreach (var video in allVideos)
            {
                if (cancellationToken.IsCancellationRequested)
                    break;

                // Пропускаем только видео, уже опубликованные
                // в конкретную VK-группу.
                var processedKey = CreateProcessedKey(video.Id, groupId);

                if (_processedVideoKeys.Contains(processedKey))
                {
                    _historyService.AddVideo(video.ChannelTitle, video.Id);
                    continue;
                }

                // История обнаруженных видео не блокирует повторную обработку.
                _historyService.AddVideo(video.ChannelTitle, video.Id);

                FileLogger.LogInfo(
                    $"[Новое видео] {video.Title} | YouTube: {video.Id} | VK группа: {groupId}");

                try
                {
                    var downloadsDirectory = Path.Combine(
                        AppPaths.DownloadsDirectory,
                        groupId);

                    Directory.CreateDirectory(downloadsDirectory);

                    var filePath = Path.Combine(
                        downloadsDirectory,
                        $"{video.Id}.mp4");

                    // Скачиваем, если файл отсутствует или пустой.
                    if (!File.Exists(filePath) || new FileInfo(filePath).Length == 0)
                    {
                        // Удаляем повреждённый или пустой файл перед повторной попыткой.
                        if (File.Exists(filePath))
                            File.Delete(filePath);

                        FileLogger.LogInfo($"[Скачивание] {video.Id}");

                        var progress = new Progress<double>(percent =>
                        {
                            StatusChanged?.Invoke($"Скачивание {video.Id}");
                            DownloadProgressChanged?.Invoke(video.Title, percent * 100);
                        });

                        await _youtubeService.DownloadVideoAsync(
                            video.Id,
                            filePath,
                            progress,
                            cancellationToken);
                    }

                    // Проверяем, что файл действительно скачан.
                    if (!File.Exists(filePath) || new FileInfo(filePath).Length == 0)
                    {
                        FileLogger.LogError(
                            $"[Ошибка] Файл {video.Id} не скачался или пуст.");

                        continue;
                    }

                    // Публикуем VK Клип.
                    StatusChanged?.Invoke($"Загрузка клипа {video.Id} в VK...");
                    FileLogger.LogInfo($"[VK] Загружаем видео {video.Id}...");

                    var uploaded = await _vkService.UploadClipAsync(
                        groupId,
                        filePath,
                        cancellationToken);

                    if (uploaded)
                    {
                        FileLogger.LogInfo($"[Успех] {video.Id} опубликован.");

                        // Записываем только после успешной публикации.
                        AddProcessedRecord(video.Id, groupId);
                    }
                    else
                    {
                        FileLogger.LogError(
                            $"[VK] Ошибка публикации {video.Id}.");
                    }
                }

                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    FileLogger.LogError(
                        $"[Ошибка обработки {video.Id}] {ex.Message}");
                }
            }       
        }
    }

    // !!! Вспомогательные функции нужно перенести в отдельные папки !!!

    // Создание что-то наподобие словаря(Ключ:Значение)
    private static string CreateProcessedKey(string videoId, string vkGroupId)
    {
        return $"{videoId}:{vkGroupId}";
    }

    // Здесь если есть ненужные символы об которые я обжогся, мы удаляем. Но лучше было через Regex.
    private static string NormalizeGroupId(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        return value.Trim().TrimStart('-').TrimEnd('.');
    }

    // Добавление записи в processed.json. Можно было бы положить в HistoryService, но я ленивая жопа))
    private void AddProcessedRecord(string videoId, string vkGroupId)
    {
        var key = CreateProcessedKey(videoId, vkGroupId);
        _processedVideoKeys.Add(key);

        if (!_processedHistory.ContainsKey(vkGroupId))
        {
            _processedHistory[vkGroupId] = new List<string>();
        }

        if (!_processedHistory[vkGroupId].Contains(videoId))
        {
            _processedHistory[vkGroupId].Add(videoId);
            SaveProcessedHistory();
        }
    }
    // Проверка на интернет.
    private async Task<bool> IsInternetAvailableAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            using var client = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(5)
            };

            using var response = await client.GetAsync(
                "https://www.google.com/generate_204",
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);

            return response.IsSuccessStatusCode;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return false;
        }
    }
    // Проверка на возврат интернета
    private async Task EnsureInternetConnectionAsync(
        CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            if (await IsInternetAvailableAsync(cancellationToken))
            {
                return;
            }

            StatusChanged?.Invoke("⚠️ Нет подключения к интернету");
            FileLogger.LogError(
                "[Сеть] Подключение к интернету отсутствует. Повторная проверка через 10 секунд.");

            await Task.Delay(
                TimeSpan.FromSeconds(10),
                cancellationToken);
        }
    }

    // Ну я ленивая жопа, прости меня будущий я или другой программист.
    private void LoadProcessedHistory()
    {
        if (!File.Exists(ProcessedCacheFile))
            return;

        try
        {
            var json = File.ReadAllText(ProcessedCacheFile);

            // 1. Пробуем загрузить в новом формате Dictionary<VkGroupId, List<VideoId>>
            var history = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(json);

            if (history != null)
            {
                _processedHistory = history;
                _processedVideoKeys.Clear();

                foreach (var (groupId, videoIds) in _processedHistory)
                {
                    foreach (var videoId in videoIds)
                    {
                        var key = CreateProcessedKey(videoId, groupId);
                        _processedVideoKeys.Add(key);
                    }
                }
            }

            FileLogger.LogInfo($"[История] Загружено записей: {_processedVideoKeys.Count}");
        }
        catch
        {
            // Обратная совместимость: если файл остался в старом формате List<string>, но врят ли это будет. На всякий случай оставлено
            try
            {
                var json = File.ReadAllText(ProcessedCacheFile);
                var oldList = JsonSerializer.Deserialize<List<string>>(json);

                if (oldList != null)
                {
                    foreach (var key in oldList)
                    {
                        if (string.IsNullOrWhiteSpace(key)) continue;

                        _processedVideoKeys.Add(key);
                        var parts = key.Split(':');
                        if (parts.Length == 2)
                        {
                            var videoId = parts[0];
                            var groupId = parts[1];

                            if (!_processedHistory.ContainsKey(groupId))
                                _processedHistory[groupId] = new List<string>();

                            if (!_processedHistory[groupId].Contains(videoId))
                                _processedHistory[groupId].Add(videoId);
                        }
                    }

                    // Пересохраняем сразу в новый формат
                    SaveProcessedHistory();
                }

                FileLogger.LogInfo($"[История] Мигрировано и загружено старых записей: {_processedVideoKeys.Count}");
            }
            catch (Exception ex)
            {
                FileLogger.LogError($"[История] Ошибка загрузки: {ex.Message}");
            }
        }
    }
    // Ну естественно сохранение.
    private void SaveProcessedHistory()
    {
        try
        {
            var json = JsonSerializer.Serialize(
                _processedHistory,
                new JsonSerializerOptions { WriteIndented = true });

            File.WriteAllText(ProcessedCacheFile, json);
        }
        catch (Exception ex)
        {
            FileLogger.LogError($"[История] Ошибка сохранения: {ex.Message}");
        }
    }
}