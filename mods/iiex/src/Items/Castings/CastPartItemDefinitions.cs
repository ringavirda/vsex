using System.Collections.Generic;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Structures.Crafting.CastAnvil;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Chimney;
using IronIndustryExpanded.Structures.Machines.BellyHelve;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Items.Castings;

/// <summary>
/// Code-first itemtypes for the cast-iron parts that leave a sand casting cell: the normal flywheel's
/// three castings and the large one's six, the puddling hearth's two cast sides, the belly helve's six castings, the breast wheel's eleven castings, the ladle support's launder, the flywheel's sole,
/// the hand wheel, the cast shank ladle bowl, the calcining kiln's six castings, the riveted valve's frame and gate and the cast valve's body, each as it leaves the pour; the body also with its seat turned.
/// </summary>
public class CastPartItemDefinitions : IExItemDefProvider {
  /// <summary>Units of cast iron in one canal plate, at 2.5 u a voxel cubed of its 48 voxel drawing.</summary>
  public const int CanalPlateUnits = 120;

  /// <summary>Units of iron in one forged canal plate: one ingot, its whole plan of one layer.</summary>
  public const int ForgedCanalPlateUnits = 100;

  /// <summary>The forged canal plate's code, without a domain.</summary>
  public const string ForgedCanalPlateCode = "canalplateforged";

  /// <summary>Units of cast iron a cast shank ladle bowl is worth (= its casting capacity), for remelt/scrap.</summary>
  public const int CastShankLadleUnits = 700;

  /// <summary>Units of cast iron in a flywheel standard with its cap beside it and the sole casting, as poured together, the sum of the two at 2.5 u a voxel cubed.</summary>
  public const int FlywheelStandardSoleUnits = 3465;

  /// <summary>Units of cast iron in a flywheel boss with its eight sockets, at 2.5 u a voxel cubed of its 464.8 voxel drawing.</summary>
  public const int FlywheelBossUnits = 1162;

  /// <summary>Units of cast iron in a flywheel spoke, an arm with its eighth of the rim, at 2.5 u a voxel cubed of its 556.0 voxel drawing.</summary>
  public const int FlywheelSpokeUnits = 1390;

  /// <summary>Units of cast iron in a large flywheel pedestal with its cap beside it, at 2.5 u a voxel cubed of its 1434.0 voxel drawing.</summary>
  public const int FlywheelLargePedestalUnits = 3585;

  /// <summary>Units of cast iron in a large flywheel bearer, a half bearer, at 2.5 u a voxel cubed of its 808.0 voxel drawing.</summary>
  public const int FlywheelLargeBearerUnits = 2020;

  /// <summary>Units of cast iron in a large flywheel end frame with its two halves, at 2.5 u a voxel cubed of its 1046.0 voxel drawing.</summary>
  public const int FlywheelLargeEndframeUnits = 2615;

  /// <summary>Units of cast iron in a large flywheel arm, at 2.5 u a voxel cubed of its 605.0 voxel drawing.</summary>
  public const int FlywheelLargeArmUnits = 1512;

  /// <summary>Units of cast iron in a large flywheel rim segment, an eighth of the rim, at 2.5 u a voxel cubed of its 2023.5 voxel drawing.</summary>
  public const int FlywheelLargeRimUnits = 5059;

  /// <summary>Units of cast iron in the large flywheel boss with its eight sockets, at 2.5 u a voxel cubed of its 1951.6 voxel drawing.</summary>
  public const int FlywheelLargeBossUnits = 4879;

  /// <summary>Units of cast iron in the puddling hearth's kit: the back rim, the front rim with its tap notch and three
  /// trestles, 787.4625 vx3 at 2.5 u a voxel cubed.</summary>
  public const int PuddlingHearthSidesUnits = 1969;

  /// <summary>Units of cast iron in the puddling chimney top's kit: the four mitred plates with their rim and joint
  /// lugs and the damper bracket, 272 vx3 at 2.5 u a voxel cubed.</summary>
  public const int PuddlingChimneyTopUnits = 681;

  /// <summary>Units of cast iron in the belly helve's stock casting, the block the machine stands on.</summary>
  public const int BellyHelveStockUnits = 2775;

  /// <summary>Units of cast iron in the belly helve casting, as it leaves the pour with the head solid.</summary>
  public const int BellyHelveHelveUnits = 2302;

  /// <summary>Units of cast iron in one belly helve standard casting, the A-frame with its cap beside it.</summary>
  public const int BellyHelveStandardUnits = 502;

  /// <summary>Units of cast iron in the belly helve's cam ring casting, the eye cored under size.</summary>
  public const int BellyHelveCamringUnits = 583;

  /// <summary>Units of cast iron in the belly helve's prop stand casting: the sole, two cheeks, pin and stop pin.</summary>
  public const int BellyHelvePropStandUnits = 233;

  /// <summary>Units of cast iron in the belly helve's anvil casting, as poured with the pad's seat still solid.</summary>
  public const int BellyHelveAnvilUnits = 3008;

  /// <summary>Units of cast iron in one ladle standard casting, at 2.5 u a voxel cubed of its 415.6 voxel drawing: the A-frame on its sole with the forked head.</summary>
  public const int LadleStandardUnits = 1039;

  /// <summary>Units of cast iron in one ladle support trestle casting, at 2.5 u a voxel cubed of its 539.6 voxel drawing: the A-frame on its sole with the forked head.</summary>
  public const int LadleSupportStandardUnits = 1349;

  /// <summary>Units of cast iron in the normal wheel shroud, a plain 12 degree segment of the far side, at 2.5 u a voxel cubed of its drawing.</summary>
  public const int BreastWheelShroudUnits = 472;

  /// <summary>Units of cast iron in the normal wheel ring shroud, the gear side segment with the ring cast on as a plain band, at 2.5 u a voxel cubed of its drawing.</summary>
  public const int BreastWheelRingShroudUnits = 1036;

  /// <summary>Units of cast iron in the normal wheel pentrough beam, at 2.5 u a voxel cubed of its drawing.</summary>
  public const int BreastWheelBeamUnits = 58;

  /// <summary>Units of cast iron in the normal wheel shuttle, the plate band with its two rack bars, at 2.5 u a voxel cubed of its drawing.</summary>
  public const int BreastWheelShuttleUnits = 282;

  /// <summary>Units of cast iron in the large wheel shroud, at 2.5 u a voxel cubed of its drawing.</summary>
  public const int BreastWheelLargeShroudUnits = 461;

  /// <summary>Units of cast iron in the large wheel ring shroud, at 2.5 u a voxel cubed of its drawing.</summary>
  public const int BreastWheelLargeRingShroudUnits = 1534;

  /// <summary>Units of cast iron in the large wheel pentrough beam, at 2.5 u a voxel cubed of its drawing.</summary>
  public const int BreastWheelLargeBeamUnits = 59;

  /// <summary>Units of cast iron in the large wheel shuttle, the plate band with its two rack bars, at 2.5 u a voxel cubed of its drawing.</summary>
  public const int BreastWheelLargeShuttleUnits = 694;

