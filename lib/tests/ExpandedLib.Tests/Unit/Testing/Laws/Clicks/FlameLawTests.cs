using ExpandedLib.Definitions;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;
using IIgnitable = Vintagestory.GameContent.IIgnitable;

namespace ExpandedLib.Tests;

/// <summary>The flame law against fires that leave a flame to the held item and fires that do not.</summary>
public class FlameLawTests {
  private static readonly System.Reflection.Assembly[] Exlib =
  [
    typeof(BlockStructureFiller).Assembly,
  ];

  private class Fire : Block, IIgnitable {
    public EnumIgniteState OnTryIgniteBlock(
      EntityAgent byEntity,
      BlockPos pos,
      float secondsIgniting
    ) => EnumIgniteState.Ignitable;

    public void OnTryIgniteBlockOver(
      EntityAgent byEntity,
      BlockPos pos,
      float secondsIgniting,
      ref EnumHandling handling
    ) { }

    public EnumIgniteState OnTryIgniteStack(
      EntityAgent byEntity,
      BlockPos pos,
      ItemSlot slot,
      float secondsIgniting
    ) => EnumIgniteState.NotIgnitable;

    public override bool OnBlockInteractStart(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) => false;

    public override WorldInteraction[] GetPlacedBlockInteractionHelp(
      IWorldAccessor world,
      BlockSelection selection,
      IPlayer forPlayer
    ) => [Line("shift")];

    protected static WorldInteraction Line(string? key) =>
      new() {
        ActionLangCode = "test:light",
        MouseButton = EnumMouseButton.Right,
        HotKeyCode = key,
        Itemstacks = [new ItemStack(new ItemFirestarter())],
      };
  }

  private sealed class Swallows : Fire {
    public override bool OnBlockInteractStart(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) => true;
  }

  private sealed class Unnamed : Fire {
    public override WorldInteraction[] GetPlacedBlockInteractionHelp(
      IWorldAccessor world,
      BlockSelection selection,
      IPlayer forPlayer
    ) => [Line(null)];
  }

  private static BlockLaws.Law Run(System.Type fire) =>
    FlameLaw.Run(
      BlockLaws.Stand(
        [ExBlockDef.Create("test", "fire").Class("test-fire")],
        Exlib,
        world => world.RegisterClass("test-fire", fire)
      ),
      "test"
    );

  // Fails when the law stops asking whether the held item was reached.
  [Fact]
  [PlantedDefect(typeof(FlameLaw), nameof(FlameLaw.Run))]
  public void A_fire_that_takes_a_flames_click_is_named() {
    BlockLaws.Law law = Run(typeof(Swallows));

    Assert.Equal(1, law.Blocks);
    Assert.Contains(
      law.Findings,
      f => f.Contains("takes a plain click with a torch")
    );
    Assert.Contains(
      law.Findings,
      f => f.Contains("takes a plain click with a firestarter")
    );
  }

  // Fails when the law stops reading the help lines that list a flame.
  [Fact]
  [PlantedDefect(typeof(FlameLaw), nameof(FlameLaw.Run))]
  public void A_flame_line_without_sneak_is_named() {
    BlockLaws.Law law = Run(typeof(Unnamed));

    Assert.Contains(
      "offers a flame without sneak",
      Assert.Single(law.Findings)
    );
  }

  // Fails when the law names a fire that leaves every flame to the item.
  [Fact]
  [PlantedDefect(typeof(FlameLaw), nameof(FlameLaw.Run))]
  public void A_fire_that_leaves_a_flame_to_the_item_passes() {
    BlockLaws.Law law = Run(typeof(Fire));

    Assert.True(law.Cases > 0);
    Assert.Empty(law.Findings);
  }
}
