using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.Furnaces.HollowFire;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The hollow fire placed as a block: the cells it claims and the clicks on its leaves, levers and valve.</summary>
public class HollowFireBlockTests {
  internal static readonly BlockPos Origin = new(64, 64, 64);

  internal sealed record Rig(
    TestWorld World,
    BlockHollowFire Block,
    BlockEntityHollowFire Fire,
    TestPlayer Player
  );

  /// <summary>A fire placed with its first <paramref name="completed"/> + 1 stages built; every stage when null.</summary>
  internal static Rig Stand(int? completed = null) {
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(BlockStructureFiller).Assembly,
      typeof(IndustryModule).Assembly,
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    world.RegisterClass("Animatable", typeof(BEBehaviorAnimatable));
    world.RegisterClass(
      "BlockEntityInteract",
      typeof(BlockBehaviorBlockEntityInteract)
    );
    foreach (
      ExBlockDef def in new[]
      {
        ExDefinitions
          .DefinitionsOf(typeof(BlockStructureFiller), "exlib")
          .Single(),
        BlockHollowFire.Definitions("iiex").Single(),
      }
    )
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        world.DefineBlock(def, variant);

    return Stand(world, Origin, BlockFacing.SOUTH, completed);
  }

  /// <summary>A fire placed in <paramref name="world"/>, its leaves to <paramref name="front"/>.</summary>
  internal static Rig Stand(
    TestWorld world,
    BlockPos origin,
    BlockFacing front,
    int? completed = null
  ) {
    var block = (BlockHollowFire)
      world.World.GetBlock(new AssetLocation("iiex:furnace-hollowfire-n"));
    TestPlayer player = world.Player();
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Entity.Pos.SetPos(
      origin.X + 0.5 + 4 * front.Normali.X,
      origin.Y + 0.5,
      origin.Z + 0.5 + 4 * front.Normali.Z
    );
    string failure = "";
    Assert.True(
      block.TryPlaceBlock(
        world.World,
        player.Player,
        new ItemStack(block),
        new BlockSelection {
          Position = origin.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
        },
        ref failure
      ),
      failure
    );
    var fire = (BlockEntityHollowFire)world.GetBlockEntity(origin)!;
    (
      (ExRightClickConstruction)
        ReflectionHelpers.GetField(
          fire.GetBehavior<ExRightClickConstructable>()!,
          "rcc"
        )!
    ).CurrentCompletedStage =
      completed ?? DefinitionStages.Last(BlockHollowFire.Definitions);
    return new Rig(
      world,
      (BlockHollowFire)world.GetBlock(origin),
      fire,
      player
    );
  }

  private static IEnumerable<BlockPos> Cells() =>
    from x in new[] { -1, 0, 1 }
    from y in new[] { 0, 1, 2 }
    from z in new[] { 0, 1 }
    where (x, y, z) != (0, 0, 0)
    select Origin.AddCopy(x, y, z);

  private static bool IsFiller(Rig rig, BlockPos pos) =>
    rig.World.Accessor.GetBlock(pos).Id
    == rig.World.World.GetBlock(StructureFillers.FillerCode).Id;

  [Fact]
  // Fails when the footprint drops its third level (layer 2 left out), which leaves the posts' cells open.
  public void Places_principal_and_seventeen_fillers() {
    Rig rig = Stand();

    BlockPos[] cells = [.. Cells()];
    Assert.Equal(17, cells.Count(c => IsFiller(rig, c)));
    Assert.Equal(
      "furnace-hollowfire-n",
      rig.World.Accessor.GetBlock(Origin).Code.Path
    );
    Assert.False(IsFiller(rig, Origin.AddCopy(0, 0, 2)));
    Assert.False(IsFiller(rig, Origin.AddCopy(0, 3, 0)));
  }

  internal static bool Click(
    Rig rig,
    string box,
    bool holding = false,
    ItemStack? held = null
  ) {
    rig.Player.ActiveSlot.Itemstack = holding
      ? new ItemStack(
        rig.World.World.GetItem(new AssetLocation("game:stick"))
          ?? rig.World.RegisterItem("game:stick"),
        1
      )
      : held;
    return ((IFillerInteractionTarget)rig.Block).OnFillerInteractStart(
      rig.World.World,
      rig.Player.Player,
      new BlockSelection {
        Position = rig.Fire.Pos.Copy(),
        SelectionBoxId = box,
      },
      rig.Fire.Pos.AddCopy(-1, 1, 1)
    );
  }

  [Fact]
  // Fails when a click on a lifted leaf does nothing: the second click leaves it up.
  public void Click_on_a_leaf_lifts_it_and_again_drops_it() {
    Rig rig = Stand();

    Assert.True(Click(rig, "doorW"));
    Assert.True(rig.Fire.WestLifted);
    Assert.False(rig.Fire.EastLifted);
    Assert.True(Click(rig, "doorW", holding: true));
    Assert.False(rig.Fire.WestLifted);
    Assert.True(Click(rig, "doorE", holding: true));
    Assert.True(rig.Fire.EastLifted);
    Assert.True(Click(rig, "doorE"));
    Assert.False(rig.Fire.EastLifted);
    Assert.False(rig.Fire.CockOpen);
  }

