using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ExpandedLib.Assets;
using Newtonsoft.Json.Linq;

namespace ExpandedLib.Shapes.Ops.Boxes;

// One box entry of a layout file. Address is x,y,z/list/n, x,y,z/controls/id[/n] or
// x,y,z/doors/control/leaf/n; Numbers points at its six numbers, Item at what a removal takes out.
internal sealed record LayoutBox(
  string Address,
  int[] Cell,
  string List,
  string Numbers,
  string Item,
  string Uid,
  string? Stage,
  string? Until,
  string? Control
);

/// <summary>A change of one value of a layout file: the pointer as the file read had it, and the texts
/// before and after, null where there is none.</summary>
internal sealed record BoxChange(string Pointer, string? Old, string? New);

// The addresses of a layout file's boxes, to the editor document's uids and back, and an edited cell
// written into the file's text.
internal sealed class LayoutBoxes {
  private readonly JObject layout;
  private readonly PositionedJson file;

  public BoxDoc Doc { get; }
  public IReadOnlyList<LayoutBox> Boxes { get; }

  public LayoutBoxes(PositionedJson file) {
    this.file = file;
    layout = JObject.Parse(
      file.Text,
      new JsonLoadSettings { CommentHandling = CommentHandling.Ignore }
    );
    var sources = new List<(string Pointer, string Uid)>();
    Doc = LayoutDoc.Read(layout, null, null, sources);
    Boxes = [.. sources.Select(s => Box(s.Pointer, s.Uid))];
  }

  // Pointer is /cells/i/list/n, /cells/i/controls/n/box or /cells/i/doors/d/leaf/n.
  private LayoutBox Box(string pointer, string uid) {
    string[] p = pointer.Split('/');
    JToken cell = layout["cells"]![int.Parse(p[2])]!;
    int[] at = [.. cell["at"]!.Select(v => (int)v)];
    string list = p[3];
    int n = int.Parse(p[4]);
    string head = $"{at[0]},{at[1]},{at[2]}/{list}/";
    JToken entry = cell[list]![n]!;
    string address,
      numbers = pointer,
      item = pointer;
    string? control = null;
    JToken held = entry;
    if (list == "doors") {
      control = (string?)entry["control"];
      address = $"{head}{control}/{p[5]}/{p[6]}";
      held = new JObject();
    } else if (list == "controls") {
      control = (string)entry["id"]!;
      var same = cell[list]!.Where(e => (string?)e["id"] == control).ToList();
      address =
        head + control + (same.Count > 1 ? "/" + same.IndexOf(entry) : "");
      held = entry["box"]!;
      numbers = pointer + "/box";
      item = pointer[..pointer.LastIndexOf('/')];
    } else {
      address = head + n;
      numbers = pointer + "/box";
      control = CellAt(at).Boxes.First(b => b.Uid == uid).Control;
    }
    return new LayoutBox(
      address,
      at,
      list,
      numbers,
      item,
      uid,
      (string?)held["stage"],
      (string?)held["until"],
      control
    );
  }

  // The doc box an entry was read into.
  public DocBox DocBoxOf(LayoutBox box) =>
    CellAt(box.Cell).Boxes.First(b => b.Uid == box.Uid);

  public Cell CellAt(int[] at) => Doc.Cells[Doc.IndexOf(at[0], at[1], at[2])];

  // The six numbers as the file spells them.
  public string Text(LayoutBox box) =>
    string.Join(",", file.Find(box.Numbers)!.Items.Select(i => i.Text));

  /// <summary>Runs an edit on one cell and writes what it changed into the file's text.</summary>
  /// <param name="at">The cell; the file must have it.</param>
  /// <param name="pin">Lets the ops give a cell with no selection list its own selection boxes.</param>
  /// <param name="edit">The ops, on a document whose cell is the file's.</param>
  /// <param name="changes">The values changed.</param>
  /// <exception cref="BoxOpException">An op refuses.</exception>
  public PositionedJson Edit(
    int[] at,
    bool pin,
    Func<BoxDoc, BoxDoc> edit,
    out IReadOnlyList<BoxChange> changes
  ) {
    int index = Doc.IndexOf(at[0], at[1], at[2]);
    Cell before = Doc.Cells[index];
    // The ops leave a pinned cell's lists as they are; the file's own mark is never written.
    BoxDoc start = Doc with {
      Cells = Doc.Cells.SetItem(index, before with { Pinned = !pin }),
    };
    Cell after = edit(start).Cells[index];
    var list = new List<BoxChange>();
    changes = list;
    return Write(before, after, list);
  }

