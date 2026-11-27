using System.Text.RegularExpressions;

namespace Aura;

internal sealed partial class Island
{
    private static string FormatAssistantReply(string message)
    {
        return Regex.Replace(message, @"(?<!\$)\$(?<formula>[^\r\n$]+)\$(?!\$)", match =>
        {
            var formula = match.Groups["formula"].Value;
            if (!Regex.IsMatch(formula, @"[=^_\\+×÷<>]")) return match.Value;
            return formula.Replace("^{2}", "²").Replace("^2", "²")
                .Replace("^{3}", "³").Replace("^3", "³")
                .Replace("_{1}", "₁").Replace("_1", "₁")
                .Replace("_{2}", "₂").Replace("_2", "₂")
                .Replace(@"\times", "×").Replace(@"\cdot", "·")
                .Replace(@"\div", "÷").Replace(@"\pm", "±");
        });
    }
}
