using System.Collections.Generic;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.Items;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Furnaces.Blocks;

/// <summary>
/// The charging box standing on the ground, empty or loaded. Placed by the held box, filled by right-click with stock
/// in the hand, picked up by right-click with an empty hand; it drops the box with its load when broken.
/// </summary>
[BlockRegister]
public class BlockChargingBoxPlaced
  : Block,
    IExBlockDefProvider,
    IClickPipelineHost {
  /// <summary>The block's code, without a domain or variant.</summary>
  public const string Code = "chargingbox-placed";

  private static readonly string[] States = ["empty", "loaded"];

  // The north box in block coordinates: the long side runs along x.
  private static readonly float[] NorthBox =
  [
    0.1906f,
    0f,
    0.2281f,
    0.8094f,
    0.4906f,
    0.7781f,
  ];

  public static IEnumerable<ExBlockDef> Definitions(string domain) {
    ExBlockDef def = ExBlockDef
      .Create(domain, Code, "charging/placed")
      .Class<BlockChargingBoxPlaced>()
      .EntityClass<BlockEntityChargingBoxPlaced>()
      .Material(EnumBlockMaterial.Metal)
      .Resistance(1f)
      .LightAbsorption(0)
      .VariantGroup("state", States)
      .SideVariant()
      .Texture("iron5", "game:block/metal/sheet-plain/iron5")
      .Texture("iron3", "game:block/metal/riveted/iron3")
      .Texture("load", "game:block/coal/orecoalmix")
      .SideSolid(false)
      .SideOpaque(false)
      .NoDrops()
      .HandbookExclude()
      .SoundsFromMaterial();
    foreach (string side in Sides) {
      int angle = ExOrientation.AngleFromSide(side);
      def.ShapeByType(
        $"*-empty-{side}",
        "iiex:item/chargingbox",
        rotateY: angle
      );
      def.ShapeByType(
        $"*-loaded-{side}",
        "iiex:item/chargingbox-full",
        rotateY: angle
      );
      object box = Turned(angle);
      def.RootKeyByType("collisionboxByType", $"*-{side}", box);
      def.RootKeyByType("selectionboxByType", $"*-{side}", box);
    }
    return [def];
  }

  private static readonly string[] Sides = ["n", "e", "s", "w"];

  /// <summary>The box turned <paramref name="angle"/> degrees about the cell's vertical centre line, the way the shape turns.</summary>
  private static object Turned(int angle) {
    float[] b = NorthBox;
    (float x1, float z1, float x2, float z2) = angle switch {
      90 => (b[2], 1f - b[3], b[5], 1f - b[0]),
      180 => (1f - b[3], 1f - b[5], 1f - b[0], 1f - b[2]),
      270 => (1f - b[5], b[0], 1f - b[2], b[3]),
      _ => (b[0], b[2], b[3], b[5]),
    };
    return new {
      x1,
      y1 = b[1],
      z1,
      x2,
      y2 = b[4],
      z2,
    };
  }

  /// <summary>The cell a box held by <paramref name="sel"/> stands in: the replaceable cell above the top face of a
  /// solid block.</summary>
  /// <returns>The cell, or null when the selection is not that top face or the cell is taken.</returns>
  public static BlockPos? Target(IWorldAccessor world, BlockSelection? sel) {
    if (sel == null || sel.Face != BlockFacing.UP)
      return null;
    IBlockAccessor blocks = world.BlockAccessor;
    if (!blocks.GetBlock(sel.Position).SideSolid[BlockFacing.UP.Index])
      return null;
    BlockPos above = sel.Position.UpCopy();
    return blocks.GetBlock(above).Replaceable >= 6000 ? above : null;
  }

  /// <summary>Stands <paramref name="box"/> at <paramref name="pos"/> turned to the side vanilla's orientable blocks
  /// take for <paramref name="byPlayer"/> (the way the player looks), drawn loaded when it holds a load; server side.</summary>
  /// <param name="byPlayer">The player placing it; null stands it facing north.</param>
  /// <param name="sel">The selection the player placed against; null stands it facing north.</param>
  public static void Place(
    IWorldAccessor world,
    BlockPos pos,
    ItemStack box,
    IPlayer? byPlayer,
    BlockSelection? sel
  ) {
    BlockFacing facing =
      byPlayer != null && sel != null
        ? SuggestedHVOrientation(byPlayer, sel)[0]
        : BlockFacing.NORTH;
    Block block = StateBlock(
      world,
      ItemChargingBox.LoadOf(world, box) != null,
      ExOrientation.TokenOf(facing, asLetter: true)
    );
    world.BlockAccessor.SetBlock(block.Id, pos);
    if (block.Sounds?.Place.Location is { } sound)
      ExSounds.PlayAt(world, pos, sound);
    if (
      world.BlockAccessor.GetBlockEntity(pos) is BlockEntityChargingBoxPlaced be
    )
      be.Set(box);
  }

  /// <summary>Redraws the block at <paramref name="pos"/> as loaded once <paramref name="box"/> holds a load, keeping
  /// its facing; server side.</summary>
  public void ShowLoad(IWorldAccessor world, BlockPos pos, ItemStack box) {
    if (ItemChargingBox.LoadOf(world, box) == null)
      return;
    Block loaded = StateBlock(world, true, Variant["side"]);
    if (loaded.Id != Id)
      world.BlockAccessor.ExchangeBlock(loaded.Id, pos);
  }

  /// <summary>Redraws the block at <paramref name="pos"/> as empty, keeping its facing; server side.</summary>
  public void ShowEmpty(IWorldAccessor world, BlockPos pos) {
    Block empty = StateBlock(world, false, Variant["side"]);
    if (empty.Id != Id)
      world.BlockAccessor.ExchangeBlock(empty.Id, pos);
  }

  private static Block StateBlock(
    IWorldAccessor world,
    bool loaded,
    string side
  ) =>
    world.GetBlock(
      new AssetLocation(
        "iiex",
        $"{Code}-{(loaded ? "loaded" : "empty")}-{side}"
      )
    );

  private readonly ClickPipeline _clicks;

  public BlockChargingBoxPlaced() =>
    _clicks = new ClickPipeline().Rule("box", Box);

  /// <inheritdoc/>
  public ClickPipeline Clicks => _clicks;

  public override bool OnBlockInteractStart(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) => _clicks.Run(world, byPlayer, blockSel, null);

  private static ClickAnswer Box(StructureClick click) =>
    click.World.BlockAccessor.GetBlockEntity(click.PrincipalSelection.Position)
      is BlockEntityChargingBoxPlaced be
    && be.Interact(click.Player)
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;

  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer? byPlayer,
    float dropQuantityMultiplier = 1f
  ) =>
    world.BlockAccessor.GetBlockEntity(pos)
      is BlockEntityChargingBoxPlaced { Box: { } box }
      ? [box.Clone()]
      : [];

  public override void OnNeighbourBlockChange(
    IWorldAccessor world,
    BlockPos pos,
    BlockPos neibpos
  ) {
    base.OnNeighbourBlockChange(world, pos, neibpos);
    if (
      world.Side == EnumAppSide.Server
      && !world.BlockAccessor.GetBlock(pos.DownCopy()).SideSolid[
        BlockFacing.UP.Index
      ]
    )
      world.BlockAccessor.BreakBlock(pos, null);
  }

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) =>
    [
      .. base.GetPlacedBlockInteractionHelp(world, selection, forPlayer) ?? [],
      new WorldInteraction
      {
        ActionLangCode = "iiex:chargingbox-help-stock",
        MouseButton = EnumMouseButton.Right,
      },
      new WorldInteraction
      {
        ActionLangCode = "iiex:chargingbox-help-pickup",
        MouseButton = EnumMouseButton.Right,
      },
      new WorldInteraction
      {
        ActionLangCode = "iiex:chargingbox-help-takeback",
        MouseButton = EnumMouseButton.Right,
        HotKeyCode = "shift",
      },
    ];
}
