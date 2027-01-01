using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Testing;
using IronIndustryExpanded.Items.Materials;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent.Mechanics;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Every tree of <see cref="AlphaTrees"/> loaded into today's block entity on its block and
/// saved again: no value a release saved is lost, those only a linked or a running state writes
/// included.</summary>
[Collection(ItemViewsCollection.Name)]
public class AlphaTreeTests {
  /// <summary>A position the alpha saves as three absolute coordinates.</summary>
  /// <param name="Absolute">The alpha's keys: X, Y and Z.</param>
  /// <param name="Offset">The keys of the same cell counted from the block entity's own: three ints, or one
  /// int array of three.</param>
  private sealed record MovedPosition(string[] Absolute, string[] Offset);

  // A key of a nested tree is "parent/child".
  private static readonly MovedPosition[] MovedPositions =
  [
    new(["cx:int", "cy:int", "cz:int"], ["ox:int", "oy:int", "oz:int"]),
    Moved("mpBeltFar", "XYZ", "mpBeltFarOff"),
    Moved("mpBeltFrom", "XYZ", "mpBeltFromOff"),
    Moved("mpBeltTo", "XYZ", "mpBeltToOff"),
    Moved("mpMesh0/from", "XYZ", "mpMesh0/fromOff"),
    Moved("mpMesh0/to", "XYZ", "mpMesh0/toOff"),
    Moved("mpMesh1/from", "XYZ", "mpMesh1/fromOff"),
    Moved("mpMesh1/to", "XYZ", "mpMesh1/toOff"),
    Moved("turnRun/s0/", "xyz", "turnRun/s0/off"),
    Moved("turnRun/s128/", "xyz", "turnRun/s128/off"),
    Moved("turnRun/s129/", "xyz", "turnRun/s129/off"),
  ];

  // Positions the alpha saves as one array of absolute triples, and the key of the same cells counted from
  // the block entity's own.
  private static readonly (string Absolute, string Offset)[] MovedLists =
  [
    ("ff_ports:intarray", "ff_portsOff:intarray"),
    ("ff_peers:intarray", "ff_peersOff:intarray"),
  ];

  private static MovedPosition Moved(string stem, string axes, string offset) =>
    new([.. axes.Select(axis => $"{stem}{axis}:int")], [$"{offset}:intarray"]);

  // A hearth's old tuyere key, "<kind>-tuyere" of which the construction's stored variant names; the
  // "Code" key beside it goes with it.
  private static readonly (string Old, string Variant)[] MovedTuyeres =
  [
    ("tuyereN", "wildcards/tuyereNorth"),
    ("tuyereS", "wildcards/tuyereSouth"),
  ];

  // The second copy of a coupling's lever, and the key it is still saved under.
  private const string LeverCopy = "couplingThrown:bool";
  private const string Lever = "mpOverrunThrown:bool";

  // What a cupola saved with its slag hole; both stages of the hole stood before the ones it saves now.
  private const string Cupola = "iiex.BlockEntityCupolaFurnace";
  private const string SlagHoleBrick = "wildcards/brick5:string";
  private const string BuildStage = "currentStage:int";
  private static readonly string[] SlagHoleKeys =
  [
    "slagPlugged:bool",
    "slagStreamMetal:string",
    "slagStreamPouring:bool",
    "slagStreamTemperature:float",
    SlagHoleBrick,
  ];

  // The last stage a shaft top's older number stood for, by the name its list has for it now. A save of the alpha
  // holds the number alone.
  private const string BuildStageName = "currentStageName:string";
  private static readonly (
    string Block,
    string Number,
    string Stage
  )[] Renumbered =
  [
    ("iiex:furnace-coldblasttop-", "5", "door-shutter"),
    ("iiex:furnace-cupolatop-", "7", "charging-door"),
  ];

  private static bool IsRenumbered(
    IReadOnlyDictionary<string, string> held,
    IReadOnlyDictionary<string, string> written
  ) =>
    held.TryGetValue("blockCode:string", out string? block)
    && Renumbered.Any(r =>
      block.StartsWith(r.Block, StringComparison.Ordinal)
      && held[BuildStage] == r.Number
      && written.GetValueOrDefault(BuildStageName) == r.Stage
    );

  // The helve's pad saves one kind for metal it breaks; the code beside it tells a blister ingot.
  private const string PadKind = "helvePad/kind:int";
  private const string BlisterKind = "3";

  private static bool Breaks(IReadOnlyDictionary<string, string> written) =>
    written[PadKind] == $"{(int)PadWork.Break}"
    && written.GetValueOrDefault("helvePad/pileCode:string")
      == BlisterBreaking.IngotCode;

