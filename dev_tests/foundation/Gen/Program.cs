using System;
using System.Collections.Generic;
using System.IO;
using MiraesChronicle.Sim;

static class Program
{
    static int Main()
    {
        string manifest = File.ReadAllText("../../docs/art_manifest.tsv");
        var files = new List<string>();
        foreach (var l in File.ReadAllLines("../../cardart_files.txt")) if (l.Trim().Length > 0) files.Add(l.Trim());
        string csv = CardCatalog.ToCsv(manifest, files);
        File.WriteAllText("../../docs/cards.csv", csv, new System.Text.UTF8Encoding(true));
        Console.WriteLine("cards.csv lines=" + csv.Split('\n').Length);
        return 0;
    }
}
