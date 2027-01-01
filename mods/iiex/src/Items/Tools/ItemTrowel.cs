using System.Linq;
using ExpandedLib.Helpers;
using ExpandedLib.Registries;
using ExpandedLib.Structures;
using IronIndustryExpanded.Structures.Furnaces.Brickwork;
using IronIndustryExpanded.Structures.Furnaces.Lining;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Items.Tools;

/// <summary>
/// The trowel: a right click on a brick of a furnace's lining course lines the course's bare bricks, see
/// <see cref="LiningCourse"/>, and one on a flue junction closes a side of it, see
/// <see cref="BlockBrickFlue.CloseSide"/>. Every other click is the plain item's.
/// </summary>
[ItemRegister]
public class ItemTrowel : Item {
  private ExCoursePreview? _preview;
  private (int Change, int Refuse) _tinted;

  public override void OnLoaded(ICoreAPI api) {
    base.OnLoaded(api);
    if (api is not ICoreClientAPI capi)
      return;
    _preview = new ExCoursePreview(capi, "iiex:lining-preview");
    AimedPlacement.Preview(
      this,
      capi,
      (player, aimed) => BlockBrickFlue.PanelGhost(capi, player, aimed)
    );
  }

  public override void OnHeldIdle(ItemSlot slot, EntityAgent byEntity) {
    base.OnHeldIdle(slot, byEntity);
    if (
      _preview == null
      || (byEntity as EntityPlayer)?.Player is not { } player
    )
      return;
    BlockSelection? selection = player.CurrentBlockSelection;
    var (change, refuse) =
      selection == null
        ? ([], [])
        : LiningAct.Preview(byEntity.World, player, selection.Position);
    // The preview keeps its cells while the aim stands; the pack and the course change under it.
    if (_tinted != (change.Count, refuse.Count))
      _preview.Clear();
    _tinted = (change.Count, refuse.Count);
    _preview.Drive(player, this, selection, _ => (change, refuse));
  }

  public override void OnHeldInteractStart(
    ItemSlot slot,
    EntityAgent byEntity,
    BlockSelection blockSel,
    EntitySelection entitySel,
    bool firstEvent,
    ref EnumHandHandling handling
  ) {
    IWorldAccessor world = byEntity.World;
    if (
      blockSel != null
      && byEntity is EntityPlayer { Player: { } mason }
      && world.BlockAccessor.GetBlock(blockSel.Position)
        is BlockBrickFlue { IsJunction: true } junction
    ) {
      handling = EnumHandHandling.PreventDefault;
      if (firstEvent)
        junction.CloseSide(
          world,
          mason,
          blockSel.Position,
          BlockBrickFlue.SideTurnedBy(mason, blockSel)
        );
      return;
    }
    if (
      blockSel == null
      || (byEntity as EntityPlayer)?.Player is not { } player
      || LiningAct.Plan(world, blockSel.Position) is not { } plan
    ) {
      base.OnHeldInteractStart(
        slot,
        byEntity,
        blockSel,
        entitySel,
        firstEvent,
        ref handling
      );
      return;
    }
    handling = EnumHandHandling.PreventDefault;
    // One press lines one course, however long the button is kept down.
    if (!firstEvent)
      return;
    if (world.Side == EnumAppSide.Server)
      LiningAct.TryLine(world, player, blockSel.Position, out _);
    else if (LiningAct.Refusal(world, player, plan) is { Length: > 0 } code)
      (world.Api as ICoreClientAPI)?.TriggerIngameError(
        this,
        code,
        LiningAct.Line(code, plan)
      );
  }

  public override WorldInteraction[] GetHeldInteractionHelp(ItemSlot inSlot) =>
    [.. base.GetHeldInteractionHelp(inSlot) ?? [], .. LiningHelp()];

  private WorldInteraction[] LiningHelp() {
    if (
      api is not ICoreClientAPI capi
      || capi.World.Player?.CurrentBlockSelection is not { } selection
      || LiningAct.Plan(capi.World, selection.Position) is not { } plan
      || plan.Changes.Count == 0
      || plan.Gaps.Count > 0
    )
      return [];
    return
    [
      Help(
        "iiex:heldhelp-trowel-line",
        plan.Bricks,
        "game:refractorybrick-fired-tier1",
        "game:refractorybrick-fired-tier2",
        "game:refractorybrick-fired-tier3"
      ),
      Help("iiex:heldhelp-trowel-mortar", plan.Mortar, "game:mortar"),
    ];
  }

  private WorldInteraction Help(
    string langCode,
    int count,
    params string[] codes
  ) =>
    new() {
      ActionLangCode = langCode,
      MouseButton = EnumMouseButton.Right,
      Itemstacks =
      [
        .. codes
          .Select(c => api.World.GetItem(new AssetLocation(c)))
          .OfType<Item>()
          .Select(i => new ItemStack(i, count)),
      ],
    };
}
