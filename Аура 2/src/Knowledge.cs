using System;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace Aura;
internal sealed partial class Island
{
    private sealed record Answer(string Text, string? Link = null);
    private static readonly HttpClient searchClient = new()
    {
        Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = 512000,
        DefaultRequestHeaders = { { "User-Agent", "AuraIsland/2.4 (https://github.com/nubik1234/aura-island)" } }
    };
    private static readonly Regex searchPrefix = new(@"^(?:найди|поищи|посмотри|проверь) (?:в интернете|в сети|в википедии)(?: |$)");
    private static readonly Regex weatherQuestion = new(@"^(?:(?:подскажи|скажи|покажи|какая|будет|сегодня|сейчас|прогноз) )*погод[ауы](?: сегодня| сейчас)?(?: (?:в|во) (.+?))?(?: сегодня| сейчас)?$");

    private static string CityName(string city) => city switch
    {
        "москве" => "Москва", "питере" or "санкт петербурге" => "Санкт-Петербург",
        "казани" => "Казань", "нижнем новгороде" => "Нижний Новгород",
        "ростове на дону" => "Ростов-на-Дону",
        _ when city.EndsWith("ске") || city.EndsWith("бурге") || city.EndsWith("граде") || city.EndsWith("ове") => city[..^1],
        _ => city
    };

    private async Task<Answer?> Knowledge(string q, CancellationToken token)
    {
        var match = weatherQuestion.Match(q);
        if (match.Success)
        {
            var city = match.Groups[1].Success ? CityName(match.Groups[1].Value) : SavedCities().FirstOrDefault();
            if (string.IsNullOrEmpty(city)) return new("Назови город, например «погода в Новосибирске».");
            try
            {
                var f = await GetForecast(city).WaitAsync(token);
                return new($"{f.City} · {f.Region}\n{f.Condition}, {f.Temperature}. {f.Details}\n{f.Range}", "https://open-meteo.com/");
            }
            catch (Exception ex) when (IsForecastError(ex) && !token.IsCancellationRequested)
            { return new($"Не удалось получить погоду для «{city}». Проверь сеть или назови город в именительном падеже."); }
        }
        if (!searchPrefix.IsMatch(q) && Regex.IsMatch(q, @"гипербол[ауы].* (?:литературе|русском языке)$"))
            return new("Гипербола — намеренное преувеличение для выразительности. Например, «Я сто лет тебя жду». Так подчёркивают, как долго тянулось ожидание.");
        if (Regex.IsMatch(q, @"^(?:сколько раз|как часто).* кормить (?:кота|кошку|кошек|котов)$"))
            return new("Здорового взрослого кота обычно кормят 1–2 раза каждый день. За неделю это 7–14 кормлений. Суточную порцию делят между приёмами пищи. Для котят и при заболеваниях режим подбирают отдельно.",
                "https://www.vet.cornell.edu/departments/cornell-feline-health-center/health-information/feline-health-topics/how-often-should-you-feed-your-cat");
        if (Regex.IsMatch(q, @"^(?:расскажи|скажи|придумай) (?:мне )?(?:самый )?(?:смешной )?анекдот(?: за .+ год)?$"))
            return new((q.Contains(" год") ? "У меня нет рейтинга за этот год. Вот шутка от меня.\n" : "") + Random.Shared.GetItems(new[]{
                "— Почему ты опоздал на онлайн-урок?\n— Застрял в пробке.\n— В какой ещё пробке?\n— В той, что выбило в щитке.",
                "— Пап, а как люди жили без интернета?\n— Не знаю, сынок. Я тогда всё время на улице был.",
                "Поставил умный будильник. В семь утра он посмотрел на погоду, написал начальнику «мы сегодня из дома» и лёг обратно."},1)[0]);

        bool explicitSearch = searchPrefix.IsMatch(q);
        if (!explicitSearch && !(settings.AutoSearch && settings.WebSearch &&
            Regex.IsMatch(q, @"^(?:кто такой|кто такая|что такое|что значит|чем отличается|из чего состоит|как работает|когда родился|где находится|какая столица|почему|сколько стоит|какой курс|последние новости) "))) return null;
        if (!settings.WebSearch) return new("Поиск выключен в параметрах помощника.");
        var query = searchPrefix.Replace(q, "").Trim();
        if (query.Length is 0 or > 300) return new("Назови короткий поисковый запрос.");
        return await Search(query, q.Contains("в википедии") || query.StartsWith("что такое "), token);
    }

