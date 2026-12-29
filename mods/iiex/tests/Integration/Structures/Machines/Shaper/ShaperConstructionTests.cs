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
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The shaper's three stages after its frame, the elements each draws, and what an unbuilt shaper refuses.</summary>
[Collection(IiexWorldCollection.Name)]
public class ShaperConstructionTests : IClassFixture<IiexWorld> {
  private const int Stages = 4;
  private const string Blank = "test:shaperconstructionblank";

  private readonly IiexWorld _shared;
  private readonly TestWorld _world;

  public ShaperConstructionTests(IiexWorld shared) {
    _shared = shared;
    _world = shared.World;
    _world.Calendar.SpeedOfTime.Returns(60f);
    _world.Calendar.CalendarSpeedMul.Returns(0.5f);
    _world.RegisterItem(Blank);
  }

  private static JArray StageTable() {
    JToken rcc = DefinitionLayouts.Resolved(
      IiexFileDefs.Block("forming/shaper")
    )["entityBehaviors"]!.Single(b =>
      (string?)b["name"] == "ExRightClickConstructable"
    );
    return (JArray)rcc["properties"]!["stages"]!;
  }

  private static (string Code, int Quantity)[] Bill(int stage) =>
    [
      .. ((JArray?)StageTable()[stage]["requireStacks"] ?? []).Select(r =>
        ((string)r["code"]!, (int)r["quantity"]!)
      ),
    ];

  private static string[] Added(int stage) =>
    [.. StageTable()[stage]["addElements"]!.Select(e => (string)e!)];

  // Fails when the frame is paid on the block rather than at the bench, or a stage is added or dropped.
  [Fact]
  public void The_frame_is_stage_one_and_three_stages_follow() {
    Assert.Equal(Stages, StageTable().Count);
    Assert.Empty(Bill(0));
  }

  // Fails when the bolts of the table's four nuts are counted by four rather than by eight, or another nut count
  // is drawn for them.
  [Fact]
  public void Stage_bolts_are_drawn_over_eight() {
    Assert.Equal(("iiex:bolt", 1), Bill(1).Single(r => r.Code == "iiex:bolt"));
  }

  // Fails when the table stage drops the saddle, the table casting or the raising screw, or pays another count of rods.
  [Fact]
  public void Stage_2_pays_the_table_and_its_raising_gear() {
    Assert.Equal(
      [
        ("iiex:shaper-saddle", 1),
        ("iiex:cast-shaper-table", 1),
        ("iiex:feedscrew", 1),
        ("game:rod-iron", 2),
        ("iiex:bolt", 1),
      ],
      Bill(1)
    );
  }

  // Fails when the drive stage asks for a coupling box, which the lap lip of the shaft does without, or drops the main
  // shaft, a gear, the crank set or the rocker.
  [Fact]
  public void Stage_3_pays_the_main_shaft_and_no_coupling_box() {
    Assert.Equal(
      [
        ("iiex:mpenergy-shaft-main-ns", 1),
        ("iiex:pinion", 1),
        ("iiex:spurgear", 1),
        ("iiex:assembly-shapercrank", 1),
        ("iiex:cast-shaper-rocker", 1),
        ("game:rod-iron", 3),
        ("game:metalplate-iron", 2),
      ],
      Bill(2)
    );
    Assert.DoesNotContain(Bill(2), r => r.Code.Contains("couplingbox"));
  }

  // Fails when the toolhead stage drops a worked toolhead part, a feed screw, or pays another count of rods or plates.
  [Fact]
  public void Stage_4_pays_the_ram_and_the_toolhead() {
    Assert.Equal(
      [
        ("iiex:shaper-ram", 1),
        ("iiex:shaper-toolhead", 1),
        ("iiex:feedscrew", 2),
        ("game:rod-iron", 8),
        ("game:metalplate-iron", 3),
      ],
      Bill(3)
    );
  }

