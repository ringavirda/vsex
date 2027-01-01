using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace ExpandedLib.Shapes.Ops.Boxes;

/// <summary>What a box does in its cell.</summary>
public enum BoxKind {
  /// <summary>One leaf of a door: shut, open or opening.</summary>
  Door,

  /// <summary>A selection box that carries a control id and has no collision.</summary>
  Control,

  /// <summary>A collision and selection box in one; carries a control id when it is a control's box too.</summary>
  Body,

  /// <summary>A selection box with no collision and no id.</summary>
  Selection,

  /// <summary>A collision box with no selection.</summary>
  Collision,

  /// <summary>A box particles collide with.</summary>
  Particle,
}

/// <summary>What a control or door looks like at one moment.</summary>
public enum ControlState {
  /// <summary>Selectable, or a door shut.</summary>
  Shown,

  /// <summary>A door open.</summary>
  Open,

  /// <summary>Its part is not there: no box.</summary>
  Hidden,
}

/// <summary>One box of a cell.</summary>
/// <param name="Uid">The box's name, <c>x,y,z/n</c>; stable while the document is open, never saved.</param>
/// <param name="Kind">What the box does.</param>
/// <param name="Box">x1, y1, z1, x2, y2, z2 in sixteenths of the cell from its min corner, north frame.</param>
/// <param name="Control">The control or door id; required for Control and Door, optional for Body, null otherwise.</param>
/// <param name="Leaf">For a Door box <c>shut</c>, <c>open</c> or <c>opening</c>; null otherwise.</param>
/// <param name="Stage">The construction stage the box first stands at; 0 for every box of a block with no layout
/// file.</param>
/// <param name="Until">The first stage the box is gone at; null while it stays.</param>
/// <param name="Listed">A box that carries a control id: the layout file also lists it among the cell's
/// selection boxes.</param>
/// <param name="Pinned">The layout file marks the box as set by hand.</param>
public sealed record DocBox(
  string Uid,
  BoxKind Kind,
  double[] Box,
  string? Control = null,
  string? Leaf = null,
  int Stage = 0,
  int? Until = null,
  bool Listed = false,
  bool Pinned = false
);

/// <summary>One cell of the structure.</summary>
/// <param name="X">Cell offset from the principal, north frame.</param>
/// <param name="Y">Cell offset from the principal.</param>
/// <param name="Z">Cell offset from the principal, north frame.</param>
/// <param name="Pinned">True when the cell's boxes carry the layout's <c>pinned</c> mark or come from an edit.</param>
/// <param name="SelectionNull">The golden row has no <c>selectionBoxes</c>: its selection is derived from its
/// collision. Always false on a pinned cell.</param>
/// <param name="Boxes">The cell's boxes in insertion order.</param>
/// <param name="OpenCollides">Per door control, whether its open leaves still collide.</param>
/// <param name="Next">The number the next box of this cell takes in its uid.</param>
/// <param name="AttachFaces">The layout file's <c>attachFaces</c> of the cell, letters of <c>neswud</c> in the north
/// frame; null when the cell has no such key.</param>
public sealed record Cell(
  int X,
  int Y,
  int Z,
  bool Pinned,
  bool SelectionNull,
  ImmutableList<DocBox> Boxes,
  ImmutableDictionary<string, bool> OpenCollides,
  int Next,
  string? AttachFaces = null
);

/// <summary>A control the code declares.</summary>
/// <param name="Id">The control id.</param>
/// <param name="Kind">The control kind as the golden names it.</param>
/// <param name="Stage">The construction stage that builds the control's part.</param>
/// <param name="Words">The mod's English name for the control, null when its lang file has none.</param>
/// <param name="Tracked">A moving part carries the control, its box following a pose; it is listed and not edited.</param>
/// <param name="Within">For a door set in another door, that door's id: the golden's <c>within</c> on the door's
/// rows; null otherwise.</param>
/// <param name="Elements">The paths of the shape's elements that are the control's part, as its layout file names them;
/// null for a control read off a golden or with none.</param>
public sealed record ControlInfo(
  string Id,
  string Kind,
  int Stage,
  string? Words,
  bool Tracked,
  string? Within = null,
  IReadOnlyList<string>? Elements = null
);

