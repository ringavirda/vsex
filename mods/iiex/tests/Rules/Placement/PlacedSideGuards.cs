using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ExpandedLib.Checks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Energy.Wheels.BreastWheel;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Xunit;
using Xunit.Abstractions;

namespace IronIndustryExpanded.Tests;

/// <summary>Every released iiex machine that can be turned declares its front and lands with it toward the player,
/// against a wall as on the floor; a part that fits its furnace one way takes the furnace's side.</summary>
[Collection(HarmonyCollection.Name)]
public class PlacedSideGuards(ITestOutputHelper output) {
  /// <summary>The front of each machine in its north-facing drawing.</summary>
  private static readonly Dictionary<string, string> Fronts = new() {
    ["iiex:crafting-designtable"] = "south",
    ["iiex:crafting-ledger"] = "south",
    ["iiex:crafting-officetable"] = "south",
    ["iiex:crafting-workbench"] = "south",
    ["iiex:forming-bellyhelve"] = "south",
    ["iiex:forming-boltcutter"] = "north",
    ["iiex:forming-drillingpress"] = "south",
    ["iiex:forming-lathe"] = "north",
    ["iiex:forming-lathemirror"] = "north",
    ["iiex:forming-nailcutter"] = "south",
    ["iiex:forming-nailcuttermirror"] = "south",
    ["iiex:forming-riveter"] = "west",
    ["iiex:forming-rollingmill"] = "north",
    ["iiex:forming-shaper"] = "west",
    ["iiex:forming-shapermirror"] = "west",
    ["iiex:forming-shear"] = "north",
    ["iiex:forming-shearmirror"] = "north",
    ["iiex:furnace-coldblasthearth"] = "east",
    ["iiex:furnace-coldblasttop"] = "west",
    ["iiex:furnace-cupolahearth"] = "west",
    ["iiex:furnace-cupolatop"] = "east",
    ["iiex:furnace-hollowfire"] = "south",
    ["iiex:furnace-puddlingtop"] = "south",
    ["iiex:furnace-puddlingfirebox"] = "south",
    ["iiex:furnace-puddlingfireboxmirror"] = "south",
    ["iiex:furnace-puddlinghearth"] = "south",
    ["iiex:furnace-puddlinghearthmirror"] = "south",
    ["iiex:furnace-puddlingroof"] = "south",
    ["iiex:furnace-puddlingroofmirror"] = "south",
    ["iiex:furnace-twintubblower"] = "east",
    ["iiex:furnace-twintubblowermirror"] = "east",
    ["iiex:molten-ladle"] = "east",
    ["iiex:molten-shankladle"] = "south",
    ["iiex:mpenergy-breastwheel"] = "south",
    ["iiex:mpenergy-breastwheelmirror"] = "south",
    ["iiex:mpenergy-flywheel"] = "north",
    ["iiex:mpenergy-takeoff"] = "south",
    ["iiex:ore-beddingfloor"] = "south",
  };

  private static readonly Regex PlacedBlockDeclaration = new(
    @"\bBlock\??\s+(IMegablockFootprint\.)?PlacedBlock\s*\("
  );

  private static TestWorld Stand() =>
    BlockLaws.Stand(
      BlockLawGuards.Defs.Value.OfType<ExBlockDef>(),
      BlockLawGuards.Assemblies,
      BlockLawGuards.Prepare
    );

  private static bool Matches(Block block, IEnumerable<string> paths) =>
    paths.Any(w => WildcardUtil.Match(w, block.Code.Path));

  /// <summary>The turned machines, each with its variants, keyed by the code without its variant parts, a
  /// <c>type</c> part kept.</summary>
  private static List<IGrouping<string, Block>> Participants(TestWorld world) =>
    [
      .. BlockLaws
        .Blocktypes(world, "iiex")
        .SelectMany(g => g)
        .GroupBy(Key)
        .Where(machine =>
        {
          Block held = machine.First();
          return held is not BlockStructureFiller
            && !ClickPlacementLawGuards.Exceptions.Contains(machine.Key)
            && !Matches(held, IiexReleases.LaterCodes)
            && MegablockStands
              .Of(world.World, held, new BlockPos(0, 0, 0))
              .Count > 0;
        }),
    ];

