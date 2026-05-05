using System;
using System.IO;
using iFate.Services.Persistence;
using Xunit;

namespace iFate.Tests
{
    public class ProbeValidationTests
    {
        [Fact]
        public void ProbeJson_IfPresent_Parses()
        {
            var baseDir = AppContext.BaseDirectory ?? Directory.GetCurrentDirectory();
            var candidates = new[]
            {
                Path.Combine(baseDir, "questionable_probe.json"),
                Path.Combine(baseDir, "third_party", "Questionable", "questionable_probe.json"),
            };

            string? found = null;
            foreach (var c in candidates)
            {
                if (!string.IsNullOrWhiteSpace(c) && File.Exists(c))
                {
                    found = c;
                    break;
                }
            }

            if (found is null)
            {
                // no probe present in test environment; test is a no-op
                return;
            }

            var text = File.ReadAllText(found);
            var parsed = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement[]>(text);
            Assert.NotNull(parsed);
        }
    }
}
