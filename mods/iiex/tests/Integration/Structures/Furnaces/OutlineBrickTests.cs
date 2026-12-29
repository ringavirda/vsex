using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Crucible;
using IronIndustryExpanded.Structures.Furnaces.Cupola;
using IronIndustryExpanded.Structures.Furnaces.Puddling;
using NSubstitute;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>The build outline of each furnace tints an empty brick cell as the brick its definition names.</summary>
public class OutlineBrickTests {
  private sealed class Tinted(int color) : Block {
    public override int GetColor(ICoreClientAPI capi, BlockPos pos) => color;
  }

  private sealed class Anchor : BlockEntityMultiblockStructure {
    protected override void UpdateStructureRotation() => SetStructureAngle(0);

    protected override string GetIncompleteMessage(int missingCount) => "";

    protected override string GetCompleteMessage() => "";
  }

  private static ExBlockDef Def(string furnace) =>
    furnace switch {
      "puddlinghearth" => BlockPuddlingHearth.Definitions("iiex").First(),
      "cupolahearth" => BlockCupolaHearth.Definitions("iiex").First(),
      "cupolatop" => BlockCupolaTop.Definitions("iiex").First(),
      "coldblasttop" => BlockColdBlastTop.Definitions("iiex").First(),
      "coldblasthearth" => BlockColdBlastHearth.Definitions("iiex").First(),
      _ => BlockCrucibleFurnaceCore.Definitions("iiex").First(),
    };

  // Each row: the furnace, a wanted code of its layout, a block the code takes, and the one the outline shows.
  public static TheoryData<string, string, string, string> Rows =>
    new()
    {
      {
        "puddlinghearth",
        IiexCodes.PuddlingRing,
        "iiex:hoopedbrick-thin-cream-n",
        "iiex:hoopedbrick-thin-red-n"
      },
      {
        "cupolahearth",
        IiexCodes.Hooped,
        "iiex:hoopedbrick-corner-cream-n",
        "iiex:hoopedbrick-corner-red-n"
      },
      {
        "cupolatop",
        IiexCodes.Hooped,
        "iiex:hoopedbrick-corner-cream-n",
        "iiex:hoopedbrick-corner-red-n"
      },
      {
        "coldblasttop",
        IiexCodes.Stack,
        "iiex:bandedbrick-plain-cream",
        "iiex:bandedbrick-plain-red"
      },
      {
        "coldblasthearth",
        IiexCodes.Stack,
        "iiex:bandedbrick-plain-red",
        "iiex:bandedbrick-plain-cream"
      },
      {
        "cruciblecore",
        "game:refractorybricks-good-tier*",
        "game:refractorybricks-good-tier1",
        "game:refractorybricks-good-tier3"
      },
    };

  // Fails when LaidVariant answers null, or the furnace's definition loses its multiblockOutlineVariant.
  [Theory]
  [MemberData(nameof(Rows))]
  public void An_empty_brick_cell_is_tinted_as_the_named_brick(
    string furnace,
    string wanted,
    string first,
    string named
  ) {
    var world = new TestWorld();
    world.World.Side.Returns(EnumAppSide.Server);
    var anchor = new Anchor {
      Pos = new BlockPos(0, 16, 0),
      Block = TestBlocks.Configure(
        new Tinted(0),
        "iiex:furnace-" + furnace + "-n",
        1,
        ("side", "north"),
        ("tier", "tier3")
      ),
    };
    world.Place(anchor.Pos, anchor.Block, anchor);
    world.Attach(anchor);
    world.Register(TestBlocks.Configure(new Tinted(0x112233), first, 8));
    world.Register(TestBlocks.Configure(new Tinted(0x445566), named, 9));
    StructureRig rig = StructureRig.Around(world, anchor, Def(furnace));
    BlockPos cell = rig.Cells.First(c => c.Wanted == wanted).Pos;

    var outline = anchor.IncompleteOutline();

    Assert.Equal(
      ProjectionColors.Of(0x445566),
      outline.First(c => c.At.Equals(cell)).Color
    );
  }
}
