using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Energy.Shafts.Takeoff;
using IronIndustryExpanded.Networks.Energy.Wheels.BreastWheel;
using IronIndustryExpanded.Networks.Energy.Wheels.Flywheels;
using IronIndustryExpanded.Networks.Molten.Canals;
using IronIndustryExpanded.Networks.Molten.Ladles;
using IronIndustryExpanded.Structures.Casting.Beds;
using IronIndustryExpanded.Structures.Crafting.DesignTable;
using IronIndustryExpanded.Structures.Crafting.Ledger;
using IronIndustryExpanded.Structures.Crafting.OfficeTable;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Blower;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using IronIndustryExpanded.Structures.Machines.DrillingPress;
using IronIndustryExpanded.Structures.Machines.FastenerBenches;
using IronIndustryExpanded.Structures.Machines.Lathe;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using IronIndustryExpanded.Structures.Machines.Shaper;
using IronIndustryExpanded.Structures.Machines.Shear;
using IronIndustryExpanded.Structures.Steam.Boilers;
using IronIndustryExpanded.Structures.Steam.Engines;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Each iiex megablock's boxes held to one rule: a moving part that is clicked
/// keeps one control, a part that gives a reading keeps an instrument, a part that is neither has no box, no cell
/// carries a selection box with no id, and no control's box covers another control's face in any state of the
/// block's door leaves. The rows are in <c>megablock-boxes.json</c>.</summary>
public partial class MegablockBoxGuards {
  private sealed record Part(
    string Name,
    string Role,
    string? Control,
    int Boxes
  );

  private sealed record Cover(string A, string B, string Reason);

  private sealed record Row(
    string Machine,
    string? Copy,
    int Turn,
    int[] Anchor,
    string? Pending,
    IReadOnlyList<Part> Parts,
    IReadOnlyList<Cover> Covers,
    int CellBox = 0
  );

  private const float Tolerance = 1e-4f;

  private static readonly Dictionary<string, Func<ExBlockDef>> Defs = new() {
    ["BlockBellyHelve:bellyhelve"] = () =>
      BlockBellyHelve.Definitions("iiex").Single(),
    ["BlockCupolaHearth:cupolahearth"] = () =>
      BlockCupolaHearth.Definitions("iiex").Single(),
    ["BlockCupolaTop:cupolatop"] = () =>
      BlockCupolaTop.Definitions("iiex").Single(),
    ["BlockColdBlastHearth:coldblasthearth"] = () =>
      BlockColdBlastHearth.Definitions("iiex").Single(),
    ["BlockColdBlastTop:coldblasttop"] = () =>
      BlockColdBlastTop.Definitions("iiex").Single(),
    ["BlockLadle"] = () => BlockLadle.Definitions("iiex").Single(),
    ["BlockLadleSupport"] = () =>
      BlockLadleSupport.Definitions("iiex").Single(),
    ["BlockMoltenCanalSlopeRunner:slope"] = () =>
      BlockMoltenCanalSlopeRunner.Definitions("iiex").Single(),
    ["BlockHollowFire:hollowfire"] = () =>
      BlockHollowFire.Definitions("iiex").Single(),
    ["BlockPuddlingFirebox:puddlingfirebox"] = () =>
      BlockPuddlingFirebox.Definitions("iiex").Single(),
    ["BlockPuddlingHearth:puddlinghearth"] = () =>
      BlockPuddlingHearth.Definitions("iiex").Single(),
    ["BlockPuddlingTop:puddlingtop"] = () =>
      BlockPuddlingTop.Definitions("iiex").Single(),
    ["BlockPuddlingRoof:puddlingroof"] = () =>
      BlockPuddlingRoof.Definitions("iiex").Single(),
    ["BlockPuddlingHearth:puddlinghearthmirror"] = () => Mirror(0),
    ["BlockPuddlingFirebox:puddlingfireboxmirror"] = () => Mirror(1),
    ["BlockPuddlingRoof:puddlingroofmirror"] = () => Mirror(2),
    ["BlockTwinTubMPBlower:twintubblower"] = () =>
      BlockTwinTubMPBlower.Definitions("iiex").First(),
    ["BlockTwinTubMPBlower:twintubblowermirror"] = () =>
      BlockTwinTubMPBlower.Definitions("iiex").Last(),
    ["BlockDrillingPress:drillingpress"] = () =>
      BlockDrillingPress.Definitions("iiex").Single(),
    ["BlockFastenerBench:nailcutter"] = () =>
      Bench(BlockFastenerBench.NailCutter),
    ["BlockFastenerBench:nailcuttermirror"] = () => Bench("nailcuttermirror"),
    ["BlockFastenerBench:boltcutter"] = () =>
      Bench(BlockFastenerBench.BoltCutter),
    ["BlockFastenerBench:riveter"] = () => Bench(BlockFastenerBench.Riveter),
    ["BlockLathe:lathe"] = () => BlockLathe.Definitions("iiex").First(),
    ["BlockLathe:lathemirror"] = () => BlockLathe.Definitions("iiex").Last(),
    ["BlockRollingMill:rollingmill"] = () =>
      BlockRollingMill.Definitions("iiex").Single(),
    ["BlockShaper:shaper"] = () => IiexFileDefs.Block("forming/shaper"),
    ["BlockShaper:shapermirror"] = () =>
      IiexFileDefs.Block("forming/shapermirror"),
    ["BlockShear:shear"] = () => BlockShear.Definitions("iiex").First(),
    ["BlockShear:shearmirror"] = () => BlockShear.Definitions("iiex").Last(),
    ["BlockEngineWatt"] = () => BlockEngineWatt.Definitions("iiex").Single(),
    ["BlockWorkbench"] = () => BlockWorkbench.Definitions("iiex").Single(),
    ["BlockDesignTable"] = () => BlockDesignTable.Definitions("iiex").Single(),
    ["BlockLedger"] = () => BlockLedger.Definitions("iiex").Single(),
    ["BlockOfficeTable"] = () => BlockOfficeTable.Definitions("iiex").Single(),
    ["BlockSandCastingBed"] = () =>
      BlockSandCastingBed.Definitions("iiex").Single(),
    ["BlockSandCastingLongFlask"] = () =>
      BlockSandCastingLongFlask.Definitions("iiex").Single(),
    ["BlockBoilerCornish"] = () =>
      BlockBoilerCornish.Definitions("iiex").Single(),
    ["BlockBreastWheel:breastwheel/normal"] = () =>
      BlockBreastWheel.Definitions("iiex").First(),
    ["BlockBreastWheel:breastwheel/large"] = () =>
      BlockBreastWheel.Definitions("iiex").ElementAt(1),
    ["BlockBreastWheel:breastwheelmirror/normal"] = () =>
      BlockBreastWheel.Definitions("iiex").ElementAt(2),
    ["BlockBreastWheel:breastwheelmirror/large"] = () =>
      BlockBreastWheel.Definitions("iiex").ElementAt(3),
    ["BlockFlywheel:flywheel/normal"] = () =>
      BlockFlywheel.Definitions("iiex").Single(),
    ["BlockFlywheelLarge:flywheel/large"] = () =>
      BlockFlywheelLarge.Definitions("iiex").Single(),
    ["BlockTakeoff:takeoff"] = () => BlockTakeoff.Definitions("iiex").Single(),
  };

