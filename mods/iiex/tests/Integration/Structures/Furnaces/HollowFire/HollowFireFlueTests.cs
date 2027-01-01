using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib;
using ExpandedLib.Assembling;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Flue;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;
using static IronIndustryExpanded.Structures.Furnaces.HollowFire.HollowFireLayout;
using static IronIndustryExpanded.Tests.HollowFireSite;

namespace IronIndustryExpanded.Tests;

/// <summary>The hollow fire's flue: what its three stages pay, draw and stand on, put on and taken off.</summary>
[Collection(IiexWorldCollection.Name)]
public class HollowFireFlueTests {
  private static readonly string[] MouthParts =
  [
    "Frame/Roof/PlateB1a",
    "Frame/Roof/PlateB1b",
    "Frame/Roof/PlateB2a",
    "Frame/Roof/PlateB2b",
    "Frame/Roof/PlateC1a",
    "Frame/Roof/PlateC1b",
    "Frame/Roof/PlateC2a",
    "Frame/Roof/PlateC2b",
    "Masonry/Top/TopC1",
    "Masonry/Top/TopC2",
    "Masonry/Top/TopC2B",
    "Masonry/Top/TopC3",
    "Masonry/Top/TopC3B",
    "Masonry/Top/TopC4",
  ];

  private static readonly string[] Replaced =
  [
    "Frame/Roof/PlateB1",
    "Frame/Roof/PlateB2",
    "Frame/Roof/PlateC1",
    "Frame/Roof/PlateC2",
    "Masonry/Top/Top3",
    "Masonry/Top/Top4",
  ];

  private static readonly string[] Hood =
  [
    .. new[]
    {
      "FloorBack",
      "FloorW",
      "FloorE",
      "WallW",
      "WallE",
      "Head",
      "Front",
      "FrontHead",
      "FrontStep",
      "BevelW",
      "BevelE",
      "BevelC",
      "RakeWA",
      "RakeEA",
      "RakeWB",
      "RakeEB",
      "GableW1",
      "GableE1",
      "GableW2",
      "GableE2",
      "GableW3",
      "GableE3",
      "Corbel",
    }.Select(n => "Masonry/Flue/" + n),
  ];

  private static readonly string[] Irons =
  [
    .. new[]
    {
      "FootBarW",
      "FootBarE",
      "FootToeW",
      "FootToeE",
      "FootHeadW",
      "FootHeadE",
      "ThroatTop",
      "ThroatLegW",
      "ThroatLegE",
    }
      .Concat(
        from strap in new[] { "Strap1", "Strap2" }
        from part in new[]
        {
          "Top",
          "SideW",
          "SideE",
          "RakeWA",
          "RakeEA",
          "RakeWB",
          "RakeEB",
          "FootW",
          "FootE",
          "BoltW",
          "BoltE",
        }
        select strap + part
      )
      .Select(n => "Frame/FlueIrons/" + n),
  ];

  // The hood's boxes in voxels of the principal's frame: x, y and z, each from and to.
  private static readonly double[][] HoodBoxes =
  [
    [-12, 0, 32, 38, 2, 26],
    [-8, 0, 38, 44, 2, 26],
    [-2, 0, 44, 48, 0, 23],
    [-2, 0, 32, 44, 0, 2],
    [16, 28, 32, 38, 2, 26],
    [16, 24, 38, 44, 2, 26],
    [16, 18, 44, 48, 0, 23],
    [16, 18, 32, 44, 0, 2],
    [0, 2, 32, 48, 0, 16],
    [14, 16, 32, 48, 0, 16],
    [2, 14, 32, 34, 0, 16],
    [2, 14, 46, 48, 0, 16],
    [0, 2, 32, 46, 16, 22],
    [14, 16, 32, 46, 16, 22],
    [0, 16, 46, 48, 16, 23],
    [0, 16, 32, 44, 22, 26],
    [2, 4, 32, 34, 16, 22],
    [12, 14, 32, 34, 16, 22],
  ];

