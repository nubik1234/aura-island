using System;
using System.Data;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Aura;

internal static class LocalMath
{
    private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");

    private static readonly System.Collections.Generic.Dictionary<string, int> SpokenNumbers = new()
    {
        ["ноль"] = 0, ["одна"] = 1, ["один"] = 1, ["две"] = 2, ["два"] = 2, ["три"] = 3,
        ["четыре"] = 4, ["пять"] = 5, ["шесть"] = 6, ["семь"] = 7, ["восемь"] = 8, ["девять"] = 9,
        ["десять"] = 10, ["одиннадцать"] = 11, ["двенадцать"] = 12, ["тринадцать"] = 13,
        ["четырнадцать"] = 14, ["пятнадцать"] = 15, ["шестнадцать"] = 16, ["семнадцать"] = 17,
        ["восемнадцать"] = 18, ["девятнадцать"] = 19, ["двадцать"] = 20, ["тридцать"] = 30,
        ["сорок"] = 40, ["пятьдесят"] = 50, ["шестьдесят"] = 60, ["семьдесят"] = 70,
        ["восемьдесят"] = 80, ["девяносто"] = 90, ["сто"] = 100, ["двести"] = 200,
        ["триста"] = 300, ["четыреста"] = 400, ["пятьсот"] = 500, ["шестьсот"] = 600,
        ["семьсот"] = 700, ["восемьсот"] = 800, ["девятьсот"] = 900,
        ["тысяча"] = 1000, ["тысячи"] = 1000, ["тысяч"] = 1000
    };
    private static readonly string NumberToken = "(?:" + string.Join("|", SpokenNumbers.Keys) + @")\b";
    private static readonly Regex NumberPhrase = new(@"\b" + NumberToken + @"(?:\s+" + NumberToken + ")*");

    internal static string? TryAnswer(string question)
    {
        if (question.Length > 180) return null;
        var math = Regex.Replace(question.Trim().ToLowerInvariant(), @"^(сколько будет|сколько получится|вычисли|посчитай|реши пример)\s+", "");
        math = NumberPhrase.Replace(math, match =>
        {
            var segment = 0;
            var total = 0;
            foreach (var word in match.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                var number = SpokenNumbers[word];
                if (number == 1000) { total += Math.Max(1, segment) * 1000; segment = 0; }
                else segment += number;
            }
            return (total + segment).ToString(CultureInfo.InvariantCulture);
        });
        math = Regex.Replace(math, @"\b(плюс|прибавить)\b", "+");
        math = Regex.Replace(math, @"\b(минус|вычесть)\b", "-");
        math = Regex.Replace(math, @"\b(умножить на|помножить на)\b", "*");
        math = Regex.Replace(math, @"\b(разделить на|поделить на)\b", "/");
        math = math.Replace(',', '.');
        var percent = Regex.Match(math, @"^(\d+(?:\.\d+)?)\s*(?:процент(?:ов|а)?|%)\s+от\s+(\d+(?:\.\d+)?)$");
        if (percent.Success) math = $"{percent.Groups[1].Value}/100*{percent.Groups[2].Value}";
        if (math.Length > 100 || !Regex.IsMatch(math, @"^[0-9.\s+*/()-]+$") ||
            !Regex.IsMatch(math, @"[0-9)]\s*[+*/-]")) return null;
        try
        {
            using var calculator = new DataTable { Locale = CultureInfo.InvariantCulture };
            var result = Convert.ToDouble(calculator.Compute(math, null), CultureInfo.InvariantCulture);
            return double.IsFinite(result) ? $"Ответ: {result.ToString("G14", Russian)}" : "На ноль делить нельзя.";
        }
        catch (DivideByZeroException) { return "На ноль делить нельзя."; }
        catch (Exception error) when (error is DataException or ArithmeticException or FormatException) { return null; }
    }
}


