using ExpandedLib.Industry.Helpers;
using ExpandedLib.Industry.MechanicalPower;
using IronIndustryExpanded.Shared;
using IronIndustryExpanded.Structures.Machines.RollingMill;
using Vintagestory.API.Common;

namespace IronIndustryExpanded.Networks.Energy;

/// <summary>The sounds of the turning iron of the power train: how loud, how far and at what speed as recorded.</summary>
internal static class LineSounds {
  /// <summary>Shaft speed in rad/s at which a clip plays as recorded: the one the mill's rumble does.</summary>
  public const float NominalRadS = BlockEntityRollingMill.NominalRunRadS;

  /// <summary>The voice of a whole line of cast shafts.</summary>
  public static readonly MpLineSound Shaft = new(
    IiexSounds.ShaftTurn,
    0.07f,
    16f,
    NominalRadS,
    LowPass: ExSoundLoop.LowPassForHz(2500f)
  );

  /// <summary>The voice of the gears in mesh (line gears and bevels): one a line, apart from the shaft's, slowed to
  /// three quarters.</summary>
  public static readonly MpLineSound GearMesh = new(
    IiexSounds.GearMesh,
    0.75f,
    16f,
    NominalRadS,
    BasePitch: 0.75f,
    Rank: SoundRank.Gears
  );

  /// <summary>Vanilla's water wheel, turning.</summary>
  public static readonly AssetLocation WheelTurnClip = new(
    "game:sounds/block/waterwheel-wood"
  );

  /// <summary>Vanilla's water wheel, in the water.</summary>
  public static readonly AssetLocation WheelWaterClip = new(
    "game:sounds/block/waterwheel-water"
  );

  /// <summary>Vanilla's lever, one throw.</summary>
  public static readonly AssetLocation SluiceNotchClip = new(
    "game:sounds/effect/woodswitch"
  );

  /// <summary>Volume of the water let on, at a fully open sluice.</summary>
  public const float WheelWaterVolume = 0.6f;

  /// <summary>Volume of the sluice's notch.</summary>
  public const float SluiceNotchVolume = 0.5f;

  /// <summary>Volume of the bite of iron entering the rolls.</summary>
  public const float BiteVolume = 0.5f;

  /// <summary>Volume of the belt's fit and take-off.</summary>
  public const float BeltFitVolume = 0.5f;

  /// <summary>Volume of one lift of the helve cam.</summary>
  public const float HelveLiftVolume = 0.5f;

  /// <summary>Volume of the helve's prop set or knocked out.</summary>
  public const float HelvePropVolume = 0.7f;

  /// <summary>Volume of the shear's hand lever pulled or come back.</summary>
  public const float ShearLeverVolume = 0.5f;

  /// <summary>Blocks within which the one-shots of the power train carry.</summary>
  public const float OneShotRange = 16f;

  /// <summary>A wheel's turning, silent standing.</summary>
  public static ExSoundLoop WheelTurn() =>
    new(WheelTurnClip, 0.5f, 18f) { Rank = SoundRank.Wheel };

  /// <summary>A wheel's water; its volume is set by the sluice.</summary>
  public static ExSoundLoop WheelWater() =>
    new(WheelWaterClip, WheelWaterVolume, 18f) { Rank = SoundRank.Wheel };

  /// <summary>A belt running, silent standing.</summary>
  public static ExSoundLoop BeltRun() =>
    new(IiexSounds.BeltRun, 0.255f, 16f) { Rank = SoundRank.Belt };

  /// <summary>One flywheel's spin, silent until it is driven.</summary>
  public static ExSoundLoop Flywheel() =>
    new(IiexSounds.FlywheelSpin, 0.09f, 18f) {
      Rank = SoundRank.Flywheel,
      LowPass = ExSoundLoop.LowPassForHz(2000f),
    };

  /// <summary>The rolls of the mill turning with nothing in them.</summary>
  public static ExSoundLoop MillEmpty() =>
    new(IiexSounds.MillEmpty, 0.1f, 16f) {
      Rank = SoundRank.Machine,
      LowPass = ExSoundLoop.LowPassForHz(1500f),
    };

  /// <summary>The rolls of the mill with iron in them, slowed to half.</summary>
  public static ExSoundLoop MillLoaded() =>
    new(IiexSounds.MillLoaded, 0.48f, 16f, 0.5f) {
      Rank = SoundRank.Machine,
      BasePitch = 0.5f,
      LowPass = ExSoundLoop.LowPassForHz(1500f),
    };

  /// <summary>The shear's drive turning.</summary>
  public static ExSoundLoop ShearRun() =>
    new(IiexSounds.ShaftTurn, 0.15f, 16f) {
      Rank = SoundRank.Machine,
      LowPass = ExSoundLoop.LowPassForHz(2500f),
    };
}
