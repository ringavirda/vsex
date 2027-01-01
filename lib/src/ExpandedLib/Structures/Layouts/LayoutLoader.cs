using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Structures;

/// <summary>
/// Reads a layout file and checks it against its block. The file shape is <c>build/schemas/layout.1.json</c>;
/// every box of the file is in sixteenths of its cell, a moving part's in voxels, the same unit.
/// </summary>
public static class LayoutLoader {
  internal static readonly string[] RootKeys =
  [
    "schema",
    "controls",
    "stages",
    "moving",
    "cells",
  ];
  internal static readonly string[] ControlKeys =
  [
    "id",
    "kind",
    "alsoIds",
    "stage",
    "elements",
  ];
  internal static readonly string[] MovingKeys =
  [
    "element",
    "parent",
    "source",
    "control",
    "boxes",
    "sweeps",
    "value",
    "from",
    "to",
    "axis",
    "move",
    "ratio",
    "stage",
  ];
  internal static readonly string[] StageKeys = ["name", "elements", "removes"];
  internal static readonly string[] CellKeys =
  [
    "at",
    "pinned",
    "emptied",
    "collision",
    "selection",
    "particle",
    "controls",
    "doors",
    "reach",
    "attachFaces",
  ];
  internal static readonly string[] ReachKeys =
  [
    "at",
    "pinned",
    "emptied",
    "collision",
    "selection",
    "particle",
    "controls",
  ];

  /// <summary>The asset location of a layout reference: <c>domain:group/name</c> is
  /// <c>domain:layouts/group/name.json</c>.</summary>
  /// <exception cref="LayoutException">The reference has no domain, an empty path, or a path with an empty
  /// or <c>..</c> segment.</exception>
  public static AssetLocation Locate(string reference) {
    int colon = reference.IndexOf(':');
    string path = colon < 0 ? "" : reference[(colon + 1)..];
    if (
      colon <= 0
      || path.Length == 0
      || path.Split('/').Any(s => s.Length == 0 || s == "..")
    )
      throw new LayoutException(
        reference,
        "attributes.layout",
        "is not '<domain>:<path>'"
      );
    return new AssetLocation(reference[..colon], $"layouts/{path}.json");
  }

  /// <summary>Parses a layout file and checks it against <paramref name="context"/>: the shape of every
  /// field, every behaviour cell occupied, reaches into free cells, control ids declared, stage names equal to
  /// the definition's.</summary>
  /// <remarks>The elements are not checked: the shape is not known here.</remarks>
  /// <param name="json">The file text; comments are allowed.</param>
  /// <param name="file">The name the failures carry.</param>
  /// <param name="context">What the layout is checked against.</param>
  /// <exception cref="LayoutException">The first check that fails, with its file and field.</exception>
  public static LayoutAsset Parse(
    string json,
    string file,
    LayoutContext context
  ) {
    JObject root;
    try {
      root = JObject.Parse(
        json,
        new JsonLoadSettings {
          CommentHandling = CommentHandling.Ignore,
          DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error,
        }
      );
    } catch (JsonException ex) {
      throw new LayoutException(file, "", ex.Message);
    }
    var check = new Check(file, context);
    return check.Root(root);
  }

  /// <summary>Checks that every element path of <paramref name="layout"/>'s stages, controls and moving parts
  /// names an element of the shape; a control's leading <c>-</c> is not part of the path.</summary>
  /// <param name="layout">A parsed layout.</param>
  /// <param name="paths">The path of every element of the shape from its root, such as
  /// <c>Root/Base</c>.</param>
  /// <exception cref="LayoutException">The first path that names none, with its file and field.</exception>
  internal static void CheckElements(
    LayoutAsset layout,
    IReadOnlyCollection<string> paths
  ) {
    for (int s = 0; s < layout.Stages.Count; s++) {
      Named(layout.Stages[s].Elements, $"stages[{s}].elements");
      Named(layout.Stages[s].Removes ?? [], $"stages[{s}].removes");
    }

    for (int c = 0; c < layout.Controls.Count; c++)
      Named(
        [
          .. (layout.Controls[c].Elements ?? []).Select(e =>
            e.StartsWith('-') ? e[1..] : e
          ),
        ],
        $"controls[{c}].elements"
      );

    foreach (LayoutMovingPart part in layout.Moving ?? []) {
      string key = part.Element != null ? "element" : "parent";
      string element = part.Element ?? part.Parent!;
      if (!paths.Contains(element))
        throw new LayoutException(
          layout.File,
          $"moving.{part.Name}.{key}",
          $"element '{element}' is not in the shape"
        );
    }

    void Named(IReadOnlyList<string> elements, string field) {
      for (int i = 0; i < elements.Count; i++)
        if (!paths.Any(path => Matches(elements[i], path)))
          throw new LayoutException(
            layout.File,
            $"{field}[{i}]",
            $"element '{elements[i]}' is not in the shape"
          );
    }
  }