/// <summary>One of the forms a place on the block stands in, each a <c>part</c> control that replaces the others. The
/// ids say it: <c>&lt;place&gt;bare</c> is the plain form, every other part <c>&lt;place&gt;&lt;name&gt;</c> another
/// form of the same place. A part with no such <c>bare</c> beside it is no form.</summary>
/// <param name="Of">The place, the stem the ids share.</param>
/// <param name="Name">The form's name: the rest of the id, <see cref="Plain"/> for <c>bare</c>.</param>
public sealed record ControlForm(string Of, string Name) {
  /// <summary>The name of the form that stands when none is chosen.</summary>
  public const string Plain = "plain";

  private const string Bare = "bare";

  /// <summary>The form <paramref name="control"/> is among <paramref name="controls"/>; null when it replaces
  /// nothing.</summary>
  public static ControlForm? For(
    ControlInfo control,
    IReadOnlyCollection<ControlInfo> controls
  ) {
    string? of = controls
      .Where(c =>
        c.Kind == "part"
        && c.Id.Length > Bare.Length
        && c.Id.EndsWith(Bare, StringComparison.Ordinal)
      )
      .Select(c => c.Id[..^Bare.Length])
      .FirstOrDefault(stem =>
        control.Kind == "part"
        && control.Id.Length > stem.Length
        && control.Id.StartsWith(stem, StringComparison.Ordinal)
      );
    if (of == null)
      return null;
    string name = control.Id[of.Length..];
    return new ControlForm(of, name == Bare ? Plain : name);
  }

  /// <summary>What the mesh draws for the forms <paramref name="states"/> sets Shown, the plain one where it sets none
  /// of a place: the element patterns they add, the paths the other forms leave out, and the paths of the forms
  /// that stand, which stay drawn where a form left out names them too.</summary>
  /// <param name="controls">The block's controls; all three lists are empty when none is a form.</param>
  /// <param name="states">The states set; null sets none.</param>
  /// <param name="drawn">The stage's element patterns. A form adds its own only where they draw the whole plain form
  /// of its place.</param>
  public static (string[] Add, string[] Drop, string[] Keep) Fit(
    IReadOnlyCollection<ControlInfo> controls,
    IReadOnlyDictionary<string, ControlState>? states,
    IReadOnlyList<string> drawn
  ) {
    var add = new List<string>();
    var drop = new List<string>();
    var keep = new List<string>();
    foreach (
      var place in controls
        .Select(c => (Control: c, Form: For(c, controls)))
        .Where(c => c.Form != null)
        .GroupBy(c => c.Form!.Of)
    ) {
      bool Set(string id) =>
        states?.TryGetValue(id, out ControlState s) == true
        && s == ControlState.Shown;
      bool any = place.Any(c => Set(c.Control.Id));
      bool built = place
        .Where(c => c.Form!.Name == Plain)
        .SelectMany(c => c.Control.Elements ?? [])
        .All(e => RefitSlot.Draws(drawn, e));
      foreach ((ControlInfo control, ControlForm? form) in place) {
        IReadOnlyList<string> own = control.Elements ?? [];
        bool stands = any ? Set(control.Id) : form!.Name == Plain;
        (stands ? keep : drop).AddRange(own);
        if (stands && built)
          add.AddRange(own.Select(e => e + "/*"));
      }
    }
    return ([.. add.Distinct()], [.. drop.Distinct()], [.. keep.Distinct()]);
  }
}

