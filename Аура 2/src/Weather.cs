using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Aura;

internal sealed partial class Island
{
    private static readonly HttpClient weatherClient = new() { Timeout = TimeSpan.FromSeconds(12) };
    private readonly SemaphoreSlim weatherSlots = new(3);
    private readonly Dictionary<string, CityForecast> forecasts = new(StringComparer.CurrentCultureIgnoreCase);
    private readonly Dictionary<string, Task<CityForecast>> pendingForecasts = new(StringComparer.CurrentCultureIgnoreCase);
    private FrameworkElement? weatherPage;
    private string weather = "", weatherTemperature = "";
    private Sky weatherSky;
    private DateTimeOffset nextWeather;
    private int weatherRequest;

    private sealed record CityForecast(string City, string Region, Sky Sky, string Condition, string Temperature,
        string Details, string Range, DateTimeOffset Updated);

    private static Sky ClassifySky(int code, bool daylight) => code switch
    {
        0 => daylight ? Sky.Sun : Sky.Night, 1 or 2 or 3 => Sky.Cloud,
        45 or 48 => Sky.Fog, 71 or 73 or 75 or 77 or 85 or 86 => Sky.Snow,
        >= 95 => Sky.Storm, >= 51 and <= 82 => Sky.Rain, _ => Sky.Neutral
    };

    private static string WeatherGlyph(Sky sky) => sky switch
    {
        Sky.Sun => "☀", Sky.Night => "☾", Sky.Cloud => "☁", Sky.Fog => "≋",
        Sky.Rain => "☂", Sky.Snow => "❄", Sky.Storm => "ϟ", _ => "◌"
    };

    private async Task<CityForecast> GetForecast(string city, bool force = false)
    {
        if (pendingForecasts.TryGetValue(city, out var pending)) return await pending;
        if (!force && forecasts.TryGetValue(city, out var previous) &&
            DateTimeOffset.Now - previous.Updated < TimeSpan.FromMinutes(20)) return previous;
        var fetching = FetchForecast(city);
        pendingForecasts[city] = fetching;
        try
        {
            var forecast = await fetching;
            forecasts[city] = forecast;
            return forecast;
        }
        finally { pendingForecasts.Remove(city); }
    }

