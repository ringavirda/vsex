using System.Collections.Generic;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Furnaces.Blocks;

/// <summary>The puddling furnace's roof: the arch over the grate, fire and flue bays and the dive down the
/// stack end, laid in brick on a timber centring that the last stage strikes. Six cells over the fire bridge.</summary>
[BlockRegister]
public partial class BlockPuddlingRoof
  : BlockFilledMegastructure,
    IExBlockDefProvider {
  /// <summary>Planks the strike returns; the centring is built of the part's own planks.</summary>
  public const int CentringPlanks = 3;

  /// <summary>Item the strike returns the centring planks as.</summary>
  public const string CentringPlank = "game:plank-oak";

  /// <summary>Offset of the roof's principal from the firebox's principal, both north-turned.</summary>
  public static readonly Vec3i SeatFromFirebox = new(1, 2, -1);

  /// <summary>Offset of the roof's principal from the hearth's principal, both north-turned.</summary>
  public static readonly Vec3i SeatFromHearth = new(-1, 2, -1);

  /// <summary>Whether <paramref name="held"/> is a roof and the cell across <paramref name="face"/> of
  /// <paramref name="cell"/> is its seat on the furnace part whose principal stands at
  /// <paramref name="principal"/>.</summary>
  /// <param name="held">The block the player holds.</param>
  /// <param name="principal">The furnace part's principal.</param>
  /// <param name="seat">The roof's seat from that part, north-turned: <see cref="SeatFromFirebox"/> or
  /// <see cref="SeatFromHearth"/>.</param>
  /// <param name="angle">The part's turn in degrees.</param>
  /// <param name="cell">A cell of the part.</param>
  /// <param name="face">The face of <paramref name="cell"/> the click lands on.</param>
  internal static bool SeatsAt(
    Block held,
    BlockPos principal,
    Vec3i seat,
    int angle,
    BlockPos cell,
    BlockFacing face
  ) {
    if (held is not BlockPuddlingRoof)
      return false;
    Vec3i off = ExOrientation.RotateOffset(seat.X, seat.Y, seat.Z, angle);
    return cell.AddCopy(face).Equals(principal.AddCopy(off.X, off.Y, off.Z));
  }

  #region Code-first definition

  private static ConstructionStage Courses(
    ConstructionStage s,
    string domain,
    int bricks,
    int stage
  ) =>
    s.RequireRefractory(domain, bricks, $"brick{stage}")
      .Require("game:mortar", 1, $"{domain}:rcc-ingredient-mortar")
      .Tool(StageTools.Trowel);

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(
          domain,
          BlockFurnaceCoreBase.FurnaceCode,
          "furnace/puddlingroof"
        )
        .Class<BlockPuddlingRoof>()
        .EntityClass<BlockEntityPuddlingRoof>()
        .Material(EnumBlockMaterial.Ceramic)
        .MaxStackSize(1)
        .HiddenInHand()
        .Behavior("MultiblockStructure")
        .Behavior("ExOrientable")
        .Behavior("BlockEntityInteract")
        .NoDrops()
        .Construction(c =>
          c.Stage("centring", _ => { })
            .Stage("first-course", s => Courses(s, domain, 5, 1))
            .Stage("second-course", s => Courses(s, domain, 6, 2))
            .Stage("third-course", s => Courses(s, domain, 4, 3))
            .Stage(
              "strike",
              s =>
                s.Tool(StageTools.Crowbar, sound: "game:sounds/block/planks")
                  .Returns(CentringPlank, CentringPlanks)
            )
        )
        // `type` names the family member; every furnace part shares the code `iiex:furnace`.
        .VariantGroup("type", "puddlingroof")
        .SideVariant()
        .Attribute("placed", new { front = "south", worked = false })
        .ShapeByTypePerOrientation("iiex:furnace/puddlingroof", 0)
        .ShapeSelectiveElements("Stage0/*", "Centring/*")
        .CreativeCommon("*-n")
        .HandbookPage("iiex-puddlingfurnace")
        .Layout("iiex:furnace/puddlingroof")
        // Five cells across the fire bridge, the flue and the abutment, and the throat below the last.
        .FillerOffsets(
          StructureFootprint
            .Layout(f =>
              f.Origin(-1, 0).Layer(-1, ". . . . #").Layer(0, "# 0 # # #")
            )
            .Derive(
              PuddlingFurnaceLayout.Draw,
              "iiex:furnace-puddlingroof",
              PuddlingFurnaceLayout.Parts
            )
        )
        .Replaceable(400)
        .Resistance(6f)
        .LightAbsorption(0)
        .SoundByTool(
          EnumTool.Pickaxe,
          "game:block/rock-hit-pickaxe",
          "game:block/rock-break-pickaxe"
        )
        .SolidNonOpaque(),
    ];

  #endregion

  #region Placement

  private static readonly (Vec3i Seat, string Part)[] SeatParts =
  [
    (SeatFromHearth, "furnace-puddlinghearth-"),
    (SeatFromFirebox, "furnace-puddlingfirebox-"),
  ];

  /// <summary>Over the seat of a hearth or firebox only the side of that furnace; elsewhere every side.</summary>
  public override bool StandAllowed(
    IWorldAccessor world,
    Block stand,
    BlockSelection placing
  ) {
    foreach (string side in new[] { "n", "e", "s", "w" }) {
      foreach ((Vec3i seat, string part) in SeatParts) {
        Vec3i off = ExOrientation.RotateOffset(
          seat.X,
          seat.Y,
          seat.Z,
          ExOrientation.AngleFromSide(side)
        );
        AssetLocation code = world
          .BlockAccessor.GetBlock(
            placing.Position.AddCopy(-off.X, -off.Y, -off.Z)
          )
          .Code;
        if (code.Domain == Code.Domain && code.Path == $"{part}{side}")
          return stand.Variant["side"] == side;
      }
    }
    return true;
  }

  #endregion
}
