using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using IronIndustryExpanded.Networks.Energy.Shafts.Gears;
using IronIndustryExpanded.Recipes.Grid.Networks;
using IronIndustryExpanded.Shared;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent.Mechanics;

namespace IronIndustryExpanded.Networks.Energy.Shafts;

/// <summary>
/// The main through-wall box: a wall block with a cast frame let through it, a shaft cell of the "mpshaft" run whose
/// axis its <c>orientation</c> variant fixes, with a connector on each axis face. Solid and opaque in its wall's material.
/// Its texture map names every code its shapes use, as the turning shaft is meshed from the block's map alone.
/// </summary>
[BlockRegister]
public partial class BlockShaftWallBox
  : BlockCastIronShaft,
    IExBlockDefProvider,
    IHandAssemblyPart {
  /// <summary>The <c>lang</c> key suffix of the refusal a line shaft on the box's axis draws.</summary>
  internal const string SizeRefusal = "iiex-wallbox-size";

  /// <summary>The <c>lang</c> key suffix of the refusal a vanilla axle or a timber box on the box's axis draws.</summary>
  internal const string VanillaRefusal = "iiex-wallbox-vanilla";

  /// <summary>The <c>lang</c> key suffix of the refusal the bevel gear used on the box draws.</summary>
  internal const string BevelRefusal = "iiex-wallbox-bevel";

  #region Code-first definition

  // Every root of wallbox-main.json but its shaft, then the shaft in its free form.
  internal static readonly string[] InventoryElements =
  [
    "Wall/*",
    "Box/*",
    "Seat/*",
    .. BlockCastIronShaft.FreeForm,
  ];

  private sealed record Skin(
    string Name,
    string[] States,
    EnumBlockMaterial Material,
    string Sound,
    string? Wall,
    (string Wildcard, string Wall)[] WallByType
  );

  private static readonly Skin[] Skins =
  [
    new(
      "brick",
      BlockAxleWall.Bricks,
      EnumBlockMaterial.Ceramic,
      "game:block/ceramicplace",
      null,
      []
    ),
    new(
      "rock",
      BlockAxleWall.Rocks,
      EnumBlockMaterial.Stone,
      "game:block/stone",
      "game:block/stone/cobblestone/{type}1",
      []
    ),
  ];

  /// <summary>The main box in each wall material, brick and rock, each its own def under one code, in the three
  /// orientations: the wall block's skin on every face, the cast frame, seat and shaft in the shape.</summary>
  public static new IEnumerable<ExBlockDef> Definitions(string domain) =>
    Skins.Select(skin => SkinDef(domain, skin));

  private static ExBlockDef SkinDef(string domain, Skin skin) {
    ExBlockDef def = Assembled(
        ExBlockDef
          .Create(
            domain,
            "castiron-wallboxmain",
            $"mpenergy/wallboxmain/{skin.Name}"
          )
          .HiddenInHand()
          .Class<BlockShaftWallBox>()
          .EntityClass<BlockEntityShaftWallBox>()
      )
      .Material(skin.Material)
      .Sound("place", skin.Sound)
      .MaxStackSize(16)
      .Handbook("castiron-wallboxmain-*")
      .VariantGroup("type", skin.States)
      .VariantGroup("orientation", "ns", "we", "ud")
      .NetworkOriented()
      .ShapeByType("*-ns", $"{domain}:mpenergy/wallbox-main", rotateY: 0)
      .ShapeByType("*-we", $"{domain}:mpenergy/wallbox-main", rotateY: 90)
      .ShapeByType("*-ud", $"{domain}:mpenergy/wallbox-main-ud");
    if (skin.Wall == null)
      def.LaidBrick("wall", "*-slag-*", "type");
    else
      def.Texture("wall", skin.Wall);
    foreach ((string wildcard, string wall) in skin.WallByType)
      def.TextureByType(wildcard, "wall", wall);
    def.RootKey(
      "shapeInventory",
      new {
        @base = $"{domain}:mpenergy/wallbox-main",
        selectiveElements = InventoryElements,
      }
    );
    def.Texture("cast-iron1", "iiex:block/metal/castiron")
      .Texture("iron5", "game:block/metal/sheet-plain/iron5")
      .Texture("brass", "game:block/metal/plate/brass");
    return def.CreativeCommon("*-ns")
      .SingleCollisionBox(0f, 0f, 0f, 1f, 1f, 1f)
      .SingleSelectionBox(0f, 0f, 0f, 1f, 1f, 1f)
      .SideSolid(true)
      .RootKeyByType(
        "sideopaqueByType",
        "*-ns",
        new { north = false, south = false }
      )
      .RootKeyByType(
        "sideopaqueByType",
        "*-we",
        new { west = false, east = false }
      )
      .RootKeyByType(
        "sideopaqueByType",
        "*-ud",
        new { up = false, down = false }
      )
      .LightAbsorption(99);
  }

  #endregion

  #region Axis

  /// <summary>The axis the shaft runs along, from the <c>orientation</c> variant.</summary>
  public EnumAxis Axis =>
    Variant["orientation"] switch {
      "we" => EnumAxis.X,
      "ud" => EnumAxis.Y,
      _ => EnumAxis.Z,
    };

  /// <inheritdoc/>
  public override bool HasConnectorAt(BlockFacing face) => face.Axis == Axis;

  /// <summary>Redraws the box's ends on the server. Neighbours never move its axis and it never drops for want of a
  /// surface.</summary>
  public override void OnNeighbourBlockChange(
    IWorldAccessor world,
    BlockPos pos,
    BlockPos neighbour
  ) {
    if (world.Side == EnumAppSide.Server)
      (
        world.BlockAccessor.GetBlockEntity(pos) as BlockEntityCastIronShaft
      )?.RefreshEnds();
  }

  /// <summary>A box has one orientation, so the wrench does nothing on it.</summary>
  protected override bool CanWrenchRotate(IWorldAccessor world, BlockPos pos) =>
    false;

  #endregion

  #region Placement

  /// <summary>Refuses the candidate whose axis faces meet a line shaft of the "mpshaft" run or a vanilla mechanical
  /// block presenting a connector, the timber box among them.</summary>
  /// <param name="world">The world the box is placed in.</param>
  /// <param name="pos">The cell the box would fill.</param>
  /// <param name="candidate">The orientation offered.</param>
  /// <param name="failureCode"><see cref="SizeRefusal"/> or <see cref="VanillaRefusal"/> on a refusal; null otherwise.</param>
  /// <returns>False when the candidate is refused.</returns>
  public override bool Allows(
    IWorldAccessor world,
    BlockPos pos,
    Block candidate,
    out string? failureCode
  ) {
    failureCode = Refusal(
      world,
      pos,
      AxisCode((candidate as BlockShaftWallBox ?? this).Axis)
    );
    return failureCode == null;
  }

  private static string AxisCode(EnumAxis axis) =>
    axis switch {
      EnumAxis.X => "x",
      EnumAxis.Y => "y",
      _ => "z",
    };

  /// <summary>The <c>lang</c> key suffix of the first neighbour a box of <paramref name="axis"/> at
  /// <paramref name="pos"/> may not meet on its axis faces: a line shaft of the "mpshaft" run, or a vanilla
  /// mechanical block presenting a connector, the timber box among them; null when it meets none.</summary>
  private static string? Refusal(
    IWorldAccessor world,
    BlockPos pos,
    string axis
  ) {
    foreach (
      BlockFacing face in BlockFacing.ALLFACES.Where(f =>
        AxisCode(f.Axis) == axis
      )
    ) {
      BlockPos at = pos.AddCopy(face);
      Block neighbour = world.BlockAccessor.GetBlock(at);
      if (
        neighbour is BlockNetworkNode { NetworkType: "mpshaft" } node
        && node.HasConnectorAt(world.BlockAccessor, at, face.Opposite)
        && world.BlockAccessor.GetBlockEntity(at)
          is IMpEnergySegment { Size: MpShaftSize.Line }
      )
        return SizeRefusal;
      if (
        neighbour is IMechanicalPowerBlock vanilla
        && vanilla.HasMechPowerConnectorAt(world, at, face.Opposite, null!)
      )
        return VanillaRefusal;
    }
    return null;
  }

  #endregion

  #region Interaction and drops

  /// <summary>A bevel gear used on the box is refused with the reason, in either game mode; the box stays a
  /// box.</summary>
  protected override ClickAnswer BevelGearClick(StructureClick click) {
    if (
      !BlockCastIronBevel.IsBevelGearItem(
        click.Player.InventoryManager?.ActiveHotbarSlot?.Itemstack
      )
    )
      return ClickAnswer.Pass;
    // Sent here: a Refused answer carries no text, and this is the game's placement line.
    if (click.World.Side == EnumAppSide.Server)
      (click.Player as IServerPlayer)?.SendIngameError(
        BevelRefusal,
        Lang.Get("game:placefailure-" + BevelRefusal)
      );
    return ClickAnswer.Taken;
  }

  /// <summary>A box takes no gear: the fit is refused with the reason.</summary>
  protected override HandFitPlan? GearPlan(
    IBlockAccessor accessor,
    BlockPos pos,
    out string? failureCode
  ) {
    failureCode = BevelRefusal;
    return null;
  }

  /// <summary>A box takes no pulley, with no reason given.</summary>
  public override Block? FitResult(
    IBlockAccessor accessor,
    BlockPos pos,
    ItemStack held,
    out string? failureCode
  ) {
    failureCode = null;
    return null;
  }

  /// <summary>The box in its crafted form, the <c>ns</c> orientation, whatever axis it stands on, carrying the strain
  /// of its shaft. A box whose shaft has parted gives no box: its wall block, its casting, a plain bearing and the
  /// shaft's metal as cast-iron bits.</summary>
  public override ItemStack[] GetDrops(
    IWorldAccessor worldMap,
    BlockPos pos,
    IPlayer? byPlayer,
    float dropQuantityMultiplier = 1f
  ) {
    ItemStack[] shaft = ShaftStrain.ShaftOf(
      worldMap,
      pos,
      CraftedStack(worldMap)
    );
    if (
      worldMap.BlockAccessor.GetBlockEntity(pos)
      is not BlockEntityCastIronShaft { Sheared: true }
    )
      return shaft;
    var wall = new AssetLocation(
      EnergyRecipeDefinitions.WallBoxMainWall(Variant["type"])
    );
    return
    [
      new(worldMap.GetBlock(wall)),
      new(worldMap.GetItem(new AssetLocation("iiex:cast-wallbox-main"))),
      new(worldMap.GetItem(new AssetLocation("iiex:bearing-plain"))),
      .. shaft,
    ];
  }

  /// <summary>A box built round a strained shaft has that shaft's strain.</summary>
  public override void OnCreatedByCrafting(
    ItemSlot[] allInputslots,
    ItemSlot outputSlot,
    IRecipeBase byRecipe
  ) {
    base.OnCreatedByCrafting(allInputslots, outputSlot, byRecipe);
    if (outputSlot.Itemstack is { } box)
      ShaftStrain.Write(
        box,
        allInputslots
          .Select(slot => ShaftStrain.Read(slot.Itemstack))
          .DefaultIfEmpty(0f)
          .Max()
      );
  }

  public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos) =>
    CraftedStack(world);

  /// <summary>The placed box's own name, not that of the crafted form <see cref="OnPickBlock"/> hands out.</summary>
  public override string GetPlacedBlockName(
    IWorldAccessor world,
    BlockPos pos
  ) => new ItemStack(this).GetName();

  private ItemStack CraftedStack(IWorldAccessor world) =>
    new(world.GetBlock(this.WithVariant("orientation", "ns")) ?? this);

  #endregion
}