  // A main shaft's ends, N plus three times S under the flush bits. The alpha saved 2 for an end against a wall box,
  // which draws its lap today; the server computes both ends again on load.
  private const string ShaftEndsKey = "ends:int";
  private const int BareEnd = 2;
  private const int EndStates = 63;

  // Whether every end that changed was a bare one.
  private static bool WereBare(int held, int written) =>
    (held & ~EndStates) == (written & ~EndStates)
    && EndHolds((held & EndStates) % 3, (written & EndStates) % 3)
    && EndHolds((held & EndStates) / 3, (written & EndStates) / 3);

  private static bool EndHolds(int held, int written) =>
    held == written || held == BareEnd;

  // A main with nothing in it is saved with its volume at 0 and loads as no main at all; the network counts its
  // size, openings and flow again.
  private const string MainVolume = "vol:float";
  private static readonly string[] EmptyMainKeys =
  [
    MainVolume,
    "max:float",
    "openings:int",
    "flow:float",
    "feedPressure:float",
    "held:float",
    "passed:float",
  ];

  private static bool IsEmptyMain(IReadOnlyDictionary<string, string> held) =>
    held.GetValueOrDefault(MainVolume) == "0"
    && held.GetValueOrDefault("feedPressure:float", "0") == "0";

  // The stroke state of a shear up to 0.8.0-dev.1, which has none beside its radians and its tooth now.
  private static readonly string[] ShearStrokeKeys =
  [
    "shearSkip:bool",
    "shearCut:bool",
    "shearStrokesOf:int",
    "shearStrokesDone:int",
    "shearWaiting:bool",
  ];

  // The units the mould of the shear's sole plates took up to 0.8.0-dev.1, and takes now.
  private static readonly (string, string) ShearSolePlatesUnits = (
    "3400",
    "2220"
  );

  // A mill loads its pass at least as long as what is left of it.
  private const string MillLength = "rmLength:float";
  private const string MillRemaining = "rmRemaining:float";

  // What the server gives anew after a load. Vanilla's mechanical power writes networkid and turnDirFromFacing and
  // reads neither; a bench's speed is the run's; the passed ones draw one second of metal in a cell it has left; held
  // and passed are a main's last two network ticks.
  private static readonly string[] GivenOnLoad =
  [
    "networkid:long",
    "turnDirFromFacing:int",
    "benchRunSpeed:float",
    "held:float",
    "passed:float",
    "launderPassed:int",
    "lipStreamPouring:bool",
    "passedAmount:int",
    "passedMetal:string",
    "passedTemperature:float",
  ];

