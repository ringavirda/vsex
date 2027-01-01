using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Items.Fasteners;
using IronIndustryExpanded.Networks.Molten.Ladles;
using IronIndustryExpanded.Recipes;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using IronIndustryExpanded.Structures.Furnaces.Tapping;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using EnumIgniteState = Vintagestory.GameContent.EnumIgniteState;
using IIgnitable = Vintagestory.GameContent.IIgnitable;

namespace IronIndustryExpanded.Structures.Furnaces.BlastFurnace;

/// <summary>The cold blast furnace's hearth part: a 7x5x3 megablock of bottom stone, side stones, tuyere stones,
/// two tuyeres with their nozzles, a back stone, the slag notch, a timpstone and a damstone with the iron tap, laid in common
/// brick, the tap plates bolted on, and built in fourteen stages, the bottom stone laid when placed. Its two courses round the
/// bore are lined in refractory brick once it is built, see <see cref="LiningAct"/>.</summary>
[BlockRegister]
public partial class BlockColdBlastHearth
  : BlockFilledMegastructure,
    IFillerHost,
    IFillerInteractionTarget,
    IFillerLightSource,
    IExBlockDefProvider,
    IHandbookOperatingHelp,
    IFinishedLook,
    IClickPipelineHost,
    IIgnitable {
  /// <summary>The id of the iron tap's control.</summary>
  public const string IronTapControl = "irontap";

  /// <summary>The id of the slag notch's control.</summary>
  public const string SlagNotchControl = "slagnotch";

  /// <summary>The fired brick colours the common brick courses take, the colour paid drawing every common face.</summary>
  private static readonly string[] CommonColours = RecipeIngredients.Bricks;

  /// <summary>The stack attribute and the stored construction value naming the common brick colour.</summary>
  public const string BrickKey = "brick";

  /// <summary>The colour of a part placed from a stack that names none.</summary>
  public const string DefaultBrick = "cream";

  /// <summary>The common brick colour <paramref name="stack"/> carries in its <see cref="BrickKey"/> attribute.</summary>
  /// <returns><see cref="DefaultBrick"/> for a null stack, or one with no colour or a colour no common brick has.</returns>
  public static string BrickOf(ItemStack? stack) =>
    stack?.Attributes?.GetString(BrickKey) is { } colour
    && CommonColours.Contains(colour)
      ? colour
      : DefaultBrick;

  /// <summary>The shape's texture code of the common brick faces.</summary>
  internal const string CommonTexture = "common";

  /// <summary>The block texture code that draws the common brick faces in <paramref name="colour"/>.</summary>
  internal static string BrickTexture(string colour) => $"common-{colour}";

  // One stack per common colour in the general tab and the domain's own, each naming its colour.
  private static JArray CreativeStacks(string domain) =>
    [
      new JObject
      {
        ["tabs"] = new JArray("general", domain),
        ["stacks"] = new JArray(
          CommonColours.Select(colour => new JObject
          {
            ["type"] = "block",
            ["code"] = $"{domain}:furnace-coldblasthearth-n",
            ["attributes"] = new JObject { [BrickKey] = colour },
          })
        ),
      },
    ];

  private static readonly FillerBehaviorSpec NorthPort =
    FillerBehaviorSpec.Of<BEBehaviorNetworkMember>(
      "north",
      new { networkType = "pipe" }
    );

  private static readonly FillerBehaviorSpec SouthPort =
    FillerBehaviorSpec.Of<BEBehaviorNetworkMember>(
      "south",
      new { networkType = "pipe" }
    );

  /// <inheritdoc/>
  public string[] FinishedElements =>
    ColdBlastHearthLayout.DrawnElements(
      ColdBlastHearthLayout.StageElements.Length - 1,
      HearthPartStages.Riveted,
      HearthPartStages.Riveted,
      ironPlugged: true,
      slagPlugged: true
    );

  /// <summary>An open tap-hole's cell emits the glow of the pool's hottest layer; every other cell stays
  /// dark.</summary>
  public byte[] GetFillerLightHsv(
    IBlockAccessor blockAccessor,
    BlockPos principalPos,
    BlockPos fillerPos,
    ItemStack? stack
  ) =>
    BlockEntityShaftFurnace.FillerGlow(blockAccessor, principalPos, fillerPos)
      is > 0
        and var glow
      ? [8, 7, glow]
      : base.GetLightHsv(blockAccessor, principalPos, stack);

  #region Code-first definition

  private static ConstructionStage Common(
    ConstructionStage s,
    string domain,
    int bricks
  ) =>
    s.Require(
      "game:burnedbrick-{brick}",
      bricks,
      $"{domain}:rcc-ingredient-commonbrick"
    );

  private static ConstructionStage Stones(
    ConstructionStage s,
    string domain,
    int stage
  ) {
    (int common, int mortar) = ColdBlastHearthLayout.Courses[stage];
    return Common(s, domain, common)
      .Require("game:mortar", mortar, $"{domain}:rcc-ingredient-mortar")
      .Tool(StageTools.Trowel);
  }

  private static ConstructionStage TapCourse(
    ConstructionStage s,
    string domain
  ) =>
    Common(s, domain, ColdBlastHearthLayout.TapBricks)
      .Require(
        "game:clay-fire",
        ColdBlastHearthLayout.TapClay,
        $"{domain}:rcc-ingredient-fireclay"
      )
      .Tool(StageTools.Trowel)
      .Require(
        $"{domain}:{FastenerItemDefinitions.BoltCode}",
        BoltBundles.Of(ColdBlastHearthLayout.TapBolts),
        $"{domain}:rcc-ingredient-bolt"
      );

  /// <summary>The cold blast hearth blocktype, <c>side</c> the four horizontal orientations.</summary>
  public static IEnumerable<ExBlockDef> Definitions(string domain) {
    ExBlockDef def = ExBlockDef
      .Create(
        domain,
        BlockFurnaceCoreBase.FurnaceCode,
        "furnace/coldblasthearth"
      )
      .Class<BlockColdBlastHearth>()
      .EntityClass<BlockEntityBlastFurnaceCold>()
      .Material(EnumBlockMaterial.Brick)
      .MaxStackSize(1)
      .HiddenInHand()
      .Behavior("MultiblockStructure")
      .Behavior("ExOrientable")
      .Behavior("BlockEntityInteract")
      .NoDrops()
      .Construction(c =>
        c.PlacedKey("brick")
          .PaidTexture("common", "common-{brick}")
          .Stage("bottom-stone", _ => { })
          .Stage("first-course", s => Stones(s, domain, 1))
          .Stage("second-course", s => Stones(s, domain, 2))
          .Stage(
            "north-tuyere",
            s =>
              HearthPartStages.Tuyere(
                s,
                domain,
                HearthPartStages.TuyereNorthKey
              )
          )
          .Stage(
            "south-tuyere",
            s =>
              HearthPartStages.Tuyere(
                s,
                domain,
                HearthPartStages.TuyereSouthKey
              )
          )
          .Stage(
            "north-nozzle",
            s => HearthPartStages.TapPlate(s.RequireIronPlate(domain, 1))
          )
          .Stage(
            "south-nozzle",
            s => HearthPartStages.TapPlate(s.RequireIronPlate(domain, 1))
          )
          .Stage("back-stone", s => Stones(s, domain, 7))
          .Stage("slag-notch", s => TapCourse(s, domain))
          .Stage(
            "slag-notch-plate",
            s => HearthPartStages.TapPlate(s.RequireIronPlate(domain, 1))
          )
          .Stage("timpstone", s => Stones(s, domain, 10))
          .Stage(
            "timp-plate",
            s =>
              HearthPartStages.TapIron(
                s.RequireIronPlate(domain, 1)
                  .RequireIronRod(domain, 1)
                  .Require(
                    "game:clay-fire",
                    ColdBlastHearthLayout.TimpClay,
                    $"{domain}:rcc-ingredient-fireclay"
                  )
              )
          )
          .Stage("iron-tap", s => TapCourse(s, domain))
          .Stage(
            "iron-tap-plate",
            s => HearthPartStages.TapPlate(s.RequireIronPlate(domain, 1))
          )
      )
      .VariantGroup("type", "coldblasthearth")
      .SideVariant()
      .Attribute("placed", new { front = "east", worked = true })
      .ShapeByTypePerOrientation("iiex:furnace/coldblasthearth", 270)
      .ShapeSelectiveElements(ColdBlastHearthLayout.StageElements[0])
      .RootKeyByType(
        "creativeinventoryStacksByType",
        "*-n",
        CreativeStacks(domain)
      )
      .Attribute(
        "handbook",
        new JObject {
          ["page"] = "iiex-blastfurnace",
          ["ignoreCreativeInvStacks"] = true,
        }
      )
      .Layout("iiex:furnace/coldblasthearth")
      .FillerOffsets(Footprint)
      .MultiblockLayout(ColdBlastFurnaceLayout.Draw)
      .Attribute(
        "multiblockOutlineVariant",
        new { key = "brick", bare = "cream" }
      )
      .Attribute(
        "multiblockOutlineAs",
        new Dictionary<string, string> {
          [IiexCodes.Lining] = "iiex:bandedbrick-lined-*-s",
        }
      )
      .Replaceable(400)
      .Resistance(20f)
      .LightAbsorption(0)
      .Sound("walk", "game:walk/stone")
      .SoundByTool(
        EnumTool.Pickaxe,
        "game:block/rock-hit-pickaxe",
        "game:block/rock-break-pickaxe"
      )
      .SolidNonOpaque();
    foreach (string colour in CommonColours)
      def.Texture(
        BrickTexture(colour),
        "game:block/clay/brick/four/running/cream1",
        $"game:block/clay/brick/four/running/{colour}1"
      );
    return [def];
  }

  #endregion

  /// <summary>Three layers of the 7x5 footprint, y up from the bottom stone: the bottom stone and the principal,
  /// the crucible's long walls with the slag notch west and the iron tap east, and the tuyere course with the
  /// pipe ports north and south; 86 fillers and the principal.</summary>
  internal static readonly IReadOnlyList<FillerCellSpec> Footprint =
    StructureFootprint.Layout(f =>
      f.Host('Y', NorthPort)
        .Host('T', SouthPort)
        .Origin(-3, -2)
        .Layer(
          0,
          """
          # # # # # # #
          . # # # # # .
          . # # 0 # # .
          . # # # # # .
          # # # # # # #
          """
        )
        .Layer(
          1,
          """
          # # # # # # #
          . # # # # # .
          . # . . . # .
          . # # # # # .
          # # # # # # #
          """
        )
        .Layer(
          2,
          """
          # # # Y # # #
          # # # # # # #
          # # . . . # #
          # # # # # # #
          # # # T # # #
          """
        )
    );

  /// <summary>The part's own stack carries the colour its bottom stone was laid in, so placing it again lays the same
  /// course. One refractory brick comes with it for each lined face of its
  /// lined courses.</summary>
  public override ItemStack[] GetDrops(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer? byPlayer,
    float dropQuantityMultiplier = 1f
  ) {
    ItemStack[] drops =
      base.GetDrops(world, pos, byPlayer, dropQuantityMultiplier) ?? [];
    if (
      world.BlockAccessor.GetBlockEntity(pos) is BlockEntityBlastFurnaceCold {
        Brick: { } brick
      }
    )
      foreach (ItemStack drop in drops)
        if (drop.Block is BlockColdBlastHearth)
          drop.Attributes.SetString(BrickKey, brick);
    return [.. drops, .. BlockBandedBrick.LiningDrops(world, pos)];
  }

  /// <summary>Sets the part; ironed courses it makes one keep one iron and drop the others, see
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
      WallCells(blockSel.Position)
    );

  /// <summary>Breaks the part; every banded course of its foot goes bare and drops its band, and a course of the wall over it that falls apart keeps one iron.</summary>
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
      WallCells(pos),
      BandedFoot(world.BlockAccessor, pos)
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
      WallCells(pos),
      BandedFoot(world.BlockAccessor, pos)
    );
    base.OnBlockExploded(
      world,
      pos,
      explosionCenter,
      blastType,
      ignitedByPlayerUid
    );
  }

  private IEnumerable<BlockPos> WallCells(BlockPos pos) =>
    Enumerable
      .Range(0, ColdBlastCourse.Heights)
      .SelectMany(y =>
        ColdBlastCourse.Cells(
          pos,
          ExOrientation.AngleFromSide(Variant["side"]),
          y
        )
      );

  // The banded cells of the foot, on the part or on a brick of the wall.
  private List<BlockPos> BandedFoot(IBlockAccessor blocks, BlockPos pos) =>
    [
      .. WallCells(pos)
        .Where(p =>
          p.Y < pos.Y + ColdBlastHearthLayout.BandGroups
          && BrickUnhoop.Worn(blocks, p) == CourseIron.Band
        ),
    ];

  /// <summary>The picked stack carries the colour the placed part was laid in.</summary>
  public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos) {
    ItemStack stack = base.OnPickBlock(world, pos);
    if (
      world.BlockAccessor.GetBlockEntity(pos) is BlockEntityBlastFurnaceCold {
        Brick: { } brick
      }
    )
      stack.Attributes.SetString(BrickKey, brick);
    return stack;
  }

  #region Item rendering

  internal const string MeshGroup = "coldBlastHearthMeshRefs";

  /// <summary>Draws a stack naming a common brick colour other than <see cref="DefaultBrick"/> with its
  /// bottom stone in that colour, in the slot, the hand and on the ground.</summary>
  public override void OnBeforeRender(
    ICoreClientAPI capi,
    ItemStack itemstack,
    EnumItemRenderTarget target,
    ref ItemRenderInfo renderinfo
  ) {
    base.OnBeforeRender(capi, itemstack, target, ref renderinfo);
    string brick = BrickOf(itemstack);
    if (brick == DefaultBrick)
      return;
    renderinfo.ModelRef = ExMeshCache.GetOrCreateRef(
      capi,
      MeshGroup,
      brick,
      () => BrickMesh(capi, brick)
    );
  }

  private MeshData BrickMesh(ICoreClientAPI capi, string brick) {
    var shape = ExMeshCache.LoadShape(capi, ExMeshCache.ShapePathOf(this))!;
    capi.Tesselator.TesselateShape(
      "coldblasthearth item",
      ExShapeElements.Pruned(shape, Shape.SelectiveElements),
      out MeshData mesh,
      new BrickTextures(capi.Tesselator.GetTextureSource(this), brick)
    );
    ExMesh.RotateByShape(mesh, this);
    return mesh;
  }

  public override void OnUnloaded(ICoreAPI api) {
    if (api is ICoreClientAPI)
      ExMeshCache.DisposeGroup(api, MeshGroup);
    base.OnUnloaded(api);
  }

  /// <summary>Answers the shape's common texture code with the block texture of one brick colour and every
  /// other code as <paramref name="inner"/> does.</summary>
  internal sealed class BrickTextures(ITexPositionSource inner, string brick)
    : ITexPositionSource {
    public TextureAtlasPosition? this[string textureCode] =>
      inner[textureCode == CommonTexture ? BrickTexture(brick) : textureCode];

    public Size2i? AtlasSize => inner.AtlasSize;
  }

  #endregion

  #region Ignition

  /// <inheritdoc cref="FurnaceTapVerbs.TryIgnite"/>
  public EnumIgniteState OnTryIgniteBlock(
    EntityAgent byEntity,
    BlockPos pos,
    float secondsIgniting
  ) => FurnaceTapVerbs.TryIgnite(byEntity, pos, secondsIgniting);

  /// <inheritdoc cref="FurnaceTapVerbs.IgniteOver"/>
  public void OnTryIgniteBlockOver(
    EntityAgent byEntity,
    BlockPos pos,
    float secondsIgniting,
    ref EnumHandling handling
  ) => FurnaceTapVerbs.IgniteOver(byEntity, pos, secondsIgniting, ref handling);

  /// <summary>A hearth lights no torch.</summary>
  public EnumIgniteState OnTryIgniteStack(
    EntityAgent byEntity,
    BlockPos pos,
    ItemSlot slot,
    float secondsIgniting
  ) => EnumIgniteState.NotIgnitable;

  #endregion

  #region Interaction

  private static BlockSelection CellSel(
    BlockSelection principalSel,
    BlockPos clickedCell
  ) => new() { Position = clickedCell, Face = principalSel.Face };

  private readonly ClickPipeline _clicks;

  /// <summary>The cold blast hearth block, answering its clicks through one pipeline.</summary>
  public BlockColdBlastHearth() =>
    _clicks = new ClickPipeline()
      .Before("band", HeldPress.Once(Band))
      .Before("unhoop", Unhoop)
      .Before("unbuilt", Unbuilt)
      .Rule("tap", TapHole)
      .Rule("held block", HeldBlock);

  /// <summary>A held band or hoop, the crowbar and the taps of a built hearth; until it is built, the construction.</summary>
  public ClickPipeline Clicks => _clicks;

  private static BlockEntityBlastFurnaceCold? Furnace(StructureClick click) =>
    click.World.BlockAccessor.GetBlockEntity(click.PrincipalSelection.Position)
    as BlockEntityBlastFurnaceCold;

  // A band's or hoop's refusal is the client's own line.
  private static ClickAnswer Band(StructureClick click) {
    ItemSlot? held = click.Player.InventoryManager?.ActiveHotbarSlot;
    if (held?.Itemstack?.Collectible is not (ItemBand or ItemHoop))
      return ClickAnswer.Pass;
    Item iron = (Item)held.Itemstack.Collectible;
    IWorldAccessor world = click.World;
    IEnumerable<BlockPos> changed = iron is ItemHoop struck
      ? ItemHoop.Changed(world, click.ClickedCell, struck.Thin)
      : ItemBand.Changed(world, click.ClickedCell, ((ItemBand)iron).IsSmall);
    if (!BrickUnhoop.MayChange(world, click.Player, changed))
      return ClickAnswer.Taken;
    bool creative =
      click.Player.WorldData.CurrentGameMode == EnumGameMode.Creative;
    bool hammered = OffHandHammer.Held(click.Player.Entity, creative);
    BlockSelection sel = CellSel(click.PrincipalSelection, click.ClickedCell);
    string failureCode;
    if (iron is ItemHoop hoop)
      ItemHoop.TryHoop(
        world,
        held,
        sel,
        hoop.Thin,
        creative,
        hammered,
        out failureCode
      );
    else
      ItemBand.TryBand(world, held, sel, creative, hammered, out failureCode);
    if (failureCode != "")
      (world.Api as ICoreClientAPI)?.TriggerIngameError(
        iron,
        failureCode,
        Lang.Get("placefailure-" + failureCode)
      );
    return ClickAnswer.Taken;
  }

  private static ClickAnswer Unhoop(StructureClick click) =>
    BrickUnhoop.Start(
      click.World,
      click.Player,
      CellSel(click.PrincipalSelection, click.ClickedCell)
    )
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;

  private static ClickAnswer Unbuilt(StructureClick click) =>
    Furnace(click) is { IsConstructed: false } furnace
    && furnace.IsChargeItem(click.Held)
    && !furnace.TakesHeld(click.Held)
    && !click.PaysStage
      ? ClickAnswer.Refused("iiex-hearth-unbuilt")
      : ClickAnswer.Pass;

  // A tap's cell is the tap's; every other cell of a built hearth swallows an empty hand but for the build-outline
  // gesture.
  private static ClickAnswer TapHole(StructureClick click) {
    if (Furnace(click) is not { IsConstructed: true } furnace)
      return ClickAnswer.Pass;
    if (furnace.HoleAt(click.ClickedCell) is { } hole)
      return FurnaceTapVerbs.Answer(
        click.World,
        click.Player,
        CellSel(click.PrincipalSelection, click.ClickedCell),
        hole
      );
    return click is { Held: null } and not { Shift: true, Ctrl: true }
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;
  }

  private static ClickAnswer HeldBlock(StructureClick click) =>
    Furnace(click) != null
    && click.ClickedCell.Equals(click.PrincipalSelection.Position)
    && HearthPartStages.HoldsBlockToPlace(click.Player)
      ? ClickAnswer.Taken
      : ClickAnswer.Pass;

  private static bool Building(
    IWorldAccessor world,
    BlockSelection principalSel
  ) =>
    world.BlockAccessor.GetBlockEntity(principalSel.Position)
      is BlockEntityBlastFurnaceCold { IsConstructed: false };

  bool IFillerInteractionTarget.OnFillerInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) =>
    CrowbarHold.IsHeldBy(byPlayer)
      ? BrickUnhoop.Step(
        secondsUsed,
        world,
        byPlayer,
        CellSel(principalSel, clickedCell)
      )
      : Building(world, principalSel)
        && base.OnBlockInteractStep(secondsUsed, world, byPlayer, principalSel);

  void IFillerInteractionTarget.OnFillerInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) {
    if (CrowbarHold.IsHeldBy(byPlayer))
      BrickUnhoop.Stop(
        secondsUsed,
        world,
        byPlayer,
        CellSel(principalSel, clickedCell)
      );
    else if (Building(world, principalSel))
      base.OnBlockInteractStop(secondsUsed, world, byPlayer, principalSel);
  }

  bool IFillerInteractionTarget.TakesHeldBlock(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockPos clickedCell
  ) {
    if (
      BlockEntityStructureFiller.PrincipalEntityAt<BlockEntityBlastFurnaceCold>(
        world,
        clickedCell
      )
      is not { } furnace
    )
      return false;
    ItemStack? held = byPlayer.InventoryManager?.ActiveHotbarSlot?.Itemstack;
    return furnace.IsConstructed
      ? held?.Block is BlockShankLadle && furnace.HoleAt(clickedCell) != null
      : furnace.TakesHeld(held);
  }

  (
    Block Placed,
    BlockPos Cell,
    string? Refusal
  )? IFillerInteractionTarget.ParkedPose(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection aimed
  ) =>
    BlockEntityStructureFiller.PrincipalEntityAt<BlockEntityBlastFurnaceCold>(
      world,
      aimed.Position
    )
      is { } furnace
      ? FurnaceTapVerbs.ParkedLadle(
        world,
        byPlayer,
        furnace.HoleAt(aimed.Position)
      )
      : null;

  WorldInteraction[] IFillerInteractionTarget.GetFillerInteractionHelp(
    IWorldAccessor world,
    BlockSelection principalSel,
    IPlayer forPlayer,
    BlockPos clickedCell
  ) =>
    [
      .. Help(world, principalSel.Position, clickedCell),
      .. BrickUnhoop.Help(world, clickedCell),
      .. HearthPartStages.ProjectionHelp(this, world, principalSel.Position),
    ];

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) =>
    [
      .. Help(world, selection.Position, selection.Position),
      .. BrickUnhoop.Help(world, selection.Position),
      .. HearthPartStages.ProjectionHelp(this, world, selection.Position),
    ];

  /// <summary>The next stage's materials while the hearth is unfinished. Once built, the tap's verbs at a tap's
  /// cell and none elsewhere.</summary>
  private WorldInteraction[] Help(
    IWorldAccessor world,
    BlockPos principal,
    BlockPos clicked
  ) {
    if (
      world.BlockAccessor.GetBlockEntity(principal)
      is not BlockEntityBlastFurnaceCold furnace
    )
      return [];
    if (furnace.IsConstructed)
      return furnace.HoleAt(clicked) is { } hole
        ? FurnaceTapVerbs.TapHelp(world, Code.Domain, hole)
        : [];
    return furnace.ConstructionHelp ?? [];
  }

  /// <inheritdoc/>
  public HandbookControl[] GetHandbookOperatingHelp(ICoreClientAPI capi) =>
    [
      new(
        "iiex:handbook-control-coldblasthearth-taps",
        FurnaceTapVerbs.HandbookTapHelp(capi.World, Code.Domain)
      ),
    ];

  #endregion
}
