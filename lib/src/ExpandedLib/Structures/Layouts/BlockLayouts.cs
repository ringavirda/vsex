using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ExpandedLib.Blocks;
using ExpandedLib.Motion;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Structures;

/// <summary>
/// The cells, boxes, controls and stage elements of a block: from the layout file its
/// <c>attributes.layout</c> names, or from the attributes <c>fillerOffsets</c>, <c>principalCell</c> and
/// <c>controls</c> of a block that names none.
/// </summary>
/// <remarks>A layout is read once per block, on either side, from the <c>AssetsLoaded</c> phase on. Beside it
/// the definition keeps only <c>fillerOffsets</c> rows of a position and what the cell does:
/// <c>behaviors</c>, <c>allowAttach</c>, <c>attachFaces</c>, <c>portFace</c> and <c>portNetwork</c>. A block
/// whose layout fails its check logs the file and field once and then has no filler cell, principal row or
/// control: it stands on its vanilla box. A cell's <c>attachFaces</c> stand in the layout or in the definition's row,
/// never in both; the principal's own cell has them in the layout alone.</remarks>
public static class BlockLayouts {
  /// <summary>What a layout and the definition beside it give together.</summary>
  /// <param name="Asset">Null when the check failed.</param>
  /// <param name="Fillers">The rows of every cell but the principal, null for none.</param>
  /// <param name="Principal">The principal's own row, or null when the layout gives it no box.</param>
  internal sealed record Tables(
    LayoutAsset? Asset,
    JArray? Fillers,
    CellBoxes? Principal,
    IReadOnlyList<BlockControl> Controls,
    LayoutException? Failure = null
  ) {
    /// <summary>The rows of the cells the refits add, no part of <see cref="Fillers"/>; null for none.</summary>
    internal JsonObject? RefitRows { get; init; }

    /// <summary>The names of the refits that add each of <see cref="RefitRows"/>, row for row.</summary>
    internal IReadOnlyList<string[]> RefitOwners { get; init; } = [];

    /// <summary>The <c>attachFaces</c> of the principal's own cell, null for none.</summary>
    internal string? PrincipalFaces { get; init; }

    internal readonly JsonObject? FillerNode =
      Fillers == null ? null : new JsonObject(Fillers);
  }

  private const string Construction = nameof(ExRightClickConstructable);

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

  private static readonly ConditionalWeakTable<Block, Tables> Read = new();

  private static readonly ConditionalWeakTable<Block, ShapeMotion> Motions =
    new();

  #region Block

  /// <summary>The motion of <paramref name="block"/>'s shape, or null when its layout moves no part or
  /// <see cref="Check"/> has not read it.</summary>
  internal static ShapeMotion? MotionOf(Block block) =>
    Motions.TryGetValue(block, out ShapeMotion? motion) ? motion : null;

  /// <summary>Gives <paramref name="block"/> the motion its moving parts are posed by.</summary>
  internal static void Bind(Block block, ShapeMotion motion) =>
    Motions.AddOrUpdate(block, motion);

  /// <summary>The layout of <paramref name="block"/>, or null when it names none or its layout
  /// failed.</summary>
  public static LayoutAsset? Of(Block block) => TablesOf(block)?.Asset;

  /// <summary>Reads a layout file that no block's <c>attributes.layout</c> names, so it is no footprint: a
  /// fitting's boxes, which its own code places. The file is checked as one with no construction stage and no
  /// definition row, and is read anew at each call.</summary>
  /// <param name="reference"><c>domain:group/name</c>, the file <c>domain:layouts/group/name.json</c>.</param>
  /// <returns>The layout, boxes in the north frame.</returns>
  /// <exception cref="LayoutException">No loaded world has the file, or it fails
  /// <see cref="LayoutLoader.Parse"/>.</exception>
  public static LayoutAsset ReadFile(string reference) {
    AssetLocation location = LayoutLoader.Locate(reference);
    string file = location.ToString();
    return LayoutLoader.Parse(
      LayoutTexts.Read(location)
        ?? throw new LayoutException(file, "", "no such file"),
      file,
      new LayoutContext(new HashSet<(int, int, int)>(), [])
    );
  }