  // Keys a save can hold only at the value a fresh entity writes: on a server load the block, the
  // stage table, the running network or a tick gives them again. No job of a drilling press or a lathe has strokes.
  private static readonly Dictionary<string, string[]> Fixed = new() {
    ["exlib.BlockEntityCreativeMpEnergy"] = ["networkType:string"],
    ["iiex.BlockEntitySmokeStackIntake"] =
    [
      "draught/crowded:bool",
      "draught/crowdedSides:string",
      "ff_peersOff:intarray",
      "ff_portsOff:intarray",
    ],
    ["exlib.BlockEntityPipePassthrough"] =
    [
      "feedPressure:float",
      "networkType:string",
      "openings:int",
    ],
    ["iiex.BlockEntityAxleWall"] = ["g:float"],
    ["iiex.BlockEntityCastIronBevel"] =
    [
      "mpReading/s:float",
      "networkType:string",
    ],
    ["iiex.BlockEntityCastIronShaft"] = ["networkType:string"],
    ["iiex.BlockEntityDesignTable"] = ["inventory/qslots:int"],
    ["iiex.BlockEntityDrillingPress"] =
    [
      "inventory/qslots:int",
      "toolStrokeAngle:double",
    ],
    ["iiex.BlockEntityFastenerBench"] =
    [
      "benchRunSpeed:float",
      "ff_peersOff:intarray",
      "inventory/qslots:int",
    ],
    ["iiex.BlockEntityHollowFire"] = ["stock/v:int"],
    ["iiex.BlockEntityLadle"] =
    [
      "ff_peersOff:intarray",
      "ff_portsOff:intarray",
      "nozzleStreamPouring:bool",
    ],
    ["iiex.BlockEntityLadleSupport"] =
    [
      "ff_peersOff:intarray",
      "ff_portsOff:intarray",
      "mc_patcap:int",
    ],
    ["iiex.BlockEntityLathe"] =
    [
      "inventory/qslots:int",
      "toolStrokeAngle:double",
    ],
    ["iiex.BlockEntityLedger"] = ["inventory/qslots:int"],
    ["iiex.BlockEntityMoltenCanal"] = ["networkType:string"],
    ["iiex.BlockEntityMoltenCanalStart"] =
    [
      "ff_portsOff:intarray",
      "networkType:string",
    ],
    ["iiex.BlockEntityMoltenCanalTap"] =
    [
      "ff_portsOff:intarray",
      "networkType:string",
    ],
    ["iiex.BlockEntityMoltenPuddle"] =
    [
      "ff_peersOff:intarray",
      "ff_portsOff:intarray",
    ],
    ["iiex.BlockEntityOfficeTable"] = ["inventory/qslots:int"],
    ["iiex.BlockEntityPressureValve"] =
    [
      "ff_peersOff:intarray",
      "ff_portsOff:intarray",
      "networkType:string",
    ],
    ["iiex.BlockEntityPuddlingFurnace"] =
    [
      "ff_peersOff:intarray",
      "ff_portsOff:intarray",
    ],
    ["iiex.BlockEntityRollingMill"] = ["inventory/qslots:int"],
    ["iiex.BlockEntitySandCastingBed"] =
    [
      "currentStage:int",
      "currentStageName:string",
      "ff_peersOff:intarray",
    ],
    ["iiex.BlockEntitySandCastingCell"] = ["ff_peersOff:intarray"],
    ["iiex.BlockEntitySandCastingFloorFlask"] =
    [
      "currentStage:int",
      "currentStageName:string",
    ],
    ["iiex.BlockEntityShaftWallBox"] =
    [
      "mpReading/s:float",
      "mpReading/t:float",
      "mpReading/w:float",
      "networkType:string",
      "orientation:string",
      "turnRun/s0/sl:int",
    ],
    ["iiex.BlockEntityShankLadle"] =
    [
      "ff_peersOff:intarray",
      "ff_portsOff:intarray",
    ],
    ["iiex.BlockEntityShaper"] = ["inventory/qslots:int"],
    ["iiex.BlockEntityShear"] = ["inventory/qslots:int"],
    ["iiex.BlockEntityTwinTubMPBlower"] = ["networkType:string"],
    ["iiex.BlockEntityValve"] = ["networkType:string"],
    ["iiex.BlockEntityWorkbench"] = ["inventory/qslots:int"],
  };

  private static readonly Lazy<TestWorld> Loaded = new(() => {
    var world = new TestWorld();
    try {
      world.LoadAsShipped([RepoPaths.Mod("iiex")]);
    } finally {
      ItemViewsCollection.Reseed();
    }
    if (world.Mods.GetModSystem<MechanicalPowerMod>() == null) {
      var power = new MechanicalPowerMod();
      world.Mods.Register(power);
      power.Start(world.Api);
    }
    return world;
  });

  internal static IWorldAccessor World => Loaded.Value.World;

  // The loaded world with no network, as a server that starts on a save has it: a second save of one cell would else
  // read as its chunk loading again, where the standing run keeps what it holds.
  // Every cell the last save was given, emptied before the next is loaded.
  private static readonly List<BlockPos> Stood = [];

  private static TestWorld Started() {
    TestWorld world = Loaded.Value;
    foreach (
      BlockPos node in world
        .Networks.AllNetworks.SelectMany(n => n.Nodes)
        .ToList()
    )
      world.RemoveNode(node);
    foreach (BlockPos cell in Stood) {
      world.Unload(cell);
      world.World.BlockAccessor.SetBlock(0, cell);
    }
    Stood.Clear();
    return world;
  }

  /// <summary>Every saved tree, one theory case per name.</summary>
  public static IEnumerable<object[]> Cases() =>
    Premise
      .NotEmpty(AlphaTrees.All, "saved trees")
      .Select(s => new object[] { s.Name });

