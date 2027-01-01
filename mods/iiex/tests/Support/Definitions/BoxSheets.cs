using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Blower;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.StrokeCounter;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;

namespace IronIndustryExpanded.Tests;

/// <summary>The box sheet of a megablock: per stage and open door, each cell's composed boxes and then each moving
/// part's at rest, cut to the cell (cell units, north frame, 5 decimals; a control above the stage Hidden, an open
/// door's leaf Open). One sheet per golden with filler cells and per variant key of a golden set by type;
/// <c>frame</c> is <see cref="FrameOf"/>, <c>refits</c> the <see cref="Refits"/> when any.</summary>
public static class BoxSheets {
  /// <summary>One sheet: the code, the def, the row of <c>megablock-boxes.json</c>, the variant key of a golden that
  /// sets its attributes and construction by type, and the shape patterns of each stage.</summary>
  public sealed record Row(
    string Code,
    Func<ExBlockDef> Def,
    string Machine,
    string? Variant,
    int FinishedStage,
    Func<int, string[]> Drawn,
    Func<int, string[]> Constructed
  );

  /// <summary>The element patterns of a block whose entity draws other than its construction's elements, by golden
  /// file name: what the entity shows of the structure at each built stage, its contents left out; null for a stage that
  /// draws the construction's own.</summary>
  public static IReadOnlyDictionary<
    string,
    Func<int, string[]?>
  > Overrides { get; } =
    new Dictionary<string, Func<int, string[]?>> {
      ["cupolahearth"] = s =>
        CupolaHearthLayout.DrawnElements(
          s,
          HearthPartStages.Cast,
          HearthPartStages.Cast,
          true,
          0,
          0
        ),
      ["coldblasthearth"] = s =>
        ColdBlastHearthLayout.DrawnElements(
          s,
          HearthPartStages.Cast,
          HearthPartStages.Cast,
          0,
          true,
          true
        ),
      ["puddlinghearth"] = s =>
        PuddlingHearthLayout.ElementsFor(
          new bool[PuddlingHearthLayout.Rows * PuddlingHearthLayout.PigsPerRow],
          new int[PuddlingHearthLayout.Rows * PuddlingHearthLayout.PigsPerRow],
          false,
          bed: s == PuddlingHearthLayout.StageElements.Length - 1
            ? null
            : PuddlingHearthLayout.StageElements.Take(s + 1).SelectMany(e => e),
          stage: s
        ),
      ["rollingmill"] = s =>
        s
        == DefinitionStages
          .Of(BlockRollingMill.Definitions("iiex").Single())
          .Count - 1
          ? RollingMillLayout.ElementsFor(null)
          : null,
    };

  /// <summary>One thing a refit slot can hold: its name and the element patterns the machine draws while it is
  /// fitted.</summary>
  public sealed record RefitChoice(string Name, string[] Elements);

  /// <summary>A place on a built machine the player fits a part into, and every part it takes.</summary>
  public sealed record RefitSlot(string Slot, RefitChoice[] Choices);

  /// <summary>The refit slots of each sheet by its code, read from the lists the block entities draw them by: the
  /// rolling mill's roll set by family, the twin-tub blower's stroke counter, the
  /// fastener benches' dies. A sheet with none is absent.</summary>
  public static IReadOnlyDictionary<string, RefitSlot[]> Refits { get; } =
    new Dictionary<string, RefitSlot[]> {
      ["rollingmill"] =
      [
        new(
          "rolls",
          [
            .. ShippedRollSets
              .Types.Select(t => ShippedRollSets.Specs[t].Family)
              .Distinct()
              .Select(f => new RefitChoice(
                f,
                RollingMillLayout.SetElementsFor(f, false)
              )),
          ]
        ),
      ],
      ["twintubblower"] = CounterRefit(),
      ["twintubblowermirror"] = CounterRefit(),
      [BlockFastenerBench.NailCutter] = Dies(BlockFastenerBench.NailCutter),
      [BlockFastenerBench.BoltCutter] = Dies(BlockFastenerBench.BoltCutter),
      [BlockFastenerBench.Riveter] = Dies(BlockFastenerBench.Riveter),
    };

