using System;
using System.IO;
using System.Linq;
using System.Text;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The puddling firebox's one entity holds the grate bed and the fireplace bed, and a click on
/// the firing hole charges both.</summary>
[Collection(LangCollection.Name)]
public class PuddlingFireboxBedsTests {
  private static readonly BlockPos Principal = new(10, 10, 10);

  private static BlockPos Grate =>
    Principal.AddCopy(BlockPuddlingFirebox.GrateCell);

  private static BlockPos Fireplace =>
    Principal.AddCopy(BlockPuddlingFirebox.FireplaceCell);

  private static TestWorld Stood(
    out BlockEntityPuddlingFirebox be,
    Block? principalBlock = null
  ) {
    var world = new TestWorld();
    be = new BlockEntityPuddlingFirebox();
    world.Attach(be);
    var grate = new BEBehaviorFuelBed(be);
    var fireplace = new BEBehaviorSecondFuelBed(be);
    be.Behaviors.Add(grate);
    be.Behaviors.Add(fireplace);
    grate.Initialize(world.Api, new JsonObject(new JObject()));
    fireplace.Initialize(
      world.Api,
      new JsonObject(
        new JObject { ["capacity"] = BlockPuddlingFirebox.FireplaceCapacity }
      )
    );
    world.Place(
      Principal,
      principalBlock
        ?? TestBlocks.Configure(new Block(), "iiex:puddlingfirebox", 901),
      be
    );
    for (int i = 0; i < 2; i++) {
      BlockPos at = i == 0 ? Grate : Fireplace;
      world.Place(
        at,
        TestBlocks.Configure(
          new BlockStructureFiller(),
          "exlib:structurefiller",
          902 + i
        ),
        new BlockEntityStructureFiller { Principal = Principal.Copy() }
      );
    }
    return world;
  }

  // Fails when the ledge pile follows any fuel at all instead of the fireplace's units (mutant: the cube
  // count back to "any unit draws every cube"), or when a cut pile keeps the high cubes.
  [Theory]
  [InlineData(9, 4)]
  [InlineData(6, 4)]
  [InlineData(5, 2)]
  [InlineData(3, 2)]
  [InlineData(2, 2)]
  [InlineData(1, 0)]
  [InlineData(0, 0)]
  public void The_ledge_pile_steps_with_the_fireplace_units(
    int units,
    int cubes
  ) {
    int drawn = BlockEntityPuddlingFirebox.LedgeCubesFor(
      units,
      BlockPuddlingFirebox.FireplaceCapacity
    );
    Assert.Equal(cubes, drawn);

    string[] ledge = BlockEntityPuddlingFirebox
      .ElementsFor(
        true,
        DefinitionStages.Last(BlockPuddlingFirebox.Definitions),
        0,
        1,
        drawn
      )
      .Where(e => e.StartsWith(BlockPuddlingFirebox.LedgeElement))
      .ToArray();
    Assert.Equal(cubes, ledge.Length);
    if (cubes == 2)
      Assert.Equal(["Coke/LedgeCoal/Cube15", "Coke/LedgeCoal/Cube16"], ledge);
  }

  // Fails when the ledge step leaves the mesh key (mutant: the key's ledge field dropped), so a cut pile keeps the
  // cached mesh of a whole one at the same courses.
  [Fact]
  public void The_mesh_key_carries_the_ledge_step() =>
    Assert.NotEqual(
      BlockEntityPuddlingFirebox.MeshKeyOf(true, 6, 0, 4, 2, "t", "c"),
      BlockEntityPuddlingFirebox.MeshKeyOf(true, 6, 0, 4, 4, "t", "c")
    );

