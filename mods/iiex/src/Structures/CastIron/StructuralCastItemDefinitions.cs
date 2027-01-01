using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Structures.CastIron.Railings;
using IronIndustryExpanded.Structures.Crafting.CastAnvil;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.CastIron;

/// <summary>
/// Code-first itemtypes for the cast parts of the structural set, joined to brick at the grid.
/// </summary>
public class StructuralCastItemDefinitions : IExItemDefProvider {
  /// <summary>Units of cast iron in one chequer plate, for remelt/scrap maths and the pattern's capacity.</summary>
  public const int ChequerPlateUnits = 291;

  /// <summary>Units of cast iron in one casing plate, for remelt/scrap maths and the pattern's capacity.</summary>
  public const int CasingPlateUnits = 320;

  /// <summary>Units of cast iron in one wall box casting, for remelt/scrap maths and the pattern's capacity.</summary>
  public const int WallBoxUnits = 700;

  /// <summary>Units of cast iron in one grating block, for remelt/scrap maths and the pattern's capacity.</summary>
  public const int GratingUnits = 780;

  /// <summary>Units of cast iron in one railing stanchion, for remelt/scrap maths and the pattern's capacity.</summary>
  public const int StanchionUnits = 120;

  /// <summary>Units of cast iron in one newel post, for remelt/scrap maths and the pattern's capacity.</summary>
  public const int NewelUnits = 467;

  /// <summary>Units of cast iron in one beam, 452.4 vx3 of flanges and web at 2.5 u a vx3, for remelt/scrap maths and the pattern's capacity.</summary>
  public const int BeamUnits = 1131;

  /// <summary>Units of cast iron in one bearing block casting, the block and its cap apart, 433.7 vx3 at 2.5 u a vx3, for remelt/scrap maths and the pattern's capacity.</summary>
  public const int BearingBlockUnits = 1084;

  /// <summary>Units of cast iron in one main through-wall box frame, 352 vx3 at 2.5 u a vx3, for remelt/scrap maths and the pattern's capacity.</summary>
  public const int WallBoxMainUnits = 880;

  /// <summary>Units of cast iron in one buckstay length, 48 vx3 of web and flange at 2.5 u a vx3, for remelt/scrap maths and the pattern's capacity.</summary>
  public const int BuckstayUnits = 120;

  /// <summary>Units of cast iron in one grating stair, its grating and its two buckstay strings, for remelt/scrap maths.</summary>
  public const int GratingStairsUnits = GratingUnits + 2 * BuckstayUnits;

  /// <summary>Units of cast iron in one grate bar, 62 vx3 of knobs, top and web at 2.5 u a vx3, for remelt/scrap maths and the pattern's capacity.</summary>
  public const int GrateBarUnits = 155;

  /// <summary>Units of cast iron in one disengaging coupling box casting, 285.2 vx3 at 2.5 u a vx3, for remelt/scrap maths and the pattern's capacity.</summary>
  public const int CouplingBoxUnits = 713;

  /// <summary>Units of cast iron in one beam end plate, 112 vx3 at 2.5 u a vx3, for remelt/scrap maths and the pattern's capacity.</summary>
  public const int EndPlateUnits = 280;

  /// <summary>Units of cast iron in one round flange ring, 43.7 vx3 of 16-gon ring at 2.5 u a vx3, for remelt/scrap maths and the pattern's capacity.</summary>
  public const int FlangeRoundUnits = 110;

  /// <summary>Units of cast iron in one square flange ring, 55.6 vx3 at 2.5 u a vx3, for remelt/scrap maths and the pattern's capacity.</summary>
  public const int FlangeSquareUnits = 139;

  /// <summary>Units of cast iron in one round column base, 284.8 vx3 at 2.5 u a vx3, for remelt/scrap maths and the pattern's capacity.</summary>
  public const int ColumnRoundBaseUnits = 710;

  /// <summary>Units of cast iron in one round column shaft, 122.8 vx3 at 2.5 u a vx3, for remelt/scrap maths and the pattern's capacity.</summary>
  public const int ColumnRoundShaftUnits = 307;

  /// <summary>Units of cast iron in one round column head, 322.4 vx3 at 2.5 u a vx3, for remelt/scrap maths and the pattern's capacity.</summary>
  public const int ColumnRoundHeadUnits = 806;

  /// <summary>Units of cast iron in one square column base, 308.0 vx3 at 2.5 u a vx3, for remelt/scrap maths and the pattern's capacity.</summary>
  public const int ColumnSquareBaseUnits = 770;

  /// <summary>Units of cast iron in one square column shaft, 154.8 vx3 at 2.5 u a vx3, for remelt/scrap maths and the pattern's capacity.</summary>
  public const int ColumnSquareShaftUnits = 387;

  /// <summary>Units of cast iron in one square column head, 375.2 vx3 at 2.5 u a vx3, for remelt/scrap maths and the pattern's capacity.</summary>
  public const int ColumnSquareHeadUnits = 940;