  private static string Key(Block block) {
    string bare =
      $"{block.Code.Domain}:{block.CodeWithoutParts(block.Variant.Count)}";
    return block.Variant["type"] is { } type ? $"{bare}-{type}" : bare;
  }

  private static TestPlayer Placer(TestWorld world) {
    TestPlayer player = world.Player("placer");
    player.GameMode = EnumGameMode.Survival;
    player.Entity.LocalEyePos.Returns(new Vec3d());
    return player;
  }

  /// <summary>Clicks <paramref name="held"/> into <paramref name="at"/> on <paramref name="face"/>, the player out
  /// on <paramref name="eye"/>, and returns the block placed, or null with the refusal in
  /// <paramref name="failure"/>.</summary>
  private static Block? Click(
    TestWorld world,
    TestPlayer player,
    Block held,
    BlockPos at,
    Vec3d eye,
    BlockFacing face,
    out string failure
  ) {
    player.Entity.Pos.SetPos(at.X + eye.X, at.Y + eye.Y, at.Z + eye.Z);
    int lift = MegablockFootprint.Of(held)!.PlacingLift(world.World, at);
    string code = "";
    bool went = held.TryPlaceBlock(
      world.World,
      player.Player,
      new ItemStack(held),
      new BlockSelection {
        Position = at.Copy(),
        Face = face,
        HitPosition = new Vec3d(0.5, 1, 0.5),
        DidOffset = true,
      },
      ref code
    );
    failure = code;
    return went ? world.GetBlock(at.UpCopy(lift)) : null;
  }

  /// <summary>Whether a front looking to <paramref name="stands"/> is off the player on
  /// <paramref name="toward"/>; a two-way machine is judged by its axis.</summary>
  public static bool FrontAway(
    BlockFacing stands,
    BlockFacing toward,
    bool twoWay
  ) => twoWay ? stands.Axis != toward.Axis : stands != toward;

  // Fails when a front off the player passes (mutant: FrontAway returns false).
  [Fact]
  [PlantedDefect(typeof(PlacedSideGuards), nameof(FrontAway))]
  public void A_front_off_the_player_is_told_apart() {
    Assert.False(FrontAway(BlockFacing.NORTH, BlockFacing.NORTH, false));
    Assert.False(FrontAway(BlockFacing.SOUTH, BlockFacing.NORTH, true));
    Assert.True(FrontAway(BlockFacing.SOUTH, BlockFacing.NORTH, false));
    Assert.True(FrontAway(BlockFacing.EAST, BlockFacing.NORTH, true));
  }

  // Fails when a machine's click lands its front off the player's side (mutant: the shear's front declared east).
  [Fact]
  public void Every_free_machine_lands_its_front_toward_the_player() {
    using var fixture = new HarmonyFixture(
      "iiex.placedside.front",
      typeof(FreeCellReach).Assembly
    );
    using TestWorld world = Stand();
    var sites = new BlockLaws.Sites();
    TestPlayer player = Placer(world);
    var findings = new List<string>();
    var judged = new List<string>();

    foreach (IGrouping<string, Block> type in Participants(world)) {
      judged.Add(type.Key);
      if (!Fronts.TryGetValue(type.Key, out string? front))
        continue;
      Block held = type.First();
      foreach ((string look, Vec3d eye) in ClickPlacementLawGuards.Looks) {
        BlockPos at = sites.Next();
        Block? placed = Click(
          world,
          player,
          held,
          at,
          eye,
          BlockFacing.UP,
          out string failure
        );
        if (placed == null) {
          findings.Add($"{held.Code} from the {look} is refused ({failure})");
          continue;
        }
        BlockFacing toward = BlockFacing.FromCode(look)!;
        BlockFacing stands = ExOrientation.RotateFacing(
          BlockFacing.FromCode(front)!,
          placed is IFillerHost host
            ? host.StructureAngle
            : IFillerHost.AngleOf(placed)
        );
        if (
          FrontAway(
            stands,
            toward,
            placed.Variant["orientation"] is "ns" or "we"
          )
        )
          findings.Add(
            $"{placed.Code} from the {look} has its front to the {stands.Code}"
          );
      }
    }
    output.WriteLine($"{judged.Count} machines: {string.Join(", ", judged)}");
    foreach (string finding in findings)
      output.WriteLine("  " + finding);
    Assert.Equal(Fronts.Keys.Order(), judged.Order());
    Assert.Empty(findings);
  }

