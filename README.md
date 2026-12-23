# Blender2RhinoSubD for Rhino 9

Reads local mesh cages directly from Blender 5 files (5.0 or newer). Rhino needs only BlendCage.rhp. No Blender executable, Python installation or path configuration is required.

## Prepare your model

Save a copy of your Blender project. Apply any modifiers you want to include and use Object → Apply → All Transforms for objects whose placement, orientation and size you want baked into the mesh. Verify the resulting mesh and save the file. Applying a Subdivision Surface modifier will import the denser cage.

Only the saved vertex coordinates and polygon loops are read. Object and parent transforms, constraints, animation, shape-key evaluation and unapplied modifiers are ignored. Meshes sharing the same local coordinates overlap, even with different object placements. Blender scene units are converted to Rhino model units. With Blender units set to None, one Blender unit represents one metre. A unitless Rhino document receives numerical metres.

## Install

1. Extract the ZIP to a permanent folder. If Windows blocks the download, check the ZIP's Properties for Unblock before extraction.
2. If upgrading, close Rhino and replace the installed BlendCage.rhp. Versions share a plug-in ID. For a first install, run PlugInManager in Rhino 9 and install BlendCage.rhp.
3. Run BlendCageCheck. It reads an embedded Blender 5.3 sample and builds three temporary Rhino SubDs. It checks all ten NURBS option combinations on the cube without adding objects to your document. Check the report for version 3.1. BlendCageSetup has been removed.

## Import

- Run `BlendToSubD` and select a .blend file to create editable SubDs. File → Import → Blender control cages (*.blend) uses the same importer.
- Run `BlendToNurbs` and select a .blend file. Adjust **PackFaces** and **Curvature** on the Rhino command line, then press Enter to import all objects as NURBS Breps. Esc cancels before import. Each run starts with **PackFaces=No** and **Curvature=G1**, matching the earlier defaults.
- **PackFaces=Yes** lets Rhino combine compatible rectangular quad grids into larger patches. Creases and irregular topology limit packing. **No** leaves patches unpacked.
- Check Rhino command history for skipped objects. If the import stops after adding some objects, those objects may remain.

### Curvature choices

Rhino applies these settings around extraordinary vertices. They do not guarantee the same continuity across every seam.

| Choice | Rhino conversion |
| --- | --- |
| G0 | Keep the original patches with no additional smoothing. |
| G1 | Match tangency at the vertex. |
| G1x | Match tangency at the vertex and improve tangency along nearby edges. |
| G1xx | Match tangency at the vertex and along nearby edges using a double knot. |
| G2 | Match curvature at the vertex. This can increase deviation from the SubD. |

## Scope

Targets the Blender 5.3 little-endian 17-01 file format, uncompressed or Zstandard compressed. Reads the saved active scene's local mesh objects, including hidden objects and nested collections. The plug-in does not follow external library files or generate collection instances. It skips isolated vertices and loose edges. Materials, crease weights and UVs are omitted. No geometry is welded or repaired by the reader. Rhino conversions that change vertex, edge or face counts are rejected. Invalid topology or unsupported attribute storage can prevent import. Files are read into memory with a 1 GiB decompressed limit.

## Verification

The release compiled against RhinoCommon 9.0.26300.9401 on .NET 8. The file reader was tested with Blender 5.3.1 fixtures. Rhino runtime loading, SubD construction and Brep conversion still need verification in Rhino.

- source/tests/check.blend is compressed. In a millimetre document expect Cagé to have a 20 mm cubic control cage centered on the origin. Its negative scale, translation, array and subdivision are ignored. Open and Pentagon are one face each. These objects overlap.
- source/tests/applied.blend is uncompressed. Baked and Shared should coincide. Each has an applied array of two cubes, with 16 vertices and 12 faces. Later transforms, parent location and subdivision are ignored.
- From source with .NET 8 SDK, run `dotnet run --project tests` and `dotnet build -c Release`. The Python scripts are optional fixture generators for developers only.

The plug-in embeds ZstdSharp.Port 0.8.7 for Zstandard decompression. See ZstdSharp-LICENSE.txt.
