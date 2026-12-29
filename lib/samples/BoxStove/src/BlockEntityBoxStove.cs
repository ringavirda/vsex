using System;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry;
using ExpandedLib.Industry.Heat;
using ExpandedLib.Industry.Pipes;
using ExpandedLib.Machines;
using ExpandedLib.Registries;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace BoxStove;

/// <summary>The stove's fuel, fire and heat. A lit stove gives its smoke to the pipe run it is a node of, and goes out
/// when the run does not take it.</summary>
[BlockEntityRegister]
public class BlockEntityBoxStove : BlockEntityPipe, IHeatSource {
  /// <summary>Most pieces of fuel the stove holds, the burning one not counted.</summary>
  public const int MaxFuel = 8;

  // Times its vanilla duration a piece lasts in the shut stove.
  private const float SlowBurn = 3f;

  /// <summary>Seconds a lit stove stands a run that takes less than half its smoke.</summary>
  public const float ChokeSeconds = 10f;

  // Temperature of the smoke and of the hot iron, C.
  private const float HotTemperature = 200f;

  // C a game hour.
  private const float HeatPerHour = 400f;
  private const float CoolPerHour = 100f;

  // The lit firepit's.
  private const float HotStrength = 10f;

  /// <summary>Litres of smoke a lit stove offers a second: half of what one open pipe end leaks at 1 atm.</summary>
  public static float SmokePerSecond => IndustryValues.GasLeakRate / 2f;

  private readonly Fire _fire = new();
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

  /// <summary>Whether the fire burns.</summary>
  public bool Lit => _fire.Lit;

  /// <summary>Whether a flame would light it: it is out and holds fuel.</summary>
  public bool CanLight => !Lit && FuelHours > 0f;

  /// <summary>Game hours the fuel lasts, the burning piece with it.</summary>
  public float FuelHours => _burning + (_fuel?.StackSize ?? 0) * PieceHours;

  private float PieceHours =>
    BEBehaviorFuelBed.BurnDurationOf(_fuel)
    * SlowBurn
    / GameTime.MachineSecondsPerHour;

  protected override void DeclareState(ExBlockState state) {
    base.DeclareState(state);
    _fire.Declare(state, "lit");
    _body.Declare(state, "heat");
  }

  /// <summary>Takes one piece of the fuel in <paramref name="player"/>'s hand.</summary>
  /// <returns>False when it is no fuel, another kind than the stove holds, or the stove is full.</returns>
  public bool Load(IPlayer player) {
    ItemSlot hand = player.InventoryManager.ActiveHotbarSlot;
    if (
      Block is not BlockBoxStove stove
      || !stove.Burns(hand?.Itemstack)
      || _fuel is { } held
        && (
          held.StackSize >= MaxFuel
          || !held.Equals(
            Api.World,
            hand!.Itemstack,
            GlobalConstants.IgnoredStackAttributes
          )
        )
    )
      return false;
    if (Api.Side != EnumAppSide.Server)
      return true;
    ItemStack piece = hand!.Itemstack.Clone();
    piece.StackSize = 1 + (_fuel?.StackSize ?? 0);
    _fuel = piece;
    if (player.WorldData.CurrentGameMode != EnumGameMode.Creative) {
      hand.TakeOut(1);
      hand.MarkDirty();
    }
    MarkDirty(true);
    return true;
  }

  /// <summary>Lights the fire; does nothing when it burns or has no fuel.</summary>
  public void Light() {
    if (Api.Side != EnumAppSide.Server || !CanLight || !_fire.TryLight())
      return;
    _choked = 0f;
    Show("lit");
  }

  private void GoOut() {
    _fire.GoOut();
    Show("cold");
  }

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
    float shown = FuelHours;
    _burning -= hours;
    while (_burning <= 0f && _fuel != null) {
      _burning += PieceHours;
      if (--_fuel.StackSize <= 0)
        _fuel = null;
    }
    _burning = Math.Max(0f, _burning);
    _choked = Smokes(dt) ? 0f : _choked + dt;
    if (_burning <= 0f || _choked >= ChokeSeconds)
      GoOut();
    else if (_choked > 0f || MathF.Round(shown, 1) != MathF.Round(FuelHours, 1))
      MarkDirty();
  }

  private bool Smokes(float dt) =>
    NetworkSystem?.GetNetworkAt(Pos) is PipeNetwork run
    && run.ProduceGasMeasured(
      SmokePerSecond * dt,
      HotTemperature,
      "Exhaust",
      Api.World.BlockAccessor
    )
      >= SmokePerSecond * dt / 2f;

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