  // Fails when the fire is read as a line per bed, leaves out a bed's units or capacity, or names the one
  // fuel of both beds twice.
  [Theory]
  [InlineData("en")]
  [InlineData("ru")]
  [InlineData("uk")]
  public void The_block_info_reads_the_whole_fire_in_one_line(string language) {
    var lang = JObject.Parse(
      File.ReadAllText(
        Path.Combine(RepoPaths.Assets("iiex"), "lang", $"{language}.json")
      )
    );
    string Worded(string key, params object[] args) =>
      string.Format((string)lang[key]!, args);
    var worded = Substitute.For<ITranslationService>();
    worded
      .Get(Arg.Any<string>(), Arg.Any<object[]>())
      .Returns(ci => Worded(ci.Arg<string>()[5..], ci.Arg<object[]>()));
    worded
      .GetMatching(Arg.Any<string>(), Arg.Any<object[]>())
      .Returns(ci => ci.Arg<string>());

    TestWorld world = Stood(out BlockEntityPuddlingFirebox be);
    Item coke = world.RegisterItem(
      "game:coke",
      burnTemperature: 1200f,
      burnDuration: 40f
    );
    Item charcoal = world.RegisterItem(
      "game:charcoal",
      burnTemperature: 1200f,
      burnDuration: 40f
    );
    string cokeName = new ItemStack(coke).GetName();
    string charcoalName = new ItemStack(charcoal).GetName();
    string Info() {
      var info = new StringBuilder();
      ITranslationService echo = Lang.AvailableLanguages["en"];
      Lang.AvailableLanguages["en"] = worded;
      try {
        be.GetBlockInfo(null!, info);
      } finally {
        Lang.AvailableLanguages["en"] = echo;
      }
      return info.ToString().Trim();
    }

    Assert.Equal(Worded("firebox-empty"), Info());

    BlockPuddlingFirebox.ChargeAt(world.World, Grate, new ItemStack(coke, 14));
    Assert.Equal(Worded("firebox-fuel", cokeName, 14, 21), Info());

    BlockPuddlingFirebox.ChargeAt(world.World, Grate, new ItemStack(coke, 64));
    Assert.Equal(Worded("firebox-fuel", cokeName, 21, 21), Info());

    be.Fireplace!.Consume(be.Fireplace.Units);
    BlockPuddlingFirebox.ChargeAt(
      world.World,
      Grate,
      new ItemStack(charcoal, 5)
    );
    Assert.Equal(
      Worded("firebox-fuel", $"{cokeName}, {charcoalName}", 17, 21),
      Info()
    );
  }

  // Fails when a course click fills the beds (mutant: `limit` taken as the stack's size in BlockEntityPuddlingFirebox.Charge).
  [Fact]
  public void A_course_click_lays_one_grate_course_and_a_fill_click_fills_both_beds() {
    var (world, be, coke) = Taking();
    var stack = new ItemStack(coke, 64);

    int course = BlockPuddlingFirebox.ChargeAt(
      world.World,
      Grate,
      stack,
      fill: false
    );

    Assert.Equal(be.Grate!.UnitsPerLayer, course);
    Assert.Equal(course, be.Grate.Units);
    Assert.Equal(0, be.Fireplace!.Units);

    int filled = BlockPuddlingFirebox.ChargeAt(world.World, Grate, stack);

    Assert.Equal(
      be.Grate.CellCapacity + be.Fireplace.CellCapacity - course,
      filled
    );
  }

  private static (
    TestWorld World,
    BlockEntityPuddlingFirebox Be,
    Item Coke
  ) Taking() {
    TestWorld world = Stood(
      out BlockEntityPuddlingFirebox be,
      TestBlocks.Configure(
        new BlockPuddlingFirebox(),
        "iiex:furnace-puddlingfirebox-n",
        901,
        ("type", "puddlingfirebox"),
        ("side", "north")
      )
    );
    Item coke = world.RegisterItem(
      "game:coke",
      burnTemperature: 1200f,
      burnDuration: 40f
    );
    return (world, be, coke);
  }

  private static bool Click(
    TestWorld world,
    TestPlayer player,
    BlockPos clicked,
    string? box = BlockPuddlingFirebox.MouthControl
  ) =>
    (
      (IFillerInteractionTarget)world.World.BlockAccessor.GetBlock(Principal)
    ).OnFillerInteractStart(
      world.World,
      player.Player,
      new BlockSelection { Position = Principal.Copy(), SelectionBoxId = box },
      clicked
    );

  // Fails when the mouth takes a flame's click on either side (mutant: the igniter check dropped from the mouth
  // rule).
  [Fact]
  public void A_flame_on_the_mouth_is_left_to_the_held_item() {
    var (world, be, _) = Taking();
    TestPlayer player = world.Player();
    player.Hold(BlowInRig.Firestarter(world));
    var mouth = (IFillerInteractionTarget)
      world.World.BlockAccessor.GetBlock(Principal);
    var at = new BlockSelection {
      Position = Principal.Copy(),
      SelectionBoxId = BlockPuddlingFirebox.MouthControl,
    };

    foreach (
      IWorldAccessor side in new IWorldAccessor[]
      {
        world.ClientApi.World,
        world.World,
      }
    )
      Assert.False(
        mouth.OnFillerInteractStart(side, player.Player, at, Fireplace)
      );
  }

  // Fails when fuel reaches the beds of an unfinished part the construction passed over (mutant: the
  // IsConstructed pattern dropped from the mouth rule).
  [Fact]
  public void An_unfinished_part_the_construction_passes_is_not_charged() {
    var (world, be, coke) = Taking();
    PuddlingHearthBuildTests.Unbuild(be);
    TestPlayer player = world.Player();
    player.Hold(new ItemStack(coke, 14));

    Assert.False(Click(world, player, Fireplace));

    Assert.Equal(14, player.Hotbar.Sum(slot => slot.Itemstack?.StackSize ?? 0));
  }

