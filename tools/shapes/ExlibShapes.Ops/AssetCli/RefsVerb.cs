using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Assets;

namespace ExpandedLib.Shapes.Ops.Assets;

/// <summary><c>asset refs TARGET</c>: a file, code, job id, lang key or
/// <c>shape#element</c>.</summary>
internal static class RefsVerb {
  public static int Run(string[] args, TextWriter output, string folder) {
    Args a = Args.Parse(
      args,
      new HashSet<string> { "--mod" },
      new HashSet<string> { "--all" }
    );
    string spec = a.Required(0, "TARGET");
    a.AtMost(1);

    IReadOnlyList<AssetHit> hits;
    int hash = spec.IndexOf('#');
    if (hash >= 0) {
      Target target = Shape(spec[..hash], a.Option("--mod"), folder);
      string name = spec[(hash + 1)..];
      var element = ElementAddress.Find(
        target.Index!.Document(target.Entry!)
          ?? throw new FormatException(target.Index.Problems[^1].Message),
        name,
        spec[..hash]
      );
      hits = AssetRefs.ToElement(
        target.Index,
        target.Folder!,
        target.Entry!,
        element.Path
      );
    } else if (IsFile(spec, folder)) {
      Target target = AssetCli.File(spec, a.Option("--mod"), folder);
      hits =
        target.Entry != null
          ? AssetRefs.ToFile(target.Index!, target.Folder!, target.Entry)
          : throw new CliUsageException($"{spec}: not in a mod");
    } else {
      var (mod, index) = AssetCli.Mod(a.Option("--mod"), folder);
      bool code =
        index.Definitions.Contains(spec)
        || index.Definitions.Contains(index.ModId + ":" + spec);
      hits = AssetRefs.ToName(index, mod, [spec], code);
    }

    if (hits.Count == 0)
      output.WriteLine($"nothing names {spec}");
    AssetCli.Dependents(
      [
        .. hits.Select(h =>
          $"{(h.Certain ? "names" : "see")}  {AssetCli.Shown(folder, h.File)}:"
          + $"{h.Line}  {h.Text}"
        ),
      ],
      a.Flag("--all"),
      output
    );
    return 0;
  }

  private static bool IsFile(string spec, string folder) =>
    spec.Split(':').Length == 3 || File.Exists(Path.GetFullPath(spec, folder));

  // A shape by path, kind:domain:path or domain:path.
  private static Target Shape(string spec, string? mod, string folder) {
    if (!IsFile(spec, folder) && spec.Contains(':'))
      spec = "shape:" + spec;
    Target target = AssetCli.File(spec, mod, folder);
    return target.Entry?.Kind == AssetKind.Shape
      ? target
      : throw new CliUsageException($"{spec}: not a shape of a mod");
  }
}
