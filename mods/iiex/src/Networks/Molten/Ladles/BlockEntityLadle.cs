using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.FastForwarding;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Metals;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using ExpandedLib.Rendering;
using ExpandedLib.Structures;
using IronIndustryExpanded.Networks.Molten.Canals;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace IronIndustryExpanded.Networks.Molten.Ladles;

/// <summary>
/// Block entity of the static ladle: one bath of a single liquid metal with slag floating over it, up to
/// <see cref="Capacity"/> units in all, cooled at <see cref="CooldownSpeed"/>, with the stopper's state and the level the clips follow.
/// It is not a node of the molten graph: metal comes in through <see cref="Receive"/>.
/// </summary>
[BlockEntityRegister]
public class BlockEntityLadle : ExBlockEntity, IChiselableMolten {
  /// <summary>The synced key of the stopper's bit, which the declared <c>open</c> and <c>shut</c> clips follow.</summary>
  public const string OpenKey = "stopperOpen";

  /// <summary>The synced key of the bath's fill fraction, 0 empty to 1 at <see cref="Capacity"/>, which the
  /// <c>fill</c> clip follows.</summary>
  public const string LevelKey = "bathLevel";

  /// <summary>The synced key of the units of slag floating over the metal.</summary>
  public const string SlagKey = "contentSlag";

  private readonly MoltenHold _hold = new(ArrivalHeat.Mean, static () => { });
  private float _pourCarry;
  private long _lastDrainSoundMs;
  private float _syncedRate;
  private float _syncedDegree;
  private string? _drawn;
  private string _supports = "";
  private readonly MoltenStream _nozzle;
  private LadleSurfaceRenderer? _surface;
  private ItemStack? _slagStack;

  /// <summary>The nozzle's spout in the principal's frame: the stream leaves the nozzle's lip and falls through the
  /// outlet cell, landing on the floor of the canal start there.</summary>
  private static readonly MoltenSpout NozzleSpout = new(
    new Vec3f(8f, 4.5f, 8f),
    -16f,
    1.24f,
    1f
  );

  /// <summary>The fuel of the cover laid on the bath (<see cref="LadleCover.Charcoal"/> or
  /// <see cref="LadleCover.Coke"/>), or <c>null</c> for a bare bath; cleared when the bath is poured out.</summary>
  public string? Cover { get; private set; }

  /// <summary>Whether the stopper stands lifted off the nozzle.</summary>
  [Persist(OpenKey)]
  public bool StopperOpen { get; private set; }

  /// <summary>The uid of the player who lifted the stopper, to whom a fire the stream starts is laid; empty while it
  /// is seated and when nobody is known.</summary>
  public string OpenedByUid { get; private set; } = "";

  /// <summary>Units the bath holds at most (<c>IiexConfig.LadleCapacity</c>).</summary>
  public static int Capacity => IiexValues.LadleCapacity;

  /// <summary>Cooldown rate ( deg C per game hour) stamped on the bath: <see cref="LadleCooling.BathRate"/> of the units
  /// held, metal and slag, which falls as the bath deepens; the full bath's for an empty one. A cover multiplies it by
  /// <c>IiexConfig.LadleCoverCooldownFactor</c>.</summary>
  public float CooldownSpeed => LadleCooling.BathRate(Held, Cover);

  /// <summary>Units per second poured while the stopper is open (<c>IiexConfig.LadlePourRate</c>).</summary>
  public static int PourRate => IiexValues.LadlePourRate;

  /// <summary>Units of the bottom layer, 0 when empty: the metal, or the slag when the bath holds slag alone.</summary>
  public int Units => _hold.Units;

  /// <summary>Units of slag floating over the metal; 0 when none or when the bath is slag alone.</summary>
  public int SlagUnits => _hold.Slag;

  /// <summary>Units in the bath, metal and slag.</summary>
  public int Held => Units + _hold.Slag;

  /// <summary>Whether slag lies on top of the bath, over a metal or alone.</summary>
  public bool SlagOnTop =>
    Units > 0 && (_hold.Slag > 0 || MoltenMetal.IsSlag(_hold.Metal));

  /// <summary>The bath's fill fraction, 0 to 1, of <see cref="Held"/>.</summary>
  public float Level => Capacity > 0 ? (float)Held / Capacity : 0f;

  /// <summary>The bath's carrier stack, or <c>null</c> when empty. Read-only: the bath owns it. It is the bottom
  /// layer's: the slag's when the bath holds slag alone.</summary>
  public ItemStack? Metal => Units > 0 ? _hold.Carrier : null;

  /// <summary>The bath's temperature ( deg C), 0 when empty.</summary>
  public float Temperature =>
    Metal is { } metal ? MoltenMetal.GetTemperature(Api.World, metal) : 0f;

  /// <summary>Whether the nozzle's stream runs: the last pour tick moved metal into the outlet start.</summary>
  public bool Pouring => _nozzle.Pouring;

  /// <summary>Whether the bath holds metal under its melting point, the bound a canal cell sets at: an open stopper
  /// passes none of it until enough fresh hot metal lifts the mean back to it. Slag floating over the metal is held by the metal's bound;
  /// slag alone by the slag's own.</summary>
  public bool TooColdToPour =>
    Metal is { } metal
    && Temperature < MoltenMetal.MeltingPointOf(Api.World, metal);

