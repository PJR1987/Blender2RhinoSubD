using System;
using System.Linq;
using System.IO;
using System.Runtime.InteropServices;
using Rhino;
using Rhino.Commands;
using Rhino.Input;
using Rhino.Input.Custom;
using Smoothing = Rhino.Geometry.SubDToBrepOptions.ExtraordinaryVertexProcessOption;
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
            => LoadScene(filename, doc, null, !options.BatchMode);

        internal static bool LoadScene(string filename, RhinoDoc doc, SubDToBrepOptions nurbs, bool interactive = true)
        {
            int added = 0, skipped = 0;
            string failure = null;
            string stage = "reading document units";
            try
            {
                double scale = doc.ModelUnitSystem == UnitSystem.None ? 1 :
                    RhinoMath.UnitScale(UnitSystem.Meters, doc.ModelUnitSystem);
                RhinoApp.WriteLine("BlendCage 3.1 reads local mesh data only. Apply transforms and modifiers in Blender to include them.");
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
                            if (nurbs != null)
                            {
                                stage = "converting SubD to NURBS";
                                using (var brep = ConvertToNurbs(sub, nurbs))
                                {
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
                Rhino.UI.Dialogs.ShowMessage(failure ?? "No mesh objects in the active Blender scene.", "BlendCage 3.1");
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
    
        internal static Brep ConvertToNurbs(SubD sub, SubDToBrepOptions options)
        {
            if (options.PackFaces) sub.PackFaces();
            var brep = sub.ToBrep(options);
            if (brep != null && brep.IsValid) return brep;
            brep?.Dispose();
            throw new InvalidDataException("NURBS conversion failed.");
        }

        internal static string PickFile()
        {
            var picker = new Rhino.UI.OpenFileDialog { Filter = "Blender files (*.blend)|*.blend" };
            return picker.ShowOpenDialog() ? picker.FileName : null;
        }
    }

    [Guid("298a86d3-3223-4836-8ea4-3e70ad5628b7")]
    public sealed class BlendToSubD : Command
    {
        public override string EnglishName => "BlendToSubD";

        protected override Result RunCommand(RhinoDoc doc, RunMode mode)
        {
            string path = Importer.PickFile();
            if (path == null) return Result.Cancel;
            return Importer.LoadScene(path, doc, null) ? Result.Success : Result.Failure;
        }
    }

    [Guid("23f7718e-ed8a-4c58-b466-b319d8c5f4ca")]
    public sealed class BlendToNurbs : Command
    {
        public override string EnglishName => "BlendToNurbs";

        internal static readonly (string Label, Smoothing Process)[] Choices =
        {
            ("G0", Smoothing.None),
            ("G1", Smoothing.LocalG1),
            ("G1x", Smoothing.LocalG1x),
            ("G1xx", Smoothing.LocalG1xx),
            ("G2", Smoothing.LocalG2)
        };

        protected override Result RunCommand(RhinoDoc doc, RunMode mode)
        {
            string path = Importer.PickFile();
            if (path == null) return Result.Cancel;

            var packed = new OptionToggle(false, "No", "Yes");
            int selected = 1;
            using var prompt = new GetOption();
            prompt.SetCommandPrompt("NURBS conversion options. Press Enter to import");
            prompt.AcceptNothing(true);
            while (true)
            {
                prompt.ClearCommandOptions();
                prompt.AddOptionToggle("PackFaces", ref packed);
                int list = prompt.AddOptionList("Curvature", Choices.Select(c => c.Label).ToArray(), selected);
                var result = prompt.Get();
                if (result == GetResult.Nothing) break;
                if (result != GetResult.Option) return Result.Cancel;
                if (prompt.OptionIndex() == list) selected = prompt.Option().CurrentListOptionIndex;
            }

            using var options = new SubDToBrepOptions(packed.CurrentValue, Choices[selected].Process);
            RhinoApp.WriteLine("BlendToNurbs PackFaces={0} Curvature={1}",
                options.PackFaces ? "Yes" : "No", Choices[selected].Label);
            return Importer.LoadScene(path, doc, options) ? Result.Success : Result.Failure;
        }
    }
}