  // Fails when the fireplace is filled before the grate (mutant: Charge fills the fireplace first).
  [Fact]
  public void A_coke_click_on_the_mouth_fills_the_grate_then_the_fireplace() {
    var (world, be, coke) = Taking();
    TestPlayer player = world.Player();
    player.CtrlHeld = true;
    player.Hold(new ItemStack(coke, 14));

    Assert.True(Click(world, player, Fireplace));

    Assert.Equal(12, be.Grate!.Units);
    Assert.Equal(2, be.Fireplace!.Units);
    Assert.Equal(0, player.Hotbar.Sum(slot => slot.Itemstack?.StackSize ?? 0));
  }

  // Fails when a click without Ctrl fills the beds (mutant: the Ctrl key read as true in the mouth rule).
  [Fact]
  public void A_coke_click_on_the_mouth_without_ctrl_lays_one_course() {
    var (world, be, coke) = Taking();
    TestPlayer player = world.Player();
    player.Hold(new ItemStack(coke, 14));

    Assert.True(Click(world, player, Fireplace));

    Assert.Equal(be.Grate!.UnitsPerLayer, be.Grate.Units);
    Assert.Equal(0, be.Fireplace!.Units);
    Assert.Equal(
      14 - be.Grate.UnitsPerLayer,
      player.Hotbar.Sum(slot => slot.Itemstack?.StackSize ?? 0)
    );
  }

  // Fails when the click acts off the firing hole (mutant: the mouth test in the mouth rule removed), or keeps the
  // held stack from acting there (mutant: that test answers Taken).
  [Fact]
  public void Off_the_firing_hole_the_held_stack_acts_and_nothing_is_charged() {
    var (world, be, coke) = Taking();
    be.Grate!.TryAdd(new ItemStack(coke, 12), 12);
    TestPlayer player = world.Player();
    player.Hold(new ItemStack(coke, 64));

    Assert.False(Click(world, player, Grate, box: null));

    Assert.Equal(12, be.Grate.Units);
    Assert.Equal(0, be.Fireplace!.Units);
    Assert.Equal(64, player.Hotbar.Sum(slot => slot.Itemstack?.StackSize ?? 0));

    TestPlayer bare = world.Player();
    Assert.False(Click(world, bare, Fireplace, box: null));
    Assert.Equal(12, be.Grate.Units);
    Assert.Empty(bare.Hotbar.Where(slot => slot.Itemstack != null));
  }

  // Fails when an empty hand on the mouth takes a course from either bed or swallows the click (mutant: the
  // empty-hand Pass in the mouth rule removed, so the click falls through to Taken).
  [Fact]
  public void An_empty_hand_on_the_mouth_takes_nothing_and_leaves_the_click_unhandled() {
    var (world, be, coke) = Taking();
    be.Grate!.TryAdd(new ItemStack(coke, 12), 12);
    be.Fireplace!.TryAdd(new ItemStack(coke, 9), 9);
    TestPlayer player = world.Player();

    Assert.False(Click(world, player, Fireplace));

    Assert.Equal(12, be.Grate.Units);
    Assert.Equal(9, be.Fireplace.Units);
    Assert.Empty(player.Hotbar.Where(slot => slot.Itemstack != null));
  }

  // Fails when a fuel the beds will not take is charged anyway (mutant: Accepts ignores the held fuel code).
  [Fact]
  public void A_mismatched_fuel_on_the_mouth_is_refused() {
    var (world, be, coke) = Taking();
    be.Grate!.TryAdd(new ItemStack(coke, 4), 4);
    be.Fireplace!.TryAdd(new ItemStack(coke, 3), 3);
    Item charcoal = world.RegisterItem("game:charcoal");
    TestPlayer player = world.Player();
    player.Hold(new ItemStack(charcoal, 5));

    Assert.True(Click(world, player, Fireplace));

    Assert.Equal(4, be.Grate.Units);
    Assert.Equal(3, be.Fireplace.Units);
    Assert.Equal(5, player.ActiveSlot.StackSize);
  }

  // Fails when a broken part keeps the fuel of either bed (mutant: the grate dropped from the beds BlockPuddlingFirebox.OnBlockBroken walks).
  [Fact]
  public void Breaking_the_block_drops_the_fuel_of_both_beds() {
    var (world, be, coke) = Taking();
    be.Grate!.TryAdd(new ItemStack(coke, 12), 12);
    be.Fireplace!.TryAdd(new ItemStack(coke, 9), 9);

    world
      .World.BlockAccessor.GetBlock(Principal)
      .OnBlockBroken(world.World, Principal.Copy(), world.Player().Player);

    foreach (int size in new[] { 12, 9 })
      world
        .World.Received()
        .SpawnItemEntity(
          Arg.Is<ItemStack>(s => s.StackSize == size),
          Arg.Any<Vec3d>(),
          Arg.Any<Vec3d>()
        );
    Assert.Equal(0, be.Grate.Units + be.Fireplace.Units);
  }
}
