using System.Collections.Generic;
using ExpandedLib.Blocks;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Machines;
using ExpandedLib.Motion;
using ExpandedLib.Structures;
using IronIndustryExpanded.BlockStructures.Crafting.Blocks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace IronIndustryExpanded.BlockStructures.Crafting.BlockEntities;

/// <summary>
/// The block entity of a counter with candles: the candles' lit state, the stages that build it and the
/// drawn state the client mesh follows. The persist key of the lit state is <c>dt_lit</c>.
/// </summary>
public abstract class BlockEntityCandleCounter : BlockEntityMachineStation {
  /// <summary>Whether the candles are lit. Only fitted candles burn; see <see cref="CandlesBurn"/>.</summary>
  [Persist("dt_lit")]
  public bool Lit { get; set; }

  /// <summary>Whether the candles give light and show their flames.</summary>
  public bool CandlesBurn => Lit && CandlesFitted;

  /// <summary>The name of the construction stage that pays the counter; it is built once that stage is
  /// paid.</summary>
  protected abstract string BuiltStage { get; }

  /// <summary>True once the paying stage is paid; the window works from then, with or without the
  /// candles.</summary>
  public bool IsConstructed => StructureStanding.Of(this).Reached(BuiltStage);

  /// <summary>True once the candle stage is paid, which draws the candles and claims their cell.</summary>
  public bool CandlesFitted =>
    GetBehavior<ExRightClickConstructable>()?.IsComplete ?? false;

  private readonly BEBehaviorMotion _motion;
  private string _drawn = "";

  /// <summary>Adds the behaviour that draws the counter.</summary>
  protected BlockEntityCandleCounter() {
    _motion = new BEBehaviorMotion(this);
    Behaviors.Add(_motion);
  }

  #region Drawn state

  /// <summary>The element set drawn for the paid stages and the counter's contents.</summary>
  /// <param name="built">The selective elements the paid stages have added; null reads as none.</param>
  protected abstract string[]? Compose(string[]? built);

  /// <summary>A key that changes whenever <see cref="Compose"/> would draw something else.</summary>
  protected abstract string DrawnKey();

  /// <summary>The elements of the fitted candles: the body, and the wicks of the state given.</summary>
  /// <param name="lit">Whether the candles are lit.</param>
  protected static IEnumerable<string> Candles(bool lit) =>
    [
      "Candles/Cube16/*",
      "Candles/Cube2/*",
      lit ? "Candles/WicksLit/*" : "Candles/WicksUnlit/*",
    ];

  /// <summary>Rebuilds the client mesh when what it draws has changed.</summary>
  protected void RefreshDrawn() {
    if (Api?.Side != EnumAppSide.Client)
      return;
    string key = DrawnKey();
    if (key == _drawn)
      return;
    _drawn = key;
    _motion.Refresh();
  }

  /// <summary>Lights or snuffs the candles and re-lights the block. Server-side.</summary>
  public void SetLit(bool lit) {
    if (Lit == lit)
      return;
    bool burned = CandlesBurn;
    Lit = lit;
    MarkDirty();
    Api?.World.BlockAccessor.MarkBlockDirty(Pos);
    Relight(burned);
    RefreshDrawn();
  }

  private static readonly byte[] Dark = [0, 0, 0];

  // The engine reads the old and the new light from this live entity, so the old one is removed by value.
  private void Relight(bool burned) {
    if (Api == null)
      return;
    byte[] before = burned ? BlockCandleCounter.LitHsv : Dark;
    byte[] now = CandlesBurn ? BlockCandleCounter.LitHsv : Dark;
    if (Api.Side == EnumAppSide.Client)
      GlowRelight.Follow(this, before, now, Pos);
    else
      GlowRelight.Apply(Api.World.BlockAccessor, before, now, Pos);
  }

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    _motion.Drive(new MotionSetup { Compose = Compose });
    _motion.WarmStages();
    _drawn = DrawnKey();
    if (api.Side == EnumAppSide.Client)
      Inventory.SlotModified += _ => RefreshDrawn();
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    bool wasLit = Lit;
    bool burned = CandlesBurn;
    base.FromTreeAttributes(tree, worldForResolving);
    if (Lit != wasLit) {
      Api?.World.BlockAccessor.MarkBlockDirty(Pos);
      Relight(burned);
    }
    RefreshDrawn();
  }

  public override void OnExchanged(Block block) {
    base.OnExchanged(block);
    _motion.Refresh();
  }

  public override void OnBlockBroken(IPlayer? byPlayer = null) {
    base.OnBlockBroken(byPlayer);
    if (
      this is not BlockEntityOfficeTable
      && byPlayer?.WorldData.CurrentGameMode != EnumGameMode.Creative
    )
      TableChange.DropTop(this);
  }

  public override void OnBlockRemoved() {
    if (CandlesBurn)
      GlowRelight.Clear(this, BlockCandleCounter.LitHsv, Pos);
    base.OnBlockRemoved();
  }

  #endregion

  /// <summary>Right-click on a built counter: opens or closes its window.</summary>
  public abstract void OnInteract(IPlayer byPlayer);
}