  private float? NozzleFoot =>
    Api == null ? null
    : Api.World.BlockAccessor.GetBlockEntity(Pos.DownCopy())
      is BlockEntityMoltenCanalStart start
      ? start.MetalSurfaceVoxels - 16f
    : MoltenFeet.Spill(Api, Pos.DownCopy(), Pos);

  /// <summary>Whether the bath holds metal hot enough to flow, as <see cref="MoltenMetal.IsLiquid"/> reads it, the
  /// state the readout names; false when empty. It gates the pour and the break.</summary>
  public bool IsLiquid =>
    Metal is { } metal && MoltenMetal.IsLiquid(Api.World, metal);

  /// <summary>Creates the ladle and the tick that cools the bath and pours it once a second.</summary>
  public BlockEntityLadle() {
    _nozzle = new MoltenStream(this) {
      Spout = () => NozzleSpout,
      Foot = () => NozzleFoot,
    };
    Behaviors.Add(
      new BEBehaviorFastForward(
        this,
        dt => {
          OnServerTick();
          Pull();
          Pour(dt);
        },
        1000
      )
    );
  }

  /// <summary>Whether every construction stage is built; an unfinished ladle takes no metal and its lever is not
  /// there.</summary>
  public bool IsConstructed => StructureStanding.Of(this).IsBuilt;

  /// <summary>The index of the last construction stage built, 0 before any stage is paid.</summary>
  public int Stage => StructureStanding.Of(this).StageIndex;

  /// <summary>The next stage's build materials as hover help, or <c>null</c> when the ladle is finished.</summary>
  public WorldInteraction[]? ConstructionHelp =>
    GetBehavior<ExRightClickConstructable>()?.GetConstructionInteractionHelp();

  /// <summary>The element paths the ladle draws at the finished stage: its whole shape, with the cover group of
  /// <paramref name="cover"/> when the bath is covered and neither group when it is bare, and the launder section of
  /// each side in <paramref name="shapeSides"/>.</summary>
  /// <param name="stages">The stages of the ladle's layout, each with the elements it draws.</param>
  /// <param name="cover">The bath's cover fuel, or <c>null</c> for a bare bath.</param>
  /// <param name="shapeSides">The sides that carry a support in the shape's own frame, where the lever is east; the
  /// shape draws a launder section for west, north and south.</param>
  /// <param name="slag">Whether slag lies on top of the bath, which then draws the slag surface in place of the
  /// metal's.</param>
  /// <param name="metal">Whether the bath holds metal, which draws the metal's surface unless slag lies on top; an
  /// empty bath draws neither surface.</param>
  public static string[] DrawnElements(
    IReadOnlyList<LayoutStage> stages,
    string? cover,
    IEnumerable<BlockFacing> shapeSides,
    bool slag = false,
    bool metal = false
  ) => DrawnElements(stages, stages.Count - 1, cover, shapeSides, slag, metal);

  /// <summary>The element paths the ladle draws once <paramref name="stage"/> is built: the elements of each stage up
  /// to it, and once the lining's last course is in, the cover group of <paramref name="cover"/> and the launder section of each
  /// side in <paramref name="shapeSides"/>.</summary>
  /// <param name="stages">The stages of the ladle's layout, each with the elements it draws.</param>
  /// <param name="stage">The index of the last stage built, an index into <paramref name="stages"/>.</param>
  /// <param name="cover">The bath's cover fuel, or <c>null</c> for a bare bath.</param>
  /// <param name="shapeSides">The sides whose support has built its launder, in the shape's own frame; none is
  /// drawn before the lining's last course is in.</param>
  /// <param name="slag">Whether slag lies on top of the bath: its surface is drawn in place of the metal's once the
  /// lining's last course is in.</param>
  /// <param name="metal">Whether the bath holds metal: its surface is drawn once the lining's last course is in,
  /// unless slag lies on top; an empty bath draws neither surface.</param>
  public static string[] DrawnElements(
    IReadOnlyList<LayoutStage> stages,
    int stage,
    string? cover,
    IEnumerable<BlockFacing> shapeSides,
    bool slag = false,
    bool metal = false
  ) {
    bool lined = stages
      .Take(stage + 1)
      .Any(s => s.Name == BlockLadle.BathStage);
    return
    [
      .. stages
        .Take(stage + 1)
        .SelectMany(s => s.Elements)
        .Select(e => e + "/*"),
      .. !lined ? Array.Empty<string>()
      : slag ? BlockLadle.SlagSurfaceElements
      : metal ? BlockLadle.MetalSurfaceElements
      : Array.Empty<string>(),
      .. !lined
        ? Array.Empty<string>()
        : cover switch
        {
          LadleCover.Charcoal => new[] { "VesselLining/Bath/CoverCharcoal/*" },
          LadleCover.Coke => ["VesselLining/Bath/CoverCoke/*"],
          _ => Array.Empty<string>(),
        },
      .. !lined
        ? Array.Empty<string>()
        : shapeSides.Select(side =>
          $"Launder{char.ToUpperInvariant(side.Code[0])}/*"
        ),
    ];
  }

