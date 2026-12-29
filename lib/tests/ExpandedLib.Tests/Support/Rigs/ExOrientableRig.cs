using System;
using System.Collections.Generic;
using System.Linq;
using ExpandedLib.Blocks;
using ExpandedLib.Helpers;
using ExpandedLib.Networks;
using ExpandedLib.Structures;
using ExpandedLib.Testing;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace ExpandedLib.Tests;

/// <summary>
/// A world holding one block per declared orientation state, plus a player who can be stood on any
/// side of the placement cell, driving <see cref="BlockBehaviorExOrientable"/> directly.
/// </summary>
public sealed class ExOrientableRig {
  /// <summary>Where the block goes, away from the origin.</summary>
  public static readonly BlockPos Pos = new(64, 16, 64, 0);

  private readonly Block _placer;
  private readonly BlockBehaviorExOrientable _behaviour;
  private readonly string _variantKey;
  private readonly List<Block> _states;
  private bool _placeByBlock;

  private ExOrientableRig(
    TestWorld world,
    Block placer,
    BlockBehaviorExOrientable behaviour,
    string variantKey,
    List<Block> states
  ) {
    World = world;
    _placer = placer;
    _behaviour = behaviour;
    _variantKey = variantKey;
    _states = states;
  }

  public TestWorld World { get; }

  /// <summary>The code of whatever stands at <see cref="Pos"/>, or null for an empty cell.</summary>
  public string? PlacedCode {
    get {
      Block at = World.GetBlock(Pos);
      return at.BlockId == 0 ? null : at.Code?.ToString();
    }
  }

  /// <summary>Refusal code the last <see cref="PlaceLooking"/> handed back, or null if it placed.</summary>
  public string? FailureCode { get; private set; }

  /// <summary>Every <c>Logger.Error</c> the behaviour emitted, already formatted.</summary>
  public List<string> LoggedErrors { get; } = [];

  #region Building one

  /// <summary>
  /// A block declaring <paramref name="states"/> in the <paramref name="variantKey"/> group, one
  /// registered <see cref="Block"/> per state, all sharing one behaviour instance's configuration.
  /// </summary>
  /// <param name="newBlock">Builds each state's block; a plain <see cref="Block"/> when null.</param>
  /// <param name="fixedGroups">Variant groups that precede the orientation one and never move. Pass
  /// at least one to exercise a multi-segment code.</param>
  public static ExOrientableRig WithVariants(
    string baseCode,
    string variantKey,
    string[] states,
    string mode = "horizontal",
    string? scheme = null,
    System.Func<Block>? newBlock = null,
    params (string key, string value)[] fixedGroups
  ) {
    var world = new TestWorld();
    var loc = new AssetLocation(baseCode);

    Block Build(string state, int id) {
      // CodeWithVariant walks Variant in insertion order: the orientation group must be declared last.
      (string, string)[] variants =
      [
        .. fixedGroups.Select(g => (g.key, g.value)),
        (variantKey, state),
      ];

      string path =
        loc.Path + string.Concat(variants.Select(v => "-" + v.Item2));

      return TestBlocks.Configure(
        newBlock?.Invoke() ?? new Block(),
        $"{loc.Domain}:{path}",
        id,
        variants
      );
    }

    Block? placer = null;
    var built = new List<Block>();
    for (int i = 0; i < states.Length; i++) {
      Block b = Build(states[i], i + 1);
      world.Register(b);
      built.Add(b);
      placer ??= b;
    }

    var properties = new JsonObject(
      Newtonsoft.Json.Linq.JToken.Parse(
        scheme == null
          ? $$"""{"mode":"{{mode}}"}"""
          : $$"""{"mode":"{{mode}}","scheme":"{{scheme}}"}"""
      )
    );

    var behaviour = new BlockBehaviorExOrientable(placer!);
    behaviour.Initialize(properties);
    placer!.BlockBehaviors = [behaviour];
    placer.CollectibleBehaviors = [behaviour];

    return new ExOrientableRig(world, placer, behaviour, variantKey, built);
  }

