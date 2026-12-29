using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Assembling;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Rendering;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockNetworkMolten.BlockEntities;
using IronIndustryExpanded.BlockStructures.Casting.BlockEntities;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using IronIndustryExpanded.BlockStructures.Ladle.Blocks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.BlockNetworkMolten.Blocks;

/// <summary>The base molten-canal block: a node of the "molten" network, laid by projection, that carries liquid metal.</summary>
[BlockRegister]
public partial class BlockMoltenCanal
  : BlockNetworkNode,
    IExBlockDefProvider,
    ICrowbarVerb,
    IHandAssemblyPart,
    IHandFitCellTarget,
    ISurfaceSource,
    IClickPipelineHost {
  public override string NetworkType => "molten";

  // AllowedOrientations is inherited from BlockNetworkNode, resolved per subclass by runtime type.

  #region Code-first definition

  /// <summary>The metal's surface as the shape's surface file gives it.</summary>
  internal SurfaceRegion MetalSurface =>
    MoltenSurfaces.Of(Shape.Base, MoltenSurfaces.Metal);

  /// <inheritdoc/>
  public virtual IEnumerable<SurfaceUse> SurfaceUses() {
    yield return MoltenSurfaces.Use(Shape.Base, MoltenSurfaces.Metal);
  }

  /// <summary>The molten-canal blocktypes: the four canal shapes (straight, bend, tjunction, xjunction)
  /// in the brick skin.</summary>
  public static IEnumerable<ExBlockDef> Definitions(string domain) {
    foreach (CanalSkin skin in CanalSkins)
      foreach (CanalTypeSpec type in CanalTypes)
        yield return CanalDef(domain, skin, type);
  }

  // Shared by the endpoint subclasses (start, tap) for their material, sounds, texture and variants.
  protected internal sealed record CanalSkin(
    string Folder,
    EnumBlockMaterial Material,
    bool HasPlaceSound,
    System.Action<ExBlockDef> Variants,
    System.Action<ExBlockDef> Texture
  );

  private sealed record CanalTypeSpec(
    string Type,
    int MaxStack,
    string[] Orientations,
    string CreativeSelector,
    (string Wildcard, int? RotateY)[] Shapes
  );

  protected internal static readonly CanalSkin[] CanalSkins =
  [
    new(
      "canal/brick",
      EnumBlockMaterial.Ceramic,
      HasPlaceSound: true,
      Variants: d =>
        d.VariantGroup(
          "brick",
          "fire",
          "black",
          "brown",
          "cream",
          "gray",
          "orange",
          "red",
          "tan"
        ),
      Texture: d =>
        d.Texture(
            "granite1",
            "game:block/clay/brick/four/running/cream1",
            "game:block/clay/brick/four/running/{brick}1"
          )
          .Texture("cast-iron1", "iiex:block/metal/castiron")
          .Texture("iron5", "game:block/metal/sheet-plain/iron5")
    ),
  ];

  protected static readonly CanalSkin BrickSkin = CanalSkins.First(s =>
    s.Folder == "canal/brick"
  );

  /// <summary>Item code of the tool the canal pieces and the slope runner are laid with.</summary>
  protected internal const string LayingTool = "iiex:trowel-*";

  private static readonly CanalTypeSpec[] CanalTypes =
  [
    new(
      "straight",
      8,
      ["ns", "we"],
      "*-straight-*-ns",
      [("*-straight-*-ns", null), ("*-straight-*-we", 90)]
    ),
    new(
      "bend",
      4,
      ["nw", "se", "en", "ws"],
      "*-bend-*-nw",
      [
        ("*-bend-*-nw", null),
        ("*-bend-*-en", 270),
        ("*-bend-*-se", 180),
        ("*-bend-*-ws", 90),
      ]
    ),
    new(
      "tjunction",
      4,
      ["nes", "esw", "swn", "wne"],
      "*-tjunction-*-esw",
      [
        ("*-tjunction-*-wne", null),
        ("*-tjunction-*-nes", 270),
        ("*-tjunction-*-esw", 180),
        ("*-tjunction-*-swn", 90),
      ]
    ),
    new(
      "xjunction",
      4,
      ["nswe"],
      "*-xjunction-*-nswe",
      [("*-xjunction-*-nswe", null)]
    ),
  ];

  private static ExBlockDef CanalDef(
    string domain,
    CanalSkin skin,
    CanalTypeSpec type
  ) {
    return CanalFamilyDef(
        domain,
        $"molten/{skin.Folder}/{type.Type}",
        skin,
        type.Type,
        type.MaxStack,
        type.CreativeSelector,
        type.Orientations,
        $"iiex:molten/canal/{type.Type}",
        type.Shapes
      )
      .Class<BlockMoltenCanal>()
      .EntityClass("iiex.BlockEntityMoltenCanal")
      .HandLaid(LayingTool);
  }

  /// <summary>Builds the def surface shared by every canal-family blocktype; the caller binds its own class and entityClass, then lays it with <see cref="LayingTool"/>.
  /// A def that is not <paramref name="listed"/> stays out of the creative inventory.</summary>
  protected static ExBlockDef CanalFamilyDef(
    string domain,
    string assetName,
    CanalSkin skin,
    string type,
    int maxStack,
    string creativeSelector,
    string[] orientations,
    string shapeBase,
    (string Wildcard, int? RotateY)[] shapes,
    bool listed = true
  ) {
    var def = ExBlockDef
      .Create(domain, "molten-canal", assetName)
      .Material(skin.Material)
      .Resistance(2f)
      .Sound("walk", "game:walk/stone");
    if (skin.HasPlaceSound)
      def.Sound("place", "game:block/ceramicplace");
    def.SoundByTool(
        EnumTool.Pickaxe,
        "game:block/rock-hit-pickaxe",
        "game:block/rock-break-pickaxe"
      )
      .MaxStackSize(maxStack);
    if (listed)
      def.CreativeCommon(creativeSelector);
    def.Handbook($"molten-canal-{type}-*")
      .Behavior("Lockable")
      .VariantGroup("type", type);
    skin.Variants(def);
    def.VariantGroup("orientation", orientations).NetworkOriented();
    skin.Texture(def);
    foreach ((string wildcard, int? rotateY) in shapes)
      def.ShapeByType(wildcard, shapeBase, rotateY: rotateY);
    return def.LightAbsorption(0).NonSolid();
  }

  #endregion

  // The tee falls back to its crafted esw, every other type to its first-listed state; the start
  // block overrides it to default south.
  protected override string GetFallbackOrientation(string? type) =>
    type == "tjunction" ? "esw" : base.GetFallbackOrientation(type);

  /// <summary>Accepts every placement the aim offers.</summary>
  public virtual bool Allows(
    IWorldAccessor world,
    BlockPos pos,
    Block candidate,
    out string? failureCode
  ) {
    failureCode = null;
    return true;
  }

  /// <summary>Ranks the placement that joins the most neighbours first.</summary>
  public int CandidateRank(
    IWorldAccessor world,
    BlockSelection selection,
    Block candidate
  ) =>
    -HandAssemblyCandidates.JointsMade(
      world.BlockAccessor,
      HandAssemblyTarget
        .Resolve(world.BlockAccessor, selection, candidate)
        .Cell,
      candidate
    );

  /// <summary>False at the face a plate stands at, so the graph and the flow read the joint as closed from this cell.</summary>
  public override bool HasConnectorAt(
    IBlockAccessor world,
    BlockPos pos,
    BlockFacing face
  ) =>
    base.HasConnectorAt(world, pos, face)
    && (
      world.GetBlockEntity(pos)
        is not BlockEntityMoltenCanal { HasPlate: true } be
      || !be.HasPlateAt(face)
    );

  /// <summary>The shape's connector, ignoring the plate: a neighbour's orientation must not turn or break across a plated joint.</summary>
  protected override bool ShapeConnectorAt(
    IBlockAccessor world,
    BlockPos pos,
    BlockFacing face
  ) => HasConnectorAt(face);

  /// <summary>Emits incandescent block light scaled to the metal's temperature.</summary>
  public override byte[] GetLightHsv(
    IBlockAccessor blockAccessor,
    BlockPos pos,
    ItemStack? stack = null
  ) {
    if (
      pos != null
      && blockAccessor.GetBlockEntity(pos) is BlockEntityMoltenCanal be
    ) {
      byte val = be.LitGlow;
      if (val > 0)
        return [8, 7, val];
    }
    return base.GetLightHsv(blockAccessor, pos, stack);
  }

  public override void OnBlockPlaced(
    IWorldAccessor world,
    BlockPos pos,
    ItemStack? byItemStack
  ) {
    base.OnBlockPlaced(world, pos, byItemStack);
    UpdateEndConnectors(world, pos);
  }

  public override void OnNeighbourBlockChange(
    IWorldAccessor world,
    BlockPos pos,
    BlockPos neibpos
  ) {
    base.OnNeighbourBlockChange(world, pos, neibpos);
    UpdateEndConnectors(world, pos);
  }

  /// <summary>A canal end facing a sand casting bed's principal block, a slope runner's inlet, a ladle support's launder whose outer face looks back at the canal, or a cell of a station's footprint whose declared launder face looks back at the canal, is open into it, so it draws no end cap there and a piece laid there joins it. A vertical face never is.</summary>
  public override bool IsValidNonNetworkConnection(
    IBlockAccessor world,
    BlockPos pos,
    Block neighborBlock,
    BlockFacing face
  ) {
    if (face.IsVertical)
      return false;
    if (neighborBlock is BlockSandCastingBed)
      return true;
    if (neighborBlock is BlockMoltenCanalSlopeRunner runner)
      return runner.InletFace == face.Opposite;
    if (neighborBlock is BlockLadleSupport support)
      return support.FacingLadle == face;
    BlockPos cell = pos.AddCopy(face);
    BlockPos principal =
      neighborBlock is BlockStructureFiller
      && world.GetBlockEntity(cell)
        is BlockEntityStructureFiller { Principal: { } p }
        ? p
        : cell;
    Block station = world.GetBlock(principal);
    return station
        is BlockSandCastingSmallFlask
          or BlockSandCastingLongFlask
          or BlockSandCastingFloorFlask
      && BlockEntitySandCastingCell
        .LaunderFacingsAt(station, principal, cell)
        .Contains(face.Opposite);
  }

  protected void UpdateEndConnectors(IWorldAccessor world, BlockPos pos) {
    if (Orientation == null)
      return;

    var openConnectors = Orientation
      .Select(conn => BlockFacing.FromFirstLetter(conn))
      .Where(face =>
        world.BlockAccessor.GetBlock(pos.AddCopy(face)) is var neighbour
        && neighbour is not BlockMoltenCanal
        && !IsValidNonNetworkConnection(
          world.BlockAccessor,
          pos,
          neighbour,
          face
        )
      )
      .ToArray();

    var be = world.BlockAccessor.GetBlockEntity(pos) as BlockEntityMoltenCanal;
    be?.OpenConnectorFaces = openConnectors.Length > 0 ? openConnectors : null;
  }

  public override void OnBlockBroken(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer byPlayer,
    float dropQuantityMultiplier = 1
  ) {
    // Reads BE state ahead of base.OnBlockBroken, which calls RemoveNode and tears the network down.
    var spills = MoltenSpill.LiquidAt(world, [pos]);
    if (spills.Count > 0)
      ExSounds.PlayAt(world, pos, ExSounds.Sizzle);

    base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier);

    MoltenSpill.Land(world, spills);
  }

  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer? byPlayer,
    float dropQuantityMultiplier = 1f
  ) {
    var drops = base.GetDrops(world, pos, byPlayer, dropQuantityMultiplier);

    // Reads cached state from the still-alive BE; the network is already torn down here.
    if (world.BlockAccessor.GetBlockEntity(pos) is BlockEntityMoltenCanal be) {
      var solidifiedDrop = be.GetSolidifiedDrop(world);
      if (solidifiedDrop != null)
        drops = [.. drops, solidifiedDrop];

      foreach (BlockFacing face in be.PlateFacings)
        if (world.GetItem(PlateItemCode(be.IsForgedPlateAt(face))) is { } plate)
          drops = [.. drops, new ItemStack(plate)];
    }

    return drops;
  }

  #region Plate (separator / valve)
  private static readonly AssetLocation PlateCode = new("iiex:canalplate");
  private static readonly AssetLocation ForgedPlateCode = new(
    "iiex:canalplateforged"
  );

  private static AssetLocation PlateItemCode(bool forged) =>
    forged ? ForgedPlateCode : PlateCode;

  // The plate's boxes in the south-authored frame, in blocks, sized to the plate kind: the cast plate is two
  // voxels deep, the forged one.
  private static Cuboidf PlateSelectionSouth(bool forged) =>
    new(5 / 16f, 14 / 16f, (forged ? 15 : 14) / 16f, 11 / 16f, 19 / 16f, 1f);

  private static Cuboidf PlateCollisionSouth(bool forged) =>
    new(5 / 16f, 16 / 16f, (forged ? 15 : 14) / 16f, 11 / 16f, 19 / 16f, 1f);

  private static Cuboidf PlateBox(Cuboidf south, BlockFacing face) =>
    south.RotatedCopy(
      0,
      MoltenMeshes.EndCapRotYDeg(face),
      0,
      new Vec3d(0.5, 0.5, 0.5)
    );

  private static bool ForgedPlateAt(
    IBlockAccessor ba,
    BlockPos pos,
    BlockFacing face
  ) =>
    (ba.GetBlockEntity(pos) as BlockEntityMoltenCanal)?.IsForgedPlateAt(face)
    ?? false;

  private static string PlateControl(BlockFacing face) =>
    $"plate-{face.Code[0]}";

  private static BlockFacing[] PlateFacingsAt(
    IBlockAccessor ba,
    BlockPos pos
  ) => (ba.GetBlockEntity(pos) as BlockEntityMoltenCanal)?.PlateFacings ?? [];

  /// <summary>The boxes of what stands in the cell and is drawn there, in cell units, each with an id; they follow the block's own boxes and precede the plates'. Empty here.</summary>
  /// <param name="collision">True for the boxes a body meets: a solid thing only.</param>
  protected virtual Cuboidf[] HeldBoxes(
    IBlockAccessor blockAccessor,
    BlockPos pos,
    bool collision
  ) => [];

  /// <summary>The block's selection boxes, then the boxes of what stands in the cell (<see cref="HeldBoxes"/>), then one box per plate, in the order of <see cref="BlockEntityMoltenCanal.PlateFacings"/>.
  /// Each plate box carries the id <c>plate-&lt;face letter&gt;</c> (<c>plate-n</c>, <c>plate-e</c>, <c>plate-s</c>,
  /// <c>plate-w</c>), the first letter of the face the plate stands on.</summary>
  public override Cuboidf[] GetSelectionBoxes(
    IBlockAccessor blockAccessor,
    BlockPos pos
  ) {
    Cuboidf[] boxes = base.GetSelectionBoxes(blockAccessor, pos) ?? [];
    return
    [
      .. boxes,
      .. HeldBoxes(blockAccessor, pos, false),
      .. PlateFacingsAt(blockAccessor, pos)
        .Select(face => new CuboidfWithId(
          PlateBox(
            PlateSelectionSouth(ForgedPlateAt(blockAccessor, pos, face)),
            face
          )
        )
        {
          Id = PlateControl(face),
        }),
    ];
  }

  /// <summary>The block's collision boxes, then those of a solid standing in the cell (<see cref="HeldBoxes"/>), then the head of each plate.</summary>
  public override Cuboidf[] GetCollisionBoxes(
    IBlockAccessor blockAccessor,
    BlockPos pos
  ) {
    Cuboidf[] boxes = base.GetCollisionBoxes(blockAccessor, pos) ?? [];
    return
    [
      .. boxes,
      .. HeldBoxes(blockAccessor, pos, true),
      .. PlateFacingsAt(blockAccessor, pos)
        .Select(face =>
          PlateBox(
            PlateCollisionSouth(ForgedPlateAt(blockAccessor, pos, face)),
            face
          )
        ),
    ];
  }

  private static bool IsLevelTransport(string? type) =>
    type is "straight" or "bend" or "tjunction" or "xjunction";

  /// <summary>Whether the puddler's paddle pushes metal on from this block: the level cells.</summary>
  internal virtual bool TakesPaddle => IsLevelTransport(Type);

  private static bool IsPlate(ItemStack? stack) =>
    stack?.Collectible?.Code is { } code
    && code.Domain == PlateCode.Domain
    && (code.Path == PlateCode.Path || code.Path == ForgedPlateCode.Path);

  private readonly ClickPipeline _clicks;

  public BlockMoltenCanal() =>
    _clicks = new ClickPipeline()
      .Before("crowbar", Crowbar)
      .Before("paddle", Paddle)
      .Rule("tongs", DrawWithTongs)
      .Rule("chisel", ChipOut);

  /// <inheritdoc/>
  public ClickPipeline Clicks => _clicks;

  /// <summary>Handles the plate draw and the chip-out on a molten canal: tongs aimed at the plate draw it out, a chisel with a hammer in the off hand clears a plug. A plate is driven in as a hand fit (<see cref="IHandFitCellTarget"/>).</summary>
  public override bool OnBlockInteractStart(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) => Clicks.Run(world, byPlayer, blockSel, null);

  /// <summary>Whether the crowbar, paddle, tongs and chisel work this click; false leaves it to the later
  /// rules.</summary>
  protected virtual bool WorksMetal(StructureClick click) => true;

  private BlockEntityMoltenCanal? WorkedCell(StructureClick click) =>
    WorksMetal(click)
      ? click.World.BlockAccessor.GetBlockEntity(
        click.PrincipalSelection.Position
      ) as BlockEntityMoltenCanal
      : null;

  private ClickAnswer Crowbar(StructureClick click) =>
    WorkedCell(click) != null
    && MoltenBar.Start(click.World, click.Player, click.PrincipalSelection)
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;

  private ClickAnswer Paddle(StructureClick click) =>
    WorkedCell(click) != null
    && CanalPaddle.Start(click.World, click.Player, click.PrincipalSelection)
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;

  private ClickAnswer DrawWithTongs(StructureClick click) {
    if (
      WorkedCell(click) is not { HasPlate: true } be
      || !MoltenChisel.IsTool(click.Held, EnumTool.Tongs)
    )
      return ClickAnswer.Pass;

    BlockPos pos = click.PrincipalSelection.Position;
    BlockFacing[] plates = be.PlateFacings;
    int plateIndex =
      click.PrincipalSelection.SelectionBoxIndex
      - (
        GetSelectionBoxes(click.World.BlockAccessor, pos).Length - plates.Length
      );
    return plateIndex >= 0 && plateIndex < plates.Length
      ? DrawPlate(click.World, click.Player, pos, be, plates[plateIndex])
      : ClickAnswer.Pass;
  }

  // Requires a chisel in hand and a hammer in the off-hand.
  private ClickAnswer ChipOut(StructureClick click) =>
    WorkedCell(click) is { } be
    && be is IChiselableMolten { HasChiselableContent: true }
    && MoltenChisel.TryChisel(
      click.World,
      click.Player,
      click.PrincipalSelection.Position,
      be,
      ExSounds.StoneCrush
    ) != ChiselOutcome.NotChiseling
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;

  /// <summary>Continues the crowbar hold; any other use is the base's.</summary>
  public override bool OnBlockInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) =>
    MoltenBar.IsHeldBy(byPlayer)
      ? MoltenBar.Step(secondsUsed, world, byPlayer, blockSel)
    : CanalPaddle.IsHeldBy(byPlayer)
      ? CanalPaddle.Step(secondsUsed, world, byPlayer, blockSel)
    : base.OnBlockInteractStep(secondsUsed, world, byPlayer, blockSel);

  /// <summary>Whether a crowbar would break set metal out of this cell, see <see cref="MoltenBar.Acts"/>.</summary>
  public bool CrowbarActs(IBlockAccessor blocks, BlockPos pos) =>
    MoltenBar.Acts(blocks, pos);

  /// <summary>Ends the crowbar hold, breaking the set metal out; any other use is the base's.</summary>
  public override void OnBlockInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) {
    if (MoltenBar.IsHeldBy(byPlayer))
      MoltenBar.Stop(secondsUsed, world, byPlayer, blockSel);
    else if (CanalPaddle.IsHeldBy(byPlayer))
      CanalPaddle.Stop(byPlayer);
    else
      base.OnBlockInteractStop(secondsUsed, world, byPlayer, blockSel);
  }

  /// <summary>Whether a plate can stand at the joint of this cell's <paramref name="face"/>: a molten canal across it with a connector looking back, or a flask's launder face looking back.</summary>
  private bool JoinsAcross(
    IBlockAccessor blocks,
    BlockPos pos,
    BlockFacing face
  ) =>
    blocks.GetBlock(pos.AddCopy(face)) is var far
    && (
      far is BlockMoltenCanal canal
        ? canal.HasConnectorAt(face.Opposite)
        : far is not BlockSandCastingBed
          && IsValidNonNetworkConnection(blocks, pos, far, face)
    );

  // The connector face of this cell nearest the hit; on an exact tie the first in the orientation.
  private BlockFacing? PlateFaceAt(Vec3d hit) =>
    Orientation
      ?.Select(c => BlockFacing.FromFirstLetter(c))
      .Where(face => face is { IsHorizontal: true })
      .OrderByDescending(face =>
        (hit.X - 0.5) * face.Normali.X + (hit.Z - 0.5) * face.Normali.Z
      )
      .FirstOrDefault();

  private string? PlateRefusal(
    IBlockAccessor accessor,
    BlockPos pos,
    BlockEntityMoltenCanal be,
    BlockFacing? face
  ) {
    if (be.Solidified)
      return "iiex-canalplatesolid";
    if (face == null || !JoinsAcross(accessor, pos, face))
      return "iiex-canalplatenojoint";
    return
      be.HasPlateAt(face)
      || PlateFacingsAt(accessor, pos.AddCopy(face)).Contains(face.Opposite)
      ? "iiex-canalplatetaken"
      : null;
  }

  /// <summary>What driving the held plate at the joint nearest the hit costs: a hammer in the off hand, no
  /// companions and no fasteners. The code names the first that refuses: the cell is solidified, no canal or
  /// launder face lies across the joint, or a plate stands at the joint already.</summary>
  /// <returns>The plan; null for anything held but a plate, and on a piece that is not a level cell.</returns>
  HandFitPlan? IHandFitCellTarget.Plan(
    IBlockAccessor accessor,
    BlockPos principal,
    HandFitPoint at,
    ItemStack held,
    out string? failureCode
  ) {
    failureCode = null;
    if (
      !IsLevelTransport(Type)
      || !IsPlate(held)
      || accessor.GetBlockEntity(principal) is not BlockEntityMoltenCanal be
    )
      return null;
    failureCode = PlateRefusal(accessor, principal, be, PlateFaceAt(at.Hit));
    return new HandFitPlan([], 0, "game:hammer-*");
  }

  // The cell across the joint a plate would stand at.
  IReadOnlyList<BlockPos> IHandFitCellTarget.FurtherCells(
    IBlockAccessor accessor,
    BlockPos principal,
    HandFitPoint at
  ) => PlateFaceAt(at.Hit) is { } face ? [principal.AddCopy(face)] : [];

  IReadOnlyList<HandFitMesh>? IHandFitCellTarget.Ghost(
    ICoreClientAPI capi,
    BlockPos principal,
    HandFitPoint at,
    ItemStack held,
    HandFitPlan plan
  ) {
    if (PlateFaceAt(at.Hit) is not { } face)
      return null;
    bool forged = held.Collectible.Code.Path == ForgedPlateCode.Path;
    MeshData? mesh = ExMeshCache.GetOrCreate(
      capi,
      this,
      "plate|" + face.Code + "|" + forged,
      () =>
        MoltenMeshes.TesselatePlate(capi, capi.Tesselator, this, face, forged)
    );
    // The identity frame keeps the block's own rotation off a mesh already turned to the face.
    return mesh == null
      ? null
      : [new HandFitMesh(mesh, new Vec3d(0, 0, 0), Mat4f.Create())];
  }

  /// <summary>Stands the held plate at the joint nearest the hit and takes it from <paramref name="held"/>
  /// unless the player is in creative, refusing on the first code <see cref="IHandFitCellTarget.Plan"/>
  /// names, or where a padlock keeps the player off the struck cell or the cell across the joint. Server side
  /// only.</summary>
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
      !IsLevelTransport(Type)
      || !IsPlate(held.Itemstack)
      || accessor.GetBlockEntity(principal) is not BlockEntityMoltenCanal be
    )
      return false;
    BlockFacing? face = PlateFaceAt(at.Hit);
    if (
      ((IHandFitCellTarget)this)
        .FurtherCells(accessor, principal, at)
        .Prepend(principal)
        .Any(cell =>
          BlockLock.Refuses(
            world,
            player,
            new BlockSelection { Position = cell }
          )
        )
    ) {
      failureCode = "exlib-handassembly-locked";
      return false;
    }
    if (PlateRefusal(accessor, principal, be, face) is { } refusal) {
      failureCode = refusal;
      return false;
    }
    be.SetPlate(
      face!,
      true,
      held.Itemstack!.Collectible.Code.Path == ForgedPlateCode.Path
    );
    if (player.WorldData.CurrentGameMode != EnumGameMode.Creative) {
      held.TakeOut(1);
      held.MarkDirty();
    }
    return true;
  }

  /// <summary>Null: a driven plate is drawn with tongs, not taken off by hand.</summary>
  HandFitRemoval? IHandFitTakeOff.FittedAt(
    IBlockAccessor accessor,
    BlockPos principal,
    HandFitPoint at
  ) => null;

  bool IHandFitTakeOff.TakeOff(
    IWorldAccessor world,
    BlockPos principal,
    HandFitPoint at,
    IPlayer player
  ) => false;

  private ClickAnswer DrawPlate(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockPos pos,
    BlockEntityMoltenCanal be,
    BlockFacing plated
  ) {
    if (
      BlockLock.Refuses(
        world,
        byPlayer,
        new BlockSelection { Position = pos.AddCopy(plated) }
      )
    )
      return ClickAnswer.Pass;

    var across =
      world.BlockAccessor.GetBlockEntity(pos.AddCopy(plated))
      as BlockEntityMoltenCanal;
    if (be.Solidified || across is { Solidified: true })
      return ClickAnswer.Refused("iiex-canalplatefrozen");

    if (world.Side == EnumAppSide.Server) {
      bool liquid = be.HasMoltenMetal || across is { HasMoltenMetal: true };
      bool forged = be.IsForgedPlateAt(plated);
      be.SetPlate(plated, false);
      if (world.GetItem(PlateItemCode(forged)) is { } plate) {
        var stack = new ItemStack(plate);
        world.GiveOrDrop(byPlayer, stack, pos.ToVec3d().Add(0.5, 0.6, 0.5));
      }
      if (byPlayer.WorldData.CurrentGameMode != EnumGameMode.Creative) {
        ItemSlot? slot = byPlayer.InventoryManager.ActiveHotbarSlot;
        slot?.Itemstack?.Collectible.DamageItem(
          world,
          byPlayer.Entity,
          slot,
          1
        );
      }
      ExSounds.Play(
        world.Api,
        pos,
        liquid ? ExSounds.Sizzle : ExSounds.AnvilHitShort,
        0.8f
      );
    }
    return ClickAnswer.Taken;
  }

  /// <summary>Whether a plate could be driven into this cell at some joint: a connector face has a canal neighbour, and neither cell holds a plate on that joint.</summary>
  private bool HasFreeJoint(
    IWorldAccessor world,
    BlockPos pos,
    BlockEntityMoltenCanal be
  ) {
    if (Orientation == null)
      return false;
    foreach (char c in Orientation) {
      BlockFacing face = BlockFacing.FromFirstLetter(c);
      if (!face.IsHorizontal)
        continue;
      BlockPos nPos = pos.AddCopy(face);
      if (
        JoinsAcross(world.BlockAccessor, pos, face)
        && !be.HasPlateAt(face)
        && !PlateFacingsAt(world.BlockAccessor, nPos).Contains(face.Opposite)
      )
        return true;
    }
    return false;
  }

  /// <summary>The "chip out the solidified cell" interaction hint, or <c>null</c> when not solidified or not fully hardened.</summary>
  protected WorldInteraction? ChiselClearInteraction(
    IWorldAccessor world,
    BlockPos pos
  ) =>
    world.BlockAccessor.GetBlockEntity(pos)
      is BlockEntityMoltenCanal { Solidified: true, IsHardened: true }
      ? MoltenChisel.ChiselHelp(world, "iiex:blockhelp-canal-clearsolidified")
      : null;

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    WorldInteraction[] baseHelp =
    [
      .. base.GetPlacedBlockInteractionHelp(world, selection, forPlayer) ?? [],
      .. MoltenBar.Help(world, selection.Position),
      .. CanalPaddle.Help(world, selection.Position),
    ];

    var be =
      world.BlockAccessor.GetBlockEntity(selection.Position)
      as BlockEntityMoltenCanal;

    // Shows only on a fully hardened solidified cell.
    if (be is { Solidified: true, IsHardened: true })
      return
      [
        .. baseHelp,
        MoltenChisel.ChiselHelp(world, "iiex:blockhelp-canal-clearsolidified"),
      ];

    if (be == null || be.Solidified || !IsLevelTransport(Type))
      return baseHelp;

    WorldInteraction[] drawHelp = be.HasPlate
      ?
      [
        new WorldInteraction
        {
          ActionLangCode = "iiex:blockhelp-canal-drawplate",
          MouseButton = EnumMouseButton.Right,
          Itemstacks = TongStacks(world),
        },
      ]
      : [];

    if (HasFreeJoint(world, selection.Position, be))
      return
      [
        .. baseHelp,
        .. drawHelp,
        new WorldInteraction
        {
          ActionLangCode = "iiex:blockhelp-canal-driveplate",
          MouseButton = EnumMouseButton.Right,
          HotKeyCode = "shift",
          Itemstacks = world.GetItem(PlateCode) is { } plate
            ?
            [
              new ItemStack(plate),
              .. world.GetItem(ForgedPlateCode) is { } forged
                ? [new ItemStack(forged)]
                : Array.Empty<ItemStack>(),
            ]
            : null,
        },
      ];

    return [.. baseHelp, .. drawHelp];
  }

  private static ItemStack[]? _tongStacks;

  private static ItemStack[]? TongStacks(IWorldAccessor world) {
    _tongStacks ??=
    [
      .. world
        .SearchItems(new AssetLocation("game:tongs*"))
        .Select(i => new ItemStack(i)),
    ];
    return _tongStacks.Length > 0 ? _tongStacks : null;
  }
  #endregion
}
