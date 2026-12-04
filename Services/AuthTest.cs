using System;
using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace VideoDownloader;

public static class VkOAuthTest
{
    private const long AppId = 54804603;

    // Должен ТОЧНО совпадать с Redirect URI в настройках VK ID
    private const string RedirectUri = "http://localhost";

    // HttpListener требует "/" в конце prefix
    private const string ListenerPrefix = "http://localhost/";

    public static async Task OpenVkIdAsync()
    {
        try
        {
            // ---------------------------------------------------------
            // 1. Генерируем PKCE
            // ---------------------------------------------------------

            string codeVerifier = CreateCodeVerifier();
            string codeChallenge = CreateCodeChallenge(codeVerifier);

            // Защита от подмены OAuth-ответа
            string state = CreateRandomString(32);

            // ---------------------------------------------------------
            // 2. Запускаем localhost listener ДО открытия браузера
            // ---------------------------------------------------------

            using var listener = new HttpListener();

            listener.Prefixes.Add(ListenerPrefix);
            listener.Start();

            Console.WriteLine("========================================");
            Console.WriteLine("VK ID OAuth");
            Console.WriteLine("========================================");
            Console.WriteLine();
            Console.WriteLine($"App ID: {AppId}");
            Console.WriteLine($"Redirect URI: {RedirectUri}");
            Console.WriteLine();
            Console.WriteLine($"State: {state}");
            Console.WriteLine();
            Console.WriteLine($"Code Verifier: {codeVerifier}");
            Console.WriteLine();
            Console.WriteLine("Callback listener запущен:");
            Console.WriteLine(ListenerPrefix);
            Console.WriteLine();

            // ---------------------------------------------------------
            // 3. Формируем URL VK ID
            // ---------------------------------------------------------

            string url =
                "https://id.vk.ru/authorize" +
                "?response_type=code" +
                $"&client_id={Uri.EscapeDataString(AppId.ToString())}" +
                $"&redirect_uri={Uri.EscapeDataString(RedirectUri)}" +
                $"&state={Uri.EscapeDataString(state)}" +
                $"&code_challenge={Uri.EscapeDataString(codeChallenge)}" +
                "&code_challenge_method=S256";

            Console.WriteLine("URL:");
            Console.WriteLine(url);
            Console.WriteLine();

            Console.WriteLine("Открываем VK ID...");
            Console.WriteLine("Ожидаем callback...");
            Console.WriteLine();

            // ---------------------------------------------------------
            // 4. Открываем браузер
            // ---------------------------------------------------------

            OpenBrowser(url);

            // ---------------------------------------------------------
            // 5. Ждём redirect от VK
            // ---------------------------------------------------------

            HttpListenerContext context = await listener.GetContextAsync();

            Uri requestUrl = context.Request.Url
                ?? throw new Exception("VK callback не содержит URL.");

            Console.WriteLine("========================================");
            Console.WriteLine("VK CALLBACK ПОЛУЧЕН");
            Console.WriteLine("========================================");
            Console.WriteLine();
            Console.WriteLine($"URL: {requestUrl}");
            Console.WriteLine();

            // ---------------------------------------------------------
            // 6. Получаем параметры
            // ---------------------------------------------------------

            string? code = GetQueryParameter(requestUrl, "code");
            string? returnedState = GetQueryParameter(requestUrl, "state");
            string? error = GetQueryParameter(requestUrl, "error");
            string? errorDescription =
                GetQueryParameter(requestUrl, "error_description");

            // ---------------------------------------------------------
            // 7. Проверяем ошибку VK
            // ---------------------------------------------------------

            if (!string.IsNullOrWhiteSpace(error))
            {
                Console.WriteLine("VK вернул ошибку:");
                Console.WriteLine($"Error: {error}");
                Console.WriteLine($"Description: {errorDescription}");

                await SendResponseAsync(
                    context,
                    "VK ID: ошибка авторизации. Можно закрыть эту вкладку.");

                return;
            }

            // ---------------------------------------------------------
            // 8. Проверяем state
            // ---------------------------------------------------------

            if (string.IsNullOrWhiteSpace(returnedState))
            {
                Console.WriteLine("ОШИБКА: VK не вернул state.");

                await SendResponseAsync(
                    context,
                    "Ошибка: отсутствует state. Можно закрыть эту вкладку.");

                return;
            }

            if (!CryptographicOperations.FixedTimeEquals(
                    Encoding.UTF8.GetBytes(state),
                    Encoding.UTF8.GetBytes(returnedState)))
            {
                Console.WriteLine("ОШИБКА: STATE НЕ СОВПАЛ!");

                await SendResponseAsync(
                    context,
                    "Ошибка проверки OAuth state. Можно закрыть эту вкладку.");

                return;
            }

            Console.WriteLine("State: OK");
            Console.WriteLine();

            // ---------------------------------------------------------
            // 9. Проверяем code
            // ---------------------------------------------------------

            if (string.IsNullOrWhiteSpace(code))
            {
                Console.WriteLine("ОШИБКА: VK не вернул code.");

                await SendResponseAsync(
                    context,
                    "VK не вернул authorization code. Можно закрыть эту вкладку.");

                return;
            }

            Console.WriteLine("========================================");
            Console.WriteLine("УСПЕШНАЯ АВТОРИЗАЦИЯ");
            Console.WriteLine("========================================");
            Console.WriteLine();
            Console.WriteLine("Authorization Code:");
            Console.WriteLine(code);
            Console.WriteLine();

            Console.WriteLine("Code получен.");
            Console.WriteLine("Следующим шагом обменяем его на access_token.");
            Console.WriteLine();

            // ---------------------------------------------------------
            // 10. Отвечаем браузеру
            // ---------------------------------------------------------

            await SendResponseAsync(
                context,
                """
                <html>
                <head>
                    <meta charset="utf-8">
                    <title>VK ID</title>
                </head>
                <body>
                    <h2>Авторизация VK ID успешна</h2>
                    <p>Можно закрыть эту вкладку.</p>
                </body>
                </html>
                """);
        }
        catch (HttpListenerException ex)
        {
            Console.WriteLine("========================================");
            Console.WriteLine("ОШИБКА LOCALHOST LISTENER");
            Console.WriteLine("========================================");
            Console.WriteLine(ex.Message);
            Console.WriteLine();
            Console.WriteLine($"ErrorCode: {ex.ErrorCode}");
            Console.WriteLine();
        }
        catch (Exception ex)
        {
            Console.WriteLine("========================================");
            Console.WriteLine("ОШИБКА VK ID");
            Console.WriteLine("========================================");
            Console.WriteLine(ex);
            Console.WriteLine();
        }
    }

