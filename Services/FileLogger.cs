using System;
using System.IO;

namespace VideoDownloader.Services;

public static class FileLogger
{
    private static readonly object LockObj = new();
    
    private static readonly string LogsDir = AppPaths.LogsDirectory;

    public static void LogInfo(string message) => Log("INFO", message);
    
    public static void LogError(string message, Exception? ex = null) 
        => Log("ERROR", ex != null ? $"{message}\nИсключение: {ex}" : message);

    private static void Log(string level, string message)
    {
        try
        {
            if (!Directory.Exists(LogsDir))
            {
                Directory.CreateDirectory(LogsDir);
            }

            // Имя файла формируется по дате (один файл на весь день)
            string fileName = $"{DateTime.Now:yyyy-MM-dd}.log";
            string logFilePath = Path.Combine(LogsDir, fileName);

            // Форматирование записи с разделителем
            string formattedEntry = 
                $"----------------------------------------\n" +
                $"[{DateTime.Now:HH:mm:ss}] [{level}]\n" +
                $"{message}\n";

            lock (LockObj)
            {
                File.AppendAllText(logFilePath, formattedEntry);
            }
        }
        catch
        {
            // Игнорируем ошибки записи в лог, чтобы приложение не падало
        }
    }
}