  [Fact]
  // Fails when the lever or pull chain cannot drop a lifted leaf that its own leaf click lifted.
  public void Lever_drops_a_leaf_lifted_by_a_click() {
    Rig rig = Stand();

    Click(rig, "doorW");
    Click(rig, "doorE");
    Assert.True(Click(rig, "leverW"));
    Assert.False(rig.Fire.WestLifted);
    Assert.True(rig.Fire.EastLifted);
    Assert.True(Click(rig, "leverE"));
    Assert.False(rig.Fire.EastLifted);
  }

  internal static string[] LeafHelp(Rig rig, string box) {
    var sel = new BlockSelection {
      Position = rig.Fire.Pos.Copy(),
      SelectionBoxId = box,
    };
    rig.Player.Player.CurrentBlockSelection.Returns(sel);
    return
    [
      .. rig
        .Block.GetPlacedBlockInteractionHelp(
          rig.World.World,
          sel,
          rig.Player.Player
        )
        .Select(wi => wi.ActionLangCode),
    ];
  }

  // Fails when an empty hand does not open the shut cleaning door or shut it by the open leaf (mutant: Worked without
  // CleanLeafControl), when either swing is silent, or when the open leaf hints another act than shutting.
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void The_cleaning_door_is_opened_and_shut_by_its_leaf(bool flued) {
    Rig rig = Stand();
    if (flued)
      new HollowFireSite(rig).Pay(HollowFireSite.Tools.Length);
    Assert.Equal(flued, rig.Fire.HasFlue);
    int Swung() =>
      rig
        .World.World.ReceivedCalls()
        .Count(c =>
          c.GetMethodInfo().Name == "PlaySoundAt"
          && IiexSounds.MetalDoor.Equals(c.GetArguments()[0])
        );
    Assert.Equal(
      ["iiex:blockhelp-hollowfire-unstop"],
      LeafHelp(rig, "stopping")
    );

    Assert.True(Click(rig, "stopping"));
    Assert.True(rig.Fire.StoppingOut);
    Assert.Equal(1, Swung());
    Assert.Equal(
      ["iiex:blockhelp-hollowfire-stop"],
      LeafHelp(rig, "cleanleaf")
    );

    Assert.True(Click(rig, "cleanleaf"));
    Assert.False(rig.Fire.StoppingOut);
    Assert.Equal(2, Swung());
  }

  [Fact]
  // Fails when a lifted leaf shows no line or the line of a shut one.
  public void Leaf_help_names_the_way_the_leaf_will_move() {
    Rig rig = Stand();
    Assert.Equal(["iiex:blockhelp-hollowfire-leaf"], LeafHelp(rig, "doorW"));
    rig.Fire.ToggleWest();
    Assert.Equal(
      ["iiex:blockhelp-hollowfire-leaf-drop"],
      LeafHelp(rig, "doorW")
    );
    Assert.Equal(["iiex:blockhelp-hollowfire-leaf"], LeafHelp(rig, "doorE"));
  }

  [Fact]
  // Fails when leverW turns the east leaf, or a lever leaves its leaf where it is.
  public void Lever_and_pull_chain_work_their_own_leaf() {
    Rig rig = Stand();

    Assert.True(Click(rig, "leverW"));
    Assert.True(rig.Fire.WestLifted);
    Assert.False(rig.Fire.EastLifted);
    Assert.True(Click(rig, "leverE", holding: true));
    Assert.True(rig.Fire.WestLifted);
    Assert.True(rig.Fire.EastLifted);
    Assert.True(Click(rig, "leverW"));
    Assert.False(rig.Fire.WestLifted);
    Assert.True(rig.Fire.EastLifted);
  }

  [Fact]
  // Fails when the valve's control is routed to the west leaf: the leaf lifts and the valve stays shut.
  public void Cock_click_turns_only_the_cock() {
    Rig rig = Stand();

    Assert.True(Click(rig, "cock"));
    Assert.True(rig.Fire.CockOpen);
    Assert.False(rig.Fire.WestLifted);
    Assert.False(rig.Fire.EastLifted);
    Assert.True(Click(rig, "cock"));
    Assert.False(rig.Fire.CockOpen);
  }

  [Fact]
  // Fails when any box works a part: the mouth's click turns the valve.
  public void Other_boxes_work_nothing() {
    Rig rig = Stand();

    Assert.False(Click(rig, "mouth"));
    Assert.False(rig.Fire.CockOpen);
    Assert.False(rig.Fire.WestLifted);
    Assert.False(rig.Fire.EastLifted);
  }

  [Fact]
  // Fails when the west leaf's [Persist] is dropped: a reloaded fire has its west leaf shut again.
  public void Leaves_and_cock_persist() {
    Rig rig = Stand();
    rig.Fire.ToggleWest();
    rig.Fire.ToggleCock();
    var tree = new TreeAttribute();
    rig.Fire.ToTreeAttributes(tree);

    var loaded = new BlockEntityHollowFire { Pos = Origin, Block = rig.Block };
    rig.World.Attach(loaded);
    loaded.FromTreeAttributes(tree, rig.World.World);

    Assert.True(loaded.WestLifted);
    Assert.False(loaded.EastLifted);
    Assert.True(loaded.CockOpen);
  }
}