/// <summary>A box sheet: the code-side data of one megablock that the golden does not hold.</summary>
/// <param name="Code">The block code.</param>
/// <param name="Golden">The golden's path relative to the mods checkout.</param>
/// <param name="FinishedStage">The stage that finishes the structure.</param>
/// <param name="Drawn">Per stage, the shape element patterns drawn up to it.</param>
/// <param name="Samples">The composed boxes of each cell per stage and open door, from exlib's Compose.</param>
/// <param name="Frame">The full code of the variant whose structure angle is 0, the one whose mesh stands in the
/// frame of the boxes; null when the sheet names none.</param>
/// <param name="Type">The key of the golden's <c>attributesByType</c> whose entries are laid over its
/// <c>attributes</c>; null when the golden sets its attributes for every variant.</param>
/// <param name="ReadOnly">Why the sheet cannot be edited; null when it can.</param>
/// <param name="Refits">The places the player fits a part into the built machine, each with the parts it takes; null
/// or empty when the machine has none.</param>
public sealed record Sheet(
  string Code,
  string Golden,
  int FinishedStage,
  JArray Drawn,
  JArray Samples,
  string? Frame = null,
  string? Type = null,
  string? ReadOnly = null,
  IReadOnlyList<RefitSlot>? Refits = null
) {
  /// <summary>Reads a sheet file.</summary>
  /// <exception cref="IOException">The file cannot be read.</exception>
  /// <exception cref="Newtonsoft.Json.JsonException">The file is not a sheet.</exception>
  public static Sheet Read(string path) {
    JObject o = JObject.Parse(File.ReadAllText(path));
    return new Sheet(
      (string)o["code"]!,
      (string)o["golden"]!,
      (int)o["finishedStage"]!,
      (JArray)o["drawn"]!,
      (JArray)o["samples"]!,
      (string?)o["frame"],
      (string?)o["type"],
      (string?)o["readOnly"],
      [
        .. ((JArray?)o["refits"] ?? []).Select(r => new RefitSlot(
          (string)r["slot"]!,
          [
            .. ((JArray)r["choices"]!).Select(c => new RefitChoice(
              (string)c["name"]!,
              [.. ((JArray)c["elements"]!).Select(e => (string)e!)]
            )),
          ]
        )),
      ]
    );
  }

  /// <summary>What the mesh draws for the refit choices <paramref name="fitted"/> names: the element patterns the
  /// chosen parts add once the machine is built, the element paths every other part of those slots leaves out of
  /// the mesh, and the paths of the chosen parts, which stay drawn where another part shares them. A slot
  /// <paramref name="fitted"/> does not name draws as <see cref="Drawn"/> has it.</summary>
  /// <param name="fitted">The choice by slot name: <c>none</c>, <c>all</c> (every part at once) or a choice's
  /// name; null or empty names none.</param>
  /// <exception cref="BoxOpException">A slot the sheet has not, or a choice its slot has not.</exception>
  public (string[] Add, string[] Drop, string[] Keep) Fit(
    IReadOnlyDictionary<string, string>? fitted
  ) {
    var add = new List<string>();
    var drop = new List<string>();
    var keep = new List<string>();
    foreach (
      (string slotName, string choice) in fitted
        ?? new Dictionary<string, string>()
    ) {
      RefitSlot slot =
        (Refits ?? []).FirstOrDefault(r => r.Slot == slotName)
        ?? throw new BoxOpException($"{Code} has no refit slot {slotName}");
      if (
        choice != RefitSlot.None
        && choice != RefitSlot.All
        && slot.Choices.All(c => c.Name != choice)
      )
        throw new BoxOpException(
          $"refit slot {slotName} takes none, all or {string.Join(", ", slot.Choices.Select(c => c.Name))}, not {choice}"
        );
      foreach (RefitChoice c in slot.Choices) {
        bool chosen = choice == RefitSlot.All || choice == c.Name;
        if (chosen)
          add.AddRange(c.Elements);
        (chosen ? keep : drop).AddRange(c.Elements.Select(RefitSlot.PathOf));
      }
    }
    return ([.. add.Distinct()], [.. drop.Distinct()], [.. keep.Distinct()]);
  }
}