  private static RefitSlot[] CounterRefit() =>
    [
      new(
        "counter",
        [
          new(
            StrokeCounterItemDefinitions.Code,
            [.. BlockTwinTubMPBlower.CounterHidden.Select(Subtree)]
          ),
        ]
      ),
    ];

  // The bench's tools with a drawing, a metal variant of the thread die named as the die.
  private static RefitSlot[] Dies(string machine) =>
    [
      new(
        "die",
        [
          .. BenchJobs
            .DieCodes(machine)
            .Select(code => code[(code.IndexOf(':') + 1)..])
            .Select(path =>
              path.StartsWith(BenchDieItemDefinitions.ThreadDieCode)
                ? BenchDieItemDefinitions.ThreadDieCode
                : path
            )
            .Distinct()
            .Select(path => new RefitChoice(
              path,
              BlockFastenerBench.GroupsOf(new("iiex", path))
            ))
            .Where(c => c.Elements.Length > 0),
        ]
      ),
    ];

  /// <summary>The goldens with filler cells, no construction and no controls that are sheeted all the same, by golden
  /// file name: one stage drawing the shape's selectiveElements.</summary>
  private static readonly HashSet<string> Uncontrolled = ["sloperunner"];

  /// <summary>The sheets in golden file order.</summary>
  public static IReadOnlyList<Row> Rows { get; } =
    Premise.NotEmpty(Build(), "box sheet rows");

  private static string Subtree(string element) =>
    element.EndsWith("/*", StringComparison.Ordinal) ? element : element + "/*";

  private static IReadOnlyList<Row> Build() {
    var rows = new List<Row>();
    IEnumerable<ExBlockDef> defs = DefinitionGoldens
      .Collect("iiex", typeof(IronIndustryExpandedModSystem).Assembly)
      .OfType<ExBlockDef>()
      .OrderBy(d => DefinitionGoldens.RelativePath(d), StringComparer.Ordinal);
    foreach (ExBlockDef def in defs) {
      JObject json = DefinitionLayouts.Resolved(def);
      string name = Path.GetFileNameWithoutExtension(
        DefinitionGoldens.RelativePath(def)
      );
      foreach ((string? variant, JObject attributes) in Attributes(json)) {
        if (attributes["fillerOffsets"] is not JArray { Count: > 0 })
          continue;
        JArray? stages = Stages(json, variant);
        string[] shown =
        [
          .. (json["shape"]?["selectiveElements"] ?? new JArray()).Select(e =>
            (string)e!
          ),
        ];
        if (
          stages == null
          && !Uncontrolled.Contains(name)
          && (attributes["controls"] ?? json["attributes"]?["controls"])
            is not JArray { Count: > 0 }
        )
          continue;
        ExBlockDef captured = def;
        Func<int, string[]> constructed = s =>
          stages == null ? shown : Cumulative(stages, s);
        Func<int, string[]> drawn = s =>
          (
            Overrides.TryGetValue(MirrorTwins.Of(name), out var over)
              ? over(s)
              : null
          ) ?? constructed(s);
        rows.Add(
          new(
            name + (variant == null ? "" : "-" + VariantName(variant)),
            () => captured,
            MegablockBoxGuards.MachineOf(def),
            variant,
            (stages?.Count ?? 1) - 1,
            drawn,
            constructed
          )
        );
      }
    }
    return rows;
  }

  private static string VariantName(string key) => key.Trim('*', '-');

  private static IEnumerable<(string? Variant, JObject Attributes)> Attributes(
    JObject json
  ) =>
    json["attributesByType"] is JObject byType
      ? byType.Properties().Select(p => ((string?)p.Name, (JObject)p.Value))
      : [(null, (JObject)(json["attributes"] ?? new JObject()))];

