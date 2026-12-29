using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Catalogues;
using ExpandedLib.Definitions;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Machining;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockNetworkEnergy;
using IronIndustryExpanded.BlockStructures.Construction;
using IronIndustryExpanded.BlockStructures.Forming.BlockEntities;
using IronIndustryExpanded.Items;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.BlockStructures.Forming.Blocks;

/// <summary>
/// The shaper: cuts flat faces and keyways from cast and drilled pieces with a reciprocating ram. Its drive cell carries
/// the one <c>mpshaft</c> node, on the east face of the north-facing drawn hand and the west face of the mirrored one. The simulation lives in <see cref="BlockEntityShaper"/>.
/// </summary>
[BlockRegister]
public partial class BlockShaper
  : BlockFilledMegastructure,
    IFillerInteractionTarget,
    IClickPipelineHost,
    IHandbookOperatingHelp,
    IUndrawnElements {
  /// <inheritdoc/>
  public IReadOnlyList<string> Undrawn(IWorldAccessor world) =>
    [HiddenPortLip(this)];

  /// <inheritdoc/>
  public IReadOnlyList<string> UndrawnAtRest =>
    [
      .. BlockEntityShaper.FittedElements,
      BlockEntityShaper.KeyBar,
      BlockEntityShaper.TableAside,
    ];

  /// <summary>The table: a click mounts the held piece, which starts the cut; an empty hand takes the work out.</summary>
  public const string WindowControl = "window";

  /// <summary>The cutter cell: a click fits or swaps the cutter.</summary>
  public const string CutterControl = "cutter";

  /// <summary>The west cover: a click opens or shuts it.</summary>
  public const string CoverControl = "westcover";

  /// <summary>The foot under the table: a click gives the chips that fell there.</summary>
  public const string FootControl = "foot";

  /// <summary>The <c>type</c> state of the mirrored hand, its drive on the west side.</summary>
  private const string MirrorType = "shapermirror";

  /// <summary>The lip group the drive port of <paramref name="block"/> hides: the port, east on the drawn hand and
  /// west on the mirrored one, shows the half <see cref="ShaftEnds.Lip"/> picks for the world face it turns to and
  /// leaves the other to the shaft cell there.</summary>
  /// <param name="block">A shaper blocktype, read for its shape rotation and its hand.</param>
  /// <returns><c>CouplingELipN</c> or <c>CouplingELipS</c>.</returns>
  internal static string HiddenPortLip(Block block) =>
    "CouplingE"
    + ShaftEnds.Other(
      ShaftEnds.Lip(
        block.Variant?["type"] == MirrorType
          ? ShaftEnds.NorthFace(block).GetCW()
          : ShaftEnds.NorthFace(block).GetCCW()
      )
    );

  #region Interaction

  /// <summary>The shaper block, routing a click to the control it hit.</summary>
  public BlockShaper() {
    Clicks = new ClickPipeline().Controls(
      new ControlRouter()
        .Verb(WindowControl, UseWindow)
        .Verb(CutterControl, UseCutter)
        .Verb(CoverControl, UseCover)
        .Verb(FootControl, UseFoot)
    );
  }

  /// <summary>The table mounts, which starts the cut, and takes back the work, the cutter cell fits the cutter and the
  /// west cover opens and shuts. Until the last stage is paid the click is the construction's.</summary>
  public ClickPipeline Clicks { get; }

  private static BlockEntityShaper? Shaper(
    IWorldAccessor world,
    BlockPos pos
  ) => world.BlockAccessor.GetBlockEntity(pos) as BlockEntityShaper;

  private static BlockEntityShaper? Built(IWorldAccessor world, BlockPos pos) =>
    Shaper(world, pos) is { IsConstructed: true } shaper ? shaper : null;

  private static bool IsBuilt(IWorldAccessor world, BlockPos pos) =>
    Built(world, pos) != null;

  private static ClickAnswer UseWindow(StructureClick click) {
    if (Built(click.World, click.PrincipalSelection.Position) is not { } shaper)
      return ClickAnswer.Pass;
    ControlPress.Take(click.Player, click.PrincipalSelection.Position);
    if (click.World.Side != EnumAppSide.Server)
      return ClickAnswer.Taken;
    if (click.Held == null) {
      Give(click, shaper.TakePiece());
      return ClickAnswer.Taken;
    }
    return Refuse(
      click,
      shaper.Mount(click.Player.InventoryManager!.ActiveHotbarSlot)
    );
  }

  private static ClickAnswer Refuse(StructureClick click, HeldToolRefusal why) {
    string? code = why switch {
      HeldToolRefusal.Occupied => "iiex-shaper-occupied",
      HeldToolRefusal.NoJob => BenchWork.Refusal(
        click.World,
        click.Held,
        "iiex-shaper-nojob"
      ),
      HeldToolRefusal.Unbuilt => "iiex-shaper-unbuilt",
      _ => null,
    };
    return code is null
      ? ClickAnswer.Taken
      : ClickAnswer.Refused(code, click.Held?.GetName() ?? "");
  }

  /// <summary>Error: a machine tool of another kind than a cutter offered to the tool post.</summary>
  public const string NeedsCutterError = "iiex-toolpost-needscutter";

  private static bool IsCutter(ItemStack? stack) =>
    MachineTool.KindOf(stack) == MachineCutterItemDefinitions.Kind;

  private static bool TakesAtToolPost(StructureClick click) =>
    MachineTool.IsTool(click.Held)
    || (click.Held == null && click.Player.Entity?.Controls.ShiftKey == true);

  private static ClickAnswer UseCutter(StructureClick click) {
    if (Built(click.World, click.PrincipalSelection.Position) is not { } shaper)
      return ClickAnswer.Pass;
    if (!TakesAtToolPost(click))
      return ClickAnswer.Pass;
    ControlPress.Take(click.Player, click.PrincipalSelection.Position);
    if (click.World.Side != EnumAppSide.Server)
      return ClickAnswer.Taken;
    ItemSlot? slot = click.Player.InventoryManager?.ActiveHotbarSlot;
    if (MachineTool.IsTool(click.Held) && !IsCutter(click.Held))
      return ClickAnswer.Refused(NeedsCutterError, click.Held!.GetName());
    if (IsCutter(click.Held)) {
      shaper.FitTool(slot!.TakeOut(1), out ItemStack? previous);
      slot.MarkDirty();
      Give(click, previous);
      return ClickAnswer.Taken;
    }
    shaper.FitTool(null, out ItemStack? taken);
    Give(click, taken);
    return ClickAnswer.Taken;
  }

  private static ClickAnswer UseCover(StructureClick click) {
    if (Built(click.World, click.PrincipalSelection.Position) is not { } shaper)
      return ClickAnswer.Pass;
    ControlPress.Take(click.Player, click.PrincipalSelection.Position);
    if (click.World.Side == EnumAppSide.Server)
      shaper.ToggleCover();
    return ClickAnswer.Taken;
  }

  private static ClickAnswer UseFoot(StructureClick click) {
    if (
      Built(click.World, click.PrincipalSelection.Position)
      is not { HasChips: true } shaper
    )
      return ClickAnswer.Pass;
    if (click.World.Side != EnumAppSide.Server)
      return ClickAnswer.Taken;
    if (shaper.TakeChips() is not { } chips)
      return ClickAnswer.Taken;
    Vec3d at = click.PrincipalSelection.Position.ToVec3d().Add(0.5, 0.5, 0.5);
    if (click.PrincipalSelection.Face is { } face)
      at.Add(face.Normalf.X * 0.6, face.Normalf.Y * 0.6, face.Normalf.Z * 0.6);
    click.World.GiveOrDrop(click.Player, chips, at);
    return ClickAnswer.Taken;
  }

  private static void Give(StructureClick click, ItemStack? stack) {
    click.World.GiveOrDrop(click.Player, stack, click.Player.Entity.Pos.XYZ);
  }

  /// <summary>Until the last stage is paid the construction takes the hold; a built shaper has no held control.</summary>
  /// <returns>False once the shaper is built.</returns>
  public bool OnFillerInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) =>
    !IsBuilt(world, principalSel.Position)
    && base.OnBlockInteractStep(secondsUsed, world, byPlayer, principalSel);

  public override bool OnBlockInteractStep(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) =>
    OnFillerInteractStep(
      secondsUsed,
      world,
      byPlayer,
      blockSel,
      blockSel.Position
    )
    || (
      IsBuilt(world, blockSel.Position)
      && base.OnBlockInteractStep(secondsUsed, world, byPlayer, blockSel)
    );

  /// <summary>Ends the construction's hold; a built shaper has none.</summary>
  public void OnFillerInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection principalSel,
    BlockPos clickedCell
  ) {
    ControlPress.End(byPlayer);
    if (!IsBuilt(world, principalSel.Position))
      base.OnBlockInteractStop(secondsUsed, world, byPlayer, principalSel);
  }

  public override void OnBlockInteractStop(
    float secondsUsed,
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel
  ) =>
    OnFillerInteractStop(
      secondsUsed,
      world,
      byPlayer,
      blockSel,
      blockSel.Position
    );

  /// <summary>The help of the control the player looks at, each line only while its action can do something now; an
  /// unbuilt shaper shows the next stage's.</summary>
  public WorldInteraction[] GetFillerInteractionHelp(
    IWorldAccessor world,
    BlockSelection principalSel,
    IPlayer forPlayer,
    BlockPos clickedCell
  ) {
    if (!IsBuilt(world, principalSel.Position))
      return base.GetPlacedBlockInteractionHelp(world, principalSel, forPlayer);
    string? id = ControlHit
      .Of(
        this,
        world.BlockAccessor.GetBlockEntity(principalSel.Position),
        principalSel
      )
      .Id;
    return
      id is not null
      && HelpTables.TryGetValue(id, out HelpLine[]? lines)
      && Shaper(world, principalSel.Position) is { } shaper
      ? [.. lines.Where(l => l.When(shaper, forPlayer)).Select(l => l.Line)]
      : [];
  }

  private sealed record HelpLine(
    WorldInteraction Line,
    System.Func<BlockEntityShaper, IPlayer, bool> When
  );

  private static bool Mounted(BlockEntityShaper shaper) =>
    shaper.Inventory[BlockEntityMachineTool.WorkSlot].Itemstack is not null;

  private static ItemStack? InHand(IPlayer player) =>
    player.InventoryManager?.ActiveHotbarSlot?.Itemstack;

  private static readonly HelpLine[] WindowHelp =
  [
    new(
      Help("iiex:shaper-help-mount"),
      (shaper, player) => !Mounted(shaper) && shaper.Takes(InHand(player))
    ),
    new(
      Help("iiex:shaper-help-takework", empty: true),
      (shaper, _) => Mounted(shaper)
    ),
  ];

  private static readonly HelpLine[] CutterHelp =
  [
    new(
      Help("iiex:shaper-help-cutter"),
      (_, player) => IsCutter(InHand(player))
    ),
    new(
      Help("iiex:shaper-help-takecutter", sneak: true, empty: true),
      (shaper, _) =>
        shaper.Inventory[BlockEntityMachineTool.ToolSlot].Itemstack is not null
    ),
  ];

  private static readonly HelpLine[] CoverHelp =
  [
    new(Help("iiex:shaper-help-coveropen"), (shaper, _) => !shaper.CoverOpen),
    new(Help("iiex:shaper-help-covershut"), (shaper, _) => shaper.CoverOpen),
  ];

  private static readonly HelpLine[] FootHelp =
  [
    new(Help("iiex:shaper-help-takechips"), (shaper, _) => shaper.HasChips),
  ];

  private static readonly Dictionary<string, HelpLine[]> HelpTables = new() {
    [WindowControl] = WindowHelp,
    [CutterControl] = CutterHelp,
    [CoverControl] = CoverHelp,
    [FootControl] = FootHelp,
  };

  /// <summary>The ids of the controls that have a help table.</summary>
  internal static IReadOnlyCollection<string> HelpedControls => HelpTables.Keys;

  /// <inheritdoc/>
  public HandbookControl[] GetHandbookOperatingHelp(ICoreClientAPI capi) =>
    [
      new("iiex:handbook-control-shaper-window", Lines(WindowHelp)),
      new("iiex:handbook-control-shaper-toolhead", Lines(CutterHelp)),
      new("iiex:handbook-control-shaper-cover", Lines(CoverHelp)),
    ];

  private static WorldInteraction[] Lines(HelpLine[] lines) =>
    [.. lines.Select(l => l.Line)];

  public override WorldInteraction[] GetPlacedBlockInteractionHelp(
    IWorldAccessor world,
    BlockSelection selection,
    IPlayer forPlayer
  ) =>
    GetFillerInteractionHelp(world, selection, forPlayer, selection.Position);

  private static WorldInteraction Help(
    string lang,
    bool sneak = false,
    bool empty = false
  ) =>
    new() {
      ActionLangCode = lang,
      MouseButton = EnumMouseButton.Right,
      HotKeyCode = sneak ? "shift" : null,
      Itemstacks = empty ? [] : null,
    };

  #endregion
}
