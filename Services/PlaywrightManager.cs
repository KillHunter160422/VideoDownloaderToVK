using Microsoft.Playwright;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;

namespace VideoDownloader.Services;

public sealed class PlaywrightManager : IAsyncDisposable
{
    private IPlaywright? _playwright;
    private IBrowserContext? _context;
    private IPage? _page;

    private readonly string _profileDirectory;
    private static readonly Random _random = new();

    // По умолчанию браузер работает в фоновом режиме.
    private bool _headless = true;
    public bool IsHeadless => _headless;

    public bool IsInitialized => _context != null;

    public PlaywrightManager()
    {
        _profileDirectory = AppPaths.PlaywrightProfile;
    }

    public async Task InitializeAsync(
        CancellationToken cancellationToken = default)
    {
        if (_context != null)
            return;

        // 1. Определяем каталог приложения.
        string appDirectory = AppContext.BaseDirectory;

        // 2. Указываем Playwright каталог приложения ДО любых операций установки.
        Environment.SetEnvironmentVariable(
            "PLAYWRIGHT_DRIVER_SEARCH_PATH",
            appDirectory);

        Console.WriteLine($"BaseDirectory: {AppContext.BaseDirectory}");
        Console.WriteLine($"CurrentDirectory: {Environment.CurrentDirectory}");

        Console.WriteLine(
            $"[Playwright] Каталог приложения: {appDirectory}");

        Console.WriteLine(
            $"[Playwright] PLAYWRIGHT_DRIVER_SEARCH_PATH: " +
            $"{Environment.GetEnvironmentVariable("PLAYWRIGHT_DRIVER_SEARCH_PATH")}");

        // 3. Формируем путь к Node.js для текущей ОС.
        string platformDirectory =
            OperatingSystem.IsWindows() ? "win32_x64" :
            OperatingSystem.IsLinux() ? "linux-x64" :
            OperatingSystem.IsMacOS() ? "darwin-x64" :
            throw new PlatformNotSupportedException(
                "Эта операционная система не поддерживается Playwright.");

        string nodeFileName =
            OperatingSystem.IsWindows() ? "node.exe" : "node";

        string nodePath = Path.Combine(
            appDirectory,
            ".playwright",
            "node",
            platformDirectory,
            nodeFileName);

        string cliPath = Path.Combine(
            appDirectory,
            ".playwright",
            "package",
            "cli.js");
                                                                            
        // 4. Проверяем наличие файлов драйвера.
        Console.WriteLine($"[Playwright] Node.js: {nodePath}");
        Console.WriteLine(
            $"[Playwright] Node существует: {File.Exists(nodePath)}");

        Console.WriteLine($"[Playwright] CLI: {cliPath}");
        Console.WriteLine(
            $"[Playwright] CLI существует: {File.Exists(cliPath)}");

        if (!File.Exists(nodePath))
        {
            throw new FileNotFoundException(
                "Не найден Node.js для Playwright. Проверьте публикацию приложения.",
                nodePath);
        }

        if (!File.Exists(cliPath))
        {
            throw new FileNotFoundException(
                "Не найден cli.js для Playwright. Проверьте публикацию приложения.",
                cliPath);
        }

        // 5. Проверяем и устанавливаем Chromium.
        await EnsureChromiumInstalledAsync(cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();

        Directory.CreateDirectory(_profileDirectory);

        string modeText = _headless
            ? "Headless (фоновый)"
            : "Headful (видимый)";

        FileLogger.LogInfo(
            $"[Playwright] Запуск браузера в режиме: {modeText}...");

        // 6. Создаём Playwright.
        _playwright ??= await Playwright.CreateAsync();

        // 7. Настраиваем браузер.
        var options = new BrowserTypeLaunchPersistentContextOptions
        {
            Headless = _headless,

            ViewportSize = new ViewportSize
            {
                Width = 1400,
                Height = 900
            },

            Locale = "ru-RU",


        }; 

        // 8. Запускаем браузер с постоянным профилем.
        _context = await _playwright.Firefox
            .LaunchPersistentContextAsync(
                _profileDirectory,
                options);

        // 9. Настраиваем свойство webdriver.
        await _context.AddInitScriptAsync(@"
            Object.defineProperty(navigator, 'webdriver', {
                get: () => undefined
            });
        ");

        // 10. Получаем страницу.
        _page = _context.Pages.Count > 0
            ? _context.Pages[0]
            : await _context.NewPageAsync();

        Console.WriteLine(
            "[Playwright] Браузер успешно запущен.");
    }

    // Проверяет и устанавливает Chromium при необходимости.
    private async Task EnsureChromiumInstalledAsync(
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        Console.WriteLine(
            "[Playwright] Проверка установки Chromium...");

        await Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            Microsoft.Playwright.Program.Main(
                new[] { "install", "firefox" });

        }, cancellationToken);

        Console.WriteLine(
            "[Playwright] Команда установки Chromium выполнена.");
    }

    public async Task<IPage> GetPageAsync(
        CancellationToken cancellationToken = default)
    {
        if (_context == null)
        {
            await InitializeAsync(cancellationToken);
        }

        if (_page == null || _page.IsClosed)
        {
            if (_context == null)
            {
                throw new InvalidOperationException(
                    "Не удалось инициализировать контекст Playwright.");
            }

            _page = _context.Pages.Count > 0
                ? _context.Pages[0]
                : await _context.NewPageAsync();
        }

        return _page;
    }

    public async Task<bool> IsAuthorizedAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            var page = await GetPageAsync(cancellationToken);

            if (!page.Url.Contains("vk.com",
                    StringComparison.OrdinalIgnoreCase) &&
                !page.Url.Contains("vk.ru",
                    StringComparison.OrdinalIgnoreCase))
            {
                await page.GotoAsync(
                    "https://vk.com/",
                    new PageGotoOptions
                    {
                        WaitUntil = WaitUntilState.DOMContentLoaded,
                        Timeout = 15000
                    });
            }

