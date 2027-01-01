using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ExpandedLib.Shapes.Checks;

/// <summary>
/// A block definition with the layout file its <c>attributes.layout</c> names read into it, for every reader
/// of a block's cells, controls or stage elements. The join is exlib's <c>BlockLayouts.Resolve</c>, over
/// JSON: cells, boxes and controls are the file's, what a cell does the definition's. The file's <c>moving</c>
/// section is carried over as written, beside them.
/// </summary>
public static class DefinitionLayouts {
  private const string Construction = "RightClickConstructable";

  private static readonly string[] RowKeys =
  [
    "x",
    "y",
    "z",
    "behaviors",
    "allowAttach",
    "attachFaces",
    "portFace",
    "portNetwork",
  ];

  private static readonly string[] Corner =
  [
    "x1",
    "y1",
    "z1",
    "x2",
    "y2",
    "z2",
  ];

  /// <summary>The definition with the layout of one type replaced by the <c>fillerOffsets</c>,
  /// <c>principalCell</c> and <c>controls</c> it stands for, and its elements written into the construction's
  /// stages.</summary>
  /// <remarks>Boxes are written in fractions of the cell and stages as indices, as a definition with no layout
  /// holds them. <c>fillerOffsets</c> is written even when the principal is the only cell; <c>principalCell</c>
  /// is left out when the layout gives the principal no box.</remarks>
  /// <param name="definition">A blocktype's JSON; not changed.</param>
  /// <param name="file">The path of the blocktype. The layout is looked for in the assets of its mod, then of
  /// its repository.</param>
  /// <param name="type">The key of <c>attributesByType</c> whose entry is joined with the shared
  /// <c>attributes</c> and written back whole; null reads the shared attributes alone.</param>
  /// <returns><paramref name="definition"/> itself when these attributes name no layout.</returns>
  /// <param name="layoutText">The text of the layout in place of the file's; null reads the file. The file must
  /// still exist, as it names the layout.</param>
  /// <exception cref="LayoutFileException">The file is missing or invalid, or the definition holds what the
  /// layout does.</exception>
  public static JObject Resolved(
    JObject definition,
    string? file,
    string? type = null,
    string? layoutText = null
  ) {
    JObject attributes = AttributesOf(definition, type);
    if (attributes["layout"] is not { } named)
      return definition;
    if (named is not JValue { Type: JTokenType.String })
      throw new LayoutFileException(
        named.ToString(),
        "attributes.layout",
        "must be a string"
      );
    string path = Locate((string)named!, file);
    var resolved = (JObject)definition.DeepClone();
    var stages = StagesOf(resolved, type);
    new Join(path, attributes, stages, layoutText).Write();
    if (type == null)
      resolved["attributes"] = attributes;
    else
      resolved["attributesByType"]![type] = attributes;
    return resolved;
  }

  /// <summary>The path of the layout file one type of a definition names, null when it names none.</summary>
  /// <param name="definition">A blocktype's JSON.</param>
  /// <param name="file">The path of the blocktype.</param>
  /// <param name="type">As for <see cref="Resolved"/>.</param>
  /// <exception cref="LayoutFileException">The reference is malformed or names no file.</exception>
  public static string? FileOf(
    JObject definition,
    string file,
    string? type = null
  ) =>
    (string?)AttributesOf(definition, type)["layout"] is { } reference
      ? Locate(reference, file)
      : null;