  /// <summary>Units of cast iron in the large wheel middle ring segment, at 2.5 u a voxel cubed of its drawing.</summary>
  public const int BreastWheelLargeMiddleRingUnits = 198;

  /// <summary>Units of cast iron in the large wheel stays, twelve on their runner, at 2.5 u a voxel cubed of its drawing.</summary>
  public const int BreastWheelLargeStaysUnits = 112;

  /// <summary>Units of cast iron in a breast wheel centre, the boss with its bore, at 2.5 u a voxel cubed of its 175.6 voxel drawing.</summary>
  public const int BreastWheelCentreUnits = 439;

  /// <summary>Units of cast iron in the ladle support's launder casting, the trough, at 2.5 u a voxel cubed of its 131.0 voxel drawing.</summary>
  public const int LadleSupportLaunderUnits = 328;

  /// <summary>Units of cast iron in the hand wheel, at 2.5 u a voxel cubed of its drawing.</summary>
  public const int HandWheelUnits = 35;

  /// <summary>Units of cast iron in the riveted valve's gate frame, at 2.5 u a voxel cubed of its 149.2 voxel drawing.</summary>
  public const int ValveFrameUnits = 373;

  /// <summary>Units of cast iron in the riveted valve's gate, at 2.5 u a voxel cubed of its 16.8 voxel drawing.</summary>
  public const int ValveGateUnits = 42;

  /// <summary>Units of cast iron in the cast valve's body with its bonnet as poured, 511.4 vx3 at 2.5 u a vx3, rounded to 5 u.</summary>
  public const int ValveBodyMainUnits = 1280;

  /// <summary>Units of cast iron in the cast valve's body with its seat turned.</summary>
  public const int ValveBodyMainTurnedUnits = ValveBodyMainUnits - 10;

  /// <summary>Units of cast iron in the cast pipe cap, at 2.5 u a voxel cubed of its 49.6 voxel drawing.</summary>
  public const int PipeCapCastUnits = 124;

  /// <summary>Units of cast iron in a cast main straight pipe, at 2.5 u a voxel cubed of its 297.5 voxel drawing, rounded to the mold ladder.</summary>
  public const int CastPipeStraightUnits = 750;

  /// <summary>Units of cast iron in a cast main bend, at 2.5 u a voxel cubed of its 261.2 voxel drawing, rounded to the mold ladder.</summary>
  public const int CastPipeBendUnits = 650;

  /// <summary>Units of cast iron in a cast main tee, one casting, at 2.5 u a voxel cubed of its 508.7 voxel drawing, rounded to the mold ladder.</summary>
  public const int CastPipeTjunctionUnits = 1250;

  /// <summary>Units of cast iron in a cast main cross, one casting, at 2.5 u a voxel cubed of its 579.6 voxel drawing, rounded to the mold ladder.</summary>
  public const int CastPipeXjunctionUnits = 1450;

  /// <summary>Units of cast iron in a cast main junction box, one casting, at 2.5 u a voxel cubed of its 714.5 voxel drawing, rounded to the mold ladder.</summary>
  public const int CastPipeJunctionUnits = 1800;

  /// <summary>Units of cast iron in a cast main corner, one casting, at 2.5 u a voxel cubed of its 505.2 voxel drawing, rounded to the mold ladder.</summary>
  public const int CastPipeCornerUnits = 1250;

  /// <summary>Units of cast iron in the calcining kiln's cone, poured solid, 4259.3 vx3 at 2.5 u a voxel cubed.</summary>
  public const int KilnConeUnits = 10650;

  /// <summary>Units of cast iron in the calcining kiln's pillar head, 1660.5 vx3 at 2.5 u a voxel cubed.</summary>
  public const int KilnHeadUnits = 4150;

  /// <summary>Units of cast iron in a kiln draw eye's frame, 1106.3 vx3 at 2.5 u a voxel cubed.</summary>
  public const int KilnEyeFrameUnits = 2765;

  /// <summary>Units of cast iron in a kiln draw eye's door with its register slide beside it, 117.1 vx3 at 2.5 u a voxel cubed.</summary>
  public const int KilnEyeDoorUnits = 295;

  /// <summary>Units of cast iron in the kiln ring's kit, a corner segment and a straight one, 325.2 vx3 at 2.5 u a voxel cubed.</summary>
  public const int KilnRingSegmentUnits = 815;

  /// <summary>Units of cast iron in one kiln floor plate, 202.2 vx3 at 2.5 u a voxel cubed.</summary>
  public const int KilnFloorPlateUnits = 505;

  /// <summary>Units of cast iron in the size 1 cast pulley, 341.6 vx3 of its drawing at 2.5 u a vx3.</summary>
  public const int CastPulley1Units = 854;

  /// <summary>Units of cast iron in one half of the size 2 cast pulley, 411.6 vx3 of its drawing at 2.5 u a vx3.</summary>
  public const int CastPulley2HalfUnits = 1029;

  /// <summary>Units of cast iron in the bolted size 2 cast pulley, the two halves' together.</summary>
  public const int CastPulley2Units = 2 * CastPulley2HalfUnits;

  /// <summary>Units of cast iron in the L16 line gear blank, 1092.8 vx3 of its drawing at 2.5 u a vx3.</summary>
  public const int CastLineGearBlank16Units = 2732;

  /// <summary>Units of cast iron in the L21 line gear blank, 1461.6 vx3 of its drawing at 2.5 u a vx3.</summary>
  public const int CastLineGearBlank21Units = 3654;

  /// <summary>Units of cast iron in the L11 line gear blank, 700.8 vx3 of its drawing at 2.5 u a vx3.</summary>
  public const int CastLineGearBlank11Units = 1752;

  /// <summary>Units of cast iron in the shear's jaw and drive soles as poured together, 888.3 vx3 at 2.5 u a vx3.</summary>
  public const int ShearSolePlatesUnits = 2220;

  /// <summary>Units of cast iron in the shear's blade and back standards, its two front pedestals and its two rest posts as poured together, 573.3 vx3 at 2.5 u a vx3.</summary>
  public const int ShearBladeStandardUnits = 1435;

  /// <summary>Units of cast iron in the shear's middle and back frames and the two ties between them as poured together, 445.2 vx3 at 2.5 u a vx3.</summary>
  public const int ShearSideFramesUnits = 1115;

  /// <summary>Units of cast iron in the shear's lever, its eccentric and the sleeve, plate, weight and fork of its clutch as poured together, 1004.5 vx3 at 2.5 u a vx3.</summary>
  public const int ShearLeverUnits = 2510;

  /// <summary>Units of cast iron in one section of the lathe's bed as poured, 1060.00 vx3 at 2.5 u a vx3; the bed takes five.</summary>
  public const int BedSectionUnits = 2650;

  /// <summary>Units of cast iron in the lathe's saddle with its apron as poured, 336.65 vx3 at 2.5 u a vx3.</summary>
  public const int LatheSaddleUnits = 840;