  /// <summary>
  /// A horizontal <see cref="BlockFilledMegastructure"/> in the four sides whose footprint is
  /// <paramref name="fillerOffsetsJson"/> (a <c>fillerOffsets</c> array, north orientation), with the
  /// filler block registered.
  /// </summary>
  /// <param name="placedJson">The <c>placed</c> attribute; none when null.</param>
  public static ExOrientableRig Megablock(
    string fillerOffsetsJson,
    string? placedJson = null
  ) {
    var attributes = new JsonObject(
      Newtonsoft.Json.Linq.JToken.Parse(
        $$"""{"fillerOffsets":{{fillerOffsetsJson}},"placed":{{placedJson ?? "{}"}}}"""
      )
    );
    ExOrientableRig rig = WithVariants(
      "exlib:mega",
      "side",
      ["n", "e", "s", "w"],
      newBlock: () => new BlockFilledMegastructure { Attributes = attributes }
    );
    rig.World.Register(
      TestBlocks.Configure(
        new BlockStructureFiller(),
        StructureFillers.FillerCode.ToString(),
        90
      )
    );
    return rig;
  }

  /// <summary>Two hands of one block, <c>exlib:two-press-{side}</c> and <c>exlib:two-pressmirror-{side}</c>, each
  /// with its own <c>ExOrientable</c> and <c>ExSideChoice</c>; the held block is the drawn north one.</summary>
  /// <param name="newBlock">Builds each state's block; a plain <see cref="Block"/> when null.</param>
  /// <param name="face">The <c>face</c> property.</param>
  /// <param name="mirrored">Whether the mirrored hand's blocks exist.</param>
  /// <param name="choice">Whether the blocks declare <c>ExSideChoice</c>.</param>
  /// <param name="key">The <c>key</c> property; the hands differ in <c>type</c>.</param>
  public static ExOrientableRig TwoHanded(
    System.Func<Block>? newBlock = null,
    string face = "north",
    bool mirrored = true,
    bool choice = true,
    string key = "type"
  ) {
    var world = new TestWorld();
    var states = new List<Block>();
    var orientations = new List<BlockBehaviorExOrientable>();
    int id = 1;
    foreach (
      string type in mirrored
        ? new[] { "press", "pressmirror" }
        : new[] { "press" }
    )
      foreach (string side in new[] { "n", "e", "s", "w" }) {
        Block block = TestBlocks.Configure(
          newBlock?.Invoke() ?? new Block(),
          $"exlib:two-{type}-{side}",
          id++,
          ("type", type),
          ("side", side)
        );
        var orientation = new BlockBehaviorExOrientable(block);
        orientation.Initialize(
          new JsonObject(Newtonsoft.Json.Linq.JToken.Parse("{}"))
        );
        var hands = new BlockBehaviorExSideChoice(block);
        hands.Initialize(
          new JsonObject(
            Newtonsoft.Json.Linq.JToken.Parse(
              $$"""{"key":"{{key}}","drawn":"press","mirror":"pressmirror","face":"{{face}}"}"""
            )
          )
        );
        block.BlockBehaviors = choice ? [orientation, hands] : [orientation];
        block.CollectibleBehaviors = [.. block.BlockBehaviors];
        world.Register(block);
        states.Add(block);
        orientations.Add(orientation);
      }
    world.Register(
      TestBlocks.Configure(
        new BlockStructureFiller(),
        StructureFillers.FillerCode.ToString(),
        90
      )
    );
    return new ExOrientableRig(
      world,
      states[0],
      orientations[0],
      "side",
      states
    );
  }

  /// <summary>The blocks of every state, in the order declared.</summary>
  public IReadOnlyList<Block> States => _states;

  /// <summary>A <see cref="PortedBlock"/> in the four sides with no footprint, opted in to the shape preview.</summary>
  public static ExOrientableRig PortedMegablock() {
    var attributes = new JsonObject(
      Newtonsoft.Json.Linq.JToken.Parse("""{"fillerOffsets":[]}""")
    );
    ExOrientableRig rig = WithVariants(
      "exlib:ported",
      "side",
      ["n", "e", "s", "w"],
      newBlock: () => new PortedBlock { Attributes = attributes }
    );
    rig.World.Register(
      TestBlocks.Configure(
        new BlockStructureFiller(),
        StructureFillers.FillerCode.ToString(),
        90
      )
    );
    return rig;
  }