  /// <summary>Checks that every element the resolved definition's stages draw or remove and its controls name
  /// is in the block's shape, and that the block as placed shows the first stage.</summary>
  /// <param name="definition">What <see cref="Resolved"/> returned for a definition with a layout.</param>
  /// <param name="layout">The layout file, for the failure.</param>
  /// <param name="shape">The JSON of the block's shape.</param>
  /// <param name="placed">The block's <c>selectiveElements</c>; empty for a block that has none.</param>
  /// <param name="type">The key of the construction's row in <c>entityBehaviorsByType</c>, as for
  /// <see cref="StagesOf"/>.</param>
  /// <exception cref="LayoutFileException">The first element that is not, or a difference between the
  /// two.</exception>
  public static void CheckElements(
    JObject definition,
    string layout,
    JObject shape,
    IReadOnlyList<string> placed,
    string? type = null
  ) {
    var paths = new List<string[]>();
    void Walk(JToken? elements, string[] above) {
      foreach (JToken element in elements as JArray ?? []) {
        string[] path = [.. above, (string?)element["name"] ?? ""];
        paths.Add(path);
        Walk(element["children"], path);
      }
    }
    Walk(shape["elements"], []);
    JArray controls =
      AttributesOf(definition, type)["controls"] as JArray ?? [];
    for (int c = 0; c < controls.Count; c++) {
      int i = 0;
      foreach (string listed in controls[c]["elements"]?.Values<string>() ?? []) {
        string element = listed!.StartsWith('-') ? listed[1..] : listed;
        if (!paths.Any(path => Matches(element.Split('/'), path)))
          throw new LayoutFileException(
            layout,
            $"controls[{c}].elements[{i}]",
            $"element '{element}' is not in the shape"
          );
        i++;
      }
    }
    JArray? own = StagesOf(definition, type);
    foreach (
      JToken stage in (own ?? []).Concat(
        RefitsOf(own).SelectMany(r => r["stages"] as JArray ?? [])
      )
    )
      foreach (string key in new[] { "addElements", "removeElements" })
        foreach (string element in (stage[key] ?? new JArray()).Values<string>()!)
          if (!paths.Any(path => Matches(element.Split('/'), path)))
            throw new LayoutFileException(
              layout,
              $"stages '{(string?)stage["name"]}'",
              $"element '{element}' is not in the shape"
            );
    if (own?.FirstOrDefault() is not { } unbuilt)
      return;
    string[] first =
    [
      .. unbuilt["addElements"]!.Values<string>().Select(e => e + "/*"),
    ];
    if (placed.Count > 0 && !first.ToHashSet().SetEquals(placed))
      throw new LayoutFileException(
        layout,
        "stages",
        $"stage '{(string?)unbuilt["name"]}' draws {string.Join(", ", first)}, "
          + $"the definition's selectiveElements {string.Join(", ", placed)}"
      );
  }

  // A segment that ends in * matches by prefix, as the game's selective elements do.
  private static bool Matches(string[] want, string[] have) =>
    want.Length == have.Length
    && want.Zip(have)
      .All(pair =>
        pair.First.EndsWith('*')
          ? pair.Second.StartsWith(
            pair.First[..^1],
            System.StringComparison.Ordinal
          )
          : pair.First == pair.Second
      );

  private static JObject AttributesOf(JObject definition, string? type) {
    var attributes =
      (JObject?)(definition["attributes"] as JObject)?.DeepClone() ?? [];
    // The game's own merge of a type into the shared attributes.
    if (type != null && definition["attributesByType"]?[type] is JObject typed)
      attributes.Merge(typed);
    return attributes;
  }

  /// <summary>The stages of the definition's <c>ExRightClickConstructable</c>: the row of
  /// <c>entityBehaviorsByType</c> named <paramref name="type"/> when it holds one, else the shared
  /// <c>entityBehaviors</c>.</summary>
  /// <param name="definition">A blocktype's JSON; the returned array is part of it.</param>
  /// <param name="type">A key of <c>entityBehaviorsByType</c>; null reads the shared construction.</param>
  /// <returns>The stages array, or null when the definition has no construction.</returns>
  public static JArray? StagesOf(JObject definition, string? type = null) =>
    (
      Stages(type == null ? null : definition["entityBehaviorsByType"]?[type])
      ?? Stages(definition["entityBehaviors"] ?? definition["entitybehaviors"])
    );

  private static JArray? Stages(JToken? behaviors) =>
    (behaviors as JArray)
      ?.FirstOrDefault(b =>
        ((string?)b["name"])?.Contains(
          Construction,
          System.StringComparison.Ordinal
        ) == true
      )
      ?["properties"]?["stages"] as JArray;

  /// <summary>The refits beside a stages array of <see cref="StagesOf"/>, in the order declared; empty for none.</summary>
  public static IEnumerable<JToken> RefitsOf(JArray? stages) =>
    stages?.Parent?.Parent?["refits"] as JArray ?? [];

  /// <summary>The refit of a layout's stage name <c>domain:refit/stage</c>, or null for a base stage's.</summary>
  public static string? RefitOf(string stage) =>
    stage.Contains(':') && stage.LastIndexOf('/') is > 0 and int at
      ? stage[..at]
      : null;

