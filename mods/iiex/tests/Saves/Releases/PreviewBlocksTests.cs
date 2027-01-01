using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Migrations;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.CastIron.Railings;
using IronIndustryExpanded.Structures.CastIron.Stairs;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A world saved on a preview, loaded and migrated on the harness. <c>preview-codes-now.txt</c> and
/// <c>preview-codes-gone.txt</c> together list every block code, item code and block entity class name a
/// handed-out version had, <c>gone</c> those nothing registered when their conversions were written;
/// <c>exmod shippedcodes</c> adds a packed version's to <c>now</c>.</summary>
[Collection(ItemViewsCollection.Name)]
public class PreviewBlocksTests {
  private static IEnumerable<(string Kind, string Code)> Listed(
    string name,
    [CallerFilePath] string here = ""
  ) =>
    File.ReadAllLines(Path.Combine(Path.GetDirectoryName(here)!, name))
      .Where(l => !l.StartsWith('#'))
      .Select(l => l.Split(' '))
      .Select(p => (p[0], p[1]));

  private static int _id = 100;

  private static Block Register(
    TestWorld world,
    string code,
    string? entity = null
  ) {
    string[] p = code[(code.IndexOf(':') + 1)..].Split('-');
    (string, string)[] variants =
      p[0] == "pipe" && p[2] == "passthroughbanded" && p.Length == 6
        ?
        [
          ("tier", p[1]),
          ("type", p[2]),
          ("brick", p[3]),
          ("orientation", p[4]),
          ("side", p[5]),
        ]
      : p[0] == "molten" && p[1] == "canal" && p[2] == "straight"
        ? [("brick", p[3]), ("orientation", p[4])]
      : [];
    Block block = TestBlocks.Configure(new Block(), code, _id++, variants);
    if (entity != null)
      block.EntityClass = entity;
    world.Register(block);
    return block;
  }

  private static BlockMigrationModSystem Sweep(TestWorld world) {
    var sys = new BlockMigrationModSystem();
    ReflectionHelpers.SetField(sys, "_sapi", world.Api);
    var mod = Substitute.For<Mod>();
    ReflectionHelpers.SetProperty(mod, "Info", new ModInfo { ModID = "exlib" });
    ReflectionHelpers.SetProperty(sys, "Mod", mod);
    ReflectionHelpers.Invoke(sys, "EnsureInitialized");
    return sys;
  }

  private static void Replace(
    BlockMigrationModSystem sys,
    TestWorld world,
    BlockPos pos,
    Block old
  ) => sys.ReplaceBlock(world.Accessor, pos, sys._remap[old.Code]);

  /// <summary>Whether the preview's <paramref name="name"/>, "kind code", may leave the tree with no successor.</summary>
  internal static bool IsAcceptedLoss(string name) =>
    AcceptedLosses.Any(l => WildcardUtil.Match(l.Names, name));

  // Why a player loses what a listed name stood for; a name is matched by "<kind> <name>" as a wildcard.
  private static readonly (string Names, string Reason)[] AcceptedLosses =
  [
    (
      "item iiex:helvefaces",
      "The helve face set is out of the release with no successor; split it in the grid before updating."
    ),
    (
      "item iiex:metalplate-castiron",
      "The cast iron plate is out of the release with no successor; nothing made or took it."
    ),
    (
      "block iiex:furnace-firebox-*",
      "The separate firebox is out of the release with no successor; break it before updating."
    ),
    (
      "block iiex:castiron-casing-*",
      "Preview 1's casing block has none now: casing is irons fitted to a wall brick in place."
    ),
    (
      "blockentity iiex.BlockEntityMoltenCanalSlope",
      "A slope canal piece becomes straight canal; the metal it held is lost."
    ),
    (
      "blockentity iiex.BlockEntityMoltenCanalSlopeDrop",
      "A slope drop canal piece becomes straight canal; the metal it held is lost."
    ),
    (
      "block iiex:molten-canal-moldpedestal-*",
      "The mold pedestal is out of the release with no successor; take the mold off and break it before updating."
    ),
    (
      "blockentity iiex.BlockEntityMoltenCanalMoldPedestal",
      "The mold pedestal is out of the release; the mold on it and its metal are lost."
    ),
    (
      "block iiex:furnace-puddlingdamper-*",
      "The earlier puddling chimney top is gone; the new top is cast and its pull set at the foot."
    ),
    (
      "blockentity iiex.BlockEntityPuddlingDamper",
      "The earlier puddling chimney top is gone; its damper's state goes with it."
    ),
    (
      "block iiex:flue-bend-*",
      "The bend is out of the release; a junction with four sides closed stands for it. Break it before updating."
    ),
    (
      "block iiex:flue-tee-*",
      "The tee is out of the release; a junction with three sides closed stands for it. Break it before updating."
    ),
  ];