  /// <summary>An opted-in megablock that is a "test" network member with a connector on the face its side names
  /// and the face opposite.</summary>
  private sealed class PortedBlock : BlockFilledMegastructure, INetworkMember {
    public override bool PreviewsPlacedShape => true;

    public string NetworkType => "test";

    public bool HasConnectorAt(
      IBlockAccessor world,
      BlockPos pos,
      BlockFacing face
    ) {
      BlockFacing? port = ExOrientation.FacingFromSide(Variant["side"]);
      return face == port || face == port?.Opposite;
    }
  }

  /// <summary>The held block of the rig.</summary>
  public Block Held => _placer;

  /// <summary>A <see cref="TurningMegablock"/> in the four sides declaring <c>ExOrientable</c> in network mode,
  /// whose own placement turns it; <see cref="PlaceLooking"/> places through the block's
  /// <c>TryPlaceBlock</c>, as the game does for it.</summary>
  public static ExOrientableRig NetworkMegablock(string fillerOffsetsJson) {
    var attributes = new JsonObject(
      Newtonsoft.Json.Linq.JToken.Parse(
        $$"""{"fillerOffsets":{{fillerOffsetsJson}}}"""
      )
    );
    ExOrientableRig rig = WithVariants(
      "exlib:turning",
      "side",
      ["n", "e", "s", "w"],
      mode: "network",
      newBlock: () => new TurningMegablock { Attributes = attributes }
    );
    rig.World.Register(
      TestBlocks.Configure(
        new BlockStructureFiller(),
        StructureFillers.FillerCode.ToString(),
        90
      )
    );
    rig._placeByBlock = true;
    return rig;
  }

  /// <summary>A megablock that turns itself in its own <c>TryPlaceBlock</c> by the facing the player looks
  /// toward, as the iiex belly helve does.</summary>
  private sealed class TurningMegablock : BlockFilledMegastructure {
    public override Block? PlacedBlock(
      IWorldAccessor world,
      IPlayer byPlayer,
      BlockSelection blockSel
    ) =>
      world.BlockAccessor.GetBlock(
        CodeWithVariant(
          "side",
          SuggestedHVOrientation(byPlayer, blockSel)[0].Code[..1]
        )
      );

    public override bool TryPlaceBlock(
      IWorldAccessor world,
      IPlayer byPlayer,
      ItemStack itemstack,
      BlockSelection blockSel,
      ref string failureCode
    ) {
      Block placed = PlacedBlock(world, byPlayer, blockSel)!;
      if (!placed.CanPlaceBlock(world, byPlayer, blockSel, ref failureCode))
        return false;
      placed.DoPlaceBlock(world, byPlayer, blockSel, itemstack);
      return true;
    }
  }

  /// <summary>Every cell within three of <see cref="Pos"/> that holds a block, relative to <see cref="Pos"/>
  /// as <c>x,y,z</c>, sorted.</summary>
  public string[] StandingCells() =>
    [
      .. Enumerable
        .Range(-3, 7)
        .SelectMany(x =>
          Enumerable
            .Range(-3, 7)
            .SelectMany(y => Enumerable.Range(-3, 7).Select(z => (x, y, z)))
        )
        .Where(c => World.GetBlock(Pos.AddCopy(c.x, c.y, c.z)).BlockId != 0)
        .Select(c => $"{c.x},{c.y},{c.z}")
        .Order(),
    ];

  /// <summary>Makes a placement go through the held block's <c>TryPlaceBlock</c>, as the game places it.</summary>
  public ExOrientableRig ByBlock() {
    _placeByBlock = true;
    return this;
  }

  /// <summary>Appends a behaviour built by <paramref name="make"/> to every state's block.</summary>
  public ExOrientableRig WithBehaviour(System.Func<Block, BlockBehavior> make) {
    foreach (Block state in _states) {
      BlockBehavior behaviour = make(state);
      state.BlockBehaviors = [.. state.BlockBehaviors, behaviour];
      state.CollectibleBehaviors = [.. state.CollectibleBehaviors, behaviour];
    }
    return this;
  }

  /// <summary>Stands a solid block (<c>Replaceable</c> 0) at <paramref name="pos"/>.</summary>
  public ExOrientableRig Occupy(BlockPos pos) {
    World.Place(
      pos,
      TestBlocks.Configure(new Block(), "game:rock-granite", 91)
    );
    return this;
  }