  /// <summary>What <paramref name="written"/> does not hold of <paramref name="held"/>, one line a key: a key gone
  /// or of another value. A key of <see cref="MovedPositions"/> or <see cref="MovedLists"/> may be gone when its
  /// offsets name the same cells, one of <see cref="MovedTuyeres"/> when its stored variant names the tuyere of its
  /// kind; an offset beside a held position must name the same cell. A blister ingot's <see cref="PadKind"/> becomes
  /// the one of broken metal. <see cref="LeverCopy"/> may be gone when <see cref="Lever"/> holds its value.
  /// A <paramref name="cupola"/> past its slag hole stands two stages lower, and one lower again where its hoops
  /// stage became the <c>hoops</c> mask. A shaft top's stage of <see cref="Renumbered"/> may take any number when its
  /// name is the one listed. The keys of an empty main may be gone.</summary>
  internal static List<string> Lost(
    IReadOnlyDictionary<string, string> held,
    IReadOnlyDictionary<string, string> written,
    bool cupola = false
  ) {
    var lost = new List<string>();
    bool holed = cupola && held.ContainsKey(SlagHoleBrick);
    var moved = new HashSet<string>(StringComparer.Ordinal);
    string[] own = ["posx:int", "posy:int", "posz:int"];
    foreach (MovedPosition position in MovedPositions)
      if (
        position.Absolute.All(held.ContainsKey)
        && position.Offset.All(written.ContainsKey)
      ) {
        string[] by =
        [
          .. position.Offset.SelectMany(key => written[key].Split(',')),
        ];
        for (int axis = 0; axis < 3; axis++) {
          moved.Add(position.Absolute[axis]);
          int cell = int.Parse(held[own[axis]]) + int.Parse(by[axis]);
          if (cell != int.Parse(held[position.Absolute[axis]]))
            lost.Add(
              $"{position.Offset[position.Offset.Length == 3 ? axis : 0]} names {cell}, not {held[position.Absolute[axis]]}"
            );
        }
      }
    foreach (var (absolute, offset) in MovedLists)
      if (
        held.TryGetValue(absolute, out string? cells)
        && written.TryGetValue(offset, out string? by)
      ) {
        moved.Add(absolute);
        string named = Cells(held, by);
        if (named != cells)
          lost.Add($"{offset} names {named}, not {cells}");
      }
    foreach (var (old, variant) in MovedTuyeres)
      if (
        held.TryGetValue($"{old}:string", out string? kind)
        && !written.ContainsKey($"{old}:string")
      ) {
        moved.Add($"{old}:string");
        moved.Add($"{old}Code:string");
        string item = $"iiex:{kind}-tuyere";
        if (
          kind != ""
          && written.GetValueOrDefault($"{variant}:string") != item
        )
          lost.Add($"{variant}:string does not name {item}");
      }
    if (
      held.TryGetValue(LeverCopy, out string? lever)
      && written.GetValueOrDefault(Lever) == lever
    )
      moved.Add(LeverCopy);
    if (cupola)
      moved.UnionWith(SlagHoleKeys);
    if (written.ContainsKey("shearTooth:int"))
      moved.UnionWith(ShearStrokeKeys);
    if (IsEmptyMain(held))
      moved.UnionWith(EmptyMainKeys);
    foreach (var (key, value) in held)
      if (!written.TryGetValue(key, out string? now)) {
        if (!moved.Contains(key))
          lost.Add($"{key} {value} is gone");
      } else if (
          now != value
          && !GivenOnLoad.Contains(key)
          && !(key == PadKind && value == BlisterKind && Breaks(written))
          && !(key == "mc_patcap:int" && (value, now) == ShearSolePlatesUnits)
          && !(key == MillLength && now == held.GetValueOrDefault(MillRemaining))
          && !(key == ShaftEndsKey && WereBare(int.Parse(value), int.Parse(now)))
          && !(key == BuildStage && IsRenumbered(held, written))
          && !(
            holed
            && key == BuildStage
            && int.Parse(value) - int.Parse(now)
              == (written.GetValueOrDefault("hoops:int") == "7" ? 3 : 2)
          )
        )
        lost.Add($"{key} was {value}, now {now}");
    return lost;
  }

  // The absolute triples of the cells the offsets name from the entity whose values are given.
  private static string Cells(
    IReadOnlyDictionary<string, string> at,
    string offsets
  ) {
    string[] own = ["posx:int", "posy:int", "posz:int"];
    return string.Join(
      ",",
      offsets
        .Split(',', StringSplitOptions.RemoveEmptyEntries)
        .Select((v, i) => int.Parse(at[own[i % 3]]) + int.Parse(v))
    );
  }

  // Loads a save in the order the game does: behaviours, tree, then Initialize in its chunk.
  private static BlockEntity LoadAt(
    BlockPos pos,
    string code,
    string classKey,
    TreeAttribute tree
  ) {
    TestWorld world = Loaded.Value;
    Block block = BlockOf(code);
    block.OnLoaded(world.Api);
    BlockEntity be = world.Api.ClassRegistry.CreateBlockEntity(classKey);
    world.Place(pos, block, be);
    Stood.Add(pos);
    be.CreateBehaviors(block, world.World);
    be.FromTreeAttributes(tree, world.World);
    world.Initialize(be);
    return be;
  }

  private static Block BlockOf(string code) =>
    Loaded.Value.World.GetBlock(new AssetLocation(code))
    ?? throw new InvalidOperationException($"no block {code}");

  private const string Filler = "exlib:structurefiller";