  private static JArray? Stages(JObject json, string? variant) {
    JToken? behaviors =
      variant == null
        ? json["entityBehaviors"]
        : json["entityBehaviorsByType"]?[variant];
    return behaviors
        ?.FirstOrDefault(b => (string?)b["name"] == "ExRightClickConstructable")
        ?["properties"]?["stages"] as JArray;
  }

  /// <summary>The patterns the construction's own stages draw once <paramref name="stage"/> is built, as
  /// <c>getShapeElements</c> cumulates them: each stage's added elements, less its removed ones.</summary>
  /// <param name="stages">The <c>stages</c> of the golden's <c>ExRightClickConstructable</c>.</param>
  /// <param name="stage">The last stage built.</param>
  public static string[] Cumulative(JArray stages, int stage) {
    var drawn = new List<string>();
    for (int i = 0; i <= stage; i++) {
      foreach (JToken e in stages[i]["addElements"] ?? new JArray())
        if (!drawn.Contains(Subtree((string)e!)))
          drawn.Add(Subtree((string)e!));
      foreach (JToken e in stages[i]["removeElements"] ?? new JArray())
        drawn.Remove(Subtree((string)e!));
    }
    return [.. drawn];
  }

  /// <summary>The attributes of the variant <paramref name="row"/> sheets.</summary>
  public static JObject AttributesOf(Row row) {
    JObject json = DefinitionLayouts.Resolved(row.Def());
    return Attributes(json).Single(a => a.Variant == row.Variant).Attributes;
  }

  /// <summary>The door each door leaf of the variant <paramref name="row"/> sheets stands within, by door id.</summary>
  public static IReadOnlyDictionary<string, string> WithinOf(Row row) {
    JObject attributes = AttributesOf(row);
    return attributes["fillerOffsets"]!
      .Concat(attributes["principalCell"] is { } principal ? [principal] : [])
      .SelectMany(cell => cell["doors"] ?? new JArray())
      .Where(d => d["within"] != null)
      .GroupBy(d => (string)d["control"]!)
      .ToDictionary(g => g.Key, g => (string)g.First()["within"]!);
  }

  /// <summary>A copy of <paramref name="attributes"/> whose cells carry, in <c>controls</c>, each moving part's
  /// selection boxes at rest under the part's control, cut to the cell; a part with no control adds none, nor does
  /// a box that reaches no listed cell.</summary>
  /// <param name="attributes">A block's attributes with <c>principalCell</c>, <c>fillerOffsets</c> and
  /// <c>moving</c>, the moving boxes in voxels from the principal's min corner; not changed.</param>
  public static JObject WithMoving(JObject attributes) {
    var with = (JObject)attributes.DeepClone();
    var cells = new List<(int[] At, JObject Cell)>();
    if (with["principalCell"] is JObject principal)
      cells.Add(([0, 0, 0], principal));
    foreach (JObject offset in with["fillerOffsets"] ?? new JArray())
      cells.Add(
        ([(int)offset["x"]!, (int)offset["y"]!, (int)offset["z"]!], offset)
      );
    foreach ((int[] at, JObject cell) in cells)
      foreach ((string? control, Cuboidf box) in Moving(with, "selection", at)) {
        if (control == null)
          continue;
        if (cell["controls"] is not JArray boxes)
          cell["controls"] = boxes = new JArray();
        boxes.Add(
          new JObject {
            ["id"] = control,
            ["box"] = new JObject {
              ["x1"] = box.X1,
              ["y1"] = box.Y1,
              ["z1"] = box.Z1,
              ["x2"] = box.X2,
              ["y2"] = box.Y2,
              ["z2"] = box.Z2,
            },
          }
        );
      }
    return with;
  }

  // The moving parts' boxes of one kind that reach the cell at, in that cell's units.
  private static IEnumerable<(string? Control, Cuboidf Box)> Moving(
    JObject attributes,
    string kind,
    int[] at
  ) {
    foreach (
      JProperty part in (attributes["moving"] as JObject)?.Properties() ?? []
    )
      foreach (JToken box in part.Value["boxes"]?[kind] ?? new JArray()) {
        float[] c =
        [
          .. Enumerable
          .Range(0, 6)
          .Select(i => Math.Clamp((float)box[i]! / 16f - at[i % 3], 0f, 1f)),
      ];
        if (c[3] > c[0] && c[4] > c[1] && c[5] > c[2])
          yield return (
            (string?)part.Value["control"],
            new Cuboidf(c[0], c[1], c[2], c[3], c[4], c[5])
          );
      }
  }

