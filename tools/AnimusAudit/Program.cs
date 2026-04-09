using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

internal static class AnimusAuditProgram
{
    private static int Main()
    {
        var contentDir = Path.Combine(Environment.CurrentDirectory, "Content");
        var animusCatalogPath = Path.Combine(contentDir, "AnimusBookCatalog.cs");
        var routeCatalogPath = Path.Combine(contentDir, "AnimusEnemyRouteCatalog.cs");

        if (!File.Exists(animusCatalogPath) || !File.Exists(routeCatalogPath))
        {
            Console.Error.WriteLine("Required content files not found:");
            Console.Error.WriteLine($"  {animusCatalogPath}");
            Console.Error.WriteLine($"  {routeCatalogPath}");
            return 1;
        }

        var bookKeys = ExtractBookKeys(File.ReadAllText(animusCatalogPath));
        var routeKeys = ExtractRouteKeys(File.ReadAllText(routeCatalogPath));

        var missing = bookKeys.Except(routeKeys, StringComparer.OrdinalIgnoreCase).OrderBy(x => x).ToList();
        var extra = routeKeys.Except(bookKeys, StringComparer.OrdinalIgnoreCase).OrderBy(x => x).ToList();

        Console.WriteLine($"Found {bookKeys.Count} enemy objectives in AnimusBookCatalog.cs");
        Console.WriteLine($"Found {routeKeys.Count} route entries in AnimusEnemyRouteCatalog.cs");
        Console.WriteLine();

        if (missing.Count > 0)
        {
            Console.WriteLine("Enemy objectives missing route entries (need to add routes):");
            foreach (var key in missing)
            {
                Console.WriteLine("  " + key);
            }
        }
        else
        {
            Console.WriteLine("No missing route entries for enemy objectives.");
        }

        Console.WriteLine();

        if (extra.Count > 0)
        {
            Console.WriteLine("Route entries with no matching enemy objective (or orphaned):");
            foreach (var key in extra)
            {
                Console.WriteLine("  " + key);
            }
        }
        else
        {
            Console.WriteLine("No orphaned route entries found.");
        }

        if (missing.Count > 0 || extra.Count > 0)
        {
            Console.WriteLine();
            Console.WriteLine("Audit completed: issues found.");
            return 2;
        }

        Console.WriteLine();
        Console.WriteLine("Audit passed: enemy objectives and routes are consistent.");
        return 0;
    }

    private static IReadOnlyList<string> ExtractBookKeys(string source)
    {
        var matches = Regex.Matches(source, @"Enemy\(\s*""([^""]+)""\s*,\s*""([^""]+)""", RegexOptions.CultureInvariant);
        var keys = new List<string>(matches.Count);

        foreach (Match match in matches)
        {
            keys.Add($"animus_{match.Groups[1].Value}_enemy_{match.Groups[2].Value}");
        }

        return keys;
    }

    private static IReadOnlyList<string> ExtractRouteKeys(string source)
    {
        var matches = Regex.Matches(source, @"""(animus_[^""]+)""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return matches.Select(match => match.Groups[1].Value).ToList();
    }
}
