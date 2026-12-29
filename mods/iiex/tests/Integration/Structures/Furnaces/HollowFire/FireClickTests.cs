using ExpandedLib.Testing;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;
using static IronIndustryExpanded.Tests.HollowFireBlockTests;

namespace IronIndustryExpanded.Tests;

/// <summary>What the hollow fire leaves to the held item and to the construction.</summary>
public class FireClickTests {
  private static ItemStack HeldBlock(TestWorld world) =>
    new(TestBlocks.Configure(new Block(), "game:rock-granite", 906));

  private static BlockSelection Lever() =>
    new() { Position = Origin.Copy(), SelectionBoxId = "leverW" };

  private static void DenyClaims(TestWorld world) =>
    world
      .World.Claims.TryAccess(
        Arg.Any<IPlayer>(),
        Arg.Any<BlockPos>(),
        Arg.Any<EnumBlockAccessFlags>()
      )
      .Returns(false);

  // Fails when the principal's own cell works a sneaked block (mutant: LeftToPlacement dropped from Worked), or a
  // forwarded one is left unworked (mutant: the ClickedCell test dropped from LeftToPlacement).
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void A_sneaked_block_works_a_lever_only_off_the_principals_cell(
    bool forwarded
  ) {
    Rig rig = Stand();
    rig.Player.ActiveSlot.Itemstack = HeldBlock(rig.World);
    rig.Player.Entity.Controls.ShiftKey = true;

    bool taken = forwarded
      ? rig.Block.Clicks.Run(
        rig.World.World,
        rig.Player.Player,
        Lever(),
        Origin.AddCopy(-1, 1, 1)
      )
      : rig.Block.OnBlockInteractStart(
        rig.World.World,
        rig.Player.Player,
        Lever()
      );

    Assert.Equal(forwarded, taken);
    Assert.Equal(forwarded, rig.Fire.WestLifted);
  }

  // Fails when a finished fire swallows an item it has no use for on its own cell (mutant: IClickPipelineHost
  // taken off BlockHollowFire's class, its pipeline run by an override that falls back to the behaviours).
  [Fact]
  public void A_finished_fire_leaves_an_item_it_has_no_use_for_to_the_item() {
    Rig rig = Stand();
    rig.Player.ActiveSlot.Itemstack = new ItemStack(
      rig.World.RegisterItem("game:stick")
    );

    Assert.False(
      rig.Block.OnBlockInteractStart(
        rig.World.World,
        rig.Player.Player,
        new BlockSelection { Position = Origin.Copy() }
      )
    );
  }

  // Fails when a sneaked block on an unfinished fire's own cell is refused instead of going to the construction
  // (mutant: LeftToPlacement dropped from Unbuilt).
  [Fact]
  public void A_sneaked_block_on_an_unfinished_fire_is_not_refused() {
    Rig rig = Stand(0);
    DenyClaims(rig.World);
    ItemStack fuel = HeldBlock(rig.World);
    fuel.Block.CombustibleProps = new CombustibleProperties {
      BurnTemperature = 1200,
    };
    rig.Player.ActiveSlot.Itemstack = fuel;
    rig.Player.Entity.Controls.ShiftKey = true;

    rig.Block.OnBlockInteractStart(rig.World.World, rig.Player.Player, Lever());

    Assert.Empty(HollowFireFireTests.Errors(rig));
  }

  // Fails when a click the claim keeps from the construction reaches an unfinished fire's mouth (mutant: the
  // IsConstructed pattern dropped from Worked).
  [Fact]
  public void A_claimed_unfinished_fire_takes_nothing_at_its_mouth() {
    Rig rig = Stand(0);
    DenyClaims(rig.World);

    Assert.False(HollowFireFireTests.Mouth(rig, null, (20f, 22f, 25f)));
    Assert.Empty(HollowFireFireTests.Errors(rig));
  }
}
