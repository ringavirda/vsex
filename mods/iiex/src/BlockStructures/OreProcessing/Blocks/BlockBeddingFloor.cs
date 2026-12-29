using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using ExpandedLib.Rendering;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Construction;
using IronIndustryExpanded.BlockStructures.OreProcessing.BlockEntities;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Recipes;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.BlockStructures.OreProcessing.Blocks;

/// <summary>
/// The bedding floor: a 12-cell megablock, a paved floor with a back wall and two side walls and the
/// front open as the working face. Ore and lime are laid on it in beds by hand and dug out with a
/// shovel; the block never goes with the dig. No mechanism, no MP port.
/// </summary>
[BlockRegister]
public partial class BlockBeddingFloor
  : BlockFilledMegastructure,
    IFillerHost,
    IFillerInteractionTarget,
    IExBlockDefProvider,
    ISurfaceSource,
    IClickPipelineHost {
  /// <summary>A bedding floor, answering its clicks through one pipeline.</summary>
  public BlockBeddingFloor() =>
    _clicks = new ClickPipeline()
      .Controls(new ControlRouter().Verb(BedControl, OnBed))
      .TakesBlocks();

  private readonly ClickPipeline _clicks;

  /// <summary>Until the floor is built, the construction; then the bed box.</summary>
  public ClickPipeline Clicks => _clicks;

  #region Code-first definition

  /// <summary>The control id of the bed box, the only box with a verb.</summary>
  public const string BedControl = "bed";

  /// <summary>The bedding floor in brick and in timber: two defs under one code, each with its own
  /// shape and variant group.</summary>
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [Brick(domain), Timber(domain)];

  private static ExBlockDef Brick(string domain) =>
    Common(domain, "ore/beddingfloor", EnumBlockMaterial.Ceramic)
      .VariantGroup("brick", RecipeIngredients.Bricks)
      .SideVariant()
      .CreativeTab("general", "*-n")
      .CreativeTab("iiex", "*-n")
      .ShapeSpunPerOrientation("iiex:ore/beddingfloor")
      .Texture(
        "fire1",
        "game:block/clay/brick/four/running/cream1",
        "game:block/clay/brick/four/running/{brick}1"
      )
      .Construction(c =>
        c.Stage("floor", s => s.AddElements("Floor"))
          .Stage(
            "walls",
            s =>
              s.Require(
                  "game:burnedbrick-{brick}",
                  4,
                  "iiex:rcc-ingredient-brick"
                )
                .Require("game:mortar", 1, "iiex:rcc-ingredient-mortar")
                .Tool(StageTools.Trowel)
                .AddElements("BackWall", "SideWalls")
          )
      );

  private static ExBlockDef Timber(string domain) =>
    Common(domain, "ore/beddingfloortimber", EnumBlockMaterial.Wood)
      .VariantGroup("wood", PatternItemDefinitions.PatternWoods)
      .SideVariant()
      .CreativeTab("general", "*-n")
      .CreativeTab("iiex", "*-n")
      .ShapeSpunPerOrientation("iiex:ore/beddingfloortimber")
      .Texture("oak", "game:block/wood/planks/{wood}1")
      .Construction(c =>
        c.Stage("floor", s => s.AddElements("Floor"))
          .Stage(
            "walls",
            s =>
              s.Require("game:plank-{wood}", 4, "iiex:rcc-ingredient-plank")
                .Tool(StageTools.Hammer)
                .AddElements("BackWall", "SideWalls")
          )
      )
      .Sound("place", "game:block/planks")
      .Sound("break", "game:block/planks")
      .Sound("hit", "game:block/planks")
      .Sound("walk", "game:walk/wood");

  private static ExBlockDef Common(
    string domain,
    string assetPath,
    EnumBlockMaterial material
  ) =>
    ExBlockDef
      .Create(domain, "ore-beddingfloor", assetPath)
      .Class<BlockBeddingFloor>()
      .EntityClass<BlockEntityBeddingFloor>()
      .HandbookPage("iiex-orehandling")
      .Material(material)
      .MiningTier(0)
      .Resistance(3.5f)
      .MaxStackSize(1)
      .NoDrops()
      .HiddenInHand()
      .FillerOffsets(Footprint())
      .Attribute("placed", new { front = "south", worked = true })
      .PrincipalCell(Cell(0, 0))
      .Controls(new BlockControl(BedControl, "bed", [], 1))
      .SoundByTool(EnumTool.Shovel, "game:block/gravel", "game:block/gravel")
      .Behavior("ExOrientable")
      .Behavior("BlockEntityInteract")
      .ShapeSelectiveElements("Floor/*")
      .SideSolid(false)
      .LightAbsorption(0)
      .SideOpaque(false);

  // Rows run +Z from z=-2, columns +X from x=-1; 'O' marks the principal, skipped from the table.
  private static IReadOnlyList<FillerCellSpec> Footprint() =>
    StructureFootprint
      .Layout(f =>
        f.Origin(-1, -2)
          .Layer(
            0,
            """
            # # #
            # # #
            # O #
            # # #
            """
          )
      )
      .WithBoxes(
        Cells()
          .Where(c => (c.Cx, c.Cz) != (0, 0))
          .ToDictionary(c => (c.Cx, 0, c.Cz), c => Cell(c.Cx, c.Cz))
      );

  private static IEnumerable<(int Cx, int Cz)> Cells() =>
    from cx in Enumerable.Range(
      BeddingGeometry.MinCx,
      BeddingGeometry.MaxCx - BeddingGeometry.MinCx + 1
    )
    from cz in Enumerable.Range(
      BeddingGeometry.MinCz,
      BeddingGeometry.MaxCz - BeddingGeometry.MinCz + 1
    )
    select (cx, cz);

  // The floor and walls collide; the bed box selects and is the control, and the entity adds the bed to
  // the collision at its height.
  private static CellBoxes Cell(int cx, int cz) {
    Cuboidf bed = BeddingGeometry.BedSelectionBox(cx, cz)!;
    Cuboidf[] fixedBoxes =
    [
      BeddingGeometry.FloorBox(cx, cz)!,
      .. BeddingGeometry.WallBoxes(cx, cz),
    ];
    return new CellBoxes(
      Collision: fixedBoxes,
      Selection: [bed, .. fixedBoxes],
      Controls: [new ControlBox(BedControl, bed)]
    );
  }

  #endregion

  private ItemStack[]? _oreStacks;
  private ItemStack[]? _fluxStacks;
  private ItemStack[]? _kilnFuelStacks;
  private ItemStack[]? _shovelStacks;
  private ItemStack[]? _flintStacks;
  private ItemStack[]? _boxStacks;
  private ItemStack[]? _burdenStacks;
  private ItemStack[]? _chargeStacks;
  private ItemStack[]? _lumpStacks;
  private Block? _gravel;
  private BlockSounds? _plainSounds;

  /// <summary>Only the struck box outlines, as the bed box and each wall select apart.</summary>
  public override bool DoPartialSelection(IWorldAccessor world, BlockPos pos) =>
    true;

  /// <inheritdoc/>
  public override void OnLoaded(ICoreAPI api) {
    base.OnLoaded(api);
    PlacedPriorityInteract = true;
  }

  /// <inheritdoc/>
  public IEnumerable<SurfaceUse> SurfaceUses() =>
    [BeddingGeometry.Use(Shape.Base)];

  #region The shovel dig

  /// <summary>A break with a shovel digs the bed and leaves the structure standing; on an empty bed it
  /// does nothing, and the shovel makes no breaking progress there (<see cref="OnGettingBroken"/>). Any
  /// other tool breaks the structure. The shovel's wear is the engine's own charge
  /// for the break, one durability whether or not the bed gave anything.</summary>
  public override void OnBlockBroken(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1f
  ) {
    ItemSlot? slot = byPlayer?.InventoryManager?.ActiveHotbarSlot;
    if (!IsShovel(slot)) {
      base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier);
      return;
    }

    if (world.Side != EnumAppSide.Server)
      return;
    if (
      world.BlockAccessor.GetBlockEntity(pos) is not BlockEntityBeddingFloor be
    )
      return;
    BlockSelection? sel = byPlayer!.CurrentBlockSelection;
    Vec3d at =
      sel?.HitPosition != null
        ? sel.Position.ToVec3d().Add(sel.HitPosition)
        : pos.ToVec3d().Add(0.5, 1.0, 0.5);
    be.TryDig(at);
  }

  private static bool IsShovel(ItemSlot? slot) =>
    slot?.Itemstack?.Collectible?.Tool == EnumTool.Shovel;

  /// <summary>
  /// Breaking progress for a shovel on the bed: as long as vanilla gravel takes with that shovel, whichever
  /// cell is struck.
  /// </summary>
  /// <param name="remaining">Seconds of resistance left on the struck cell.</param>
  /// <param name="dt">Seconds since the last call.</param>
  /// <param name="shovelOnGravel">The shovel's mining speed on gravel.</param>
  /// <param name="struckResistance">The struck cell's block resistance, the scale <paramref name="remaining"/> started at.</param>
  /// <param name="gravelResistance">Vanilla gravel's resistance.</param>
  /// <returns>The resistance left after this step.</returns>
  public static float DigProgress(
    float remaining,
    float dt,
    float shovelOnGravel,
    float struckResistance,
    float gravelResistance
  ) => remaining - dt * shovelOnGravel * struckResistance / gravelResistance;

  /// <summary>Mining progress on the bed. The engine counts down from the struck cell's resistance, a
  /// filler's, so every tool's progress is scaled to this block's resistance and any cell takes as long
  /// as the principal's. A shovel's progress is gravel's, as <see cref="DigProgress"/>; on a floor with
  /// no bed laid it makes none, so the remaining resistance comes back unchanged and the hit sounds as
  /// the floor's own material.</summary>
  public override float OnGettingBroken(
    IPlayer player,
    BlockSelection blockSel,
    ItemSlot itemslot,
    float remainingResistance,
    float dt,
    int counter
  ) {
    Block struck = api.World.BlockAccessor.GetBlock(
      player.CurrentBlockSelection?.Position ?? blockSel.Position
    );
    _gravel ??= api.World.GetBlock(new AssetLocation("game:gravel-granite"));
    if (
      IsShovel(itemslot)
      && IsBedEmpty(api.World.BlockAccessor, blockSel.Position)
    )
      return base.OnGettingBroken(
        player,
        blockSel,
        itemslot,
        remainingResistance,
        0f,
        counter
      );
    if (!IsShovel(itemslot) || _gravel == null)
      return base.OnGettingBroken(
        player,
        blockSel,
        itemslot,
        remainingResistance,
        dt * struck.Resistance / Resistance,
        counter
      );

    float resistance = base.OnGettingBroken(
      player,
      blockSel,
      itemslot,
      remainingResistance,
      0f,
      counter
    );
    return DigProgress(
      resistance,
      dt,
      itemslot.Itemstack.Collectible.GetMiningSpeed(
        itemslot.Itemstack,
        blockSel,
        _gravel,
        player
      ),
      struck.Resistance,
      _gravel.Resistance
    );
  }

  /// <summary>The floor's sounds; with no bed laid the shovel's gravel override is dropped, so a hit
  /// sounds as the brick or the planks.</summary>
  public override BlockSounds GetSounds(
    IBlockAccessor blockAccessor,
    BlockSelection blockSel,
    ItemStack? stack = null
  ) {
    BlockSounds sounds = base.GetSounds(blockAccessor, blockSel, stack);
    if (sounds != Sounds || !IsBedEmpty(blockAccessor, blockSel.Position))
      return sounds;
    if (_plainSounds == null) {
      _plainSounds = sounds.Clone();
      _plainSounds.ByTool = null;
    }
    return _plainSounds;
  }

  private static bool IsBedEmpty(IBlockAccessor accessor, BlockPos pos) {
    BlockEntity? be = accessor.GetBlockEntity(pos);
    if (be is BlockEntityStructureFiller { Principal: { } principal })
      be = accessor.GetBlockEntity(principal);
    return be is BlockEntityBeddingFloor floor && floor.Bed.IsEmpty;
  }

  #endregion

  #region Interaction

  bool IFillerInteractionTarget.OnFillerInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) => base.OnBlockInteractStep(secondsUsed, world, byPlayer, principalSel);

  void IFillerInteractionTarget.OnFillerInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) => base.OnBlockInteractStop(secondsUsed, world, byPlayer, principalSel);

  // As a crate: right-click takes one item off the top layer, Ctrl a stack; Shift lays one, Ctrl+Shift the
  // held stack. The shovel and the charging box keep their digs whatever the keys.
  private ClickAnswer OnBed(StructureClick c) {
    if (
      c.World.BlockAccessor.GetBlockEntity(c.PrincipalSelection.Position)
      is not BlockEntityBeddingFloor be
    )
      return ClickAnswer.Pass;
    if (!Uses(c, be))
      return ClickAnswer.Pass;
    if (c.World.Side == EnumAppSide.Client) {
      if (WouldAct(c, be))
        HandFeedback.Play(
          c.World,
          c.Player,
          IiexSounds.Gravel,
          c.PrincipalSelection.Position
        );
      return ClickAnswer.Taken;
    }

    EntityControls keys = c.Player.Entity.Controls;
    if (be.CanDig && IsShovel(c.Player.InventoryManager.ActiveHotbarSlot))
      return ClickAnswer.Refused("iiex-beddingfloor-shovel");
    if (be.CanDig && ItemChargingBox.IsBox(c.Held))
      return DigIntoBox(c, be);

    if (!keys.ShiftKey) {
      ItemStack? taken = be.TryTakeBack(keys.CtrlKey);
      GiveBack(c, taken);
      if (taken != null)
        HandFeedback.Play(
          c.World,
          c.Player,
          IiexSounds.Gravel,
          c.PrincipalSelection.Position
        );
      return ClickAnswer.Taken;
    }
    if (c.Player.InventoryManager.ActiveHotbarSlot.Empty)
      return ClickAnswer.Taken;
    LayResult result = be.TryLay(
      c.Player.InventoryManager.ActiveHotbarSlot,
      keys.CtrlKey
    );
    string? error = result switch {
      LayResult.NotBedding or LayResult.Kind => TakesError(be.Bed),
      LayResult.Cut => "iiex-beddingfloor-cut",
      LayResult.Full => "iiex-beddingfloor-full",
      _ => null,
    };
    if (error != null)
      return ClickAnswer.Refused(error);
    HandFeedback.Play(
      c.World,
      c.Player,
      IiexSounds.Gravel,
      c.PrincipalSelection.Position
    );
    return ClickAnswer.Taken;
  }

  // A plain click with an item on a bed with nothing to dig into a box or take back is the item's.
  private static bool Uses(StructureClick c, BlockEntityBeddingFloor be) =>
    c.Held == null
    || c.Player.Entity.Controls.ShiftKey
    || be.CanTakeBack
    || be.CanDig
      && (
        IsShovel(c.Player.InventoryManager.ActiveHotbarSlot)
        || ItemChargingBox.IsBox(c.Held)
      );

  // What the client expects the server to do for this click: a dig into a box, a lay or a take.
  private static bool WouldAct(StructureClick c, BlockEntityBeddingFloor be) {
    if (be.CanDig && IsShovel(c.Player.InventoryManager.ActiveHotbarSlot))
      return false;
    if (be.CanDig && ItemChargingBox.IsBox(c.Held))
      return !(be.Bed.Kind == BedKind.Kiln && be.Bed.Mixes)
        && ItemChargingBox.FullLoad(c.World, c.Held) == null;
    return c.Player.Entity.Controls.ShiftKey
      ? be.CanLay(c.Player.InventoryManager.ActiveHotbarSlot)
      : be.CanTakeBack;
  }

  // The refusal that names the groups this bed takes, one line per kind of bed.
  private static string TakesError(BeddingBed bed) =>
    "iiex-beddingfloor-takes-"
    + (
      bed.IsEmpty ? "empty"
      : bed.Kind == BedKind.Burden ? "burden"
      : bed.Kind == BedKind.Lumps ? "lumps"
      : bed.Kind == BedKind.Open ? "open"
      : bed.IsFlint ? "flint"
      : bed.HasCrushedOre ? "kiln"
      : "kilnopen"
    );

  // Digs into the held charging box only what it takes; nothing of the cut drops.
  private static ClickAnswer DigIntoBox(
    StructureClick c,
    BlockEntityBeddingFloor be
  ) {
    ItemSlot slot = c.Player.InventoryManager.ActiveHotbarSlot;
    if (be.Bed.Kind == BedKind.Kiln && be.Bed.Mixes) {
      return ClickAnswer.Refused("iiex-beddingfloor-boxkiln");
    }
    int moved = be.TryDigInto(
      c.PrincipalSelection.Position.ToVec3d().Add(0.5, 1.0, 0.5),
      slot.Itemstack,
      out string? failure
    );
    if (moved > 0) {
      slot.MarkDirty();
      HandFeedback.Play(
        c.World,
        c.Player,
        ItemChargingBox.FillSound(
          ItemChargingBox.LoadOf(c.World, slot.Itemstack)!
        ),
        c.PrincipalSelection.Position
      );
    } else if (failure != null)
      ItemChargingBox.Refuse(c.World, slot.Itemstack, c.Player, failure);
    return ClickAnswer.Taken;
  }

  private static void GiveBack(StructureClick c, ItemStack? taken) {
    if (taken == null)
      return;
    c.World.GiveOrDrop(
      c.Player,
      taken,
      c.PrincipalSelection.Position.ToVec3d().Add(0.5, 1.0, 0.5)
    );
  }

  #endregion

  #region Interaction help

  /// <summary>Help for the principal's own cell.</summary>
  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    WorldInteraction[] baseHelp = base.GetPlacedBlockInteractionHelp(
      world,
      selection,
      forPlayer
    );
    if (
      world.BlockAccessor.GetBlockEntity(selection.Position)
        is not BlockEntityBeddingFloor { IsConstructed: true } be
      || ControlHit.Of(this, be, selection).Id != BedControl
    )
      return baseHelp;

    ItemStack[] accepted = TakesStacks(be.Bed);
    List<WorldInteraction> help = [];
    if (be.CanTakeBack) {
      help.Add(
        new WorldInteraction {
          ActionLangCode = "iiex:beddingfloor-help-takeback",
          MouseButton = EnumMouseButton.Right,
        }
      );
      help.Add(
        new WorldInteraction {
          ActionLangCode = "iiex:beddingfloor-help-takeback-stack",
          MouseButton = EnumMouseButton.Right,
          HotKeyCode = "ctrl",
        }
      );
    }
    help.Add(
      new WorldInteraction {
        ActionLangCode = "iiex:beddingfloor-help-lay",
        MouseButton = EnumMouseButton.Right,
        HotKeyCode = "shift",
        Itemstacks = accepted,
      }
    );
    help.Add(
      new WorldInteraction {
        ActionLangCode = "iiex:beddingfloor-help-lay-stack",
        MouseButton = EnumMouseButton.Right,
        HotKeyCodes = ["ctrl", "shift"],
        Itemstacks = accepted,
      }
    );
    if (be.CanDig && (be.Bed.Kind != BedKind.Kiln || !be.Bed.Mixes))
      help.Add(
        new WorldInteraction {
          ActionLangCode = be.Bed.Mixes
            ? "iiex:beddingfloor-help-dig-box"
            : "iiex:beddingfloor-help-dig-box-top",
          MouseButton = EnumMouseButton.Right,
          Itemstacks = _boxStacks ??= ResolveStacks(ItemChargingBox.IsBox),
        }
      );
    if (be.CanDig)
      help.Add(
        new WorldInteraction {
          ActionLangCode = "iiex:beddingfloor-help-dig",
          MouseButton = EnumMouseButton.Left,
          Itemstacks = _shovelStacks ??=
            ResolveStacks(s => s?.Collectible?.Tool == EnumTool.Shovel),
        }
      );
    help.AddRange(baseHelp);
    return [.. help];
  }

  WorldInteraction[] IFillerInteractionTarget.GetFillerInteractionHelp(
    IWorldAccessor world,
    BlockSelection principalSel,
    IPlayer forPlayer,
    BlockPos clickedCell
  ) => GetPlacedBlockInteractionHelp(world, principalSel, forPlayer);

  private ItemStack[] Ores =>
    _oreStacks ??= ResolveStacks(BlockEntityBeddingFloor.IsOre);

  private ItemStack[] Fluxes =>
    _fluxStacks ??= ResolveStacks(BlockEntityBeddingFloor.IsFlux);

  private ItemStack[] Fuels =>
    _kilnFuelStacks ??= ResolveStacks(BlockEntityBeddingFloor.IsKilnFuel);

  private ItemStack[] Flints =>
    _flintStacks ??= ResolveStacks(BlockEntityBeddingFloor.IsFlint);

  private ItemStack[] Burdens =>
    _burdenStacks ??= ResolveStacks(BlockEntityBeddingFloor.IsBurden);

  private ItemStack[] Charges =>
    _chargeStacks ??= ResolveStacks(BlockEntityBeddingFloor.IsKilnCharge);

  private ItemStack[] Lumps =>
    _lumpStacks ??= ResolveStacks(BlockEntityBeddingFloor.IsLump);

  // What the bed takes now, by the kind of bed and what it holds.
  private ItemStack[] TakesStacks(BeddingBed bed) =>
    bed.IsEmpty
      ?
      [
        .. Ores,
        .. Fluxes,
        .. Burdens,
        .. Flints,
        .. Fuels,
        .. Charges,
        .. Lumps,
      ]
      : bed.Kind switch {
        BedKind.Burden => [.. Ores, .. Fluxes, .. Burdens],
        BedKind.Lumps => Lumps,
        BedKind.Open => [.. Ores, .. Fluxes, .. Burdens, .. Fuels, .. Charges],
        _ => bed.IsFlint ? [.. Flints, .. Fuels, .. Charges]
        : bed.HasCrushedOre ? [.. Ores, .. Fuels, .. Charges]
        : [.. Ores, .. Flints, .. Fuels, .. Charges],
      };

  // Resolved once and cached: the block is a singleton; resolving walks every collectible in the game.
  private ItemStack[] ResolveStacks(System.Func<ItemStack?, bool> accepts) {
    if (api?.World?.Collectibles is not { } collectibles)
      return [];

    var stacks = new List<ItemStack>();
    foreach (CollectibleObject collectible in collectibles) {
      if (collectible?.Code == null)
        continue;
      var stack = new ItemStack(collectible);
      if (accepts(stack))
        stacks.Add(stack);
    }
    return [.. stacks];
  }

  #endregion
}