  // A segment that ends in * matches by prefix, as the game's selective elements do.
  private static bool Matches(string element, string path) {
    if (!element.Contains('*'))
      return element == path;
    string[] want = element.Split('/');
    string[] have = path.Split('/');
    return want.Length == have.Length
      && want.Zip(have)
        .All(pair =>
          pair.First.EndsWith('*')
            ? pair.Second.StartsWith(pair.First[..^1], StringComparison.Ordinal)
            : pair.First == pair.Second
        );
  }

  private sealed class Check(string file, LayoutContext context) {
    private readonly HashSet<string> controlIds = [];
    private readonly HashSet<(int X, int Y, int Z)> occupied = [];

    private LayoutException Fail(JToken at, string problem) =>
      new(file, at.Path, problem);

    private LayoutException Fail(JToken at, string key, string problem) =>
      new(file, at.Path.Length == 0 ? key : $"{at.Path}.{key}", problem);

    public LayoutAsset Root(JObject root) {
      Known(root, RootKeys, "root");
      if (
        root["schema"] is not JValue { Type: JTokenType.Integer } schema
        || (long)schema != 1
      )
        throw Fail(root, "schema", "must be 1");
      var controls = Controls(root["controls"]);
      foreach (LayoutControl control in controls)
        controlIds.Add(control.Id);
      var stages = Stages(root["stages"]);
      var moving = Moving(root["moving"], controls);

      if (root["cells"] is not JArray cellRows)
        throw Fail(root, "cells", "must be an array");
      foreach (JToken row in cellRows) {
        var at = Triple(Object(row), "at");
        if (!occupied.Add(at))
          throw Fail(row, "at", $"cell {at} is listed twice");
      }
      foreach (var at in context.BehaviourCells)
        if (!occupied.Contains(at))
          throw Fail(
            root,
            "cells",
            $"has no cell {at}, which the definition's fillerOffsets give a behaviour"
          );
      var cells = new Dictionary<(int X, int Y, int Z), LayoutAssetCell>();
      foreach (JObject row in cellRows.Cast<JObject>()) {
        Known(row, CellKeys, "a cell");
        var at = Triple(row, "at");
        cells.Add(at, Body(row, at) with { AttachFaces = Faces(row) });
      }
      return new LayoutAsset(
        file,
        [.. context.StageNames],
        cells,
        controls,
        stages,
        moving
      );
    }