  // The box the irons add, whole in the one cell.
  private const string IronsBox = "-2 18 44 48 23 26";
  private static readonly Vec3i IronsCell = new(0, 2, 1);

  private static readonly Vec3i[] Above =
  [
    .. from x in new[] { -1, 0, 1 }
    from z in new[] { 0, 1 }
    select new Vec3i(x, 2, z),
  ];

  // The hood's boxes cut to one cell.
  private static IEnumerable<string> Cut(Vec3i at) {
    int[] low = [at.X * 16, at.Y * 16, at.Z * 16];
    foreach (double[] box in HoodBoxes) {
      double[] cut =
      [
        .. box.Select((v, i) => Math.Clamp(v, low[i / 2], low[i / 2] + 16)),
      ];
      if (cut[0] < cut[1] && cut[2] < cut[3] && cut[4] < cut[5])
        yield return HollowFireSite.Text(cut);
    }
  }

  private static JToken[] Stages() =>
    [
      .. BlockHollowFire.Definitions("iiex").Single().ToJson()[
        "entityBehaviors"
      ]!.Single(b => (string?)b["name"] == "ExRightClickConstructable")[
        "properties"
      ]!["refits"]!.Single()["stages"]!,
    ];

  // Fails when a stage pays another count, tool or clay that comes back (mutants: FlueBricks 7, FlueRods 5, FlueBolts
  // 9, the clay's spent dropped).
  [Theory]
  [InlineData(0, "game:chisel-*", "1 game:clay-fire spent")]
  [InlineData(
    1,
    "iiex:trowel-*",
    "2 game:clay-fire spent, 8 game:refractorybrick-fired-*"
  )]
  [InlineData(2, "game:wrench-*", "1 iiex:bolt, 4 game:rod-iron")]
  public void Each_stage_pays_its_bill(int stage, string tool, string bill) {
    JToken row = Stages()[stage];

    Assert.Contains(tool, row.ToString());
    Assert.Equal(
      bill,
      string.Join(
        ", ",
        row["requireStacks"]!
          .Select(s =>
            $"{s["quantity"]} {s["code"]}"
            + ((bool?)s["spent"] == true ? " spent" : "")
          )
          .Order()
      )
    );
  }

  // Fails when the hood's boxes stand from another stage (mutant: `iiex:flue/hood` changed to `iiex:flue/mouth` in one
  // cell's boxes) or a slab lies over the bare roof.
  [Fact]
  public void The_hoods_boxes_stand_from_the_second_stage() {
    var bare = new HollowFireSite();
    Dictionary<Vec3i, string[]> before = Above.ToDictionary(
      a => a,
      a => bare.Boxes(a)
    );
    Assert.All(
      before,
      c => Assert.Equal(c.Key.X != 0 && c.Key.Z == 1 ? 1 : 0, c.Value.Length)
    );
    for (int stages = 0; stages <= 3; stages++) {
      var site = new HollowFireSite();
      site.Pay(stages);
      foreach (Vec3i at in Above)
        Assert.Equal(
          stages < 2
            ? before[at]
            :
            [
              .. before[at]
                .Concat(Cut(at))
                .Concat(stages == 3 && at.Equals(IronsCell) ? [IronsBox] : [])
                .Order(),
            ],
          site.Boxes(at)
        );
    }
  }

  // Fails when a stage draws a part late, early or not at all, or leaves a cut plate whole (mutants: a name dropped
  // from the mouth's elements, Top4 dropped from its removes).
  [Fact]
  public void Each_part_is_drawn_from_its_stage() {
    HashSet<string> drawn =
    [
      .. HollowFireBuildTests.Drawn().Select(e => e.Path),
    ];
    string[][] parts = [MouthParts, Hood, Irons];
    Assert.Empty(parts.SelectMany(p => p).Concat(Replaced).Except(drawn));
    for (int stages = 0; stages <= 3; stages++) {
      var site = new HollowFireSite();
      site.Pay(stages);
      for (int i = 0; i < parts.Length; i++)
        Assert.All(
          parts[i],
          path => Assert.True(site.Draws(path) == (i < stages), path)
        );
      Assert.All(
        Replaced,
        path => Assert.True(site.Draws(path) == (stages == 0), path)
      );
    }
  }

