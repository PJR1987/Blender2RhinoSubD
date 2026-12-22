using System;
using System.Linq;
using System.IO;
using System.Runtime.InteropServices;
using Rhino;
using Rhino.Commands;
using Rhino.FileIO;
using Rhino.Geometry;
using Rhino.PlugIns;

[assembly: Guid("83438f04-412e-4455-9441-983fd418315b")]

namespace BlendCage
{
    [Guid("83438f04-412e-4455-9441-983fd418315b")]
    public sealed class Importer : FileImportPlugIn
    {
        protected override FileTypeList AddFileTypes(FileReadOptions options)
        {
            var types = new FileTypeList();
            types.AddFileType("Blender control cages", "blend");
            return types;
        }

        protected override bool ReadFile(string filename, int index, RhinoDoc doc, FileReadOptions options)
            => LoadScene(filename, doc, false, !options.BatchMode);

        internal static bool LoadScene(string filename, RhinoDoc doc, bool nurbs, bool interactive = true)
        {
            int added = 0, skipped = 0;
            string failure = null;
            string stage = "reading document units";
            try
            {
                double scale = doc.ModelUnitSystem == UnitSystem.None ? 1 :
                    RhinoMath.UnitScale(UnitSystem.Meters, doc.ModelUnitSystem);
                RhinoApp.WriteLine("BlendCage 3.0 reads local mesh data only. Apply transforms and modifiers in Blender to include them.");
                stage = "reading the Blender 5.3 file";
                using var stream = File.OpenRead(filename);
                foreach (var cage in new BlendReader(stream).Read())
                {
                    try
                    {
                        stage = "checking topology";
                        cage.Analyze();
                        stage = "constructing SubD";
                        using (var sub = Build(cage, scale))
                        using (var attr = doc.CreateDefaultAttributes())
                        {
                            stage = "setting the object name";
                            attr.Name = cage.Name;
                            Guid id;
                            if (nurbs)
                            {
                                stage = "converting SubD to NURBS";
                                using (var brep = sub.ToBrep(SubDToBrepOptions.Default))
                                {
                                    if (brep == null || !brep.IsValid)
                                        throw new InvalidDataException("NURBS conversion failed.");
                                    id = doc.Objects.AddBrep(brep, attr);
                                }
                            }
                            else
                            {
                                stage = "adding SubD to Rhino";
                                id = doc.Objects.AddSubD(sub, attr);
                            }
                            if (id == Guid.Empty) throw new InvalidDataException("Rhino rejected geometry.");
                            added++;
                        }
                    }
                    catch (Exception ex) when (ex is InvalidDataException || ex is ArgumentException || ex is InvalidOperationException)
                    {
                        skipped++;
                        failure ??= $"{cage.Name} failed while {stage}. {ex.Message}";
                        RhinoApp.WriteLine("Skipped {0} while {1}. {2}", cage.Name, stage, ex.Message);
                    }
                }
            }
            catch (Exception ex)
            {
                failure = $"Stopped while {stage}. {ex.Message}";
                RhinoApp.WriteLine("BlendCage {0}", failure);
                if (ex is OperationCanceledException) return false;
            }
            RhinoApp.WriteLine("BlendCage imported {0} objects, skipped {1}.", added, skipped);
            if (added > 0) doc.Views.Redraw();
            else if (interactive)
                Rhino.UI.Dialogs.ShowMessage(failure ?? "No mesh objects in the active Blender scene.", "BlendCage 3.0");
            return added > 0;
        }

        internal static SubD Build(Cage c, double scale)
        {
            // RhinoCommon uses a temporary mesh to construct the control net.
            // Never add this mesh to the document or subdivide it.
            using (var mesh = new Mesh())
            using (var options = SubDCreationOptions.Smooth)
            {
                mesh.Vertices.UseDoublePrecisionVertices = true;
                var index = new int[c.Used.Length];
                for (int i = 0; i < index.Length; i++)
                {
                    if (!c.Used[i]) continue;
                    var p = new Point3d(c.Points[i,0]*scale, c.Points[i,1]*scale, c.Points[i,2]*scale);
                    if (!p.IsValid) throw new InvalidDataException("Invalid control point.");
                    index[i] = mesh.Vertices.Add(p);
                }
                foreach (var loop in c.Faces)
                {
                    if (loop.Length == 3)
                        mesh.Faces.AddFace(index[loop[0]], index[loop[1]], index[loop[2]]);
                    else if (loop.Length == 4)
                        mesh.Faces.AddFace(index[loop[0]], index[loop[1]], index[loop[2]], index[loop[3]]);
                    else
                    {
                        var boundary = loop.Select(i => index[i]).ToArray();
                        var polyline = new Polyline(boundary.Select(i => mesh.Vertices.Point3dAt(i)));
                        polyline.Add(polyline[0]);
                        var triangles = polyline.TriangulateClosedPolyline();
                        if (triangles == null || triangles.Length != loop.Length - 2)
                            throw new InvalidDataException("Cannot triangulate the n-gon boundary.");
                        var parts = triangles.Select(t => mesh.Faces.AddFace(
                            boundary[t.A], boundary[t.B], boundary[t.C])).ToArray();
                        var ngon = MeshNgon.Create(boundary, parts);
                        if (mesh.Ngons.AddNgon(ngon) < 0)
                            throw new InvalidDataException("Rhino could not build an n-gon.");
                    }
                }
                if (!mesh.IsValidWithLog(out var meshLog)) throw new InvalidDataException("Invalid control mesh. " + meshLog);
                options.InterpolateMeshVertices = false;
                var sub = SubD.CreateFromMesh(mesh, options);
                if (sub == null || !sub.IsValid || sub.Faces.Count != c.Faces.Length ||
                    sub.Vertices.Count != mesh.Vertices.Count || sub.Edges.Count != c.Uses.Count)
                {
                    sub?.Dispose();
                    throw new InvalidDataException("Rhino could not preserve the cage. Check coincident vertices and n-gons.");
                }
                return sub;
            }
        }
    }

    [Guid("23f7718e-ed8a-4c58-b466-b319d8c5f4ca")]
    public sealed class BlendToNurbs : Command
    {
        public override string EnglishName => "BlendToNurbs";
        protected override Result RunCommand(RhinoDoc doc, RunMode mode)
        {
            var picker = new Rhino.UI.OpenFileDialog { Filter = "Blender files (*.blend)|*.blend" };
            if (!picker.ShowOpenDialog()) return Result.Cancel;
            return Importer.LoadScene(picker.FileName, doc, true) ? Result.Success : Result.Failure;
        }
    }
}
