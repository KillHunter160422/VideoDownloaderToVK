using System;
using System.IO;
using System.Text.Json;
using VideoDownloader.Models;

namespace VideoDownloader.Services;

public static class ConfigService
{
    private static readonly string FilePath = AppPaths.ConfigFile;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static void Save(AppConfig config)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.ConfigDirectory);

            var json = JsonSerializer.Serialize(config, JsonOptions);

            File.WriteAllText(FilePath, json);

            Console.WriteLine(
                $"[ConfigService] Конфигурация сохранена: {FilePath}");
        }
        catch (Exception ex)
        {
            Console.WriteLine(
                $"[ConfigService] Ошибка сохранения: {ex}");
        }
    }

    public static AppConfig Load()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.ConfigDirectory);

            if (!File.Exists(FilePath))
            {
                FileLogger.LogInfo(
                    "[ConfigService] Конфигурация не найдена. Создаём новую.");

                var config = new AppConfig();

                Save(config);

                return config;
            }

            var json = File.ReadAllText(FilePath);

            if (string.IsNullOrWhiteSpace(json))
            {
                Console.WriteLine(
                    "[ConfigService] Файл конфигурации пуст. Создаём новую.");

                var config = new AppConfig();

                Save(config);

                return config;
            }

            return JsonSerializer.Deserialize<AppConfig>(
                       json,
                       JsonOptions)
                   ?? new AppConfig();
        }
        catch (Exception ex)
        {
            Console.WriteLine(
                $"[ConfigService] Ошибка загрузки: {ex}");

            return new AppConfig();
        }
    }
}