/// <summary>One part a refit slot takes.</summary>
/// <param name="Name">The part's name, as the code names it.</param>
/// <param name="Elements">The element patterns the machine draws while the part is fitted, each a path or a path and
/// <c>/*</c> for its subtree.</param>
public sealed record RefitChoice(string Name, IReadOnlyList<string> Elements);

/// <summary>A place on a built machine the player fits a part into.</summary>
/// <param name="Slot">The slot's name.</param>
/// <param name="Choices">Every part it takes, in the code's order.</param>
public sealed record RefitSlot(string Slot, IReadOnlyList<RefitChoice> Choices) {
  /// <summary>The choice that fits nothing.</summary>
  public const string None = "none";

  /// <summary>The choice that draws every part of the slot at once.</summary>
  public const string All = "all";

  /// <summary>The element path a pattern names, without its <c>/*</c>.</summary>
  public static string PathOf(string pattern) =>
    pattern.EndsWith("/*", StringComparison.Ordinal) ? pattern[..^2] : pattern;

  /// <summary>Whether the element at <paramref name="path"/> is one of <paramref name="paths"/> or lies under
  /// one; a segment matches whole.</summary>
  public static bool Under(string path, IEnumerable<string> paths) =>
    paths.Any(p =>
      path == p || path.StartsWith(p + "/", StringComparison.Ordinal)
    );

  /// <summary>Whether one of the patterns <paramref name="drawn"/> draws all that <paramref name="pattern"/>
  /// names.</summary>
  public static bool Draws(IReadOnlyList<string> drawn, string pattern) =>
    drawn.Any(d =>
      d == pattern
      || (
        d.EndsWith("/*", StringComparison.Ordinal)
        && Under(PathOf(pattern), [PathOf(d)])
      )
    );

  /// <summary>The choice whose every pattern <paramref name="drawn"/> already draws, the one with the most patterns
  /// where several do; <see cref="None"/> when none does.</summary>
  /// <param name="drawn">Element patterns, each a path or a path and <c>/*</c>.</param>
  public string DrawnIn(IReadOnlyList<string> drawn) =>
    Choices
      .Where(c => c.Elements.All(e => Draws(drawn, e)))
      .MaxBy(c => c.Elements.Count)
      ?.Name
    ?? None;
}