    private IReadOnlyList<LayoutMovingPart> Moving(
      JToken? node,
      IReadOnlyList<LayoutControl> controls
    ) {
      var list = new List<LayoutMovingPart>();
      if (node == null)
        return list;
      foreach (JProperty property in Object(node).Properties()) {
        JObject m = Object(property.Value);
        Known(m, MovingKeys, "a moving part");
        LayoutMotionSource source = Text(m, "source") switch {
          "clip" => LayoutMotionSource.Clip,
          "value" => LayoutMotionSource.Value,
          "spin" => LayoutMotionSource.Spin,
          "attachment" => LayoutMotionSource.Attachment,
          var other => throw Fail(
            m,
            "source",
            $"'{other}' is not clip, value, spin or attachment"
          ),
        };
        bool attached = source == LayoutMotionSource.Attachment;
        bool mapped = source == LayoutMotionSource.Value;
        bool turns = mapped || source == LayoutMotionSource.Spin;
        Only(m, "parent", attached, "an attachment");
        Only(m, "value", source != LayoutMotionSource.Clip, "a named source");
        Only(m, "from", mapped, "a value part");
        Only(m, "to", mapped, "a value part");
        Only(m, "move", mapped, "a value part");
        Only(m, "axis", turns, "a value or spin part");
        Only(m, "ratio", source == LayoutMotionSource.Spin, "a spin part");

        string? element = m["element"] == null ? null : Text(m, "element");
        string? parent = m["parent"] == null ? null : Text(m, "parent");
        if (element == null && parent == null)
          throw Fail(m, "element", "is missing");
        if (element != null && parent != null)
          throw Fail(m, "parent", "stands beside element");

        string? control = m["control"] == null ? null : Text(m, "control");
        if (control != null && controls.All(c => c.Id != control))
          throw Fail(
            m,
            "control",
            $"control '{control}' is not declared in controls"
          );

        Cuboidf[] selection = [];
        Cuboidf[] collision = [];
        if (m["boxes"] is { } boxNode) {
          JObject boxes = Object(boxNode);
          Known(boxes, ["selection", "collision"], "a part's boxes");
          selection = VoxelList(boxes, "selection");
          collision = VoxelList(boxes, "collision");
        }

        (float Value, float At)? from = mapped ? End(m, "from") : null;
        (float Value, float At)? to = mapped ? End(m, "to") : null;
        if (mapped && from!.Value.Value == to!.Value.Value)
          throw Fail(m, "to", "is at the value of from");

        string? stage = m["stage"] == null ? null : StageName(m, "stage");

        list.Add(
          new LayoutMovingPart(
            property.Name,
            source,
            element,
            parent,
            control,
            selection,
            collision,
            Flag(m, "sweeps"),
            source == LayoutMotionSource.Clip ? null : Text(m, "value"),
            from,
            to,
            turns ? Axis(m) : EnumAxis.X,
            m["move"] != null
              && Text(m, "move") switch {
                "turn" => false,
                "slide" => true,
                var other => throw Fail(
                  m,
                  "move",
                  $"'{other}' is not turn or slide"
                ),
              },
            m["ratio"] == null ? 1f : Number(m, "ratio"),
            stage
          )
        );
      }
      return list;
    }

    private void Only(JObject owner, string key, bool allowed, string what) {
      if (!allowed && owner[key] != null)
        throw Fail(owner, key, $"is a key of {what} only");
    }

    private Cuboidf[] VoxelList(JObject owner, string key) {
      if (owner[key] == null)
        return [];
      if (owner[key] is not JArray rows)
        throw Fail(owner, key, "must be an array");
      return [.. rows.Select(Voxels)];
    }

    private float Number(JObject owner, string key) =>
      owner[key] is JValue { Type: JTokenType.Integer or JTokenType.Float } v
        ? (float)v
        : throw Fail(owner, key, "must be a number");

    private (float Value, float At) End(JObject owner, string key) =>
      owner[key] is JArray { Count: 2 } pair
      && pair.All(v =>
        v is JValue { Type: JTokenType.Integer or JTokenType.Float }
      )
        ? ((float)pair[0], (float)pair[1])
        : throw Fail(owner, key, "must be two numbers");

    private EnumAxis Axis(JObject owner) =>
      Text(owner, "axis") switch {
        "x" => EnumAxis.X,
        "y" => EnumAxis.Y,
        "z" => EnumAxis.Z,
        var other => throw Fail(owner, "axis", $"'{other}' is not x, y or z"),
      };

    private void Known(JObject node, string[] keys, string what) {
      foreach (JProperty property in node.Properties())
        if (!keys.Contains(property.Name))
          throw Fail(property, $"'{property.Name}' is not a key of {what}");
    }

