using System;
using System.Collections.Generic;
using System.IO;
using ExpandedLib.Assembling;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Tests.Setups;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A passthrough a player fixes through a wall facing any side keeps its direction when the
/// wall is laid beside it and banded.</summary>
[Collection(SetupsCollection.Name)]
public class PassthroughWallTurnTests : IDisposable {
  public void Dispose() => ItemViewsCollection.Reseed();

  private static SetupScene Build(string steps) =>
    SetupScene.Build(
      SetupFile.Parse(
        "{\"setup\": \"t\", \"description\": \"d\", \"mods\": [\"iiex\"], "
          + "\"ground\": 1, \"load\": [\"game:wrench-iron\"], "
          + "\"steps\": ["
          + steps
          + "], \"seconds\": 10, \"record\": {}}",
        "t.json"
      ),
      [Path.Combine(RepoPaths.Root, "mods", "iiex")]
    );

  public static IEnumerable<object[]> Walls() {
    foreach (string tier in new[] { "cast", "riveted" })
      foreach (string facing in new[] { "n", "e", "s", "w" })
        yield return new object[] { tier, facing };
  }

  // Fails when a place step's passthrough stands in the first candidate, ns, in a wall facing east
  // or west (mutant: the Named lookup dropped from AssemblyPick.Choose), and when banding turns it.
  [Theory]
  [MemberData(nameof(Walls))]
  public void Fixed_through_a_wall_then_walled_and_banded(
    string tier,
    string facing
  ) {
    bool eastWest = facing is "e" or "w";
    string through = eastWest ? "we" : "ns";
    string cell(int along) =>
      eastWest ? $"[4, 0, {4 + along}]" : $"[{4 + along}, 0, 4]";
    string wall(int along) =>
      "{\"fill\": {\"code\": \"game:claybricks-good-fire\", \"from\": "
      + cell(along)
      + ", \"to\": "
      + cell(along)
      + "}}";

    SetupScene scene = Build(
      $"{{\"place\": {{\"code\": \"iiex:pipe-{tier}-passthrough-fire-{through}\", "
        + "\"at\": [4, 0, 4]}},"
        + wall(-1)
        + ","
        + wall(1)
    );
    IWorldAccessor world = scene.World.World;
    ItemSlot band = new DummySlot(
      new ItemStack(world.GetItem(new AssetLocation("iiex:band")))
    );
    var brick = new BlockPos(eastWest ? 4 : 5, 0, eastWest ? 5 : 4, 0);

    Assert.True(
      ItemBand.TryBand(
        world,
        band,
        new BlockSelection { Position = brick },
        false,
        true,
        out string refusal
      ),
      refusal
    );
    Assert.StartsWith(
      $"iiex:pipe-{tier}-passthroughbanded-fire-{through}-",
      world.BlockAccessor.GetBlock(new BlockPos(4, 0, 4, 0)).Code.ToString()
    );
  }

  private static Block Code(SetupScene scene, string code) =>
    scene.World.World.GetBlock(new AssetLocation(code));

  private static void Put(SetupScene scene, BlockPos pos, string code) =>
    scene.World.World.BlockAccessor.SetBlock(Code(scene, code).BlockId, pos);

  // The orientation offered first to a player at the cell who looks `look`, aiming at the ground under it.
  private static string First(
    SetupScene scene,
    BlockPos cell,
    BlockFacing look,
    string tier
  ) {
    TestPlayer player = scene.World.Player();
    player.Entity.Pos.SetPos(
      cell.X + 0.5 - 3 * look.Normali.X,
      cell.Y,
      cell.Z + 0.5 - 3 * look.Normali.Z
    );
    player.Entity.Pos.Yaw = MathF.Atan2(look.Normali.X, look.Normali.Z);
    Assert.Equal(look, BlockFacing.HorizontalFromYaw(player.Entity.Pos.Yaw));
    return HandAssemblyCandidates
      .Of(
        scene.World.World,
        player.Player,
        Code(scene, $"iiex:pipe-{tier}-passthrough-fire-ud"),
        new BlockSelection {
          Position = cell.DownCopy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
        }
      )[0]
      .Block.Variant["orientation"];
  }

