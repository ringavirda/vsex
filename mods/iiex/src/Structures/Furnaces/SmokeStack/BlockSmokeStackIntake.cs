using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Flue;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Structures.Furnaces.SmokeStack;

/// <summary>The smoke stack's intake: a brick block with an opening through it, the principal of the chimney that
/// stands behind it. Its <c>side</c> is the way its front looks.</summary>
[BlockRegister]
public partial class BlockSmokeStackIntake
  : Block,
    IExBlockDefProvider,
    ICourseRingOwner,
    IFlueAnswer {
  #region Code-first definition

  private const string Course = """
    B B B
    B a B
    B B B
    """;

  private static readonly string[] InfoLineKeys =
  [
    "iiex:structure-incomplete",
    "iiex:smokestack-height",
    "iiex:smokestack-next",
    "iiex:smokestack-taper",
    "iiex:smokestack-covered",
    "iiex:smokestack-nothing",
    "iiex:smokestack-forges",
    "iiex:smokestack-hoods",
    "iiex:smokestack-fires",
    "iiex:smokestack-crowded",
    "iiex:smokestack-crowded-north",
    "iiex:smokestack-crowded-east",
    "iiex:smokestack-crowded-south",
    "iiex:smokestack-crowded-west",
    "iiex:smokestack-openfront",
    "iiex:smokestack-openend-north",
    "iiex:smokestack-openend-east",
    "iiex:smokestack-openend-south",
    "iiex:smokestack-openend-west",
    "iiex:smokestack-courses",
    "iiex:smokestack-bricks",
    "iiex:smokestack-irons",
  ];

  public static IEnumerable<ExBlockDef> Definitions(string domain) {
    ExBlockDef def = ExBlockDef
      .Create(domain, "smokestack", "smokestack/intake")
      .Class<BlockSmokeStackIntake>()
      .EntityClass<BlockEntitySmokeStackIntake>()
      .Behavior("MultiblockStructure")
      .Behavior("ExOrientable")
      .VariantGroup("type", "intake")
      .VariantGroup("brick", BrickFlueDefinitions.CommonBricks)
      .SideVariant()
      .CreativeCommon("*-n")
      .Shape($"{domain}:furnace/smokestack-intake")
      .ShapeByType("*-e", $"{domain}:furnace/smokestack-intake-we")
      .ShapeByType("*-s", $"{domain}:furnace/smokestack-intake", rotateY: 180)
      .ShapeByType(
        "*-w",
        $"{domain}:furnace/smokestack-intake-we",
        rotateY: 180
      )
      .Views(ItemViewKind.Cube)
      .Handbook("smokestack-intake-*")
      .Material(EnumBlockMaterial.Ceramic)
      .Sound("walk", "game:walk/stone")
      .Sound("place", "game:block/ceramicplace")
      .MaxStackSize(4)
      .Resistance(2.5f)
      .SolidNonOpaque()
      .LightAbsorption(99)
      .Attribute("infoLines", InfoLineKeys)
      .MultiblockLayout(s =>
        s.Origin(-1, 0)
          .Core('I')
          .Legend('#', IiexCodes.StackBase)
          .Legend('f', IiexCodes.StackBase)
          .Legend('S', IiexCodes.StackSide)
          .Legend('U', IiexCodes.StackSide)
          .Legend('I', $"{domain}:smokestack-intake-*")
          .Legend('a', VanillaCodes.Air)
          .Legend('A', VanillaCodes.Air)
          .Legend('B', IiexCodes.StackRing)
          .Role('f', CellRoles.NoSnow)
          .Role('A', CellRoles.NoSnow)
          .Layer(
            -1,
            """
            # # #
            # f #
            # # #
            """
          )
          .Layer(
            0,
            """
            # I #
            S A S
            # # #
            """
          )
          .Layer(
            1,
            """
            # # #
            U a U
            # # #
            """
          )
          .Layer(
            2,
            """
            # # #
            U a U
            # # #
            """
          )
          .Layer(3, Course)
          .Layer(4, Course)
          .Layer(5, Course)
          .Layer(6, Course)
          .Layer(7, Course)
          .Layer(8, Course)
          .Layer(9, Course)
          .Layer(10, Course)
      );
    foreach (string brick in BrickFlueDefinitions.CommonBricks) {
      (string baseTexture, string[] overlays) =
        BandedBrickDefinitions.FaceTexture(brick);
      def = def.TextureByType($"*-{brick}-*", "brick", baseTexture, overlays);
    }
    return [def];
  }

  #endregion

  #region Placing

  /// <summary>Lays the intake with its front to the player, or to the flue or the opening it is set against.</summary>
  public override bool TryPlaceBlock(
    IWorldAccessor world,
    IPlayer byPlayer,
    ItemStack itemstack,
    BlockSelection blockSel,
    ref string failureCode
  ) {
    Block? turned = world.GetBlock(
      CodeWithVariant(
        "side",
        ExOrientation.TokenOf(
          FrontAt(world.BlockAccessor, byPlayer, blockSel),
          asLetter: true
        )
      )
    );
    return turned != null
      && turned.CanPlaceBlock(world, byPlayer, blockSel, ref failureCode)
      && turned.DoPlaceBlock(world, byPlayer, blockSel, itemstack);
  }

  /// <summary>Sets the intake; ironed courses it makes one keep one iron and drop the others, see
  /// <see cref="PaidIron"/>.</summary>
  public override bool DoPlaceBlock(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel,
    ItemStack byItemStack
  ) =>
    PaidIron.Place(
      world,
      blockSel.Position,
      byPlayer,
      () => base.DoPlaceBlock(world, byPlayer, blockSel, byItemStack),
      [
        .. SmokeStackCourse.ShaftCells(blockSel.Position, this),
        .. SmokeStackCourse.BandedBase(
          world.BlockAccessor,
          blockSel.Position,
          this
        ),
      ]
    );

  private static BlockFacing FrontAt(
    IBlockAccessor blocks,
    IPlayer byPlayer,
    BlockSelection selection
  ) {
    if (selection.Face is { IsHorizontal: true } face) {
      BlockPos against = selection.Position.AddCopy(face.Opposite);
      if (
        blocks.GetBlock(against) is BlockBrickFlue flue && flue.OpensTo(face)
        || FlueOpenings.At(blocks, against, face) != null
      )
        return face.Opposite;
    }
    return SuggestedHVOrientation(byPlayer, selection)[0].Opposite;
  }

  /// <inheritdoc />
  public override void OnBlockPlaced(
    IWorldAccessor world,
    BlockPos blockPos,
    ItemStack? byItemStack = null
  ) {
    base.OnBlockPlaced(world, blockPos, byItemStack);
    SmokeStackCourse.SettleBase(world, blockPos, this);
  }

  /// <summary>Breaks the intake; every banded course of its base goes bare and drops its band, and a course of the shaft that falls apart keeps one iron.</summary>
  public override void OnBlockBroken(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer? byPlayer,
    float dropQuantityMultiplier = 1f
  ) =>
    PaidIron.Break(
      world,
      pos,
      byPlayer,
      () => base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier),
      SmokeStackCourse.ShaftCells(pos, this),
      SmokeStackCourse.BandedBase(world.BlockAccessor, pos, this)
    );

  /// <summary>As <see cref="OnBlockBroken"/>, in a blast.</summary>
  public override void OnBlockExploded(
    IWorldAccessor world,
    BlockPos pos,
    BlockPos explosionCenter,
    EnumBlastType blastType,
    string ignitedByPlayerUid
  ) {
    PaidIron.Explode(
      world,
      pos,
      SmokeStackCourse.ShaftCells(pos, this),
      SmokeStackCourse.BandedBase(world.BlockAccessor, pos, this)
    );
    base.OnBlockExploded(
      world,
      pos,
      explosionCenter,
      blastType,
      ignitedByPlayerUid
    );
  }

  #endregion

  #region Openings

  private BlockFacing Front =>
    BlockFacing.FromFirstLetter(Variant["side"] ?? "n");

  private BlockFacing[] Sides => [Front.GetCW(), Front.GetCCW()];

  /// <inheritdoc/>
  public FlueOpening? FlueOpeningAt(
    IBlockAccessor blocks,
    BlockPos principal,
    BlockPos cell,
    BlockFacing face
  ) {
    foreach (
      FlueOpening opening in blocks.GetBlockEntity(principal)
        is BlockEntitySmokeStackIntake stack
        ? stack.Openings
        : OpeningsAt(principal, false)
    )
      if (opening.Face == face && opening.Cell.Equals(cell))
        return opening;
    return null;
  }

  /// <summary>The openings of the chimney at <paramref name="principal"/>: the front, then both sides of the column
  /// from its foot up.</summary>
  /// <param name="lit">Whether the chimney draws.</param>
  internal FlueOpening[] OpeningsAt(BlockPos principal, bool lit) {
    BlockPos column = SmokeStackCourse.Column(principal, this);
    return
    [
      new(FlueOpeningKind.Chimney, principal.Copy(), Front, lit, 0),
      .. from up in Enumerable.Range(0, FlueOpenings.ColumnReach + 1)
      from side in Sides
      select new FlueOpening(
        FlueOpeningKind.Chimney,
        column.UpCopy(up),
        side,
        lit,
        0
      ),
    ];
  }

  #endregion

  #region Courses

  /// <inheritdoc/>
  public CourseRing? RingAt(
    IBlockAccessor blocks,
    BlockPos principal,
    BlockPos cell
  ) => SmokeStackCourse.RingAt(blocks, principal, cell);

  /// <inheritdoc/>
  public string? Refusal(
    IBlockAccessor blocks,
    BlockPos principal,
    BlockPos cell,
    CourseIron iron
  ) => SmokeStackCourse.Refusal(blocks, principal, cell, iron);

  #endregion
}