  // The cell a filler names as its owner's: absolute in the alpha, counted from its own since.
  private static BlockPos OwnerOf(TreeAttribute filler) =>
    filler.HasAttribute("cx")
      ? new BlockPos(
        filler.GetInt("cx"),
        filler.GetInt("cy"),
        filler.GetInt("cz")
      )
      : new BlockPos(
        filler.GetInt("posx") + filler.GetInt("ox"),
        filler.GetInt("posy") + filler.GetInt("oy"),
        filler.GetInt("posz") + filler.GetInt("oz")
      );

  internal static TreeAttribute Rewritten(
    AlphaTrees.Saved save,
    TreeAttribute tree
  ) {
    TestWorld world = Started();
    var pos = new BlockPos(
      tree.GetInt("posx"),
      tree.GetInt("posy"),
      tree.GetInt("posz")
    );
    BlockPos At(string offset) {
      int[] by = [.. offset.Split(' ').Select(int.Parse)];
      return pos.AddCopy(by[0], by[1], by[2]);
    }
    foreach (var (offset, code) in save.Beside) {
      Block beside = BlockOf(code);
      beside.OnLoaded(world.Api);
      world.Place(At(offset), beside);
      Stood.Add(At(offset));
    }
    // The saved entity's own fillers after it, every other neighbour before: it works out what it draws from them
    // once.
    void Load(bool own) {
      foreach (var (offset, spelt) in save.Entities) {
        string code = save.Beside.GetValueOrDefault(offset, Filler);
        TreeAttribute beside = AlphaTrees.Build(spelt, world.World);
        if (own == (code == Filler && OwnerOf(beside).Equals(pos)))
          LoadAt(At(offset), code, BlockOf(code).EntityClass, beside);
      }
    }
    Load(own: false);
    BlockEntity be = LoadAt(pos, save.Block, save.Class, tree);
    Load(own: true);
    var written = new TreeAttribute();
    be.ToTreeAttributes(written);
    return written;
  }

  // Fails when a block entity or behaviour stops reading or writing a key a release saves, as when the
  // belt's far cell is not read back.
  [Theory]
  [MemberData(nameof(Cases))]
  public void Every_saved_value_is_written_again(string name) {
    AlphaTrees.Saved save = AlphaTrees.All.Single(s => s.Name == name);
    TreeAttribute tree = AlphaTrees.Build(save.Tree, Loaded.Value.World);
    var held = AlphaTrees.Values(tree);

    List<string> lost = Lost(
      held,
      AlphaTrees.Values(Rewritten(save, tree)),
      save.Class == Cupola
    );

    Assert.True(lost.Count == 0, string.Join("\n", lost));
  }

  // Fails when a save meets what the one before it left in its cell (mutant: Started that removes no node).
  [Theory]
  [InlineData("iiex.BlockEntityPipeSegment", 1, 6)]
  [InlineData("iiex.BlockEntityPipeSegment", 6, 1)]
  [InlineData("iiex.BlockEntityTwinTubMPBlower", 0, 1)]
  [InlineData("iiex.BlockEntityTwinTubMPBlower", 1, 0)]
  public void A_save_is_written_again_after_another_of_its_cell(
    string classKey,
    int before,
    int then
  ) {
    TreeAttribute TreeOf(int index) =>
      AlphaTrees.Build(
        AlphaTrees.All.Single(s => s.Name == $"{classKey} {index}").Tree,
        Loaded.Value.World
      );
    foreach (string own in new[] { "posx", "posy", "posz" })
      Assert.Equal(TreeOf(before).GetInt(own), TreeOf(then).GetInt(own));

    Every_saved_value_is_written_again($"{classKey} {before}");
    Every_saved_value_is_written_again($"{classKey} {then}");
  }

  // Whether a saved value could be had without reading it: a fresh entity writes it too, or it is
  // the value an unread field holds.
  private static bool Unread(string value, string? fresh) =>
    fresh != null
      ? value == fresh
      : value is "0" or "False" or "" or "-1" or "none"
        || Regex.IsMatch(value, "^A+=*$");

  private static IReadOnlyDictionary<string, string> Fresh(
    AlphaTrees.Saved save,
    TreeAttribute tree
  ) {
    TestWorld world = Started();
    var pos = new BlockPos(
      tree.GetInt("posx"),
      tree.GetInt("posy"),
      tree.GetInt("posz")
    );
    Block block = BlockOf(save.Block);
    BlockEntity be = world.Api.ClassRegistry.CreateBlockEntity(save.Class);
    world.Place(pos, block, be);
    Stood.Add(pos);
    be.CreateBehaviors(block, world.World);
    world.Initialize(be);
    var written = new TreeAttribute();
    be.ToTreeAttributes(written);
    var values = new Dictionary<string, string>(AlphaTrees.Values(written));
    // A list the alpha saves absolute, as this entity would have written it.
    foreach (var (absolute, offset) in MovedLists)
      if (values.TryGetValue(offset, out string? by))
        values[absolute] = Cells(values, by);
    return values;
  }

