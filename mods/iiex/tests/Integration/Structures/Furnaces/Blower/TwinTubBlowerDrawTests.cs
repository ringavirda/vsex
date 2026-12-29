using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Motion;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.Blocks;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The twin-tub blower as a client draws it after the server pays its stages: the stage's elements, and
/// the bellows' own line on the hud control.</summary>
[Collection(IiexWorldCollection.Name)]
public class TwinTubBlowerDrawTests(IiexWorld shared) : IClassFixture<IiexWorld> {
  private readonly TestWorld _world = shared.World;

  private ClientTwin Stand() {
    Block block = _world.World.GetBlock(
      new AssetLocation("iiex:furnace-twintubblower-n")
    );
    var blower = new BlockEntityTwinTubMPBlower();
    blower.CreateBehaviors(block, _world.World);
    _world.Place(shared.Cell(), block, blower);
    _world.Initialize(blower);
    return ClientTwin.Stand(_world, blower)[0];
  }

  private static void Pay(ClientTwin twin, int stage) {
    var tree = new TreeAttribute();
    twin.Server.ToTreeAttributes(tree);
    tree.SetInt("currentStage", stage);
    tree.RemoveAttribute("currentStageName");
    twin.Server.FromTreeAttributes(tree, twin.Server.Api.World);
    twin.Server.MarkDirty();
    Assert.True(twin.Sync());
  }

  private string Hud(ClientTwin twin) {
    IPlayer player = _world.Player("looker").Player;
    player.CurrentBlockSelection.Returns(
      new BlockSelection { Position = twin.Twin.Pos }
    );
    var text = new StringBuilder();
    twin.Twin.GetBlockInfo(player, text);
    return text.ToString();
  }

  // Fails when the client keeps drawing the stage it loaded at: the twin's elements stay those of stage 0.
  [Fact]
  public void A_stage_paid_on_the_server_draws_on_the_client() {
    ClientTwin twin = Stand();
    var shown = twin.Twin.GetBehavior<ExRightClickConstructable>()!;
    string[] before = [.. shown.shape.SelectiveElements ?? []];

    int last =
      (
        (ExRightClickConstruction)
          ReflectionHelpers.GetField(
            twin.Server.GetBehavior<ExRightClickConstructable>()!,
            "rcc"
          )!
      )
        .Stages
        .Length - 1;
    Pay(twin, last);

    string[] after = [.. shown.shape.SelectiveElements ?? []];
    Assert.True(after.Length > before.Length, string.Join(",", before));
    Assert.True(shown.IsComplete);
  }

  // Fails when the hud line is skipped on the client: a finished blower's readout carries no bellows line.
  [Fact]
  public void A_finished_blower_shows_its_own_line_on_the_client() {
    ClientTwin twin = Stand();
    int last =
      (
        (ExRightClickConstruction)
          ReflectionHelpers.GetField(
            twin.Server.GetBehavior<ExRightClickConstructable>()!,
            "rcc"
          )!
      )
        .Stages
        .Length - 1;
    Pay(twin, last);

    string info = Hud(twin);

    Assert.True(
      info.Contains("blower-info-idle") || info.Contains("Bellows idle"),
      info
    );
  }

  // Fails when placing the blower parses its shape before the worker does, at Initialize or as the warm is asked.
  [Fact]
  public void A_placed_blower_parses_no_shape_on_the_main_thread() {
    Block block = _world.World.GetBlock(
      new AssetLocation("iiex:furnace-twintubblower-n")
    );
    var blower = new BlockEntityTwinTubMPBlower();
    blower.CreateBehaviors(block, _world.World);
    _world.Place(shared.Cell(), block, blower);
    _world.Initialize(blower);
    var cuts = new List<Action>();
    ICoreClientAPI capi = _world.ClientApi;
    // Meshes an earlier test still holds would be drawn without a cut.
    capi.ObjectCache.Remove("exlib-part-meshes");
    PartMeshes meshes = PartMeshes.Of(capi);
    Action<Action> run = meshes.Run;
    meshes.Run = cuts.Add;
    AssetLocation path = ExMeshCache.ShapePathOf(block);
    capi.ObjectCache.Remove("exlib:shape:" + path);
    ShapeMotion.ResetForWorld();
    try {
      ClientTwin.Stand(_world, blower);

      Assert.True(
        cuts.Count == 1,
        $"cuts {cuts.Count}, held {meshes.Count}, parsed {ExMeshCache.PeekShape(capi, path) != null}"
      );
      Assert.Null(ExMeshCache.PeekShape(capi, path));
    } finally {
      meshes.Run = run;
    }
  }

  // Fails when the shape is parsed for each stage composed: the second compose asks the asset again.
  [Fact]
  public void Composing_a_second_stage_parses_no_shape() {
    ClientTwin twin = Stand();
    twin.Twin.Api.ObjectCache.Remove(
      "exlib:shape:" + ExMeshCache.ShapePathOf(twin.Twin.Block)
    );
    var asset = Substitute.For<IAsset>();
    asset
      .ToObject<Shape>(Arg.Any<Newtonsoft.Json.JsonSerializerSettings>())
      .Returns(_ => new Shape { Elements = [] });
    twin.Twin.Api.Assets.TryGet(Arg.Any<AssetLocation>(), Arg.Any<bool>())
      .Returns(asset);
    string[] built = ["Drive/*"];
    ReflectionHelpers.Invoke(twin.Twin, "ComposeCounter", [built]);
    asset.ClearReceivedCalls();

    var composed = (string[]?)
      ReflectionHelpers.Invoke(twin.Twin, "ComposeCounter", [built]);

    Assert.Empty(composed!);
    asset
      .DidNotReceive()
      .ToObject<Shape>(Arg.Any<Newtonsoft.Json.JsonSerializerSettings>());
  }
}