  #endregion

  #region Driving it

  /// <summary>
  /// Places the block with the player looking <paramref name="lookDirection"/>, standing on the
  /// opposite side of the cell. The placed block faces away from the player.
  /// </summary>
  /// <param name="selectedFace">Face of the neighbouring block the player clicked. Defaults to
  /// <c>up</c>, placing on the ground.</param>
  public bool PlaceLooking(string lookDirection, string selectedFace = "up") {
    BlockFacing look =
      BlockFacing.FromCode(lookDirection)
      ?? throw new ArgumentException(
        $"'{lookDirection}' is not a facing code",
        nameof(lookDirection)
      );
    BlockFacing face =
      BlockFacing.FromCode(selectedFace)
      ?? throw new ArgumentException(
        $"'{selectedFace}' is not a facing code",
        nameof(selectedFace)
      );

    return Place(
      lookDirection,
      new BlockSelection {
        Position = Pos.Copy(),
        Face = face,
        HitPosition = new Vec3d(0.5, 0.5, 0.5),
        DidOffset = false,
      }
    );
  }

  /// <summary>Places the held block at the placing selection <paramref name="selection"/>, the player looking
  /// <paramref name="lookDirection"/>.</summary>
  /// <param name="held">The block asked to place; the rig's held one when null.</param>
  public bool Place(
    string lookDirection,
    BlockSelection selection,
    Block? held = null
  ) {
    Block block = held ?? _placer;
    IPlayer player = PlayerLooking(lookDirection);
    var handling = EnumHandling.PassThrough;
    string failure = "";
    bool placed = _placeByBlock
      ? block.TryPlaceBlock(
        World.World,
        player,
        new ItemStack(block),
        selection,
        ref failure
      )
      : (
        held?.GetBehavior<BlockBehaviorExOrientable>() ?? _behaviour
      ).TryPlaceBlock(
        World.World,
        player,
        new ItemStack(block),
        selection,
        ref handling,
        ref failure
      );

    FailureCode = placed ? null : failure;
    CaptureLoggedErrors();
    return placed;
  }

  /// <summary>What the shape preview draws for <paramref name="held"/> (the rig's held block when null), the
  /// player looking <paramref name="lookDirection"/> at the block <paramref name="aimed"/> names.</summary>
  internal ShapeAim? Aim(
    string lookDirection,
    BlockSelection aimed,
    Block? held = null
  ) =>
    CollectibleBehaviorMegablockPreview.Aim(
      World.World,
      held ?? _placer,
      PlayerLooking(lookDirection),
      aimed
    );

  /// <summary>The cells the held block's preview shows with the player looking <paramref name="lookDirection"/>
  /// at <see cref="Pos"/>'s <paramref name="selectedFace"/>, as <see cref="PlaceLooking"/> aims.</summary>
  public (
    IReadOnlyList<BlockPos> Clear,
    IReadOnlyList<BlockPos> Refuse
  ) PreviewLooking(string lookDirection, string selectedFace = "up") {
    BlockFacing look = BlockFacing.FromCode(lookDirection)!;
    IPlayer player = PlayerAt(
      Pos.X + 0.5 - (look.Normali.X * 5),
      Pos.Y + 0.5 - (look.Normali.Y * 5),
      Pos.Z + 0.5 - (look.Normali.Z * 5)
    );
    return CollectibleBehaviorMegablockPreview.Footprint(
      World.World,
      _placer,
      player,
      new BlockSelection {
        Position = Pos.Copy(),
        Face = BlockFacing.FromCode(selectedFace)!,
        HitPosition = new Vec3d(0.5, 0.5, 0.5),
      }
    );
  }

  /// <summary>What the held block's shape preview draws with the player looking <paramref name="lookDirection"/>
  /// at <paramref name="at"/> (<see cref="Pos"/> when null) on <paramref name="selectedFace"/>, as
  /// <see cref="PlaceLooking"/> aims.</summary>
  internal ShapeAim? ShapeAimLooking(
    string lookDirection,
    string selectedFace = "up",
    BlockPos? at = null
  ) {
    BlockFacing look = BlockFacing.FromCode(lookDirection)!;
    IPlayer player = PlayerAt(
      Pos.X + 0.5 - (look.Normali.X * 5),
      Pos.Y + 0.5 - (look.Normali.Y * 5),
      Pos.Z + 0.5 - (look.Normali.Z * 5)
    );
    return CollectibleBehaviorMegablockPreview.Aim(
      World.World,
      _placer,
      player,
      new BlockSelection {
        Position = (at ?? Pos).Copy(),
        Face = BlockFacing.FromCode(selectedFace)!,
        HitPosition = new Vec3d(0.5, 0.5, 0.5),
      }
    );
  }

