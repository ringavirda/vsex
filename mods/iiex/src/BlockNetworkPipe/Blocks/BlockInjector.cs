using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockNetworkPipe.Blocks;

/// <summary>The Giffard injector: feeds a boiler above the pressure of the steam driving it. Placement only; the process is not built yet.</summary>
[BlockRegister]
public partial class BlockInjector
  : Block,
    IExBlockDefProvider,
    INetworkConnector {
  public string NetworkType => "pipe";

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(domain, "injector", "pipe/injector")
        .Class<BlockInjector>()
        .Material(EnumBlockMaterial.Metal)
        .MetalSounds()
        .MaxStackSize(1)
        .Handbook("injector-*")
        .Behavior("ExOrientable")
        .SideVariant()
        .SideOpaque(false)
        .LightAbsorption(0)
        .ShapeSpunPerOrientation("iiex:pipe/injector")
        .CreativeCommon("*-n"),
    ];

  private int Angle => ExOrientation.AngleFromSide(Variant["side"]);

  /// <summary>Cold water enters north, delivery leaves south, steam enters up; the overflow (down) carries no connector.</summary>
  public bool HasConnectorAt(BlockFacing face) =>
    face == BlockFacing.UP
    || face == ExOrientation.RotateFacing(BlockFacing.NORTH, Angle)
    || face == ExOrientation.RotateFacing(BlockFacing.SOUTH, Angle);
}
