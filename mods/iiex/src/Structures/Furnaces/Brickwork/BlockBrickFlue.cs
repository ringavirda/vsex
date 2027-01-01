using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Assembling;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Items.Tools;
using IronIndustryExpanded.Structures.Furnaces.Brickwork.Courses;
using IronIndustryExpanded.Structures.Furnaces.Flue;
using IronIndustryExpanded.Structures.Furnaces.SmokeStack;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;

namespace IronIndustryExpanded.Structures.Furnaces.Brickwork;

/// <summary>A flue block of brick, with no block entity: a full cube to the world with a channel through it. It keeps
/// its openings whatever is placed or broken beside it; a trowel closes those of a junction and a hammer opens them, see
/// <see cref="WithSideTurned"/>.</summary>
[BlockRegister]
public class BlockBrickFlue
  : Block,
    IHandAssemblyFaces,
    IHandAssemblyPart,
    IClickPipelineHost {
  public BlockBrickFlue() =>
    _clicks = new ClickPipeline().Rule("openside", OpenSide);

  private readonly ClickPipeline _clicks;

  /// <summary>A hammer opens the junction's side aimed at, or with Ctrl the one opposite.</summary>
  public ClickPipeline Clicks => _clicks;

  private string Orientation => Variant["orientation"] ?? "";

  /// <summary>Whether this flue is a junction, whose sides a trowel closes and a hammer opens.</summary>
  public bool IsJunction => Variant["type"] == BrickFlueDefinitions.Junction;

  /// <summary>Whether this flue is of refractory brick.</summary>
  public bool IsRefractory =>
    BandedBrick.RefractoryBricks.Contains(Variant["brick"]);

  /// <summary>Whether <paramref name="block"/> is a straight flue standing upright, open below and above.</summary>
  /// <param name="block">Any block.</param>
  /// <returns>False for every block that is not a brick flue.</returns>
  public static bool IsUpright(Block block) =>
    block
      is BlockBrickFlue {
        IsJunction: false,
        Orientation: BrickFlueDefinitions.Upright,
      };

  /// <summary>Whether this flue's channel opens on <paramref name="face"/>, joined there or not.</summary>
  /// <param name="face">Any side, above and below too.</param>
  public bool OpensTo(BlockFacing face) => Orientation.Contains(face.Code[0]);

  /// <summary>Whether this flue's brick is one <paramref name="opening"/> takes.</summary>
  /// <param name="opening">An opening face to face with this flue.</param>
  public bool Fits(FlueOpening opening) =>
    IsRefractory || !opening.RefractoryOnly;

  #region Laying

  /// <inheritdoc />
  public IReadOnlyList<BlockFacing> OpenFaces =>
    _openFaces ??= [.. BlockFacing.ALLFACES.Where(OpensTo)];

  private BlockFacing[]? _openFaces;

  /// <inheritdoc />
  /// <returns>The straight's three ways, or the junction with every side open.</returns>
  public IEnumerable<Block> Placements(IWorldAccessor world) =>
    (
      IsJunction
        ? [BrickFlueDefinitions.AllOpen]
        : BrickFlueDefinitions.Straights
    )
      .Select(open => Of(world, open))
      .OfType<Block>();

  /// <inheritdoc />
  /// <returns>The flue, or the cell of the opening there; for the open column of a chimney its smoke stack's.</returns>
  public BlockPos? JoinedAt(
    IBlockAccessor world,
    BlockPos cell,
    BlockFacing face
  ) {
    BlockPos beside = cell.AddCopy(face);
    BlockFacing back = face.Opposite;
    if (world.GetBlock(beside) is BlockBrickFlue flue)
      return flue.OpensTo(back) ? beside : null;
    if (
      FlueOpenings.At(world, beside, back) is not { } opening
      || !Fits(opening)
    )
      return null;
    return world.GetBlock(beside).BlockId == 0
      ? BlockEntitySmokeStackIntake.Of(world, opening)?.Pos ?? beside
      : beside;
  }

  /// <inheritdoc />
  public bool Allows(
    IWorldAccessor world,
    BlockPos pos,
    Block candidate,
    out string? failureCode
  ) {
    failureCode = null;
    return true;
  }

  /// <inheritdoc />
  /// <returns>-1 for an upright straight in the open cell of a ring of brick; else 0.</returns>
  public int CandidateRank(
    IWorldAccessor world,
    BlockSelection selection,
    Block candidate
  ) =>
    IsUpright(candidate)
    && CourseRing.IsWalledIn(
      world.BlockAccessor,
      HandAssemblyTarget.Resolve(world.BlockAccessor, selection, candidate).Cell
    )
      ? -1
      : 0;

  private Block? Of(IWorldAccessor world, string open) =>
    world.GetBlock(CodeWithVariant("orientation", open));

  #endregion

  #region Sides

  private const string LastSideCode = "iiex-flue-lastside";

  private const EnumBlockAccessFlags TurnAct =
    EnumBlockAccessFlags.BuildOrBreak;

  /// <summary>The side a click turns: the one aimed at, with Ctrl held the one opposite.</summary>
  /// <param name="player">The player with the trowel or the hammer.</param>
  /// <param name="selection">The junction and the face aimed at.</param>
  internal static BlockFacing SideTurnedBy(
    IPlayer player,
    BlockSelection selection
  ) =>
    player.Entity.Controls.CtrlKey ? selection.Face.Opposite : selection.Face;

  /// <summary>The panel a trowel's click at <paramref name="selection"/> would close a side with, refused where the
  /// side stays open. Client side; changes nothing.</summary>
  /// <param name="capi">The client API, to mesh with.</param>
  /// <param name="player">The local player, the trowel in the main hand.</param>
  /// <param name="selection">The block and the face aimed at.</param>
  /// <returns>Null off a junction, and where the side is closed already.</returns>
  internal static AimedPlacement? PanelGhost(
    ICoreClientAPI capi,
    IPlayer player,
    BlockSelection selection
  ) {
    BlockPos pos = selection.Position;
    if (
      capi.World.BlockAccessor.GetBlock(pos)
      is not BlockBrickFlue { IsJunction: true } junction
    )
      return null;
    BlockFacing side = SideTurnedBy(player, selection);
    return junction.OpensTo(side) && junction.PanelMesh(capi, side) is { } panel
      ? new AimedPlacement(
        junction,
        pos,
        junction.TurnRefusal(capi.World, player, pos, side),
        panel
      )
      : null;
  }

  private MeshData? PanelMesh(ICoreClientAPI capi, BlockFacing side) =>
    ExMeshCache.GetOrCreate(
      capi,
      $"iiex:flue-panel|{Variant["brick"]}|{side.Code}",
      () => {
        if (
          ExMeshCache.LoadShape(capi, ExMeshCache.ShapePathOf(this))
          is not { } shape
        )
          return null;
        capi.Tesselator.TesselateShape(
          this,
          shape,
          out MeshData mesh,
          selectiveElements: [BrickFlueDefinitions.PanelOf(side.Code[0]) + "/*"]
        );
        return mesh;
      }
    );

  private string? TurnRefusal(
    IWorldAccessor world,
    IPlayer player,
    BlockPos pos,
    BlockFacing side
  ) =>
    Protection.Refusal(world, player, TurnAct, pos)?.Code
    ?? (IsLastOpen(side) ? LastSideCode : null);

  /// <summary>This junction with one side closed where it is open and opened where it is closed.</summary>
  /// <param name="world">The world whose blocks are read.</param>
  /// <param name="side">The side to turn.</param>
  /// <returns>Null for a straight, and where <paramref name="side"/> is the last one open.</returns>
  internal Block? WithSideTurned(IWorldAccessor world, BlockFacing side) {
    if (!IsJunction || IsLastOpen(side))
      return null;
    char turned = side.Code[0];
    return Of(
      world,
      string.Concat(
        BrickFlueDefinitions.AllOpen.Where(s =>
          Orientation.Contains(s) != (s == turned)
        )
      )
    );
  }

  private bool IsLastOpen(BlockFacing side) =>
    OpenFaces.Count == 1 && OpensTo(side);

  /// <summary>Closes an open side of the junction in <paramref name="pos"/> with a trowel, free; a closed one stays.
  /// Call on both sides of the game: the server changes the block, the client says why the last open side stays.</summary>
  /// <param name="world">The world of the block.</param>
  /// <param name="player">The player with the trowel; the claim and the reinforcement of the cell are asked first.</param>
  /// <param name="pos">The cell of this junction.</param>
  /// <param name="side">The side to close.</param>
  internal void CloseSide(
    IWorldAccessor world,
    IPlayer player,
    BlockPos pos,
    BlockFacing side
  ) {
    if (OpensTo(side))
      TurnSide(world, player, pos, side, Sounds?.Place.Location);
  }

  /// <summary>Opens a closed side of the junction in <paramref name="pos"/> with a hammer, free; an open one stays.
  /// Call on both sides of the game: the server changes the block.</summary>
  /// <param name="world">The world of the block.</param>
  /// <param name="player">The player with the hammer; the claim and the reinforcement of the cell are asked first.</param>
  /// <param name="pos">The cell of this junction.</param>
  /// <param name="side">The side to open.</param>
  internal void OpenSide(
    IWorldAccessor world,
    IPlayer player,
    BlockPos pos,
    BlockFacing side
  ) {
    if (!OpensTo(side))
      TurnSide(
        world,
        player,
        pos,
        side,
        Sounds?.GetBreakSound(player).Location
      );
  }

  private void TurnSide(
    IWorldAccessor world,
    IPlayer player,
    BlockPos pos,
    BlockFacing side,
    AssetLocation? sound
  ) {
    if (world.Api is ICoreClientAPI capi) {
      if (TurnRefusal(world, player, pos, side) == LastSideCode)
        capi.TriggerIngameError(
          this,
          LastSideCode,
          Lang.Get("iiex:ingameerror-iiex-flue-lastside")
        );
      return;
    }
    if (
      Protection.Refuses(world, player, TurnAct, pos)
      || WithSideTurned(world, side) is not { } turned
    )
      return;
    world.BlockAccessor.ExchangeBlock(turned.BlockId, pos);
    world.BlockAccessor.TriggerNeighbourBlockUpdate(pos);
    if (sound != null)
      ExSounds.Play(world.Api, pos, sound);
  }

  /// <inheritdoc />
  public override bool OnBlockInteractStart(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) => _clicks.Run(world, byPlayer, blockSel, null);

  private ClickAnswer OpenSide(StructureClick click) {
    ItemSlot? hand = click.Player.InventoryManager?.ActiveHotbarSlot;
    if (
      !IsJunction
      || hand?.Itemstack?.Collectible.GetTool(hand) != EnumTool.Hammer
    )
      return ClickAnswer.Pass;
    OpenSide(
      click.World,
      click.Player,
      click.PrincipalSelection.Position,
      SideTurnedBy(click.Player, click.PrincipalSelection)
    );
    return ClickAnswer.Taken;
  }

  /// <inheritdoc />
  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) {
    WorldInteraction[] help =
      base.GetPlacedBlockInteractionHelp(world, selection, forPlayer) ?? [];
    return IsJunction
      ?
      [
        .. SideHelp(world, selection.Face, "side", null),
        .. SideHelp(world, selection.Face.Opposite, "farside", "ctrl"),
        .. help,
      ]
      : help;
  }

  private IEnumerable<WorldInteraction> SideHelp(
    IWorldAccessor world,
    BlockFacing side,
    string which,
    string? key
  ) =>
    IsLastOpen(side)
      ? []
      :
      [
        new WorldInteraction
        {
          ActionLangCode =
            $"iiex:blockhelp-flue-{(OpensTo(side) ? "close" : "open")}{which}",
          MouseButton = EnumMouseButton.Right,
          HotKeyCode = key,
          Itemstacks = OpensTo(side)
            ? Trowels(world)
            : ObjectCacheUtil.GetToolStacks(world.Api, EnumTool.Hammer),
        },
      ];

  private static ItemStack[] Trowels(IWorldAccessor world) =>
    ObjectCacheUtil.GetOrCreate(
      world.Api,
      "iiex:flue-trowels",
      () =>
        world
          .Items.OfType<ItemTrowel>()
          .Select(trowel => new ItemStack(trowel))
          .ToArray()
    );

  #endregion

  /// <inheritdoc />
  public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos) =>
    Of(world, BrickFlueDefinitions.ItemOfType(Variant["type"])) is { } item
      ? new ItemStack(item)
      : base.OnPickBlock(world, pos);

  /// <inheritdoc />
  public override string GetPlacedBlockInfo(
    IWorldAccessor world,
    BlockPos pos,
    IPlayer forPlayer
  ) {
    string info = base.GetPlacedBlockInfo(world, pos, forPlayer);
    FlueRun? run = FlueRun.Through(world.BlockAccessor, pos);
    BlockFacing[] loose =
    [
      .. (run?.OpenEnds ?? [])
        .Where(e => e.Cell.Equals(pos))
        .Select(e => e.Face),
    ];
    if (IsJunction) {
      List<string> sides =
      [
        Lang.Get("iiex:flue-opensides", SideNames(OpenFaces)),
      ];
      if (loose.Length > 0)
        sides.Add(
          Lang.Get(
            "iiex:flue-nowhere",
            SideNames(OpenFaces.Where(loose.Contains))
          )
        );
      info = WithLines(info, sides);
    }
    // A run of upright flues alone is a furnace's chimney, which speaks for itself.
    if (
      run is not { Unread.Count: 0 }
      || run.Cells.All(c => IsUpright(world.BlockAccessor.GetBlock(c)))
    )
      return info;
    List<string> lines = [];
    if (loose.Length > 0 && IsJunction)
      lines.Add(Lang.Get("iiex:flue-open-junction"));
    else if (loose.Length > 0)
      lines.AddRange(
        loose.Select(f =>
          Lang.Get(
            "iiex:flue-open-here",
            Lang.Get("iiex:flue-openend-" + f.Code)
          )
        )
      );
    else if (run.OpenEnds.FirstOrDefault() is { } end)
      lines.Add(
        Lang.Get(
          "iiex:flue-open-ahead",
          end.Block - 1,
          Lang.Get("iiex:flue-openend-" + end.Face.Code)
        )
      );
    if (run.Cut)
      lines.Add(Lang.Get("iiex:flue-toolong", FlueRun.CellLimit));
    else if (!run.Chimneys.Any(c => c.Lit))
      lines.Add(Lang.Get("iiex:flue-nostack"));
    int forges = DrawingThrough(world.BlockAccessor, run, pos, boilers: false);
    if (forges > 0)
      lines.Add(Lang.Get("iiex:flue-forges", forges));
    int boilers = IiexReleases.ShipsBoilers
      ? DrawingThrough(world.BlockAccessor, run, pos, boilers: true)
      : 0;
    if (boilers > 0)
      lines.Add(Lang.Get("iiex:flue-boilers", boilers));
    return WithLines(info, lines);
  }

  private static string SideNames(IEnumerable<BlockFacing> faces) =>
    string.Join(", ", faces.Select(f => Lang.Get("iiex:flue-side-" + f.Code)));

  private static string WithLines(string info, List<string> lines) {
    if (lines.Count == 0)
      return info;
    var text = new StringBuilder(info);
    if (info.Length > 0 && !info.EndsWith('\n'))
      text.AppendLine();
    lines.ForEach(line => text.AppendLine(line));
    return text.ToString();
  }

  // The fires whose gas passes `pos` to a smoke stack that gives them draught.
  private static int DrawingThrough(
    IBlockAccessor blocks,
    FlueRun run,
    BlockPos pos,
    bool boilers
  ) =>
    run.Inlets.Count(inlet =>
      inlet is { Opening: var opening, Chimney: { } chimney }
      && opening.Kind == FlueOpeningKind.Boiler == boilers
      && opening.PassesAir
      && run.Leads(inlet, pos)
      && BlockEntitySmokeStackIntake.Of(blocks, chimney)?.Draught is { } draught
      && draught.ShareAt(opening.Cell, opening.Face) > 0f
    );
}
