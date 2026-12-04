using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace VideoDownloader.Services;

public static class YtDlpManager
{

    private static string GetYtDlpPath()
    {
        return RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
            ? AppPaths.YtDlpWindows
            : AppPaths.YtDlpLinux;

    }

    public static string GetPath()
    {
        var path = GetYtDlpPath();

        if (!File.Exists(path))
        {
            throw new FileNotFoundException(
                $"yt-dlp не найден: {path}");
        }

        return path;
    }

}