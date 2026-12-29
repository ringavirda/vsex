using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Forming.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The lathe's two hands as placed: the side each stands to, its drive port and what a standing one gives
/// back.</summary>
public class LatheHandsTests {
  private const string Drawn = "lathe";
  private const string Mirror = "lathemirror";

  private static readonly string[] Sides = ["north", "east", "south", "west"];

  private static FacingWorld World() =>
    new(BlockLathe.Definitions("iiex").ToArray());

  private static Block Held(FacingWorld w) => w.Held<BlockLathe>("side", "n");

  public static TheoryData<string> Looks => [.. Sides];

  // Fails when the apron is declared on another side of the drawing (front south), or the hands are declared to mirror
  // along the apron's axis (face north), the mirrored apron then away from the player.
  [Theory]
  [MemberData(nameof(Looks))]
  public void Both_hands_stand_with_the_apron_toward_the_player(string side) {
    BlockFacing stand = BlockFacing.FromCode(side);
    FacingWorld w = World();
    Block drawn = w.Place(Held(w), stand);

    Assert.Equal(Drawn, drawn.Variant["type"]);
    Assert.Equal(stand, FacingWorld.MeshFacing(BlockFacing.NORTH, drawn));

    List<MegablockStand> stands = MegablockStands.Of(
      w.World.World,
      Held(w),
      FacingWorld.Pos
    );
    Block mirrored = MegablockStands
      .Flipped(stands, stands.Single(s => s.Block == drawn))
      .Block;
    FacingWorld second = World();
    Block held = Held(second);
    MegablockStands.Choose(
      second.World.World,
      second.World.Player().Player,
      held,
      second.World.World.GetBlock(mirrored.Code)
    );
    Block placed = second.Place(held, stand);

    Assert.Equal(Mirror, placed.Variant["type"]);
    Assert.Equal(stand, FacingWorld.MeshFacing(BlockFacing.NORTH, placed));
  }

  // Fails when the mirrored hand's drive cell stays at x 1, or its port faces east.
  [Theory]
  [MemberData(nameof(Looks))]
  public void The_port_and_its_ring_stand_at_the_headstock_end(string side) {
    foreach (
      (string hand, BlockFacing end) in new[]
      {
        (Drawn, BlockFacing.EAST),
        (Mirror, BlockFacing.WEST),
      }
    ) {
      FacingWorld w = World();
      Block placed = w.World.World.GetBlock(
        new AssetLocation($"iiex:forming-{hand}-{side[..1]}")
      );
      BlockFacing outward = ExpandedLib.Helpers.ExOrientation.RotateFacing(
        end,
        ((BlockFilledMegastructure)placed).StructureAngle
      );

      PreviewPort port = Assert.Single(
        CollectibleBehaviorMegablockPreview.Ports(
          w.World.World,
          placed,
          FacingWorld.Pos
        )
      );

      Assert.Equal(FacingWorld.Pos.AddCopy(outward), port.Cell);
      Assert.Equal(outward, port.Face);
    }
  }

  // Fails when the drawn type is renamed: a saved iiex:forming-lathe block would no longer load.
  [Fact]
  public void The_saved_codes_stand_for_each_side() {
    FacingWorld w = World();
    foreach (string side in Sides) {
      Block saved = w.World.World.GetBlock(
        new AssetLocation($"iiex:forming-lathe-{side[..1]}")
      );

      Assert.NotNull(saved);
      Assert.Equal(Drawn, saved.Variant["type"]);
      Assert.Equal(side[..1], saved.Variant["side"]);
    }
  }

  // Fails when the mirrored hand loses ExSideChoice, so a picked or broken one gives a stack of itself.
  [Theory]
  [MemberData(nameof(Looks))]
  public void Either_hand_picks_and_drops_the_drawn_north_stack(string side) {
    foreach (string hand in new[] { Drawn, Mirror }) {
      FacingWorld w = World();
      Block placed = w.World.World.GetBlock(
        new AssetLocation($"iiex:forming-{hand}-{side[..1]}")
      );
      w.World.Place(FacingWorld.Pos, placed);

      ItemStack picked = placed.OnPickBlock(w.World.World, FacingWorld.Pos);
      ItemStack[] dropped = placed.GetDrops(
        w.World.World,
        FacingWorld.Pos,
        w.World.Player().Player
      );

      Assert.Equal("iiex:forming-lathe-n", picked.Block.Code.ToString());
      Assert.Equal(
        "iiex:forming-lathe-n",
        Assert.Single(dropped).Block.Code.ToString()
      );
    }
  }
}