  // Fails when the flue does not come off (mutant: ComesOff dropped) or leaves a part or a box behind.
  [Fact]
  public void Put_on_and_taken_off_the_fire_is_as_before() {
    var site = new HollowFireSite();
    string[] elements = site.Elements;
    string[][] boxes = [.. Above.Select(site.Boxes)];

    site.Pay(3);
    Assert.Equal("", site.Pack);
    Assert.NotEqual(elements, site.Elements);
    site.TakeOff();

    Assert.Equal(elements, site.Elements);
    Assert.Equal(boxes, Above.Select(site.Boxes));
    Assert.Equal(
      "1 iiex:bolt, 4 game:rod-iron, 8 game:refractorybrick-fired-tier1",
      site.Pack
    );
  }

  // Fails when a stage is paid on another player's land (mutant: the claim dropped from PayRefit), or the player reads
  // another line.
  [Theory]
  [InlineData(0)]
  [InlineData(1)]
  [InlineData(2)]
  public void A_neighbours_claim_on_the_fire_refuses_each_stage(int paid) {
    var site = new HollowFireSite();
    TestWorld world = site.Rig.World;
    site.Pay(paid);
    string pack = site.Pack;
    string[] elements = site.Elements;
    string[][] boxes = [.. Above.Select(site.Boxes)];
    ClaimedLand.Take(world, [site.Rig.Fire.Pos]);

    site.Click(Tools[paid], false);

    Assert.Equal(paid, site.Rcc.RefitStagesBuilt(Flue));
    Assert.Equal(pack, site.Pack);
    Assert.Equal(elements, site.Elements);
    Assert.Equal(boxes, Above.Select(site.Boxes));

    string line = Lang.Get(ExlibLang.IngameerrorExlibRefitClaimed);
    ClientTwin.Stand(world, site.Rig.Fire);
    world
      .ClientApi.World.Claims.TestAccess(
        Arg.Any<IPlayer>(),
        Arg.Is<BlockPos>(p => p.Equals(site.Rig.Fire.Pos)),
        EnumBlockAccessFlags.BuildOrBreak
      )
      .Returns(EnumWorldAccessResponse.LandClaimed);
    site.Rig.Block.Clicks.Run(
      world.ClientApi.World,
      site.Rig.Player.Player,
      new BlockSelection {
        Position = site.Rig.Fire.Pos.Copy(),
        Face = BlockFacing.UP,
      },
      null
    );
    world
      .ClientApi.Received(1)
      .TriggerIngameError(Arg.Any<object>(), "refitclaimed", line);
  }

  private static string TypeIn(string code) =>
    code.Contains($"-{BrickFlueDefinitions.Junction}-")
      ? BrickFlueDefinitions.Junction
      : BrickFlueDefinitions.Straight;

  // A flue's other forms drop its item, which has to stand first.
  private static void DefineFlues(TestWorld world) {
    foreach (ExBlockDef def in BrickFlueDefinitions.Definitions("iiex"))
      foreach (
        DefinitionCodes.Registered variant in DefinitionCodes
          .Expand(def)
          .OrderByDescending(v =>
            v.Code.EndsWith($"-{BrickFlueDefinitions.ItemOfType(TypeIn(v.Code))}")
          )
      )
        world.DefineBlock(def, variant);
  }

