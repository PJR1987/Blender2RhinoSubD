using System;
using System.IO;
using System.Linq;
static class Checks
{
    static void Require(bool ok)
    {
        if (!ok) throw new Exception("Cage mismatch");
    }

    static void Main(string[] args)
    {
        using var stream = args.Length>0 ? File.OpenRead(args[0]) : typeof(Checks).Assembly.GetManifestResourceStream("check.blend");
        var cages = new BlendReader(stream).Read().ToDictionary(c => c.Name);
        Require(cages.Count == 3);
        foreach (var c in cages.Values) c.Analyze();
        var cube = cages["Cagé"];
        Require(cube.Used.Length == 8 && cube.Faces.Length == 6 && cube.Uses.Count == 12);
        Require(cube.Uses.Values.All(n => n == 2) && cube.Faces.All(f => f.Length == 4));
        var p = cube.Points;
        for (int i = 0; i < 8; i++)
            for (int j = 0; j < 3; j++)
                Require(Math.Abs(Math.Abs(p[i,j]) - 0.01) < 1e-7);
        foreach (var f in cube.Faces)
        {
            // Cross product dotted with the offset from the cube center must be positive.
            double dot = 0;
            for (int j = 0; j < 3; j++)
            {
                int a = (j+1)%3, b = (j+2)%3;
                dot += (p[f[0],j]) *
                    ((p[f[1],a]-p[f[0],a])*(p[f[2],b]-p[f[0],b]) -
                     (p[f[1],b]-p[f[0],b])*(p[f[2],a]-p[f[0],a]));
            }
            Require(dot > 0);
        }
        Require(cages["Pentagon"].Faces.Single().Length == 5);
        Require(cages["Open"].Faces.Single().Length == 4);
        var bad = cages["Open"];
        bad.Faces = new[] { bad.Faces[0], bad.Faces[0] };
        try { bad.Analyze(); throw new Exception("Duplicate face accepted"); }
        catch (InvalidDataException) {}
        using var applied = typeof(Checks).Assembly.GetManifestResourceStream("applied.blend");
        var baked = new BlendReader(applied).Read().ToDictionary(c => c.Name);
        Require(baked.Count == 2 && baked.ContainsKey("Shared") && baked.ContainsKey("Baked"));
        foreach (var c in baked.Values)
        {
            c.Analyze();
            Require(c.Faces.Length == 12 && c.Used.Length == 16);
            var low = new[] { 7, 2, 2 };
            var high = new[] { 11, 6, 4 };
            for (int j=0; j<3; j++)
            {
                var axis = Enumerable.Range(0,16).Select(i => c.Points[i,j]).ToArray();
                Require(Math.Abs(axis.Min()-low[j])<0.00001 && Math.Abs(axis.Max()-high[j])<0.00001);
            }
        }
        try
        {
            new BlendReader(new MemoryStream("BLENDER17-01v0503"u8.ToArray()));
            throw new Exception("Accepted truncated input");
        }
        catch (InvalidDataException) {}
        Console.WriteLine("Applied array and transforms retained, unapplied parent, scale, location, rotation and subdivision ignored.");
        Console.WriteLine("Native reader and cage checks passed");
    }
}