  /// <summary>Lays the cover of the fuel the player holds on the bath, taking <c>IiexConfig.LadleCoverItems</c> pieces.</summary>
  /// <param name="byPlayer">The player; the click is theirs only when they hold a fuel.</param>
  /// <returns>True when the click is a cover's: the bath holds metal, bare, and the player holds charcoal, coke or
  /// another fuel, which is refused.
  /// The cover is laid on the server only, and only when the held stack covers its cost.</returns>
  public bool TryCover(IPlayer byPlayer) {
    ItemSlot? slot = byPlayer.InventoryManager?.ActiveHotbarSlot;
    if (Held <= 0 || Cover != null)
      return false;
    if (LadleCover.FuelOf(slot?.Itemstack) is not { } fuel)
      return LadleCover.Refuse(
        byPlayer,
        slot?.Itemstack,
        IiexValues.LadleCoverItems
      );
    if (
      Api.Side == EnumAppSide.Server
      && LadleCover.Pay(byPlayer, slot!, IiexValues.LadleCoverItems)
    ) {
      Cover = fuel;
      SyncCooldown(CooldownSpeed);
      MarkDirty();
    }
    return true;
  }

  /// <summary>Adds metal or slag to the bath, up to the room left in <see cref="Capacity"/> for both together. Slag
  /// floats over the metal; a metal poured on slag alone goes under it.</summary>
  /// <param name="metal">A carrier stack of the metal or slag; only its item code is read.</param>
  /// <param name="units">Units offered, above 0.</param>
  /// <param name="temperature">Temperature ( deg C) of the incoming metal; the bath takes the mean by units.</param>
  /// <returns>Units taken: 0 when the ladle is not finished, the bath is full, <paramref name="units"/> is not above 0, the code does not
  /// resolve, the bath holds a different metal, or the bath holds metal that is not liquid.</returns>
  public int Receive(ItemStack metal, int units, float temperature) {
    if (!IsConstructed)
      return 0;
    if (Units > 0 && !IsLiquid)
      return 0;
    // With no metal in it, slag left by a save that lost the metal's stack is not part of the bath.
    if (units > 0 && Units <= 0)
      _hold.Hold(_hold.Carrier, 0);
    _hold.ReadCarrier(Api.World);
    int taken = _hold.RunIn(
      Api.World,
      units,
      metal.Collectible.Code.ToString(),
      temperature,
      Capacity,
      CooldownSpeed
    );
    if (taken <= 0)
      return 0;
    SyncCooldown(CooldownSpeed);
    UpdateGlow();
    MarkDirty();
    return taken;
  }

  private void SyncCooldown(float rate) {
    if (_hold.Carrier is { } stack)
      MoltenMetal.SyncCooldownSpeed(Api.World, stack, rate);
  }

  /// <summary>Sets the stopper lifted or seated and syncs it to clients.</summary>
  /// <param name="open">True to lift the stopper off the nozzle, false to seat it.</param>
  /// <param name="byUid">The acting player's uid; empty for nobody.</param>
  public void SetStopper(bool open, string byUid = "") {
    if (StopperOpen == open)
      return;
    StopperOpen = open;
    OpenedByUid = open ? byUid : "";
    MarkDirty();
  }

  /// <summary>Pours the bath into the canal start under the nozzle for <paramref name="seconds"/> at
  /// <see cref="PourRate"/>: the metal first, then the slag that floated on it. A full start takes none and is soaked with the bath's heat; a start that is solidified or
  /// holds another metal is left as it is. With no canal start but an open cell under the nozzle the stream falls and
  /// puddles on the floor as a canal tap's does (<see cref="MoltenSpill"/>), slag as a heap; what the spill has no room
  /// for stays in the bath.</summary>
  /// <param name="seconds">Game seconds since the last pour, above 0.</param>
  /// <returns>Units poured: 0 on the client, with the stopper shut, with a bath that is empty or below its melting
  /// point (<see cref="TooColdToPour"/>), or with neither a canal start under the nozzle nor an open cell above a floor
  /// that catches a spill.</returns>
  public int Pour(float seconds) {
    string metal = Metal?.Collectible.Code.ToString() ?? "";
    float temperature = Temperature;
    int poured = Drain(seconds);
    if (Api.Side == EnumAppSide.Server)
      _nozzle.Update(poured > 0, metal, temperature);
    return poured;
  }

  private int Drain(float seconds) {
    if (
      Api.Side != EnumAppSide.Server
      || !StopperOpen
      || TooColdToPour
      || Metal is not { } metal
    ) {
      _pourCarry = 0f;
      return 0;
    }
    IBlockAccessor blocks = Api.World.BlockAccessor;
    BlockPos below = Pos.DownCopy();
    var start = blocks.GetBlockEntity(below) as BlockEntityMoltenCanalStart;
    BlockPos? landing =
      start == null ? MoltenSpill.CatchCell(blocks, below) : null;
    if (start == null && landing == null) {
      _pourCarry = 0f;
      return 0;
    }

    _pourCarry += PourRate * seconds;
    int wanted = Math.Min(Units, (int)_pourCarry);
    _pourCarry -= (int)_pourCarry;
    if (wanted <= 0)
      return 0;

    int accepted;
    if (start != null) {
      int remaining = wanted;
      start.ReceiveLiquidMetal(metal, ref remaining, Temperature);
      accepted = wanted - remaining;
    } else {
      accepted = MoltenSpill.Pour(
        Api,
        Pos,
        landing!,
        metal.Collectible.Code.ToString(),
        Temperature,
        wanted,
        ref _lastDrainSoundMs,
        OpenedByUid
      );
    }
    if (accepted <= 0)
      return 0;

    Draw(accepted);
    MarkDirty();
    return accepted;
  }

  // The slag left when the metal is gone is stamped with the rate of the bath before the draw.
  private void Draw(int units) {
    float rate = CooldownSpeed;
    _hold.ReadCarrier(Api.World);
    _hold.Draw(units);
    _hold.EnsureCarrier(Api.World, rate);
    if (Held <= 0)
      Cover = null;
    UpdateGlow();
  }