  /// <summary>The block's filler cells in the form <see cref="StructureFillers.ReadOffsets"/> reads: with a
  /// layout every cell it occupies but the principal, with its boxes and what the definition gives the
  /// cell.</summary>
  /// <returns>The node is shared and is not changed by callers. Null for a layout with no such cell and for a
  /// block with no attributes; a node that does not exist for a block with neither.</returns>
  public static JsonObject? FillerOffsets(Block block) =>
    TablesOf(block) is { } tables
      ? tables.FillerNode
      : block.Attributes?["fillerOffsets"];

  /// <summary>The rows of the cells the refits of <paramref name="block"/> add and the refits that add each;
  /// null and empty without a layout or with none.</summary>
  internal static (JsonObject? Rows, IReadOnlyList<string[]> Owners) RefitCells(
    Block block
  ) =>
    TablesOf(block) is { } tables
      ? (tables.RefitRows, tables.RefitOwners)
      : (null, []);

  /// <summary>The refit of a layout's stage name <c>domain:refit/stage</c>, or null for a base stage's.</summary>
  internal static string? RefitOf(string stage) =>
    stage.Contains(':') && stage.LastIndexOf('/') is > 0 and int at
      ? stage[..at]
      : null;

  /// <summary>The boxes of the block's own cell, or null when it keeps its vanilla boxes.</summary>
  public static CellBoxes? PrincipalCell(Block block) {
    if (TablesOf(block) is { } tables)
      return tables.Principal;
    JsonObject? node = block.Attributes?["principalCell"];
    return node != null && node.Exists ? CellBoxes.Read(node) : null;
  }

  /// <summary>The faces of the block's own cell another block may be placed against with a plain right click, from
  /// the <c>attachFaces</c> of cell <c>[0, 0, 0]</c> of its layout.</summary>
  /// <param name="block">The principal's block.</param>
  /// <returns>Letters from <c>neswud</c> in the north frame, not turned with the block; empty when no face takes one.
  /// Null when the cell lists none or the block has no layout: the block then takes others as any block does.</returns>
  public static string? PrincipalAttachFaces(Block block) =>
    TablesOf(block)?.PrincipalFaces;

  /// <summary>The block's control table; empty without one. <see cref="BlockControls.Of"/> holds it per
  /// block.</summary>
  public static IReadOnlyList<BlockControl> Controls(Block block) =>
    TablesOf(block) is { } tables
      ? tables.Controls
      : BlockControls.Parse(block.Attributes?["controls"]);

  /// <summary>Gives each of a block's construction stages the elements its layout draws at the stage of that
  /// <see cref="ExConstructionStage.Name"/>.</summary>
  /// <param name="block">The block the stages build.</param>
  /// <param name="stages">The stages of its definition, changed in place; null passes through.</param>
  /// <returns><paramref name="stages"/>, untouched for a block with no layout.</returns>
  public static ExConstructionStage[]? FillStages(
    Block block,
    ExConstructionStage[]? stages
  ) {
    if (stages == null || Of(block) is not { } layout)
      return stages;
    foreach (ExConstructionStage stage in stages)
      Fill(layout, stage, stage.Name);
    return stages;
  }

  /// <summary>As <see cref="FillStages"/> for the stages of each refit, which the layout names
  /// <c>domain:refit/stage</c>.</summary>
  /// <returns><paramref name="refits"/>, their stages changed in place.</returns>
  internal static ExRefit[] FillRefits(Block block, ExRefit[] refits) {
    if (Of(block) is { } layout)
      foreach (ExRefit refit in refits)
        foreach (ExConstructionStage stage in refit.Stages)
          Fill(layout, stage, $"{refit.Name}/{stage.Name}");
    return refits;
  }