  /// <summary>The ids of the controls and door leaves the variant <paramref name="row"/> sheets gives a box in a cell,
  /// a moving part's control among them.</summary>
  public static IReadOnlySet<string> BoxedIds(Row row) {
    JObject attributes = WithMoving(AttributesOf(row));
    return attributes["fillerOffsets"]!
      .Concat(attributes["principalCell"] is { } principal ? [principal] : [])
      .SelectMany(cell =>
        (cell["controls"] ?? new JArray())
          .Select(c => (string)c["id"]!)
          .Concat(
            (cell["doors"] ?? new JArray()).Select(d => (string)d["control"]!)
          )
      )
      .ToHashSet();
  }

  /// <summary>The ids of <see cref="BoxedIds"/> that no cell of <paramref name="row"/> gives a box while shut: doors
  /// with open boxes alone.</summary>
  public static IReadOnlySet<string> OpenOnlyOf(Row row) {
    JObject attributes = WithMoving(AttributesOf(row));
    IEnumerable<string> shut = attributes["fillerOffsets"]!
      .Concat(attributes["principalCell"] is { } principal ? [principal] : [])
      .SelectMany(cell =>
        (cell["controls"] ?? new JArray())
          .Select(c => (string)c["id"]!)
          .Concat(
            (cell["doors"] ?? new JArray())
              .Where(d => d["shut"] is JArray { Count: > 0 })
              .Select(d => (string)d["control"]!)
          )
      );
    return BoxedIds(row).Except(shut).ToHashSet();
  }

  /// <summary>The checkout-relative path of the file that holds <paramref name="def"/>'s expanded JSON.</summary>
  private static string GoldenPath(ExBlockDef def) =>
    "mods/iiex/assets/" + DefinitionGoldens.RelativePath(def);

  /// <summary>The controls of the variant <paramref name="row"/> sheets: its own, else the golden's.</summary>
  public static JArray ControlsOf(Row row) =>
    (JArray?)AttributesOf(row)["controls"]
    ?? (JArray?)DefinitionLayouts.Resolved(row.Def())["attributes"]?["controls"]
    ?? [];

  /// <summary>Every iiex filler host's <see cref="IFillerHost.StructureAngle"/> in 0..359 by full block code, as
  /// a loaded world gives it.</summary>
  public static IReadOnlyDictionary<string, int> Angles => LoadedAngles.Value;

  private static readonly Lazy<IReadOnlyDictionary<string, int>> LoadedAngles =
    new(StandAngles);

  private static IReadOnlyDictionary<string, int> StandAngles() {
    ExBlockDef[] defs =
    [
      .. DefinitionGoldens
        .Collect("iiex", typeof(IronIndustryExpandedModSystem).Assembly)
        .OfType<ExBlockDef>(),
    ];
    using TestWorld world = BlockLaws.Stand(
      defs,
      [
        typeof(BlockStructureFiller).Assembly,
        typeof(IndustryModule).Assembly,
        typeof(IronIndustryExpandedModSystem).Assembly,
      ],
      w => {
        IndustryModule.RegisterNetworkTypes(w.Networks);
        SeamLumpItems.Register(w);
      }
    );
    var angles = new Dictionary<string, int>();
    foreach (ExBlockDef def in defs)
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        if (
          world.World.GetBlock(
            new Vintagestory.API.Common.AssetLocation(variant.Code)
          )
          is IFillerHost host
        )
          angles[variant.Code] = ((host.StructureAngle % 360) + 360) % 360;
    return angles;
  }