/// <summary>The document the editor changes: a block's cells as boxes with kinds, read from its layout file or off its
/// golden. Immutable; an op returns a new one.</summary>
/// <param name="Machine">The block code.</param>
/// <param name="ReadOnly">True for a block with no layout file or whose sheet gives a reason; every op and save
/// refuses.</param>
/// <param name="KeepEmpty">A hidden control leaves a cell with no selection instead of its body box.</param>
/// <param name="Controls">The block's controls.</param>
/// <param name="Cells">The cells now, the principal first.</param>
/// <param name="Measured">The cells as opened, unpinned, in the order of <paramref name="Cells"/>.</param>
/// <param name="Stages">The construction's stage names in order, as a layout file names them; null for a block with
/// no layout file.</param>
public sealed record BoxDoc(
  string Machine,
  bool ReadOnly,
  bool KeepEmpty,
  IReadOnlyList<ControlInfo> Controls,
  ImmutableList<Cell> Cells,
  ImmutableList<Cell> Measured,
  IReadOnlyList<string>? Stages = null
) {
  /// <summary>Equality of a box face to a selection box within this many sixteenths: 1e-4 of a cell, the game's own
  /// tolerance when it matches a control box to a selection entry.</summary>
  public const double Tolerance = 1e-4 * 16;

  /// <summary>The index in <see cref="Cells"/> of the cell at an offset, -1 when the block has none.</summary>
  public int IndexOf(int x, int y, int z) =>
    Cells.FindIndex(c => c.X == x && c.Y == y && c.Z == z);

  /// <summary>Reads the cells a golden ships: the <c>principalCell</c> then each <c>fillerOffsets</c> row, and the
  /// block's controls. A golden with no <c>principalCell</c> has its root <c>collisionbox</c>(es) and
  /// <c>selectionbox</c>(es) as the principal, the full cube where it has none, as the game answers for a block
  /// without one. The entries of <see cref="Sheet.Type"/> in <c>attributesByType</c> replace the same keys of
  /// <c>attributes</c>. A collision box equal within <see cref="Tolerance"/> to a selection box is one Body box; a
  /// selection box a control row names is that control's box. The document is read-only: only a layout file is saved
  /// to.</summary>
  /// <param name="golden">The block type's JSON.</param>
  /// <param name="sheet">The block's sheet.</param>
  /// <param name="words">The mod's name by control id; a control it lacks has none.</param>
  /// <exception cref="InvalidDataException">The golden has no attributes, or the sheet's type is not in it.</exception>
  public static BoxDoc FromGolden(
    JObject golden,
    Sheet sheet,
    IReadOnlyDictionary<string, string> words
  ) {
    var attributes = Attributes(golden, sheet.Type);
    var cells = new List<Cell>
    {
      ReadCell(
        (JObject?)attributes["principalCell"] ?? RootRow(golden),
        0,
        0,
        0
      ),
    };
    foreach (JObject row in (JArray?)attributes["fillerOffsets"] ?? [])
      cells.Add(ReadCell(row, (int)row["x"]!, (int)row["y"]!, (int)row["z"]!));
    var within = new Dictionary<string, string>();
    foreach (
      JToken door in ((JArray?)attributes["fillerOffsets"] ?? [])
        .Append(attributes["principalCell"] ?? new JObject())
        .SelectMany(row => (JArray?)row["doors"] ?? [])
    )
      if ((string?)door["within"] is { } outer)
        within[(string)door["control"]!] = outer;
    HashSet<string> moving = MovingControls(attributes["moving"]);
    var controls = ((JArray?)attributes["controls"] ?? [])
      .Select(c => new ControlInfo(
        (string)c["id"]!,
        (string?)c["kind"] ?? "",
        (int?)c["stage"] ?? 0,
        words.GetValueOrDefault((string)c["id"]!),
        moving.Contains((string)c["id"]!),
        within.GetValueOrDefault((string)c["id"]!)
      ))
      .ToList();
    return new BoxDoc(
      sheet.Code,
      true,
      controls.Any(c => c.Kind == "part"),
      controls,
      [.. cells],
      [.. cells]
    );
  }

  /// <summary>The control ids the parts of a layout's <c>moving</c> section carry.</summary>
  internal static HashSet<string> MovingControls(JToken? moving) =>
    [
      .. ((JObject?)moving)
        ?.Properties()
        .Select(p => (string?)p.Value["control"])
        .OfType<string>()
        ?? [],
    ];

  private static JObject Attributes(JObject golden, string? type) {
    var attributes = new JObject(
      golden["attributes"] as JObject
        ?? throw new InvalidDataException("the golden has no attributes")
    );
    if (type == null)
      return attributes;
    JObject typed =
      golden["attributesByType"]?[type] as JObject
      ?? throw new InvalidDataException(
        $"the golden has no attributesByType entry {type}"
      );
    foreach (JProperty p in typed.Properties())
      attributes[p.Name] = p.Value.DeepClone();
    return attributes;
  }

  private static JToken? Root(JObject golden, string name) =>
    golden
      .Properties()
      .FirstOrDefault(p =>
        string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)
      )
      ?.Value;

  private static JObject RootRow(JObject golden) {
    var row = new JObject();
    if (Root(golden, "collisionboxes") is JArray collisions)
      row["collisionBoxes"] = collisions;
    else if (Root(golden, "collisionbox") is JObject collision)
      row["collisionBox"] = collision;
    if (Root(golden, "selectionboxes") is JArray selections)
      row["selectionBoxes"] = selections;
    else if (Root(golden, "selectionbox") is JObject selection)
      row["selectionBoxes"] = new JArray(selection);
    return row;
  }

  private static double[] Corners(JToken t) =>
    [
      (double)t["x1"]!,
      (double)t["y1"]!,
      (double)t["z1"]!,
      (double)t["x2"]!,
      (double)t["y2"]!,
      (double)t["z2"]!,
    ];

  private static double[] Sixteenths(double[] cell) =>
    [.. cell.Select(v => Math.Round(v * 16, 4) + 0.0)];

  private static bool Near(double[] a, double[] b) {
    for (int i = 0; i < 6; i++)
      if (Math.Abs(a[i] - b[i]) > 1e-4)
        return false;
    return true;
  }

  private static List<double[]> BoxList(JToken? list) =>
    [.. (list as JArray ?? []).Select(Corners)];

  private static Cell ReadCell(JObject row, int x, int y, int z) {
    List<double[]> collision =
      row["collisionBoxes"] != null ? BoxList(row["collisionBoxes"])
      : row["collisionBox"] != null ? [Corners(row["collisionBox"]!)]
      :
      [
        [0, 0, 0, 1, 1, 1],
      ];
    List<double[]>? selection =
      row["selectionBoxes"] != null ? BoxList(row["selectionBoxes"]) : null;

    var control = new Dictionary<int, string>();
    var looseControls = new List<(string Id, double[] Box)>();
    foreach (JObject c in (JArray?)row["controls"] ?? []) {
      string id = (string)c["id"]!;
      double[] box = Corners(c["box"]!);
      if (selection == null) {
        looseControls.Add((id, box));
        continue;
      }
      int at = -1;
      for (int i = 0; i < selection.Count && at < 0; i++)
        if (!control.ContainsKey(i) && Near(selection[i], box))
          at = i;
      if (at < 0) {
        selection.Add(box);
        at = selection.Count - 1;
      }
      control[at] = id;
    }

    var boxes = new List<DocBox>();
    int next = 0;
    string Uid() => $"{x},{y},{z}/{next++}";
    var used = new HashSet<int>();
    foreach (double[] c in collision) {
      int match =
        selection == null
          ? -1
          : Enumerable
            .Range(0, selection.Count)
            .FirstOrDefault(
              i => !used.Contains(i) && Near(selection[i], c),
              -1
            );
      if (match >= 0) {
        used.Add(match);
        boxes.Add(
          new DocBox(
            Uid(),
            BoxKind.Body,
            Sixteenths(c),
            control.GetValueOrDefault(match)
          )
        );
      } else
        boxes.Add(new DocBox(Uid(), BoxKind.Collision, Sixteenths(c)));
    }
    for (int i = 0; i < (selection?.Count ?? 0); i++) {
      if (used.Contains(i))
        continue;
      string? id = control.GetValueOrDefault(i);
      boxes.Add(
        new DocBox(
          Uid(),
          id == null ? BoxKind.Selection : BoxKind.Control,
          Sixteenths(selection![i]),
          id
        )
      );
    }
    foreach ((string id, double[] box) in looseControls)
      boxes.Add(new DocBox(Uid(), BoxKind.Control, Sixteenths(box), id));

    var collides = ImmutableDictionary.CreateBuilder<string, bool>();
    foreach (JObject d in (JArray?)row["doors"] ?? []) {
      string id = (string)d["control"]!;
      collides[id] = (bool?)d["openCollides"] ?? false;
      foreach (string leaf in new[] { "shut", "open", "opening" })
        foreach (double[] b in BoxList(d[leaf]))
          boxes.Add(new DocBox(Uid(), BoxKind.Door, Sixteenths(b), id, leaf));
    }
    foreach (double[] b in BoxList(row["particleCollisionBoxes"]))
      boxes.Add(new DocBox(Uid(), BoxKind.Particle, Sixteenths(b)));

    return new Cell(
      x,
      y,
      z,
      false,
      selection == null,
      [.. boxes],
      collides.ToImmutable(),
      next
    );
  }
}