  private static readonly BlockFacing[] Compass =
  [
    BlockFacing.NORTH,
    BlockFacing.EAST,
    BlockFacing.SOUTH,
    BlockFacing.WEST,
  ];

  private const string Brick = "game:claybricks-good-fire";

  private static SetupScene Ground() =>
    Build(
      "{\"fill\": {\"code\": \""
        + Brick
        + "\", \"from\": [0, 0, 4], "
        + "\"to\": [40, 0, 4]}}"
    );

  private static BlockPos Cell(int at) => new(4 + 8 * at, 1, 4, 0);

  private static string Along(BlockFacing look) =>
    look.Axis == EnumAxis.Z ? "ns" : "we";

  // Fails when the through axis is swapped (mutant: EAST and NORTH traded in CandidateRank).
  [Theory]
  [InlineData("cast")]
  [InlineData("riveted")]
  public void In_a_wall_the_way_through_is_offered_first(string tier) {
    SetupScene scene = Ground();
    BlockPos x = Cell(0);
    BlockPos z = Cell(1);

    Put(scene, x.EastCopy(), Brick);
    Put(scene, z.NorthCopy(), Brick);
    foreach (BlockFacing look in Compass) {
      Assert.Equal("ns", First(scene, x, look, tier));
      Assert.Equal("we", First(scene, z, look, tier));
    }
    Put(scene, x.WestCopy(), Brick);
    Put(scene, z.SouthCopy(), Brick);
    foreach (BlockFacing look in Compass) {
      Assert.Equal("ns", First(scene, x, look, tier));
      Assert.Equal("we", First(scene, z, look, tier));
    }
  }

  // Fails when the open ground or a corner ranks a way first (mutant: the alongX == alongZ return dropped).
  [Theory]
  [InlineData("cast")]
  [InlineData("riveted")]
  public void In_the_open_and_in_a_corner_the_look_decides(string tier) {
    SetupScene scene = Ground();
    BlockPos open = Cell(0);
    BlockPos corner = Cell(1);
    Put(scene, corner.EastCopy(), Brick);
    Put(scene, corner.NorthCopy(), Brick);

    foreach (BlockFacing look in Compass) {
      Assert.Equal(Along(look), First(scene, open, look, tier));
      Assert.Equal(Along(look), First(scene, corner, look, tier));
    }
  }

  // Fails when a neighbour's joint does not decide (mutant: the joint branch returns 0).
  [Theory]
  [InlineData("cast")]
  [InlineData("riveted")]
  public void A_joining_pipe_decides_over_the_wall_and_the_look(string tier) {
    SetupScene scene = Ground();
    BlockPos walled = Cell(0);
    BlockPos open = Cell(1);
    Put(scene, walled.WestCopy(), Brick);
    Put(scene, walled.EastCopy(), $"iiex:pipe-{tier}-straight-we");
    Put(scene, open.NorthCopy(), $"iiex:pipe-{tier}-straight-ns");

    foreach (BlockFacing look in Compass) {
      Assert.Equal("we", First(scene, walled, look, tier));
      Assert.Equal("ns", First(scene, open, look, tier));
    }
  }

  // One hearth of each turn, its bricks to lay under the pipe cells of the two tuyere walls.
  private static (
    SetupScene Scene,
    List<(BlockPos Hearth, BlockPos Cell, BlockFacing Wall)> Walls
  ) Furnaces() {
    var walls = new List<(BlockPos, BlockPos, BlockFacing)>();
    var steps = new List<string>();
    string[] sides = ["n", "e", "s", "w"];
    for (int i = 0; i < sides.Length; i++) {
      var hearth = new BlockPos(10 + 20 * i, 0, 10, 0);
      steps.Add(
        $"{{\"place\": {{\"code\": \"iiex:furnace-coldblasthearth-{sides[i]}\", "
          + $"\"at\": [{hearth.X}, 0, {hearth.Z}]}}}}"
      );
      foreach (BlockFacing wall in Compass) {
        if ((wall.Axis == EnumAxis.Z) != (i % 2 == 0))
          continue;
        BlockPos cell = hearth.AddCopy(
          3 * wall.Normali.X,
          2,
          3 * wall.Normali.Z
        );
        steps.Add(
          $"{{\"fill\": {{\"code\": \"{Brick}\", "
            + $"\"from\": [{cell.X}, 1, {cell.Z}], \"to\": [{cell.X}, 1, {cell.Z}]}}}}"
        );
        walls.Add((hearth, cell, wall));
      }
    }
    return (Build(string.Join(",", steps)), walls);
  }

