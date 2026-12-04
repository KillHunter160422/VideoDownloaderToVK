using System;
using System.IO;
using System.Runtime.InteropServices;

// Для работы с путями видеоплатформы Арттт31)
public static class AppPaths
{
    public static string AppData =>
        RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
            ? Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData),
                "VideoDownloaderAK")
            : Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.UserProfile),
                ".local",
                "share",
                "VideoDownloaderAK");

    public static string ConfigDirectory =>
        Path.Combine(AppData, "Config");

    public static string ConfigFile =>
        Path.Combine(ConfigDirectory, "config.json");

    public static string HistoryDirectory =>
        Path.Combine(AppData, "History");

    public static string HistoryFile =>
        Path.Combine(HistoryDirectory, "search_history.json");

    public static string ProcessedFile =>
        Path.Combine(HistoryDirectory, "processed.json");

    public static string LogsDirectory =>
        Path.Combine(AppData, "Logs");
    
    public static string Screenshots =>
        Path.Combine(AppPaths.LogsDirectory, "Screenshots");
    
    public static string DownloadsDirectory =>
    Path.Combine(AppData, "Downloads");

    public static string PlaywrightProfile =>
        Path.Combine(AppData, "PlaywrightProfile");




    public static string ApplicationDirectory =>
        AppContext.BaseDirectory;

    public static string ToolsDirectory =>
        Path.Combine(ApplicationDirectory, "tools");

    public static string WindowsToolsDirectory =>
        Path.Combine(ToolsDirectory, "windows");

    public static string LinuxToolsDirectory =>
        Path.Combine(ToolsDirectory, "linux");

    public static string YtDlpWindows =>
        Path.Combine(WindowsToolsDirectory, "yt-dlp.exe");
    public static string YtDlpLinux =>
    Path.Combine(LinuxToolsDirectory, "yt-dlp_linux");

    public static string FfmpegWindows =>
        Path.Combine(WindowsToolsDirectory, "ffmpeg.exe");
    public static string FfmpegLinux =>
        Path.Combine(LinuxToolsDirectory, "ffmpeg");

    public static string DenoWindows =>
        Path.Combine(WindowsToolsDirectory, "deno.exe");
}