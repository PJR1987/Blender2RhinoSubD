using System;
using System.IO;
using System.Text;
using System.Collections.Generic;

// Blender 5.3 SDNA describes the packed fields, including explicit padding.
internal sealed class Dna
{
    readonly Dictionary<(string,string), int> offsets = new();
    readonly Dictionary<string,int> sizes = new();
    readonly string[] structures;
    internal string Type(int i) => structures[i];
    internal int Size(string type) => sizes[type];
    internal int this[string type, string field] =>
        offsets.TryGetValue((type,field), out var value) ? value :
            throw new InvalidDataException($"Missing Blender field {type}.{field}.");

    internal Dna(byte[] data, int start, int length)
    {
        using var s = new MemoryStream(data,start,length,false);
        using var r = new BinaryReader(s);
        void Tag(string tag)
        {
            s.Position = (s.Position+3)&~3L;
            if (Encoding.ASCII.GetString(r.ReadBytes(4)) != tag)
                throw new InvalidDataException("Invalid Blender DNA section " + tag);
        }
        int Count()
        {
            int n = r.ReadInt32();
            if ((uint)n > 65536) throw new InvalidDataException("Invalid DNA count.");
            return n;
        }
        string[] Strings(string tag)
        {
            Tag(tag);
            var values = new string[Count()];
            for (int i=0;i<values.Length;i++)
            {
                int p = (int)s.Position;
                while (r.ReadByte()!=0) { }
                values[i] = Encoding.ASCII.GetString(data,start+p,(int)s.Position-p-1);
            }
            return values;
        }
        Tag("SDNA");
        var names = Strings("NAME");
        var types = Strings("TYPE");
        Tag("TLEN");
        foreach (string type in types) sizes[type] = r.ReadUInt16();
        Tag("STRC");
        structures = new string[Count()];
        for (int i=0;i<structures.Length;i++)
        {
            string type = structures[i] = types[r.ReadUInt16()];
            int count = r.ReadUInt16(), offset = 0;
            for (int j=0;j<count;j++)
            {
                string member = types[r.ReadUInt16()];
                string raw = names[r.ReadUInt16()];
                var parts = raw.Split('[');
                int bytes = raw.Contains('*') ? 8 : Size(member);
                foreach (var dim in parts.AsSpan(1))
                    bytes = checked(bytes * int.Parse(dim.TrimEnd(']')));
                offsets[(type,parts[0].TrimStart('*'))] = offset;
                offset = checked(offset+bytes);
            }
        }
    }
}