            // Проверяем cookies авторизации.
            var cookies = await _context!.CookiesAsync();

            bool hasAuthCookie = cookies.Any(c =>
                c.Name == "remixsid" ||
                c.Name == "remixnsid");

            if (hasAuthCookie)
                return true;

            // Дополнительная проверка страницы.
            var loginButton = page.Locator(
                "button:has-text('Войти'), a:has-text('Войти')")
                .First;

            bool isLoginButtonVisible =
                await loginButton.IsVisibleAsync();

            return !isLoginButtonVisible;
        }
        catch (Exception ex)
        {
            FileLogger.LogError(
                $"[Playwright] Ошибка проверки авторизации: {ex.Message}");

            return false;
        }
    }

    public async Task WaitForManualLoginAsync(
        CancellationToken cancellationToken = default)
    {
        if (_headless)
        {
            FileLogger.LogInfo(
                "[Playwright] Открываем окно браузера для ручного входа...");

            _headless = false;

            await CloseContextAsync();

            await Task.Delay(1000, cancellationToken);
        }

        var page = await GetPageAsync(cancellationToken);

        Console.WriteLine(
            "[Playwright] Требуется вход в VK.");

        Console.WriteLine(
            "Авторизуйтесь в открывшемся окне браузера.");

        try
        {
            if (!page.Url.Contains("vk.com",
                    StringComparison.OrdinalIgnoreCase) &&
                !page.Url.Contains("vk.ru",
                    StringComparison.OrdinalIgnoreCase))
            {
                await page.GotoAsync(
                    "https://vk.com/",
                    new PageGotoOptions
                    {
                        WaitUntil = WaitUntilState.DOMContentLoaded,
                        Timeout = 30000
                    });
            }
        }
        catch (Exception ex)
        {
            FileLogger.LogError(
                $"[Playwright] Не удалось открыть VK: {ex}");

            FileLogger.LogInfo(
                $"[Playwright] URL страницы: {page.Url}");

            throw;
        }

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var currentPage =
                    await GetPageAsync(cancellationToken);

                var profileLink =
                    currentPage.Locator("#l_pr, #top_profile_link");

                if (await profileLink.CountAsync() > 0 &&
                    await profileLink.First.IsVisibleAsync())
                {
                    FileLogger.LogInfo(
                        "[Playwright] Авторизация VK успешно обнаружена!");

                    await SwitchToHeadlessAsync(
                        cancellationToken);

                    return;
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                FileLogger.LogError(
                    $"[Playwright] Ошибка проверки авторизации: {ex.Message}");
            }

            await Task.Delay(2000, cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    public async Task SwitchToHeadlessAsync(
        CancellationToken cancellationToken = default)
    {
        if (_headless)
            return;

        Console.WriteLine(
            "[Playwright] Перевод браузера в фоновый режим (Headless)...");

        await CloseContextAsync();

        await Task.Delay(1000, cancellationToken);

        _headless = true;

        await InitializeAsync(cancellationToken);
    }
public async Task OpenVisibleBrowserAsync(
    CancellationToken cancellationToken = default)
{
    FileLogger.LogInfo(
        "[Playwright] Запрошен запуск видимого браузера VK.");

    try
    {
        // Если браузер уже видимый — выводим его на передний план.
        if (_context != null && !_headless)
        {
            if (_page != null && !_page.IsClosed)
            {
                await _page.BringToFrontAsync();

                FileLogger.LogInfo(
                    "[Playwright] Существующий браузер выведен на передний план.");

                return;
            }
        }

        // Сначала закрываем старый контекст.
        await CloseContextAsync();

        // ВАЖНО: переключаем режим ДО инициализации.
        _headless = false;

        FileLogger.LogInfo(
            "[Playwright] Запускаем Firefox в видимом режиме.");

        await InitializeAsync(cancellationToken);

        var page = await GetPageAsync(cancellationToken);

        if (!page.Url.Contains(
                "vk.com",
                StringComparison.OrdinalIgnoreCase) &&
            !page.Url.Contains(
                "vk.ru",
                StringComparison.OrdinalIgnoreCase))
        {
            await page.GotoAsync(
                "https://vk.com/",
                new PageGotoOptions
                {
                    WaitUntil = WaitUntilState.DOMContentLoaded,
                    Timeout = 30000
                });
        }

        await page.BringToFrontAsync();

        FileLogger.LogInfo(
            $"[Playwright] Видимый браузер открыт. URL: {page.Url}");
    }
    catch (Exception ex)
    {
        FileLogger.LogError(
            $"[Playwright] Не удалось открыть видимый браузер: {ex}");

        throw;
    }
}
    private async Task CloseContextAsync()
    {
        try
        {
            if (_page != null && !_page.IsClosed)
            {
                await _page.CloseAsync();
            }

            if (_context != null)
            {
                await _context.CloseAsync();
            }
        }
        catch (Exception ex)
        {
            FileLogger.LogError(
                $"[Playwright] Ошибка закрытия браузера: {ex.Message}");
        }
        finally
        {
            _page = null;
            _context = null;
        }
    }

    public static async Task RandomDelayAsync(
        int minMs = 1000,
        int maxMs = 2500,
        CancellationToken cancellationToken = default)
    {
        if (minMs < 0 || maxMs <= minMs)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxMs),
                "maxMs должен быть больше minMs, а minMs не может быть отрицательным.");
        }

        int delay = _random.Next(minMs, maxMs);

        await Task.Delay(delay, cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await CloseContextAsync();

        _playwright?.Dispose();
        _playwright = null;
    }
}