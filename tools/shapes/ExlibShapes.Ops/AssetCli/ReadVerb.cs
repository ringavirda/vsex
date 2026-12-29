using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Assets;

namespace ExpandedLib.Shapes.Ops.Assets;

/// <summary><c>asset read FILE [POINTER|ELEMENT]</c>.</summary>
internal static class ReadVerb {
  public static int Run(string[] args, TextWriter output, string folder) {
    Args a = Args.Parse(
      args,
      new HashSet<string> { "--mod" },
      new HashSet<string>()
    );
    string spec = a.Required(0, "FILE");
    a.AtMost(2);
    Target target = AssetCli.File(spec, a.Option("--mod"), folder);
    string shown = AssetCli.Shown(folder, target.Path);
    PositionedJson doc = AssetWriter.Read(target.Path).Document;
    string? why =
      target.Entry == null
        ? null
        : new MadeFiles(target.Folder!, target.Index!).Why(target.Entry, true);
    bool shape =
      target.Entry?.Kind == AssetKind.Shape
      || target.Entry == null && doc.Root.Get("elements") != null;

    PositionedValue value = doc.Root;
    if (a.Positional.Count > 1) {
      string at = a.Positional[1];
      if (at.StartsWith('/'))
        value =
          doc.Find(at)
          ?? throw new CliUsageException($"{shown}: no value at {at}");
      else if (shape)
        value = ElementAddress.Find(doc, at, shown).Value;
      else
        throw new CliUsageException($"{shown}: not a pointer: {at}");
    }
    output.WriteLine(
      $"{shown}:{doc.LineColumn(value.Start).Line}"
        + (why == null ? "" : "  " + why)
    );
    if (shape && a.Positional.Count == 1) {
      output.WriteLine(
        "keys: " + string.Join(", ", doc.Root.Members.Select(m => m.Key))
      );
      output.WriteLine($"elements: {ShapeElements.Of(doc).Count}");
    } else {
      output.WriteLine(doc.Text[value.Start..value.End]);
    }
    return 0;
  }
}
