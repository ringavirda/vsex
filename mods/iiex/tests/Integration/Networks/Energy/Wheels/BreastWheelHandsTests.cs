using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Recipes;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The breast wheel's two hands: which one a placement puts down, where its port stands and what a
/// shaft, the water and the lists make of it.</summary>
public class BreastWheelHandsTests {
  private const string Drawn = "breastwheel";
  private const string Mirror = "breastwheelmirror";

  private static readonly (double X, double Z)[] Quarters =
  [
    (0.2, 0.2),
    (0.8, 0.8),
    (0.2, 0.8),
    (0.8, 0.2),
  ];

  public static TheoryData<string, string> SizesAndLooks {
    get {
      var data = new TheoryData<string, string>();
      foreach (string size in new[] { "normal", "large" })
        foreach (string side in new[] { "north", "east", "south", "west" })
          data.Add(size, side);
      return data;
    }
  }

  // Fails when the drawn hand takes the mirrored hand's table: a wheel already standing in a world would keep its
  // code and move its port to the far wall.
  [Fact]
  public void A_saved_drawn_wheel_keeps_its_code_and_side() {
    var saved = JArray.Parse(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Root,
          "mods",
          "iiex",
          "tests",
          "Saves",
          "Migrations",
          "alpha",
          "iiex.BlockEntityBreastWheel.json"
        )
      )
    );
    string code = (string)saved[0]["block"]!;

    var block = World()
      .Defined.OfType<BlockBreastWheel>()
      .Single(b => b.Code.ToString() == code);

    Assert.Equal("iiex:mpenergy-breastwheel-normal-gray-n", code);
    Assert.Equal(new Vec3i(1, 2, -1), block.PortOffset);
  }

  private static FacingWorld World() =>
    new(BlockBreastWheel.Definitions("iiex").ToArray());

  private static Block Held(FacingWorld w, string size) =>
    w
      .Defined.OfType<BlockBreastWheel>()
      .First(b =>
        b.Variant["type"] == Drawn
        && b.Variant["size"] == size
        && b.Variant["side"] == "n"
      );

  // Fails when a point aimed at picks the mirrored hand, when the mirrored hand keeps its port on the drawn
  // hand's wall (ZMin) or facing north, or when either hand picks itself.
  [Theory]
  [MemberData(nameof(SizesAndLooks))]
  public void Every_point_places_the_drawn_hand_and_the_mirrored_port_stands_across(
    string size,
    string side
  ) {
    BlockFacing stand = BlockFacing.FromCode(side);
    foreach ((double x, double z) in Quarters) {
      FacingWorld w = World();
      Action<BlockSelection> aim = s => s.HitPosition = new Vec3d(x, 1, z);

      Block previewed = w.PlacedBlockOf(Held(w, size), stand, aim)!;
      var placed = (BlockBreastWheel)w.Place(Held(w, size), stand, aim: aim);

      Assert.Equal(previewed.Code, placed.Code);
      Assert.Equal(Drawn, placed.Variant["type"]);
      var mirrored = (BlockBreastWheel)
        w.World.World.GetBlock(placed.CodeWithVariant("type", Mirror));
      var drives = new List<Vec3i>();
      foreach (BlockBreastWheel wheel in new[] { placed, mirrored }) {
        FillerCell port = StructureFillers
          .FootprintCells(
            (IFillerHost)wheel,
            FacingWorld.Pos,
            wheel.StructureAngle
          )
          .Single(c => c.Behaviors?.Any(b => b.ConnectorFace != null) == true);
        Vec3i drive = port.Behaviors!.Single().ConnectorFace!.Normali;
        Assert.True(
          (port.Pos.X - FacingWorld.Pos.X) * drive.X
            + (port.Pos.Z - FacingWorld.Pos.Z) * drive.Z
            > 0,
          $"{wheel.Code} has its port at {port.Pos}"
        );
        Assert.Equal(port.Pos, wheel.PortCell(FacingWorld.Pos));
        Assert.Equal(
          $"iiex:mpenergy-breastwheel-{size}-{wheel.Variant["brick"]}-n",
          wheel
            .OnPickBlock(w.World.World, FacingWorld.Pos)
            .Block.Code.ToString()
        );
        drives.Add(drive);
      }
      Assert.Equal(
        new Vec3i(-drives[0].X, -drives[0].Y, -drives[0].Z),
        drives[1]
      );
    }
  }

  // A finished wheel of the hand placed through its own OnBlockPlaced, so the port's members are the
  // definition's, and a cast iron shaft against its port and another against the same spot of the far wall.
  private static (
    TestWorld World,
    BlockEntityBreastWheel Wheel,
    BlockPos Shaft,
    BlockPos Far
  ) Driven(string type, string size, string side) {
    var origin = new BlockPos(64, 64, 64);
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(IronIndustryExpandedModSystem).Assembly,
      typeof(BEBehaviorClipActions).Assembly
    );
    world.RegisterNetwork("mpshaft", sys => new MpShaftNetwork(sys));
    world.Log.Expect(EnumLogType.Warning, "Block or Collectible behavior");
    ExBlockDef filler = ExDefinitions
      .DefinitionsOf(typeof(BlockStructureFiller), "exlib")
      .Single();
    foreach (var variant in DefinitionCodes.Expand(filler))
      world.DefineBlock(filler, variant);
    ExBlockDef def = BlockBreastWheel
      .Definitions("iiex")
      .Single(d =>
        DefinitionCodes.Expand(d).Any(c => c.Code.Contains($"-{type}-{size}-"))
      );
    Block block = world.DefineBlock(
      def,
      DefinitionCodes
        .Expand(def)
        .First(c => c.Code.EndsWith($"-{size}-cream-{side}"))
    );
    world.Accessor.SetBlock(block.Id, origin);
    block.OnBlockPlaced(world.World, origin);
    var wheel = (BlockEntityBreastWheel)world.GetBlockEntity(origin)!;
    RccFake.Complete(wheel);
    RccFake.Plant(
      wheel,
      (
        (JArray)
          block
            .BlockEntityBehaviors.Single(b =>
              b.Name == "ExRightClickConstructable"
            )
            .properties.Token["stages"]!
      ).Count - 1,
      (
        (JArray)
          block
            .BlockEntityBehaviors.Single(b =>
              b.Name == "ExRightClickConstructable"
            )
            .properties.Token["stages"]!
      ).Count
    );

    BlockFacing gear = BlockFacing.FromFirstLetter(side);
    if (type == Mirror)
      gear = gear.Opposite;
    BlockPos portAt = ((BlockBreastWheel)block).PortCell(origin);
    BlockPos shaft = portAt.AddCopy(gear);
    bool alongZ = side is "n" or "s";
    var far = new BlockPos(
      alongZ ? shaft.X : 2 * origin.X - shaft.X,
      shaft.Y,
      alongZ ? 2 * origin.Z - shaft.Z : shaft.Z
    );
    string axis = alongZ ? "ns" : "we";
    var shaftBlock = TestBlocks.Configure(
      new BlockCastIronShaft(),
      $"iiex:mpenergy-shaft-main-{axis}",
      703,
      ("type", "shaft"),
      ("size", "main"),
      ("orientation", axis)
    );
    shaftBlock.SetNetworkTypeForTest("shaft");
    shaftBlock.ApplyOrientationForTest(axis);
    foreach (BlockPos at in new[] { shaft, far }) {
      var be = new BlockEntityCastIronShaft();
      be.Behaviors.Add(new BEBehaviorTurningParts(be));
      world.Place(at, shaftBlock, be);
      world.Initialize(be);
    }
    world.AddNode(portAt, "mpshaft");
    world.AddNode(shaft, "mpshaft");
    world.AddNode(far, "mpshaft");
    world
      .GetBlockEntity(portAt)!
      .GetBehavior<BEBehaviorBreastWheelPort>()
      .NetworkSystem = world.Networks;
    wheel.Streams = 1;
    wheel.Notch = BlockEntityBreastWheel.SluiceNotches;
    wheel.MarkDirty();
    world.Tick(2);
    return (world, wheel, shaft, far);
  }

  private static double RunAngle(TestWorld world, BlockPos shaft) {
    var store = ((MpShaftNetwork)world.NetworkAt(shaft)!).Store;
    return store.NodeAngle(store.IndexOf(NodeKey.Centre(shaft)));
  }

  // Fails when the mirrored hand's port member faces north: the shaft on its gear side joins no run.
  [Theory]
  [MemberData(nameof(SizesAndLooks))]
  public void A_shaft_on_the_gear_side_turns_and_one_on_the_far_side_does_not(
    string size,
    string side
  ) {
    foreach (string type in new[] { Drawn, Mirror }) {
      var (world, wheel, shaft, far) = Driven(type, size, side[..1]);
      using (world) {
        BlockPos portAt = ((BlockBreastWheel)wheel.Block).PortCell(wheel.Pos);

        Assert.Same(world.NetworkAt(portAt), world.NetworkAt(shaft));
        Assert.NotEqual(0, RunAngle(world, shaft));
        Assert.NotSame(world.NetworkAt(portAt), world.NetworkAt(far));
        Assert.Equal(0, RunAngle(world, far));
      }
    }
  }

  // Fails when the mirrored hand's DriveSense is negated: the same water then turns the two hands against each other.
  [Theory]
  [InlineData("n", -1)]
  [InlineData("e", 1)]
  [InlineData("s", 1)]
  [InlineData("w", -1)]
  public void Both_hands_of_one_side_turn_alike(string side, int sense) {
    var turns = new List<int>();
    foreach (string type in new[] { Drawn, Mirror }) {
      var (world, wheel, shaft, _) = Driven(type, "normal", side);
      using (world) {
        Assert.Equal(sense, wheel.DriveSense);
        turns.Add(Math.Sign(RunAngle(world, shaft)));
      }
    }
    Assert.NotEqual(0, turns[0]);
    Assert.Equal(turns[0], turns[1]);
  }

  private static Shape WaterShape(string asset) =>
    Newtonsoft.Json.JsonConvert.DeserializeObject<Shape>(
      File.ReadAllText(
        Path.Combine(
          RepoPaths.Assets("iiex"),
          "shapes",
          "mpenergy",
          asset + ".json"
        )
      )
    )!;

  // Every water leaf with its extent in the frame of the principal cell.
  private static IEnumerable<(
    string Path,
    double[] From,
    double[] To,
    double Turn
  )> Leaves(ShapeElement[] elements, string parent, double[] offset) {
    foreach (ShapeElement element in elements) {
      string path =
        parent.Length == 0 ? element.Name : $"{parent}/{element.Name}";
      double[] from = [.. element.From!.Select((v, i) => v + offset[i])];
      if (element.Children is { Length: > 0 }) {
        foreach (var leaf in Leaves(element.Children, path, from))
          yield return leaf;
      } else if (path.StartsWith("Water/"))
        yield return (
          path,
          from,
          [.. element.To!.Select((v, i) => v + offset[i])],
          element.RotationZ
        );
    }
  }

  // Fails when a water leaf of the mirrored shape is moved along the axle, or the pool is set otherwise on one hand.
  [Theory]
  [InlineData("breastwheel", 3, 10f, 0)]
  [InlineData("breastwheel", 3, 24f, 4)]
  [InlineData("breastwheellarge", 5, 10f, 0)]
  [InlineData("breastwheellarge", 5, 24f, 4)]
  public void The_water_of_the_mirrored_wheel_is_the_drawn_ones_reflected(
    string asset,
    int row,
    float surface,
    int notch
  ) {
    Shape drawn = WaterShape(asset);
    Shape mirror = WaterShape(asset + "-mirror");

    string[] dropped = BreastWheelWaterMesh.SetPool(drawn, row, surface, notch);

    Assert.Equal(
      dropped,
      BreastWheelWaterMesh.SetPool(mirror, row, surface, notch)
    );
    var expected = Leaves(drawn.Elements, "", [0, 0, 0]).ToList();
    var actual = Leaves(mirror.Elements, "", [0, 0, 0]).ToList();
    Assert.NotEmpty(expected);
    Assert.Equal(expected.Select(l => l.Path), actual.Select(l => l.Path));
    foreach (var (d, m) in expected.Zip(actual)) {
      double[] from = [d.From[0], d.From[1], 16 - d.To[2]];
      double[] to = [d.To[0], d.To[1], 16 - d.From[2]];
      for (int i = 0; i < 3; i++) {
        Assert.True(
          Math.Abs(from[i] - m.From[i]) < 0.001,
          $"{d.Path} from {i}"
        );
        Assert.True(Math.Abs(to[i] - m.To[i]) < 0.001, $"{d.Path} to {i}");
      }
      Assert.Equal(d.Turn, m.Turn, 0.001);
    }
  }

  private static IEnumerable<string> Codes(string type, string size) =>
    from brick in RecipeIngredients.Bricks
    from side in new[] { "n", "e", "s", "w" }
    select $"iiex:mpenergy-{type}-{size}-{brick}-{side}";

  // Fails when a hand's type or size is renamed, or the mirrored footprint is not the drawn one reflected.
  [Fact]
  public void Every_wheel_code_is_registered_with_its_port_cell_and_layout() {
    using TestWorld world = PortLips.World(
      BlockBreastWheel.Definitions("iiex"),
      shafts: false
    );
    var origin = new BlockPos(0, 0, 0);
    foreach (string size in new[] { "normal", "large" }) {
      List<string> drawn = [.. Codes(Drawn, size)];
      List<string> mirrored = [.. Codes(Mirror, size)];
      for (int i = 0; i < drawn.Count; i++) {
        var pair = new[] { drawn[i], mirrored[i] }
          .Select(code => (BlockBreastWheel)PortLips.Block(world, code)!)
          .ToArray();
        Assert.All(pair, Assert.NotNull);
        var cells = pair.Select(b =>
            StructureFillers.FootprintCells(b, origin, 0).ToList()
          )
          .ToArray();
        for (int hand = 0; hand < 2; hand++)
          Assert.Equal(
            pair[hand].PortCell(origin),
            StructureFillers
              .FootprintCells(pair[hand], origin, pair[hand].StructureAngle)
              .Single(c =>
                c.Behaviors?.Any(b => b.ConnectorFace != null) == true
              )
              .Pos
          );
        Assert.True(cells[0].Count > 1, drawn[i]);
        Assert.Equal(
          cells[0].Select(c => (c.Pos.X, c.Pos.Y, Z: -c.Pos.Z)).OrderBy(c => c),
          cells[1].Select(c => (c.Pos.X, c.Pos.Y, c.Pos.Z)).OrderBy(c => c)
        );
      }
    }
  }

  // Fails when the mirrored hand is given a creative tab or a recipe of its own.
  [Fact]
  public void The_tabs_and_recipes_name_the_drawn_hand_only() {
    using TestWorld world = PortLips.World(
      BlockBreastWheel.Definitions("iiex"),
      shafts: false
    );
    foreach (string size in new[] { "normal", "large" }) {
      Assert.Equal(
        ["general", "iiex"],
        PortLips
          .Block(world, $"iiex:mpenergy-{Drawn}-{size}-red-n")!
          .CreativeInventoryTabs.Order()
      );
      Assert.All(
        Codes(Mirror, size),
        code =>
          Assert.Empty(PortLips.Block(world, code)!.CreativeInventoryTabs ?? [])
      );
    }
    Assert.All(
      Directory.EnumerateFiles(
        Path.Combine(RepoPaths.Assets("iiex"), "recipes"),
        "*.json",
        SearchOption.AllDirectories
      ),
      file => Assert.DoesNotContain(Mirror, File.ReadAllText(file))
    );
  }

  // Fails when the large mirrored wheel is left out of IiexReleases.LaterCodes, or the normal one is put there.
  [Theory]
  [InlineData("large", true)]
  [InlineData("normal", false)]
  public void The_large_mirrored_wheel_is_withheld(string size, bool later) =>
    Assert.All(
      Codes(Mirror, size),
      code =>
        Assert.Equal(
          later,
          IiexReleases.LaterCodes.Any(w =>
            WildcardUtil.Match("iiex:" + w, code)
          )
        )
    );
}
