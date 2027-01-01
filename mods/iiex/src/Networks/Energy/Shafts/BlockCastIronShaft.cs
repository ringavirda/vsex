using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Assembling;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Networks.Energy.Belts;
using IronIndustryExpanded.Networks.Energy.Shafts.Gears;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;

namespace IronIndustryExpanded.Networks.Energy.Shafts;

/// <summary>
/// A straight cast-iron main shaft: a cell of the "mpshaft" run, the heavy-duty parallel to a vanilla wooden
/// axle. The whole shape turns on the run's angle.
/// </summary>
[BlockRegister]
public partial class BlockCastIronShaft
  : BlockNetworkNode,
    IExBlockDefProvider,
    IHandAssemblyPart,
    IHandFitTarget,
    IHandFitCellTarget,
    IFinishedLook,
    IClickPipelineHost {
  public override string NetworkType => "mpshaft";

  string[] IFinishedLook.FinishedElements =>
    [.. ShaftEnds.Paths(api, this, 0).Select(path => path + "/*")];

  #region Code-first definition

  /// <summary>The cast-iron main shaft blocktype: a thin octagonal bar on the run's axis in three orientations,
  /// two horizontal (<c>ns</c>/<c>we</c>) and one vertical (<c>ud</c>), and the same cell with a size 1 or size 2
  /// pulley fitted, which is never placed from the hand. The shaft is fixed by hand with the hammer and one key
  /// a joint; a fit of a gear or a pulley spends one key as well. The crowbar takes a fixed piece off.</summary>
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [
      Shaft(
        ExBlockDef
          .Create(domain, "mpenergy", "mpenergy/shaft")
          .Class<BlockCastIronShaft>()
          .EntityClass<BlockEntityCastIronShaft>()
          .VariantGroup("type", "shaft")
          .VariantGroup("size", "main")
          .VariantGroup("orientation", "ns", "we", "ud")
          .ShapeByType("*-ns", "iiex:mpenergy/shaft", rotateY: 0)
          .ShapeByType("*-we", "iiex:mpenergy/shaft", rotateY: 90)
          .ShapeByType("*-ud", "iiex:mpenergy/shaft", rotateX: 90)
          .RootKey(
            "shapeInventory",
            new
            {
              @base = $"{domain}:mpenergy/shaft",
              selectiveElements = FreeForm,
            }
          )
          .CreativeCommon("*-ns")
          .Handbook("mpenergy-shaft-*")
          .SingleSelectionBox(0.3125f, 0.3125f, 0f, 0.6875f, 0.6875f, 1f)
      ),
      Shaft(
        ExBlockDef
          .Create(domain, "mpenergy", "mpenergy/shaftpulley")
          .Class<BlockCastIronPulleyShaft>()
          .EntityClass<BlockEntityCastIronShaft>()
          .HandbookExclude()
          .VariantGroup("type", "shaft")
          .VariantGroup("fit", "pulley1", "pulley2")
          .VariantGroup("orientation", "ns", "we", "ud")
          .ShapeByType(
            "*-pulley1-ns",
            "iiex:mpenergy/shaft-pulley1",
            rotateY: 0
          )
          .ShapeByType(
            "*-pulley1-we",
            "iiex:mpenergy/shaft-pulley1",
            rotateY: 90
          )
          .ShapeByType(
            "*-pulley1-ud",
            "iiex:mpenergy/shaft-pulley1",
            rotateX: 90
          )
          .ShapeByType(
            "*-pulley2-ns",
            "iiex:mpenergy/shaft-pulley2",
            rotateY: 0
          )
          .ShapeByType(
            "*-pulley2-we",
            "iiex:mpenergy/shaft-pulley2",
            rotateY: 90
          )
          .ShapeByType(
            "*-pulley2-ud",
            "iiex:mpenergy/shaft-pulley2",
            rotateX: 90
          )
      ),
      LineGear(domain),
    ];

  private static ExBlockDef LineGear(string domain) {
    ExBlockDef def = Shaft(
      ExBlockDef
        .Create(domain, "mpenergy", "mpenergy/shaftlinegear")
        .Class<BlockCastIronLineGearShaft>()
        .EntityClass<BlockEntityCastIronShaft>()
        .HandbookExclude()
        .VariantGroup("type", "shaft")
        .VariantGroup("fit", "linegear16", "linegear21", "linegear11")
        .VariantGroup("orientation", "ns", "we", "ud")
    );
    foreach (int wheel in LineGearItemDefinitions.Wheels) {
      string shape = $"iiex:mpenergy/shaft-linegear{wheel}";
      def = def.ShapeByType($"*-linegear{wheel}-ns", shape, rotateY: 0)
        .ShapeByType($"*-linegear{wheel}-we", shape, rotateY: 90)
        .ShapeByType($"*-linegear{wheel}-ud", shape, rotateX: 90);
    }
    return def;
  }

  /// <summary>The element paths of <c>shaft.json</c> a held, dropped or inventory shaft shows: the barrel and both lap
  /// cuts, the N end's lower lip and the S end's upper, with no key.</summary>
  internal static readonly string[] FreeForm =
  [
    "Shaft1/Core",
    "Shaft1/Shaft2",
    "Shaft1/Chamfer1",
    "Shaft1/Chamfer2",
    "Shaft1/Chamfer3",
    "Shaft1/Chamfer4",
    "Shaft1/EndNLipN/*",
    "Shaft1/EndNJoint/*",
    "Shaft1/EndSLipS/*",
    "Shaft1/EndSJoint/*",
  ];

  /// <summary>The tool, key and counts every shaft-run def opts in with.</summary>
  internal static ExBlockDef Assembled(ExBlockDef def) =>
    def.HandAssembly(
      "game:hammer-*",
      ConstructionStage.AnyOfCode(FastenerItemDefinitions.KeyCodes("iiex")),
      1,
      perFit: 1,
      takeOff: "game:crowbar-*"
    );

  private static ExBlockDef Shaft(ExBlockDef def) =>
    Assembled(def)
      .Material(EnumBlockMaterial.Metal)
      .Sound("walk", "game:walk/stone")
      .Sound("place", "game:block/anvil")
      .MaxStackSize(16)
      .NetworkOriented()
      .EntityBehavior<BEBehaviorTurningParts>()
      .EntityBehavior<BEBehaviorPulley>()
      .EntityBehavior<BEBehaviorMpBelt>()
      .EntityBehavior<BEBehaviorMpMesh>()
      .EntityBehavior<BEBehaviorLineGear>()
      // The drawn 4 voxels across along the shaft axis, rotated per orientation by the base; the selection box is wider.
      .SingleCollisionBox(0.375f, 0.375f, 0f, 0.625f, 0.625f, 1f)
      .SideSolid(false)
      .LightAbsorption(0)
      .SideOpaque(false)
      .Texture("brass", "game:block/metal/plate/brass")
      // Drawn by the supports, whose shapes tessellate with this block's textures.
      .Texture("iron-forged", "iiex:block/metal/iron-forged");

  #endregion

  #region Drops

  /// <summary>The shaft carrying the cell's strain; a parted cell gives its metal as bits instead.</summary>
  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer? byPlayer,
    float dropQuantityMultiplier = 1f
  ) =>
    ShaftStrain.ShaftOf(
      world,
      pos,
      base.GetDrops(world, pos, byPlayer, dropQuantityMultiplier)
        .FirstOrDefault()
    );

  public override void GetHeldItemInfo(
    ItemSlot inSlot,
    StringBuilder dsc,
    IWorldAccessor world,
    bool withDebugInfo
  ) {
    base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
    ShaftStrain.Append(dsc, inSlot.Itemstack, "iiex:shaft-strain");
  }

  #endregion

  #region Ends

  /// <summary>Works the cell's ends out again after a neighbour changed, and queues the cell for <see cref="ShaftDropSystem"/>
  /// when the neighbour is gone. Server side only.</summary>
  public override void OnNeighbourBlockChange(
    IWorldAccessor world,
    BlockPos pos,
    BlockPos neibpos
  ) {
    base.OnNeighbourBlockChange(world, pos, neibpos);
    if (world.Side == EnumAppSide.Server) {
      var shaft =
        world.BlockAccessor.GetBlockEntity(pos) as BlockEntityCastIronShaft;
      shaft?.RefreshEnds();
      if (shaft != null && ShaftSupports.IsMember(this))
        KeepSupport(world, shaft, pos, neibpos);
    }
    ShaftDropSystem.Notify(world, pos, neibpos);
  }

  private static void KeepSupport(
    IWorldAccessor world,
    BlockEntityCastIronShaft shaft,
    BlockPos pos,
    BlockPos neibpos
  ) {
    IBlockAccessor accessor = world.BlockAccessor;
    if (shaft.Support is >= 0 and <= 5) {
      BlockFacing face = BlockFacing.ALLFACES[shaft.Support];
      if (ShaftSupports.Wall(accessor, pos, face))
        return;
      shaft.SetSupport(BlockEntityCastIronShaft.DrawsNone);
      ShaftSupports.Refill(world, pos);
    } else if (
        shaft.Support == BlockEntityCastIronShaft.DrawsNone
        && !ShaftSupports.JoinedTo(accessor, pos, neibpos)
      )
      ShaftSupports.Refill(world, pos);
  }

  #endregion

  #region Span

  /// <summary>Refuses a shaft variant whose cell would leave the free run it joins past the span or overhang limits.</summary>
  /// <param name="world">The world the part is placed in.</param>
  /// <param name="pos">The cell the candidate would fill.</param>
  /// <param name="candidate">The variant that would stand there.</param>
  /// <param name="failureCode"><c>iiex-shaft-supports</c>, <c>iiex-shaft-supports-junction</c>, <c>iiex-shaft-span</c> or <c>iiex-shaft-overhang</c>, each with its counts after <c>|</c>, on a refusal; null otherwise.</param>
  /// <returns>False when <see cref="ShaftSupports.SpanRefusal"/> names a code.</returns>
  public virtual bool Allows(
    IWorldAccessor world,
    BlockPos pos,
    Block candidate,
    out string? failureCode
  ) {
    failureCode = ShaftSupports.SpanRefusal(
      world.BlockAccessor,
      pos,
      candidate
    );
    return failureCode == null;
  }

  #endregion

  #region Fit a bevel gear or a pulley

  /// <inheritdoc/>
  public ClickPipeline Clicks { get; }

  /// <summary>Builds the shaft's clicks.</summary>
  public BlockCastIronShaft() =>
    Clicks = new ClickPipeline()
      .Rule("pulley", PulleyClick)
      .Rule("fixed", FixedClick)
      .Rule("linegear", LineGearClick)
      .Rule("bevelgear", BevelGearClick);

  /// <summary>A pulley or a bevel-gear item is fitted by the hand-assembly handler, never by a plain click: in
  /// survival the click says the hammer is needed. An empty hand while sneaking takes the belt off a belted
  /// pulley, through <see cref="BEBehaviorPulley"/>; the crowbar takes the pulley off. Server side only.</summary>
  public override bool OnBlockInteractStart(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) => Clicks.Run(world, byPlayer, blockSel, null);

  private ClickAnswer PulleyClick(StructureClick click) =>
    click
      .World.BlockAccessor.GetBlockEntity(click.PrincipalSelection.Position)
      ?.GetBehavior<BEBehaviorPulley>()
      ?.OnClick(click.Player, click.Player.InventoryManager?.ActiveHotbarSlot)
    == true
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;

  private ClickAnswer FixedClick(StructureClick click) =>
    TellFixed(click.World, click.Player, this, click.PrincipalSelection)
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;

  private ClickAnswer LineGearClick(StructureClick click) {
    ItemSlot? slot = click.Player.InventoryManager?.ActiveHotbarSlot;
    if (!LineGearItemDefinitions.TryRead(slot?.Itemstack, out _, out _))
      return ClickAnswer.Pass;
    if (click.World.Side != EnumAppSide.Server)
      return ClickAnswer.Taken;
    if (click.Player.WorldData.CurrentGameMode == EnumGameMode.Creative)
      LineGearFit.TryFit(
        click.World,
        click.PrincipalSelection.Position,
        click.Player,
        slot!
      );
    else
      TellNeedsTool(click.Player, this);
    return ClickAnswer.Taken;
  }

  /// <summary>The answer to a click with a bevel gear in hand: in survival, on a shaft with no fitted pulley, it
  /// says the hammer is needed.</summary>
  /// <param name="click">The click.</param>
  /// <returns><see cref="ClickAnswer.Pass"/> without a bevel gear in hand, on a fitted pulley and in
  /// creative.</returns>
  protected virtual ClickAnswer BevelGearClick(StructureClick click) {
    if (
      !BlockCastIronBevel.IsBevelGearItem(
        click.Player.InventoryManager?.ActiveHotbarSlot?.Itemstack
      )
      || click
        .World.BlockAccessor.GetBlockEntity(click.PrincipalSelection.Position)
        ?.GetBehavior<BEBehaviorPulley>()
        ?.Fitted == true
      || click.Player.WorldData.CurrentGameMode == EnumGameMode.Creative
    )
      return ClickAnswer.Pass;
    if (click.World.Side == EnumAppSide.Server)
      TellNeedsTool(click.Player, this);
    return ClickAnswer.Taken;
  }

  /// <summary>A click with the piece's take-off tool on a fixed piece: the take-off is made by holding the
  /// control, so the click only tells the player the piece is fixed. Server side only.</summary>
  /// <returns>True when the click was such a one and is answered; false when the piece is not fixed or the hand
  /// holds something else.</returns>
  internal static bool TellFixed(
    IWorldAccessor world,
    IPlayer byPlayer,
    Block block,
    BlockSelection blockSel
  ) {
    ItemSlot? slot = byPlayer.InventoryManager?.ActiveHotbarSlot;
    if (
      slot?.Itemstack?.Collectible?.Code is not { } held
      || world
        .BlockAccessor.GetBlockEntity(blockSel.Position)
        ?.GetBehavior<BEBehaviorAssembled>()
        is not { Fixed: true }
      || HandAssemblySpec.Of(block) is not { } spec
      || !WildcardUtil.Match(spec.TakeOffTool, held.ToString())
    )
      return false;
    if (world.Side == EnumAppSide.Server) {
      const string code = "exlib-handassembly-fixed";
      (byPlayer as IServerPlayer)?.SendIngameError(
        code,
        Lang.Get("game:placefailure-" + code)
      );
    }
    return true;
  }

  /// <summary>Tells a player that fitting onto <paramref name="block"/> needs its hand-assembly tool in the off
  /// hand and is made by sneaking and holding the right button. Does nothing off the server.</summary>
  internal static void TellNeedsTool(IPlayer player, Block block) {
    if (player is not IServerPlayer server)
      return;
    string tool = HandAssemblySpec.Of(block)?.Tool ?? "game:hammer-*";
    string path = tool[(tool.IndexOf(':') + 1)..];
    int dash = path.IndexOf('-');
    string noun = Lang.GetL(
      server.LanguageCode,
      "exlib:handassembly-tool-" + (dash < 0 ? path : path[..dash])
    );
    const string code = "exlib-handassembly-needstool";
    server.SendIngameError(
      code,
      Lang.GetL(server.LanguageCode, "game:placefailure-" + code, noun)
    );
  }

  /// <summary>The pulley shaft a pulley makes of a bare shaft, or the line gear shaft a line gear does, with the
  /// refusal the fit meets in <paramref name="failureCode"/>; null for a pulley or line gear on a fitted, sheared or
  /// unsupported cell, or an item that fits nothing, a bevel gear included: that fit is
  /// <see cref="IHandFitCellTarget"/>'s. Asks no land claim: <see cref="Fit"/> does, for its player.</summary>
  public virtual Block? FitResult(
    IBlockAccessor accessor,
    BlockPos pos,
    ItemStack held,
    out string? failureCode
  ) {
    failureCode = null;
    BEBehaviorPulley? pulley = accessor
      .GetBlockEntity(pos)
      ?.GetBehavior<BEBehaviorPulley>();
    string orientation = Orientation ?? "ns";
    if (LineGearItemDefinitions.TryRead(held, out int wheel, out _)) {
      failureCode = LineGearFit.Failure(accessor, pos, wheel);
      return
        failureCode
          is "iiex-linegear-fitted"
            or "iiex-linegear-sheared"
            or "iiex-linegear-unsupported"
        ? null
        : accessor.GetBlock(
          CodeWithPath($"mpenergy-shaft-linegear{wheel}-{orientation}")
        );
    }
    if (!PulleyItemDefinitions.TryRead(held, out int size, out _))
      return null;
    if (pulley == null)
      return null;
    failureCode = pulley.FitRefusal(size);
    return
      failureCode
        is "iiex-pulley-fitted"
          or "iiex-pulley-sheared"
          or "iiex-pulley-on-support"
      ? null
      : accessor.GetBlock(
        CodeWithPath($"mpenergy-shaft-pulley{size}-{orientation}")
      );
  }

  /// <summary>Fits the pulley or line gear <see cref="FitResult"/> named, spending the item unless the player is in
  /// creative.</summary>
  public virtual bool Fit(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer player,
    ItemSlot held,
    ref string failureCode
  ) {
    bool spend = player.WorldData.CurrentGameMode != EnumGameMode.Creative;
    if (LineGearItemDefinitions.TryRead(held.Itemstack, out int wheel, out _)) {
      string? refused = LineGearFit.Fit(world, pos, held, wheel, spend, player);
      failureCode = refused ?? failureCode;
      return refused == null;
    }
    if (
      world.BlockAccessor.GetBlockEntity(pos)?.GetBehavior<BEBehaviorPulley>()
      is not { } pulley
    )
      return false;
    bool fitted = pulley.Fit(held, spend, out string? refusal, player);
    failureCode = refusal ?? failureCode;
    return fitted;
  }

  // The pulley or wheel group of the fitted block's shape, without the shaft that already stands.
  IReadOnlyList<HandFitMesh>? IHandFitTarget.FitGhost(
    ICoreClientAPI capi,
    BlockPos pos,
    Block result
  ) {
    if (result is BlockCastIronLineGearShaft gear)
      return gear.WheelGhost(capi, pos) is { } wheel ? [wheel] : null;
    MeshData? mesh = ExMeshCache.GetOrCreate(
      capi,
      result,
      "fitghost",
      () => {
        capi.Tesselator.TesselateShape(
          "block",
          result.Code,
          result.Shape,
          out MeshData drawn,
          capi.Tesselator.GetTextureSource(result),
          selectiveElements: ["Pulley/*"]
        );
        return drawn;
      }
    );
    return mesh == null ? null : [new HandFitMesh(mesh, new Vec3d(0, 0, 0))];
  }

  /// <summary>What fitting a bevel gear on this cell costs: no companions and one key.</summary>
  /// <param name="accessor">The accessor of the world the cell stands in.</param>
  /// <param name="pos">This shaft's cell.</param>
  /// <param name="failureCode"><c>iiex-bevel-unsupported</c> when neither the cell nor a shaft cell joined to it is <see cref="ShaftSupports.Supported"/>; a refusal the subclass names; null when the fit is accepted.</param>
  /// <returns>The plan; null for a pulleyed cell, which takes no gear.</returns>
  protected virtual HandFitPlan? GearPlan(
    IBlockAccessor accessor,
    BlockPos pos,
    out string? failureCode
  ) {
    failureCode = null;
    if (
      accessor.GetBlockEntity(pos)?.GetBehavior<BEBehaviorPulley>()
        is { Fitted: true }
      || accessor.GetBlock(pos) is BlockCastIronLineGearShaft
    )
      return null;
    if (!ShaftSupports.BevelFits(accessor, pos))
      failureCode = "iiex-bevel-unsupported";
    return new HandFitPlan([], 1);
  }

  HandFitPlan? IHandFitCellTarget.Plan(
    IBlockAccessor accessor,
    BlockPos principal,
    HandFitPoint at,
    ItemStack held,
    out string? failureCode
  ) {
    failureCode = null;
    return BlockCastIronBevel.IsBevelGearItem(held)
      ? GearPlan(accessor, principal, out failureCode)
      : null;
  }

  IReadOnlyList<HandFitMesh>? IHandFitCellTarget.Ghost(
    ICoreClientAPI capi,
    BlockPos principal,
    HandFitPoint at,
    ItemStack held,
    HandFitPlan plan
  ) {
    return
      capi.World.GetBlock(
        CodeWithPath("mpenergy-bevel-" + (Orientation ?? "ns"))
      )
        is { } bevel
      ? BlockCastIronBevel.GearGhost(
        capi,
        bevel,
        new(["HubS/*"], [], ThroughEndAt(at), null)
      )
      : null;
  }

  /// <summary>Swaps this cell for the bevel of the same axis, keyed on the main end the hit points at, and takes
  /// one gear from <paramref name="held"/>, unless <see cref="GearPlan"/> refuses or the "mpshaft" run refuses the
  /// bevel: then the cell stays a shaft and no gear is taken. The cell's hand-assembly record, the
  /// records its neighbours hold toward it, its saved support state, its strain and its parting survive the swap. Server side only.</summary>
  bool IHandFitCellTarget.Fit(
    IWorldAccessor world,
    BlockPos principal,
    HandFitPoint at,
    IPlayer player,
    ItemSlot held,
    ref string failureCode
  ) {
    IBlockAccessor accessor = world.BlockAccessor;
    if (
      !BlockCastIronBevel.IsBevelGearItem(held.Itemstack)
      || world.GetBlock(CodeWithPath("mpenergy-bevel-" + (Orientation ?? "ns")))
        is not { } bevel
    )
      return false;
    if (
      GearPlan(accessor, principal, out string? refusal) == null
      || refusal != null
    ) {
      failureCode = refusal ?? failureCode;
      return false;
    }
    string code = "";
    var system = world.Api?.ModLoader.GetModSystem<BlockNetworkModSystem>();
    if (
      system != null
      && !system.CanPlaceMember(
        accessor,
        principal,
        bevel,
        NetworkType,
        ref code
      )
    ) {
      failureCode = code;
      return false;
    }
    var kept = new KeptRecords(accessor, principal);
    var bare = accessor.GetBlockEntity(principal) as BlockEntityCastIronShaft;
    int support = bare?.Support ?? BlockEntityCastIronShaft.Undecided;
    float strain = bare?.Strain ?? 0f;
    bool sheared = bare?.Sheared == true;
    accessor.SetBlock(bevel.BlockId, principal);
    kept.Restore(accessor, principal);
    if (accessor.GetBlockEntity(principal) is BlockEntityCastIronBevel be) {
      be.SetSupport(support);
      be.Orientation = Orientation;
      BlockFacing end = ThroughEndAt(at);
      be.SetThroughEnd(end);
      be.SetMeshStrain(end, ShaftStrain.Read(held.Itemstack));
      be.Inherit(strain, sheared);
    }
    if (player.WorldData.CurrentGameMode != EnumGameMode.Creative) {
      held.TakeOut(1);
      held.MarkDirty();
    }
    KeepGearKeys(world, principal, 1);
    return true;
  }

  /// <summary>Adds the keys a gear fit spent to the cell's joint record, or takes keys out of it: the gears' keys
  /// return with the piece on a piece take-off and are lost with the block. Does nothing when the cell has no record;
  /// taking more than the record holds empties it. A record it begins holds shaft keys.</summary>
  /// <param name="world">The server world.</param>
  /// <param name="pos">The cell holding the gears.</param>
  /// <param name="delta">Keys to add when positive, to take out when negative.</param>
  internal static void KeepGearKeys(
    IWorldAccessor world,
    BlockPos pos,
    int delta
  ) {
    if (
      world
        .BlockAccessor.GetBlockEntity(pos)
        ?.GetBehavior<BEBehaviorAssembled>()
      is not { } record
    )
      return;
    if (record.Joint is { } joint) {
      if (joint.StackSize + delta > 0)
        joint.StackSize += delta;
      else
        record.Joint = null;
    } else if (
        delta > 0
        && world.GetItem(
          new AssetLocation(FastenerItemDefinitions.KeyCodes("iiex")[0])
        )
          is { } key
      )
      record.Joint = new ItemStack(key, delta);
    record.Blockentity.MarkDirty(true);
  }

  private BlockFacing ThroughEndAt(HandFitPoint at) =>
    BevelJunction.AimedFace(at.Hit, BevelJunction.AxisOf(Orientation), false);

  /// <summary>A plain shaft gives back no fitted part: its pieces come off as the whole.</summary>
  /// <returns>Null.</returns>
  public virtual HandFitRemoval? FittedAt(
    IBlockAccessor accessor,
    BlockPos principal,
    HandFitPoint at
  ) => null;

  /// <summary>Takes nothing off.</summary>
  /// <returns>False.</returns>
  public virtual bool TakeOff(
    IWorldAccessor world,
    BlockPos principal,
    HandFitPoint at,
    IPlayer player
  ) => false;

  /// <summary>Adds the fit gesture to the help while the main hand holds a bevel gear this cell takes; the line
  /// shows the gear.</summary>
  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    WorldInteraction[] help =
      base.GetPlacedBlockInteractionHelp(world, selection, forPlayer) ?? [];
    if (
      !BlockCastIronBevel.IsBevelGearItem(
        forPlayer.InventoryManager.ActiveHotbarSlot.Itemstack
      )
      || GearPlan(world.BlockAccessor, selection.Position, out _) == null
    )
      return help;
    return WithGearFitHelp(world, this, help);
  }

  /// <summary>Appends the gear fit row to <paramref name="help"/>, its stacks the bevel gear the fit spends.</summary>
  /// <returns>The help unchanged when the block has no hand-assembly spec or the world has no bevel gear.</returns>
  internal static WorldInteraction[] WithGearFitHelp(
    IWorldAccessor world,
    Block block,
    WorldInteraction[] help
  ) {
    if (
      HandAssemblySpec.Of(block) is null
      || world.GetItem(new AssetLocation(BlockCastIronBevel.GearItemCode))
        is not { } gear
    )
      return help;
    return
    [
      .. help,
      new WorldInteraction
      {
        ActionLangCode = "iiex:blockhelp-gear-fit",
        MouseButton = EnumMouseButton.Right,
        HotKeyCode = "shift",
        Itemstacks = [new ItemStack(gear)],
      },
    ];
  }

  /// <summary>The hand-assembly record of a cell and the fasteners its neighbours hold toward it, read before a
  /// <c>SetBlock</c> drops them and written back after.</summary>
  internal sealed class KeptRecords {
    private readonly bool _fixed;
    private readonly ItemStack?[] _own = new ItemStack?[6];
    private readonly bool[] _ownFree = new bool[6];
    private readonly ItemStack?[] _toward = new ItemStack?[6];
    private readonly bool[] _towardFree = new bool[6];
    private readonly ItemStack? _joint;
    private readonly bool _jointFree;

    public KeptRecords(IBlockAccessor accessor, BlockPos pos) {
      BEBehaviorAssembled? record = RecordAt(accessor, pos);
      _fixed = record?.Fixed == true;
      _joint = record?.Joint;
      _jointFree = record?.JointFree == true;
      foreach (BlockFacing face in BlockFacing.ALLFACES) {
        _own[face.Index] = record?.FastenerAt(face);
        _ownFree[face.Index] = record?.FreeAt(face) == true;
        BEBehaviorAssembled? neighbour = RecordAt(accessor, pos.AddCopy(face));
        _toward[face.Index] = neighbour?.FastenerAt(face.Opposite);
        _towardFree[face.Index] = neighbour?.FreeAt(face.Opposite) == true;
      }
    }

    public void Restore(IBlockAccessor accessor, BlockPos pos) {
      if (RecordAt(accessor, pos) is { } record) {
        record.Fixed = _fixed;
        record.Joint = _joint;
        record.JointFree = _jointFree;
        foreach (BlockFacing face in BlockFacing.ALLFACES) {
          record.SetFastener(face, _own[face.Index]);
          record.SetFree(face, _ownFree[face.Index]);
        }
        record.Blockentity.MarkDirty(true);
      }
      foreach (BlockFacing face in BlockFacing.ALLFACES)
        if (RecordAt(accessor, pos.AddCopy(face)) is { } neighbour) {
          neighbour.SetFastener(face.Opposite, _toward[face.Index]);
          neighbour.SetFree(face.Opposite, _towardFree[face.Index]);
          neighbour.Blockentity.MarkDirty();
        }
    }

    private static BEBehaviorAssembled? RecordAt(
      IBlockAccessor accessor,
      BlockPos pos
    ) => accessor.GetBlockEntity(pos)?.GetBehavior<BEBehaviorAssembled>();
  }

  #endregion
}