  private static string Locate(string reference, string? file) {
    string[] halves = reference.Split(':', 2);
    if (
      halves.Length < 2
      || halves[0].Length == 0
      || halves[1].Split('/').Any(s => s.Length == 0 || s == "..")
    )
      throw new LayoutFileException(
        reference,
        "attributes.layout",
        "is not '<domain>:<path>'"
      );
    string asset = Path.Combine(
      "assets",
      halves[0],
      "layouts",
      Path.Combine(halves[1].Split('/')) + ".json"
    );
    for (
      DirectoryInfo? dir =
        file == null ? null : Directory.GetParent(Path.GetFullPath(file));
      dir != null;
      dir = dir.Parent
    ) {
      IEnumerable<string> mods = new[] { "mods", "src", "samples" }
        .Select(tree => Path.Combine(dir.FullName, tree))
        .Where(Directory.Exists)
        .SelectMany(Directory.EnumerateDirectories)
        .Order(System.StringComparer.Ordinal);
      foreach (string mod in mods.Prepend(dir.FullName)) {
        string path = Path.Combine(mod, asset);
        if (File.Exists(path))
          return path;
      }
      if (Path.Exists(Path.Combine(dir.FullName, ".git")))
        break;
    }
    throw new LayoutFileException(
      $"{halves[0]}:layouts/{halves[1]}.json",
      "",
      $"no such file (named by attributes.layout '{reference}' of {file ?? "a definition with no path"})"
    );
  }

