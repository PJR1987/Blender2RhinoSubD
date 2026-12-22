using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Reflection;
using System.Runtime.Loader;

internal sealed class BlendReader
{
    // A private copy keeps the Rhino plug-in self-contained.
    static readonly Lazy<Type> Decoder = new(() => {
        using var dll = typeof(BlendReader).Assembly.GetManifestResourceStream("ZstdSharp.dll");
        return new AssemblyLoadContext("BlendCage.Zstd").LoadFromStream(dll)
            .GetType("ZstdSharp.DecompressionStream", true);
    });

    static Stream Decode(Stream input)
    {
        Span<byte> magic = stackalloc byte[4];
        input.ReadExactly(magic);
        input.Position = 0;
        if (magic.SequenceEqual("BLEN"u8)) return input;
        if (BitConverter.ToUInt32(magic) != 0xfd2fb528)
            throw new InvalidDataException("Expected a raw or Zstandard Blender 5.3 file.");
        var ctor = Decoder.Value.GetConstructors().First(c =>
            c.GetParameters()[0].ParameterType == typeof(Stream) &&
            c.GetParameters().Skip(1).All(p => p.IsOptional));
        return (Stream)ctor.Invoke(ctor.GetParameters().Select(p =>
            p.Position == 0 ? input : p.DefaultValue).ToArray());
    }

    readonly record struct Block(int Start, int Length, int Type, int Owner);
    readonly Dictionary<ulong,Block> ids = new();
    // DATA addresses can repeat across IDs. Never resolve a mesh array in another mesh.
    readonly Dictionary<(int,ulong),Block> local = new();
    readonly byte[] data;
    readonly Dna dna;
    readonly Block global;
    int Int(int p) => BitConverter.ToInt32(data,p);
    float Float(int p) => BitConverter.ToSingle(data,p);
    ulong Ptr(int p) => BitConverter.ToUInt64(data,p);
    string Text(int start,int size)
    {
        int end = Array.IndexOf(data,(byte)0,start,size);
        return Encoding.UTF8.GetString(data,start,(end<0 ? start+size : end)-start);
    }

    internal BlendReader(Stream input)
    {
        using var decoded = Decode(input);
        using var buf = new MemoryStream();
        var chunk = new byte[131072];
        int n;
        while ((n=decoded.Read(chunk))>0)
        {
            if (buf.Length+n > 1024L*1024*1024)
                throw new InvalidDataException("File exceeds 1 GiB decompressed limit.");
            buf.Write(chunk,0,n);
        }
        data = buf.GetBuffer();
        if (buf.Length<49 || !data.AsSpan(0,17).SequenceEqual("BLENDER17-01v0503"u8))
            throw new InvalidDataException("Please save the file in Blender 5.3.");
        int owner = 0;
        for (int p=17; p+32L<=buf.Length;)
        {
            string code = Text(p,4);
            if (code=="ENDB" && dna!=null && global.Length>0) return;
            ulong length = Ptr(p+16);
            if (length>(ulong)(buf.Length-p-32)) break;
            if (code!="DATA") owner=p;
            var b = new Block(p+32,(int)length,Int(p+4),owner);
            ulong address = Ptr(p+8);
            if (code=="DNA1") dna = new Dna(data,b.Start,b.Length);
            else if (code=="GLOB") global=b;
            else if (code=="DATA") local[(owner,address)] = b;
            else if (code is "SC" or "GR" or "OB" or "ME") ids[address]=b;
            p=b.Start+b.Length;
        }
        throw new InvalidDataException("Incomplete Blender file.");
    }

    int Field(Block b,string field) => checked(b.Start+dna[dna.Type(b.Type),field]);
    Block Follow(Block owner,int field,long min=1)
    {
        if (!local.TryGetValue((owner.Owner,Ptr(field)),out var b) || b.Length<min)
            throw new InvalidDataException("Missing or incomplete Blender data block.");
        return b;
    }

    IEnumerable<ulong> Links(Block collection,string list,string target)
    {
        ulong address=Ptr(Field(collection,list)+dna["ListBase","first"]);
        var seen = new HashSet<ulong>();
        while (address!=0)
        {
            if (!seen.Add(address) || !local.TryGetValue((collection.Owner,address),out var link))
                throw new InvalidDataException("Invalid collection links.");
            yield return Ptr(Field(link,target));
            address=Ptr(Field(link,"next"));
        }
    }