  // Fails when an element of the shape is drawn by two stages or by none, or the frame shows what a later stage pays.
  [Fact]
  public void Every_drawn_element_belongs_to_one_stage() {
    var shape = JObject.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "forming",
          "shaper.json"
        )
      )
    );
    var drawn = new List<string>();
    void Walk(JToken elements, string path) {
      foreach (JToken e in elements) {
        string p = path + (string)e["name"]!;
        if (e["faces"] != null && !JToken.DeepEquals(e["from"], e["to"]))
          drawn.Add(p);
        Walk(e["children"] ?? new JArray(), p + "/");
      }
    }
    Walk(shape["elements"]!, "");

    string[][] stages = [.. Enumerable.Range(0, Stages).Select(Added)];
    foreach (
      string path in drawn.Where(p =>
        !p.StartsWith("ChipPile", System.StringComparison.Ordinal)
      )
    ) {
      int[] owners =
      [
        .. Enumerable
          .Range(0, Stages)
          .Where(i =>
            stages[i]
              .Any(e =>
                path == e
                || path.StartsWith(e + "/", System.StringComparison.Ordinal)
              )
          ),
      ];
      Assert.True(
        owners.Length == 1,
        $"{path} is drawn by stages [{string.Join(", ", owners)}]"
      );
    }
    Assert.Contains("Base/Standard/Cube4/S3", stages[1]);
    Assert.Contains("Base/Standard/Cube4/Shaft2", stages[2]);
    Assert.Equal(["WorkPart"], stages[3]);
  }

  private sealed class TestShaper : BlockEntityShaper { }

  private sealed record Stand(TestShaper Shaper, BlockPos Pos, Block Block);

  private Stand Stood(bool built) {
    BlockPos cell = _shared.Cell(6);
    var pos = new BlockPos(cell.X + 4, 0, cell.Z + 3);
    Block block = _world.World.GetBlock(
      new AssetLocation("iiex:forming-shaper-n")
    );
    var shaper = new TestShaper();
    block.OnBlockPlaced(_world.World, pos);
    _world.Place(pos, block, shaper);
    _world.Initialize(shaper);
    if (!built)
      RccFake.Plant(shaper, Stages - 2, Stages);
    else
      RccFake.Complete(shaper);
    return new Stand(shaper, pos, block);
  }

  private bool Start(Stand s, string control, ItemStack? held) {
    TestPlayer player = TestPlayer.Create(_world);
    player.Hold(held);
    return ((IFillerInteractionTarget)s.Block).OnFillerInteractStart(
      _world.World,
      player.Player,
      new BlockSelection {
        Position = s.Pos,
        SelectionBoxId = control,
        HitPosition = new Vec3d(),
      },
      s.Pos
    );
  }

  // Fails when the built test is dropped from the window's handler: an unbuilt shaper then takes the held piece.
  [Fact]
  public void Unbuilt_shaper_takes_no_piece() {
    Stand open = Stood(built: false);
    var piece = new ItemStack(_world.World.GetItem(new AssetLocation(Blank)));

    Assert.False(Start(open, BlockShaper.WindowControl, piece));
    Assert.Null(
      open.Shaper.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack
    );

    Stand built = Stood(built: true);
    Assert.True(Start(built, BlockShaper.WindowControl, piece));
  }

  // Fails when the finished shaper's construction takes a click that no control takes.
  [Fact]
  public void Built_shaper_leaves_its_own_cell_to_the_held_item() {
    Stand built = Stood(built: true);
    using var rig = BuiltClickRig.Stand(built.Shaper, built.Block, Stages);
    Assert.False(
      Start(
        built,
        null!,
        new ItemStack(_world.World.GetItem(new AssetLocation(Blank)))
      )
    );
  }

  /// <summary>The shaper's stage costs under the cheap recipe level.</summary>
  [Collection(SharedIiex.Name)]
  public class CheapCosts(SharedIiex shared) {
    private static JArray Rcc(TestWorld world, int stage) =>
      (JArray)
        world
          .World.GetBlock(new AssetLocation("iiex:forming-shaper-n"))
          .BlockEntityBehaviors.First(b =>
            b.Name == "ExRightClickConstructable"
          )
          .properties.Token["stages"]![stage]["requireStacks"]!;

    private static int Taken(JArray stage, string code) =>
      (int)stage.Single(r => (string)r["code"]! == code)["quantity"]!;

    // Fails when the shaper has no row in the cost catalogue, so the cheap level leaves its plates and rods whole.
    [Fact]
    public void Cheap_level_halves_wrought() {
      TestWorld world = shared.World;
      using var cheap = new CheapLevel(world);

      Assert.Equal(1, Taken(Rcc(world, 1), "game:rod-iron"));
      JArray drive = Rcc(world, 2);
      Assert.Equal(2, Taken(drive, "game:rod-iron"));
      Assert.Equal(1, Taken(drive, "game:metalplate-iron"));
      JArray toolhead = Rcc(world, 3);
      Assert.Equal(4, Taken(toolhead, "game:rod-iron"));
      Assert.Equal(2, Taken(toolhead, "game:metalplate-iron"));
    }
  }
}
