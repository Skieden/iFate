using System;
using System.IO;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

class Program
{
    static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            Console.WriteLine("Usage: MetaInspect <path-to-dll>");
            return 2;
        }
        var path = args[0];
        if (!File.Exists(path))
        {
            Console.WriteLine($"File not found: {path}");
            return 2;
        }

        using var stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        if (!pe.HasMetadata)
        {
            Console.WriteLine("No metadata found in file.");
            return 3;
        }
        var mr = pe.GetMetadataReader();
        var pattern = args.Length > 1 ? args[1] : "Atk";
        var tokens = pattern.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
        var showMembers = args.Length > 2 && args[2].Equals("members", StringComparison.OrdinalIgnoreCase);
        foreach (var handle in mr.TypeDefinitions)
        {
            var td = mr.GetTypeDefinition(handle);
            var name = mr.GetString(td.Name);
            var ns = mr.GetString(td.Namespace);
            var fullname = string.IsNullOrEmpty(ns) ? name : ns + "." + name;
            foreach (var t in tokens)
            {
                if (fullname.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    Console.WriteLine(fullname);
                    if (showMembers)
                    {
                        // Fields
                        foreach (var fh in td.GetFields())
                        {
                            var fd = mr.GetFieldDefinition(fh);
                            Console.WriteLine("  field: " + mr.GetString(fd.Name));
                        }
                        // Properties
                        foreach (var ph in td.GetProperties())
                        {
                            var pd = mr.GetPropertyDefinition(ph);
                            Console.WriteLine("  prop:  " + mr.GetString(pd.Name));
                        }
                        // Methods
                        foreach (var mh in td.GetMethods())
                        {
                            var md = mr.GetMethodDefinition(mh);
                            Console.WriteLine("  meth:  " + mr.GetString(md.Name));
                        }
                    }
                    break;
                }
            }
        }
        return 0;
    }
}