  /// <summary>Units of cast iron in the lathe's head base, front and rear standards and drive bracket as poured together, the sum of the four at 2.5 u a vx3.</summary>
  public const int LatheHeadstockUnits = 1415;

  /// <summary>Units of cast iron in the lathe's poppet with its clamp plate as poured, 284.50 vx3 at 2.5 u a vx3.</summary>
  public const int LathePoppetUnits = 710;

  /// <summary>Units of cast iron in the lathe's faceplate as poured, 136.25 vx3 at 2.5 u a vx3.</summary>
  public const int LatheFaceplateUnits = 340;

  /// <summary>Units of cast iron in the shaper's frame, the bed and the west cover as poured.</summary>
  public const int ShaperFrameUnits = 1918;

  /// <summary>Units of cast iron in the shaper's ways as poured.</summary>
  public const int ShaperWaysUnits = 743;

  /// <summary>Units of cast iron in the shaper's rocker as poured.</summary>
  public const int ShaperRockerUnits = 187;

  /// <summary>Units of cast iron in the shaper's ram as poured.</summary>
  public const int ShaperRamUnits = 1515;

  /// <summary>Units of cast iron in the shaper's toolhead swivel, slide and clapper as poured together, the sum of the three at 2.5 u a vx3.</summary>
  public const int ShaperToolheadUnits = 374;

  /// <summary>Units of cast iron in the shaper's standard as poured.</summary>
  public const int ShaperStandardUnits = 2514;

  /// <summary>Units of cast iron in the shaper's table as poured.</summary>
  public const int ShaperTableUnits = 1200;

  /// <summary>Units of cast iron in the drilling press's tie as poured.</summary>
  public const int DrillTieUnits = 109;

  /// <summary>Units of cast iron in the drilling press's column as poured.</summary>
  public const int DrillColumnUnits = 2283;

  /// <summary>Units of cast iron in the drilling press's table as poured.</summary>
  public const int DrillTableUnits = 1016;

  /// <summary>Units of cast iron in the drilling press's head as poured.</summary>
  public const int DrillHeadUnits = 1470;

  /// <summary>Units of cast iron in the drilling press's head frame and upper bearing as poured together, the sum of the two at 2.5 u a vx3.</summary>
  public const int DrillHeadFittingsUnits = 1370;

  /// <summary>Units of cast iron in the drilling press's sleeve as poured.</summary>
  public const int DrillSleeveUnits = 490;

  /// <summary>Units of cast iron in the drilling press's head cone as poured.</summary>
  public const int DrillHeadConeUnits = 633;

  /// <summary>Units of cast iron in the drilling press's base cone as poured.</summary>
  public const int DrillBaseConeUnits = 438;

  /// <summary>Units of cast iron in the drilling press's brackets as poured.</summary>
  public const int DrillBracketsUnits = 101;

  /// <summary>Units of cast iron in the lathe's swing plate and its two screw brackets as poured together, the sum of the three at 2.5 u a vx3.</summary>
  public const int LatheBracketsUnits = 205;

  /// <summary>Units of cast iron in the cross slide blank as poured, 123.60 vx3 at 2.5 u a vx3.</summary>
  public const int SlideUnits = 310;

  /// <summary>Units of cast iron in the rolling mill's bed as poured, 1580.55 vx3 at 2.5 u a vx3.</summary>
  public const int RollingMillBedUnits = 3950;

  /// <summary>Units of cast iron in one rolling mill standard as poured, the body and its cap, 1031.0 vx3 at 2.5 u a vx3, rounded to 5 u.</summary>
  public const int RollingMillStandardUnits = 2580;

  /// <summary>Units of cast iron in one rolling mill chock as poured, 132.0 vx3 at 2.5 u a vx3; the frame takes four.</summary>
  public const int RollingMillChockUnits = 330;

  /// <summary>Units of cast iron in the rolling mill's apron as poured with its rest bar, 583.24 vx3 at 2.5 u a vx3, rounded to 5 u.</summary>
  public const int RollingMillApronUnits = 1460;

  /// <summary>Units of cast iron in the rolling mill's pinion stand as poured, 377.74 vx3 at 2.5 u a vx3, rounded to 5 u.</summary>
  public const int RollingMillPinionStandUnits = 945;

  /// <summary>Units of cast iron in the nail machine's west, east and north walls as poured together, the sum of the three at 2.5 u a vx3.</summary>
  public const int NailMachineBaseWallsUnits = 2660;

  /// <summary>Units of cast iron in the nail machine's deck and south wall as poured together, the sum of both at 2.5 u a vx3.</summary>
  public const int NailMachineBaseDeckUnits = 1925;

  /// <summary>Units of cast iron in the nail machine's flywheel as poured whole, 141.92 vx3 at 2.5 u a vx3.</summary>
  public const int NailMachineWheelUnits = 355;

  /// <summary>Units of cast iron in the nail machine's cutter as poured, 56.00 vx3 at 2.5 u a vx3.</summary>
  public const int NailMachineCutterUnits = 140;

  /// <summary>Units of cast iron in the nail machine's ram lever with its toggle lever as poured, 2.00 vx3 at 2.5 u a vx3.</summary>
  public const int NailMachineRamLeverUnits = 5;

  /// <summary>Units of cast iron in the nail machine's heading ram with its jaw and grip slides as poured, 24.00 vx3 at 2.5 u a vx3.</summary>
  public const int NailMachineHeadingRamUnits = 60;

  /// <summary>Units of cast iron in the hollow fire's upright as poured, 73.69 vx3 at 2.5 u a vx3, rounded to 5 u.</summary>
  public const int HollowFireUprightUnits = 185;

  /// <summary>Units of cast iron in the hollow fire's fire plates, two, recess lintel and cleaning lintel as poured together, the sum of the four at 2.5 u a vx3.</summary>
  public const int HollowFireHearthPlatesUnits = 410;

  /// <summary>Units of cast iron in the hollow fire's lintel, fore plate, two brackets and the cleaning door's frame, leaf and shield as poured together, the sum of the seven at 2.5 u a vx3.</summary>
  public const int HollowFireFrameUnits = 630;

  /// <summary>Units of cast iron in the hollow fire's front plate and door guides as poured together, the sum of both at 2.5 u a vx3.</summary>
  public const int HollowFireFrontUnits = 1860;

  /// <summary>Units of cast iron in the hollow fire's roofplate as poured, 269.50 vx3 at 2.5 u a vx3, rounded to 5 u.</summary>
  public const int HollowFireRoofplateUnits = 675;

  /// <summary>Units of cast iron in the hollow fire's doorpost as poured, 47.47 vx3 at 2.5 u a vx3, rounded to 5 u.</summary>
  public const int HollowFireDoorpostUnits = 120;

  /// <summary>Units of cast iron in the hollow fire's stand pipe as poured, 534 measured at 2.5 u a vx3, rounded to 5 u.</summary>
  public const int HollowFireReducerUnits = 535;