  // Fails when the cells round the hood are not told of the last stage (mutant: RefitCells.Tell dropped from
  // StageChanged), or the flue behind it turns, or is on the fire before its irons or open after them.
  [Fact]
  public void The_flue_behind_is_on_the_fire_when_the_irons_are_on() {
    var site = new HollowFireSite();
    TestWorld world = site.Rig.World;
    DefineFlues(world);
    BlockPos behind = site.Rig.Fire.Pos.AddCopy(0, 2, -1);
    var told = new HashSet<BlockPos>();
    world
      .Accessor.When(a => a.TriggerNeighbourBlockUpdate(Arg.Any<BlockPos>()))
      .Do(ci => {
        foreach (BlockFacing face in BlockFacing.ALLFACES)
          told.Add(ci.Arg<BlockPos>().AddCopy(face));
        world.NotifyNeighbours(ci.Arg<BlockPos>());
      });
    Block Flue(string form) =>
      world.World.GetBlock(new AssetLocation("iiex:flue-" + form))!;
    world.Place(behind, Flue("junction-red-es"));
    world.Place(behind.EastCopy(), Flue("straight-red-we"));
    int Fires() => FlueRun.Through(world.Accessor, behind)!.Inlets.Count;
    int Open() =>
      FlueRun
        .Through(world.Accessor, behind)!
        .OpenEnds.Count(e => e.Cell.Equals(behind));

    Assert.Equal(1, Open());
    site.Pay(2);
    Assert.Equal(1, Open());
    Assert.Equal(0, Fires());
    told.Clear();
    site.Click(Tools[2], false);

    Assert.Equal(1, Fires());
    Assert.Equal(0, Open());
    Assert.Contains(behind, told);
    Assert.Equal("flue-junction-red-es", world.GetBlock(behind).Code.Path);
  }

  // Fails when a flue on the hood keeps a hand from a door's lever, the blast valve or the stopping, or a block round
  // the fire is left out of the look (mutant: the neighbours dropped from ControlReach.Findings).
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void The_controls_are_reached_round_the_blocks_beside_the_fire(
    bool flue
  ) {
    Cuboidf[] cube = [new Cuboidf(0f, 0f, 0f, 1f, 1f, 1f)];
    // The flue behind the hood, or two blocks over the blast valve's face.
    (Vec3i, Cuboidf[])[] neighbours = flue
      ? [(new Vec3i(0, 2, -1), cube)]
      : [(new Vec3i(0, 0, -1), cube), (new Vec3i(0, 1, -1), cube)];

    string[] findings =
    [
      .. ControlReach.Findings(new HollowFireSite().Rig.Block, [], neighbours),
    ];

    if (flue)
      Assert.Empty(findings);
    else {
      Assert.NotEmpty(findings);
      Assert.All(findings, f => Assert.Contains(" control cock in ", f));
    }
  }

  // Fails when a lit or laden fire is worked on, or unlit coke holds the work (mutants: the Lit or the HasStock
  // answer of RefitHeldBy dropped).
  [Theory]
  [InlineData("coke", null)]
  [InlineData("piece", "game:ingameerror-iiex-hollowfire-refitstock")]
  [InlineData("lit", "game:ingameerror-iiex-hollowfire-refitlit")]
  public void A_lit_or_laden_fire_is_not_worked_on(string state, string? held) {
    void Fill(HollowFireSite site) {
      site.Rig.Fire.ToggleWest();
      site.Rig.Fire.ToggleEast();
      Assert.Equal(Refusal.None, site.Coke());
      if (state == "piece")
        Assert.Equal(Refusal.None, site.Lay());
      if (state == "lit")
        Assert.Equal(Refusal.None, site.Rig.Fire.TryLight());
    }
    var bare = new HollowFireSite();
    Fill(bare);
    bare.Pay(0);
    Assert.Equal(
      held,
      bare.Rig.Fire.RefitHeldBy(
        bare.Rcc.Refits[0],
        bare.Rcc.Refits[0].Stages[0]
      )
    );
    bare.Click(Tools[0], false);
    Assert.Equal(held == null ? 1 : 0, bare.Rcc.RefitStagesBuilt(Flue));

    var whole = new HollowFireSite();
    whole.Pay(3);
    Fill(whole);
    whole.Click(Tools[2], true);
    Assert.Equal(held == null ? 2 : 3, whole.Rcc.RefitStagesBuilt(Flue));
  }

