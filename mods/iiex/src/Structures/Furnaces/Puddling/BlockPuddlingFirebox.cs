using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Registries;
using ExpandedLib.Rendering;
using ExpandedLib.Structures;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.Furnaces.BlastFurnace;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Firebox;
using IronIndustryExpanded.Structures.Furnaces.Puddling.Casing;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using BlockBehaviorCanIgnite = Vintagestory.GameContent.BlockBehaviorCanIgnite;
using EnumIgniteState = Vintagestory.GameContent.EnumIgniteState;
using IIgnitable = Vintagestory.GameContent.IIgnitable;

namespace IronIndustryExpanded.Structures.Furnaces.Puddling;

/// <summary>The puddling furnace's fire end: a grate and a fireplace behind its fire-hole plate, laid in
/// seven stages over 25 cells. One block entity holds both fuel beds.</summary>
[BlockRegister]
public partial class BlockPuddlingFirebox
  : BlockFilledMegastructure,
    IFillerHost,
    IFillerLightSource,
    IFillerInteractionTarget,
    IClickPipelineHost,
    IExBlockDefProvider,
    IFinishedLook,
    IIgnitable {
  /// <inheritdoc/>
  public string[] FinishedElements =>
    [
      .. BlockEntityPuddlingFirebox
        .ElementsFor(true, 0, 0, 0, 0)
        .Select(group => $"{group}/*"),
    ];

  /// <summary>Structure-local cell of the grate's firebox role.</summary>
  public static readonly Vec3i GrateCell = new(0, 1, -1);

  /// <summary>Structure-local cell of the fire-hole plate's firebox role.</summary>
  public static readonly Vec3i FireplaceCell = new(0, 1, 0);

  /// <summary>The id of the firing hole's control in the fire-hole plate, where both beds are charged.</summary>
  public const string MouthControl = "mouth";

  /// <summary>Element group that draws both fuel beds' courses.</summary>
  public const string BedElement = "Coke";

  /// <summary>Layer-name prefix of the grate bed's courses.</summary>
  public const string GrateLayerPrefix = "CokeG";

  /// <summary>Layer-name prefix of the fireplace bed's courses.</summary>
  public const string FireplaceLayerPrefix = "CokeL";

  /// <summary>Element group of the pile drawn over the fireplace bed.</summary>
  public const string LedgeElement = "Coke/LedgeCoal";

  /// <summary>The ledge pile's cubes under <see cref="LedgeElement"/>, lowest first; a burnt-down fireplace keeps the first of them.</summary>
  public static readonly string[] LedgeCubes =
  [
    "Cube15",
    "Cube16",
    "Cube17",
    "Cube18",
  ];

  /// <summary>Units the fireplace bed holds when full.</summary>
  public const int FireplaceCapacity = 9;

  #region Code-first definition

  private static ConstructionStage Courses(
    ConstructionStage s,
    string domain,
    int common,
    int mortar
  ) =>
    s.RequireCommon(domain, common)
      .Require("game:mortar", mortar, $"{domain}:rcc-ingredient-mortar")
      .Tool(StageTools.Trowel);

  // One stack per kind in the general tab and the domain's own, each naming its kind.
  private static JArray CreativeStacks(string domain) =>
    [
      new JObject
      {
        ["tabs"] = new JArray("general", domain),
        ["stacks"] = new JArray(
          PartBrick.Codes.Select(code => new JObject
          {
            ["type"] = "block",
            ["code"] = $"{domain}:furnace-puddlingfirebox-n",
            ["attributes"] = new JObject { [PartBrick.Key] = code },
          })
        ),
      },
    ];

  // The drawn hand alone; PuddlingMirrorDefinitions gives the mirrored one.
  public static IEnumerable<ExBlockDef> Definitions(string domain) =>
    [Hand(domain, mirrored: false)];

  /// <summary>The part's definition in one hand.</summary>
  internal static ExBlockDef Hand(string domain, bool mirrored) {
    string type = PuddlingFrame.TypeOf("puddlingfirebox", mirrored);
    ExBlockDef def = ExBlockDef
      .Create(domain, BlockFurnaceCoreBase.FurnaceCode, "furnace/" + type)
      .Class<BlockPuddlingFirebox>()
      .EntityClass<BlockEntityPuddlingFirebox>()
      // The grate is declared first: the entity reads the first plain bed as the grate.
      .EntityBehavior<BEBehaviorFuelBed>(
        new JObject {
          ["bedElement"] = BedElement,
          ["layerPrefix"] = GrateLayerPrefix,
          ["layers"] = 6,
        }
      )
      .EntityBehavior<BEBehaviorSecondFuelBed>(
        new JObject {
          ["bedElement"] = BedElement,
          ["layerPrefix"] = FireplaceLayerPrefix,
          ["layers"] = 6,
          ["capacity"] = FireplaceCapacity,
        }
      )
      .Material(EnumBlockMaterial.Ceramic)
      .MaxStackSize(1)
      .HiddenInHand()
      .Behavior("MultiblockStructure")
      .Behavior("ExOrientable")
      .BothHands("puddlingfirebox")
      .Behavior("BlockEntityInteract")
      .NoDrops()
      .Construction(c =>
        c.PaidTexture("common", $"{PartBrick.Key}-{{{PartBrick.Key}}}")
          .PlacedKey(PartBrick.Key)
          .Stage("base", _ => { })
          .Stage("first-course", s => Courses(s, domain, 12, 2))
          .Stage(
            "grate",
            s =>
              s.Require(
                  $"{domain}:castgratebar",
                  4,
                  $"{domain}:rcc-ingredient-fireboxgratebars"
                )
                .Require(
                  $"{domain}:castplate-casing",
                  3,
                  $"{domain}:rcc-ingredient-fireboxcasing"
                )
                .Tool(StageTools.Hammer)
          )
          .Stage("second-course", s => Courses(s, domain, 15, 2))
          .Stage("third-course", s => Courses(s, domain, 2, 1))
          .Stage("fourth-course", s => Courses(s, domain, 13, 2))
          .Stage(
            "irons",
            s =>
              s.Require(
                  $"{domain}:castplate-casing",
                  3,
                  $"{domain}:rcc-ingredient-fireboxcasing"
                )
                .Require(
                  $"{domain}:castbuckstay",
                  1,
                  $"{domain}:rcc-ingredient-fireboxbuckstay"
                )
                .Require(
                  $"{domain}:bolt",
                  BoltBundles.Of(12),
                  $"{domain}:rcc-ingredient-bolt"
                )
                .Tool(StageTools.Wrench)
          )
      )
      // `type` names the family member; every furnace part shares the code `iiex:furnace`.
      .VariantGroup("type", type)
      .SideVariant()
      .Attribute("placed", new { front = "south", worked = true })
      .ShapeByTypePerOrientation("iiex:furnace/" + type, 0)
      // The courses, irons and both beds are drawn by the block entity.
      .ShapeSelectiveElements("Stage0/*")
      .Attribute("heatGlow", BlockFirebox.BedHeatGlow)
      .Texture("burned", "game:block/clay/vessel/sides/burned")
      .Texture(BlockFirebox.FuelTexture, "game:block/coal/coke")
      .Texture("bituminous", "game:block/coal/bituminous")
      .Texture("anthracite", "game:block/coal/anthracite")
      .Texture("charcoal", "game:block/coal/charcoal");
    if (!mirrored)
      def.RootKeyByType(
        "creativeinventoryStacksByType",
        "*-n",
        CreativeStacks(domain)
      );
    def.Attribute(
      "handbook",
      new JObject {
        ["page"] = "iiex-puddlingfurnace",
        ["ignoreCreativeInvStacks"] = true,
      }
    );
    if (mirrored)
      def.Handbook("furnace-puddlingfirebox-*");
    return PartBrick.Textures(
      def.Layout("iiex:furnace/" + type)
        // Three cells across the front, three along the chamber, over three courses, the third with the
        // mouth bay left open: the principal and 24 fillers.
        .FillerOffsets(
          StructureFootprint
            .Layout(f =>
              f.Origin(-1, -2)
                .Layer(
                  0,
                  """
                  # # #
                  # # #
                  # 0 #
                  """
                )
                .Layer(
                  1,
                  """
                  # # #
                  # # #
                  # # #
                  """
                )
                .Layer(
                  2,
                  """
                  + + +
                  + . .
                  + + +
                  """
                )
            )
            .Derive(
              PuddlingFurnaceLayout.Draw,
              "iiex:furnace-puddlingfirebox",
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
        .SolidNonOpaque(),
      // A stack naming no kind places PartBrick.Default.
      bare: "tier1"
    );
  }

  #endregion

  #region Light

  /// <summary>The firing hole's cell gives the fire's light, <see cref="BlockEntityPuddlingFirebox.LitGlow"/>; every
  /// other cell is dark.</summary>
  public byte[] GetFillerLightHsv(
    IBlockAccessor blockAccessor,
    BlockPos principalPos,
    BlockPos fillerPos,
    ItemStack? stack
  ) =>
    blockAccessor.GetBlockEntity(principalPos)
      is BlockEntityPuddlingFirebox { LitGlow: > 0 and var glow } fire
    && fire.GlowCell.Equals(fillerPos)
      ? [8, 7, glow]
      : base.GetLightHsv(blockAccessor, principalPos, stack);

  #endregion

  #region Brick

  /// <summary>The part's own stack carries the brick it was built from, so placing it again takes the same kind; one
  /// refractory brick drops with it for each lined face.</summary>
  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer? byPlayer,
    float dropQuantityMultiplier = 1f
  ) {
    ItemStack[] drops =
      base.GetDrops(world, pos, byPlayer, dropQuantityMultiplier) ?? [];
    if (
      world.BlockAccessor.GetBlockEntity(pos) is BlockEntityPuddlingFirebox {
        Brick: { } brick
      }
    )
      foreach (ItemStack drop in drops)
        if (drop.Block is BlockPuddlingFirebox)
          drop.Attributes.SetString(PartBrick.Key, brick);
    return [.. drops, .. BlockBandedBrick.LiningDrops(world, pos)];
  }

  /// <summary>The picked stack carries the brick the placed part was built from.</summary>
  public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos) {
    ItemStack stack = base.OnPickBlock(world, pos);
    if (
      world.BlockAccessor.GetBlockEntity(pos) is BlockEntityPuddlingFirebox {
        Brick: { } brick
      }
    )
      stack.Attributes.SetString(PartBrick.Key, brick);
    return stack;
  }

  internal const string MeshGroup = "puddlingFireboxMeshRefs";

  /// <summary>Draws the part's stack in the brick it names, in the slot, the hand and on the ground.</summary>
  public override void OnBeforeRender(
    ICoreClientAPI capi,
    ItemStack itemstack,
    EnumItemRenderTarget target,
    ref ItemRenderInfo renderinfo
  ) {
    base.OnBeforeRender(capi, itemstack, target, ref renderinfo);
    string brick = PartBrick.Of(itemstack);
    renderinfo.ModelRef = ExMeshCache.GetOrCreateRef(
      capi,
      MeshGroup,
      $"{Code.Path}|{brick}",
      () => BrickMesh(capi, brick)
    );
  }

  private MeshData BrickMesh(ICoreClientAPI capi, string brick) {
    var shape = ExMeshCache.LoadShape(capi, ExMeshCache.ShapePathOf(this))!;
    capi.Tesselator.TesselateShape(
      "puddlingfirebox item",
      ExShapeElements.Pruned(shape, Shape.SelectiveElements),
      out MeshData mesh,
      new BlockColdBlastHearth.BrickTextures(
        capi.Tesselator.GetTextureSource(this),
        brick[(brick.IndexOf(':') + 1)..]
      )
    );
    ExMesh.RotateByShape(mesh, this);
    return mesh;
  }

  public override void OnUnloaded(ICoreAPI api) {
    if (api is ICoreClientAPI)
      ExMeshCache.DisposeGroup(api, MeshGroup);
    base.OnUnloaded(api);
  }

  #endregion

  #region Charging

  /// <summary>Charges the grate and then the fireplace of the firebox that owns <paramref name="clicked"/>,
  /// which may be the part's own cell or any of its fillers.</summary>
  /// <param name="world">The world holding the part.</param>
  /// <param name="clicked">Any cell of the part.</param>
  /// <param name="stack">The fuel offered; not shrunk.</param>
  /// <param name="fill">True fills the beds; false lays one course.</param>
  /// <returns>Units taken from <paramref name="stack"/>; 0 when the cell belongs to no firebox part or the
  /// fuel is refused.</returns>
  public static int ChargeAt(
    IWorldAccessor world,
    BlockPos clicked,
    ItemStack? stack,
    bool fill = true
  ) =>
    BlockEntityStructureFiller
      .PrincipalEntityAt<BlockEntityPuddlingFirebox>(world, clicked)
      ?.Charge(stack, fill)
    ?? 0;

  private readonly ClickPipeline _clicks;

  /// <summary>A puddling firebox answering its clicks through one pipeline.</summary>
  public BlockPuddlingFirebox() =>
    _clicks = new ClickPipeline().Rule("mouth", Mouth);

  /// <summary>The construction until built; then fuel on the firing hole charges both beds.</summary>
  public ClickPipeline Clicks => _clicks;

  private ClickAnswer Mouth(StructureClick click) {
    BlockSelection principalSel = click.PrincipalSelection;
    if (
      click.World.BlockAccessor.GetBlockEntity(principalSel.Position)
      is not BlockEntityPuddlingFirebox { IsConstructed: true } be
    )
      return ClickAnswer.Pass;
    ItemSlot? active = click.Player.InventoryManager?.ActiveHotbarSlot;
    // Unhandled on both sides, or the engine never calls the iron's OnHeldInteractStart.
    if (CasingFit.IronOf(active?.Itemstack) != null)
      return ClickAnswer.Pass;
    if (active is not { Empty: false })
      return ClickAnswer.Pass;

    if (ControlHit.Of(this, be, principalSel).Id != MouthControl)
      return ClickAnswer.Pass;
    // A flame's click is the held item's: it asks IIgnitable.
    if (BEBehaviorFuelBed.IsIgniter(active.Itemstack))
      return ClickAnswer.Pass;
    if (click.World.Side != EnumAppSide.Server)
      return ClickAnswer.Taken;

    var player = click.Player as IServerPlayer;
    if (!be.Accepts(active.Itemstack)) {
      if (!be.Burns(active.Itemstack))
        return ClickAnswer.Refused("iiex-firebox-notfuel");
      be.RefuseFuel(player);
      return ClickAnswer.Taken;
    }
    int taken = ChargeAt(
      click.World,
      click.ClickedCell,
      active.Itemstack,
      click.Ctrl
    );
    if (taken == 0)
      return ClickAnswer.Refused(
        be.AcceptsInAnyBed(active.Itemstack)
          ? "iiex-firebox-full"
          : "iiex-firebox-wrongfuel"
      );
    active.TakeOut(taken);
    active.MarkDirty();
    return ClickAnswer.Taken;
  }

  #endregion

  #region Ignition

  private static BlockEntityFireboxFurnace? FurnaceAt(
    IWorldAccessor world,
    BlockPos pos
  ) =>
    (
      world.BlockAccessor.GetBlockEntity(pos) as BlockEntityPuddlingFirebox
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

  #region Placement

  /// <summary>At its seat on another standing part of the furnace only that part's side and hand; elsewhere every
  /// one.</summary>
  public override bool StandAllowed(
    IWorldAccessor world,
    Block stand,
    BlockSelection placing
  ) => PuddlingSeats.Allows(world, stand, placing.Position);

  #endregion

  #region Interaction

  bool IFillerInteractionTarget.AttachesHeldBlock(
    IWorldAccessor world,
    Block held,
    BlockPos principal,
    BlockPos clickedCell,
    BlockFacing face
  ) =>
    BlockPuddlingRoof.SeatsAt(
      held,
      principal,
      BlockPuddlingRoof.SeatFromFirebox,
      PuddlingFrame.Of(this),
      clickedCell,
      face
    );

  bool IFillerInteractionTarget.OnFillerInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) =>
    world.BlockAccessor.GetBlockEntity(principalSel.Position)
      is BlockEntityPuddlingFirebox { IsConstructed: false }
    && base.OnBlockInteractStep(secondsUsed, world, byPlayer, principalSel);

  void IFillerInteractionTarget.OnFillerInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) {
    if (
      world.BlockAccessor.GetBlockEntity(principalSel.Position)
      is BlockEntityPuddlingFirebox { IsConstructed: false }
    )
      base.OnBlockInteractStop(secondsUsed, world, byPlayer, principalSel);
  }

  WorldInteraction[] IFillerInteractionTarget.GetFillerInteractionHelp(
    IWorldAccessor world,
    BlockSelection principalSel,
    IPlayer forPlayer,
    BlockPos clickedCell
  ) => FireboxHelp(world, principalSel);

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) => FireboxHelp(world, selection);

  /// <summary>The next stage's materials while the part is unfinished; once built, on the firing hole, the
  /// charge and ignite verbs of <see cref="BlockFirebox"/>, ignite only while the furnace's <c>CanIgnite</c> holds; nothing elsewhere on a built part.</summary>
  private WorldInteraction[] FireboxHelp(
    IWorldAccessor world,
    BlockSelection principalSel
  ) {
    if (
      world.BlockAccessor.GetBlockEntity(principalSel.Position)
      is not BlockEntityPuddlingFirebox be
    )
      return [];
    if (!be.IsConstructed)
      return be.ConstructionHelp ?? [];
    if (ControlHit.Of(this, be, principalSel).Id != MouthControl)
      return [];

    var help = new List<WorldInteraction>
    {
      new()
      {
        ActionLangCode = "iiex:firebox-help-charge",
        MouseButton = EnumMouseButton.Right,
        Itemstacks = [.. BurnableStacks(world).Where(be.Accepts)],
      },
      new()
      {
        ActionLangCode = "iiex:firebox-help-fill",
        MouseButton = EnumMouseButton.Right,
        HotKeyCode = "ctrl",
        Itemstacks = [.. BurnableStacks(world).Where(be.Accepts)],
      },
    };
    if (be.Furnace is { CanIgnite: true })
      help.Add(
        new WorldInteraction {
          ActionLangCode = "iiex:firebox-help-ignite",
          MouseButton = EnumMouseButton.Right,
          HotKeyCode = "shift",
          Itemstacks = BlockBehaviorCanIgnite
            .CanIgniteStacks(world.Api, true)
            .ToArray(),
        }
      );
    return [.. help];
  }

  private static ItemStack[] BurnableStacks(IWorldAccessor world) {
    const string Key = "iiex:fireboxBurnableStacks";
    if (
      world.Api.ObjectCache.TryGetValue(Key, out object? cached)
      && cached is ItemStack[] stacks
    )
      return stacks;
    ItemStack[] built =
    [
      .. world
        .Collectibles.Where(c => c?.Code != null)
        .Select(c => new ItemStack(c))
        .Where(s => BEBehaviorFuelBed.BurnTemperatureOf(s) > 0f),
    ];
    world.Api.ObjectCache[Key] = built;
    return built;
  }

  #endregion

  #region Break safety

  /// <summary>Drops whatever fuel both beds still held and the irons and bolts the fire end's casing cells were paid.</summary>
  public override void OnBlockBroken(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1
  ) {
    if (
      world.Side == EnumAppSide.Server
      && world.BlockAccessor.GetBlockEntity(pos)
        is BlockEntityPuddlingFirebox be
    )
      foreach (BEBehaviorFuelBed? bed in new[] { be.Grate, be.Fireplace })
        if (bed?.Contents() is { } fuel) {
          bed.Clear();
          world.SpawnItemEntity(fuel, pos.ToVec3d().Add(0.5, 0.5, 0.5));
        }
    if (
      world.Side == EnumAppSide.Server
      && world.BlockAccessor.GetBlockEntity(pos)
        is BlockEntityPuddlingFirebox part
    )
      foreach (ItemStack iron in part.Casing.Drops(world))
        world.SpawnItemEntity(iron, pos.ToVec3d().Add(0.5, 0.5, 0.5));
    base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier);
  }

  #endregion
}
