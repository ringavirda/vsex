using System.IO;
using System.Linq;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The pieces of set iron as the cupola takes them.</summary>
[Collection(IiexWorldCollection.Name)]
public class SetIronItemTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  // Fails when a piece is left out of the scrap role in materialroles.json, or counts other units than its size.
  [Theory]
  [InlineData("iiex:metallump-pigiron", 75)]
  [InlineData("iiex:metallump-decarburizediron", 75)]
  [InlineData("iiex:metalchunk-pigiron", 25)]
  [InlineData("iiex:metalchunk-decarburizediron", 25)]
  [InlineData("iiex:metalbit-pigiron", 5)]
  [InlineData("iiex:metalbit-decarburizediron", 5)]
  public void The_cupola_takes_a_piece_at_its_units(string code, int units) {
    var item = _world.World.GetItem(new AssetLocation(code));
    Assert.NotNull(item);

    Assert.Equal(
      units,
      new BlockEntityCupolaFurnace().ChargeUnitsOf(new ItemStack(item))
    );
    Assert.Contains(
      JObject.Parse(
        File.ReadAllText(
          Path.Combine(RepoPaths.Assets("iiex"), "config", "materialroles.json")
        )
      )["materials"]!,
      m => (string?)m["role"] == "scrap" && (string?)m["code"] == code
    );
  }
}
