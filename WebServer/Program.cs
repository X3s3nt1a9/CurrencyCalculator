using System.Collections.Concurrent;
using System.Net;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://0.0.0.0:5050");

var app = builder.Build();

HttpClient httpClient = new() { Timeout = TimeSpan.FromSeconds(10) };

ConcurrentDictionary<DateTime, string?> cache = new();

app.MapGet("/archive/{year:int}/{month:int}/{day:int}/daily_json.js",
    async (int year, int month, int day) =>
    {
        DateTime date;
        try { date = new DateTime(year, month, day); }
        catch (ArgumentOutOfRangeException) { return Results.BadRequest("Некорректная дата"); }

        if (cache.TryGetValue(date, out string? cached))
        {
            Console.WriteLine($"Из кеша: {date:dd.MM.yyyy}");
            return cached is null ? Results.NotFound() : Results.Content(cached, "application/json");
        }

        try
        {
            using HttpResponseMessage response = await httpClient.GetAsync(
                $"https://www.cbr-xml-daily.ru/archive/{date:yyyy}/{date:MM}/{date:dd}/daily_json.js");

            Console.WriteLine($"Запрос к cbr: {date:dd.MM.yyyy} -> {(int)response.StatusCode}");

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                if (date < DateTime.Today)
                    cache[date] = null;
                return Results.NotFound();
            }

            if (!response.IsSuccessStatusCode)
                return Results.StatusCode(StatusCodes.Status502BadGateway);

            string json = await response.Content.ReadAsStringAsync();
            cache[date] = json;
            return Results.Content(json, "application/json");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return Results.StatusCode(StatusCodes.Status502BadGateway);
        }
    });

app.Run();