    private LayoutAssetCell Body(JObject obj, (int X, int Y, int Z) at) {
      bool pinned = Flag(obj, "pinned");
      bool emptied = Flag(obj, "emptied");
      var collision = BoxList(obj, "collision");
      var selection = BoxList(obj, "selection");
      var particle = BoxList(obj, "particle");
      if (
        emptied
        && (collision ?? [])
          .Concat(selection ?? [])
          .Any(b => b.Stage == null || BlockLayouts.RefitOf(b.Stage) == null)
      )
        throw Fail(
          obj,
          "emptied",
          "cell has a collision or selection box that starts at no refit's stage"
        );

      var controls = new List<LayoutCellControl>();
      foreach (JToken node in Rows(obj, "controls")) {
        JObject c = Object(node);
        Known(c, ["id", "box"], "a cell control");
        string id = Text(c, "id");
        if (!controlIds.Contains(id))
          throw Fail(c, "id", $"control '{id}' is not declared in controls");
        controls.Add(
          new LayoutCellControl(
            id,
            Box(c["box"] ?? throw Fail(c, "box", "is missing"))
          )
        );
      }

      var doors = new List<LayoutDoor>();
      foreach (JToken node in Rows(obj, "doors")) {
        JObject d = Object(node);
        Known(
          d,
          [
            "control",
            "shut",
            "open",
            "opening",
            "openCollides",
            "within",
            "pinned",
          ],
          "a door"
        );
        string control = Text(d, "control");
        if (!controlIds.Contains(control))
          throw Fail(
            d,
            "control",
            $"control '{control}' is not declared in controls"
          );
        string? within = d["within"] == null ? null : Text(d, "within");
        if (within != null && !controlIds.Contains(within))
          throw Fail(
            d,
            "within",
            $"control '{within}' is not declared in controls"
          );
        doors.Add(
          new LayoutDoor(
            control,
            Plain(d, "shut"),
            Plain(d, "open"),
            Plain(d, "opening"),
            Flag(d, "openCollides"),
            within,
            Flag(d, "pinned")
          )
        );
      }

      var reaches = new List<LayoutReach>();
      foreach (JToken node in Rows(obj, "reach")) {
        JObject r = Object(node);
        Known(r, ReachKeys, "a reach");
        var offset = Triple(r, "at");
        if (offset == (0, 0, 0))
          throw Fail(r, "at", "reaches the cell itself");
        if (
          occupied.Contains((at.X + offset.X, at.Y + offset.Y, at.Z + offset.Z))
        )
          throw Fail(
            r,
            "at",
            $"reaches {offset} from {at}, a cell the layout occupies"
          );
        reaches.Add(
          new LayoutReach(new Vec3i(offset.X, offset.Y, offset.Z), Body(r, at))
        );
      }

      return new LayoutAssetCell(
        pinned,
        emptied,
        collision,
        selection,
        particle,
        controls,
        doors,
        reaches
      );
    }

    private string? Faces(JObject cell) {
      const string key = "attachFaces";
      if (cell[key] == null)
        return null;
      if (cell[key] is not JValue { Type: JTokenType.String } value)
        throw Fail(cell, key, "must be a string of face letters");
      string letters = (string)value!;
      for (int i = 0; i < letters.Length; i++) {
        if (!StructureFootprint.AttachLetters.Contains(letters[i]))
          throw Fail(
            cell,
            key,
            $"'{letters[i]}' is not a face letter, one of '{StructureFootprint.AttachLetters}'"
          );
        if (letters.IndexOf(letters[i]) < i)
          throw Fail(cell, key, $"'{letters[i]}' is listed twice");
      }
      return letters;
    }

    private IReadOnlyList<LayoutBox>? BoxList(JObject owner, string key) {
      if (owner[key] == null)
        return null;
      if (owner[key] is not JArray rows)
        throw Fail(owner, key, "must be an array");
      return [.. rows.Select(Box)];
    }

    private LayoutBox Box(JToken node) {
      JObject obj = Object(node);
      Known(obj, ["box", "stage", "until", "pinned"], "a box");
      Cuboidf box = Sixteenths(
        obj["box"] ?? throw Fail(obj, "box", "is missing")
      );
      string? stage = obj["stage"] == null ? null : StageName(obj, "stage");
      string? until = obj["until"] == null ? null : StageName(obj, "until");
      if (stage != null && until != null && IndexOf(until) <= IndexOf(stage))
        throw Fail(obj, "until", $"stage '{until}' is not after '{stage}'");
      return new LayoutBox(box, stage, until, Flag(obj, "pinned"));
    }

    private string StageName(JObject obj, string key) {
      string name = Text(obj, key);
      if (IndexOf(name) < 0)
        throw Fail(
          obj,
          key,
          $"stage '{name}' is not a stage of the definition"
        );
      return name;
    }

    private int IndexOf(string stage) {
      for (int i = 0; i < context.StageNames.Count; i++)
        if (context.StageNames[i] == stage)
          return i;
      return -1;
    }

