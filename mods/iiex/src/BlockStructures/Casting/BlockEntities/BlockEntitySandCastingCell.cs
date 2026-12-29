using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Industry.Casting;
using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.Molten;
using ExpandedLib.Registries;
using IronIndustryExpanded.BlockNetworkMolten;
using IronIndustryExpanded.Items;
using IronIndustryExpanded.Supports;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace IronIndustryExpanded.BlockStructures.Casting.BlockEntities;

/// <summary>
/// The 1x1 sand casting small flask: the sand station base with iiex's falling stream, tap and cup geometry.
/// </summary>
[BlockEntityRegister]
public class BlockEntitySandCastingCell
  : BlockEntitySandStation,
    IMoltenStreamSource {
  private readonly MoltenStream _stream;
  private readonly MoltenStream _second;

  // Units each face's canal fed since the last server tick, and the metal and temperature last moved.
  private int _movedFirstTick;
  private int _movedSecondTick;
  private string _movedMetal = "";
  private float _movedTemperatureC;
  private MoltenSpout? _tapSpout;
  private MoltenSpout? _secondSpout;

  /// <summary>Creates the cell with its pouring stream.</summary>
  public BlockEntitySandCastingCell() {
    _stream = new MoltenStream(this) {
      Foot = () => StreamSpout != null ? null : StreamFoot,
      Spout = () => StreamSpout,
    };
    _second = new MoltenStream(this) {
      Spout = () => SecondSpout,
      SpoutOnly = true,
    };
  }

  /// <inheritdoc/>
  public bool Pouring => _stream.Pouring || _second.Pouring;

  /// <inheritdoc/>
  /// <remarks>The metal in the cavity once it holds any; until then the sand floor the spout declares.</remarks>
  public float? StreamFoot =>
    Spec is { Cavity: [var cavity, ..] }
    && GetBehavior<BEBehaviorMoltenCell>() is { CellAmount: > 0 } cell
      ? MoltenFeet.Surface(
        cavity.Y1,
        cavity.Y2 - cavity.Y1,
        cell.CellAmount / (float)Math.Max(1, cell.MaxUnitCapacity)
      )
      : null;

  #region Lifecycle

  /// <inheritdoc/>
  public override void Initialize(ICoreAPI api) {
    base.Initialize(api);
    if (api.Side != EnumAppSide.Server) {
      _stream.Build();
      _second.Build();
    }
  }

  /// <inheritdoc/>
  public override void OnExchanged(Block block) {
    base.OnExchanged(block);
    _stream.Build();
    _second.Build();
  }

  /// <inheritdoc/>
  public override void OnBlockRemoved() {
    _stream.Dispose();
    _second.Dispose();
    base.OnBlockRemoved();
  }

  /// <inheritdoc/>
  public override void OnBlockUnloaded() {
    _stream.Dispose();
    _second.Dispose();
    base.OnBlockUnloaded();
  }

  /// <inheritdoc/>
  public override void FromTreeAttributes(
    ITreeAttribute tree,
    IWorldAccessor worldForResolving
  ) {
    ForgetUnheldPattern(tree, worldForResolving);
    base.FromTreeAttributes(tree, worldForResolving);
    if (Api?.Side == EnumAppSide.Client) {
      _stream.Refresh();
      _second.Refresh();
    }
  }

  /// <summary>Rewrites a saved impression whose pattern no longer resolves, or has no entry for this flask, as no impression over rammed sand; the metal in the cavity stays.</summary>
  private void ForgetUnheldPattern(ITreeAttribute tree, IWorldAccessor? world) {
    if (
      world is null
      || tree.GetString("cc_pattern") is not { Length: > 0 } code
      || StationCode is not { } station
    )
      return;
    Item? pattern = world.GetItem(new AssetLocation(code));
    if (Kind is { } kind && CastingWork.For(pattern, kind) != null)
      return;

    world.Logger?.Warning(
      "Dropped the saved impression of {0} at {1}: {2} has no entry for the {3}",
      Block?.Code,
      Pos,
      code,
      station
    );
    tree.RemoveAttribute("cc_pattern");
    tree.SetInt("cc_pressed", 0);
    tree.SetInt("cc_cores", 0);
    tree.SetInt("cc_coldbatches", 0);
    tree.SetFloat("cc_feedgap", 0f);
    tree.SetInt("cc_sand", (int)SandStationLogic.AfterShakeOut);
  }

  /// <summary>Gives the metal of a pour that has no casting to become, as bits of five units each, and empties the cavity.</summary>
  private bool ShakeOutUnheldPour(IPlayer byPlayer, BEBehaviorMoltenCell cell) {
    if (Api.Side != EnumAppSide.Server)
      return true;
    if (
      MoltenChisel.BuildRecovery(
        Api.World,
        new AssetLocation(cell.CellMetalType),
        cell.CellTemperature,
        cell.CellAmount
      ) is { } bits
    )
      Api.World.GiveOrDrop(byPlayer, bits, Pos.ToVec3d().Add(0.5, 0.6, 0.5));
    cell.ClearContents();
    cell.ClearCapacity();
    cell.SetExposure(0f, CoolingContact.Sand);
    ExSounds.Play(Api, Pos, ExSounds.StoneCrush, 0.7f);
    MarkDirty();
    return true;
  }

  /// <inheritdoc/>
  protected override void DeclareState(ExBlockState state) {
    _stream.Declare(state);
    _second.Declare(state, "second");
    base.DeclareState(state);
  }

  #endregion

  #region Wrong flask

  /// <summary>Shakes out a pour that has no impression, and refuses a pattern that has no entry for this flask, naming the flasks it has, as the click that would imprint it.</summary>
  /// <param name="byPlayer">The clicking player.</param>
  /// <param name="held">The active hotbar stack, or null for an empty hand.</param>
  /// <returns>True when the pour was shaken out, or the click was refused with <c>iiex-flask-wrongflask</c> and the player told; false for an empty hand, anything but a pattern, a pattern the flask holds an entry for, a pattern whose entries do not parse, and any click that would not imprint.</returns>
  protected override bool OnStationInteract(IPlayer byPlayer, ItemStack? held) {
    if (
      held is null
      && !HasImpression
      && GetBehavior<BEBehaviorMoltenCell>() is { CellAmount: > 0 } pour
      && MoltenCooling.ShakeoutReady(
        pour.CellMetalType,
        pour.CellTemperature,
        pour.IsHardened
      )
    )
      return ShakeOutUnheldPour(byPlayer, pour);
    if (
      held is null
      || Sand != SandStationLevel.Full
      || HasImpression
      || CastingWork.SpecsOf(held.Collectible) is not { Count: > 0 } specs
      || (Kind is { } kind && CastingWork.For(held.Collectible, kind) != null)
    )
      return false;

    if (Api.Side == EnumAppSide.Server)
      (byPlayer as IServerPlayer)?.SendIngameError(
        "iiex-flask-wrongflask",
        null,
        FlasksOf(specs)
      );
    return true;
  }

  // Flasks a text names in this order, any other station after them in load order.
  private static readonly string[] FlaskOrder =
  [
    "iiex:smallflask",
    "iiex:floorflask",
    "iiex:pitflask",
    "iiex:longflask",
  ];

  internal static string FlasksOf(IReadOnlyList<MoldSpec> specs) {
    string[] names =
    [
      .. CastingWork
        .Stations.Where(k =>
          specs.Any(s =>
            string.Equals(s.Station, k.Code, StringComparison.OrdinalIgnoreCase)
          )
        )
        .OrderBy(k =>
          Array.IndexOf(FlaskOrder, k.Code) is >= 0 and var at
            ? at
            : FlaskOrder.Length
        )
        .Select(k => Lang.Get(k.Name)),
    ];
    return names.Length < 2
      ? string.Concat(names)
      : $"{string.Join(", ", names[..^1])} {Lang.Get("iiex:castingstation-or")} {names[^1]}";
  }

  #endregion

  #region Stream

  /// <inheritdoc/>
  protected override void OnMetalMoved(
    int units,
    string metal,
    float temperatureC
  ) {
    _movedMetal = metal;
    _movedTemperatureC = temperatureC;
  }

  /// <inheritdoc/>
  protected override void OnFaceFed(int face, int units) {
    if (face == 1)
      _movedSecondTick += units;
    else
      _movedFirstTick += units;
  }

  /// <inheritdoc/>
  protected override void OnStationTick(float dt) {
    _stream.Update(_movedFirstTick > 0, _movedMetal, _movedTemperatureC);
    _second.Update(_movedSecondTick > 0, _movedMetal, _movedTemperatureC);
    _movedFirstTick = 0;
    _movedSecondTick = 0;
  }

  /// <inheritdoc/>
  protected override bool FeedShown => Pouring || base.FeedShown;

  /// <summary>The metal runs over the feed while the first piece fills: its units over the piece's own, the whole feed once a piece is full.</summary>
  protected override float FeedFill =>
    FeedShown
      ? Spec is { UnitsPerPiece: > 0 } spec
        ? Math.Clamp(
          (GetBehavior<BEBehaviorMoltenCell>()?.CellAmount ?? 0)
            / (float)spec.UnitsPerPiece,
          0f,
          1f
        )
        : 1f
      : 0f;

  /// <inheritdoc/>
  protected override string? FeedMetalCode =>
    _stream.Metal.Length > 0 ? _stream.Metal : base.FeedMetalCode;

  /// <inheritdoc/>
  protected override float FeedTemperature =>
    _stream.Pouring
      ? _stream.Temperature
      : GetBehavior<BEBehaviorMoltenCell>()?.CellTemperature
        ?? _stream.Temperature;

  #endregion

  #region Geometry

  /// <summary>The <c>moltenSpout</c> a flask declares for work whose filling draws no tap: <see cref="CupSpout"/> into the tap its station cuts on the left.</summary>
  /// <param name="cup">The station's tap, from its floor to the sand's top, in voxels of the principal cell's frame.</param>
  internal static object StationSpout(Cuboidf cup) {
    MoltenSpout spout = CupSpout(cup);
    return new {
      lip = new[] { spout.Lip.X, spout.Lip.Y, spout.Lip.Z },
      landing = spout.Landing,
      width = spout.Width,
      depth = spout.Depth,
      hole = new[] { spout.Hole!.X, spout.Hole.Y, spout.Hole.Z },
    };
  }

  /// <summary>Where the first launder face's canal meets the flask, in voxels of the principal cell's frame with the launder on +z.</summary>
  internal const float CanalFaceZ = 16f;

  /// <summary>The <c>moltenSpout</c> of a spec with feeds: the canal's metal runs on from the flask's face along the groove at the canal's surface, and its stream falls from there, 1 voxel over the sand's top, into the tap's cup and lands on its floor.</summary>
  /// <param name="cup">The tap's cut, from its floor to the sand's top, in voxels of the principal cell's frame.</param>
  /// <param name="canal">Where the canal meets the flask, level with the cup's middle in x or z; null for the first face, <see cref="CanalFaceZ"/> in front of the cup. A canal off the cup's middle in x runs along x, and the stream is as deep as the cup across.</param>
  internal static MoltenSpout CupSpout(Cuboidf cup, Vec3f? canal = null) {
    float x = (cup.X1 + cup.X2) / 2f;
    Vec3f hole = canal ?? new Vec3f(x, cup.Y2, CanalFaceZ);
    bool alongX = hole.X != x;
    return new MoltenSpout(
      new Vec3f(x, cup.Y2 + 1f, (cup.Z1 + cup.Z2) / 2f),
      cup.Y1,
      alongX ? 1f : cup.X2 - cup.X1,
      alongX ? cup.Z2 - cup.Z1 : 1f,
      hole
    );
  }

  /// <summary>Height in voxels of the rammed sand's top, in the principal cell's frame.</summary>
  protected virtual float SandTop => 14f;

  /// <summary>The spout the stream draws now: <see cref="CupSpout"/> into the tap of a spec with feeds, else into the first face's drawn tap from its floor
  /// to the sand's top, the same instance while that tap stands where it did; null while the filling carries no tap
  /// element, which leaves the block's <see cref="StationSpout"/>.</summary>
  internal MoltenSpout? StreamSpout {
    get {
      if (TapSurfaces(0) is not [var tap, ..])
        return null;
      return Stable(
        ref _tapSpout,
        CupSpout(
          Spec?.Feeds.FirstOrDefault(f => f.Kind == MoldFeedKind.Tap)
            is { Boxes: [var cup, ..] }
            ? cup
            : new Cuboidf(tap.X1, tap.Y2, tap.Z1, tap.X2, SandTop, tap.Z2)
        )
      );
    }
  }

  /// <summary>Where the canal across the second launder face meets the flask, in voxels of the principal cell's frame, level with <paramref name="cup"/>'s middle in x or z; null where the flask has no second face.</summary>
  /// <param name="cup">The second tap's cut, from its floor to the sand's top.</param>
  protected virtual Vec3f? SecondCanalFace(Cuboidf cup) => null;

  /// <summary>The spout the second tap's stream draws now: <see cref="CupSpout"/> into the cup of the second tap from the second face's canal, the same instance while that tap stands where it did; null while the flask feeds at one face, the filling draws no second tap, or the flask has no second face.</summary>
  internal MoltenSpout? SecondSpout {
    get {
      if (LaunderFaces.Count < 2 || TapSurfaces(1) is not [var tap, ..])
        return null;
      Cuboidf cup = Spec
        ?.Feeds.Where(f => f.Kind == MoldFeedKind.Tap)
        .Skip(1)
        .FirstOrDefault()
        is { Boxes: [var cut, ..] }
        ? cut
        : new Cuboidf(tap.X1, tap.Y2, tap.Z1, tap.X2, SandTop, tap.Z2);
      return SecondCanalFace(cup) is { } canal
        ? Stable(ref _secondSpout, CupSpout(cup, canal))
        : null;
    }
  }

  private static MoltenSpout Stable(ref MoltenSpout? had, MoltenSpout want) {
    if (
      had is { } kept
      && kept.Lip.X == want.Lip.X
      && kept.Lip.Y == want.Lip.Y
      && kept.Lip.Z == want.Lip.Z
      && kept.Landing == want.Landing
      && kept.Width == want.Width
      && kept.Depth == want.Depth
      && kept.Hole?.X == want.Hole?.X
      && kept.Hole?.Y == want.Hole?.Y
      && kept.Hole?.Z == want.Hole?.Z
    )
      return kept;
    return had = want;
  }

  /// <summary>The <c>moltenSpout</c> of the small flask: the stream drops through the tray at <c>x 7-9</c>, <c>z 11-12</c>
  /// to the sand floor.</summary>
  internal static readonly object SmallFlaskSpout = new {
    lip = new[] { 8d, 14d, 11.5d },
    landing = 2f,
    width = 2f,
    depth = 1f,
  };

  /// <summary>The small flask's launder spout between its lips, from the tray's floor to the lips' tops, in voxels.</summary>
  internal static readonly Cuboidf[] SpoutFeedSurfaces =
  [
    new Cuboidf(7f, 14f, 12f, 9f, 15f, 16f),
  ];

  /// <summary>The spout's run on a flask that declares its cup, else the station's taps.</summary>
  protected override IReadOnlyList<Cuboidf> FeedSurfaces =>
    Block?.Attributes?["sandStation"]?["cup"]?.Exists == true
      ? SpoutFeedSurfaces
      : base.FeedSurfaces;

  /// <inheritdoc/>
  protected override string CoreRefusalCode(string reason) =>
    "iiex-flask-" + reason;

  /// <summary>The small flask's runner cup in cell units with the launder on +z: the opening cut in the rammed filling beside the spout.</summary>
  internal static readonly Cuboidf SmallFlaskCup = new(
    9f / 16f,
    13f / 16f,
    10.5f / 16f,
    12f / 16f,
    1f,
    12f / 16f
  );

  /// <summary>The small flask's cup in voxels (0-16) with the launder on +z, as the block's <c>sandStation.cup</c> attribute gives it.</summary>
  internal static float[] SmallFlaskCupVoxels =>
    [
      SmallFlaskCup.X1 * 16f,
      SmallFlaskCup.Y1 * 16f,
      SmallFlaskCup.Z1 * 16f,
      SmallFlaskCup.X2 * 16f,
      SmallFlaskCup.Y2 * 16f,
      SmallFlaskCup.Z2 * 16f,
    ];

  #endregion
}
