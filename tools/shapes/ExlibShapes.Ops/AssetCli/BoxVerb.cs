using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ExpandedLib.Assets;
using ExpandedLib.Shapes.Checks;
using ExpandedLib.Shapes.Ops.Boxes;
using Newtonsoft.Json.Linq;

namespace ExpandedLib.Shapes.Ops.Assets;

/// <summary><c>asset box list|set|move|add|remove FILE ...</c>.</summary>
internal static class BoxVerb {
  private const string Usage =
    "usage: asset box {list,set,move,add,remove} FILE";

  private static readonly string[] Faces = ["x1", "y1", "z1", "x2", "y2", "z2"];

  public static int Run(
    string[] args,
    TextWriter output,
    TextWriter error,
    string folder
  ) {
    if (args is not [var sub, .. var rest])
      throw new CliUsageException(Usage);
    var (values, flags) = sub switch {
      "list" => (new[] { "--cell", "--stage" }, Array.Empty<string>()),
      "set" or "remove" => (Array.Empty<string>(), ["--dry-run", "--all"]),
      "move" => (["--by", "--cell"], ["--dry-run", "--all"]),
      "add" => (["--stage"], ["--dry-run", "--all"]),
      _ => throw new CliUsageException(Usage),
    };
    var faces = new List<string>();
    var others = new List<string>();
    for (int i = 0; i < rest.Length; i++)
      if (sub == "set" && rest[i] == "--face" && i + 1 < rest.Length)
        faces.Add(rest[++i]);
      else if (
        sub == "set"
        && rest[i].StartsWith("--face=", StringComparison.Ordinal)
      )
        faces.Add(rest[i]["--face=".Length..]);
      else
        others.Add(rest[i]);
    Args a = Args.Parse(
      others,
      new HashSet<string>(values) { "--mod" },
      new HashSet<string>(flags)
    );

    Target target = AssetCli.File(
      a.Required(0, "FILE"),
      a.Option("--mod"),
      folder
    );
    string shown = AssetCli.Shown(folder, target.Path);
    if (target.Entry is { Kind: not AssetKind.Layout })
      throw new CliUsageException($"{shown}: not a layout file");
    var edits = new EditSet();
    PositionedJson old = edits.Document(target.Path);
    if (old.Find("/cells") == null)
      throw new CliUsageException($"{shown}: not a layout file");
    var boxes = new LayoutBoxes(old);

    if (sub == "list") {
      a.AtMost(1);
      return List(boxes, old, a, shown, output);
    }

    int Refuse(string reason) {
      error.WriteLine($"{shown}: {reason}");
      return 1;
    }
    MadeFiles? made =
      target.Entry == null ? null : new(target.Folder!, target.Index!);
    if (made?.Why(target.Entry!, true) is { } why)
      return Refuse(why);

    PositionedJson changed;
    IReadOnlyList<BoxChange> changes;
    try {
      (int[] cell, bool pin, Func<BoxDoc, BoxDoc> edit) = sub switch {
        "set" => Set(boxes, a, faces, shown),
        "move" => Move(boxes, a, shown),
        "add" => Add(boxes, a, shown),
        _ => Remove(boxes, a, shown),
      };
      changed = boxes.Edit(cell, pin, edit, out changes);
    } catch (BoxOpException e) {
      return Refuse(e.Message);
    }
    if (changed.Text == old.Text) {
      output.WriteLine("nothing to change");
      return 0;
    }
    edits.Put(target.Path, changed);

    List<string> see = [];
    if (target.Entry is { } entry) {
      string reference = entry.Location;
      foreach (
        AssetEntry blocktype in target.Index!.OfKind(AssetKind.BlockType)
      ) {
        if (target.Index!.Document(blocktype) is not { } doc)
          continue;
        JObject definition = JObject.Parse(
          doc.Text,
          new JsonLoadSettings { CommentHandling = CommentHandling.Ignore }
        );
        foreach (var (type, pointer) in Rows(definition, reference)) {
          try {
            DefinitionLayouts.Resolved(
              definition,
              blocktype.FullPath,
              type,
              changed.Text
            );
          } catch (LayoutFileException e) {
            return Refuse(e.Message);
          }
          int line = doc.LineColumn(doc.Find(pointer)!.Start).Line;
          see.Add(
            $"see  {AssetCli.Shown(folder, blocktype.FullPath)}:{line}  "
              + doc.Text.Split('\n')[line - 1].Trim()
          );
        }
      }
      string path = reference[(reference.IndexOf(':') + 1)..];
      string tests = Path.Combine(target.Folder!, "tests");
      see.AddRange(
        SourceLiterals
          .Read(target.Folder!)
          .Where(l =>
            l.File.StartsWith(
              tests + Path.DirectorySeparatorChar,
              StringComparison.Ordinal
            )
            && (
              l.Value == path
              || l.Value == path + ".json"
              || l.Value == reference
              || l.Value.EndsWith(
                "layouts/" + path + ".json",
                StringComparison.Ordinal
              )
            )
          )
          .Select(l =>
            $"see  {AssetCli.Shown(folder, l.File)}:{l.Line}  {l.Source}"
          )
      );
    }

    if (!a.Flag("--dry-run"))
      edits.Write();
    foreach (BoxChange c in changes)
      output.WriteLine(
        $"changed  {shown}  {c.Pointer}  {c.Old ?? "none"} -> {c.New ?? "none"}"
      );
    if (
      sub == "move"
      && a.Option("--cell") is { } moved
      && boxes.Boxes.Any(b =>
        b.List == "doors" && b.Cell.SequenceEqual(Cell(moved))
      )
    )
      output.WriteLine("door boxes stay: use asset set");
    if (target.Entry == null)
      output.WriteLine("not in a mod: dependents not looked for");
    else
      AssetCli.Dependents(see, a.Flag("--all"), output);
    return 0;
  }