  // Fails when every save of a class holds a key only at what a fresh entity has, so that a lost
  // read of it passes Every_saved_value_is_written_again, or when a key of Fixed is held otherwise.
  [Fact]
  public void Every_key_is_saved_at_a_value_a_fresh_entity_lacks() {
    var held = new SortedSet<string>(StringComparer.Ordinal);
    var proven = new HashSet<string>(StringComparer.Ordinal);
    foreach (AlphaTrees.Saved save in AlphaTrees.All) {
      TreeAttribute tree = AlphaTrees.Build(save.Tree, Loaded.Value.World);
      var fresh = Fresh(save, tree);
      foreach (var (key, value) in AlphaTrees.Values(tree)) {
        // The place and the block the entity stands in.
        if (key.Split(':')[0] is "posx" or "posy" or "posz" or "blockCode")
          continue;
        held.Add($"{save.Class} {key}");
        if (!Unread(value, fresh.GetValueOrDefault(key)))
          proven.Add($"{save.Class} {key}");
      }
    }

    var listed = Fixed
      .SelectMany(c => c.Value.Select(key => $"{c.Key} {key}"))
      .ToHashSet(StringComparer.Ordinal);
    held.ExceptWith(proven);
    var wrong = held.Except(listed)
      .Select(key => $"{key} is not listed")
      .Concat(listed.Except(held).Select(key => $"{key} is listed"))
      .ToList();
    Assert.True(wrong.Count == 0, string.Join(", ", wrong));
  }

  /// <summary>Every history file, one theory case a file name.</summary>
  public static IEnumerable<object[]> Histories() =>
    Premise
      .NotEmpty(
        Directory.GetFiles(
          Path.Combine(RepoPaths.Mod("iiex"), "history"),
          "*.json"
        ),
        "history files"
      )
      .Order(StringComparer.Ordinal)
      .Select(file => new object[] { Path.GetFileName(file) });

  // Fails when a class of a full release has no save in that release's folder, or a class or key a development build
  // adds has none in its own, or a save names a class or a block the release did not hold (mutant: a class's file moved
  // out of its folder).
  [Theory]
  [MemberData(nameof(Histories))]
  public void Every_released_block_entity_has_a_save(string history) {
    ReleasedCodes.Snapshot released = Snapshot(history);
    string release = AlphaTrees.ReleaseOf(history);
    string? full = LastFull(
      history,
      Histories().Select(h => (string)h.Single())
    );

    Assert.Equal(
      [],
      Unsaved(
        released.TreeKeys,
        full == null ? null : Snapshot(full).TreeKeys,
        AlphaTrees.Keys(release)
      )
    );
    Assert.All(
      AlphaTrees.All.Where(s => s.Release == release),
      s => Assert.Contains(s.Block, released.BlockEntities[s.Class])
    );
  }

  private static ReleasedCodes.Snapshot Snapshot(string history) =>
    ReleasedCodes.Read(Path.Combine(RepoPaths.Mod("iiex"), "history", history));

  private const string Development = "-dev.";

  // The history file of the last full release before a development build; null for a full release, which is asked for
  // every class.
  private static string? LastFull(string history, IEnumerable<string> all) {
    static Version Of(string file) =>
      Version.Parse(AlphaTrees.ReleaseOf(file).Split('-')[1]);

    string release = AlphaTrees.ReleaseOf(history);
    return release.Contains(Development, StringComparison.Ordinal)
      ? all.Where(h =>
          AlphaTrees.ReleaseOf(h) != AlphaTrees.Alpha
          && !AlphaTrees
            .ReleaseOf(h)
            .Contains(Development, StringComparison.Ordinal)
          && Of(h) < Of(history)
        )
        .OrderBy(Of)
        .ThenBy(h => h, StringComparer.Ordinal)
        .LastOrDefault()
      : null;
  }

  // The classes with no save; beside a full release, the classes and the keys it lacks that no save holds.
  private static List<string> Unsaved(
    IReadOnlyDictionary<string, IReadOnlyList<string>> released,
    IReadOnlyDictionary<string, IReadOnlyList<string>>? full,
    IReadOnlyDictionary<string, IReadOnlyList<string>> saved
  ) =>
    [
      .. released
        .Keys.Where(c => full?.ContainsKey(c) != true && !saved.ContainsKey(c))
        .Concat(
          full == null
            ? []
            : released.SelectMany(c =>
              c.Value.Except(full.GetValueOrDefault(c.Key) ?? [])
                .Except(saved.GetValueOrDefault(c.Key) ?? [])
                .Select(key => $"{c.Key} {key}")
            )
        )
        .Order(StringComparer.Ordinal),
    ];

