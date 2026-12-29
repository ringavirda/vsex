using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Boiler;
using IronIndustryExpanded.BlockStructures.Boiler.BlockEntities;
using IronIndustryExpanded.BlockStructures.Boiler.Blocks;
using Newtonsoft.Json.Linq;
using NSubstitute;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using Xunit;
using BlockEntityBoiler = IronIndustryExpanded.BlockStructures.Boiler.BlockEntityBoiler;

namespace IronIndustryExpanded.Tests;

/// <summary>The Cornish boiler as the one stage places it, against the plan it was built from.</summary>
public class CornishBoilerPlacedTests {
  private const string Code = "iiex:boilercornish-n";

  private static TestWorld StandPlaced() {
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
        BlockBoilerCornish.Definitions("iiex").Single(),
      }
    )
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        world.DefineBlock(def, variant);
    return world;
  }

  private static (
    TestWorld World,
    TestPlayer Player,
    BlockPos Pos,
    BlockBoilerCornish Block
  ) Place() {
    TestWorld world = StandPlaced();
    var pos = new BlockPos(64, 64, 64);
    TestPlayer player = TestPlayer.Create(world);
    player.Entity.LocalEyePos.Returns(new Vec3d());
    player.Entity.Pos.SetPos(pos.X + 0.5, pos.Y + 0.5, pos.Z + 3.5);
    var block = (BlockBoilerCornish)
      world.World.GetBlock(new AssetLocation(Code));
    string failure = "";
    Assert.True(
      block.TryPlaceBlock(
        world.World,
        player.Player,
        new ItemStack(block),
        new BlockSelection {
          Position = pos.Copy(),
          Face = BlockFacing.UP,
          HitPosition = new Vec3d(0.5, 1, 0.5),
        },
        ref failure
      ),
      failure
    );
    return (world, player, pos, (BlockBoilerCornish)world.GetBlock(pos));
  }

  private static string[] PortCells(JToken attributes) =>
    [
      .. attributes["fillerOffsets"]!
        .OfType<JObject>()
        .Where(c => c["portFace"] != null)
        .Select(c => $"{c["x"]},{c["y"]},{c["z"]} {c["portFace"]}")
        .OrderBy(c => c),
    ];

  // Fails when the placed boiler does not count as finished, its valve seat's fitting follows the wrong state, or
  // the hatch hold and the firing hold stop working.
  [Fact]
  public void A_placed_boiler_is_finished_draws_its_seat_and_fires() {
    var (world, player, pos, block) = Place();
    var be = (BlockEntityBoilerCornish)world.GetBlockEntity(pos)!;

    Assert.True(be.IsConstructed);
    Assert.Contains(
      BlockEntityBoiler.SafetyValveBlankElements,
      be.DrawnElements()!
    );
    Assert.DoesNotContain(
      BlockEntityBoiler.SafetyValveElements,
      be.DrawnElements()!
    );

    ItemStack valve = new(world.RegisterItem("iiex:safetyvalve"));
    Assert.True(player.Interact(block.SafetyValveWorldPos(pos), valve));
    Assert.True(be.SafetyValveFitted);
    Assert.Contains(BlockEntityBoiler.SafetyValveElements, be.DrawnElements()!);
    Assert.DoesNotContain(
      BlockEntityBoiler.SafetyValveBlankElements,
      be.DrawnElements()!
    );

    BlockPos hatch = block.MainHatchWorldPos(pos);
    player.Interact(hatch, held: null, seconds: 1f);
    Assert.True(be.MainHatchOpen);

    Item coal = world.RegisterItem("game:ore-bituminouscoal");
    coal.CombustibleProps = new CombustibleProperties {
      BurnTemperature = 1200,
      BurnDuration = 40f,
    };
    player.Interact(hatch, new ItemStack(coal, 16));
    Assert.True(be.Bed!.Units > 0);

    player.Interact(hatch, held: null, seconds: 1f);
    Assert.True((bool)ReflectionHelpers.GetField(be, "_lit")!);
  }
}