  // Fails when a half built fire is laid, fuelled, lit or blown, or a marked or whole one is not (mutant: IsWorking
  // reads IsConstructed alone).
  [Theory]
  [InlineData(0, true)]
  [InlineData(1, false)]
  [InlineData(2, false)]
  [InlineData(3, true)]
  public void A_fire_with_its_flue_begun_does_no_work(int stages, bool works) {
    var site = new HollowFireSite();
    var fire = site.Rig.Fire;
    site.Pay(stages);
    fire.ToggleWest();
    fire.ToggleEast();
    Refusal answer = works ? Refusal.None : Refusal.Refitting;

    Assert.Equal(works, fire.IsWorking);
    Assert.Equal(works, fire.CanIgnite);
    Assert.Equal(works, fire.TakesCoke);
    Assert.Equal(answer, site.Lay());
    Assert.Equal(answer, site.Coke());
    Assert.Equal(answer, fire.TryLight());
    Assert.Equal(works, fire.Lit);

    BlockPos seat = HollowFireBlockTests.Origin.AddCopy(2, 0, 1);
    site.Rig.World.Place(
      seat,
      TestBlocks.Configure(
        new Block(),
        "game:bellows-east",
        3000,
        ("side", "east")
      )
    );
    fire.BlowAirInto(
      site.Rig.World.World,
      seat.WestCopy(),
      0.2f,
      BlockFacing.WEST
    );
    Assert.Equal(works, fire.Stroke > 0f);
  }

  // Fails when a fire with its flue marked or begun names its blast, or a finished one does not (mutants: the marked, then
  // the begun state dropped from the blast line's test).
  [Theory]
  [InlineData(0, false)]
  [InlineData(1, false)]
  [InlineData(2, false)]
  [InlineData(3, true)]
  public void A_fire_under_its_flue_s_work_names_no_blast(
    int stages,
    bool named
  ) {
    var site = new HollowFireSite();
    site.Pay(stages);
    var info = new System.Text.StringBuilder();

    site.Rig.Fire.GetBlockInfo(site.Rig.Player.Player, info);

    Assert.Contains("hollowfire-unlit", info.ToString());
    Assert.Equal(named, info.ToString().Contains("hollowfire-source-"));
  }

  // Fails when a half built fire goes on drawing on the main (mutant: IsWorking dropped from DrawMain).
  [Fact]
  public void A_fire_with_its_flue_begun_draws_nothing_from_the_main() {
    var site = new HollowFireSite();
    HollowFireMainTests.Main main = HollowFireMainTests.Join(site.Rig);
    site.Rig.Fire.ToggleCock();
    for (int i = 0; i < 3; i++)
      main.Second(100f, 5.2f);
    Assert.True(site.Rig.Fire.MainBlast > 0f);

    site.Pay(1);
    main.Second(100f, 5.2f);
    Assert.Equal(0f, site.Rig.Fire.MainBlast);

    site.Click(Tools[0], true);
    for (int i = 0; i < 3; i++)
      main.Second(100f, 5.2f);
    Assert.True(site.Rig.Fire.MainBlast > 0f);
  }

  // Fails when a half built fire holds its leaves, its valve or a piece (mutant: TryTake or a toggle asks IsWorking).
  [Fact]
  public void Leaves_valve_and_taking_out_work_with_the_flue_begun() {
    var laden = new HollowFireSite();
    laden.Rig.Fire.ToggleWest();
    laden.Rig.Fire.ToggleEast();
    Assert.Equal(Refusal.None, laden.Lay());
    var site = new HollowFireSite();
    site.Pay(1);
    TreeAttribute tree = site.Saved();
    tree["stock"] = laden.Saved()["stock"];
    site.Load(tree);
    var fire = site.Rig.Fire;
    Assert.False(fire.IsWorking);

    fire.ToggleWest();
    fire.ToggleEast();
    fire.ToggleCock();

    Assert.True(fire.WestLifted && fire.EastLifted && fire.CockOpen);
    Assert.Equal(Refusal.None, fire.TryTake(0f, 10f, out ItemStack? taken));
    Assert.Equal("game:ingot-iron", taken?.Collectible.Code.ToString());
    Assert.False(fire.HasStock);
  }