  /// <summary>Units of cast iron in the cupola's tuyere as poured, 222.8 vx3 at 2.5 u a vx3.</summary>
  public const int TuyereUnits = 557;

  /// <summary>Iron plates riveted into one riveted tuyere.</summary>
  public const int RivetedTuyerePlates = 3;

  /// <summary>Rivets that fasten one riveted tuyere.</summary>
  public const int RivetedTuyereRivets = 12;

  /// <summary>Units of iron in the riveted tuyere: its plates at <see cref="Shingling.PlateUnits"/> and its rivets at
  /// <see cref="FastenerItemDefinitions.RivetUnits"/>, as a riveted pipe carries them.</summary>
  public const int RivetedTuyereUnits = (int)(
    RivetedTuyerePlates * Shingling.PlateUnits
    + RivetedTuyereRivets * FastenerItemDefinitions.RivetUnits
  );

  /// <summary>Units of cast iron in the hollow fire's nozzle and tuyere plate as poured, 257 measured at 2.5 u a vx3, rounded to 5 u.</summary>
  public const int HollowFireNozzleUnits = 255;

  /// <summary>Units of cast iron in the hollow fire's tueiron as poured, 74.59 vx3 at 2.5 u a vx3, rounded to 5 u.</summary>
  public const int HollowFireTueironUnits = 185;

  /// <summary>Units of cast iron in the hollow fire's blast valve and its disc as poured, 184 measured at 2.5 u a vx3, rounded to 5 u.</summary>
  public const int HollowFireCockUnits = 185;

  /// <summary>Units of cast iron in the bolt cutter's bed, rear standard and bed flange as poured together, the sum of the three at 2.5 u a vx3.</summary>
  public const int BoltCutterBedUnits = 1765;

  /// <summary>Units of cast iron in the bolt cutter's cabinet base, cabinet top, head front and head rear as poured together, the sum of the four at 2.5 u a vx3.</summary>
  public const int BoltCutterHeadUnits = 6060;

  /// <summary>Units of cast iron in the bolt cutter's legs as poured, 79.90 vx3 at 2.5 u a vx3.</summary>
  public const int BoltCutterLegsUnits = 200;

  /// <summary>Units of cast iron in the bolt cutter's die carriage as poured, 82.00 vx3 at 2.5 u a vx3.</summary>
  public const int BoltCutterDieCarriageUnits = 205;

  /// <summary>Units of cast iron in the bolt cutter's tap carriage and its four jaws as poured together, the sum of the five at 2.5 u a vx3.</summary>
  public const int BoltCutterTapCarriageUnits = 260;

  /// <summary>Units of cast iron in the riveter's bed, top stay, stay end piece and slide guide as poured together, the sum of the four at 2.5 u a vx3.</summary>
  public const int RiveterBedUnits = 3380;

  /// <summary>Units of cast iron in the riveter's north frame as poured, 908.75 vx3 at 2.5 u a vx3.</summary>
  public const int RiveterFramenUnits = 2270;

  /// <summary>Units of cast iron in the riveter's south frame as poured, 1408.29 vx3 at 2.5 u a vx3.</summary>
  public const int RiveterFramesUnits = 3520;

  /// <summary>Units of cast iron in the riveter's riveting block as poured, 484.54 vx3 at 2.5 u a vx3.</summary>
  public const int RiveterRivetblockUnits = 1210;

  /// <summary>Units of cast iron in the riveter's head guide, header ram and lever weight as poured together, the sum of the three at 2.5 u a vx3.</summary>
  public const int RiveterHeadgearUnits = 430;

  private const string CastIron = "iiex:block/metal/castiron";

