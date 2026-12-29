using System.Collections.Generic;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.Puddling;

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

  /// <summary>Offset of the roof's principal from the firebox's principal, both of the drawn hand and north-turned.</summary>
  public static readonly Vec3i SeatFromFirebox = new(1, 2, -1);

  /// <summary>Offset of the roof's principal from the hearth's principal, both of the drawn hand and north-turned.</summary>
  public static readonly Vec3i SeatFromHearth = new(-1, 2, -1);

  /// <summary>Whether <paramref name="held"/> is a roof and the cell across <paramref name="face"/> of
  /// <paramref name="cell"/> is its seat on the furnace part whose principal stands at
  /// <paramref name="principal"/>.</summary>
  /// <param name="held">The block the player holds.</param>
  /// <param name="principal">The furnace part's principal.</param>
  /// <param name="seat">The roof's seat from that part, in the drawn frame: <see cref="SeatFromFirebox"/> or
  /// <see cref="SeatFromHearth"/>.</param>
  /// <param name="frame">The part's side and hand.</param>
  /// <param name="cell">A cell of the part.</param>
  /// <param name="face">The face of <paramref name="cell"/> the click lands on.</param>
  internal static bool SeatsAt(
    Block held,
    BlockPos principal,
    Vec3i seat,
    PuddlingFrame frame,
    BlockPos cell,
    BlockFacing face
  ) =>
    held is BlockPuddlingRoof
    && cell.AddCopy(face).Equals(frame.At(principal, seat));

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

  // The drawn hand alone; PuddlingMirrorDefinitions gives the mirrored one.
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [Hand(domain, mirrored: false)];

  /// <summary>The part's definition in one hand.</summary>
  internal static ExBlockDef Hand(string domain, bool mirrored) {
    string type = PuddlingFrame.TypeOf("puddlingroof", mirrored);
    ExBlockDef def = ExBlockDef
      .Create(domain, BlockFurnaceCoreBase.FurnaceCode, "furnace/" + type)
      .Class<BlockPuddlingRoof>()
      .EntityClass<BlockEntityPuddlingRoof>()
      .Material(EnumBlockMaterial.Ceramic)
      .MaxStackSize(1)
      .HiddenInHand()
      .Behavior("MultiblockStructure")
      .Behavior("ExOrientable")
      .BothHands("puddlingroof")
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
      .VariantGroup("type", type)
      .SideVariant()
      .Attribute("placed", new { front = "south", worked = false })
      .ShapeByTypePerOrientation("iiex:furnace/" + type, 0)
      .ShapeSelectiveElements("Stage0/*", "Centring/*");
    if (mirrored)
      def.Handbook("furnace-puddlingroof-*");
    else
      def.CreativeCommon("*-n");
    return def.HandbookPage("iiex-puddlingfurnace")
      .Layout("iiex:furnace/" + type)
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
          .InHand(mirrored)
      )
      .Replaceable(400)
      .Resistance(6f)
      .LightAbsorption(0)
      .SoundByTool(
        EnumTool.Pickaxe,
        "game:block/rock-hit-pickaxe",
        "game:block/rock-break-pickaxe"
      )
      .SolidNonOpaque();
  }

  #endregion

  #region Placement

  /// <summary>At its seat on another standing part of the furnace only that part's side and hand; elsewhere every
  /// one.</summary>
  public override bool StandAllowed(
    IWorldAccessor world,
    Block stand,
    BlockSelection placing
  ) => PuddlingSeats.Allows(world, stand, placing.Position);

  #endregion
}