  private void OnServerTick() {
    if (_hold.Carrier != null) {
      float rate = CooldownSpeed;
      SyncCooldown(rate);
      float degree = MathF.Floor(Temperature);
      if (rate != _syncedRate || degree != _syncedDegree) {
        _syncedRate = rate;
        _syncedDegree = degree;
        MarkDirty();
      }
    }
    UpdateGlow();
  }

  /// <summary>What the bath leaves when the ladle is broken or chiselled: metal bits and slag lumps, 5 units to
  /// each, as the shank ladle's.</summary>
  /// <returns>The recovery stacks, metal first; empty when the bath is empty or its solid items do not resolve.</returns>
  public IReadOnlyList<ItemStack> BreakRecovery() {
    var stacks = new List<ItemStack>();
    if (Metal is not { } metal)
      return stacks;
    void Add(AssetLocation code, int units) {
      if (
        units > 0
        && MoltenChisel.BuildRecovery(
          Api.World,
          code,
          Temperature,
          units,
          slagFallback: MoltenMetal.IsSlag(code.ToString())
        )
          is { } stack
      )
        stacks.Add(stack);
    }
    Add(metal.Collectible.Code, Units);
    Add(MetalRegistry.MoltenItemOf("slag"), _hold.Slag);
    return stacks;
  }

  /// <summary>Whether the bath holds metal that has stopped flowing, however hot; false when empty or liquid.</summary>
  public bool IsSet => Units > 0 && !IsLiquid;

  #region Chisel-out (IChiselableMolten)

  bool IChiselableMolten.HasChiselableContent => IsSet;

  bool IChiselableMolten.CanChiselOut =>
    IsSet && MoltenMetal.IsHardened(Api.World, Metal!);

  bool IChiselableMolten.CanBreakOut => IsSet;

  string? IChiselableMolten.ChiselBlockedError => "iiex-canaltoohot";

  /// <summary>Server-side: empties the set bath and its cover, returning its metal as bits and its slag as lumps,
  /// 5 units each.</summary>
  /// <returns>The recovery stacks; empty off the server, when the bath has not set or is empty.</returns>
  public IReadOnlyList<ItemStack> ChiselOutAll() {
    if (Api?.Side != EnumAppSide.Server || !IsSet)
      return [];
    IReadOnlyList<ItemStack> recovered = BreakRecovery();
    _hold.Clear();
    Cover = null;
    UpdateGlow();
    _pourCarry = 0f;
    MarkDirty();
    return recovered;
  }

  /// <summary>As <see cref="ChiselOutAll"/>, the first stack only.</summary>
  public ItemStack? ChiselOut() => ChiselOutAll().FirstOrDefault();

  #endregion

  #region Supports

  /// <summary>The input sides that carry a support, as world faces; the recorded sides, whether or not the support
  /// still stands until <see cref="CheckSupports"/> has run.</summary>
  public IReadOnlyList<BlockFacing> SupportSides =>
    [.. _supports.Select(BlockFacing.FromFirstLetter)];

  /// <summary>The recorded sides turned into the shape's frame, where the lever is east, which is how the shape
  /// names the launder sections.</summary>
  public IReadOnlyList<BlockFacing> ShapeSupportSides =>
    [
      .. SupportSides.Select(side =>
        ExOrientation.RotateFacing(
          side,
          -ExOrientation.AngleFromSide(Block.Variant["side"])
        )
      ),
    ];

  /// <summary>The recorded sides, in the shape's frame, whose support stands and has built its launder stage.</summary>
  public IReadOnlyList<BlockFacing> ShapeLaunderSides =>
    [
      .. SupportSides
        .Where(side =>
          Api?.World.BlockAccessor.GetBlockEntity(SupportPos(side))
            is BlockEntityLadleSupport { LaunderBuilt: true }
        )
        .Select(side =>
          ExOrientation.RotateFacing(
            side,
            -ExOrientation.AngleFromSide(Block.Variant["side"])
          )
        ),
    ];

  /// <summary>The element paths the ladle draws now: its built stages, its cover and the launder section of each
  /// side whose support has built its launder.</summary>
  public string[] DrawnNow =>
    DrawnElements(
      BlockLayouts.Of(Block)!.Stages,
      Stage,
      Cover,
      ShapeLaunderSides,
      SlagOnTop,
      Held > 0
    );

  /// <summary>Redraws the ladle when what it draws has changed since the last draw: a stage, the cover, a support
  /// or a support's launder stage.</summary>
  /// <returns>True when the ladle was redrawn; false when nothing changed or the ladle is not initialised.</returns>
  public bool RefreshDrawn() {
    if (Api == null || DrawnState == _drawn)
      return false;
    _drawn = DrawnState;
    GetBehavior<BEBehaviorClipActions>()?.Refresh();
    return true;
  }

  /// <summary>Whether <paramref name="side"/> carries a recorded support.</summary>
  /// <param name="side">A horizontal face.</param>
  public bool HasSupport(BlockFacing side) => _supports.Contains(side.Code[0]);

  /// <summary>The principal position of the support on <paramref name="side"/>: two cells out from the axis, at the
  /// level above the ladle's own.</summary>
  /// <param name="side">A horizontal face.</param>
  public BlockPos SupportPos(BlockFacing side) => Pos.AddCopy(side, 2).Up();