  public static IEnumerable<ExItemDef> Definitions(string domain) =>
    LooseKits.Hidden([
      CanalPlate(domain),
      ForgedCanalPlate(domain),
      CastPipe(domain, "straight", CastPipeStraightUnits, ItemViewKind.Lump),
      CastPipe(domain, "bend", CastPipeBendUnits, ItemViewKind.Lump),
      CastPipe(domain, "tjunction", CastPipeTjunctionUnits, ItemViewKind.Lump),
      CastPipe(domain, "xjunction", CastPipeXjunctionUnits, ItemViewKind.Lump),
      CastPipe(domain, "junction", CastPipeJunctionUnits, ItemViewKind.Lump),
      CastPipe(domain, "corner", CastPipeCornerUnits, ItemViewKind.Lump),
      CastShankLadle(domain),
      FlywheelCasting(
          domain,
          "standardsole",
          FlywheelStandardSoleUnits,
          ItemViewKind.Plate
        )
        .HiddenInHand(),
      FlywheelCasting(domain, "boss", FlywheelBossUnits, ItemViewKind.Lump),
      FlywheelCasting(domain, "spoke", FlywheelSpokeUnits, ItemViewKind.Plate),
      FlywheelLargeCasting(
          domain,
          "pedestal",
          FlywheelLargePedestalUnits,
          ItemViewKind.Bulk
        )
        .HiddenInHand(),
      FlywheelLargeCasting(
          domain,
          "bearer",
          FlywheelLargeBearerUnits,
          ItemViewKind.Bar
        )
        .HiddenInHand(),
      FlywheelLargeCasting(
          domain,
          "endframe",
          FlywheelLargeEndframeUnits,
          ItemViewKind.Bar
        )
        .HiddenInHand(),
      FlywheelLargeCasting(
        domain,
        "arm",
        FlywheelLargeArmUnits,
        ItemViewKind.Plate
      ),
      FlywheelLargeCasting(
        domain,
        "rim",
        FlywheelLargeRimUnits,
        ItemViewKind.Plate,
        new Vec3d(-30, -89, -180)
      ),
      FlywheelLargeCasting(
        domain,
        "boss",
        FlywheelLargeBossUnits,
        ItemViewKind.Lump
      ),
      PuddlingHearthSides(domain),
      PuddlingChimneyTop(domain),
      KilnCasting(domain, "kiln-cone", KilnConeUnits, ItemViewKind.Bulk)
        .HiddenInHand(),
      KilnCasting(domain, "kiln-head", KilnHeadUnits, ItemViewKind.Bulk)
        .HiddenInHand(),
      KilnCasting(
          domain,
          "kilneye-frame",
          KilnEyeFrameUnits,
          ItemViewKind.Plate
        )
        .HiddenInHand(),
      KilnCasting(domain, "kilneye-door", KilnEyeDoorUnits, ItemViewKind.Plate),
      KilnCasting(
        domain,
        "kiln-ringsegment",
        KilnRingSegmentUnits,
        ItemViewKind.Plate
      ),
      KilnCasting(
        domain,
        "kiln-floorplate",
        KilnFloorPlateUnits,
        ItemViewKind.Plate
      ),
      BellyHelveCasting(
        domain,
        "stock",
        BellyHelveStockUnits,
        ItemViewKind.Bulk
      ),
      BellyHelveCasting(domain, "helve", BellyHelveHelveUnits, ItemViewKind.Bar)
        .HiddenInHand(),
      BellyHelveCasting(
          domain,
          "standard",
          BellyHelveStandardUnits,
          ItemViewKind.Plate
        )
        .HiddenInHand(),
      BellyHelveCasting(
        domain,
        "camring",
        BellyHelveCamringUnits,
        ItemViewKind.Plate
      ),
      BellyHelveCasting(
        domain,
        "propstand",
        BellyHelvePropStandUnits,
        ItemViewKind.Lump
      ),
      BellyHelveCasting(
          domain,
          "anvil",
          BellyHelveAnvilUnits,
          ItemViewKind.Bulk
        )
        .HiddenInHand(),
      LadleCasting(domain, "ladle-standard", LadleStandardUnits),
      LadleCasting(domain, "ladlesupport-standard", LadleSupportStandardUnits),
      BreastWheelCasting(
        domain,
        "breastwheel",
        "shroud",
        BreastWheelShroudUnits,
        ItemViewKind.Plate
      ),
      BreastWheelCasting(
        domain,
        "breastwheel",
        "ringshroud",
        BreastWheelRingShroudUnits,
        ItemViewKind.Plate
      ),
      BreastWheelCasting(
        domain,
        "breastwheel",
        "beam",
        BreastWheelBeamUnits,
        ItemViewKind.Bar
      ),
      BreastWheelCasting(
        domain,
        "breastwheel",
        "shuttle",
        BreastWheelShuttleUnits,
        ItemViewKind.Plate
      ),
      BreastWheelCasting(
        domain,
        "breastwheellarge",
        "shroud",
        BreastWheelLargeShroudUnits,
        ItemViewKind.Plate
      ),
      BreastWheelCasting(
        domain,
        "breastwheellarge",
        "ringshroud",
        BreastWheelLargeRingShroudUnits,
        ItemViewKind.Plate
      ),
      BreastWheelCasting(
        domain,
        "breastwheellarge",
        "beam",
        BreastWheelLargeBeamUnits,
        ItemViewKind.Bar
      ),
      BreastWheelCasting(
        domain,
        "breastwheellarge",
        "shuttle",
        BreastWheelLargeShuttleUnits,
        ItemViewKind.Bar
      ),
      BreastWheelCasting(
        domain,
        "breastwheellarge",
        "middlering",
        BreastWheelLargeMiddleRingUnits,
        ItemViewKind.Plate
      ),
      BreastWheelCasting(
        domain,
        "breastwheellarge",
        "stays",
        BreastWheelLargeStaysUnits,
        ItemViewKind.Lump
      ),
      PlainCasting(
        domain,
        "cast-breastwheel-centre",
        BreastWheelCentreUnits,
        ItemViewKind.Lump
      ),
      PlainCasting(
        domain,
        "cast-ladlesupport-launder",
        LadleSupportLaunderUnits,
        ItemViewKind.Lump
      ),
      ShearCasting(
        domain,
        "soleplates",
        ShearSolePlatesUnits,
        ItemViewKind.Plate
      ),
      ShearCasting(
          domain,
          "bladestandard",
          ShearBladeStandardUnits,
          ItemViewKind.Plate
        )
        .HiddenInHand(),
      ShearCasting(
        domain,
        "sideframes",
        ShearSideFramesUnits,
        ItemViewKind.Plate
      ),
      ShearCasting(domain, "lever", ShearLeverUnits, ItemViewKind.Plate),
      LatheCasting(domain, "castbedsection", BedSectionUnits, ItemViewKind.Bulk)
        .HiddenInHand(),
      LatheCasting(
        domain,
        "cast-lathe-saddle",
        LatheSaddleUnits,
        ItemViewKind.Lump
      ),
      LatheCasting(
        domain,
        "cast-lathe-headstock",
        LatheHeadstockUnits,
        ItemViewKind.Lump
      ),
      LatheCasting(
        domain,
        "cast-lathe-poppet",
        LathePoppetUnits,
        ItemViewKind.Lump
      ),
      LatheCasting(
        domain,
        "cast-lathe-faceplate",
        LatheFaceplateUnits,
        ItemViewKind.Plate
      ),
      LatheCasting(
        domain,
        "cast-lathe-brackets",
        LatheBracketsUnits,
        ItemViewKind.Plate
      ),
      LatheCasting(domain, "castslide", SlideUnits, ItemViewKind.Lump),
      ShaperCasting(
          domain,
          "cast-shaper-frame",
          ShaperFrameUnits,
          ItemViewKind.Lump
        )
        .HiddenInHand(),
      ShaperCasting(
          domain,
          "cast-shaper-ways",
          ShaperWaysUnits,
          ItemViewKind.Lump
        )
        .HiddenInHand(),
      ShaperCasting(
        domain,
        "cast-shaper-rocker",
        ShaperRockerUnits,
        ItemViewKind.Lump
      ),
      ShaperCasting(
        domain,
        "cast-shaper-ram",
        ShaperRamUnits,
        ItemViewKind.Lump
      ),
      ShaperCasting(
        domain,
        "cast-shaper-toolhead",
        ShaperToolheadUnits,
        ItemViewKind.Lump
      ),
      ShaperCasting(
          domain,
          "cast-shaper-standard",
          ShaperStandardUnits,
          ItemViewKind.Lump
        )
        .HiddenInHand(),
      ShaperCasting(
        domain,
        "cast-shaper-table",
        ShaperTableUnits,
        ItemViewKind.Plate
      ),
      DrillCasting(
        domain,
        "cast-drillpress-tie",
        DrillTieUnits,
        ItemViewKind.Lump
      ),
      DrillCasting(
          domain,
          "cast-drillpress-column",
          DrillColumnUnits,
          ItemViewKind.Lump
        )
        .HiddenInHand(),
      DrillCasting(
        domain,
        "cast-drillpress-table",
        DrillTableUnits,
        ItemViewKind.Plate
      ),
      DrillCasting(
        domain,
        "cast-drillpress-head",
        DrillHeadUnits,
        ItemViewKind.Lump
      ),
      DrillCasting(
        domain,
        "cast-drillpress-headfittings",
        DrillHeadFittingsUnits,
        ItemViewKind.Lump
      ),
      DrillCasting(
        domain,
        "cast-drillpress-sleeve",
        DrillSleeveUnits,
        ItemViewKind.Lump
      ),
      DrillCasting(
        domain,
        "cast-drillpress-headcone",
        DrillHeadConeUnits,
        ItemViewKind.Lump
      ),
      DrillCasting(
        domain,
        "cast-drillpress-basecone",
        DrillBaseConeUnits,
        ItemViewKind.Lump
      ),
      DrillCasting(
        domain,
        "cast-drillpress-brackets",
        DrillBracketsUnits,
        ItemViewKind.Lump
      ),
      RollingMillCasting(domain, "bed", RollingMillBedUnits, ItemViewKind.Plate)
        .HiddenInHand(),
      RollingMillCasting(
          domain,
          "standard",
          RollingMillStandardUnits,
          ItemViewKind.Plate,
          new Vec3d(150, 89, -90)
        )
        .HiddenInHand(),
      RollingMillCasting(
        domain,
        "chock",
        RollingMillChockUnits,
        ItemViewKind.Lump
      ),
      RollingMillCasting(
        domain,
        "apron",
        RollingMillApronUnits,
        ItemViewKind.Plate,
        new Vec3d(-120, 0, -89)
      ),
      RollingMillCasting(
        domain,
        "pinionstand",
        RollingMillPinionStandUnits,
        ItemViewKind.Lump
      ),
      NailMachineCasting(
          domain,
          "basewalls",
          NailMachineBaseWallsUnits,
          ItemViewKind.Plate
        )
        .HiddenInHand(),
      NailMachineCasting(
          domain,
          "basedeck",
          NailMachineBaseDeckUnits,
          ItemViewKind.Plate
        )
        .HiddenInHand(),
      NailMachineCasting(
        domain,
        "wheel",
        NailMachineWheelUnits,
        ItemViewKind.Lump
      ),
      NailMachineCasting(
        domain,
        "cutter",
        NailMachineCutterUnits,
        ItemViewKind.Lump
      ),
      NailMachineCasting(
        domain,
        "ramlever",
        NailMachineRamLeverUnits,
        ItemViewKind.Lump
      ),
      NailMachineCasting(
        domain,
        "headingram",
        NailMachineHeadingRamUnits,
        ItemViewKind.Lump
      ),
      HollowFireCasting(
        domain,
        "upright",
        HollowFireUprightUnits,
        ItemViewKind.Bar
      ),
      HollowFireCasting(
        domain,
        "hearthplates",
        HollowFireHearthPlatesUnits,
        ItemViewKind.Plate
      ),
      HollowFireCasting(
          domain,
          "frame",
          HollowFireFrameUnits,
          ItemViewKind.Plate
        )
        .HiddenInHand(),
      HollowFireCasting(
        domain,
        "front",
        HollowFireFrontUnits,
        ItemViewKind.Plate
      ),
      HollowFireCasting(
        domain,
        "roofplate",
        HollowFireRoofplateUnits,
        ItemViewKind.Plate
      ),
      HollowFireCasting(
        domain,
        "doorpost",
        HollowFireDoorpostUnits,
        ItemViewKind.Lump
      ),
      HollowFireCasting(
        domain,
        "reducer",
        HollowFireReducerUnits,
        ItemViewKind.Lump
      ),
      HollowFireCasting(
        domain,
        "nozzle",
        HollowFireNozzleUnits,
        ItemViewKind.Lump
      ),
      HollowFireCasting(
        domain,
        "tueiron",
        HollowFireTueironUnits,
        ItemViewKind.Lump
      ),
      HollowFireCasting(domain, "cock", HollowFireCockUnits, ItemViewKind.Lump),
      PlainCasting(domain, "cast-tuyere", TuyereUnits, ItemViewKind.Lump),
      RivetedTuyere(domain),
      BoltCutterCasting(domain, "bed", BoltCutterBedUnits, ItemViewKind.Plate)
        .HiddenInHand(),
      BoltCutterCasting(domain, "head", BoltCutterHeadUnits, ItemViewKind.Lump)
        .HiddenInHand(),
      BoltCutterCasting(domain, "legs", BoltCutterLegsUnits, ItemViewKind.Lump),
      BoltCutterCasting(
        domain,
        "diecarriage",
        BoltCutterDieCarriageUnits,
        ItemViewKind.Lump
      ),
      BoltCutterCasting(
        domain,
        "tapcarriage",
        BoltCutterTapCarriageUnits,
        ItemViewKind.Lump
      ),
      RiveterCasting(domain, "bed", RiveterBedUnits, ItemViewKind.Lump)
        .HiddenInHand(),
      RiveterCasting(domain, "framen", RiveterFramenUnits, ItemViewKind.Plate)
        .HiddenInHand(),
      RiveterCasting(domain, "frames", RiveterFramesUnits, ItemViewKind.Bulk)
        .HiddenInHand(),
      RiveterCasting(
        domain,
        "rivetblock",
        RiveterRivetblockUnits,
        ItemViewKind.Bulk
      ),
      RiveterCasting(
        domain,
        "headgear",
        RiveterHeadgearUnits,
        ItemViewKind.Lump
      ),
      HandWheel(domain),
      PipeCapCast(domain),
      ValveCasting(
        domain,
        "cast-valve-frame",
        ValveFrameUnits,
        new Vec3d(-26, -44, -180)
      ),
      ValveCasting(domain, "cast-valve-gate", ValveGateUnits)
        .TpHandTransform(ValveGateHand),
      ValveBody(domain, "stock", "castvalvebody-main", ValveBodyMainUnits),
      ValveBody(
        domain,
        "machined",
        "castvalvebody-main-turned",
        ValveBodyMainTurnedUnits
      ),
      CastPulley(domain, "castpulley-1", CastPulley1Units),
      CastPulley(domain, "castpulley-2-half", CastPulley2HalfUnits),
      CastPulley(domain, "castpulley-2", CastPulley2Units),
      CastPulley(domain, "castlinegearblank-16", CastLineGearBlank16Units)
        .HiddenInHand(),
      CastPulley(domain, "castlinegearblank-21", CastLineGearBlank21Units)
        .HiddenInHand(),
      CastPulley(domain, "castlinegearblank-11", CastLineGearBlank11Units),
    ]);

