using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockStructures.Casting;
using IronIndustryExpanded.BlockStructures.Casting.Blocks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.Items;

/// <summary>
/// A crafting diagram. Aimed at a dug pit with sand in the off hand, a diagram that plans a station in a pit
/// (<see cref="FlaskPits.Of"/>) places the station the pit's form names and pays its first course of sand;
/// every other diagram does nothing in the hand.
/// </summary>
[ItemRegister]
public class ItemDiagram : Item {
  /// <summary>The refusal code for a pit whose floor or walls are not solid all round, resolved through
  /// <c>ingameerror-</c>.</summary>
  public const string BadPitCode = "iiex-flaskpit-badpit";

  /// <summary>The refusal code for a pit whose side has a molten canal open into it off a launder face, resolved
  /// through <c>ingameerror-</c> with the form's name as argument.</summary>
  public const string BadCanalCode = "iiex-flaskpit-badcanal";

  /// <summary>The refusal code for a pit that is none of the diagram's forms, resolved through
  /// <c>ingameerror-</c> with the pit's extent and depth and the line naming every form of the diagram
  /// with its pit as arguments.</summary>
  public const string MisfitCode = "iiex-flaskpit-misfit";

  /// <summary>The refusal code for an off hand without the sand the first course pays, resolved through
  /// <c>ingameerror-</c>.</summary>
  public const string NoSandCode = "iiex-flaskpit-nosand";

  private bool PlansPit(IWorldAccessor world) =>
    FlaskPits.Of(world).Any(f => f.Diagram == Code.ToString());

  /// <summary>Reads the pit a diagram of <paramref name="diagram"/> is aimed at.</summary>
  /// <param name="world">The world the pit is in.</param>
  /// <param name="player">The aiming player; their facing picks the orientation among those that fit.</param>
  /// <param name="diagram">The diagram's full item code.</param>
  /// <param name="sel">The block aimed at; the pit holds the cell above its aimed face.</param>
  /// <param name="forms">The forms; those of <see cref="FlaskPits.Of"/> when null.</param>
  /// <returns>Null when the diagram plans no form or the aimed cell is no pit.</returns>
  public static PitVerdict? Read(
    IWorldAccessor world,
    IPlayer player,
    string diagram,
    BlockSelection sel,
    IReadOnlyList<PitForm>? forms = null
  ) {
    BlockPos aimed = sel.Position.AddCopy(sel.Face);
    forms ??= FlaskPits.Of(world);
    return FlaskPits.Judge(
      world.BlockAccessor,
      (form, side) =>
        world.GetBlock(new AssetLocation(form.Member.Replace("{side}", side)))
          is BlockFilledMegastructure block
          ? block.StructureAngle
          : null,
      (form, side) => LaunderFaces(world, form, side),
      forms,
      diagram,
      aimed,
      FacingToken(world, player, sel, forms, diagram)
    );
  }

  private static IReadOnlyList<LaunderFace>? LaunderFaces(
    IWorldAccessor world,
    PitForm form,
    string side
  ) =>
    world.GetBlock(new AssetLocation(form.Member.Replace("{side}", side)))
      is BlockFilledMegastructure
        and not BlockSandCastingBed
        and var block
      ? BlockEntitySandStation.LaunderFacesOf(block)
      : null;

  private static string FacingToken(
    IWorldAccessor world,
    IPlayer player,
    BlockSelection sel,
    IReadOnlyList<PitForm> forms,
    string diagram
  ) {
    PitForm? form = forms.FirstOrDefault(f => f.Diagram == diagram);
    Block? block =
      form == null
        ? null
        : world.GetBlock(new AssetLocation(form.Member.Replace("{side}", "n")));
    return block == null
      ? "n"
      : ExOrientation.TokenOf(
        Block.SuggestedHVOrientation(player, sel)[0],
        asLetter: true
      );
  }