  // Fails when a flame at a half built fire is sent to the leaves or refused in silence (mutant: the Refitting answer
  // dropped from OnTryIgniteBlock).
  [Fact]
  public void A_flame_at_a_fire_with_its_flue_begun_says_to_finish_it() {
    var site = new HollowFireSite();
    site.Pay(1);
    site.Rig.Fire.ToggleWest();

    Assert.Equal(
      EnumIgniteState.NotIgnitablePreventDefault,
      site.Rig.Block.OnTryIgniteBlock(
        site.Rig.Player.Entity,
        HollowFireBlockTests.Origin,
        0f
      )
    );
    site.Rig.Player.ServerPlayer!.Received(1)
      .SendIngameError("exlib-refit-begun");
  }

  // Fails when a break keeps a paid stage's parts or gives an unpaid one's (mutant: the refits dropped from
  // DropsLosing).
  [Theory]
  [InlineData(1, 1f, "1 game:clay-fire")]
  [InlineData(2, 1f, "3 game:clay-fire, 8 game:refractorybrick-fired-tier1")]
  [InlineData(
    3,
    1f,
    "1 iiex:bolt, 3 game:clay-fire, 4 game:rod-iron, 8 game:refractorybrick-fired-tier1"
  )]
  [InlineData(3, 0f, "1 iiex:bolt, 4 game:rod-iron")]
  public void A_broken_fire_gives_back_the_flue_it_has(
    int stages,
    float ratio,
    string bill
  ) {
    ExRccSettings.ResetForWorld();
    ExRccSettings.RegisterBrokenDropsRatio("iiex", () => ratio);
    ExRccSettings.RegisterBrokenDropsLost("iiex", IiexBreakReturns.Lost);
    try {
      Dictionary<string, int> bare = Broken(0);
      Dictionary<string, int> refitted = Broken(stages);

      Assert.Equal(
        bill,
        string.Join(
          ", ",
          refitted
            .Select(d =>
              (d.Key, Count: d.Value - bare.GetValueOrDefault(d.Key))
            )
            .Where(d => d.Count != 0)
            .Select(d => $"{d.Count} {d.Key}")
            .Order()
        )
      );
    } finally {
      ExRccSettings.ResetForWorld();
    }
  }

  // What the break of a fire with that many stages of its flue spawns, by code.
  private static Dictionary<string, int> Broken(int stages) {
    var site = new HollowFireSite();
    foreach (
      string code in BreakReturnsTests
        .Paid(BlockHollowFire.Definitions("iiex").Single(), 8)
        .Select(p => p.Code)
        .Where(c => !c.Contains('*'))
        .Distinct()
    )
      if (site.Rig.World.World.GetItem(new AssetLocation(code)) == null)
        site.Rig.World.RegisterItem(code);
    if (stages > 0)
      site.Pay(stages);
    var dropped = new Dictionary<string, int>();
    site.Rig.World.World.When(w =>
        w.SpawnItemEntity(
          Arg.Any<ItemStack>(),
          Arg.Any<BlockPos>(),
          Arg.Any<Vec3d>()
        )
      )
      .Do(c => {
        var stack = c.Arg<ItemStack>();
        string code = stack.Collectible.Code.ToString();
        dropped[code] = dropped.GetValueOrDefault(code) + stack.StackSize;
      });
    site.Rig.Fire.OnBlockBroken();
    return dropped;
  }

  private static readonly AlphaTrees.Saved[] SavedFires =
  [
    .. AlphaTrees.All.Where(s =>
      s.Class == "iiex.BlockEntityHollowFire" && s.Tree["refits"] == null
    ),
  ];

  private static int SavedStage(AlphaTrees.Saved save) =>
    (int)save.Tree["currentStage:int"]!;

  private static float SavedCoke(AlphaTrees.Saved save) =>
    (float)save.Tree["coke:float"]!;

  // The stage of a fire with every part on.
  private const int Finished = 8;