  private static ExItemDef CanalPlate(string domain) =>
    ExItemDef
      .Create(domain, "canalplate", "stock/canalplate")
      .Shape("iiex:item/canalplate")
      .MaxStackSize(StackRule.Metal(CanalPlateUnits))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", CanalPlateUnits)
      .CreativeCommon("*");

  private static ExItemDef ForgedCanalPlate(string domain) =>
    ExItemDef
      .Create(domain, ForgedCanalPlateCode, $"stock/{ForgedCanalPlateCode}")
      .Shape("iiex:item/canalplate-forged")
      .MaxStackSize(StackRule.Metal(ForgedCanalPlateUnits))
      .MaterialDensity(7850)
      .CombustibleProps(new { meltingPoint = AnvilFace.MeltingPoint["iron"] })
      .Attribute("materialUnits", ForgedCanalPlateUnits)
      .CreativeCommon("*");

  /// <summary>One cast main pipe part: as it leaves the pour, its flange holes cored; <paramref name="shape"/> names the part.</summary>
  private static ExItemDef CastPipe(
    string domain,
    string shape,
    int units,
    ItemViewKind kind
  ) =>
    ExItemDef
      .Create(domain, $"castpipe-{shape}", $"stock/castpipe-{shape}")
      .Shape($"iiex:item/castpipe-{shape}")
      .MaxStackSize(StackRule.Metal(units))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", units)
      .Views(kind)
      .CreativeCommon("*");