  private static void Fill(
    LayoutAsset layout,
    ExConstructionStage stage,
    string? name
  ) {
    if (layout.Stages.FirstOrDefault(s => s.Name == name) is not { } drawn)
      return;
    stage.AddElements = [.. drawn.Elements];
    stage.RemoveElements = drawn.Removes?.ToArray();
  }

  /// <summary>Why the block's layout failed, or null.</summary>
  internal static LayoutException? FailureOf(Block block) =>
    TablesOf(block)?.Failure;

  private static Tables? TablesOf(Block block) =>
    ReferenceOf(block.Attributes?.Token) == null
      ? null
      : Read.GetValue(
        block,
        static b => {
          try {
            return Resolve(
              (JObject)b.Attributes.Token,
              RowsOf(b, "stages"),
              RowsOf(b, "refits")
            );
          } catch (LayoutException failure) {
            LayoutTexts.Log(b, failure);
            return Failed(failure);
          }
        }
      );

  private static Tables Failed(LayoutException failure) =>
    new(null, null, null, [], failure);

  private static JArray? RowsOf(Block block, string property) =>
    block
      .BlockEntityBehaviors?.FirstOrDefault(b => b.Name == Construction)
      ?.properties?[property].Token as JArray;

  #endregion

  #region Definition

  /// <summary>The layout reference of a block's attributes, or null.</summary>
  internal static string? ReferenceOf(JToken? attributes) =>
    attributes is JObject obj
    && obj["layout"] is JValue { Type: JTokenType.String } named
      ? (string?)named
      : null;

  /// <summary>Reads the layout <paramref name="attributes"/> name and joins it, cell by cell, with the
  /// definition's rows.</summary>
  /// <param name="attributes">A block's attributes, with a <c>layout</c>.</param>
  /// <param name="stages">The <c>stages</c> of the block's construction, or null.</param>
  /// <param name="refits">The <c>refits</c> beside them, or null.</param>
  /// <exception cref="LayoutException">The file is missing or fails <see cref="LayoutLoader.Parse"/>, or the
  /// definition holds what the layout does.</exception>
  internal static Tables Resolve(
    JObject attributes,
    JArray? stages,
    JArray? refits = null
  ) {
    string reference = ReferenceOf(attributes)!;
    AssetLocation location = LayoutLoader.Locate(reference);
    string file = location.ToString();
    foreach (string key in (string[])["principalCell", "controls"])
      if (attributes[key] != null)
        throw new LayoutException(
          file,
          $"attributes.{key}",
          "stands beside attributes.layout, which holds it"
        );
    Dictionary<(int X, int Y, int Z), JObject> rows = RowsOf(attributes, file);
    var context = new LayoutContext(
      rows.Keys.ToHashSet(),
      [.. StageNames(stages, file), .. RefitStageNames(refits, file)]
    );
    LayoutAsset layout = LayoutLoader.Parse(
      LayoutTexts.Read(location)
        ?? throw new LayoutException(
          file,
          "",
          $"no such file (named by attributes.layout '{reference}')"
        ),
      file,
      context
    );
    foreach (var (at, row) in rows)
      if (
        layout.Cells[at].AttachFaces != null
        && (row["attachFaces"] != null || (bool?)row["allowAttach"] == true)
      )
        throw new LayoutException(
          file,
          $"cells {at}.attachFaces",
          "stands beside the attachFaces or allowAttach of the definition's fillerOffsets row"
        );
    IReadOnlyDictionary<(int X, int Y, int Z), CellBoxes> boxes =
      layout.ToCellBoxes();
    List<((int X, int Y, int Z) At, string[] Owners)> added = Added(
      layout,
      boxes,
      refits
    );
    HashSet<(int X, int Y, int Z)> theirs = [.. added.Select(a => a.At)];
    CheckPorts(rows, theirs, refits, file);
    JArray Rows(IEnumerable<(int X, int Y, int Z)> cells) =>
      new(
        cells.Select(at =>
          Merged(
            at,
            boxes.GetValueOrDefault(at),
            layout.Cells[at].AttachFaces,
            rows.GetValueOrDefault(at)
          )
        )
      );
    JArray fillers = Rows(
      layout.Cells.Keys.Where(at => at != (0, 0, 0) && !theirs.Contains(at))
    );
    return new Tables(
      layout,
      fillers.Count > 0 ? fillers : null,
      boxes.GetValueOrDefault((0, 0, 0)),
      layout.ToControls()
    ) {
      RefitRows =
        added.Count > 0 ? new JsonObject(Rows(added.Select(a => a.At))) : null,
      RefitOwners = [.. added.Select(a => a.Owners)],
      PrincipalFaces = layout.Cells.GetValueOrDefault((0, 0, 0))?.AttachFaces,
    };
  }