  /// <summary>The face the lever stands on, which carries no support.</summary>
  public BlockFacing LeverSide =>
    ExOrientation.RotateFacing(
      BlockFacing.EAST,
      ExOrientation.AngleFromSide(Block.Variant["side"])
    );

  /// <summary>Records <paramref name="side"/> as carrying a support and syncs it.</summary>
  /// <param name="side">A horizontal face.</param>
  public void RecordSupport(BlockFacing side) {
    if (HasSupport(side))
      return;
    _supports = string.Concat(_supports.Append(side.Code[0]).OrderBy(c => c));
    MarkDirty();
  }

  /// <summary>Forgets the support on <paramref name="side"/> and syncs it; nothing when none is recorded.</summary>
  /// <param name="side">A horizontal face.</param>
  public void ClearSupport(BlockFacing side) {
    if (!HasSupport(side))
      return;
    _supports = _supports.Replace(side.Code.Substring(0, 1), "");
    MarkDirty();
  }

  /// <summary>The ladle that owns <paramref name="cell"/>, whether it is the principal or one of its fillers.</summary>
  /// <param name="accessor">The world's block accessor.</param>
  /// <param name="cell">Any position.</param>
  /// <returns>The ladle's entity, or <c>null</c> when <paramref name="cell"/> belongs to no ladle.</returns>
  public static BlockEntityLadle? At(IBlockAccessor accessor, BlockPos cell) =>
    accessor.GetBlockEntity(cell) switch {
      BlockEntityLadle ladle => ladle,
      BlockEntityStructureFiller { Principal: { } principal } =>
        accessor.GetBlockEntity(principal) as BlockEntityLadle,
      _ => null,
    };

  /// <summary>The input side a click on <paramref name="clicked"/> names: the face of the ladle the cell lies on,
  /// and for a corner cell the one the selection's face or hit point is nearer.</summary>
  /// <returns>The side, or <c>null</c> for a cell on the axis column.</returns>
  private BlockFacing? SideOf(BlockPos clicked, BlockSelection selection) {
    var sides = new List<BlockFacing>(2);
    if (clicked.X != Pos.X)
      sides.Add(clicked.X > Pos.X ? BlockFacing.EAST : BlockFacing.WEST);
    if (clicked.Z != Pos.Z)
      sides.Add(clicked.Z > Pos.Z ? BlockFacing.SOUTH : BlockFacing.NORTH);
    if (sides.Count < 2)
      return sides.FirstOrDefault();
    if (selection.Face is { IsHorizontal: true } face && sides.Contains(face))
      return face;
    Vec3d hit = selection.HitPosition ?? new Vec3d(0.5, 0.5, 0.5);
    return Math.Abs(hit.X - 0.5) >= Math.Abs(hit.Z - 0.5)
      ? sides.First(s => s.Axis == EnumAxis.X)
      : sides.First(s => s.Axis == EnumAxis.Z);
  }

  /// <summary>The refusal code for a support set against the ladle on <paramref name="side"/>, or <c>null</c> when the
  /// column takes it: the lever's side, a side that has a support, the side the outlet canal leaves by, a column
  /// that holds a block, an entity or another player's claim, then a column with nothing solid under it.</summary>
  private string? RefusalFor(IPlayer? byPlayer, BlockFacing side, Block support) {
    IBlockAccessor accessor = Api.World.BlockAccessor;
    if (side == LeverSide)
      return BlockLadleSupport.LeverSide;
    if (HasSupport(side))
      return BlockLadleSupport.SideTaken;
    BlockPos outlet = Pos.DownCopy();
    if (
      accessor.GetBlock(outlet) is BlockMoltenCanal canal
      && canal.HasConnectorAt(accessor, outlet, side)
    )
      return BlockLadleSupport.OutletSide;
    BlockPos top = SupportPos(side);
    for (int level = 0; level < 3; level++) {
      Block there = accessor.GetBlock(top.DownCopy(level));
      if (there.Id != 0 && !there.IsReplacableBy(support))
        return BlockLadleSupport.ColumnTaken;
      BlockPos cell = top.DownCopy(level);
      if (
        support.CollisionBoxes is { Length: > 0 }
        && Api.World.GetIntersectingEntities(
          cell,
          support.GetCollisionBoxes(accessor, cell),
          e => e.IsInteractable
        ).Length != 0
      )
        return BlockLadleSupport.EntityIntersecting;
      if (
        byPlayer != null
        && !Api.World.Claims.TryAccess(
          byPlayer,
          cell,
          EnumBlockAccessFlags.BuildOrBreak
        )
      )
        return BlockLadleSupport.Claimed;
    }
    if (!accessor.GetBlock(top.DownCopy(3)).SideSolid[BlockFacing.UP.Index])
      return BlockLadleSupport.NoGround;
    return null;
  }

  /// <summary>The variant of the support <paramref name="held"/> that looks at the ladle from <paramref name="side"/>.</summary>
  /// <returns>The variant; <c>null</c> when the block has none.</returns>
  private Block? SupportFacing(Block held, BlockFacing side) =>
    Api.World.GetBlock(
      new AssetLocation(
        held.Code.Domain,
        held.Code.Path[..(held.Code.Path.LastIndexOf('-') + 1)]
          + ExOrientation.TokenOf(side.Opposite, true)
      )
    );