  private sealed class Join(
    string file,
    JObject attributes,
    JArray? stages,
    string? text
  ) {
    private readonly List<string> names = [];
    private readonly List<(JToken Entry, int Point)> built = [];
    private readonly HashSet<string> controls = [];
    private readonly HashSet<(int X, int Y, int Z)> occupied = [];

    private LayoutFileException Fail(string field, string problem) =>
      new(file, field, problem);

    public void Write() {
      foreach (string key in new[] { "principalCell", "controls" })
        if (attributes[key] != null)
          throw Fail(
            $"attributes.{key}",
            "stands beside attributes.layout, which holds it"
          );
      var rows = Rows();
      Names();
      JObject layout = Read();
      foreach (JToken control in Of(layout, "controls")) {
        if (!controls.Add((string)control["id"]!))
          throw Fail(
            $"{control.Path}.id",
            $"control '{control["id"]}' is declared twice"
          );
      }
      foreach (JToken cell in Of(layout, "cells"))
        if (!occupied.Add(At(cell)))
          throw Fail($"{cell.Path}.at", $"cell {At(cell)} is listed twice");
      foreach (var at in rows.Keys)
        if (!occupied.Contains(at))
          throw Fail(
            "cells",
            $"has no cell {at}, which the definition's fillerOffsets give a behaviour"
          );

      var fillers = new JArray();
      foreach (JToken cell in Of(layout, "cells")) {
        var at = At(cell);
        JObject boxes = Row(cell, at);
        if (at == (0, 0, 0)) {
          if (boxes.Count > 0)
            attributes["principalCell"] = boxes;
          if (cell["attachFaces"] is { } own)
            attributes["principalAttachFaces"] = own.DeepClone();
          continue;
        }
        var row = new JObject {
          ["x"] = at.X,
          ["y"] = at.Y,
          ["z"] = at.Z,
        };
        row.Merge(boxes);
        if (cell["attachFaces"] is { } faces) {
          if (
            rows.GetValueOrDefault(at) is { } beside
            && (
              beside["attachFaces"] != null
              || (bool?)beside["allowAttach"] == true
            )
          )
            throw Fail(
              $"cells {at}.attachFaces",
              "stands beside the attachFaces or allowAttach of the definition's fillerOffsets row"
            );
          row["attachFaces"] = faces.DeepClone();
        }
        foreach (
          JProperty property in rows.GetValueOrDefault(at)?.Properties() ?? []
        )
          row[property.Name] ??= property.Value.DeepClone();
        fillers.Add(row);
      }
      attributes.Remove("layout");
      attributes["fillerOffsets"] = fillers;
      if (controls.Count > 0)
        attributes["controls"] = new JArray(
          Of(layout, "controls").Select(Control)
        );
      if (layout["moving"] is { } moving)
        attributes["moving"] = moving.DeepClone();
      Draw(Of(layout, "stages"));
    }

    private Dictionary<(int X, int Y, int Z), JObject> Rows() {
      var rows = new Dictionary<(int X, int Y, int Z), JObject>();
      if (attributes["fillerOffsets"] is not { } node)
        return rows;
      if (node is not JArray list)
        throw Fail("attributes.fillerOffsets", "must be an array");
      for (int i = 0; i < list.Count; i++) {
        string field = $"attributes.fillerOffsets[{i}]";
        if (list[i] is not JObject row)
          throw Fail(field, "must be an object");
        foreach (JProperty property in row.Properties())
          if (!RowKeys.Contains(property.Name))
            throw Fail(
              $"{field}.{property.Name}",
              "stands beside attributes.layout, which holds a cell's boxes"
            );
        var at = (
          (int?)row["x"] ?? 0,
          (int?)row["y"] ?? 0,
          (int?)row["z"] ?? 0
        );
        if (at == (0, 0, 0))
          throw Fail(field, "is the principal's own cell, which has no filler");
        if (!rows.TryAdd(at, row))
          throw Fail(field, $"cell {at} is listed twice");
      }
      return rows;
    }

    // A refit's stage has the game's number for it: 256 for each refit up to it, and its place from 1.
    private void Names() {
      Names(stages, $"Ex{Construction}.stages", "", 0);
      int refit = 0;
      foreach (JToken r in RefitsOf(stages))
        Names(
          r["stages"] as JArray,
          $"Ex{Construction}.refits[{refit}].stages",
          $"{r["name"]}/",
          (++refit * 256) + 1
        );
    }

    private void Names(JArray? list, string path, string prefix, int first) {
      for (int i = 0; i < (list?.Count ?? 0); i++) {
        string field = $"{path}[{i}]";
        foreach (string key in new[] { "addElements", "removeElements" })
          if (list![i][key] != null)
            throw Fail(
              $"{field}.{key}",
              "stands beside attributes.layout, which holds a stage's elements"
            );
        if (
          list![i]["name"] is not JValue { Type: JTokenType.String } named
          || (string?)named is not { Length: > 0 } own
        )
          throw Fail(
            $"{field}.name",
            "is missing; a layout refers to a stage by its name"
          );
        string name = prefix + own;
        if (names.Contains(name))
          throw Fail($"{field}.name", $"stage '{name}' is named twice");
        names.Add(name);
        built.Add((list[i], first + i));
      }
    }

    private JObject Read() {
      JObject layout;
      try {
        layout = JObject.Parse(
          text ?? File.ReadAllText(file),
          new JsonLoadSettings {
            CommentHandling = CommentHandling.Ignore,
            DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error,
          }
        );
      } catch (JsonException e) {
        throw Fail("", e.Message);
      }
      if (layout["schema"] is not JValue { Type: JTokenType.Integer })
        throw Fail("schema", "must be 1");
      if (LayoutSchema.Broken(layout.ToString(Formatting.None)) is { } broken)
        throw Fail(broken.Field, broken.Problem);
      return layout;
    }

    private static IEnumerable<JToken> Of(JToken owner, string key) =>
      owner[key] as JArray ?? [];

    private static (int X, int Y, int Z) At(JToken owner) =>
      ((int)owner["at"]![0]!, (int)owner["at"]![1]!, (int)owner["at"]![2]!);

    private string Declared(JToken owner, string key) =>
      (string)owner[key]! is var id && controls.Contains(id)
        ? id
        : throw Fail(
          $"{owner.Path}.{key}",
          $"control '{id}' is not declared in controls"
        );

    private int Stage(JToken owner, string key) =>
      built[Place(owner, key)].Point;

    private int Place(JToken owner, string key) =>
      names.IndexOf((string)owner[key]!) is >= 0 and var index
        ? index
        : throw Fail(
          $"{owner.Path}.{key}",
          $"stage '{owner[key]}' is not a stage of the definition"
        );

    // Every numeric box of a cell is read through here, sixteenths written as fractions.
    private JObject Corners(JToken six) {
      for (int i = 0; i < 3; i++)
        if ((double)six[i]! >= (double)six[i + 3]!)
          throw Fail(six.Path, "has a corner that is not below its opposite");
      return new JObject(
        Corner.Select((key, i) => new JProperty(key, (double)six[i]! / 16))
      );
    }

    private JObject Spanned(JToken box) {
      JObject corners = Corners(box["box"]!);
      int from = box["stage"] == null ? 0 : Stage(box, "stage");
      if (from > 0)
        corners["stage"] = from;
      if (box["until"] != null) {
        int until = Stage(box, "until");
        if (box["stage"] != null && until <= from)
          throw Fail(
            $"{box.Path}.until",
            $"stage '{box["until"]}' is not after '{box["stage"]}'"
          );
        corners["until"] = until;
      }
      return corners;
    }

    // The boxes of one cell or reach as a fillerOffsets row holds them, with no position.
    private JObject Row(JToken cell, (int X, int Y, int Z) at) {
      bool emptied = (bool?)cell["emptied"] ?? false;
      if (
        emptied
        && Of(cell, "collision")
          .Concat(Of(cell, "selection"))
          .Any(b => RefitOf((string?)b["stage"] ?? "") == null)
      )
        throw Fail(
          $"{cell.Path}.emptied",
          "cell has a collision or selection box that starts at no refit's stage"
        );
      var row = new JObject();
      foreach (
        (string key, string name) in new[]
        {
          ("collision", "collisionBoxes"),
          ("selection", "selectionBoxes"),
          ("particle", "particleCollisionBoxes"),
        }
      )
        if (
          cell[key] != null
          || (emptied && key != "particle" && cell["collision"] == null)
        )
          row[name] = new JArray(Of(cell, key).Select(Spanned));
      if (Of(cell, "controls").Any())
        row["controls"] = new JArray(
          Of(cell, "controls")
            .Select(c => new JObject {
              ["id"] = Declared(c, "id"),
              ["box"] = Spanned(c["box"]!),
            })
        );
      if (Of(cell, "doors").Any())
        row["doors"] = new JArray(Of(cell, "doors").Select(Door));
      if (Of(cell, "reach").Any())
        row["reach"] = new JArray(Of(cell, "reach").Select(r => Reach(r, at)));
      return row;
    }

    private JObject Door(JToken door) {
      var row = new JObject { ["control"] = Declared(door, "control") };
      foreach (string key in new[] { "opening", "open", "shut" })
        row[key] = new JArray(Of(door, key).Select(b => Corners(b)));
      row["openCollides"] = (bool?)door["openCollides"] ?? false;
      if (door["within"] != null)
        row["within"] = Declared(door, "within");
      return row;
    }

    private JObject Reach(JToken reach, (int X, int Y, int Z) from) {
      var by = At(reach);
      if (by == (0, 0, 0))
        throw Fail($"{reach.Path}.at", "reaches the cell itself");
      if (occupied.Contains((from.X + by.X, from.Y + by.Y, from.Z + by.Z)))
        throw Fail(
          $"{reach.Path}.at",
          $"reaches {by} from {from}, a cell the layout occupies"
        );
      JObject row = Row(reach, from);
      row["x"] = by.X;
      row["y"] = by.Y;
      row["z"] = by.Z;
      return row;
    }

    private JObject Control(JToken control) {
      var row = new JObject {
        ["id"] = control["id"],
        ["kind"] = control["kind"] ?? "",
        ["alsoIds"] = control["alsoIds"] ?? new JArray(),
        ["stage"] = control["stage"] == null ? 0 : Stage(control, "stage"),
      };
      if (control["elements"] is { } elements)
        row["elements"] = elements.DeepClone();
      return row;
    }

    private void Draw(IEnumerable<JToken> drawn) {
      var seen = new HashSet<int>();
      foreach (JToken entry in drawn) {
        int at = Place(entry, "name");
        if (!seen.Add(at))
          throw Fail(
            $"{entry.Path}.name",
            $"stage '{entry["name"]}' is listed twice"
          );
        built[at].Entry["addElements"] = entry["elements"]!.DeepClone();
        if (entry["removes"] is JArray { Count: > 0 } removes)
          built[at].Entry["removeElements"] = removes.DeepClone();
      }
      for (int i = 0; i < names.Count; i++)
        if (!seen.Contains(i))
          throw Fail(
            "stages",
            $"stage '{names[i]}' of the definition has no entry"
          );
    }
  }
}
