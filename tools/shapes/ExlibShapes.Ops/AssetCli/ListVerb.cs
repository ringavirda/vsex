using System;
using System.Collections.Generic;
using System.IO;
using ExpandedLib.Assets;

namespace ExpandedLib.Shapes.Ops.Assets;

/// <summary><c>asset list [KIND] [--match TEXT]</c>.</summary>
internal static class ListVerb {
  public static int Run(string[] args, TextWriter output, string folder) {
    Args a = Args.Parse(
      args,
      new HashSet<string> { "--mod", "--match" },
      new HashSet<string>()
    );
    a.AtMost(1);
    AssetKind? kind =
      a.Positional.Count > 0 ? AssetCli.Kind(a.Positional[0]) : null;
    var (mod, index) = AssetCli.Mod(a.Option("--mod"), folder);
    var made = new MadeFiles(mod, index);
    foreach (var entry in index.Entries) {
      string path = AssetCli.Shown(folder, entry.FullPath);
      if (
        kind != null && entry.Kind != kind
        || a.Option("--match") is { } match
          && !path.Contains(match, StringComparison.Ordinal)
      )
        continue;
      string? why = made.Why(entry);
      output.WriteLine(
        $"{path}  {AssetCli.KindName(entry.Kind)}"
          + (why == null ? "" : "  " + why)
      );
    }
    return 0;
  }
}
