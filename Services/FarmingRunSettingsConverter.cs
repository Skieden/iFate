using Newtonsoft.Json;
using System.Collections;

namespace iFate.Services;

/// <summary>Replace saved collections instead of appending them to seeded defaults on each load.</summary>
public sealed class FarmingRunSettingsConverter : JsonConverter<FarmingRunSettings>
{
    public override bool CanWrite => false;

    public override FarmingRunSettings ReadJson(JsonReader reader, Type objectType, FarmingRunSettings? existingValue, bool hasExistingValue, JsonSerializer serializer)
    {
        if (reader.TokenType == JsonToken.Null) return new();
        var settings = new FarmingRunSettings();
        var previous = serializer.ObjectCreationHandling;
        try
        {
            serializer.ObjectCreationHandling = ObjectCreationHandling.Replace;
            serializer.Populate(reader, settings);
            var defaults = new FarmingRunSettings();
            foreach (var property in typeof(FarmingRunSettings).GetProperties().Where(p => p.CanRead && p.CanWrite))
            {
                if (property.PropertyType == typeof(string) && property.GetValue(settings) is null)
                    property.SetValue(settings, property.GetValue(defaults));
                if (!typeof(IList).IsAssignableFrom(property.PropertyType)) continue;
                if (property.GetValue(settings) is not IList items)
                { property.SetValue(settings, property.GetValue(defaults)); continue; }
                for (var i = items.Count - 1; i >= 0; i--) if (items[i] is null) items.RemoveAt(i);
            }
            foreach (var profile in settings.Timelines)
            {
                profile.Source ??= ""; profile.Name ??= "Imported timeline"; profile.Reactions ??= [];
                profile.Reactions.RemoveAll(binding => binding is null);
                foreach (var binding in profile.Reactions) { binding.Name ??= ""; binding.Special ??= ""; }
            }
            foreach (var rule in settings.ReactionRules) { rule.Name ??= "Reaction"; rule.Special ??= ""; }
            foreach (var group in settings.TypeBlacklistGroups) group.Types ??= [];
            settings.BreakCities = settings.BreakCities.Distinct().ToList();
            return settings;
        }
        finally { serializer.ObjectCreationHandling = previous; }
    }

    public override void WriteJson(JsonWriter writer, FarmingRunSettings? value, JsonSerializer serializer)
        => throw new NotSupportedException("Default serialization writes farming settings.");
}
