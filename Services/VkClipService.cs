using Microsoft.Playwright;
using System;
using System.IO;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace VideoDownloader.Services;

public sealed class VkService
{
    private const string HideChatCss =
        "aside.FCPanel, section#FCWindow, section.FCWindow { display: none !important; }";

    private readonly PlaywrightManager _playwrightManager;


     public VkService() : this(new PlaywrightManager())
    {
    }
    
    public VkService(PlaywrightManager playwrightManager)
    {
        _playwrightManager = playwrightManager;
    }

    public async Task<bool> UploadClipAsync(
        string groupId,
        string filePath,
        CancellationToken cancellationToken = default)
    {
        groupId = NormalizeGroupId(groupId);

        if (!long.TryParse(groupId, out var numericGroupId) || numericGroupId <= 0)
        {
            FileLogger.LogError($"[VkService] Некорректный VkGroupId: {groupId}");
            return false;
        }

        if (!File.Exists(filePath) || new FileInfo(filePath).Length == 0)
        {
            FileLogger.LogError($"[VkService] Файл отсутствует или имеет нулевой размер: {filePath}");
            return false;
        }

        IPage? page = null;

        try
        {
            // Проверяем авторизацию перед получением страницы
            if (!await _playwrightManager.IsAuthorizedAsync(cancellationToken))
            {
                await _playwrightManager.WaitForManualLoginAsync(cancellationToken);
            }

            // Получаем живую страницу и надеемся на нее.
            page = await _playwrightManager.GetPageAsync(cancellationToken);

            // Скрываем мини-чат ВК при каждой загрузке потому что он заебал вылезать при публикации. 
            // Селекторы могут со временем поменяться, но этот вроде уже 3 год живет.
            await page.AddInitScriptAsync(@"(() => {
                const css = 'aside.FCPanel, section#FCWindow, section.FCWindow { display: none !important; }';
                const ensure = () => {
                    const root = document.head || document.documentElement;
                    if (!root) return;
                    if (document.getElementById('__hide_fc')) return;
                    const s = document.createElement('style');
                    s.id = '__hide_fc';
                    s.textContent = css;
                    root.appendChild(s);
                };
                ensure();
                setInterval(ensure, 300);
                })();");

            var groupUrl = $"https://vk.com/club{numericGroupId}";
            FileLogger.LogInfo($"[VkService] Открываем группу: {groupUrl}");

            await page.GotoAsync(groupUrl, new PageGotoOptions
            {
                WaitUntil = WaitUntilState.DOMContentLoaded,
                Timeout = 60000
            });

            // Страховка: стиль сразу, не дожидаясь init-скрипта(Ну ИИ понятно же)
            await page.AddStyleTagAsync(new PageAddStyleTagOptions { Content = HideChatCss });

            await PlaywrightManager.RandomDelayAsync(1500, 3000, cancellationToken);
            await page.Mouse.WheelAsync(0, 300);
            await PlaywrightManager.RandomDelayAsync(400, 800, cancellationToken);

            // Название сообщества, не охото на личную страницу.
            string targetGroupName = string.Empty;
            try
            {
                var h1Heading = page.Locator("h1").First;
                if (await h1Heading.IsVisibleAsync())
                {
                    targetGroupName = (await h1Heading.InnerTextAsync())?.Trim() ?? string.Empty;
                    FileLogger.LogInfo($"[VkService] Целевое сообщество: '{targetGroupName}'");
                }
            }
            catch (Exception ex)
            {
                FileLogger.LogError($"[VkService] Не удалось определить название группы: {ex.Message}");
            }

            // Меню "Создать"
            var createButtonContent = page.Locator(".vkuiButton__content:has-text('Создать')").Last;

            await createButtonContent.WaitForAsync(new LocatorWaitForOptions
            {
                State = WaitForSelectorState.Visible,
                Timeout = 15000
            });
            // Скрол для того чтобы точно выбрать "Клип". И рандом задержка для имитации человека. 
            await createButtonContent.ScrollIntoViewIfNeededAsync();
            await PlaywrightManager.RandomDelayAsync(400, 700, cancellationToken);
            await createButtonContent.ClickAsync();

            await PlaywrightManager.RandomDelayAsync(800, 1500, cancellationToken);

            // Пункт "Клип"
            var clipOption = page.GetByText("Клип", new PageGetByTextOptions { Exact = true });

            await clipOption.First.WaitForAsync(new LocatorWaitForOptions
            {
                State = WaitForSelectorState.Visible,
                Timeout = 30000
            });

            await clipOption.First.ClickAsync();

            await PlaywrightManager.RandomDelayAsync(1000, 2000, cancellationToken);

            // Автор клипа для выбора его, а не личной страницы.
            if (!string.IsNullOrWhiteSpace(targetGroupName))
            {
                try
                {
                    var currentAuthorSelector = page.Locator("div[role='button'], button").Filter(new LocatorFilterOptions
                    {
                        Has = page.Locator("img")
                    }).First;

                    if (await currentAuthorSelector.IsVisibleAsync())
                    {
                        var currentAuthorText = await currentAuthorSelector.InnerTextAsync();

                        if (!currentAuthorText.Contains(targetGroupName, StringComparison.OrdinalIgnoreCase))
                        {
                            await currentAuthorSelector.ClickAsync();
                            await PlaywrightManager.RandomDelayAsync(800, 1200, cancellationToken);

                            var targetOption = page.GetByText(targetGroupName, new PageGetByTextOptions { Exact = true }).First;

                            if (await targetOption.IsVisibleAsync())
                            {
                                await targetOption.ClickAsync();
                            }
                            else
                            {
                                FileLogger.LogError($"[VkService] Не удалось найти '{targetGroupName}' в списке авторов.");
                            }
                        }
                        else
                        {
                            FileLogger.LogInfo($"[VkService] Автор изначально выбран верно: '{targetGroupName}'");
                        }
                    }
                }
                catch (Exception ex)
                {
                    FileLogger.LogError($"[VkService] Ошибка при переключении автора: {ex.Message}");
                }
            }

            // Передача видеофайла, надеемся на лучшее где библия C# программиста
            FileLogger.LogInfo("[VkService] Передаем видеофайл...");

            var fileInput = page.Locator("input[type='file'][accept*='video'], input[type='file'][accept*='mp4']").First;

            if (await fileInput.CountAsync() == 0)
            {
                fileInput = page.Locator("input[type='file']").Last;
            }

            await fileInput.WaitForAsync(new LocatorWaitForOptions
            {
                State = WaitForSelectorState.Attached,
                Timeout = 30000
            });

            await fileInput.SetInputFilesAsync(filePath);
            FileLogger.LogInfo("[VkService] Видеофайл успешно передан.");

            // Тумблер "Опубликовать в истории": ждём, пока форма дорисуется, и выключаем. Мне не охото в Истории публиковать
            await DisableStoryToggleAsync(page, 30000, cancellationToken);

            // Ожидание обработки и публикация
            FileLogger.LogInfo("[VkService] Ожидаем обработку и публикацию видео ВКонтакте...");

            var publishButton = page.GetByTestId("clips-uploadForm-publish-button");
            var successToast = page.Locator("text=Клип опубликован");

            var timeout = TimeSpan.FromMinutes(4);
            var startTime = DateTime.UtcNow;
            bool isPublished = false;

            while (DateTime.UtcNow - startTime < timeout)
            {
                if (await successToast.CountAsync() > 0 && await successToast.First.IsVisibleAsync())
                {
                    FileLogger.LogInfo("[VkService] Обнаружено уведомление 'Клип опубликован'.");
                    isPublished = true;
                    break;
                }

                if (await publishButton.CountAsync() > 0 && await publishButton.First.IsEnabledAsync())
                {
                    // Повторная короткая проверка тумблера прямо перед публикацией
                    await DisableStoryToggleAsync(page, 3000, cancellationToken);

                    FileLogger.LogInfo("[VkService] Кнопка 'Опубликовать' активна. Нажимаем...");

                    try
                    {
                        await publishButton.First.ClickAsync(new LocatorClickOptions { Timeout = 10000 });
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        FileLogger.LogInfo($"[VkService] Обычный клик не прошёл, шлём click-событие: {ex.Message.Split('\n')[0]}");
                        await publishButton.First.DispatchEventAsync("click");
                    }

                    await Task.Delay(3000, cancellationToken);
                    isPublished = true;
                    break;
                }

                await Task.Delay(1000, cancellationToken);
            }

            if (!isPublished)
            {
                if (await page.GetByText("Клип опубликован").CountAsync() > 0)
                {
                    FileLogger.LogInfo("[VkService] Подтверждена успешная публикация клипа.");
                    isPublished = true;
                }
                else
                {
                    FileLogger.LogError("Таймаут: Не удалось дождаться публикации клипа или активации кнопки.");
                    throw new Exception("Таймаут: Не удалось дождаться публикации клипа или активации кнопки.");
                }
            }

            await Task.Delay(3000, cancellationToken);

            FileLogger.LogInfo("[VkService] Клип успешно опубликован!");
            await Task.Delay(TimeSpan.FromMinutes(Random.Shared.Next(3, 8)), cancellationToken);
            return true;
        }
        catch (TimeoutException ex)
        {
            FileLogger.LogError($"[VkService] Таймаут выполнения: {ex.Message}");
            await SaveScreenshotOnFailureAsync(page, "timeout");
            return false;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            FileLogger.LogError($"[VkService] Ошибка публикатора: {ex.Message}");
            await SaveScreenshotOnFailureAsync(page, "error");
            return false;
        }
    }

    // Мтод отключения истории, она мне не нравиться.
    private static async Task DisableStoryToggleAsync(IPage page, float waitMs, CancellationToken ct)
    {
        try
        {
            var storyInput = page.GetByTestId("clips-upload-publish-story").First;

            try
            {
                await storyInput.WaitForAsync(new LocatorWaitForOptions
                {
                    State = WaitForSelectorState.Attached,
                    Timeout = waitMs
                });
            }
            catch (TimeoutException)
            {
                var switches = await page.Locator("[role='switch']").CountAsync();
                FileLogger.LogInfo($"[VkService] Тумблера историй нет и после ожидания {waitMs / 1000:F0} с (switch: {switches}).");
                return;
            }

            var state = await storyInput.GetAttributeAsync("aria-checked");

            if (state != "true")
            {
                FileLogger.LogInfo("[VkService] Тумблер 'Опубликовать в истории' выключен.");
                return;
            }

            var container = storyInput.Locator("xpath=..");
            var handle = container.Locator(".vkuiSwitch__handle");
            var track = container.Locator(".vkuiSwitch__track");

            try
            {
                if (await handle.CountAsync() > 0)
                    await handle.First.ClickAsync(new LocatorClickOptions { Timeout = 5000 });
                else
                    await storyInput.DispatchEventAsync("click");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                FileLogger.LogInfo($"[VkService] Обычный клик по тумблеру не прошёл, пробуем Force: {ex.Message.Split('\n')[0]}");
                await track.First.ClickAsync(new LocatorClickOptions { Force = true, Timeout = 5000 });
            }

            await Task.Delay(500, ct);

            state = await storyInput.GetAttributeAsync("aria-checked");
            FileLogger.LogInfo($"[VkService] Тумблер 'Опубликовать в истории': aria-checked={state}");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            FileLogger.LogError($"[VkService] Не удалось изменить тумблер историй: {ex.Message}");
        }
    }

    private static string NormalizeGroupId(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        return value
            .Trim()
            .TrimStart('-');
    }
    // Скриншот нужен чтобы понять где программа остановилась.
    private static async Task SaveScreenshotOnFailureAsync(IPage? page, string prefix)
    {
        if (page == null) return;

        try
        {
            var screenshotsDir = AppPaths.Screenshots;

            Directory.CreateDirectory(screenshotsDir);

            var fileName = $"vk_error_{prefix}_{DateTime.Now:yyyyMMdd_HHmmss}.png";
            var fullPath = Path.Combine(screenshotsDir, fileName);

            await page.ScreenshotAsync(new PageScreenshotOptions { Path = fullPath });

            FileLogger.LogInfo($"[VkService] Скриншот ошибки сохранён: {fullPath}");
        }
        catch (Exception ex)
        {
            FileLogger.LogError($"[VkService] Не удалось сохранить скриншот ошибки", ex);
        }
    }
}