  private static ExBlockDef Mirror(int part) =>
    PuddlingMirrorDefinitions.Definitions("iiex").ElementAt(part);

  private static ExBlockDef Bench(string type) =>
    BlockFastenerBench
      .Definitions("iiex")
      .Single(d =>
        d.VariantGroups.Single(g => g.Name == "type").States[0] == type
      );

  private static IReadOnlyList<Row> Listed =>
    [
      .. JObject.Parse(
        File.ReadAllText(
          Path.Combine(
            RepoPaths.Mod("iiex"),
            "tests",
            "Rules",
            "Lists",
            "megablock-boxes.json"
          )
        )
      )["rows"]!.Select(r => new Row(
        (string)r["machine"]!,
        (string?)r["copy"],
        (int?)r["turn"] ?? 0,
        [.. (r["anchor"] ?? new JArray(0, 0, 0)).Select(a => (int)a)],
        (string?)r["pending"],
        [
          .. (r["parts"] ?? new JArray()).Select(p => new Part(
            (string)p["name"]!,
            (string)p["role"]!,
            (string?)p["control"],
            (int)p["boxes"]!
          )),
        ],
        [
          .. (r["covers"] ?? new JArray()).Select(c => new Cover(
            (string)c[0]!,
            (string)c[1]!,
            (string)c[2]!
          )),
        ],
        (int?)r["cellBox"] ?? 0
      )),
    ];

  /// <summary>The listed rows, then the row of each mirrored puddling part: its twin's with the mirrored shape.</summary>
  private static IReadOnlyList<Row> Rows =>
    [
      .. Listed,
      .. Listed
        .Where(r => MirrorTwins.MirrorOf(r.Machine) != r.Machine)
        .Select(r =>
          r with
          {
            Machine = MirrorTwins.MirrorOf(r.Machine),
            Copy = MirrorTwins.MirrorOf(r.Copy!),
          }
        ),
    ];

