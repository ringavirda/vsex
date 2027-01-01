using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.Structures.Furnaces.Firebox;

/// <summary>The firebox: a refractory rim with cast-iron firebars across it, holding the bed of
/// fuel a reverberatory furnace draws its flame off.</summary>
[BlockRegister]
public partial class BlockFirebox
  : Block,
    IExBlockDefProvider,
    IClickPipelineHost,
    IIgnitable {
  #region Code-first definition

  /// <summary>The firebox blocktype, available in every refractory tier.</summary>
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(domain, BlockFurnaceCoreBase.FurnaceCode, "furnace/firebox")
        .Class<BlockFirebox>()
        .EntityClass<BlockEntityFirebox>()
        .EntityBehavior<BEBehaviorFuelBed>()
        .Material(EnumBlockMaterial.Ceramic)
        .MaxStackSize(4)
        // A firebox is a functional cell of a furnace layout, previewed and completed like a door, a tap or a charge pile.
        .Behavior("MultiblockStructure")
        .Behavior("ExOrientable")
        // `type` names the family member; every furnace part shares the code `iiex:furnace`.
        .VariantGroup("type", "firebox")
        .VariantGroup("tier", "tier1", "tier2", "tier3")
        .SideVariant()
        .ShapeByTypePerOrientation("iiex:furnace/firebox", 0)
        // The bed is drawn by the block entity once fuel is charged.
        .ShapeSelectiveElements("Base/*")
        .Attribute("heatGlow", BedHeatGlow)
        // The rim wears what it was built from; the bars are cast iron whatever the brick is.
        .Texture("front1", "game:block/clay/refractory/{tier}/front1")
        .Texture("burned", "game:block/clay/vessel/sides/burned")
        .Texture("cast-iron1", "iiex:block/metal/castiron")
        // All four fuels are declared; the block entity repoints the bed's faces at whichever one was charged.
        .Texture(FuelTexture, "game:block/coal/coke")
        .Texture("bituminous", "game:block/coal/bituminous")
        .Texture("anthracite", "game:block/coal/anthracite")
        .Texture("charcoal", "game:block/coal/charcoal")
        .CreativeCommon("*-tier1-n")
        .Replaceable(400)
        .Resistance(3.5f)
        // Loose fuel over an open grate: light passes through the bed, and the bars must not cull the brickwork.
        .LightAbsorption(0)
        .SolidNonOpaque()
        .Sound("walk", "game:walk/stone")
        .Sound("place", "game:block/ceramicplace")
        .SoundByTool(
          EnumTool.Pickaxe,
          "game:block/rock-hit-pickaxe",
          "game:block/rock-break-pickaxe"
        ),
    ];

  #endregion

  #region Shape

  /// <summary>The always-drawn part: the refractory rim and the cast-iron bars.</summary>
  public const string BaseElement = "Base";

  /// <summary>The texture key every bed face is authored against, and therefore the one
  /// <see cref="TextureKeyOf"/> repoints away from.</summary>
  public const string FuelTexture = "coke";

  // The heatGlow attribute of every block that draws a fuel bed.
  internal static object BedHeatGlow =>
    new { groups = new { Coke = new { @as = "fuel" } } };

  /// <summary>Which texture the bed wears for <paramref name="fuelCode"/>, the fuel's own
  /// (<see cref="FuelBedData"/>).</summary>
  /// <returns>A key the blocktype declares, or the fuel's <see cref="FuelBedData.Texture"/> as <c>domain:path</c>.</returns>
  public static string TextureKeyOf(string? fuelCode) {
    if (string.IsNullOrEmpty(fuelCode))
      return FuelTexture;
    FuelBedData? data = FuelBedRegistry.For(fuelCode);
    return data?.Texture?.ToString()
      ?? data?.As switch {
        FuelKind.Bituminous => "bituminous",
        FuelKind.Anthracite => "anthracite",
        FuelKind.Charcoal => "charcoal",
        _ => FuelTexture,
      };
  }

  /// <summary>The source that answers the keys of a bed wearing <paramref name="texture"/>, one of
  /// <see cref="TextureKeyOf"/>'s answers.</summary>
  internal static ITexPositionSource TexturesFor(
    ICoreClientAPI capi,
    Block block,
    string texture
  ) =>
    texture.Contains(':')
      ? ExChunkMesh.Textures(capi, block)
      : capi.Tesselator.GetTextureSource(block);

  /// <summary>The element paths a bed of <paramref name="layers"/> courses draws: the base, then
  /// one course per standing layer, from <paramref name="bed"/> or the shipped default.</summary>
  public static List<string> ElementsFor(BEBehaviorFuelBed? bed, int layers) =>
    [
      BaseElement,
      .. (
        bed?.ElementsFor(layers) ?? BEBehaviorFuelBed.DefaultElementsFor(layers)
      ),
    ];

  #endregion

  /// <summary>The bars turn with the block; nothing else does.</summary>
  public int StructureAngle =>
    ExpandedLib.Helpers.ExOrientation.AngleFromSide(Variant["side"]);

  #region Break safety

  /// <summary>Drops the block plus whatever fuel was still in the bed.</summary>
  public override void OnBlockBroken(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1
  ) {
    BEBehaviorFuelBed? bed = (
      world.BlockAccessor.GetBlockEntity(pos) as BlockEntityFirebox
    )?.Bed;
    base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier);
    if (BlockBreak.Stands(this, world, pos))
      return;
    if (world.Side == EnumAppSide.Server && bed?.Contents() is { } fuel) {
      bed.Clear();
      world.SpawnItemEntity(fuel, pos.ToVec3d().Add(0.5, 0.5, 0.5));
    }
  }

  #endregion

  #region Interaction

  /// <summary>A firebox answering its clicks through one pipeline.</summary>
  public BlockFirebox() => Clicks = new ClickPipeline().Rule("fuel", Fuel);

  /// <summary>Fuel in hand charges the bed, one course or with ctrl all it holds; an empty hand is left to the
  /// engine.</summary>
  public ClickPipeline Clicks { get; protected init; }

  public override bool OnBlockInteractStart(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) => Clicks.Run(world, byPlayer, blockSel, null);

  private protected static ClickAnswer Fuel(StructureClick click) {
    if (
      click.World.BlockAccessor.GetBlockEntity(
        click.PrincipalSelection.Position
      )
      is not BlockEntityFirebox be
    )
      return ClickAnswer.Pass;
    ItemSlot? active = click.Player.InventoryManager?.ActiveHotbarSlot;
    if (active is not { Empty: false })
      return ClickAnswer.Pass;
    // A flame's click is the held item's: it asks IIgnitable.
    if (BEBehaviorFuelBed.IsIgniter(active.Itemstack))
      return ClickAnswer.Pass;
    if (click.World.Side != EnumAppSide.Server)
      return ClickAnswer.Taken;
    if (!be.Accepts(active.Itemstack)) {
      // Two refusals: not fuel at all, or fuel this machine will not take (the owning furnace's rule).
      if (!be.Burns(active.Itemstack))
        return ClickAnswer.Refused("iiex-firebox-notfuel");
      be.RefuseFuel(click.Player as IServerPlayer);
      return ClickAnswer.Taken;
    }
    int taken = be.Charge(active.Itemstack, click.Ctrl);
    if (taken == 0)
      return ClickAnswer.Refused(
        be.Bed?.Accepts(active.Itemstack) == true
          ? "iiex-firebox-full"
          : "iiex-firebox-wrongfuel"
      );
    active.TakeOut(taken);
    active.MarkDirty();
    return ClickAnswer.Taken;
  }

  #region Ignition

  private static BlockEntityFireboxFurnace? FurnaceAt(
    IWorldAccessor world,
    BlockPos pos
  ) =>
    (
      world.BlockAccessor.GetBlockEntity(pos) as BlockEntityFirebox
    )?.ResolveOwningAnchor() as BlockEntityFireboxFurnace;

  /// <inheritdoc cref="FireboxIgnition.Try"/>
  public EnumIgniteState OnTryIgniteBlock(
    EntityAgent byEntity,
    BlockPos pos,
    float secondsIgniting
  ) =>
    FireboxIgnition.Try(
      byEntity,
      FurnaceAt(byEntity.World, pos),
      secondsIgniting
    );

  /// <inheritdoc cref="FireboxIgnition.Over"/>
  public void OnTryIgniteBlockOver(
    EntityAgent byEntity,
    BlockPos pos,
    float secondsIgniting,
    ref EnumHandling handling
  ) =>
    FireboxIgnition.Over(
      byEntity.World,
      FurnaceAt(byEntity.World, pos),
      secondsIgniting,
      ref handling
    );

  /// <inheritdoc cref="FireboxIgnition.Stack"/>
  public EnumIgniteState OnTryIgniteStack(
    EntityAgent byEntity,
    BlockPos pos,
    ItemSlot slot,
    float secondsIgniting
  ) => FireboxIgnition.Stack(FurnaceAt(byEntity.World, pos), secondsIgniting);

  #endregion

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    var help = new List<WorldInteraction>
    {
      new()
      {
        ActionLangCode = "iiex:firebox-help-charge",
        MouseButton = EnumMouseButton.Right,
      },
      new()
      {
        ActionLangCode = "iiex:firebox-help-fill",
        MouseButton = EnumMouseButton.Right,
        HotKeyCode = "ctrl",
      },
    };
    help.Add(
      new WorldInteraction {
        ActionLangCode = "iiex:firebox-help-ignite",
        MouseButton = EnumMouseButton.Right,
        HotKeyCode = "shift",
        Itemstacks = BlockBehaviorCanIgnite
          .CanIgniteStacks(world.Api, true)
          .ToArray(),
        GetMatchingStacks = (wi, bs, es) =>
          FurnaceAt(world, bs.Position) is { CanIgnite: true }
            ? wi.Itemstacks
            : null,
      }
    );
    if (
      world.BlockAccessor.GetBlockEntity(selection.Position)
        is BlockEntityFirebox be
      && be.ResolveOwningAnchor() is { StructureComplete: false }
    )
      help.AddRange(BlockBehaviorMultiblockStructure.ProjectionHelp(this));
    return [.. help];
  }

  #endregion
}