    private async Task<CityForecast> FetchForecast(string city)
    {
        await weatherSlots.WaitAsync();
        try
        {
            var lookup = $"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(city)}&count=1&language=ru";
            using var places = JsonDocument.Parse(await weatherClient.GetStringAsync(lookup));
            if (!places.RootElement.TryGetProperty("results", out var list) || list.GetArrayLength() == 0)
                throw new KeyNotFoundException(city);

            var place = list[0];
            var latitude = place.GetProperty("latitude").GetDouble();
            var longitude = place.GetProperty("longitude").GetDouble();
            var query = FormattableString.Invariant($"latitude={latitude}&longitude={longitude}");
            const string metrics = "current=temperature_2m,apparent_temperature,relative_humidity_2m,wind_speed_10m,weather_code,is_day";
            using var data = JsonDocument.Parse(await weatherClient.GetStringAsync(
                $"https://api.open-meteo.com/v1/forecast?{query}&{metrics}&daily=temperature_2m_min,temperature_2m_max&forecast_days=1&timezone=auto&wind_speed_unit=ms"));
            var current = data.RootElement.GetProperty("current");
            var daily = data.RootElement.GetProperty("daily");
            var code = current.GetProperty("weather_code").GetInt32();
            var sky = ClassifySky(code, current.GetProperty("is_day").GetInt32() == 1);
            var description = code switch
            {
                0 => "Ясно", 1 or 2 => "Переменная облачность", 3 => "Облачно",
                45 or 48 => "Туман", 71 or 73 or 75 or 77 or 85 or 86 => "Снег",
                >= 95 => "Гроза", 51 or 53 or 55 => "Морось", _ => "Дождь"
            };
            static string Temperature(JsonElement value) =>
                value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) ? $"{number:+0;-0;0}°" : "—";
            static string Value(JsonElement value) =>
                value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) ? number.ToString("0.#", CultureInfo.GetCultureInfo("ru-RU")) : "—";
            var name = place.GetProperty("name").GetString() ?? city;
            var country = place.TryGetProperty("country", out var origin) ? origin.GetString() ?? "" : "";
            var region = place.TryGetProperty("admin1", out var area) ? area.GetString() ?? "" : "";
            var subtitle = string.Join(" · ", new[] { region, country }.Where(part =>
                part.Length > 0 && !string.Equals(part, name, StringComparison.CurrentCultureIgnoreCase)).Distinct());
            return new CityForecast(name, subtitle, sky, description, Temperature(current.GetProperty("temperature_2m")),
                $"Ощущается {Temperature(current.GetProperty("apparent_temperature"))}  ·  Влажность {Value(current.GetProperty("relative_humidity_2m"))}%  ·  Ветер {Value(current.GetProperty("wind_speed_10m"))} м/с",
                $"Сегодня  {Temperature(daily.GetProperty("temperature_2m_min")[0])} … {Temperature(daily.GetProperty("temperature_2m_max")[0])}",
                DateTimeOffset.Now);
        }
        finally { weatherSlots.Release(); }
    }

    private static bool IsForecastError(Exception error) => error is HttpRequestException or TaskCanceledException
        or JsonException or InvalidOperationException or KeyNotFoundException or ArgumentOutOfRangeException;

    private async Task RefreshWeather(string city)
    {
        var stamp = ++weatherRequest;
        nextWeather = DateTimeOffset.Now.AddMinutes(30);
        if (city.Length == 0)
        {
            weather = weatherTemperature = "";
            weatherSky = Sky.Neutral;
        }
        else
        {
            try
            {
                var forecast = await GetForecast(city);
                if (stamp != weatherRequest || closing) return;
                weather = $"{forecast.City} · {forecast.Condition.ToLower(CultureInfo.GetCultureInfo("ru-RU"))}";
                weatherTemperature = forecast.Temperature;
                weatherSky = forecast.Sky;
            }
            catch (Exception error) when (IsForecastError(error))
            {
                if (stamp != weatherRequest || closing) return;
                weather = error is KeyNotFoundException ? "Город не найден" : "Погода временно недоступна";
                weatherTemperature = "";
                weatherSky = Sky.Neutral;
            }
        }
        if (stamp == weatherRequest && !closing) Refresh();
    }

    private void ConfigureWeatherPage(FrameworkElement view)
    {
        weatherPage = view;
        var input = At<TextBox>(view, "CitySearch");
        var addButton = At<Button>(view, "AddCity");
        addButton.Click += (_, _) => _ = AddCity();
        Bind(view, "UpdateWeather", () => _ = LoadWeatherCards(view, true));
        input.KeyDown += (_, args) =>
        {
            if (args.Key != Key.Enter || !addButton.IsEnabled) return;
            _ = AddCity();
            args.Handled = true;
        };
        DrawWeatherCards(view);
        if (!verify) _ = LoadWeatherCards(view, false);

        async Task AddCity()
        {
            var city = input.Text.Trim();
            if (city.Length == 0) { Announce("Введи название города"); return; }
            if (settings.WeatherCities.Contains(city, StringComparer.CurrentCultureIgnoreCase) ||
                string.Equals(settings.City, city, StringComparison.CurrentCultureIgnoreCase))
            { Announce("Этот город уже добавлен"); return; }
            addButton.IsEnabled = false;
            try
            {
                await GetForecast(city);
                if (closing) return;
                settings.WeatherCities.Add(city);
                if (settings.City.Length == 0)
                {
                    settings.City = city;
                    _ = RefreshWeather(city);
                }
                Save();
                input.Clear();
                if (ReferenceEquals(weatherPage, view)) DrawWeatherCards(view);
                Announce("Город добавлен");
            }
            catch (Exception error) when (IsForecastError(error))
            {
                Announce(error is KeyNotFoundException ? "Город не найден. Попробуй уточнить регион." :
                    "Не удалось загрузить погоду");
            }
            finally { addButton.IsEnabled = true; }
        }
    }

    private void RememberWeatherCity(string city)
    {
        if (city.Length > 0 && !settings.WeatherCities.Contains(city, StringComparer.CurrentCultureIgnoreCase))
            settings.WeatherCities.Add(city);
    }

    private string[] SavedCities() => settings.WeatherCities.Prepend(settings.City)
        .Where(city => city.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase).ToArray();

    private async Task LoadWeatherCards(FrameworkElement view, bool force)
    {
        nextWeather = DateTimeOffset.Now.AddMinutes(30);
        foreach (var city in SavedCities()) weatherFailures.Remove(city);
        DrawWeatherCards(view);
        var requests = SavedCities().Select(async city =>
        {
            try { await GetForecast(city, force); }
            catch (Exception error) when (IsForecastError(error)) { weatherFailures.Add(city); }
            if (!closing && ReferenceEquals(weatherPage, view)) DrawWeatherCards(view);
        });
        await Task.WhenAll(requests);
        if (!closing && settings.City.Length > 0) await RefreshWeather(settings.City);
    }

    private readonly HashSet<string> weatherFailures = new(StringComparer.CurrentCultureIgnoreCase);

    private void DrawWeatherCards(FrameworkElement view)
    {
        var cities = SavedCities();
        At<TextBlock>(view, "WeatherEmpty").Visibility = cities.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        At<ItemsControl>(view, "WeatherCards").ItemsSource = cities.Select(city =>
        {
            forecasts.TryGetValue(city, out var report);
            var selected = string.Equals(settings.City, city, StringComparison.CurrentCultureIgnoreCase);
            var failed = weatherFailures.Contains(city);
            return new WeatherCard(report?.City ?? city, report?.Region ?? "", report?.Sky ?? Sky.Neutral, WeatherGlyph(report?.Sky ?? Sky.Neutral),
                report?.Temperature ?? "—", report?.Condition ?? (failed ? "Погода недоступна" : "Загрузка…"),
                report?.Details ?? "", failed && report is not null ? "Последние доступные данные" : report?.Range ?? "",
                selected ? "На главной" : "На главную", new ClickCommand(() =>
                {
                    if (selected) return;
                    settings.City = city;
                    Save();
                    DrawWeatherCards(view);
                    _ = RefreshWeather(city);
                }), new ClickCommand(() =>
                {
                    settings.WeatherCities.RemoveAll(item => string.Equals(item, city, StringComparison.CurrentCultureIgnoreCase));
                    if (selected)
                    {
                        settings.City = settings.WeatherCities.FirstOrDefault() ?? "";
                        _ = RefreshWeather(settings.City);
                    }
                    Save();
                    DrawWeatherCards(view);
                }));
        }).ToArray();
    }

    private sealed record WeatherCard(string City, string Region, Sky Sky, string Icon, string Temperature, string Condition,
        string Details, string Range, string HomeLabel, ICommand MakeHome, ICommand Remove);
}





