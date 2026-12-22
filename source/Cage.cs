using System;
using System.Collections.Generic;
using System.IO;

internal sealed class Cage
{
    internal string Name;
    internal double[,] Points;
    internal int[][] Faces;
    internal readonly Dictionary<(int, int), int> Uses = new Dictionary<(int, int), int>();
    internal bool[] Used;

    internal static (int, int) Key(int a, int b) => a < b ? (a, b) : (b, a);

    internal void Analyze()
    {
        if (Faces.Length == 0) throw new InvalidDataException("No polygon faces.");
        Uses.Clear();
        int n = Points.GetLength(0);
        Used = new bool[n];

        var directed = new HashSet<(int, int)>();
        foreach (var loop in Faces)
        {
            if (loop.Length < 3 || loop.Length > 65535 || new HashSet<int>(loop).Count != loop.Length)
                throw new InvalidDataException("Invalid polygon.");
            for (int i = 0; i < loop.Length; i++)
            {
                int a = loop[i], b = loop[(i + 1) % loop.Length];
                if (a < 0 || a >= n) throw new InvalidDataException("Invalid vertex index.");
                Used[a] = true;
                if (!directed.Add((a, b)))
                    throw new InvalidDataException("Non-manifold edge or inconsistent face winding.");
                Uses[Key(a, b)] = directed.Contains((b, a)) ? 2 : 1;
            }
        }
        var degree = new int[n];
        foreach (var pair in Uses)
        {
            if (pair.Value != 1) continue;
            var (a, b) = pair.Key;

            if (++degree[a] > 2 || ++degree[b] > 2)
                throw new InvalidDataException("Non-manifold boundary.");
        }
    }
}
