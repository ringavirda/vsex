using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockNetworkEnergy.Blocks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockNetworkEnergy.BlockEntities;

/// <summary>
/// Block entity for a <see cref="Blocks.BlockShaftWallBox"/>: a main-size shaft cell whose orientation is the
/// box's axis, turning the shaft group of the box's shape on the angle of the run.
/// </summary>
[BlockEntityRegister]
public class BlockEntityShaftWallBox : BlockEntityCastIronShaft {
  public BlockEntityShaftWallBox() =>
    Behaviors.Add(new BEBehaviorTurningParts(this));

  protected override IReadOnlyList<TurningPart> EndParts(ICoreAPI api) {
    bool upright = Block is BlockShaftWallBox { Axis: EnumAxis.Y };
    return
    [
      new TurningPart(
        [.. ShaftEnds.Paths(api, Block, Ends).Where(Turns)],
        // A ud shaft cell turns about its local z under rotateX 90, which is the world's -y.
        Sign: upright ? -1 : 1,
        Axis: upright ? EnumAxis.Y : EnumAxis.Z
      ),
    ];
  }

  protected override string[] StillElements(ICoreAPI api) =>
    [.. ShaftEnds.Paths(api, Block, Ends).Where(p => Sheared || !Turns(p))];

  private static bool Turns(string path) => path.StartsWith("Shaft1/");

  public override void Initialize(ICoreAPI api) {
    if (api.World.BlockAccessor.GetBlock(Pos) is BlockShaftWallBox box)
      Orientation = box.Orientation;
    base.Initialize(api);
  }
}