  // Fails when a name a handed-out version had is neither registered, converted to a registered code nor an
  // accepted loss (a conversion removed, a code or class renamed), or when an accepted loss covers nothing.
  [Fact]
  public void Every_name_a_shipped_version_had_is_registered_converted_or_accepted_as_lost() {
    var listed = Listed("preview-codes-now.txt")
      .Concat(Listed("preview-codes-gone.txt"))
      .ToList();
    using var world = new TestWorld();
    try {
      world.LoadAsShipped([RepoPaths.Mod("iiex")]);
      string[] withheld = [.. IiexReleases.LaterCodes.Select(c => "iiex:" + c)];
      var registered = world
        .World.Blocks.Where(b => b is { Id: not 0, Code: not null })
        .Select(b => ("block", b.Code.ToString()))
        .Concat(
          world
            .World.Items.Where(i => i?.Code != null)
            .Select(i => ("item", i.Code.ToString()))
        )
        .Where(n => !withheld.Any(w => WildcardUtil.Match(w, n.Item2)))
        .ToHashSet();
      var absent = listed
        .Where(n => n.Kind != "blockentity" && !registered.Contains(n))
        .ToList();
      int id = 1 + world.World.Blocks.Max(b => b?.Id ?? 0);
      foreach (var (kind, code) in absent)
        if (kind == "block")
          world.Register(TestBlocks.Configure(new Block(), code, id++));
        else
          world.RegisterItem(code);
      BlockMigrationModSystem sys = Sweep(world);

      bool Converted((string Kind, string Code) name) {
        if (name.Kind == "blockentity")
          return false;
        var code = new AssetLocation(name.Code);
        AssetLocation? target =
          name.Kind == "block"
            ? sys._remap.TryGetValue(code, out var block)
              ? block.NewBlock?.Code
              : null
            : sys._itemRemap.TryGetValue(code, out var item)
              ? item.NewItem.Code
              : null;
        return target != null
          && registered.Contains((name.Kind, target.ToString()));
      }

      var lost = listed
        .Where(n =>
          n.Kind == "blockentity"
            ? world.Api.ClassRegistry.GetBlockEntity(n.Code) == null
            : !registered.Contains(n) && !Converted(n)
        )
        .Select(n => $"{n.Kind} {n.Code}")
        .ToList();

      Assert.Empty(lost.Where(n => !IsAcceptedLoss(n)));
      Assert.All(
        AcceptedLosses,
        l => Assert.Contains(lost, n => WildcardUtil.Match(l.Names, n))
      );
    } finally {
      ItemViewsCollection.Reseed();
    }
  }

  // Fails when the banded remap is dropped or keeps the plated name, or when the band stays on the default side
  // though that side is walled.
  [Theory]
  [InlineData("plated", "riveted", "we", "w", "e", -1, 0)]
  [InlineData("plated", "riveted", "ns", "n", "s", 0, -1)]
  [InlineData("cast", "cast", "we", "w", "e", -1, 0)]
  public void A_banded_passthrough_gets_the_side_open_to_the_outside(
    string was,
    string now,
    string orientation,
    string first,
    string other,
    int wallX,
    int wallZ
  ) {
    var world = new TestWorld();
    IndustryModule.RegisterNetworkTypes(world.Networks);
    string stem = $"iiex:pipe-{now}-passthroughbanded-gray-{orientation}";
    Register(world, $"{stem}-{first}", "migratebanded");
    Register(world, $"{stem}-{other}", "migratebanded");
    Block old = Register(
      world,
      $"iiex:pipe-{was}-passthroughbanded-gray-{orientation}",
      "migratebanded"
    );
    world.RegisterBlockEntityFactory(
      "migratebanded",
      () => new BlockEntityPipePassthrough()
    );
    Block wall = Register(world, "game:rock-granite");
    wall.SideSolid = new SmallBoolArray(SmallBoolArray.OnAllSides);
    wall.BlockMaterial = EnumBlockMaterial.Stone;
    BlockMigrationModSystem sys = Sweep(world);
    var open = new BlockPos(2, 3, 4, 0);
    var walled = new BlockPos(12, 3, 4, 0);
    world.Place(open, old, new BlockEntityPipePassthrough());
    world.Place(walled, old, new BlockEntityPipePassthrough());
    world.Place(walled.AddCopy(wallX, 0, wallZ), wall);

    Replace(sys, world, open, old);
    Replace(sys, world, walled, old);

    Assert.Equal($"{stem}-{first}", world.GetBlock(open).Code.ToString());
    Assert.Equal($"{stem}-{other}", world.GetBlock(walled).Code.ToString());
  }

  // Fails when a saved rail state is read as another side's mask, or is dropped.
  [Theory]
  [InlineData("castiron-stairs-gray-up-west-free", "left", 1)]
  [InlineData("castiron-stairs-gray-up-west-snow", "right", 2)]
  [InlineData("castiron-gratestairs-north", "both", 3)]
  [InlineData("castiron-gratestairs-north", "none", 0)]
  public void A_railed_stair_keeps_its_railings_in_its_block_entity(
    string stair,
    string rail,
    int mask
  ) {
    var world = new TestWorld();
    Register(world, $"iiex:{stair}", "migratestair");
    Block old = Register(world, $"iiex:{stair}-{rail}");
    world.RegisterBlockEntityFactory(
      "migratestair",
      () => new BlockEntityCastIronStair()
    );
    BlockMigrationModSystem sys = Sweep(world);
    var pos = new BlockPos(2, 3, 4, 0);
    world.Place(pos, old);

    Replace(sys, world, pos, old);

    Assert.Equal($"iiex:{stair}", world.GetBlock(pos).Code.ToString());
    Assert.Equal(
      mask,
      ((BlockEntityCastIronStair)world.GetBlockEntity(pos)!).Held.Rails
    );
  }