  // The attributes rows of a blocktype that name the layout: the shared one with a null type, and
  // each attributesByType entry that names it itself.
  private static IEnumerable<(string? Type, string Pointer)> Rows(
    JObject definition,
    string reference
  ) {
    if ((string?)definition["attributes"]?["layout"] == reference)
      yield return (null, "/attributes/layout");
    foreach (
      JProperty type in (
        definition["attributesByType"] as JObject
      )?.Properties() ?? []
    )
      if ((string?)(type.Value as JObject)?["layout"] == reference)
        yield return (
          type.Name,
          JsonEdit.Pointer("/attributesByType", type.Name) + "/layout"
        );
  }

  private static int List(
    LayoutBoxes boxes,
    PositionedJson doc,
    Args a,
    string shown,
    TextWriter output
  ) {
    int[]? cell = a.Option("--cell") is { } c ? Cell(c) : null;
    IReadOnlyList<string> stages = boxes.Doc.Stages ?? [];
    int? stage = null;
    if (a.Option("--stage") is { } name)
      stage = Stage(stages, name, shown);
    foreach (LayoutBox b in boxes.Boxes) {
      if (cell != null && !b.Cell.SequenceEqual(cell))
        continue;
      int from = b.Stage == null ? 0 : Stage(stages, b.Stage, shown);
      if (
        stage is { } s
        && (s < from || b.Until != null && s >= Stage(stages, b.Until, shown))
      )
        continue;
      output.WriteLine(
        $"{b.Address}  {boxes.Text(b)}"
          + (
            b.Stage == null && b.Until == null
              ? ""
              : $"  stage {b.Stage}-{b.Until}"
          )
          + (b.Control == null ? "" : $"  control {b.Control}")
      );
    }
    if (cell == null && stage == null) {
      var drawn = doc.Find("/stages")?.Items ?? [];
      for (int i = 0; i < drawn.Count; i++)
        output.WriteLine($"stage  {drawn[i].Get("name")?.Text}  /stages/{i}");
    }
    return 0;
  }