  /// <summary>What the held block's preview depends on beyond the aimed cell, with the player looking
  /// <paramref name="lookDirection"/> at <see cref="Pos"/>'s <paramref name="selectedFace"/>.</summary>
  public string AimKeyLooking(string lookDirection, string selectedFace = "up") {
    BlockFacing look = BlockFacing.FromCode(lookDirection)!;
    IPlayer player = PlayerAt(
      Pos.X + 0.5 - (look.Normali.X * 5),
      Pos.Y + 0.5 - (look.Normali.Y * 5),
      Pos.Z + 0.5 - (look.Normali.Z * 5)
    );
    return CollectibleBehaviorMegablockPreview.AimKey(
      World.World,
      _placer,
      player,
      new BlockSelection {
        Position = Pos.Copy(),
        Face = BlockFacing.FromCode(selectedFace)!,
        HitPosition = new Vec3d(0.5, 0.5, 0.5),
      }
    );
  }

  /// <summary>What breaking the placed block hands back.</summary>
  public string? DropCode {
    get {
      float multiplier = 1f;
      var handling = EnumHandling.PassThrough;
      return _behaviour
        .GetDrops(World.World, Pos, null!, ref multiplier, ref handling)
        ?.FirstOrDefault()
        ?.Collectible?.Code?.ToString();
    }
  }

  /// <summary>What middle-clicking the placed block hands back.</summary>
  public string? PickCode {
    get {
      var handling = EnumHandling.PassThrough;
      return _behaviour
        .OnPickBlock(World.World, Pos, ref handling)
        ?.Collectible?.Code?.ToString();
    }
  }

  /// <summary>Drives the network route: apply <paramref name="token"/> to whatever stands at
  /// <see cref="Pos"/>, returning whether the block was swapped.</summary>
  public bool ApplyOrientation(string token) =>
    World
      .GetBlock(Pos)
      .GetBehavior<BlockBehaviorExOrientable>()
      ?.ApplyOrientation(World.World, Pos, token)
    ?? _behaviour.ApplyOrientation(World.World, Pos, token);

  /// <summary>The variant group this rig's blocks carry their orientation in.</summary>
  public string VariantKey => _variantKey;

  /// <summary>The scheme the behaviour settled on, whether declared or fallen back to.</summary>
  public ExpandedLib.Helpers.ExOrientationScheme Scheme => _behaviour.Scheme;

  /// <summary>The declared scheme name that named no scheme, or null.</summary>
  public string? UnresolvedScheme => _behaviour.UnresolvedScheme;

  #endregion

  #region Wiring

  /// <summary>Whether the aiming player holds Shift in the aims the rig makes.</summary>
  public bool Sneaking { get; set; }

  /// <summary>A player looking <paramref name="lookDirection"/>, standing 5 blocks back from <see cref="Pos"/>.</summary>
  public IPlayer PlayerLooking(string lookDirection) {
    BlockFacing look = BlockFacing.FromCode(lookDirection)!;
    return PlayerAt(
      Pos.X + 0.5 - (look.Normali.X * 5),
      Pos.Y + 0.5 - (look.Normali.Y * 5),
      Pos.Z + 0.5 - (look.Normali.Z * 5)
    );
  }

  private IPlayer PlayerAt(double x, double y, double z) {
    TestPlayer player = World.Player();
    player.Entity.Pos.SetPos(x, y, z);
    // Zeroed, not the real ~1.7 m: eye height tilts only the vertical component.
    player.Entity.LocalEyePos = new Vec3d(0, 0, 0);
    player.Entity.Controls.ShiftKey = Sneaking;
    return player.Player;
  }

  private void CaptureLoggedErrors() {
    LoggedErrors.Clear();
    LoggedErrors.AddRange(World.Log.Errors);
  }

  #endregion
}
