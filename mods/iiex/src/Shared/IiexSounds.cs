using System.Collections.Generic;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Shared;

/// <summary>iiex's own sound clips under <c>assets/iiex/sounds</c>, one location per file, each
/// credited in <c>credits.tsv</c> beside them. Vanilla's sounds stay in
/// <see cref="ExpandedLib.Industry.Helpers.ExSounds"/>.</summary>
internal static class IiexSounds {
  public static readonly AssetLocation ShaftTurn = new(
    "iiex:sounds/shaft-turn"
  );
  public static readonly AssetLocation FlywheelSpin = new(
    "iiex:sounds/flywheel-spin"
  );
  public static readonly AssetLocation BeltRun = new("iiex:sounds/belt-run");
  public static readonly AssetLocation BeltSlip = new("iiex:sounds/belt-slip");
  public static readonly AssetLocation BeltFit = new("iiex:sounds/belt-fit");

  /// <summary>One lift of the helve cam, played once per cam contact.</summary>
  public static readonly AssetLocation HelveLift = new(
    "iiex:sounds/helve-lift"
  );

  /// <summary>The rolls of the mill turning with nothing in them.</summary>
  public static readonly AssetLocation MillEmpty = new(
    "iiex:sounds/mill-empty"
  );

  /// <summary>Iron entering the rolls, once a pass.</summary>
  public static readonly AssetLocation MillBite = new("iiex:sounds/mill-bite");

  /// <summary>Vanilla's grinding wheel, played slowed as the gears in mesh.</summary>
  public static readonly AssetLocation GearMesh = new(
    "game:sounds/block/grindingwheel"
  );

  /// <summary>Vanilla's metal grinding, played slowed as the rolls with iron in them.</summary>
  public static readonly AssetLocation MillLoaded = new(
    "game:sounds/effect/metalgrinding"
  );

  /// <summary>Footstep code of open grating; the trailing <c>*</c> picks one of the numbered
  /// clips under <c>sounds/walk</c> at each step, as the game does for a code with no sound set.</summary>
  public const string WalkGrating = "iiex:walk/grating*";

  /// <summary>Footstep code of solid iron, resolved as <see cref="WalkGrating"/> is.</summary>
  public const string WalkIron = "iiex:walk/iron*";

  /// <summary>Vanilla's coal and charcoal piles, laid down.</summary>
  public static readonly AssetLocation CharcoalPile = new(
    "game:sounds/block/charcoal"
  );

  /// <summary>Vanilla's gravel, for laying and taking loose stock on a bed.</summary>
  public static readonly AssetLocation Gravel = new("game:sounds/block/gravel");

  /// <summary>Vanilla's metal door, swung either way.</summary>
  public static readonly AssetLocation MetalDoor = new(
    "game:sounds/block/metaldoor"
  );

  /// <summary>Vanilla's hopper, a piece tumbling down into it.</summary>
  public static readonly AssetLocation Tumble = new(
    "game:sounds/block/hoppertumble"
  );

  // Milliseconds each clip lasts; the shaft, flywheel, belt and empty mill clips are loops cut to join.
  private static readonly Dictionary<AssetLocation, long> ClipLengths = new() {
    [ShaftTurn] = 4500,
    [FlywheelSpin] = 4500,
    [BeltRun] = 4500,
    [BeltSlip] = 4500,
    [BeltFit] = 1118,
    [MillEmpty] = 4500,
    [MillBite] = 537,
    [HelveLift] = 347,
  };

  /// <summary>How long <paramref name="sound"/> plays, in milliseconds, or 0 for a sound outside
  /// this catalogue.</summary>
  public static long ClipLengthMs(AssetLocation sound) =>
    ClipLengths.TryGetValue(sound, out long ms) ? ms : 0;
}