  /// <summary>Where and as what the held support stands once a click on <paramref name="aimed"/> places it, and
  /// why the click will refuse it.</summary>
  /// <param name="byPlayer">The aiming player.</param>
  /// <param name="held">The block of the held support.</param>
  /// <param name="aimed">The selection on one of this ladle's cells.</param>
  /// <returns>The variant looking at the ladle, its principal cell, and the lang key of the refusal, <c>null</c> when
  /// the click places it. A cell of the axis column names no side: the cell across the aimed face, refused as a
  /// click on no input side is.</returns>
  public (Block Placed, BlockPos Cell, string? Refusal)? SupportPose(
    IPlayer byPlayer,
    Block held,
    BlockSelection aimed
  ) {
    if (SideOf(aimed.Position, aimed) is not { } side)
      return (
        held,
        aimed.Position.AddCopy(aimed.Face),
        PlaceFailureKey(BlockLadleSupport.NeedLadle)
      );
    if (SupportFacing(held, side) is not { } support)
      return null;
    string? refusal = RefusalFor(byPlayer, side, support);
    return (
      support,
      SupportPos(side),
      refusal == null ? null : PlaceFailureKey(refusal)
    );
  }

  private static string PlaceFailureKey(string code) =>
    "game:placefailure-" + code;

  /// <summary>Sets a support against the ladle on the side <paramref name="clicked"/> lies on, as the held
  /// <paramref name="stack"/> places it, and records the side.</summary>
  /// <param name="byPlayer">The placing player.</param>
  /// <param name="stack">The held stack; its block is the support, turned to look at the ladle.</param>
  /// <param name="clicked">The ladle cell the player clicked.</param>
  /// <param name="selection">The click's selection.</param>
  /// <param name="failureCode">Set to the refusal's code when nothing is placed.</param>
  /// <returns>True when the support was placed; false with <paramref name="failureCode"/> set otherwise.</returns>
  public bool TryAttachSupport(
    IPlayer byPlayer,
    ItemStack stack,
    BlockPos clicked,
    BlockSelection selection,
    ref string failureCode
  ) {
    if (SideOf(clicked, selection) is not { } side) {
      failureCode = BlockLadleSupport.NeedLadle;
      return false;
    }
    if (SupportFacing(stack.Block, side) is not { } support) {
      failureCode = BlockLadleSupport.NeedLadle;
      return false;
    }
    if (RefusalFor(byPlayer, side, support) is { } refusal) {
      MegablockFootprint.GiveBack(Api.World, support, SupportPos(side));
      failureCode = refusal;
      return false;
    }
    BlockPos at = SupportPos(side);
    support.DoPlaceBlock(
      Api.World,
      byPlayer,
      new BlockSelection { Position = at, Face = side.Opposite },
      stack
    );
    if (Api.Side == EnumAppSide.Server)
      RecordSupport(side);
    return true;
  }

  /// <summary>Drops the record of every side whose column holds no support looking at the ladle. Nothing is
  /// dropped while the column's chunk is not loaded.</summary>
  public void CheckSupports() {
    if (Api?.Side != EnumAppSide.Server)
      return;
    IBlockAccessor accessor = Api.World.BlockAccessor;
    foreach (BlockFacing side in SupportSides) {
      BlockPos at = SupportPos(side);
      if (accessor.GetChunkAtBlockPos(at) == null)
        continue;
      if (
        accessor.GetBlock(at) is not BlockLadleSupport support
        || support.FacingLadle != side.Opposite
      )
        ClearSupport(side);
    }
  }

  /// <summary>Breaks every attached support, each as a break by <paramref name="byPlayer"/>.</summary>
  /// <param name="byPlayer">The breaking player; a Creative player's break drops nothing. <c>null</c> drops as a
  /// break by no player does.</param>
  public void BreakSupports(IPlayer? byPlayer = null) {
    foreach (BlockFacing side in SupportSides) {
      BlockPos at = SupportPos(side);
      if (Api.World.BlockAccessor.GetBlock(at) is BlockLadleSupport)
        Api.World.BlockAccessor.BreakBlock(at, byPlayer);
      ClearSupport(side);
    }
  }

  /// <summary>Draws the liquid metal of each attached support's launder into the bath, as much as the bath takes.</summary>
  /// <returns>Units drawn: 0 on the client, from a support that is not finished, a launder that is empty or has set, with a bath holding another
  /// metal or a metal that is not liquid, or with a bath that is full.</returns>
  public int Pull() {
    if (Api.Side != EnumAppSide.Server)
      return 0;
    int drawn = 0;
    foreach (BlockFacing side in SupportSides) {
      if (
        Api.World.BlockAccessor.GetBlockEntity(SupportPos(side))
          is not BlockEntityLadleSupport {
            IsBuilt: true,
            Launder: { HasMoltenMetal: true } cell
          } support
        || MoltenMetal.CreateStack(
          Api.World,
          cell.CellMetalType,
          cell.CellTemperature
        )
          is not { } metal
      )
        continue;
      string metalCode = cell.CellMetalType;
      float temperature = cell.CellTemperature;
      int taken = Receive(metal, cell.CellAmount, temperature);
      if (taken <= 0)
        continue;
      drawn += cell.DrainMetal(taken);
      support.CountDrawn(taken, metalCode, temperature);
    }
    return drawn;
  }

  #endregion

  #region Serialization

