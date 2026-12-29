using System;
using System.Collections.Generic;
using System.IO;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Machines.Stock;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Where iiex's stock forms are read from: the copy in the dll for definitions, the loaded catalogue at
/// run time. Empties the process-wide registry, so it runs alone.</summary>
[Collection("MetalRegistry")]
public class StockFormLoadTests : IDisposable {
  public void Dispose() => ItemViewsCollection.Reseed();

  [Fact]
  public void The_dll_carries_the_shipped_file() {
    using var reader = new StreamReader(
      typeof(IiexStockForms).Assembly.GetManifestResourceStream(
        IiexStockForms.Resource
      )!
    );

    Assert.Equal(File.ReadAllText(StockFormSeeds.FilePath), reader.ReadToEnd());
  }

  [Theory]
  [InlineData("bloom")]
  [InlineData("merchantbar")]
  [InlineData("platebar")]
  [InlineData("pile2")]
  [InlineData("pile4")]
  [InlineData("rodpile")]
  [InlineData("bloompile2")]
  [InlineData("bloompilerod")]
  [InlineData("bloompile4")]
  [InlineData("squarebar")]
  [InlineData("smallsquare")]
  public void A_piece_saved_with_a_forms_name_reads_back(string name) {
    var world = new TestWorld();
    var stack = new ItemStack(world.RegisterItem("iiex:stock-" + name, 1500f));
    new WorkPiece(StockFormRegistry.Shared.All[name], 0.5f, 0f).ToStack(stack);

    WorkPiece? piece = WorkPiece.FromStack(stack);

    Assert.Equal(name, piece?.Form.Name);
    Assert.Equal(0.5f, piece!.Thickness);
  }

  // Fails when a client of a remote server loads no stock forms.
  [Fact]
  public void A_joined_client_reads_a_piece_by_the_forms_it_loads() {
    var world = new TestWorld();
    var file = Substitute.For<IAsset>();
    file.Location.Returns(
      new AssetLocation("iiex", "config/stockforms/iiex.json")
    );
    file.ToText().Returns(File.ReadAllText(StockFormSeeds.FilePath));
    var assets = Substitute.For<IAssetManager>();
    assets
      .GetMany(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<bool>())
      .Returns(call =>
        call.ArgAt<string>(0) == "config/stockforms/"
          ? [file]
          : new List<IAsset>()
      );
    ((ICoreAPI)world.ClientApi).Assets.Returns(assets);
    var stack = new ItemStack(world.RegisterItem("iiex:stock-bloom", 1500f));
    stack.Attributes.SetString("stockForm", "bloom");
    StockFormRegistry.Shared.Clear();

    new IndustryModule().AssetsFinalize(world.ClientApi);

    Assert.Equal("bloom", WorkPiece.FromStack(stack)?.Form.Name);
  }
}