    private static string? GetQueryParameter(
        Uri uri,
        string parameterName)
    {
        string query = uri.Query;

        if (string.IsNullOrEmpty(query))
            return null;

        if (query.StartsWith("?"))
            query = query[1..];

        string[] parameters = query.Split('&');

        foreach (string parameter in parameters)
        {
            string[] parts = parameter.Split('=', 2);

            string key = Uri.UnescapeDataString(parts[0]);

            if (!string.Equals(
                    key,
                    parameterName,
                    StringComparison.Ordinal))
            {
                continue;
            }

            if (parts.Length == 1)
                return string.Empty;

            return Uri.UnescapeDataString(parts[1]);
        }

        return null;
    }

    private static async Task SendResponseAsync(
        HttpListenerContext context,
        string html)
    {
        byte[] buffer = Encoding.UTF8.GetBytes(html);

        context.Response.StatusCode = 200;
        context.Response.ContentType = "text/html; charset=utf-8";
        context.Response.ContentLength64 = buffer.Length;

        await context.Response.OutputStream.WriteAsync(buffer);
        context.Response.Close();
    }

    private static string CreateCodeVerifier()
    {
        byte[] bytes = RandomNumberGenerator.GetBytes(32);

        return Base64UrlEncode(bytes);
    }

    private static string CreateCodeChallenge(string codeVerifier)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(codeVerifier);

        byte[] hash = SHA256.HashData(bytes);

        return Base64UrlEncode(hash);
    }

    private static string CreateRandomString(int byteCount)
    {
        byte[] bytes = RandomNumberGenerator.GetBytes(byteCount);

        return Base64UrlEncode(bytes);
    }

    private static string Base64UrlEncode(byte[] bytes)
    {
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    private static void OpenBrowser(string url)
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = url,
            UseShellExecute = true
        });
    }
}