  // Fails when the tuyere nozzle's joint does not decide (mutant: the joint branch returns 0).
  [Theory]
  [InlineData("cast")]
  [InlineData("riveted")]
  public void At_a_standing_hearth_the_nozzle_decides(string tier) {
    (SetupScene scene, var walls) = Furnaces();

    Assert.Equal(8, walls.Count);
    foreach ((_, BlockPos cell, BlockFacing wall) in walls)
      Assert.Equal(Along(wall), First(scene, cell, wall.GetCW(), tier));
  }

  // Fails on a right pipe named (mutant: the ! on HasConnectorAt dropped), walls that do not turn (mutant: `wall`
  // for RotateFacing) and two sides' words traded (mutant: East and West swapped in the switch).
  [Theory]
  [InlineData("cast")]
  [InlineData("riveted")]
  public void The_hearth_names_the_wall_whose_pipe_lies_along_it(string tier) {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    (SetupScene scene, var walls) = Furnaces();
    string banded = $"iiex:pipe-{tier}-passthroughbanded-fire";

    foreach ((BlockPos hearth, BlockPos cell, BlockFacing wall) in walls) {
      var furnace = (BlockEntityBlastFurnaceCold)
        scene.World.World.BlockAccessor.GetBlockEntity(hearth);
      string? Line() =>
        (string?)ReflectionHelpers.GetProperty(furnace, "WallPipeLine");
      string named = Lang.Get($"iiex:bf-info-wallpipe-{wall.Code}");
      string through = Along(wall);
      string along = through == "ns" ? "we" : "ns";
      string outer = wall.Code[..1];

      Assert.Null(Line());
      Put(scene, cell, $"iiex:pipe-{tier}-passthrough-fire-{through}");
      Assert.Null(Line());
      Put(scene, cell, $"{banded}-{through}-{outer}");
      Assert.Null(Line());
      foreach (
        string wrong in new[]
        {
          $"iiex:pipe-{tier}-passthrough-fire-{along}",
          $"iiex:pipe-{tier}-passthrough-fire-ud",
          $"{banded}-ud-{outer}",
        }
      ) {
        Put(scene, cell, wrong);
        Assert.Equal(named, Line());
      }
      Put(scene, cell, $"iiex:pipe-{tier}-passthrough-fire-{through}");
    }
  }
}

/// <summary>The hearth panel of a standing cold blast furnace with a pass-through laid along its wall.</summary>
[Collection(LangCollection.Name)]
public class PassthroughWallLineTests {
  // Fails when the line is left off the panel (mutant: AppendNotchLine called with no WallPipeLine branch), and
  // when it stands beside the notch line and takes the panel to seven.
  [Fact]
  public void The_line_stands_under_the_taps_in_place_of_the_notch_line() {
    using WindowRig lang = CupolaInfoTests.EnglishRig();
    ColdBlastFurnaceRig rig = ColdBlastPanelTests.Tapping();
    string named = Lang.Get("iiex:bf-info-wallpipe-north");
    Assert.DoesNotContain(named, ColdBlastPanelTests.Hearth(rig, true));

    var pipe = TestBlocks.Configure(
      new BlockPipePassthrough(),
      "iiex:pipe-cast-passthrough-fire-we",
      90,
      ("orientation", "we")
    );
    rig.World.Place(rig.Structure.Cell(0, 2, -3), pipe);
    string[] lines = ColdBlastPanelTests.Hearth(rig, true);

    int at = Array.IndexOf(lines, named);
    Assert.True(at > 0, string.Join("\n", lines));
    Assert.StartsWith("Taps: ", lines[at - 1]);
    Assert.InRange(lines.Length, 1, 6);
  }
}