  // The cells not emptied whose every box starts at a stage of a refit, with the refits whose stages those are.
  private static List<((int X, int Y, int Z) At, string[] Owners)> Added(
    LayoutAsset layout,
    IReadOnlyDictionary<(int X, int Y, int Z), CellBoxes> boxes,
    JArray? refits
  ) {
    var added = new List<((int X, int Y, int Z) At, string[] Owners)>();
    if (refits is not { Count: > 0 })
      return added;
    IReadOnlyList<BlockControl> controls = layout.ToControls();
    foreach ((int X, int Y, int Z) at in layout.Cells.Keys) {
      if (
        at == (0, 0, 0)
        || layout.Cells[at].Emptied
        || boxes.GetValueOrDefault(at) is not { } cell
      )
        continue;
      int[] starts =
      [
        .. cell.Starts(),
        .. (cell.Doors ?? []).Select(d =>
          controls.FirstOrDefault(c => c.Id == d.Control)?.Stage ?? 0
        ),
      ];
      if (starts.Length == 0 || !starts.All(StagePoint.IsRefit))
        continue;
      JToken[] owners =
      [
        .. starts
          .Select(StagePoint.RefitOf)
          .Distinct()
          .Order()
          .Select(i => refits[i]),
      ];
      foreach (JToken a in owners)
        foreach (JToken b in owners)
          if (
            (string?)a["slot"] != (string?)b["slot"]
            && (string?)a["need"] != (string?)b["name"]
            && (string?)b["need"] != (string?)a["name"]
          )
            throw new LayoutException(
              layout.File,
              $"cells {at}",
              $"is taken by '{a["name"]}' and '{b["name"]}', refits of two slots"
            );
      added.Add((at, [.. owners.Select(o => (string)o["name"]!)]));
    }
    return added;
  }

  // Every cell a refit names a port of has one, and the refit's own cell opens without being named.
  private static void CheckPorts(
    Dictionary<(int X, int Y, int Z), JObject> rows,
    HashSet<(int X, int Y, int Z)> added,
    JArray? refits,
    string file
  ) {
    foreach (JToken refit in refits ?? [])
      foreach (string key in (string[])[ExRefit.OpensKey, ExRefit.ClosesKey])
        foreach (JToken cell in refit[key] ?? new JArray()) {
          var at = ((int)cell["x"]!, (int)cell["y"]!, (int)cell["z"]!);
          string? wrong =
            rows.GetValueOrDefault(at) is not { } row
            || (row["portFace"] == null && row["behaviors"] == null)
              ? "has no port in the definition's fillerOffsets"
            : key == ExRefit.OpensKey && added.Contains(at)
              ? "is a cell a refit adds, whose port opens unnamed"
            : null;
          if (wrong != null)
            throw new LayoutException(
              file,
              $"refit '{refit["name"]}' {key}",
              $"cell {at} {wrong}"
            );
        }
  }