  private PositionedJson Write(Cell before, Cell after, List<BoxChange> changes) {
    JArray cells = (JArray)layout["cells"]!;
    int ci = Enumerable
      .Range(0, cells.Count)
      .First(i =>
        cells[i]["at"]!
          .Select(v => (int)v)
          .SequenceEqual([before.X, before.Y, before.Z])
      );
    var was = (JObject)cells[ci];
    string pointer = $"/cells/{ci}";
    PositionedJson doc = file;
    List<LayoutBox> mine =
    [
      .. Boxes.Where(b => b.Cell.SequenceEqual([before.X, before.Y, before.Z])),
    ];
    var now = after.Boxes.ToDictionary(b => b.Uid);
    var old = before.Boxes.ToDictionary(b => b.Uid);

    var removed = new List<LayoutBox>();
    foreach (LayoutBox b in mine) {
      if (!now.TryGetValue(b.Uid, out DocBox? box))
        removed.Add(b);
      else if (!box.Box.SequenceEqual(old[b.Uid].Box))
        doc = Numbers(doc, b.Numbers, box.Box, changes);
    }

    List<(int Index, double[] Box)> particles =
    [
      .. ((JArray?)was["particle"] ?? []).Select(
        (e, i) => (i, e["box"]!.Select(v => (double)v).ToArray())
      ),
    ];
    var appended = new List<double[]>();
    foreach (var (i, box) in particles) {
      List<DocBox> primaries =
      [
        .. before.Boxes.Where(b =>
          b.Kind != BoxKind.Particle && b.Box.SequenceEqual(box)
        ),
      ];
      if (
        primaries.Count == 0
        || primaries.All(b =>
          now.TryGetValue(b.Uid, out var n) && n.Box.SequenceEqual(box)
        )
      )
        continue;
      bool stays = after.Boxes.Any(b =>
        b.Kind != BoxKind.Particle && b.Box.SequenceEqual(box)
      );
      List<double[]> to =
      [
        .. primaries
          .Where(b => now.ContainsKey(b.Uid))
          .Select(b => now[b.Uid].Box)
          .Where(n =>
            !particles.Any(p => p.Box.SequenceEqual(n))
            && !appended.Any(a => a.SequenceEqual(n))
          ),
      ];
      if (!stays && to.Count > 0) {
        doc = Numbers(doc, $"{pointer}/particle/{i}/box", to[0], changes);
        appended.Add(to[0]);
        to.RemoveAt(0);
      } else if (!stays)
        removed.Add(mine.First(b => b.Item == $"{pointer}/particle/{i}"));
      appended.AddRange(to);
      foreach (double[] n in to)
        doc = Append(doc, was, pointer, "particle", Entry(n), changes);
    }

    foreach (var group in removed.DistinctBy(b => b.Item).GroupBy(b => b.List)) {
      foreach (
        LayoutBox b in group.OrderByDescending(b =>
          int.Parse(b.Item[(b.Item.LastIndexOf('/') + 1)..])
        )
      ) {
        var at = doc.Find(b.Item)!;
        changes.Add(new(b.Item, Flat(doc, at), null));
        doc = JsonEdit.RemoveItem(doc, b.Item);
      }
      if (
        group.Key == "controls"
        && doc.Find(pointer + "/controls")!.Items.Count == 0
      )
        doc = JsonEdit.RemoveMember(doc, pointer + "/controls");
    }

    List<DocBox> added = [.. after.Boxes.Where(b => !old.ContainsKey(b.Uid))];
    if (added.Count > 0 && was["particle"] != null)
      foreach (DocBox b in added.Where(b => BoxDoes.Collides(after, b)))
        if (!particles.Any(p => p.Box.SequenceEqual(b.Box)))
          doc = Append(
            doc,
            was,
            pointer,
            "particle",
            Entry(b.Box, b.Stage, b.Until),
            changes
          );

    JObject written = LayoutDoc.CellJson(after, Doc.Stages ?? []);
    bool emptied = (bool?)was["emptied"] ?? false;
    var inserted = new HashSet<string>();
    if (emptied && !LayoutDoc.OfRefits(after, Doc.Stages ?? [])) {
      changes.Add(new(pointer + "/emptied", "true", null));
      doc = JsonEdit.RemoveMember(doc, pointer + "/emptied");
    }
    var cube = new JArray(Entry([0, 0, 0, 16, 16, 16]));
    foreach (string key in new[] { "collision", "selection" }) {
      if (
        was[key] != null
        || written[key] is not JArray list
        || (!emptied && key == "collision" && JToken.DeepEquals(list, cube))
        || (emptied && after.Boxes.Count == 0)
      )
        continue;
      string prior =
        key == "selection" && doc.Find(pointer + "/collision") != null
          ? "collision"
          : "at";
      doc = JsonEdit.InsertMember(
        doc,
        pointer,
        key,
        list,
        prior,
        LayoutPatch.Format
      );
      changes.Add(
        new(
          pointer + "/" + key,
          null,
          Flat(doc, doc.Find(pointer + "/" + key)!)
        )
      );
      inserted.Add(key);
    }

    foreach (DocBox b in added) {
      string key = b.Kind switch {
        BoxKind.Collision => "collision",
        BoxKind.Selection => "selection",
        _ => "controls",
      };
      if (inserted.Contains(key))
        continue;
      JObject entry = Entry(b.Box, b.Stage, b.Until);
      if (key == "controls")
        entry = new JObject { ["id"] = b.Control, ["box"] = entry };
      doc = Append(doc, was, pointer, key, entry, changes);
    }
    return doc;
  }

