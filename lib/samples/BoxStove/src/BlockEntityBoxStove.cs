using System;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Machines;
using ExpandedLib.Networks;
using ExpandedLib.Registries;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace BoxStove;

/// <summary>The stove's fuel, fire and heat. A click with fuel loads it and a held flame lights it. A lit stove gives
/// its smoke to the pipe run its blocktype's network membership joins, and goes out when the run does not take
/// it.</summary>
[BlockEntityRegister]
public class BlockEntityBoxStove
  : ExBlockEntity,
    IInteractable,
    IIgnitable,
    IHeatSource {
  /// <summary>Most pieces of fuel the stove holds, the burning one not counted.</summary>
  public const int MaxFuel = 8;

  /// <summary>Seconds a lit stove stands a run that takes less than half its smoke.</summary>
  public const float ChokeSeconds = 10f;

  private const float IgniteSeconds = 3f;

  // Times its vanilla duration a piece lasts in the shut stove.
  private const float SlowBurn = 3f;

  // Temperature of the smoke and of the hot iron, C.
  private const float HotTemperature = 200f;

  // C a game hour.
  private const float HeatPerHour = 400f;
  private const float CoolPerHour = 100f;

  // The lit firepit's.
  private const float HotStrength = 10f;

  /// <summary>Litres of smoke a lit stove offers a second: half of what one open pipe end leaks at 1 atm.</summary>
  public static float SmokePerSecond => IndustryValues.GasLeakRate / 2f;

  private readonly HeatBody _body = new();

  [Persist("fuel")]
  private ItemStack? _fuel;

  // Game hours left of the piece that burns.
  [Persist("burning")]
  private float _burning;

  // Seconds the run has refused the smoke; kept when the fire goes out of it, for the look.
  [Persist("choked")]
  private float _choked;

  public BlockEntityBoxStove() => Behaviors.Add(new Burning(this));

  /// <summary>Whether the fire burns: the lit variant stands.</summary>
  public bool Lit => Block.Variant["fire"] == "lit";

  /// <summary>Whether a flame would light it: it is out and holds fuel.</summary>
  public bool CanLight => !Lit && FuelHours > 0f;

  /// <summary>Game hours the fuel lasts, the burning piece with it.</summary>
  public float FuelHours => _burning + (_fuel?.StackSize ?? 0) * PieceHours;

  private float PieceHours =>
    BEBehaviorFuelBed.BurnDurationOf(_fuel)
    * SlowBurn
    / GameTime.MachineSecondsPerHour;

  protected override void DeclareState(ExBlockState state) =>
    _body.Declare(state, "heat");

  /// <summary>Takes one piece of the fuel in the player's hand.</summary>
  public bool OnBlockInteractStart(
    IWorldAccessor world,
    IPlayer byPlayer,
    BlockSelection blockSel,
    ref EnumHandling handling
  ) {
    ItemSlot hand = byPlayer.InventoryManager.ActiveHotbarSlot;
    if (hand?.Itemstack is not { } piece || !Takes(piece))
      return false;
    // The behaviour that forwards the click drops a lesser answer of the entity itself.
    handling = EnumHandling.PreventSubsequent;
    if (world.Side == EnumAppSide.Server) {
      _fuel = new ItemStack(piece.Collectible, 1 + (_fuel?.StackSize ?? 0));
      if (byPlayer.WorldData.CurrentGameMode != EnumGameMode.Creative) {
        hand.TakeOut(1);
        hand.MarkDirty();
      }
      MarkDirty();
    }
    return true;
  }

  // A fuel of the blocktype's list, of the kind the stove holds, while there is room.
  private bool Takes(ItemStack piece) =>
    Block
      .Attributes["fuels"]
      .AsArray<string>([])
      .Contains(piece.Collectible.Code.ToString())
    && (
      _fuel == null
      || _fuel.StackSize < MaxFuel && _fuel.Collectible == piece.Collectible
    );

  /// <inheritdoc/>
  public EnumIgniteState OnTryIgniteBlock(
    EntityAgent byEntity,
    BlockPos pos,
    float secondsIgniting
  ) =>
    CanLight
      ? Igniting(secondsIgniting)
      : EnumIgniteState.NotIgnitablePreventDefault;

  /// <inheritdoc/>
  public void OnTryIgniteBlockOver(
    EntityAgent byEntity,
    BlockPos pos,
    float secondsIgniting,
    ref EnumHandling handling
  ) {
    handling = EnumHandling.PreventDefault;
    if (Api.Side != EnumAppSide.Server || !CanLight)
      return;
    _choked = 0f;
    Show("lit");
  }

  /// <inheritdoc/>
  public EnumIgniteState OnTryIgniteStack(
    EntityAgent byEntity,
    BlockPos pos,
    ItemSlot slot,
    float secondsIgniting
  ) => Lit ? Igniting(secondsIgniting) : EnumIgniteState.NotIgnitable;

  private static EnumIgniteState Igniting(float seconds) =>
    seconds >= IgniteSeconds
      ? EnumIgniteState.IgniteNow
      : EnumIgniteState.Ignitable;

  // The lit variant carries the light, the embers and the sound.
  private void Show(string fire) {
    Block shown = Api.World.GetBlock(Block.CodeWithVariant("fire", fire));
    Api.World.BlockAccessor.ExchangeBlock(shown.Id, Pos);
    MarkDirty(true);
  }

  private void Burn(float dt, float hours) {
    _body.ReadAmbient(this, IndustryValues.PipeAmbientTemperature);
    if (!Lit) {
      _body.Cool(CoolPerHour, hours);
      return;
    }
    _body.Chase(HotTemperature, HeatPerHour, CoolPerHour, hours);
    _burning -= hours;
    while (_burning <= 0f && _fuel != null) {
      _burning += PieceHours;
      if (--_fuel.StackSize <= 0)
        _fuel = null;
    }
    _burning = Math.Max(0f, _burning);
    _choked = Smokes(SmokePerSecond * dt) ? 0f : _choked + dt;
    if (_burning <= 0f || _choked >= ChokeSeconds)
      Show("cold");
    else
      MarkDirty();
  }

  // Whether the smoke has a way out: the open collar, or a run that takes half of it.
  private bool Smokes(float litres) {
    if (Api.World.BlockAccessor.GetBlock(Pos.UpCopy()).Id == 0) {
      ExParticles.GasLeak(Api.World, Pos, BlockFacing.UP);
      return true;
    }
    return GetBehavior<BEBehaviorNetworkMember>()
        ?.NetworkSystem?.GetNetworkAt(Pos)
        is PipeNetwork run
      && run.ProduceGasMeasured(
        litres,
        HotTemperature,
        "Exhaust",
        Api.World.BlockAccessor
      )
        >= litres / 2f;
  }

  /// <summary>The lit firepit's strength at full heat, in proportion as the iron warms and cools.</summary>
  public float GetHeatStrength(
    IWorldAccessor world,
    BlockPos heatSourcePos,
    BlockPos heatReceiverPos
  ) =>
    HotStrength
    * (_body.Temperature - _body.Ambient)
    / (HotTemperature - _body.Ambient);

  public override void OnBlockBroken(IPlayer? byPlayer = null) {
    if (Api.Side == EnumAppSide.Server && _fuel != null)
      Api.World.SpawnItemEntity(_fuel, Pos.ToVec3d().Add(0.5, 0.5, 0.5));
    base.OnBlockBroken(byPlayer);
  }

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    dsc.AppendLine(
      Lit
        ? Lang.Get("boxstove:stove-info-burning", $"{FuelHours:0.0}")
        : Lang.Get("boxstove:stove-info-out")
    );
    if (_choked > 0f)
      dsc.AppendLine(Lang.Get("boxstove:stove-info-choked"));
  }

  private sealed class Burning(BlockEntityBoxStove stove)
    : BEBehaviorProductionMachine(stove) {
    protected override void OnProductionTick(float dt) =>
      stove.Burn(dt, (float)TickGameHours);
  }
}