  // Fails when a full release is let off a save, or a development build off one the full release before it lacks
  // (mutants: Unsaved given the full release always; Unsaved reads no keys).
  [Theory]
  [InlineData("a_x-0.8.0.json", "", "New,Old")]
  [InlineData("a_x-0.8.0.json", "New", "Old")]
  [InlineData("a_x-0.8.0-dev.2.json", "", "New,New k:int,Old later:int")]
  [InlineData("a_x-0.8.0-dev.2.json", "New k:int", "Old later:int")]
  [InlineData("a_x-0.8.0-dev.2.json", "New k:int,Old later:int", "")]
  public void A_development_build_is_asked_for_what_the_last_full_release_lacks(
    string history,
    string saved,
    string missing
  ) {
    string[] all =
    [
      "alpha",
      "a_x-0.6.0.json",
      "a_x-0.7.0.json",
      "a_x-0.8.0-dev.1.json",
      "a_x-0.8.0-dev.2.json",
      "a_x-0.8.0.json",
      "a_x-0.9.0.json",
    ];
    string? full = LastFull(history, all);
    Assert.Equal(history.Contains("dev") ? "a_x-0.7.0.json" : null, full);

    Assert.Equal(
      missing,
      string.Join(
        ",",
        Unsaved(
          new Dictionary<string, IReadOnlyList<string>> {
            ["Old"] = ["k:int", "later:int"],
            ["New"] = ["k:int"],
          },
          full == null
            ? null
            : new Dictionary<string, IReadOnlyList<string>> {
              ["Old"] = ["k:int"],
            },
          saved
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Split(' '))
            .ToDictionary(s => s[0], s => (IReadOnlyList<string>)[.. s.Skip(1)])
        )
      )
    );
  }

  // Fails when Lost passes over a key gone, a value changed or an offset that names another cell.
  [Theory]
  [InlineData("cx:int cy:int cz:int", "", "")]
  [InlineData("temp:float", "", "temp:float 20 is gone")]
  [InlineData("", "temp:float=30", "temp:float was 20, now 30")]
  [InlineData("cx:int cy:int cz:int", "oy:int=0", "oy:int names 60, not 59")]
  [InlineData("cx:int cy:int cz:int oz:int", "", "cx:int 102 is gone")]
  [InlineData("ff_ports:intarray", "ff_portsOff:intarray=2,-1,1", "")]
  [InlineData(
    "ff_ports:intarray",
    "ff_portsOff:intarray=1,0,0",
    "ff_portsOff:intarray names 101,60,200, not 102,59,201"
  )]
  [InlineData(
    "tuyereN:string",
    "wildcards/tuyereNorth:string=iiex:cast-tuyere",
    ""
  )]
  [InlineData(
    "tuyereN:string",
    "",
    "wildcards/tuyereNorth:string does not name iiex:cast-tuyere"
  )]
  public void A_lost_value_is_named(string gone, string changed, string line) {
    var held = new Dictionary<string, string> {
      ["posx:int"] = "100",
      ["posy:int"] = "60",
      ["posz:int"] = "200",
      ["cx:int"] = "102",
      ["cy:int"] = "59",
      ["cz:int"] = "201",
      ["temp:float"] = "20",
      ["tuyereN:string"] = "cast",
      ["ff_ports:intarray"] = "102,59,201",
    };
    var written = new Dictionary<string, string>(held) {
      ["ox:int"] = "2",
      ["oy:int"] = "-1",
      ["oz:int"] = "1",
    };
    foreach (
      string key in gone.Split(' ', StringSplitOptions.RemoveEmptyEntries)
    )
      written.Remove(key);
    if (changed.Split('=') is [string at, string now])
      written[at] = now;

    Assert.Equal(line, Lost(held, written).FirstOrDefault() ?? "");
  }

  // Fails when an end that was not bare, or a flush bit, may change.
  [Theory]
  [InlineData("8", "1", 0)]
  [InlineData("8", "0", 0)]
  [InlineData("1", "0", 1)]
  [InlineData("2", "3", 1)]
  [InlineData("72", "8", 1)]
  public void Only_a_bare_shaft_end_is_drawn_anew(
    string held,
    string now,
    int lost
  ) =>
    Assert.Equal(
      lost,
      Lost(
        new Dictionary<string, string> { [ShaftEndsKey] = held },
        new Dictionary<string, string> { [ShaftEndsKey] = now }
      ).Count
    );

  // Fails when a coupling's lever may be lost with its second copy (mutant: the value is not compared).
  [Theory]
  [InlineData("True", 0)]
  [InlineData("False", 1)]
  [InlineData(null, 1)]
  public void A_lever_s_copy_goes_only_beside_the_lever(string? kept, int lost) {
    var held = new Dictionary<string, string> { [LeverCopy] = "True" };
    var written = new Dictionary<string, string>();
    if (kept != null)
      written[Lever] = kept;

    Assert.Equal(lost, Lost(held, written).Count);
  }

  // Fails when its keys may go from a main that holds or feeds something.
  [Theory]
  [InlineData("0", "0", 0)]
  [InlineData("390", "0", 3)]
  [InlineData("0", "2", 3)]
  public void An_empty_main_alone_goes(string volume, string feed, int lost) {
    var held = new Dictionary<string, string> {
      [MainVolume] = volume,
      ["openings:int"] = "3",
      ["feedPressure:float"] = feed,
    };

    Assert.Equal(lost, Lost(held, new Dictionary<string, string>()).Count);
  }

  // Fails when the slag hole's keys may go from any furnace, or a cupola's stage become any other.
  [Theory]
  [InlineData(true, "8", 0)]
  [InlineData(true, "9", 1)]
  [InlineData(false, "8", 3)]
  public void A_cupola_alone_loses_its_slag_hole(
    bool cupola,
    string stage,
    int lost
  ) {
    var held = new Dictionary<string, string> {
      [BuildStage] = "10",
      ["slagPlugged:bool"] = "True",
      [SlagHoleBrick] = "tier1",
    };
    var written = new Dictionary<string, string> { [BuildStage] = stage };

    Assert.Equal(lost, Lost(held, written, cupola).Count);
  }

  // Fails when a shaft top may stand on any stage after its load (mutant: the stage's name is not compared).
  [Theory]
  [InlineData("iiex:furnace-coldblasttop-e", "5", "door-shutter", 0)]
  [InlineData("iiex:furnace-coldblasttop-e", "5", "third-course", 1)]
  [InlineData("iiex:furnace-coldblasttop-e", "3", "door-shutter", 1)]
  [InlineData("iiex:furnace-cupolatop-e", "7", "charging-door", 0)]
  [InlineData("iiex:furnace-cupolahearth-e", "7", "charging-door", 1)]
  public void A_shaft_top_s_last_stage_alone_changes_its_number(
    string block,
    string number,
    string stage,
    int lost
  ) =>
    Assert.Equal(
      lost,
      Lost(
        new Dictionary<string, string> {
          ["blockCode:string"] = block,
          [BuildStage] = number,
        },
        new Dictionary<string, string> {
          ["blockCode:string"] = block,
          [BuildStage] = "4",
          [BuildStageName] = stage,
        }
      ).Count
    );

  private static readonly HashSet<string> InventedPlayers =
  [
    "",
    "Founder",
    "Moulder",
    "uid-of-the-founder",
    "uid-of-the-moulder",
  ];

  // A player's uid is 24 characters of base64. The middle of a default world is 512000.
  private const int FarthestInvented = 10000;

  private static IEnumerable<string> TakenFromAWorld(AlphaTrees.Saved save) {
    foreach (JProperty entry in save.Tree.Descendants().OfType<JProperty>()) {
      string name = entry.Name.Split(':')[0];
      if (entry.Value.Type == JTokenType.String) {
        string text = (string)entry.Value!;
        if (
          Regex.IsMatch(
            name,
            "uid|author|taker|completedBy|player|owner",
            RegexOptions.IgnoreCase
          ) && !InventedPlayers.Contains(text)
        )
          yield return $"{entry.Path} names a player";
        else if (Regex.IsMatch(text, "^[A-Za-z0-9+/]{24}$"))
          yield return $"{entry.Path} reads as a player uid";
      }
      if (
        Regex.IsMatch(name, "^pos[xyz]$|^c[xyz]$|^[xyz]$|[a-z][XYZ]$|^ff_p")
        && entry
          .Value.SelectTokens("$..*")
          .Append(entry.Value)
          .OfType<JValue>()
          .Any(v => Math.Abs((double)v) > FarthestInvented)
      )
        yield return $"{entry.Path} is a place in a world";
    }
  }

  // Fails when a save is copied from a played world: a player's name, a uid under any key, or a place
  // near the middle of the map.
  [Fact]
  public void No_save_is_taken_from_a_world() =>
    Assert.Empty(
      AlphaTrees.All.SelectMany(s =>
        TakenFromAWorld(s).Select(line => $"{s.Name}: {line}")
      )
    );
}