  // Fails when a turned machine leaves its front to the default (mutant: the drilling press's declaration dropped).
  [Fact]
  public void Every_free_machine_declares_its_front() {
    using TestWorld world = Stand();
    var findings = new List<string>();

    foreach (
      Block variant in Premise
        .NotEmpty(Participants(world), "turned machines")
        .SelectMany(type => type)
    )
      if (
        ExOrientation.FacingFromSide(
          variant.Attributes?["placed"]["front"].AsString()
        )
        is not { IsHorizontal: true }
      )
        findings.Add($"{variant.Code} declares no placed.front");

    foreach (string finding in findings)
      output.WriteLine(finding);
    Assert.Empty(findings);
  }

  // Fails when an iiex class picks its own placed variant (mutant: BlockShaper overrides PlacedBlock).
  [Fact]
  public void No_machine_picks_its_own_placed_variant() {
    var excused = new Dictionary<string, string> {
      ["BlockChargeDoor"] =
        "one cell: the kiln eye sits on the side clicked from",
      ["BlockShaftTop"] = "over its hearth takes the door cell aimed at",
      ["BlockMoltenCanalSlopeRunner"] =
        "laid by hand: the click's fit picks the side its launder comes in from",
      ["BlockSteamHammer"] = "forwards the library's default",
    };
    string[] found =
    [
      .. Premise
        .NotEmpty(
          Directory
            .EnumerateFiles(
              RepoPaths.Src("iiex"),
              "*.cs",
              SearchOption.AllDirectories
            )
            .Where(f =>
              !f.Contains("/bin/", StringComparison.Ordinal)
              && !f.Contains("/obj/", StringComparison.Ordinal)
            ),
          "C# files of iiex"
        )
        .SelectMany(file =>
          ClickPlacementLawGuards.Declarers(
            File.ReadAllText(file),
            PlacedBlockDeclaration
          )
        ),
    ];

    FindingLists.Assert(found, new Dictionary<string, string>(), excused);
  }

  // Fails when the face clicked picks the direction of a machine (mutant: the shear turns its front to a wall's
  // face).
  [Fact]
  public void A_wall_and_a_floor_give_the_same_stand() {
    using var fixture = new HarmonyFixture(
      "iiex.placedside.wall",
      typeof(FreeCellReach).Assembly
    );
    using TestWorld world = Stand();
    var sites = new BlockLaws.Sites();
    TestPlayer player = Placer(world);
    var findings = new List<string>();

    foreach (
      string code in new[]
      {
        "iiex:forming-rollingmill-n",
        "iiex:forming-boltcutter-n",
        "iiex:forming-shear-n",
        "iiex:forming-steamhammer-n",
        "iiex:furnace-twintubblower-n",
      }
    ) {
      Block held = world.World.GetBlock(new AssetLocation(code));
      Assert.True(held != null, code);
      foreach ((string look, Vec3d eye) in ClickPlacementLawGuards.Looks) {
        BlockPos floorAt = sites.Next();
        Block? floor = Click(
          world,
          player,
          held,
          floorAt,
          eye,
          BlockFacing.UP,
          out string failure
        );
        Assert.True(floor != null, $"{code} from the {look}: {failure}");
        foreach (BlockFacing face in BlockFacing.HORIZONTALS) {
          BlockPos at = sites.Next();
          Block? wall = Click(world, player, held, at, eye, face, out failure);
          if (wall?.Code != floor!.Code)
            findings.Add(
              $"{code} from the {look} on a wall's {face.Code} face lands {wall?.Code.ToString() ?? failure}, on the floor {floor.Code}"
            );
        }
      }
    }
    foreach (string finding in findings)
      output.WriteLine("  " + finding);
    Assert.Empty(findings);
  }

