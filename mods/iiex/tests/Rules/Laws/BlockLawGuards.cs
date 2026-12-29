using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Energy.Belts;
using IronIndustryExpanded.Networks.Energy.Shafts;
using IronIndustryExpanded.Networks.Energy.Shafts.Gears;
using IronIndustryExpanded.Networks.Energy.Wheels.BreastWheel;
using IronIndustryExpanded.Networks.Molten.Ladles;
using IronIndustryExpanded.Recipes;
using IronIndustryExpanded.Structures.CastIron.Stairs;
using IronIndustryExpanded.Structures.Crafting.Ledger;
using IronIndustryExpanded.Structures.Crafting.OfficeTable;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Charging;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using Newtonsoft.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>Every iiex block under <see cref="BlockLaws"/>: placement, break, control, multiblock,
/// megablock, draw, drive, facing, info, reload, neighbour, network, network port, interaction and container, the last
/// two also over each formed structure, each law's counts and findings printed and judged against
/// its allowed list and its known list, <c>block-law-known.json</c>.</summary>
[GuardOf(typeof(BlockLaws), nameof(BlockLaws.Run))]
[Collection(HarmonyCollection.Name)]
public class BlockLawGuards(ITestOutputHelper output) {
  internal static readonly Lazy<IExDef[]> Defs = new(() => {
    var defs = DefinitionGoldens.CollectOwned(
      "iiex",
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    Premise.Covers(defs.Select(DefinitionGoldens.RelativePath), "iiex");
    foreach (ExBlockDef wheel in defs.OfType<ExBlockDef>())
      if ((string?)wheel.ToJson()["class"] == "iiex.BlockBreastWheel")
        wheel.SkipVariants([
          .. RecipeIngredients
            .Bricks.Skip(1)
            .Select(brick => $"mpenergy-breastwheel*-*-{brick}-*"),
        ]);
    return [.. defs];
  });

  private static readonly ConcurrentDictionary<
    string,
    Lazy<BlockLaws.Law>
  > Laws = new();

  private static BlockLaws.Law LawOf(string law) =>
    Laws.GetOrAdd(
      law,
      name => new Lazy<BlockLaws.Law>(() => RunLaw(name))
    ).Value;

  internal static readonly Assembly[] Assemblies =
  [
    typeof(BlockStructureFiller).Assembly,
    typeof(IndustryModule).Assembly,
    typeof(IronIndustryExpandedModSystem).Assembly,
  ];

  /// <summary>One law over some of the family's blocks, every item of the family defined beside them.</summary>
  /// <param name="law">The law's name, as <see cref="Judge"/> takes it.</param>
  /// <param name="defs">The definitions judged, as their files lie under the blocktypes: <c>forming/shaper</c>.</param>
  internal static BlockLaws.Law Walk(string law, params string[] defs) {
    IExDef[] some =
    [
      .. Defs.Value.Where(def =>
        def is not ExBlockDef
        || defs.Any(path =>
          DefinitionGoldens
            .RelativePath(def)
            .EndsWith($"blocktypes/{path}.json")
        )
      ),
    ];
    Assert.Equal(defs.Length, some.OfType<ExBlockDef>().Count());
    BlockLaws.Law result = RunLaw(law, some);
    Assert.True(
      result.Cases > 0 || result.Structures.Count > 0,
      $"the {law} law ran no case over these blocks"
    );
    return result;
  }

  /// <summary>The findings of a law over some of the family's blocks, every item of the family defined beside them, that
  /// neither list of the law names, a mirrored puddling part's in its twin's words.</summary>
  /// <param name="law">The law's name, as <see cref="Judge"/> takes it.</param>
  /// <param name="defs">The definitions judged, as their files lie under the blocktypes: <c>forming/shaper</c>.</param>
  internal static string[] Unlisted(string law, params string[] defs) {
    BlockLaws.Law result = Walk(law, defs);
    Dictionary<string, string> allowed = Allowed.GetValueOrDefault(law) ?? [];
    Dictionary<string, string> known = Known.GetValueOrDefault(law) ?? [];
    HashSet<string> listed = [.. allowed.Keys.Select(Unstaged)];
    return
    [
      .. result
        .Findings.Select(MirrorTwins.Of)
        .Where(finding =>
          !listed.Contains(Unstaged(finding))
          && !allowed.ContainsKey(BlockLaws.CodeOf(finding))
          && !known.ContainsKey(BlockLaws.CodeOf(finding))
        ),
    ];
  }

  private static BlockLaws.Law RunLaw(string law, IExDef[]? defs = null) {
    BlockLaws.Law result;
    if (law == "help") {
      TestLang.Init();
      Lang.AvailableLanguages.TryGetValue(
        "en",
        out ITranslationService? before
      );
      Lang.AvailableLanguages["en"] = StatusLawGuards.IiexLang();
      try {
        result = RunNamed(law, defs ?? Defs.Value);
      } finally {
        if (before != null)
          Lang.AvailableLanguages["en"] = before;
      }
    } else if (law == "break")
      result = WithOldTops(() => RunNamed(law, defs ?? Defs.Value));
    else
      result = RunNamed(law, defs ?? Defs.Value);
    return law switch {
      "placement" => WithShaftsSupported(result),
      "facing" or "draw" => result with {
        Findings = [.. result.Findings.Where(f => !IsPortLipAlone(f))],
      },
      _ => result,
    };
  }

  // The machines whose main shaft ports the motion layer draws, and how many each has.
  private static readonly Dictionary<string, int> MainShaftPorts = new() {
    ["forming-bellyhelve"] = 2,
    ["forming-boltcutter"] = 1,
    ["forming-drillingpress"] = 1,
    ["forming-nailcutter"] = 1,
    ["forming-nailcuttermirror"] = 1,
    ["forming-riveter"] = 2,
    ["forming-rollingmill"] = 2,
    ["forming-shaper"] = 1,
    ["forming-shapermirror"] = 1,
    ["forming-shear"] = 2,
    ["forming-shearmirror"] = 2,
    ["mpenergy-breastwheel-large-black"] = 1,
    ["mpenergy-breastwheel-normal-black"] = 1,
    ["mpenergy-breastwheelmirror-large-black"] = 1,
    ["mpenergy-breastwheelmirror-normal-black"] = 1,
    ["mpenergy-disengagingcoupling"] = 2,
    ["mpenergy-flywheel-large"] = 2,
    ["mpenergy-flywheel-normal"] = 2,
    ["mpenergy-takeoff"] = 2,
  };

  // The machines whose lip stands wholly past the port's face, the shaft against it drawing its end as much shorter:
  // the vertices past the cell and those that change with the facing.
  private static readonly Dictionary<
    string,
    (int Past, int Turned)
  > FlushPorts = new() {
    ["forming-lathe"] = (156, 240),
    ["forming-lathemirror"] = (156, 240),
  };

  // A port shows the lip half its world face leaves to the shaft cell there, so it changes halves with the facing.
  private static readonly Regex TurnedLip = new(
    @"^iiex:([a-z-]+)-[esw](?:-(?:drawn|mirror))? (?:placed|formed|stage \d+) does not turn with its facing: .* "
      + @"\((\d+) of \d+ vertices apart by up to 0\.21869\) where "
  );

  // The half laps the neighbouring main 3 voxels past the port's cell.
  private static readonly Regex LappingLip = new(
    @"^iiex:([a-z-]+)-(?:[nesw]|ns|we)(?:-(?:drawn|mirror))? (?:placed|formed|stage \d+) draws (\d+) of \d+ vertices "
      + @"outside its footprint, up to 0\.(19|38) blocks beyond, "
  );

  // Whether the lip halves at a machine's ports are all a finding of the facing or the draw law names: 228 vertices
  // of the two halves at each port, 60 to 66 of one half past the cell.
  private static bool IsPortLipAlone(string finding) {
    Match turned = TurnedLip.Match(finding),
      lapping = LappingLip.Match(finding);
    Match lip = turned.Success ? turned : lapping;
    if (!lip.Success)
      return false;
    int vertices = int.Parse(lip.Groups[2].Value);
    bool far = lapping.Success && lapping.Groups[3].Value == "38";
    if (
      FlushPorts.TryGetValue(
        lip.Groups[1].Value,
        out (int Past, int Turned) flush
      )
    )
      return turned.Success
        ? vertices == flush.Turned
        : far && vertices == flush.Past;
    if (far || !MainShaftPorts.TryGetValue(lip.Groups[1].Value, out int ports))
      return false;
    return turned.Success
      ? vertices == 228 * ports
      : vertices >= 60 * ports && vertices <= 66 * ports;
  }

  // Fails when a finding that names more than a port's lip, or a machine without one, is passed over.
  [Theory]
  [InlineData(
    "iiex:forming-shear-e stage 1 does not turn with its facing: it draws 0..1 (456 of 10800 vertices apart by up to 0.21869) where iiex:forming-shear-n turned 270 degrees draws 0..1",
    true
  )]
  [InlineData(
    "iiex:forming-shear-e stage 1 does not turn with its facing: it draws 0..1 (462 of 10800 vertices apart by up to 0.21869) where iiex:forming-shear-n turned 270 degrees draws 0..1",
    false
  )]
  [InlineData(
    "iiex:forming-shear-e stage 1 does not turn with its facing: it draws 0..1 (456 of 10800 vertices apart by up to 0.5) where iiex:forming-shear-n turned 270 degrees draws 0..1",
    false
  )]
  [InlineData(
    "iiex:forming-planer-e stage 1 does not turn with its facing: it draws 0..1 (228 of 10800 vertices apart by up to 0.21869) where iiex:forming-planer-n turned 270 degrees draws 0..1",
    false
  )]
  [InlineData(
    "iiex:forming-shear-n stage 1 draws 120 of 10800 vertices outside its footprint, up to 0.19 blocks beyond, bounds 0..1",
    true
  )]
  [InlineData(
    "iiex:forming-lathe-n stage 2 draws 156 of 14088 vertices outside its footprint, up to 0.38 blocks beyond, bounds 0..1",
    true
  )]
  [InlineData(
    "iiex:forming-lathe-n stage 2 draws 160 of 14088 vertices outside its footprint, up to 0.38 blocks beyond, bounds 0..1",
    false
  )]
  [InlineData(
    "iiex:forming-shear-n stage 1 draws 120 of 10800 vertices outside its footprint, up to 0.38 blocks beyond, bounds 0..1",
    false
  )]
  [InlineData(
    "iiex:mpenergy-disengagingcoupling-e-mirror placed draws 120 of 6024 vertices outside its footprint, up to 0.19 blocks beyond, bounds 0..1",
    true
  )]
  [InlineData(
    "iiex:mpenergy-flywheel-normal-ns stage 1 draws 120 of 5256 vertices outside its footprint, up to 0.19 blocks beyond, bounds 0..1",
    true
  )]
  [InlineData(
    "iiex:forming-shear-n stage 1 draws 144 of 10800 vertices outside its footprint, up to 0.19 blocks beyond, bounds 0..1",
    false
  )]
  [InlineData(
    "iiex:forming-shear-n stage 1 draws 120 of 10800 vertices outside its footprint, up to 0.25 blocks beyond, bounds 0..1",
    false
  )]
  public void Only_a_ports_lip_is_passed_over(string finding, bool lip) =>
    Assert.Equal(lip, IsPortLipAlone(finding));

  // A break run at a whole salvage share, where the excuse for an old table's top is exact.
  private static BlockLaws.Law WithOldTops(Func<BlockLaws.Law> run) {
    Dictionary<string, Func<float>> ratios = BrokenDropsRatios();
    bool registered = ratios.TryGetValue("iiex", out Func<float>? before);
    ratios["iiex"] = () => 1f;
    try {
      BlockLaws.Law result = run();
      return result with {
        Findings = [.. result.Findings.Where(f => !IsOldTopAlone(f))],
      };
    } finally {
      if (registered)
        ratios["iiex"] = before!;
      else
        ratios.Remove("iiex");
    }
  }

  internal static Dictionary<string, Func<float>> BrokenDropsRatios() =>
    (Dictionary<string, Func<float>>)
      typeof(ExRccSettings)
        .GetField(
          "_brokenDropsRatios",
          BindingFlags.NonPublic | BindingFlags.Static
        )!
        .GetValue(null)!;

  // An old design table or ledger also drops the top its frame holds: exactly one iron nails and four planks
  // over what the law counts.
  private static readonly Regex OldTop = new(
    @"^iiex:crafting-(?:designtable|ledger)-[nesw] .* dropped "
      + @"game:metalnailsandstrips-iron x(\d+) \(expected: (\d+)\.\.\2\), "
      + @"game:plank-[a-z]+ x(\d+) \(expected: (\d+)\.\.\4\)$"
  );

  private static bool IsOldTopAlone(string finding) {
    Match top = OldTop.Match(finding);
    int Over(int got, int counted) =>
      int.Parse(top.Groups[got].Value) - int.Parse(top.Groups[counted].Value);
    return top.Success && Over(1, 2) == 1 && Over(3, 4) == 4;
  }

  private static BlockLaws.Law RunNamed(string law, IExDef[] defs) =>
    law == "facing"
      ? FacingLaw.Run("iiex", defs, Assemblies, Prepare, FacingStates)
    : law == "drive"
      ? DriveLaw.Run("iiex", defs, Assemblies, Prepare, DriveStates, MainShaft)
    : law == "box purpose"
      ? BoxPurposeLaw.Run("iiex", defs, Assemblies, Prepare, BoxStates)
    : BlockLaws.Run(
      "iiex",
      defs,
      Assemblies,
      law == "break" ? PrepareBreaks(defs.OfType<ExBlockDef>()) : Prepare,
      BlockLaws.GroupsFor(
        Environment.ProcessorCount,
        BlockLaws.FreeMemoryBytes()
      ),
      [law]
    )[law];

  // A finished table's break reads the bare table's stages, and the game always holds that block.
  private static Action<TestWorld> PrepareBreaks(IEnumerable<ExBlockDef> broken) {
    ExBlockDef table = Defs
      .Value.OfType<ExBlockDef>()
      .Single(def => TypeOf(def) == "iiex:crafting-officetable");
    if (broken.Contains(table))
      return Prepare;
    return world => {
      Prepare(world);
      world.DefineBlock(
        table,
        DefinitionCodes
          .Expand(table)
          .Single(v => v.Code == "iiex:" + BlockCandleCounter.DropCode)
      );
    };
  }

  /// <summary>The states the box purpose law tries a mute control box in: a ladle holding liquid metal, whose
  /// vessel answers no click while empty.</summary>
  private static IEnumerable<FacingLaw.State> BoxStates(Block block) {
    if (block is BlockLadle)
      yield return new FacingLaw.State(
        "holding liquid metal",
        (world, entity) => {
          var iron = new ItemStack(
            world.World.GetItem(new AssetLocation("game:ingot-iron"))
              ?? world.RegisterItem("game:ingot-iron")
          );
          if (((BlockEntityLadle)entity).Receive(iron, 1000, 1600f) == 0)
            throw new InvalidOperationException("the ladle took no metal");
        }
      );
  }

  /// <summary>The main shaft the drive law stands against a port on <paramref name="axis"/>.</summary>
  private static AssetLocation MainShaft(EnumAxis axis) =>
    new(
      "iiex:mpenergy-shaft-main-"
        + axis switch {
          EnumAxis.X => "we",
          EnumAxis.Y => "ud",
          _ => "ns",
        }
    );

  /// <summary>The states the drive law walks a block in beside built: a rolling mill fitted with the flat roll set,
  /// whose cycle runs only while a set is fitted.</summary>
  private static IEnumerable<FacingLaw.State> DriveStates(Block block) {
    if (block is BlockRollingMill)
      yield return new FacingLaw.State(
        "fitted with flat rolls",
        (world, entity) => {
          if (
            !((BlockEntityRollingMill)entity).TryFitRollSet(
              new ItemStack(
                world.World.GetItem(new AssetLocation("iiex:rollset-flat"))
              ),
              out _
            )
          )
            throw new InvalidOperationException(
              "the flat roll set was not fitted"
            );
        }
      );
  }

  /// <summary>The states the facing law draws a block in beside placed and its paid stages: a placed charging box
  /// holding coke, as a stocked hand leaves it.</summary>
  private static IEnumerable<FacingLaw.State> FacingStates(Block block) {
    if (block is BlockChargingBoxPlaced)
      yield return new FacingLaw.State(
        "loaded with coke",
        (world, entity) => {
          var box = new ItemStack(
            world.World.GetItem(new AssetLocation("iiex:chargingbox"))
          );
          ItemChargingBox.Fill(
            world.World,
            box,
            new DummySlot(
              new ItemStack(
                world.World.GetItem(new AssetLocation("game:coke")),
                5
              )
            ),
            out string? failure
          );
          if (ItemChargingBox.LoadOf(world.World, box) == null)
            throw new InvalidOperationException(
              $"coke filled no charging box ({failure})"
            );
          ((BlockEntityChargingBoxPlaced)entity).Set(box);
          ((BlockChargingBoxPlaced)entity.Block).ShowLoad(
            world.World,
            entity.Pos,
            box
          );
        }
      );
  }

  /// <summary><paramref name="corpus"/> with the main shaft findings replaced by those of a second
  /// placement run, whose every case cell has a solid floor under it and, to its north, two main shafts
  /// each on a floor of its own: the span rule refuses a shaft over open air, and a shaft line needs
  /// two carrying points.</summary>
  private static BlockLaws.Law WithShaftsSupported(BlockLaws.Law corpus) {
    using TestWorld world = BlockLaws.Stand(
      Defs.Value.OfType<ExBlockDef>()
        .Where(def =>
          (string?)def.ToJson()["class"]
            is "iiex.BlockCastIronShaft"
              or "iiex.BlockCastIronPulleyShaft"
              or "iiex.BlockCastIronLineGearShaft"
        ),
      Assemblies,
      Prepare
    );
    Block[] shafts =
    [
      .. world.World.Blocks.Where(block => block is BlockCastIronShaft),
    ];
    Block beside = world.World.GetBlock(
      new AssetLocation("iiex:mpenergy-shaft-main-ns")
    )!;
    Block floor = BlockLaws.Solid(world);
    var sites = new BlockLaws.Sites();
    // Six stands against six faces for each variant, at least the cells the law takes.
    for (int i = 0; i < 36 * shafts.Length; i++) {
      BlockPos at = sites.Next();
      BlockPos north = at.AddCopy(BlockFacing.NORTH);
      world.Place(at.DownCopy(), floor);
      world.Place(north.DownCopy(), floor);
      world.Place(north, beside);
      BlockPos far = north.AddCopy(BlockFacing.NORTH);
      world.Place(far.DownCopy(), floor);
      world.Place(far, beside);
    }
    HashSet<string> codes = [.. shafts.Select(block => block.Code.ToString())];
    return corpus with {
      Findings =
      [
        .. corpus.Findings.Where(f => !codes.Contains(BlockLaws.CodeOf(f))),
        .. PlacementLaw.Run(world, "iiex").Findings,
      ],
    };
  }

  internal static void Prepare(TestWorld world) {
    world.FinishStructure = anchor => {
      if (anchor is BlockEntityBlastFurnaceCold hearth)
        FurnaceLayoutRig.BandHearth(hearth);
    };
    foreach (
      string tool in new[]
      {
        "game:chisel-iron",
        "game:crowbar-iron",
        "game:hammer-iron",
        "iiex:trowel-iron",
      }
    ) {
      var item = world.RegisterItem(tool);
      item.Durability = 1000;
      if (tool is "game:hammer-iron" or "iiex:trowel-iron")
        item.StorageFlags |= EnumItemStorageFlags.Offhand;
    }
    // Both keep the tools of the first world whose help was read in the process.
    CrowbarHold.ResetForWorld();
    MoltenChisel.ResetForWorld();
    // The joint fasteners: a hand-assembled placement takes one from the hotbar.
    world.RegisterItem("iiex:bolt");
    world.RegisterItem("iiex:shaftkey");
    // What a raking railing drops.
    world.RegisterItem(BlockCastIronStairs.RailingCode);
    // What the ledger's first stage is paid in, and what a ledger with no stored book gives back.
    world.RegisterItem("game:book-normal-gray");
    world.RegisterItem(ItemOrderBook.DefaultPaid);
    // What a struck centring returns, and the planks and nails of an old table's top.
    world.RegisterItem("game:plank-oak");
    world.RegisterItem("game:metalnailsandstrips-iron");
    world.Register(
      new ItemWrench {
        Code = new AssetLocation("game:wrench-iron"),
        ItemId = world.RegisterItem("game:wrench-iron").ItemId,
        Durability = 1000,
        StorageFlags =
          EnumItemStorageFlags.General | EnumItemStorageFlags.Offhand,
      }
    );
    int plainId = 3_000_000;
    // Stone and sand stages name no variant, so the world holds one of each.
    world.RegisterItem("game:stone-granite");
    world.Register(
      TestBlocks.Configure(new Block(), "game:sand-granite", plainId++)
    );
    foreach (string brick in BandedBrick.Bricks)
      world.Register(
        TestBlocks.Configure(
          new Block(),
          BandedBrick.PlacedCode(brick),
          plainId++
        )
      );
    IndustryModule.RegisterNetworkTypes(world.Networks);
    // The benches, the shear, the vice and the horn read what they take from the job files.
    BenchJobs.SeedShared();
    SeamLumpItems.Register(world);
    world.Mods.Register(new RecipeRegistrySystem());
    world.Mods.Register(
      new SurvivalCoreSystem {
        metalsByCode = new() {
          ["iron"] = new() { Code = new AssetLocation("iron"), Tier = 3 },
          ["meteoriciron"] = new() {
            Code = new AssetLocation("meteoriciron"),
            Tier = 3,
          },
          ["steel"] = new() { Code = new AssetLocation("steel"), Tier = 4 },
        },
      }
    );
  }

  private const string TwinTubDropsItself =
    "the blower keeps its self-drop, the grid-crafted frame, beside the "
    + "leather its paid stage refunds";

  private const string HearthDropsItself =
    "the hearth keeps its self-drop, the placed kit, beside the plates, bricks and "
    + "casing its paid stages refund";

  private const string CupolaHearthDropsItself =
    "the hearth part returns its bill, the placed kit beside the stages it was paid "
    + "(settled 2026-11-22)";

  private const string ColdBlastHearthDropsItself =
    "the hearth part returns its bill, the placed kit beside the stages it "
    + "was paid (settled 2026-11-22)";

  private const string ColdBlastTopDropsItself =
    "the top part returns its bill, the placed kit beside the stages it was paid";

  private const string CupolaTopDropsItself =
    "the top part returns its bill, the placed kit beside the stages it was paid "
    + "(settled 2026-11-22)";

  private const string FireboxDropsItself =
    "the firebox keeps its self-drop, the placed part, beside the bricks, castings and "
    + "bolts its paid stages refund";

  private const string PuddlingTopDropsItself =
    "the chimney top keeps its self-drop, the placed casting, beside the bolts, plate, lever and link its paid stages refund";

  private const string PuddlingPullDropsItself =
    "the pull keeps its self-drop, the placed casing plates, beside the parts its paid stages refund";

  private const string RoofDropsItself =
    "the roof keeps its self-drop, the placed part, beside the bricks its paid stages "
    + "refund, as the hearth does";

  private const string HollowFireDropsItself =
    "the fire keeps its self-drop, the placed kit, beside the castings and parts its paid stages refund";

  private const string NailMachineDropsItself =
    "the machine keeps its self-drop, the frame, beside the castings and parts its paid stages refund";

  private const string BoltCutterDropsItself =
    "the bench keeps its self-drop, the frame, beside the castings and parts its paid stages refund";

  private const string RivetMachineDropsItself =
    "the bench keeps its self-drop, the frame, beside the castings and parts its paid stages refund";

  private const string WorkbenchDropsItself =
    "the bench keeps its self-drop, the grid-crafted frame, beside the planks, bolt "
    + "and vice its paid stages refund";

  private const string OfficeTableDropsItself =
    "the table keeps its self-drop, the grid-crafted frame, beside the planks and "
    + "nails its top refunds";

  private const string FlywheelRefundsShaft =
    "the axle stage pays a main shaft block, which the law reads as the "
    + "wheel's own code because both are blocktype mpenergy; the wheel also keeps its self-drop, the placed kit";

  private const string BreastWheelRefundsShaft =
    "the axle stage pays main shaft blocks, which the law reads as the wheel's own "
    + "code because both are blocktype mpenergy; the wheel itself drops nothing";

  private const string TakeoffRefundsShaft =
    "the stage-5 and stage-7 shafts are paid as main shaft blocks, "
    + "which the law reads as the take-off's own code because both are blocktype mpenergy; the take-off also keeps its self-drop, the placed kit";

  private const string ShearDropsItself =
    "the shear keeps its self-drop, the grid-crafted frame, beside the bearings, shaft "
    + "and cutter its paid stages refund";

  private const string LatheDropsItself =
    "the lathe keeps its self-drop, the grid-crafted frame, beside the castings, shafts "
    + "and gears its paid stages refund";

  private const string ShaperDropsItself =
    "the shaper keeps its self-drop, the workbench-crafted frame, beside the parts its paid stages refund";

  private const string DrillingPressDropsItself =
    "the press keeps its self-drop, the workbench-crafted frame, beside the parts its paid stages refund";

  private const string RollingMillDropsItself =
    "the mill keeps its self-drop, the grid-crafted frame, beside the parts its paid stages refund";

  private const string BellyHelveDropsItself =
    "the helve keeps its self-drop, the placed kit, beside the castings and parts its paid stages refund";

  private const string LadleDropsItself =
    "the ladle keeps its self-drop, the placed kit, beside the parts its paid stages refund";

  private const string LadleSupportDropsItself =
    "the support keeps its self-drop, the placed kit, and the metal of a solidified launder beside the parts its paid stages refund; "
    + "its class sets the drops itself, so the law expects it to drop nothing";

  private const string BeddingFloorDropsItself =
    "the floor keeps its self-drop, the placed kit, beside the bricks or planks its paid stage refunds";

  private const string LongFlaskCopeFillers =
    "fitting places 24 fillers, so an unfitted flask raises 7 of its 31 cells";

  private const string MainShaftTurns =
    "the barrel and the lap cut and key each end shows turn in exlib's BEBehaviorTurningParts on the run's angle, so the chunk mesh of an unsheared cell holds nothing";

  /// <summary>Law, then the whole finding line, and why the finding stands.</summary>
  private static readonly Dictionary<
    string,
    Dictionary<string, string>
  > Allowed = new() {
    ["placement"] = new Dictionary<string, string> {
      [
        "iiex:molten-ladlesupport-n lands from no stand against no face (refused: "
          + "iiex-ladlesupport-needladle)"
      ] =
        "a support refuses every placement not made through a ladle; the law's "
        + "stands are fresh cells with no ladle",
      [
        "iiex:pipe-fluidintake-n lands from no stand against no face (refused: "
          + "no candidate)"
      ] =
        "the intake offers no fixing unless the fluid below is water; the law "
        + "stands none",
      [
        "iiex:casting-sandbed-n lands from no stand against no face (refused: "
          + "iiex-castingbed-needpit)"
      ] =
        "the bed is refused unless placed in its dug pit; the law's stands are fresh "
        + "cells with no pit",
      [
        "iiex:casting-floorflask-floor-n lands from no stand against no face (refused: "
          + "iiex-flaskpit-badpit)"
      ] =
        "the flask is refused unless placed in its dug pit; the law's stands are fresh "
        + "cells with no pit",
      [
        "iiex:castiron-bracket-n lands from no stand against no face (refused: "
          + "no candidate)"
      ] =
        "the handler offers no facing without a wall behind it "
        + "(Allows); the law's stands are fresh cells with no wall",
      [
        "iiex:casting-floorflask-pit-n lands from no stand against no face (refused: "
          + "iiex-flaskpit-badpit)"
      ] =
        "the flask is refused unless placed in its dug pit; the law's stands are fresh "
        + "cells with no pit",
    }
      .Concat(
        new[]
        {
          "fire",
          "black",
          "brown",
          "cream",
          "gray",
          "orange",
          "red",
          "tan",
        }.ToDictionary(
          brick =>
            $"iiex:molten-canal-slope-{brick}-n lands from no stand against no face (refused: "
            + "no candidate)",
          _ =>
            "a slope with nothing to continue is refused, and the law "
            + "stands none"
        )
      )
      .ToDictionary(pair => pair.Key, pair => pair.Value),
    ["interaction"] = new Dictionary<string, string> {
      [
        "iiex:castanvil-bare clicked on its cell with iiex:hammer-cruciblesteel, which its help names for "
          + "\"iiex:blockhelp-castanvil-drive\", and the click was refused"
      ] =
        "the key is driven only with a plate seated and a key loose, and "
        + "the law stands neither",
    }
      .Concat(
        new[] { "iron", "meteoriciron", "steel" }.ToDictionary(
          face =>
            $"iiex:castanvil-{face} clicked on its cell with iiex:stock-bloompile2 and sneak held, which its help names for "
            + "\"blockhelp-anvil-placeworkable\", and the click was refused",
          _ =>
            "a faced anvil lists work as vanilla's anvil does, by tier, and a cold "
            + "stack is refused there as here"
        )
      )
      .Concat(
        (
          from brick in FlaskColours
          from side in new[] { "n", "e", "s", "w" }
          select $"iiex:molten-canal-tap-{brick}-{side}"
        ).ToDictionary(
          code =>
            $"{code} clicked on its cell with iiex:molten-shankladle-riveted-wet-n, which its help names for "
            + "\"iiex:blockhelp-tap-placecontent\", and the click was refused",
          _ =>
            "the tap refuses a wet ladle (iiex-ladlewet), and the guard clicks with the wet one "
            + "its help names first"
        )
      )
      .ToDictionary(pair => pair.Key, pair => pair.Value),
    ["multiblock layout"] = new[] { "coldblasttop", "cupolatop" }
      .SelectMany(top =>
        new[] { "n", "e", "s", "w" }.Select(side =>
          $"iiex:furnace-{top}-{side}"
        )
      )
      .ToDictionary(
        code =>
          $"{code} has a multiblock layout and its BlockEntityTunnelDoor does not check it",
        _ =>
          "a hearth top carries its furnace's layout for the outline alone; the hearth below "
          + "checks it"
      ),
    ["megablock"] = new[] { "n", "e", "s", "w" }
      .ToDictionary(
        side =>
          $"iiex:crafting-workbench-{side} placed raised 1 of its 4 filler cells",
        _ =>
          "the vice's three cells are claimed only once it is fitted; an unfitted "
          + "bench raises one filler"
      )
      .Concat(
        (
          from brick in new[]
          {
            "fire",
            "black",
            "brown",
            "cream",
            "gray",
            "orange",
            "red",
            "tan",
          }
          from side in new[] { "n", "e", "s", "w" }
          select $"iiex:casting-longflask-{brick}-{side} placed raised 19 of its 34 filler cells"
        ).ToDictionary(line => line, _ => LongFlaskCopeFillers)
      )
      .ToDictionary(pair => pair.Key, pair => pair.Value),
    ["control"] = new[] { "n", "e", "s", "w" }
      .ToDictionary(
        side =>
          $"iiex:forming-bellyhelve-{side} has a control box over another control or the body in cells: (0, 1, -1)",
        _ =>
          "the prop handle has a box in each position, out and propped, in one cell; the "
          + "block hides the box of the position the prop is not in"
      )
      .Concat(
        new[] { "n", "e", "s", "w" }.ToDictionary(
          side =>
            $"iiex:furnace-cupolahearth-{side} has a control box over another control or the body in cells: (-1, 1, 0)",
          _ =>
            "the iron tap is one box, over the hearth body of its own cell and reaching into the neighbour cell"
        )
      )
      .Concat(
        new[] { "n", "e", "s", "w" }.ToDictionary(
          orientation =>
            $"iiex:forming-shear-{orientation} has a control box over another control or the body in cells: (-2, 0, 0), (-1, 0, 0)",
          _ =>
            "the nest box reaches down over the frame body below it in both blade cells"
        )
      )
      .Concat(
        new[] { "n", "e", "s", "w" }.ToDictionary(
          orientation =>
            $"iiex:forming-shearmirror-{orientation} has a control box over another control or the body in cells: (2, 0, 0), (1, 0, 0)",
          _ =>
            "the nest box reaches down over the frame body below it in both blade cells"
        )
      )
      .Concat(
        new[] { "n", "e", "s", "w" }.ToDictionary(
          side =>
            $"iiex:forming-nailcutter-{side} has a control box over another control or the body in cells: principal, (0, 1, 0)",
          _ => PinnedOverBody
        )
      )
      .Concat(
        new[] { "n", "e", "s", "w" }.ToDictionary(
          side =>
            $"iiex:forming-nailcuttermirror-{side} has a control box over another control or the body in cells: principal, (0, 1, 0)",
          _ => PinnedOverBody
        )
      )
      .Concat(
        new[] { "n", "e", "s", "w" }.ToDictionary(
          side =>
            $"iiex:forming-lathe-{side} has a control box over another control or the body in cells: (-3, 0, 0), (-2, 0, 0)",
          _ => PinnedOverBody
        )
      )
      .Concat(
        new[] { "n", "e", "s", "w" }.ToDictionary(
          side =>
            $"iiex:forming-lathemirror-{side} has a control box over another control or the body in cells: (3, 0, 0), (2, 0, 0)",
          _ => PinnedOverBody
        )
      )
      .Concat(
        new[] { "n", "e", "s", "w" }.ToDictionary(
          side =>
            $"iiex:molten-ladle-{side} has a control box over another control or the body in cells: (0, 0, -1), (0, 0, 1)",
          _ => PinnedOverBody
        )
      )
      .Concat(
        new[] { "ns", "we" }.ToDictionary(
          side =>
            $"iiex:mpenergy-flywheel-normal-{side} has a control box over another control or the body in cells: (0, 1, 0)",
          _ => PinnedOverBody
        )
      )
      .Concat(
        Owned(
          PinnedOverBody,
          Sides(
              "iiex:furnace-hollowfire",
              "has a control box over another control or the body in cells: (-1, 1, 1), (1, 1, 1)"
            )
            .Concat(
              Sides(
                "iiex:mpenergy-breastwheel-normal-black",
                "has a control box over another control or the body in cells: (3, 3, 0), (3, 4, 0)"
              )
            )
            .Concat(
              Sides(
                "iiex:mpenergy-breastwheel-large-black",
                "has a control box over another control or the body in cells: (4, 5, 1), (4, 6, 1)"
              )
            )
            .Concat(
              Sides(
                "iiex:mpenergy-breastwheelmirror-normal-black",
                "has a control box over another control or the body in cells: (3, 3, 0), (3, 4, 0)"
              )
            )
            .Concat(
              Sides(
                "iiex:mpenergy-breastwheelmirror-large-black",
                "has a control box over another control or the body in cells: (4, 5, -1), (4, 6, -1)"
              )
            )
            .Concat(
              Sides(
                "iiex:furnace-twintubblower",
                "has a control box over another control or the body in cells: principal, (0, 0, -2), (1, 0, -2), (0, 0, -1), (1, 0, -1), (1, 0, 0), (0, 0, 1), (1, 0, 1), (0, 1, -2), (1, 1, -2), (0, 1, -1), (1, 1, -1), (0, 1, 0), (1, 1, 0), (0, 1, 1), (1, 1, 1), (0, 2, -2), (1, 2, -2), (0, 2, -1), (1, 2, -1), (0, 2, 0), (1, 2, 0), (0, 2, 1), (1, 2, 1), (0, 3, -2), (1, 3, -2), (0, 3, -1), (1, 3, -1), (0, 3, 0), (1, 3, 0), (0, 3, 1), (1, 3, 1), (0, 4, -2), (1, 4, -2), (0, 4, -1), (1, 4, -1), (0, 4, 0), (1, 4, 0)"
              )
            )
            .Concat(
              Sides(
                "iiex:furnace-twintubblowermirror",
                "has a control box over another control or the body in cells: principal, (0, 0, -2), (-1, 0, -2), (0, 0, -1), (-1, 0, -1), (-1, 0, 0), (0, 0, 1), (-1, 0, 1), (0, 1, -2), (-1, 1, -2), (0, 1, -1), (-1, 1, -1), (0, 1, 0), (-1, 1, 0), (0, 1, 1), (-1, 1, 1), (0, 2, -2), (-1, 2, -2), (0, 2, -1), (-1, 2, -1), (0, 2, 0), (-1, 2, 0), (0, 2, 1), (-1, 2, 1), (0, 3, -2), (-1, 3, -2), (0, 3, -1), (-1, 3, -1), (0, 3, 0), (-1, 3, 0), (0, 3, 1), (-1, 3, 1), (0, 4, -2), (-1, 4, -2), (0, 4, -1), (-1, 4, -1), (0, 4, 0), (-1, 4, 0)"
              )
            )
            .Concat(
              new[] { "n", "e", "s", "w" }.Select(side =>
                $"iiex:forming-rollingmill-{side} has a control box over another control or the body in cells: principal, (-1, 0, 0), (1, 0, 0)"
              )
            )
        )
      )
      .Concat(
        Owned(
          "the blower's drive frame stands inside its staging, so every look at it meets the staging, the tubs or the body "
            + "first; it is a part with no verb, and the staging shows the same reading",
          Sides(
              "iiex:furnace-twintubblower",
              "control driveframe in principal [0.688, 0.188, 0.25 - 0.875, 1, 0.75] cannot be reached in any state: a player's aim meets staging in (1, 1, 1) [1.5, 1, 1 - 1.75, 2, 2], body in (1, 1, 0) [1, 1, 0 - 1.813, 2, 1], staging in (0, 1, 1) [0.25, 1, 1 - 0.5, 2, 2], staging in principal [0.25, 0.25, 0 - 0.5, 1, 1]"
            )
            .Concat(
              Sides(
                "iiex:furnace-twintubblowermirror",
                "control driveframe in principal [0.125, 0.188, 0.25 - 0.313, 1, 0.75] cannot be reached in any state: a player's aim meets staging in (-1, 1, 1) [-0.75, 1, 1 - -0.5, 2, 2], body in (-1, 1, 0) [-0.813, 1, 0 - 0, 2, 1], staging in (0, 1, 1) [0.5, 1, 1 - 0.75, 2, 2], staging in principal [0.5, 0.25, 0 - 0.75, 1, 1]"
              )
            )
        )
      )
      .Concat(
        Owned(
          "the piece's boxes are those of the piece in the vice, which the bench's entity gives while one is held or laid on "
            + "the top; the law reads the block's own cells, WorkbenchViceSeatTests the piece's boxes",
          Sides("iiex:crafting-workbench", "lists controls with no box: piece")
        )
      )
      .Concat(
        CastAnvils.ToDictionary(
          code =>
            $"{code} has a control box over another control or the body in cells: principal",
          _ =>
            "the key is driven through the body and the heel, so its box lies over "
            + "both"
        )
      )
      .Concat(
        CastAnvils.ToDictionary(
          code =>
            $"{code} declares collisionboxes or selectionboxes beside principalCell",
          _ =>
            "vanilla's anvil reads the block's first two selection and collision boxes at every turn, so OnLoaded sets "
            + "the body and its quarter turn from the principal cell's first collision box; the cell is their only source"
        )
      )
      .Concat(
        new Dictionary<string, string> {
          [
            "iiex:castanvil-bare placed selects controls without their id: key in principal"
          ] =
            "a bare anvil with no key loose has no key to select, so the entity "
            + "hides the key control and its box is left out",
        }
      )
      .Concat(WattCounterLidAllowed())
      .Concat(
        new[] { "n", "e", "s", "w" }
          .SelectMany(side =>
            new[]
            {
              $"iiex:furnace-cupolatop-{side} has a door on a control whose kind is not door: y9old (part)",
              $"iiex:furnace-cupolatop-{side} placed selects controls without their id: y9old in (-1, 4, 0), "
                + "y9old in (-1, 4, 0), y9old in (-1, 4, 0), y9old in (-1, 4, 0)",
            }
          )
          .ToDictionary(
            finding => finding,
            _ =>
              "the chimney head of a top saved before the chimney held its full cells; a top placed now never has it"
          )
      )
      .ToDictionary(pair => pair.Key, pair => pair.Value),
    ["occupied"] = OccupiedAllowed(),
    ["flame"] = FlameAllowed(),
    ["help"] = HelpAllowed(),
    ["box purpose"] = BoxAllowed(),
    ["empty cell"] = Owned(
        "the shaper's particle boxes are pinned on their own: the open west cover is among them, and it collides with "
          + "nothing else",
        [
          "iiex:forming-shaper-n gives particles boxes in its cell that differ from its collision boxes",
          "iiex:forming-shapermirror-n gives particles boxes in its cell that differ from its collision boxes",
        ]
      )
      .Concat(
        CastAnvils.ToDictionary(
          code =>
            $"{code} gives particles boxes in its cell that differ from its collision boxes",
          _ =>
            "particles collide with the block's own collision boxes, the body and its quarter turn that vanilla's anvil "
            + "reads; the cell's collision adds the base and the table"
        )
      )
      .ToDictionary(pair => pair.Key, pair => pair.Value),
    ["readings"] = ReadingsAllowed(),
    ["draw"] = new Dictionary<string, string> {
      [
        "iiex:castiron-railing placed draws nothing (OnTesselation returned true and pooled nothing)"
      ] =
        "the cell draws the parts its store holds and an empty store removes "
        + "the block, so a bare placement has nothing to draw",
      [
        "iiex:mpenergy-shaft-main-ns placed draws nothing (OnTesselation returned true and pooled nothing)"
      ] = MainShaftTurns,
      [
        "iiex:mpenergy-shaft-main-we placed draws nothing (OnTesselation returned true and pooled nothing)"
      ] = MainShaftTurns,
      [
        "iiex:mpenergy-shaft-main-ud placed draws nothing (OnTesselation returned true and pooled nothing)"
      ] = MainShaftTurns,
      [
        "iiex:mpenergy-shaft-pulley1-ns placed draws nothing (OnTesselation returned true and pooled nothing)"
      ] = MainShaftTurns,
      [
        "iiex:mpenergy-shaft-pulley1-we placed draws nothing (OnTesselation returned true and pooled nothing)"
      ] = MainShaftTurns,
      [
        "iiex:mpenergy-shaft-pulley1-ud placed draws nothing (OnTesselation returned true and pooled nothing)"
      ] = MainShaftTurns,
      [
        "iiex:mpenergy-shaft-pulley2-ns placed draws nothing (OnTesselation returned true and pooled nothing)"
      ] = MainShaftTurns,
      [
        "iiex:mpenergy-shaft-pulley2-we placed draws nothing (OnTesselation returned true and pooled nothing)"
      ] = MainShaftTurns,
      [
        "iiex:mpenergy-shaft-pulley2-ud placed draws nothing (OnTesselation returned true and pooled nothing)"
      ] = MainShaftTurns,
      [
        "iiex:mpenergy-shaft-linegear16-ns placed draws nothing (OnTesselation returned true and pooled nothing)"
      ] = MainShaftTurns,
      [
        "iiex:mpenergy-shaft-linegear16-we placed draws nothing (OnTesselation returned true and pooled nothing)"
      ] = MainShaftTurns,
      [
        "iiex:mpenergy-shaft-linegear16-ud placed draws nothing (OnTesselation returned true and pooled nothing)"
      ] = MainShaftTurns,
      [
        "iiex:mpenergy-shaft-linegear21-ns placed draws nothing (OnTesselation returned true and pooled nothing)"
      ] = MainShaftTurns,
      [
        "iiex:mpenergy-shaft-linegear21-we placed draws nothing (OnTesselation returned true and pooled nothing)"
      ] = MainShaftTurns,
      [
        "iiex:mpenergy-shaft-linegear21-ud placed draws nothing (OnTesselation returned true and pooled nothing)"
      ] = MainShaftTurns,
      [
        "iiex:mpenergy-shaft-linegear11-ns placed draws nothing (OnTesselation returned true and pooled nothing)"
      ] = MainShaftTurns,
      [
        "iiex:mpenergy-shaft-linegear11-we placed draws nothing (OnTesselation returned true and pooled nothing)"
      ] = MainShaftTurns,
      [
        "iiex:mpenergy-shaft-linegear11-ud placed draws nothing (OnTesselation returned true and pooled nothing)"
      ] = MainShaftTurns,
      [
        "iiex:furnace-chargepile placed draws nothing (OnTesselation returned true and pooled nothing)"
      ] =
        "an orphan pile, its furnace broken out from under it, renders nothing",
      [
        "iiex:hearthmetal-pigiron placed draws nothing (OnTesselation returned true and pooled nothing)"
      ] = "a window with no furnace over it draws nothing",
      [
        "iiex:hearthmetal-castiron placed draws nothing (OnTesselation returned true and pooled nothing)"
      ] = "a window with no furnace over it draws nothing",
      [
        "iiex:moltenpuddle placed draws nothing (OnTesselation returned true and pooled nothing)"
      ] =
        "a hot puddle glows through iiex's PuddleRenderer, which draws it "
        + "each frame, and the block entity pools no mesh",
      [
        "iiex:slagheap placed draws nothing (OnTesselation returned true and pooled nothing)"
      ] =
        "a heap is a puddle block in slag, drawn by iiex's PuddleRenderer "
        + "each frame, and the block entity pools no mesh",
    }
      .Concat(DrawAllowed())
      .ToDictionary(pair => pair.Key, pair => pair.Value),
    ["facing"] = new[]
    {
      "iiex:mpenergy-takeoff-e stage 6 does not turn with its facing: it draws -0.19..1.19 0..2.27 -1..1.27 (480 of 15312 vertices apart by up to 0.21869) where iiex:mpenergy-takeoff-n turned 270 degrees draws -0.19..1.19 0..2.27 -1..1.27",
      "iiex:mpenergy-takeoff-s stage 6 does not turn with its facing: it draws -0.27..2 0..2.27 -0.19..1.19 (480 of 15312 vertices apart by up to 0.21869) where iiex:mpenergy-takeoff-n turned 180 degrees draws -0.27..2 0..2.27 -0.19..1.19",
    }.ToDictionary(line => line, _ => TakeoffLipsTurn),
    ["break"] = Sides(
        "iiex:furnace-twintubblower",
        "broken at stage 1 refunds its paid stages and also drops its own code"
      )
      .Concat(
        Sides(
          "iiex:furnace-twintubblowermirror",
          "broken at stage 1 refunds its paid stages and also drops its own code"
        )
      )
      .ToDictionary(line => line, _ => TwinTubDropsItself)
      .Concat(
        Sides(
            "iiex:mpenergy-takeoff",
            "broken at stage 1 refunds its paid stages and also drops its own code"
          )
          .Select(line => KeyValuePair.Create(line, TakeoffRefundsShaft))
      )
      .Concat(
        Sides(
            "iiex:crafting-workbench",
            "broken at stage 1 refunds its paid stages and also drops its own code"
          )
          .Select(line => KeyValuePair.Create(line, WorkbenchDropsItself))
      )
      .Concat(
        Sides(
            "iiex:crafting-officetable",
            "broken at stage 1 refunds its paid stages and also drops its own code"
          )
          .Select(line => KeyValuePair.Create(line, OfficeTableDropsItself))
      )
      .Concat(
        Sides(
            "iiex:furnace-puddlinghearth",
            "broken at stage 1 refunds its paid stages and also drops its own code"
          )
          .Select(line => KeyValuePair.Create(line, HearthDropsItself))
      )
      .Concat(
        Sides(
            "iiex:furnace-cupolahearth",
            "broken at a paid stage refunds its paid stages and also drops its own code"
          )
          .Select(line => KeyValuePair.Create(line, CupolaHearthDropsItself))
      )
      .Concat(
        Sides(
            "iiex:furnace-coldblasthearth",
            "broken at a paid stage refunds its paid stages and also drops its own code"
          )
          .Select(line => KeyValuePair.Create(line, ColdBlastHearthDropsItself))
      )
      .Concat(
        Owned(
          "the placed hearth is the item laid with its first course; broken at "
            + "stage 0 it returns that item, which carries the brick colour",
          new[] { "n", "e", "s", "w" }.Select(side =>
            $"iiex:furnace-coldblasthearth-{side}"
          )
        )
      )
      .Concat(
        Owned(
          "the placed hearth is the bare kit; broken at stage 0 it returns that item",
          new[] { "n", "e", "s", "w" }.Select(side =>
            $"iiex:furnace-puddlinghearth-{side}"
          )
        )
      )
      .Concat(
        Sides(
            "iiex:furnace-cupolatop",
            "broken at a paid stage refunds its paid stages and also drops its own code"
          )
          .Select(line => KeyValuePair.Create(line, CupolaTopDropsItself))
      )
      .Concat(
        Sides(
            "iiex:furnace-coldblasttop",
            "broken at a paid stage refunds its paid stages and also drops its own code"
          )
          .Select(line => KeyValuePair.Create(line, ColdBlastTopDropsItself))
      )
      .Concat(
        new[] { "n", "e", "s", "w" }
          .Select(side =>
            $"iiex:furnace-puddlingfirebox-{side} broken at a paid stage refunds its paid stages and also drops its own code"
          )
          .Select(line => KeyValuePair.Create(line, FireboxDropsItself))
      )
      .Concat(
        Owned(
          "the placed firebox is the item laid with its first course; its class names the brick on the stack "
            + "it drops, so the law expects it to drop nothing",
          new[] { "n", "e", "s", "w" }.Select(side =>
            $"iiex:furnace-puddlingfirebox-{side}"
          )
        )
      )
      .Concat(
        Sides(
            "iiex:furnace-puddlingtop",
            "broken at a paid stage refunds its paid stages and also drops its own code"
          )
          .Select(line => KeyValuePair.Create(line, PuddlingTopDropsItself))
      )
      .Concat(
        Sides(
            "iiex:furnace-puddlingpull",
            "broken at a paid stage refunds its paid stages and also drops its own code"
          )
          .Select(line => KeyValuePair.Create(line, PuddlingPullDropsItself))
      )
      .Concat(
        new[] { "n", "e", "s", "w" }
          .Select(side =>
            $"iiex:furnace-puddlingroof-{side} broken at a paid stage refunds its paid stages and also drops its own code"
          )
          .Select(line => KeyValuePair.Create(line, RoofDropsItself))
      )
      .Concat(
        new[] { "n", "e", "s", "w" }
          .Select(side =>
            $"iiex:furnace-hollowfire-{side} broken at a paid stage refunds its paid stages and also drops its own code"
          )
          .Select(line => KeyValuePair.Create(line, HollowFireDropsItself))
      )
      .Concat(
        new[] { "n", "e", "s", "w" }
          .Select(side =>
            $"iiex:forming-nailcutter-{side} broken at a paid stage refunds its paid stages and also drops its own code"
          )
          .Select(line => KeyValuePair.Create(line, NailMachineDropsItself))
      )
      .Concat(
        new[] { "n", "e", "s", "w" }
          .Select(side =>
            $"iiex:forming-nailcuttermirror-{side} broken at a paid stage refunds its paid stages and also drops its own code"
          )
          .Select(line => KeyValuePair.Create(line, NailMachineDropsItself))
      )
      .Concat(
        new[] { "n", "e", "s", "w" }
          .Select(side =>
            $"iiex:forming-boltcutter-{side} broken at a paid stage refunds its paid stages and also drops its own code"
          )
          .Select(line => KeyValuePair.Create(line, BoltCutterDropsItself))
      )
      .Concat(
        new[] { "n", "e", "s", "w" }
          .Select(side =>
            $"iiex:forming-riveter-{side} broken at a paid stage refunds its paid stages and also drops its own code"
          )
          .Select(line => KeyValuePair.Create(line, RivetMachineDropsItself))
      )
      .Concat(
        new[] { ("normal", 1), ("large", 3) }.SelectMany(wheel =>
          new[] { "ns", "we" }.Select(side =>
            KeyValuePair.Create(
              $"iiex:mpenergy-flywheel-{wheel.Item1}-{side} broken at stage {wheel.Item2} refunds its paid stages and also drops its own code",
              FlywheelRefundsShaft
            )
          )
        )
      )
      .Concat(
        new[] { "n", "e", "s", "w" }
          .Select(side =>
            $"iiex:forming-bellyhelve-{side} broken at a paid stage refunds its paid stages and also drops its own code"
          )
          .Select(line => KeyValuePair.Create(line, BellyHelveDropsItself))
      )
      .Concat(
        new[] { "n", "e", "s", "w" }
          .Select(side =>
            $"iiex:molten-ladle-{side} broken at a paid stage refunds its paid stages and also drops its own code"
          )
          .Select(line => KeyValuePair.Create(line, LadleDropsItself))
      )
      .Concat(
        new[] { "n", "e", "s", "w" }.SelectMany(side =>
          new[]
          {
            $"iiex:molten-ladlesupport-{side} broken at a paid stage refunds its paid stages and also drops its own code",
            $"iiex:molten-ladlesupport-{side}",
          }.Select(line => KeyValuePair.Create(line, LadleSupportDropsItself))
        )
      )
      .Concat(
        from colour in new[]
        {
          "black",
          "brown",
          "cream",
          "gray",
          "orange",
          "red",
          "tan",
          "birch",
          "oak",
          "maple",
          "pine",
          "acacia",
          "kapok",
          "baldcypress",
          "larch",
          "redwood",
          "ebony",
          "walnut",
          "purpleheart",
        }
        from side in new[] { "n", "e", "s", "w" }
        select KeyValuePair.Create(
          $"iiex:ore-beddingfloor-{colour}-{side} broken at a paid stage refunds its paid stages and also drops its own code",
          BeddingFloorDropsItself
        )
      )
      .Concat(
        from wheel in new[] { ("normal", 5), ("large", 7) }
        from type in new[] { "breastwheel", "breastwheelmirror" }
        from brick in RecipeIngredients.Bricks.Take(1)
        from side in new[] { "n", "e", "s", "w" }
        select KeyValuePair.Create(
          $"iiex:mpenergy-{type}-{wheel.Item1}-{brick}-{side} broken at stage {wheel.Item2} refunds its paid stages and also drops its own code",
          BreastWheelRefundsShaft
        )
      )
      .Concat(
        new[] { "n", "e", "s", "w" }.Select(side =>
          KeyValuePair.Create(
            $"iiex:forming-shear-{side} broken at stage 1 refunds its paid stages and also drops its own code",
            ShearDropsItself
          )
        )
      )
      .Concat(
        new[] { "n", "e", "s", "w" }.Select(side =>
          KeyValuePair.Create(
            $"iiex:forming-shearmirror-{side} broken at stage 1 refunds its paid stages and also drops its own code",
            ShearDropsItself
          )
        )
      )
      .Concat(
        Sides(
            "iiex:forming-lathe",
            "broken at stage 1 refunds its paid stages and also drops its own code"
          )
          .Select(line => KeyValuePair.Create(line, LatheDropsItself))
      )
      .Concat(
        Sides(
            "iiex:forming-lathemirror",
            "broken at stage 1 refunds its paid stages and also drops its own code"
          )
          .Select(line => KeyValuePair.Create(line, LatheDropsItself))
      )
      .Concat(
        Sides(
            "iiex:forming-shaper",
            "broken at stage 1 refunds its paid stages and also drops its own code"
          )
          .Select(line => KeyValuePair.Create(line, ShaperDropsItself))
      )
      .Concat(
        Sides(
            "iiex:forming-shapermirror",
            "broken at stage 1 refunds its paid stages and also drops its own code"
          )
          .Select(line => KeyValuePair.Create(line, ShaperDropsItself))
      )
      .Concat(
        Sides(
            "iiex:forming-drillingpress",
            "broken at stage 1 refunds its paid stages and also drops its own code"
          )
          .Select(line => KeyValuePair.Create(line, DrillingPressDropsItself))
      )
      .Concat(
        new[]
        {
          "iiex:forming-rollingmill-n broken at stage 1 refunds its paid stages and also drops its own code",
          "iiex:forming-rollingmill-e broken at stage 10 refunds its paid stages and also drops its own code",
          "iiex:forming-rollingmill-s broken at stage 10 refunds its paid stages and also drops its own code",
          "iiex:forming-rollingmill-w broken at stage 10 refunds its paid stages and also drops its own code",
        }.Select(line => KeyValuePair.Create(line, RollingMillDropsItself))
      )
      .ToDictionary(pair => pair.Key, pair => pair.Value),
  };

  /// <summary>Law, then variant code, and the defect awaiting a fix, as <c>block-law-known.json</c> holds
  /// them.</summary>
  private static readonly Dictionary<string, Dictionary<string, string>> Known =
    JsonConvert.DeserializeObject<
      Dictionary<string, Dictionary<string, string>>
    >(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Mod("iiex"),
          "tests",
          "Rules",
          "Lists",
          "block-law-known.json"
        )
      )
    )!;

  private static Dictionary<string, string> Owned(
    string reason,
    IEnumerable<string> codes
  ) => codes.ToDictionary(code => code, _ => reason);

  private static Dictionary<string, string> WattCounterLidAllowed() =>
    Owned(
      "the lid shuts over the counter, so the counter's box holds the shut lid "
        + "and meets a click first; the lid opens from the counter's reading",
      from side in new[] { "n", "e", "s", "w" }
      from line in new[]
      {
        "control counterlid in (0, 4, 2) [0.375, 4, 2.875 - 0.625, 4.125, 3] cannot be reached in state placed: a player's aim meets counter in (0, 4, 2) [0.313, 4, 2.813 - 0.688, 4.25, 3], counter in (0, 4, 3) [0.313, 4, 3 - 0.688, 4.25, 3.313], body in (0, 3, 2) [0, 3, 2 - 1, 4, 2.813], body in (0, 4, 2) [0.313, 4, 2 - 0.688, 4.25, 2.813]",
        "control counterlid in (0, 4, 3) [0.375, 4, 3 - 0.625, 4.125, 3.25] cannot be reached in state placed: a player's aim meets counter in (0, 4, 3) [0.313, 4, 3 - 0.688, 4.25, 3.313], body in (0, 3, 3) [0, 3, 3.313 - 1, 4, 4], counter in (0, 4, 2) [0.313, 4, 2.813 - 0.688, 4.25, 3], body in (0, 4, 3) [0.313, 4, 3.313 - 0.688, 4.438, 4]",
      }
      select $"iiex:enginewatt-{side} {line}"
    );

  private static string[] FlaskColours =>
    ["black", "brown", "cream", "fire", "gray", "orange", "red", "tan"];

  private const string PinnedOverBody =
    "a control box saved over the body boxes of its own cell: the box editor lets a pinned control box overlap them";

  private const string PitFirst =
    "the stand is a fresh cell with no pit or ladle, which the placement refuses by design (see the placement list), "
    + "so the law cannot judge its footprint";

  private static Dictionary<string, string> OccupiedAllowed() =>
    Owned(
        PitFirst,
        [
          "iiex:casting-floorflask-floor-n",
          "iiex:casting-floorflask-pit-n",
          "iiex:casting-sandbed-n",
          "iiex:molten-ladlesupport-n",
        ]
      )
      .Concat(
        Owned(
          "a slope with nothing to continue is refused (see the placement list), so "
            + "the law's stand is a fresh cell with no run and cannot judge its footprint",
          FlaskColours.Select(brick => $"iiex:molten-canal-slope-{brick}-n")
        )
      )
      .ToDictionary();

  private static Dictionary<string, string> FlameAllowed() =>
    Owned(
        "the air cock, the doors and their levers work whatever is held",
        from spot in new[]
        {
          "cock in its cell",
          "doorE in its cell at (1, 1, 1)",
          "doorW in its cell at (-1, 1, 1)",
          "leverE in its cell at (1, 1, 1)",
          "leverE in its cell at (1, 2, 1)",
          "leverW in its cell at (-1, 1, 1)",
          "leverW in its cell at (-1, 2, 1)",
        }
        from click in new[]
        {
          "plain click with a torch",
          "plain click with a firestarter",
          "sneak click with a firestarter",
        }
        select $"iiex:furnace-hollowfire-n takes a {click} on control {spot} instead of the flame"
      )
      .Concat(
        Owned(
          "the flame lights the candles, which stand in that cell",
          from table in new[] { "designtable", "ledger", "officetable" }
          from click in new[]
          {
            "plain click with a torch",
            "plain click with a firestarter",
            "sneak click with a firestarter",
          }
          select $"iiex:crafting-{table}-n takes a {click} on box 0 in its cell at (1, 1, 0) instead of the flame"
        )
      )
      .ToDictionary();

  private static string[] CastAnvils =>
    [
      "iiex:castanvil-bare",
      "iiex:castanvil-iron",
      "iiex:castanvil-meteoriciron",
      "iiex:castanvil-steel",
    ];

  private static Dictionary<string, string> HelpAllowed() =>
    Owned(
        "with no roll set fitted the decks' and the screws' boxes "
          + "answer a click with iiex-rollingmill-norollset and show no help line; their lines show once a set is fitted",
        [
          "iiex:forming-rollingmill-n answers an empty-hand click on its control decknorth in its cell and offers no help line on its up, north, east, south, west face(s)",
          "iiex:forming-rollingmill-n answers an empty-hand click on its control decksouth in its cell and offers no help line on its up, north, east, south, west face(s)",
          "iiex:forming-rollingmill-n answers an empty-hand click on its control screwwest in its cell at (-2, 1, 0) and offers no help line on its up, north, east, south, west face(s)",
          "iiex:forming-rollingmill-n answers an empty-hand click on its control screweast in its cell at (0, 1, 0) and offers no help line on its up, north, east, south, west face(s)",
        ]
      )
      .Concat(
        Owned(
          "the controls are boxed and their actions are designed, not built",
          [
            "iiex:boilercornish-n help line \"iiex:blockhelp-boiler-valvefit\" reads \"Fit the safety valve\" and breaks HI2",
          ]
        )
      )
      .Concat(
        Owned(
          "the tally board is read by looking at it; a click there does what one on the brick does, nothing",
          [
            "iiex:furnace-coldblasttop-n answers an empty-hand click on its control tally in its cell at (0, 1, 0) and offers no help line on its up, north, east, south, west face(s)",
            "iiex:furnace-cupolatop-n answers an empty-hand click on its control tally in its cell at (0, 1, 0) and offers no help line on its up, north, east, south, west face(s)",
          ]
        )
      )
      .Concat(
        Owned(
          "with no piece mounted and no chips on the foot the lever has no cut to feed and an empty hand nothing to take; "
            + "the lines show once there is",
          [
            "iiex:forming-drillingpress-n answers an empty-hand click on its control bed in its cell and offers no help line on its up, north, east, south, west face(s)",
            "iiex:forming-drillingpress-n answers an empty-hand click on its control foot in its cell and offers no help line on its up, north, east, south, west face(s)",
            "iiex:forming-drillingpress-n answers an empty-hand click on its control hold in its cell at (0, 2, 1) and offers no help line on its up, north, east, south, west face(s)",
            "iiex:forming-shaper-n answers an empty-hand click on its control foot in its cell and offers no help line on its up, north, east, south, west face(s)",
            "iiex:forming-shapermirror-n answers an empty-hand click on its control foot in its cell and offers no help line on its up, north, east, south, west face(s)",
            "iiex:forming-shaper-n answers an empty-hand click on its control window in its cell and offers no help line on its up, north, east, south, west face(s)",
            "iiex:forming-shapermirror-n answers an empty-hand click on its control window in its cell and offers no help line on its up, north, east, south, west face(s)",
          ]
        )
      )
      .Concat(
        Owned(
          "with no bath the construction takes an empty hand's click and changes nothing; the cover, crowbar and chisel lines "
            + "show once the ladle holds metal",
          [
            "iiex:molten-ladle-n answers an empty-hand click on its control vessel in its cell and offers no help line on its up, north, east, south, west face(s)",
          ]
        )
      )
      .Concat(
        Owned(
          "order 0173 T17 (XM5 exmods-walkcast): the sand bed gets placed help per control",
          ["iiex:casting-sandbed-n"]
        )
      )
      .Concat(
        Owned(
          "order 0173 T12 (XM2 exmods-walkforming): the anvil lays only on an empty pad and takes only on a laid one",
          ["iiex:forming-bellyhelve-n"]
        )
      )
      .Concat(
        Owned(
          "order 0170 (D1: the bolt cutter, nail machine and riveter are 0170's cells)",
          [
            "iiex:forming-boltcutter-n",
            "iiex:forming-nailcutter-n",
            "iiex:forming-nailcuttermirror-n",
            "iiex:forming-riveter-n",
          ]
        )
      )
      .Concat(
        Owned(
          "order 0161 (D1: the lathe is 0161's cell)",
          ["iiex:forming-lathe-n", "iiex:forming-lathemirror-n"]
        )
      )
      .Concat(
        Owned(
          "order 0173 T10 (XM2 exmods-walkforming): the free line only while stroking, a fit line on the blades, take "
            + "blades only with blades fitted; boxes with no id wait for T24 (XM7 exmods-walkboxes2)",
          ["iiex:forming-shear-n", "iiex:forming-shearmirror-n"]
        )
      )
      .Concat(
        Owned(
          "out of the alpha: the coke oven's charge door offers its toggle and ignite lines on boxes with no id and "
            + "on the drawing door",
          ["iiex:furnace-cokechargedoor-n"]
        )
      )
      .Concat(
        Owned(
          "order 0173 T23 (XM6 exmods-walkboxes) re-boxes the fire: the doors, levers, cock and mouth lines and the "
            + "boxes with no id wait for it",
          ["iiex:furnace-hollowfire-n"]
        )
      )
      .Concat(
        Owned(
          "order 0173 T17 (XM5 exmods-walkcast): the shank ladle's pour line per its states; boxes with no id wait for T23",
          [
            "iiex:molten-shankladle-cast-dried-n",
            "iiex:molten-shankladle-cast-wet-n",
            "iiex:molten-shankladle-riveted-dried-n",
            "iiex:molten-shankladle-riveted-wet-n",
          ]
        )
      )
      .Concat(
        Owned(
          "order 0166 (the flywheels are 0166's cells: the gauge answers an empty hand and offers no line)",
          [
            "iiex:mpenergy-flywheel-normal-ns",
            "iiex:mpenergy-flywheel-large-ns",
          ]
        )
      )
      .Concat(
        Owned(
          "Ctrl+Shift on an unfinished hearth toggles a client-side projection of the "
            + "furnace; the guard's server-side click sees no change",
          [
            "iiex:furnace-coldblasthearth-n",
            "iiex:furnace-cupolahearth-n",
            "iiex:furnace-puddlinghearth-n",
          ]
        )
      )
      .Concat(
        Owned(
          "order 0173 T14 (XM3 exmods-walkmp): the sluice offers its close line and the click changes nothing",
          [
            "iiex:mpenergy-breastwheel-large-black-n",
            "iiex:mpenergy-breastwheel-normal-black-n",
          ]
        )
      )
      .Concat(
        Owned(
          "the anvil lists its whole help on every box, and each line acts only in the "
            + "state and with the stack its text names (a workable on the face, a plate seated, a key loose, a blank on the "
            + "horn); the law clicks a fresh anvil with the line's stack",
          CastAnvils
        )
      )
      .ToDictionary();

  private static Dictionary<string, string> ReadingsAllowed() =>
    Owned(
        "order 0151 (D1: the blower's counter is 0151's cell)",
        ["iiex:furnace-twintubblower-n"]
      )
      .Concat(
        Owned(
          "order 0173 T5 (XL2 exlib-walkroots, the filler's readings route) for the fire's body; its controls have no "
            + "task (T23, XM6 exmods-walkboxes, re-boxes the fire)",
          ["iiex:furnace-hollowfire-n"]
        )
      )
      .Concat(
        Owned(
          "order 0151 (D1, gauge cells: XM11 exmods-walkgauge): the indicator's gauge, thermometer and cock show no "
            + "readings",
          [
            "iiex:pipe-cast-indicator-ns-u",
            "iiex:pipe-cast-indicator-ns-d",
            "iiex:pipe-cast-indicator-ud-n",
            "iiex:pipe-cast-indicator-ud-s",
            "iiex:pipe-cast-indicator-ud-e",
            "iiex:pipe-cast-indicator-ud-w",
          ]
        )
      )
      .ToDictionary();

  private const string BandedBrickDrawn =
    "furnaces/blast-furnace furnace-block-bandedbrick and -bandedbrickcorner: the band is drawn 0.5 "
    + "voxel proud of the brick, its eye 1.4 and the corner bar and eye 1.75";

  private const string BandedPassthroughDrawn =
    "the banded passthrough's strap stands 0.11 of a block proud of its cell, as a banded brick's does";

  private const string CornerBrickDrawn =
    "furnaces/blast-furnace furnace-block-bandedbrickcornerleft and -cornerright: the corner bar "
    + "and eye are drawn 1.75 voxels proud of the brick";

  private const string TakeoffSocketsDrawn =
    "the take-off's cast coupling boxes and their wedges stand 0.14 of a block past the two faces the vanilla axles "
    + "meet, and from the last stage one half of the main's lip 0.19 past each of its ports";

  private const string TakeoffLipsTurn =
    "the take-off's lips are drawn as the main shaft's, their chamfers 0.78 voxel tall, so the two halves at a port "
    + "share no chamfer vertex and differ by 240 vertices, 12 over the lip rule's count";

  private const string MillCouplingBoxesDrawn =
    "the half-lap coupling boxes at the east drive face and the west shaft-line face end 4 voxels past the face";

  private const string NailMachineOverhangDrawn =
    "(1, 0, -1) and (1, 0, 0) are overhang cells the drawing hangs into and the plan leaves undeclared";

  private const string NailMachineLipsDrawn =
    "the main shaft's west coupling lips stand 0.19 of a block past the port's face, as every main shaft's do";

  private const string HollowFireFrontDrawn =
    "the hollow fire's doors and guides hang before its front plate, and the door posts and levers stand past the "
    + "third level, 3.7 voxels at most";

  private const string BenchViceDrawn =
    "the leg vice's fixed leg stands against the bench's front, its hinge and jaw before it";

  private const string KilnFittingsDrawn =
    "the cone's floor plates cover the shaft floor round it and the pillar head's top ring "
    + "runs round the mouth, a cell and a quarter past the head on each side";

  private const string LaunderFlangeDrawn =
    "the launder's cleat straps and outer lips at the footprint face stand 0.09 of a block proud of the cell";

  private const string FireboxCastingsDrawn =
    "the puddling firebox's last stage hangs its firehole plate 0.19 of a block past the south cells and the frame of "
    + "its ash mouth 0.16 past the west ones";

  private const string PuddlingTopPlateDrawn =
    "the chimney top's cast plate, one form for a square and a round chimney, reaches 0.19 of a block past the flue's "
    + "cell on every side, its lip hanging one voxel down over the last course, and its corner bolts stand on it";

  private const string StackFootIronsDrawn =
    "the stack foot's irons stand proud of its brick, the buckstay's shaft 0.08 of a block and the plate's bolts 0.09";

  private const string HearthFrontCasingDrawn =
    "the puddling hearth's front casing stands proud of its front cells: the tap plate, spout and tap stay from stage 6, "
    + "the front plate and door rails from stage 8, the door stay and lever from stage 9, the door and its "
    + "chains from stage 10 and the heat board from stage 11, "
    + "up to 0.26 of a block";

  private const string CupolaHearthSpoutDrawn =
    "the iron tap's trough from stage 4 stands 0.38 of a block into the free cell in front of the tap; "
    + "formed, the bands of its courses stand 0.11 proud, as a banded brick's do";

  private const string ColdBlastHearthSpoutDrawn =
    "the two tap arches from stage 2 spring up to 0.14 of a block into the open cells under them; "
    + "the slag notch's trough from stage 9 (Stage5/SlagTrough) and the "
    + "iron tap's trough from stage 13 (Stage7/IronTrough) stand 0.38 of a block into the free cell in front of each tap; "
    + "formed, the bands of its courses stand 0.11 proud, as a banded brick's do";

  private const string ShaftTopDrawn =
    "the tunnel door, its frame and latch stand 0.25 of a block out of the wall it closes; the square stack over the "
    + "shaft, drawn wider than the one cell it stands in, reaches 0.38 of a block past it and its corbelled head 0.5; "
    + "formed, the bands of its courses stand 0.11 proud, as a banded brick's do";

  private const string ShaperHeadDrawn =
    "the shaper's arbor head hangs 0.26 of a block below the table's end cell, over open floor, and the crank's boss, "
    + "bracket and handle stand 0.21 out of the standard's side";

  private static Dictionary<string, string> DrawAllowed() =>
    new (string Reason, string[] Lines)[]
    {
      (
        BandedBrickDrawn,
        [
          "iiex:bandedbrick-end-fire-n formed draws 72 of 192 vertices outside its footprint, up to 0.11 blocks beyond, bounds -0.11..1.11 0..1 -0.11..1",
          "iiex:bandedbrick-end-fire-s formed draws 72 of 192 vertices outside its footprint, up to 0.11 blocks beyond, bounds -0.11..1.11 0..1 -0..1.11",
          "iiex:bandedbrick-corner-tier1-w formed draws 36 of 120 vertices outside its footprint, up to 0.11 blocks beyond, bounds -0.11..1 0..1 -0.11..1",
          "iiex:bandedbrick-face-tier1-n formed draws 24 of 120 vertices outside its footprint, up to 0.09 blocks beyond, bounds 0..1 0..1 -0.09..1",
          "iiex:bandedbrick-corner-tier1-n formed draws 36 of 120 vertices outside its footprint, up to 0.11 blocks beyond, bounds 0..1.11 0..1 -0.11..1",
          "iiex:bandedbrick-face-tier1-w formed draws 24 of 120 vertices outside its footprint, up to 0.09 blocks beyond, bounds -0.09..1 0..1 -0..1",
          "iiex:bandedbrick-face-tier1-e formed draws 24 of 120 vertices outside its footprint, up to 0.09 blocks beyond, bounds 0..1.09 0..1 -0..1",
          "iiex:bandedbrick-corner-tier1-s formed draws 36 of 120 vertices outside its footprint, up to 0.11 blocks beyond, bounds -0.11..1 0..1 -0..1.11",
          "iiex:bandedbrick-face-tier1-s formed draws 24 of 120 vertices outside its footprint, up to 0.09 blocks beyond, bounds -0..1 0..1 -0..1.09",
          "iiex:bandedbrick-corner-tier1-e formed draws 36 of 120 vertices outside its footprint, up to 0.11 blocks beyond, bounds 0..1.11 0..1 -0..1.11",
          "iiex:bandedbrick-corner-fire-w formed draws 36 of 120 vertices outside its footprint, up to 0.11 blocks beyond, bounds -0.11..1 0..1 -0.11..1",
          "iiex:bandedbrick-corner-fire-n formed draws 36 of 120 vertices outside its footprint, up to 0.11 blocks beyond, bounds 0..1.11 0..1 -0.11..1",
          "iiex:bandedbrick-corner-fire-s formed draws 36 of 120 vertices outside its footprint, up to 0.11 blocks beyond, bounds -0.11..1 0..1 -0..1.11",
          "iiex:bandedbrick-corner-fire-e formed draws 36 of 120 vertices outside its footprint, up to 0.11 blocks beyond, bounds 0..1.11 0..1 -0..1.11",
          "iiex:bandedbrick-face-fire-w formed draws 24 of 120 vertices outside its footprint, up to 0.09 blocks beyond, bounds -0.09..1 0..1 -0..1",
          "iiex:bandedbrick-face-fire-n formed draws 24 of 120 vertices outside its footprint, up to 0.09 blocks beyond, bounds 0..1 0..1 -0.09..1",
          "iiex:bandedbrick-face-fire-e formed draws 24 of 120 vertices outside its footprint, up to 0.09 blocks beyond, bounds 0..1.09 0..1 -0..1",
          "iiex:bandedbrick-face-fire-s formed draws 24 of 120 vertices outside its footprint, up to 0.09 blocks beyond, bounds -0..1 0..1 -0..1.09",
          "iiex:bandedbrick-linedface-fire-e placed draws 24 of 136 vertices outside its footprint, up to 0.09 blocks beyond, bounds 0..1.09 0..1 -0..1",
          "iiex:bandedbrick-linedface-fire-s placed draws 24 of 136 vertices outside its footprint, up to 0.09 blocks beyond, bounds -0..1 0..1 -0..1.09",
          "iiex:bandedbrick-linedface-fire-w placed draws 24 of 136 vertices outside its footprint, up to 0.09 blocks beyond, bounds -0.09..1 0..1 -0..1",
          "iiex:bandedbrick-linedface-fire-n placed draws 24 of 136 vertices outside its footprint, up to 0.09 blocks beyond, bounds 0..1 0..1 -0.09..1",
        ]
      ),
      (
        BandedPassthroughDrawn,
        [
          "iiex:pipe-cast-passthroughbanded-fire-ns-n placed draws 72 of 2104 vertices outside its footprint, up to 0.11 blocks beyond, bounds 0..1 0..1 -0.11..1",
          "iiex:pipe-cast-passthroughbanded-fire-ns-s placed draws 72 of 2104 vertices outside its footprint, up to 0.11 blocks beyond, bounds -0..1 0..1 -0..1.11",
          "iiex:pipe-cast-passthroughbanded-fire-we-e placed draws 72 of 2104 vertices outside its footprint, up to 0.11 blocks beyond, bounds 0..1.11 0..1 -0..1",
          "iiex:pipe-cast-passthroughbanded-fire-we-w placed draws 72 of 2104 vertices outside its footprint, up to 0.11 blocks beyond, bounds -0.11..1 0..1 -0..1",
          "iiex:pipe-cast-passthroughbanded-fire-ud-n placed draws 24 of 1984 vertices outside its footprint, up to 0.09 blocks beyond, bounds 0..1 -0..1 -0.09..1",
          "iiex:pipe-cast-passthroughbanded-fire-ud-e placed draws 24 of 1984 vertices outside its footprint, up to 0.09 blocks beyond, bounds -0..1.09 -0..1 -0..1",
          "iiex:pipe-cast-passthroughbanded-fire-ud-s placed draws 24 of 1984 vertices outside its footprint, up to 0.09 blocks beyond, bounds -0..1 -0..1 -0..1.09",
          "iiex:pipe-cast-passthroughbanded-fire-ud-w placed draws 24 of 1984 vertices outside its footprint, up to 0.09 blocks beyond, bounds -0.09..1 -0..1 -0..1",
          "iiex:pipe-riveted-passthroughbanded-fire-ns-n placed draws 72 of 1528 vertices outside its footprint, up to 0.11 blocks beyond, bounds 0..1 0..1 -0.11..1",
          "iiex:pipe-riveted-passthroughbanded-fire-ns-s placed draws 72 of 1528 vertices outside its footprint, up to 0.11 blocks beyond, bounds -0..1 0..1 -0..1.11",
          "iiex:pipe-riveted-passthroughbanded-fire-we-e placed draws 72 of 1528 vertices outside its footprint, up to 0.11 blocks beyond, bounds 0..1.11 0..1 -0..1",
          "iiex:pipe-riveted-passthroughbanded-fire-we-w placed draws 72 of 1528 vertices outside its footprint, up to 0.11 blocks beyond, bounds -0.11..1 0..1 -0..1",
          "iiex:pipe-riveted-passthroughbanded-fire-ud-n placed draws 24 of 1408 vertices outside its footprint, up to 0.09 blocks beyond, bounds 0..1 -0..1 -0.09..1",
          "iiex:pipe-riveted-passthroughbanded-fire-ud-e placed draws 24 of 1408 vertices outside its footprint, up to 0.09 blocks beyond, bounds -0..1.09 -0..1 -0..1",
          "iiex:pipe-riveted-passthroughbanded-fire-ud-s placed draws 24 of 1408 vertices outside its footprint, up to 0.09 blocks beyond, bounds -0..1 -0..1 -0..1.09",
          "iiex:pipe-riveted-passthroughbanded-fire-ud-w placed draws 24 of 1408 vertices outside its footprint, up to 0.09 blocks beyond, bounds -0.09..1 -0..1 -0..1",
        ]
      ),
      (
        CornerBrickDrawn,
        [
          "iiex:bandedbrick-cornerleft-tier1-n formed draws 36 of 96 vertices outside its footprint, up to 0.11 blocks beyond, bounds 0..1.11 0..1 -0.11..1",
          "iiex:bandedbrick-cornerleft-tier1-n placed draws 36 of 96 vertices outside its footprint, up to 0.11 blocks beyond, bounds 0..1.11 0..1 -0.11..1",
          "iiex:bandedbrick-cornerleft-tier1-e placed draws 36 of 96 vertices outside its footprint, up to 0.11 blocks beyond, bounds 0..1.11 0..1 -0..1.11",
          "iiex:bandedbrick-cornerleft-tier1-s placed draws 36 of 96 vertices outside its footprint, up to 0.11 blocks beyond, bounds -0.11..1 0..1 -0..1.11",
          "iiex:bandedbrick-cornerleft-tier1-w placed draws 36 of 96 vertices outside its footprint, up to 0.11 blocks beyond, bounds -0.11..1 0..1 -0.11..1",
          "iiex:bandedbrick-cornerright-tier1-n placed draws 36 of 96 vertices outside its footprint, up to 0.11 blocks beyond, bounds 0..1.11 0..1 -0.11..1",
          "iiex:bandedbrick-cornerright-tier1-e placed draws 36 of 96 vertices outside its footprint, up to 0.11 blocks beyond, bounds 0..1.11 0..1 -0..1.11",
          "iiex:bandedbrick-cornerright-tier1-s placed draws 36 of 96 vertices outside its footprint, up to 0.11 blocks beyond, bounds -0.11..1 0..1 -0..1.11",
          "iiex:bandedbrick-cornerright-tier1-w placed draws 36 of 96 vertices outside its footprint, up to 0.11 blocks beyond, bounds -0.11..1 0..1 -0.11..1",
        ]
      ),
      (
        KilnFittingsDrawn,
        [
          "iiex:furnace-kilncone placed draws 312 of 1128 vertices outside its footprint, up to 1 blocks beyond, bounds -1..2 0..1 -1..2",
          "iiex:furnace-kilnhead placed draws 1920 of 2616 vertices outside its footprint, up to 1.25 blocks beyond, bounds -1.25..2.25 0..1.19 -1.25..2.25",
          "iiex:furnace-kilncone formed draws 312 of 1128 vertices outside its footprint, up to 1 blocks beyond, bounds -1..2 0..1 -1..2",
          "iiex:furnace-kilnhead formed draws 1920 of 2616 vertices outside its footprint, up to 1.25 blocks beyond, bounds -1.25..2.25 0..1.19 -1.25..2.25",
        ]
      ),
      (
        TakeoffSocketsDrawn,
        [
          "iiex:mpenergy-takeoff-n stage 4 draws 672 of 10608 vertices outside its footprint, up to 0.14 blocks beyond, bounds -1..1.18 0..2.18 -0.14..1.14",
          "iiex:mpenergy-takeoff-n stage 5 draws 672 of 13200 vertices outside its footprint, up to 0.14 blocks beyond, bounds -1..1.27 0..2.27 -0.14..1.14",
          "iiex:mpenergy-takeoff-n stage 6 draws 792 of 15312 vertices outside its footprint, up to 0.19 blocks beyond, bounds -1..1.27 0..2.27 -0.19..1.19",
        ]
      ),
      (
        MillCouplingBoxesDrawn,
        [
          "iiex:forming-rollingmill-n placed draws 648 of 27648 vertices outside its footprint, up to 0.25 blocks beyond, bounds -2.25..3.25 0..1.81 -0.25..1.25",
          "iiex:forming-rollingmill-e placed draws 648 of 27648 vertices outside its footprint, up to 0.25 blocks beyond, bounds -0.25..1.25 0..1.81 -2.25..3.25",
          "iiex:forming-rollingmill-s placed draws 648 of 27648 vertices outside its footprint, up to 0.25 blocks beyond, bounds -2.25..3.25 0..1.81 -0.25..1.25",
          "iiex:forming-rollingmill-w placed draws 648 of 27648 vertices outside its footprint, up to 0.25 blocks beyond, bounds -0.25..1.25 0..1.81 -2.25..3.25",
          "iiex:forming-rollingmill-n stage 5 draws 648 of 14184 vertices outside its footprint, up to 0.25 blocks beyond, bounds -2.25..3.25 0..1.67 -0..1",
          "iiex:forming-rollingmill-n stage 6 draws 648 of 14856 vertices outside its footprint, up to 0.25 blocks beyond, bounds -2.25..3.25 0..1.67 -0..1",
          "iiex:forming-rollingmill-n stage 7 draws 648 of 16872 vertices outside its footprint, up to 0.25 blocks beyond, bounds -2.25..3.25 0..1.67 -0..1",
          "iiex:forming-rollingmill-n stage 8 draws 648 of 27000 vertices outside its footprint, up to 0.25 blocks beyond, bounds -2.25..3.25 0..1.81 -0..1",
          "iiex:forming-rollingmill-n stage 9 draws 648 of 27288 vertices outside its footprint, up to 0.25 blocks beyond, bounds -2.25..3.25 0..1.81 -0.25..1",
          "iiex:forming-rollingmill-n stage 10 draws 648 of 27648 vertices outside its footprint, up to 0.25 blocks beyond, bounds -2.25..3.25 0..1.81 -0.25..1.25",
        ]
      ),
      (
        ShaperHeadDrawn,
        [
          "iiex:forming-shaper-n stage 1 draws 792 of 9548 vertices outside its footprint, up to 0.26 blocks beyond, bounds 0.13..1.21 0..1.56 -1..1.4",
          "iiex:forming-shaper-n stage 2 draws 852 of 18044 vertices outside its footprint, up to 0.26 blocks beyond, bounds 0.13..1.21 0..1.56 -1..1.4",
          "iiex:forming-shaper-n stage 3 draws 852 of 24476 vertices outside its footprint, up to 0.26 blocks beyond, bounds 0.13..1.21 0..2.49 -1.44..1.4",
          "iiex:forming-shapermirror-n stage 1 draws 792 of 9548 vertices outside its footprint, up to 0.26 blocks beyond, bounds -0.21..0.88 0..1.56 -1..1.4",
          "iiex:forming-shapermirror-n stage 2 draws 852 of 18044 vertices outside its footprint, up to 0.26 blocks beyond, bounds -0.21..0.88 0..1.56 -1..1.4",
          "iiex:forming-shapermirror-n stage 3 draws 852 of 24476 vertices outside its footprint, up to 0.26 blocks beyond, bounds -0.21..0.88 0..2.49 -1.44..1.4",
        ]
      ),
      (
        LaunderFlangeDrawn,
        [
          "iiex:molten-ladlesupport-n stage 1 draws 60 of 672 vertices outside its footprint, up to 0.09 blocks beyond, bounds 0.06..0.94 -2..1 -0.09..1",
          "iiex:molten-ladlesupport-n stage 2 draws 60 of 756 vertices outside its footprint, up to 0.09 blocks beyond, bounds 0.06..0.94 -2..1 -0.09..1",
        ]
      ),
      (
        FireboxCastingsDrawn,
        [
          "iiex:furnace-puddlingfirebox-n stage 6 draws 588 of 3984 vertices outside its footprint, up to 0.19 blocks beyond, bounds -1.16..2 0..3 -2..1.19",
          "iiex:furnace-puddlingfirebox-n formed draws 588 of 3984 vertices outside its footprint, up to 0.19 blocks beyond, bounds -1.16..2 0..3 -2..1.19",
        ]
      ),
      (
        HearthFrontCasingDrawn,
        [
          "iiex:furnace-puddlinghearth-n stage 6 draws 264 of 2512 vertices outside its footprint, up to 0.25 blocks beyond, bounds 0..2 0..3 -2..1.25",
          "iiex:furnace-puddlinghearth-n stage 7 draws 264 of 2776 vertices outside its footprint, up to 0.25 blocks beyond, bounds 0..2 0..3 -2..1.25",
          "iiex:furnace-puddlinghearth-n stage 8 draws 552 of 3520 vertices outside its footprint, up to 0.25 blocks beyond, bounds 0..2 0..3 -2..1.25",
          "iiex:furnace-puddlinghearth-n stage 9 draws 2568 of 5920 vertices outside its footprint, up to 0.26 blocks beyond, bounds 0..2 0..3.83 -2..1.26",
          "iiex:furnace-puddlinghearth-n stage 10 draws 6492 of 9856 vertices outside its footprint, up to 0.26 blocks beyond, bounds 0..2 0..3.83 -2..1.26",
          "iiex:furnace-puddlinghearth-n stage 11 draws 6924 of 10432 vertices outside its footprint, up to 0.26 blocks beyond, bounds 0..2 0..3.83 -2..1.26",
          "iiex:furnace-puddlinghearth-n formed draws 6924 of 10432 vertices outside its footprint, up to 0.26 blocks beyond, bounds 0..2 0..3.83 -2..1.26",
        ]
      ),
      (
        CupolaHearthSpoutDrawn,
        [
          "iiex:furnace-cupolahearth-n stage 4 draws 72 of 1960 vertices outside its footprint, up to 0.38 blocks beyond, bounds -1.38..2 0..2 -1..2",
          "iiex:furnace-cupolahearth-n stage 5 draws 72 of 2248 vertices outside its footprint, up to 0.38 blocks beyond, bounds -1.38..2 0..3 -1..2",
          "iiex:furnace-cupolahearth-n stage 6 draws 72 of 3048 vertices outside its footprint, up to 0.38 blocks beyond, bounds -1.38..2 0..3 -1..2",
          "iiex:furnace-cupolahearth-n stage 7 draws 72 of 5544 vertices outside its footprint, up to 0.38 blocks beyond, bounds -1.38..2 0..3 -1..2",
          "iiex:furnace-cupolahearth-n stage 8 draws 72 of 8040 vertices outside its footprint, up to 0.38 blocks beyond, bounds -1.38..2 0..3 -1..2",
          "iiex:furnace-cupolahearth-n stage 9 draws 72 of 8088 vertices outside its footprint, up to 0.38 blocks beyond, bounds -1.38..2 0..3 -1..2",
          "iiex:furnace-cupolahearth-n formed draws 600 of 10224 vertices outside its footprint, up to 0.38 blocks beyond, bounds -1.38..2.11 0..3 -1.11..2.11",
        ]
      ),
      (
        ShaftTopDrawn,
        [
          "iiex:furnace-coldblasttop-n formed draws 3360 of 10008 vertices outside its footprint, up to 0.25 blocks beyond, bounds -0.25..3.11 0..5 -1.11..2.11",
          "iiex:furnace-coldblasttop-n placed draws 144 of 456 vertices outside its footprint, up to 0.22 blocks beyond, bounds -0.22..0.19 0..1.38 0..1.11",
          "iiex:furnace-coldblasttop-n stage 1 draws 144 of 864 vertices outside its footprint, up to 0.22 blocks beyond, bounds -0.22..3 0..1.38 -1..2",
          "iiex:furnace-coldblasttop-n stage 2 draws 1476 of 3552 vertices outside its footprint, up to 0.23 blocks beyond, bounds -0.23..3 0..2 -1..2",
          "iiex:furnace-coldblasttop-n stage 3 draws 1476 of 5856 vertices outside its footprint, up to 0.23 blocks beyond, bounds -0.23..3 0..5 -1..2",
          "iiex:furnace-coldblasttop-n stage 4 draws 2928 of 7368 vertices outside its footprint, up to 0.25 blocks beyond, bounds -0.25..3 0..5 -1..2",
          "iiex:furnace-coldblasttop-e placed draws 144 of 456 vertices outside its footprint, up to 0.22 blocks beyond, bounds -0.11..1 0..1.38 -0.22..0.19",
          "iiex:furnace-coldblasttop-s placed draws 144 of 456 vertices outside its footprint, up to 0.22 blocks beyond, bounds 0.81..1.22 0..1.38 -0.11..1",
          "iiex:furnace-coldblasttop-w placed draws 144 of 456 vertices outside its footprint, up to 0.22 blocks beyond, bounds 0..1.11 0..1.38 0.81..1.22",
          "iiex:furnace-cupolatop-n formed draws 3360 of 10960 vertices outside its footprint, up to 0.25 blocks beyond, bounds -2.11..1.25 0..5 -1.11..2.11",
          "iiex:furnace-cupolatop-n placed draws 144 of 456 vertices outside its footprint, up to 0.22 blocks beyond, bounds 0.81..1.22 0..1.38 -0.11..1",
          "iiex:furnace-cupolatop-n stage 1 draws 144 of 1120 vertices outside its footprint, up to 0.22 blocks beyond, bounds -2..1.22 0..1.38 -1..2",
          "iiex:furnace-cupolatop-n stage 2 draws 288 of 2296 vertices outside its footprint, up to 0.22 blocks beyond, bounds -2..1.22 0..2 -1..2",
          "iiex:furnace-cupolatop-n stage 3 draws 288 of 3736 vertices outside its footprint, up to 0.22 blocks beyond, bounds -2..1.22 0..3 -1..2",
          "iiex:furnace-cupolatop-n stage 4 draws 288 of 4888 vertices outside its footprint, up to 0.22 blocks beyond, bounds -2..1.22 0..5 -1..2",
          "iiex:furnace-cupolatop-n stage 5 draws 3072 of 8896 vertices outside its footprint, up to 0.25 blocks beyond, bounds -2..1.25 0..5 -1..2",
          "iiex:furnace-cupolatop-e placed draws 144 of 456 vertices outside its footprint, up to 0.22 blocks beyond, bounds 0..1.11 0..1.38 0.81..1.22",
          "iiex:furnace-cupolatop-s placed draws 144 of 456 vertices outside its footprint, up to 0.22 blocks beyond, bounds -0.22..0.19 0..1.38 0..1.11",
          "iiex:furnace-cupolatop-w placed draws 144 of 456 vertices outside its footprint, up to 0.22 blocks beyond, bounds -0.11..1 0..1.38 -0.22..0.19",
        ]
      ),
      (
        ColdBlastHearthSpoutDrawn,
        [
          "iiex:furnace-coldblasthearth-n stage 2 draws 84 of 4168 vertices outside its footprint, up to 0.14 blocks beyond, bounds -3.03..4.03 0..3 -2..3",
          "iiex:furnace-coldblasthearth-n stage 3 draws 84 of 6088 vertices outside its footprint, up to 0.14 blocks beyond, bounds -3.03..4.03 0..3 -2..3",
          "iiex:furnace-coldblasthearth-n stage 4 draws 84 of 8008 vertices outside its footprint, up to 0.14 blocks beyond, bounds -3.03..4.03 0..3 -2..3",
          "iiex:furnace-coldblasthearth-n stage 5 draws 84 of 9352 vertices outside its footprint, up to 0.14 blocks beyond, bounds -3.03..4.03 0..3 -2..3",
          "iiex:furnace-coldblasthearth-n stage 6 draws 84 of 10696 vertices outside its footprint, up to 0.14 blocks beyond, bounds -3.03..4.03 0..3 -2..3",
          "iiex:furnace-coldblasthearth-n stage 7 draws 84 of 10720 vertices outside its footprint, up to 0.14 blocks beyond, bounds -3.03..4.03 0..3 -2..3",
          "iiex:furnace-coldblasthearth-n stage 8 draws 84 of 11300 vertices outside its footprint, up to 0.14 blocks beyond, bounds -3.03..4.03 0..3 -2..3",
          "iiex:furnace-coldblasthearth-n stage 9 draws 156 of 11540 vertices outside its footprint, up to 0.38 blocks beyond, bounds -3.03..4.03 0..3 -2..3",
          "iiex:furnace-coldblasthearth-n stage 10 draws 156 of 11564 vertices outside its footprint, up to 0.38 blocks beyond, bounds -3.03..4.03 0..3 -2..3",
          "iiex:furnace-coldblasthearth-n stage 11 draws 180 of 11660 vertices outside its footprint, up to 0.38 blocks beyond, bounds -3.03..4.03 0..3 -2..3",
          "iiex:furnace-coldblasthearth-n stage 12 draws 180 of 12176 vertices outside its footprint, up to 0.38 blocks beyond, bounds -3.03..4.03 0..3 -2..3",
          "iiex:furnace-coldblasthearth-n stage 13 draws 252 of 12416 vertices outside its footprint, up to 0.38 blocks beyond, bounds -3.03..4.03 0..3 -2..3",
          "iiex:furnace-coldblasthearth-n formed draws 900 of 15360 vertices outside its footprint, up to 0.38 blocks beyond, bounds -3.11..4.11 0..3 -2..3",
        ]
      ),
      (
        PuddlingTopPlateDrawn,
        [
          "iiex:furnace-puddlingtop-e placed draws 510 of 1104 vertices outside its footprint, up to 0.19 blocks beyond, bounds -0.19..1.19 -0.06..0.9 -0.19..1.19",
          "iiex:furnace-puddlingtop-n placed draws 492 of 1104 vertices outside its footprint, up to 0.19 blocks beyond, bounds -0.19..1.19 -0.06..0.9 -0.19..1.19",
          "iiex:furnace-puddlingtop-s placed draws 540 of 1104 vertices outside its footprint, up to 0.19 blocks beyond, bounds -0.19..1.19 -0.06..0.9 -0.19..1.19",
          "iiex:furnace-puddlingtop-w placed draws 546 of 1104 vertices outside its footprint, up to 0.19 blocks beyond, bounds -0.19..1.19 -0.06..0.9 -0.19..1.19",
          "iiex:furnace-puddlingtop-n stage 1 draws 564 of 1248 vertices outside its footprint, up to 0.19 blocks beyond, bounds -0.19..1.19 -0.06..0.9 -0.19..1.19",
          "iiex:furnace-puddlingtop-n stage 2 draws 564 of 2040 vertices outside its footprint, up to 0.19 blocks beyond, bounds -0.19..1.19 -0.06..0.99 -0.19..2.35",
        ]
      ),
      (
        StackFootIronsDrawn,
        [
          "iiex:furnace-stackfootcolumnelined-e-stay-fire placed draws 24 of 136 vertices outside its footprint, up to 0.08 blocks beyond, bounds 0..1.08 0..1 -0..1",
          "iiex:furnace-stackfootcolumnelined-n-stay-fire placed draws 24 of 136 vertices outside its footprint, up to 0.08 blocks beyond, bounds 0..1 0..1 -0.08..1",
          "iiex:furnace-stackfootcolumnelined-s-stay-fire placed draws 24 of 136 vertices outside its footprint, up to 0.08 blocks beyond, bounds -0..1 0..1 -0..1.08",
          "iiex:furnace-stackfootcolumnelined-w-stay-fire placed draws 24 of 136 vertices outside its footprint, up to 0.08 blocks beyond, bounds -0.08..1 0..1 -0..1",
          "iiex:furnace-stackfootcolumnwlined-e-stay-fire placed draws 24 of 136 vertices outside its footprint, up to 0.08 blocks beyond, bounds 0..1.08 0..1 -0..1",
          "iiex:furnace-stackfootcolumnwlined-n-stay-fire placed draws 24 of 136 vertices outside its footprint, up to 0.08 blocks beyond, bounds 0..1 0..1 -0.08..1",
          "iiex:furnace-stackfootcolumnwlined-s-stay-fire placed draws 24 of 136 vertices outside its footprint, up to 0.08 blocks beyond, bounds -0..1 0..1 -0..1.08",
          "iiex:furnace-stackfootcolumnwlined-w-stay-fire placed draws 24 of 136 vertices outside its footprint, up to 0.08 blocks beyond, bounds -0.08..1 0..1 -0..1",
          "iiex:furnace-stackfootframelined-e-plates-fire placed draws 48 of 160 vertices outside its footprint, up to 0.09 blocks beyond, bounds 0..1.09 0..1 -0..1",
          "iiex:furnace-stackfootframelined-n-plates-fire placed draws 48 of 160 vertices outside its footprint, up to 0.09 blocks beyond, bounds 0..1 0..1 -0.09..1",
          "iiex:furnace-stackfootframelined-s-plates-fire placed draws 48 of 160 vertices outside its footprint, up to 0.09 blocks beyond, bounds -0..1 0..1 -0..1.09",
          "iiex:furnace-stackfootframelined-w-plates-fire placed draws 54 of 160 vertices outside its footprint, up to 0.09 blocks beyond, bounds -0.09..1 0..1 -0..1",
        ]
      ),
      (
        HollowFireFrontDrawn,
        [
          "iiex:furnace-hollowfire-n stage 7 draws 1068 of 12728 vertices outside its footprint, up to 0.15 blocks beyond, bounds -1..2 0..3.06 0..2.15",
          "iiex:furnace-hollowfire-n stage 8 draws 6120 of 20972 vertices outside its footprint, up to 0.23 blocks beyond, bounds -1.06..2.06 0..3.23 0..2.15",
        ]
      ),
      (
        BenchViceDrawn,
        [
          "iiex:crafting-workbench-n stage 2 draws 744 of 2472 vertices outside its footprint, up to 0.2 blocks beyond, bounds -0.03..2 0..1.13 0..1.2",
        ]
      ),
      (
        NailMachineLipsDrawn,
        [
          "iiex:forming-nailcutter-n stage 1 draws 120 of 6720 vertices outside its footprint, up to 0.19 blocks beyond, bounds -0.04..1.19 0..1.91 0.02..1.91",
          "iiex:forming-nailcutter-n stage 2 draws 120 of 16056 vertices outside its footprint, up to 0.19 blocks beyond, bounds -0.04..1.19 0..1.91 0.02..1.91",
          "iiex:forming-nailcuttermirror-n stage 1 draws 120 of 6720 vertices outside its footprint, up to 0.19 blocks beyond, bounds -0.19..1.04 0..1.91 0.02..1.91",
          "iiex:forming-nailcuttermirror-n stage 2 draws 120 of 16056 vertices outside its footprint, up to 0.19 blocks beyond, bounds -0.19..1.04 0..1.91 0.02..1.91",
        ]
      ),
      (
        NailMachineOverhangDrawn,
        [
          "iiex:forming-nailcutter-n placed draws 324 of 16824 vertices outside its footprint, up to 0.25 blocks beyond, bounds -0.04..1.25 0..1.91 0.18..1.91",
          "iiex:forming-nailcutter-e placed draws 324 of 16824 vertices outside its footprint, up to 0.25 blocks beyond, bounds -0.91..0.82 0..1.91 -0.04..1.25",
          "iiex:forming-nailcutter-s placed draws 324 of 16824 vertices outside its footprint, up to 0.25 blocks beyond, bounds -0.25..1.04 0..1.91 -0.91..0.82",
          "iiex:forming-nailcutter-w placed draws 324 of 16824 vertices outside its footprint, up to 0.25 blocks beyond, bounds 0.18..1.91 0..1.91 -0.25..1.04",
          "iiex:forming-nailcuttermirror-n placed draws 324 of 16824 vertices outside its footprint, up to 0.25 blocks beyond, bounds -0.25..1.04 0..1.91 0.18..1.91",
          "iiex:forming-nailcuttermirror-e placed draws 324 of 16824 vertices outside its footprint, up to 0.25 blocks beyond, bounds -0.91..0.82 0..1.91 -0.25..1.04",
          "iiex:forming-nailcuttermirror-s placed draws 324 of 16824 vertices outside its footprint, up to 0.25 blocks beyond, bounds -0.04..1.25 0..1.91 -0.91..0.82",
          "iiex:forming-nailcuttermirror-w placed draws 324 of 16824 vertices outside its footprint, up to 0.25 blocks beyond, bounds 0.18..1.91 0..1.91 -0.04..1.25",
        ]
      ),
    }
      .SelectMany(row =>
        row.Lines.Select(line => KeyValuePair.Create(line, row.Reason))
      )
      .ToDictionary(pair => pair.Key, pair => pair.Value);

  private static IEnumerable<string> Sides(string stem, string rest) =>
    new[] { "n", "e", "s", "w" }.Select(side => $"{stem}-{side} {rest}");

  /// <summary>Law, then what it judged at its last green run in its unit, blocktypes or, for the
  /// formed passes, structures; fewer means the law stopped seeing blocks it saw.</summary>
  private static readonly Dictionary<string, int> Floors = new() {
    ["placement"] = 34,
    ["break"] = 32,
    ["occupied"] = 23,
    ["control"] = 8,
    ["box purpose"] = 26,
    ["empty cell"] = 26,
    ["help"] = 16,
    ["flame"] = 6,
    ["readings"] = 24,
    ["multiblock"] = 2,
    ["multiblock layout"] = 3,
    ["megablock"] = 19,
    ["draw"] = 75,
    ["drive"] = 7,
    ["facing"] = 13,
    ["info"] = 33,
    ["reload"] = 33,
    ["neighbour"] = 43,
    ["network"] = 15,
    ["network port"] = 6,
    ["interaction"] = 43,
    ["container"] = 6,
    ["formed interaction"] = 16,
    // The blast and cupola doors stand shut and refuse a deposit; only the coke oven hopper is judged.
    ["formed container"] = 1,
  };

  /// <summary>Law, then the cases it ran at its last green run: for the network law the pairs joined
  /// from both sides, for the network port law the port faces and members coupled, for the control law
  /// the variants judged, for the drive law the variants and states walked, for the facing law the states compared, for the break law the cases of the
  /// reduced sample; fewer means members stopped joining, a port lost a face, a block lost its declared
  /// controls or stopped drawing an element from its run.</summary>
  private static readonly Dictionary<string, int> CaseFloors = new() {
    ["break"] = 8022,
    ["control"] = 182,
    ["draw"] = 1380,
    ["drive"] = 54,
    ["facing"] = 621,
    ["multiblock layout"] = 80,
    ["network"] = 28686,
    ["network port"] = 1359,
  };

  /// <summary>The cases the break law ran at its last green full run (<c>EXLIB_BREAK_FULL=1</c>); the
  /// reduced run's floor is in <see cref="CaseFloors"/>.</summary>
  private static readonly Dictionary<string, int> FullCaseFloors = new() {
    ["break"] = 110380,
  };

  private static string Unstaged(string finding) =>
    Regex.Replace(
      finding,
      @" broken at stage \d+ ",
      " broken at a paid stage "
    );

  private void Judge(string law, int slice = -1) {
    BlockLaws.Law result = slice < 0 ? LawOf(law) : BreakSliceLaw(slice);
    bool filtered = false;
    bool full = false;
    if (law == "break") {
      BreakSample sample = BreakSample.FromEnvironment();
      filtered = sample.Filtered;
      full = sample.Full;
      if (filtered)
        output.WriteLine(
          $"break law filtered to {string.Join(", ", sample.Blocks!)} ({BreakSample.BlocksVariable}): "
            + "the block and case floors do not apply"
        );
    }
    Dictionary<string, string> allowed = Allowed.GetValueOrDefault(law) ?? [];
    output.WriteLine(result.ToString());
    output.WriteLine(
      $"{law} seconds: {result.Elapsed.TotalSeconds:F1}, {result.Cases} cases"
    );
    foreach (string structure in result.Structures)
      output.WriteLine("  structure: " + structure);
    foreach (string finding in result.Findings)
      output.WriteLine("  " + finding);
    if (!filtered && slice < 0)
      Assert.True(
        result.Blocks >= Floors[law],
        $"the {law} law judged {result.Blocks} iiex {result.Unit}, below its floor of "
          + $"{Floors[law]}: a drop means the law stopped seeing blocks"
      );
    if (
      !filtered
      && slice < 0
      && (full ? FullCaseFloors : CaseFloors).TryGetValue(law, out int cases)
    )
      Assert.True(
        result.Cases >= cases,
        $"the {law} law ran {result.Cases} iiex case(s), below its floor of {cases}"
      );
    if (slice >= 0) {
      Assert.True(
        result.Cases <= BreakSliceCap,
        $"break slice {slice} ran {result.Cases} iiex case(s), over the cap of {BreakSliceCap}"
      );
      int least = BreakSlices
        .Value[slice]
        .Sum(unit => unit.Of == 1 ? VariantCount(unit.Def) : 1);
      Assert.True(
        filtered || result.Cases >= least,
        $"break slice {slice} ran {result.Cases} iiex case(s) where its structures hold at least {least}: "
          + "a variant or a part broke less than once"
      );
    }
    // A slice may hold a mirrored part and not its twin, so only a whole law asks that the twin has the finding too.
    IEnumerable<string> judged =
      slice < 0
        ? MirrorTwins.Shared(result.Findings)
        : result.Findings.Select(MirrorTwins.Of);
    if (law == "break" && !full) {
      // A reduced sample breaks later variants at their last stage, so a self-drop is named at a stage
      // the list does not carry; the list is read without stage numbers.
      judged = judged.Select(Unstaged);
      allowed = allowed
        .GroupBy(entry => Unstaged(entry.Key))
        .ToDictionary(group => group.Key, group => group.First().Value);
    }
    string KeyOf(string finding) =>
      allowed.ContainsKey(finding) ? finding : BlockLaws.CodeOf(finding);
    Dictionary<string, string> known = Known.GetValueOrDefault(law) ?? [];
    if (slice >= 0) {
      HashSet<string> codes =
      [
        .. SliceCodes(BreakSlices.Value[slice].Select(unit => unit.Def))
          .Select(MirrorTwins.Of),
      ];
      known = known.Where(entry => codes.Contains(entry.Key)).ToDictionary();
    }
    if (filtered) {
      HashSet<string> keys = [.. judged.Select(KeyOf)];
      known = known.Where(entry => keys.Contains(entry.Key)).ToDictionary();
    }
    FindingLists.Assert(judged, allowed, known, KeyOf);
  }

  // Fails when an orientable block with a dashed code builds its placed code from the first segment.
  [Fact]
  public void Every_placement_lands_a_declared_token() => Judge("placement");

  private const int BreakSliceCount = 24;

  /// <summary>The most break cases a slice may hold, by <see cref="StructureBreaks.CaseBound"/>; a structure
  /// whose cases pass it is broken in stage parts across slices.</summary>
  private const int BreakSliceCap = 1000;

  /// <summary>The variants the break law's slices hold at its last green run; fewer means a structure
  /// lost its variants or stopped being in scope.</summary>
  private const int BreakVariantFloor = 300;

  private static int VariantCount(ExBlockDef def) =>
    DefinitionCodes.Expand(def).Count();

  private static IEnumerable<string> SliceCodes(
    IEnumerable<ExBlockDef> slice
  ) => slice.SelectMany(def => DefinitionCodes.Expand(def).Select(v => v.Code));

  private static string TypeOf(ExBlockDef def) => $"{def.Domain}:{def.Code}";

  /// <summary>The iiex block types the break law covers under the environment's sample, in code order.</summary>
  private static ExBlockDef[] BreakScope() {
    BreakSample sample = BreakSample.FromEnvironment();
    return
    [
      .. Defs
        .Value.OfType<ExBlockDef>()
        .Where(def =>
          def.Domain == "iiex"
          && StructureBreaks.InScope(def)
          && sample.Takes(TypeOf(def))
        )
        .OrderBy(TypeOf, StringComparer.Ordinal),
    ];
  }

  /// <summary>One structure a slice breaks: whole when <paramref name="Of"/> is 1, else part
  /// <paramref name="Part"/> of its stages (<see cref="BreakSample.WithPart"/>), with its case bound.</summary>
  private sealed record BreakUnit(ExBlockDef Def, int Part, int Of, int Bound);

  /// <summary>Each structure of the scope, in as few stage parts as keep every part within
  /// <see cref="BreakSliceCap"/>, dealt heaviest first to the slice with the fewest cases so far that holds no
  /// other part of it, the lowest slice on a tie; empty slices are left when the scope needs fewer.</summary>
  private static readonly Lazy<BreakUnit[][]> BreakSlices = new(() => {
    BreakSample sample = BreakSample.FromEnvironment();
    var units = new List<BreakUnit>();
    foreach (ExBlockDef def in BreakScope()) {
      int of = StructureBreaks.PartsFor(def, sample, BreakSliceCap);
      for (int part = 0; part < of; part++)
        units.Add(
          new BreakUnit(
            def,
            part,
            of,
            StructureBreaks.CaseBound(
              def,
              of == 1 ? sample : sample.WithPart(def, part, of)
            )
          )
        );
    }
    List<BreakUnit>[] slices =
    [
      .. Enumerable
        .Range(0, BreakSliceCount)
        .Select(_ => new List<BreakUnit>()),
    ];
    int[] load = new int[BreakSliceCount];
    foreach (BreakUnit unit in units.OrderByDescending(unit => unit.Bound)) {
      int at = Enumerable
        .Range(0, BreakSliceCount)
        .Where(i => !slices[i].Any(held => held.Def == unit.Def))
        .MinBy(i => load[i]);
      slices[at].Add(unit);
      load[at] += unit.Bound;
    }
    return [.. slices.Select(slice => slice.ToArray())];
  });

  private static BlockLaws.Law BreakSliceLaw(int slice) {
    BreakSample sample = BreakSample.FromEnvironment();
    foreach (
      BreakUnit unit in BreakSlices.Value[slice].Where(unit => unit.Of > 1)
    )
      sample = sample.WithPart(unit.Def, unit.Part, unit.Of);
    ExBlockDef[] held = [.. BreakSlices.Value[slice].Select(unit => unit.Def)];
    var clock = Stopwatch.StartNew();
    BlockLaws.Law law = WithOldTops(() =>
      BreakLaw.Run(
        held,
        Assemblies,
        PrepareBreaks(held),
        BlockLaws.GroupsFor(
          Environment.ProcessorCount,
          BlockLaws.FreeMemoryBytes()
        ),
        sample
      )
    );
    return law with { Elapsed = clock.Elapsed };
  }

  // Fails when a constructed block with no self-drop drops its own code beside its stages; each of the sixteen
  // methods judges one slice of the structures, so the shards of a heavy run can hold them apart.
  [Fact]
  public void Every_structure_breaks_whole_and_refunds_without_dropping_itself_slice_0() =>
    Judge("break", 0);

  [Fact]
  public void Every_structure_breaks_whole_and_refunds_without_dropping_itself_slice_1() =>
    Judge("break", 1);

  [Fact]
  public void Every_structure_breaks_whole_and_refunds_without_dropping_itself_slice_2() =>
    Judge("break", 2);

  [Fact]
  public void Every_structure_breaks_whole_and_refunds_without_dropping_itself_slice_3() =>
    Judge("break", 3);

  [Fact]
  public void Every_structure_breaks_whole_and_refunds_without_dropping_itself_slice_4() =>
    Judge("break", 4);

  [Fact]
  public void Every_structure_breaks_whole_and_refunds_without_dropping_itself_slice_5() =>
    Judge("break", 5);

  [Fact]
  public void Every_structure_breaks_whole_and_refunds_without_dropping_itself_slice_6() =>
    Judge("break", 6);

  [Fact]
  public void Every_structure_breaks_whole_and_refunds_without_dropping_itself_slice_7() =>
    Judge("break", 7);

  [Fact]
  public void Every_structure_breaks_whole_and_refunds_without_dropping_itself_slice_8() =>
    Judge("break", 8);

  [Fact]
  public void Every_structure_breaks_whole_and_refunds_without_dropping_itself_slice_9() =>
    Judge("break", 9);

  [Fact]
  public void Every_structure_breaks_whole_and_refunds_without_dropping_itself_slice_10() =>
    Judge("break", 10);

  [Fact]
  public void Every_structure_breaks_whole_and_refunds_without_dropping_itself_slice_11() =>
    Judge("break", 11);

  [Fact]
  public void Every_structure_breaks_whole_and_refunds_without_dropping_itself_slice_12() =>
    Judge("break", 12);

  [Fact]
  public void Every_structure_breaks_whole_and_refunds_without_dropping_itself_slice_13() =>
    Judge("break", 13);

  [Fact]
  public void Every_structure_breaks_whole_and_refunds_without_dropping_itself_slice_14() =>
    Judge("break", 14);

  [Fact]
  public void Every_structure_breaks_whole_and_refunds_without_dropping_itself_slice_15() =>
    Judge("break", 15);

  [Fact]
  public void Every_structure_breaks_whole_and_refunds_without_dropping_itself_slice_16() =>
    Judge("break", 16);

  [Fact]
  public void Every_structure_breaks_whole_and_refunds_without_dropping_itself_slice_17() =>
    Judge("break", 17);

  [Fact]
  public void Every_structure_breaks_whole_and_refunds_without_dropping_itself_slice_18() =>
    Judge("break", 18);

  [Fact]
  public void Every_structure_breaks_whole_and_refunds_without_dropping_itself_slice_19() =>
    Judge("break", 19);

  [Fact]
  public void Every_structure_breaks_whole_and_refunds_without_dropping_itself_slice_20() =>
    Judge("break", 20);

  [Fact]
  public void Every_structure_breaks_whole_and_refunds_without_dropping_itself_slice_21() =>
    Judge("break", 21);

  [Fact]
  public void Every_structure_breaks_whole_and_refunds_without_dropping_itself_slice_22() =>
    Judge("break", 22);

  [Fact]
  public void Every_structure_breaks_whole_and_refunds_without_dropping_itself_slice_23() =>
    Judge("break", 23);

  // Fails when the break law's slices drop or repeat a structure or part, hold two parts of one structure, pass the
  // case cap, key no variant for a known finding, or fall below the structure or variant floors.
  [Fact]
  public void The_break_slices_hold_every_structure_once_over_the_floors() {
    BreakUnit[][] slices = BreakSlices.Value;
    ExBlockDef[] scope = BreakScope();
    for (int at = 0; at < slices.Length; at++)
      output.WriteLine(
        $"break slice {at}: {slices[at].Length} structure(s) or part(s), at most {slices[at].Sum(unit => unit.Bound)} case(s): "
          + string.Join(
            ", ",
            slices[at]
              .Select(unit =>
                unit.Of == 1
                  ? TypeOf(unit.Def)
                  : $"{TypeOf(unit.Def)} part {unit.Part} of {unit.Of}"
              )
          )
      );
    BreakUnit[] dealt = [.. slices.SelectMany(slice => slice)];
    Assert.Equal(
      scope.Select(TypeOf),
      dealt
        .Where(unit => unit.Part == 0)
        .Select(unit => TypeOf(unit.Def))
        .OrderBy(code => code, StringComparer.Ordinal)
    );
    foreach (ExBlockDef def in scope) {
      BreakUnit[] parts = [.. dealt.Where(unit => unit.Def == def)];
      Assert.True(
        parts.Length > 0
          && parts.All(unit => unit.Of == parts.Length)
          && parts
            .Select(unit => unit.Part)
            .Order()
            .SequenceEqual(Enumerable.Range(0, parts.Length)),
        $"{TypeOf(def)} is dealt as parts {string.Join(", ", parts.Select(unit => $"{unit.Part} of {unit.Of}"))}, "
          + "not each of its parts once"
      );
    }
    for (int at = 0; at < slices.Length; at++) {
      Assert.True(
        slices[at].Select(unit => unit.Def).Distinct().Count()
          == slices[at].Length,
        $"break slice {at} holds two parts of one structure"
      );
      int bound = slices[at].Sum(unit => unit.Bound);
      Assert.True(
        bound <= BreakSliceCap,
        $"break slice {at} holds up to {bound} case(s), over the cap of {BreakSliceCap}: "
          + "the scope needs more slices, or one stage of a structure passes the cap alone"
      );
    }
    if (BreakSample.FromEnvironment().Filtered)
      return;
    Assert.True(
      scope.Length >= Floors["break"],
      $"the break slices hold {scope.Length} iiex structure(s), below the floor of {Floors["break"]}"
    );
    int variants = scope.Sum(VariantCount);
    Assert.True(
      variants >= BreakVariantFloor,
      $"the break slices hold {variants} iiex variant(s), below the floor of {BreakVariantFloor}"
    );
    HashSet<string> codes = [.. SliceCodes(scope)];
    string[] unplaced =
    [
      .. (Known.GetValueOrDefault("break") ?? []).Keys.Where(key =>
        !codes.Contains(key)
      ),
    ];
    Assert.True(
      unplaced.Length == 0,
      "known break findings keying no variant of any slice: "
        + string.Join(", ", unplaced)
    );
  }

  // Fails when the control law stops judging the blocks that declare controls.
  [Fact]
  public void Every_declared_control_is_whole_and_selected_with_its_id() =>
    Judge("control");

  // Fails when a structure's footprint or reserved cell is taken by a solid block and the placement still lands.
  [Fact]
  public void Every_placement_refuses_a_taken_footprint_cell_and_writes_nothing() =>
    Judge("occupied");

  // Fails when a control answers an empty hand with no help line, or a part, a box with no id or a control
  // offers a help line whose click changes nothing.
  [Fact]
  public void Every_built_control_offers_help_that_matches_its_clicks() =>
    Judge("help");

  // Fails when a fire takes a flame's click from the held item, or a help line lists a flame without sneak.
  [Fact]
  public void Every_fire_leaves_a_flame_to_the_held_item() => Judge("flame");

  // Fails when a box of a built block has no purpose: a control box no click answers, a part cut up in a cell,
  // more than four boxes with no id in a cell, or a collision box under no selection box.
  [Fact]
  public void Every_box_of_a_built_block_is_there_for_something() =>
    Judge("box purpose");

  // Fails when a planned cell with no box selects, collides or answers a face solid, or a filler cell's particle
  // boxes differ from its collision boxes.
  [Fact]
  public void Every_empty_planned_cell_is_empty() => Judge("empty cell");

  // Fails when a body box of a built machine shows less than the machine's own readings.
  [Fact]
  public void Every_selection_box_of_a_built_machine_shows_its_readings() =>
    Judge("readings");

  // Fails when a layout names a code no registered block carries.
  [Fact]
  public void Every_multiblock_completes_on_family_blocks_in_every_facing() =>
    Judge("multiblock");

  // Fails when a BlockEntityMultiblockStructure no longer adds the layout check.
  [Fact]
  public void Every_multiblock_layout_has_an_entity_that_checks_it() =>
    Judge("multiblock layout");

  // Fails when a megablock skips raising its fillers on placement.
  [Fact]
  public void Every_megablock_holds_its_fillers_exactly_while_it_stands() =>
    Judge("megablock");

  // Fails when a placed block draws nothing or draws outside its footprint, at placement, at a stage or formed,
  // or when the draw law takes 120 s or longer.
  [Fact]
  public void Every_placed_block_draws_inside_its_footprint() {
    TimeSpan elapsed = LawOf("draw").Elapsed;
    output.WriteLine($"draw law wall time: {elapsed.TotalSeconds:0.0} s");
    Assert.True(
      elapsed < TimeSpan.FromSeconds(120),
      $"the draw law took {elapsed.TotalSeconds:0.0} s, over its 120 s"
    );
    Judge("draw");
  }

  // Fails when a driven element or port lip is drawn off its run's angle (mutants: mill cycle +0.3 rad, ns mill
  // unsigned, breast wheel lips swapped, blower axle off vanilla's, mill cycle at weight 0 or without its roll set).
  [Fact]
  public void Every_driven_element_is_drawn_at_its_runs_angle() =>
    Judge("drive");

  // Fails when a placed block entity's drawing does not turn with its facing, such as a loaded charging box drawn
  // as the north one whatever its side (mutant: the heap tesselated at angle 0).
  [Fact]
  public void Every_block_entity_drawing_turns_with_its_facing() =>
    Judge("facing");

  // Fails when a block entity's GetBlockInfo throws on the state its placement leaves.
  [Fact]
  public void Every_block_entity_shows_its_info_fresh_ticked_and_reloaded() =>
    Judge("info");

  // Fails when a block entity writes a key its FromTreeAttributes never reads back.
  [Fact]
  public void Every_block_entity_reloads_with_its_tree_and_info() =>
    Judge("reload");

  // Fails when a network node's placement skips computing its possible orientations.
  [Fact]
  public void Every_block_stands_as_it_was_when_a_neighbour_comes_and_goes() =>
    Judge("neighbour");

  // Fails when IsValidNetworkNeighbour stops asking whether the neighbour couples on its side, and
  // when a member's connector stops joining the pairs it joined.
  [Fact]
  public void Every_network_member_joins_both_ways_or_not_at_all() =>
    Judge("network");

  // Fails when a port loses a face, such as the Watt engine its steam inlet, and when a pipe stops
  // coupling to a port face it coupled to.
  [Fact]
  public void Every_port_face_couples_to_the_members_facing_it() =>
    Judge("network port");

  // Fails when a click with an item a block's help names changes nothing.
  [Fact]
  public void Every_block_answers_every_click_its_help_names() =>
    Judge("interaction");

  // Fails when a break leaves a stack the block entity accepted undropped.
  [Fact]
  public void Every_block_entity_keeps_what_it_accepts_and_drops_it_when_broken() =>
    Judge("container");

  // Fails when a charging tank swallows a click with burden, neither filling its tank nor saying
  // why.
  [Fact]
  public void Every_formed_structure_answers_every_click_its_help_names() =>
    Judge("formed interaction");

  // Fails when a charging tank forgets its tank over a reload.
  [Fact]
  public void Every_formed_cell_keeps_what_it_accepts_and_drops_it_when_broken() =>
    Judge("formed container");

  private static Dictionary<string, string> BoxAllowed() =>
    Owned(
        "the foundation's border stands higher than the floor of the bed inside it, so no one box covers both; the boxes are "
          + "the pinned ones, SandBedBoxesTests",
        new[]
        {
          "has part foundation as 4 selection boxes in its cell that no other id's box cuts",
          "has part foundation as 3 selection boxes in its cell at (3, 0, 0) that no other id's box cuts",
          "has part foundation as 2 selection boxes in its cell at (2, 0, 0) that no other id's box cuts",
          "has part foundation as 2 selection boxes in its cell at (1, 0, 0) that no other id's box cuts",
          "has part foundation as 2 selection boxes in its cell at (3, 0, -1) that no other id's box cuts",
          "has part foundation as 2 selection boxes in its cell at (0, 0, -1) that no other id's box cuts",
          "has part foundation as 2 selection boxes in its cell at (3, 0, -2) that no other id's box cuts",
          "has part foundation as 2 selection boxes in its cell at (0, 0, -2) that no other id's box cuts",
          "has part foundation as 2 selection boxes in its cell at (3, 0, -3) that no other id's box cuts",
          "has part foundation as 2 selection boxes in its cell at (0, 0, -3) that no other id's box cuts",
          "has part foundation as 2 selection boxes in its cell at (3, 0, -4) that no other id's box cuts",
          "has part foundation as 2 selection boxes in its cell at (0, 0, -4) that no other id's box cuts",
          "has part foundation as 3 selection boxes in its cell at (3, 0, -5) that no other id's box cuts",
          "has part foundation as 2 selection boxes in its cell at (2, 0, -5) that no other id's box cuts",
          "has part foundation as 2 selection boxes in its cell at (1, 0, -5) that no other id's box cuts",
          "has part foundation as 3 selection boxes in its cell at (0, 0, -5) that no other id's box cuts",
        }.Select(cell => $"iiex:casting-sandbed-n {cell}")
      )
      .Concat(
        Owned(
          "the machine stands with no tool fitted and the hand is empty; the fitting line shows with the tool in hand and the "
            + "taking line once one is fitted, DrillPressStationTests and ShaperStationTests",
          [
            "iiex:forming-drillingpress-n has a control bit in its cell at (0, 1, 1) that no click answers and whose info is the body's",
            "iiex:forming-shaper-n has a control cutter in its cell at (0, 1, 0) that no click answers and whose info is the body's",
            "iiex:forming-shapermirror-n has a control cutter in its cell at (0, 1, 0) that no click answers and whose info is the body's",
          ]
        )
      )
      .Concat(
        Owned(
          "no chips lie on the machine and the hand is empty; the foot gives the chips once a job has cut some, "
            + "DrillPressStationTests and ShaperStationTests",
          [
            "iiex:forming-drillingpress-n has a control foot in its cell that no click answers and whose info is the body's",
            "iiex:forming-shaper-n has a control foot in its cell that no click answers and whose info is the body's",
            "iiex:forming-shapermirror-n has a control foot in its cell that no click answers and whose info is the body's",
          ]
        )
      )
      .Concat(
        Owned(
          "the controls are boxed and their actions are designed, not built",
          [
            "iiex:boilercornish-n has a control ashpit in its cell at (0, 0, 1) that no click answers and whose info is the body's",
            "iiex:boilercornish-n has a control ashpit in its cell that no click answers and whose info is the body's",
            "iiex:boilercornish-n has a control damper in its cell at (1, 0, 0) that no click answers and whose info is the body's",
            "iiex:boilercornish-n has a control damper in its cell at (1, 1, 0) that no click answers and whose info is the body's",
            "iiex:boilercornish-n has a control fluedoore in its cell at (1, 0, 0) that no click answers and whose info is the body's",
            "iiex:boilercornish-n has a control fluedoorw in its cell at (-1, 0, 0) that no click answers and whose info is the body's",
            "iiex:boilercornish-n has a control slits in its cell at (0, 1, 1) that no click answers and whose info is the body's",
            "iiex:boilercornish-n has a control stopvalve in its cell at (1, 2, -5) that no click answers and whose info is the body's",
            "iiex:boilercornish-n has a control testcockb in its cell at (0, 1, 1) that no click answers and whose info is the body's",
            "iiex:boilercornish-n has a control testcockm in its cell at (0, 1, 1) that no click answers and whose info is the body's",
            "iiex:boilercornish-n has a control testcockt in its cell at (0, 2, 0) that no click answers and whose info is the body's",
            "iiex:enginewatt-n has a control barocock in its cell at (0, 1, 0) that no click answers and whose info is the body's",
            "iiex:enginewatt-n has a control catch in its cell at (0, 0, -1) that no click answers and whose info is the body's",
            "iiex:enginewatt-n has a control catch in its cell at (0, 1, -1) that no click answers and whose info is the body's",
            "iiex:enginewatt-n has a control catch in its cell at (0, 2, -1) that no click answers and whose info is the body's",
            "iiex:enginewatt-n has a control counterlid in its cell at (0, 4, -2) that no click answers and whose info is the body's",
            "iiex:enginewatt-n has a control counterlid in its cell at (0, 4, -3) that no click answers and whose info is the body's",
            "iiex:enginewatt-n has a control injection in its cell that no click answers and whose info is the body's",
          ]
        )
      )
      .Concat(
        Owned(
          "the chimney steps in half a cell up, and over the step its four walls stand round the open flue; no one box "
            + "covers either",
          new[]
          {
            "2 selection boxes in its cell at (0, 2, -1)",
            "2 selection boxes in its cell at (1, 2, -1)",
            "2 selection boxes in its cell at (2, 2, -1)",
            "2 selection boxes in its cell at (0, 2, 0)",
            "2 selection boxes in its cell at (2, 2, 0)",
            "2 selection boxes in its cell at (0, 2, 1)",
            "2 selection boxes in its cell at (1, 2, 1)",
            "2 selection boxes in its cell at (2, 2, 1)",
            "2 selection boxes in its cell at (0, 3, -1)",
            "2 selection boxes in its cell at (2, 3, -1)",
            "2 selection boxes in its cell at (0, 3, 1)",
            "2 selection boxes in its cell at (2, 3, 1)",
            "6 selection boxes in its cell at (0, 4, -1)",
            "6 selection boxes in its cell at (2, 4, -1)",
            "6 selection boxes in its cell at (0, 4, 1)",
            "6 selection boxes in its cell at (2, 4, 1)",
            "3 selection boxes in its cell at (1, 4, -1)",
            "3 selection boxes in its cell at (0, 4, 0)",
            "3 selection boxes in its cell at (2, 4, 0)",
            "3 selection boxes in its cell at (1, 4, 1)",
          }.Select(boxes =>
            $"iiex:furnace-coldblasttop-n has part chimney as {boxes} that no other id's box cuts"
          )
        )
      )
      .Concat(
        Owned(
          "the brick steps in four times a course and stands in walls round the open shaft; no one box covers either",
          new[]
          {
            "y7bare as 8 selection boxes in its cell at (-2, 2, -1)",
            "y7bare as 4 selection boxes in its cell at (-2, 2, 0)",
            "y7bare as 8 selection boxes in its cell at (-2, 2, 1)",
            "y7bare as 4 selection boxes in its cell at (-1, 2, -1)",
            "y7bare as 4 selection boxes in its cell at (-1, 2, 1)",
            "y7bare as 8 selection boxes in its cell at (0, 2, -1)",
            "y7bare as 4 selection boxes in its cell at (0, 2, 0)",
            "y7bare as 8 selection boxes in its cell at (0, 2, 1)",
            "y8bare as 2 selection boxes in its cell at (-2, 3, -1)",
            "y8bare as 2 selection boxes in its cell at (-2, 3, 1)",
            "y8bare as 2 selection boxes in its cell at (-2, 4, -1)",
            "y8bare as 2 selection boxes in its cell at (-2, 4, 1)",
            "y8bare as 2 selection boxes in its cell at (0, 3, -1)",
            "y8bare as 2 selection boxes in its cell at (0, 3, 1)",
            "y8bare as 2 selection boxes in its cell at (0, 4, -1)",
            "y8bare as 2 selection boxes in its cell at (0, 4, 1)",
            "y9bare as 4 selection boxes in its cell at (-2, 4, -1)",
            "y9bare as 2 selection boxes in its cell at (-2, 4, 0)",
            "y9bare as 4 selection boxes in its cell at (-2, 4, 1)",
            "y9bare as 2 selection boxes in its cell at (-1, 4, -1)",
            "y9bare as 2 selection boxes in its cell at (-1, 4, 1)",
            "y9bare as 4 selection boxes in its cell at (0, 4, -1)",
            "y9bare as 2 selection boxes in its cell at (0, 4, 0)",
            "y9bare as 4 selection boxes in its cell at (0, 4, 1)",
          }.Select(boxes =>
            $"iiex:furnace-cupolatop-n has part {boxes} that no other id's box cuts"
          )
        )
      )
      .Concat(
        Owned(
          "the ring moves the damper only with a chain hung to a chimney top, and the law builds the pull alone; "
            + "PuddlingPullTests",
          [
            "iiex:furnace-puddlingpull-n has a control pull in its cell that no click answers and whose info is the body's",
          ]
        )
      )
      .ToDictionary();
}