  /// <summary>The codes of the variants <paramref name="row"/> sheets, in the order the definition expands
  /// them.</summary>
  public static IEnumerable<string> CodesOf(Row row) =>
    DefinitionCodes
      .Expand(row.Def())
      .Select(v => v.Code)
      .Where(code =>
        row.Variant == null
        || WildcardUtil.Match(
          row.Variant,
          new Vintagestory.API.Common.AssetLocation(code).Path
        )
      );

  /// <summary>The first variant of <paramref name="row"/> whose structure angle is 0: its mesh stands in the frame
  /// of the sheet's boxes.</summary>
  /// <returns>Null when no variant of the row stands at 0.</returns>
  public static string? FrameOf(Row row) =>
    CodesOf(row)
      .FirstOrDefault(code => Angles.GetValueOrDefault(code, -1) == 0);

  /// <summary>The checked-in sheet of <paramref name="code"/>.</summary>
  public static string FilePath(string code) =>
    Path.Combine(
      RepoPaths.Mod("iiex"),
      "tests",
      "Data",
      "boxsheets",
      code + ".json"
    );

  /// <summary>The reason the row of <paramref name="machine"/> in <c>megablock-boxes.json</c> is pending.</summary>
  /// <returns>Null when the row is not pending.</returns>
  /// <exception cref="InvalidOperationException">The file has no row for the machine.</exception>
  public static string? PendingOf(string machine) =>
    (string?)RowOf(machine)["pending"];