  // The stack is read before the units: setting it zeroes them.
  protected override void DeclareState(ExBlockState state) {
    state
      .String(
        "openedBy",
        () => OpenedByUid.Length > 0 ? OpenedByUid : null,
        v => OpenedByUid = v ?? ""
      )
      .Stack(
        "content",
        () => _hold.Carrier,
        stack => _hold.Hold(stack, 0, _hold.Slag)
      )
      .Int(
        "contentUnits",
        () => Units,
        units => {
          if (_hold.Carrier != null)
            _hold.Units = units;
        }
      )
      .Int(
        SlagKey,
        () => _hold.Slag,
        slag => _hold.Hold(_hold.Carrier, _hold.Units, slag)
      )
      .String(LadleCover.Key, () => Cover, cover => Cover = cover)
      .String("supports", () => _supports, sides => _supports = sides ?? "")
      .Tree(LevelKey, tree => tree.SetFloat(LevelKey, Level), (_, _) => { });
    _nozzle.Declare(state, "nozzle");
  }

  public override void OnLoadCollectibleMappings(
    IWorldAccessor worldForResolve,
    Dictionary<int, AssetLocation> oldBlockIdMapping,
    Dictionary<int, AssetLocation> oldItemIdMapping,
    int schematicSeed,
    bool resolveImports
  ) {
    base.OnLoadCollectibleMappings(
      worldForResolve,
      oldBlockIdMapping,
      oldItemIdMapping,
      schematicSeed,
      resolveImports
    );
    // The mapping changes the stack in place; the hold takes its code again.
    _hold.Hold(_hold.Carrier, _hold.Units, _hold.Slag);
  }

  #endregion

  #region Incandescent block light

  private readonly GlowHold _glow = new();
  private bool _glowSaved;
  private byte _lastGlow;

  /// <summary>The glow level the last relight published. Assigned whole on the main thread; the only glow the
  /// lighting thread may read, since <see cref="GlowLightLevel"/> walks live state.</summary>
  public byte LitGlow => _lastGlow;

  /// <summary>Block-light value (0-24) the bath emits, in <see cref="HeatGlow.Light"/>'s steps; 0 when empty.</summary>
  public byte GlowLightLevel =>
    Api?.World != null && Held > 0
      ? HeatGlow.Light(Temperature, _lastGlow)
      : (byte)0;

  private void UpdateGlow() {
    byte old = _lastGlow;
    _lastGlow = _glow.Held(this, GlowLightLevel, old, RecheckGlow);
    if (Api?.Side == EnumAppSide.Server)
      GlowRelight.Apply(Api.World.BlockAccessor, old, _lastGlow, Pos);
  }

  private void RecheckGlow() {
    byte old = _lastGlow;
    UpdateGlow();
    if (_lastGlow != old)
      MarkDirty();
  }

  #endregion

  #region Drawn state

