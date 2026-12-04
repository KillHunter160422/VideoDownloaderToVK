using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace VideoDownloader.Services;

public class YoutubeService
{
    public async Task DownloadVideoAsync(
        string videoId,
        string outputFilePath,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var dir = Path.GetDirectoryName(outputFilePath);

        if (!string.IsNullOrEmpty(dir) &&
            !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        if (File.Exists(outputFilePath))
        {
            File.Delete(outputFilePath);
        }

        var videoUrl =
            $"https://www.youtube.com/shorts/{videoId}";

        var ytDlpPath = YtDlpManager.GetPath();
        // Устанавливаем через тренарный оператор какую дирректорию использовать для скачивания видео.
        var toolsDirectory =
            RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                ? AppPaths.WindowsToolsDirectory
                : AppPaths.LinuxToolsDirectory;
        // Обработка видео.
        var ffmpegExecutable =
            RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                ? AppPaths.FfmpegWindows
                : AppPaths.FfmpegLinux;

        if (!File.Exists(ffmpegExecutable))
        {
            throw new FileNotFoundException(
                $"FFmpeg не найден: {ffmpegExecutable}");
        }
        // Ну тут проверка на ОС + Установка прав для FFmpeg и YtDlpPath
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            try
            {
                Process.Start(
                    "chmod",
                    $"+x \"{ffmpegExecutable}\"")
                    ?.WaitForExit();
            }
            catch
            {
            }

            try
            {
                Process.Start(
                    "chmod",
                    $"+x \"{ytDlpPath}\"")
                    ?.WaitForExit();
            }
            catch
            {
            }
        }
        // Ну полюбил я тренарные операторы что поделать. Нужно для Deno!
        var denoExecutable = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
            ? AppPaths.DenoWindows
            : "";
        // Ну это можно было не сделать в аргументах, просто так надо поверьте.
        var denoArguments =
        RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
            ? $"--js-runtimes \"deno:{denoExecutable}\" "
            : "";
        // Тут в аргументы мы берем куки из браузера, фильтрация на 180с, минимум 720р, слияние в .mp4 FFmpeg`е
        var arguments =
            $"--remote-components ejs:github " +
            denoArguments +
            $"--cookies-from-browser firefox " +
            $"--match-filter \"duration <= 180\" " +
            $"-f \"bestvideo[height>=720][height<=1080][vcodec^=avc1]+bestaudio\" " +
            $"--merge-output-format mp4 " +
            $"--ffmpeg-location \"{ffmpegExecutable}\" " +
            $"--no-playlist " +
            $"--newline " +
            $"-o \"{outputFilePath}\" " +
            $"\"{videoUrl}\"";

        var startInfo = new ProcessStartInfo
        {
            FileName = ytDlpPath,
            Arguments = arguments,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = toolsDirectory
        };

        using var process = new Process
        {
            StartInfo = startInfo
        };

        process.OutputDataReceived += (sender, e) =>
        {
            if (string.IsNullOrWhiteSpace(e.Data))
                return;

            FileLogger.LogInfo($"[yt-dlp] {e.Data}");

            ParseProgress(e.Data, progress);
        };

        process.ErrorDataReceived += (sender, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
            {
                FileLogger.LogInfo(
                    $"[yt-dlp err] {e.Data}");
            }
        };

        try
        {
            process.Start();

            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            await process.WaitForExitAsync(
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!process.HasExited)
                    process.Kill(true);
            }
            catch
            {
            }

            FileLogger.LogInfo(
                "[YoutubeService] Загрузка отменена.");

            throw;
        }
        catch (Exception ex)
        {
            FileLogger.LogError(
                $"[YoutubeService] Ошибка запуска yt-dlp: {ex.Message}");

            throw;
        }

        if (process.ExitCode != 0)
        {
            FileLogger.LogInfo(
                $"[YoutubeService] yt-dlp завершился с кодом {process.ExitCode}.");

            return;
        }

        if (!File.Exists(outputFilePath))
        {
            FileLogger.LogInfo(
                $"[YoutubeService] Shorts не скачан: {videoId}");

            return;
        }
        // Это в основном дебаг часть, но вдруг такая же проблема случиться у пользователя.
        progress?.Report(1.0);
        FileLogger.LogInfo(
        $" Файл после yt-dlp: {outputFilePath}");

        FileLogger.LogInfo(
        $"Существует: {File.Exists(outputFilePath)}");

        if (File.Exists(outputFilePath))
        {
        var debugInfo = new FileInfo(outputFilePath);

        FileLogger.LogInfo(
            $"[DEBUG] Размер: {debugInfo.Length} bytes");

        FileLogger.LogInfo(
            $"[DEBUG] Полный путь: {debugInfo.FullName}");
        }


        var fileInfo = new FileInfo(outputFilePath);

        FileLogger.LogInfo(
            $"[YoutubeService] Shorts успешно скачан: " +
            $"{fileInfo.Length / 1024.0 / 1024.0:F2} MB");
    }

    private static void ParseProgress(
        string line,
        IProgress<double>? progress)
    {
        if (progress == null)
            return;

        var percentIndex =
            line.IndexOf('%');

        if (percentIndex <= 0)
            return;

        var start = percentIndex - 1;

        while (start >= 0 &&
               (char.IsDigit(line[start]) ||
                line[start] == '.'))
        {
            start--;
        }

        start++;

        if (start >= percentIndex)
            return;

        var valueText =
            line.Substring(
                start,
                percentIndex - start);

        if (double.TryParse(
                valueText,
                System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture,
                out var percent))
        {
            progress.Report(
                Math.Clamp(percent / 100.0, 0.0, 1.0));
        }
        
    }
}