    private Cuboidf[] Plain(JObject owner, string key) {
      if (owner[key] == null)
        return [];
      if (owner[key] is not JArray rows)
        throw Fail(owner, key, "must be an array");
      return [.. rows.Select(Sixteenths)];
    }

    private Cuboidf Sixteenths(JToken node) => Six(node, 1f / 16f);

    private Cuboidf Voxels(JToken node) => Six(node, 1f);

    private Cuboidf Six(JToken node, float scale) {
      if (
        node is not JArray { Count: 6 } six
        || six.Any(v =>
          v is not JValue { Type: JTokenType.Integer or JTokenType.Float }
        )
      )
        throw Fail(node, "must be six numbers");
      float[] v = [.. six.Select(n => (float)n * scale)];
      if (v[0] >= v[3] || v[1] >= v[4] || v[2] >= v[5])
        throw Fail(node, "has a corner that is not below its opposite");
      return new Cuboidf(v[0], v[1], v[2], v[3], v[4], v[5]);
    }

    private (int X, int Y, int Z) Triple(JObject owner, string key) {
      if (
        owner[key] is not JArray { Count: 3 } three
        || three.Any(v => v is not JValue { Type: JTokenType.Integer })
      )
        throw Fail(owner, key, "must be three integers");
      return ((int)three[0], (int)three[1], (int)three[2]);
    }

    private IEnumerable<JToken> Rows(JObject owner, string key) =>
      owner[key] == null ? []
      : owner[key] is JArray rows ? rows
      : throw Fail(owner, key, "must be an array");

    private JObject Object(JToken node) =>
      node as JObject ?? throw Fail(node, "must be an object");

    private string Text(JObject owner, string key) =>
      owner[key] is JValue { Type: JTokenType.String } v
      && (string?)v is { Length: > 0 } s
        ? s
        : throw Fail(owner, key, "must be a non-empty string");

    private IReadOnlyList<string> Texts(JObject owner, string key) {
      if (owner[key] is not JArray rows)
        throw Fail(owner, key, "must be an array");
      return
      [
        .. rows.Select(row =>
          row is JValue { Type: JTokenType.String } v
          && (string?)v is { Length: > 0 } s
            ? s
            : throw Fail(row, "must be a non-empty string")
        ),
      ];
    }

    private bool Flag(JObject owner, string key) =>
      owner[key] == null ? false
      : owner[key] is JValue { Type: JTokenType.Boolean } v ? (bool)v
      : throw Fail(owner, key, "must be true or false");

    private IReadOnlyList<LayoutControl> Controls(JToken? node) {
      var list = new List<LayoutControl>();
      var seen = new HashSet<string>();
      if (node == null)
        return list;
      if (node is not JArray rows)
        throw Fail(node, "must be an array");
      foreach (JToken row in rows) {
        JObject c = Object(row);
        Known(c, ControlKeys, "a control");
        string id = Text(c, "id");
        if (!seen.Add(id))
          throw Fail(c, "id", $"control '{id}' is declared twice");
        list.Add(
          new LayoutControl(
            id,
            c["kind"] == null ? "" : Text(c, "kind"),
            c["alsoIds"] == null ? null : Texts(c, "alsoIds"),
            c["stage"] == null ? null : StageName(c, "stage"),
            c["elements"] == null ? null : Texts(c, "elements")
          )
        );
      }
      return list;
    }

    private IReadOnlyList<LayoutStage> Stages(JToken? node) {
      var list = new List<LayoutStage>();
      if (node != null) {
        if (node is not JArray rows)
          throw Fail(node, "must be an array");
        foreach (JToken row in rows) {
          JObject s = Object(row);
          Known(s, StageKeys, "a stage");
          string name = Text(s, "name");
          if (list.Any(x => x.Name == name))
            throw Fail(s, "name", $"stage '{name}' is listed twice");
          if (IndexOf(name) < 0)
            throw Fail(
              s,
              "name",
              $"stage '{name}' is not a stage of the definition"
            );
          list.Add(
            new LayoutStage(
              name,
              Texts(s, "elements"),
              s["removes"] == null ? null : Texts(s, "removes")
            )
          );
        }
      }
      foreach (string name in context.StageNames)
        if (!list.Any(s => s.Name == name))
          throw new LayoutException(
            file,
            "stages",
            $"stage '{name}' of the definition has no entry"
          );
      return list;
    }
  }
}
