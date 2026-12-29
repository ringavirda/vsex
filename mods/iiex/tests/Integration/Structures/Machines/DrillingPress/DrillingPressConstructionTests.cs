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
using IronIndustryExpanded.Recipes.Grid;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The drilling machine's nine stages after its frame, the elements each draws, and what an unbuilt drilling machine refuses.</summary>
[Collection(IiexWorldCollection.Name)]
public class DrillingPressConstructionTests : IClassFixture<IiexWorld> {
  private const int Stages = 10;
  private const string Blank = "test:drillpressconstructionblank";

  private readonly IiexWorld _shared;
  private readonly TestWorld _world;

  public DrillingPressConstructionTests(IiexWorld shared) {
    _shared = shared;
    _world = shared.World;
    _world.Calendar.SpeedOfTime.Returns(60f);
    _world.Calendar.CalendarSpeedMul.Returns(0.5f);
    _world.RegisterItem(Blank);
  }

  private static JArray StageTable() =>
    DefinitionStages.Of(BlockDrillingPress.Definitions("iiex").Single());

  private static (string Code, int Quantity)[] Bill(int stage) =>
    [
      .. ((JArray?)StageTable()[stage]["requireStacks"] ?? []).Select(r =>
        ((string)r["code"]!, (int)r["quantity"]!)
      ),
    ];

  private static string[] Added(int stage) =>
    [
      .. ((JArray?)StageTable()[stage]["addElements"] ?? []).Select(e =>
        (string)e!
      ),
    ];

  // Fails when the frame is paid on the block rather than at the bench, or a stage is added or dropped.
  [Fact]
  public void The_frame_is_stage_one_and_nine_stages_follow() {
    Assert.Equal(Stages, StageTable().Count);
    Assert.Empty(Bill(0));
  }

  // Fails when a bolted stage counts its bolts by four rather than by eight, or the drawn counts change: the column's
  // four, the tie's four and the head stage's twelve.
  [Fact]
  public void Stage_bolts_are_drawn_over_eight() {
    Assert.Equal(4, BlockDrillingPress.ColumnBoltsDrawn);
    Assert.Equal(4, BlockDrillingPress.TieBoltsDrawn);
    Assert.Equal(12, BlockDrillingPress.HeadBoltsDrawn);
    Assert.Equal(("iiex:bolt", 1), Bill(1).Single(r => r.Code == "iiex:bolt"));
    Assert.Equal(("iiex:bolt", 1), Bill(4).Single(r => r.Code == "iiex:bolt"));
    Assert.Equal(("iiex:bolt", 2), Bill(6).Single(r => r.Code == "iiex:bolt"));
    Assert.Equal(1, FormingRecipeDefinitions.DrillingPressBolts);
  }

  // Fails when a stage drops a worked casting or a part of its bill, pays another count of rods or plates, or pays the
  // small mitre wheels, which have no drawing yet.
  [Fact]
  public void Stages_pay_the_worked_castings_where_the_page_puts_them() {
    Assert.Equal([("iiex:drillpress-column", 1), ("iiex:bolt", 1)], Bill(1));
    Assert.Equal(
      [("iiex:drillpress-brackets", 1), ("game:rod-iron", 1)],
      Bill(2)
    );
    Assert.Equal(
      [("iiex:drillpress-table", 1), ("game:metalplate-iron", 1)],
      Bill(3)
    );
    Assert.Equal(
      [
        ("iiex:bearing-plain", 1),
        ("iiex:cast-drillpress-tie", 1),
        ("iiex:bolt", 1),
      ],
      Bill(4)
    );
    Assert.Equal(
      [("iiex:mpenergy-shaft-main-ns", 1), ("iiex:drillpress-basecone", 1)],
      Bill(5)
    );
    Assert.Equal(
      [
        ("iiex:drillpress-head", 1),
        ("iiex:drillpress-headfittings", 1),
        ("iiex:bolt", 2),
      ],
      Bill(6)
    );
    Assert.Equal(
      [("iiex:turnedrod-iron", 1), ("iiex:drillpress-headcone", 1)],
      Bill(7)
    );
    Assert.Equal(
      [
        ("iiex:assembly-drillspindle", 1),
        ("iiex:drillpress-sleeve", 1),
        ("iiex:pinion", 1),
        ("game:rod-iron", 1),
      ],
      Bill(8)
    );
    Assert.Equal([("iiex:belt", 1)], Bill(9));
    Assert.DoesNotContain(
      Enumerable.Range(0, Stages).SelectMany(Bill),
      r => r.Code.Contains("mitre") || r.Code.Contains("couplingbox")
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
          "drillingpress.json"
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
    Assert.Equal(["Base/Cube2/Cube54/Cube54Body"], stages[0]);
    Assert.Contains("Base/Shaft2", stages[5]);
    Assert.Empty(stages[9]);
  }

  private sealed class TestPress : BlockEntityDrillingPress { }

  private sealed record Stand(TestPress Press, BlockPos Pos, Block Block);

  private Stand Stood(bool built) {
    BlockPos cell = _shared.Cell(6);
    var pos = new BlockPos(cell.X + 4, 0, cell.Z + 3);
    Block block = _world.World.GetBlock(
      new AssetLocation("iiex:forming-drillingpress-n")
    );
    var press = new TestPress();
    block.OnBlockPlaced(_world.World, pos);
    _world.Place(pos, block, press);
    _world.Initialize(press);
    if (!built)
      RccFake.Plant(press, Stages - 2, Stages);
    else
      RccFake.Complete(press);
    return new Stand(press, pos, block);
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

  // Fails when the built test is dropped from the lever's or the bed's handler: an unbuilt press then takes the hold
  // and the held piece.
  [Fact]
  public void Unbuilt_press_takes_no_hold_or_piece() {
    Stand open = Stood(built: false);
    var piece = new ItemStack(_world.World.GetItem(new AssetLocation(Blank)));

    Assert.False(Start(open, BlockDrillingPress.HoldControl, null));
    Assert.False(Start(open, BlockDrillingPress.BedControl, piece));
    Assert.Null(
      open.Press.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack
    );

    Stand built = Stood(built: true);
    Assert.True(Start(built, BlockDrillingPress.HoldControl, null));
  }

  // Fails when the finished drilling press's construction takes a click that no control takes.
  [Fact]
  public void Built_drilling_press_leaves_its_own_cell_to_the_held_item() {
    Stand built = Stood(built: true);
    using var rig = BuiltClickRig.Stand(built.Press, built.Block, Stages);
    Assert.False(
      Start(
        built,
        null!,
        new ItemStack(_world.World.GetItem(new AssetLocation(Blank)))
      )
    );
  }
}
