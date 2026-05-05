using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Collections.Generic;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.MetadataLoadContext;

class Program
{
    static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            Console.WriteLine("Usage: AsmInspect <path-to-dll>");
            return 2;
        }
        var path = args[0];
        if (!File.Exists(path))
        {
            Console.WriteLine($"File not found: {path}");
            return 2;
        }
        var resolver = new PathAssemblyResolver(new[] { path });
        using var mlc = new MetadataLoadContext(resolver);
        var asm = mlc.LoadFromAssemblyPath(path);
        foreach (var t in asm.GetTypes().OrderBy(t => t.FullName))
        {
            if (t.FullName.Contains("Atk") || t.Name.Contains("Atk"))
                Console.WriteLine(t.FullName);
        }
        return 0;
    }
}