  // Fails when a save without the refits' key loads with a flue, loses its stage or is refused one when whole and
  // empty.
  [Fact]
  public void Every_saved_fire_loads_and_takes_the_flue() {
    Assert.Equal(19, SavedFires.Length);
    int taken = 0;
    foreach (AlphaTrees.Saved save in SavedFires) {
      var site = new HollowFireSite();
      site.Rig.World.RegisterItem("iiex:rivet");
      site.Rig.World.RegisterItem("game:ore-bituminouscoal");
      site.Rig.World.RegisterItem("iiex:stock-bloom");
      site.Load(AlphaTrees.Build(save.Tree, site.Rig.World.World));

      Assert.Equal(SavedStage(save), site.Rig.Fire.Stage);
      Assert.Equal(SavedStage(save) == Finished, site.Rig.Fire.IsWorking);
      Assert.Equal(ExRefitState.None, site.Rcc.RefitStateOf(Flue));
      Assert.Equal(SavedCoke(save), site.Rig.Fire.Coke);
      if (SavedStage(save) < Finished)
        continue;
      if (site.Rig.Fire.Lit || site.Rig.Fire.HasStock) {
        site.Pay(0);
        site.Click(Tools[0], false);
        Assert.Equal(0, site.Rcc.RefitStagesBuilt(Flue));
        continue;
      }
      taken++;
      string[] elements = site.Elements;
      var before = AlphaTrees.Values(site.Saved());
      site.Pay(3);
      var other = new HollowFireSite();
      other.Load(site.Saved());
      Assert.Equal(ExRefitState.Complete, other.Rcc.RefitStateOf(Flue));
      site.TakeOff();
      Assert.Equal(elements, site.Elements);
      Assert.Equal(before, AlphaTrees.Values(site.Saved()));
    }
    Assert.Equal(1, taken);
  }

  // The saves as they stand, with the flue of a finished fire written in. Fails when the flue is lost or a fire goes out,
  // loses its coke or its piece, or gets its cleaning door shut over a reload.
  [Fact]
  public void Every_saved_fire_keeps_its_flue_over_a_reload() {
    var bare = new HollowFireSite();
    bare.Pay(3);
    IAttribute flue = bare.Saved()["refits"];
    var lit = new List<bool>();
    foreach (
      AlphaTrees.Saved save in SavedFires.Where(s => SavedStage(s) == Finished)
    ) {
      HollowFireSite Loaded(System.Func<HollowFireSite, TreeAttribute> tree) {
        var site = new HollowFireSite();
        site.Rig.World.RegisterItem("iiex:rivet");
        site.Rig.World.RegisterItem("game:ore-bituminouscoal");
        site.Rig.World.RegisterItem("iiex:stock-bloom");
        site.Load(tree(site));
        return site;
      }
      HollowFireSite first = Loaded(site => {
        TreeAttribute tree = AlphaTrees.Build(save.Tree, site.Rig.World.World);
        tree["refits"] = flue.Clone();
        return tree;
      });
      Assert.True(first.Rig.Fire.HasFlue, save.Name);
      Assert.False(first.Rig.Fire.StoppingOut);
      first.Rig.Fire.ToggleStopping();
      TreeAttribute saved = first.Saved();
      HollowFireSite second = Loaded(_ => saved);

      Assert.True(second.Rig.Fire.HasFlue, save.Name);
      Assert.True(second.Rig.Fire.StoppingOut);
      Assert.Equal(SavedCoke(save), second.Rig.Fire.Coke);
      Assert.Equal(AlphaTrees.Values(saved), AlphaTrees.Values(second.Saved()));
      lit.Add(second.Rig.Fire.Lit && second.Rig.Fire.HasStock);
    }
    Assert.Equal([false, false, true, true], lit.Order());
  }

  // Fails when the state of the flue, asked before the fire is initialised, throws.
  [Fact]
  public void A_fire_with_the_cleaning_door_open_is_read_anew() {
    var site = new HollowFireSite();
    site.Pay(3);
    site.Rig.Fire.ToggleStopping();
    Assert.True(site.Rig.Fire.StoppingOut);

    var fresh = (BlockEntityHollowFire)
      site.Rig.World.Reload(site.Rig.Fire.Pos)!;

    Assert.NotSame(site.Rig.Fire, fresh);
    Assert.True(fresh.HasFlue);
    Assert.True(fresh.StoppingOut);
  }