  private static ExItemDef CastShankLadle(string domain) =>
    ExItemDef
      .Create(domain, "cast-shankladle", "stock/cast-shankladle")
      // Drilled, shanked and daubed at the bench to become the molten-shankladle-cast block (see MoltenRecipeDefinitions).
      .Shape("iiex:item/cast-shankladle")
      .MaxStackSize(StackRule.Metal(CastShankLadleUnits))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", CastShankLadleUnits)
      .CreativeCommon("*");

  /// <summary>One of the normal flywheel's castings, as it leaves the pour.</summary>
  private static ExItemDef FlywheelCasting(
    string domain,
    string part,
    int units,
    ItemViewKind kind
  ) =>
    ExItemDef
      .Create(domain, $"cast-flywheel-{part}", $"stock/cast-flywheel-{part}")
      .Shape($"iiex:item/cast-flywheel-{part}")
      .MaxStackSize(StackRule.Metal(units))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", units)
      .Views(kind)
      .CreativeCommon("*");

  /// <summary>One of the large flywheel's six castings, as it leaves the pour.</summary>
  private static ExItemDef FlywheelLargeCasting(
    string domain,
    string part,
    int units,
    ItemViewKind kind,
    Vec3d? guiRotation = null
  ) =>
    ExItemDef
      .Create(
        domain,
        $"cast-flywheellarge-{part}",
        $"stock/cast-flywheellarge-{part}"
      )
      .Shape($"iiex:item/cast-flywheellarge-{part}")
      .MaxStackSize(StackRule.Metal(units))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", units)
      .Views(kind, guiRotation: guiRotation)
      .CreativeCommon("*");

  /// <summary>The hearth's cast back rim, trestles and front rim with its tap notch as one kit, as it leaves the pour.</summary>
  private static ExItemDef PuddlingHearthSides(string domain) =>
    ExItemDef
      .Create(
        domain,
        "cast-puddlinghearth-sides",
        "stock/cast-puddlinghearth-sides"
      )
      .HiddenInHand()
      .Shape("iiex:item/cast-puddlinghearth-sides")
      .MaxStackSize(StackRule.Metal(PuddlingHearthSidesUnits))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", PuddlingHearthSidesUnits)
      .Views(ItemViewKind.Bulk)
      .CreativeCommon("*");

  /// <summary>The chimney top's cast plate set and lever frame as one kit, as it leaves the pour.</summary>
  private static ExItemDef PuddlingChimneyTop(string domain) =>
    ExItemDef
      .Create(
        domain,
        "cast-puddlingchimneytop",
        "stock/cast-puddlingchimneytop"
      )
      .Class<ItemCastChimneyTop>()
      .Shape("iiex:item/cast-puddlingchimneytop")
      .MaxStackSize(StackRule.Metal(PuddlingChimneyTopUnits))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", PuddlingChimneyTopUnits)
      .Views(ItemViewKind.Bulk)
      .TpHandTransform(
        -1.1667,
        -0.6667,
        2.2917,
        13,
        -166,
        77,
        0.875,
        0.5,
        -1.7188,
        0.75
      )
      .CreativeCommon("*");

  /// <summary>One of the calcining kiln's six castings, as it leaves the pour; <paramref name="part"/> is the code after <c>cast-</c>.</summary>
  private static ExItemDef KilnCasting(
    string domain,
    string part,
    int units,
    ItemViewKind kind
  ) =>
    ExItemDef
      .Create(domain, $"cast-{part}", $"stock/cast-{part}")
      .Shape($"iiex:item/cast-{part}")
      .MaxStackSize(StackRule.Metal(units))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", units)
      .Views(kind)
      .CreativeCommon("*");

  /// <summary>One of the belly helve's six castings, as it leaves the pour.</summary>
  private static ExItemDef BellyHelveCasting(
    string domain,
    string part,
    int units,
    ItemViewKind kind
  ) =>
    ExItemDef
      .Create(
        domain,
        $"cast-bellyhelve-{part}",
        $"stock/cast-bellyhelve-{part}"
      )
      .Shape($"iiex:item/cast-bellyhelve-{part}")
      .MaxStackSize(StackRule.Metal(units))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", units)
      .Views(kind)
      .CreativeCommon("*");

  /// <summary>One of the ladle's two cast standards, as it leaves the pour; <paramref name="code"/> is the item path.</summary>
  private static ExItemDef LadleCasting(
    string domain,
    string code,
    int units
  ) =>
    ExItemDef
      .Create(domain, $"cast-{code}", $"stock/cast-{code}")
      .HiddenInHand()
      .Shape($"iiex:item/cast-{code}")
      .MaxStackSize(StackRule.Metal(units))
      .StorageFlags(257)
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", units)
      .Views(ItemViewKind.Plate)
      .CreativeCommon("*");

  /// <summary>One of a breast wheel's castings, as it leaves the pour; <paramref name="size"/> is <c>breastwheel</c> or <c>breastwheellarge</c>.</summary>
  private static ExItemDef BreastWheelCasting(
    string domain,
    string size,
    string part,
    int units,
    ItemViewKind kind
  ) =>
    ExItemDef
      .Create(domain, $"cast-{size}-{part}", $"stock/cast-{size}-{part}")
      .Shape($"iiex:item/cast-{size}-{part}")
      .MaxStackSize(StackRule.Metal(units))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", units)
      .Views(kind)
      .CreativeCommon("*");

  /// <summary>A casting that is its own part, as it leaves the pour; <paramref name="guiRotation"/> turns its slot view, or null for the kind's.</summary>
  private static ExItemDef PlainCasting(
    string domain,
    string code,
    int units,
    ItemViewKind kind,
    Vec3d? guiRotation = null
  ) =>
    ExItemDef
      .Create(domain, code, $"stock/{code}")
      .Shape($"iiex:item/{code}")
      .MaxStackSize(StackRule.Metal(units))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", units)
      .Views(kind, guiRotation: guiRotation)
      .CreativeCommon("*");

  /// <summary>The riveted tuyere: the cast tuyere's stack size and view, its iron the plates and rivets riveted at the
  /// bench.</summary>
  private static ExItemDef RivetedTuyere(string domain) =>
    ExItemDef
      .Create(domain, "riveted-tuyere", "stock/riveted-tuyere")
      .Shape("iiex:item/riveted-tuyere")
      .MaxStackSize(StackRule.Metal(TuyereUnits))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", RivetedTuyereUnits)
      .Views(ItemViewKind.Lump)
      .CreativeCommon("*");

  /// <summary>One of the shear's four castings, as it leaves the pour.</summary>
  private static ExItemDef ShearCasting(
    string domain,
    string part,
    int units,
    ItemViewKind kind
  ) =>
    ExItemDef
      .Create(domain, $"cast-shear-{part}", $"stock/cast-shear-{part}")
      .Shape($"iiex:item/cast-shear-{part}")
      .MaxStackSize(StackRule.Metal(units))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", units)
      .Views(kind)
      .CreativeCommon("*");

