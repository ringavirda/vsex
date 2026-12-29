using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Networks.Molten.Canals;
using IronIndustryExpanded.Networks.Molten.Ladles;
using IronIndustryExpanded.Networks.Molten.Puddles;
using IronIndustryExpanded.Structures.Casting.Beds;
using IronIndustryExpanded.Structures.Furnaces.Tapping;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The burn of standing on iiex's molten holders: every holder block carries exlib's
/// <see cref="BlockBehaviorMoltenBurn"/>, the ladle and tap report the hottest metal they
/// hold including what is parked, and the puddle burns through <see cref="MoltenBurn"/>.</summary>
public class MoltenBurnHoldersTests {
  private const string Iron = "game:ingot-iron";

  private static TestWorld NewWorld() {
    var world = new TestWorld();
    world.RegisterItem(Iron, 1500f);
    return world;
  }

  private static ItemStack Metal(TestWorld world, float temp) =>
    MoltenMetal.CreateStack(world.World, Iron, temp)!;

  private static IEnumerable<ExBlockDef> HolderDefinitions() =>
    new IEnumerable<ExBlockDef>[]
    {
      BlockMoltenCanal.Definitions("iiex"),
      BlockMoltenCanalStart.Definitions("iiex"),
      BlockMoltenCanalTap.Definitions("iiex"),
      BlockMoltenCanalSlopeRunner.Definitions("iiex"),
      BlockShankLadle.Definitions("iiex"),
      BlockMoltenPuddle.Definitions("iiex"),
      BlockSandCastingBed.Definitions("iiex"),
      BlockSandCastingFloorFlask.Definitions("iiex"),
      BlockSandCastingSmallFlask.Definitions("iiex"),
      BlockSandCastingLongFlask.Definitions("iiex"),
      BlockHearthMetal.Definitions("iiex"),
    }.SelectMany(d => d);

  // Fails when the scan skips a holder iiex declares: the canal family and the ladle by their block
  // entity classes, the puddle, beds, flasks and hearth metal by the cells they host.
  [Fact]
  public void Burn_EveryMoltenHolderCarriesIt() {
    var world = new TestWorld();
    world.RegisterClasses(
      typeof(BlockStructureFiller).Assembly,
      typeof(IndustryModule).Assembly,
      typeof(IronIndustryExpandedModSystem).Assembly
    );
    // The vanilla behaviours the definitions name are not registered here.
    world.Log.Expect(EnumLogType.Warning, "Block or Collectible behavior");
    var defined = new List<Block>();
    foreach (
      ExBlockDef def in HolderDefinitions()
        .Append(
          ExDefinitions
            .DefinitionsOf(typeof(BlockStructureFiller), "exlib")
            .Single()
        )
    )
      foreach (DefinitionCodes.Registered variant in DefinitionCodes.Expand(def))
        defined.Add(world.DefineBlock(def, variant));

    MoltenHolders.Attach(world.Api);

    Assert.NotEmpty(defined);
    Assert.All(
      defined,
      block => Assert.NotNull(block.GetBehavior<BlockBehaviorMoltenBurn>())
    );
  }

  // Fails when the ladle reports the temperature of metal it does not hold, or none for metal it does.
  [Fact]
  public void The_ladle_reports_its_metal_hot_or_set() {
    var world = NewWorld();
    var ladle = new BlockEntityShankLadle {
      Pos = new BlockPos(0, 0, 0),
      Block = TestBlocks.Configure(
        new Block(),
        "iiex:molten-shankladle-riveted-dried-n",
        50
      ),
    };
    world.Attach(ladle);
    Assert.Null(ladle.SurfaceTemperature);

    ladle.MetalContent = Metal(world, 900f);
    ladle.CurrentUnitAmount = 20;

    Assert.Equal(900f, ladle.SurfaceTemperature!.Value, 1);
  }

  // Fails when the tap reads only its own cell: a ladle or a mold parked under it then burns nobody.
  [Theory]
  [InlineData("ladle")]
  [InlineData("mold")]
  public void The_tap_reports_what_is_parked_under_it(string parked) {
    var world = NewWorld();
    var tap = new BlockEntityMoltenCanalTap {
      Pos = new BlockPos(0, 0, 0),
      Block = TestBlocks.Configure(
        new Block(),
        "iiex:moltencanaltap-ns",
        3,
        ("type", "tap")
      ),
    };
    world.Attach(tap);
    Assert.Null(tap.SurfaceTemperature);

    if (parked == "ladle") {
      tap.IsLadle = true;
      Vessels.Fill(tap, "_ladle", Metal(world, 900f), 20);
    } else {
      tap.IsMold = true;
      Vessels.Fill(tap, "_mold", Metal(world, 900f), 20);
    }

    Assert.Equal(900f, tap.SurfaceTemperature!.Value, 1);
  }
}