  // Fails when a saved type and side fill the wrong edges of the cell.
  [Theory]
  [InlineData("straight", "n", 1, 0)]
  [InlineData("straight", "w", 8, 0)]
  [InlineData("straight", "s", 4, 0)]
  [InlineData("straight", "e", 2, 0)]
  [InlineData("both", "n", 5, 0)]
  [InlineData("both", "e", 10, 0)]
  [InlineData("corner", "n", 3, 2)]
  [InlineData("corner", "w", 9, 1)]
  [InlineData("corner", "s", 12, 8)]
  [InlineData("corner", "e", 6, 4)]
  public void A_level_railing_becomes_the_cell_that_holds_its_edges(
    string type,
    string side,
    int straight,
    int newels
  ) {
    var world = new TestWorld();
    Register(world, "iiex:castiron-railing", "migraterail");
    world.RegisterItem("iiex:castiron-railing-straight");
    Block old = Register(world, $"iiex:castiron-railing-{type}-{side}");
    world.RegisterBlockEntityFactory(
      "migraterail",
      () => new BlockEntityCastIronRailing()
    );
    BlockMigrationModSystem sys = Sweep(world);
    var pos = new BlockPos(2, 3, 4, 0);
    world.Place(pos, old);

    Replace(sys, world, pos, old);

    var cell = ((BlockEntityCastIronRailing)world.GetBlockEntity(pos)!).Cell;
    Assert.Equal((straight, newels), (cell.Straight, cell.Newels));
  }

  // Fails when a held railing stays a block, or a both railing gives one item.
  [Theory]
  [InlineData("straight", 3)]
  [InlineData("corner", 3)]
  [InlineData("both", 6)]
  public void A_held_level_railing_becomes_straight_railing_items(
    string type,
    int items
  ) {
    var world = new TestWorld();
    Register(world, "iiex:castiron-railing");
    Block old = Register(world, $"iiex:castiron-railing-{type}-n");
    Item rail = world.RegisterItem("iiex:castiron-railing-straight");
    BlockMigrationModSystem sys = Sweep(world);

    ItemStack moved = sys.RelocatedStack(new ItemStack(old, 3))!;

    Assert.Same(rail, moved.Collectible);
    Assert.Equal(items, moved.StackSize);
  }

  // Fails when a sweep passes over a placeholder. A world saved by a version without the conversion holds the old
  // block as one: its code kept, IsMissing set.
  [Fact]
  public void A_block_saved_as_unknown_by_a_version_without_the_conversion_still_converts() {
    var world = new TestWorld();
    Register(world, "iiex:castiron-gratestairs-north", "migratestair");
    Block old = Register(world, "iiex:castiron-gratestairs-north-both");
    old.IsMissing = true;
    world.RegisterBlockEntityFactory(
      "migratestair",
      () => new BlockEntityCastIronStair()
    );
    BlockMigrationModSystem sys = Sweep(world);
    var pos = new BlockPos(2, 3, 4, 0);
    world.Place(pos, old);

    ReflectionHelpers.Invoke(
      sys,
      "VisitCell",
      world.Accessor,
      pos,
      old.BlockId
    );
    ItemStack moved = sys.RelocatedStack(new ItemStack(old, 3))!;

    Assert.Equal(
      3,
      ((BlockEntityCastIronStair)world.GetBlockEntity(pos)!).Held.Rails
    );
    Assert.Equal(
      "iiex:castiron-gratestairs-north",
      moved.Collectible.Code.ToString()
    );
  }

  // Fails when a slope or drop piece turns to the wrong axis or has no remap.
  [Theory]
  [InlineData("slope-red-ns", "ns")]
  [InlineData("slope-red-sn", "ns")]
  [InlineData("slope-red-we", "we")]
  [InlineData("slope-red-ew", "we")]
  [InlineData("slopedrop-red-n", "ns")]
  [InlineData("slopedrop-red-s", "ns")]
  [InlineData("slopedrop-red-w", "we")]
  [InlineData("slopedrop-red-e", "we")]
  public void A_slope_piece_becomes_the_straight_canal_of_its_axis(
    string piece,
    string axis
  ) {
    var world = new TestWorld();
    Register(world, "iiex:molten-canal-straight-red-ns");
    Register(world, "iiex:molten-canal-straight-red-we");
    Block old = Register(world, $"iiex:molten-canal-{piece}");
    BlockMigrationModSystem sys = Sweep(world);

    Assert.Equal(
      $"iiex:molten-canal-straight-red-{axis}",
      sys._remap[old.Code].NewCode!.ToString()
    );
  }
}