  private string DrawnState =>
    $"{Stage}|{Cover}|{_supports}|{string.Concat(ShapeLaunderSides.Select(side => side.Code[0]))}|{SlagOnTop}|{Held > 0}";

  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    CheckSupports();
    if (GetBehavior<BEBehaviorClipActions>() is { } clips)
      clips.Compose = _ =>
        [
          .. DrawnNow
            .Except(BlockLadle.MetalSurfaceElements)
            .Except(BlockLadle.SlagSurfaceElements),
        ];
    _drawn = DrawnState;
    if (!_glowSaved)
      _lastGlow = GlowLightLevel;
    _glow.Resume(this, RecheckGlow);
    if (api is ICoreClientAPI capi && !this.IsOverAir()) {
      BuildSurface(capi);
      _nozzle.Build();
      RefreshSurface();
      RegisterGameTickListener(_ => RefreshSurface(), 1000);
    } else
      _nozzle.Update(false, "", 0f);
  }

  private void BuildSurface(ICoreClientAPI capi) {
    _surface = new LadleSurfaceRenderer(Pos, capi, Block);
    capi.Event.RegisterRenderer(_surface, EnumRenderStage.Opaque);
  }

  public override void OnExchanged(Block block) {
    base.OnExchanged(block);
    if (_surface == null || Api is not ICoreClientAPI capi)
      return;
    _surface.Dispose();
    BuildSurface(capi);
    RefreshSurface();
  }

  /// <summary>Sets the bath's drawing to what the ladle holds now: the metal, or the slag where it floats over it, at
  /// the bath's level and temperature, and the nozzle's stream. Client only.</summary>
  private void RefreshSurface() {
    _nozzle.Refresh();
    if (_surface == null)
      return;
    _surface.Level = Level;
    _surface.Temperature = Temperature;
    _surface.Slag = SlagOnTop;
    _surface.Stack = SlagOnTop ? SlagStack() : Metal;
  }

  private ItemStack? SlagStack() {
    if (
      _slagStack == null
      && Api.World.GetItem(MetalRegistry.MoltenItemOf("slag")) is { } slag
    )
      _slagStack = new ItemStack(slag);
    return _slagStack;
  }

  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    base.FromTreeAttributes(tree, worldForResolving);
    byte before = _lastGlow;
    if (_glow.Load(tree, out byte saved)) {
      _lastGlow = saved;
      _glowSaved = true;
    }
    RefreshDrawn();
    if (Api?.Side == EnumAppSide.Client)
      RefreshSurface();
    GlowRelight.Follow(this, before, _lastGlow, Pos);
  }

  public override void ToTreeAttributes(ITreeAttribute tree) {
    base.ToTreeAttributes(tree);
    _glow.Save(tree, _lastGlow);
  }

  /// <summary>In Creative the supports go with the ladle, and drop nothing.</summary>
  public override void OnBlockBroken(IPlayer? byPlayer = null) {
    if (
      Api.Side == EnumAppSide.Server
      && byPlayer?.WorldData.CurrentGameMode == EnumGameMode.Creative
    )
      BreakSupports(byPlayer);
    base.OnBlockBroken(byPlayer);
  }

  public override void OnBlockRemoved() {
    GlowRelight.Clear(this, _glow, ref _lastGlow, Pos);
    DisposeSurface();
    base.OnBlockRemoved();
  }

  public override void OnBlockUnloaded() {
    DisposeSurface();
    base.OnBlockUnloaded();
  }

  private void DisposeSurface() {
    _surface?.Dispose();
    _surface = null;
    _nozzle.Dispose();
  }

  #endregion

  #region HUD

  public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc) {
    base.GetBlockInfo(forPlayer, dsc);
    if (!IsConstructed)
      return;
    dsc.AppendLine(
      Lang.Get(
        StopperOpen
          ? IiexLang.LadleInfoStopperOpen
          : IiexLang.LadleInfoStopperShut
      )
    );
    if (Metal is not { } metal) {
      dsc.AppendLine(Lang.Get(IiexLang.MoltenshankladleInfoEmpty, Capacity));
      return;
    }

    string state = Lang.Get(
      MoltenMetal.StateOf(Api.World, metal) switch {
        MoltenState.Liquid => IiexLang.MetalstateLiquid,
        MoltenState.Hardened => IiexLang.MetalstateHardened,
        _ => IiexLang.MetalstateSoft,
      }
    );
    string name = MoltenMetal.DisplayName(metal.Collectible.Code.ToString());
    dsc.AppendLine(
      _hold.Slag > 0
        ? Lang.Get(
          IiexLang.LadleInfoBathSlag,
          name,
          Units,
          _hold.Slag,
          Capacity,
          state,
          MoltenMetal.FormatTemperature(Temperature)
        )
        : Lang.Get(
          IiexLang.LadleInfoBath,
          name,
          Units,
          Capacity,
          state,
          MoltenMetal.FormatTemperature(Temperature)
        )
    );
    if (Cover != null)
      dsc.AppendLine(Lang.Get("iiex:ladle-info-cover-" + Cover));
    if (StoppedKey is { } stopped)
      dsc.AppendLine(Lang.Get(stopped, OutletMetalName()));
    AppendWaitingInfo(dsc);
  }

  /// <summary>The lang key of why the open stopper passes nothing now: the bath is under its melting point, the cell
  /// under the nozzle is water, a block that is neither open nor a canal start, or an open drop with no floor that
  /// catches a spill, or the outlet start under the nozzle has set, holds another metal or is full, in that order.</summary>
  /// <returns>The key; <c>null</c> when the stopper is shut, the bath is empty, or the metal runs.</returns>
  public string? StoppedKey {
    get {
      if (!StopperOpen || Metal is not { } metal)
        return null;
      if (TooColdToPour)
        return IiexLang.LadleInfoTooCold;
      IBlockAccessor blocks = Api.World.BlockAccessor;
      BlockPos below = Pos.DownCopy();
      if (blocks.GetBlockEntity(below) is not BlockEntityMoltenCanalStart start)
        return MoltenSpill.CatchCell(blocks, below) != null ? null
          : blocks.GetBlock(below).IsLiquid() ? IiexLang.LadleInfoOutletWater
          : MoltenSpill.FallCell(blocks, below) != null
            ? IiexLang.LadleInfoOutletNoFloor
          : IiexLang.LadleInfoOutletBlocked;
      if (start.Solidified)
        return IiexLang.LadleInfoOutletSet;
      if (
        start.CellAmount > 0
        && start.CellMetalType != metal.Collectible.Code.ToString()
      )
        return IiexLang.LadleInfoOutletMetal;
      return start.CellAmount >= start.MaxUnitCapacity
        ? IiexLang.LadleInfoOutletFull
        : null;
    }
  }

  private string OutletMetalName() =>
    Api.World.BlockAccessor.GetBlockEntity(Pos.DownCopy())
      is BlockEntityMoltenCanalStart { CellAmount: > 0 } start
      ? MoltenMetal.DisplayName(start.CellMetalType)
      : "";

  /// <summary>The lines naming the metal each attached launder holds back, and why the bath takes none of it.</summary>
  private void AppendWaitingInfo(StringBuilder dsc) {
    foreach (BlockFacing side in SupportSides)
      if (
        Api.World.BlockAccessor.GetBlockEntity(SupportPos(side))
          is BlockEntityLadleSupport support
        && support.WaitingLine(this) is { } line
      )
        dsc.AppendLine(line);
  }

  /// <summary>The lang key of the reason the bath takes none of <paramref name="metalCode"/> now: another metal in
  /// the bath, a bath that has set, or a full one, in that order. Slag is taken over any metal, and any metal over
  /// slag alone.</summary>
  /// <returns>The key; <c>null</c> when the bath would take it, or the ladle is not finished.</returns>
  public string? RefusalKey(string metalCode) {
    if (!IsConstructed)
      return null;
    MoltenBath bath = Units > 0 ? _hold.Bath : MoltenBath.Empty;
    bath.Add(metalCode, 1, 0f, int.MaxValue, out int fits);
    return fits <= 0 ? IiexLang.LadleWaitsLaunderMetal
      : IsSet ? IiexLang.LadleWaitsLaunderSet
      : Held >= Capacity ? IiexLang.LadleWaitsLaunderFull
      : null;
  }

  #endregion
}