  private static List<string> RefitStageNames(JArray? refits, string file) {
    var names = new List<string>();
    foreach (JToken refit in refits ?? [])
      foreach (
        string name in StageNames(
          refit["stages"] as JArray,
          file,
          $"refit '{refit["name"]}'"
        )
      )
        names.Add($"{refit["name"]}/{name}");
    return names;
  }

  private static JObject Merged(
    (int X, int Y, int Z) at,
    CellBoxes? boxes,
    string? faces,
    JObject? row
  ) {
    var merged = new JObject {
      ["x"] = at.X,
      ["y"] = at.Y,
      ["z"] = at.Z,
    };
    boxes?.WriteTo(merged);
    if (faces != null)
      merged["attachFaces"] = faces;
    foreach (JProperty property in row?.Properties() ?? [])
      merged[property.Name] ??= property.Value.DeepClone();
    return merged;
  }

  private static Dictionary<(int X, int Y, int Z), JObject> RowsOf(
    JObject attributes,
    string file
  ) {
    var rows = new Dictionary<(int X, int Y, int Z), JObject>();
    if (attributes["fillerOffsets"] is not { } node)
      return rows;
    if (node is not JArray list)
      throw new LayoutException(
        file,
        "attributes.fillerOffsets",
        "must be an array"
      );
    for (int i = 0; i < list.Count; i++) {
      string field = $"attributes.fillerOffsets[{i}]";
      if (list[i] is not JObject row)
        throw new LayoutException(file, field, "must be an object");
      foreach (JProperty property in row.Properties())
        if (!RowKeys.Contains(property.Name))
          throw new LayoutException(
            file,
            $"{field}.{property.Name}",
            "stands beside attributes.layout, which holds a cell's boxes"
          );
      var json = new JsonObject(row);
      (int X, int Y, int Z) at = (
        json["x"].AsInt(),
        json["y"].AsInt(),
        json["z"].AsInt()
      );
      if (at == (0, 0, 0))
        throw new LayoutException(
          file,
          field,
          "is the principal's own cell, which has no filler"
        );
      if (!rows.TryAdd(at, row))
        throw new LayoutException(file, field, $"cell {at} is listed twice");
    }
    return rows;
  }

  private static List<string> StageNames(
    JArray? stages,
    string file,
    string of = Construction
  ) {
    var names = new List<string>();
    for (int i = 0; i < (stages?.Count ?? 0); i++) {
      string field = $"{of}.stages[{i}]";
      foreach (string key in (string[])["addElements", "removeElements"])
        if (stages![i][key] != null)
          throw new LayoutException(
            file,
            $"{field}.{key}",
            "stands beside attributes.layout, which holds a stage's elements"
          );
      if (
        stages![i]["name"] is not JValue { Type: JTokenType.String } named
        || (string?)named is not { Length: > 0 } name
      )
        throw new LayoutException(
          file,
          $"{field}.name",
          "is missing; a layout refers to a stage by its name"
        );
      if (names.Contains(name))
        throw new LayoutException(
          file,
          $"{field}.name",
          $"stage '{name}' is named twice"
        );
      names.Add(name);
    }
    return names;
  }

  #endregion

  #region Shape

  /// <summary>Reads the layout of every block that names one and checks its elements against the block's
  /// shape. A block that fails is logged and stands on its vanilla box.</summary>
  /// <remarks>Run at <c>AssetsFinalize</c> on both sides, where the blocks and the shapes are loaded.</remarks>
  internal static void Check(ICoreAPI api) {
    var shapes = new Dictionary<string, IReadOnlyCollection<string>?>();
    foreach (Block block in api.World.Blocks ?? [])
      if (block != null && Of(block) is { } layout)
        try {
          CheckShape(block, layout, at => PathsOf(api, at, shapes));
          if (
            layout.Moving is { Count: > 0 }
            && ShapeMotion.Of(ShapeOf(block)!, at => Shape.TryGet(api, at))
              is { } motion
          )
            Bind(block, motion);
        } catch (LayoutException failure) {
          Read.AddOrUpdate(block, Failed(failure));
          LayoutTexts.Log(block, failure, api.Logger);
        }
  }

