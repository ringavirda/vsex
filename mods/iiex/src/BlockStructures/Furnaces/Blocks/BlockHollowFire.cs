using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Forming;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Motion;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockStructures.Construction;
using IronIndustryExpanded.BlockStructures.Crafting.Blocks;
using IronIndustryExpanded.BlockStructures.Forming;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.BlockStructures.Furnaces.BlockEntities;
using IronIndustryExpanded.Items;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace IronIndustryExpanded.BlockStructures.Furnaces.Blocks;

/// <summary>The hollow fire: a brick body on a platform with a coke fire low under its mouth, two door leaves
/// lifted by counterpoised levers and a blast valve.</summary>
[BlockRegister]
public partial class BlockHollowFire
  : BlockFilledMegastructure,
    IFillerHost,
    IFillerInteractionTarget,
    IClickPipelineHost,
    IExBlockDefProvider,
    IFillerLightSource,
    IHandbookOperatingHelp,
    IIgnitable,
    IFinishedLook,
    IRestPose {
  /// <summary>The clip that holds the west leaf down.</summary>
  public const string WestShutClip = "westclosed";

  /// <summary>The clip that holds the east leaf down.</summary>
  public const string EastShutClip = "eastclosed";

  /// <summary>The clip that holds the blast valve shut.</summary>
  public const string CockShutClip = "cockclosed";

  /// <inheritdoc/>
  public string[] FinishedElements =>
    [
      .. ExRightClickConstructable.Staged(this) ?? [],
      HollowFireMesh.CokeGroup(0f, false) + "/*",
    ];

  /// <inheritdoc/>
  public IReadOnlyList<string> RestClips =>
    [WestShutClip, EastShutClip, CockShutClip];

  /// <summary>The block, asked before the item held while sneaking, so a piece goes into it and not onto the ground
  /// on top of it.</summary>
  public BlockHollowFire() {
    PlacedPriorityInteract = true;
    _clicks = new ClickPipeline()
      .Before("unbuilt", Unbuilt)
      .Rule("worked", Worked);
  }

  private readonly ClickPipeline _clicks;

  /// <summary>The leaves, levers, valve, coke bed and mouth of a built fire; until it is built, the
  /// construction.</summary>
  public ClickPipeline Clicks => _clicks;

  #region Code-first definition

  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      ExBlockDef
        .Create(domain, BlockFurnaceCoreBase.FurnaceCode, "furnace/hollowfire")
        .Class<BlockHollowFire>()
        .EntityClass<BlockEntityHollowFire>()
        .EntityBehavior("Motion")
        .HandbookPage("iiex-hollowfire")
        .Material(EnumBlockMaterial.Ceramic)
        .MaxStackSize(1)
        .HiddenInHand()
        .Behavior("BlockEntityInteract")
        .Behavior("ExOrientable")
        .Attribute("placed", new { front = "south", worked = true })
        .Construction(c =>
          c.Stage("platform", _ => { })
            .Stage(
              "air-fittings",
              s =>
                s.RequireCasting(domain, "reducer", 1)
                  .RequireCasting(domain, "cock", 1)
                  .RequireCasting(domain, "nozzle", 1)
                  .RequireCasting(domain, "tueiron", 1)
                  .RequireIronRod(domain, 1)
                  .RequireBolts(
                    domain,
                    BoltBundles.Of(HollowFireBuild.AirBolts)
                  )
                  .Tool(StageTools.Wrench)
            )
            .Stage(
              "fire-floor",
              s =>
                s.RequireCasting(domain, "hearthplates", 1)
                  .Tool(StageTools.Hammer)
            )
            .Stage(
              "lower-masonry",
              s =>
                s.RequireBricks(domain, HollowFireBuild.LowerBricks, 3)
                  .Require(
                    "game:clay-fire",
                    1,
                    $"{domain}:rcc-ingredient-fireclay"
                  )
                  .Tool(StageTools.Trowel)
            )
            .Stage(
              "framework",
              s =>
                s.RequireCasting(domain, "upright", HollowFireBuild.Uprights)
                  .RequireCasting(domain, "frame", 1)
                  .RequireIronRod(domain, HollowFireBuild.TieRods)
                  .RequireBolts(
                    domain,
                    BoltBundles.Of(HollowFireBuild.FrameBolts)
                  )
                  .Tool(StageTools.Wrench)
            )
            .Stage(
              "walls-and-roof",
              s =>
                s.RequireCasting(
                    domain,
                    "roofplate",
                    HollowFireBuild.RoofPlates
                  )
                  .RequireBricks(domain, HollowFireBuild.WallBricks, 5)
                  .Tool(StageTools.Trowel)
            )
            .Stage(
              "top-course",
              s =>
                s.RequireBricks(domain, HollowFireBuild.TopBricks, 6)
                  .Tool(StageTools.Trowel)
            )
            .Stage(
              "front-plate",
              s =>
                s.RequireCasting(domain, "front", 1)
                  .RequireCasting(domain, "doorpost", 2)
                  .RequireBolts(
                    domain,
                    BoltBundles.Of(HollowFireBuild.FrontBolts)
                  )
                  .Tool(StageTools.Wrench)
            )
            .Stage(
              "doors",
              s =>
                s.RequireIronRod(
                    domain,
                    HollowFireBuild.LeverRods + HollowFireBuild.RimRods
                  )
                  .Require(
                    $"{domain}:{ForgedPartItemDefinitions.LeverCode}",
                    HollowFireBuild.Levers,
                    $"{domain}:rcc-ingredient-lever"
                  )
                  .RequireIronPlate(domain, HollowFireBuild.LeafPlates)
                  .RequireChains(domain, HollowFireBuild.Chains)
                  .RequireBolts(
                    domain,
                    BoltBundles.Of(HollowFireBuild.PinBolts)
                  )
                  .Tool(StageTools.Wrench)
            )
        )
        .NoDrops()
        // `type` names the family member; every furnace part shares the code `iiex:furnace`.
        .VariantGroup("type", "hollowfire")
        .SideVariant()
        .ShapeByTypePerOrientation("iiex:furnace/hollowfire", 0)
        // The coke heap is drawn by the block entity as the fire is fed.
        .ShapeSelectiveElements("Masonry/Plinth/*", "Masonry/Platform/*")
        .Attribute("heatGlow", BlockFirebox.BedHeatGlow)
        .CreativeCommon("*-n")
        // Three cells across the hollow, two deep, over three levels: the principal at the back of the fire,
        // sixteen fillers, the top level reserved for the posts, levers and chains.
        .Layout("iiex:furnace/hollowfire")
        .Replaceable(400)
        .Resistance(2.2f)
        .LightAbsorption(0)
        .SoundByTool(
          EnumTool.Pickaxe,
          "game:block/rock-hit-pickaxe",
          "game:block/rock-break-pickaxe"
        )
        .SolidNonOpaque(),
    ];

  #endregion

  /// <summary>The mouth's middle cell gives the fire's light, <see cref="BlockEntityHollowFire.LitGlow"/>; every other
  /// cell is dark.</summary>
  public byte[] GetFillerLightHsv(
    IBlockAccessor blockAccessor,
    BlockPos principalPos,
    BlockPos fillerPos,
    ItemStack? stack
  ) =>
    blockAccessor.GetBlockEntity(principalPos)
      is BlockEntityHollowFire { LitGlow: > 0 and var glow } fire
    && fire.GlowCell.Equals(fillerPos)
      ? [8, 7, glow]
      : base.GetLightHsv(blockAccessor, principalPos, stack);

  #region Ignition

  // Seconds a flame is held at a lifted leaf before the coke catches, as at the firebox.
  internal const float IgniteHoldSeconds = 3f;

  /// <summary>A held flame catches the coke once held for <see cref="IgniteHoldSeconds"/> at the coke bed. Not
  /// ignitable, with the default hold suppressed, when the fire is lit, both leaves are shut or the player is not
  /// aimed at the coke bed; on an unfinished fire the player is also sent the <c>unbuilt</c> error, and on a built unlit one with both leaves shut the <c>doorshut</c> error, once a hold.</summary>
  public EnumIgniteState OnTryIgniteBlock(
    EntityAgent byEntity,
    BlockPos pos,
    float secondsIgniting
  ) {
    BlockEntityHollowFire? fire =
      byEntity.World.BlockAccessor.GetBlockEntity(pos) as BlockEntityHollowFire;
    if (fire is not { CanIgnite: true }) {
      if (fire is { Lit: false })
        FlameRefusal.Say(
          byEntity,
          HollowFireLayout.ErrorOf(
            fire.IsConstructed
              ? HollowFireLayout.Refusal.DoorShut
              : HollowFireLayout.Refusal.Unbuilt
          )
        );
      return EnumIgniteState.NotIgnitablePreventDefault;
    }
    if (!AimedAtFuel(byEntity))
      return EnumIgniteState.NotIgnitablePreventDefault;
    return secondsIgniting >= IgniteHoldSeconds
      ? EnumIgniteState.IgniteNow
      : EnumIgniteState.Ignitable;
  }

  private static bool AimedAtFuel(EntityAgent byEntity) =>
    (byEntity as EntityPlayer)?.Player is { } player
    && (
      player.CurrentBlockSelection ?? player.Entity?.Controls?.HandUsingBlockSel
    )
      is { } aim
    && ControlHold.Latched(byEntity.World, player, aim)
      == BlockEntityHollowFire.FuelControl;

  /// <summary>Lights the coke on the server once the hold has run; an empty heap is refused <c>nocoke</c>.</summary>
  public void OnTryIgniteBlockOver(
    EntityAgent byEntity,
    BlockPos pos,
    float secondsIgniting,
    ref EnumHandling handling
  ) {
    if (secondsIgniting < IgniteHoldSeconds - 0.05f)
      return;
    handling = EnumHandling.PreventDefault;
    if (
      byEntity.World.Side != EnumAppSide.Server
      || byEntity.World.BlockAccessor.GetBlockEntity(pos)
        is not BlockEntityHollowFire be
    )
      return;
    if (
      HollowFireLayout.ErrorOf(be.TryLight()) is { } error
      && (byEntity as EntityPlayer)?.Player is IServerPlayer player
    )
      player.SendIngameError(error);
  }

  /// <summary>A lit fire lights a held torch after two seconds, as a burning coal pile does.</summary>
  public EnumIgniteState OnTryIgniteStack(
    EntityAgent byEntity,
    BlockPos pos,
    ItemSlot slot,
    float secondsIgniting
  ) {
    if (
      byEntity.World.BlockAccessor.GetBlockEntity(pos)
      is not BlockEntityHollowFire { Lit: true }
    )
      return EnumIgniteState.NotIgnitable;
    return secondsIgniting > 2f
      ? EnumIgniteState.IgniteNow
      : EnumIgniteState.Ignitable;
  }

  #endregion

  #region Interaction

  /// <inheritdoc/>
  public bool OnFillerInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) =>
    world.BlockAccessor.GetBlockEntity(principalSel.Position)
      is BlockEntityHollowFire be
    && (
      be.IsConstructed
        ? StepTaking(
          secondsUsed,
          world,
          byPlayer,
          be,
          principalSel,
          clickedCell
        )
        : base.OnBlockInteractStep(secondsUsed, world, byPlayer, principalSel)
    );

  /// <summary>Takes the next piece under the cursor while an empty hand holds on; with a piece in the hand or the
  /// hearth empty the press is spent.</summary>
  /// <returns>False for a hold that did not begin by taking a piece.</returns>
  private bool StepTaking(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockEntityHollowFire be,
    BlockSelection sel,
    BlockPos clickedCell
  ) {
    if (!TakingHold.Runs(byPlayer, sel.Position))
      return false;
    if (!byPlayer.InventoryManager.ActiveHotbarSlot.Empty || !be.HasStock)
      ControlPress.Take(byPlayer, sel.Position);
    else if (
      world.Side == EnumAppSide.Server
      && InHollow(sel, clickedCell, out float x, out float z)
      && TakingHold.Due(byPlayer, secondsUsed)
    )
      TakePiece(world, byPlayer, be, x, z);
    return true;
  }

  private static HollowFireLayout.Refusal TakePiece(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockEntityHollowFire be,
    float x,
    float z
  ) {
    HollowFireLayout.Refusal refusal = be.TryTake(x, z, out ItemStack? taken);
    if (taken == null)
      return refusal;
    ExSounds.Play(world.Api, be.Pos, ExSounds.Ingot);
    world.GiveOrDrop(byPlayer, taken, be.Pos.ToVec3d().Add(0.5, 1.0, 0.5));
    return refusal;
  }

  /// <inheritdoc/>
  public void OnFillerInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) {
    if (
      world.BlockAccessor.GetBlockEntity(principalSel.Position)
      is BlockEntityHollowFire { IsConstructed: false }
    )
      base.OnBlockInteractStop(secondsUsed, world, byPlayer, principalSel);
  }

  // A sneak with a block in hand on the principal's own cell is the placement's.
  private static bool LeftToPlacement(StructureClick click) =>
    click.ClickedCell.Equals(click.PrincipalSelection.Position)
    && StationClick.PlacesBlock(click.Player);

  /// <summary>A click on an unfinished fire: coke, stock or a click on a leaf, lever or the valve is refused
  /// <c>unbuilt</c>; anything else goes to the construction, which takes the next stage's payment. A flame is
  /// refused the same way in <see cref="OnTryIgniteBlock"/>.</summary>
  private ClickAnswer Unbuilt(StructureClick click) {
    BlockSelection sel = click.PrincipalSelection;
    if (
      click.World.BlockAccessor.GetBlockEntity(sel.Position)
        is not BlockEntityHollowFire { IsConstructed: false } be
      || LeftToPlacement(click)
    )
      return ClickAnswer.Pass;
    ItemStack? held = click.Held;
    string? code = held?.Collectible?.Code?.ToString();
    bool refused =
      BEBehaviorFuelBed.IsFuel(held)
      || (
        held != null
        && (
          WorkPiece.FromStack(held) != null
          || StockFormRegistry.Shared.EntersAs(code) != null
        )
      )
      || ControlHit.Of(this, be, sel).Id is not null;
    return refused
      ? ClickAnswer.Refused(
        HollowFireLayout.ErrorOf(HollowFireLayout.Refusal.Unbuilt)!
      )
      : ClickAnswer.Pass;
  }

  /// <summary>One click: on a leaf, a lever or its pull chain, or the valve, with any item or none, it turns
  /// that one part; on the coke bed it is the fuel's (<see cref="Fuel"/>); anywhere in the hollow it is the
  /// mouth's (<see cref="Mouth"/>). Any other box is not worked here. Everything runs on the server.</summary>
  private ClickAnswer Worked(StructureClick click) {
    IWorldAccessor world = click.World;
    IPlayer byPlayer = click.Player;
    BlockSelection sel = click.PrincipalSelection;
    if (
      world.BlockAccessor.GetBlockEntity(sel.Position)
        is not BlockEntityHollowFire { IsConstructed: true } be
      || LeftToPlacement(click)
    )
      return ClickAnswer.Pass;
    TakingHold.End(byPlayer);
    string? id = ControlHit.Of(this, be, sel).Id;
    if (id == BlockEntityHollowFire.FuelControl)
      return Fuel(world, byPlayer, be);
    if (
      id
      is not (
        BlockEntityHollowFire.WestDoorControl
        or BlockEntityHollowFire.WestLeverControl
        or BlockEntityHollowFire.EastDoorControl
        or BlockEntityHollowFire.EastLeverControl
        or BlockEntityHollowFire.CockControl
      )
    )
      return Mouth(world, byPlayer, be, sel, click.ClickedCell);
    ControlPress.Take(byPlayer, sel.Position);
    if (world.Side != EnumAppSide.Server)
      return ClickAnswer.Taken;
    switch (id) {
      case BlockEntityHollowFire.WestDoorControl
      or BlockEntityHollowFire.WestLeverControl:
        be.ToggleWest();
        break;
      case BlockEntityHollowFire.EastDoorControl
      or BlockEntityHollowFire.EastLeverControl:
        be.ToggleEast();
        break;
      default:
        be.ToggleCock();
        break;
    }
    return ClickAnswer.Taken;
  }

  /// <summary>Whether the hit, turned back into principal voxels, lies in the hollow; <paramref name="x"/> and
  /// <paramref name="z"/> are its place in the hollow's frame.</summary>
  private bool InHollow(
    BlockSelection sel,
    BlockPos clickedCell,
    out float x,
    out float z
  ) {
    x = z = 0f;
    if (sel.HitPosition is not { } hit)
      return false;
    (x, float y, z) = HollowFireLayout.ToPrincipalVoxels(
      clickedCell.X + hit.X - sel.Position.X,
      clickedCell.Y + hit.Y - sel.Position.Y,
      clickedCell.Z + hit.Z - sel.Position.Z,
      StructureAngle
    );
    return HollowFireLayout.InHollow(x, y, z);
  }

  private static bool IsLighter(string? code) =>
    code != null && (code.Contains("firestarter") || code.Contains("torch"));

  /// <summary>A hit whose point, turned back into principal voxels, lies in the hollow is the mouth's, on whatever
  /// cell box it lands: a mill piece is laid on the place under the cursor, an empty hand takes the piece under it.
  /// Coke is refused as not stock. A flame held in hand is left to <see cref="IIgnitable"/>.</summary>
  private ClickAnswer Mouth(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockEntityHollowFire be,
    BlockSelection sel,
    BlockPos clickedCell
  ) {
    if (!InHollow(sel, clickedCell, out float x, out float z))
      return ClickAnswer.Pass;
    ItemSlot slot = byPlayer.InventoryManager.ActiveHotbarSlot;
    string? held = slot.Itemstack?.Collectible?.Code?.ToString();
    if (IsLighter(held))
      return ClickAnswer.Pass;
    if (held != null)
      LastItem.Take(byPlayer, sel.Position);
    else
      TakingHold.Begin(byPlayer, sel.Position);
    if (world.Side != EnumAppSide.Server)
      return ClickAnswer.Taken;

    HollowFireLayout.Refusal refusal;
    ItemStack? lying = null;
    if (held == null)
      refusal = TakePiece(world, byPlayer, be, x, z);
    else if (
      BlockEntityFastenerBench.RefusePartWorked(slot.Itemstack, byPlayer)
    )
      return ClickAnswer.Taken;
    else {
      refusal = be.TryLay(slot, x, z, out lying);
      if (refusal == HollowFireLayout.Refusal.None)
        ExSounds.Play(world.Api, sel.Position, ExSounds.Ingot);
    }

    return HollowFireLayout.ErrorOf(refusal) is { } error
      ? ClickAnswer.Refused(error, (lying ?? slot.Itemstack)?.GetName()!)
      : ClickAnswer.Taken;
  }

  /// <summary>A click on the coke bed: a fuel the fireboxes take goes into the heap, one a click, and the heap holds
  /// one kind; any other item is refused as at a firebox. A flame held in hand is left to <see cref="IIgnitable"/>;
  /// an empty hand does nothing.</summary>
  private static ClickAnswer Fuel(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockEntityHollowFire be
  ) {
    ItemSlot slot = byPlayer.InventoryManager.ActiveHotbarSlot;
    string? held = slot.Itemstack?.Collectible?.Code?.ToString();
    if (IsLighter(held))
      return ClickAnswer.Pass;
    if (world.Side != EnumAppSide.Server || held == null)
      return ClickAnswer.Taken;
    if (!BlockEntityFireboxFurnace.TakesAsFuel(slot.Itemstack))
      return ClickAnswer.Refused(
        BEBehaviorFuelBed.IsFuel(slot.Itemstack)
          ? "iiex-firebox-refused"
          : "iiex-firebox-notfuel"
      );
    if (HollowFireLayout.ErrorOf(be.TryAddFuel(slot)) is { } error)
      return ClickAnswer.Refused(error, slot.Itemstack?.GetName()!);
    ExSounds.Play(world.Api, be.Pos, IiexSounds.CharcoalPile);
    return ClickAnswer.Taken;
  }

  #endregion

  #region Interaction help

  /// <inheritdoc/>
  public WorldInteraction[] GetFillerInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer,
    BlockPos clickedCell
  ) => Help(world, selection, forPlayer, clickedCell);

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) => Help(world, selection, forPlayer, selection.Position);

  private WorldInteraction[] Help(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer,
    BlockPos clickedCell
  ) {
    BlockPos principal = selection.Position;
    if (
      world.BlockAccessor.GetBlockEntity(principal) is BlockEntityHollowFire {
        IsConstructed: false
      } unbuilt
    )
      return unbuilt.ConstructionHelp ?? [];
    BlockEntityHollowFire? fire =
      world.BlockAccessor.GetBlockEntity(principal) as BlockEntityHollowFire;
    WorldInteraction[]? hit = ControlHit
      .Of(this, world.BlockAccessor.GetBlockEntity(principal), selection)
      .Id switch {
        BlockEntityHollowFire.WestDoorControl when fire?.WestLifted == true =>
        [
          DropLeafHelp,
      ],
        BlockEntityHollowFire.EastDoorControl when fire?.EastLifted == true =>
        [
          DropLeafHelp,
      ],
        BlockEntityHollowFire.WestDoorControl
        or BlockEntityHollowFire.EastDoorControl => [LeafHelp],
        BlockEntityHollowFire.WestLeverControl
        or BlockEntityHollowFire.EastLeverControl => [LeverHelp],
        BlockEntityHollowFire.CockControl => [CockHelp],
        BlockEntityHollowFire.FuelControl => FuelHelp(
          world.Api,
          fire is null or { TakesCoke: true },
          fire is null or { CanIgnite: true, Coke: > 0f }
        ),
        _ => InHollow(selection, clickedCell, out _, out _)
          ? MouthHelp(
            fire is null
              || fire.HasFreePlaceFor(
                forPlayer.InventoryManager?.ActiveHotbarSlot?.Itemstack
              ),
            fire is { HasStock: true }
          )
          : null,
      };
    return hit is null
      ?
      [
        .. base.GetPlacedBlockInteractionHelp(
          world,
          new BlockSelection { Position = principal },
          forPlayer
        ) ?? [],
      ]
      : hit;
  }

  private static WorldInteraction Verb(string lang) =>
    new() { ActionLangCode = lang, MouseButton = EnumMouseButton.Right };

  private static readonly WorldInteraction LeafHelp = Verb(
    "iiex:blockhelp-hollowfire-leaf"
  );

  private static readonly WorldInteraction DropLeafHelp = Verb(
    "iiex:blockhelp-hollowfire-leaf-drop"
  );

  private static readonly WorldInteraction LeverHelp = Verb(
    "iiex:blockhelp-hollowfire-lever"
  );

  private static readonly WorldInteraction CockHelp = Verb(
    "iiex:blockhelp-hollowfire-cock"
  );

  private static WorldInteraction[] MouthHelp(bool canLay, bool stockLies) =>
    [
      .. canLay
        ? [Verb("iiex:blockhelp-hollowfire-lay")]
        : Array.Empty<WorldInteraction>(),
      .. stockLies
        ?
        [
          new WorldInteraction
          {
            ActionLangCode = "iiex:blockhelp-hollowfire-take",
            MouseButton = EnumMouseButton.Right,
            Itemstacks = [],
          },
        ]
        : Array.Empty<WorldInteraction>(),
    ];

  private static WorldInteraction[] FuelHelp(
    ICoreAPI api,
    bool takesCoke,
    bool canLight
  ) {
    var rows = new List<WorldInteraction>();
    if (takesCoke) {
      WorldInteraction coke = Verb("iiex:blockhelp-hollowfire-coke");
      coke.Itemstacks =
      [
        .. new[]
        {
          "game:coke",
          "game:charcoal",
          "game:ore-bituminouscoal",
          "game:ore-anthracite",
        }
          .Select(code => api.World.GetItem(new AssetLocation(code)))
          .OfType<Item>()
          .Select(item => new ItemStack(item)),
      ];
      rows.Add(coke);
    }
    if (canLight) {
      WorldInteraction light = Verb("iiex:blockhelp-hollowfire-light");
      light.HotKeyCode = "shift";
      light.Itemstacks = [.. BlockBehaviorCanIgnite.CanIgniteStacks(api, true)];
      rows.Add(light);
    }
    return [.. rows];
  }

  /// <inheritdoc/>
  public HandbookControl[] GetHandbookOperatingHelp(ICoreClientAPI capi) =>
    [
      new("iiex:handbook-control-hollowfire-leaf", [LeafHelp, DropLeafHelp]),
      new("iiex:handbook-control-hollowfire-lever", [LeverHelp]),
      new("iiex:handbook-control-hollowfire-cock", [CockHelp]),
      new("iiex:handbook-control-hollowfire-mouth", MouthHelp(true, true)),
      new("iiex:handbook-control-hollowfire-fuel", FuelHelp(capi, true, true)),
    ];

  #endregion
}