  private static (int[], bool, Func<BoxDoc, BoxDoc>) Set(
    LayoutBoxes boxes,
    Args a,
    List<string> faces,
    string shown
  ) {
    LayoutBox box = Named(boxes, a.Required(1, "BOX"), shown);
    if (faces.Count > 0) {
      a.AtMost(2);
      var set = faces
        .Select(f =>
          f.Split('=') is [var face, var v]
          && Array.IndexOf(Faces, face) >= 0
          && double.TryParse(
            v,
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out double value
          )
            ? (Face: face, Value: value)
            : throw new CliUsageException($"not FACE=VALUE: {f}")
        )
        .ToList();
      double[] was = boxes.DocBoxOf(box).Box;
      // Faces that grow the box go first, so no step on the way has a min face at its max face.
      bool Grows((string Face, double Value) f) {
        int i = Array.IndexOf(Faces, f.Face);
        return i < 3 ? f.Value < was[i] : f.Value > was[i];
      }
      return (
        box.Cell,
        false,
        d =>
          set.OrderBy(f => Grows(f) ? 0 : 1)
            .Aggregate(
              d,
              (doc, f) => BoxOps.SetFace(doc, box.Uid, f.Face, f.Value).Doc
            )
      );
    }
    double[] six = Numbers(a.Required(2, "x1,y1,z1,x2,y2,z2"), 6);
    a.AtMost(3);
    return (box.Cell, false, d => BoxOps.SetBox(d, box.Uid, six).Doc);
  }

  private static (int[], bool, Func<BoxDoc, BoxDoc>) Move(
    LayoutBoxes boxes,
    Args a,
    string shown
  ) {
    double[] by = Numbers(
      a.Option("--by") ?? throw new CliUsageException("missing --by dx,dy,dz"),
      3
    );
    int[] cell;
    List<string> uids;
    if (a.Option("--cell") is { } named) {
      a.AtMost(1);
      cell = Held(boxes, Cell(named), shown);
      uids =
      [
        .. boxes
          .Boxes.Where(b =>
            b.Cell.SequenceEqual(cell)
            && b.List != "doors"
            && !BoxDoes.IsRecord(boxes.CellAt(cell), boxes.DocBoxOf(b))
          )
          .Select(b => b.Uid)
          .Distinct(),
      ];
    } else {
      LayoutBox box = Named(boxes, a.Required(1, "BOX"), shown);
      a.AtMost(2);
      cell = box.Cell;
      uids = [box.Uid];
    }
    return (
      cell,
      false,
      d => uids.Aggregate(d, (doc, uid) => BoxOps.MoveBox(doc, uid, by).Doc)
    );
  }

  private static (int[], bool, Func<BoxDoc, BoxDoc>) Add(
    LayoutBoxes boxes,
    Args a,
    string shown
  ) {
    int[] cell = Held(boxes, Cell(a.Required(1, "x,y,z")), shown);
    string list = a.Required(2, "collision|selection|control:ID");
    double[] six = Numbers(a.Required(3, "x1,y1,z1,x2,y2,z2"), 6);
    a.AtMost(4);
    string? id = null;
    BoxKind kind;
    if (list == "collision")
      kind = BoxKind.Collision;
    else if (list == "selection")
      kind = BoxKind.Selection;
    else if (list.StartsWith("control:", StringComparison.Ordinal)) {
      kind = BoxKind.Control;
      id = list["control:".Length..];
      if (!boxes.Doc.Controls.Any(c => c.Id == id))
        throw new CliUsageException($"{shown}: no control {id}");
    } else
      throw new CliUsageException(
        $"not collision, selection or control:ID: {list}"
      );

    int from = 0;
    int? until = null;
    if (a.Option("--stage") is { } range) {
      IReadOnlyList<string> stages = boxes.Doc.Stages ?? [];
      List<string> names = [.. stages];
      int dash = Enumerable
        .Range(0, range.Length)
        .FirstOrDefault(
          i =>
            range[i] == '-'
            && names.Contains(range[..i])
            && names.Contains(range[(i + 1)..]),
          -1
        );
      if (dash < 0 || names.Contains(range))
        from = Stage(stages, range, shown);
      else {
        from = names.IndexOf(range[..dash]);
        until = names.IndexOf(range[(dash + 1)..]);
      }
    }
    int at = boxes.Doc.IndexOf(cell[0], cell[1], cell[2]);
    return (
      cell,
      kind != BoxKind.Collision,
      d => {
        BoxDoc added = BoxOps.AddBox(d, cell, kind, six, id).Doc;
        Cell c = added.Cells[at];
        DocBox box = c.Boxes[^1] with { Stage = from, Until = until };
        return added with {
          Cells = added.Cells.SetItem(
            at,
            c with {
              Boxes = c.Boxes.SetItem(c.Boxes.Count - 1, box),
            }
          ),
        };
      }
    );
  }