    internal IEnumerable<Cage> Read()
    {
        if (!ids.TryGetValue(Ptr(Field(global,"curscene")),out var scene))
            throw new InvalidDataException("Cannot locate the active scene.");
        int unit = Field(scene,"unit");
        double metres = data[unit+dna["UnitSettings","system"]]==0 ? 1 : Float(unit+dna["UnitSettings","scale_length"]);
        if (!double.IsFinite(metres) || metres<=0) throw new InvalidDataException("Invalid scene scale.");
        var pending = new Stack<Block>();
        pending.Push(Follow(scene,Field(scene,"master_collection")));
        var collections = new HashSet<Block>();
        var objects = new HashSet<ulong>();
        while (pending.TryPop(out var collection))
        {
            if (!collections.Add(collection)) continue;
            foreach (ulong child in Links(collection,"children","collection"))
                if (ids.TryGetValue(child,out var group)) pending.Push(group);
            foreach (ulong address in Links(collection,"gobject","ob"))
            {
                if (!objects.Add(address) || !ids.TryGetValue(address,out var obj)) continue;
                if (!ids.TryGetValue(Ptr(Field(obj,"data")),out var mesh) || dna.Type(mesh.Type)!="Mesh") continue;
                string name=Text(Field(obj,"id")+dna["ID","name"]+2,256);
                yield return ReadMesh(mesh,name,metres);
            }
        }
    }

    Cage ReadMesh(Block mesh,string name,double metres)
    {
        int nv=Int(Field(mesh,"totvert")), nf=Int(Field(mesh,"totpoly")), nc=Int(Field(mesh,"totloop"));
        if (nf==0) return new Cage {Name=name, Points=new double[0,3], Faces=Array.Empty<int[]>()};
        if (nv<3 || nf<1 || nc<3L*nf) throw new InvalidDataException("Invalid mesh counts in "+name);
        int storage=Field(mesh,"attribute_storage");
        int count=Int(storage+dna["AttributeStorage","dna_attributes_num"]);
        int stride=dna.Size("Attribute");
        if (stride<1 || count<1) throw new InvalidDataException("Missing mesh attributes.");
        var attrs=Follow(mesh,storage+dna["AttributeStorage","dna_attributes"],(long)count*stride);
        int ArrayStart(string key,long bytes)
        {
            for (int i=0;i<count;i++)
            {
                int item=attrs.Start+i*stride;
                var label=Follow(mesh,item+dna["Attribute","name"]);
                if (Text(label.Start,label.Length)!=key) continue;
                var array=Follow(mesh,item+dna["Attribute","data"]);
                if (dna.Type(array.Type)!="AttributeArray")
                    throw new InvalidDataException("Unsupported attribute storage for "+key);
                return Follow(mesh,Field(array,"data"),bytes).Start;
            }
            throw new InvalidDataException("Missing "+key+" in "+name);
        }
        int positions=ArrayStart("position",12L*nv);
        int corners=ArrayStart(".corner_vert",4L*nc);
        int offsets=Follow(mesh,Field(mesh,"poly_offset_indices"),4L*(nf+1)).Start;
        var cage=new Cage { Name=name, Points=new double[nv,3], Faces=new int[nf][] };
        // Only saved local coordinates. No object matrix, parent, modifier or winding adjustment.
        for (int v=0;v<nv;v++)
            for (int j=0;j<3;j++) cage.Points[v,j]=Float(positions+12*v+4*j)*metres;
        if (Int(offsets)!=0 || Int(offsets+4*nf)!=nc) throw new InvalidDataException("Invalid corner range.");
        for (int f=0;f<nf;f++)
        {
            int a=Int(offsets+4*f), b=Int(offsets+4*f+4);
            if (b>nc || b<a+3 || b-a>65535) throw new InvalidDataException("Invalid polygon range.");
            var face=cage.Faces[f]=new int[b-a];
            for (int i=a;i<b;i++) face[i-a]=Int(corners+4*i);
        }
        return cage;
    }
}
