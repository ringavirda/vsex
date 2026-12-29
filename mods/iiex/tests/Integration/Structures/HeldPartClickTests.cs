using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Energy.Wheels.Flywheels;
using IronIndustryExpanded.Networks.Pipes.Segments;
using IronIndustryExpanded.Structures.Casting.Beds;
using IronIndustryExpanded.Structures.Crafting.Workbench;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>A plain click on a machine's principal cell with a hand-assembled part held.</summary>
public class HeldPartClickTests {
  private static ItemStack Held(bool part) {
    Block held = TestBlocks.Configure(new Block(), "test:held", 5203);
    if (part)
      held.Attributes = new JsonObject(
        JToken.Parse("""{"handAssembly":{"tool":"game:wrench-*"}}""")
      );
    return new ItemStack(held);
  }

  private static BlockSelection At(BlockPos pos, string? control = null) =>
    new() {
      Position = pos.Copy(),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 0.5, 0.5),
      SelectionBoxId = control,
    };

  // Without its `pit` the flask goes down on open ground, turned as the placement picks.
  private static void WithoutPit(TestWorld world, ExBlockDef def) {
    foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
      ((JObject)world.World.GetBlock(variant.Code).Attributes.Token).Remove(
        "pit"
      );
  }

  // Fails when a machine being built swallows a hand-assembled part its next stage does not take, or lets through
  // a held block that is none, or when the floor flask, which has no stage to pay, swallows either.
  [Theory]
  [InlineData(typeof(BlockFlywheel), true, false)]
  [InlineData(typeof(BlockFlywheel), false, true)]
  [InlineData(typeof(BlockPuddlingRoof), true, false)]
  [InlineData(typeof(BlockPuddlingRoof), false, true)]
  [InlineData(typeof(BlockSandCastingFloorFlask), true, false)]
  [InlineData(typeof(BlockSandCastingFloorFlask), false, false)]
  [InlineData(typeof(BlockWorkbench), true, false)]
  [InlineData(typeof(BlockWorkbench), false, true)]
  [InlineData(typeof(BlockPuddlingPull), true, false)]
  [InlineData(typeof(BlockPuddlingPull), false, true)]
  public void The_principal_of_a_placed_machine_takes_no_hand_part_no_stage_takes(
    Type machine,
    bool part,
    bool taken
  ) {
    var (world, player, pos) = StandBuilding(machine);
    using TestWorld _ = world;
    player.Hold(Held(part));

    Assert.Equal(
      taken,
      world
        .World.BlockAccessor.GetBlock(pos)
        .OnBlockInteractStart(world.World, player.Player, At(pos))
    );
  }

  // Fails when a held hand-assembled part keeps the damper's pull from answering.
  [Fact]
  public void The_dampers_pull_answers_with_a_hand_part_held() {
    using TestWorld world = PuddlingPullTests.Stand();
    (BlockEntityPuddlingTop damper, _) = PuddlingPullTests.Chimney(
      world,
      9,
      "n"
    );
    BlockPos pos = PuddlingPullTests.At;
    TestPlayer player = world.Player();
    player.Hold(Held(true));
    bool open = damper.IsOpen;

    Assert.True(
      world
        .World.BlockAccessor.GetBlock(pos)
        .OnBlockInteractStart(
          world.World,
          player.Player,
          At(pos, BlockPuddlingPull.PullControl)
        )
    );
    Assert.NotEqual(open, damper.IsOpen);
  }

  // Fails when a part the machine's click would otherwise keep is left to the machine although it joins a
  // neighbour there, or is kept from the machine although it joins nothing.
  [Theory]
  [InlineData(typeof(BlockSandCastingBed), true)]
  [InlineData(typeof(BlockSandCastingBed), false)]
  [InlineData(typeof(BlockWorkbench), true)]
  [InlineData(typeof(BlockWorkbench), false)]
  [InlineData(typeof(BlockPuddlingPull), true)]
  [InlineData(typeof(BlockPuddlingPull), false)]
  [InlineData(typeof(BlockFlywheel), true)]
  [InlineData(typeof(BlockFlywheel), false)]
  public void A_press_on_a_machine_is_hand_assemblys_only_when_the_part_joins(
    Type machine,
    bool joins
  ) {
    var (world, player, pos, control) = StandMachine(machine);
    using TestWorld _ = world;
    world.RegisterClass("Lockable", typeof(BlockBehaviorLockable));
    ExBlockDef[] pipes =
    [
      .. CastPipeDefinitions
        .Definitions("iiex")
        .Where(d =>
          DefinitionCodes
            .Expand(d)
            .First()
            .Code.ToString()
            .Contains("pipe-cast-straight-")
        ),
    ];
    foreach (ExBlockDef def in pipes)
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        world.DefineBlock(def, variant);
    Block[] straights =
    [
      .. world.World.Blocks.Where(b =>
        b?.Code?.Path.StartsWith("pipe-cast-straight-") == true
      ),
    ];
    foreach (Block straight in straights) {
      ReflectionHelpers.SetField(straight, "api", world.Api);
      straight.OnLoaded(world.Api);
    }
    BlockSelection aim = At(pos, control);
    var (face, way) = (
      from f in BlockFacing.ALLFACES
      from w in BlockFacing.HORIZONTALS
      where
        w != f.Opposite
        && world.World.BlockAccessor.GetBlock(pos.AddCopy(f)).Id == 0
        && world.World.BlockAccessor.GetBlock(pos.AddCopy(f).Add(w)).Id == 0
      select (f, w)
    ).First();
    aim.Face = face;
    Block part = straights.First(b =>
      b.Code.Path.EndsWith(way.Axis == EnumAxis.Z ? "-ns" : "-we")
    );
    if (joins)
      world.Place(pos.AddCopy(face).Add(way), part);
    player.Hold(new ItemStack(part));
    var press = new HandAssemblyControl(
      Substitute.For<IClientNetworkChannel>(),
      (_, _) => { }
    );

    Assert.Equal(joins, press.Press(world.World, player.Player, aim, false));
  }

  // The machine placed and ready for the click its own rules take, with the control that click names.
  private static (
    TestWorld World,
    TestPlayer Player,
    BlockPos Pos,
    string? Control
  ) StandMachine(Type machine) {
    if (machine == typeof(BlockSandCastingBed)) {
      SandBedControlTests.Rig rig = SandBedControlTests.Stand();
      return (rig.World, rig.Player, SandBedBoxesTests.Origin, "row1");
    }
    if (machine == typeof(BlockPuddlingPull)) {
      TestWorld world = PuddlingPullTests.Stand();
      PuddlingPullTests.Chimney(world, 9, "n");
      BlockPos at = PuddlingPullTests.At;
      return (world, world.Player(), at, BlockPuddlingPull.PullControl);
    }
    var (stood, player, pos) = StandBuilding(machine);
    return (stood, player, pos, null);
  }

  // The machine's principal placed with no construction stage paid.
  private static (
    TestWorld World,
    TestPlayer Player,
    BlockPos Pos
  ) StandBuilding(Type machine) {
    ExBlockDef def = (
      (IEnumerable<ExBlockDef>)
        machine.GetMethod("Definitions")!.Invoke(null, ["iiex"])!
    ).First();
    var stages = new JArray(
      new JObject {
        ["requireStacks"] = new JArray(
          def.ToJson().SelectTokens("$..requireStacks[*]")
        ),
      }
    );
    return BreakReturnsTests.StandBlock(
      def,
      DefinitionCodes.Expand(def).First().Code.ToString(),
      0,
      register: w => {
        TwinTubPayment.Register(w, stages);
        if (machine == typeof(BlockSandCastingFloorFlask))
          WithoutPit(w, def);
      }
    );
  }
}