  private JObject Entry(double[] box, int stage = 0, int? until = null) {
    var o = new JObject {
      ["box"] = new JArray(
        box.Select(v =>
          v == Math.Round(v) ? new JValue((long)v) : new JValue(v)
        )
      ),
    };
    if (stage > 0)
      o["stage"] = Doc.Stages![stage];
    if (until is { } u)
      o["until"] = Doc.Stages![u];
    return o;
  }

  private static PositionedJson Append(
    PositionedJson doc,
    JObject was,
    string pointer,
    string key,
    JObject entry,
    List<BoxChange> changes
  ) {
    string list = pointer + "/" + key;
    if (doc.Find(list) == null) {
      string[] after =
        key == "controls"
          ? ["particle", "selection", "collision", "at"]
          : ["at"];
      doc = JsonEdit.InsertMember(
        doc,
        pointer,
        key,
        new JArray(),
        after.First(k => doc.Find(pointer + "/" + k) != null)
      );
    }
    int n = doc.Find(list)!.Items.Count;
    doc = JsonEdit.InsertItem(doc, list, n, entry, LayoutPatch.Format);
    changes.Add(new($"{list}/{n}", null, Flat(doc, doc.Find($"{list}/{n}")!)));
    return doc;
  }

  // Each number that differs is replaced, spelled with a decimal point where the one it replaces has one.
  private static PositionedJson Numbers(
    PositionedJson doc,
    string pointer,
    double[] box,
    List<BoxChange> changes
  ) {
    string old = Flat(doc, doc.Find(pointer)!);
    for (int i = 0; i < 6; i++) {
      string at = $"{pointer}/{i}";
      string token = doc.Find(at)!.Text!;
      double v = Math.Round(box[i], 6);
      if (double.Parse(token, CultureInfo.InvariantCulture) == v)
        continue;
      string text = v.ToString("R", CultureInfo.InvariantCulture);
      if (token.Contains('.') && v == Math.Round(v))
        text += ".0";
      doc = JsonEdit.SetValue(doc, at, new JValue(v), (_, _) => text);
    }
    changes.Add(new(pointer, old, Flat(doc, doc.Find(pointer)!)));
    return doc;
  }

  private static string Flat(PositionedJson doc, PositionedValue value) =>
    string.Join(
      ' ',
      doc.Text[value.Start..value.End].Split('\n').Select(l => l.Trim())
    );
}
