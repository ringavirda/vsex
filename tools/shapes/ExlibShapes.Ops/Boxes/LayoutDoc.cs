using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using ExpandedLib.Shapes.Checks;
using Newtonsoft.Json.Linq;

namespace ExpandedLib.Shapes.Ops.Boxes;

/// <summary>A layout file as the editor's document: the cells of its <c>cells</c>, the principal first, with the
/// boxes by kind, the stage each stands at and the marks it carries; and the document as the layout file's cells.</summary>
public static class LayoutDoc {
  private static readonly double[] Cube = [0, 0, 0, 16, 16, 16];

  private sealed record Entry(double[] Box, int Stage, int? Until, bool Pinned);

  /// <summary>Reads a layout file's JSON.</summary>
  /// <param name="layout">The layout file, schema 1.</param>
  /// <param name="sheet">The block's sheet; null reads the file alone, with no block code and not read-only.</param>
  /// <param name="words">The mod's name by control id; a control it lacks has none.</param>
  /// <exception cref="InvalidDataException">A box names a stage the file lacks.</exception>
  public static BoxDoc Read(
    JObject layout,
    Sheet? sheet = null,
    IReadOnlyDictionary<string, string>? words = null
  ) => Read(layout, sheet, words, null);

  // As the public Read; sources receives, for every box entry of the file, the pointer of the object or
  // array that holds its six numbers and the uid of the box it was read into.
  internal static BoxDoc Read(
    JObject layout,
    Sheet? sheet,
    IReadOnlyDictionary<string, string>? words,
    ICollection<(string Pointer, string Uid)>? sources
  ) {
    words ??= new Dictionary<string, string>();
    List<string> stages =
    [
      .. ((JArray?)layout["stages"] ?? []).Select(s => (string)s["name"]!),
    ];
    int Stage(JToken? name) =>
      name == null ? 0
      : stages.IndexOf((string)name!) is >= 0 and var at ? at
      : throw new InvalidDataException($"no stage {name}");
    var within = new Dictionary<string, string>();
    foreach (
      JToken door in ((JArray?)layout["cells"] ?? []).SelectMany(c =>
        (JArray?)c["doors"] ?? []
      )
    )
      if ((string?)door["within"] is { } outer)
        within[(string)door["control"]!] = outer;
    HashSet<string> moving = BoxDoc.MovingControls(layout["moving"]);
    var controls = ((JArray?)layout["controls"] ?? [])
      .Select(c => new ControlInfo(
        (string)c["id"]!,
        (string?)c["kind"] ?? "",
        Stage(c["stage"]),
        words.GetValueOrDefault((string)c["id"]!),
        moving.Contains((string)c["id"]!),
        within.GetValueOrDefault((string)c["id"]!),
        c["elements"] is JArray elements
          ? [.. elements.Select(e => (string)e!)]
          : null
      ))
      .ToList();
    List<Cell> cells =
    [
      .. ((JArray?)layout["cells"] ?? []).Select(
        (c, i) => ReadCell((JObject)c, Stage, $"/cells/{i}", sources)
      ),
    ];
    ImmutableList<Cell> doc =
    [
      .. cells.OrderBy(c => (c.X, c.Y, c.Z) == (0, 0, 0) ? 0 : 1),
    ];
    return new BoxDoc(
      sheet?.Code ?? "",
      sheet?.ReadOnly != null,
      controls.Any(c => c.Kind == "part"),
      controls,
      doc,
      doc.ConvertAll(c => c with { Pinned = false }),
      stages
    );
  }

  private static List<Entry> Entries(JToken? list, Func<JToken?, int> stage) =>
    [
      .. (list as JArray ?? []).Select(e => new Entry(
        Numbers(e["box"]!),
        stage(e["stage"]),
        e["until"] == null ? null : stage(e["until"]),
        (bool?)e["pinned"] ?? false
      )),
    ];

  private static double[] Numbers(JToken six) =>
    [.. ((JArray)six).Select(v => (double)v)];

  private static bool Same(Entry e, DocBox b) =>
    b.Stage == e.Stage
    && b.Until == e.Until
    && e.Box.Zip(b.Box).All(p => Math.Abs(p.First - p.Second) < 1e-9);