  /// <summary>The cells a click would turn into a station and the cells that stop it.</summary>
  /// <returns>The cells the station takes, on every layer, and no refusal when the pit fits; no change and the cells that break the nearest
  /// form otherwise; both empty when the aimed cell is no pit.</returns>
  public static (
    IReadOnlyList<BlockPos> Change,
    IReadOnlyList<BlockPos> Refuse
  ) Preview(
    IWorldAccessor world,
    IPlayer player,
    string diagram,
    BlockSelection sel,
    IReadOnlyList<PitForm>? forms = null
  ) =>
    Read(world, player, diagram, sel, forms) is not { } verdict ? ([], [])
    : verdict.Fits ? (FlaskPits.Footprint(verdict.Match!), [])
    : ([], verdict.Red);

  /// <summary>Places the station the pit aimed at is dug for, pays its sand from the off hand and records the sand's
  /// rock on the station. A creative click takes nothing and records the rock of the sand held, or of the first loaded
  /// one.</summary>
  /// <param name="world">The world; read on the server.</param>
  /// <param name="player">The placing player; the sand comes from their off hand unless they are in creative.</param>
  /// <param name="diagram">The held diagram's full item code.</param>
  /// <param name="sel">The block aimed at.</param>
  /// <param name="failureCode">The refusal code, empty when the click placed or the aimed cell is no pit.</param>
  /// <param name="failureArgs">The refusal's lang arguments.</param>
  /// <param name="forms">The forms; those of <see cref="FlaskPits.Of"/> when null.</param>
  /// <returns>True when the station was placed; the diagram stays in the main hand.</returns>
  public static bool TryPlace(
    IWorldAccessor world,
    IPlayer player,
    string diagram,
    BlockSelection sel,
    out string failureCode,
    out object[] failureArgs,
    IReadOnlyList<PitForm>? forms = null
  ) {
    failureCode = "";
    failureArgs = [];
    if (Read(world, player, diagram, sel, forms) is not { } verdict)
      return false;
    PitForm form = verdict.Nearest;
    if (verdict.Match == null) {
      failureCode = MisfitCode;
      failureArgs = MisfitArgs(verdict, forms ?? FlaskPits.Of(world), diagram);
      return false;
    }
    if (!verdict.Fits) {
      PitMatch match = verdict.Match;
      bool canal = PitCheck.CanalOpensIn(
        world.BlockAccessor,
        match.Origin,
        form.Cells,
        match.Turn,
        LaunderFaces(world, form, match.Side)
      );
      failureCode = canal ? BadCanalCode : BadPitCode;
      failureArgs = canal
        ? [Lang.GetMatching(form.Name)]
        : [Lang.GetMatching(form.Name), form.Width, form.Length, form.Depth];
      return false;
    }
    ItemSlot hand = player.Entity.LeftHandItemSlot;
    bool free = player.WorldData.CurrentGameMode == EnumGameMode.Creative;
    if (
      !free
      && (
        !IsSand(hand.Itemstack?.Collectible)
        || hand.Itemstack!.StackSize < form.Sand
      )
    ) {
      failureCode = NoSandCode;
      failureArgs = [form.Sand, Lang.GetMatching(form.Name)];
      return false;
    }
    Block block = world.GetBlock(
      new AssetLocation(form.Member.Replace("{side}", verdict.Match.Side))
    );
    var at = new BlockSelection {
      Position = verdict.Match.Origin.Copy(),
      Face = BlockFacing.UP,
      HitPosition = new Vec3d(0.5, 1, 0.5),
    };
    if (!block.CanPlaceBlock(world, player, at, ref failureCode))
      return false;
    block.DoPlaceBlock(world, player, at, new ItemStack(block));
    CollectibleObject? sand = hand.Itemstack?.Collectible;
    if (!IsSand(sand))
      sand = world.Blocks.FirstOrDefault(IsSand);
    if (
      sand?.Variant["rock"] is { } rock
      && world.BlockAccessor.GetBlockEntity(at.Position) is { } station
    )
      FirstSand.Record(station, rock);
    if (!free) {
      hand.TakeOut(form.Sand);
      hand.MarkDirty();
    }
    return true;
  }

  private static bool IsSand([NotNullWhen(true)] CollectibleObject? held) =>
    held?.Code is { Domain: "game" } code && code.Path.StartsWith("sand-");