/// <summary>The lathe's two hands at work: the train and the moving boxes.</summary>
[Collection(IiexWorldCollection.Name)]
public class LatheHandsWorkTests : IClassFixture<IiexWorld> {
  private const string Mirror = "lathemirror";

  private readonly IiexWorld _shared;

  public LatheHandsWorkTests(IiexWorld shared) {
    _shared = shared;
  }

  private LatheStationTests Stations(string hand) =>
    new(_shared) { Hand = hand };

  // Fails when the mirrored hand's train runs the other way from the line (TrainSign negated for it).
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void The_drive_shaft_turns_with_the_line_on_both_hands(string side) {
    foreach (string hand in new[] { "lathe", Mirror }) {
      LatheStationTests stations = Stations(hand);
      stations.Facing = side;
      LatheStationTests.Stand s = stations.Stood();
      ReflectionHelpers.SetProperty(
        s.Lathe.GetBehavior<ExRightClickConstructable>()!,
        "shape",
        new CompositeShape { SelectiveElements = ["GearGroup/*"] }
      );

      s.Lathe.StepTrain(1f);

      Assert.Equal(
        LathePose.TrainFrame(1d, LathePose.TrainSign(s.Block.Shape.rotateY)),
        (float)ReflectionHelpers.GetField(s.Lathe, "_cycleFrame")!,
        3
      );
    }
  }

  // Fails when the mirrored layout's moving boxes are left where the drawn hand's are.
  [Theory]
  [InlineData(BlockLathe.TurretControl)]
  [InlineData(BlockLathe.TailstockControl)]
  [InlineData(BlockLathe.CutterControl)]
  public void The_moving_boxes_ride_the_clip_reflected(string control) {
    LatheStationTests.Stand drawn = Stations("lathe").Stood();
    LatheStationTests.Stand mirrored = Stations(Mirror).Stood();
    var seen = new HashSet<string>();

    foreach (
      (string Clip, float Frame) pose in new[]
      {
        ("feed-l1", 20f),
        ("feed-l1", 119f),
        ("feed-l4", 119f),
      }
    ) {
      Cuboidf from = LatheStationTests.BoxAt(drawn.Block, control, pose);
      Cuboidf to = LatheStationTests.BoxAt(mirrored.Block, control, pose);
      seen.Add($"{from.X1} {from.Z1}");

      Assert.Equal(16f - from.X2, to.X1, 3);
      Assert.Equal(16f - from.X1, to.X2, 3);
      Assert.Equal(from.Y1, to.Y1, 3);
      Assert.Equal(from.Y2, to.Y2, 3);
      Assert.Equal(from.Z1, to.Z1, 3);
      Assert.Equal(from.Z2, to.Z2, 3);
    }

    Assert.True(seen.Count > 1, $"{control} never moves");
  }
}

/// <summary>The lathe's eleven jobs on both hands.</summary>
[Collection(IiexWorldCollection.Name)]
public class LatheHandsJobTests : IClassFixture<IiexWorld> {
  private const string Mirror = "lathemirror";

  private readonly IiexWorld _shared;

  public LatheHandsJobTests(IiexWorld shared) {
    _shared = shared;
  }

  private LatheStationTests Stations(string hand) =>
    new(_shared) { Hand = hand };

  private static string Config(params string[] path) =>
    Path.Combine([RepoPaths.Assets("iiex"), "config", .. path]);

  private static List<JObject> JobFiles() =>
    [
      .. Directory
        .GetFiles(Config("jobs", "lathe"), "*.json")
        .Order(StringComparer.Ordinal)
        .Select(f => JObject.Parse(File.ReadAllText(f))),
    ];

  private static JobRegistry Shipped(IReadOnlyList<JObject> jobs) {
    var registry = new JobRegistry();
    registry.DefineSchema(new MachiningWork());
    Assert.Empty(
      JobLoader.Load(
        [
          (
            "iiex:config/jobmachines/lathe.json",
            File.ReadAllText(Config("jobmachines", "lathe.json"))
          ),
        ],
        [
          .. jobs.Select(j =>
            ($"iiex:config/jobs/{(string)j["id"]!}.json", j.ToString())
          ),
        ],
        out _,
        registry
      )
    );
    return registry;
  }