  // Fails when the hearth turns its iron tap off the player (mutant: its front declared south), or a top on the
  // turned hearth takes the look.
  [Fact]
  public void A_cold_blast_hearth_stands_tap_to_the_player_and_takes_its_top() {
    using var fixture = new HarmonyFixture(
      "iiex.placedside.coldblast",
      typeof(FreeCellReach).Assembly
    );
    using TestWorld world = Stand();
    var sites = new BlockLaws.Sites();
    TestPlayer player = Placer(world);
    Block hearth = world.World.GetBlock(
      new AssetLocation("iiex:furnace-coldblasthearth-n")
    );
    Block top = world.World.GetBlock(
      new AssetLocation("iiex:furnace-coldblasttop-n")
    );

    foreach ((string look, Vec3d eye) in ClickPlacementLawGuards.Looks) {
      BlockFacing toward = BlockFacing.FromCode(look)!;
      BlockPos at = sites.Next();
      Block? placed = Click(
        world,
        player,
        hearth,
        at,
        eye,
        BlockFacing.UP,
        out string failure
      );
      Assert.True(placed != null, $"the hearth from the {look}: {failure}");
      int angle = ((IFillerHost)placed!).StructureAngle;

      Vec3i tap = ExOrientation.RotateOffset(2, 1, 0, angle);
      Assert.Equal(
        (2 * toward.Normali.X, 2 * toward.Normali.Z),
        (tap.X, tap.Z)
      );

      Vec3i seat = ExOrientation.RotateOffset(-1, 10, 0, angle);
      Block? seated = Click(
        world,
        player,
        top,
        at.AddCopy(seat.X, seat.Y, seat.Z),
        eye,
        BlockFacing.UP,
        out failure
      );
      Assert.Equal(placed.Variant["side"], seated?.Variant["side"]);
    }
  }

  // Fails when a sprint click turns the wheel round (mutant: the breast wheel declared worked).
  [Fact]
  public void A_mirrored_wheel_moves_its_shaft_port_and_keeps_its_water() {
    using TestWorld world = Stand();
    var at = new BlockPos(0, 0, 0);
    Block held = world.World.GetBlock(
      new AssetLocation("iiex:mpenergy-breastwheel-normal-black-n")
    );
    List<MegablockStand> stands = MegablockStands.Of(world.World, held, at);

    foreach (MegablockStand stand in stands.Where(s => !s.Mirrored).ToArray()) {
      var drawn = (BlockBreastWheel)stand.Block;
      var mirrored = (BlockBreastWheel)
        MegablockStands.Flipped(stands, stand, _ => true).Block;

      Assert.NotEqual(drawn.PortCell(at), mirrored.PortCell(at));
      Assert.Equal(drawn.IntakeCells(at), mirrored.IntakeCells(at));
    }
    Assert.Equal(8, stands.Count);
  }