  private static IEnumerable<string> Machines() {
    var defs = DefinitionGoldens.Collect(
      "iiex",
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    return defs.OfType<ExBlockDef>()
      .Where(d =>
        Variants(DefinitionLayouts.Resolved(d)).Any(a => Cells(a).Count > 1)
      )
      .Select(MachineOf)
      .Distinct();
  }

  internal static string MachineOf(ExBlockDef def) {
    string name = ((string)def.ToJson()["class"]!).Split('.')[^1];
    string[] states(string group) =>
      [
        .. def
          .VariantGroups.Where(g => g.Name == group)
          .SelectMany(g => g.States),
      ];
    string type = string.Join(",", states("type"));
    string size = string.Join(",", states("size"));
    return name
      + (type.Length > 0 ? ":" + type : "")
      + (size.Length > 0 ? "/" + size : "");
  }

  private static IEnumerable<JObject> Variants(JObject def) =>
    new[] { def["attributes"] as JObject }
      .Concat(
        (def["attributesByType"] as JObject)
          ?.Properties()
          .Select(p => p.Value as JObject)
          ?? []
      )
      .OfType<JObject>()
      .Where(a => a["fillerOffsets"] is JArray { Count: > 0 });

  /// <summary>A cell's offset and its JSON, the principal cell first.</summary>
  private static List<(int[] At, JObject Cell)> Cells(JObject attributes) {
    var cells = new List<(int[], JObject)>();
    if (attributes["principalCell"] is JObject principal)
      cells.Add(([0, 0, 0], principal));
    foreach (
      JObject offset in (JArray)(attributes["fillerOffsets"] ?? new JArray())
    )
      cells.Add(
        ([(int)offset["x"]!, (int)offset["y"]!, (int)offset["z"]!], offset)
      );
    return cells;
  }

  private static float[] Corners(JToken box) =>
    new[] { "x1", "y1", "z1", "x2", "y2", "z2" }
      .Select(k => (float)box[k]!)
      .ToArray();

  private static float[] InStructure(int[] at, JToken box) {
    float[] b = Corners(box);
    return [.. b.Select((v, i) => 16f * (at[i % 3] + v))];
  }

  private static Dictionary<string, string> Kinds(
    JObject attributes,
    JObject? def
  ) =>
    (
      (attributes["controls"] as JArray)
      ?? (def?["attributes"]?["controls"] as JArray)
      ?? []
    ).ToDictionary(c => (string)c["id"]!, c => (string)c["kind"]!);

  private static string[] Doors(JObject attributes) =>
    [
      .. Cells(attributes)
        .SelectMany(c => (c.Cell["doors"] as JArray) ?? [])
        .Select(d => (string)d["control"]!)
        .Distinct(),
    ];

  private static float Volume(float[] a, float[] b) {
    float v = 1;
    for (int i = 0; i < 3; i++)
      v *= Math.Max(0, Math.Min(a[i + 3], b[i + 3]) - Math.Max(a[i], b[i]));
    return v;
  }

  /// <summary>Whether the selection boxes of every cell of <paramref name="attributes"/> each carry a control or
  /// part id.</summary>
  /// <param name="attributes">A def's attributes holding <c>principalCell</c> and <c>fillerOffsets</c>.</param>
  /// <returns>One line per cell with a selection box that no control entry of that cell repeats; empty when
  /// every box has an id.</returns>
  /// <param name="idless">How many boxes a cell may carry with no id: 0, or 1 for a machine whose cell is one box.</param>
  /// <param name="cut">How many a cell holding a control box may carry, its one box cut around the control; 0 for
  /// none.</param>
  public static List<string> StrayBoxes(
    JObject attributes,
    int idless = 0,
    int cut = 0
  ) {
    var found = new List<string>();
    foreach ((int[] at, JObject cell) in Cells(attributes)) {
      float[][] ided =
      [
        .. ((cell["controls"] as JArray) ?? []).Select(c => Corners(c["box"]!)),
      ];
      int stray = ((cell["selectionBoxes"] as JArray) ?? [])
        .Select(Corners)
        .Count(b =>
          !ided.Any(i =>
            i.Zip(b).All(p => Math.Abs(p.First - p.Second) <= Tolerance)
          )
        );
      if (stray > (ided.Length > 0 ? Math.Max(idless, cut) : idless))
        found.Add(
          $"cell ({string.Join(", ", at)}) has {stray} selection box(es) with no control or part id"
        );
    }
    return found;
  }

  /// <summary>Whether each part of a machine is one body box a cell: no cell carries two controls of kind
  /// <c>part</c> under the same id, except a cell that also holds a control of another id, whose boxes are cut
  /// around it.</summary>
  /// <param name="attributes">A def's attributes holding the cells' control boxes.</param>
  /// <param name="def">The def's JSON, for the controls table when <paramref name="attributes"/> has none; may be
  /// null.</param>
  /// <returns>One line per cell and part id with more than one box; empty when every part has one box a cell.</returns>
  public static List<string> BodyFindings(JObject attributes, JObject? def) {
    var found = new List<string>();
    Dictionary<string, string> kinds = Kinds(attributes, def);
    foreach ((int[] at, JObject cell) in Cells(attributes)) {
      var groups = ((cell["controls"] as JArray) ?? [])
        .GroupBy(c => (string)c["id"]!)
        .ToList();
      if (groups.Any(g => kinds.GetValueOrDefault(g.Key) != "part"))
        continue;
      foreach (var group in groups.Where(g => g.Count() > 1))
        found.Add(
          $"cell ({string.Join(", ", at)}) has {group.Count()} boxes of the part '{group.Key}'"
        );
    }
    return found;
  }

  /// <summary>Whether each part of a machine has the boxes its role gives it.</summary>
  /// <param name="attributes">A def's attributes holding the controls table and the cells' control boxes.</param>
  /// <param name="def">The def's JSON, whose attributes hold the controls table when <paramref name="attributes"/>
  /// has none; may be null.</param>
  /// <param name="parts">The machine's parts: <c>clicked</c> in one control, <c>reading</c> in one instrument
  /// control, <c>slab</c> in one part control holding the covering slabs of a reading part, <c>none</c> in no
  /// control and with no box.</param>
  /// <returns>One line per part that breaks its role, and per control two parts share; empty when all hold.</returns>
  public static List<string> PartFindings(
    JObject attributes,
    JObject? def,
    IReadOnlyList<(string Name, string Role, string? Control, int Boxes)> parts
  ) {
    var found = new List<string>();
    Dictionary<string, string> kinds = Kinds(attributes, def);
    var counts = new Dictionary<string, int>();
    foreach ((int[] _, JObject cell) in Cells(attributes)) {
      foreach (JToken c in (cell["controls"] as JArray) ?? [])
        counts[(string)c["id"]!] =
          counts.GetValueOrDefault((string)c["id"]!) + 1;
      foreach (JToken d in (cell["doors"] as JArray) ?? [])
        counts[(string)d["control"]!] =
          counts.GetValueOrDefault((string)d["control"]!)
          + ((d["shut"] as JArray)?.Count ?? 0);
    }
    foreach (
      var group in parts.Where(p => p.Control != null).GroupBy(p => p.Control)
    )
      if (group.Count() > 1)
        found.Add(
          $"{string.Join(" and ", group.Select(p => p.Name))} share the control '{group.Key}'"
        );
    foreach ((string name, string role, string? control, int boxes) in parts) {
      if (role == "none") {
        if (
          control != null
          || boxes != 0
          || kinds.ContainsKey(name)
          || counts.ContainsKey(name)
        )
          found.Add(
            $"{name} moves and is neither clicked nor read, and has a control or a box"
          );
        continue;
      }
      string wanted = role switch {
        "reading" => "instrument",
        "slab" => "part",
        _ => "control",
      };
      if (control == null || !kinds.TryGetValue(control, out string? kind))
        found.Add($"{name} is {role} and has no control row '{control}'");
      else if (
        role == "clicked" ? kind is not ("control" or "door") : kind != wanted
      )
        found.Add($"{name} is {role} and its control '{control}' is a {kind}");
      else if (counts.GetValueOrDefault(control) != boxes)
        found.Add(
          $"{name} is {role} with {counts.GetValueOrDefault(control)} box(es) in '{control}', the row says {boxes}"
        );
    }
    return found;
  }

  /// <summary>Whether one control's box covers another's, in every state of the door leaves.</summary>
  /// <remarks>Boxes are in structure voxels, 16 to a cell. A door's leaf counts its shut boxes when shut and
  /// its open boxes when open, and every combination of leaves is a state. Controls of kind <c>part</c> and
  /// <c>base</c> are left out.</remarks>
  /// <param name="attributes">A def's attributes holding the cells' control boxes and door leaves.</param>
  /// <param name="def">The def's JSON, for the controls table when <paramref name="attributes"/> has none; may be
  /// null.</param>
  /// <param name="covers">The pairs allowed to overlap, as a pair of ids.</param>
  /// <returns>One line per pair of ids overlapping in a state and not in <paramref name="covers"/>, per state, and
  /// one per pair in <paramref name="covers"/> that overlaps in none; empty when neither.</returns>
  public static List<string> Overlaps(
    JObject attributes,
    JObject? def,
    IReadOnlyList<(string A, string B)> covers
  ) {
    var found = new List<string>();
    Dictionary<string, string> kinds = Kinds(attributes, def);
    string[] doors = Doors(attributes);
    var boxes = new List<(string Id, float[] Box)>();
    var leaves = new List<(string Id, bool Open, float[] Box)>();
    foreach ((int[] at, JObject cell) in Cells(attributes)) {
      foreach (JToken c in (cell["controls"] as JArray) ?? []) {
        string id = (string)c["id"]!;
        if (
          !doors.Contains(id)
          && kinds.GetValueOrDefault(id) is "control" or "instrument"
        )
          boxes.Add((id, InStructure(at, c["box"]!)));
      }
      foreach (JToken d in (cell["doors"] as JArray) ?? []) {
        if (kinds.GetValueOrDefault((string)d["control"]!) == "part")
          continue;
        foreach (
          (string key, bool open) in new[] { ("shut", false), ("open", true) }
        )
          foreach (JToken b in (d[key] as JArray) ?? [])
            leaves.Add(((string)d["control"]!, open, InStructure(at, b)));
      }
    }
    var overlapped = new HashSet<(string, string)>();
    foreach (int state in Enumerable.Range(0, 1 << doors.Length)) {
      var live = new List<(string Id, float[] Box)>(boxes);
      live.AddRange(
        leaves
          .Where(l =>
            ((state >> Array.IndexOf(doors, l.Id)) & 1) == (l.Open ? 1 : 0)
          )
          .Select(l => (l.Id, l.Box))
      );
      var volumes = new Dictionary<(string, string), float>();
      for (int i = 0; i < live.Count; i++)
        for (int j = i + 1; j < live.Count; j++) {
          if (live[i].Id == live[j].Id)
            continue;
          float v = Volume(live[i].Box, live[j].Box);
          if (v > 0) {
            (string, string) pair =
              string.CompareOrdinal(live[i].Id, live[j].Id) < 0
                ? (live[i].Id, live[j].Id)
                : (live[j].Id, live[i].Id);
            volumes[pair] = volumes.GetValueOrDefault(pair) + v;
          }
        }
      string label = string.Join(
        ", ",
        doors.Select(
          (d, i) => $"{d} {(((state >> i) & 1) == 1 ? "open" : "shut")}"
        )
      );
      foreach (((string a, string b), float v) in volumes) {
        overlapped.Add((a, b));
        if (!covers.Any(c => Same(c, a, b)))
          found.Add(
            $"{a} and {b} overlap by {v:0.##} voxels cubed ({(label.Length == 0 ? "no leaves" : label)})"
          );
      }
    }
    foreach ((string a, string b) in covers)
      if (!overlapped.Any(o => Same((a, b), o.Item1, o.Item2)))
        found.Add(
          $"{a} and {b} are listed as covering and overlap in no state"
        );
    return found;
  }

  private static bool Same((string A, string B) pair, string a, string b) =>
    (pair.A == a && pair.B == b) || (pair.A == b && pair.B == a);

  /// <summary>Whether the rows cover the megablocks.</summary>
  /// <param name="machines">The megablocks, as <c>Class</c> or <c>Class:code</c>.</param>
  /// <param name="rows">Each row's machine, whether it has a def to judge, and its pending task.</param>
  /// <returns>One line per megablock with no row, per row naming no megablock and per row with no def and no pending
  /// task; empty when none.</returns>
  public static List<string> RowFindings(
    IEnumerable<string> machines,
    IEnumerable<(string Machine, bool Built, string? Pending)> rows
  ) {
    var found = new List<string>();
    var have = rows.ToList();
    machines = [.. machines];
    foreach (
      string machine in machines.Where(m => !have.Any(r => r.Machine == m))
    )
      found.Add($"{machine} is a megablock with no row");
    foreach (var row in have) {
      if (!machines.Contains(row.Machine))
        found.Add($"{row.Machine} has a row and is no megablock");
      else if (!row.Built && row.Pending == null)
        found.Add($"{row.Machine} has neither a def nor a pending task");
    }
    return found;
  }

  private const int DrawnCubes = 64;

  /// <summary>A drawn point in the plan's north frame, moved 0.001 voxel towards its element's middle so that a
  /// point on a face counts to the voxel inside it.</summary>
  private static float[] InPlan(
    float[] point,
    float[] middle,
    int turn,
    int[] anchor
  ) {
    float[] p =
    [
      .. point.Select((v, i) => v + 1e-3f * Math.Sign(middle[i] - v)),
    ];
    float x = p[0] - 8,
      z = p[2] - 8;
    (float rx, float rz) = turn switch {
      90 => (z, -x),
      180 => (-x, -z),
      270 => (-z, x),
      _ => (x, z),
    };
    return
    [
      rx + 8 - 16 * anchor[0],
      p[1] - 16 * anchor[1],
      rz + 8 - 16 * anchor[2],
    ];
  }

  /// <summary>The first construction stage from which each cell draws, in the plan's north frame.</summary>
  /// <param name="elements">The shape's elements with their surfaces sampled at half a voxel.</param>
  /// <param name="turn">The plan frame's turn about the principal's centre: 0, 90, 180 or 270.</param>
  /// <param name="anchor">The plan frame's anchor cell, which the shift makes the origin.</param>
  /// <param name="added">The element paths each stage adds; an element is added by its own path or an ancestor's.</param>
  /// <returns>Per cell holding at least 64 half-voxel cubes of surface (8 voxels' worth, the plan's claim
  /// threshold) of elements added through a stage, the first such stage; an element no stage adds is never drawn.</returns>
  private static Dictionary<(int, int, int), int> DrawnFrom(
    IEnumerable<ShapeExtents.DrawnElement> elements,
    int turn,
    int[] anchor,
    IReadOnlyList<string[]> added
  ) {
    var byCell =
      new Dictionary<(int, int, int), List<(int Stage, long Cube)>>();
    foreach (ShapeExtents.DrawnElement e in elements) {
      int stage = -1;
      for (int i = 0; i < added.Count && stage < 0; i++)
        if (
          added[i]
            .Any(n =>
              e.Path == n
              || e.Path.StartsWith(n + "/", StringComparison.Ordinal)
            )
        )
          stage = i;
      if (stage < 0)
        continue;
      foreach (float[] point in e.Points) {
        float[] at = InPlan(point, e.Middle, turn, anchor);
        int[] cube = [.. at.Select(v => (int)Math.Floor(v * 2))];
        var cell = (
          (int)Math.Floor(at[0] / 16),
          (int)Math.Floor(at[1] / 16),
          (int)Math.Floor(at[2] / 16)
        );
        if (!byCell.TryGetValue(cell, out var list))
          byCell[cell] = list = [];
        list.Add(
          (stage, ((long)cube[0] << 40) ^ ((long)cube[1] << 20) ^ (uint)cube[2])
        );
      }
    }
    var from = new Dictionary<(int, int, int), int>();
    foreach ((var cell, var list) in byCell) {
      var seen = new HashSet<long>();
      foreach (var group in list.GroupBy(c => c.Stage).OrderBy(g => g.Key)) {
        seen.UnionWith(group.Select(c => c.Cube));
        if (seen.Count >= DrawnCubes) {
          from[cell] = group.Key;
          break;
        }
      }
    }
    return from;
  }

  /// <summary>The first construction stage from which each cell of <paramref name="attributes"/> has a selection
  /// box, its control and part boxes included; a box with no stage stands from stage 0.</summary>
  private static Dictionary<(int, int, int), int> SelectedFrom(
    JObject attributes
  ) {
    var from = new Dictionary<(int, int, int), int>();
    foreach ((int[] at, JObject cell) in Cells(attributes)) {
      int[] stages =
      [
        .. ((cell["selectionBoxes"] as JArray) ?? []).Select(b =>
          (int?)b["stage"] ?? 0
        ),
        .. ((cell["controls"] as JArray) ?? []).Select(c =>
          (int?)c["box"]?["stage"] ?? 0
        ),
      ];
      if (stages.Length > 0)
        from[(at[0], at[1], at[2])] = stages.Min();
    }
    return from;
  }

  /// <summary>The cells that draw from a stage and select only from a later one.</summary>
  /// <param name="drawn">Per cell, the first stage it draws from.</param>
  /// <param name="selected">Per cell, the first stage it has a selection box from; a cell with none is
  /// absent, and is not judged: the plan leaves it boxless.</param>
  /// <returns>One line per drawn cell whose first selection box stands from a later stage than its drawing;
  /// empty when every cell that selects at all selects from the stage it draws.</returns>
  public static List<string> Unselected(
    IReadOnlyDictionary<(int, int, int), int> drawn,
    IReadOnlyDictionary<(int, int, int), int> selected
  ) =>
    [
      .. drawn
        .OrderBy(d => d.Key)
        .Where(d => selected.TryGetValue(d.Key, out int from) && from > d.Value)
        .Select(d =>
          $"{d.Key} draws from stage {d.Value} and selects from stage {selected[d.Key]}"
        ),
    ];

  private static List<string>? StageFindings(Row row) {
    JObject def = DefinitionLayouts.Resolved(Defs[row.Machine]());
    JToken[] stages =
    [
      .. def["entityBehaviors"]
        ?.FirstOrDefault(b => (string?)b["name"] == "ExRightClickConstructable")
        ?["properties"]?["stages"]
        ?? new JArray(),
    ];
    string[][] added =
    [
      .. stages.Select(s =>
        ((s["addElements"] as JArray) ?? []).Select(n => (string)n!).ToArray()
      ),
    ];
    if (added.All(a => a.Length == 0))
      return null;
    var elements = ShapeExtents.Surfaces(
      Path.Combine(RepoPaths.Root, row.Copy!),
      0.5f
    );
    return
    [
      .. Unselected(
          DrawnFrom(elements, row.Turn, row.Anchor, added),
          SelectedFrom(AttributesOf(row))
        )
        .Select(f => $"{row.Machine} {f}"),
    ];
  }

  private static IEnumerable<Row> Planned => Rows.Where(r => r.Pending == null);

  private static JObject AttributesOf(Row row) =>
    (JObject)DefinitionLayouts.Resolved(Defs[row.Machine]())["attributes"]!;

  // Fails when a megablock has no row, a row names no megablock, or a row has no def and no pending task.
  [Fact]
  public void Every_megablock_has_a_row_with_a_def_or_a_pending_task() {
    Premise.NotEmpty(Rows, "megablock box rows");
    List<string> found = RowFindings(
      Machines(),
      Rows.Select(r => (r.Machine, Defs.ContainsKey(r.Machine), r.Pending))
    );
    Assert.True(found.Count == 0, string.Join("\n", found));
  }

  // Fails when a cell of a planned megablock has a selection box with no control or part id.
  [Fact]
  public void Every_selection_box_of_a_planned_megablock_has_an_id() {
    List<string> found =
    [
      .. Planned.SelectMany(r =>
        StrayBoxes(AttributesOf(r), r.CellBox, r.CellBox > 0 ? 4 : 0)
          .Select(f => $"{r.Machine}: {f}")
      ),
    ];
    Assert.True(found.Count == 0, string.Join("\n", found));
  }

  // Fails when a planned machine's part has the boxes of another role.
  [Fact]
  public void Every_part_of_a_planned_megablock_has_the_boxes_of_its_role() {
    List<string> found =
    [
      .. Planned.SelectMany(r =>
        PartFindings(
            BoxSheets.WithMoving(AttributesOf(r)),
            null,
            [.. r.Parts.Select(p => (p.Name, p.Role, p.Control, p.Boxes))]
          )
          .Select(f => $"{r.Machine}: {f}")
      ),
    ];
    Assert.True(found.Count == 0, string.Join("\n", found));
  }

  // Fails when a cell of the cupola hearth carries two boxes of its body part (mutant: the old multi-box body of a
  // cell back), so the outline draws a piece of the part, not the cell's box.
  [Fact]
  public void Every_cell_of_a_shaft_part_has_one_body_box() {
    JObject def = DefinitionLayouts.Resolved(
      BlockCupolaHearth.Definitions("iiex").Single()
    );

    Assert.Empty(Variants(def).SelectMany(a => BodyFindings(a, def)));
  }

  // Fails when a planned machine's control box covers another's in a state of its door leaves and the row does
  // not list the pair.
  [Fact]
  public void No_control_of_a_planned_megablock_covers_another_in_any_leaf_state() {
    List<string> found =
    [
      .. Planned.SelectMany(r =>
        Overlaps(
            BoxSheets.WithMoving(AttributesOf(r)),
            null,
            [.. r.Covers.Select(c => (c.A, c.B))]
          )
          .Select(f => $"{r.Machine}: {f}")
      ),
    ];
    Assert.True(found.Count == 0, string.Join("\n", found));
  }

  private static JObject Box(
    float x1,
    float y1,
    float z1,
    float x2,
    float y2,
    float z2
  ) =>
    new() {
      ["x1"] = x1,
      ["y1"] = y1,
      ["z1"] = z1,
      ["x2"] = x2,
      ["y2"] = y2,
      ["z2"] = z2,
    };

  private static JObject Control(string id, JObject box) =>
    new() { ["id"] = id, ["box"] = box };

  private static JObject Leaf(string id, JObject shut, JObject open) =>
    new() {
      ["control"] = id,
      ["shut"] = new JArray(shut),
      ["open"] = new JArray(open),
    };

  private static JObject Machine(JObject principal, params JObject[] more) =>
    new() {
      ["principalCell"] = principal,
      ["fillerOffsets"] = new JArray(more),
      ["controls"] = new JArray(
        new[] { "lever", "plate", "mouth" }.Select(id => new JObject {
          ["id"] = id,
          ["kind"] = "control",
        }),
        new[] { "leaf" }.Select(id => new JObject {
          ["id"] = id,
          ["kind"] = "door",
        }),
        new[] { "dial" }.Select(id => new JObject {
          ["id"] = id,
          ["kind"] = "instrument",
        })
      ),
    };

  // Fails when a control box over a door's leaf is not a finding in each state of the leaf.
  [Fact]
  [PlantedDefect(typeof(MegablockBoxGuards), nameof(Overlaps))]
  public void A_lever_box_over_a_leaf_is_a_finding_in_both_leaf_states() {
    JObject at = Machine(
      new JObject {
        ["controls"] = new JArray(
          Control("lever", Box(0, 0, 0, 0.5f, 0.5f, 0.5f))
        ),
        ["doors"] = new JArray(
          Leaf(
            "leaf",
            Box(0.25f, 0, 0, 0.75f, 0.5f, 0.5f),
            Box(0.25f, 0, 0, 0.75f, 0.5f, 0.5f)
          )
        ),
      }
    );

    List<string> found = Overlaps(at, null, []);

    Assert.Equal(2, found.Count);
    Assert.Contains(found, f => f.Contains("leaf shut"));
    Assert.Contains(found, f => f.Contains("leaf open"));
  }

  // Fails when a leaf in one state only is not a finding of that state alone.
  [Fact]
  [PlantedDefect(typeof(MegablockBoxGuards), nameof(Overlaps))]
  public void A_leaf_that_covers_a_control_only_shut_is_a_finding_of_that_state_alone() {
    JObject at = Machine(
      new JObject {
        ["controls"] = new JArray(
          Control("lever", Box(0, 0, 0, 0.5f, 0.5f, 0.5f))
        ),
        ["doors"] = new JArray(
          Leaf(
            "leaf",
            Box(0.25f, 0, 0, 0.75f, 0.5f, 0.5f),
            Box(0.6f, 0.6f, 0.6f, 0.9f, 0.9f, 0.9f)
          )
        ),
      }
    );

    List<string> found = Overlaps(at, null, []);

    Assert.Single(found);
    Assert.Contains("leaf shut", found[0]);
  }

  // Fails when a listed pair is not allowed to overlap, or an unlisted pair is.
  [Fact]
  [PlantedDefect(typeof(MegablockBoxGuards), nameof(Overlaps))]
  public void A_listed_pair_may_overlap_and_a_listed_pair_that_does_not_is_a_finding() {
    JObject at = Machine(
      new JObject {
        ["controls"] = new JArray(
          Control("lever", Box(0, 0, 0, 0.5f, 0.5f, 0.5f)),
          Control("plate", Box(0.25f, 0, 0, 0.75f, 0.5f, 0.5f)),
          Control("mouth", Box(0.9f, 0.9f, 0.9f, 1, 1, 1))
        ),
      }
    );

    Assert.Empty(Overlaps(at, null, [("plate", "lever")]));
    Assert.Single(Overlaps(at, null, []));
    Assert.Contains(
      "overlap in no state",
      Assert.Single(
        Overlaps(at, null, [("plate", "lever"), ("mouth", "lever")])
      )
    );
  }

  // Fails when a door leaf listed over a control (the hollow fire's leaves over its mouth) is not allowed in both
  // leaf states, is a finding unlisted, or a pair listed beside it that overlaps in no state is not a finding.
  [Fact]
  [PlantedDefect(typeof(MegablockBoxGuards), nameof(Overlaps))]
  public void A_leaf_listed_over_a_mouth_is_allowed_in_both_states_and_unlisted_is_a_finding() {
    JObject at = Machine(
      new JObject {
        ["controls"] = new JArray(
          Control("mouth", Box(0.25f, 0, 0, 0.75f, 0.5f, 0.5f)),
          Control("lever", Box(0.9f, 0.9f, 0.9f, 1, 1, 1))
        ),
        ["doors"] = new JArray(
          Leaf(
            "leaf",
            Box(0, 0, 0, 0.5f, 0.5f, 0.5f),
            Box(0.6f, 0, 0, 0.9f, 0.5f, 0.5f)
          )
        ),
      }
    );

    Assert.Empty(Overlaps(at, null, [("leaf", "mouth")]));
    Assert.Equal(2, Overlaps(at, null, []).Count);
    Assert.Contains(
      "overlap in no state",
      Assert.Single(Overlaps(at, null, [("leaf", "mouth"), ("leaf", "lever")]))
    );
  }

  // Fails when a selection box with no matching control entry is not a finding.
  [Fact]
  [PlantedDefect(typeof(MegablockBoxGuards), nameof(StrayBoxes))]
  public void A_selection_box_with_no_control_entry_is_a_finding() {
    JObject at = Machine(
      new JObject {
        ["selectionBoxes"] = new JArray(
          Box(0, 0, 0, 1, 1, 1),
          Box(0, 0, 0, 0.5f, 0.5f, 0.5f)
        ),
        ["controls"] = new JArray(
          Control("lever", Box(0, 0, 0, 0.5f, 0.5f, 0.5f))
        ),
      }
    );

    Assert.Contains("1 selection box", Assert.Single(StrayBoxes(at)));
  }

  // Fails when one id-less box is a finding with idless 1, or two id-less boxes pass with it.
  [Fact]
  public void A_cell_box_row_allows_one_id_less_box_a_cell_and_no_more() {
    JObject one = Machine(
      new JObject { ["selectionBoxes"] = new JArray(Box(0, 0, 0, 1, 1, 1)) }
    );
    JObject two = Machine(
      new JObject {
        ["selectionBoxes"] = new JArray(
          Box(0, 0, 0, 1, 1, 1),
          Box(0, 0, 0, 0.5f, 0.5f, 0.5f)
        ),
      }
    );

    Assert.Empty(StrayBoxes(one, 1));
    Assert.Contains("2 selection box", Assert.Single(StrayBoxes(two, 1)));
  }

  // Fails when a cell holding a control box may not carry its one box in pieces with cut 4, or a cell with no
  // control box may (mutant: the cut allowance read for every cell).
  [Fact]
  public void A_cell_box_row_allows_pieces_only_in_a_cell_with_a_control_box() {
    JArray pieces = new(
      Box(0, 0, 0, 0.5f, 1, 1),
      Box(0.5f, 0, 0, 1, 0.5f, 1),
      Box(0.5f, 0.5f, 0, 1, 1, 0.5f)
    );
    JObject held = Machine(
      new JObject {
        ["selectionBoxes"] = new JArray(
          pieces.Append(Box(0.5f, 0.5f, 0.5f, 1, 1, 1))
        ),
        ["controls"] = new JArray(
          Control("tally", Box(0.5f, 0.5f, 0.5f, 1, 1, 1))
        ),
      }
    );
    JObject bare = Machine(new JObject { ["selectionBoxes"] = pieces });

    Assert.Empty(StrayBoxes(held, 1, 4));
    Assert.Contains("3 selection box", Assert.Single(StrayBoxes(held, 1)));
    Assert.Contains("3 selection box", Assert.Single(StrayBoxes(bare, 1, 4)));
  }

  private static JObject Parted() =>
    Machine(
      new JObject {
        ["controls"] = new JArray(
          Control("lever", Box(0, 0, 0, 0.5f, 0.5f, 0.5f)),
          Control("dial", Box(0.5f, 0, 0, 1, 0.5f, 0.5f)),
          Control("shaft", Box(0, 0.5f, 0, 0.5f, 1, 0.5f))
        ),
      }
    );

  // Fails when a part with no box that has a control row is not a finding.
  [Fact]
  [PlantedDefect(typeof(MegablockBoxGuards), nameof(PartFindings))]
  public void A_part_that_is_neither_clicked_nor_read_with_a_control_box_is_a_finding() {
    Assert.Empty(PartFindings(Parted(), null, [("gear", "none", null, 0)]));
    Assert.Single(PartFindings(Parted(), null, [("shaft", "none", null, 0)]));
  }

  // Fails when a part's box count or control kind is not held to its role.
  [Fact]
  [PlantedDefect(typeof(MegablockBoxGuards), nameof(PartFindings))]
  public void A_clicked_part_in_an_instrument_and_a_wrong_count_are_findings() {
    Assert.Empty(
      PartFindings(
        Parted(),
        null,
        [("handle", "clicked", "lever", 1), ("face", "reading", "dial", 1)]
      )
    );
    Assert.Single(
      PartFindings(Parted(), null, [("handle", "clicked", "lever", 2)])
    );
    Assert.Single(
      PartFindings(Parted(), null, [("handle", "clicked", "dial", 1)])
    );
    Assert.Single(
      PartFindings(Parted(), null, [("face", "reading", "lever", 1)])
    );
    Assert.Single(
      PartFindings(
        Parted(),
        null,
        [("a", "clicked", "lever", 1), ("b", "clicked", "lever", 1)]
      )
    );
  }

  // Fails when a second box of one part in a cell is not a finding, or one box of the part in each of two cells, or a
  // cell that holds a lever beside two boxes of the part, is.
  [Fact]
  [PlantedDefect(typeof(MegablockBoxGuards), nameof(BodyFindings))]
  public void A_second_box_of_one_part_in_a_cell_is_a_finding() {
    JObject Cell(int x, params JObject[] controls) =>
      new() {
        ["x"] = x,
        ["y"] = 0,
        ["z"] = 0,
        ["controls"] = new JArray(controls),
      };
    JObject Body(float x2) => Control("body", Box(0, 0, 0, x2, 1, 1));
    JObject at = Machine(
      Cell(0, Body(1)),
      Cell(1, Body(1)),
      Cell(
        2,
        Body(1),
        Control("lever", Box(0, 0, 0, 0.5f, 0.5f, 0.5f)),
        Body(0.5f)
      )
    );
    ((JArray)at["controls"]!).Add(
      new JObject { ["id"] = "body", ["kind"] = "part" }
    );

    Assert.Empty(BodyFindings(at, null));

    ((JArray)at["fillerOffsets"]![0]["controls"]!).Add(Body(0.5f));

    Assert.Contains(
      "cell (1, 0, 0) has 2 boxes of the part 'body'",
      Assert.Single(BodyFindings(at, null))
    );
  }

  // Fails when a megablock with no row, a row of no megablock, or a row with no def and no task is not a finding.
  [Fact]
  [PlantedDefect(typeof(MegablockBoxGuards), nameof(RowFindings))]
  public void A_missing_row_and_a_row_with_no_def_and_no_task_are_findings() {
    var rows = new (string, bool, string?)[]
    {
      ("A", true, null),
      ("B", false, "T20"),
    };

    Assert.Empty(RowFindings(["A", "B"], rows));
    Assert.Contains(
      "C is a megablock with no row",
      Assert.Single(RowFindings(["A", "B", "C"], rows))
    );
    Assert.Contains(
      "B has a row and is no megablock",
      Assert.Single(RowFindings(["A"], rows))
    );
    Assert.Contains(
      "A has neither a def nor a pending task",
      Assert.Single(RowFindings(["A", "B"], [("A", false, null), rows[1]]))
    );
  }

  // Fails when a cell that selects only from a stage after it draws is not a finding, or one that selects at or
  // before it, or never, is (mutant: the stage comparison inverted).
  [Fact]
  [PlantedDefect(typeof(MegablockBoxGuards), nameof(Unselected))]
  public void A_cell_that_draws_before_it_selects_is_a_finding() {
    var cell = (0, 0, 0);
    var drawn = new Dictionary<(int, int, int), int> { [cell] = 1 };

    Assert.Empty(
      Unselected(drawn, new Dictionary<(int, int, int), int> { [cell] = 1 })
    );
    Assert.Empty(
      Unselected(drawn, new Dictionary<(int, int, int), int> { [cell] = 0 })
    );
    Assert.Contains(
      "selects from stage 2",
      Assert.Single(
        Unselected(drawn, new Dictionary<(int, int, int), int> { [cell] = 2 })
      )
    );
    Assert.Empty(Unselected(drawn, new Dictionary<(int, int, int), int>()));
  }

  private static ShapeExtents.DrawnElement Slab(string path, float x) =>
    new(
      path,
      true,
      [x + 0.25f, 0.25f, 0.25f],
      [
        .. Enumerable
          .Range(0, 5)
          .SelectMany(i =>
            Enumerable.Range(0, 10).Select(j => new[] { x, i * 0.5f, j * 0.5f })
          ),
      ]
    );

  // Fails when a cell is read outside the plan's turn and anchor, an element is staged by its own name alone, or
  // a sliver under 8 voxels of surface counts as drawn.
  [Fact]
  public void A_cell_draws_from_the_first_stage_that_adds_eight_voxels_of_it() {
    ShapeExtents.DrawnElement[] elements =
    [
      Slab("Top/Plate", 20),
      Slab("Top/Plate/Leaf", 21),
      new(
        "Top/Sliver",
        true,
        [2f, 2f, 2f],
        [
          [1f, 1f, 1f],
          [2f, 2f, 2f],
        ]
      ),
    ];
    string[][] added =
    [
      ["Frame"],
      ["Top"],
    ];

    Assert.Equal(
      new Dictionary<(int, int, int), int> { [(1, 0, 0)] = 1 },
      DrawnFrom(elements, 0, [0, 0, 0], added)
    );
    Assert.Equal(
      new Dictionary<(int, int, int), int> { [(0, 0, 0)] = 1 },
      DrawnFrom(elements, 0, [1, 0, 0], added)
    );
    Assert.Equal(
      new Dictionary<(int, int, int), int> { [(0, 0, -1)] = 1 },
      DrawnFrom(elements, 90, [0, 0, 0], added)
    );
    Assert.Equal(
      new Dictionary<(int, int, int), int> { [(1, 0, 0)] = 1 },
      DrawnFrom(
        elements,
        0,
        [0, 0, 0],
        [
          ["Frame"],
          ["Top/Plate"],
        ]
      )
    );
    Assert.Empty(
      DrawnFrom(
        elements,
        0,
        [0, 0, 0],
        [
          ["Frame"],
          ["Top/Sliver"],
        ]
      )
    );
  }

  private static readonly Dictionary<string, string> UnselectedKnown = new() {
    ["BlockBellyHelve:bellyhelve (0, 1, -1)"] =
      "his pins give the cell the propped and propout bodies, controls of stage 4, and the cell draws from stage 3",
    ["BlockBellyHelve:bellyhelve (0, 1, 0)"] =
      "his pins give the cell the anvil body, a control of stage 5, and the cell draws from stage 3",
    ["BlockFastenerBench:boltcutter (0, 1, -1)"] =
      "his pins give the cell the operator body, a control of stage 2, and the cell draws from stage 0",
    ["BlockBreastWheel:breastwheel/large (0, 4, 1)"] =
      "his pins give the cell the wheel body, an instrument of stage 8, and the cell draws from stage 7",
    ["BlockBreastWheel:breastwheel/large (1, 1, 1)"] =
      "his pins give the cell the wheel body, an instrument of stage 8, and the cell draws from stage 1",
    ["BlockBreastWheel:breastwheel/large (2, 1, 1)"] =
      "his pins give the cell the wheel body, an instrument of stage 8, and the cell draws from stage 2",
    ["BlockBreastWheel:breastwheel/large (3, 2, 1)"] =
      "his pins give the cell the wheel body, an instrument of stage 8, and the cell draws from stage 3",
    ["BlockBreastWheel:breastwheel/large (3, 3, 1)"] =
      "his pins give the cell the wheel body, an instrument of stage 8, and the cell draws from stage 3",
    ["BlockBreastWheel:breastwheel/normal (0, 3, -1)"] =
      "his pins give the cell the wheel body, an instrument of stage 6, and the cell draws from stage 4",
    ["BlockBreastWheel:breastwheel/normal (0, 3, 0)"] =
      "his pins give the cell the wheel body, an instrument of stage 6, and the cell draws from stage 5",
    ["BlockBreastWheel:breastwheel/normal (0, 3, 1)"] =
      "his pins give the cell the wheel body, an instrument of stage 6, and the cell draws from stage 4",
    ["BlockBreastWheel:breastwheelmirror/large (0, 4, -1)"] =
      "his pins give the cell the wheel body, an instrument of stage 8, and the cell draws from stage 7",
    ["BlockBreastWheel:breastwheelmirror/large (1, 1, -1)"] =
      "his pins give the cell the wheel body, an instrument of stage 8, and the cell draws from stage 1",
    ["BlockBreastWheel:breastwheelmirror/large (2, 1, -1)"] =
      "his pins give the cell the wheel body, an instrument of stage 8, and the cell draws from stage 2",
    ["BlockBreastWheel:breastwheelmirror/large (3, 2, -1)"] =
      "his pins give the cell the wheel body, an instrument of stage 8, and the cell draws from stage 3",
    ["BlockBreastWheel:breastwheelmirror/large (3, 3, -1)"] =
      "his pins give the cell the wheel body, an instrument of stage 8, and the cell draws from stage 3",
    ["BlockBreastWheel:breastwheelmirror/normal (0, 3, 1)"] =
      "his pins give the cell the wheel body, an instrument of stage 6, and the cell draws from stage 4",
    ["BlockBreastWheel:breastwheelmirror/normal (0, 3, 0)"] =
      "his pins give the cell the wheel body, an instrument of stage 6, and the cell draws from stage 5",
    ["BlockBreastWheel:breastwheelmirror/normal (0, 3, -1)"] =
      "his pins give the cell the wheel body, an instrument of stage 6, and the cell draws from stage 4",
    ["BlockTakeoff:takeoff (0, 2, 0)"] =
      "his pins give the cell the wheel body, an instrument of stage 5, and the cell draws from stage 4",
    ["BlockLadle (0, 1, -1)"] =
      "his pins give the cell the vessel body, a control of stage 1, and the cell draws from stage 0",
    ["BlockLadle (0, 1, 1)"] =
      "his pins give the cell the vessel body, a control of stage 1, and the cell draws from stage 0",
    ["BlockFlywheelLarge:flywheel/large (-2, 2, 1)"] =
      "his pins give the cell the gauge body, an instrument of stage 4, and the cell draws from stage 2",
    ["BlockFlywheelLarge:flywheel/large (-2, 3, 1)"] =
      "his pins give the cell the gauge body, an instrument of stage 4, and the cell draws from stage 3",
    ["BlockFlywheelLarge:flywheel/large (-2, 4, 1)"] =
      "his pins give the cell the gauge body, an instrument of stage 4, and the cell draws from stage 3",
    ["BlockFlywheelLarge:flywheel/large (-1, 2, 1)"] =
      "his pins give the cell the gauge body, an instrument of stage 4, and the cell draws from stage 2",
    ["BlockFlywheelLarge:flywheel/large (-1, 3, 1)"] =
      "his pins give the cell the gauge body, an instrument of stage 4, and the cell draws from stage 2",
    ["BlockFlywheelLarge:flywheel/large (-1, 4, 1)"] =
      "his pins give the cell the gauge body, an instrument of stage 4, and the cell draws from stage 3",
    ["BlockFlywheelLarge:flywheel/large (0, 3, 1)"] =
      "his pins give the cell the gauge body, an instrument of stage 4, and the cell draws from stage 2",
    ["BlockFlywheelLarge:flywheel/large (0, 4, 1)"] =
      "his pins give the cell the gauge body, an instrument of stage 4, and the cell draws from stage 2",
    ["BlockFlywheelLarge:flywheel/large (1, 2, 1)"] =
      "his pins give the cell the gauge body, an instrument of stage 4, and the cell draws from stage 2",
    ["BlockFlywheelLarge:flywheel/large (1, 3, 1)"] =
      "his pins give the cell the gauge body, an instrument of stage 4, and the cell draws from stage 2",
    ["BlockFlywheelLarge:flywheel/large (1, 4, 1)"] =
      "his pins give the cell the gauge body, an instrument of stage 4, and the cell draws from stage 3",
    ["BlockFlywheelLarge:flywheel/large (2, 2, 1)"] =
      "his pins give the cell the gauge body, an instrument of stage 4, and the cell draws from stage 2",
    ["BlockFlywheelLarge:flywheel/large (2, 3, 1)"] =
      "his pins give the cell the gauge body, an instrument of stage 4, and the cell draws from stage 3",
    ["BlockFlywheelLarge:flywheel/large (2, 4, 1)"] =
      "his pins give the cell the gauge body, an instrument of stage 4, and the cell draws from stage 3",
  };

  // Fails when a megablock cell whose shape draws elements at a stage has no selection box at that stage (mutant:
  // the workbench's principal body box back on the vice control, from stage 2).
  [Fact]
  public void Every_cell_a_planned_megablock_draws_at_a_stage_selects_at_it() {
    var judged = new List<string>();
    var found = new List<string>();
    foreach (Row r in Planned) {
      if (StageFindings(r) is { } lines) {
        found.AddRange(lines);
        judged.Add(r.Machine);
      }
    }
    Premise.NotEmpty(judged, "megablocks built in stages");

    FindingLists.Assert(
      found,
      new Dictionary<string, string> {
        ["BlockHollowFire:hollowfire (-1, 2, 0)"] =
          "the drawing's side ties and front plate stand over the roof, where no box is without a flue",
        ["BlockHollowFire:hollowfire (0, 2, 1)"] =
          "the drawing's side ties and front plate stand over the roof, where no box is without a flue",
        ["BlockHollowFire:hollowfire (1, 2, 0)"] =
          "the drawing's side ties and front plate stand over the roof, where no box is without a flue",
        ["BlockHollowFire:hollowfire (-1, 2, 1)"] =
          "the drawing's side ties and front plate stand over the roof, where no box is without a flue",
        ["BlockHollowFire:hollowfire (1, 2, 1)"] =
          "the drawing's side ties and front plate stand over the roof, where no box is without a flue",
      },
      UnselectedKnown,
      f => f[..f.IndexOf(" draws from", StringComparison.Ordinal)]
    );
  }
}