  private static Cell ReadCell(
    JObject cell,
    Func<JToken?, int> stage,
    string pointer,
    ICollection<(string Pointer, string Uid)>? sources
  ) {
    void Source(string list, string uid) =>
      sources?.Add(($"{pointer}/{list}", uid));
    int x = (int)cell["at"]![0]!,
      y = (int)cell["at"]![1]!,
      z = (int)cell["at"]![2]!;
    bool emptied = (bool?)cell["emptied"] ?? false;
    List<Entry> collision = Entries(cell["collision"], stage);
    if (cell["collision"] == null && !emptied)
      collision = [new Entry(Cube, 0, null, false)];
    List<Entry>? selection =
      cell["selection"] == null && !(emptied && cell["collision"] == null)
        ? null
        : Entries(cell["selection"], stage);

    var boxes = new List<DocBox>();
    var selected = new HashSet<int>();
    int next = 0;
    string Uid() => $"{x},{y},{z}/{next++}";
    var used = new HashSet<int>();
    for (int n = 0; n < collision.Count; n++) {
      Entry c = collision[n];
      int match = -1;
      for (
        int i = 0;
        selection != null && match < 0 && i < selection.Count;
        i++
      )
        if (!used.Contains(i) && Same(c, Probe(selection[i])))
          match = i;
      if (match >= 0) {
        used.Add(match);
        selected.Add(boxes.Count);
      }
      string uid = Uid();
      if (cell["collision"] != null)
        Source($"collision/{n}", uid);
      if (match >= 0)
        Source($"selection/{match}", uid);
      boxes.Add(
        new DocBox(
          uid,
          match >= 0 ? BoxKind.Body : BoxKind.Collision,
          c.Box,
          null,
          null,
          c.Stage,
          c.Until,
          false,
          c.Pinned || (match >= 0 && selection![match].Pinned)
        )
      );
    }
    for (int i = 0; i < (selection?.Count ?? 0); i++)
      if (!used.Contains(i)) {
        string uid = Uid();
        Source($"selection/{i}", uid);
        boxes.Add(
          new DocBox(
            uid,
            BoxKind.Selection,
            selection![i].Box,
            null,
            null,
            selection[i].Stage,
            selection[i].Until,
            false,
            selection[i].Pinned
          )
        );
      }
    int listed = 0;
    foreach (JToken c in (JArray?)cell["controls"] ?? []) {
      int entry = listed++;
      Entry e = Entries(new JArray(c["box"]), stage)[0];
      string id = (string)c["id"]!;
      int at = boxes.FindIndex(b =>
        b.Control == null && b.Kind == BoxKind.Body && Same(e, b)
      );
      if (at < 0)
        at = boxes.FindIndex(b =>
          b.Control == null && b.Kind == BoxKind.Selection && Same(e, b)
        );
      if (at < 0)
        at = boxes.FindIndex(b =>
          b.Control == null && b.Kind == BoxKind.Collision && Same(e, b)
        );
      if (at < 0) {
        string uid = Uid();
        Source($"controls/{entry}/box", uid);
        boxes.Add(
          new DocBox(
            uid,
            BoxKind.Control,
            e.Box,
            id,
            null,
            e.Stage,
            e.Until,
            false,
            e.Pinned
          )
        );
        continue;
      }
      DocBox have = boxes[at];
      Source($"controls/{entry}/box", have.Uid);
      boxes[at] = have with {
        Kind = have.Kind == BoxKind.Selection ? BoxKind.Control : BoxKind.Body,
        Control = id,
        Listed = have.Kind != BoxKind.Collision,
        Pinned = have.Pinned || e.Pinned,
      };
    }

    var collides = ImmutableDictionary.CreateBuilder<string, bool>();
    int door = 0;
    foreach (JObject d in (JArray?)cell["doors"] ?? []) {
      int index = door++;
      string id = (string)d["control"]!;
      collides[id] = (bool?)d["openCollides"] ?? false;
      foreach (string leaf in new[] { "shut", "open", "opening" })
        foreach (var (b, n) in ((JArray?)d[leaf] ?? []).Select((b, n) => (b, n))) {
          string uid = Uid();
          Source($"doors/{index}/{leaf}/{n}", uid);
          boxes.Add(new DocBox(uid, BoxKind.Door, Numbers(b), id, leaf));
        }
    }
    int particle = 0;
    foreach (Entry e in Entries(cell["particle"], stage)) {
      string uid = Uid();
      Source($"particle/{particle++}", uid);
      boxes.Add(
        new DocBox(
          uid,
          BoxKind.Particle,
          e.Box,
          null,
          null,
          e.Stage,
          e.Until,
          false,
          e.Pinned
        )
      );
    }

    return new Cell(
      x,
      y,
      z,
      (bool?)cell["pinned"] ?? false,
      selection == null,
      [.. boxes],
      collides.ToImmutable(),
      next,
      (string?)cell["attachFaces"]
    );
  }

  private static DocBox Probe(Entry e) =>
    new("", BoxKind.Selection, e.Box, null, null, e.Stage, e.Until);

  /// <summary>Whether every box of <paramref name="c"/> starts at a refit's stage, so that the cell can stand
  /// emptied.</summary>
  /// <param name="c">The cell.</param>
  /// <param name="stages">The stage names of the layout file.</param>
  internal static bool OfRefits(Cell c, IReadOnlyList<string> stages) =>
    c.Boxes.All(b =>
      b.Stage > 0 && DefinitionLayouts.RefitOf(stages[b.Stage]) != null
    );

