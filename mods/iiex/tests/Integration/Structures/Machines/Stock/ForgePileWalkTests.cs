using ExpandedLib.Testing;
using IronIndustryExpanded.Patches.Forge;
using IronIndustryExpanded.Structures.Machines.Stock;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Equal pieces laid into the forge in the loaded game: how many it takes, the heat of the pile and what it
/// refuses.</summary>
[Collection(IiexWorldCollection.Name)]
public class ForgePileWalkTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  private ItemStack Of(string code, float? heat = null) {
    var stack = new ItemStack(_world.World.GetItem(new AssetLocation(code))!);
    if (heat is { } t)
      stack.Collectible.SetTemperature(_world.World, stack, t);
    return stack;
  }

  private int Laid(ItemSlot forge, string code, int attempts) {
    int laid = 0;
    for (int i = 0; i < attempts; i++) {
      var held = new DummySlot(Of(code));
      if (ForgeAdmissionPatch.Lay(_world.World, held, forge))
        laid++;
    }
    return laid;
  }

  // Fails when the pile of an ingot is read as anything but 4: a fifth is taken or the fourth refused.
  [Fact]
  public void Four_ingots_pile_in_the_forge() {
    var forge = new DummySlot(Of("game:ingot-iron"));

    int laid = 0;
    for (int i = 0; i < 6; i++)
      if (
        ForgePile.TryMerge(
          _world.World,
          forge.Itemstack,
          new DummySlot(Of("game:ingot-iron"))
        )
      )
        laid++;

    Assert.Equal(3, laid);
    Assert.Equal(4, forge.Itemstack.StackSize);
  }

  // Fails when a stock bloom's pile is not 8: the units check or the cap reads another count.
  [Fact]
  public void Eight_stock_blooms_pile() {
    var forge = new DummySlot(Of("iiex:stock-bloom"));

    Assert.Equal(7, Laid(forge, "iiex:stock-bloom", 10));

    Assert.Equal(8, forge.Itemstack.StackSize);
  }

  // Fails when the merge compares codes alone: a gauge piece, a pile and a bloom are not one kind.
  [Fact]
  public void A_mixed_item_is_refused_and_stays_in_hand() {
    var forge = new DummySlot(Of("iiex:stock-bloom"));
    var held = new DummySlot(Of("iiex:stock-bloompile2"));

    Assert.False(ForgeAdmissionPatch.Lay(_world.World, held, forge));

    Assert.Equal(1, forge.Itemstack.StackSize);
    Assert.Equal(1, held.Itemstack.StackSize);
  }

  // Fails when the merge takes the held heat as the pile's, or weights by anything but the count.
  [Fact]
  public void The_pile_heat_is_the_mean_by_count() {
    var forge = new DummySlot(Of("iiex:stock-bloom", 900f));
    ForgeAdmissionPatch.Lay(
      _world.World,
      new DummySlot(Of("iiex:stock-bloom", 600f)),
      forge
    );
    ForgeAdmissionPatch.Lay(
      _world.World,
      new DummySlot(Of("iiex:stock-bloom", 300f)),
      forge
    );

    Assert.Equal(3, forge.Itemstack.StackSize);
    Assert.Equal(
      600f,
      forge.Itemstack.Collectible.GetTemperature(_world.World, forge.Itemstack),
      0
    );
  }

  // Fails when the shingle work item is allowed a second: it lies alone.
  [Fact]
  public void A_shingle_work_item_lies_alone() {
    var forge = new DummySlot(Of("iiex:shingleworkitem-iron"));

    Assert.Equal(0, Laid(forge, "iiex:shingleworkitem-iron", 3));
  }

  // Fails when the shingle work item is not admitted by code into an empty forge.
  [Fact]
  public void The_shingle_work_item_lies_in_an_empty_forge() {
    var forge = new DummySlot();
    var held = new DummySlot(Of("iiex:shingleworkitem-iron"));

    Assert.True(ForgeAdmissionPatch.Lay(_world.World, held, forge));

    Assert.Equal(
      "iiex:shingleworkitem-iron",
      forge.Itemstack.Collectible.Code.ToString()
    );
    Assert.Null(held.Itemstack);
  }

  // Fails when any other item is laid into an empty forge by this path, where vanilla decides.
  [Fact]
  public void An_empty_forge_is_left_to_vanilla_for_other_items() =>
    Assert.False(
      ForgeAdmissionPatch.Lay(
        _world.World,
        new DummySlot(Of("iiex:stock-bloom")),
        new DummySlot()
      )
    );

  // Fails when Lay merges ingots itself: vanilla's own merge is the one that runs for them.
  [Fact]
  public void Lay_leaves_ingots_to_vanilla() =>
    Assert.False(
      ForgeAdmissionPatch.Lay(
        _world.World,
        new DummySlot(Of("game:ingot-iron")),
        new DummySlot(Of("game:ingot-iron"))
      )
    );

  // Fails when the merge takes the whole stack from the hand (mutant: held.TakeOut(stack.StackSize) in TryMerge), or
  // when a non-bloom form stacks to one (mutant: StockItemDefinitions.Stock writes MaxStackSize 1 for it).
  [Fact]
  public void A_stack_of_bloom_piles_in_hand_lays_one_piece_on_the_pile() {
    var forge = new DummySlot(Of("iiex:stock-bloompile2"));
    ItemStack stack = Of("iiex:stock-bloompile2");
    Assert.True(stack.Collectible.MaxStackSize >= 3);
    stack.StackSize = 3;
    var held = new DummySlot(stack);

    Assert.True(ForgeAdmissionPatch.Lay(_world.World, held, forge));

    Assert.Equal(2, held.Itemstack.StackSize);
    Assert.Equal(2, forge.Itemstack.StackSize);
  }

  // Fails when a bar half is not in ForgePile's sizes (mutant: delete the Sizes row, then For is 0 and no second
  // lies) or its pile is not capped at the rod pile's four (mutant: drop the Math.Min in For, For is 16).
  [Theory]
  [InlineData("iiex:merchantbarhalf")]
  [InlineData("iiex:squarebarhalf")]
  public void Four_bar_halves_pile_and_no_more(string code) {
    var forge = new DummySlot(Of(code));

    Assert.Equal(3, Laid(forge, code, 10));

    Assert.Equal(4, forge.Itemstack.StackSize);
  }

  // Fails when a second piece is refused without a reason or with the wrong one: a full pile says full, another
  // kind says mixed, and a piece that would lie says nothing (mutant: swap the two returns in WhyNot).
  [Fact]
  public void A_piece_the_forge_will_not_take_says_why() {
    var half = Of("iiex:merchantbarhalf");
    half.StackSize = 4;
    var two = Of("iiex:merchantbarhalf");
    two.StackSize = 2;

    Assert.Equal(
      ForgePile.FullError,
      ForgePile.WhyNot(_world.World, half, Of("iiex:merchantbarhalf"))
    );
    Assert.Equal(
      ForgePile.MixedError,
      ForgePile.WhyNot(_world.World, two, Of("iiex:squarebarhalf"))
    );
    Assert.Null(
      ForgePile.WhyNot(_world.World, two, Of("iiex:merchantbarhalf"))
    );
    Assert.Null(
      ForgePile.WhyNot(
        _world.World,
        two,
        new ItemStack(
          _world.World.GetBlock(new AssetLocation("game:rock-granite"))!
        )
      )
    );
  }
}
