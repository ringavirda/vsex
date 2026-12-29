using System;
using System.Linq;
using IronIndustryExpanded.BlockStructures.OreProcessing;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The bedding floor beside the ore mods that take vanilla's crushed iron out of the iron ore
/// role: new clicks and the layers an old world saved.</summary>
[Collection(ItemViewsCollection.Name)]
public sealed class BeddingFloorOtherModTests : IDisposable {
  private static readonly Vec3d Here = new(64.5, 111, 64.5);

  public void Dispose() => OtherModIronTests.RestoreRoles();

  // An item outside the stored families that crushes to crushed iron, as an iron ingot does beside
  // Expanded Matter.
  private static Item Ingot(BeddingFloorRig rig) {
    Item ingot = rig.Stock("game:ingot-iron");
    ingot.CrushingProps = new CrushingProperties {
      CrushedStack = new JsonItemStack {
        Type = EnumItemClass.Item,
        Code = new AssetLocation("game:crushed-iron"),
      },
    };
    return ingot;
  }

  private static TreeAttribute Saved(BeddingFloorRig rig) {
    var tree = new TreeAttribute();
    rig.Be.ToTreeAttributes(tree);
    return tree;
  }

  private static string Refused(BeddingFloorRig rig, Item item) {
    BeddingFloorRig.Hands hands = rig.Player(item, 5, shift: true);

    rig.Click(0, 0, hands.Player);

    Assert.Equal(5, hands.Held.StackSize);
    return Assert.Single(hands.Errors).Code;
  }

  // Fails when an ore mod leaves vanilla's crushed iron an ore.
  [Theory]
  [InlineData("em")]
  [InlineData("industrialstory")]
  public void An_empty_bed_refuses_crushed_iron_beside_an_ore_mod(string mod) {
    OtherModIronTests.LoadShippedRoles(mod);
    var rig = new BeddingFloorRig();

    Assert.Equal("iiex-beddingfloor-takes-empty", Refused(rig, rig.Ore));
    Assert.True(rig.Be.Bed.IsEmpty);
  }

  // Fails when a load drops a layer of crushed iron, when a saved layer is read by the roles at hand instead
  // of its stored role, or when the bed still takes more of it.
  [Fact]
  public void A_saved_burden_bed_keeps_and_works_its_crushed_iron() {
    var old = new BeddingFloorRig();
    old.Lay(old.Lime, 60);
    old.Lay(old.Ore, 180);
    TreeAttribute tree = Saved(old);
    OtherModIronTests.LoadShippedRoles("em");
    var rig = new BeddingFloorRig();

    rig.Be.FromTreeAttributes(tree, rig.World.World);

    Assert.Equal(old.Be.Bed.Layers, rig.Be.Bed.Layers);
    Assert.Equal("iiex-beddingfloor-takes-burden", Refused(rig, rig.Ore));
    Assert.Equal(240, rig.Be.Bed.Total);
    ItemStack back = rig.Be.TryTakeBack()!;
    Assert.Equal("game:crushed-iron", back.Collectible.Code.ToString());
    Assert.True(rig.Be.TryDig(Here));
    Assert.NotEmpty(rig.World.Drops);
    Assert.All(
      rig.World.Drops,
      d => Assert.Equal("iiex:burden", d.Collectible.Code.ToString())
    );
  }

  // Fails when a lump bed still stores what crushes to vanilla's crushed iron beside an ore mod, or loses a
  // saved layer of it.
  [Fact]
  public void A_saved_lump_bed_keeps_its_ingots_and_takes_no_more() {
    var old = new BeddingFloorRig();
    old.Lay(old.Stock("iiex:ore-ironstone"), 10);
    old.Lay(Ingot(old), 7);
    Assert.Equal(2, old.Be.Bed.Layers.Count);
    TreeAttribute tree = Saved(old);
    OtherModIronTests.LoadShippedRoles("em");
    var rig = new BeddingFloorRig();
    rig.Stock("iiex:ore-ironstone");
    Item ingot = Ingot(rig);

    rig.Be.FromTreeAttributes(tree, rig.World.World);

    Assert.Equal(old.Be.Bed.Layers, rig.Be.Bed.Layers);
    Assert.Equal("iiex-beddingfloor-takes-lumps", Refused(rig, ingot));
    Assert.Equal("iiex-beddingfloor-takes-lumps", Refused(rig, rig.Ore));
    Assert.Equal(17, rig.Be.Bed.Total);
    ItemStack back = rig.Be.TryTakeBack()!;
    Assert.Equal("game:ingot-iron", back.Collectible.Code.ToString());
    Assert.Equal(7, back.StackSize);
  }
}