  private static AssetLocation? ShapeOf(Block block) =>
    block
      .Shape?.Base?.Clone()
      .WithPathPrefixOnce("shapes/")
      .WithPathAppendixOnce(".json");

  // The values the moving parts name and the values the block lists are the same set.
  private static void CheckValues(Block block, LayoutAsset layout) {
    IReadOnlyCollection<string> supplied =
      (block as IMotionValues)?.MotionValues ?? [];
    foreach (LayoutMovingPart part in layout.Moving ?? [])
      if (part.Value != null && !supplied.Contains(part.Value))
        throw new LayoutException(
          layout.File,
          $"moving.{part.Name}.value",
          $"the block supplies no value '{part.Value}'"
        );
    foreach (string value in supplied)
      if (!(layout.Moving ?? []).Any(part => part.Value == value))
        throw new LayoutException(
          layout.File,
          "moving",
          $"the block supplies value '{value}', which no part uses"
        );
  }

  /// <summary>Checks the values the moving parts name against the block's, the elements a layout draws and its controls
  /// and moving parts name against the block's shape, and the elements the block's
  /// <c>selectiveElements</c> keep, when it has any, against the first stage.</summary>
  /// <param name="paths">The element paths of a shape file, or null when it cannot be read.</param>
  /// <exception cref="LayoutException">An element is missing, or the two differ.</exception>
  internal static void CheckShape(
    Block block,
    LayoutAsset layout,
    System.Func<AssetLocation, IReadOnlyCollection<string>?> paths
  ) {
    CheckValues(block, layout);
    bool moves = layout.Moving is { Count: > 0 };
    if (
      layout.Stages.Count == 0
      && !moves
      && layout.Controls.All(c => c.Elements == null)
    )
      return;
    AssetLocation? at = ShapeOf(block);
    LayoutLoader.CheckElements(
      layout,
      (at == null ? null : paths(at))
        ?? throw new LayoutException(
          layout.File,
          layout.Stages.Count > 0 ? "stages"
            : moves ? "moving"
            : "controls",
          $"the block's shape '{at}' cannot be read"
        )
    );
    if (layout.Stages.Count == 0)
      return;
    string[] first =
    [
      .. layout
        .Stages.First(s => s.Name == layout.StageOrder[0])
        .Elements.Select(e => e + "/*"),
    ];
    if (
      block.Shape!.SelectiveElements is { } unbuilt
      && !first.ToHashSet().SetEquals(unbuilt)
    )
      throw new LayoutException(
        layout.File,
        "stages",
        $"stage '{layout.StageOrder[0]}' draws {string.Join(", ", first)}, "
          + $"the definition's selectiveElements {string.Join(", ", unbuilt)}"
      );
  }

  private static IReadOnlyCollection<string>? PathsOf(
    ICoreAPI api,
    AssetLocation at,
    Dictionary<string, IReadOnlyCollection<string>?> read
  ) {
    if (read.TryGetValue(at.ToString(), out var known))
      return known;
    return read[at.ToString()] = Shape.TryGet(api, at) is { } shape
      ? PathsOf(shape)
      : null;
  }

  /// <summary>The path of every element of <paramref name="shape"/> from its root, such as
  /// <c>Root/Base</c>.</summary>
  internal static IReadOnlyCollection<string> PathsOf(Shape shape) {
    var paths = new HashSet<string>();
    void Walk(ShapeElement[]? elements, string prefix) {
      foreach (ShapeElement element in elements ?? []) {
        paths.Add(prefix + element.Name);
        Walk(element.Children, $"{prefix}{element.Name}/");
      }
    }
    Walk(shape.Elements, "");
    return paths;
  }

  #endregion
}
