using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Assets;

namespace ExpandedLib.Shapes.Ops.Assets;

/// <summary><c>asset check [FILE...]</c>: schema, then references.</summary>
internal static class CheckVerb {
  public static int Run(
    string[] args,
    TextWriter output,
    TextWriter error,
    string folder
  ) {
    Args a = Args.Parse(
      args,
      new HashSet<string> { "--mod", "--schemas" },
      new HashSet<string>()
    );
    string? mod = a.Option("--mod");
    AssetIndex index;
    string root;
    List<AssetEntry> files = [];
    if (a.Positional.Count == 0) {
      (root, index) = AssetCli.Mod(mod, folder);
      files.AddRange(index.Entries);
    } else {
      Target first = AssetCli.File(a.Positional[0], mod, folder);
      (root, index) =
        first.Entry != null
          ? (first.Folder!, first.Index!)
          : throw new CliUsageException($"{a.Positional[0]}: not in a mod");
      foreach (string spec in a.Positional) {
        Target target = AssetCli.File(spec, root, folder);
        files.Add(
          index.Entry(target.Path)
            ?? throw new CliUsageException($"{spec}: not in the mod")
        );
      }
    }
    string? schemas =
      AssetCli.Schemas(a.Option("--schemas"), root, folder)
      ?? throw new CliUsageException("no schemas found; say --schemas DIR");

    CheckReport report = AssetCheck.Run(index, files, schemas);
    foreach (CheckFinding f in report.Findings)
      error.WriteLine(AssetCli.Line(folder, f));
    foreach (CheckFinding f in report.Unchecked)
      output.WriteLine("not checked  " + AssetCli.Line(folder, f));
    output.WriteLine(
      $"{report.WithoutSchema} files without a schema, checked for parsing and references"
    );
    return report.Findings.Any() ? 1 : 0;
  }
}