  private static (int[], bool, Func<BoxDoc, BoxDoc>) Remove(
    LayoutBoxes boxes,
    Args a,
    string shown
  ) {
    LayoutBox box = Named(boxes, a.Required(1, "BOX"), shown);
    a.AtMost(2);
    return (box.Cell, false, d => BoxOps.DeleteBox(d, box.Uid).Doc);
  }

  // The box an address names, for a change: not a door's, and not another box's particle switch.
  private static LayoutBox Named(
    LayoutBoxes boxes,
    string address,
    string shown
  ) {
    var found = boxes.Boxes.Where(b => b.Address == address).ToList();
    if (found.Count == 0) {
      var several = boxes
        .Boxes.Where(b =>
          b.Address.StartsWith(address + "/", StringComparison.Ordinal)
        )
        .Select(b => b.Address)
        .ToList();
      throw new CliUsageException(
        several.Count == 0
          ? $"{shown}: no box {address}"
          : $"{shown}: {address} names {string.Join(", ", several)}"
      );
    }
    LayoutBox box = found[0];
    if (box.List == "doors")
      throw new BoxOpException(
        $"a door box is not edited here: asset set {box.Numbers}"
      );
    Cell cell = boxes.CellAt(box.Cell);
    DocBox doc = boxes.DocBoxOf(box);
    if (BoxDoes.IsRecord(cell, doc)) {
      var of = boxes.Boxes.First(b =>
        b.List != "particle"
        && b.Cell.SequenceEqual(box.Cell)
        && boxes.DocBoxOf(b).Box.SequenceEqual(doc.Box)
      );
      throw new BoxOpException(
        $"{address} is the particle switch of {of.Address}; edit that box"
      );
    }
    return box;
  }

  private static int[] Held(LayoutBoxes boxes, int[] cell, string shown) =>
    boxes.Doc.IndexOf(cell[0], cell[1], cell[2]) >= 0
      ? cell
      : throw new CliUsageException(
        $"{shown}: no cell {cell[0]},{cell[1]},{cell[2]}"
      );

  private static int Stage(
    IReadOnlyList<string> stages,
    string name,
    string shown
  ) {
    for (int i = 0; i < stages.Count; i++)
      if (stages[i] == name)
        return i;
    throw new CliUsageException($"{shown}: no stage {name}");
  }

  private static int[] Cell(string text) =>
    text.Split(',') is { Length: 3 } parts
    && parts.All(p =>
      int.TryParse(
        p,
        NumberStyles.AllowLeadingSign,
        CultureInfo.InvariantCulture,
        out _
      )
    )
      ? [.. parts.Select(p => int.Parse(p, CultureInfo.InvariantCulture))]
      : throw new CliUsageException($"not a cell x,y,z: {text}");

  private static double[] Numbers(string text, int count) {
    string[] parts = text.Split(',');
    var values = new double[parts.Length];
    bool parsed = true;
    for (int i = 0; i < parts.Length; i++)
      parsed &= double.TryParse(
        parts[i],
        NumberStyles.Float,
        CultureInfo.InvariantCulture,
        out values[i]
      );
    return parsed && parts.Length == count
      ? values
      : throw new CliUsageException($"not {count} numbers: {text}");
  }
}