  private static JToken RowOf(string machine) =>
    JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Mod("iiex"),
          "tests",
          "Rules",
          "Lists",
          "megablock-boxes.json"
        )
      )
    )["rows"]!.Single(r => (string)r["machine"]! == MirrorTwins.Of(machine));

  /// <summary>The text of the sheet of <paramref name="row"/>: one stage, one cell, one pattern list a line.</summary>
  public static string Text(Row row) {
    ExBlockDef def = row.Def();
    JObject attributes = AttributesOf(row);
    var controls = ControlsOf(row)
      .Select(c =>
        (
          Id: (string)c["id"]!,
          Kind: (string)c["kind"]!,
          Stage: (int?)c["stage"] ?? 0
        )
      )
      .ToList();
    bool keepEmpty = controls.Any(c => c.Kind == "part");
    string[] doors =
    [
      .. controls.Where(c => c.Kind == "door").Select(c => c.Id),
    ];

    var cells = new List<(int[] At, CellBoxes Boxes)>();
    if (
      attributes["principalCell"] is JObject principal
      && ReadCell(principal) is { } principalBoxes
    )
      cells.Add(([0, 0, 0], principalBoxes));
    foreach (JObject offset in (JArray)attributes["fillerOffsets"]!)
      if (ReadCell(offset) is { } boxes)
        cells.Add(
          ([(int)offset["x"]!, (int)offset["y"]!, (int)offset["z"]!], boxes)
        );

    var text = new StringBuilder();
    text.Append("{\"code\": ").Append(Json(row.Code));
    text.Append(", \"golden\": ").Append(Json(GoldenPath(def)));
    text.Append(", \"finishedStage\": ").Append(row.FinishedStage);
    text.Append(", \"frame\": ").Append(Json(FrameOf(row)));
    text.Append(", \"type\": ").Append(Json(row.Variant));
    text.Append(", \"readOnly\": ").Append(Json(PendingOf(row.Machine)));
    if (Refits.TryGetValue(row.Code, out RefitSlot[]? refits))
      text.Append(",\n\"refits\": [\n")
        .Append(
          string.Join(
            ",\n",
            refits.Select(r =>
              " "
              + new JObject {
                ["slot"] = r.Slot,
                ["choices"] = new JArray(
                  r.Choices.Select(c => new JObject {
                    ["name"] = c.Name,
                    ["elements"] = new JArray(c.Elements),
                  })
                ),
              }.ToString(Newtonsoft.Json.Formatting.None)
            )
          )
        )
        .Append("\n]");
    text.Append(",\n\"drawn\": [\n");
    text.Append(
      string.Join(
        ",\n",
        Enumerable
          .Range(0, row.FinishedStage + 1)
          .Select(s => " " + Json(row.Drawn(s)))
      )
    );
    text.Append("\n],\n\"samples\": [\n");
    var samples = new List<string>();
    for (int stage = 0; stage <= row.FinishedStage; stage++) {
      var opens = new List<string[]> { Array.Empty<string>() };
      opens.AddRange(
        doors
          .Where(d => controls.Single(c => c.Id == d).Stage <= stage)
          .Select(d => new[] { d })
      );
      foreach (string[] open in opens) {
        var lines = new List<string>();
        foreach ((int[] at, CellBoxes boxes) in cells) {
          ControlState State(string id) {
            if (controls.Any(c => c.Id == id && c.Stage > stage))
              return ControlState.Hidden;
            return open.Contains(id) ? ControlState.Open : ControlState.Shown;
          }
          (Cuboidf[] collision, Cuboidf[] selection) = ControlBoxes.Compose(
            boxes.At(stage),
            State,
            keepEmpty
          );
          bool Stands((string? Control, Cuboidf Box) part) =>
            part.Control is not { } id || State(id) != ControlState.Hidden;
          IEnumerable<Cuboidf> solid = collision.Concat(
            Moving(attributes, "collision", at).Where(Stands).Select(p => p.Box)
          );
          IEnumerable<(string? Id, Cuboidf Box)> picked = selection
            .Select(b => (IdOf(boxes, State, b), b))
            .Concat(Moving(attributes, "selection", at).Where(Stands));
          lines.Add(
            "  "
              + new JObject {
                ["at"] = new JArray(at),
                ["collision"] = new JArray(solid.Select(Corners)),
                ["selection"] = new JArray(
                  picked.Select(p => new JObject {
                    ["box"] = Corners(p.Box),
                    ["id"] = p.Id,
                  })
                ),
              }.ToString(Newtonsoft.Json.Formatting.None)
          );
        }
        samples.Add(
          $" {{\"stage\": {stage}, \"open\": {Json(open)}, \"cells\": [\n"
            + string.Join(",\n", lines)
            + "\n ]}"
        );
      }
    }
    text.Append(string.Join(",\n", samples));
    text.Append("\n]}\n");
    return text.ToString();
  }

  /// <summary>Writes the sheet of <paramref name="row"/> under <c>tests/Data/boxsheets</c>.</summary>
  public static void Write(Row row) {
    Directory.CreateDirectory(Path.GetDirectoryName(FilePath(row.Code))!);
    File.WriteAllText(FilePath(row.Code), Text(row));
  }

  private static CellBoxes? ReadCell(JObject cell) =>
    CellBoxes.Read(new JsonObject(cell));

  private static string Json(object? value) =>
    Newtonsoft.Json.JsonConvert.SerializeObject(
      value,
      Newtonsoft.Json.Formatting.None
    );

  private static JArray Corners(Cuboidf b) =>
    new(
      new[] { b.X1, b.Y1, b.Z1, b.X2, b.Y2, b.Z2 }.Select(v =>
        Math.Round((double)v, 5) + 0.0
      )
    );

  private static string? IdOf(
    CellBoxes boxes,
    Func<string, ControlState> state,
    Cuboidf box
  ) {
    foreach (DoorLeaf door in boxes.Doors ?? [])
      if (
        (state(door.Control) == ControlState.Open ? door.Open : door.Shut).Any(
          l => Near(l, box)
        )
      )
        return door.Control;
    foreach (ControlBox control in boxes.Controls ?? [])
      if (Near(control.Box, box))
        return control.Id;
    return null;
  }

  private static bool Near(Cuboidf a, Cuboidf b) =>
    Math.Abs(a.X1 - b.X1) <= 1e-4f
    && Math.Abs(a.Y1 - b.Y1) <= 1e-4f
    && Math.Abs(a.Z1 - b.Z1) <= 1e-4f
    && Math.Abs(a.X2 - b.X2) <= 1e-4f
    && Math.Abs(a.Y2 - b.Y2) <= 1e-4f
    && Math.Abs(a.Z2 - b.Z2) <= 1e-4f;
}
