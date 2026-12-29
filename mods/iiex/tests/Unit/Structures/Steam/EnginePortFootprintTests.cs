using System.IO;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Testing;
using IronIndustryExpanded.BlockStructures.Engine.Blocks;
using Newtonsoft.Json.Linq;
using Vintagestory.API.MathTools;
using Xunit;

namespace IronIndustryExpanded.Tests;

/// <summary>Checks the declared <c>fillerOffsets</c> JSON and the layout plan for the steam port cell.</summary>
public class EnginePortFootprintTests {
  private static JObject PipePortCell(ExBlockDef def) {
    JArray offsets = (JArray)def.ToJson()["attributes"]!["fillerOffsets"]!;
    return offsets
      .Cast<JObject>()
      .Single(o => (string?)o["portNetwork"] == "pipe");
  }

  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void The_watt_engines_footprint_port_matches_its_steam_inlet(
    string side
  ) {
    var block = TestBlocks.Configure(
      new BlockEngineWatt { Attributes = ShippedAttributes.EngineWatt },
      $"iiex:enginewatt-{side}",
      1,
      ("side", side)
    );
    JObject portCell = PipePortCell(
      BlockEngineWatt.Definitions("iiex").Single()
    );

    var origin = new BlockPos(100, 100, 100);
    BlockPos inlet = block.SteamInletPos(origin);
    Assert.Equal(inlet.X - origin.X, (int)portCell["x"]!);
    Assert.Equal(inlet.Y - origin.Y, (int)portCell["y"]!);
    Assert.Equal(inlet.Z - origin.Z, (int)portCell["z"]!);

    string rotated = ExOrientation.RotateSideWord(
      (string)portCell["portFace"]!,
      block.StructureAngle
    );
    Assert.Equal(block.SteamInletFace.Code[..1], rotated);
  }

  /// <summary>The port cell of the Watt's def: its offset, face and network.</summary>
  private static JObject PortCell() =>
    DefinitionLayouts.Resolved(BlockEngineWatt.Definitions("iiex").Single())[
      "attributes"
    ]!["fillerOffsets"]!
      .Cast<JObject>()
      .Single(o => o["portFace"] != null);

  // Fails when the def's port or the block's steam inlet leaves the plan's port cell or face at a facing, such as
  // an inlet face left NORTH unturned.
  [Theory]
  [InlineData("n")]
  [InlineData("e")]
  [InlineData("s")]
  [InlineData("w")]
  public void The_watts_steam_inlet_is_its_plans_port_at_every_facing(
    string side
  ) {
    var block = TestBlocks.Configure(
      new BlockEngineWatt { Attributes = ShippedAttributes.EngineWatt },
      $"iiex:enginewatt-{side}",
      1,
      ("side", side)
    );
    JObject planned = PortCell();
    JObject declared = PipePortCell(
      BlockEngineWatt.Definitions("iiex").Single()
    );
    Assert.Equal(
      ((int)planned["x"]!, (int)planned["y"]!, (int)planned["z"]!),
      ((int)declared["x"]!, (int)declared["y"]!, (int)declared["z"]!)
    );
    Assert.Equal((string)planned["portFace"], (string?)declared["portFace"]);
    Assert.Equal(
      (string)planned["portNetwork"],
      (string?)declared["portNetwork"]
    );

    var origin = new BlockPos(100, 100, 100);
    Vec3i turned = ExOrientation.RotateOffset(
      (int)planned["x"]!,
      (int)planned["y"]!,
      (int)planned["z"]!,
      block.StructureAngle
    );
    Assert.Equal(origin.AddCopy(turned), block.SteamInletPos(origin));
    Assert.Equal(
      ExOrientation.RotateSideWord(
        (string)planned["portFace"]!,
        block.StructureAngle
      ),
      block.SteamInletFace.Code[..1]
    );
  }
}