  /// <summary>Units of cast iron in one bracket casting, 343.0 vx3 of back plate, top plate, web and stay at 2.5 u a vx3, for remelt/scrap maths and the pattern's capacity.</summary>
  public const int BracketUnits = 857;

  /// <summary>Units of cast iron in one placed beam, its beam and its two end plates, for remelt/scrap maths.</summary>
  public const int BeamAssemblyUnits = BeamUnits + 2 * EndPlateUnits;

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    LooseKits.Hidden([
      Cast(domain, "castplate-chequer", ChequerPlateUnits),
      Cast(domain, "castplate-casing", CasingPlateUnits),
      Cast(domain, "castbeam", BeamUnits).HiddenInHand(),
      Cast(domain, "castendplate", EndPlateUnits),
      Cast(domain, "castflange-round", FlangeRoundUnits),
      Cast(domain, "castflange-square", FlangeSquareUnits),
      Cast(domain, "castcolumn-round-base", ColumnRoundBaseUnits)
        .HiddenInHand(),
      Cast(domain, "castcolumn-round-shaft", ColumnRoundShaftUnits),
      Cast(domain, "castcolumn-round-head", ColumnRoundHeadUnits),
      Cast(domain, "castcolumn-square-base", ColumnSquareBaseUnits)
        .HiddenInHand(),
      Cast(domain, "castcolumn-square-shaft", ColumnSquareShaftUnits),
      Cast(domain, "castcolumn-square-head", ColumnSquareHeadUnits)
        .HiddenInHand(),
      Cast(domain, "castbracket", BracketUnits),
      Cast(domain, "castwallbox", WallBoxUnits),
      Cast(domain, "castbearingblock", BearingBlockUnits),
      Cast(domain, "cast-wallbox-main", WallBoxMainUnits),
      Cast(domain, "castcouplingbox", CouplingBoxUnits),
      Cast(domain, "caststanchion", StanchionUnits),
      Cast(domain, "castnewel", NewelUnits)
        .Class<ItemRailingPart>()
        .Views(ItemViewKind.Bar, guiRotation: SlotTurn),
      RailingItem(domain, "straight"),
      Cast(domain, "castbuckstay", BuckstayUnits),
      Cast(domain, "castgratebar", GrateBarUnits),
      RakingRailing(domain),
      AnvilBody(domain, RoughAnvilCode, "rough").HiddenInHand(),
    ]);

  /// <summary>The slot rotation of a block with no transform of its own, in degrees about x, y and z.</summary>
  private static readonly Vec3d SlotTurn = new(-22.6, -45.3, 180);

  /// <summary>The rough cast anvil body as it leaves the long flask, without a domain.</summary>
  public const string RoughAnvilCode = "castanvil-rough";

  /// <summary>A cast anvil body casting drawn on its state's shape under block/castanvil (rough, planed), worked at the bench into the unfaced anvil block.</summary>
  private static ExItemDef AnvilBody(
    string domain,
    string code,
    string state
  ) =>
    ExItemDef
      .Create(domain, code, $"stock/{code}")
      .Shape($"{domain}:block/castanvil/{state}")
      .GuiTransform(
        new {
          rotation = new {
            x = -40,
            y = -30,
            z = 0,
          },
          origin = new {
            x = 0.5,
            y = 0.5,
            z = 0.5,
          },
          scale = 1,
        }
      )
      .MaxStackSize(StackRule.Metal(BlockCastAnvil.CastingUnits))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", BlockCastAnvil.CastingUnits)
      .CreativeCommon("*");

  /// <summary>A stanchion and two rods worked into the railing a stair carries, used on a cast-iron stair.</summary>
  private static ExItemDef RakingRailing(string domain) =>
    ExItemDef
      .Create(domain, "castrailing-raking", "stock/castrailing-raking")
      .HiddenInHand()
      .Class<ItemCastIronRakingRailing>()
      .Shape("iiex:castiron/item/castrailing-raking")
      .Views(ItemViewKind.Bulk, guiRotation: SlotTurn)
      .MaxStackSize(16)
      .CreativeCommon("*");

  /// <summary>A railing a stanchion and its rods were worked into, placed into a railing cell.</summary>
  private static ExItemDef RailingItem(string domain, string type) =>
    Cast(domain, $"castiron-railing-{type}", StanchionUnits)
      .Class<ItemRailingPart>()
      .Shape($"iiex:castiron/railing-{type}")
      .Views(ItemViewKind.Plate, guiRotation: SlotTurn);

  private static ExItemDef Cast(string domain, string code, int units) =>
    ExItemDef
      .Create(domain, code, $"stock/{code}")
      .Shape($"iiex:castiron/item/{code}")
      .MaxStackSize(StackRule.Metal(units))
      .StorageFlags(257)
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", units)
      .CreativeCommon("*");
}