  // Fails when a sprint click turns the blower's counter from the player (mutant: the blower declared not worked).
  [Fact]
  public void A_mirrored_blower_keeps_its_counter_and_swaps_its_blast_end() {
    using TestWorld world = Stand();
    var at = new BlockPos(0, 0, 0);
    Block held = world.World.GetBlock(
      new AssetLocation("iiex:furnace-twintubblower-n")
    );
    List<MegablockStand> stands = MegablockStands.Of(world.World, held, at);

    foreach (BlockFacing toward in BlockFacing.HORIZONTALS) {
      MegablockStand free = MegablockStands
        .Free(stands, toward, _ => true)!
        .Value;
      MegablockStand flipped = MegablockStands.Flipped(stands, free, _ => true);

      Assert.True(flipped.Mirrored);
      Assert.Equal(toward, flipped.Facing);
      // The axle's port stays on the far side of either hand.
      Assert.Equal(
        toward.Opposite,
        ExOrientation.RotateFacing(
          BlockFacing.WEST,
          ((IFillerHost)free.Block).StructureAngle
        )
      );
      Assert.Equal(
        toward.Opposite,
        ExOrientation.RotateFacing(
          BlockFacing.EAST,
          ((IFillerHost)flipped.Block).StructureAngle
        )
      );
      int Across(MegablockStand stand) {
        Vec3i blast = ExOrientation.RotateOffset(
          0,
          1,
          -2,
          ((IFillerHost)stand.Block).StructureAngle
        );
        return blast.X * toward.Normali.Z - blast.Z * toward.Normali.X;
      }
      Assert.NotEqual(0, Across(free));
      Assert.Equal(-Across(free), Across(flipped));
    }
  }

  // Fails when the door cell aimed at gives way to the look (mutant: BlockShaftTop.PlacedBlock calls only the base).
  [Theory]
  [InlineData(
    "iiex:furnace-coldblasttop-n",
    "iiex:furnace-coldblasthearth",
    -1,
    10,
    0
  )]
  [InlineData("iiex:furnace-cupolatop-n", "iiex:furnace-cupolahearth", 1, 5, 0)]
  public void A_top_takes_its_hearths_side_from_every_look(
    string top,
    string hearth,
    int x,
    int y,
    int z
  ) => TakesTheSideUnder(top, hearth, new Vec3i(x, y, z));

  // Fails when a roof over its seat takes the look (mutant: BlockPuddlingRoof.StandAllowed returns true).
  [Theory]
  [InlineData("iiex:furnace-puddlinghearth", -1, 2, -1)]
  [InlineData("iiex:furnace-puddlingfirebox", 1, 2, -1)]
  public void A_roof_takes_its_furnaces_side_from_every_look(
    string part,
    int x,
    int y,
    int z
  ) =>
    TakesTheSideUnder("iiex:furnace-puddlingroof-n", part, new Vec3i(x, y, z));

  /// <summary>Stands <paramref name="under"/> turned to each side at <paramref name="seat"/>, turned with it, below
  /// the clicked cell, and clicks <paramref name="held"/> from each look.</summary>
  private void TakesTheSideUnder(string held, string under, Vec3i seat) {
    using var fixture = new HarmonyFixture(
      "iiex.placedside.seat",
      typeof(FreeCellReach).Assembly
    );
    using TestWorld world = Stand();
    var sites = new BlockLaws.Sites();
    TestPlayer player = Placer(world);
    Block part = world.World.GetBlock(new AssetLocation(held));
    Assert.NotNull(part);
    var findings = new List<string>();

    foreach (string side in new[] { "n", "e", "s", "w" }) {
      Block below = world.World.GetBlock(new AssetLocation($"{under}-{side}"));
      Assert.NotNull(below);
      Vec3i off = ExOrientation.RotateOffset(
        seat.X,
        seat.Y,
        seat.Z,
        ExOrientation.AngleFromSide(side)
      );
      foreach ((string look, Vec3d eye) in ClickPlacementLawGuards.Looks) {
        BlockPos at = sites.Next().UpCopy(seat.Y);
        world.Accessor.SetBlock(
          below.BlockId,
          at.AddCopy(-off.X, -off.Y, -off.Z)
        );
        int lift = MegablockFootprint.Of(part)!.PlacingLift(world.World, at);
        Block? placed = Click(
          world,
          player,
          part,
          at.DownCopy(lift),
          eye,
          BlockFacing.UP,
          out string failure
        );
        if (placed?.Variant["side"] != side)
          findings.Add(
            $"{held} over a {side} {under} from the {look}: {placed?.Code.ToString() ?? failure}"
          );
      }
    }
    foreach (string finding in findings)
      output.WriteLine(finding);
    Assert.Empty(findings);
  }
}