  // Fails when the diagram's click is not the only one named over a control, or is named with another item in hand
  // (mutants: Help answers `hit` alone, or the diagram's line with it).
  [Fact]
  public void The_diagram_in_hand_is_alone_named_over_a_leaf() {
    var site = new HollowFireSite();
    Assert.Equal(
      ["iiex:blockhelp-hollowfire-leaf"],
      HollowFireBlockTests.LeafHelp(site.Rig, "doorW")
    );
    site.Rig.Player.Hotbar[0].Itemstack = new ItemStack(
      site.Rig.World.RegisterItem("iiex:diagram-furnace-hollowfire-flue")
    );

    Assert.Equal(
      ["exlib:blockhelp-refit-mark"],
      HollowFireBlockTests.LeafHelp(site.Rig, "doorW")
    );
    site.Rcc.MarkRefit(Flue);
    Assert.Equal(
      ["exlib:blockhelp-refit-unmark"],
      HollowFireBlockTests.LeafHelp(site.Rig, "doorW")
    );
  }

  // Fails when a half built fire of an older save moves on, takes the flue or says another line.
  [Fact]
  public void A_half_built_saved_fire_keeps_its_stage_and_is_finished_first() {
    var site = new HollowFireSite();
    site.Rig.World.RegisterItem("game:ore-bituminouscoal");
    TreeAttribute tree = AlphaTrees.Build(
      AlphaTrees.All.Single(s => s.Name == "iiex.BlockEntityHollowFire 0").Tree,
      site.Rig.World.World
    );
    tree.SetInt("currentStage", 5);
    site.Load(tree);

    Assert.Equal(5, site.Rig.Fire.Stage);
    Assert.False(site.Rig.Fire.IsWorking);
    Assert.Equal(Refusal.Unbuilt, site.Coke());
    Assert.Equal("exlib-refit-unfinished", site.Rcc.MarkRefit(Flue).Code);
    Assert.Equal(ExRefitState.None, site.Rcc.RefitStateOf(Flue));
  }

  // Fails when a plain click with a flue at the hood is not taken for its placement, or lays it (mutant: the
  // FlueOpenings arm of BlockBrickFlue.JoinedAt null), or a block that is no part is passed on without sneak.
  [Fact]
  public void The_hood_takes_a_flue_with_sneak_alone() {
    var site = new HollowFireSite();
    TestWorld world = site.Rig.World;
    TestPlayer player = site.Rig.Player;
    DefineFlues(world);
    site.Pay(3);
    player.GameMode = EnumGameMode.Creative;
    var aim = new BlockSelection {
      Position = site.Rig.Fire.Pos.AddCopy(0, 2, 0),
      Face = BlockFacing.NORTH,
      HitPosition = new Vec3d(0.5, 0.5, 0),
    };
    var channel = Substitute.For<IClientNetworkChannel>();
    var control = new HandAssemblyControl(channel, (_, _) => { });
    bool Press(bool sneak) {
      bool taken = control.Press(world.World, player.Player, aim, sneak);
      control.Release();
      return taken;
    }
    int Sent() =>
      channel
        .ReceivedCalls()
        .Count(c => c.GetMethodInfo().Name == "SendPacket");
    player.Hold(
      new(world.World.GetBlock(new AssetLocation("iiex:flue-straight-red-ns")))
    );

    Assert.True(Press(false));
    Assert.Equal(0, Sent());
    Assert.Equal(1, control.Shown!.Joints);
    Assert.Equal("flue-straight-red-ns", control.Shown.Block.Code.Path);
    Assert.True(Press(true));
    Assert.Equal(1, Sent());

    bool Swallowed(bool sneak) {
      player.Entity.Controls.ShiftKey = sneak;
      return world
        .GetBlock(aim.Position)
        .OnBlockInteractStart(world.World, player.Player, aim);
    }
    player.Hold(
      new(TestBlocks.Configure(new Block(), "game:rock-granite", 9151))
    );
    Assert.True(Swallowed(false));
    Assert.False(Swallowed(true));
  }
}