    private static async Task<Answer> Search(string query, bool encyclopedia, CancellationToken token)
    {
        var subject = Regex.Replace(query, @"^(что такое|что значит|кто такой|кто такая|как работает|где находится|какая столица|сколько стоит|когда родился|чем отличается|из чего состоит|почему) ", "");
        var encoded = Uri.EscapeDataString(subject);
        foreach (bool wiki in new[]{encyclopedia,!encyclopedia})
        {
            try
            {
                if (wiki && !encyclopedia && Regex.IsMatch(query, @"\b(сегодня|новости|сейчас|курс|цена|стоит)\b")) continue;
                if (wiki)
                {
                    var term = encoded;
                    var url = "https://ru.wikipedia.org/w/api.php?action=query&generator=search&gsrlimit=1&prop=extracts&exintro=1&explaintext=1&exsentences=3&format=json&gsrsearch=" + term;
                    using var data = JsonDocument.Parse(await searchClient.GetStringAsync(url, token));
                    if (!data.RootElement.TryGetProperty("query", out var result)) continue;
                    var page = result.GetProperty("pages").EnumerateObject().First().Value;
                    var summary = page.GetProperty("extract").GetString()?.Trim();
                    if (!string.IsNullOrEmpty(summary) && MatchesSubject(subject, $"{page.GetProperty("title")} {summary}"))
                        return new($"Википедия · {page.GetProperty("title").GetString()}\n{SearchExcerpt(summary)}", "https://ru.wikipedia.org/?curid=" + page.GetProperty("pageid").GetInt32());
                }
                else
                {
                    var xml = await searchClient.GetStringAsync("https://www.bing.com/search?format=rss&setlang=ru&mkt=ru-RU&q=" + encoded, token);
                    var doc = XDocument.Parse(xml);
                    foreach (var item in doc.Descendants("item"))
                    {
                        var body = item.Element("description")?.Value.Trim();
                        if (string.IsNullOrEmpty(body) || !Uri.TryCreate(item.Element("link")?.Value, UriKind.Absolute, out var link)
                            || link.Scheme != "https" || link.UserInfo.Length != 0) continue;
                        var title = item.Element("title")?.Value;
                        if (!MatchesSubject(subject, $"{title} {body}")) continue;
                        return new($"Фрагмент из поиска Bing · {title}\n{SearchExcerpt(body)}", link.AbsoluteUri);
                    }
                }
            }
            catch (Exception e) when (!token.IsCancellationRequested && e is HttpRequestException or TaskCanceledException or System.Xml.XmlException or JsonException or InvalidOperationException or System.Collections.Generic.KeyNotFoundException) { }
        }
        return new("Не удалось получить подходящий ответ. Можно открыть поиск в браузере.", "https://www.bing.com/search?q=" + encoded);
    }

    internal static bool MatchesSubject(string subject, string snippet)
    {
        var words = Voice.Normalize(snippet).Split(' ');
        var terms = subject.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w.Length >= 3 || char.IsDigit(w[0])).ToArray();
        return terms.Length > 0 && terms.All(term => words.Any(word =>
            term.Length < 6 ? word == term : word.StartsWith(term[..Math.Max(5, term.Length - 2)], StringComparison.Ordinal)));
    }

    private static string SearchExcerpt(string text) => text.Length <= 550 ? text : text[..550] + "…";
}