  /// <summary>The layout file's entry for a cell, from the cell's boxes.</summary>
  /// <param name="c">The cell.</param>
  /// <param name="stages">The stage names of the layout file.</param>
  /// <param name="was">The cell as the file holds it, whose keys the entry keeps in their order and whose other keys
  /// (the marks and what the editor does not show) it carries; null writes a new entry.</param>
  public static JObject CellJson(
    Cell c,
    IReadOnlyList<string> stages,
    JObject? was = null
  ) {
    JObject o =
      (JObject?)was?.DeepClone()
      ?? new JObject { ["at"] = new JArray(c.X, c.Y, c.Z) };
    JArray Boxes(IEnumerable<DocBox> list) =>
      new(list.Select(b => Written(b, stages)));
    void Put(string key, JToken? value, bool keep = false) {
      if (value == null || (!keep && value is JArray { Count: 0 }))
        o.Remove(key);
      else
        o[key] = value;
    }

    bool empty = c.Boxes.Count == 0;
    bool held = (bool?)was?["emptied"] == true && OfRefits(c, stages);
    PutFaces(o, c.AttachFaces);
    Put("pinned", c.Pinned ? true : null);
    Put("emptied", empty || held ? true : null);
    List<DocBox> body =
    [
      .. c.Boxes.Where(b => b.Kind is BoxKind.Body or BoxKind.Collision),
    ];
    bool cube =
      body.Count == 1
      && body[0].Stage == 0
      && body[0].Until == null
      && body[0].Pinned == false
      && body[0].Box.SequenceEqual(Cube);
    if (empty || (cube && was != null && was["collision"] == null))
      o.Remove("collision");
    else
      o["collision"] = Boxes(body);
    if (empty || c.SelectionNull)
      o.Remove("selection");
    else
      o["selection"] = Boxes(
        c.Boxes.Where(b =>
          b.Kind == BoxKind.Selection
          || (b.Kind == BoxKind.Body && (b.Control == null || b.Listed))
          || (b.Kind == BoxKind.Control && b.Listed)
        )
      );
    Put(
      "particle",
      Boxes(c.Boxes.Where(b => b.Kind == BoxKind.Particle)),
      was?["particle"] != null
    );
    JArray controls =
    [
      .. c
        .Boxes.Where(b =>
          b.Control != null && b.Kind is BoxKind.Body or BoxKind.Control
        )
        .Select(b => new JObject
        {
          ["id"] = b.Control,
          ["box"] = Written(b, stages),
        }),
    ];
    Put("controls", controls);
    var doors = new JArray();
    foreach (
      string id in c
        .Boxes.Where(b => b.Kind == BoxKind.Door)
        .Select(b => b.Control!)
        .Distinct()
    ) {
      JObject door =
        (JObject?)
          ((JArray?)was?["doors"])
            ?.FirstOrDefault(d => (string?)d["control"] == id)
            ?.DeepClone()
        ?? new JObject { ["control"] = id };
      foreach (string leaf in new[] { "shut", "open", "opening" }) {
        var list = new JArray(
          c.Boxes.Where(b =>
              b.Kind == BoxKind.Door && b.Control == id && b.Leaf == leaf
            )
            .Select(b => new JArray(b.Box.Select(v => new JValue(v))))
        );
        if (list.Count > 0 || door[leaf] != null)
          door[leaf] = list;
      }
      bool collides = c.OpenCollides.GetValueOrDefault(id);
      if (collides || door["openCollides"] != null)
        door["openCollides"] = collides;
      doors.Add(door);
    }
    Put("doors", doors);
    return o;
  }

  /// <summary>Puts a cell's face letters into its layout file entry, or takes the key out for null; the rest of
  /// the entry stays as it is.</summary>
  public static void PutFaces(JObject entry, string? faces) {
    if (faces == null)
      entry.Remove("attachFaces");
    else
      entry["attachFaces"] = faces;
  }

  private static JObject Written(DocBox b, IReadOnlyList<string> stages) {
    var o = new JObject {
      ["box"] = new JArray(b.Box.Select(v => new JValue(v))),
    };
    if (b.Stage > 0)
      o["stage"] = stages[b.Stage];
    if (b.Until is { } until)
      o["until"] = stages[until];
    if (b.Pinned)
      o["pinned"] = true;
    return o;
  }

  /// <summary>The text that stands for a document in a comparison with another: every cell as the layout file would
  /// hold it, new.</summary>
  public static string Snapshot(BoxDoc doc) =>
    string.Concat(
      doc.Cells.Select(c =>
        CellJson(c, doc.Stages ?? []).ToString(Newtonsoft.Json.Formatting.None)
      )
    );
}