  /// <summary>One of the lathe's cast parts, as it leaves the pour.</summary>
  private static ExItemDef LatheCasting(
    string domain,
    string code,
    int units,
    ItemViewKind kind
  ) =>
    ExItemDef
      .Create(domain, code, $"stock/{code}")
      .Shape($"iiex:item/{code}")
      .MaxStackSize(StackRule.Metal(units))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", units)
      .Views(kind)
      .CreativeCommon("*");

  /// <summary>One of the rolling mill's six castings, as it leaves the pour.</summary>
  private static ExItemDef RollingMillCasting(
    string domain,
    string part,
    int units,
    ItemViewKind kind,
    Vec3d? guiRotation = null
  ) =>
    ExItemDef
      .Create(
        domain,
        $"cast-rollingmill-{part}",
        $"stock/cast-rollingmill-{part}"
      )
      .Shape($"iiex:item/cast-rollingmill-{part}")
      .MaxStackSize(StackRule.Metal(units))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", units)
      .Views(kind, guiRotation: guiRotation)
      .CreativeCommon("*");

  /// <summary>One of the nail machine's six castings, as it leaves the pour.</summary>
  private static ExItemDef NailMachineCasting(
    string domain,
    string part,
    int units,
    ItemViewKind kind
  ) =>
    ExItemDef
      .Create(
        domain,
        $"cast-nailmachine-{part}",
        $"stock/cast-nailmachine-{part}"
      )
      .Shape($"iiex:item/cast-nailmachine-{part}")
      .MaxStackSize(StackRule.Metal(units))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", units)
      .Views(kind)
      .CreativeCommon("*");

  /// <summary>One of the hollow fire's ten castings, as it leaves the pour.</summary>
  private static ExItemDef HollowFireCasting(
    string domain,
    string part,
    int units,
    ItemViewKind kind,
    Vec3d? guiRotation = null
  ) =>
    ExItemDef
      .Create(
        domain,
        $"cast-hollowfire-{part}",
        $"stock/cast-hollowfire-{part}"
      )
      .Shape($"iiex:item/cast-hollowfire-{part}")
      .MaxStackSize(StackRule.Metal(units))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", units)
      .Views(kind, guiRotation: guiRotation)
      .CreativeCommon("*");

  /// <summary>One of the bolt cutter's five castings, as it leaves the pour.</summary>
  private static ExItemDef BoltCutterCasting(
    string domain,
    string part,
    int units,
    ItemViewKind kind
  ) =>
    ExItemDef
      .Create(
        domain,
        $"cast-boltcutter-{part}",
        $"stock/cast-boltcutter-{part}"
      )
      .Shape($"iiex:item/cast-boltcutter-{part}")
      .MaxStackSize(StackRule.Metal(units))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", units)
      .Views(kind)
      .CreativeCommon("*");

  /// <summary>One of the riveter's five castings, as it leaves the pour.</summary>
  private static ExItemDef RiveterCasting(
    string domain,
    string part,
    int units,
    ItemViewKind kind
  ) =>
    ExItemDef
      .Create(
        domain,
        $"cast-rivetmachine-{part}",
        $"stock/cast-rivetmachine-{part}"
      )
      .Shape($"iiex:item/cast-rivetmachine-{part}")
      .MaxStackSize(StackRule.Metal(units))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", units)
      .Views(kind)
      .CreativeCommon("*");

  /// <summary>One of the shaper's castings, as it leaves the pour.</summary>
  private static ExItemDef ShaperCasting(
    string domain,
    string code,
    int units,
    ItemViewKind kind
  ) =>
    ExItemDef
      .Create(domain, code, $"stock/{code}")
      .Shape($"iiex:item/{code}")
      .MaxStackSize(StackRule.Metal(units))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", units)
      .Views(kind)
      .CreativeCommon("*");

  /// <summary>One of the drilling press's castings, as it leaves the pour.</summary>
  private static ExItemDef DrillCasting(
    string domain,
    string code,
    int units,
    ItemViewKind kind
  ) =>
    ExItemDef
      .Create(domain, code, $"stock/{code}")
      .Shape($"iiex:item/{code}")
      .MaxStackSize(StackRule.Metal(units))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", units)
      .Views(kind)
      .CreativeCommon("*");

  /// <summary>The cast hand wheel of the breast wheel's sluice.</summary>
  private static ExItemDef HandWheel(string domain) =>
    ExItemDef
      .Create(domain, "casthandwheel", "stock/casthandwheel")
      .Shape("iiex:item/casthandwheel")
      .MaxStackSize(StackRule.Metal(HandWheelUnits))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", HandWheelUnits)
      .Views(ItemViewKind.Plate)
      .CreativeCommon("*");

  /// <summary>The cap of a cast pipe's open end, one to a pour, used as cast with its bolt holes cored.</summary>
  private static ExItemDef PipeCapCast(string domain) =>
    ExItemDef
      .Create(domain, "pipecap-cast", "stock/pipecap-cast")
      .Shape("iiex:item/pipecap-cast")
      .MaxStackSize(StackRule.Metal(PipeCapCastUnits))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", PipeCapCastUnits)
      .Views(ItemViewKind.Plate)
      .CreativeCommon("*");

  // The valve gate's and its pattern's third-person hold, by its top end with its face out.
  internal static readonly object ValveGateHand = new {
    translation = new {
      x = -0.8433,
      y = -0.0517,
      z = -0.5761,
    },
    rotation = new {
      x = -172,
      y = 60,
      z = -20,
    },
    origin = new {
      x = 0.5,
      y = 0.015,
      z = 0.5,
    },
    scale = 0.75,
  };

  /// <summary>The cast valve's body with its bonnet, as poured or with its seat turned.</summary>
  private static ExItemDef ValveBody(
    string domain,
    string folder,
    string code,
    int units
  ) =>
    ExItemDef
      .Create(domain, code, $"{folder}/{code}")
      .Shape($"iiex:item/{code}")
      .MaxStackSize(StackRule.Metal(units))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", units)
      .Views(ItemViewKind.Lump)
      .CreativeCommon("*");

  /// <summary>One of the riveted valve's two castings, used as cast.</summary>
  private static ExItemDef ValveCasting(
    string domain,
    string code,
    int units,
    Vec3d? guiRotation = null
  ) =>
    ExItemDef
      .Create(domain, code, $"stock/{code}")
      .Shape($"iiex:item/{code}")
      .MaxStackSize(StackRule.Metal(units))
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", units)
      .Views(ItemViewKind.Plate, guiRotation: guiRotation)
      .CreativeCommon("*");

  /// <summary>A cast wheel as poured, a pulley whole or bolted from its halves or a line gear blank, its eye not yet bored.</summary>
  private static ExItemDef CastPulley(string domain, string code, int units) =>
    ExItemDef
      .Create(domain, code, $"stock/{code}")
      .Shape($"iiex:item/{code}")
      .MaxStackSize(StackRule.Metal(units))
      .StorageFlags(257)
      .MaterialDensity(7200)
      .CombustibleProps(new { meltingPoint = 1150 })
      .Attribute("materialUnits", units)
      .Views(ItemViewKind.Plate)
      .CreativeCommon("*");
}