  private ItemStack Piece(string code) {
    var at = new AssetLocation(code);
    return _shared.World.World.GetItem(at) is { } item
      ? new ItemStack(item)
      : new ItemStack(_shared.World.World.GetBlock(at)!);
  }

  // The progress after each second of the held cut, then what the job left: the piece, the chips and the cutter.
  private List<string> Cut(string hand, JObject job, JobRegistry registry) {
    LatheStationTests stations = Stations(hand);
    stations.Registry = registry;
    LatheStationTests.Stand s = stations.Stood();
    string input = (string)job["inputs"]![0]!["code"]!;
    string output = (string)job["outputs"]![0]!["code"]!;
    s.Lathe.SetFor = s.Lathe.PoseKey(input);
    s.Lathe.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack = Piece(input);
    TestPlayer player = stations.Player();
    if ((string?)job["work"]!["diagram"] is { } diagram)
      player.HoldOffHand(Piece(diagram));
    stations.Turn(s);
    stations.WindIn(s);
    stations.Start(s, player, BlockLathe.TurretControl);

    var trace = new List<string>();
    string? Held() =>
      s
        .Lathe.Inventory[BlockEntityMachineTool.WorkSlot]
        .Itemstack?.Collectible.Code.ToString();
    for (int i = 0; i < 2000 && Held() == input; i++) {
      if (s.Lathe.AwaitsTurn)
        s.Lathe.TurnOver();
      stations.Step(s, player, BlockLathe.TurretControl);
      stations.Second();
      trace.Add($"{s.Lathe.Progress:0.0000}");
    }
    stations.Stop(s, player, BlockLathe.TurretControl);

    Assert.Equal(output, Held());
    ItemStack? chips = s.Lathe
      .Inventory[BlockEntityMachineTool.ChipsSlot]
      .Itemstack;
    ItemStack cutter = s.Lathe
      .Inventory[BlockEntityMachineTool.ToolSlot]
      .Itemstack!;
    Assert.Equal(job["byproducts"] != null, chips != null);
    trace.Add($"chips {chips?.Collectible.Code} x{chips?.StackSize}");
    trace.Add($"wear {cutter.Collectible.GetRemainingDurability(cutter)}");
    return trace;
  }

  // Fails when the machine file does not name the mirrored hand's blocks, which then takes no job.
  [Fact]
  public void Every_job_gives_the_same_progress_chips_and_wear_on_both_hands() {
    List<JObject> jobs = JobFiles();
    JobRegistry registry = Shipped(jobs);
    Assert.Equal(12, jobs.Count);

    foreach (JObject job in jobs)
      Assert.Equal(Cut("lathe", job, registry), Cut(Mirror, job, registry));
  }
}

/// <summary>The bill of the lathe's two hands.</summary>
[Collection(SharedIiex.Name)]
public class LatheHandsBillTests(SharedIiex shared) {
  private List<string> Bill(string type) {
    Block block = shared.World.World.GetBlock(
      new AssetLocation($"iiex:forming-{type}-n")
    );
    var stages = (JArray)
      block
        .BlockEntityBehaviors.Single(b => b.Name == "ExRightClickConstructable")
        .properties.Token["stages"]!;
    return
    [
      .. stages.Select(
        (stage, i) =>
          i
          + " "
          + string.Join(
            ", ",
            ((stage["requireStacks"] as JArray) ?? []).Select(r =>
              $"{(string?)r["name"] ?? (string?)r["code"]} x{(int)r["quantity"]!}"
            )
          )
      ),
    ];
  }

  // Fails when a cost row misses the mirrored hand, which then pays the normal bill at the cheap level.
  [Fact]
  public void Both_hands_cost_the_same_at_every_recipe_level() {
    List<string> normal = Bill("lathe");
    Assert.Equal(normal, Bill("lathemirror"));

    using var cheap = new CheapLevel(shared.World);

    Assert.NotEqual(normal, Bill("lathe"));
    Assert.Equal(Bill("lathe"), Bill("lathemirror"));
  }
}
