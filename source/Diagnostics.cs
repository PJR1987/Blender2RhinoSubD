using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Rhino;
using Rhino.Commands;
using Rhino.UI;

namespace BlendCage
{
    [Guid("7191bd5f-f23d-4218-ae96-047c2a44b621")]
    public sealed class BlendCageCheck : Command
    {
        public override string EnglishName => "BlendCageCheck";
        protected override Result RunCommand(RhinoDoc doc, RunMode mode)
        {
            var log = new StringBuilder();
            log.AppendLine($"BlendCage 3.0 / Rhino {RhinoApp.Version} / {RuntimeInformation.OSDescription}");
            string stage = "native file reading";
            int count = 0;
            try
            {
                using var stream = typeof(BlendCageCheck).Assembly.GetManifestResourceStream("check.blend");
                stage = "reading local cages";
                foreach (var cage in new BlendReader(stream).Read())
                {
                    stage = "validating " + cage.Name;
                    cage.Analyze();
                    stage = "creating SubD for " + cage.Name;
                    using var sub = Importer.Build(cage, 1000);
                    log.AppendLine($"{cage.Name} passed SubD ({sub.Faces.Count} faces).");
                    count++;
                }
                if (count != 3) throw new InvalidDataException($"Expected 3 objects, got {count}.");
                log.AppendLine("Sample passed. No objects added.");
            }
            catch (Exception ex)
            {
                log.AppendLine($"Failed during {stage}. {ex.GetType().Name} / {ex.Message}");
                if (ex is OperationCanceledException) return Result.Cancel;
                count = -1;
            }
            RhinoApp.WriteLine(log.ToString());
            if (mode == RunMode.Interactive) Dialogs.ShowMessage(log.ToString(), EnglishName);
            return count == 3 ? Result.Success : Result.Failure;
        }
    }
}