  private static object[] MisfitArgs(
    PitVerdict verdict,
    IReadOnlyList<PitForm> forms,
    string diagram
  ) {
    var (across, along) = (
      verdict.Shape.Floor.Max(p => p.X) - verdict.Shape.Floor.Min(p => p.X) + 1,
      verdict.Shape.Floor.Max(p => p.Z) - verdict.Shape.Floor.Min(p => p.Z) + 1
    );
    return
    [
      System.Math.Min(across, along),
      System.Math.Max(across, along),
      verdict.Shape.Depth,
      DigLine(forms.Where(f => f.Diagram == diagram)),
    ];
  }

  /// <summary>The pits of <paramref name="forms"/> as one line: each extent once, its depths with the form
  /// each makes, in the order of the table.</summary>
  private static string DigLine(IEnumerable<PitForm> forms) =>
    string.Join(
      Lang.Get("iiex:flaskpit-dig-else"),
      forms
        .GroupBy(f => (f.Width, f.Length))
        .Select(group =>
          string.Join(
            Lang.Get("iiex:flaskpit-dig-or"),
            group.Select(
              (f, i) =>
                Lang.Get(
                  i == 0 ? "iiex:flaskpit-dig-first" : "iiex:flaskpit-dig-next",
                  f.Width,
                  f.Length,
                  f.Depth,
                  Lang.GetMatching(f.Name)
                )
            )
          )
        )
    );

  /// <summary>The held text's lines for a diagram: one per form it plans, naming the form and its pit.</summary>
  /// <param name="world">The world whose forms are listed.</param>
  /// <param name="diagram">The diagram's full item code.</param>
  /// <returns>No line for a diagram that plans no pit.</returns>
  public static IEnumerable<string> HeldLines(
    IWorldAccessor world,
    string diagram
  ) =>
    FlaskPits
      .Of(world)
      .Where(f => f.Diagram == diagram)
      .Select(form =>
        Lang.Get(
          "iiex:flaskpit-held",
          form.Width,
          form.Length,
          form.Depth,
          Lang.GetMatching(form.Name)
        )
      );

  /// <inheritdoc/>
  public override void GetHeldItemInfo(
    ItemSlot inSlot,
    StringBuilder dsc,
    IWorldAccessor world,
    bool withDebugInfo
  ) {
    base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
    foreach (string line in HeldLines(world, Code.ToString()))
      dsc.AppendLine(line);
  }

  private ExCoursePreview? _preview;

  public override void OnHeldIdle(ItemSlot slot, EntityAgent byEntity) {
    base.OnHeldIdle(slot, byEntity);
    if ((byEntity as EntityPlayer)?.Player is not { } player)
      return;
    if (_preview == null) {
      if (api is not ICoreClientAPI capi || !PlansPit(byEntity.World))
        return;
      _preview = new ExCoursePreview(capi, "iiex:diagram-preview-" + Code.Path);
    }
    _preview.Drive(
      player,
      this,
      player.CurrentBlockSelection,
      sel => Preview(byEntity.World, player, Code.ToString(), sel)
    );
  }

  public override void OnHeldInteractStart(
    ItemSlot slot,
    EntityAgent byEntity,
    BlockSelection blockSel,
    EntitySelection entitySel,
    bool firstEvent,
    ref EnumHandHandling handling
  ) {
    base.OnHeldInteractStart(
      slot,
      byEntity,
      blockSel,
      entitySel,
      firstEvent,
      ref handling
    );
    if (
      !PlansPit(byEntity.World)
      || blockSel == null
      || (byEntity as EntityPlayer)?.Player is not { } player
      || Read(byEntity.World, player, Code.ToString(), blockSel) == null
    )
      return;
    handling = EnumHandHandling.PreventDefault;
    if (byEntity.World.Side != EnumAppSide.Server)
      return;
    if (
      !byEntity.World.Claims.TryAccess(
        player,
        blockSel.Position,
        EnumBlockAccessFlags.BuildOrBreak
      )
    )
      return;
    if (
      TryPlace(
        byEntity.World,
        player,
        Code.ToString(),
        blockSel,
        out string failureCode,
        out object[] failureArgs
      )
    )
      return;
    if (failureCode != "")
      (player as IServerPlayer)?.SendIngameError(
        failureCode,
        null,
        failureArgs
      );
  }
}
