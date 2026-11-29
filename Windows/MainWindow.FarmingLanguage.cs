using System.Globalization;
using System.Text.Json;
using Dalamud.Bindings.ImGui;

namespace iFate.Windows;

public sealed partial class MainWindow
{
    private static readonly Dictionary<string, Dictionary<string, string>> FarmingLanguages = LoadFarmingLanguages();
    private static Dictionary<string, Dictionary<string, string>> LoadFarmingLanguages()
    {
        var result = new Dictionary<string, Dictionary<string, string>>();
        var assembly = typeof(MainWindow).Assembly;
        foreach (var language in new[] { "fr", "de", "tr", "es", "pt", "ru", "ja", "zh-CN" })
        {
            using var stream = assembly.GetManifestResourceStream($"iFate.Resources.FarmingLanguages.{language}.json");
            if (stream is not null) result[language] = JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? [];
        }
        return result;
    }
    private string FarmingText(string text)
    {
        var language = this.configuration.FarmingRun.Language;
        if (string.IsNullOrEmpty(language)) { language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName; if (language == "zh") language = "zh-CN"; }
        return FarmingLanguages.TryGetValue(language, out var strings) && strings.TryGetValue(text, out var translated) ? translated : text;
    }
    private string FarmingChoices(string text) => string.Join("\0", text.Split('\0').Select(this.FarmingText));
    private string FarmingLabel(string text) => this.FarmingText(text) + "###" + text;

    private void DrawFarmingLanguageSetting()
    {
        var languages = new[] { "", "en", "fr", "de", "tr", "es", "pt", "ru", "ja", "zh-CN" };
        var selected = Math.Max(0, Array.IndexOf(languages, this.configuration.FarmingRun.Language));
        if (ImGui.Combo("Farming controls language", ref selected, "Automatic\0English\0Français\0Deutsch\0Türkçe\0Español\0Português (Brasil)\0Русский\0日本語\0中文\0"))
        { this.configuration.FarmingRun.Language = languages[selected]; this.configuration.Save(); }
        ImGui.TextWrapped("Translations cover the farming controls. New translations are machine generated; diagnostics and the existing iFate workspace remain in English.");
    }
}
